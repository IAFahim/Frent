using System.Runtime.CompilerServices;

namespace Frent.Native
{
    /// <summary>
    /// Random access to one component type by entity, usable from jobs (pointer arithmetic only). Created on the main
    /// thread with <see cref="NativeWorld.GetComponentLookup{T}(bool)"/>; it captures the component type and the world's
    /// global version at that time. Valid until the next structural change of the world. Concurrent reads are safe;
    /// concurrent writes are safe when every job writes distinct entities.
    /// </summary>
    public unsafe struct ComponentLookup<T> : ISafetyMarkable where T : unmanaged
    {
        private readonly WorldData* _world;
        private readonly int _typeIndex;
        private readonly uint _version;
        private readonly bool _readOnly;
#if FRENT_SAFETY
        internal LookupSafety _safety; // safety builds only: marked InJob in the copy a scheduled job runs with
#endif

        readonly object ISafetyMarkable.WithSafetyMarker(int typeIndex, int flags)
        {
            ComponentLookup<T> copy = this;
#if FRENT_SAFETY
            copy._safety.TypeIndex = typeIndex;
            copy._safety.Flags = flags;
#endif
            return copy;
        }

        internal ComponentLookup(WorldData* world, ComponentType type, bool readOnly)
        {
            if (type.IsBuffer)
                throw new System.ArgumentException("Use BufferLookup<T> (NativeWorld.GetBufferLookup) for a dynamic buffer component.");
            if (type.Size != 0 && type.Size != sizeof(T))
                throw new System.ArgumentException("ComponentType size does not match T.");
            _world = world;
            _typeIndex = type.TypeIndex;
            _version = world->GlobalVersion;
            _readOnly = readOnly;
#if FRENT_SAFETY
            _safety = new LookupSafety { World = (System.IntPtr)world, TypeIndex = type.TypeIndex, Flags = readOnly ? LookupSafety.ReadOnly : 0 };
#endif
        }

        /// <summary>The looked-up component type index.</summary>
        public readonly int TypeIndex => _typeIndex;

        /// <summary>True when created read-only (writes are rejected when checks are on).</summary>
        public readonly bool IsReadOnly => _readOnly;

        /// <summary>True when the entity is alive.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool Exists(Entity e)
        {
            WorldData* w = _world;
            if ((uint)e.Index >= (uint)w->EntityHighWater) return false;
            EntityRecord* r = w->Entities + e.Index;
            return r->Version == e.Version & e.Version > 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private readonly T* Find(Entity e)
        {
#if FRENT_SAFETY
            SafetyChecks.LookupRead(_safety);
#endif
            WorldData* w = _world;
            if ((uint)e.Index >= (uint)w->EntityHighWater) return null;
            EntityRecord* r = w->Entities + e.Index;
            if (r->Version != e.Version) return null; // free slots hold negative versions; handles from this world are positive
            uint loc = r->Location;
            ChunkSlot* slot = w->ChunkTable + (loc >> WorldOps.RowBits);
            ArchetypeData* a = slot->Archetype;
            int ti = _typeIndex;
            if ((uint)ti >= (uint)a->TypeLookupLength) return null;
            int off = a->OffsetByType[ti];
            if (off < 0) return null;
            return (T*)((byte*)slot->Chunk + off) + (loc & WorldOps.RowMask);
        }

        /// <summary>True when the entity is alive and has the component.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool HasComponent(Entity e) => Find(e) != null;

        /// <summary>Copies the component out when present.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool TryGetComponent(Entity e, out T value)
        {
            T* p = Find(e);
            if (p == null)
            {
                value = default;
                return false;
            }
            value = *p;
            return true;
        }

        /// <summary>
        /// Reference to the component. With FRENT_NATIVE_CHECKS a dead entity or missing component throws; without checks
        /// it is undefined behaviour, so test with <see cref="HasComponent"/> first when unsure. Does not bump change versions.
        /// </summary>
        public readonly ref T this[Entity e]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
#if FRENT_SAFETY
                // a ref may be written: a writable lookup counts as a write, a read-only one as a read
                if (_readOnly) SafetyChecks.LookupRead(_safety); else SafetyChecks.LookupWrite(_safety, buffer: false);
#endif
#if FRENT_NATIVE_CHECKS
                T* p = Find(e);
                if (p == null) throw new System.InvalidOperationException("ComponentLookup: entity is dead or lacks the component.");
                return ref *p;
#else
                WorldData* w = _world;
                uint loc = w->Entities[e.Index].Location;
                ChunkSlot* slot = w->ChunkTable + (loc >> WorldOps.RowBits);
                return ref ((T*)((byte*)slot->Chunk + slot->Archetype->OffsetByType[_typeIndex]))[loc & WorldOps.RowMask];
#endif
            }
        }

        /// <summary>Writes the component and bumps its chunk column's change version to the version captured at creation.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void SetComponent(Entity e, in T value)
        {
#if FRENT_SAFETY
            SafetyChecks.LookupWrite(_safety, buffer: false);
#endif
            Checks.Assert(!_readOnly, "ComponentLookup is read-only.");
            WorldData* w = _world;
            Checks.Assert(Find(e) != null, "ComponentLookup: entity is dead or lacks the component.");
            uint loc = w->Entities[e.Index].Location;
            ChunkSlot* slot = w->ChunkTable + (loc >> WorldOps.RowBits);
            ArchetypeData* a = slot->Archetype;
            ((T*)((byte*)slot->Chunk + a->OffsetByType[_typeIndex]))[loc & WorldOps.RowMask] = value;
            ((uint*)((byte*)slot->Chunk + ChunkHeader.VersionsOffset))[a->ColumnByType[_typeIndex]] = _version;
        }

        /// <summary>
        /// True when the entity is alive, has the component and it is enabled. A component that is not enableable counts as
        /// enabled whenever present. Job-callable.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool IsComponentEnabled(Entity e)
        {
#if FRENT_SAFETY
            SafetyChecks.LookupRead(_safety);
#endif
            WorldData* w = _world;
            if ((uint)e.Index >= (uint)w->EntityHighWater) return false;
            EntityRecord* r = w->Entities + e.Index;
            if (r->Version != e.Version | e.Version <= 0) return false;
            uint loc = r->Location;
            ChunkSlot* slot = w->ChunkTable + (loc >> WorldOps.RowBits);
            ArchetypeData* a = slot->Archetype;
            int col = WorldOps.ColumnOf(a, _typeIndex);
            if (col < 0) return false;
            int s = a->EnableSlot[col];
            return s < 0 || EnableOps.Get(EnableOps.BitsOf(a, slot->Chunk, s), (int)(loc & WorldOps.RowMask));
        }

        /// <summary>
        /// Enables or disables the entity's enableable component without a structural change; bumps the chunk column's
        /// change version when the state changes. Thread-safe for distinct entities (the bit is set with a compare-and-swap,
        /// the chunk's disabled count with an interlocked add). Throws (constant message) when the entity is dead, lacks the
        /// component or the type is not enableable. Job-callable.
        /// </summary>
        public readonly void SetComponentEnabled(Entity e, bool enabled)
        {
#if FRENT_SAFETY
            SafetyChecks.LookupWrite(_safety, buffer: false);
#endif
            Checks.Assert(!_readOnly, "ComponentLookup is read-only.");
            WorldData* w = _world;
            if ((uint)e.Index >= (uint)w->EntityHighWater) ThrowAbsent();
            EntityRecord* r = w->Entities + e.Index;
            if (r->Version != e.Version | e.Version <= 0) ThrowAbsent();
            uint loc = r->Location;
            ChunkSlot* slot = w->ChunkTable + (loc >> WorldOps.RowBits);
            ArchetypeData* a = slot->Archetype;
            int col = WorldOps.ColumnOf(a, _typeIndex);
            if (col < 0) ThrowAbsent();
            int s = a->EnableSlot[col];
            if (s < 0) ThrowNotEnableable();
            if (EnableOps.SetAtomic(a, slot->Chunk, s, (int)(loc & WorldOps.RowMask), enabled))
                ((uint*)((byte*)slot->Chunk + ChunkHeader.VersionsOffset))[col] = _version;
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowAbsent() => throw new System.InvalidOperationException("ComponentLookup: entity is dead or lacks the component.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowNotEnableable() => throw new System.InvalidOperationException("The component type is not enableable (IEnableableComponent).");
    }
}
