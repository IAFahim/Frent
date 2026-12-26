using System.Runtime.CompilerServices;
using Frent.Native;

namespace Unity.Entities
{
    public unsafe struct ComponentTypeHandle<T> where T : unmanaged
    {
        internal Frent.Native.ComponentType NativeType;
        internal ArchetypeData* LastArchetype;
        internal int LastOffset;
        internal int LastCol;
        internal int LastEnableSlot;
        internal uint GlobalVersion;
        internal byte ReadOnlyFlag;

        public readonly bool IsReadOnly => ReadOnlyFlag != 0;
        public readonly uint GlobalSystemVersion => GlobalVersion;

        internal ComponentTypeHandle(Frent.Native.ComponentType type, uint version, bool isReadOnly)
        {
            NativeType = type;
            LastArchetype = null;
            LastOffset = -1;
            LastCol = -1;
            LastEnableSlot = -1;
            GlobalVersion = version;
            ReadOnlyFlag = isReadOnly ? (byte)1 : (byte)0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal int ResolveOffset(ArchetypeData* a)
        {
            if (LastArchetype == a) return LastOffset;
            return ResolveSlow(a).Offset;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal int ResolveColumn(ArchetypeData* a)
        {
            if (LastArchetype == a) return LastCol;
            return ResolveSlow(a).Col;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void EnsureCached(ArchetypeData* a)
        {
            if (LastArchetype != a) ResolveSlow(a);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private (int Offset, int Col) ResolveSlow(ArchetypeData* a)
        {
            LastArchetype = a;
            int ti = NativeType.TypeIndex;
            if ((uint)ti >= (uint)a->TypeLookupLength)
            {
                LastOffset = -1;
                LastCol = -1;
                LastEnableSlot = -1;
                return (-1, -1);
            }
            int col = a->ColumnByType[ti];
            LastCol = col;
            if (col < 0)
            {
                LastOffset = -1;
                LastEnableSlot = -1;
                return (-1, -1);
            }
            LastOffset = a->Offsets[col];
            LastEnableSlot = a->EnableSlot[col];
            return (LastOffset, col);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Update(ref SystemState state) => GlobalVersion = state.GlobalSystemVersion;
    }

    public unsafe struct BufferTypeHandle<T> where T : unmanaged, IBufferElementData
    {
        internal Frent.Native.ComponentType NativeType;
        internal ArchetypeData* LastArchetype;
        internal int LastOffset;
        internal int LastCol;
        internal int LastStride;
        internal int LastEnableSlot;
        internal uint GlobalVersion;
        internal byte ReadOnlyFlag;

        public readonly bool IsReadOnly => ReadOnlyFlag != 0;
        public readonly uint GlobalSystemVersion => GlobalVersion;

        internal BufferTypeHandle(Frent.Native.ComponentType type, uint version, bool isReadOnly)
        {
            NativeType = type;
            LastArchetype = null;
            LastOffset = -1;
            LastCol = -1;
            LastStride = 0;
            LastEnableSlot = -1;
            GlobalVersion = version;
            ReadOnlyFlag = isReadOnly ? (byte)1 : (byte)0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void EnsureCached(ArchetypeData* a)
        {
            if (LastArchetype != a) ResolveSlow(a);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void ResolveSlow(ArchetypeData* a)
        {
            LastArchetype = a;
            int ti = NativeType.TypeIndex;
            if ((uint)ti >= (uint)a->TypeLookupLength)
            {
                LastCol = -1;
                LastOffset = -1;
                LastStride = 0;
                LastEnableSlot = -1;
                return;
            }
            int col = a->ColumnByType[ti];
            LastCol = col;
            if (col < 0)
            {
                LastOffset = -1;
                LastStride = 0;
                LastEnableSlot = -1;
                return;
            }
            LastOffset = a->Offsets[col];
            LastStride = a->Sizes[col];
            LastEnableSlot = a->EnableSlot[col];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Update(ref SystemState state) => GlobalVersion = state.GlobalSystemVersion;
    }

    public unsafe struct EntityTypeHandle
    {
        internal WorldRuntime* Runtime;
        internal uint GlobalVersion;

        internal EntityTypeHandle(WorldRuntime* runtime, uint version)
        {
            Runtime = runtime;
            GlobalVersion = version;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Update(ref SystemState state) => GlobalVersion = state.GlobalSystemVersion;
    }

    public unsafe struct SharedComponentTypeHandle<T> where T : unmanaged, ISharedComponentData
    {
        internal Frent.Native.ComponentType NativeType;

        internal SharedComponentTypeHandle(Frent.Native.ComponentType type) => NativeType = type;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Update(ref SystemState state) { }
    }

    public unsafe struct DynamicComponentTypeHandle
    {
        internal Frent.Native.ComponentType NativeType;
        internal uint GlobalVersion;
        internal byte ReadOnlyFlag;

        public readonly bool IsReadOnly => ReadOnlyFlag != 0;

        internal DynamicComponentTypeHandle(Frent.Native.ComponentType type, uint version, bool isReadOnly)
        {
            NativeType = type;
            GlobalVersion = version;
            ReadOnlyFlag = isReadOnly ? (byte)1 : (byte)0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Update(ref SystemState state) => GlobalVersion = state.GlobalSystemVersion;

        public readonly DynamicComponentTypeHandle CopyToReadOnly()
            => new DynamicComponentTypeHandle(NativeType, GlobalVersion, true);
    }
}
