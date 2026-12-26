using System;
using System.IO;
using NUnit.Framework;
using StudioParity;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace Frent.Native.Entities.StudioCompat.Tests
{
    [TestFixture]
    public unsafe class StudioCompatTests
    {
        [Test]
        public void SharedParitySceneRuns240TicksAndPrintsDigests()
        {
            ParityResult r = StudioParityScene.Run(240, 128);
            TestContext.Out.WriteLine($"FRENT_TICK_1={r.Tick1:X16}");
            TestContext.Out.WriteLine($"FRENT_TICK_30={r.Tick30:X16}");
            TestContext.Out.WriteLine($"FRENT_TICK_60={r.Tick60:X16}");
            TestContext.Out.WriteLine($"FRENT_TICK_120={r.Tick120:X16}");
            TestContext.Out.WriteLine($"FRENT_TICK_180={r.Tick180:X16}");
            TestContext.Out.WriteLine($"FRENT_TICK_240={r.Tick240:X16}");
            TestContext.Out.WriteLine($"FRENT_FOLD={r.FoldAll:X16}");
            TestContext.Out.WriteLine($"FRENT_SIMD={r.ContainersAndSimd:X16}");
            TestContext.Out.WriteLine($"FRENT_SOFTMAX={r.SoftmaxDigest:X16}");
            TestContext.Out.WriteLine($"FRENT_XXHASH3={r.HashDigest:X16}");
            TestContext.Out.WriteLine($"FRENT_STARTS={r.Starts} UPDATES={r.Updates} ACTIVE={r.ActiveCount}");
            TestContext.Out.WriteLine(StudioParityScene.FormatBody("FRENT_B0", in r.FirstBodyTick1));
            TestContext.Out.WriteLine(StudioParityScene.FormatBody("FRENT_B1", in r.SecondBodyTick1));

            Assert.That(r.Tick1, Is.EqualTo(0x01067E98A3C7BF5BUL));
            Assert.That(r.Tick30, Is.EqualTo(0xACDE06D8476593CFUL));
            Assert.That(r.Tick60, Is.EqualTo(0x9A1B83FD03AEF3E1UL));
            Assert.That(r.Tick120, Is.EqualTo(0x87343D5500D4F6FFUL));
            Assert.That(r.Tick180, Is.EqualTo(0x05E376D4D73E5FFAUL));
            Assert.That(r.Tick240, Is.EqualTo(0x282A58AC8866D973UL));
            Assert.That(r.FoldAll, Is.EqualTo(0x0AFCE2C0D4599211UL));
            Assert.That(r.ContainersAndSimd, Is.EqualTo(0xF6FC4FE9A75300D9UL));
            Assert.That(r.SoftmaxDigest, Is.EqualTo(0xF75DD18BA8A56FBBUL));
            Assert.That(r.HashDigest, Is.EqualTo(0xAFCB27F54912045CUL));
            Assert.That(r.Starts, Is.EqualTo(1));
            Assert.That(r.Updates, Is.EqualTo(240));
            Assert.That(r.ActiveCount, Is.EqualTo(9));
        }

#if STUDIO_LIBS_PRESENT
        [Test]
        public void PyWorldAndBodiesStep120Ticks()
        {
            Py.Unity.PyWorld pw = Py.Unity.PyWorld.Create(64);
            try
            {
                var settings = new Py.Unity.PyWorldSettings
                {
                    Gravity = new Py.V3(0f, -9.81f, 0f),
                    Capacity = 64,
                    SolverIterations = 4,
                    Substeps = 1
                };
                Py.Unity.PyWorldSetup.Apply(ref *pw.Value, settings, 1f / 60f);
                var def = new Py.Unity.PyBodyDefinition
                {
                    Shape = Py.Unity.PyShapeKind.Sphere,
                    Size = new Py.V3(0.5f, 0.5f, 0.5f),
                    Mode = Py.Unity.PyBodyMode.Dynamic,
                    Mass = 1f,
                    GravityFactor = 1f
                };
                int body = Py.Unity.PyBodies.Add(ref *pw.Value, def, new Py.Pose(Py.Q.Identity, new Py.V3(0f, 5f, 0f)));
                for (int i = 0; i < 120; i++) pw.Value->Step();
                float y = pw.Value->Bodies[body].Pose.pos.y;
                TestContext.Out.WriteLine($"PY_FINAL_Y={y:R} BITS={BitConverter.SingleToInt32Bits(y):X8}");
                Assert.That(y, Is.LessThan(0f));
            }
            finally
            {
                pw.Dispose();
            }
        }

        [Test]
        public void SvColumnsCompilesAndStepsRealBindingPackJson()
        {
            string packPath = "/home/i/GitHub/studio-new/eng/Binding.Tests/pack.json";
            string json = File.ReadAllText(packPath);
            var pack = Sv.Columns.PackJson.Read(json);
            Assert.That(pack, Is.Not.Null);
            using var compiled = pack.Compile();
            using var world = new Sv.Columns.ColumnWorld(compiled, 16);
            int slot = world.Spawn(0);
            world.OpenFrame();
            world.CloseFrame();
            int hp = world.Get(slot, 0);
            TestContext.Out.WriteLine($"SV_PACK_HP={hp}");
            Assert.That(hp, Is.EqualTo(100));
        }

        [Test]
        public void GiWorldPlacesProcessesAndQueries()
        {
            Gi.Entities.GiHostMemory.InstallBeforeGiIsTouched();
            byte w = Gi.World.New();
            try
            {
                byte grid = Gi.Grid.New(w, 5, 0f, 0f, 32f);
                byte layer = Gi.Layer.New(w);
                sbyte[] patch = { 10, 20, 10, 20, 40, 20, 10, 20, 10 };
                byte stamp = Gi.Stamp.New(w, patch, 3, 3);
                Gi.World.Place(w, layer, 8f, 8f, stamp, 1);
                Gi.World.Process(w);
                short val = Gi.World.Query(w, grid, layer, 8, 8);
                TestContext.Out.WriteLine($"GI_QUERY_CENTER={val}");
                Assert.That(val, Is.GreaterThan(0));
            }
            finally
            {
                Gi.World.Free(w);
            }
        }

        [Test]
        public void NeedleBurstSoftmaxRunsOnAvx2AndProducesNormalizedDigest()
        {
            const int n = 64;
            float* data = stackalloc float[n];
            for (int i = 0; i < n; i++) data[i] = ((i * 17) % 31 - 15) * 0.125f;
            int lane = Needle.BurstKernels.BurstSoftmax.Lane();
            Needle.BurstKernels.BurstSoftmax.Invoke(data, n);
            float sum = 0f;
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < n; i++)
            {
                sum += data[i];
                h ^= (uint)BitConverter.SingleToInt32Bits(data[i]);
                h *= 1099511628211UL;
            }
            TestContext.Out.WriteLine($"NEEDLE_LANE={lane} SUM={sum:R} DIGEST={h:X16}");
            Assert.That(sum, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(h, Is.EqualTo(0xAB264CB269884403UL));
        }

        [Test]
        public void SaPoseAlgebraAndMotionInertializationExecute()
        {
            var a = new SA.BonePose { Position = float3.zero, Rotation = quaternion.identity, Scale = new float3(1f, 1f, 1f) };
            var b = new SA.BonePose { Position = new float3(2f, 4f, 6f), Rotation = quaternion.RotateY(0.5f), Scale = new float3(1f, 1f, 1f) };
            var mid = SA.PoseAlgebra.Lerp(in a, in b, 0.5f);
            Assert.That(mid.Position.x, Is.EqualTo(1f).Within(1e-5f));
            var decay = SA.Motion.Inertialization.ScalarDecay.Create(1f, 0f, 0.25f);
            Assert.That(decay.Duration, Is.GreaterThanOrEqualTo(0f));
        }

        [Test]
        public void InpWorldCreatesAndAdvances()
        {
            var cfg = new Inp.Config { Seats = 1, Routes = 1, Actions = 4, History = 32, HistoryTicks = 16, Rules = 4, Signals = 8 };
            long bytes = Inp.World.Bytes(cfg);
            IntPtr mem = System.Runtime.InteropServices.Marshal.AllocHGlobal((IntPtr)bytes);
            try
            {
                bool ok = Inp.World.TryCreate((void*)mem, bytes, cfg, 0, out Inp.World world);
                Assert.That(ok, Is.True);
                Assert.That(world.Tick, Is.GreaterThanOrEqualTo(0));
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(mem);
            }
        }

        [Test]
        public void BondCoreEdgesSortDeterministically()
        {
            var edges = stackalloc Bond.Edge[3];
            edges[0] = new Bond.Edge(default, 1, 5, 2);
            edges[1] = new Bond.Edge(default, 1, 1, 9);
            edges[2] = new Bond.Edge(default, 1, 1, 3);
            var scratch = stackalloc Bond.Edge[3];
            Bond.Edges.Sort(edges, 3, scratch);
            Assert.That(Bond.Edges.IsSorted(edges, 3), Is.True);
            Assert.That(edges[0].Slot, Is.EqualTo(1u));
        }

        [Test]
        public void TlCoreTimelineWorldInstantiates()
        {
            var world = new Tl.TimelineWorld();
            Assert.That(world, Is.Not.Null);
        }

        [Test]
        public void LoadedUnitySvColumnsSceneDecodesRealPackBlobAndEntityOverrides()
        {
            string scenePath = Environment.GetEnvironmentVariable("FRENT_SV_SCENE")
                ?? "/home/i/GitHub/_work/frent-unity7-probe/sv-columns.frentscene";
            string packPath = "/home/i/GitHub/studio-new/eng/Binding.Tests/pack.json";
            if (!File.Exists(scenePath))
                Assert.Ignore("Unity-exported sv-columns.frentscene not present.");

            long liveBefore = Unity.Collections.LowLevel.Unsafe.UnsafeUtility.LiveBlocks;
            byte[] expectedJson = File.ReadAllBytes(packPath);
            using var world = new World("SvColumnsFromUnity");
            using FrentSceneInstance scene = FrentSceneLoader.Load(world, scenePath);
            EntityManager em = world.EntityManager;

            using EntityQuery wq = em.CreateEntityQuery(global::Unity.Entities.ComponentType.ReadOnly<Sv.Columns.Entities.ColumnsWorldConfig>());
            Assert.That(wq.CalculateEntityCount(), Is.EqualTo(1));
            Sv.Columns.Entities.ColumnsWorldConfig cfg = wq.GetSingleton<Sv.Columns.Entities.ColumnsWorldConfig>();
            Assert.That(cfg.Capacity, Is.EqualTo(64));
            Assert.That(cfg.Pack.IsCreated, Is.True);
            Assert.That(cfg.Pack.Value.Json.ToArray(), Is.EqualTo(expectedJson));

            string json = System.Text.Encoding.UTF8.GetString(cfg.Pack.Value.Json.ToArray());
            using var compiled = Sv.Columns.PackJson.Read(json).Compile();
            using var colWorld = new Sv.Columns.ColumnWorld(compiled, cfg.Capacity);

            global::Unity.Entities.Entity player = scene.GetEntity("Player");
            global::Unity.Entities.Entity ally = scene.GetEntity("Ally");
            var playerTpl = em.GetComponentData<Sv.Columns.Entities.ColumnsTemplate>(player);
            var allyTpl = em.GetComponentData<Sv.Columns.Entities.ColumnsTemplate>(ally);
            int pSlot = colWorld.Spawn(playerTpl.Value);
            int aSlot = colWorld.Spawn(allyTpl.Value);
            var pLanes = em.GetBuffer<Sv.Columns.Entities.ColumnsLaneValue>(player, true);
            for (int i = 0; i < pLanes.Length; i++)
                colWorld.Set(pSlot, pLanes[i].Lane, pLanes[i].Value);
            var aLanes = em.GetBuffer<Sv.Columns.Entities.ColumnsLaneValue>(ally, true);
            for (int i = 0; i < aLanes.Length; i++)
                colWorld.Set(aSlot, aLanes[i].Lane, aLanes[i].Value);

            colWorld.OpenFrame();
            colWorld.CloseFrame();
            int healthLane = compiled.FindLane("Health".AsSpan());
            int pHp = colWorld.Get(pSlot, healthLane);
            int aHp = colWorld.Get(aSlot, healthLane);
            TestContext.Out.WriteLine($"SV_FROM_UNITY_PLAYER_HP={pHp} ALLY_HP={aHp} BLOB_LEN={cfg.Pack.Value.Json.Length}");
            Assert.That(pHp, Is.EqualTo(80));
            Assert.That(aHp, Is.EqualTo(100));

            scene.Dispose();
            world.Dispose();
            Assert.That(Unity.Collections.LowLevel.Unsafe.UnsafeUtility.LiveBlocks, Is.EqualTo(liveBefore));
        }
#endif
    }
}
