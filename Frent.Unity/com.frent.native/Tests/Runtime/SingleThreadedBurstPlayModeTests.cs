using System.Collections;
using Frent.Native;
using Frent.Native.UnityBridge;
using Frent.Native.UnityBridge.PlayModeTests;
using NUnit.Framework;
using Unity.Burst;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.TestTools;

[assembly: RegisterGenericJobType(typeof(ChunkJob<RecordWhetherJobRanManaged>))]

namespace Frent.Native.UnityBridge.PlayModeTests
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>The Burst witness of FrentWorldBehaviourPlayModeTests, for the single-threaded <see cref="ChunkJob{TJob}"/>.</summary>
    public sealed class SingleThreadedBurstPlayModeTests
    {
        [UnityTest]
        public IEnumerator SingleThreadedChunkJobRunsAsBurstCode()
        {
            if (!BurstCompiler.IsEnabled)
            {
                Assert.Ignore("Burst compilation is disabled in this Editor");
                yield break;
            }

            GameObject host = new GameObject("Frent World Under Test");
            FrentWorldBehaviour frentWorld = host.AddComponent<FrentWorldBehaviour>();
            yield return null;

            int witnessEntityCount = 2000;
            Entity firstWitness = frentWorld.World.CreateEntity(new PlayModeTestBurstWitness { RanManaged = -1 });
            for (int i = 1; i < witnessEntityCount; i++)
                frentWorld.World.CreateEntity(new PlayModeTestBurstWitness { RanManaged = -1 });
            NativeQuery witnesses = frentWorld.World.Query().With<PlayModeTestBurstWitness>().Build();
            RecordWhetherJobRanManaged witnessJob = new RecordWhetherJobRanManaged { WitnessColumn = ComponentType<PlayModeTestBurstWitness>.Value };

            witnesses.RunChunks(ref witnessJob);
            Assert.AreEqual(1, frentWorld.World.GetComponent<PlayModeTestBurstWitness>(firstWitness).RanManaged, "negative control: a managed run must be detected");

            float giveUpAtRealtime = Time.realtimeSinceStartup + 60f;
            int lastWitness = 1;
            while (Time.realtimeSinceStartup < giveUpAtRealtime)
            {
                JobHandle scheduled = witnesses.ScheduleBurstSingleThreaded(witnessJob, frentWorld.World);
                scheduled.Complete();
                lastWitness = frentWorld.World.GetComponent<PlayModeTestBurstWitness>(firstWitness).RanManaged;
                if (lastWitness == 0)
                    break;
                yield return null;
            }

            Object.Destroy(host);
            Assert.AreEqual(0, lastWitness, "ChunkJob ran managed for 60 s: Burst did not compile it (missing RegisterGenericJobType, or Frent.Native IL that Burst rejects; read the Editor log)");
        }
    }
}
