using System;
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
            d.Options = opts;
            return d;
        }
    }

    public unsafe struct EntityQueryBuilder : IDisposable
    {
        internal QueryDesc _desc;

        public EntityQueryBuilder(Allocator allocator) => _desc = default;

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
            _desc.Options = opts;
            return this;
        }

        public EntityQueryBuilder Reset() { _desc = default; return this; }

        public EntityQueryBuilder AddAdditionalQuery() => this;

        public readonly EntityQuery Build(ref SystemState state) => state.GetEntityQuery(_desc);

        public readonly EntityQuery Build(EntityManager entityManager) => entityManager.CreateEntityQuery(_desc);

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

        public readonly bool IsEmpty
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                if (MultiSlot == 0) return Native.IsEmpty;
                NativeQuery[] all = Runtime->ManagedWorld.GetMultiQuery(MultiSlot);
                for (int i = 0; i < all.Length; i++)
                    if (!all[i].IsEmpty) return false;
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
            if (MultiSlot == 0) return Native.CalculateEntityCount();
            using NativeArray<Entity> unique = ToEntityArray(Allocator.Temp);
            return unique.Length;
        }

        public readonly int CalculateEntityCountWithoutFiltering() => Native.CalculateEntityCountWithoutFiltering();

        public readonly int CalculateChunkCount()
        {
            int count = 0;
            WorldOps.UpdateMatches(Native._world, Native._query);
            QueryData* q = Native._query;
            uint since = Native._changeVersion;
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

        public readonly int CalculateChunkCountWithoutFiltering()
        {
            int count = 0;
            WorldOps.UpdateMatches(Native._world, Native._query);
            QueryData* q = Native._query;
            for (int i = 0; i < q->MatchCount; i++)
            {
                ArchetypeData* a = q->Matches[i];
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
            if (MultiSlot != 0)
            {
                NativeQuery[] all = Runtime->ManagedWorld.GetMultiQuery(MultiSlot);
                using var set = new NativeHashSet<Entity>(32, Allocator.Temp);
                for (int qi = 0; qi < all.Length; qi++)
                {
                    int cnt = all[qi].CalculateEntityCount();
                    if (cnt <= 0) continue;
                    using var part = new NativeArray<Entity>(cnt, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
                    int copied = CopyEntities(all[qi], (Frent.Native.Entity*)part._buffer, cnt);
                    for (int k = 0; k < copied; k++) set.Add(part[k]);
                }
                return set.ToNativeArray(allocator);
            }
            int total = CalculateEntityCount();
            var arr = new NativeArray<Entity>(total, allocator, NativeArrayOptions.UninitializedMemory);
            if (total > 0)
                CopyEntities(Native, (Frent.Native.Entity*)arr._buffer, total);
            return arr;
        }

        public readonly NativeList<Entity> ToEntityListAsync(Allocator allocator, out JobHandle outDeps)
        {
            int total = CalculateEntityCount();
            var list = new NativeList<Entity>(total, allocator);
            list.ResizeUninitialized(total);
            if (total > 0)
                CopyEntities(Native, (Frent.Native.Entity*)list.GetUnsafePtr(), total);
            outDeps = default;
            return list;
        }

        public readonly NativeArray<T> ToComponentDataArray<T>(Allocator allocator) where T : unmanaged, IComponentData
        {
            int total = CalculateEntityCount();
            var arr = new NativeArray<T>(total, allocator, NativeArrayOptions.UninitializedMemory);
            var dst = (T*)arr._buffer;
            int k = 0;
            Frent.Native.ComponentType ct = ComponentType<T>.Value;
            ChunkIterator it = Native.GetChunkIterator();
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

        public readonly NativeArray<ArchetypeChunk> ToArchetypeChunkArray(Allocator allocator)
        {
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

        public readonly bool HasSingleton<T>() where T : unmanaged, IComponentData => Native.HasSingleton();
        public readonly Entity GetSingletonEntity() => Entity.FromNative(Native.GetSingletonEntity());
        public readonly bool TryGetSingletonEntity(out Entity entity)
        {
            bool ok = Native.TryGetSingletonEntity(out Frent.Native.Entity ne);
            entity = Entity.FromNative(ne);
            return ok;
        }
        public readonly T GetSingleton<T>() where T : unmanaged, IComponentData => Native.GetSingleton<T>();
        public readonly RefRW<T> GetSingletonRW<T>() where T : unmanaged, IComponentData
        {
            ref T r = ref Native.GetSingletonRW<T>();
            return new RefRW<T>((T*)Unsafe.AsPointer(ref r));
        }
        public readonly bool TryGetSingleton<T>(out T value) where T : unmanaged, IComponentData => Native.TryGetSingleton(out value);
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

        public readonly bool Equals(EntityQuery other) => Native._query == other.Native._query;
        public override readonly bool Equals(object? obj) => obj is EntityQuery o && Equals(o);
        public override readonly int GetHashCode() => ((IntPtr)Native._query).GetHashCode();
        public static bool operator ==(EntityQuery a, EntityQuery b) => a.Equals(b);
        public static bool operator !=(EntityQuery a, EntityQuery b) => !a.Equals(b);
    }
}
