using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Unmanaged.UnityBridge
{
    /// <summary>
    /// One allocation that holds a copy of the user's job struct and of the <see cref="NativeQueryView"/> handle, so
    /// that the wrapper job structs only carry two marked pointers. The view's own block stays owned by the caller.
    /// </summary>
    public unsafe struct ViewJobBlock<TJob> where TJob : unmanaged
    {
        public byte* Memory;
        public TJob* JobData;
        public NativeQueryView* View;
        public Allocator Allocator;

        public static ViewJobBlock<TJob> Create(in NativeQueryView view, in TJob job, Allocator allocator)
        {
            long jobBytes = (sizeof(TJob) + 63L) & ~63L;
            byte* memory = (byte*)UnsafeUtility.Malloc(jobBytes + sizeof(NativeQueryView), 64, allocator);
            TJob* jobData = (TJob*)memory;
            *jobData = job;
            NativeQueryView* viewCopy = (NativeQueryView*)(memory + jobBytes);
            *viewCopy = view;
            return new ViewJobBlock<TJob>
            {
                Memory = memory,
                JobData = jobData,
                View = viewCopy,
                Allocator = allocator,
            };
        }

        public JobHandle FreeAfter(JobHandle work)
        {
            return new FreeViewJobBlockJob { Memory = Memory, Allocator = Allocator }.Schedule(work);
        }

        public void FreeNow()
        {
            UnsafeUtility.Free(Memory, Allocator);
            this = default;
        }
    }

    [BurstCompile]
    public unsafe struct FreeViewJobBlockJob : IJob
    {
        [NativeDisableUnsafePtrRestriction] public byte* Memory;
        public Allocator Allocator;

        public void Execute()
        {
            UnsafeUtility.Free(Memory, Allocator);
        }
    }
}
