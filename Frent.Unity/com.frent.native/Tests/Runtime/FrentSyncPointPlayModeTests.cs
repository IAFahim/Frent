using System.Collections;
using Frent.Native;
using Frent.Native.UnityBridge;
using Frent.Native.UnityBridge.PlayModeTests;
using NUnit.Framework;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.TestTools;

[assembly: RegisterGenericJobType(typeof(ChunkJobParallel<DestroyWhenHealthIsZero>))]

namespace Frent.Native.UnityBridge.PlayModeTests
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>Runs before FrentWorldBehaviour.Update and records whether the watched entity still exists then.</summary>
    [DefaultExecutionOrder(-20000)]
    public sealed class EntityProbeBeforeFrentUpdate : MonoBehaviour
    {
        public FrentWorldBehaviour Host;
        [System.NonSerialized] public Entity Watched;
        public bool Watching;
        public bool ExistedBeforeFrentUpdate;

        void Update()
        {
            if (Watching && Host != null && Host.IsCreated)
                ExistedBeforeFrentUpdate = Host.World.Exists(Watched);
        }
    }

    public unsafe struct DestroyWhenHealthIsZero : IChunkJob
    {
        public ComponentType HealthColumn;
        public EntityCommandBuffer.ParallelWriter Commands;

        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            ChunkView rows = chunk;
            PlayModeTestHealth* health = rows.GetComponents<PlayModeTestHealth>(HealthColumn);
            for (int row = 0; row < rows.Count; row++)
                if (health[row].Value <= 0)
                    Commands.DestroyEntity(chunkIndexInQuery, rows.Entities[row]);
        }
    }

    public struct DestroyZeroHealthSystem : IFrentJobSystem
    {
        NativeQuery withHealth;
        ComponentType healthColumn;

        public static SystemDesc Access => default(SystemDesc).Read<PlayModeTestHealth>();

        public void OnCreate(ref FrentSystemContext context)
        {
            withHealth = context.World.Query().With<PlayModeTestHealth>().Build();
            healthColumn = ComponentType<PlayModeTestHealth>.Value;
        }

        public JobHandle OnUpdate(ref FrentSystemContext context)
        {
            DestroyWhenHealthIsZero job = new DestroyWhenHealthIsZero { HealthColumn = healthColumn, Commands = context.CommandBuffer.AsParallelWriter() };
            return withHealth.ScheduleBurst(job, context.World, context.Access, context.Dependency);
        }

        public void OnDestroy(ref FrentSystemContext context) { }
    }

    public sealed class FrentSyncPointPlayModeTests
    {
        static IEnumerator UnityRunsAPlayerLoopSetDuringAFrameFromTheNextFrame()
        {
            yield return null;
        }

        [UnityTest]
        public IEnumerator EndOfFrameSyncPlaysBackBeforeTheNextFrameStartsAndStartOfFrameSyncDoesNot()
        {
            GameObject host = new GameObject("Frent World Under Test");
            FrentWorldBehaviour frentWorld = host.AddComponent<FrentWorldBehaviour>();
            EntityProbeBeforeFrentUpdate probe = host.AddComponent<EntityProbeBeforeFrentUpdate>();
            probe.Host = frentWorld;
            yield return null;

            // negative control: the default sync point runs in the next frame's FrentWorldBehaviour.Update, after the probe
            probe.Watched = frentWorld.World.CreateEntity(new PlayModeTestHealth { Value = 0 });
            probe.Watching = true;
            frentWorld.CreateCommandBufferPlayedBackAtSyncPoint().DestroyEntity(probe.Watched);
            yield return null;
            Assert.IsTrue(probe.ExistedBeforeFrentUpdate, "StartOfNextFrame: the entity still exists before FrentWorldBehaviour.Update");
            Assert.IsFalse(frentWorld.World.Exists(probe.Watched));
            Assert.IsFalse(FrentPlayerLoop.IsInstalled, "no end-of-frame entry while no behaviour asks for it");

            frentWorld.SyncPoint = FrentSyncPoint.EndOfFrame;
            Assert.IsTrue(FrentPlayerLoop.IsInstalled, "EndOfFrame adds the PostLateUpdate entry");
            yield return UnityRunsAPlayerLoopSetDuringAFrameFromTheNextFrame();
            probe.Watched = frentWorld.World.CreateEntity(new PlayModeTestHealth { Value = 0 });
            frentWorld.CreateCommandBufferPlayedBackAtSyncPoint().DestroyEntity(probe.Watched);
            yield return null;
            Assert.IsFalse(probe.ExistedBeforeFrentUpdate, "EndOfFrame: the buffer was played back at the end of the previous frame");

            Object.Destroy(host);
            yield return null;
            Assert.IsFalse(FrentPlayerLoop.IsInstalled, "the entry leaves the player loop with the last behaviour");
            Assert.AreEqual(0, FrentPlayerLoop.RegisteredCount);
        }

        [UnityTest]
        public IEnumerator SystemsScheduleInLateUpdateAndTheirCommandsApplyAtTheSyncPoint()
        {
            GameObject host = new GameObject("Frent World Under Test");
            FrentWorldBehaviour frentWorld = host.AddComponent<FrentWorldBehaviour>();
            frentWorld.SyncPoint = FrentSyncPoint.EndOfFrame;
            frentWorld.Systems.Add(new DestroyZeroHealthSystem(), DestroyZeroHealthSystem.Access);
            Entity doomed = frentWorld.World.CreateEntity(new PlayModeTestHealth { Value = 0 });
            Entity survivor = frentWorld.World.CreateEntity(new PlayModeTestHealth { Value = 5 });

            // A component added mid-frame may get its first LateUpdate this frame or the next: wait two frames, so that at
            // least one LateUpdate scheduled the system and one end-of-frame sync played its buffer back.
            yield return null;
            yield return null;
            Assert.IsFalse(frentWorld.Systems.HasScheduledFrame, "the end-of-frame sync point completed the frame");
            Assert.IsFalse(frentWorld.World.Exists(doomed));
            Assert.IsTrue(frentWorld.World.Exists(survivor));

            Object.Destroy(host);
            yield return null;
            Assert.IsFalse(frentWorld.IsCreated, "destroying the behaviour disposes the systems and the world");
        }
    }
}
