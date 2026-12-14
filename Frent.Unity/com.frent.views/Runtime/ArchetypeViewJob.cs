using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Unmanaged.UnityBridge
{
    /// <summary>
    /// An <see cref="IJob"/> that runs an <see cref="INativeArchetypeJob"/> over every archetype of a
    /// <see cref="NativeQueryView"/>, in view order, on one worker thread. Unlike <see cref="ArchetypeViewJobParallel{TJob}"/>
    /// it calls one copy of your job struct for all archetypes, so fields you change in <c>Execute</c> carry over.
    /// </summary>
    [BurstCompile]
    public unsafe struct ArchetypeViewJob<TJob> : IJob where TJob : unmanaged, INativeArchetypeJob
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQueryView* View;
        public int ArchetypeCount;

        public void Execute()
        {
            for (int archetypeIndex = 0; archetypeIndex < ArchetypeCount; archetypeIndex++)
            {
                NativeArchetypeView archetype = View->GetArchetype(archetypeIndex);
                JobData->Execute(in archetype);
            }
        }
    }
}
