using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Reflection;
using System.Text;

namespace Frent.Native
{
    /// <summary>
    /// The stable identity of a component type for <see cref="WorldSerializer"/>: a name that does not depend on the
    /// registration order, the size, the kind and a layout hash over the field names, byte offsets and field types (found
    /// by reflection). Also lists where <see cref="Entity"/> and <see cref="BlobAssetReference{T}"/> values sit inside one
    /// component (or one buffer element). Computed once per type on the main thread and cached.
    /// </summary>
    internal sealed unsafe class TypeIdentity
    {
        public const int KindEnableable = 1;
        public const int KindBuffer = 2;
        public const int KindTag = 4;
        public const int KindShared = 8;   // format version 2: one value per archetype block
        public const int KindChunk = 16;   // format version 2: one value per chunk

        public ComponentType Type;
        public Type ManagedType = typeof(void);
        public string Name = "";
        public string Assembly = "";
        public int Size;              // component size; buffers: element size; tags: 0
        public int Kind;
        public ulong LayoutHash;
        public int[] EntityOffsets = Array.Empty<int>();   // fields found by reflection plus EntityReferences offsets
        public int[] BlobOffsets = Array.Empty<int>();     // BlobAssetReference<T> fields

        // the identity format version 1 wrote: shared and chunk components were plain tags there (no value stored)
        public int LegacySize;
        public int LegacyKind;
        public ulong LegacyHash;
        public int[] LegacyBlobOffsets = Array.Empty<int>();

        private static readonly object s_lock = new object();
        private static readonly Dictionary<int, TypeIdentity> s_byIndex = new Dictionary<int, TypeIdentity>();
        private static int s_entityRefsVersion = -1;

        /// <summary>The identity of a registered type index (main thread).</summary>
        public static TypeIdentity Get(int typeIndex)
        {
            lock (s_lock)
            {
                if (s_entityRefsVersion != EntityReferences.Version)
                {
                    // EntityReferences registrations changed: entity offsets have to be merged again
                    s_byIndex.Clear();
                    s_entityRefsVersion = EntityReferences.Version;
                }
                if (s_byIndex.TryGetValue(typeIndex, out TypeIdentity? id)) return id;
                id = Compute(typeIndex);
                s_byIndex[typeIndex] = id;
                return id;
            }
        }

        private static TypeIdentity Compute(int typeIndex)
        {
            ComponentType ct = TypeRegistry.Get(typeIndex);
            Type? t = TypeRegistry.GetManagedType(typeIndex);
            if (t == null || !ct.IsValid) throw new ArgumentException("Invalid component type.");
            // SharedComponentKey<T> / ChunkComponentKey<T> name T stored as a shared or chunk component: the layout is T's
            Type data = t;
            if (t.IsGenericType && (t.GetGenericTypeDefinition() == typeof(SharedComponentKey<>) || t.GetGenericTypeDefinition() == typeof(ChunkComponentKey<>)))
                data = t.GetGenericArguments()[0];
            var id = new TypeIdentity { Type = ct, ManagedType = t, Name = StableName(t), Assembly = data.Assembly.GetName().Name ?? "" };
            if (ct.IsEnableable) id.Kind |= KindEnableable;
            if (ct.IsShared || ct.IsChunkComponent)
            {
                id.Kind |= ct.IsShared ? KindShared : KindChunk;
                id.Size = ct.ElementSize;
            }
            else if (ct.IsBuffer)
            {
                id.Kind |= KindBuffer;
                id.Size = ct.BufferElementSize;
            }
            else if (ct.IsTag) id.Kind |= KindTag;
            else id.Size = ct.Size;

            var entity = new List<int>();
            var blob = new List<int>();
            id.LayoutHash = Layout(data, id.Kind, entity, blob, 0);
            if (ct.IsShared || ct.IsChunkComponent)
            {
                // version 1 wrote these as tags of the registered managed type
                var legacyBlob = new List<int>();
                id.LegacyKind = KindTag;
                id.LegacySize = 0;
                id.LegacyHash = Layout(t, KindTag, new List<int>(), legacyBlob, 0);
                legacyBlob.Sort();
                id.LegacyBlobOffsets = legacyBlob.ToArray();
            }
            foreach (int o in EntityReferences.Lookup(typeIndex))
                if (!entity.Contains(o)) entity.Add(o);
            entity.Sort();
            blob.Sort();
            // explicit EntityReferences offsets that overlap a discovered field are dropped (the field wins)
            for (int i = 1; i < entity.Count; i++)
            {
                if (entity[i] < entity[i - 1] + sizeof(Entity))
                {
                    entity.RemoveAt(i);
                    i--;
                }
            }
            id.EntityOffsets = entity.ToArray();
            id.BlobOffsets = blob.ToArray();
            if (!ct.IsShared && !ct.IsChunkComponent)
            {
                id.LegacyKind = id.Kind;
                id.LegacySize = id.Size;
                id.LegacyHash = id.LayoutHash;
                id.LegacyBlobOffsets = id.BlobOffsets;
            }
            return id;
        }

        /// <summary>Namespace-qualified name with generic arguments spelled out by their stable names (no assembly versions).</summary>
        public static string StableName(Type t)
        {
            if (!t.IsGenericType) return t.FullName ?? t.Name;
            var sb = new StringBuilder();
            Type def = t.GetGenericTypeDefinition();
            sb.Append(def.FullName ?? def.Name).Append('[');
            Type[] args = t.GetGenericArguments();
            for (int i = 0; i < args.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(StableName(args[i]));
            }
            return sb.Append(']').ToString();
        }

        // ------------------------------------------------------------------ layout

        private struct Leaf
        {
            public string Path;
            public string TypeDesc;
            public int Offset;
        }

        private sealed class FieldPath
        {
            public FieldInfo[] Fields = Array.Empty<FieldInfo>();
            public string Label = "";
            public string TypeDesc = "";
            public int Role;          // 1 = Entity, 2 = BlobAssetReference root pointer
        }

        /// <summary>
        /// Hashes a canonical description of the type: kind, size, and every leaf field (primitive, enum, pointer) as
        /// path, byte offset and type. Fills the byte offsets of Entity and BlobAssetReference fields.
        /// </summary>
        private static ulong Layout(Type t, int kind, List<int> entity, List<int> blob, int depth)
        {
            var paths = new List<FieldPath>();
            Collect(t, new List<FieldInfo>(), "", paths, 0, 0);
            TypeRegistry.TypeOps ops = TypeRegistry.Ops(t);
            int size = ops.Size;
            var leaves = new List<Leaf>();
            foreach (FieldPath p in paths)
            {
                int offset = -1;
                try { offset = ops.ProbeOffset(p.Fields); }
                catch (Exception) when (p.Role == 0) { offset = -1; } // a field reflection cannot set (function pointer): the layout still hashes its path and type
                catch (Exception ex)
                {
                    // An Entity or blob pointer at an unknown offset would be written as a raw value and come back dangling.
                    throw new NotSupportedException($"Cannot find the byte offset of {t.FullName}.{p.Label} ({(p.Role == 1 ? "an Entity" : "a blob reference")}) " +
                        "through reflection on this runtime. Ahead-of-time compilers (NativeAOT) only keep field accessors for component types used " +
                        "through ComponentType<T>, not for the structs nested inside them: list the nested struct types in an rd.xml " +
                        "(Dynamic=\"Required All\") or root their assembly.", ex);
                }
                leaves.Add(new Leaf { Path = p.Label, TypeDesc = p.TypeDesc, Offset = offset });
                if (offset >= 0 && p.Role == 1) entity.Add(offset);
                if (offset >= 0 && p.Role == 2) blob.Add(offset);
            }
            leaves.Sort((a, b) => a.Offset != b.Offset ? a.Offset.CompareTo(b.Offset) : string.CompareOrdinal(a.Path, b.Path));
            var sb = new StringBuilder();
            sb.Append("k").Append(kind).Append(";s").Append(size).Append(';');
            foreach (Leaf l in leaves)
                sb.Append(l.Path).Append('@').Append(l.Offset).Append(':').Append(l.TypeDesc).Append(';');
            byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
            fixed (byte* b = bytes) return BlobHash.Compute(b, bytes.Length);
        }

        [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Component types keep their fields through the ComponentType<T> annotation; an Entity or blob field that cannot be probed throws.")]
        private static void Collect(Type type, List<FieldInfo> prefix, string label, List<FieldPath> paths, int depth, int role)
        {
            if (depth > 16) return;
            foreach (FieldInfo f in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                Type ft = f.FieldType;
                string name = label.Length == 0 ? f.Name : label + "." + f.Name;
                prefix.Add(f);
                if (ft.IsPrimitive || ft.IsEnum || ft.IsPointer || !ft.IsValueType)
                {
                    string desc = ft.IsEnum ? "enum:" + Enum.GetUnderlyingType(ft).FullName
                        : ft.IsPointer ? "ptr"
                        : !ft.IsValueType ? "fnptr"
                        : ft.FullName ?? ft.Name;
                    int r = role == 2 && ft.IsPointer ? 2 : 0;
                    paths.Add(new FieldPath { Fields = prefix.ToArray(), Label = name, TypeDesc = desc, Role = r });
                }
                else if (ft == typeof(Entity))
                {
                    paths.Add(new FieldPath { Fields = prefix.ToArray(), Label = name, TypeDesc = "entity", Role = 1 });
                }
                else
                {
                    int childRole = 0;
                    if (ft.IsGenericType)
                    {
                        Type def = ft.GetGenericTypeDefinition();
                        if (def == typeof(BlobAssetReference<>)) childRole = 2;
                        // generic arguments (blob root types, blob array element types) belong to the layout
                        var sb = new StringBuilder(name).Append('<');
                        Type[] args = ft.GetGenericArguments();
                        for (int i = 0; i < args.Length; i++)
                        {
                            if (i > 0) sb.Append(',');
                            sb.Append(ArgDesc(args[i], depth));
                        }
                        name = sb.Append('>').ToString();
                    }
                    Collect(ft, prefix, name, paths, depth + 1, childRole);
                }
                prefix.RemoveAt(prefix.Count - 1);
            }
        }

        private static string ArgDesc(Type arg, int depth)
        {
            if (!arg.IsValueType || arg.IsPrimitive || arg.IsEnum || depth > 8) return StableName(arg);
            try
            {
                return StableName(arg) + "#" + Layout(arg, 0, new List<int>(), new List<int>(), depth + 1).ToString("x16");
            }
            catch (Exception)
            {
                return StableName(arg);
            }
        }

        /// <summary>
        /// Which bytes of <paramref name="t"/> belong to a field (1) and which are padding (0); null when the type has no
        /// padding or a field offset cannot be found. Padding bytes hold whatever the compiler left there (struct
        /// promotion stores fields one by one), so values compared or hashed bytewise must have them cleared first.
        /// </summary>
        internal static byte[]? FieldByteMask(Type t, int size)
        {
            if (size <= 0) return null;
            var paths = new List<FieldPath>();
            try
            {
                if (HasFixedBuffer(t, 0)) return null; // reflection sees one element of a fixed buffer, not all of it
                Collect(t, new List<FieldInfo>(), "", paths, 0, 0);
                if (paths.Count == 0) return null;
                TypeRegistry.TypeOps ops = TypeRegistry.Ops(t);
                var mask = new byte[size];
                foreach (FieldPath p in paths)
                {
                    int leaf = LeafSize(p.Fields[p.Fields.Length - 1].FieldType);
                    int offset = ops.ProbeOffset(p.Fields);
                    if (leaf <= 0 || offset < 0 || offset + leaf > size) return null;
                    for (int i = 0; i < leaf; i++) mask[offset + i] = 1;
                }
                foreach (byte b in mask) if (b == 0) return mask;
                return null; // no padding
            }
            catch (Exception)
            {
                return null; // fields not reflectable here: compare all bytes, as before
            }
        }

        [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Component types keep their fields through the ComponentType<T> annotation; when fields are missing the mask is skipped.")]
        private static bool HasFixedBuffer(Type type, int depth)
        {
            if (depth > 16) return true;
            foreach (FieldInfo f in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (f.IsDefined(typeof(System.Runtime.CompilerServices.FixedBufferAttribute), false)) return true;
                Type ft = f.FieldType;
                if (ft.IsValueType && !ft.IsPrimitive && !ft.IsEnum && !ft.IsPointer && HasFixedBuffer(ft, depth + 1)) return true;
            }
            return false;
        }

        private static int LeafSize(Type ft)
        {
            if (ft == typeof(Entity)) return sizeof(Entity);
            if (ft.IsPointer || !ft.IsValueType || ft == typeof(IntPtr) || ft == typeof(UIntPtr)) return IntPtr.Size;
            if (ft.IsEnum) ft = Enum.GetUnderlyingType(ft);
            if (ft == typeof(bool) || ft == typeof(byte) || ft == typeof(sbyte)) return 1;
            if (ft == typeof(char) || ft == typeof(short) || ft == typeof(ushort)) return 2;
            if (ft == typeof(int) || ft == typeof(uint) || ft == typeof(float)) return 4;
            if (ft == typeof(long) || ft == typeof(ulong) || ft == typeof(double)) return 8;
            return -1;
        }

        /// <summary>Byte offset of a leaf field: writes a pattern with no zero byte into it and finds the first changed byte.</summary>
        internal static int ProbeOffset<T>(FieldInfo[] path) where T : unmanaged
        {
            object boxed = default(T);
            SetPath(boxed, path, 0, Pattern(path[path.Length - 1].FieldType));
            T value = (T)boxed;
            byte* p = (byte*)&value;
            for (int o = 0; o < sizeof(T); o++)
                if (p[o] != 0) return o;
            return -1;
        }

        private static object Pattern(Type t)
        {
            if (t == typeof(Entity)) return new Entity(-1, -1);
            if (t.IsPointer) return Pointer.Box((void*)~(nuint)0, t);
            if (t.IsEnum)
            {
                Type u = Enum.GetUnderlyingType(t);
                object v = u == typeof(ulong) ? ulong.MaxValue : u == typeof(uint) ? uint.MaxValue : u == typeof(ushort) ? ushort.MaxValue
                    : u == typeof(byte) ? byte.MaxValue : (object)(-1L);
                return Enum.ToObject(t, v);
            }
            if (t == typeof(bool)) return true;
            if (t == typeof(char)) return (char)0xFFFF;
            if (t == typeof(byte)) return byte.MaxValue;
            if (t == typeof(sbyte)) return (sbyte)-1;
            if (t == typeof(short)) return (short)-1;
            if (t == typeof(ushort)) return ushort.MaxValue;
            if (t == typeof(int)) return -1;
            if (t == typeof(uint)) return uint.MaxValue;
            if (t == typeof(long)) return -1L;
            if (t == typeof(ulong)) return ulong.MaxValue;
            if (t == typeof(float)) return BitConverter.Int32BitsToSingle(0x7F7F7F7F);
            if (t == typeof(double)) return BitConverter.Int64BitsToDouble(0x7F7F7F7F7F7F7F7F);
            if (t == typeof(IntPtr)) return new IntPtr(-1);
            if (t == typeof(UIntPtr)) return new UIntPtr(uint.MaxValue); // ulong.MaxValue overflows on 32-bit; any non-zero low byte finds the offset
            throw new NotSupportedException();
        }

        private static void SetPath(object target, FieldInfo[] path, int i, object value)
        {
            if (i == path.Length - 1)
            {
                path[i].SetValue(target, value);
                return;
            }
            object inner = path[i].GetValue(target)!; // boxed copy of the nested struct
            SetPath(inner, path, i + 1, value);
            path[i].SetValue(target, inner);
        }

        // ------------------------------------------------------------------ resolution

        /// <summary>
        /// Finds the managed type of a stable name: the custom resolver first, then the component types registered so far,
        /// then (non-generic names) the loaded assemblies, the named assembly first. Null when none matches.
        /// </summary>
        [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Registered types and the custom resolver come first; loading by name is a last resort that returns null when trimmed.")]
        public static Type? Resolve(string name, string assembly, Func<string, Type?>? resolver)
        {
            if (resolver != null)
            {
                Type? r = resolver(name);
                if (r != null) return r;
            }
            int n = ComponentType.RegisteredCount;
            for (int i = 1; i <= n; i++)
            {
                Type? t = TypeRegistry.GetManagedType(i);
                if (t != null && !(t.IsGenericType && t.GetGenericTypeDefinition() == typeof(DynamicBuffer<>)) && StableName(t) == name)
                    return t;
            }
            // a shared or chunk component of a plain struct: resolve the struct, then wrap it
            Type? wrapped = ResolveWrapped(name, assembly, resolver, "Frent.Native.SharedComponentKey`1[", typeof(SharedComponentKey<>))
                ?? ResolveWrapped(name, assembly, resolver, "Frent.Native.ChunkComponentKey`1[", typeof(ChunkComponentKey<>));
            if (wrapped != null) return wrapped;
            if (name.IndexOf('[') >= 0) return null; // generic component types must be registered before loading
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            foreach (Assembly a in assemblies)
            {
                if (a.GetName().Name != assembly) continue;
                Type? t = a.GetType(name, false);
                if (t != null) return t;
            }
            foreach (Assembly a in assemblies)
            {
                if (a.IsDynamic) continue;
                Type? t;
                try { t = a.GetType(name, false); }
                catch (Exception) { continue; }
                if (t != null) return t;
            }
            return null;
        }

        [UnconditionalSuppressMessage("Trimming", "IL2055", Justification = "Only reached for keyed types not registered yet; registered ones resolve earlier.")]
        [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Only reached for keyed types not registered yet; registered ones resolve earlier.")]
        private static Type? ResolveWrapped(string name, string assembly, Func<string, Type?>? resolver, string prefix, Type definition)
        {
            if (!name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith("]", StringComparison.Ordinal)) return null;
            Type? inner = Resolve(name.Substring(prefix.Length, name.Length - prefix.Length - 1), assembly, resolver);
            if (inner == null || !inner.IsValueType) return null;
            try { return definition.MakeGenericType(inner); }
            catch (ArgumentException) { return null; } // not unmanaged
        }
    }
}
