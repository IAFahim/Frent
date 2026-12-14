using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;

namespace Frent.Native
{
    /// <summary>
    /// A registered component type: a dense global index plus its size and alignment. It is a plain value, so it can be
    /// captured on the main thread and carried into jobs (jobs must never read <see cref="ComponentType{T}"/>).
    /// </summary>
    public readonly struct ComponentType : IEquatable<ComponentType>
    {
        /// <summary>Global dense index, starting at 1. 0 means invalid.</summary>
        public readonly int TypeIndex;

        /// <summary>Size in bytes in a chunk. 0 for tag (empty) components.</summary>
        public readonly int Size;

        /// <summary>Alignment in bytes (1 for tags).</summary>
        public readonly int Alignment;

        /// <summary>Kind flags (low 8 bits, <see cref="FlagEnableable"/>, <see cref="FlagBuffer"/>, <see cref="FlagCleanup"/>) and the buffer element size (high 24 bits).</summary>
        private readonly int _info;

        internal const int FlagEnableable = 1;
        internal const int FlagBuffer = 2;
        internal const int FlagShared = 4;
        internal const int FlagChunk = 8;
        internal const int FlagCleanup = 16;

        internal ComponentType(int typeIndex, int size, int alignment)
        {
            TypeIndex = typeIndex;
            Size = size;
            Alignment = alignment;
            _info = 0;
        }

        internal ComponentType(int typeIndex, int size, int alignment, int info)
        {
            TypeIndex = typeIndex;
            Size = size;
            Alignment = alignment;
            _info = info;
        }

        internal int Info => _info;

        /// <summary>
        /// True when the type implements <see cref="IEnableableComponent"/>: each entity can switch it on and off without a
        /// structural change, and queries skip entities whose instance is off.
        /// </summary>
        public bool IsEnableable => (_info & FlagEnableable) != 0;

        /// <summary>
        /// True for a dynamic buffer (the element type implements <see cref="IBufferElementData"/>). Its chunk column holds a
        /// 16-byte header plus the inline elements; <see cref="Size"/> is that column size.
        /// </summary>
        public bool IsBuffer => (_info & FlagBuffer) != 0;

        /// <summary>
        /// True when the type implements <see cref="ICleanupComponent"/> (for a buffer: its element type does): a destroyed
        /// entity that holds it keeps it and stays alive until it is removed.
        /// </summary>
        public bool IsCleanup => (_info & FlagCleanup) != 0;

        /// <summary>Size of one buffer element in bytes (0 when not a buffer).</summary>
        public int BufferElementSize => (int)((uint)_info >> 8);

        /// <summary>Number of elements stored inside the chunk before the buffer moves to the heap (0 when not a buffer).</summary>
        public int BufferInlineCapacity => IsBuffer ? (Size - BufferHeader.Size) / BufferElementSize : 0;

        /// <summary>
        /// True for a shared component (the struct implements <see cref="ISharedComponentData"/>, or it was registered through
        /// <see cref="SharedComponentType{T}"/>): entities with equal values share chunks, the value is stored once per world,
        /// and queries can filter by value. It takes no per-entity column (<see cref="Size"/> is 0).
        /// </summary>
        public bool IsShared => (_info & FlagShared) != 0;

        /// <summary>
        /// True for a chunk component (registered through <see cref="ChunkComponentType{T}"/>): one value per chunk, stored in
        /// the chunk itself. It takes no per-entity column (<see cref="Size"/> is 0).
        /// </summary>
        public bool IsChunkComponent => (_info & FlagChunk) != 0;

        /// <summary>The storage kind of this type.</summary>
        public ComponentKind Kind => (_info & FlagShared) != 0 ? ComponentKind.Shared
            : (_info & FlagChunk) != 0 ? ComponentKind.Chunk
            : (_info & FlagBuffer) != 0 ? ComponentKind.Buffer
            : ComponentKind.Component;

        /// <summary>
        /// Size of one value of the underlying struct: the value size of a shared or chunk component, the element size of a
        /// buffer, and <see cref="Size"/> for a regular component.
        /// </summary>
        public int ElementSize => (_info & (FlagShared | FlagChunk | FlagBuffer)) != 0 ? (int)((uint)_info >> 8) : Size;

        /// <summary>True for tag components (and shared and chunk components): no per-entity chunk space.</summary>
        public bool IsTag => Size == 0;

        /// <summary>True when this refers to a registered type (TypeIndex &gt; 0).</summary>
        public bool IsValid => TypeIndex > 0;

        /// <summary>The invalid component type (index 0).</summary>
        public static ComponentType Invalid => default;

        /// <summary>
        /// Registers (or returns the existing registration of) <paramref name="type"/>, which must be an unmanaged value type.
        /// Main thread / managed code only. Thread-safe.
        /// </summary>
        public static ComponentType FromType(Type type) => TypeRegistry.Register(type);

        /// <summary>Returns the managed <see cref="Type"/> a type index was registered for (diagnostics only).</summary>
        public static Type? GetManagedType(int typeIndex) => TypeRegistry.GetManagedType(typeIndex);

        /// <summary>Number of component types registered so far (the largest valid type index).</summary>
        public static int RegisteredCount => TypeRegistry.Count;

        /// <inheritdoc/>
        public bool Equals(ComponentType other) => TypeIndex == other.TypeIndex;

        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is ComponentType c && Equals(c);

        /// <inheritdoc/>
        public override int GetHashCode() => TypeIndex;

        /// <summary>Equality by type index.</summary>
        public static bool operator ==(ComponentType a, ComponentType b) => a.TypeIndex == b.TypeIndex;

        /// <summary>Inequality by type index.</summary>
        public static bool operator !=(ComponentType a, ComponentType b) => a.TypeIndex != b.TypeIndex;

        /// <inheritdoc/>
        public override string ToString() => $"ComponentType({TypeIndex}: {GetManagedType(TypeIndex)?.Name ?? "?"}, size {Size}{(IsEnableable ? ", enableable" : "")}{(IsBuffer ? ", buffer" : "")}{(IsShared ? ", shared" : "")}{(IsChunkComponent ? ", chunk" : "")}{(IsCleanup ? ", cleanup" : "")})";
    }

    /// <summary>
    /// Marks a component type as enableable: every entity holds an enabled bit for it (one bit per row in the chunk), which
    /// <see cref="NativeWorld.SetComponentEnabled{T}(Entity, bool)"/>, <see cref="ComponentLookup{T}.SetComponentEnabled"/>
    /// and <see cref="EntityCommandBuffer.SetComponentEnabled{T}(Entity, bool)"/> flip without moving the entity. Queries
    /// treat a disabled component as absent unless built with <see cref="QueryOptions.IgnoreEnabledState"/>. A component
    /// starts enabled when added. Works for data components, tags and buffers.
    /// </summary>
    public interface IEnableableComponent { }

    /// <summary>
    /// Marks an unmanaged struct as the element type of a dynamic buffer component: each entity holds a variable-length list
    /// of elements, inline in the chunk up to <see cref="InternalBufferCapacityAttribute"/> elements (default 128 bytes worth)
    /// and on the world allocator's heap beyond that. Access it with <see cref="DynamicBuffer{T}"/>.
    /// </summary>
    public interface IBufferElementData { }

    /// <summary>
    /// Marks an unmanaged struct as a shared component: <see cref="ComponentType{T}"/> registers it as shared. Entities with
    /// equal values (compared bytewise) are grouped into the same chunks, the value is stored once per world, and a query
    /// can be filtered by value so it skips every chunk with another value. Any struct can also be used as a shared
    /// component without this marker through <see cref="SharedComponentType{T}"/>.
    /// </summary>
    public interface ISharedComponentData { }

    /// <summary>The storage kind of a component type.</summary>
    public enum ComponentKind : byte
    {
        /// <summary>A regular per-entity component (or a tag when empty).</summary>
        Component = 0,
        /// <summary>A shared component: entities are grouped into chunks by its value.</summary>
        Shared = 1,
        /// <summary>A chunk component: one value per chunk.</summary>
        Chunk = 2,
        /// <summary>A dynamic buffer of elements per entity.</summary>
        Buffer = 3,
    }

    /// <summary>Number of buffer elements stored inline in the chunk (default: 128 bytes / element size). 0 = always on the heap.</summary>
    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class InternalBufferCapacityAttribute : Attribute
    {
        /// <summary>Inline element count.</summary>
        public int Capacity { get; }

        /// <summary>Sets the inline element count.</summary>
        public InternalBufferCapacityAttribute(int capacity) => Capacity = capacity;
    }

    /// <summary>
    /// Static per-type cache of a component's <see cref="ComponentType"/>. Registers the type on first use (thread-safe).
    /// Main thread / managed code only: Burst jobs must use a <see cref="ComponentType"/> value captured beforehand.
    /// </summary>
    public static class ComponentType<T> where T : unmanaged
    {
        private static readonly ComponentType s_value = TypeRegistry.Register(typeof(T));

        /// <summary>The registered component type for <typeparamref name="T"/>.</summary>
        public static ComponentType Value => s_value;
    }

    /// <summary>
    /// Static cache of <typeparamref name="T"/> registered as a <b>shared</b> component (the same registration as
    /// <see cref="ComponentType{T}"/> when <typeparamref name="T"/> implements <see cref="ISharedComponentData"/>; otherwise a
    /// separate type index, so the struct can also be used as a regular component). Main thread only.
    /// </summary>
    public static class SharedComponentType<T> where T : unmanaged
    {
        private static readonly ComponentType s_value = typeof(ISharedComponentData).IsAssignableFrom(typeof(T))
            ? ComponentType<T>.Value
            : TypeRegistry.Register(typeof(SharedComponentKey<T>));

        /// <summary>The registered shared component type for <typeparamref name="T"/>.</summary>
        public static ComponentType Value => s_value;
    }

    /// <summary>
    /// Static cache of <typeparamref name="T"/> registered as a <b>chunk</b> component: one value per chunk, shared by every
    /// entity in the chunk. A separate type index from <see cref="ComponentType{T}"/>, so one struct can be both a regular and
    /// a chunk component. Main thread only.
    /// </summary>
    public static class ChunkComponentType<T> where T : unmanaged
    {
        private static readonly ComponentType s_value = TypeRegistry.Register(typeof(ChunkComponentKey<T>));

        /// <summary>The registered chunk component type for <typeparamref name="T"/>.</summary>
        public static ComponentType Value => s_value;
    }

    /// <summary>Registry key naming "<typeparamref name="T"/> as a shared component". Never instantiated.</summary>
    internal struct SharedComponentKey<T> where T : unmanaged { }

    /// <summary>Registry key naming "<typeparamref name="T"/> as a chunk component". Never instantiated.</summary>
    internal struct ChunkComponentKey<T> where T : unmanaged { }

    internal static unsafe class TypeRegistry
    {
        private static readonly object s_lock = new object();
        private static readonly Dictionary<Type, ComponentType> s_byType = new Dictionary<Type, ComponentType>();
        private static readonly List<Type> s_types = new List<Type> { typeof(void) };
        private static readonly List<int> s_infos = new List<int> { 0 };
        private static int s_count;

        public static int Count => Volatile.Read(ref s_count);

        public static Type? GetManagedType(int index)
        {
            lock (s_lock)
                return index > 0 && index < s_types.Count ? s_types[index] : null;
        }

        /// <summary>Kind flags and buffer element size of a registered type (0 for unknown indices). Main thread / managed.</summary>
        public static int GetInfo(int index)
        {
            lock (s_lock)
                return index > 0 && index < s_infos.Count ? s_infos[index] : 0;
        }

        /// <summary>The registered <see cref="ComponentType"/> of an index (invalid when unknown).</summary>
        public static ComponentType Get(int index)
        {
            lock (s_lock)
                return index > 0 && index < s_types.Count ? s_byType[s_types[index]] : default;
        }

        public static ComponentType Register(Type type)
        {
            lock (s_lock)
            {
                if (s_byType.TryGetValue(type, out var existing))
                    return existing;

                // DynamicBuffer<E> names the buffer component of element type E
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(DynamicBuffer<>))
                {
                    Type element = type.GetGenericArguments()[0];
                    if (!typeof(IBufferElementData).IsAssignableFrom(element))
                        throw new ArgumentException($"{element} does not implement IBufferElementData, so DynamicBuffer<{element.Name}> is not a component.", nameof(type));
                    ComponentType bt = Register(element);
                    s_byType.Add(type, bt);
                    return bt;
                }

                if (!type.IsValueType || type.IsGenericTypeDefinition)
                    throw new ArgumentException($"{type} is not a value type and cannot be a native component.", nameof(type));

                // SharedComponentKey<T> / ChunkComponentKey<T> name T stored as a shared or chunk component
                Type dataType = type;
                int kindFlag = 0;
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(SharedComponentKey<>)) { dataType = type.GetGenericArguments()[0]; kindFlag = ComponentType.FlagShared; }
                else if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ChunkComponentKey<>)) { dataType = type.GetGenericArguments()[0]; kindFlag = ComponentType.FlagChunk; }
                else if (typeof(ISharedComponentData).IsAssignableFrom(type)) kindFlag = ComponentType.FlagShared;
                if (kindFlag != 0 && (typeof(IBufferElementData).IsAssignableFrom(dataType) || typeof(IEnableableComponent).IsAssignableFrom(dataType)))
                    throw new ArgumentException($"{dataType} cannot be a shared or chunk component and also a buffer element or enableable.", nameof(type));

                var helper = typeof(SizeHelper<>).MakeGenericType(dataType);
                int size, align;
                try
                {
                    size = (int)helper.GetField(nameof(SizeHelper<int>.Size))!.GetValue(null)!;
                    align = (int)helper.GetField(nameof(SizeHelper<int>.Align))!.GetValue(null)!;
                    if ((bool)helper.GetField(nameof(SizeHelper<int>.HasReferences))!.GetValue(null)!)
                        throw new ArgumentException("has references");
                }
                catch (Exception ex) when (ex is ArgumentException || ex is TargetInvocationException || ex is TypeLoadException)
                {
                    throw new ArgumentException($"{type} is not an unmanaged type and cannot be a native component.", nameof(type), ex);
                }

                bool empty = IsEmptyStruct(dataType);
                if (empty)
                {
                    size = 0;
                    align = 1;
                }

                if (align < 1) align = 1;
                if (align > 64) align = 64;

                int info = 0;
                if (typeof(IEnableableComponent).IsAssignableFrom(type)) info |= ComponentType.FlagEnableable;
                if (typeof(ICleanupComponent).IsAssignableFrom(type)) info |= ComponentType.FlagCleanup;
                if (typeof(IBufferElementData).IsAssignableFrom(type))
                {
                    if (empty) throw new ArgumentException($"{type} is an empty struct and cannot be a buffer element.", nameof(type));
                    if (size > (1 << 23) - 1) throw new ArgumentException($"{type} is too large to be a buffer element.", nameof(type));
                    int inline = BufferHeader.DefaultInlineBytes / size;
                    var attr = (InternalBufferCapacityAttribute?)Attribute.GetCustomAttribute(type, typeof(InternalBufferCapacityAttribute));
                    if (attr != null)
                    {
                        if (attr.Capacity < 0) throw new ArgumentException($"{type}: InternalBufferCapacity must not be negative.", nameof(type));
                        inline = attr.Capacity;
                    }
                    info |= ComponentType.FlagBuffer | (size << 8);
                    int colAlign = align < 8 ? 8 : align;
                    long colSize = BufferHeader.Size + (long)inline * size;
                    colSize = (colSize + colAlign - 1) & ~(long)(colAlign - 1);
                    if (colSize > WorldOps.ChunkSize / 2)
                        throw new ArgumentException($"{type}: the inline buffer capacity does not fit into a chunk.", nameof(type));
                    size = (int)colSize;
                    align = colAlign;
                }

                if (kindFlag != 0)
                {
                    // no per-entity column: the value lives in the world's shared store or in the chunk
                    if (size > (1 << 23) - 1) throw new ArgumentException($"{dataType} is too large to be a shared or chunk component.", nameof(type));
                    if (kindFlag == ComponentType.FlagChunk && size > WorldOps.ChunkSize / 2)
                        throw new ArgumentException($"{dataType} is too large to be a chunk component.", nameof(type));
                    info = kindFlag | (size << 8);
                    size = 0;
                }

                int index = s_types.Count;
                if (index > ushort.MaxValue)
                    throw new InvalidOperationException("Too many native component types.");
                var ct = new ComponentType(index, size, align, info);
                s_types.Add(type);
                s_infos.Add(info);
                s_byType.Add(type, ct);
                Volatile.Write(ref s_count, index);
                return ct;
            }
        }

        private static bool IsEmptyStruct(Type type)
        {
            foreach (var f in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (f.FieldType.IsValueType && !f.FieldType.IsPrimitive && !f.FieldType.IsPointer && !f.FieldType.IsEnum && IsEmptyStruct(f.FieldType))
                    continue; // nested empty struct still counts as empty
                return false;
            }
            return true;
        }

        private struct AlignHelper<T> where T : unmanaged
        {
#pragma warning disable CS0649
            public byte Pad;
            public T Value;
#pragma warning restore CS0649
        }

        private static class SizeHelper<T> where T : unmanaged
        {
            public static readonly int Size = sizeof(T);
            public static readonly int Align = sizeof(AlignHelper<T>) - sizeof(T);
            public static readonly bool HasReferences = System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<T>();
        }
    }
}
