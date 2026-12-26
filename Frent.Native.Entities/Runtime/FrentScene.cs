using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Frent.Native;

namespace Unity.Entities
{
    public static class FrentSceneFormat
    {
        public const uint Magic = 0x43534E46U;
        public const int Version = 1;
        public const int NullEntityVersion = 0;
        public const int RemapEntityVersion = -1;
        public const ulong NullBlobSentinel = ulong.MaxValue;

        public const byte CategoryComponent = 0;
        public const byte CategoryBuffer = 1;
        public const byte CategoryShared = 2;
        public const byte CategoryChunk = 3;

        public const byte FlagEnableable = 1;
        public const byte FlagCleanup = 2;
        public const byte FlagZeroSized = 4;
    }

    public sealed class FrentSceneOptions
    {
        public bool RequireAllUserTypes { get; set; } = true;
    }

    public sealed unsafe class FrentSceneInstance : IDisposable
    {
        private readonly NativeAllocator _allocator;
        private readonly (IntPtr Root, int Length)[] _blobs;
        private bool _disposed;

        public Entity[] Entities { get; }
        public IReadOnlyDictionary<string, Entity> NamedEntities { get; }
        public string[] SkippedTypes { get; }
        public int BlobCount => _blobs.Length;

        internal FrentSceneInstance(
            NativeAllocator allocator,
            (IntPtr Root, int Length)[] blobs,
            Entity[] entities,
            Dictionary<string, Entity> namedEntities,
            string[] skippedTypes)
        {
            _allocator = allocator;
            _blobs = blobs;
            Entities = entities;
            NamedEntities = namedEntities;
            SkippedTypes = skippedTypes;
        }

        public Entity GetEntity(string name)
        {
            if (NamedEntities.TryGetValue(name, out Entity e))
                return e;
            throw new KeyNotFoundException($"Entity '{name}' was not found in loaded scene.");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            for (int i = 0; i < _blobs.Length; i++)
            {
                byte* root = (byte*)_blobs[i].Root;
                if (root == null) continue;
                BlobHeader* h = (BlobHeader*)(root - BlobHeader.Size);
                Mem.Free(_allocator, h, BlobHeader.Size + (long)_blobs[i].Length, BlobHeader.Align);
            }
        }
    }

    public static unsafe class FrentSceneLoader
    {
        private sealed class LoadedType
        {
            public string FullName = string.Empty;
            public byte Category;
            public byte Flags;
            public int ValueSize;
            public int[] EntityOffsets = Array.Empty<int>();
            public int[] BlobOffsets = Array.Empty<int>();
            public Type? ManagedType;
            public Frent.Native.ComponentType NativeType;
            public bool IsResolved;
        }

        private sealed class SharedEntry
        {
            public int TypeIndex;
            public byte[] RawBytes = Array.Empty<byte>();
        }

        private sealed class ArchetypeEntry
        {
            public int[] TypeIndices = Array.Empty<int>();
            public int[] SharedTypeIndices = Array.Empty<int>();
            public int[] SharedValueIndices = Array.Empty<int>();
            public int[] ComponentTypeIndices = Array.Empty<int>();
            public int[] BufferTypeIndices = Array.Empty<int>();
            public int[] EnableableTypeIndices = Array.Empty<int>();
            public int[] ChunkTypeIndices = Array.Empty<int>();
        }

        private sealed class ChunkEntry
        {
            public int ArchetypeIndex;
            public int[] ChunkTypeIndices = Array.Empty<int>();
            public byte[][] ChunkPayloads = Array.Empty<byte[]>();
            public int[] EntityIndices = Array.Empty<int>();
        }

        private sealed class EntityPayload
        {
            public int ArchetypeIndex;
            public string Name = string.Empty;
            public bool[] EnableBits = Array.Empty<bool>();
            public byte[][] ComponentPayloads = Array.Empty<byte[]>();
            public int[] BufferCounts = Array.Empty<int>();
            public byte[][] BufferPayloads = Array.Empty<byte[]>();
        }

        public static FrentSceneInstance Load(World world, string path, FrentSceneOptions? options = null)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (path == null) throw new ArgumentNullException(nameof(path));
            return Load(world, File.ReadAllBytes(path), options);
        }

        public static FrentSceneInstance Load(World world, byte[] bytes, FrentSceneOptions? options = null)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            using var ms = new MemoryStream(bytes, writable: false);
            using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);
            return LoadInternal(world, br, options ?? new FrentSceneOptions());
        }

        public static FrentSceneInstance Load(World world, ReadOnlySpan<byte> bytes, FrentSceneOptions? options = null)
            => Load(world, bytes.ToArray(), options);

        private static FrentSceneInstance LoadInternal(World world, BinaryReader br, FrentSceneOptions options)
        {
            uint magic = br.ReadUInt32();
            if (magic != FrentSceneFormat.Magic)
                throw new InvalidDataException($"Invalid .frentscene magic 0x{magic:X8}.");
            int version = br.ReadInt32();
            if (version != FrentSceneFormat.Version)
                throw new InvalidDataException($"Unsupported .frentscene version {version}.");

            int typeCount = br.ReadInt32();
            int blobCount = br.ReadInt32();
            int sharedCount = br.ReadInt32();
            int archetypeCount = br.ReadInt32();
            int chunkCount = br.ReadInt32();
            int entityCount = br.ReadInt32();

            Dictionary<string, Type> typeMap = BuildTypeMap();
            var skipped = new List<string>();
            var types = new LoadedType[typeCount];

            for (int i = 0; i < typeCount; i++)
            {
                var lt = new LoadedType
                {
                    FullName = br.ReadString(),
                    Category = br.ReadByte(),
                    Flags = br.ReadByte(),
                    ValueSize = br.ReadInt32()
                };
                int eOffCount = br.ReadInt32();
                if (eOffCount > 0)
                {
                    lt.EntityOffsets = new int[eOffCount];
                    for (int k = 0; k < eOffCount; k++) lt.EntityOffsets[k] = br.ReadInt32();
                }
                int bOffCount = br.ReadInt32();
                if (bOffCount > 0)
                {
                    lt.BlobOffsets = new int[bOffCount];
                    for (int k = 0; k < bOffCount; k++) lt.BlobOffsets[k] = br.ReadInt32();
                }

                if (typeMap.TryGetValue(lt.FullName, out Type? resolved) && resolved.IsValueType)
                {
                    Frent.Native.ComponentType nativeType = ResolveNativeType(resolved, lt.Category);
                    int actualSize = nativeType.ElementSize;
                    bool isZero = (lt.Flags & FrentSceneFormat.FlagZeroSized) != 0;
                    if (!isZero && lt.Category == FrentSceneFormat.CategoryComponent && actualSize != lt.ValueSize)
                        throw new InvalidDataException($"Size mismatch for '{lt.FullName}': scene={lt.ValueSize}, runtime={actualSize}.");
                    if (lt.Category == FrentSceneFormat.CategoryBuffer && nativeType.BufferElementSize != lt.ValueSize)
                        throw new InvalidDataException($"Buffer element size mismatch for '{lt.FullName}': scene={lt.ValueSize}, runtime={nativeType.BufferElementSize}.");
                    if (!isZero && (lt.Category == FrentSceneFormat.CategoryShared || lt.Category == FrentSceneFormat.CategoryChunk) && actualSize != lt.ValueSize)
                        throw new InvalidDataException($"Shared/chunk size mismatch for '{lt.FullName}': scene={lt.ValueSize}, runtime={actualSize}.");
                    lt.ManagedType = resolved;
                    lt.NativeType = nativeType;
                    lt.IsResolved = true;
                }
                else
                {
                    if (options.RequireAllUserTypes && !IsUnityHostType(lt.FullName))
                        throw new InvalidDataException($"Required scene type '{lt.FullName}' is not loaded.");
                    skipped.Add(lt.FullName);
                }
                types[i] = lt;
            }

            NativeWorld nw = world.EntityManager.NativeWorld;
            NativeAllocator alloc = nw._data->Allocator;
            var blobs = new (IntPtr Root, int Length)[blobCount];
            try
            {
                for (int i = 0; i < blobCount; i++)
                {
                    ulong unityHash = br.ReadUInt64();
                    int rootSize = br.ReadInt32();
                    int len = br.ReadInt32();
                    byte[] payload = len > 0 ? br.ReadBytes(len) : Array.Empty<byte>();
                    if (payload.Length != len)
                        throw new InvalidDataException($"Truncated blob payload at index {i}.");
                    _ = unityHash;
                    if (len == 0)
                    {
                        blobs[i] = (IntPtr.Zero, 0);
                        continue;
                    }
                    fixed (byte* p = payload)
                    {
                        byte* root = BlobOps.Make(alloc, p, len, rootSize);
                        blobs[i] = ((IntPtr)root, len);
                    }
                }

                var sharedValues = new SharedEntry[sharedCount];
                for (int i = 0; i < sharedCount; i++)
                {
                    int tIdx = br.ReadInt32();
                    int len = br.ReadInt32();
                    byte[] raw = len > 0 ? br.ReadBytes(len) : Array.Empty<byte>();
                    if (raw.Length != len)
                        throw new InvalidDataException($"Truncated shared component payload at index {i}.");
                    sharedValues[i] = new SharedEntry { TypeIndex = tIdx, RawBytes = raw };
                }

                var archetypes = new ArchetypeEntry[archetypeCount];
                for (int i = 0; i < archetypeCount; i++)
                {
                    int n = br.ReadInt32();
                    var typeIds = new int[n];
                    var comps = new List<int>();
                    var bufs = new List<int>();
                    var enables = new List<int>();
                    var sharedT = new List<int>();
                    var chunksT = new List<int>();
                    for (int k = 0; k < n; k++)
                    {
                        int ti = br.ReadInt32();
                        typeIds[k] = ti;
                        LoadedType lt = types[ti];
                        if (lt.Category == FrentSceneFormat.CategoryComponent)
                        {
                            if ((lt.Flags & FrentSceneFormat.FlagZeroSized) == 0) comps.Add(ti);
                            if ((lt.Flags & FrentSceneFormat.FlagEnableable) != 0) enables.Add(ti);
                        }
                        else if (lt.Category == FrentSceneFormat.CategoryBuffer)
                        {
                            bufs.Add(ti);
                            if ((lt.Flags & FrentSceneFormat.FlagEnableable) != 0) enables.Add(ti);
                        }
                        else if (lt.Category == FrentSceneFormat.CategoryShared)
                        {
                            sharedT.Add(ti);
                        }
                        else if (lt.Category == FrentSceneFormat.CategoryChunk)
                        {
                            chunksT.Add(ti);
                        }
                    }
                    int sc = br.ReadInt32();
                    var sharedV = new int[sc];
                    for (int k = 0; k < sc; k++) sharedV[k] = br.ReadInt32();
                    archetypes[i] = new ArchetypeEntry
                    {
                        TypeIndices = typeIds,
                        SharedTypeIndices = sharedT.ToArray(),
                        SharedValueIndices = sharedV,
                        ComponentTypeIndices = comps.ToArray(),
                        BufferTypeIndices = bufs.ToArray(),
                        EnableableTypeIndices = enables.ToArray(),
                        ChunkTypeIndices = chunksT.ToArray()
                    };
                }

                var chunks = new ChunkEntry[chunkCount];
                for (int i = 0; i < chunkCount; i++)
                {
                    int archIdx = br.ReadInt32();
                    int cc = br.ReadInt32();
                    var cTypes = new int[cc];
                    var cPayloads = new byte[cc][];
                    for (int k = 0; k < cc; k++)
                    {
                        cTypes[k] = br.ReadInt32();
                        int len = br.ReadInt32();
                        cPayloads[k] = len > 0 ? br.ReadBytes(len) : Array.Empty<byte>();
                        if (cPayloads[k].Length != len)
                            throw new InvalidDataException($"Truncated chunk component payload at chunk {i}, index {k}.");
                    }
                    int ec = br.ReadInt32();
                    var eIds = new int[ec];
                    for (int k = 0; k < ec; k++) eIds[k] = br.ReadInt32();
                    chunks[i] = new ChunkEntry
                    {
                        ArchetypeIndex = archIdx,
                        ChunkTypeIndices = cTypes,
                        ChunkPayloads = cPayloads,
                        EntityIndices = eIds
                    };
                }

                var payloads = new EntityPayload[entityCount];
                for (int i = 0; i < entityCount; i++)
                {
                    int archIdx = br.ReadInt32();
                    ArchetypeEntry ae = archetypes[archIdx];
                    string name = br.ReadString();
                    var bits = new bool[ae.EnableableTypeIndices.Length];
                    for (int k = 0; k < bits.Length; k++) bits[k] = br.ReadByte() != 0;

                    var compPayloads = new byte[ae.ComponentTypeIndices.Length][];
                    for (int k = 0; k < compPayloads.Length; k++)
                    {
                        int len = br.ReadInt32();
                        compPayloads[k] = len > 0 ? br.ReadBytes(len) : Array.Empty<byte>();
                        if (compPayloads[k].Length != len)
                            throw new InvalidDataException($"Truncated component payload at entity {i}, slot {k}.");
                    }

                    var bufCounts = new int[ae.BufferTypeIndices.Length];
                    var bufPayloads = new byte[ae.BufferTypeIndices.Length][];
                    for (int k = 0; k < bufCounts.Length; k++)
                    {
                        int count = br.ReadInt32();
                        int byteLen = br.ReadInt32();
                        bufCounts[k] = count;
                        bufPayloads[k] = byteLen > 0 ? br.ReadBytes(byteLen) : Array.Empty<byte>();
                        if (bufPayloads[k].Length != byteLen)
                            throw new InvalidDataException($"Truncated buffer payload at entity {i}, slot {k}.");
                    }

                    payloads[i] = new EntityPayload
                    {
                        ArchetypeIndex = archIdx,
                        Name = name,
                        EnableBits = bits,
                        ComponentPayloads = compPayloads,
                        BufferCounts = bufCounts,
                        BufferPayloads = bufPayloads
                    };
                }

                world.EntityManager.CompleteAllTrackedJobs();

                var entities = new Entity[entityCount];
                var named = new Dictionary<string, Entity>(StringComparer.Ordinal);
                var baseArchetypes = new Frent.Native.Archetype[archetypeCount];
                for (int i = 0; i < archetypeCount; i++)
                {
                    ArchetypeEntry ae = archetypes[i];
                    var rawTypes = new List<Frent.Native.ComponentType>();
                    for (int k = 0; k < ae.TypeIndices.Length; k++)
                    {
                        LoadedType lt = types[ae.TypeIndices[k]];
                        if (!lt.IsResolved) continue;
                        if (lt.Category == FrentSceneFormat.CategoryComponent || lt.Category == FrentSceneFormat.CategoryBuffer)
                            rawTypes.Add(lt.NativeType);
                    }
                    baseArchetypes[i] = rawTypes.Count == 0
                        ? nw.EmptyArchetype
                        : nw.GetOrCreateArchetype(rawTypes.ToArray());
                }

                for (int i = 0; i < entityCount; i++)
                {
                    Frent.Native.Entity ne = nw.CreateEntity(baseArchetypes[payloads[i].ArchetypeIndex]);
                    entities[i] = Entity.FromNative(ne);
                    string name = payloads[i].Name;
                    if (!string.IsNullOrEmpty(name))
                    {
                        world.EntityManager.SetName(entities[i], name);
                        named[name] = entities[i];
                    }
                }

                for (int i = 0; i < sharedCount; i++)
                {
                    SharedEntry se = sharedValues[i];
                    LoadedType lt = types[se.TypeIndex];
                    if (!lt.IsResolved || se.RawBytes.Length == 0) continue;
                    fixed (byte* p = se.RawBytes)
                        PatchValue(p, se.RawBytes.Length, lt, entities, blobs);
                }

                for (int i = 0; i < entityCount; i++)
                {
                    EntityPayload ep = payloads[i];
                    ArchetypeEntry ae = archetypes[ep.ArchetypeIndex];
                    Frent.Native.Entity ne = entities[i].ToNative();
                    for (int k = 0; k < ae.SharedTypeIndices.Length; k++)
                    {
                        LoadedType lt = types[ae.SharedTypeIndices[k]];
                        if (!lt.IsResolved) continue;
                        SharedEntry se = sharedValues[ae.SharedValueIndices[k]];
                        if (se.RawBytes.Length == 0)
                        {
                            SharedOps.AddComponent(nw._data, ne, lt.NativeType, null);
                        }
                        else
                        {
                            fixed (byte* p = se.RawBytes)
                                SharedOps.AddComponent(nw._data, ne, lt.NativeType, p);
                        }
                    }
                }

                for (int ci = 0; ci < chunkCount; ci++)
                {
                    ChunkEntry ce = chunks[ci];
                    for (int k = 0; k < ce.ChunkTypeIndices.Length; k++)
                    {
                        LoadedType lt = types[ce.ChunkTypeIndices[k]];
                        if (!lt.IsResolved) continue;
                        byte[] raw = ce.ChunkPayloads[k];
                        if (raw.Length > 0)
                        {
                            fixed (byte* p = raw)
                                PatchValue(p, raw.Length, lt, entities, blobs);
                        }
                        for (int ei = 0; ei < ce.EntityIndices.Length; ei++)
                        {
                            Frent.Native.Entity ne = entities[ce.EntityIndices[ei]].ToNative();
                            if (raw.Length == 0)
                                ChunkComponentOps.AddComponent(nw._data, ne, lt.NativeType, null);
                            else
                                fixed (byte* p = raw)
                                    ChunkComponentOps.AddComponent(nw._data, ne, lt.NativeType, p);
                        }
                    }
                }

                for (int i = 0; i < entityCount; i++)
                {
                    EntityPayload ep = payloads[i];
                    ArchetypeEntry ae = archetypes[ep.ArchetypeIndex];
                    Frent.Native.Entity ne = entities[i].ToNative();
                    EntityRecord* r = WorldOps.GetRecordChecked(nw._data, ne);
                    ChunkSlot slot = nw._data->ChunkTable[r->ChunkId];
                    ArchetypeData* arch = slot.Archetype;

                    for (int k = 0; k < ae.ComponentTypeIndices.Length; k++)
                    {
                        LoadedType lt = types[ae.ComponentTypeIndices[k]];
                        if (!lt.IsResolved) continue;
                        byte[] raw = ep.ComponentPayloads[k];
                        if (raw.Length == 0) continue;
                        int col = WorldOps.ColumnOf(arch, lt.NativeType.TypeIndex);
                        if (col < 0) continue;
                        byte* dst = (byte*)slot.Chunk + arch->Offsets[col] + (long)r->Row * arch->Sizes[col];
                        fixed (byte* src = raw)
                            Buffer.MemoryCopy(src, dst, raw.Length, raw.Length);
                        PatchValue(dst, raw.Length, lt, entities, blobs);
                    }

                    for (int k = 0; k < ae.BufferTypeIndices.Length; k++)
                    {
                        LoadedType lt = types[ae.BufferTypeIndices[k]];
                        if (!lt.IsResolved) continue;
                        int count = ep.BufferCounts[k];
                        if (count <= 0) continue;
                        int col = WorldOps.ColumnOf(arch, lt.NativeType.TypeIndex);
                        if (col < 0) continue;
                        byte* colPtr = (byte*)slot.Chunk + arch->Offsets[col] + (long)r->Row * arch->Sizes[col];
                        var header = (BufferHeader*)colPtr;
                        int elemSize = lt.NativeType.BufferElementSize;
                        int inlineCap = (arch->Sizes[col] - BufferHeader.Size) / elemSize;
                        byte* dst;
                        if (count <= inlineCap)
                        {
                            header->Pointer = null;
                            header->Length = count;
                            header->Capacity = inlineCap;
                            dst = colPtr + BufferHeader.Size;
                        }
                        else
                        {
                            dst = (byte*)Mem.Alloc(alloc, (long)count * elemSize, 16);
                            header->Pointer = dst;
                            header->Length = count;
                            header->Capacity = count;
                        }
                        byte[] raw = ep.BufferPayloads[k];
                        if (raw.Length > 0)
                        {
                            fixed (byte* src = raw)
                                Buffer.MemoryCopy(src, dst, raw.Length, raw.Length);
                            for (int eIdx = 0; eIdx < count; eIdx++)
                                PatchValue(dst + (long)eIdx * elemSize, elemSize, lt, entities, blobs);
                        }
                    }

                    for (int k = 0; k < ae.EnableableTypeIndices.Length; k++)
                    {
                        LoadedType lt = types[ae.EnableableTypeIndices[k]];
                        if (!lt.IsResolved) continue;
                        int col = WorldOps.ColumnOf(arch, lt.NativeType.TypeIndex);
                        if (col < 0) continue;
                        int enSlot = arch->EnableSlot[col];
                        if (enSlot < 0) continue;
                        EnableOps.SetAtomic(arch, slot.Chunk, enSlot, r->Row, ep.EnableBits[k]);
                    }
                }

                return new FrentSceneInstance(alloc, blobs, entities, named, skipped.ToArray());
            }
            catch
            {
                for (int i = 0; i < blobs.Length; i++)
                {
                    byte* root = (byte*)blobs[i].Root;
                    if (root == null) continue;
                    BlobHeader* h = (BlobHeader*)(root - BlobHeader.Size);
                    Mem.Free(alloc, h, BlobHeader.Size + (long)blobs[i].Length, BlobHeader.Align);
                }
                throw;
            }
        }

        private static void PatchValue(byte* ptr, int size, LoadedType lt, Entity[] entities, (IntPtr Root, int Length)[] blobs)
        {
            for (int i = 0; i < lt.EntityOffsets.Length; i++)
            {
                int off = lt.EntityOffsets[i];
                if (off < 0 || off + sizeof(Entity) > size) continue;
                int rawIdx = *(int*)(ptr + off);
                int rawVer = *(int*)(ptr + off + 4);
                Entity mapped;
                if (rawVer == FrentSceneFormat.RemapEntityVersion && (uint)rawIdx < (uint)entities.Length)
                    mapped = entities[rawIdx];
                else
                    mapped = Entity.Null;
                *(Entity*)(ptr + off) = mapped;
            }
            for (int i = 0; i < lt.BlobOffsets.Length; i++)
            {
                int off = lt.BlobOffsets[i];
                if (off < 0 || off + sizeof(ulong) > size) continue;
                ulong blobIdx = *(ulong*)(ptr + off);
                IntPtr root = blobIdx != FrentSceneFormat.NullBlobSentinel && blobIdx < (ulong)blobs.Length
                    ? blobs[(int)blobIdx].Root
                    : IntPtr.Zero;
                *(IntPtr*)(ptr + off) = root;
            }
        }

        private static bool IsUnityHostType(string fullName)
            => fullName.StartsWith("Unity.", StringComparison.Ordinal)
            || fullName.StartsWith("UnityEngine.", StringComparison.Ordinal)
            || fullName.StartsWith("UnityEditor.", StringComparison.Ordinal);

        private static Frent.Native.ComponentType ResolveNativeType(Type type, byte category)
        {
            if (category == FrentSceneFormat.CategoryChunk)
            {
                Type holder = typeof(ChunkComponentType<>).MakeGenericType(type);
                PropertyInfo prop = holder.GetProperty("Value", BindingFlags.Public | BindingFlags.Static)!;
                return (Frent.Native.ComponentType)prop.GetValue(null)!;
            }
            if (category == FrentSceneFormat.CategoryShared)
            {
                Type holder = typeof(SharedComponentType<>).MakeGenericType(type);
                PropertyInfo prop = holder.GetProperty("Value", BindingFlags.Public | BindingFlags.Static)!;
                return (Frent.Native.ComponentType)prop.GetValue(null)!;
            }
            return Frent.Native.ComponentType.FromType(type);
        }

        private static Dictionary<string, Type> BuildTypeMap()
        {
            var map = new Dictionary<string, Type>(StringComparer.Ordinal);
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = asm.GetTypes(); }
                catch (ReflectionTypeLoadException ex)
                {
                    var list = new List<Type>(ex.Types.Length);
                    for (int i = 0; i < ex.Types.Length; i++)
                        if (ex.Types[i] != null) list.Add(ex.Types[i]!);
                    types = list.ToArray();
                }
                for (int i = 0; i < types.Length; i++)
                {
                    Type t = types[i];
                    if (t.FullName != null && !map.ContainsKey(t.FullName))
                        map[t.FullName] = t;
                }
            }
            return map;
        }
    }
}
