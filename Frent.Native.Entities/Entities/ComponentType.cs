using System;
using System.Runtime.CompilerServices;
using Frent.Native;

namespace Unity.Entities
{
    public readonly struct ComponentType : IEquatable<ComponentType>
    {
        public enum AccessMode : byte
        {
            ReadWrite = 0,
            ReadOnly = 1,
            Exclude = 2
        }

        public readonly Frent.Native.ComponentType Native;
        public readonly AccessMode AccessModeType;
        public readonly bool IsChunkComponent;

        internal ComponentType(Frent.Native.ComponentType native, AccessMode mode = AccessMode.ReadWrite, bool isChunk = false)
        {
            Native = native;
            AccessModeType = mode;
            IsChunkComponent = isChunk;
        }

        public int TypeIndex => Native.TypeIndex;
        public bool IsReadOnly => AccessModeType == AccessMode.ReadOnly;
        public bool IsZeroSized => Native.Size == 0;
        public bool IsBuffer => Native.IsBuffer;
        public bool IsSharedComponent => Native.IsShared;
        public bool IsEnableable => Native.IsEnableable;
        public bool IsCleanupComponent => Native.IsCleanup;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ComponentType ReadWrite<T>() where T : unmanaged
            => new ComponentType(ComponentType<T>.Value, AccessMode.ReadWrite);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ComponentType ReadOnly<T>() where T : unmanaged
            => new ComponentType(ComponentType<T>.Value, AccessMode.ReadOnly);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ComponentType Exclude<T>() where T : unmanaged
            => new ComponentType(ComponentType<T>.Value, AccessMode.Exclude);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ComponentType ChunkComponent<T>() where T : unmanaged, IComponentData
            => new ComponentType(ChunkComponentType<T>.Value, AccessMode.ReadWrite, isChunk: true);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ComponentType ChunkComponentReadOnly<T>() where T : unmanaged, IComponentData
            => new ComponentType(ChunkComponentType<T>.Value, AccessMode.ReadOnly, isChunk: true);

        public static ComponentType ReadWrite(Type type)
            => new ComponentType(Frent.Native.ComponentType.FromType(type), AccessMode.ReadWrite);

        public static ComponentType ReadOnly(Type type)
            => new ComponentType(Frent.Native.ComponentType.FromType(type), AccessMode.ReadOnly);

        public static ComponentType FromTypeIndex(TypeIndex typeIndex)
        {
            var native = Frent.Native.TypeRegistry.Get(typeIndex.Value);
            if (!native.IsValid) throw new ArgumentException($"Unknown TypeIndex {typeIndex.Value}.", nameof(typeIndex));
            return new ComponentType(native, AccessMode.ReadWrite, native.IsChunkComponent);
        }

        public static ComponentType ReadWrite(TypeIndex typeIndex)
            => FromTypeIndex(typeIndex);

        public static ComponentType ReadOnly(TypeIndex typeIndex)
        {
            var native = Frent.Native.TypeRegistry.Get(typeIndex.Value);
            if (!native.IsValid) throw new ArgumentException($"Unknown TypeIndex {typeIndex.Value}.", nameof(typeIndex));
            return new ComponentType(native, AccessMode.ReadOnly, native.IsChunkComponent);
        }

        public static implicit operator ComponentType(Type type) => ReadWrite(type);

        public bool Equals(ComponentType other)
            => Native.TypeIndex == other.Native.TypeIndex && AccessModeType == other.AccessModeType && IsChunkComponent == other.IsChunkComponent;
        public override bool Equals(object? obj) => obj is ComponentType o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Native.TypeIndex, (int)AccessModeType, IsChunkComponent);
        public static bool operator ==(ComponentType a, ComponentType b) => a.Equals(b);
        public static bool operator !=(ComponentType a, ComponentType b) => !a.Equals(b);
    }

    public readonly struct ComponentTypeSet
    {
        internal readonly ComponentType[] Types;
        public ComponentTypeSet(ComponentType t1) => Types = new[] { t1 };
        public ComponentTypeSet(ComponentType t1, ComponentType t2) => Types = new[] { t1, t2 };
        public ComponentTypeSet(ComponentType t1, ComponentType t2, ComponentType t3) => Types = new[] { t1, t2, t3 };
        public ComponentTypeSet(ComponentType t1, ComponentType t2, ComponentType t3, ComponentType t4) => Types = new[] { t1, t2, t3, t4 };
        public ComponentTypeSet(params ComponentType[] types) => Types = types;
        public ComponentTypeSet(in Unity.Collections.FixedList128Bytes<ComponentType> types)
        {
            Types = new ComponentType[types.Length];
            for (int i = 0; i < types.Length; i++) Types[i] = types[i];
        }
    }
}
