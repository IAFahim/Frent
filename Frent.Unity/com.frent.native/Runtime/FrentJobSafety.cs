using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

#if ENABLE_UNITY_COLLECTIONS_CHECKS
    /// <summary>
    /// One access right a wrapper job holds: Unity's job reflection finds every <c>[NativeContainer]</c> field of a job
    /// struct (also inside nested structs) and registers the job as a reader (field marked <c>[ReadOnly]</c>) or writer of
    /// its <c>m_Safety</c> handle. The token has no data; it only carries the handle.
    /// </summary>
    [NativeContainer]
    public struct FrentAccessToken
    {
        internal AtomicSafetyHandle m_Safety;
    }

    /// <summary>
    /// The access rights of one wrapper job, filled by <see cref="FrentJobSafety"/> when the job is scheduled. The field
    /// names show up in Unity's error messages ("... writes to the Position ForEachJob`3.Safety.Write0").
    /// <list type="bullet">
    /// <item><c>WorldStructure</c>: the world's structural-change handle, read by every job of the world.</item>
    /// <item><c>WorldExclusive</c>: the world's exclusive handle, read by every job that is not exclusive.</item>
    /// <item><c>Read0..Read15</c>: one per component type the job only reads; unused slots repeat the structure handle.</item>
    /// <item><c>Write0..Write7</c>: one per component type the job writes; unused slots hold a fresh handle per schedule.</item>
    /// </list>
    /// </summary>
    public struct FrentJobSafetySlots
    {
        [ReadOnly] public FrentAccessToken WorldStructure;
        [ReadOnly] public FrentAccessToken WorldExclusive;

        [ReadOnly] public FrentAccessToken Read0;
        [ReadOnly] public FrentAccessToken Read1;
        [ReadOnly] public FrentAccessToken Read2;
        [ReadOnly] public FrentAccessToken Read3;
        [ReadOnly] public FrentAccessToken Read4;
        [ReadOnly] public FrentAccessToken Read5;
        [ReadOnly] public FrentAccessToken Read6;
        [ReadOnly] public FrentAccessToken Read7;
        [ReadOnly] public FrentAccessToken Read8;
        [ReadOnly] public FrentAccessToken Read9;
        [ReadOnly] public FrentAccessToken Read10;
        [ReadOnly] public FrentAccessToken Read11;
        [ReadOnly] public FrentAccessToken Read12;
        [ReadOnly] public FrentAccessToken Read13;
        [ReadOnly] public FrentAccessToken Read14;
        [ReadOnly] public FrentAccessToken Read15;

        // Writable tokens in an IJobParallelFor need this attribute: the token is not indexed by the parallel-for index.
        [NativeDisableParallelForRestriction] public FrentAccessToken Write0;
        [NativeDisableParallelForRestriction] public FrentAccessToken Write1;
        [NativeDisableParallelForRestriction] public FrentAccessToken Write2;
        [NativeDisableParallelForRestriction] public FrentAccessToken Write3;
        [NativeDisableParallelForRestriction] public FrentAccessToken Write4;
        [NativeDisableParallelForRestriction] public FrentAccessToken Write5;
        [NativeDisableParallelForRestriction] public FrentAccessToken Write6;
        [NativeDisableParallelForRestriction] public FrentAccessToken Write7;
    }

    /// <summary>Implemented by the wrapper jobs so that the schedule helper can hand them their access rights.</summary>
    internal interface IFrentSafetyJob
    {
        void SetSafety(in FrentJobSafetySlots slots);
    }
#endif

    /// <summary>
    /// Unity job-safety integration for Frent.Native worlds. With <c>ENABLE_UNITY_COLLECTIONS_CHECKS</c> (the Editor) every
    /// world gets, lazily, one <c>AtomicSafetyHandle</c> per component type, one structural-change handle and one exclusive
    /// handle. The schedule extensions in <see cref="NativeQueryJobExtensions"/> give each wrapper job read or write rights
    /// on those handles from its access set, so Unity's own job debugger reports:
    /// <list type="bullet">
    /// <item>two jobs of one world that write the same component type (or one writes, one reads) with no dependency
    /// between them, when the second is scheduled;</item>
    /// <item>a structural change, a command buffer playback or a world dispose made through this class while a job of the
    /// world is scheduled and not completed;</item>
    /// <item>main-thread reads and writes guarded by <see cref="CheckReadComponent"/> and <see cref="CheckWriteComponent"/>.</item>
    /// </list>
    /// Without the define every method here is a no-op (the <c>Check*</c> methods are not even called) and the wrapper jobs
    /// carry no safety fields. All members are main-thread only.
    /// </summary>
#if UNITY_7000_0_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class FrentJobSafety
    {
        /// <summary>Most component types a job may read (beyond those it writes) before it is treated as exclusive.</summary>
        public const int MaxReadTypes = 16;

        /// <summary>Most component types a job may write before it is treated as exclusive.</summary>
        public const int MaxWriteTypes = 8;

        /// <summary>True when this build checks job safety (<c>ENABLE_UNITY_COLLECTIONS_CHECKS</c>).</summary>
        public static bool Enabled
        {
            get
            {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>
        /// Throws an <see cref="InvalidOperationException"/> when a job that uses <paramref name="world"/> is scheduled and
        /// not completed, or (best effort) when the world's structure changed while such a job was running. Call it before a
        /// structural change made directly on the world (create, destroy, add, remove, playback, query creation). Frent.Native
        /// cannot call it for you yet (REQUIRED_CORE_API.md D1).
        /// </summary>
        [Conditional("ENABLE_UNITY_COLLECTIONS_CHECKS")]
        public static void CheckStructuralChange(in NativeWorld world)
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            WorldSafety safety = Find(in world);
            if (safety == null)
                return;
            safety.ThrowIfStructureChangedWhileJobsRan(in world);
            AtomicSafetyHandle.CheckWriteAndThrow(safety.Structure);
#endif
        }

        /// <summary>
        /// Throws when a scheduled, not completed job of <paramref name="world"/> writes <paramref name="type"/> (or is
        /// exclusive). Call it before reading that component on the main thread.
        /// </summary>
        [Conditional("ENABLE_UNITY_COLLECTIONS_CHECKS")]
        public static void CheckReadComponent(in NativeWorld world, ComponentType type)
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            WorldSafety safety = Find(in world);
            if (safety == null)
                return;
            AtomicSafetyHandle.CheckReadAndThrow(safety.Exclusive);
            if (safety.TryGetTypeHandle(type.TypeIndex, out AtomicSafetyHandle handle))
                AtomicSafetyHandle.CheckReadAndThrow(handle);
#endif
        }

        /// <summary>
        /// Throws when a scheduled, not completed job of <paramref name="world"/> reads or writes <paramref name="type"/>
        /// (or is exclusive). Call it before writing that component on the main thread.
        /// </summary>
        [Conditional("ENABLE_UNITY_COLLECTIONS_CHECKS")]
        public static void CheckWriteComponent(in NativeWorld world, ComponentType type)
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            WorldSafety safety = Find(in world);
            if (safety == null)
                return;
            AtomicSafetyHandle.CheckReadAndThrow(safety.Exclusive);
            if (safety.TryGetTypeHandle(type.TypeIndex, out AtomicSafetyHandle handle))
                AtomicSafetyHandle.CheckWriteAndThrow(handle);
#endif
        }

        /// <summary>Plays <paramref name="buffer"/> back into <paramref name="world"/> after <see cref="CheckStructuralChange"/>.</summary>
        public static void PlayBack(EntityCommandBuffer buffer, ref NativeWorld world)
        {
            CheckStructuralChange(in world);
            buffer.Playback(ref world);
        }

        /// <summary>
        /// Disposes <paramref name="world"/> and releases its safety handles. With checks on, throws (and leaves the world
        /// alive) while a job of the world is scheduled and not completed, because disposing would free memory the job uses.
        /// Sets <paramref name="world"/> to <c>default</c>.
        /// </summary>
        public static void DisposeWorld(ref NativeWorld world)
        {
            if (!world.IsCreated)
                return;
            ReleaseWorld(in world);
            world.Dispose();
            world = default;
        }

        /// <summary>
        /// Releases the safety handles of <paramref name="world"/> without disposing it, for a world you dispose yourself.
        /// Throws while a job of the world is scheduled and not completed. A world disposed without this keeps its handles
        /// until a new world reuses its address, which then inherits them.
        /// </summary>
        [Conditional("ENABLE_UNITY_COLLECTIONS_CHECKS")]
        public static void ReleaseWorld(in NativeWorld world)
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            if (!world.IsCreated)
                return;
            Archetype key = world.EmptyArchetype;
            if (!s_worlds.TryGetValue(key, out WorldSafety safety))
                return;
            AtomicSafetyHandle.CheckDeallocateAndThrow(safety.Structure);
            AtomicSafetyHandle.CheckDeallocateAndThrow(safety.Exclusive);
            safety.CheckTypeHandlesCanBeReleased();
            s_worlds.Remove(key);
            safety.ReleaseAll();
#endif
        }

#if ENABLE_UNITY_COLLECTIONS_CHECKS
        /// <summary>What a schedule must do after Unity accepted (or refused) the job.</summary>
        internal struct PendingJob
        {
            internal WorldSafety World;
            internal FrentJobSafetySlots Slots;
            internal int FirstSpareWrite;
        }

        internal sealed class WorldSafety
        {
            internal AtomicSafetyHandle Structure;
            internal AtomicSafetyHandle Exclusive;
            AtomicSafetyHandle[] byType = new AtomicSafetyHandle[64];
            bool[] created = new bool[64];

            // best-effort detection of structural changes made directly on the world while jobs ran
            JobHandle jobsInFlight;
            StructureFingerprint fingerprint;

            internal WorldSafety(in NativeWorld world)
            {
                Structure = NewHandle(StaticIds.Structure);
                Exclusive = NewHandle(StaticIds.Exclusive);
                fingerprint = StructureFingerprint.Of(in world);
            }

            internal bool TryGetTypeHandle(int typeIndex, out AtomicSafetyHandle handle)
            {
                if ((uint)typeIndex < (uint)created.Length && created[typeIndex])
                {
                    handle = byType[typeIndex];
                    return true;
                }
                handle = default;
                return false;
            }

            internal AtomicSafetyHandle GetOrCreateTypeHandle(int typeIndex)
            {
                if (typeIndex <= 0)
                    throw new ArgumentException("Invalid component type index " + typeIndex + ".");
                if (typeIndex >= created.Length)
                {
                    int newLength = created.Length;
                    while (newLength <= typeIndex)
                        newLength *= 2;
                    Array.Resize(ref byType, newLength);
                    Array.Resize(ref created, newLength);
                }
                if (!created[typeIndex])
                {
                    byType[typeIndex] = NewHandle(StaticIds.ForComponent(typeIndex));
                    created[typeIndex] = true;
                }
                return byType[typeIndex];
            }

            internal void ThrowIfStructureChangedWhileJobsRan(in NativeWorld world)
            {
                if (jobsInFlight.IsCompleted)
                    return;
                if (!fingerprint.Equals(StructureFingerprint.Of(in world)))
                    throw new InvalidOperationException(
                        "Frent: the structure of a NativeWorld (entity, archetype or chunk count) changed while jobs scheduled " +
                        "on it were still running. Complete the jobs (JobHandle.Complete, or FrentWorldBehaviour's sync point) " +
                        "before a structural change, or record the change in an EntityCommandBuffer.");
            }

            internal void RecordScheduled(in NativeWorld world, JobHandle scheduled)
            {
                jobsInFlight = jobsInFlight.IsCompleted ? scheduled : JobHandle.CombineDependencies(jobsInFlight, scheduled);
                fingerprint = StructureFingerprint.Of(in world);
            }

            internal void CheckTypeHandlesCanBeReleased()
            {
                for (int i = 0; i < created.Length; i++)
                    if (created[i])
                        AtomicSafetyHandle.CheckDeallocateAndThrow(byType[i]);
            }

            internal void ReleaseAll()
            {
                for (int i = 0; i < created.Length; i++)
                {
                    if (!created[i])
                        continue;
                    AtomicSafetyHandle.Release(byType[i]);
                    created[i] = false;
                }
                AtomicSafetyHandle.Release(Structure);
                AtomicSafetyHandle.Release(Exclusive);
            }
        }

        struct StructureFingerprint : IEquatable<StructureFingerprint>
        {
            int entityCount;
            int archetypeCount;
            int totalChunkCount;
            int freeChunkCount;

            internal static StructureFingerprint Of(in NativeWorld world)
            {
                return new StructureFingerprint
                {
                    entityCount = world.EntityCount,
                    archetypeCount = world.ArchetypeCount,
                    totalChunkCount = world.TotalChunkCount,
                    freeChunkCount = world.FreeChunkCount,
                };
            }

            public bool Equals(StructureFingerprint other)
            {
                return entityCount == other.entityCount && archetypeCount == other.archetypeCount
                    && totalChunkCount == other.totalChunkCount && freeChunkCount == other.freeChunkCount;
            }
        }

        /// <summary>Type names Unity prints in its safety errors.</summary>
#if UNITY_7000_0_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        static class StaticIds
        {
            static int structure;
            static int exclusive;
            static int unusedWrite;
            static int anyComponent;
            static readonly Dictionary<int, int> byTypeIndex = new Dictionary<int, int>();

            internal static int Structure => structure != 0 ? structure : structure = AtomicSafetyHandle.NewStaticSafetyId<FrentWorldStructure>();
            internal static int Exclusive => exclusive != 0 ? exclusive : exclusive = AtomicSafetyHandle.NewStaticSafetyId<FrentWorldExclusiveAccess>();
            internal static int UnusedWrite => unusedWrite != 0 ? unusedWrite : unusedWrite = AtomicSafetyHandle.NewStaticSafetyId<FrentUnusedWriteSlot>();

            // Name a component handle after the component's own type, so that Unity's message names it. The generic
            // method is closed over the component type by reflection (Editor only: the checks are Editor only).
            internal static int ForComponent(int typeIndex)
            {
                if (byTypeIndex.TryGetValue(typeIndex, out int id))
                    return id;
                id = 0;
                try
                {
                    Type componentType = ComponentType.GetManagedType(typeIndex);
                    if (componentType != null && s_newStaticSafetyId != null)
                        id = (int)s_newStaticSafetyId.MakeGenericMethod(componentType).Invoke(null, null);
                }
                catch (Exception)
                {
                    id = 0;
                }
                if (id == 0)
                    id = anyComponent != 0 ? anyComponent : anyComponent = AtomicSafetyHandle.NewStaticSafetyId<FrentComponentAccess>();
                byTypeIndex[typeIndex] = id;
                return id;
            }

            static readonly MethodInfo s_newStaticSafetyId = FindNewStaticSafetyId();

            static MethodInfo FindNewStaticSafetyId()
            {
                foreach (MethodInfo method in typeof(AtomicSafetyHandle).GetMethods(BindingFlags.Public | BindingFlags.Static))
                    if (method.Name == "NewStaticSafetyId" && method.IsGenericMethodDefinition && method.GetParameters().Length == 0)
                        return method;
                return null;
            }
        }

        // Marker types: their names appear in Unity's safety messages.
        struct FrentWorldStructure { }
        struct FrentWorldExclusiveAccess { }
        struct FrentUnusedWriteSlot { }
        struct FrentComponentAccess { }

        static readonly Dictionary<Archetype, WorldSafety> s_worlds = new Dictionary<Archetype, WorldSafety>();

        // Main-thread scratch for the access set of the job being scheduled.
        static readonly int[] s_reads = new int[SystemDesc.MaxTypes + 2 * QueryDesc.MaxTypes];
        static readonly int[] s_writes = new int[SystemDesc.MaxTypes + 2 * QueryDesc.MaxTypes];
        static int s_readCount;
        static int s_writeCount;
        static bool s_exclusive;
        static bool s_building;

        static AtomicSafetyHandle NewHandle(int staticSafetyId)
        {
            AtomicSafetyHandle handle = AtomicSafetyHandle.Create();
            AtomicSafetyHandle.SetStaticSafetyId(ref handle, staticSafetyId);
            return handle;
        }

        static WorldSafety Find(in NativeWorld world)
        {
            if (!world.IsCreated)
                return null;
            s_worlds.TryGetValue(world.EmptyArchetype, out WorldSafety safety);
            return safety;
        }

        internal static WorldSafety GetOrCreate(in NativeWorld world)
        {
            if (!world.IsCreated)
                throw new ArgumentException("The NativeWorld is not created (default, or disposed).");
            Archetype key = world.EmptyArchetype;
            if (!s_worlds.TryGetValue(key, out WorldSafety safety))
            {
                safety = new WorldSafety(in world);
                s_worlds.Add(key, safety);
            }
            return safety;
        }

        internal static void BeginAccess()
        {
            s_readCount = 0;
            s_writeCount = 0;
            s_exclusive = false;
            s_building = true;
        }

        internal static void AddRead(int typeIndex)
        {
            if (typeIndex > 0)
                s_reads[s_readCount++] = typeIndex;
        }

        internal static void AddWrite(int typeIndex)
        {
            if (typeIndex > 0)
                s_writes[s_writeCount++] = typeIndex;
        }

        /// <summary>Adds the query's All and Any types (None types only filter archetypes; no data is touched).</summary>
        internal static void AddQuery(in QueryDesc query, bool asWrites)
        {
            for (int i = 0; i < query.AllCount; i++)
            {
                if (asWrites) AddWrite(query.GetAll(i));
                else AddRead(query.GetAll(i));
            }
            for (int i = 0; i < query.AnyCount; i++)
            {
                if (asWrites) AddWrite(query.GetAny(i));
                else AddRead(query.GetAny(i));
            }
        }

        internal static void AddDeclared(in SystemDesc access)
        {
            if (access.IsExclusive)
                s_exclusive = true;
            for (int i = 0; i < access.ReadCount; i++)
                AddRead(access.GetRead(i));
            for (int i = 0; i < access.WriteCount; i++)
                AddWrite(access.GetWrite(i));
        }

        /// <summary>
        /// Turns the access set built since <see cref="BeginAccess"/> into tokens. Reads that are also written count as
        /// writes; duplicates collapse. More than <see cref="MaxReadTypes"/> reads or <see cref="MaxWriteTypes"/> writes, or a
        /// declared exclusive access, make the job exclusive: it then conflicts with every other job of the world.
        /// </summary>
        internal static unsafe PendingJob EndAccess(in NativeWorld world)
        {
            if (!s_building)
                throw new InvalidOperationException("FrentJobSafety.EndAccess without BeginAccess.");
            s_building = false;
            WorldSafety safety = GetOrCreate(in world);
            safety.ThrowIfStructureChangedWhileJobsRan(in world);

            int writeCount = SortUnique(s_writes, s_writeCount);
            int readCount = 0;
            for (int i = 0; i < s_readCount; i++)
            {
                int t = s_reads[i];
                if (Array.IndexOf(s_writes, t, 0, writeCount) < 0)
                    s_reads[readCount++] = t;
            }
            readCount = SortUnique(s_reads, readCount);
            bool exclusive = s_exclusive || writeCount > MaxWriteTypes || readCount > MaxReadTypes;

            PendingJob pending = default;
            pending.World = safety;
            FrentJobSafetySlots slots = default;
            slots.WorldStructure.m_Safety = safety.Structure;
            FrentAccessToken* reads = &slots.Read0;
            FrentAccessToken* writes = &slots.Write0;
            int usedWrites;
            if (exclusive)
            {
                slots.WorldExclusive.m_Safety = safety.Structure;
                writes[0].m_Safety = safety.Exclusive;
                for (int i = 0; i < MaxReadTypes; i++)
                    reads[i].m_Safety = safety.Structure;
                usedWrites = 1;
            }
            else
            {
                slots.WorldExclusive.m_Safety = safety.Exclusive;
                for (int i = 0; i < MaxReadTypes; i++)
                    reads[i].m_Safety = i < readCount ? safety.GetOrCreateTypeHandle(s_reads[i]) : safety.Structure;
                for (int i = 0; i < writeCount; i++)
                    writes[i].m_Safety = safety.GetOrCreateTypeHandle(s_writes[i]);
                usedWrites = writeCount;
            }
            // A writable token must not alias another one, so unused write slots get handles of their own, released as
            // soon as the job is scheduled (the job system keeps what it needs, as NativeArray.Dispose(JobHandle) relies on).
            for (int i = usedWrites; i < MaxWriteTypes; i++)
                writes[i].m_Safety = NewHandle(StaticIds.UnusedWrite);
            pending.FirstSpareWrite = usedWrites;
            pending.Slots = slots;
            return pending;
        }

        /// <summary>After Unity accepted the job: releases the spare handles and remembers the job for the structure check.</summary>
        internal static void Scheduled(ref PendingJob pending, in NativeWorld world, JobHandle scheduled)
        {
            ReleaseSpares(ref pending);
            pending.World.RecordScheduled(in world, scheduled);
        }

        /// <summary>After Unity refused the job (or it threw while running synchronously): releases the spare handles.</summary>
        internal static void Abandon(ref PendingJob pending)
        {
            ReleaseSpares(ref pending);
        }

        static unsafe void ReleaseSpares(ref PendingJob pending)
        {
            if (pending.World == null)
                return;
            fixed (FrentAccessToken* writes = &pending.Slots.Write0)
            {
                for (int i = pending.FirstSpareWrite; i < MaxWriteTypes; i++)
                    AtomicSafetyHandle.Release(writes[i].m_Safety);
            }
            pending.FirstSpareWrite = MaxWriteTypes;
        }

        static int SortUnique(int[] values, int count)
        {
            Array.Sort(values, 0, count);
            int unique = 0;
            for (int i = 0; i < count; i++)
                if (unique == 0 || values[unique - 1] != values[i])
                    values[unique++] = values[i];
            return unique;
        }
#endif
    }
}
