using System.Runtime.CompilerServices;

namespace Frent.Native.Transforms
{
    /// <summary>Pointer helpers for the transform jobs: entity to chunk row, column pointers, change versions. Job-callable.</summary>
    internal static unsafe class TransformAccess
    {
        /// <summary>Finds the chunk and row of a live entity. False for a dead, null or out-of-range handle.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Locate(WorldData* w, Entity e, out ChunkHeader* chunk, out ArchetypeData* archetype, out int row)
        {
            if ((uint)e.Index >= (uint)w->EntityHighWater || e.Version <= 0)
            {
                chunk = null;
                archetype = null;
                row = 0;
                return false;
            }
            EntityRecord* r = w->Entities + e.Index;
            if (r->Version != e.Version)
            {
                chunk = null;
                archetype = null;
                row = 0;
                return false;
            }
            uint loc = r->Location;
            ChunkSlot* slot = w->ChunkTable + (loc >> WorldOps.RowBits);
            chunk = slot->Chunk;
            archetype = slot->Archetype;
            row = (int)(loc & WorldOps.RowMask);
            return true;
        }

        /// <summary>True when the entity handle refers to a live entity of the world.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsAlive(WorldData* w, Entity e)
            => (uint)e.Index < (uint)w->EntityHighWater & e.Version > 0 && w->Entities[e.Index].Version == e.Version;

        /// <summary>
        /// True when the entity handle refers to a live entity that is not pending cleanup (destroyed but kept alive by its
        /// cleanup components: its archetype has <see cref="CleanupEntity"/>).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsLive(WorldData* w, Entity e)
            => Locate(w, e, out _, out ArchetypeData* a, out _) && a->HasCleanupTag == 0;

        /// <summary>True when the entity is pending cleanup and still holds the given (cleanup) type.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsPendingWith(WorldData* w, Entity e, int typeIndex)
            => Locate(w, e, out _, out ArchetypeData* a, out _) && a->HasCleanupTag != 0 && Column(a, typeIndex) >= 0;

        /// <summary>Byte offset of a type's column in the archetype's chunks, or -1.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Offset(ArchetypeData* a, int typeIndex)
            => (uint)typeIndex < (uint)a->TypeLookupLength ? a->OffsetByType[typeIndex] : -1;

        /// <summary>Column index of a type in the archetype, or -1.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Column(ArchetypeData* a, int typeIndex)
            => (uint)typeIndex < (uint)a->TypeLookupLength ? a->ColumnByType[typeIndex] : -1;

        /// <summary>The chunk's per-column change versions.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint* Versions(ChunkHeader* c) => (uint*)((byte*)c + ChunkHeader.VersionsOffset);

        /// <summary>True when the type's column in the chunk changed after <paramref name="since"/> (false when absent).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Changed(ArchetypeData* a, ChunkHeader* c, int typeIndex, uint since)
        {
            int col = Column(a, typeIndex);
            return col >= 0 && (int)(Versions(c)[col] - since) > 0;
        }

        /// <summary>The buffer header of the row's buffer column, or null when the archetype lacks the buffer type.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static BufferHeader* Buffer(ArchetypeData* a, ChunkHeader* c, int typeIndex, int row)
        {
            int col = Column(a, typeIndex);
            if (col < 0) return null;
            return (BufferHeader*)((byte*)c + a->Offsets[col] + (nint)row * a->Sizes[col]);
        }

        /// <summary>First element of a buffer.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T* Elements<T>(BufferHeader* h) where T : unmanaged
            => h->Pointer != null ? (T*)h->Pointer : (T*)((byte*)h + BufferHeader.Size);
    }

    /// <summary>A growable native array of unmanaged values for main-thread bookkeeping (world allocator).</summary>
    internal unsafe struct ScratchList<T> where T : unmanaged
    {
        public T* Ptr;
        public int Count;
        public int Capacity;

        public void Add(in NativeAllocator alloc, in T value)
        {
            if (Count == Capacity)
            {
                int cap = Capacity == 0 ? 64 : Capacity * 2;
                Ptr = (T*)Mem.Realloc(alloc, Ptr, (long)Capacity * sizeof(T), (long)cap * sizeof(T), (long)Count * sizeof(T));
                Capacity = cap;
            }
            Ptr[Count++] = value;
        }

        public void Free(in NativeAllocator alloc)
        {
            if (Ptr != null) Mem.Free(alloc, Ptr, (long)Capacity * sizeof(T));
            Ptr = null;
            Count = 0;
            Capacity = 0;
        }
    }
}
