using System.IO;

namespace Frent.Native.Tests;

public struct SerId { public int Value; public SerId(int v) => Value = v; }
public struct SerPos { public float X, Y, Z; }
public struct SerMix { public double A; public byte B; public short C; }
public struct SerHp : IEnableableComponent { public int Value; }
public struct SerTag { }
public struct SerFlag : IEnableableComponent { }
public struct SerRef { public int Pad; public Entity Target; }
public struct SerNested { public long Before; public SerRef Inner; public Entity Second; }
[InternalBufferCapacity(2)] public struct SerItem : IBufferElementData { public int Value; }
public struct SerLink : IBufferElementData { public Entity Other; public int Weight; }
public struct SerBlobRoot { public int A; public BlobArray<int> Values; }
public struct SerBlobComp { public BlobAssetReference<SerBlobRoot> Blob; public int Extra; }
public struct SerBlobElem : IBufferElementData { public BlobAssetReference<SerBlobRoot> Blob; }
public struct SerRawRef { public int Index, Version, Other; }
public struct SerSection { public int Value; }
public struct SerSectionTag { }
public struct SerMissingProbe { public int Value; }

// same field names, offsets and types: only the registration order (and the type names) differ
public struct OrderA1 { public int X; }
public struct OrderB1 { public float Y; public int Z; }
public struct OrderC1 { public long W; }
public struct OrderA2 { public int X; }
public struct OrderB2 { public float Y; public int Z; }
public struct OrderC2 { public long W; }
public struct OrderB2Changed { public int Z; public float Y; }

public unsafe class SerializationTests : WorldTest
{
    // ------------------------------------------------------------------ helpers

    private static BlobAssetReference<SerBlobRoot> MakeBlob(int a, params int[] values)
    {
        var b = new BlobBuilder(NativeAllocator.Default);
        try
        {
            ref SerBlobRoot root = ref b.ConstructRoot<SerBlobRoot>();
            root.A = a;
            var arr = b.Allocate(ref root.Values, values.Length);
            for (int i = 0; i < values.Length; i++) arr[i] = values[i];
            return b.CreateBlobAssetReference<SerBlobRoot>(NativeAllocator.Default);
        }
        finally { b.Dispose(); }
    }

    private static Dictionary<int, Entity> ById(NativeWorld world, Entity[] entities)
    {
        var map = new Dictionary<int, Entity>();
        foreach (Entity e in entities)
            if (world.HasComponent<SerId>(e)) map.Add(world.GetComponent<SerId>(e).Value, e);
        return map;
    }

    private static WorldReadResult RoundTrip(NativeWorld source, NativeWorld target, WorldReadOptions? options = null)
    {
        byte[] bytes = WorldSerializer.WriteToArray(source);
        options ??= new WorldReadOptions();
        options.CollectEntities = true;
        return WorldSerializer.Read(target, bytes, options);
    }

    // ------------------------------------------------------------------ basics

    [Test]
    public void RoundTripPlainComponentsAndTags()
    {
        for (int i = 0; i < 2000; i++)
        {
            Entity e = World.CreateEntity(new SerId(i), new SerPos { X = i, Y = -i, Z = i * 0.5f });
            if (i % 3 == 0) World.AddComponent(e, new SerMix { A = i * 1.25, B = (byte)i, C = (short)-i });
            if (i % 5 == 0) World.AddComponent<SerTag>(e);
        }

        var target = NativeWorld.Create();
        try
        {
            WorldReadResult r = RoundTrip(World, target);
            Assert.That(r.EntityCount, Is.EqualTo(2000));
            Assert.That(target.EntityCount, Is.EqualTo(2000));
            Assert.That(r.Blobs.IsCreated, Is.False);
            var map = ById(target, r.Entities!);
            for (int i = 0; i < 2000; i++)
            {
                Entity e = map[i];
                Assert.That(target.GetComponent<SerPos>(e).Y, Is.EqualTo(-i));
                Assert.That(target.HasComponent<SerMix>(e), Is.EqualTo(i % 3 == 0));
                if (i % 3 == 0) Assert.That(target.GetComponent<SerMix>(e).C, Is.EqualTo((short)-i));
                Assert.That(target.HasComponent<SerTag>(e), Is.EqualTo(i % 5 == 0));
            }
            Assert.That(target.Query().With<SerTag>().Build().CalculateEntityCount(), Is.EqualTo(400));
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void EmptyWorldRoundTrips()
    {
        byte[] bytes = WorldSerializer.WriteToArray(World);
        Assert.That(bytes.Length, Is.EqualTo(64));
        var target = NativeWorld.Create();
        try
        {
            WorldReadResult r = WorldSerializer.Read(target, bytes);
            Assert.That(r.EntityCount, Is.Zero);
            Assert.That(target.EntityCount, Is.Zero);
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void LoadIntoLiveWorldGivesFreshIdsAndKeepsExistingEntities()
    {
        Entity a = World.CreateEntity(new SerId(1), new SerRef());
        Entity b = World.CreateEntity(new SerId(2), new SerRef { Pad = 9, Target = a });
        World.SetComponent(a, new SerRef { Target = b });

        var target = NativeWorld.Create();
        try
        {
            // the target already uses the saved indices (and a partial chunk of the same archetype)
            var existing = new List<Entity>();
            for (int i = 0; i < 10; i++) existing.Add(target.CreateEntity(new SerId(100 + i), new SerRef { Target = new Entity(i, 1) }));
            WorldReadResult r = RoundTrip(World, target);
            Assert.That(target.EntityCount, Is.EqualTo(12));
            var map = ById(target, r.Entities!);
            Assert.That(map[1], Is.Not.EqualTo(a));
            Assert.That(target.GetComponent<SerRef>(map[1]).Target, Is.EqualTo(map[2]));
            Assert.That(target.GetComponent<SerRef>(map[2]).Target, Is.EqualTo(map[1]));
            Assert.That(target.GetComponent<SerRef>(map[2]).Pad, Is.EqualTo(9));
            for (int i = 0; i < 10; i++)
            {
                Assert.That(target.GetComponent<SerId>(existing[i]).Value, Is.EqualTo(100 + i));
                Assert.That(target.GetComponent<SerRef>(existing[i]).Target, Is.EqualTo(new Entity(i, 1)), "existing entities are not remapped");
            }
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void LargeCollectedLoadKeepsCrossArchetypeReferences()
    {
        Entity anchor = World.CreateEntity(new SerId(-1), new SerNested());
        for (int i = 0; i < 4097; i++)
        {
            var row = World.CreateEntity(new SerId(i), new SerRef { Pad = i, Target = anchor });
            if (i == 4096) World.SetComponent(anchor, new SerNested { Second = row });
        }

        using var target = NativeWorld.Create();
        Entity existing = target.CreateEntity(new SerId(-2), new SerRef { Pad = -2 });
        var result = RoundTrip(World, target);
        Assert.That(result.EntityCount, Is.EqualTo(4098));
        Assert.That(target.EntityCount, Is.EqualTo(4099));
        var rows = ById(target, result.Entities!);
        Assert.That(rows[-1], Is.Not.EqualTo(anchor));
        Assert.That(target.GetComponent<SerNested>(rows[-1]).Second, Is.EqualTo(rows[4096]));
        for (int i = 0; i < 4097; i++)
        {
            var value = target.GetComponent<SerRef>(rows[i]);
            if (value.Target != rows[-1] || value.Pad != i) Assert.Fail($"Incorrect loaded row {i}");
        }
        Assert.That(target.GetComponent<SerRef>(existing).Pad, Is.EqualTo(-2));
    }

    [Test]
    public void EntityReferencesAreRemappedInNestedFieldsBuffersAndRegisteredOffsets()
    {
        EntityReferences.Register<SerRawRef>(0); // Index and Version form an Entity
        Entity a = World.CreateEntity(new SerId(1));
        Entity b = World.CreateEntity(new SerId(2));
        Entity dead = World.CreateEntity(new SerId(3));
        World.DestroyEntity(dead);
        World.AddComponent(a, new SerNested { Before = 5, Inner = new SerRef { Pad = 1, Target = b }, Second = dead });
        World.AddComponent(a, new SerRawRef { Index = b.Index, Version = b.Version, Other = 77 });
        var links = World.AddBuffer<SerLink>(b);
        for (int i = 0; i < 20; i++) links.Add(new SerLink { Other = i % 2 == 0 ? a : dead, Weight = i });

        var target = NativeWorld.Create();
        try
        {
            target.CreateEntities(target.GetOrCreateArchetype(ComponentType<SerPos>.Value), 37); // shift indices
            WorldReadResult r = RoundTrip(World, target);
            var map = ById(target, r.Entities!);
            SerNested n = target.GetComponent<SerNested>(map[1]);
            Assert.That(n.Before, Is.EqualTo(5));
            Assert.That(n.Inner.Target, Is.EqualTo(map[2]));
            Assert.That(n.Second, Is.EqualTo(Entity.Null), "a reference to an entity that was not saved loads as Null");
            SerRawRef raw = target.GetComponent<SerRawRef>(map[1]);
            Assert.That(new Entity(raw.Index, raw.Version), Is.EqualTo(map[2]));
            Assert.That(raw.Other, Is.EqualTo(77));
            var lb = target.GetBuffer<SerLink>(map[2]);
            Assert.That(lb.Length, Is.EqualTo(20));
            for (int i = 0; i < 20; i++)
            {
                Assert.That(lb[i].Weight, Is.EqualTo(i));
                Assert.That(lb[i].Other, Is.EqualTo(i % 2 == 0 ? map[1] : Entity.Null));
            }
        }
        finally
        {
            EntityReferences.Register<SerRawRef>(System.Array.Empty<int>());
            target.Dispose();
        }
    }

    [Test]
    public void BuffersInlineHeapAndEmpty()
    {
        var ents = new List<Entity>();
        for (int i = 0; i < 300; i++)
        {
            Entity e = World.CreateEntity(new SerId(i));
            var buf = World.AddBuffer<SerItem>(e);
            for (int k = 0; k < i % 7; k++) buf.Add(new SerItem { Value = i * 100 + k }); // 0..6: inline (2) and heap
            ents.Add(e);
        }
        World.GetBuffer<SerItem>(ents[13]).TrimExcess();

        var target = NativeWorld.Create();
        try
        {
            WorldReadResult r = RoundTrip(World, target);
            var map = ById(target, r.Entities!);
            for (int i = 0; i < 300; i++)
            {
                var buf = target.GetBuffer<SerItem>(map[i]);
                Assert.That(buf.Length, Is.EqualTo(i % 7));
                Assert.That(buf.IsInline, Is.EqualTo(i % 7 <= 2));
                for (int k = 0; k < i % 7; k++) Assert.That(buf[k].Value, Is.EqualTo(i * 100 + k));
                buf.Add(new SerItem { Value = -1 }); // the loaded buffers grow like any other
            }
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void EnabledBitsSurviveAcrossChunkBoundariesAndPartialChunks()
    {
        const int N = 3000;
        for (int i = 0; i < N; i++)
        {
            Entity e = World.CreateEntity(new SerId(i), new SerHp { Value = i });
            World.AddComponent<SerFlag>(e);
            if (i % 3 == 0) World.SetComponentEnabled<SerHp>(e, false);
            if (i % 7 == 0) World.SetComponentEnabled<SerFlag>(e, false);
        }

        var target = NativeWorld.Create();
        try
        {
            // a partial chunk of the same archetype, so loaded rows start mid-chunk
            for (int i = 0; i < 41; i++)
            {
                Entity e = target.CreateEntity(new SerId(-1 - i), new SerHp());
                target.AddComponent<SerFlag>(e);
                if (i % 2 == 0) target.SetComponentEnabled<SerHp>(e, false);
            }
            WorldReadResult r = RoundTrip(World, target);
            var map = ById(target, r.Entities!);
            for (int i = 0; i < N; i++)
            {
                Assert.That(target.IsComponentEnabled<SerHp>(map[i]), Is.EqualTo(i % 3 != 0), "hp " + i);
                Assert.That(target.IsComponentEnabled<SerFlag>(map[i]), Is.EqualTo(i % 7 != 0), "flag " + i);
                Assert.That(target.GetComponent<SerHp>(map[i]).Value, Is.EqualTo(i));
            }
            int expectedHp = N - (N + 2) / 3 + (41 - 21);
            Assert.That(target.Query().With<SerHp>().Build().CalculateEntityCount(), Is.EqualTo(expectedHp), "disabled counts are consistent");
            Assert.That(target.Query().With<SerFlag>().With<SerHp>().Build().CalculateEntityCount(),
                Is.EqualTo(Enumerable.Range(0, N).Count(i => i % 3 != 0 && i % 7 != 0) + 20));
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void PrefabsAndLinkedEntityGroupsArePreserved()
    {
        Entity root = World.CreateEntity(new SerId(1), new SerPos { X = 3 });
        Entity child = World.CreateEntity(new SerId(2), new SerRef { Target = root });
        World.AddComponent<Prefab>(root);
        World.AddComponent<Prefab>(child);
        var group = World.AddBuffer<LinkedEntityGroup>(root);
        group.Add(root);
        group.Add(child);

        var target = NativeWorld.Create();
        try
        {
            target.CreateEntities(target.GetOrCreateArchetype(ComponentType<SerTag>.Value), 5);
            WorldReadResult r = RoundTrip(World, target);
            var map = ById(target, r.Entities!);
            Assert.That(target.HasComponent<Prefab>(map[1]), Is.True);
            Assert.That(target.Query().With<SerId>().Build().CalculateEntityCount(), Is.Zero, "prefabs stay hidden from queries");
            var g = target.GetBuffer<LinkedEntityGroup>(map[1]);
            Assert.That(g.Length, Is.EqualTo(2));
            Assert.That(g[0].Value, Is.EqualTo(map[1]));
            Assert.That(g[1].Value, Is.EqualTo(map[2]));

            EntityReferences.Register<SerRef>(); // Instantiate remaps registered components only
            Entity copy = target.Instantiate(map[1]);
            Assert.That(target.HasComponent<Prefab>(copy), Is.False);
            var cg = target.GetBuffer<LinkedEntityGroup>(copy);
            Entity childCopy = cg[1].Value;
            Assert.That(target.GetComponent<SerRef>(childCopy).Target, Is.EqualTo(copy));
            Assert.That(target.GetComponent<SerPos>(copy).X, Is.EqualTo(3));
        }
        finally { target.Dispose(); }
    }

    // ------------------------------------------------------------------ type identity

    [Test]
    public void DifferentRegistrationOrderLoadsByStableIdentity()
    {
        _ = ComponentType<OrderA1>.Value;
        _ = ComponentType<OrderB1>.Value;
        _ = ComponentType<OrderC1>.Value;
        for (int i = 0; i < 1000; i++)
            World.CreateEntity(new SerId(i), new OrderA1 { X = i }, new OrderB1 { Y = i * 0.5f, Z = -i }, new OrderC1 { W = (long)i << 33 });
        byte[] bytes = WorldSerializer.WriteToArray(World);

        // the "other process": the same layouts registered in the opposite order, so type indices and chunk column order differ
        ComponentType c2 = ComponentType<OrderC2>.Value, b2 = ComponentType<OrderB2>.Value, a2 = ComponentType<OrderA2>.Value;
        Assert.That(c2.TypeIndex, Is.LessThan(b2.TypeIndex));
        Assert.That(b2.TypeIndex, Is.LessThan(a2.TypeIndex));
        var names = new Dictionary<string, System.Type>
        {
            [typeof(OrderA1).FullName!] = typeof(OrderA2),
            [typeof(OrderB1).FullName!] = typeof(OrderB2),
            [typeof(OrderC1).FullName!] = typeof(OrderC2),
        };
        var options = new WorldReadOptions { CollectEntities = true, TypeResolver = n => names.TryGetValue(n, out var t) ? t : null };

        var target = NativeWorld.Create();
        try
        {
            WorldReadResult r = WorldSerializer.Read(target, bytes, options);
            var map = ById(target, r.Entities!);
            for (int i = 0; i < 1000; i++)
            {
                Entity e = map[i];
                Assert.That(target.GetComponent<OrderA2>(e).X, Is.EqualTo(i));
                Assert.That(target.GetComponent<OrderB2>(e).Y, Is.EqualTo(i * 0.5f));
                Assert.That(target.GetComponent<OrderB2>(e).Z, Is.EqualTo(-i));
                Assert.That(target.GetComponent<OrderC2>(e).W, Is.EqualTo((long)i << 33));
                Assert.That(target.HasComponent<OrderA1>(e), Is.False);
            }
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void ChangedLayoutIsReportedWithTheTypeName()
    {
        World.CreateEntity(new SerId(1), new OrderB1 { Y = 1, Z = 2 });
        byte[] bytes = WorldSerializer.WriteToArray(World);
        var options = new WorldReadOptions { TypeResolver = n => n == typeof(OrderB1).FullName ? typeof(OrderB2Changed) : null };
        var target = NativeWorld.Create();
        try
        {
            Assert.That(WorldSerializer.TryRead(target, bytes, out _, out WorldReadFailure f, options), Is.False);
            Assert.That(f.Error, Is.EqualTo(WorldReadError.TypeChanged));
            Assert.That(f.TypeName, Is.EqualTo(typeof(OrderB1).FullName));
            Assert.That(target.EntityCount, Is.Zero);

            var ex = Assert.Throws<WorldSerializationException>(() => WorldSerializer.Read(target, bytes, options))!;
            Assert.That(ex.Error, Is.EqualTo(WorldReadError.TypeChanged));
            Assert.That(ex.TypeName, Is.EqualTo(typeof(OrderB1).FullName));
            Assert.That(ex.Message, Is.EqualTo(WorldSerializer.MessageOf(WorldReadError.TypeChanged)));
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void MissingTypeIsReportedWithTheTypeName()
    {
        World.CreateEntity(new SerId(1), new SerMissingProbe { Value = 4 });
        byte[] bytes = WorldSerializer.WriteToArray(World, new WorldWriteOptions { Checksum = false });
        byte[] name = System.Text.Encoding.UTF8.GetBytes("SerMissingProbe");
        int at = IndexOf(bytes, name);
        Assert.That(at, Is.GreaterThan(0));
        bytes[at + name.Length - 1] = (byte)'f'; // SerMissingProbf: no such type
        var target = NativeWorld.Create();
        try
        {
            Assert.That(WorldSerializer.TryRead(target, bytes, out _, out WorldReadFailure f), Is.False);
            Assert.That(f.Error, Is.EqualTo(WorldReadError.MissingType));
            Assert.That(f.TypeName, Is.EqualTo(typeof(SerMissingProbe).FullName!.Replace("Probe", "Probf")));
            Assert.That(target.EntityCount, Is.Zero);
        }
        finally { target.Dispose(); }
    }

    private static int IndexOf(byte[] data, byte[] pattern)
    {
        for (int i = 0; i + pattern.Length <= data.Length; i++)
        {
            int k = 0;
            while (k < pattern.Length && data[i + k] == pattern[k]) k++;
            if (k == pattern.Length) return i;
        }
        return -1;
    }

    // ------------------------------------------------------------------ blobs

    [Test]
    public void BlobsAreWrittenOnceAndSharedOnLoad()
    {
        var b1 = MakeBlob(1, 10, 20, 30);
        var b2 = MakeBlob(1, 10, 20, 30);      // same contents, other pointer
        var b3 = MakeBlob(2, 7);
        try
        {
            for (int i = 0; i < 100; i++)
                World.CreateEntity(new SerId(i), new SerBlobComp { Blob = i % 3 == 0 ? b1 : i % 3 == 1 ? b2 : b3, Extra = i });
            Entity none = World.CreateEntity(new SerId(1000), new SerBlobComp { Extra = -1 });
            var elems = World.AddBuffer<SerBlobElem>(none);
            elems.Add(new SerBlobElem { Blob = b3 });
            elems.Add(new SerBlobElem());
            for (int k = 0; k < 5; k++) elems.Add(new SerBlobElem { Blob = b2 });

            byte[] bytes = WorldSerializer.WriteToArray(World);
            Assert.That(IndexOf(bytes, System.BitConverter.GetBytes((ulong)b1.GetUnsafePtr())), Is.EqualTo(-1), "no raw pointer is written");

            var target = NativeWorld.Create();
            var target2 = NativeWorld.Create();
            WorldReadResult r = default, r2 = default;
            try
            {
                r = WorldSerializer.Read(target, bytes, new WorldReadOptions { CollectEntities = true });
                Assert.That(r.BlobCount, Is.EqualTo(2));
                Assert.That(r.NewBlobCount, Is.EqualTo(2));
                Assert.That(r.Blobs.Count, Is.EqualTo(2));
                var map = ById(target, r.Entities!);
                var first = target.GetComponent<SerBlobComp>(map[0]).Blob;
                Assert.That(first.Equals(b1), Is.False, "loaded blobs are new memory");
                for (int i = 0; i < 100; i++)
                {
                    SerBlobComp c = target.GetComponent<SerBlobComp>(map[i]);
                    Assert.That(c.Extra, Is.EqualTo(i));
                    if (i % 3 != 2)
                    {
                        Assert.That(c.Blob, Is.EqualTo(first), "equal contents share one loaded blob");
                        Assert.That(c.Blob.Value.Values.ToArray(), Is.EqualTo(new[] { 10, 20, 30 }));
                    }
                    else
                    {
                        Assert.That(c.Blob.Value.A, Is.EqualTo(2));
                        Assert.That(c.Blob.Value.Values.ToArray(), Is.EqualTo(new[] { 7 }));
                    }
                }
                Assert.That(target.GetComponent<SerBlobComp>(map[1000]).Blob.IsCreated, Is.False);
                var le = target.GetBuffer<SerBlobElem>(map[1000]);
                Assert.That(le[0].Blob.Value.A, Is.EqualTo(2));
                Assert.That(le[1].Blob.IsCreated, Is.False);
                Assert.That(le[6].Blob, Is.EqualTo(first));

                // a second load into the same blob set shares the blobs it already holds
                r2 = WorldSerializer.Read(target2, bytes, new WorldReadOptions { Blobs = r.Blobs, CollectEntities = true });
                Assert.That(r2.NewBlobCount, Is.Zero);
                Assert.That(r2.Blobs.Count, Is.EqualTo(2));
                var map2 = ById(target2, r2.Entities!);
                Assert.That(target2.GetComponent<SerBlobComp>(map2[0]).Blob, Is.EqualTo(first));
            }
            finally
            {
                target.Dispose();
                target2.Dispose();
                r.Blobs.Dispose(); // the set owns the loaded blobs (r2.Blobs is the same set)
            }
        }
        finally
        {
            b1.Dispose();
            b2.Dispose();
            b3.Dispose();
        }
    }

    // ------------------------------------------------------------------ subsets and sections

    [Test]
    public void SaveSubsetByQueryNullsReferencesOutsideIt()
    {
        var all = new List<Entity>();
        for (int i = 0; i < 50; i++)
        {
            Entity e = World.CreateEntity(new SerId(i), new SerHp { Value = i });
            if (i % 2 == 0) World.AddComponent<SerTag>(e);
            if (i % 5 == 0) World.SetComponentEnabled<SerHp>(e, false);
            all.Add(e);
        }
        for (int i = 0; i < 50; i++) World.AddComponent(all[i], new SerRef { Target = all[(i + 1) % 50] });

        NativeQuery q = World.Query().With<SerTag>().With<SerHp>().Build(); // tagged and enabled
        var target = NativeWorld.Create();
        try
        {
            byte[] bytes = WorldSerializer.WriteToArray(World, q);
            WorldReadResult r = WorldSerializer.Read(target, bytes, new WorldReadOptions { CollectEntities = true });
            var expected = Enumerable.Range(0, 50).Where(i => i % 2 == 0 && i % 5 != 0).ToList();
            Assert.That(r.EntityCount, Is.EqualTo(expected.Count));
            var map = ById(target, r.Entities!);
            Assert.That(map.Keys.OrderBy(k => k), Is.EqualTo(expected));
            foreach (int i in expected)
                Assert.That(target.GetComponent<SerRef>(map[i]).Target, Is.EqualTo(Entity.Null), "odd neighbours were not saved");
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void SaveSubsetPreservesFragmentedRunsAcrossSharedArchetypes()
    {
        const int groups = 40;
        const int rows = 96;
        for (int group = 0; group < groups; group++)
        for (int row = 0; row < rows; row++)
        {
            var id = group * rows + row;
            var entity = World.CreateEntity(new SerId(id), new SerHp { Value = id + 1 });
            World.AddSharedComponent(entity, new SerTeam(group + 1));
            if ((row & 1) != 0) World.SetComponentEnabled<SerHp>(entity, false);
        }

        var query = World.Query().With<SerHp>().Build();
        using var writer = NativeByteWriter.Create(1024 * 1024);
        WorldSerializer.Write(World, query, writer);
        long before = NativeAllocator.DefaultLiveBytes;
        long blocks = NativeAllocator.DefaultLiveBlocks;
        var bytes = writer.ToArray();
        writer.Clear();
        WorldSerializer.Write(World, query, writer);
        Assert.That(writer.ToArray(), Is.EqualTo(bytes));
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(before));
        Assert.That(NativeAllocator.DefaultLiveBlocks, Is.EqualTo(blocks));

        var target = NativeWorld.Create();
        try
        {
            var result = WorldSerializer.Read(target, bytes, new WorldReadOptions { CollectEntities = true });
            Assert.That(result.ArchetypeCount, Is.EqualTo(groups));
            Assert.That(result.EntityCount, Is.EqualTo(groups * rows / 2));
            var entities = ById(target, result.Entities!);
            for (int id = 0; id < groups * rows; id += 2)
            {
                var entity = entities[id];
                Assert.That(target.GetComponent<SerHp>(entity).Value, Is.EqualTo(id + 1));
                Assert.That(target.GetSharedComponent<SerTeam>(entity).Id, Is.EqualTo(id / rows + 1));
            }
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void SparseSavedIdsAndEntitiesWithoutComponents()
    {
        // saved indices far above the saved entity count take the sparse remap table
        World.CreateEntities(World.GetOrCreateArchetype(ComponentType<SerPos>.Value), 70_000);
        var picked = new List<Entity>();
        for (int i = 0; i < 20; i++) picked.Add(World.CreateEntity(new SerId(i), new SerTag()));
        for (int i = 0; i < 20; i++) World.AddComponent(picked[i], new SerRef { Target = picked[(i + 3) % 20] });
        Entity bare = World.CreateEntity(World.EmptyArchetype);

        var target = NativeWorld.Create();
        try
        {
            byte[] subset = WorldSerializer.WriteToArray(World, World.Query().With<SerTag>().Build());
            WorldReadResult r = WorldSerializer.Read(target, subset, new WorldReadOptions { CollectEntities = true });
            Assert.That(r.EntityCount, Is.EqualTo(20));
            var map = ById(target, r.Entities!);
            for (int i = 0; i < 20; i++)
                Assert.That(target.GetComponent<SerRef>(map[i]).Target, Is.EqualTo(map[(i + 3) % 20]));

            var target2 = NativeWorld.Create();
            try
            {
                WorldReadResult all = WorldSerializer.Read(target2, WorldSerializer.WriteToArray(World), new WorldReadOptions { CollectEntities = true });
                Assert.That(all.EntityCount, Is.EqualTo(70_021));
                Assert.That(target2.EntityCount, Is.EqualTo(70_021));
                Assert.That(all.Entities!.Count(e => !target2.HasComponent<SerPos>(e) && !target2.HasComponent<SerId>(e)), Is.EqualTo(1), "the entity without components");
            }
            finally { target2.Dispose(); }
        }
        finally { target.Dispose(); }
        _ = bare;
    }

    [Test]
    public void SceneSectionsLoadAdditivelyAndUnloadByTag()
    {
        for (int i = 0; i < 700; i++) World.CreateEntity(new SerId(i), new SerPos { X = i });
        byte[] bytes = WorldSerializer.WriteToArray(World);

        var live = NativeWorld.Create();
        try
        {
            live.CreateEntity(new SerId(-5));
            WorldSerializer.Read(live, bytes, new WorldReadOptions().AddToEachEntity(new SerSection { Value = 1 }));
            WorldSerializer.Read(live, bytes, new WorldReadOptions().AddToEachEntity(new SerSection { Value = 2 }));
            WorldSerializer.Read(live, bytes, new WorldReadOptions().AddToEachEntity(new SerSectionTag()));
            Assert.That(live.EntityCount, Is.EqualTo(1 + 3 * 700));
            NativeQuery s = live.Query().With<SerSection>().Build();
            Assert.That(s.CalculateEntityCount(), Is.EqualTo(1400));
            int ones = 0;
            var job = new CountSection { Ones = &ones };
            s.ForEach<CountSection, SerSection>(ref job);
            Assert.That(ones, Is.EqualTo(700));

            live.DestroyEntities(live.Query().With<SerSectionTag>().Build());
            Assert.That(live.EntityCount, Is.EqualTo(1 + 1400));
        }
        finally { live.Dispose(); }
    }

    private struct CountSection : IForEach<SerSection>
    {
        public int* Ones;
        public void Execute(ref SerSection s) { if (s.Value == 1) (*Ones)++; }
    }

    // ------------------------------------------------------------------ streams

    [Test]
    public void NativeWriterStreamsAndConcatenation()
    {
        for (int i = 0; i < 10; i++) World.CreateEntity(new SerId(i));
        var other = NativeWorld.Create();
        other.CreateEntity(new SerId(50), new SerPos { Y = 4 });

        var writer = NativeByteWriter.Create(16);
        var target = NativeWorld.Create();
        try
        {
            writer.Write(12345);                 // the caller's own data in front: alignment is relative to each world
            WorldSerializer.Write(World, writer);
            WorldSerializer.Write(other, writer);
            var reader = new NativeByteReader(writer.GetUnsafePtr(), writer.Length);
            Assert.That(reader.Read<int>(), Is.EqualTo(12345));
            WorldSerializer.Read(target, ref reader);
            Assert.That(target.EntityCount, Is.EqualTo(10));
            WorldSerializer.Read(target, ref reader);
            Assert.That(target.EntityCount, Is.EqualTo(11));
            Assert.That(reader.Remaining, Is.Zero);

            using var ms = new MemoryStream();
            WorldSerializer.Write(other, ms);
            WorldSerializer.Write(World, ms);
            ms.Position = 0;
            WorldSerializer.Read(target, ms);
            WorldSerializer.Read(target, ms);
            Assert.That(target.EntityCount, Is.EqualTo(22));
            Assert.That(ms.Position, Is.EqualTo(ms.Length));
        }
        finally
        {
            writer.Dispose();
            target.Dispose();
            other.Dispose();
        }
    }

    private sealed class ShortArrayStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override int Read(byte[] buffer, int offset, int count) =>
            base.Read(buffer, offset, System.Math.Min(7, count));
        public override int Read(System.Span<byte> buffer) =>
            throw new System.InvalidOperationException("The derived stream only implements array reads.");
    }

    [TestCase(false)]
    [TestCase(true)]
    public void StreamReadTruncationPreservesWorldAndDoesNotRetainStaging(bool arrayOnly)
    {
        for (int i = 0; i < 128; i++) World.CreateEntity(new SerId(i));
        var saved = WorldSerializer.WriteToArray(World);
        using MemoryStream truncated = arrayOnly ? new ShortArrayStream(saved[..^1]) : new MemoryStream(saved[..^1]);
        using var target = NativeWorld.Create();
        target.CreateEntity(new SerId(-1));
        long before = NativeAllocator.DefaultLiveBytes;
        Assert.That(WorldSerializer.TryRead(target, truncated, out _, out var error), Is.False);
        Assert.That(error.Error, Is.EqualTo(WorldReadError.Truncated));
        Assert.That(truncated.Position, Is.EqualTo(truncated.Length));
        Assert.That(target.EntityCount, Is.EqualTo(1));
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(before));
        using MemoryStream complete = arrayOnly ? new ShortArrayStream(saved) : new MemoryStream(saved);
        Assert.That(WorldSerializer.Read(target, complete).EntityCount, Is.EqualTo(128));
        Assert.That(target.EntityCount, Is.EqualTo(129));
        Assert.That(complete.Position, Is.EqualTo(complete.Length));
    }

    [Test]
    public unsafe void UnmanagedStreamConsumesOneWorldFromCurrentPosition()
    {
        World.CreateEntity(new SerId(27));
        using var writer = NativeByteWriter.Create(32);
        writer.Write(12345);
        WorldSerializer.Write(World, writer);
        long end = writer.Length;
        writer.Write(67890);
        using var stream = new UnmanagedMemoryStream(writer.GetUnsafePtr(), writer.Length);
        stream.Position = sizeof(int);
        using var target = NativeWorld.Create();
        var read = WorldSerializer.Read(target, stream, new WorldReadOptions { CollectEntities = true });
        Assert.That(read.EntityCount, Is.EqualTo(1));
        Assert.That(target.GetComponent<SerId>(read.Entities![0]).Value, Is.EqualTo(27));
        Assert.That(stream.Position, Is.EqualTo(end));
        Assert.That(stream.ReadByte(), Is.EqualTo(67890 & 255));
    }

    // ------------------------------------------------------------------ corrupt input

    private byte[] SmallWorldBytes(bool checksum)
    {
        var blob = MakeBlob(3, 1, 2);
        try
        {
            for (int i = 0; i < 40; i++)
            {
                Entity e = World.CreateEntity(new SerId(i), new SerHp { Value = i });
                if (i % 2 == 0) World.AddComponent(e, new SerBlobComp { Blob = blob });
                var b = World.AddBuffer<SerItem>(e);
                for (int k = 0; k < i % 5; k++) b.Add(new SerItem { Value = k });
                if (i % 3 == 0) World.SetComponentEnabled<SerHp>(e, false);
                if (i > 0) World.AddComponent(e, new SerRef { Target = new Entity(i - 1, 1) });
            }
            return WorldSerializer.WriteToArray(World, new WorldWriteOptions { Checksum = checksum });
        }
        finally { blob.Dispose(); }
    }

    [Test]
    public void HeaderErrors()
    {
        byte[] good = SmallWorldBytes(true);
        var target = NativeWorld.Create();
        try
        {
            void Expect(byte[] data, WorldReadError error)
            {
                Assert.That(WorldSerializer.TryRead(target, data, out _, out WorldReadFailure f), Is.False);
                Assert.That(f.Error, Is.EqualTo(error));
                Assert.That(target.EntityCount, Is.Zero);
            }

            byte[] bad = (byte[])good.Clone(); bad[0] ^= 1; Expect(bad, WorldReadError.InvalidHeader);
            bad = (byte[])good.Clone(); bad[4] = 9; Expect(bad, WorldReadError.UnsupportedVersion);
            bad = (byte[])good.Clone(); System.Array.Reverse(bad, 8, 4); Expect(bad, WorldReadError.ByteOrderMismatch);
            bad = (byte[])good.Clone(); bad[good.Length - 3] ^= 0x40; Expect(bad, WorldReadError.ChecksumMismatch);
            Expect(System.Array.Empty<byte>(), WorldReadError.Truncated);
            for (int len = 1; len < good.Length; len += 1 + len / 8)
                Expect(good.AsSpan(0, len).ToArray(), len < 4 ? WorldReadError.Truncated : WorldReadError.Truncated);
            Assert.Throws<WorldSerializationException>(() => WorldSerializer.Read(target, good.AsSpan(0, 100).ToArray()));
            Assert.That(WorldSerializer.TryRead(target, good, out WorldReadResult ok, out _), Is.True);
            Assert.That(ok.EntityCount, Is.EqualTo(40));
            ok.Blobs.Dispose();
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void RandomCorruptionIsRejectedOrLoadsSafely([Values(1, 2, 3)] int seed)
    {
        byte[] good = SmallWorldBytes(false);
        var rng = new System.Random(seed);
        int rejected = 0, loaded = 0;
        for (int iter = 0; iter < 400; iter++)
        {
            byte[] bad = (byte[])good.Clone();
            int flips = 1 + rng.Next(4);
            for (int f = 0; f < flips; f++)
            {
                int at = 64 + rng.Next(bad.Length - 64);
                bad[at] = rng.Next(3) == 0 ? (byte)0xFF : (byte)(bad[at] ^ (1 << rng.Next(8)));
            }
            var target = NativeWorld.Create();
            try
            {
                if (WorldSerializer.TryRead(target, bad, out WorldReadResult r, out WorldReadFailure fail))
                {
                    loaded++;
                    Assert.That(target.EntityCount, Is.EqualTo(40));
                    r.Blobs.Dispose();
                }
                else
                {
                    rejected++;
                    Assert.That(fail.Error, Is.Not.EqualTo(WorldReadError.None));
                    Assert.That(target.EntityCount, Is.Zero, "a rejected load creates nothing");
                }
            }
            finally { target.Dispose(); }
        }
        Assert.That(rejected, Is.GreaterThan(0));
        Assert.That(loaded + rejected, Is.EqualTo(400));
    }
}
