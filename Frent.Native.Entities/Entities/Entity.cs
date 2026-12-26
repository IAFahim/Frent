using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Unity.Entities
{
    [StructLayout(LayoutKind.Explicit, Size = 8)]
    public readonly struct Entity : IEquatable<Entity>, IComparable<Entity>
    {
        [FieldOffset(0)]
        private readonly ulong _align;
        [FieldOffset(0)]
        public readonly int Index;
        [FieldOffset(4)]
        public readonly int Version;

        static Entity()
        {
            Frent.Native.EntityReferences.BoxUnityEntity = static (index, version) => new Entity(index, version);
            Frent.Native.EntityReferences.UnityComponentInterface = typeof(IComponentData);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Entity(int index, int version)
        {
            Index = index;
            Version = version;
        }

        public static Entity Null => default;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal readonly Frent.Native.Entity ToNative()
        {
            Entity self = this;
            return Unsafe.As<Entity, Frent.Native.Entity>(ref self);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static Entity FromNative(Frent.Native.Entity e)
            => Unsafe.As<Frent.Native.Entity, Entity>(ref e);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Equals(Entity other) => Index == other.Index & Version == other.Version;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int CompareTo(Entity other) => Index - other.Index;
        public override bool Equals(object? obj) => obj is Entity e && Equals(e);
        public override int GetHashCode() => Index * 397 ^ Version;
        public static bool operator ==(Entity a, Entity b) => a.Equals(b);
        public static bool operator !=(Entity a, Entity b) => !a.Equals(b);
        public override string ToString() => Index < 0 ? $"Entity(deferred {-Index - 1})" : $"Entity({Index}:{Version})";
    }

    public readonly struct EntityStorageInfo
    {
        public readonly ArchetypeChunk Chunk;
        public readonly int IndexInChunk;

        public EntityStorageInfo(ArchetypeChunk chunk, int indexInChunk)
        {
            Chunk = chunk;
            IndexInChunk = indexInChunk;
        }
    }

    public readonly unsafe struct EntityArchetype : IEquatable<EntityArchetype>
    {
        internal readonly Frent.Native.Archetype Native;

        internal EntityArchetype(Frent.Native.Archetype native) => Native = native;

        public bool Valid => Native._data != null;
        public int ChunkCapacity => Native._data == null ? 0 : (Native._data->ChunkCapacity > ArchetypeChunk.MaxEntitiesPerChunk ? ArchetypeChunk.MaxEntitiesPerChunk : Native._data->ChunkCapacity);
        public int ComponentCount => Native.ComponentCount;

        public Unity.Collections.NativeArray<ComponentType> GetComponentTypes(Unity.Collections.Allocator allocator)
        {
            int n = ComponentCount;
            var arr = new Unity.Collections.NativeArray<ComponentType>(n, allocator);
            for (int i = 0; i < n; i++)
                arr[i] = ComponentType.FromTypeIndex(new TypeIndex { Value = Native._data->Types[i] });
            return arr;
        }

        public bool Equals(EntityArchetype other) => Native.Equals(other.Native);
        public override bool Equals(object? obj) => obj is EntityArchetype o && Equals(o);
        public override int GetHashCode() => Native.GetHashCode();
        public static bool operator ==(EntityArchetype a, EntityArchetype b) => a.Equals(b);
        public static bool operator !=(EntityArchetype a, EntityArchetype b) => !a.Equals(b);
    }
}
