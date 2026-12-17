namespace Frent.Native.Tests;

public unsafe class CommandBufferTests : WorldTest
{

    [Test, NonParallelizable]
    public void DirectPlaybackUsesNoParallelSlotTable()
    {
        var e = World.CreateEntity(new Health(0));
        var baseline = NativeAllocator.DefaultLiveBytes;
        var ecb = World.CreateCommandBuffer();
        try
        {
            ecb.SetComponent(e, new Health(7));
            Assert.That(NativeAllocator.DefaultLiveBytes - baseline, Is.LessThan(5 * 1024));
            Assert.That(ecb.RecordedBytes, Is.EqualTo(17));
            ecb.Playback(ref World);
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(7));
            Assert.That(ecb.IsEmpty);

            ecb.SetComponent(e, new Health(9));
            var parallel = ecb.AsParallelWriter();
            parallel.ForThread(0).SetComponent(100, e, new Health(100));
            parallel.ForThread(EntityCommandBuffer.ThreadSlotCount - 1).SetComponent(101, e, new Health(101));
            Assert.That(ecb.CountCommands(), Is.EqualTo(3));
            ecb.Playback(ref World);
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(101));

            ecb.SetComponent(e, new Health(8));
            ecb.ClearAndRelease();
            Assert.That(ecb.IsEmpty);
            ecb.Playback(ref World);
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(101));
            ecb.SetComponent(e, new Health(10));
            ecb.Playback(ref World);
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(10));
        }
        finally { ecb.Dispose(); }
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(baseline));
    }

    [Test]
    public void DirectCommandsPlayBackInOrder()
    {
        var e = World.CreateEntity(new Health(1));
        var gone = World.CreateEntity(new Health(2));
        var ecb = World.CreateCommandBuffer();
        try
        {
            ecb.AddComponent(e, new Position(1, 2, 3));
            ecb.SetComponent(e, new Health(10));
            ecb.SetComponent(e, new Health(11)); // later wins
            ecb.AddComponent(e, ComponentType<TagA>.Value);
            ecb.RemoveComponent<Health>(gone);
            ecb.DestroyEntity(gone);
            ecb.DestroyEntity(gone); // destroying twice is a no-op
            Assert.That(World.HasComponent<Position>(e), Is.False, "nothing happens before playback");
            Assert.That(ecb.CountCommands(), Is.EqualTo(7));
            ecb.Playback(ref World);
            Assert.That(World.GetComponent<Position>(e).Y, Is.EqualTo(2));
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(11));
            Assert.That(World.HasComponent<TagA>(e));
            Assert.That(World.Exists(gone), Is.False);
            Assert.That(ecb.CountCommands(), Is.EqualTo(0), "playback empties the buffer");
            ecb.Playback(ref World); // empty playback is fine
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void DeferredEntitiesAreRemapped()
    {
        var arch = World.GetOrCreateArchetype(ComponentType<Health>.Value);
        var ecb = World.CreateCommandBuffer();
        try
        {
            var d1 = ecb.CreateEntity(arch);
            var d2 = ecb.CreateEntity(arch);
            Assert.That(d1.IsDeferred && d2.IsDeferred && d1 != d2);
            ecb.SetComponent(d1, new Health(100));
            ecb.AddComponent(d2, new Position(5, 5, 5));
            ecb.SetComponent(d2, new Health(200));
            ecb.Playback(ref World);
            Assert.That(World.EntityCount, Is.EqualTo(2));
            var q = World.Query().With<Health>().Without<Position>().Build();
            Assert.That(q.CalculateEntityCount(), Is.EqualTo(1));
            foreach (var chunk in q.GetChunkIterator())
                Assert.That(chunk.GetComponents<Health>(ComponentType<Health>.Value)[0].Value, Is.EqualTo(100));
            foreach (var chunk in World.Query().With<Position>().Build().GetChunkIterator())
            {
                Assert.That(chunk.GetComponents<Health>(ComponentType<Health>.Value)[0].Value, Is.EqualTo(200));
                Assert.That(chunk.GetComponents<Position>(ComponentType<Position>.Value)[0].X, Is.EqualTo(5));
            }
            // deferred ids restart after playback
            Assert.That(ecb.CreateEntity(arch), Is.EqualTo(d1));
            ecb.Clear();
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void LargeComponentsAndManyCommandsSpanBlocks()
    {
        var e = World.CreateEntity(new Health(0));
        var ecb = World.CreateCommandBuffer();
        try
        {
            for (int i = 0; i < 5000; i++)
                ecb.SetComponent(e, new Health(i));
            ecb.AddComponent(e, new Mat4 { M33 = 7 });
            ecb.AddComponent(e, new Odd100 { First = 9 });
            ecb.Playback(ref World);
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(4999));
            Assert.That(World.GetComponent<Mat4>(e).M33, Is.EqualTo(7));
            Assert.That(World.GetComponent<Odd100>(e).First, Is.EqualTo(9));
        }
        finally { ecb.Dispose(); }
    }

    struct SpawnJob : IChunkJob
    {
        public EntityCommandBuffer.ParallelWriter Writer;
        public Archetype Spawn;
        public ComponentType Health, Position;
        public void Execute(in ChunkView chunk, int index)
        {
            var hp = chunk.GetComponents<Health>(Health);
            for (int i = 0; i < chunk.Count; i++)
            {
                if (hp[i].Value % 2 == 0)
                    Writer.DestroyEntity(index, chunk.Entities[i]);
                else
                {
                    Writer.AddComponent(index, chunk.Entities[i], Position, new Position(hp[i].Value, 0, 0));
                    var d = Writer.CreateEntity(index, Spawn);
                    Writer.SetComponent(index, d, Health, new Health(-hp[i].Value));
                }
            }
        }
    }

    [Test]
    public void ParallelWriterFromScheduleParallel()
    {
        const int N = 30_000;
        var arch = World.GetOrCreateArchetype(ComponentType<Health>.Value);
        var es = new Entity[N];
        for (int i = 0; i < N; i++) es[i] = World.CreateEntity(new Health(i));
        var ecb = World.CreateCommandBuffer();
        try
        {
            var job = new SpawnJob
            {
                Writer = ecb.AsParallelWriter(),
                Spawn = World.GetOrCreateArchetype(ComponentType<Health>.Value, ComponentType<TagB>.Value),
                Health = ComponentType<Health>.Value,
                Position = ComponentType<Position>.Value,
            };
            World.Query().With<Health>().Build().ScheduleParallel(job);
            Assert.That(ecb.DeferredEntityCount, Is.EqualTo(N / 2));
            ecb.Playback(ref World);
            Assert.That(World.EntityCount, Is.EqualTo(N));
            for (int i = 0; i < N; i++)
            {
                Assert.That(World.Exists(es[i]), Is.EqualTo(i % 2 == 1));
                if (i % 2 == 1) Assert.That(World.GetComponent<Position>(es[i]).X, Is.EqualTo((float)i));
            }
            var spawned = new HashSet<int>();
            foreach (var chunk in World.Query().With<TagB>().Build().GetChunkIterator())
            {
                var hp = chunk.GetComponents<Health>(ComponentType<Health>.Value);
                for (int i = 0; i < chunk.Count; i++) Assert.That(spawned.Add(-hp[i].Value));
            }
            Assert.That(spawned.Count, Is.EqualTo(N / 2));
            Assert.That(spawned.All(v => v % 2 == 1));
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void ParallelPlaybackIsDeterministic()
    {
        // Threads record into the same entity with different sort keys in random timing; playback must follow sort keys.
        string Run()
        {
            var w = NativeWorld.Create();
            var ecb = w.CreateCommandBuffer();
            try
            {
                var target = w.CreateEntity(new Health(0));
                var arch = w.GetOrCreateArchetype(ComponentType<Health>.Value, ComponentType<TagC>.Value);
                var writer = ecb.AsParallelWriter();
                var hp = ComponentType<Health>.Value;
                Parallel.For(0, 256, new ParallelOptions { MaxDegreeOfParallelism = 4 }, key =>
                {
                    Thread.SpinWait(Random.Shared.Next(2000));
                    for (int j = 0; j < 10; j++)
                    {
                        writer.SetComponent(key, target, hp, new Health(key * 100 + j));
                        var d = writer.CreateEntity(key, arch);
                        writer.SetComponent(key, d, hp, new Health(key * 100 + j));
                    }
                });
                ecb.Playback(ref w);
                var sb = new System.Text.StringBuilder();
                sb.Append(w.GetComponent<Health>(target).Value).Append(';');
                foreach (var chunk in w.Query().With<TagC>().Build().GetChunkIterator())
                {
                    var h = chunk.GetComponents<Health>(hp);
                    for (int i = 0; i < chunk.Count; i++) sb.Append(chunk.Entities[i].Index).Append('=').Append(h[i].Value).Append(',');
                }
                return sb.ToString();
            }
            finally { ecb.Dispose(); w.Dispose(); }
        }

        string first = Run();
        Assert.That(first, Does.StartWith("25509;"), "highest sort key's last write wins");
        for (int i = 0; i < 5; i++) Assert.That(Run(), Is.EqualTo(first));
    }

    [Test]
    public void ParallelWriterManyThreadsNoLostCommands()
    {
        Platform.RequireThreads();
        var target = World.CreateEntity(new Health(0));
        var ecb = World.CreateCommandBuffer();
        try
        {
            var writer = ecb.AsParallelWriter();
            var arch = World.GetOrCreateArchetype(ComponentType<Counter>.Value);
            var threads = Enumerable.Range(0, 8).Select(t => new Thread(() =>
            {
                for (int i = 0; i < 20_000; i++) writer.CreateEntity(t * 20_000 + i, arch);
            })).ToArray();
            foreach (var th in threads) th.Start();
            foreach (var th in threads) th.Join();
            Assert.That(ecb.CountCommands(), Is.EqualTo(160_000));
            ecb.Playback(ref World);
            Assert.That(World.Query().With<Counter>().Build().CalculateEntityCount(), Is.EqualTo(160_000));
            Assert.That(World.Exists(target));
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void UsingADeferredEntityBeforeCreationThrows()
    {
        var arch = World.GetOrCreateArchetype(ComponentType<Health>.Value);
        var ecb = World.CreateCommandBuffer();
        try
        {
            var w = ecb.AsParallelWriter();
            var d = w.CreateEntity(5, arch);
            w.SetComponent(1, d, ComponentType<Health>.Value, new Health(1)); // sorts before its creation
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
            Assert.That(ecb.CountCommands(), Is.EqualTo(0));
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void BufferIsReusableAcrossManyPlaybacks()
    {
        var target = World.CreateEntity(new Health(0));
        var arch = World.GetOrCreateArchetype(ComponentType<Counter>.Value);
        var ecb = World.CreateCommandBuffer();
        try
        {
            var rng = new Random(3);
            int expected = 0;
            for (int round = 0; round < 12; round++)
            {
                int n = rng.Next(1, 4000) * (round % 3 == 0 ? 10 : 1);
                var pw = ecb.AsParallelWriter();
                Parallel.For(0, 8, t =>
                {
                    for (int i = t; i < n; i += 8) pw.CreateEntity(i, arch);
                });
                for (int i = 0; i < 100; i++) ecb.SetComponent(target, new Health(round * 1000 + i));
                if (round % 4 == 3) ecb.AddComponent(target, new Mat4 { M00 = round }); // larger payload
                Assert.That(ecb.CountCommands(), Is.EqualTo(n + 100 + (round % 4 == 3 ? 1 : 0)));
                ecb.Playback(ref World);
                expected += n;
                Assert.That(World.Query().With<Counter>().Build().CalculateEntityCount(), Is.EqualTo(expected));
                Assert.That(World.GetComponent<Health>(target).Value, Is.EqualTo(round * 1000 + 99));
                if (round == 6)
                {
                    ecb.ClearAndRelease();
                    Assert.That(ecb.CountCommands(), Is.EqualTo(0));
                }
            }
            Assert.That(World.GetComponent<Mat4>(target).M00, Is.EqualTo(11));
        }
        finally { ecb.Dispose(); }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReleaseReturnsToIdleMemoryAndExistingWritersRecordAgain(bool playBeforeRelease)
    {
        var entity = World.CreateEntity(new Health(0));
        var ecb = World.CreateCommandBuffer();
        try
        {
            var bytes = NativeAllocator.DefaultLiveBytes;
            var blocks = NativeAllocator.DefaultLiveBlocks;
            var writer = ecb.AsParallelWriter();
            var first = writer.ForThread(0);
            var last = writer.ForThread(EntityCommandBuffer.ThreadSlotCount - 1);
            ecb.SetComponent(entity, new Health(1));
            writer.SetComponent(10, entity, new Health(2));
            first.SetComponent(20, entity, new Health(3));
            last.SetComponent(30, entity, new Health(4));
            if (playBeforeRelease) ecb.Playback(ref World);
            Assert.That(NativeAllocator.DefaultLiveBytes, Is.GreaterThan(bytes));

            ecb.ClearAndRelease();
            ecb.ClearAndRelease();
            Assert.That(ecb.IsEmpty, Is.True);
            Assert.That(ecb.CountCommands(), Is.Zero);
            Assert.That(ecb.RecordedBytes, Is.Zero);
            Assert.That(ecb.DeferredEntityCount, Is.Zero);
            Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(bytes));
            Assert.That(NativeAllocator.DefaultLiveBlocks, Is.EqualTo(blocks));
            Assert.That(World.GetComponent<Health>(entity).Value, Is.EqualTo(playBeforeRelease ? 4 : 0));

            Parallel.Invoke(
                () => first.SetComponent(60, entity, new Health(7)),
                () => last.SetComponent(50, entity, new Health(6)),
                () => writer.SetComponent(40, entity, new Health(5)));
            Assert.That(ecb.CountCommands(), Is.EqualTo(3));
            ecb.Playback(ref World);
            Assert.That(World.GetComponent<Health>(entity).Value, Is.EqualTo(7));
            ecb.ClearAndRelease();
            Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(bytes));
            Assert.That(NativeAllocator.DefaultLiveBlocks, Is.EqualTo(blocks));
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void IsEmptyAndPlaybackSeeEveryWriterSlot()
    {
        var e = World.CreateEntity(new Health(0));
        var ecb = World.CreateCommandBuffer();
        try
        {
            Assert.That(ecb.IsEmpty);
            var pw = ecb.AsParallelWriter();
            // the direct slot, every lane (sort keys spread over the 64 lanes) and the first and last thread slots
            ecb.SetComponent(e, new Health(1));
            for (int key = 0; key < 4096; key++) pw.SetComponent(key, e, new Health(2 + key));
            pw.ForThread(0).SetComponent(5000, e, new Health(7000));
            pw.ForThread(EntityCommandBuffer.ThreadSlotCount - 1).SetComponent(5001, e, new Health(7001));
            Assert.That(ecb.IsEmpty, Is.False);
            Assert.That(ecb.CountCommands(), Is.EqualTo(1 + 4096 + 2));
            ecb.Playback(ref World);
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(7001), "the highest sort key, in the last thread slot, wins");
            Assert.That(ecb.IsEmpty, "playback resets every slot it used");
            Assert.That(ecb.CountCommands(), Is.EqualTo(0));

            pw.ForThread(EntityCommandBuffer.ThreadSlotCount - 1).SetComponent(1, e, new Health(9));
            Assert.That(ecb.IsEmpty, Is.False);
            ecb.Clear();
            Assert.That(ecb.IsEmpty);
            ecb.Playback(ref World);
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(7001), "a cleared buffer plays nothing");

            ecb.ClearAndRelease();
            ecb.SetComponent(e, new Health(3));
            ecb.Playback(ref World);
            Assert.That(World.GetComponent<Health>(e).Value, Is.EqualTo(3), "a released buffer records again");
        }
        finally
        {
            ecb.Dispose();
        }
    }
}
