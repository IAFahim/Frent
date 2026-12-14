using System.Collections;
using Frent.Native;
using Frent.Native.UnityBridge;
using Frent.Native.UnityBridge.PlayModeTests;
using NUnit.Framework;
using Unity.Burst;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.TestTools;

[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<RecordWhetherJobRanManaged>))]

namespace Frent.Native.UnityBridge.PlayModeTests
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    public struct PlayModeTestHealth { public int Value; }

    public struct PlayModeTestBurstWitness { public int RanManaged; }

    public unsafe struct RecordWhetherJobRanManaged : IChunkJob
    {
        public ComponentType WitnessColumn;

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            ChunkView rows = chunk;
            int ranManaged = 0;
            MarkRanManaged(ref ranManaged);
            PlayModeTestBurstWitness* witnesses = rows.GetComponents<PlayModeTestBurstWitness>(WitnessColumn);
            for (int row = 0; row < rows.Count; row++)
                witnesses[row].RanManaged = ranManaged;
        }

        [BurstDiscard]
        static void MarkRanManaged(ref int ranManaged)
        {
            ranManaged = 1;
        }
    }

    public sealed class FrentWorldBehaviourPlayModeTests
    {
        [UnityTest]
        public IEnumerator CommandBufferPlaysBackAtNextFrameStartAndVersionAdvances()
        {
            GameObject host = new GameObject("Frent World Under Test");
            FrentWorldBehaviour frentWorld = host.AddComponent<FrentWorldBehaviour>();
            yield return null;

            uint versionWhenRecorded = frentWorld.World.GlobalVersion;
            Entity doomed = frentWorld.World.CreateEntity(new PlayModeTestHealth { Value = 0 });
            EntityCommandBuffer commands = frentWorld.CreateCommandBufferPlayedBackAtSyncPoint();
            commands.DestroyEntity(doomed);
            Assert.IsTrue(frentWorld.World.Exists(doomed), "recorded commands wait for the sync point");

            yield return null;

            Assert.IsFalse(frentWorld.World.Exists(doomed), "the sync point at the next frame start played the buffer back");
            Assert.IsTrue(frentWorld.World.GlobalVersion > versionWhenRecorded, "the world version advances every frame");

            Object.Destroy(host);
            yield return null;
            Assert.IsFalse(frentWorld.IsCreated, "destroying the behaviour disposes its world");
        }

        [UnityTest]
        public IEnumerator ChunkJobRunsAsBurstCodeAndManagedControlIsDetected()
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
                JobHandle scheduled = witnesses.ScheduleBurst(witnessJob, frentWorld.World);
                scheduled.Complete();
                lastWitness = frentWorld.World.GetComponent<PlayModeTestBurstWitness>(firstWitness).RanManaged;
                if (lastWitness == 0)
                    break;
                yield return null;
            }

            Object.Destroy(host);
            Assert.AreEqual(0, lastWitness, "ChunkJobParallel ran managed for 60 s: Burst did not compile it (missing RegisterGenericJobType, or Frent.Native IL that Burst rejects; read the Editor log)");
        }
    }
}
