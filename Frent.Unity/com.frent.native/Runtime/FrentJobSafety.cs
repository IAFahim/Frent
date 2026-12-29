using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using AOT;
using Unity.Burst;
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
    /// Unity's job safety checks for Frent worlds. With <c>ENABLE_UNITY_COLLECTIONS_CHECKS</c> (the Editor) every world gets,
    /// lazily, one <c>AtomicSafetyHandle</c> per component type, one for its structure and one for exclusive access. The
    /// schedule methods give each job read or write rights on them, so Unity's own job debugger reports two jobs of a world
    /// that write the same component type (or one writes and one reads it) with no dependency between them, when the second
    /// is scheduled.
    /// <para>
    /// You rarely call anything here. The world completes its jobs by itself before a structural change, a playback, a
    /// component access on the main thread and a dispose. The <c>Check*</c> methods are for code that wants to hear about a
    /// running job instead of waiting for it; they throw, and are compiled away without the define. Main thread only.
    /// </para>
    /// </summary>
    public static unsafe class FrentJobSafety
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
        /// not completed. A structural change would wait for that job; call this first where it must not.
        /// </summary>
        [Conditional("ENABLE_UNITY_COLLECTIONS_CHECKS")]
        public static void CheckStructuralChange(in NativeWorld world)
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentWorldSafety* safety = Find(in world);
            if (safety == null)
                return;
            AtomicSafetyHandle.CheckWriteAndThrow(safety->Structure);
#endif
        }

        /// <summary>
        /// Throws when a scheduled, not completed job of <paramref name="world"/> writes <paramref name="type"/> (or is
        /// exclusive), which a read on the main thread would wait for.
        /// </summary>
        [Conditional("ENABLE_UNITY_COLLECTIONS_CHECKS")]
        public static void CheckReadComponent(in NativeWorld world, ComponentType type)
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentWorldSafety* safety = Find(in world);
            if (safety == null)
                return;
            AtomicSafetyHandle.CheckReadAndThrow(safety->Exclusive);
            if (safety->TryGetTypeHandle(type.TypeIndex, out AtomicSafetyHandle handle))
                AtomicSafetyHandle.CheckReadAndThrow(handle);
#endif
        }

        /// <summary>
        /// Throws when a scheduled, not completed job of <paramref name="world"/> reads or writes <paramref name="type"/>
        /// (or is exclusive), which a write on the main thread would wait for.
        /// </summary>
        [Conditional("ENABLE_UNITY_COLLECTIONS_CHECKS")]
        public static void CheckWriteComponent(in NativeWorld world, ComponentType type)
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentWorldSafety* safety = Find(in world);
            if (safety == null)
                return;
            AtomicSafetyHandle.CheckReadAndThrow(safety->Exclusive);
            if (safety->TryGetTypeHandle(type.TypeIndex, out AtomicSafetyHandle handle))
                AtomicSafetyHandle.CheckWriteAndThrow(handle);
#endif
        }

        /// <summary>Plays <paramref name="buffer"/> back into <paramref name="world"/>, or throws where that would wait for a job.</summary>
        public static void PlayBack(EntityCommandBuffer buffer, ref NativeWorld world)
        {
            CheckStructuralChange(in world);
            buffer.Playback(ref world);
        }

        /// <summary>
        /// Disposes <paramref name="world"/>, or throws (and leaves the world alive) where that would wait for a job. A plain
        /// <c>world.Dispose()</c> waits.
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
        /// Releases the safety handles of <paramref name="world"/>; its next job gets new ones. Throws while a job of the world
        /// is scheduled and not completed. A dispose does this for you.
        /// </summary>
        [Conditional("ENABLE_UNITY_COLLECTIONS_CHECKS")]
        public static void ReleaseWorld(in NativeWorld world)
        {
#if ENABLE_UNITY_COLLECTIONS_CHECKS
            FrentWorldSafety* safety = Find(in world);
            if (safety == null)
                return;
            safety->CheckCanBeReleased();
            safety->ReleaseAll();
#endif
        }

#if ENABLE_UNITY_COLLECTIONS_CHECKS
        /// <summary>The access rights of a job between <see cref="Begin"/> and <see cref="End"/>.</summary>
        internal struct PendingJob
        {
            internal FrentJobSafetySlots Slots;
            internal int FirstSpareWrite;
        }

        static FrentWorldSafety* Find(in NativeWorld world)
        {
            if (!world.IsCreated)
                return null;
            FrentWorldJobs* jobs = FrentWorldJobs.Of(in world);
            return jobs == null || !jobs->Safety.IsCreated ? null : &jobs->Safety;
        }

        /// <summary>
        /// The access rights of a job that is about to be scheduled. More than <see cref="MaxReadTypes"/> reads or
        /// <see cref="MaxWriteTypes"/> writes, or access to everything, make the job exclusive: it then conflicts with every
        /// other job of the world. Call <see cref="End"/> once Unity accepted or refused the job.
        /// </summary>
        internal static PendingJob Begin(in NativeWorld world, in ComponentAccess access)
        {
            FrentWorldSafety* safety = &FrentWorldJobs.GetOrCreate(in world)->Safety;
            if (!safety->IsCreated)
                safety->Create();
            bool exclusive = access.IsEverything || access.WriteCount > MaxWriteTypes || access.ReadCount > MaxReadTypes;

            PendingJob pending = default;
            FrentJobSafetySlots slots = default;
            // through pointers: Burst refuses a store to a field that has [ReadOnly]
            FrentAccessToken* structure = (FrentAccessToken*)&slots;
            FrentAccessToken* exclusiveUse = structure + 1;
            FrentAccessToken* reads = structure + 2;
            FrentAccessToken* writes = reads + MaxReadTypes;
            structure->m_Safety = safety->Structure;
            int usedWrites;
            if (exclusive)
            {
                exclusiveUse->m_Safety = safety->Structure;
                writes[0].m_Safety = safety->Exclusive;
                for (int i = 0; i < MaxReadTypes; i++)
                    reads[i].m_Safety = safety->Structure;
                usedWrites = 1;
            }
            else
            {
                exclusiveUse->m_Safety = safety->Exclusive;
                for (int i = 0; i < MaxReadTypes; i++)
                    reads[i].m_Safety = i < access.ReadCount ? safety->GetOrCreateTypeHandle(access.GetRead(i)) : safety->Structure;
                usedWrites = access.WriteCount;
                for (int i = 0; i < usedWrites; i++)
                    writes[i].m_Safety = safety->GetOrCreateTypeHandle(access.GetWrite(i));
            }
            // A writable token must not alias another one, so unused write slots get handles of their own, released as
            // soon as the job is scheduled (the job system keeps what it needs, as NativeArray.Dispose(JobHandle) relies on).
            for (int i = usedWrites; i < MaxWriteTypes; i++)
                writes[i].m_Safety = FrentWorldSafety.NewHandle(FrentSafetyNames.UnusedWrite);
            pending.FirstSpareWrite = usedWrites;
            pending.Slots = slots;
            return pending;
        }

        /// <summary>After Unity accepted, ran or refused the job: releases its spare handles.</summary>
        internal static void End(ref PendingJob pending)
        {
            fixed (FrentAccessToken* writes = &pending.Slots.Write0)
            {
                for (int i = pending.FirstSpareWrite; i < MaxWriteTypes; i++)
                    AtomicSafetyHandle.Release(writes[i].m_Safety);
            }
            pending.FirstSpareWrite = MaxWriteTypes;
        }
#endif
    }

#if ENABLE_UNITY_COLLECTIONS_CHECKS
    /// <summary>The safety handles of one world, in the world's <see cref="FrentWorldJobs"/>.</summary>
    unsafe struct FrentWorldSafety
    {
        internal AtomicSafetyHandle Structure;
        internal AtomicSafetyHandle Exclusive;
        AtomicSafetyHandle* byType;
        byte* created; // by type index: 1 when byType has the type's handle
        int capacity;
        byte isCreated;

        internal readonly bool IsCreated => isCreated != 0;

        internal void Create()
        {
            Structure = NewHandle(FrentSafetyNames.Structure);
            Exclusive = NewHandle(FrentSafetyNames.Exclusive);
            isCreated = 1;
        }

        internal readonly bool TryGetTypeHandle(int typeIndex, out AtomicSafetyHandle handle)
        {
            bool found = (uint)typeIndex < (uint)capacity && created[typeIndex] != 0;
            handle = found ? byType[typeIndex] : default;
            return found;
        }

        internal AtomicSafetyHandle GetOrCreateTypeHandle(int typeIndex)
        {
            if (typeIndex >= capacity)
                Grow(typeIndex + 1);
            if (created[typeIndex] == 0)
            {
                byType[typeIndex] = NewHandle(FrentSafetyNames.OfComponent(typeIndex));
                created[typeIndex] = 1;
            }
            return byType[typeIndex];
        }

        void Grow(int needed)
        {
            int newCapacity = capacity == 0 ? 64 : capacity;
            while (newCapacity < needed)
                newCapacity *= 2;
            AtomicSafetyHandle* handles = (AtomicSafetyHandle*)UnsafeUtility.Malloc((long)newCapacity * sizeof(AtomicSafetyHandle), 16, Allocator.Persistent);
            byte* flags = (byte*)UnsafeUtility.Malloc(newCapacity, 16, Allocator.Persistent);
            UnsafeUtility.MemClear(flags, newCapacity);
            if (capacity > 0)
            {
                UnsafeUtility.MemCpy(handles, byType, (long)capacity * sizeof(AtomicSafetyHandle));
                UnsafeUtility.MemCpy(flags, created, capacity);
            }
            Free();
            byType = handles;
            created = flags;
            capacity = newCapacity;
        }

        void Free()
        {
            if (capacity == 0)
                return;
            UnsafeUtility.Free(byType, Allocator.Persistent);
            UnsafeUtility.Free(created, Allocator.Persistent);
        }

        internal readonly void CheckCanBeReleased()
        {
            AtomicSafetyHandle.CheckDeallocateAndThrow(Structure);
            AtomicSafetyHandle.CheckDeallocateAndThrow(Exclusive);
            for (int i = 0; i < capacity; i++)
                if (created[i] != 0)
                    AtomicSafetyHandle.CheckDeallocateAndThrow(byType[i]);
        }

        internal void ReleaseAll()
        {
            for (int i = 0; i < capacity; i++)
                if (created[i] != 0)
                    AtomicSafetyHandle.Release(byType[i]);
            AtomicSafetyHandle.Release(Structure);
            AtomicSafetyHandle.Release(Exclusive);
            Free();
            this = default;
        }

        internal static AtomicSafetyHandle NewHandle(int staticSafetyId)
        {
            AtomicSafetyHandle handle = AtomicSafetyHandle.Create();
            AtomicSafetyHandle.SetStaticSafetyId(ref handle, staticSafetyId);
            return handle;
        }
    }

    /// <summary>
    /// The names that Unity prints in its safety errors, as ids. Making one takes reflection, so Burst code asks managed
    /// code for the id of a component type it sees for the first time.
    /// </summary>
    static unsafe class FrentSafetyNames
    {
        /// <summary>Component types with a higher index than this go by a common name.</summary>
        const int MaxNamed = 1024;

        struct Ids
        {
            public int Structure, Exclusive, AnyComponent, UnusedWrite;
            public fixed int ByType[MaxNamed]; // by type index, 0 = not asked for yet
            public delegate* unmanaged[Cdecl]<int, int> Find;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate int FindDelegate(int typeIndex);

        static class Shared
        {
            struct Key { }
            public static readonly SharedStatic<Ids> Ids = SharedStatic<Ids>.GetOrCreate<Key>();
        }

        static class Managed
        {
            // Burst code calls it through a native pointer, so the delegate must never be collected.
            [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
            public static readonly FindDelegate Find = FindId;
            [global::Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
            public static readonly MethodInfo NewStaticSafetyId = FindNewStaticSafetyId();
        }

        // Marker types: their names appear in Unity's safety messages.
        struct FrentWorldStructure { }
        struct FrentWorldExclusiveAccess { }
        struct FrentUnusedWriteSlot { }
        struct FrentComponentAccess { }

        internal static int Structure => Shared.Ids.Data.Structure;
        internal static int Exclusive => Shared.Ids.Data.Exclusive;
        internal static int UnusedWrite => Shared.Ids.Data.UnusedWrite;

        /// <summary>Managed code, once each time the code is loaded: the ids of an earlier load are gone.</summary>
        internal static void Load()
        {
            Shared.Ids.Data = new Ids
            {
                Structure = AtomicSafetyHandle.NewStaticSafetyId<FrentWorldStructure>(),
                Exclusive = AtomicSafetyHandle.NewStaticSafetyId<FrentWorldExclusiveAccess>(),
                AnyComponent = AtomicSafetyHandle.NewStaticSafetyId<FrentComponentAccess>(),
                UnusedWrite = AtomicSafetyHandle.NewStaticSafetyId<FrentUnusedWriteSlot>(),
                Find = (delegate* unmanaged[Cdecl]<int, int>)(void*)Marshal.GetFunctionPointerForDelegate(Managed.Find),
            };
        }

        internal static int OfComponent(int typeIndex)
        {
            ref Ids ids = ref Shared.Ids.Data;
            if (typeIndex >= MaxNamed)
                return ids.AnyComponent;
            if (ids.ByType[typeIndex] == 0)
                ids.ByType[typeIndex] = ids.Find != null ? ids.Find(typeIndex) : ids.AnyComponent;
            return ids.ByType[typeIndex];
        }

        // Name a component handle after the component's own type, so that Unity's message names it. The generic method is
        // closed over the component type by reflection (Editor only: the checks are Editor only).
        [MonoPInvokeCallback(typeof(FindDelegate))]
        static int FindId(int typeIndex)
        {
            try
            {
                Type componentType = ComponentType.GetManagedType(typeIndex);
                if (componentType != null && Managed.NewStaticSafetyId != null)
                    return (int)Managed.NewStaticSafetyId.MakeGenericMethod(componentType).Invoke(null, null);
            }
            catch (Exception)
            {
                // the plain name below will do
            }
            return Shared.Ids.Data.AnyComponent;
        }

        static MethodInfo FindNewStaticSafetyId()
        {
            foreach (MethodInfo method in typeof(AtomicSafetyHandle).GetMethods(BindingFlags.Public | BindingFlags.Static))
                if (method.Name == "NewStaticSafetyId" && method.IsGenericMethodDefinition && method.GetParameters().Length == 0)
                    return method;
            return null;
        }
    }
#endif
}
