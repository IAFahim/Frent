using System;
using System.Diagnostics.CodeAnalysis;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;

namespace Frent.Native
{
    /// <summary>
    /// Tag that marks an entity as a prefab: a template that <see cref="NativeWorld.Instantiate(Entity)"/> copies. Queries
    /// leave entities with this tag out unless they name <see cref="Prefab"/> in one of their type lists or are built with
    /// <see cref="QueryOptions.IncludePrefab"/>. Copies made by <c>Instantiate</c> do not get the tag.
    /// </summary>
    public struct Prefab { }

    /// <summary>
    /// Dynamic buffer element that ties a group of entities to a root entity (put the buffer on the root; by convention its
    /// first element is the root itself). Instantiating the root instantiates every entity of the group, and
    /// <see cref="Entity"/> fields inside the copies that point at members of the source group are redirected to the
    /// matching copies (see <see cref="EntityReferences"/>). Destroying the root destroys every entity of its group.
    /// </summary>
    [InternalBufferCapacity(8)]
    public struct LinkedEntityGroup : IBufferElementData
    {
        /// <summary>A member of the group.</summary>
        public Entity Value;

        /// <summary>Wraps an entity.</summary>
        public LinkedEntityGroup(Entity value) => Value = value;

        /// <summary>Wraps an entity.</summary>
        public static implicit operator LinkedEntityGroup(Entity e) => new LinkedEntityGroup(e);

        /// <summary>Unwraps the entity.</summary>
        public static implicit operator Entity(LinkedEntityGroup g) => g.Value;
    }

    /// <summary>
    /// Declares where <see cref="Entity"/> values sit inside component types, so <see cref="NativeWorld.Instantiate(Entity)"/>
    /// can redirect references between the entities it copies. When a group (or a single entity) is instantiated, every
    /// declared entity field of every copy whose value is one of the source entities is replaced with the copy of that
    /// entity; values that point outside the group are kept.
    /// <para>
    /// Plain components are remapped only after they are registered: <see cref="Register{T}()"/> finds the
    /// <see cref="Entity"/> fields of the type (nested structs included) by reflection, the other overloads
    /// take explicit byte offsets. Buffer element types (<see cref="IBufferElementData"/>) need no registration: their
    /// <see cref="Entity"/> fields are found automatically (so <see cref="LinkedEntityGroup"/> and any
    /// <c>struct Child : IBufferElementData { public Entity Value; }</c> are remapped); registering a buffer element type
    /// replaces the discovered offsets. Main thread / managed code; register before instantiating.
    /// </para>
    /// </summary>
    public static unsafe class EntityReferences
    {
        private static readonly object s_lock = new object();
        private static readonly Dictionary<int, int[]> s_registered = new Dictionary<int, int[]>();
        private static readonly Dictionary<int, int[]> s_resolved = new Dictionary<int, int[]>();

        /// <summary>Bumped by every registration; worlds rebuild their cached instantiate plans when it changes.</summary>
        internal static int Version => Volatile.Read(ref SharedState.Data.EntityRefsVersion);

        /// <summary>Registers every <see cref="Entity"/> field of <typeparamref name="T"/> (found by reflection, nested structs included).</summary>
        public static void Register<T>() where T : unmanaged
            => Store(ComponentType<T>.Value, Discover<T>());

        /// <summary>Registers explicit byte offsets of <see cref="Entity"/> fields inside <typeparamref name="T"/> (or inside one buffer element).</summary>
        public static void Register<T>(params int[] byteOffsets) where T : unmanaged
        {
            if (byteOffsets == null) throw new ArgumentNullException(nameof(byteOffsets));
            Store(ComponentType<T>.Value, (int[])byteOffsets.Clone());
        }

        /// <summary>Registers explicit byte offsets of <see cref="Entity"/> fields inside a component (or one buffer element) of <paramref name="type"/>.</summary>
        public static void Register(ComponentType type, int* byteOffsets, int count)
        {
            if (count < 0 || (count > 0 && byteOffsets == null)) throw new ArgumentException("Invalid offsets.");
            var copy = new int[count];
            for (int i = 0; i < count; i++) copy[i] = byteOffsets[i];
            Store(type, copy);
        }

        /// <summary>The byte offsets of the entity fields that Instantiate remaps for <paramref name="type"/> (empty when none).</summary>
        public static int[] GetOffsets(ComponentType type) => (int[])Lookup(type.TypeIndex).Clone();

        private static void Store(ComponentType type, int[] offsets)
        {
            type = TypeRegistry.Get(type.TypeIndex); // the registry's value carries the kind flags
            if (!type.IsValid) throw new ArgumentException("Invalid component type.", nameof(type));
            int size = type.IsBuffer ? type.BufferElementSize : type.Size;
            Array.Sort(offsets);
            for (int i = 0; i < offsets.Length; i++)
            {
                int o = offsets[i];
                if (o < 0 || o + sizeof(Entity) > size || (o & 3) != 0)
                    throw new ArgumentException($"Entity offset {o} does not fit into {ComponentType.GetManagedType(type.TypeIndex)?.Name} (size {size}) or is not 4-byte aligned.");
                if (i > 0 && o < offsets[i - 1] + sizeof(Entity))
                    throw new ArgumentException("Entity offsets overlap.");
            }
            lock (s_lock)
            {
                s_registered[type.TypeIndex] = offsets;
                s_resolved.Clear();
                Interlocked.Increment(ref SharedState.Data.EntityRefsVersion);
            }
        }

        /// <summary>Writes the offsets of <see cref="Lookup"/> to <paramref name="output"/> (unless null) and returns how many there are.</summary>
        internal static int CopyOffsets(int typeIndex, int* output)
        {
            int count = -1;
            CopyManaged(typeIndex, output, ref count);
            return count >= 0 ? count : SharedState.Data.EntityOffsets(typeIndex, output);
        }

        [BurstDiscard]
        private static void CopyManaged(int typeIndex, int* output, ref int count)
        {
            int[] offsets = Lookup(typeIndex);
            count = offsets.Length;
            if (output == null) return;
            for (int i = 0; i < offsets.Length; i++) output[i] = offsets[i];
        }

        /// <summary>Offsets for a type index: registered ones, else (buffer elements) discovered ones, else none. Cached.</summary>
        internal static int[] Lookup(int typeIndex)
        {
            lock (s_lock)
            {
                if (s_resolved.TryGetValue(typeIndex, out int[]? r)) return r;
                if (!s_registered.TryGetValue(typeIndex, out r))
                {
                    r = Array.Empty<int>();
                    Type? t = TypeRegistry.GetManagedType(typeIndex);
                    if (t != null && (typeof(IBufferElementData).IsAssignableFrom(t) || ImplementsUnityComponent(t)))
                    {
                        r = TypeRegistry.Ops(t).DiscoverEntityOffsets();
                    }
                }
                s_resolved[typeIndex] = r;
                return r;
            }
        }

        // sentinel written into one field at a time; its position in the struct's bytes is the field offset
        private static readonly Entity s_sentinel = new Entity(0x5EAD1234, 0x7A5EBEEF);

        internal static int[] Discover<T>() where T : unmanaged
        {
            var paths = new List<FieldInfo[]>();
            Collect(typeof(T), new List<FieldInfo>(), paths, 0);
            var result = new List<int>();
            foreach (FieldInfo[] path in paths)
            {
                object boxed = default(T);
                SetPath(boxed, path, 0, s_sentinel);
                T value = (T)boxed;
                byte* p = (byte*)&value;
                for (int o = 0; o + sizeof(Entity) <= sizeof(T); o++)
                {
                    if (*(Entity*)(p + o) == s_sentinel)
                    {
                        result.Add(o);
                        break;
                    }
                }
            }
            result.Sort();
            return result.ToArray();
        }

        [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Component types keep their fields through the ComponentType<T> annotation; nested structs need rd.xml on NativeAOT (documented).")]
        private static void Collect(Type type, List<FieldInfo> prefix, List<FieldInfo[]> paths, int depth)
        {
            if (depth > 16) return;
            foreach (FieldInfo f in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                Type ft = f.FieldType;
                if (ft == typeof(Entity) || ft.FullName == "Unity.Entities.Entity")
                {
                    prefix.Add(f);
                    paths.Add(prefix.ToArray());
                    prefix.RemoveAt(prefix.Count - 1);
                }
                else if (ft.IsValueType && !ft.IsPrimitive && !ft.IsEnum && !ft.IsPointer)
                {
                    prefix.Add(f);
                    Collect(ft, prefix, paths, depth + 1);
                    prefix.RemoveAt(prefix.Count - 1);
                }
            }
        }

        internal static Func<int, int, object>? BoxUnityEntity;
        internal static Type? UnityComponentInterface;

        private static bool ImplementsUnityComponent(Type t)
            => UnityComponentInterface != null && UnityComponentInterface.IsAssignableFrom(t);

        private static void SetPath(object target, FieldInfo[] path, int i, object value)
        {
            if (i == path.Length - 1)
            {
                if (path[i].FieldType == typeof(Entity))
                    path[i].SetValue(target, value);
                else if (BoxUnityEntity != null && value is Entity e)
                    path[i].SetValue(target, BoxUnityEntity(e.Index, e.Version));
                else
                    throw new InvalidOperationException($"Cannot discover entity offset for {path[i].FieldType.FullName}.");
                return;
            }
            object inner = path[i].GetValue(target)!; // boxed copy of the nested struct
            SetPath(inner, path, i + 1, value);
            path[i].SetValue(target, inner);
        }
    }

    public unsafe partial struct NativeWorld
    {
        /// <summary>
        /// Creates a copy of <paramref name="prefab"/> with every component, enabled bit and dynamic buffer (heap-spilled
        /// buffers get their own copy). The copy does not get the <see cref="Prefab"/> tag. When the source has a
        /// <see cref="LinkedEntityGroup"/> buffer the whole group is copied and the returned entity is the root's copy;
        /// entity fields that point inside the group are redirected to the copies (see <see cref="EntityReferences"/>).
        /// A reference to the source itself is redirected to the copy too. Main thread.
        /// </summary>
        public readonly Entity Instantiate(Entity prefab) => PrefabOps.Instantiate(_data, prefab);

        /// <summary>
        /// Creates <paramref name="count"/> copies of <paramref name="prefab"/> (see <see cref="Instantiate(Entity)"/>),
        /// writing the handles of the root copies to <paramref name="output"/> (may be null). The copies fill whole chunk
        /// ranges: one block copy per column per chunk. Main thread.
        /// </summary>
        public readonly void Instantiate(Entity prefab, Entity* output, int count) => PrefabOps.Instantiate(_data, prefab, output, count);

        /// <summary>Creates <paramref name="count"/> copies of <paramref name="prefab"/> and discards the handles.</summary>
        public readonly void Instantiate(Entity prefab, int count) => PrefabOps.Instantiate(_data, prefab, null, count);

        /// <summary>Creates one copy of <paramref name="prefab"/> per element of <paramref name="output"/> (main-thread convenience).</summary>
        public readonly void Instantiate(Entity prefab, Span<Entity> output)
        {
            fixed (Entity* p = output)
                PrefabOps.Instantiate(_data, prefab, p, output.Length);
        }
    }
}
