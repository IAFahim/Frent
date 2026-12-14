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
        internal const int FlagCleanup = 4;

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

        /// <summary>True for tag components that take no chunk space.</summary>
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
        public override string ToString() => $"ComponentType({TypeIndex}: {GetManagedType(TypeIndex)?.Name ?? "?"}, size {Size}{(IsEnableable ? ", enableable" : "")}{(IsBuffer ? ", buffer" : "")}{(IsCleanup ? ", cleanup" : "")})";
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

                var helper = typeof(SizeHelper<>).MakeGenericType(type);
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

                bool empty = IsEmptyStruct(type);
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
