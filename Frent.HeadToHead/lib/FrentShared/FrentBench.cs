// Managed Frent adapter. This one file is compiled twice: into Frent.HeadToHead.FrentMasterBench (with FRENT_MASTER,
// against Frent.Master.dll built from master f7ded64) and into Frent.HeadToHead.FrentBranchBench (against this
// branch's Frent.dll). Each project runs its own repository's Frent.Generator, so the generated update runner for
// MtVelocity binds to the right Frent. Everything else uses only public APIs that exist on both.
using Frent.Components;
using Frent.Systems;
using Frent.Updating;
#if !FRENT_MASTER
using Frent.Unmanaged;
#endif

#if FRENT_MASTER
namespace Frent.HeadToHead.FrentMasterImpl;
#else
namespace Frent.HeadToHead.FrentBranchImpl;
#endif

/// <summary>Update type for world.Update&lt;MtUpdate&gt;(): Frent runs such updates on the thread pool.</summary>
public sealed class MtUpdate : MultithreadUpdateTypeAttribute;

/// <summary>Velocity for the multithread scenario: Frent's parallel API is world.Update over IUpdate components.</summary>
public struct MtVelocity : IUpdate<Position>
{
    public float X, Y, Z;
    public MtVelocity(float x, float y, float z) { X = x; Y = y; Z = z; }

    [MtUpdate]
    public void Update(ref Position p)
    {
        p.X += X; p.Y += Y; p.Z += Z;
    }
}

public struct MoveAction : IAction<Position, Velocity>
{
    public void Run(ref Position p, ref Velocity v)
    {
        p.X += v.X; p.Y += v.Y; p.Z += v.Z;
    }
}

public struct TagAction : IEntityAction<Position>
{
    public void Run(Entity e, ref Position p) => e.Tag<Tag>();
}

public struct UntagAction : IEntityAction<Position>
{
    public void Run(Entity e, ref Position p) => e.Untag<Tag>();
}

public sealed class FrentBench : IEcsBench
{
#if FRENT_MASTER
    public string Name => "Frent master";
#else
    public string Name => "Frent branch";
#endif

    private static readonly Dictionary<string, string> s_apis = new()
    {
        ["Iterate"] = "query.Inline<MoveAction, Position, Velocity>(default) (struct IAction<Position, Velocity>)",
        ["CreateDestroy"] = "world.Create(pos, vel); entity.Delete()",
        ["CreateDestroyBulk"] = "n/a (no bulk create/destroy API)",
        ["AddRemove"] = "entity.Add(new Health()); entity.Remove<Health>()",
        ["QueryWide"] = "no by-query API: query.InlineWithEntities<TagAction, Position>(..) calling entity.Tag<Tag>() / entity.Untag<Tag>(); Frent defers these while the query runs and plays them back at the end",
        ["MultithreadIterate"] = "world.Update<MtUpdate>() with MtVelocity : IUpdate<Position> whose Update is marked [MtUpdate : MultithreadUpdateTypeAttribute] (Position + MtVelocity instead of Position + Velocity, same layout)",
        ["Memory"] = "world.Create(pos, vel)",
    };
    public IReadOnlyDictionary<string, string> Apis => s_apis;

    private World? _world;
    private Entity[] _entities = [];
    private int _stored;
    private Query? _move, _all, _noTag, _tagged, _health, _mtAll;
    private Entity _probe;

    private World W => _world ?? throw new InvalidOperationException("no world");

    public void NewWorld()
    {
        DisposeWorld();
        _world = new World();
    }

    public void DisposeWorld()
    {
#if !FRENT_MASTER
        DisposeNativeView();
#endif
        _world?.Dispose();
        _world = null;
        _stored = 0;
        _move = _all = _noTag = _tagged = _health = _mtAll = null;
        _probe = default;
    }

    public void Dispose() => DisposeWorld();

    public int EntityCount => W.EntityCount;

    public void Reserve(int n)
    {
        if (_entities.Length < n) _entities = new Entity[n];
    }

    public void CreateStored(int n)
    {
        World w = W;
        Entity[] es = _entities;
        for (int i = 0; i < n; i++)
            es[i] = w.Create(new Position(i, 0, 0), new Velocity(1, 1, 1));
        _stored = n;
        _probe = es[0];
    }

    public void DestroyStored()
    {
        Entity[] es = _entities;
        for (int i = 0; i < _stored; i++)
            es[i].Delete();
        _stored = 0;
    }

    public void CreateUnstored(int start, int n)
    {
        World w = W;
        for (int i = 0; i < n; i++)
            w.Create(new Position(start + i, 0, 0), new Velocity(1, 1, 1));
    }

    public bool HasBulk => false;
    public void CreateBulk(int n) => throw new NotSupportedException("Frent has no bulk create API");
    public void DestroyBulk() => throw new NotSupportedException("Frent has no bulk destroy API");

    public void PrepareIterate()
    {
        _move = W.Query<Position, Velocity>();
        if (_stored > 0) _probe = _entities[0];
    }

    public void Iterate() => _move!.Inline<MoveAction, Position, Velocity>(default);

    public double Checksum() => SumPositions(W.Query<Position>());

    private static double SumPositions(Query q)
    {
        double sum = 0;
        q.Delegate((ref Position p) => sum += (double)p.X + p.Y + p.Z);
        return sum;
    }

    public float Probe() => _probe.Get<Position>().X;

    public bool HasParallel => true;

    public void PopulateParallel(int n)
    {
        NewWorld();
        World w = W;
        for (int i = 0; i < n; i++)
        {
            Entity e = w.Create(new Position(i, 0, 0), new MtVelocity(1, 1, 1));
            if (i == 0) _probe = e;
        }
    }

    public void PrepareParallel()
    {
        _mtAll = W.Query<Position>();
    }

    public void IterateParallel() => W.Update<MtUpdate>();

    public double ChecksumParallel() => SumPositions(_mtAll!);

    public void AddHealthStored()
    {
        Entity[] es = _entities;
        for (int i = 0; i < _stored; i++)
            es[i].Add(new Health());
    }

    public void RemoveHealthStored()
    {
        Entity[] es = _entities;
        for (int i = 0; i < _stored; i++)
            es[i].Remove<Health>();
    }

    public int CountHealth() => Count(_health ??= W.Query<Health>());

    public void PrepareQueryWide()
    {
        _noTag = W.CreateQuery().With<Position>().Untagged<Tag>().Build();
        _tagged = W.CreateQuery().With<Position>().Tagged<Tag>().Build();
        _all = W.Query<Position>();
    }

    public void TagByQuery() => _noTag!.InlineWithEntities<TagAction, Position>(default);

    public void UntagByQuery() => _tagged!.InlineWithEntities<UntagAction, Position>(default);

    public int CountTagged() => Count(_tagged!);

    private static int Count(Query q)
    {
        int c = 0;
        foreach (Entity _ in q.Entities) c++;
        return c;
    }

#if !FRENT_MASTER
    // ---- branch only: NativeQueryView (the blittable view for jobs / other threads) --------------------------------
    private NativeQueryView _view;
    private Action<int>? _batchBody;

    /// <summary>Creates a NativeQueryView over Position + Velocity of the current (Iterate) world.</summary>
    public void PrepareNativeView()
    {
        DisposeNativeView();
        _view = W.Query<Position, Velocity>().CreateNativeView<Position, Velocity>();
        NativeQueryView view = _view;
        _batchBody = b =>
        {
            var a = default(MoveAction);
            view.ForEachInBatch<MoveAction, Position, Velocity>(b, ref a);
        };
    }

    public void DisposeNativeView()
    {
        if (_view.IsCreated) _view.Dispose();
        _view = default;
        _batchBody = null;
    }

    public void IterateNativeView()
    {
        var a = default(MoveAction);
        _view.ForEach<MoveAction, Position, Velocity>(ref a);
    }

    /// <summary>Parallel.For over the view's batches (1024 rows each, never crossing an archetype).</summary>
    public void IterateNativeViewParallel() => Parallel.For(0, _view.BatchCount, _batchBody!);

    public int NativeViewBatchCount => _view.BatchCount;

    // ---- branch only: whole-query bulk structural operations (QueryWide) -----------------------------------------
    /// <summary>query.Tag&lt;Tag&gt;(): moves every matched archetype at once.</summary>
    public void TagByQueryBulk() => _noTag!.Tag<Tag>();

    /// <summary>query.Untag&lt;Tag&gt;(): moves every matched archetype at once.</summary>
    public void UntagByQueryBulk() => _tagged!.Untag<Tag>();
#endif
}
