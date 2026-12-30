using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Frent.Native;
using Unity.Collections;
using Unity.Jobs;
using JobHandle = Unity.Jobs.JobHandle;

namespace Unity.Entities
{
    [Flags]
    public enum EntityQueryOptions
    {
        Default = 0,
        IncludePrefab = 1,
        IncludeDisabledEntities = 2,
        IgnoreComponentEnabledState = 8,
        IncludeSystems = 16,
        IncludeMetaChunks = 32
    }

    public sealed class EntityQueryDesc
    {
        public ComponentType[] All { get; set; } = Array.Empty<ComponentType>();
        public ComponentType[] Any { get; set; } = Array.Empty<ComponentType>();
        public ComponentType[] None { get; set; } = Array.Empty<ComponentType>();
        public ComponentType[] Absent { get; set; } = Array.Empty<ComponentType>();
        public ComponentType[] Disabled { get; set; } = Array.Empty<ComponentType>();
        public ComponentType[] Present { get; set; } = Array.Empty<ComponentType>();
        public EntityQueryOptions Options { get; set; }

        internal QueryDesc ToNativeDesc()
        {
            var d = default(QueryDesc);
            if (All != null) for (int i = 0; i < All.Length; i++) d.AddAll(All[i].Native);
            if (Any != null) for (int i = 0; i < Any.Length; i++) d.AddAny(Any[i].Native);
            if (None != null) for (int i = 0; i < None.Length; i++) d.AddNone(None[i].Native);
            if (Absent != null) for (int i = 0; i < Absent.Length; i++) d.AddAbsent(Absent[i].Native);
            if (Disabled != null) for (int i = 0; i < Disabled.Length; i++) d.AddDisabled(Disabled[i].Native);
            if (Present != null) for (int i = 0; i < Present.Length; i++) d.AddPresent(Present[i].Native);
            QueryOptions opts = QueryOptions.Default;
            if ((Options & EntityQueryOptions.IgnoreComponentEnabledState) != 0) opts |= QueryOptions.IgnoreEnabledState;
            if ((Options & EntityQueryOptions.IncludePrefab) != 0) opts |= QueryOptions.IncludePrefab;
            if ((Options & EntityQueryOptions.IncludeDisabledEntities) != 0) opts |= QueryOptions.IncludeDisabled;
            d.Options = opts;
            return d;
        }
    }

    public unsafe struct EntityQueryBuilder : IDisposable
    {
        internal QueryDesc _desc;
        private List<QueryDesc>? _extra;

        public EntityQueryBuilder(Allocator allocator)
        {
            _desc = default;
            _extra = null;
        }

        public EntityQueryBuilder WithAll<T>() where T : unmanaged { _desc.AddAll(ComponentType<T>.Value); return this; }
        public EntityQueryBuilder WithAll<T1, T2>() where T1 : unmanaged where T2 : unmanaged
        { _desc.AddAll(ComponentType<T1>.Value); _desc.AddAll(ComponentType<T2>.Value); return this; }
        public EntityQueryBuilder WithAll<T1, T2, T3>() where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged
        { _desc.AddAll(ComponentType<T1>.Value); _desc.AddAll(ComponentType<T2>.Value); _desc.AddAll(ComponentType<T3>.Value); return this; }
        public EntityQueryBuilder WithAll<T1, T2, T3, T4>() where T1 : unmanaged where T2 : unmanaged where T3 : unmanaged where T4 : unmanaged
        { _desc.AddAll(ComponentType<T1>.Value); _desc.AddAll(ComponentType<T2>.Value); _desc.AddAll(ComponentType<T3>.Value); _desc.AddAll(ComponentType<T4>.Value); return this; }

        public EntityQueryBuilder WithAllRW<T>() where T : unmanaged { _desc.AddAll(ComponentType<T>.Value); return this; }
        public EntityQueryBuilder WithAllRW<T1, T2>() where T1 : unmanaged where T2 : unmanaged
        { _desc.AddAll(ComponentType<T1>.Value); _desc.AddAll(ComponentType<T2>.Value); return this; }

        public EntityQueryBuilder WithAny<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        public EntityQueryBuilder WithAny<T1, T2>() where T1 : unmanaged where T2 : unmanaged
        { _desc.AddAny(ComponentType<T1>.Value); _desc.AddAny(ComponentType<T2>.Value); return this; }
        public EntityQueryBuilder WithAnyRW<T>() where T : unmanaged { _desc.AddAny(ComponentType<T>.Value); return this; }
        /// <summary>Adds the unique component types from a native list to the existing Any clause.</summary>
        /// <remarks>Uses the native descriptor's existing matching semantics and 16-unique-type capacity.
        /// The input is not changed; an invalid or full descriptor is rejected without a partial update.</remarks>
        public EntityQueryBuilder WithAny<TList>(ref TList types) where TList : INativeList<ComponentType>
        {
            var next = _desc;
            for (int i = 0, count = types.Length; i < count; i++)
            {
                var type = types[i].Native;
                bool present = false;
                for (int j = 0; j < next.AnyCount; j++)
                {
                    if (next.GetAny(j) != type.TypeIndex) continue;
                    present = true;
                    break;
                }
                if (!present) next.AddAny(type);
            }
            _desc = next;
            return this;
        }

        public EntityQueryBuilder WithNone<T>() where T : unmanaged { _desc.AddNone(ComponentType<T>.Value); return this; }
        public EntityQueryBuilder WithNone<T1, T2>() where T1 : unmanaged where T2 : unmanaged
        { _desc.AddNone(ComponentType<T1>.Value); _desc.AddNone(ComponentType<T2>.Value); return this; }

        public EntityQueryBuilder WithAbsent<T>() where T : unmanaged { _desc.AddAbsent(ComponentType<T>.Value); return this; }
        public EntityQueryBuilder WithAbsent<T1, T2>() where T1 : unmanaged where T2 : unmanaged
        { _desc.AddAbsent(ComponentType<T1>.Value); _desc.AddAbsent(ComponentType<T2>.Value); return this; }

        public EntityQueryBuilder WithDisabled<T>() where T : unmanaged { _desc.AddDisabled(ComponentType<T>.Value); return this; }
        public EntityQueryBuilder WithDisabledRW<T>() where T : unmanaged { _desc.AddDisabled(ComponentType<T>.Value); return this; }

        public EntityQueryBuilder WithPresent<T>() where T : unmanaged { _desc.AddPresent(ComponentType<T>.Value); return this; }
        public EntityQueryBuilder WithPresentRW<T>() where T : unmanaged { _desc.AddPresent(ComponentType<T>.Value); return this; }

        public EntityQueryBuilder WithAllChunkComponent<T>() where T : unmanaged, IComponentData { _desc.AddAll(ChunkComponentType<T>.Value); return this; }
        public EntityQueryBuilder WithAllChunkComponentRW<T>() where T : unmanaged, IComponentData { _desc.AddAll(ChunkComponentType<T>.Value); return this; }
        public EntityQueryBuilder WithNoneChunkComponent<T>() where T : unmanaged, IComponentData { _desc.AddNone(ChunkComponentType<T>.Value); return this; }
        public EntityQueryBuilder WithAbsentChunkComponent<T>() where T : unmanaged, IComponentData { _desc.AddAbsent(ChunkComponentType<T>.Value); return this; }

        public EntityQueryBuilder WithOptions(EntityQueryOptions options)
        {
            QueryOptions opts = _desc.Options;
            if ((options & EntityQueryOptions.IgnoreComponentEnabledState) != 0) opts |= QueryOptions.IgnoreEnabledState;
            if ((options & EntityQueryOptions.IncludePrefab) != 0) opts |= QueryOptions.IncludePrefab;
            if ((options & EntityQueryOptions.IncludeDisabledEntities) != 0) opts |= QueryOptions.IncludeDisabled;
            _desc.Options = opts;
            return this;
        }

        public EntityQueryBuilder Reset()
        {
            _desc = default;
            _extra?.Clear();
            return this;
        }

        public EntityQueryBuilder AddAdditionalQuery()
        {
            _extra ??= new List<QueryDesc>(2);
            _extra.Add(_desc);
            _desc = default;
            return this;
        }

        public readonly EntityQuery Build(ref SystemState state) => Build(state.EntityManager);

        public readonly EntityQuery Build(EntityManager entityManager)
        {
            if (_extra == null || _extra.Count == 0)
                return entityManager.CreateEntityQuery(_desc);
            var descs = new QueryDesc[_extra.Count + 1];
            for (int i = 0; i < _extra.Count; i++) descs[i] = _extra[i];
            descs[_extra.Count] = _desc;
            return entityManager.CreateEntityQuery(descs);
        }

        public void Dispose() { }
    }

    public unsafe struct EntityQuery : IEquatable<EntityQuery>, IDisposable
    {
        internal NativeQuery Native;
        internal WorldRuntime* Runtime;
        internal readonly int MultiSlot;

        internal EntityQuery(NativeQuery native, WorldRuntime* runtime, int multiSlot = 0)
        {
            Native = native;
            Runtime = runtime;
            MultiSlot = multiSlot;
        }

        public readonly bool IsCreated => Native.IsCreated;

        internal readonly NativeQuery EffectiveNative
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                if (Native.HasChangeFilter || Native._query->OrderFilter != 0)
                    return Native.WithChangeVersion(Runtime != null ? Runtime->CurrentLastSystemVersion : 0u);
                return Native;
            }
        }

        public readonly bool IsEmpty
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                uint liveSince = Runtime != null ? Runtime->CurrentLastSystemVersion : 0u;
                if (MultiSlot == 0) return EffectiveNative.IsEmpty;
                NativeQuery[] all = Runtime->ManagedWorld.GetMultiQuery(MultiSlot);
                for (int i = 0; i < all.Length; i++)
                {
                    NativeQuery qi = (all[i].HasChangeFilter || all[i]._query->OrderFilter != 0) ? all[i].WithChangeVersion(liveSince) : all[i];
                    if (!qi.IsEmpty) return false;
                }
                return true;
            }
        }

        public readonly bool IsEmptyIgnoreFilter
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                if (MultiSlot != 0)
                {
                    NativeQuery[] all = Runtime->ManagedWorld.GetMultiQuery(MultiSlot);
                    for (int qi = 0; qi < all.Length; qi++)
                    {
                        WorldOps.UpdateMatches(all[qi]._world, all[qi]._query);
                        int mn = all[qi]._query->MatchCount;
                        ArchetypeData** mm = all[qi]._query->Matches;
                        for (int i = 0; i < mn; i++)
                            if (mm[i]->EntityCount > 0) return false;
                    }
                    return true;
                }
                WorldOps.UpdateMatches(Native._world, Native._query);
                int n = Native._query->MatchCount;
                ArchetypeData** m = Native._query->Matches;
                for (int i = 0; i < n; i++)
                    if (m[i]->EntityCount > 0) return false;
                return true;
            }
        }

        public readonly int CalculateEntityCount()
        {
            if (MultiSlot == 0) return EffectiveNative.CalculateEntityCount();
            using NativeArray<Entity> unique = ToEntityArray(Allocator.Temp);
            return unique.Length;
        }

        public readonly int CalculateEntityCountWithoutFiltering()
        {
            if (MultiSlot == 0) return Native.CalculateEntityCountWithoutFiltering();
            NativeQuery[] all = Runtime->ManagedWorld.GetMultiQuery(MultiSlot);
            var seen = new HashSet<IntPtr>();
            int total = 0;
            for (int qi = 0; qi < all.Length; qi++)
            {
                WorldOps.UpdateMatches(all[qi]._world, all[qi]._query);
                QueryData* q = all[qi]._query;
                for (int i = 0; i < q->MatchCount; i++)
                {
                    ArchetypeData* a = q->Matches[i];
                    if (seen.Add((IntPtr)a)) total += a->EntityCount;
                }
            }
            return total;
        }

        public readonly int CalculateChunkCount()
        {
            if (MultiSlot != 0)
            {
                uint liveSince = Runtime != null ? Runtime->CurrentLastSystemVersion : 0u;
                NativeQuery[] all = Runtime->ManagedWorld.GetMultiQuery(MultiSlot);
                var seen = new HashSet<(IntPtr, int)>();
                for (int qi = 0; qi < all.Length; qi++)
                {
                    NativeQuery nq = (all[qi].HasChangeFilter || all[qi]._query->OrderFilter != 0) ? all[qi].WithChangeVersion(liveSince) : all[qi];
                    CollectMatchingSubChunks(nq, seen);
                }
                return seen.Count;
            }
            return CountMatchingSubChunks(EffectiveNative);
        }

        private static int CountMatchingSubChunks(NativeQuery nq)
        {
            int count = 0;
            WorldOps.UpdateMatches(nq._world, nq._query);
            QueryData* q = nq._query;
            uint since = nq._changeVersion;
            var scratch = stackalloc byte[EnableOps.ScratchBytes];
            var filter = (ArchFilter*)scratch;
            var mask = (ulong*)Mem.AlignUp8(scratch + sizeof(ArchFilter));
            for (int i = 0; i < q->MatchCount; i++)
            {
                ArchetypeData* a = q->Matches[i];
                bool hasFilter = WorldOps.HasFilter(q, a);
                if (hasFilter) EnableOps.Resolve(q, a, filter, since);
                for (int ci = 0; ci < a->ChunkCount; ci++)
                {
                    ChunkHeader* c = a->Chunks[ci];
                    int physCount = c->Count;
                    if (physCount == 0) continue;
                    int r = hasFilter ? EnableOps.Evaluate(filter, a, c, mask) : -1;
                    if (r == 0) continue;
                    int subCount = (physCount + ArchetypeChunk.MaxEntitiesPerChunk - 1) >> 7;
                    if (r < 0)
                    {
                        count += subCount;
                    }
                    else
                    {
                        for (int s = 0; s < subCount; s++)
                        {
                            ulong m0 = mask[s * 2];
                            ulong m1 = ((s * 2 + 1) < ((physCount + 63) >> 6)) ? mask[s * 2 + 1] : 0UL;
                            if ((m0 | m1) != 0) count++;
                        }
                    }
                }
            }
            return count;
        }

        private static void CollectMatchingSubChunks(NativeQuery nq, HashSet<(IntPtr, int)> seen)
        {
            WorldOps.UpdateMatches(nq._world, nq._query);
            QueryData* q = nq._query;
            uint since = nq._changeVersion;
            var scratch = stackalloc byte[EnableOps.ScratchBytes];
            var filter = (ArchFilter*)scratch;
            var mask = (ulong*)Mem.AlignUp8(scratch + sizeof(ArchFilter));
            for (int i = 0; i < q->MatchCount; i++)
            {
                ArchetypeData* a = q->Matches[i];
                bool hasFilter = WorldOps.HasFilter(q, a);
                if (hasFilter) EnableOps.Resolve(q, a, filter, since);
                for (int ci = 0; ci < a->ChunkCount; ci++)
                {
                    ChunkHeader* c = a->Chunks[ci];
                    int physCount = c->Count;
                    if (physCount == 0) continue;
                    int r = hasFilter ? EnableOps.Evaluate(filter, a, c, mask) : -1;
                    if (r == 0) continue;
                    int subCount = (physCount + ArchetypeChunk.MaxEntitiesPerChunk - 1) >> 7;
                    if (r < 0)
                    {
                        for (int s = 0; s < subCount; s++)
                            seen.Add(((IntPtr)c, s * ArchetypeChunk.MaxEntitiesPerChunk));
                    }
                    else
                    {
                        for (int s = 0; s < subCount; s++)
                        {
                            ulong m0 = mask[s * 2];
                            ulong m1 = ((s * 2 + 1) < ((physCount + 63) >> 6)) ? mask[s * 2 + 1] : 0UL;
                            if ((m0 | m1) != 0) seen.Add(((IntPtr)c, s * ArchetypeChunk.MaxEntitiesPerChunk));
                        }
                    }
                }
            }
        }

        public readonly int CalculateChunkCountWithoutFiltering()
        {
            if (MultiSlot != 0)
            {
                NativeQuery[] all = Runtime->ManagedWorld.GetMultiQuery(MultiSlot);
                var seen = new HashSet<IntPtr>();
                int total = 0;
                for (int qi = 0; qi < all.Length; qi++)
                {
                    WorldOps.UpdateMatches(all[qi]._world, all[qi]._query);
                    QueryData* q = all[qi]._query;
                    for (int i = 0; i < q->MatchCount; i++)
                    {
                        ArchetypeData* a = q->Matches[i];
                        if (!seen.Add((IntPtr)a)) continue;
                        for (int ci = 0; ci < a->ChunkCount; ci++)
                        {
                            int physCount = a->Chunks[ci]->Count;
                            total += (physCount + ArchetypeChunk.MaxEntitiesPerChunk - 1) >> 7;
                        }
                    }
                }
                return total;
            }
            int count = 0;
            WorldOps.UpdateMatches(Native._world, Native._query);
            QueryData* single = Native._query;
            for (int i = 0; i < single->MatchCount; i++)
            {
                ArchetypeData* a = single->Matches[i];
                for (int ci = 0; ci < a->ChunkCount; ci++)
                {
                    int physCount = a->Chunks[ci]->Count;
                    count += (physCount + ArchetypeChunk.MaxEntitiesPerChunk - 1) >> 7;
                }
            }
            return count;
        }

        public readonly NativeArray<int> CalculateBaseEntityIndexArray(Allocator allocator)
        {
            int subTotal = CalculateChunkCountWithoutFiltering();
            var arr = new NativeArray<int>(subTotal, allocator, NativeArrayOptions.UninitializedMemory);
            int* dst = (int*)arr._buffer;
            WorldOps.UpdateMatches(Native._world, Native._query);
            QueryData* q = Native._query;
            int idx = 0;
            int running = 0;
            for (int i = 0; i < q->MatchCount; i++)
            {
                ArchetypeData* a = q->Matches[i];
                for (int ci = 0; ci < a->ChunkCount; ci++)
                {
                    int physCount = a->Chunks[ci]->Count;
                    for (int baseRow = 0; baseRow < physCount; baseRow += ArchetypeChunk.MaxEntitiesPerChunk)
                    {
                        int take = physCount - baseRow;
                        if (take > ArchetypeChunk.MaxEntitiesPerChunk) take = ArchetypeChunk.MaxEntitiesPerChunk;
                        dst[idx++] = running;
                        running += take;
                    }
                }
            }
            return arr;
        }

        public readonly NativeArray<int> CalculateBaseEntityIndexArrayAsync(Allocator allocator, JobHandle inputDeps, out JobHandle outDeps)
        {
            inputDeps.Complete();
            outDeps = default;
            return CalculateBaseEntityIndexArray(allocator);
        }

        internal static int CopyEntities(NativeQuery q, Frent.Native.Entity* dst, int max)
        {
            int k = 0;
            ChunkIterator it = q.GetChunkIterator();
            ulong* mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            while (it.MoveNext() && k < max)
            {
                ChunkView ch = it.Current;
                ChunkEntities es = ch.Entities;
                if (!ch.GetEnabledMask(mask))
                {
                    int take = ch.Count;
                    if (k + take > max) take = max - k;
                    for (int row = 0; row < take; row++) dst[k++] = es[row];
                }
                else
                {
                    for (int row = 0; row < ch.Count && k < max; row++)
                        if ((mask[row >> 6] & (1UL << (row & 63))) != 0) dst[k++] = es[row];
                }
            }
            return k;
        }

        public readonly NativeArray<Entity> ToEntityArray(Allocator allocator)
        {
            uint liveSince = Runtime != null ? Runtime->CurrentLastSystemVersion : 0u;
            if (MultiSlot != 0)
            {
                NativeQuery[] all = Runtime->ManagedWorld.GetMultiQuery(MultiSlot);
                using var set = new NativeHashSet<Entity>(32, Allocator.Temp);
                for (int qi = 0; qi < all.Length; qi++)
                {
                    NativeQuery nq = (all[qi].HasChangeFilter || all[qi]._query->OrderFilter != 0) ? all[qi].WithChangeVersion(liveSince) : all[qi];
                    int cnt = nq.CalculateEntityCount();
                    if (cnt <= 0) continue;
                    using var part = new NativeArray<Entity>(cnt, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                    int copied = CopyEntities(nq, (Frent.Native.Entity*)part._buffer, cnt);
                    for (int k = 0; k < copied; k++) set.Add(part[k]);
                }
                return set.ToNativeArray(allocator);
            }
            NativeQuery eff = EffectiveNative;
            int total = eff.CalculateEntityCount();
            var arr = new NativeArray<Entity>(total, allocator, NativeArrayOptions.UninitializedMemory);
            if (total > 0)
                CopyEntities(eff, (Frent.Native.Entity*)arr._buffer, total);
            return arr;
        }

        public readonly NativeList<Entity> ToEntityListAsync(Allocator allocator, out JobHandle outDeps)
        {
            using NativeArray<Entity> arr = ToEntityArray(Allocator.Temp);
            var list = new NativeList<Entity>(arr.Length, allocator);
            list.ResizeUninitialized(arr.Length);
            if (arr.Length > 0)
                Buffer.MemoryCopy(arr._buffer, list.GetUnsafePtr(), (long)arr.Length * sizeof(Entity), (long)arr.Length * sizeof(Entity));
            outDeps = default;
            return list;
        }

        public readonly NativeArray<T> ToComponentDataArray<T>(Allocator allocator) where T : unmanaged, IComponentData
        {
            if (MultiSlot != 0)
            {
                using NativeArray<Entity> ents = ToEntityArray(Allocator.Temp);
                var result = new NativeArray<T>(ents.Length, allocator, NativeArrayOptions.UninitializedMemory);
                var dstMulti = (T*)result._buffer;
                Frent.Native.ComponentType ctMulti = ComponentType<T>.Value;
                for (int i = 0; i < ents.Length; i++)
                {
                    EntityRecord* r = WorldOps.GetRecordChecked(Native._world, ents[i].ToNative());
                    ChunkSlot s = Native._world->ChunkTable[r->ChunkId];
                    int off = WorldOps.OffsetOf(s.Archetype, ctMulti.TypeIndex);
                    if (off < 0) WorldOps.ThrowMissing(ents[i].ToNative(), ctMulti.TypeIndex);
                    dstMulti[i] = *((T*)((byte*)s.Chunk + off) + r->Row);
                }
                return result;
            }
            NativeQuery eff = EffectiveNative;
            int total = eff.CalculateEntityCount();
            var arr = new NativeArray<T>(total, allocator, NativeArrayOptions.UninitializedMemory);
            var dst = (T*)arr._buffer;
            int k = 0;
            Frent.Native.ComponentType ct = ComponentType<T>.Value;
            ChunkIterator it = eff.GetChunkIterator();
            var mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            while (it.MoveNext())
            {
                ChunkView ch = it.Current;
                T* src = ch.GetComponents<T>(ct);
                if (src == null) continue;
                bool masked = ch.GetEnabledMask(mask);
                if (!masked)
                {
                    Buffer.MemoryCopy(src, dst + k, (long)ch.Count * sizeof(T), (long)ch.Count * sizeof(T));
                    k += ch.Count;
                }
                else
                {
                    for (int row = 0; row < ch.Count; row++)
                        if ((mask[row >> 6] & (1UL << (row & 63))) != 0) dst[k++] = src[row];
                }
            }
            return arr;
        }

        public readonly void CopyFromComponentDataArray<T>(NativeArray<T> componentDataArray) where T : unmanaged, IComponentData
        {
            if (!IsCreated) throw new InvalidOperationException("The query is not created.");
            RequireCopyFilter(Native);
            Frent.Native.ComponentType ct = ComponentType<T>.Value;
            if (ct.Kind != ComponentKind.Component || ct.Size != sizeof(T))
                throw new InvalidOperationException("The component type has no per-entity data column.");

            if (MultiSlot != 0)
            {
                NativeQuery[] all = Runtime->ManagedWorld.GetMultiQuery(MultiSlot);
                if (Native._query != all[0]._query)
                    throw new NotSupportedException("Filters changed on a multi-query handle are not supported by component array copy.");
                bool required = true;
                for (int i = 0; i < all.Length; i++)
                {
                    RequireCopyFilter(all[i]);
                    required &= CopyTypeRequired(all[i].Desc, ct.TypeIndex);
                }
                CompleteDependency();
                using NativeArray<Entity> entities = ToEntityArray(Allocator.Temp);
                RequireCopyLength(componentDataArray, entities.Length);
                NativeWorld world = Native.World;
                if (!required)
                    for (int i = 0; i < entities.Length; i++)
                        if (!world.HasComponent<T>(entities[i].ToNative()))
                            throw new InvalidOperationException("A matching entity lacks the component type.");
                for (int i = 0; i < entities.Length; i++)
                {
                    T value = componentDataArray[i];
                    world.SetComponent(entities[i].ToNative(), in value);
                }
                return;
            }

            CompleteDependency();
            NativeQuery eff = EffectiveNative;
            bool typeRequired = CopyTypeRequired(eff.Desc, ct.TypeIndex);
            RequireCopyLength(componentDataArray, eff.CalculateEntityCount());
            if (componentDataArray.Length == 0) return;
            var mask = stackalloc ulong[ChunkView.EnabledMaskWords];
            if (!typeRequired)
            {
                ChunkIterator check = eff.GetChunkIterator();
                while (check.MoveNext())
                {
                    ChunkView ch = check.Current;
                    if (ch.Has(ct)) continue;
                    if (!ch.GetEnabledMask(mask) || EnableOps.CountMask(mask, ch.Count) != 0)
                        throw new InvalidOperationException("A matching entity lacks the component type.");
                }
            }

            T* src = (T*)componentDataArray._buffer;
            uint version = eff.World.GlobalVersion;
            int k = 0;
            ChunkIterator it = eff.GetChunkIterator();
            while (it.MoveNext())
            {
                ChunkView ch = it.Current;
                var rows = new Frent.Native.ChunkEntityEnumerator(ch.GetEnabledMask(mask), mask, ch.Count);
                int before = k;
                T* dst = ch.GetComponents<T>(ct);
                while (rows.NextRun(out int start, out int end))
                {
                    int count = end - start;
                    long bytes = (long)count * sizeof(T);
                    Buffer.MemoryCopy(src + k, dst + start, bytes, bytes);
                    k += count;
                }
                if (k != before) ch.MarkChanged(ct, version);
            }
        }

        private static void RequireCopyFilter(NativeQuery query)
        {
            if (query._query->OrderFilter != 0 && !query.HasChangeFilter)
                throw new NotSupportedException("Order-only filters are not supported by component array copy.");
        }

        private static bool CopyTypeRequired(QueryDesc desc, int type)
        {
            for (int i = 0; i < desc.AllCount; i++) if (desc.GetAll(i) == type) return true;
            for (int i = 0; i < desc.PresentCount; i++) if (desc.GetPresent(i) == type) return true;
            for (int i = 0; i < desc.DisabledCount; i++) if (desc.GetDisabled(i) == type) return true;
            for (int i = 0; i < desc.AnyCount; i++) if (desc.GetAny(i) == type) return desc.AnyCount == 1;
            throw new InvalidOperationException("The component type is not part of the query.");
        }

        private static void RequireCopyLength<T>(NativeArray<T> componentDataArray, int count) where T : unmanaged
        {
            if (!componentDataArray.IsCreated || componentDataArray.Length != count)
                throw new ArgumentException("The array must be created and have one element per matching entity.", nameof(componentDataArray));
        }

        public readonly NativeArray<ArchetypeChunk> ToArchetypeChunkArray(Allocator allocator)
        {
            if (MultiSlot != 0)
            {
                using NativeList<ArchetypeChunk> tmp = ToArchetypeChunkList(Allocator.Temp);
                var outArr = new NativeArray<ArchetypeChunk>(tmp.Length, allocator, NativeArrayOptions.UninitializedMemory);
                if (tmp.Length > 0)
                    Buffer.MemoryCopy(tmp.GetUnsafePtr(), outArr._buffer, (long)tmp.Length * sizeof(ArchetypeChunk), (long)tmp.Length * sizeof(ArchetypeChunk));
                return outArr;
            }
            int total = CalculateChunkCountWithoutFiltering();
            var arr = new NativeArray<ArchetypeChunk>(total, allocator, NativeArrayOptions.UninitializedMemory);
            var dst = (ArchetypeChunk*)arr._buffer;
            int idx = 0;
            WorldOps.UpdateMatches(Native._world, Native._query);
            QueryData* q = Native._query;
            for (int i = 0; i < q->MatchCount; i++)
            {
                ArchetypeData* a = q->Matches[i];
                for (int ci = 0; ci < a->ChunkCount; ci++)
                {
                    ChunkHeader* c = a->Chunks[ci];
                    int physCount = c->Count;
                    for (int baseRow = 0; baseRow < physCount; baseRow += ArchetypeChunk.MaxEntitiesPerChunk)
                    {
                        int take = physCount - baseRow;
                        if (take > ArchetypeChunk.MaxEntitiesPerChunk) take = ArchetypeChunk.MaxEntitiesPerChunk;
                        dst[idx++] = new ArchetypeChunk(c, a, baseRow, take);
                    }
                }
            }
            return arr;
        }

        public readonly void ToArchetypeChunkList(NativeList<ArchetypeChunk> list)
        {
            if (MultiSlot != 0)
            {
                NativeQuery[] all = Runtime->ManagedWorld.GetMultiQuery(MultiSlot);
                var seen = new HashSet<IntPtr>();
                for (int qi = 0; qi < all.Length; qi++)
                {
                    WorldOps.UpdateMatches(all[qi]._world, all[qi]._query);
                    QueryData* mq = all[qi]._query;
                    for (int i = 0; i < mq->MatchCount; i++)
                    {
                        ArchetypeData* a = mq->Matches[i];
                        if (!seen.Add((IntPtr)a)) continue;
                        for (int ci = 0; ci < a->ChunkCount; ci++)
                        {
                            ChunkHeader* c = a->Chunks[ci];
                            int physCount = c->Count;
                            for (int baseRow = 0; baseRow < physCount; baseRow += ArchetypeChunk.MaxEntitiesPerChunk)
                            {
                                int take = physCount - baseRow;
                                if (take > ArchetypeChunk.MaxEntitiesPerChunk) take = ArchetypeChunk.MaxEntitiesPerChunk;
                                list.Add(new ArchetypeChunk(c, a, baseRow, take));
                            }
                        }
                    }
                }
                return;
            }
            WorldOps.UpdateMatches(Native._world, Native._query);
            QueryData* q = Native._query;
            for (int i = 0; i < q->MatchCount; i++)
            {
                ArchetypeData* a = q->Matches[i];
                for (int ci = 0; ci < a->ChunkCount; ci++)
                {
                    ChunkHeader* c = a->Chunks[ci];
                    int physCount = c->Count;
                    for (int baseRow = 0; baseRow < physCount; baseRow += ArchetypeChunk.MaxEntitiesPerChunk)
                    {
                        int take = physCount - baseRow;
                        if (take > ArchetypeChunk.MaxEntitiesPerChunk) take = ArchetypeChunk.MaxEntitiesPerChunk;
                        list.Add(new ArchetypeChunk(c, a, baseRow, take));
                    }
                }
            }
        }

        public readonly NativeList<ArchetypeChunk> ToArchetypeChunkList(Allocator allocator)
        {
            int total = CalculateChunkCountWithoutFiltering();
            var list = new NativeList<ArchetypeChunk>(total, allocator);
            ToArchetypeChunkList(list);
            return list;
        }

        public readonly bool HasSingleton<T>() where T : unmanaged, IComponentData
        {
            if (MultiSlot != 0)
            {
                NativeQuery[]? queries = GetUnfilteredMultiSingletonQueries();
                if (queries != null && EveryClauseRequiresSingletonType<T>(queries))
                    return TryGetMultiSingletonEntity(queries, out _);
            }
            return Native.HasSingleton();
        }

        private static bool EveryClauseRequiresSingletonType<T>(NativeQuery[] queries, bool requireNonzeroData = false) where T : unmanaged, IComponentData
        {
            QueryDesc first = queries[0].Desc;
            int typeIndex = 0;
            for (int i = 0; i < first.AllCount; i++)
            {
                int index = first.GetAll(i);
                if (Frent.Native.ComponentType.GetManagedType(index) != typeof(T)) continue;
                var type = Frent.Native.TypeRegistry.Get(index);
                if (!type.IsValid || type.Kind != ComponentKind.Component || type.IsEnableable || (requireNonzeroData && type.Size == 0)) return false;
                typeIndex = index;
                break;
            }
            if (typeIndex == 0) return false;
            for (int i = 1; i < queries.Length; i++)
            {
                QueryDesc desc = queries[i].Desc;
                bool found = false;
                for (int j = 0; j < desc.AllCount; j++)
                {
                    if (desc.GetAll(j) != typeIndex) continue;
                    found = true;
                    break;
                }
                if (!found) return false;
            }
            return true;
        }

        public readonly Entity GetSingletonEntity()
        {
            if (MultiSlot != 0)
            {
                NativeQuery[]? queries = GetUnfilteredMultiSingletonQueries();
                if (queries != null)
                {
                    if (TryGetMultiSingletonEntity(queries, out Entity entity)) return entity;
                    throw new InvalidOperationException("Singleton access requires the query to match exactly one entity.");
                }
            }
            return Entity.FromNative(Native.GetSingletonEntity());
        }

        public readonly bool TryGetSingletonEntity(out Entity entity)
        {
            if (MultiSlot != 0)
            {
                NativeQuery[]? queries = GetUnfilteredMultiSingletonQueries();
                if (queries != null) return TryGetMultiSingletonEntity(queries, out entity);
            }
            bool ok = Native.TryGetSingletonEntity(out Frent.Native.Entity ne);
            entity = Entity.FromNative(ne);
            return ok;
        }

        private readonly NativeQuery[]? GetUnfilteredMultiSingletonQueries()
        {
            if (HasFilter()) return null;
            NativeQuery[] queries = Runtime->ManagedWorld.GetMultiQuery(MultiSlot);
            foreach (NativeQuery query in queries)
                if (new EntityQuery(query, Runtime).HasFilter()) return null;
            return queries;
        }

        private static bool TryGetMultiSingletonEntity(NativeQuery[] queries, out Entity entity)
        {
            entity = Entity.Null;
            Entity selected = Entity.Null;
            bool found = false;
            foreach (NativeQuery query in queries)
            {
                var matches = query.Entities.GetEnumerator();
                if (!matches.MoveNext()) continue;
                Entity current = Entity.FromNative(matches.Current);
                if (matches.MoveNext() || (found && current != selected)) return false;
                selected = current;
                found = true;
            }
            entity = selected;
            return found;
        }
        private readonly bool TryGetMultiSingletonValue<T>(NativeQuery[] queries, out T value, out bool singleton) where T : unmanaged, IComponentData
        {
            bool first = Native.TryGetSingleton<T>(out T firstValue);
            singleton = TryGetMultiSingletonEntity(queries, out Entity entity);
            if (!singleton)
            {
                value = default;
                return false;
            }
            if (first)
            {
                value = firstValue;
                return true;
            }
            return Native.World.TryGetComponent<T>(entity.ToNative(), out value);
        }

        public readonly T GetSingleton<T>() where T : unmanaged, IComponentData
        {
            if (MultiSlot != 0)
            {
                NativeQuery[]? queries = GetUnfilteredMultiSingletonQueries();
                if (queries != null && EveryClauseRequiresSingletonType<T>(queries, requireNonzeroData: true))
                {
                    if (TryGetMultiSingletonValue<T>(queries, out T value, out bool singleton)) return value;
                    if (!singleton)
                        throw new InvalidOperationException("Singleton access requires the query to match exactly one entity.");
                    throw new InvalidOperationException("The singleton entity does not have the requested component.");
                }
            }
            return Native.GetSingleton<T>();
        }
        public readonly RefRW<T> GetSingletonRW<T>() where T : unmanaged, IComponentData
        {
            ref T r = ref Native.GetSingletonRW<T>();
            return new RefRW<T>((T*)Unsafe.AsPointer(ref r));
        }
        public readonly bool TryGetSingleton<T>(out T value) where T : unmanaged, IComponentData
        {
            if (MultiSlot != 0)
            {
                NativeQuery[]? queries = GetUnfilteredMultiSingletonQueries();
                if (queries != null && EveryClauseRequiresSingletonType<T>(queries, requireNonzeroData: true))
                    return TryGetMultiSingletonValue<T>(queries, out value, out _);
            }
            return Native.TryGetSingleton(out value);
        }
        public readonly bool TryGetSingletonRW<T>(out RefRW<T> value) where T : unmanaged, IComponentData
        {
            if (Native.TryGetSingletonEntity(out Frent.Native.Entity ne))
            {
                EntityRecord* rec = WorldOps.GetRecordChecked(Native._world, ne);
                ChunkSlot slot = Native._world->ChunkTable[rec->ChunkId];
                Frent.Native.ComponentType ct = ComponentType<T>.Value;
                int col = WorldOps.ColumnOf(slot.Archetype, ct.TypeIndex);
                if (col >= 0)
                {
                    ((uint*)((byte*)slot.Chunk + ChunkHeader.VersionsOffset))[col] = Native._world->GlobalVersion;
                    value = new RefRW<T>((T*)((byte*)slot.Chunk + slot.Archetype->Offsets[col]) + rec->Row);
                    return true;
                }
            }
            value = default;
            return false;
        }
        public readonly void SetSingleton<T>(T value) where T : unmanaged, IComponentData => Native.SetSingleton(in value);
        public readonly DynamicBuffer<T> GetSingletonBuffer<T>(bool isReadOnly = false) where T : unmanaged, IBufferElementData
            => new DynamicBuffer<T>(Native.GetSingletonBuffer<T>(isReadOnly));
        public readonly bool TryGetSingletonBuffer<T>(out DynamicBuffer<T> buffer, bool isReadOnly = false) where T : unmanaged, IBufferElementData
        {
            bool ok = Native.TryGetSingletonBuffer(out Frent.Native.DynamicBuffer<T> nb, isReadOnly);
            buffer = new DynamicBuffer<T>(nb);
            return ok;
        }

        public void SetSharedComponentFilter<T>(T sharedComponent1) where T : unmanaged, ISharedComponentData
            => Native.SetSharedComponentFilter(sharedComponent1);

        public void SetSharedComponentFilter<T1, T2>(T1 sharedComponent1, T2 sharedComponent2)
            where T1 : unmanaged, ISharedComponentData where T2 : unmanaged, ISharedComponentData
            => Native.SetSharedComponentFilter(sharedComponent1, sharedComponent2);

        public void ResetFilter()
        {
            Native.ResetFilter();
            Native = Native.WithChangeVersion(0);
        }

        public void SetChangedVersionFilter(ComponentType componentType)
        {
            QueryDesc d = Native.Desc;
            d.AddChangeFilter(componentType.Native);
            Native = new NativeQuery(Native._world, WorldOps.GetOrCreateQuery(Native._world, d)).WithChangeVersion(Runtime->CurrentLastSystemVersion);
        }

        public void SetChangedVersionFilter(ComponentType[] componentTypes)
        {
            if (componentTypes == null || componentTypes.Length == 0) return;
            QueryDesc d = Native.Desc;
            for (int i = 0; i < componentTypes.Length; i++) d.AddChangeFilter(componentTypes[i].Native);
            Native = new NativeQuery(Native._world, WorldOps.GetOrCreateQuery(Native._world, d)).WithChangeVersion(Runtime->CurrentLastSystemVersion);
        }

        public void AddChangedVersionFilter(ComponentType componentType) => SetChangedVersionFilter(componentType);

        public void SetOrderVersionFilter()
        {
            QueryDesc d = Native.Desc;
            d.SetOrderVersionFilter();
            Native = new NativeQuery(Native._world, WorldOps.GetOrCreateQuery(Native._world, d)).WithChangeVersion(Runtime->CurrentLastSystemVersion);
        }

        public void AddOrderVersionFilter() => SetOrderVersionFilter();

        public readonly bool HasFilter() => Native.HasChangeFilter || Native._query->Desc.SharedFilterCount > 0 || Native._query->OrderFilter != 0;

        public readonly void CompleteDependency() => Runtime->CompleteAllJobs();
        public readonly JobHandle GetDependency() => Runtime->LastDependency;
        public readonly void AddDependency(JobHandle dep) => Runtime->LastDependency = JobHandle.CombineDependencies(Runtime->LastDependency, dep);

        public readonly void Dispose() { }

        public readonly bool Equals(EntityQuery other) => Native._query == other.Native._query && MultiSlot == other.MultiSlot;
        public override readonly bool Equals(object? obj) => obj is EntityQuery o && Equals(o);
        public override readonly int GetHashCode() => HashCode.Combine(((IntPtr)Native._query).GetHashCode(), MultiSlot);
        public static bool operator ==(EntityQuery a, EntityQuery b) => a.Equals(b);
        public static bool operator !=(EntityQuery a, EntityQuery b) => !a.Equals(b);
    }
}
