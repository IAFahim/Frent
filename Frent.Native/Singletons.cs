using System;
using System.Runtime.CompilerServices;

namespace Frent.Native
{
    /// <summary>Singleton access on a query: the query must match exactly one entity (enabled-state filters included).</summary>
    public unsafe partial struct NativeQuery
    {
        /// <summary>
        /// Finds the only matching entity. Returns the number of matches seen, stopping at 2 (0, 1 or 2 = "more than one").
        /// </summary>
        private readonly int FindSingle(out ChunkHeader* chunk, out int row, out ArchetypeData* archetype)
        {
            chunk = null;
            row = -1;
            archetype = null;
            if (HostSync.Running(_world)) HostSync.Entities(_world, _query);
            WorldOps.UpdateMatches(_world, _query);
            QueryData* q = _query;
            FilterScratch scratch;
            int found = 0;
            for (int i = 0; i < q->MatchCount; i++)
            {
                ArchetypeData* a = q->Matches[i];
                int n = a->EntityCount;
                if (n == 0) continue;
                if (!WorldOps.HasFilter(q, a))
                {
                    found += n;
                    if (found > 1) return 2;
                    chunk = a->Chunks[0];
                    row = 0;
                    archetype = a;
                    continue;
                }
                EnableOps.Resolve(q, a, &scratch.Filter);
                for (int ci = 0; ci < a->ChunkCount; ci++)
                {
                    ChunkHeader* c = a->Chunks[ci];
                    int r = EnableOps.Evaluate(&scratch.Filter, a, c, scratch.Mask);
                    if (r == 0) continue;
                    int pass = r < 0 ? c->Count : EnableOps.CountMask(scratch.Mask, c->Count);
                    if (pass == 0) continue;
                    found += pass;
                    if (found > 1) return 2;
                    chunk = c;
                    archetype = a;
                    row = 0;
                    if (r > 0)
                        while (!EnableOps.Get(scratch.Mask, row)) row++;
                }
            }
            return found;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private readonly void GetSingleLocation(out ChunkHeader* chunk, out int row, out ArchetypeData* archetype)
        {
            if (FindSingle(out chunk, out row, out archetype) != 1) ThrowNotSingle();
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowNotSingle()
            => throw new InvalidOperationException("Singleton access requires the query to match exactly one entity.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowSingletonMissing()
            => throw new InvalidOperationException("The singleton entity does not have the requested component.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowSingletonKind()
            => throw new InvalidOperationException("A dynamic buffer singleton is read with GetSingletonBuffer; a plain component with GetSingleton.");

        /// <summary>True when exactly one entity matches (main thread).</summary>
        public readonly bool HasSingleton() => FindSingle(out _, out _, out _) == 1;

        /// <summary>The only matching entity. Throws when the query matches zero or several entities (main thread).</summary>
        public readonly Entity GetSingletonEntity()
        {
            GetSingleLocation(out ChunkHeader* c, out int row, out ArchetypeData* a);
            int idx = ((int*)((byte*)c + a->EntityOffset))[row];
            return new Entity(idx, _world->Entities[idx].Version);
        }

        /// <summary>The only matching entity, when exactly one matches.</summary>
        public readonly bool TryGetSingletonEntity(out Entity entity)
        {
            if (FindSingle(out ChunkHeader* c, out int row, out ArchetypeData* a) != 1)
            {
                entity = Entity.Null;
                return false;
            }
            int idx = ((int*)((byte*)c + a->EntityOffset))[row];
            entity = new Entity(idx, _world->Entities[idx].Version);
            return true;
        }

        private readonly byte* SingletonPtr(ComponentType type, bool bump, out bool found)
        {
            found = false;
            if (HostSync.Running(_world))
            {
                if (bump) HostSync.Write(_world, type.TypeIndex); else HostSync.Read(_world, type.TypeIndex);
            }
#if FRENT_SAFETY
            if (bump) SafetyRegistry.MainWrite(_world, type.TypeIndex); else SafetyRegistry.MainRead(_world, type.TypeIndex);
#endif
            if (FindSingle(out ChunkHeader* c, out int row, out ArchetypeData* a) != 1) return null;
            int col = WorldOps.ColumnOf(a, type.TypeIndex);
            if (col < 0) return null;
            found = true;
            if (bump) ((uint*)((byte*)c + ChunkHeader.VersionsOffset))[col] = _world->GlobalVersion;
            return (byte*)c + a->Offsets[col] + (nint)row * a->Sizes[col];
        }

        private readonly byte* SingletonPtrChecked(ComponentType type, bool bump)
        {
            if (HostSync.Running(_world))
            {
                if (bump) HostSync.Write(_world, type.TypeIndex); else HostSync.Read(_world, type.TypeIndex);
            }
#if FRENT_SAFETY
            if (bump) SafetyRegistry.MainWrite(_world, type.TypeIndex); else SafetyRegistry.MainRead(_world, type.TypeIndex);
#endif
            GetSingleLocation(out ChunkHeader* c, out int row, out ArchetypeData* a);
            int col = WorldOps.ColumnOf(a, type.TypeIndex);
            if (col < 0) ThrowSingletonMissing();
            if (bump) ((uint*)((byte*)c + ChunkHeader.VersionsOffset))[col] = _world->GlobalVersion;
            return (byte*)c + a->Offsets[col] + (nint)row * a->Sizes[col];
        }

        /// <summary>
        /// The singleton's <typeparamref name="T"/> by value. Throws (constant message) unless exactly one entity matches and
        /// it has the component. Main thread (reads <see cref="ComponentType{T}"/>).
        /// </summary>
        public readonly T GetSingleton<T>() where T : unmanaged => GetSingleton<T>(ComponentType<T>.Value);

        /// <summary>The singleton's component of <paramref name="type"/> by value (pointer code; Burst-compatible on the main thread).</summary>
        public readonly T GetSingleton<T>(ComponentType type) where T : unmanaged
        {
            if (type.IsBuffer) ThrowSingletonKind();
            if (type.Size == 0) { SingletonPtrChecked(type, false); return default; }
            return *(T*)SingletonPtrChecked(type, false);
        }

        /// <summary>
        /// Reference to the singleton's <typeparamref name="T"/> for writing; bumps the column's change version. Valid until
        /// the next structural change. Throws unless exactly one entity matches and it has the component.
        /// </summary>
        public readonly ref T GetSingletonRW<T>() where T : unmanaged => ref GetSingletonRW<T>(ComponentType<T>.Value);

        /// <summary>Reference to the singleton's component of <paramref name="type"/> for writing (bumps the change version).</summary>
        public readonly ref T GetSingletonRW<T>(ComponentType type) where T : unmanaged
        {
            if (type.IsBuffer || type.Size == 0) ThrowSingletonKind();
            return ref *(T*)SingletonPtrChecked(type, true);
        }

        /// <summary>Writes the singleton's <typeparamref name="T"/> and bumps its change version. Throws unless exactly one entity matches and has it.</summary>
        public readonly void SetSingleton<T>(in T value) where T : unmanaged => SetSingleton(ComponentType<T>.Value, value);

        /// <summary>Writes the singleton's component of <paramref name="type"/> and bumps its change version.</summary>
        public readonly void SetSingleton<T>(ComponentType type, in T value) where T : unmanaged
        {
            if (type.IsBuffer) ThrowSingletonKind();
            byte* p = SingletonPtrChecked(type, true);
            if (type.Size > 0) *(T*)p = value;
        }

        /// <summary>The singleton's <typeparamref name="T"/> when exactly one entity matches and has it; false otherwise (never throws for the count).</summary>
        public readonly bool TryGetSingleton<T>(out T value) where T : unmanaged => TryGetSingleton(ComponentType<T>.Value, out value);

        /// <summary>The singleton's component of <paramref name="type"/> when exactly one entity matches and has it.</summary>
        public readonly bool TryGetSingleton<T>(ComponentType type, out T value) where T : unmanaged
        {
            if (type.IsBuffer) ThrowSingletonKind();
            byte* p = SingletonPtr(type, false, out bool found);
            value = found && type.Size > 0 ? *(T*)p : default;
            return found;
        }

        /// <summary>
        /// The singleton's dynamic buffer of element type <typeparamref name="T"/>. Unless <paramref name="readOnly"/>, bumps
        /// the buffer column's change version. Throws unless exactly one entity matches and it has the buffer.
        /// </summary>
        public readonly DynamicBuffer<T> GetSingletonBuffer<T>(bool readOnly = false) where T : unmanaged
            => GetSingletonBuffer<T>(ComponentType<T>.Value, readOnly);

        /// <summary>The singleton's dynamic buffer of <paramref name="type"/> (see <see cref="GetSingletonBuffer{T}(bool)"/>).</summary>
        public readonly DynamicBuffer<T> GetSingletonBuffer<T>(ComponentType type, bool readOnly = false) where T : unmanaged
        {
            if (!type.IsBuffer || type.BufferElementSize != sizeof(T)) ThrowSingletonKind();
            byte* p = SingletonPtrChecked(type, !readOnly);
            return new DynamicBuffer<T>((BufferHeader*)p, _world, type.Size);
        }

        /// <summary>The singleton's dynamic buffer when exactly one entity matches and has it.</summary>
        public readonly bool TryGetSingletonBuffer<T>(out DynamicBuffer<T> buffer, bool readOnly = false) where T : unmanaged
        {
            ComponentType type = ComponentType<T>.Value;
            if (!type.IsBuffer) ThrowSingletonKind();
            byte* p = SingletonPtr(type, !readOnly, out bool found);
            buffer = found ? new DynamicBuffer<T>((BufferHeader*)p, _world, type.Size) : default;
            return found;
        }
    }

    /// <summary>
    /// Singleton access on the world: each call uses the world's cached query <c>With&lt;T&gt;</c> (enabled-state filtered,
    /// prefabs left out), which must match exactly one entity. Main thread.
    /// </summary>
    public unsafe partial struct NativeWorld
    {
        private readonly NativeQuery SingletonQuery(ComponentType type)
            => new NativeQuery(_data, PrefabOps.SingletonQuery(_data, type));

        /// <summary>True when exactly one entity has <typeparamref name="T"/> (enabled).</summary>
        public readonly bool HasSingleton<T>() where T : unmanaged => SingletonQuery(ComponentType<T>.Value).HasSingleton();

        /// <summary>The only entity with <typeparamref name="T"/>. Throws (constant message) when there are zero or several.</summary>
        public readonly Entity GetSingletonEntity<T>() where T : unmanaged => SingletonQuery(ComponentType<T>.Value).GetSingletonEntity();

        /// <summary>The only entity with <typeparamref name="T"/>, when exactly one has it.</summary>
        public readonly bool TryGetSingletonEntity<T>(out Entity entity) where T : unmanaged
            => SingletonQuery(ComponentType<T>.Value).TryGetSingletonEntity(out entity);

        /// <summary>The value of the only <typeparamref name="T"/> in the world. Throws when there are zero or several.</summary>
        public readonly T GetSingleton<T>() where T : unmanaged
        {
            ComponentType t = ComponentType<T>.Value;
            return SingletonQuery(t).GetSingleton<T>(t);
        }

        /// <summary>Reference to the only <typeparamref name="T"/> in the world for writing (bumps its change version).</summary>
        public readonly ref T GetSingletonRW<T>() where T : unmanaged
        {
            ComponentType t = ComponentType<T>.Value;
            return ref SingletonQuery(t).GetSingletonRW<T>(t);
        }

        /// <summary>Writes the only <typeparamref name="T"/> in the world (bumps its change version). Throws when there are zero or several.</summary>
        public readonly void SetSingleton<T>(in T value) where T : unmanaged
        {
            ComponentType t = ComponentType<T>.Value;
            SingletonQuery(t).SetSingleton(t, value);
        }

        /// <summary>The only <typeparamref name="T"/> in the world, when exactly one entity has it.</summary>
        public readonly bool TryGetSingleton<T>(out T value) where T : unmanaged
        {
            ComponentType t = ComponentType<T>.Value;
            return SingletonQuery(t).TryGetSingleton(t, out value);
        }

        /// <summary>The only dynamic buffer of element type <typeparamref name="T"/> in the world (bumps its change version unless <paramref name="readOnly"/>).</summary>
        public readonly DynamicBuffer<T> GetSingletonBuffer<T>(bool readOnly = false) where T : unmanaged
        {
            ComponentType t = ComponentType<T>.Value;
            return SingletonQuery(t).GetSingletonBuffer<T>(t, readOnly);
        }

        /// <summary>The only dynamic buffer of element type <typeparamref name="T"/>, when exactly one entity has it.</summary>
        public readonly bool TryGetSingletonBuffer<T>(out DynamicBuffer<T> buffer, bool readOnly = false) where T : unmanaged
            => SingletonQuery(ComponentType<T>.Value).TryGetSingletonBuffer(out buffer, readOnly);
    }
}
