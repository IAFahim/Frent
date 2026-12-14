namespace Frent.Native.Tests;

/// <summary>
/// Random worlds (plain, tag, enableable, buffer, entity-reference and blob components, random structural changes)
/// are kept in step with a managed model, saved, loaded into an empty and into a live world, and compared with the model.
/// </summary>
public unsafe class SerializationFuzzTests : WorldTest
{
    private sealed class Model
    {
        public int Id;
        public SerPos? Pos;
        public SerMix? Mix;
        public int? Hp;
        public bool HpOn = true;
        public bool Tag;
        public bool? Flag;                    // null = absent, else enabled state
        public int? RefTarget;                // id of the referenced entity (alive or not)
        public List<int>? Items;
        public List<(int Other, int Weight)>? Links;
        public int? Blob;                     // index into the blob list
        public int BlobExtra;
    }

    private Dictionary<int, Model> _alive = null!;
    private Dictionary<int, Entity> _handles = null!;   // every id ever created -> its entity in the source world
    private List<BlobAssetReference<SerBlobRoot>> _blobs = null!;
    private System.Random _rng = null!;
    private int _nextId;

    private BlobAssetReference<SerBlobRoot> MakeBlob(int a, int n)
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

    private int RandomAliveId()
    {
        int k = _rng.Next(_alive.Count);
        foreach (int id in _alive.Keys) if (k-- == 0) return id;
        throw new System.InvalidOperationException();
    }

    private void Create()
    {
        int id = _nextId++;
        Entity e = World.CreateEntity(new SerId(id));
        _handles[id] = e;
        var m = new Model { Id = id };
        _alive[id] = m;
        int extras = _rng.Next(4);
        for (int i = 0; i < extras; i++) Mutate(m);
    }

    private void Mutate(Model m)
    {
        Entity e = _handles[m.Id];
        switch (_rng.Next(11))
        {
            case 0:
                if (m.Pos == null) { var p = new SerPos { X = _rng.Next(1000), Y = m.Id }; World.AddComponent(e, p); m.Pos = p; }
                else { World.RemoveComponent<SerPos>(e); m.Pos = null; }
                break;
            case 1:
                if (m.Mix == null) { var x = new SerMix { A = _rng.NextDouble(), B = (byte)_rng.Next(256), C = (short)_rng.Next(-999, 999) }; World.AddComponent(e, x); m.Mix = x; }
                else { World.RemoveComponent<SerMix>(e); m.Mix = null; }
                break;
            case 2:
                if (m.Hp == null) { int v = _rng.Next(); World.AddComponent(e, new SerHp { Value = v }); m.Hp = v; m.HpOn = true; }
                else if (_rng.Next(3) == 0) { World.RemoveComponent<SerHp>(e); m.Hp = null; }
                else { m.HpOn = !m.HpOn; World.SetComponentEnabled<SerHp>(e, m.HpOn); }
                break;
            case 3:
                if (!m.Tag) World.AddComponent<SerTag>(e); else World.RemoveComponent<SerTag>(e);
                m.Tag = !m.Tag;
                break;
            case 4:
                if (m.Flag == null) { World.AddComponent<SerFlag>(e); m.Flag = true; }
                else if (_rng.Next(3) == 0) { World.RemoveComponent<SerFlag>(e); m.Flag = null; }
                else { m.Flag = !m.Flag.Value; World.SetComponentEnabled<SerFlag>(e, m.Flag.Value); }
                break;
            case 5:
            {
                // a reference to a live entity, a destroyed one or itself
                int target = _rng.Next(4) == 0 && _handles.Count > 0 ? _rng.Next(_nextId) : RandomAliveId();
                World.AddComponent(e, new SerRef { Pad = m.Id, Target = _handles[target] });
                m.RefTarget = target;
                break;
            }
            case 6:
                if (m.RefTarget != null && _rng.Next(2) == 0) { World.RemoveComponent<SerRef>(e); m.RefTarget = null; }
                break;
            case 7:
            {
                if (m.Items == null) { World.AddBuffer<SerItem>(e); m.Items = new List<int>(); }
                var b = World.GetBuffer<SerItem>(e);
                int n = _rng.Next(6);
                for (int i = 0; i < n; i++) { int v = _rng.Next(); b.Add(new SerItem { Value = v }); m.Items.Add(v); }
                if (_rng.Next(5) == 0 && m.Items.Count > 0) { b.RemoveAt(0); m.Items.RemoveAt(0); }
                break;
            }
            case 8:
            {
                if (m.Links == null) { World.AddBuffer<SerLink>(e); m.Links = new List<(int, int)>(); }
                var b = World.GetBuffer<SerLink>(e);
                int n = _rng.Next(4);
                for (int i = 0; i < n; i++)
                {
                    int target = _rng.Next(_nextId);
                    int w = _rng.Next(100);
                    b.Add(new SerLink { Other = _handles[target], Weight = w });
                    m.Links.Add((target, w));
                }
                break;
            }
            case 9:
                if (m.Blob == null)
                {
                    int bi = _rng.Next(_blobs.Count + 1) - 1; // -1 = null reference
                    int extra = _rng.Next();
                    World.AddComponent(e, new SerBlobComp { Blob = bi < 0 ? default : _blobs[bi], Extra = extra });
                    m.Blob = bi;
                    m.BlobExtra = extra;
                }
                else { World.RemoveComponent<SerBlobComp>(e); m.Blob = null; }
                break;
            default:
                if (m.Items != null && _rng.Next(3) == 0) { World.RemoveComponent<SerItem>(e); m.Items = null; }
                else if (m.Links != null && _rng.Next(2) == 0) { World.RemoveComponent<SerLink>(e); m.Links = null; }
                break;
        }
    }

    private void Destroy()
    {
        int id = RandomAliveId();
        World.DestroyEntity(_handles[id]);
        _alive.Remove(id);
    }

    /// <summary>Checks a world against the model. <paramref name="resolve"/> gives the entity a model id should load as.</summary>
    private void Verify(NativeWorld world, Dictionary<int, Entity> byId, System.Func<int, Entity> resolve, bool loaded)
    {
        Assert.That(byId.Count, Is.EqualTo(_alive.Count));
        foreach (Model m in _alive.Values)
        {
            Entity e = byId[m.Id];
            string at = "entity " + m.Id;
            Assert.That(world.GetComponent<SerId>(e).Value, Is.EqualTo(m.Id));
            Assert.That(world.HasComponent<SerPos>(e), Is.EqualTo(m.Pos != null), at);
            if (m.Pos != null) Assert.That(world.GetComponent<SerPos>(e), Is.EqualTo(m.Pos.Value), at);
            Assert.That(world.HasComponent<SerMix>(e), Is.EqualTo(m.Mix != null), at);
            if (m.Mix != null) Assert.That(world.GetComponent<SerMix>(e), Is.EqualTo(m.Mix.Value), at);
            Assert.That(world.HasComponent<SerHp>(e), Is.EqualTo(m.Hp != null), at);
            if (m.Hp != null)
            {
                Assert.That(world.GetComponent<SerHp>(e).Value, Is.EqualTo(m.Hp.Value), at);
                Assert.That(world.IsComponentEnabled<SerHp>(e), Is.EqualTo(m.HpOn), at);
            }
            Assert.That(world.HasComponent<SerTag>(e), Is.EqualTo(m.Tag), at);
            Assert.That(world.HasComponent<SerFlag>(e), Is.EqualTo(m.Flag != null), at);
            if (m.Flag != null) Assert.That(world.IsComponentEnabled<SerFlag>(e), Is.EqualTo(m.Flag.Value), at);
            Assert.That(world.HasComponent<SerRef>(e), Is.EqualTo(m.RefTarget != null), at);
            if (m.RefTarget != null)
            {
                SerRef r = world.GetComponent<SerRef>(e);
                Assert.That(r.Pad, Is.EqualTo(m.Id), at);
                Assert.That(r.Target, Is.EqualTo(resolve(m.RefTarget.Value)), at + " ref");
            }
            Assert.That(world.HasBuffer<SerItem>(e), Is.EqualTo(m.Items != null), at);
            if (m.Items != null)
            {
                var b = world.GetBuffer<SerItem>(e);
                Assert.That(b.Length, Is.EqualTo(m.Items.Count), at);
                for (int i = 0; i < b.Length; i++) Assert.That(b[i].Value, Is.EqualTo(m.Items[i]), at);
            }
            Assert.That(world.HasBuffer<SerLink>(e), Is.EqualTo(m.Links != null), at);
            if (m.Links != null)
            {
                var b = world.GetBuffer<SerLink>(e);
                Assert.That(b.Length, Is.EqualTo(m.Links.Count), at);
                for (int i = 0; i < b.Length; i++)
                {
                    Assert.That(b[i].Weight, Is.EqualTo(m.Links[i].Weight), at);
                    Assert.That(b[i].Other, Is.EqualTo(resolve(m.Links[i].Other)), at + " link");
                }
            }
            Assert.That(world.HasComponent<SerBlobComp>(e), Is.EqualTo(m.Blob != null), at);
            if (m.Blob != null)
            {
                SerBlobComp c = world.GetComponent<SerBlobComp>(e);
                Assert.That(c.Extra, Is.EqualTo(m.BlobExtra), at);
                if (m.Blob.Value < 0) Assert.That(c.Blob.IsCreated, Is.False, at);
                else
                {
                    var expected = _blobs[m.Blob.Value];
                    Assert.That(c.Blob.Value.A, Is.EqualTo(expected.Value.A), at);
                    Assert.That(c.Blob.Value.Values.ToArray(), Is.EqualTo(expected.Value.Values.ToArray()), at);
                    Assert.That(c.Blob.Equals(expected), Is.EqualTo(!loaded), at);
                }
            }
        }
    }

    [Test]
    public void RandomWorldsRoundTripAgainstModel([Values(1, 2, 3, 4, 5, 6)] int seed)
    {
        _rng = new System.Random(seed);
        _alive = new Dictionary<int, Model>();
        _handles = new Dictionary<int, Entity>();
        _nextId = 0;
        _blobs = new List<BlobAssetReference<SerBlobRoot>> { MakeBlob(1, 3), MakeBlob(1, 3), MakeBlob(2, 50), MakeBlob(3, 0) };
        try
        {
            for (int round = 0; round < 3; round++)
            {
                int ops = 400 + _rng.Next(1500);
                for (int i = 0; i < ops; i++)
                {
                    int op = _rng.Next(10);
                    if (op < 4 || _alive.Count < 4) Create();
                    else if (op < 6) Destroy();
                    else Mutate(_alive[RandomAliveId()]);
                }

                // the source world matches the model (stale references keep their raw values here)
                var sourceIds = _alive.ToDictionary(kv => kv.Key, kv => _handles[kv.Key]);
                Verify(World, sourceIds, id => _handles[id], loaded: false);

                byte[] bytes = WorldSerializer.WriteToArray(World);

                // into an empty world, and into a live world that already holds other entities (and freed slots)
                for (int mode = 0; mode < 2; mode++)
                {
                    var target = NativeWorld.Create();
                    WorldReadResult r = default;
                    try
                    {
                        var foreign = new List<Entity>();
                        if (mode == 1)
                        {
                            for (int i = 0; i < 300; i++) foreign.Add(target.CreateEntity(new SerPos { X = -i }, new SerRef { Target = new Entity(i, 1) }));
                            for (int i = 0; i < 300; i += 3) target.DestroyEntity(foreign[i]);
                        }
                        r = WorldSerializer.Read(target, bytes, new WorldReadOptions { CollectEntities = true });
                        Assert.That(r.EntityCount, Is.EqualTo(_alive.Count));
                        var byId = new Dictionary<int, Entity>();
                        foreach (Entity e in r.Entities!) byId.Add(target.GetComponent<SerId>(e).Value, e);
                        Verify(target, byId, id => byId.TryGetValue(id, out Entity n) ? n : Entity.Null, loaded: true);
                        for (int i = 0; i < 300 && mode == 1; i++)
                        {
                            if (i % 3 == 0) continue;
                            Assert.That(target.GetComponent<SerPos>(foreign[i]).X, Is.EqualTo(-i));
                            Assert.That(target.GetComponent<SerRef>(foreign[i]).Target, Is.EqualTo(new Entity(i, 1)));
                        }
                        Assert.That(target.EntityCount, Is.EqualTo(_alive.Count + (mode == 1 ? 200 : 0)));

                        // loaded worlds save again to the same logical content (save -> load -> save is stable in size)
                        byte[] again = WorldSerializer.WriteToArray(target, target.Query().With<SerId>().Build());
                        Assert.That(again.Length, Is.EqualTo(bytes.Length));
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
            foreach (var b in _blobs) b.Dispose();
        }
    }
}
