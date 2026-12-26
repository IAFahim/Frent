using System;
using System.IO;

namespace Frent.Native
{
    /// <summary>Why <see cref="WorldSerializer.TryRead(NativeWorld, ref NativeByteReader, out WorldReadResult, out WorldReadFailure, WorldReadOptions?)"/> rejected its input.</summary>
    public enum WorldReadError
    {
        /// <summary>No error.</summary>
        None = 0,
        /// <summary>The data does not start with the world magic number or its header is malformed.</summary>
        InvalidHeader,
        /// <summary>The data was written by a format version this build cannot read.</summary>
        UnsupportedVersion,
        /// <summary>The data was written on a machine with the other byte order.</summary>
        ByteOrderMismatch,
        /// <summary>The data ends before the length its header announces.</summary>
        Truncated,
        /// <summary>The stored checksum does not match the data.</summary>
        ChecksumMismatch,
        /// <summary>A count, length, offset, entity id or blob reference is out of range or inconsistent.</summary>
        CorruptData,
        /// <summary>A component type of the data does not exist in this process (see <see cref="WorldReadFailure.TypeName"/>).</summary>
        MissingType,
        /// <summary>A component type exists but its size, kind or field layout differs (see <see cref="WorldReadFailure.TypeName"/>).</summary>
        TypeChanged,
        /// <summary>A blob asset is malformed (lengths or content hash).</summary>
        InvalidBlob,
    }

    /// <summary>Details of a rejected load: the error, the stable name of the component type involved (if any) and a message.</summary>
    public struct WorldReadFailure
    {
        /// <summary>The error.</summary>
        public WorldReadError Error;

        /// <summary>Stable name of the missing or changed component type (null for other errors).</summary>
        public string? TypeName;

        /// <summary>The constant message for <see cref="Error"/>.</summary>
        public readonly string Message => WorldSerializer.MessageOf(Error);

        /// <inheritdoc/>
        public override readonly string ToString() => TypeName == null ? Message : Message + " (" + TypeName + ")";
    }

    /// <summary>Thrown by <see cref="WorldSerializer"/> reads. The message is constant per <see cref="Error"/>; <see cref="TypeName"/> names the type involved.</summary>
    public sealed class WorldSerializationException : IOException
    {
        /// <summary>The error.</summary>
        public WorldReadError Error { get; }

        /// <summary>Stable name of the missing or changed component type (null for other errors).</summary>
        public string? TypeName { get; }

        /// <summary>Creates the exception.</summary>
        public WorldSerializationException(WorldReadError error, string? typeName)
            : base(WorldSerializer.MessageOf(error))
        {
            Error = error;
            TypeName = typeName;
        }
    }

    /// <summary>Options of <see cref="WorldSerializer"/> writes.</summary>
    public sealed class WorldWriteOptions
    {
        /// <summary>Store a 64-bit checksum of the data in the header (default true). Reads verify it unless told not to.</summary>
        public bool Checksum { get; set; } = true;
    }

    /// <summary>Options of <see cref="WorldSerializer"/> reads.</summary>
    public sealed unsafe class WorldReadOptions
    {
        /// <summary>
        /// Maps a stored stable type name (namespace-qualified, generic arguments in brackets) to a managed type, before the
        /// default lookup (types registered so far, then the loaded assemblies). Use it for renamed or moved types; the
        /// layout must still match.
        /// </summary>
        public Func<string, Type?>? TypeResolver { get; set; }

        /// <summary>Verify the checksum when the data has one (default true).</summary>
        public bool VerifyChecksum { get; set; } = true;

        /// <summary>Return the loaded entities, in the stored order, in <see cref="WorldReadResult.Entities"/>.</summary>
        public bool CollectEntities { get; set; }

        /// <summary>
        /// An existing blob set to load into: blobs whose contents it already holds are shared, new ones are added to it.
        /// When not created, the read makes a new set with the world's allocator (<see cref="WorldReadResult.Blobs"/>).
        /// </summary>
        public LoadedBlobAssets Blobs { get; set; }

        internal ComponentType ExtraType;
        internal byte[]? ExtraValue;

        /// <summary>
        /// Adds <paramref name="value"/> as component <typeparamref name="T"/> to every loaded entity (it overwrites the
        /// stored value when the entity already has <typeparamref name="T"/>). A "scene section" marker: a per-section tag
        /// lets <c>DestroyEntities(query)</c> unload exactly the entities of one load. Not for buffer types.
        /// </summary>
        public WorldReadOptions AddToEachEntity<T>(in T value) where T : unmanaged
        {
            ComponentType ct = ComponentType<T>.Value;
            if (ct.IsBuffer) throw new ArgumentException("A buffer type cannot be added to each loaded entity.");
            var bytes = new byte[ct.ElementSize]; // a shared component's value size (its Size is 0)
            fixed (T* v = &value)
            fixed (byte* b = bytes)
                Mem.Copy(b, v, ct.ElementSize);
            ExtraType = ct;
            ExtraValue = bytes;
            return this;
        }
    }

    /// <summary>What a <see cref="WorldSerializer"/> read loaded.</summary>
    public struct WorldReadResult
    {
        /// <summary>Number of entities created.</summary>
        public int EntityCount;

        /// <summary>Number of stored archetypes (groups of entities with the same component types).</summary>
        public int ArchetypeCount;

        /// <summary>Number of stored blob assets; <see cref="NewBlobCount"/> of them were not already in the blob set.</summary>
        public int BlobCount;

        /// <summary>Number of blobs added to <see cref="Blobs"/> by this read.</summary>
        public int NewBlobCount;

        /// <summary>
        /// The set that owns the blobs the loaded components point to (the options' set, or a new one). Not created when
        /// the data holds no blob and none was passed in. The caller disposes it after the entities that use it are gone.
        /// </summary>
        public LoadedBlobAssets Blobs;

        /// <summary>The created entities in stored order when <see cref="WorldReadOptions.CollectEntities"/> is set, else null.</summary>
        public Entity[]? Entities;
    }

    /// <summary>
    /// Saves and loads the entities of a <see cref="NativeWorld"/> as a versioned binary stream, like a subscene or a save
    /// game. Main thread only (it uses reflection for type identities); it adds no managed state to the world.
    /// <para>
    /// The stream holds a type table (stable name, size, kind and a layout hash computed from field names, offsets and
    /// types, so the reading process may have registered its types in another order), the blob assets referenced by
    /// components (each distinct blob once), and per archetype the entity ids followed by every column as one block (raw
    /// copies of the chunk rows), dynamic buffers (lengths, then the elements) and enabled bits. Loading creates fresh
    /// entities, in an empty or a live world, and rewrites every <see cref="Entity"/> field of the loaded components and
    /// buffer elements (found by reflection, plus <see cref="EntityReferences"/> offsets): a reference to a stored entity
    /// becomes the new entity, any other non-null reference becomes <see cref="Entity.Null"/>.
    /// <see cref="Prefab"/> and <see cref="LinkedEntityGroup"/> are ordinary types here, so prefabs and groups survive a
    /// round trip. Loads validate everything before they touch the world: a rejected stream changes nothing.
    /// </para>
    /// </summary>
    public static unsafe class WorldSerializer
    {
        /// <summary>First four bytes of a serialized world ("FNWD").</summary>
        public const uint Magic = 0x44574E46;

        /// <summary>Format version written by this build.</summary>
        public const int FormatVersion = 2;

        // ------------------------------------------------------------------ write

        /// <summary>Appends every entity of <paramref name="world"/> (prefabs included) to <paramref name="writer"/>.</summary>
        public static void Write(NativeWorld world, NativeByteWriter writer, WorldWriteOptions? options = null)
        {
            Check(world, writer);
            SerializeOps.Write(world._data, null, writer, options?.Checksum ?? true);
        }

        /// <summary>
        /// Appends the entities that match <paramref name="query"/> (its enabled-state filter included; prefabs only when
        /// the query includes them). References to entities that are not saved load as <see cref="Entity.Null"/>.
        /// </summary>
        public static void Write(NativeWorld world, NativeQuery query, NativeByteWriter writer, WorldWriteOptions? options = null)
        {
            Check(world, writer);
            if (query._query == null || query._world != world._data) throw new ArgumentException("The query does not belong to this world.", nameof(query));
            SerializeOps.Write(world._data, query._query, writer, options?.Checksum ?? true);
        }

        /// <summary>Every entity of the world as a managed array.</summary>
        public static byte[] WriteToArray(NativeWorld world, WorldWriteOptions? options = null)
        {
            var writer = NativeByteWriter.Create(64 * 1024, world.IsCreated ? world.Allocator : NativeAllocator.Default);
            try
            {
                Write(world, writer, options);
                return writer.ToArray();
            }
            finally { writer.Dispose(); }
        }

        /// <summary>The entities matching <paramref name="query"/> as a managed array.</summary>
        public static byte[] WriteToArray(NativeWorld world, NativeQuery query, WorldWriteOptions? options = null)
        {
            var writer = NativeByteWriter.Create(64 * 1024, world.IsCreated ? world.Allocator : NativeAllocator.Default);
            try
            {
                Write(world, query, writer, options);
                return writer.ToArray();
            }
            finally { writer.Dispose(); }
        }

        /// <summary>Writes every entity of the world to <paramref name="stream"/>.</summary>
        public static void Write(NativeWorld world, Stream stream, WorldWriteOptions? options = null)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            var writer = NativeByteWriter.Create(64 * 1024, world.IsCreated ? world.Allocator : NativeAllocator.Default);
            try
            {
                Write(world, writer, options);
                writer.CopyTo(stream);
            }
            finally { writer.Dispose(); }
        }

        /// <summary>Writes the entities matching <paramref name="query"/> to <paramref name="stream"/>.</summary>
        public static void Write(NativeWorld world, NativeQuery query, Stream stream, WorldWriteOptions? options = null)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            var writer = NativeByteWriter.Create(64 * 1024, world.IsCreated ? world.Allocator : NativeAllocator.Default);
            try
            {
                Write(world, query, writer, options);
                writer.CopyTo(stream);
            }
            finally { writer.Dispose(); }
        }

        private static void Check(NativeWorld world, NativeByteWriter writer)
        {
            if (!world.IsCreated) throw new ArgumentException("The world is not created.", nameof(world));
            if (!writer.IsCreated) throw new ArgumentException("The writer is not created.", nameof(writer));
        }

        // ------------------------------------------------------------------ read

        /// <summary>
        /// Loads one serialized world from the reader's position into <paramref name="world"/> (empty or live) and advances
        /// the reader past it. Throws <see cref="WorldSerializationException"/> (constant message, the type in
        /// <see cref="WorldSerializationException.TypeName"/>) when the data is rejected; the world is then unchanged.
        /// </summary>
        public static WorldReadResult Read(NativeWorld world, ref NativeByteReader reader, WorldReadOptions? options = null)
        {
            if (!world.IsCreated) throw new ArgumentException("The world is not created.", nameof(world));
            if (!SerializeOps.Read(world._data, ref reader, options, out WorldReadResult result, out WorldReadFailure failure))
                throw new WorldSerializationException(failure.Error, failure.TypeName);
            return result;
        }

        /// <summary>Loads a serialized world from <paramref name="length"/> bytes at <paramref name="data"/>.</summary>
        public static WorldReadResult Read(NativeWorld world, byte* data, long length, WorldReadOptions? options = null)
        {
            var reader = new NativeByteReader(data, length);
            return Read(world, ref reader, options);
        }

        /// <summary>Loads a serialized world from a managed array.</summary>
        public static WorldReadResult Read(NativeWorld world, byte[] data, WorldReadOptions? options = null)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            fixed (byte* p = data)
            {
                var reader = new NativeByteReader(p, data.Length);
                return Read(world, ref reader, options);
            }
        }

        /// <summary>Loads one serialized world from the stream's current position (reads exactly its length).</summary>
        public static WorldReadResult Read(NativeWorld world, Stream stream, WorldReadOptions? options = null)
        {
            if (!TryRead(world, stream, out WorldReadResult result, out WorldReadFailure failure, options))
                throw new WorldSerializationException(failure.Error, failure.TypeName);
            return result;
        }

        /// <summary>
        /// Like <see cref="Read(NativeWorld, ref NativeByteReader, WorldReadOptions?)"/> but returns false and reports the
        /// error and the missing or changed type instead of throwing. On failure the world and the reader are unchanged.
        /// </summary>
        public static bool TryRead(NativeWorld world, ref NativeByteReader reader, out WorldReadResult result, out WorldReadFailure failure, WorldReadOptions? options = null)
        {
            if (!world.IsCreated) throw new ArgumentException("The world is not created.", nameof(world));
            return SerializeOps.Read(world._data, ref reader, options, out result, out failure);
        }

        /// <summary>Like <see cref="TryRead(NativeWorld, ref NativeByteReader, out WorldReadResult, out WorldReadFailure, WorldReadOptions?)"/> over a managed array.</summary>
        public static bool TryRead(NativeWorld world, byte[] data, out WorldReadResult result, out WorldReadFailure failure, WorldReadOptions? options = null)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            fixed (byte* p = data)
            {
                var reader = new NativeByteReader(p, data.Length);
                return TryRead(world, ref reader, out result, out failure, options);
            }
        }

        /// <summary>Like <see cref="Read(NativeWorld, Stream, WorldReadOptions?)"/> but reports errors instead of throwing.</summary>
        public static bool TryRead(NativeWorld world, Stream stream, out WorldReadResult result, out WorldReadFailure failure, WorldReadOptions? options = null)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            if (!world.IsCreated) throw new ArgumentException("The world is not created.", nameof(world));
            result = default;
            failure = default;
            var header = new byte[SerializeOps.HeaderSize];
            int got = ReadFully(stream, header, 0, header.Length);
            long total;
            fixed (byte* h = header)
            {
                var hr = new NativeByteReader(h, got);
                WorldReadError e = SerializeOps.PeekLength(ref hr, out total);
                if (e != WorldReadError.None)
                {
                    failure.Error = e;
                    return false;
                }
            }
            var writer = NativeByteWriter.Create(total, world.Allocator);
            try
            {
                byte* dst = writer.Allocate(total);
                fixed (byte* h = header) Mem.Copy(dst, h, header.Length);
                long done = header.Length;
                done += ReadPayload(stream, dst + done, total - done);
                if (done < total)
                {
                    failure.Error = WorldReadError.Truncated;
                    return false;
                }
                var reader = new NativeByteReader(writer.GetUnsafePtr(), total);
                return SerializeOps.Read(world._data, ref reader, options, out result, out failure);
            }
            finally { writer.Dispose(); }
        }

        private static long ReadPayload(Stream stream, byte* destination, long count)
        {
            const int maxRead = 1 << 20;
            var type = stream.GetType();
            if (type == typeof(MemoryStream) || type == typeof(FileStream) || type == typeof(UnmanagedMemoryStream))
            {
                long read = 0;
                while (read < count)
                {
                    int n = stream.Read(new Span<byte>(destination + read, (int)Math.Min(maxRead, count - read)));
                    if (n <= 0) break;
                    read += n;
                }
                return read;
            }

            var buffer = new byte[(int)Math.Min(count + SerializeOps.HeaderSize, maxRead)];
            long copied = 0;
            while (copied < count)
            {
                int n = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, count - copied));
                if (n <= 0) break;
                fixed (byte* b = buffer) Mem.Copy(destination + copied, b, n);
                copied += n;
            }
            return copied;
        }

        private static int ReadFully(Stream s, byte[] buffer, int offset, int count)
        {
            int done = 0;
            while (done < count)
            {
                int n = s.Read(buffer, offset + done, count - done);
                if (n <= 0) break;
                done += n;
            }
            return done;
        }

        /// <summary>The constant message of an error.</summary>
        public static string MessageOf(WorldReadError error)
        {
            switch (error)
            {
                case WorldReadError.None: return "No error.";
                case WorldReadError.InvalidHeader: return "World data: not a serialized Frent.Native world (bad magic or header).";
                case WorldReadError.UnsupportedVersion: return "World data: unsupported format version.";
                case WorldReadError.ByteOrderMismatch: return "World data: written with the other byte order.";
                case WorldReadError.Truncated: return "World data: the data ends early.";
                case WorldReadError.ChecksumMismatch: return "World data: checksum mismatch (the data is damaged).";
                case WorldReadError.CorruptData: return "World data: inconsistent or out-of-range content.";
                case WorldReadError.MissingType: return "World data: a component type does not exist in this process.";
                case WorldReadError.TypeChanged: return "World data: a component type has a different size, kind or layout in this process.";
                case WorldReadError.InvalidBlob: return "World data: a blob asset is damaged.";
                default: return "World data: unknown error.";
            }
        }
    }
}
