using System;
using System.ComponentModel;

namespace Frent.Native
{
    /// <summary>
    /// Marks a <c>partial struct</c> as a per-entity job for the Frent.Native.Generator source generator (Unity: IJobEntity).
    /// Declare one <c>Execute</c> method whose parameters say what the job reads and writes:
    /// <c>ref T</c> (read-write component), <c>in T</c> (read-only component), <see cref="DynamicBuffer{T}"/> (by value or
    /// <c>ref</c>: read-write, <c>in</c>: read-only), <see cref="Entity"/>, and <c>int</c> parameters marked
    /// <see cref="EntityIndexInQueryAttribute"/>, <see cref="ChunkIndexInQueryAttribute"/> or
    /// <see cref="EntityIndexInChunkAttribute"/>. The generator adds a chunk-level implementation of
    /// <see cref="IChunkJob"/> plus <c>Run</c>, <c>ScheduleParallel</c>, <c>GetQueryDesc</c>, <c>CreateQuery</c>,
    /// <c>GetSystemDesc</c> and <c>Prepare</c>. Without the generator this interface does nothing.
    /// </summary>
    public interface IJobEntity
    {
    }

    /// <summary>Extra types the job's query requires (enabled, for enableable types), on top of the Execute parameters.</summary>
    [AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class WithAllAttribute : Attribute
    {
        /// <summary>The component types.</summary>
        public Type[] Types { get; }
        /// <summary>Requires every type in <paramref name="types"/>.</summary>
        public WithAllAttribute(params Type[] types) => Types = types;
    }

    /// <summary>Types that exclude an entity from the job's query (absent, or present and disabled for enableable types).</summary>
    [AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class WithNoneAttribute : Attribute
    {
        /// <summary>The component types.</summary>
        public Type[] Types { get; }
        /// <summary>Excludes every type in <paramref name="types"/>.</summary>
        public WithNoneAttribute(params Type[] types) => Types = types;
    }

    /// <summary>The job's query requires at least one of these types (enabled, for enableable types).</summary>
    [AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class WithAnyAttribute : Attribute
    {
        /// <summary>The component types.</summary>
        public Type[] Types { get; }
        /// <summary>Requires at least one type in <paramref name="types"/>.</summary>
        public WithAnyAttribute(params Type[] types) => Types = types;
    }

    /// <summary>
    /// Enableable types that must be present and disabled. An Execute parameter of such a type reads or writes the
    /// disabled component.
    /// </summary>
    [AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class WithDisabledAttribute : Attribute
    {
        /// <summary>The component types.</summary>
        public Type[] Types { get; }
        /// <summary>Requires every type in <paramref name="types"/> to be present and disabled.</summary>
        public WithDisabledAttribute(params Type[] types) => Types = types;
    }

    /// <summary>
    /// Types that must be present, enabled or not. An Execute parameter of such a type is passed whatever its enabled
    /// state.
    /// </summary>
    [AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class WithPresentAttribute : Attribute
    {
        /// <summary>The component types.</summary>
        public Type[] Types { get; }
        /// <summary>Requires every type in <paramref name="types"/> to be present.</summary>
        public WithPresentAttribute(params Type[] types) => Types = types;
    }

    /// <summary>Options of the job's query, for example <see cref="QueryOptions.IgnoreEnabledState"/>.</summary>
    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class WithOptionsAttribute : Attribute
    {
        /// <summary>The query options.</summary>
        public QueryOptions Options { get; }
        /// <summary>Sets the query options.</summary>
        public WithOptionsAttribute(QueryOptions options) => Options = options;
    }

    /// <summary>
    /// On an <c>int</c> parameter of an <see cref="IJobEntity"/> Execute method: the index of the entity among the
    /// entities the query passes (0..n-1, in chunk order), the same in serial and parallel runs.
    /// </summary>
    [AttributeUsage(AttributeTargets.Parameter)]
    public sealed class EntityIndexInQueryAttribute : Attribute
    {
    }

    /// <summary>
    /// On an <c>int</c> parameter of an <see cref="IJobEntity"/> Execute method: the index of the entity's chunk in the
    /// query (the <c>chunkIndexInQuery</c> of <see cref="IChunkJob"/>), a good command-buffer sort key.
    /// </summary>
    [AttributeUsage(AttributeTargets.Parameter)]
    public sealed class ChunkIndexInQueryAttribute : Attribute
    {
    }

    /// <summary>On an <c>int</c> parameter of an <see cref="IJobEntity"/> Execute method: the entity's row in its chunk.</summary>
    [AttributeUsage(AttributeTargets.Parameter)]
    public sealed class EntityIndexInChunkAttribute : Attribute
    {
    }

    /// <summary>
    /// Helpers called by code that Frent.Native.Generator writes for <see cref="IJobEntity"/> structs. Main thread only.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static unsafe class JobEntityRuntime
    {
        /// <summary>The world's global version (the version that ForEach marks written columns with).</summary>
        public static uint GetGlobalVersion(in NativeQuery query) => query._world->GlobalVersion;

        /// <summary>True when the query filters rows by the enabled state of enableable components.</summary>
        public static bool HasEnabledFilter(in NativeQuery query)
            => (query._query->FilterCount | query._query->HasEnableableAny) != 0;

        /// <summary>
        /// Refreshes the query's chunk cache and writes, for each cached chunk, the number of entities that pass the query
        /// in the chunks before it; <c>bases[count]</c> is the total. <paramref name="bases"/> must hold
        /// <see cref="NativeQuery.UpdateChunkCache"/>() + 1 ints. Returns the chunk count.
        /// </summary>
        public static int FillEntityIndexBases(in NativeQuery query, int* bases)
        {
            QueryData* q = query._query;
            if (HostSync.Running(query._world)) HostSync.Entities(query._world, q); // reads the enable bits the query filters on
            int count = WorldOps.UpdateChunkCache(query._world, q);
            FilterScratch scratch;
            ArchetypeData* resolved = null;
            bool filtered = false;
            int total = 0;
            for (int i = 0; i < count; i++)
            {
                bases[i] = total;
                ChunkHeader* c = q->FlatChunks[i];
                ArchetypeData* a = c->Archetype;
                if (a != resolved)
                {
                    resolved = a;
                    filtered = WorldOps.HasFilter(q, a);
                    if (filtered)
                    {
                        EnableOps.Resolve(q, a, &scratch.Filter);
                        filtered = scratch.Filter.Active != 0;
                    }
                }
                if (!filtered)
                {
                    total += c->Count;
                    continue;
                }
                int r = EnableOps.Evaluate(&scratch.Filter, a, c, scratch.Mask);
                total += r < 0 ? c->Count : r == 0 ? 0 : EnableOps.CountMask(scratch.Mask, c->Count);
            }
            bases[count] = total;
            return count;
        }

        /// <summary>
        /// Refreshes the query's chunk cache and allocates (from the world's allocator) room for the entity index bases of
        /// <see cref="FillEntityIndexBases"/>: <paramref name="chunkCount"/> + 1 ints. Free with
        /// <see cref="FreeEntityIndexBases"/> and the same <paramref name="chunkCount"/>.
        /// </summary>
        public static int* AllocEntityIndexBases(in NativeQuery query, out int chunkCount)
        {
            int count = WorldOps.UpdateChunkCache(query._world, query._query);
            chunkCount = count;
            return (int*)Mem.Alloc(query._world->Allocator, ((long)count + 1) * sizeof(int));
        }

        /// <summary>Frees memory from <see cref="AllocEntityIndexBases"/>.</summary>
        public static void FreeEntityIndexBases(in NativeQuery query, int* bases, int chunkCount)
        {
            if (bases != null) Mem.Free(query._world->Allocator, bases, ((long)chunkCount + 1) * sizeof(int));
        }

        /// <summary>Throws when <paramref name="type"/> is a tag; Execute parameters need a column.</summary>
        public static ComponentType RequireColumn(ComponentType type)
        {
            if (type.Size == 0) ThrowTag();
            return type;
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowTag() => throw new InvalidOperationException("An IJobEntity Execute parameter cannot be a tag (zero-size) component; use [WithAll(typeof(T))] instead.");
    }
}
