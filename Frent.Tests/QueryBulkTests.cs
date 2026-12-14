using Frent.Components;
using Frent.Core;
using Frent.Core.Events;
using Frent.Systems;
using System.Collections.Immutable;
using static NUnit.Framework.Assert;

namespace Frent.Tests;

#region Components
internal record struct BPos(int X);
internal record struct BVel(int V);
internal record struct BExtra(int E);
internal sealed class BRef(int value)
{
    public int Value = value;
}
internal struct BTagA;
internal struct BTagB;
internal struct BLinkKind : ILink;

/// <summary>Logs init and destroy callbacks, per world.</summary>
internal struct BLife(int value) : IInitable, IDestroyable
{
    public int Value = value;

    [ThreadStatic] public static List<string>? Log;

    public void Init(Entity self) => Log?.Add($"init {self.EntityID} {Value}");
    public void Destroy() => Log?.Add($"destroy {Value}");
}

internal record struct BSparse(int Value) : ISparseComponent, IDestroyable
{
    [ThreadStatic] public static int Destroyed;
    public void Destroy() => Destroyed++;
}
#endregion

internal class QueryBulkTests
{
    [SetUp]
    public void Reset()
    {
        BLife.Log = null;
        BSparse.Destroyed = 0;
    }

    private static int Count(Query q)
    {
        int count = 0;
        foreach (Entity _ in q.Entities)
            count++;
        return count;
    }

    private static List<Entity> Collect(Query q)
    {
        List<Entity> entities = [];
        foreach (Entity e in q.Entities)
            entities.Add(e);
        return entities;
    }

    #region Tag / Untag
    [Test]
    public void Tag_TagsEveryMatch_AndKeepsComponents()
    {
        using World world = new();
        List<Entity> pv = [], pr = [], v = [];
        for (int i = 0; i < 100; i++) pv.Add(world.Create(new BPos(i), new BVel(-i)));
        for (int i = 0; i < 50; i++) pr.Add(world.Create(new BPos(1000 + i), new BRef(i)));
        for (int i = 0; i < 20; i++) v.Add(world.Create(new BVel(i)));

        Query untagged = world.CreateQuery().With<BPos>().Untagged<BTagA>().Build();
        Query tagged = world.CreateQuery().With<BPos>().Tagged<BTagA>().Build();

        untagged.Tag<BTagA>();

        That(Count(untagged), Is.EqualTo(0));
        That(Count(tagged), Is.EqualTo(150));
        for (int i = 0; i < pv.Count; i++)
        {
            That(pv[i].Tagged<BTagA>(), Is.True);
            That(pv[i].Get<BPos>().X, Is.EqualTo(i));
            That(pv[i].Get<BVel>().V, Is.EqualTo(-i));
        }
        for (int i = 0; i < pr.Count; i++)
        {
            That(pr[i].Tagged<BTagA>(), Is.True);
            That(pr[i].Get<BPos>().X, Is.EqualTo(1000 + i));
            That(pr[i].Get<BRef>().Value, Is.EqualTo(i));
        }
        foreach (Entity e in v)
            That(e.Tagged<BTagA>(), Is.False);

        tagged.Untag<BTagA>();

        That(Count(tagged), Is.EqualTo(0));
        That(Count(untagged), Is.EqualTo(150));
        for (int i = 0; i < pv.Count; i++)
        {
            That(pv[i].Tagged<BTagA>(), Is.False);
            That(pv[i].Get<BPos>().X, Is.EqualTo(i));
            That(pv[i].Get<BVel>().V, Is.EqualTo(-i));
        }
        for (int i = 0; i < pr.Count; i++)
            That(pr[i].Get<BRef>().Value, Is.EqualTo(i));
        That(world.EntityCount, Is.EqualTo(170));
    }

    [Test]
    public void Tag_DestinationHasRows_AppendsAfterThem()
    {
        using World world = new();
        List<Entity> entities = [];
        for (int i = 0; i < 64; i++)
            entities.Add(world.Create(new BPos(i), new BRef(i)));
        for (int i = 0; i < 10; i++)
            entities[i].Tag<BTagA>();

        world.CreateQuery().With<BPos>().Untagged<BTagA>().Build().Tag<BTagA>();

        for (int i = 0; i < entities.Count; i++)
        {
            That(entities[i].Tagged<BTagA>(), Is.True);
            That(entities[i].Get<BPos>().X, Is.EqualTo(i));
            That(entities[i].Get<BRef>().Value, Is.EqualTo(i));
        }

        // per entity changes still work on the moved rows
        entities[20].Untag<BTagA>();
        entities[63].Delete();
        That(entities[20].Tagged<BTagA>(), Is.False);
        That(entities[21].Get<BPos>().X, Is.EqualTo(21));
        That(Count(world.CreateQuery().With<BPos>().Tagged<BTagA>().Build()), Is.EqualTo(62));
    }

    [Test]
    public void Tag_SkipsEntitiesThatAlreadyHaveTheTag()
    {
        using World world = new();
        Entity a = world.Create(new BPos(1));
        Entity b = world.Create(new BPos(2));
        b.Tag<BTagA>();

        Query all = world.Query<BPos>();
        DoesNotThrow(() => all.Tag<BTagA>());
        That(a.Tagged<BTagA>() && b.Tagged<BTagA>(), Is.True);

        all.Untag<BTagA>();
        DoesNotThrow(() => all.Untag<BTagA>());
        That(a.Tagged<BTagA>() || b.Tagged<BTagA>(), Is.False);
        That(a.Get<BPos>().X + b.Get<BPos>().X, Is.EqualTo(3));
    }

    [Test]
    public void Tag_Disable_RemovesEntitiesFromQueries()
    {
        using World world = new();
        for (int i = 0; i < 10; i++)
            world.Create(new BPos(i));
        Query q = world.Query<BPos>();
        q.Tag<Disable>();
        That(Count(q), Is.EqualTo(0));
        That(world.EntityCount, Is.EqualTo(10));
    }

    [Test]
    public void Tag_EmptyQuery_DoesNothing()
    {
        using World world = new();
        Query q = world.Query<BPos>();
        DoesNotThrow(() => q.Tag<BTagA>());
        DoesNotThrow(() => q.DeleteAll());
        DoesNotThrow(() => q.AddComponent(new BVel(1)));
    }
    #endregion

    #region Add / Remove
    [Test]
    public void AddComponent_SetsValue_AndSkipsEntitiesThatHaveIt()
    {
        using World world = new();
        List<Entity> plain = [], withVel = [];
        for (int i = 0; i < 40; i++) plain.Add(world.Create(new BPos(i)));
        for (int i = 0; i < 40; i++) withVel.Add(world.Create(new BPos(i), new BVel(i)));
        for (int i = 0; i < 40; i++) plain.Add(world.Create(new BPos(100 + i), new BRef(i)));

        world.Query<BPos>().AddComponent(new BVel(7));

        foreach (Entity e in plain)
            That(e.Get<BVel>().V, Is.EqualTo(7));
        for (int i = 0; i < withVel.Count; i++)
            That(withVel[i].Get<BVel>().V, Is.EqualTo(i));
        for (int i = 40; i < 80; i++)
        {
            That(plain[i].Get<BPos>().X, Is.EqualTo(60 + i));
            That(plain[i].Get<BRef>().Value, Is.EqualTo(i - 40));
        }
        That(Count(world.Query<BVel>()), Is.EqualTo(120));
    }

    [Test]
    public void AddComponent_ManagedComponent()
    {
        using World world = new();
        List<Entity> entities = [];
        for (int i = 0; i < 30; i++) entities.Add(world.Create(new BPos(i)));
        BRef shared = new(5);

        world.Query<BPos>().AddComponent(shared);

        foreach (Entity e in entities)
            That(e.Get<BRef>(), Is.SameAs(shared));
    }

    [Test]
    public void RemoveComponent_Removes_AndKeepsOtherComponents()
    {
        using World world = new();
        List<Entity> entities = [];
        for (int i = 0; i < 50; i++) entities.Add(world.Create(new BPos(i), new BVel(i * 2), new BRef(i)));
        Entity other = world.Create(new BVel(99));

        world.Query<BPos>().RemoveComponent<BVel>();

        for (int i = 0; i < entities.Count; i++)
        {
            That(entities[i].Has<BVel>(), Is.False);
            That(entities[i].Get<BPos>().X, Is.EqualTo(i));
            That(entities[i].Get<BRef>().Value, Is.EqualTo(i));
        }
        That(other.Get<BVel>().V, Is.EqualTo(99));

        world.Query<BPos>().RemoveComponent<BRef>();
        foreach (Entity e in entities)
            That(e.Has<BRef>(), Is.False);
        That(Count(world.Query<BPos>()), Is.EqualTo(50));
    }
    #endregion

    #region Delete
    [Test]
    public void DeleteAll_DeletesMatches_AndKeepsTheRest()
    {
        using World world = new();
        List<Entity> doomed = [], kept = [];
        for (int i = 0; i < 100; i++) doomed.Add(world.Create(new BPos(i), new BRef(i)));
        for (int i = 0; i < 100; i++) kept.Add(world.Create(new BVel(i)));
        for (int i = 0; i < 100; i++) doomed.Add(world.Create(new BPos(i), new BVel(i)));

        world.Query<BPos>().DeleteAll();

        That(world.EntityCount, Is.EqualTo(100));
        foreach (Entity e in doomed)
            That(e.IsAlive, Is.False);
        for (int i = 0; i < kept.Count; i++)
            That(kept[i].Get<BVel>().V, Is.EqualTo(i));
        That(Count(world.Query<BVel>()), Is.EqualTo(100));

        // recycled ids get a new version
        List<Entity> fresh = [];
        for (int i = 0; i < 200; i++) fresh.Add(world.Create(new BPos(-i)));
        That(world.EntityCount, Is.EqualTo(300));
        foreach (Entity e in doomed)
            That(e.IsAlive, Is.False);
        for (int i = 0; i < fresh.Count; i++)
            That(fresh[i].Get<BPos>().X, Is.EqualTo(-i));
    }

    [Test]
    public void DeleteAll_PartialQuery_RemovesOnlyTaggedRows()
    {
        using World world = new();
        List<Entity> entities = [];
        for (int i = 0; i < 64; i++)
        {
            entities.Add(world.Create(new BPos(i)));
            if (i % 3 == 0) entities[i].Tag<BTagA>();
        }

        world.CreateQuery().With<BPos>().Tagged<BTagA>().Build().DeleteAll();

        for (int i = 0; i < entities.Count; i++)
        {
            That(entities[i].IsAlive, Is.EqualTo(i % 3 != 0));
            if (i % 3 != 0)
                That(entities[i].Get<BPos>().X, Is.EqualTo(i));
        }
    }
    #endregion

    #region Events and callbacks
    [Test]
    public void Events_Tag_WorldAndEntityEvents_FireOncePerEntity_AfterTheMove()
    {
        using World world = new();
        List<Entity> entities = [];
        for (int i = 0; i < 20; i++) entities.Add(world.Create(new BPos(i)));

        int worldEvents = 0;
        int entityEvents = 0;
        world.TagTagged += (e, tag) =>
        {
            worldEvents++;
            That(tag, Is.EqualTo(Tag<BTagA>.ID));
            That(e.Tagged<BTagA>(), Is.True);
        };
        for (int i = 0; i < 20; i += 2)
            { Entity sub = entities[i]; sub.OnTagged += (e, tag) => entityEvents++; }

        world.Query<BPos>().Tag<BTagA>();

        That(worldEvents, Is.EqualTo(20));
        That(entityEvents, Is.EqualTo(10));

        int untagWorld = 0, untagEntity = 0;
        world.TagUntagged += (e, tag) => untagWorld++;
        { Entity sub = entities[5]; sub.OnUntagged += (e, tag) => untagEntity++; }
        world.Query<BPos>().Untag<BTagA>();
        That(untagWorld, Is.EqualTo(20));
        That(untagEntity, Is.EqualTo(1));
    }

    [Test]
    public void Events_AddComponent_InitThenWorldThenEntityEvents()
    {
        using World world = new();
        BLife.Log = [];
        List<Entity> entities = [];
        for (int i = 0; i < 5; i++) entities.Add(world.Create(new BPos(i)));

        world.ComponentAdded += (e, id) => BLife.Log!.Add($"world {e.EntityID} {e.Get<BLife>().Value}");
        { Entity sub = entities[2]; sub.OnComponentAdded += (e, id) => BLife.Log!.Add($"entity {e.EntityID}"); }
        List<object?> generic = [];
        { Entity sub = entities[3]; sub.OnComponentAddedGeneric += new EntityTests.GenericAction((t, o) => generic.Add(o)); }

        world.Query<BPos>().AddComponent(new BLife(9));

        That(generic, Is.EqualTo(new object?[] { new BLife(9) }));
        List<string> expected = [];
        foreach (Entity e in Collect(world.Query<BPos>()))
        {
            expected.Add($"init {e.EntityID} 9");
            expected.Add($"world {e.EntityID} 9");
            if (e == entities[2])
                expected.Add($"entity {e.EntityID}");
        }
        // events fire in query order; the query order equals the order rows were appended
        That(BLife.Log, Is.EqualTo(expected));
    }

    [Test]
    public void Events_RemoveComponent_EventsBeforeDestroyers_WhileComponentIsReadable()
    {
        using World world = new();
        List<Entity> entities = [];
        for (int i = 0; i < 6; i++) entities.Add(world.Create(new BPos(i), new BLife(i)));
        BLife.Log = [];

        world.ComponentRemoved += (e, id) =>
        {
            That(id, Is.EqualTo(Component<BLife>.ID));
            BLife.Log!.Add($"removed {e.Get<BLife>().Value}");
        };
        List<object?> generic = [];
        { Entity sub = entities[4]; sub.OnComponentRemovedGeneric += new EntityTests.GenericAction((t, o) => generic.Add(o)); }
        int entityEvents = 0;
        { Entity sub = entities[1]; sub.OnComponentRemoved += (e, id) => entityEvents++; }

        world.Query<BLife>().RemoveComponent<BLife>();

        That(generic, Is.EqualTo(new object?[] { new BLife(4) }));
        That(entityEvents, Is.EqualTo(1));
        That(BLife.Log, Is.EqualTo(new[]
        {
            "removed 0", "removed 1", "removed 2", "removed 3", "removed 4", "removed 5",
            "destroy 0", "destroy 1", "destroy 2", "destroy 3", "destroy 4", "destroy 5",
        }));
        foreach (Entity e in entities)
            That(e.Has<BLife>(), Is.False);
    }

    [Test]
    public void Events_DeleteAll_EventsThenDestroyers()
    {
        using World world = new();
        List<Entity> entities = [];
        for (int i = 0; i < 4; i++) entities.Add(world.Create(new BPos(i), new BLife(i)));
        BLife.Log = [];

        world.EntityDeleted += e =>
        {
            That(e.IsAlive, Is.True);
            BLife.Log!.Add($"deleted {e.Get<BPos>().X}");
        };
        { Entity sub = entities[2]; sub.OnDelete += e => BLife.Log!.Add("onDelete 2"); }

        world.Query<BPos>().DeleteAll();

        That(BLife.Log, Is.EqualTo(new[]
        {
            "deleted 0", "deleted 1", "deleted 2", "onDelete 2", "deleted 3",
            "destroy 0", "destroy 1", "destroy 2", "destroy 3",
        }));
        That(world.EntityCount, Is.EqualTo(0));
    }

    [Test]
    public void Events_HandlerStructuralChanges_AreDeferredUntilTheOperationEnds()
    {
        using World world = new();
        List<Entity> entities = [];
        for (int i = 0; i < 10; i++) entities.Add(world.Create(new BPos(i)));

        world.TagTagged += (e, tag) =>
        {
            e.Add(new BExtra(e.Get<BPos>().X));
            That(e.Has<BExtra>(), Is.False);
            if (e.Get<BPos>().X == 3)
                e.Delete();
        };

        world.Query<BPos>().Tag<BTagA>();

        for (int i = 0; i < entities.Count; i++)
        {
            if (i == 3)
            {
                That(entities[i].IsAlive, Is.False);
                continue;
            }
            That(entities[i].Tagged<BTagA>(), Is.True);
            That(entities[i].Get<BExtra>().E, Is.EqualTo(i));
        }
    }

    [Test]
    public void Events_HandlerCreatesEntityInTheSourceArchetype_DuringRemove()
    {
        using World world = new();
        List<Entity> entities = [];
        for (int i = 0; i < 10; i++) entities.Add(world.Create(new BPos(i), new BVel(i)));

        List<Entity> created = [];
        world.ComponentRemoved += (e, id) =>
        {
            if (created.Count < 3)
                created.Add(world.Create(new BPos(100 + created.Count), new BVel(100 + created.Count)));
        };

        world.Query<BPos>().RemoveComponent<BVel>();

        for (int i = 0; i < entities.Count; i++)
        {
            That(entities[i].Has<BVel>(), Is.False);
            That(entities[i].Get<BPos>().X, Is.EqualTo(i));
        }
        That(created, Has.Count.EqualTo(3));
        for (int i = 0; i < created.Count; i++)
        {
            That(created[i].Get<BVel>().V, Is.EqualTo(100 + i));
            That(created[i].Get<BPos>().X, Is.EqualTo(100 + i));
        }
        That(Count(world.Query<BVel>()), Is.EqualTo(3));
    }

    [Test]
    public void Events_HandlerCreatesEntityInTheSourceArchetype_DuringDelete()
    {
        using World world = new();
        List<Entity> entities = [];
        for (int i = 0; i < 10; i++) entities.Add(world.Create(new BPos(i), new BRef(i)));

        List<Entity> created = [];
        world.EntityDeleted += e =>
        {
            if (created.Count < 4)
                created.Add(world.Create(new BPos(100 + created.Count), new BRef(100 + created.Count)));
        };

        world.Query<BPos>().DeleteAll();

        foreach (Entity e in entities)
            That(e.IsAlive, Is.False);
        That(created, Has.Count.EqualTo(4));
        for (int i = 0; i < created.Count; i++)
        {
            That(created[i].IsAlive, Is.True);
            That(created[i].Get<BPos>().X, Is.EqualTo(100 + i));
            That(created[i].Get<BRef>().Value, Is.EqualTo(100 + i));
        }
        That(world.EntityCount, Is.EqualTo(4));
    }
    #endregion

    #region Sparse components
    [Test]
    public void Sparse_QueryWithSparseRule_OnlyChangesMatchingEntities()
    {
        using World world = new();
        List<Entity> entities = [];
        for (int i = 0; i < 30; i++)
        {
            Entity e = world.Create(new BPos(i));
            if (i % 2 == 0) e.Add(new BSparse(i));
            entities.Add(e);
        }

        world.CreateQuery().With<BPos>().With<BSparse>().Build().Tag<BTagA>();

        for (int i = 0; i < entities.Count; i++)
        {
            That(entities[i].Tagged<BTagA>(), Is.EqualTo(i % 2 == 0));
            That(entities[i].Get<BPos>().X, Is.EqualTo(i));
            if (i % 2 == 0)
                That(entities[i].Get<BSparse>().Value, Is.EqualTo(i));
        }

        world.CreateQuery().With<BPos>().Without<BSparse>().Build().DeleteAll();
        for (int i = 0; i < entities.Count; i++)
            That(entities[i].IsAlive, Is.EqualTo(i % 2 == 0));
    }

    [Test]
    public void Sparse_BitsetsMoveWithTheirRows()
    {
        using World world = new();
        List<Entity> entities = [];
        for (int i = 0; i < 40; i++)
        {
            Entity e = world.Create(new BPos(i), new BVel(i));
            if (i % 3 == 0) e.Add(new BSparse(i));
            entities.Add(e);
        }
        entities[1].Tag<BTagA>(); // destination not empty: copy path

        world.CreateQuery().With<BPos>().Untagged<BTagA>().Build().Tag<BTagA>();
        world.Query<BPos>().AddComponent(new BExtra(1));
        world.Query<BPos>().RemoveComponent<BVel>();

        Query sparse = world.CreateQuery().With<BPos>().With<BSparse>().Build();
        That(Count(sparse), Is.EqualTo(14));
        for (int i = 0; i < entities.Count; i++)
        {
            That(entities[i].Has<BSparse>(), Is.EqualTo(i % 3 == 0));
            if (i % 3 == 0)
                That(entities[i].Get<BSparse>().Value, Is.EqualTo(i));
        }
        foreach (Entity e in sparse.Entities)
            That(e.Get<BPos>().X % 3, Is.EqualTo(0));
    }

    [Test]
    public void Sparse_AddAndRemoveSparseComponentByQuery()
    {
        using World world = new();
        List<Entity> entities = [];
        for (int i = 0; i < 20; i++) entities.Add(world.Create(new BPos(i)));
        entities[0].Add(new BSparse(-1));

        world.Query<BPos>().AddComponent(new BSparse(5));

        That(entities[0].Get<BSparse>().Value, Is.EqualTo(-1));
        for (int i = 1; i < entities.Count; i++)
            That(entities[i].Get<BSparse>().Value, Is.EqualTo(5));

        world.Query<BPos>().RemoveComponent<BSparse>();
        foreach (Entity e in entities)
            That(e.Has<BSparse>(), Is.False);
        That(BSparse.Destroyed, Is.EqualTo(20));
    }

    [Test]
    public void Sparse_DeleteAll_RemovesSparseComponents()
    {
        using World world = new();
        for (int i = 0; i < 10; i++)
            world.Create(new BPos(i)).Add(new BSparse(i));

        world.Query<BPos>().DeleteAll();

        That(BSparse.Destroyed, Is.EqualTo(10));
        for (int i = 0; i < 10; i++)
            That(world.Create(new BPos(i)).Has<BSparse>(), Is.False);
    }
    #endregion

    #region Deferred
    [Test]
    public void Deferred_InsideAQuery_IsAppliedWhenTheQueryEnds()
    {
        using World world = new();
        List<Entity> entities = [];
        for (int i = 0; i < 10; i++) entities.Add(world.Create(new BPos(i)));
        Query q = world.Query<BPos>();

        foreach (Entity e in q.Entities)
        {
            if (e == entities[0])
            {
                q.Tag<BTagA>();
                q.AddComponent(new BVel(3));
                That(entities[5].Tagged<BTagA>(), Is.False);
                That(entities[5].Has<BVel>(), Is.False);
            }
        }

        foreach (Entity e in entities)
        {
            That(e.Tagged<BTagA>(), Is.True);
            That(e.Get<BVel>().V, Is.EqualTo(3));
        }

        q.Inline<DeleteAllAction, BPos>(new DeleteAllAction(q));
        That(world.EntityCount, Is.EqualTo(0));
    }

    private struct DeleteAllAction(Query q) : IAction<BPos>
    {
        private bool _done;
        public void Run(ref BPos p)
        {
            if (_done)
                return;
            _done = true;
            q.DeleteAll();
        }
    }

    [Test]
    public void Deferred_EntitiesCreatedDuringAQuery()
    {
        using World world = new();
        List<Entity> entities = [];
        for (int i = 0; i < 10; i++) entities.Add(world.Create(new BPos(i)));
        Query q = world.Query<BPos>();

        List<Entity> created = [];
        foreach (Entity e in q.Entities)
        {
            if (created.Count == 0)
            {
                for (int i = 0; i < 5; i++)
                    created.Add(world.Create(new BPos(100 + i)));
                // matches what the query sees now: created entities are not placed yet
                q.Tag<BTagA>();
            }
        }

        foreach (Entity e in entities)
            That(e.Tagged<BTagA>(), Is.True);
        foreach (Entity e in created)
        {
            That(e.Tagged<BTagA>(), Is.False);
            That(e.Get<BPos>().X, Is.GreaterThanOrEqualTo(100));
        }

        // once placed, a by-query change sees them
        world.CreateQuery().With<BPos>().Untagged<BTagA>().Build().Tag<BTagA>();
        foreach (Entity e in created)
            That(e.Tagged<BTagA>(), Is.True);
        That(Count(world.CreateQuery().With<BPos>().Tagged<BTagA>().Build()), Is.EqualTo(15));
    }

    [Test]
    public void Deferred_DuringWorldUpdate_IsAppliedAfterTheUpdate()
    {
        using World world = new();
        List<Entity> entities = [];
        Query q = world.Query<BPos>();
        for (int i = 0; i < 8; i++) entities.Add(world.Create(new BPos(i)));
        world.Create(new BulkUpdater(q));

        world.Update();

        foreach (Entity e in entities)
            That(e.Tagged<BTagB>(), Is.True);
    }

    internal struct BulkUpdater(Query q) : IUpdate
    {
        // queued per entity, like Entity.Tag<T>() during an update; queuing the same tag twice for an entity would throw on playback, as it does per entity
        public void Update() => q.Tag<BTagB>();
    }
    #endregion

    #region Links
    [Test]
    public void Links_FollowTheirRows()
    {
        using World world = new();
        List<Entity> parents = [], children = [];
        for (int i = 0; i < 10; i++)
        {
            parents.Add(world.Create(new BPos(i), new BRef(i)));
            children.Add(world.Create(new BVel(i)));
            parents[i].Link<BLinkKind>(children[i]);
        }

        world.CreateQuery().With<BPos>().Untagged<BTagA>().Build().Tag<BTagA>(); // swap
        parents[0].Untag<BTagA>();
        world.Query<BPos>().AddComponent(new BExtra(2));                          // copy
        world.CreateQuery().With<BPos>().Build().RemoveComponent<BRef>();

        for (int i = 0; i < 10; i++)
        {
            List<int> outgoing = [];
            foreach ((Entity linked, Ref<BVel> vel) in parents[i].EnumerateOutgoingWithEntities<BLinkKind, BVel>())
                outgoing.Add(linked.Get<BVel>().V);
            That(outgoing, Is.EqualTo(new[] { i }));

            List<int> incoming = [];
            foreach ((Entity linked, Ref<BPos> pos) in children[i].EnumerateIncomingWithEntities<BLinkKind, BPos>())
                incoming.Add(pos.Value.X);
            That(incoming, Is.EqualTo(new[] { i }));
        }

        world.Query<BPos>().DeleteAll();
        for (int i = 0; i < 10; i++)
        {
            int count = 0;
            foreach (var _ in children[i].EnumerateIncoming<BLinkKind, BPos>())
                count++;
            That(count, Is.EqualTo(0));
        }
    }
    #endregion

    #region Random comparison with the per-entity path
    private enum Op { Create, TagA, UntagA, TagB, AddExtra, RemoveVel, AddSparse, RemoveSparse, Delete }

    [Test]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    [TestCase(5)]
    [TestCase(6)]
    [TestCase(7)]
    [TestCase(8)]
    public void Random_MatchesThePerEntityPath(int seed)
    {
        Random rnd = new(seed);
        using World bulk = new();
        using World single = new();
        List<Entity> bulkEntities = [], singleEntities = [];
        int[] bulkEvents = new int[6], singleEvents = new int[6];
        Subscribe(bulk, bulkEvents);
        Subscribe(single, singleEvents);

        for (int step = 0; step < 60; step++)
        {
            Op op = step < 3 ? Op.Create : (Op)rnd.Next(9);
            if (op == Op.Create)
            {
                int n = rnd.Next(1, 200);
                for (int i = 0; i < n; i++)
                {
                    int shape = rnd.Next(16);
                    int value = rnd.Next(1000);
                    bulkEntities.Add(Make(bulk, shape, value));
                    singleEntities.Add(Make(single, shape, value));
                }
                continue;
            }

            ImmutableArray<Rule> rules = RandomRules(rnd);
            Query qb = bulk.CreateQuery(rules);
            Query qs = single.CreateQuery(rules);
            int value2 = rnd.Next(1000);
            List<Entity> matched = Collect(qs);

            switch (op)
            {
                case Op.TagA:
                    qb.Tag<BTagA>();
                    foreach (Entity e in matched) if (e.IsAlive && !e.Tagged<BTagA>()) e.Tag<BTagA>();
                    break;
                case Op.UntagA:
                    qb.Untag<BTagA>();
                    foreach (Entity e in matched) if (e.IsAlive && e.Tagged<BTagA>()) e.Untag<BTagA>();
                    break;
                case Op.TagB:
                    qb.Tag<BTagB>();
                    foreach (Entity e in matched) if (e.IsAlive && !e.Tagged<BTagB>()) e.Tag<BTagB>();
                    break;
                case Op.AddExtra:
                    qb.AddComponent(new BExtra(value2));
                    foreach (Entity e in matched) if (e.IsAlive && !e.Has<BExtra>()) e.Add(new BExtra(value2));
                    break;
                case Op.RemoveVel:
                    qb.RemoveComponent<BVel>();
                    foreach (Entity e in matched) if (e.IsAlive && e.Has<BVel>()) e.Remove<BVel>();
                    break;
                case Op.AddSparse:
                    qb.AddComponent(new BSparse(value2));
                    foreach (Entity e in matched) if (e.IsAlive && !e.Has<BSparse>()) e.Add(new BSparse(value2));
                    break;
                case Op.RemoveSparse:
                    qb.RemoveComponent<BSparse>();
                    foreach (Entity e in matched) if (e.IsAlive && e.Has<BSparse>()) e.Remove<BSparse>();
                    break;
                case Op.Delete:
                    qb.DeleteAll();
                    foreach (Entity e in matched) e.Delete();
                    break;
            }

            That(bulk.EntityCount, Is.EqualTo(single.EntityCount), $"step {step} {op}");
            That(Count(qb), Is.EqualTo(Count(qs)), $"step {step} {op}");
        }

        That(bulkEvents, Is.EqualTo(singleEvents));
        for (int i = 0; i < bulkEntities.Count; i++)
        {
            Entity b = bulkEntities[i], s = singleEntities[i];
            That(b.IsAlive, Is.EqualTo(s.IsAlive), $"entity {i}");
            if (!b.IsAlive)
                continue;
            That(b.Tagged<BTagA>(), Is.EqualTo(s.Tagged<BTagA>()));
            That(b.Tagged<BTagB>(), Is.EqualTo(s.Tagged<BTagB>()));
            Same<BPos>(b, s);
            Same<BVel>(b, s);
            Same<BExtra>(b, s);
            Same<BSparse>(b, s);
            That(b.Has<BRef>(), Is.EqualTo(s.Has<BRef>()));
            if (b.Has<BRef>())
                That(b.Get<BRef>().Value, Is.EqualTo(s.Get<BRef>().Value));
        }

        static void Same<T>(Entity b, Entity s)
        {
            That(b.Has<T>(), Is.EqualTo(s.Has<T>()), typeof(T).Name);
            if (b.Has<T>())
                That(b.Get<T>(), Is.EqualTo(s.Get<T>()), typeof(T).Name);
        }

        void Subscribe(World w, int[] counts)
        {
            if (seed % 2 != 0)
                return;
            w.TagTagged += (e, t) => counts[0]++;
            w.TagUntagged += (e, t) => counts[1]++;
            w.ComponentAdded += (e, c) => counts[2]++;
            w.ComponentRemoved += (e, c) => counts[3]++;
            w.EntityDeleted += e => counts[4]++;
        }
    }

    private static Entity Make(World world, int shape, int value)
    {
        Entity e = (shape & 3) switch
        {
            0 => world.Create(new BPos(value)),
            1 => world.Create(new BPos(value), new BVel(value)),
            2 => world.Create(new BPos(value), new BRef(value)),
            _ => world.Create(new BVel(value), new BRef(value)),
        };
        if ((shape & 4) != 0) e.Tag<BTagA>();
        if ((shape & 8) != 0) e.Add(new BSparse(value));
        return e;
    }

    private static ImmutableArray<Rule> RandomRules(Random rnd)
    {
        var rules = ImmutableArray.CreateBuilder<Rule>();
        switch (rnd.Next(4))
        {
            case 0: rules.Add(Rule.HasComponent(Component<BPos>.ID)); break;
            case 1: rules.Add(Rule.HasComponent(Component<BVel>.ID)); break;
            case 2: rules.Add(Rule.HasComponent(Component<BRef>.ID)); break;
        }
        switch (rnd.Next(4))
        {
            case 0: rules.Add(Rule.HasTag(Tag<BTagA>.ID)); break;
            case 1: rules.Add(Rule.NotTag(Tag<BTagA>.ID)); break;
        }
        switch (rnd.Next(6))
        {
            case 0: rules.Add(Rule.HasComponent(Component<BSparse>.ID)); break;
            case 1: rules.Add(Rule.NotComponent(Component<BSparse>.ID)); break;
            case 2: rules.Add(Rule.NotComponent(Component<BVel>.ID)); break;
        }
        return rules.ToImmutable();
    }
    #endregion

    #region Allocation
    [Test]
    public void Bulk_TagUntag_DoesNotAllocateAfterWarmup()
    {
        using World world = new();
        for (int i = 0; i < 10_000; i++) world.Create(new BPos(i), new BVel(i));
        Query untagged = world.CreateQuery().With<BPos>().Untagged<BTagA>().Build();
        Query tagged = world.CreateQuery().With<BPos>().Tagged<BTagA>().Build();
        Query extra = world.Query<BExtra>();
        untagged.Tag<BTagA>();
        tagged.Untag<BTagA>();
        untagged.AddComponent(new BExtra(-1));
        extra.RemoveComponent<BExtra>();

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10; i++)
        {
            untagged.Tag<BTagA>();
            tagged.Untag<BTagA>();
            untagged.AddComponent(new BExtra(i));
            extra.RemoveComponent<BExtra>();
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        That(allocated, Is.LessThan(1024));
    }

    [Test]
    public void PerEntity_DeferredTagUntag_DoesNotAllocatePerEntity()
    {
        using World world = new();
        for (int i = 0; i < 20_000; i++) world.Create(new BPos(i));
        Query untagged = world.CreateQuery().With<BPos>().Untagged<BTagA>().Build();
        Query tagged = world.CreateQuery().With<BPos>().Tagged<BTagA>().Build();
        untagged.InlineWithEntities<TagEach, BPos>(default);
        tagged.InlineWithEntities<UntagEach, BPos>(default);

        long before = GC.GetAllocatedBytesForCurrentThread();
        untagged.InlineWithEntities<TagEach, BPos>(default);
        tagged.InlineWithEntities<UntagEach, BPos>(default);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        // the command queues come from the shared array pool, and destinations come from the edge cache
        That(allocated, Is.LessThan(20_000));
        That(Count(untagged), Is.EqualTo(20_000));
    }

    private struct TagEach : IEntityAction<BPos>
    {
        public void Run(Entity e, ref BPos p) => e.Tag<BTagA>();
    }

    private struct UntagEach : IEntityAction<BPos>
    {
        public void Run(Entity e, ref BPos p) => e.Untag<BTagA>();
    }
    #endregion
}
