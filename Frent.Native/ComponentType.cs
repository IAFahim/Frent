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

        internal ComponentType(int typeIndex, int size, int alignment)
        {
            TypeIndex = typeIndex;
            Size = size;
            Alignment = alignment;
        }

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
        public override string ToString() => $"ComponentType({TypeIndex}: {GetManagedType(TypeIndex)?.Name ?? "?"}, size {Size})";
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
        private static int s_count;

        public static int Count => Volatile.Read(ref s_count);

        public static Type? GetManagedType(int index)
        {
            lock (s_lock)
                return index > 0 && index < s_types.Count ? s_types[index] : null;
        }

        public static ComponentType Register(Type type)
        {
            lock (s_lock)
            {
                if (s_byType.TryGetValue(type, out var existing))
                    return existing;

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

                if (IsEmptyStruct(type))
                {
                    size = 0;
                    align = 1;
                }

                if (align < 1) align = 1;
                if (align > 64) align = 64;

                int index = s_types.Count;
                if (index > ushort.MaxValue)
                    throw new InvalidOperationException("Too many native component types.");
                var ct = new ComponentType(index, size, align);
                s_types.Add(type);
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
