using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Frent.Unmanaged.UnityBridge
{
    /// <summary>
    /// Runs an <see cref="INativeArchetypeJob"/> once per archetype of a <see cref="NativeQueryView"/>.
    /// The parallel-for index is the archetype index in the view.
    /// </summary>
    [BurstCompile]
    public unsafe struct ArchetypeViewJobParallel<TJob> : IJobParallelFor where TJob : unmanaged, INativeArchetypeJob
    {
        [NativeDisableUnsafePtrRestriction] public TJob* JobData;
        [NativeDisableUnsafePtrRestriction] public NativeQueryView* View;

        public void Execute(int archetypeIndex)
        {
            TJob jobForThisArchetype = *JobData;
            NativeArchetypeView archetype = View->GetArchetype(archetypeIndex);
            jobForThisArchetype.Execute(in archetype);
        }
    }
}
