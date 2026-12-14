namespace Frent.Native.Tests;

public struct SerTeam : ISharedComponentData { public int Id; public SerTeam(int id) => Id = id; }
public struct SerZone { public short Code; public byte Level; }                       // shared through SharedComponentType<T>
public struct SerOwner : ISharedComponentData { public int Pad; public Entity Leader; }
public struct SerBlobShared : ISharedComponentData { public BlobAssetReference<SerBlobRoot> Blob; public int Salt; }
public struct SerBounds { public int Min, Max; }                                       // chunk component
public struct SerChunkRef { public Entity Target; public int Pad; }                    // chunk component with an Entity field
public struct SerKeep : ICleanupComponent { public int Id; public SerKeep(int id) => Id = id; }
[InternalBufferCapacity(2)] public struct SerKeepElem : IBufferElementData, ICleanupComponent { public int Value; }
public struct SerTeamChanged : ISharedComponentData { public long Id; }

/// <summary>
/// Format 2: shared component values, chunk component values and cleanup-pending entities round-trip; format 1 streams
/// (shared and chunk components stored as tags) still load with default values.
/// </summary>
public unsafe class SerializationSharedTests : WorldTest
{
    // written by the format 1 serializer (commit 6c714d7) from: 6 entities with SerId, SerHp (entity 1 disabled), SerItem
    // buffers (i elements), SerTeam(i % 2 + 1) on 0..3, SerZone { 7, 2 } on 0..2, chunk SerBounds { 1, 2 } on even ids,
    // and a cleanup-pending entity holding SerKeep(99) and SerKeepElem { 5, 6 }
    private const string V1Stream = "Rk5XRAEAQAAEAwIBAQAAAEgFAAAAAAAAfh+o6wZa8aAJAAAABgAAAAAAAAAAAAAABwAAAAAAAAAAAAAAAAAAABgARnJlbnQuTmF0aXZlLlRlc3RzLlNlcklkEgBGcmVudC5OYXRpdmUuVGVzdHMAAAQAAAAAAAAA2nTfwPrfTEUAAAAAAAAAABgARnJlbnQuTmF0aXZlLlRlc3RzLlNlckhwEgBGcmVudC5OYXRpdmUuVGVzdHMAAAQAAAABAAAAB9jPcmZOhdUAAAAAAAAAABoARnJlbnQuTmF0aXZlLlRlc3RzLlNlclRlYW0SAEZyZW50Lk5hdGl2ZS5UZXN0cwAAAAAEAAAAd6sM2qdQQgUAAAAAAAAAAD0ARnJlbnQuTmF0aXZlLlNoYXJlZENvbXBvbmVudEtleWAxW0ZyZW50Lk5hdGl2ZS5UZXN0cy5TZXJab25lXQwARnJlbnQuTmF0aXZlAAAAAAAAAAQAAAAhmTTaAprYmwAAAAAAAAAAPgBGcmVudC5OYXRpdmUuQ2h1bmtDb21wb25lbnRLZXlgMVtGcmVudC5OYXRpdmUuVGVzdHMuU2VyQm91bmRzXQwARnJlbnQuTmF0aXZlAAAAAAAABAAAACGZNNoCmtibAAAAAAAAAAAaAEZyZW50Lk5hdGl2ZS5UZXN0cy5TZXJJdGVtEgBGcmVudC5OYXRpdmUuVGVzdHMEAAAAAgAAADbORY8+4V6HAAAAAAAAAAAaAEZyZW50Lk5hdGl2ZS5DbGVhbnVwRW50aXR5DABGcmVudC5OYXRpdmUAAAAAAAAAAAAABAAAACGZNNoCmtibAAAAAAAAAAAaAEZyZW50Lk5hdGl2ZS5UZXN0cy5TZXJLZWVwEgBGcmVudC5OYXRpdmUuVGVzdHMEAAAAAAAAALb6GDbpaIFpAAAAAAAAAAAeAEZyZW50Lk5hdGl2ZS5UZXN0cy5TZXJLZWVwRWxlbRIARnJlbnQuTmF0aXZlLlRlc3RzAAAAAAQAAAACAAAANs5Fjz7hXocAAAAAAAAAAAYAAAACAAAAWAAAAAAAAAAAAAAAAQAAAAIAAAADAAAABAAAAAUAAAAAAAAAAQAAAAIAAAABAAAAAAAAAAIAAABkAAAAZgAAAAAAAAACAAAAAgAAAAAAAAAUAAAAFQAAAAMAAAAAAAAABQAAAAEAAABQAAAAAAAAAAAAAAABAAAAAgAAAAMAAAAFAAAAAAAAAAEAAAABAAAAAQAAAAAAAABlAAAAAAAAAAEAAAAAAAAAAQAAAAAAAAAKAAAAAAAAAAAAAAAAAAAABAAAAAEAAABQAAAAAAAAAAAAAAABAAAAAgAAAAUAAAADAAAAAQAAAAMAAAAAAAAAZwAAAAAAAAADAAAAAAAAAAMAAAAAAAAAHgAAAB8AAAAgAAAAAAAAAAEAAAAAAAAABAAAAAEAAABQAAAAAAAAAAAAAAABAAAABAAAAAUAAAAEAAAAAQAAAAQAAAAAAAAAaAAAAAAAAAAEAAAAAAAAAAQAAAAAAAAAKAAAACkAAAAqAAAAKwAAAAEAAAAAAAAAAwAAAAEAAABYAAAAAAAAAAAAAAABAAAABQAAAAAAAAAFAAAAAQAAAAUAAAAAAAAAaQAAAAAAAAAFAAAAAAAAAAUAAAAAAAAAMgAAADMAAAA0AAAANQAAADYAAAAAAAAAAQAAAAAAAAADAAAAAQAAADgAAAAAAAAABgAAAAcAAAAIAAAAAAAAAAYAAAABAAAAYwAAAAAAAAACAAAAAAAAAAIAAAAAAAAABQAAAAYAAAA=";

    // ------------------------------------------------------------------ helpers

    private static BlobAssetReference<SerBlobRoot> MakeBlob(int a, int n)
    {
        var b = new BlobBuilder(NativeAllocator.Default);
        try
        {
            ref SerBlobRoot root = ref b.ConstructRoot<SerBlobRoot>();
            root.A = a;
            var arr = b.Allocate(ref root.Values, n);
            for (int i = 0; i < n; i++) arr[i] = a * 10 + i;
            return b.CreateBlobAssetReference<SerBlobRoot>(NativeAllocator.Default);
        }
        finally { b.Dispose(); }
    }

    /// <summary>The model id of an entity: SerId, or SerKeep for a cleanup-pending one; -1 for neither.</summary>
    private static int IdOf(NativeWorld w, Entity e)
        => w.HasComponent<SerId>(e) ? w.GetComponent<SerId>(e).Value : w.HasComponent<SerKeep>(e) ? w.GetComponent<SerKeep>(e).Id : -1;

    /// <summary>Everything observable about an entity, with Entity references as model ids (-1 = null or not alive).</summary>
    private static string Describe(NativeWorld w, Entity e, Func<Entity, int> idOfRef)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(IdOf(w, e));
        if (w.HasComponent<SerId>(e)) sb.Append("|id");
        if (w.HasComponent<CleanupEntity>(e)) sb.Append("|pending");
        if (w.HasSharedComponent<SerTeam>(e)) sb.Append("|team ").Append(w.GetSharedComponent<SerTeam>(e).Id);
        if (w.HasSharedComponent<SerZone>(e)) { SerZone z = w.GetSharedComponent<SerZone>(e); sb.Append("|zone ").Append(z.Code).Append(',').Append(z.Level); }
        if (w.HasSharedComponent<SerOwner>(e)) { SerOwner o = w.GetSharedComponent<SerOwner>(e); sb.Append("|owner ").Append(o.Pad).Append(',').Append(idOfRef(o.Leader)); }
        if (w.HasSharedComponent<SerBlobShared>(e))
        {
            SerBlobShared s = w.GetSharedComponent<SerBlobShared>(e);
            sb.Append("|sblob ").Append(s.Salt);
            if (s.Blob.IsCreated) sb.Append(',').Append(s.Blob.Value.A).Append(',').Append(string.Join(",", s.Blob.Value.Values.ToArray()));
        }
        if (w.HasChunkComponent<SerBounds>(e)) { SerBounds b = w.GetChunkComponent<SerBounds>(e); sb.Append("|bounds ").Append(b.Min).Append(',').Append(b.Max); }
        if (w.HasChunkComponent<SerChunkRef>(e)) { SerChunkRef r = w.GetChunkComponent<SerChunkRef>(e); sb.Append("|cref ").Append(r.Pad).Append(',').Append(idOfRef(r.Target)); }
        if (w.HasComponent<SerHp>(e)) sb.Append("|hp ").Append(w.GetComponent<SerHp>(e).Value).Append(w.IsComponentEnabled<SerHp>(e) ? "" : " off");
        if (w.HasComponent<SerRef>(e)) sb.Append("|ref ").Append(idOfRef(w.GetComponent<SerRef>(e).Target));
        if (w.HasBuffer<SerItem>(e))
        {
            var b = w.GetBuffer<SerItem>(e);
            sb.Append("|items");
            for (int i = 0; i < b.Length; i++) sb.Append(' ').Append(b[i].Value);
        }
        if (w.HasComponent<SerKeep>(e)) sb.Append("|keep ").Append(w.GetComponent<SerKeep>(e).Id);
        if (w.HasBuffer<SerKeepElem>(e))
        {
            var b = w.GetBuffer<SerKeepElem>(e);
            sb.Append("|keepelems");
            for (int i = 0; i < b.Length; i++) sb.Append(' ').Append(b[i].Value);
        }
        return sb.ToString();
    }

    /// <summary>id -> description of every entity in <paramref name="entities"/>.</summary>
    private static Dictionary<int, string> Snapshot(NativeWorld w, IEnumerable<Entity> entities)
    {
        var byEntity = new Dictionary<Entity, int>();
        foreach (Entity e in entities) byEntity[e] = IdOf(w, e);
        var result = new Dictionary<int, string>();
        foreach (var kv in byEntity)
            result.Add(kv.Value, Describe(w, kv.Key, r => r != Entity.Null && w.Exists(r) && byEntity.TryGetValue(r, out int id) ? id : -1));
        return result;
    }

    /// <summary>Distinct values of shared <typeparamref name="T"/> held by the entities, the default included.</summary>
    private static int DistinctShared<T>(NativeWorld w, IEnumerable<Entity> entities) where T : unmanaged
    {
        var seen = new HashSet<int> { 0 };
        foreach (Entity e in entities)
            if (w.HasSharedComponent<T>(e)) seen.Add(w.GetSharedComponentIndex<T>(e));
        return seen.Count;
    }

    private static List<Entity> AllEntities(NativeWorld w)
    {
        var list = new HashSet<Entity>();
        foreach (var chunk in w.Query().WithOptions(QueryOptions.IncludePrefab).Build().GetChunkIterator())
            for (int i = 0; i < chunk.Count; i++) list.Add(chunk.Entities[i]);
        foreach (var chunk in w.Query().With<CleanupEntity>().Build().GetChunkIterator())
            for (int i = 0; i < chunk.Count; i++) list.Add(chunk.Entities[i]);
        return list.ToList();
    }

    private static int[] Values(DynamicBuffer<SerKeepElem> b)
    {
        var r = new int[b.Length];
        for (int i = 0; i < r.Length; i++) r[i] = b[i].Value;
        return r;
    }

    // ------------------------------------------------------------------ random worlds

    private sealed class Model
    {
        public int Id;
        public bool Keep;       // holds SerKeep (and maybe SerKeepElem): destroying it leaves it cleanup-pending
        public bool Pending;
    }

    [Test]
    public void RandomWorldsWithSharedChunkAndCleanupDataRoundTrip([Values(1, 2, 3, 4, 5, 6)] int seed)
    {
        var rng = new System.Random(seed);
        var models = new Dictionary<int, Model>();
        var handles = new Dictionary<int, Entity>();
        var blobs = new List<BlobAssetReference<SerBlobRoot>> { MakeBlob(1, 2), MakeBlob(2, 9), MakeBlob(3, 1) }; // distinct contents: equal blobs load as one, which would merge shared values
        int nextId = 0;

        int RandomId(bool pending)
        {
            var ids = models.Values.Where(m => m.Pending == pending && (pending || m.Id >= 5)).Select(m => m.Id).ToList();
            return ids.Count == 0 ? -1 : ids[rng.Next(ids.Count)];
        }

        Entity AnyHandle() => nextId == 0 ? Entity.Null : handles[rng.Next(nextId)]; // alive, pending or destroyed
        // owner values name anchors (never destroyed) or nobody, so two stored values never remap to one
        Entity Anchor() => rng.Next(4) == 0 ? Entity.Null : handles[rng.Next(Math.Min(nextId, 5))];

        void Mutate(Entity e, Model m)
        {
            switch (rng.Next(12))
            {
                case 0:
                    if (!World.HasSharedComponent<SerTeam>(e) || rng.Next(3) == 0) World.AddSharedComponent(e, new SerTeam(rng.Next(5)));
                    if (rng.Next(2) == 0) World.SetSharedComponent(e, new SerTeam(rng.Next(6)));
                    else if (rng.Next(3) == 0) World.RemoveSharedComponent<SerTeam>(e);
                    break;
                case 1:
                    if (World.HasSharedComponent<SerZone>(e) && rng.Next(3) == 0) World.RemoveSharedComponent<SerZone>(e);
                    else if (World.HasSharedComponent<SerZone>(e)) World.SetSharedComponent(e, new SerZone { Code = (short)rng.Next(-3, 3), Level = (byte)rng.Next(2) });
                    else World.AddSharedComponent(e, new SerZone { Code = (short)rng.Next(-3, 3), Level = (byte)rng.Next(2) });
                    break;
                case 2:
                    if (World.HasSharedComponent<SerOwner>(e) && rng.Next(4) == 0) World.RemoveSharedComponent<SerOwner>(e);
                    else
                    {
                        var o = new SerOwner { Pad = rng.Next(3), Leader = Anchor() };
                        if (World.HasSharedComponent<SerOwner>(e)) World.SetSharedComponent(e, o); else World.AddSharedComponent(e, o);
                    }
                    break;
                case 3:
                    if (World.HasSharedComponent<SerBlobShared>(e) && rng.Next(3) == 0) World.RemoveSharedComponent<SerBlobShared>(e);
                    else
                    {
                        int bi = rng.Next(blobs.Count + 1) - 1;
                        var v = new SerBlobShared { Blob = bi < 0 ? default : blobs[bi], Salt = rng.Next(2) };
                        if (World.HasSharedComponent<SerBlobShared>(e)) World.SetSharedComponent(e, v); else World.AddSharedComponent(e, v);
                    }
                    break;
                case 4:
                    if (World.HasChunkComponent<SerBounds>(e) && rng.Next(3) == 0) World.RemoveChunkComponent<SerBounds>(e);
                    else if (World.HasChunkComponent<SerBounds>(e)) World.SetChunkComponent(e, new SerBounds { Min = rng.Next(100), Max = rng.Next(100, 200) });
                    else World.AddChunkComponent(e, new SerBounds { Min = -rng.Next(100), Max = rng.Next(100) });
                    break;
                case 5:
                    if (World.HasChunkComponent<SerChunkRef>(e) && rng.Next(3) == 0) World.RemoveChunkComponent<SerChunkRef>(e);
                    else if (World.HasChunkComponent<SerChunkRef>(e)) World.SetChunkComponent(e, new SerChunkRef { Target = AnyHandle(), Pad = rng.Next(9) });
                    else World.AddChunkComponent(e, new SerChunkRef { Target = AnyHandle(), Pad = rng.Next(9) });
                    break;
                case 6:
                    if (!World.HasComponent<SerHp>(e)) World.AddComponent(e, new SerHp { Value = rng.Next(1000) });
                    else if (rng.Next(3) == 0) World.RemoveComponent<SerHp>(e);
                    else World.SetComponentEnabled<SerHp>(e, !World.IsComponentEnabled<SerHp>(e));
                    break;
                case 7:
                    if (rng.Next(4) == 0 && World.HasComponent<SerRef>(e)) World.RemoveComponent<SerRef>(e);
                    else World.AddComponent(e, new SerRef { Pad = m.Id, Target = AnyHandle() });
                    break;
                case 8:
                {
                    if (!World.HasBuffer<SerItem>(e)) World.AddBuffer<SerItem>(e);
                    var b = World.GetBuffer<SerItem>(e);
                    int n = rng.Next(5);
                    for (int i = 0; i < n; i++) b.Add(new SerItem { Value = rng.Next() });
                    break;
                }
                case 9:
                    if (!m.Keep) { World.AddComponent(e, new SerKeep(m.Id)); m.Keep = true; }
                    else
                    {
                        if (!World.HasBuffer<SerKeepElem>(e)) World.AddBuffer<SerKeepElem>(e);
                        World.GetBuffer<SerKeepElem>(e).Add(new SerKeepElem { Value = rng.Next(50) });
                    }
                    break;
                default:
                    if (World.HasBuffer<SerItem>(e) && rng.Next(2) == 0) World.RemoveComponent<SerItem>(e);
                    break;
            }
        }

        try
        {
            for (int round = 0; round < 3; round++)
            {
                int ops = 300 + rng.Next(700);
                for (int i = 0; i < ops; i++)
                {
                    int op = rng.Next(12);
                    int alive = models.Values.Count(x => !x.Pending);
                    if (op < 4 || alive < 10)
                    {
                        int id = nextId++;
                        Entity e = World.CreateEntity(new SerId(id));
                        handles[id] = e;
                        var m = new Model { Id = id };
                        models[id] = m;
                        for (int k = rng.Next(5); k > 0; k--) Mutate(e, m);
                    }
                    else if (op < 6)
                    {
                        int id = RandomId(false);
                        World.DestroyEntity(handles[id]);
                        if (models[id].Keep) models[id].Pending = true; else models.Remove(id);
                    }
                    else if (op == 6)
                    {
                        int id = RandomId(true);
                        if (id < 0) continue;
                        Entity e = handles[id];
                        if (World.HasBuffer<SerKeepElem>(e)) World.RemoveComponent<SerKeepElem>(e);
                        World.RemoveComponent<SerKeep>(e);
                        Assert.That(World.Exists(e), Is.False);
                        models.Remove(id);
                    }
                    else
                    {
                        int id = RandomId(false);
                        Mutate(handles[id], models[id]);
                    }
                }

                List<Entity> sourceEntities = AllEntities(World);
                Assert.That(sourceEntities.Count, Is.EqualTo(models.Count));
                Dictionary<int, string> expected = Snapshot(World, sourceEntities);
                Assert.That(expected.Keys.OrderBy(k => k), Is.EqualTo(models.Keys.OrderBy(k => k)));
                Assert.That(expected.Values.Count(s => s.Contains("|pending")), Is.EqualTo(models.Values.Count(m => m.Pending)));
                byte[] bytes = WorldSerializer.WriteToArray(World);

                for (int mode = 0; mode < 2; mode++)
                {
                    var target = NativeWorld.Create();
                    WorldReadResult r = default;
                    try
                    {
                        var foreign = new List<Entity>();
                        if (mode == 1)
                        {
                            // a live world: other entities, freed slots, and shared values of the same types already in use
                            for (int i = 0; i < 200; i++)
                            {
                                Entity f = target.CreateEntity(new SerPos { X = -i });
                                target.AddSharedComponent(f, new SerTeam(i % 3));
                                if (i % 7 == 0) target.AddSharedComponent(f, new SerOwner { Pad = 1, Leader = new Entity(i, 1) });
                                foreign.Add(f);
                            }
                            for (int i = 0; i < 200; i += 4) target.DestroyEntity(foreign[i]);
                        }
                        r = WorldSerializer.Read(target, bytes, new WorldReadOptions { CollectEntities = true });
                        Assert.That(r.EntityCount, Is.EqualTo(models.Count));
                        Dictionary<int, string> actual = Snapshot(target, r.Entities!);
                        foreach (var kv in expected)
                            Assert.That(actual[kv.Key], Is.EqualTo(kv.Value), $"seed {seed} round {round} mode {mode}");

                        // value stores hold exactly the values in use: nothing leaked (stored Entity values remapped)
                        var everything = AllEntities(target);
                        Assert.That(target.GetSharedValueCount<SerTeam>(), Is.EqualTo(DistinctShared<SerTeam>(target, everything)));
                        Assert.That(target.GetSharedValueCount<SerZone>(), Is.EqualTo(DistinctShared<SerZone>(target, everything)));
                        Assert.That(target.GetSharedValueCount<SerOwner>(), Is.EqualTo(DistinctShared<SerOwner>(target, everything)));
                        Assert.That(target.GetSharedValueCount<SerBlobShared>(), Is.EqualTo(DistinctShared<SerBlobShared>(target, everything)));

                        // value filters find the loaded entities
                        for (int team = 0; team < 6; team++)
                        {
                            int want = expected.Values.Count(s => s.Contains("|id") && (s + "|").Contains("|team " + team + "|"));
                            int got = target.Query().With<SerId>().WithSharedComponentFilter(new SerTeam(team)).Build().CalculateEntityCount();
                            Assert.That(got, Is.EqualTo(want), "team " + team);
                        }

                        // chunks group as saved: equal chunk counts (owner values are remapped one to one: no archetypes merge)
                        Assert.That(target.Query().With<SerId>().Build().CalculateChunkCount(),
                            Is.EqualTo(World.Query().With<SerId>().Build().CalculateChunkCount()));

                        if (mode == 1)
                            for (int i = 0; i < 200; i++)
                            {
                                if (i % 4 == 0) continue;
                                Assert.That(target.GetComponent<SerPos>(foreign[i]).X, Is.EqualTo(-i));
                                Assert.That(target.GetSharedComponent<SerTeam>(foreign[i]).Id, Is.EqualTo(i % 3));
                            }

                        // save -> load -> save keeps the logical content
                        if (mode == 0)
                        {
                            byte[] again = WorldSerializer.WriteToArray(target);
                            Assert.That(again.Length, Is.EqualTo(bytes.Length));
                            var third = NativeWorld.Create();
                            WorldReadResult r3 = default;
                            try
                            {
                                r3 = WorldSerializer.Read(third, again, new WorldReadOptions { CollectEntities = true });
                                Dictionary<int, string> thirdSnap = Snapshot(third, r3.Entities!);
                                foreach (var kv in expected) Assert.That(thirdSnap[kv.Key], Is.EqualTo(kv.Value));
                            }
                            finally
                            {
                                third.Dispose();
                                r3.Blobs.Dispose();
                            }
                        }
                    }
                    finally
                    {
                        target.Dispose();
                        r.Blobs.Dispose();
                    }
                }
            }
        }
        finally
        {
            // the source world holds blob references: destroy what points at them before the blobs go
            World.Dispose();
            World = NativeWorld.Create();
            foreach (var b in blobs) b.Dispose();
        }
    }

    // ------------------------------------------------------------------ focused cases

    [Test]
    public void SharedValuesKeepTheirChunksAndIndicesAreRebuilt()
    {
        for (int i = 0; i < 30; i++)
        {
            Entity e = World.CreateEntity(new SerId(i));
            World.AddSharedComponent(e, new SerTeam(i % 3 + 10));
            if (i % 2 == 0) World.AddSharedComponent(e, new SerZone { Code = 5, Level = 1 });
        }
        // value slots in the source are fragmented: indices differ in the target, values do not
        Entity tmp = World.CreateEntity(new SerId(100));
        World.AddSharedComponent(tmp, new SerTeam(99));
        World.DestroyEntity(tmp);

        var target = NativeWorld.Create();
        try
        {
            target.InternSharedValue(new SerTeam(11)); // a pinned value already in the target
            WorldReadResult r = WorldSerializer.Read(target, WorldSerializer.WriteToArray(World), new WorldReadOptions { CollectEntities = true });
            foreach (Entity e in r.Entities!)
            {
                int id = target.GetComponent<SerId>(e).Value;
                Assert.That(target.GetSharedComponent<SerTeam>(e).Id, Is.EqualTo(id % 3 + 10));
                Assert.That(target.HasSharedComponent<SerZone>(e), Is.EqualTo(id % 2 == 0));
                if (id % 2 == 0) Assert.That(target.GetSharedComponent<SerZone>(e), Is.EqualTo(new SerZone { Code = 5, Level = 1 }));
            }
            Assert.That(target.GetSharedValueCount<SerTeam>(), Is.EqualTo(4)); // default, 10, 11, 12
            Assert.That(target.GetSharedValueCount<SerZone>(), Is.EqualTo(2));
            Assert.That(target.Query().With<SerId>().WithSharedComponentFilter(new SerTeam(12)).Build().CalculateEntityCount(), Is.EqualTo(10));
            Assert.That(target.ReleaseSharedValue(new SerTeam(11)), Is.True);
            Assert.That(target.GetSharedValueCount<SerTeam>(), Is.EqualTo(4), "loaded entities hold 11");
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void SharedValueWithAnEntityFieldPointsToTheLoadedEntity()
    {
        Entity leader = World.CreateEntity(new SerId(0));
        for (int i = 1; i <= 300; i++)
        {
            Entity e = World.CreateEntity(new SerId(i));
            World.AddSharedComponent(e, new SerOwner { Pad = 4, Leader = leader });
        }
        Entity orphan = World.CreateEntity(new SerId(500));
        Entity gone = World.CreateEntity();
        World.AddSharedComponent(orphan, new SerOwner { Pad = 4, Leader = gone });
        World.DestroyEntity(gone);
        byte[] bytes = WorldSerializer.WriteToArray(World);

        var target = NativeWorld.Create();
        try
        {
            for (int i = 0; i < 50; i++) target.CreateEntity(new SerPos()); // shifts the new entity indices
            WorldReadResult r = WorldSerializer.Read(target, bytes, new WorldReadOptions { CollectEntities = true });
            Entity newLeader = r.Entities!.Single(e => target.GetComponent<SerId>(e).Value == 0);
            Assert.That(newLeader, Is.Not.EqualTo(leader));
            foreach (Entity e in r.Entities!)
            {
                int id = target.GetComponent<SerId>(e).Value;
                if (id == 0) continue;
                SerOwner o = target.GetSharedComponent<SerOwner>(e);
                Assert.That(o.Pad, Is.EqualTo(4));
                Assert.That(o.Leader, Is.EqualTo(id == 500 ? Entity.Null : newLeader));
            }
            Assert.That(target.GetSharedValueCount<SerOwner>(), Is.EqualTo(3), "default, the remapped value and the nulled one: the stored values are gone");
            Assert.That(target.Query().WithSharedComponentFilter(new SerOwner { Pad = 4, Leader = newLeader }).Build().CalculateEntityCount(), Is.EqualTo(300));
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void ChunkValuesLoadPerChunk()
    {
        var entities = new List<Entity>();
        for (int i = 0; i < 5000; i++)
        {
            Entity e = World.CreateEntity(new SerId(i), new SerHp { Value = i });
            World.AddChunkComponent<SerBounds>(e);
            entities.Add(e);
        }
        Entity target0 = entities[7];
        World.AddChunkComponent(World.Query().With<SerId>().Build(), new SerChunkRef { Target = target0 });
        int chunk = 0;
        foreach (var c in World.Query().WithChunkComponent<SerBounds>().Build().GetChunkIterator())
        {
            var ents = c.Entities;
            World.SetChunkComponent(ents[0], new SerBounds { Min = chunk, Max = chunk * 2 + c.Count });
            World.SetChunkComponent(ents[0], new SerChunkRef { Target = target0, Pad = chunk });
            chunk++;
        }
        Assert.That(chunk, Is.GreaterThan(3));
        var expected = new Dictionary<int, (SerBounds, int)>();
        foreach (Entity e in AllEntities(World))
            expected[World.GetComponent<SerId>(e).Value] = (World.GetChunkComponent<SerBounds>(e), World.GetChunkComponent<SerChunkRef>(e).Pad);

        var target = NativeWorld.Create();
        try
        {
            WorldReadResult r = WorldSerializer.Read(target, WorldSerializer.WriteToArray(World), new WorldReadOptions { CollectEntities = true });
            Entity loaded7 = r.Entities!.Single(e => target.GetComponent<SerId>(e).Value == 7);
            foreach (Entity e in r.Entities!)
            {
                int id = target.GetComponent<SerId>(e).Value;
                Assert.That(target.GetChunkComponent<SerBounds>(e), Is.EqualTo(expected[id].Item1), "entity " + id);
                SerChunkRef cr = target.GetChunkComponent<SerChunkRef>(e);
                Assert.That(cr.Pad, Is.EqualTo(expected[id].Item2));
                Assert.That(cr.Target, Is.EqualTo(loaded7));
            }
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void ChunkValuesOfAQuerySaveFollowTheSelectedRows()
    {
        for (int i = 0; i < 1500; i++)
        {
            Entity e = World.CreateEntity(new SerId(i), new SerHp { Value = i });
            World.AddChunkComponent(e, new SerBounds { Min = 3, Max = 4 });
            if (i % 3 == 0) World.SetComponentEnabled<SerHp>(e, false);
        }
        int chunk = 0;
        foreach (var c in World.Query().WithChunkComponent<SerBounds>().Build().GetChunkIterator())
            World.SetChunkComponent(c.Entities[0], new SerBounds { Min = chunk++, Max = 0 });

        var expected = new Dictionary<int, SerBounds>();
        foreach (Entity e in AllEntities(World)) expected[World.GetComponent<SerId>(e).Value] = World.GetChunkComponent<SerBounds>(e);
        byte[] bytes = WorldSerializer.WriteToArray(World, World.Query().With<SerHp>().Build()); // enabled rows only: partial chunks

        var target = NativeWorld.Create();
        try
        {
            WorldReadResult r = WorldSerializer.Read(target, bytes, new WorldReadOptions { CollectEntities = true });
            Assert.That(r.EntityCount, Is.EqualTo(1000));
            // packed densely on load: a loaded chunk takes the value of the saved chunk its first row came from
            foreach (var c in target.Query().With<SerId>().Build().GetChunkIterator())
            {
                var ents = c.Entities;
                int first = target.GetComponent<SerId>(ents[0]).Value;
                Assert.That(target.GetChunkComponent<SerBounds>(ents[0]), Is.EqualTo(expected[first]));
            }
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void CleanupPendingEntitiesRoundTripAndFinishTheirCleanupAfterLoad()
    {
        Entity a = World.CreateEntity(new SerId(1), new SerKeep(1), new SerHp { Value = 5 });
        var kb = World.AddBuffer<SerKeepElem>(a);
        for (int i = 0; i < 5; i++) kb.Add(new SerKeepElem { Value = i });
        Entity b = World.CreateEntity(new SerId(2), new SerKeep(2));
        Entity c = World.CreateEntity(new SerId(3), new SerRef { Target = a });
        World.DestroyEntity(a);
        World.DestroyEntity(b);
        Assert.That(World.Exists(a) && World.Exists(b));

        var target = NativeWorld.Create();
        try
        {
            WorldReadResult r = WorldSerializer.Read(target, WorldSerializer.WriteToArray(World), new WorldReadOptions { CollectEntities = true });
            Assert.That(r.EntityCount, Is.EqualTo(3));
            Entity la = r.Entities!.Single(e => IdOf(target, e) == 1);
            Entity lb = r.Entities!.Single(e => IdOf(target, e) == 2);
            Entity lc = r.Entities!.Single(e => IdOf(target, e) == 3);
            Assert.That(target.HasComponent<CleanupEntity>(la) && target.HasComponent<CleanupEntity>(lb));
            Assert.That(target.HasComponent<SerId>(la) || target.HasComponent<SerHp>(la), Is.False);
            Assert.That(Values(target.GetBuffer<SerKeepElem>(la)), Is.EqualTo(new[] { 0, 1, 2, 3, 4 }));
            Assert.That(target.GetComponent<SerRef>(lc).Target, Is.EqualTo(la), "a reference to a pending entity follows it");

            target.RemoveComponent<SerKeepElem>(la);
            target.RemoveComponent<SerKeep>(la);
            Assert.That(target.Exists(la), Is.False, "removing the last cleanup component finishes the destroy");
            target.RemoveComponent<SerKeep>(lb);
            Assert.That(target.Exists(lb), Is.False);
            Assert.That(target.EntityCount, Is.EqualTo(1));
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void AStreamWithACleanupBlockOfNonCleanupTypesIsRejected()
    {
        Entity a = World.CreateEntity(new SerKeep(1));
        World.DestroyEntity(a);
        byte[] bytes = WorldSerializer.WriteToArray(World, new WorldWriteOptions { Checksum = false });
        var target = NativeWorld.Create();
        try
        {
            // SerKeep read as a plain struct of the same layout: the pending block would hold a non-cleanup type
            var options = new WorldReadOptions { TypeResolver = n => n == typeof(SerKeep).FullName ? typeof(SerId) : null };
            Assert.That(WorldSerializer.TryRead(target, bytes, out _, out WorldReadFailure f, options), Is.False);
            Assert.That(f.Error, Is.EqualTo(WorldReadError.TypeChanged));
            Assert.That(target.EntityCount, Is.Zero);
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void AddToEachEntityWithASharedValue()
    {
        for (int i = 0; i < 20; i++)
        {
            Entity e = World.CreateEntity(new SerId(i));
            if (i % 2 == 0) World.AddSharedComponent(e, new SerTeam(1));
        }
        Entity p = World.CreateEntity(new SerKeep(7));
        World.DestroyEntity(p);
        byte[] bytes = WorldSerializer.WriteToArray(World);
        var target = NativeWorld.Create();
        try
        {
            WorldReadResult r = WorldSerializer.Read(target, bytes, new WorldReadOptions { CollectEntities = true }.AddToEachEntity(new SerTeam(42)));
            foreach (Entity e in r.Entities!)
            {
                if (target.HasComponent<CleanupEntity>(e))
                {
                    Assert.That(target.HasSharedComponent<SerTeam>(e), Is.False, "pending entities take no extra type");
                    continue;
                }
                Assert.That(target.GetSharedComponent<SerTeam>(e).Id, Is.EqualTo(42));
            }
            Assert.That(target.Query().WithSharedComponentFilter(new SerTeam(42)).Build().CalculateEntityCount(), Is.EqualTo(20));
            Assert.That(target.GetSharedValueCount<SerTeam>(), Is.EqualTo(2), "the stored value 1 was overridden and is not kept");
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void ChangedSharedLayoutIsRejected()
    {
        Entity e = World.CreateEntity(new SerId(1));
        World.AddSharedComponent(e, new SerTeam(3));
        byte[] bytes = WorldSerializer.WriteToArray(World);
        var target = NativeWorld.Create();
        try
        {
            var options = new WorldReadOptions { TypeResolver = n => n == typeof(SerTeam).FullName ? typeof(SerTeamChanged) : null };
            Assert.That(WorldSerializer.TryRead(target, bytes, out _, out WorldReadFailure f, options), Is.False);
            Assert.That(f.Error, Is.EqualTo(WorldReadError.TypeChanged));
            Assert.That(f.TypeName, Is.EqualTo(typeof(SerTeam).FullName));
            Assert.That(target.EntityCount, Is.Zero);
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void FormatOneStreamsLoadWithDefaultSharedAndChunkValues()
    {
        byte[] bytes = Convert.FromBase64String(V1Stream);
        Assert.That(BitConverter.ToUInt16(bytes, 4), Is.EqualTo(1), "a format 1 stream");
        var target = NativeWorld.Create();
        try
        {
            WorldReadResult r = WorldSerializer.Read(target, bytes, new WorldReadOptions { CollectEntities = true });
            Assert.That(r.EntityCount, Is.EqualTo(7));
            foreach (Entity e in r.Entities!)
            {
                int id = IdOf(target, e);
                if (id == 99)
                {
                    Assert.That(target.HasComponent<CleanupEntity>(e));
                    Assert.That(Values(target.GetBuffer<SerKeepElem>(e)), Is.EqualTo(new[] { 5, 6 }));
                    continue;
                }
                Assert.That(target.GetComponent<SerHp>(e).Value, Is.EqualTo(100 + id));
                Assert.That(target.IsComponentEnabled<SerHp>(e), Is.EqualTo(id != 1));
                Assert.That(target.GetBuffer<SerItem>(e).Length, Is.EqualTo(id));
                Assert.That(target.HasSharedComponent<SerTeam>(e), Is.EqualTo(id < 4));
                if (id < 4) Assert.That(target.GetSharedComponent<SerTeam>(e).Id, Is.Zero, "format 1 stored no shared value");
                Assert.That(target.HasSharedComponent<SerZone>(e), Is.EqualTo(id < 3));
                Assert.That(target.HasChunkComponent<SerBounds>(e), Is.EqualTo(id % 2 == 0));
                if (id % 2 == 0) Assert.That(target.GetChunkComponent<SerBounds>(e), Is.EqualTo(default(SerBounds)));
            }
            // and it saves as format 2
            byte[] again = WorldSerializer.WriteToArray(target);
            Assert.That(BitConverter.ToUInt16(again, 4), Is.EqualTo(WorldSerializer.FormatVersion));
        }
        finally { target.Dispose(); }
    }

    [Test]
    public void RandomCorruptionOfSharedAndChunkSectionsIsRejectedOrLoadsSafely([Values(1, 2, 3)] int seed)
    {
        var blob = MakeBlob(4, 3);
        byte[] good;
        try
        {
            for (int i = 0; i < 60; i++)
            {
                Entity e = World.CreateEntity(new SerId(i));
                World.AddSharedComponent(e, new SerTeam(i % 4));
                World.AddSharedComponent(e, new SerOwner { Pad = i % 2, Leader = new Entity(i, 1) });
                if (i % 3 == 0) World.AddSharedComponent(e, new SerBlobShared { Blob = blob, Salt = 1 });
                if (i % 2 == 0) World.AddChunkComponent(e, new SerBounds { Min = i, Max = i });
                if (i % 5 == 0) { World.AddComponent(e, new SerKeep(i)); if (i % 10 == 0) World.DestroyEntity(e); }
            }
            good = WorldSerializer.WriteToArray(World, new WorldWriteOptions { Checksum = false });
        }
        finally
        {
            World.Dispose();
            World = NativeWorld.Create();
            blob.Dispose();
        }
        var rng = new System.Random(seed);
        int rejected = 0;
        for (int iter = 0; iter < 300; iter++)
        {
            byte[] bad = (byte[])good.Clone();
            for (int f = 1 + rng.Next(3); f > 0; f--)
            {
                int at = 64 + rng.Next(bad.Length - 64);
                bad[at] = rng.Next(3) == 0 ? (byte)0xFF : (byte)(bad[at] ^ (1 << rng.Next(8)));
            }
            var target = NativeWorld.Create();
            try
            {
                if (WorldSerializer.TryRead(target, bad, out WorldReadResult r, out WorldReadFailure fail))
                {
                    Assert.That(target.EntityCount, Is.EqualTo(60)); // pending entities count as entities
                    r.Blobs.Dispose();
                }
                else
                {
                    rejected++;
                    Assert.That(target.EntityCount, Is.Zero, "a rejected load creates nothing");
                }
            }
            finally { target.Dispose(); }
        }
        Assert.That(rejected, Is.GreaterThan(0));
    }
}
