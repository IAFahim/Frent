using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Threading;

namespace Frent.Native
{
    /// <summary>
    /// A registered component type: a dense global index plus its size and alignment. It is a plain value, so it can be
    /// captured on the main thread and carried into jobs.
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
    /// Static per-type cache of a component's <see cref="ComponentType"/>. Managed code registers the type on first use
    /// (thread-safe). In Unity, Burst code can read it too once managed code has used the type; a query that was built with
    /// it, or a job over it, is enough.
    /// </summary>
    public static class ComponentType<[DynamicallyAccessedMembers(TypeRegistry.ReflectedFields)] T> where T : unmanaged
    {
        /// <summary>The registered component type for <typeparamref name="T"/>.</summary>
#if FRENT_BURST
        public static ComponentType Value
        {
            get
            {
                if (TypeSlots<T>.TryGet(out ComponentType type)) return type;
                type = default;
                Register(ref type);
                if (type.TypeIndex == 0) TypeSlots<T>.ThrowUnknown();
                return type;
            }
        }

        [BurstDiscard]
        private static void Register(ref ComponentType type) => TypeSlots<T>.Set(type = TypeRegistry.Register<T>());
#else
        public static ComponentType Value => s_value;

        private static readonly ComponentType s_value = TypeRegistry.Register<T>();
#endif
    }

    /// <summary>
    /// Static cache of <typeparamref name="T"/> registered as a <b>shared</b> component (the same registration as
    /// <see cref="ComponentType{T}"/> when <typeparamref name="T"/> implements <see cref="ISharedComponentData"/>; otherwise a
    /// separate type index, so the struct can also be used as a regular component). Main thread only.
    /// </summary>
    public static class SharedComponentType<[DynamicallyAccessedMembers(TypeRegistry.ReflectedFields)] T> where T : unmanaged
    {
        /// <summary>The registered shared component type for <typeparamref name="T"/>.</summary>
#if FRENT_BURST
        public static ComponentType Value
        {
            get
            {
                if (TypeSlots<SharedComponentKey<T>>.TryGet(out ComponentType type)) return type;
                type = default;
                SetValue(ref type);
                if (type.TypeIndex == 0) TypeSlots<SharedComponentKey<T>>.ThrowUnknown();
                return type;
            }
        }

        [BurstDiscard]
        private static void SetValue(ref ComponentType type) => TypeSlots<SharedComponentKey<T>>.Set(type = Register());
#else
        public static ComponentType Value => s_value;

        private static readonly ComponentType s_value = Register();
#endif

        private static ComponentType Register() => typeof(ISharedComponentData).IsAssignableFrom(typeof(T))
            ? ComponentType<T>.Value
            : TypeRegistry.RegisterKeyed<T, SharedComponentKey<T>>();
    }

    /// <summary>
    /// Static cache of <typeparamref name="T"/> registered as a <b>chunk</b> component: one value per chunk, shared by every
    /// entity in the chunk. A separate type index from <see cref="ComponentType{T}"/>, so one struct can be both a regular and
    /// a chunk component. Main thread only.
    /// </summary>
    public static class ChunkComponentType<[DynamicallyAccessedMembers(TypeRegistry.ReflectedFields)] T> where T : unmanaged
    {
        /// <summary>The registered chunk component type for <typeparamref name="T"/>.</summary>
#if FRENT_BURST
        public static ComponentType Value
        {
            get
            {
                if (TypeSlots<ChunkComponentKey<T>>.TryGet(out ComponentType type)) return type;
                type = default;
                SetValue(ref type);
                if (type.TypeIndex == 0) TypeSlots<ChunkComponentKey<T>>.ThrowUnknown();
                return type;
            }
        }

        [BurstDiscard]
        private static void SetValue(ref ComponentType type)
            => TypeSlots<ChunkComponentKey<T>>.Set(type = TypeRegistry.RegisterKeyed<T, ChunkComponentKey<T>>());
#else
        public static ComponentType Value => s_value;

        private static readonly ComponentType s_value = TypeRegistry.RegisterKeyed<T, ChunkComponentKey<T>>();
#endif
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
        private static readonly int s_epoch = SharedState.StartEpoch();

        /// <summary>Which load of this code this is. Reading it starts the registry.</summary>
        public static int Epoch => s_epoch;

        public static int Count => Volatile.Read(ref SharedState.Data.TypeCount);

        public static Type? GetManagedType(int index)
        {
            lock (s_lock)
                return index > 0 && index < s_types.Count ? s_types[index] : null;
        }

        /// <summary>Kind flags and buffer element size of a registered type (0 for unknown indices). Any code, on any thread.</summary>
        public static int GetInfo(int index) => SharedState.GetType(index).Info;

        /// <summary>The registered <see cref="ComponentType"/> of an index (invalid when unknown). Any code, on any thread.</summary>
        public static ComponentType Get(int index) => SharedState.GetType(index);

        /// <summary>
        /// Registers <typeparamref name="T"/> with its size and alignment read from the generic instantiation, so no
        /// runtime generic construction is needed (NativeAOT, IL2CPP and console AOT compilers only have the
        /// instantiations they saw at build time).
        /// </summary>
        public static ComponentType Register<[DynamicallyAccessedMembers(TypeRegistry.ReflectedFields)] T>() where T : unmanaged
        {
            Type type = typeof(T);
            // DynamicBuffer<E> resolves through its element type; that path cannot name E statically.
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(DynamicBuffer<>))
                return Register(type);
            RememberOps<T>();
            return Register(type, Layout.Of<T>());
        }

        /// <summary>Registers <typeparamref name="TKey"/> (SharedComponentKey / ChunkComponentKey of <typeparamref name="T"/>) with T's layout.</summary>
        public static ComponentType RegisterKeyed<[DynamicallyAccessedMembers(TypeRegistry.ReflectedFields)] T, [DynamicallyAccessedMembers(TypeRegistry.ReflectedFields)] TKey>() where T : unmanaged where TKey : unmanaged
        {
            RememberOps<T>();
            RememberOps<TKey>(); // the serializer hashes the key type too (format version 1 wrote these as tags of the key)
            return Register(typeof(TKey), Layout.Of<T>());
        }

        /// <summary>
        /// Component layouts are read through field reflection (empty-struct check, serialization layout hash, entity field
        /// discovery). Annotating the generic parameter makes trimmers and AOT compilers keep field metadata and
        /// accessors for every concrete component type instead of stripping them.
        /// </summary>
        internal const DynamicallyAccessedMemberTypes ReflectedFields = DynamicallyAccessedMemberTypes.PublicFields | DynamicallyAccessedMemberTypes.NonPublicFields;

        private static readonly Dictionary<Type, TypeOps> s_ops = new Dictionary<Type, TypeOps>();
        private static readonly Dictionary<int, byte[]?> s_fieldMasks = new Dictionary<int, byte[]?>();

        /// <summary>
        /// Field bytes (1) and padding bytes (0) of the value stored for a registered type index (for shared and chunk
        /// components, the data type); null when there is no padding or the layout cannot be read. Main thread / managed.
        /// </summary>
        public static byte[]? FieldByteMask(int index, int size)
        {
            lock (s_lock)
                if (s_fieldMasks.TryGetValue(index, out byte[]? cached)) return cached;
            Type? type = GetManagedType(index);
            byte[]? mask = null;
            if (type != null && size > 0)
            {
                Type dataType = type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(SharedComponentKey<>) || type.GetGenericTypeDefinition() == typeof(ChunkComponentKey<>))
                    ? type.GetGenericArguments()[0] : type;
                mask = TypeIdentity.FieldByteMask(dataType, size);
            }
            lock (s_lock) s_fieldMasks[index] = mask;
            return mask;
        }

        /// <summary>Writes the type's <see cref="FieldByteMask"/>; false when it has none. Any code on the main thread.</summary>
        public static bool CopyFieldMask(ComponentType type, byte* output)
        {
            int found = -1;
            CopyFieldMaskManaged(type, output, ref found);
            return (found >= 0 ? found : SharedState.Data.FieldMask(type.TypeIndex, type.ElementSize, output)) != 0;
        }

        [BurstDiscard]
        private static void CopyFieldMaskManaged(ComponentType type, byte* output, ref int found)
        {
            byte[]? mask = FieldByteMask(type.TypeIndex, type.ElementSize);
            found = mask == null ? 0 : 1;
            for (int i = 0; mask != null && i < mask.Length; i++) output[i] = mask[i];
        }

        private static void RememberOps<[DynamicallyAccessedMembers(TypeRegistry.ReflectedFields)] T>() where T : unmanaged
        {
            lock (s_lock)
                if (!s_ops.ContainsKey(typeof(T)))
                    s_ops.Add(typeof(T), new TypeOps<T>());
        }

        /// <summary>
        /// Generic per-type operations (size, field offset probes, entity field discovery) for a type known only as a
        /// <see cref="Type"/>. Types registered through <see cref="ComponentType{T}"/> (or the shared / chunk variants) have
        /// them from registration; others are built by reflection, which ahead-of-time runtimes without runtime generic
        /// instantiation (NativeAOT) reject with <see cref="NotSupportedException"/>.
        /// </summary>
        [UnconditionalSuppressMessage("Trimming", "IL2071", Justification = "Fallback for types first seen by Type; generic registration fills the table, and AOT runtimes get a NotSupportedException naming the fix.")]
        [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Fallback for types first seen by Type; generic registration fills the table, and AOT runtimes get a NotSupportedException naming the fix.")]
        [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Same fallback as above.")]
        public static TypeOps Ops(Type type)
        {
            lock (s_lock)
            {
                if (s_ops.TryGetValue(type, out TypeOps? ops)) return ops;
                try
                {
                    ops = (TypeOps)Activator.CreateInstance(typeof(TypeOps<>).MakeGenericType(type))!;
                }
                catch (Exception ex) when (ex is NotSupportedException || ex is InvalidOperationException)
                {
                    throw new NotSupportedException($"{type} was never used as ComponentType<{type.Name}> in compiled code, so this ahead-of-time runtime " +
                        $"has no code for it. Touch ComponentType<{type.Name}>.Value once at startup.", ex);
                }
                s_ops.Add(type, ops);
                return ops;
            }
        }

        /// <summary>Registers a type known only at run time (FromType, deserialization). Uses reflection for the layout.</summary>
        public static ComponentType Register(Type type) => Register(type, null);

        private static ComponentType Register(Type type, Layout? known)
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

                Layout layout = known ?? Layout.OfType(type, dataType);
                if (layout.HasReferences)
                    throw new ArgumentException($"{type} is not an unmanaged type and cannot be a native component.", nameof(type));
                int size = layout.Size, align = layout.Align;

                // Only a 1-byte struct can be empty, so larger types never touch field metadata (which trimming may strip).
                bool empty = size == 1 && IsEmptyStruct(dataType);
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
                    else
                    {
                        foreach (CustomAttributeData cad in CustomAttributeData.GetCustomAttributes(type))
                        {
                            if (cad.AttributeType.FullName == "Unity.Entities.InternalBufferCapacityAttribute"
                                && cad.ConstructorArguments.Count == 1
                                && cad.ConstructorArguments[0].Value is int unityCap)
                            {
                                if (unityCap < 0) throw new ArgumentException($"{type}: InternalBufferCapacity must not be negative.", nameof(type));
                                inline = unityCap;
                                break;
                            }
                        }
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
                    info |= kindFlag | (size << 8);
                    size = 0;
                }

                int index = s_types.Count;
                if (index > ushort.MaxValue)
                    throw new InvalidOperationException("Too many native component types.");
                var ct = new ComponentType(index, size, align, info);
                s_types.Add(type);
                s_byType.Add(type, ct);
                SharedState.AddType(ct); // last: from here on every thread may see the index
                return ct;
            }
        }

        [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Component types keep their fields through the ComponentType<T> annotation; only 1-byte structs reach this.")]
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

        internal abstract class TypeOps
        {
            public abstract int Size { get; }
            public abstract int ProbeOffset(FieldInfo[] path);
            public abstract int[] DiscoverEntityOffsets();
        }

        private sealed class TypeOps<[DynamicallyAccessedMembers(TypeRegistry.ReflectedFields)] T> : TypeOps where T : unmanaged
        {
            public override int Size => sizeof(T);
            public override int ProbeOffset(FieldInfo[] path) => TypeIdentity.ProbeOffset<T>(path);
            public override int[] DiscoverEntityOffsets() => EntityReferences.Discover<T>();
        }

        private readonly struct Layout
        {
            public readonly int Size;
            public readonly int Align;
            public readonly bool HasReferences;

            private Layout(int size, int align, bool hasReferences)
            {
                Size = size;
                Align = align;
                HasReferences = hasReferences;
            }

            public static Layout Of<T>() where T : unmanaged =>
                new Layout(sizeof(T), sizeof(AlignHelper<T>) - sizeof(T), System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<T>());

            /// <summary>Reflection fallback for <see cref="Register(Type)"/>: builds Of&lt;dataType&gt; at run time.</summary>
            [UnconditionalSuppressMessage("Trimming", "IL2071", Justification = "Fallback for FromType(Type); AOT runtimes get an ArgumentException naming the fix.")]
            [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "Fallback for FromType(Type); AOT runtimes get an ArgumentException naming the fix.")]
            [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "Same fallback as above.")]
            public static Layout OfType(Type type, Type dataType)
            {
                MethodInfo of = typeof(Layout).GetMethod(nameof(Of), BindingFlags.Public | BindingFlags.Static)!;
                try
                {
                    return (Layout)of.MakeGenericMethod(dataType).Invoke(null, null)!;
                }
                catch (Exception ex) when (ex is ArgumentException || ex is TargetInvocationException || ex is TypeLoadException)
                {
                    throw new ArgumentException($"{type} is not an unmanaged type and cannot be a native component.", nameof(type), ex);
                }
                catch (NotSupportedException ex)
                {
                    // AOT runtimes (NativeAOT, some console toolchains) cannot instantiate generics they did not see at build time.
                    throw new ArgumentException($"{type} was never used as ComponentType<{dataType.Name}> in compiled code, so its layout is unknown on this " +
                        $"ahead-of-time runtime. Touch ComponentType<{dataType.Name}>.Value (or SharedComponentType / ChunkComponentType) once before registering it by Type.", nameof(type), ex);
                }
            }
        }
    }
}
