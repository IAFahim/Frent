using Frent.Components;
using Frent.Core;
using Frent.Systems;
using Frent.Unmanaged;

namespace Frent.Tests;

internal unsafe class NativeQueryViewTests
{
    internal struct Position(float x, float y)
    {
        public float X = x;
        public float Y = y;
    }

    internal struct Velocity(float x, float y)
    {
        public float X = x;
        public float Y = y;
    }

    internal struct Health(int value)
    {
        public int Value = value;
    }

    internal struct Label(string text)
    {
        public string Text = text;
    }

    internal struct Marker : ISparseComponent;

    private struct Move : IAction<Position, Velocity>
    {
        public float Scale;
        public void Run(ref Position position, ref Velocity velocity)
        {
            position.X += velocity.X * Scale;
            position.Y += velocity.Y * Scale;
        }
    }

    private struct CollectIds : IEntityAction<Health>
    {
        public HashSet<Entity> Seen;
        public void Run(Entity entity, ref Health health)
        {
            Assert.That(Seen.Add(entity), Is.True);
            Assert.That(health.Value, Is.EqualTo(entity.Get<Health>().Value));
        }
    }

    private struct SumRows : INativeArchetypeJob
    {
        public int Rows;
        public int Archetypes;
        public void Execute(in NativeArchetypeView archetype)
        {
            Rows += archetype.Count;
            Archetypes++;
        }
    }

    [Test]
    public void View_CountsMatchingArchetypesAndRows()
    {
        using World world = new();
        for (int i = 0; i < 10; i++)
            world.Create(new Position(i, 0), new Velocity(1, 0));
        for (int i = 0; i < 5; i++)
            world.Create(new Position(i, 0), new Velocity(1, 0), new Health(i));
        for (int i = 0; i < 7; i++)
            world.Create(new Position(i, 0));

        Query query = world.CreateQuery().With<Position>().With<Velocity>().Build();
        using NativeQueryView view = query.CreateNativeView<Position, Velocity>(rowsPerBatch: 4);

        Assert.That(view.IsCreated, Is.True);
        Assert.That(view.ArchetypeCount, Is.EqualTo(2));
        Assert.That(view.ComponentCount, Is.EqualTo(2));
        Assert.That(view.RowCount, Is.EqualTo(15));
        Assert.That(view.RowsPerBatch, Is.EqualTo(4));
        // 10 rows -> 3 batches, 5 rows -> 2 batches
        Assert.That(view.BatchCount, Is.EqualTo(5));
        Assert.That(view.IsValid(), Is.True);

        SumRows job = default;
        view.RunArchetypes(ref job);
        Assert.That(job.Rows, Is.EqualTo(15));
        Assert.That(job.Archetypes, Is.EqualTo(2));
    }

    [Test]
    public void View_BatchesCoverEveryRowOnceAndNeverCrossArchetypes()
    {
        using World world = new();
        for (int i = 0; i < 37; i++)
            world.Create(new Position(i, 0), new Velocity(0, 0));
        // an archetype that matches but stays empty, between two full ones
        world.Create(new Position(0, 0), new Velocity(0, 0), new Health(0)).Delete();
        for (int i = 0; i < 9; i++)
            world.Create(new Position(i, 0), new Velocity(0, 0), new Label("x"));

        Query query = world.CreateQuery().With<Position>().With<Velocity>().Build();
        using NativeQueryView view = query.CreateNativeView<Position, Velocity>(rowsPerBatch: 8);

        Assert.That(view.ArchetypeCount, Is.EqualTo(3));
        var covered = new HashSet<(int, int)>();
        for (int b = 0; b < view.BatchCount; b++)
        {
            NativeRowBatch batch = view.GetBatch(b);
            NativeArchetypeView archetype = view.GetArchetype(batch.ArchetypeIndex);
            Assert.That(batch.Count, Is.InRange(1, 8));
            Assert.That(batch.StartRow + batch.Count, Is.LessThanOrEqualTo(archetype.Count));
            for (int row = batch.StartRow; row < batch.StartRow + batch.Count; row++)
                Assert.That(covered.Add((batch.ArchetypeIndex, row)), Is.True);
        }
        Assert.That(covered, Has.Count.EqualTo(view.RowCount));
        Assert.That(view.RowCount, Is.EqualTo(46));
        Assert.Throws<IndexOutOfRangeException>(() => view.GetBatch(view.BatchCount));
    }

    [Test]
    public void View_ReadsAndWritesComponentsInPlace()
    {
        using World world = new();
        var entities = new List<Entity>();
        for (int i = 0; i < 300; i++)
            entities.Add(world.Create(new Position(i, -i), new Velocity(1, 2)));
        for (int i = 0; i < 50; i++)
            entities.Add(world.Create(new Position(i, -i), new Velocity(1, 2), new Label("managed column")));

        Query query = world.CreateQuery().With<Position>().With<Velocity>().Build();
        using NativeQueryView view = query.CreateNativeView<Position, Velocity>(rowsPerBatch: 64);

        for (int a = 0; a < view.ArchetypeCount; a++)
        {
            NativeArchetypeView archetype = view.GetArchetype(a);
            Position* positions = archetype.GetComponents<Position>(0);
            Velocity* velocities = archetype.GetComponents<Velocity>(1);
            for (int row = 0; row < archetype.Count; row++)
            {
                Entity entity = archetype.GetEntity(row);
                Assert.That(positions[row].X, Is.EqualTo(entity.Get<Position>().X));
                Assert.That(velocities[row].Y, Is.EqualTo(2f));
            }
        }

        var move = new Move { Scale = 10 };
        view.ForEach<Move, Position, Velocity>(ref move);

        for (int i = 0; i < entities.Count; i++)
        {
            ref Position position = ref entities[i].Get<Position>();
            int original = i < 300 ? i : i - 300;
            Assert.That(position.X, Is.EqualTo(original + 10f));
            Assert.That(position.Y, Is.EqualTo(-original + 20f));
        }
    }

    [Test]
    public void View_BatchesRunInParallelLikeAJob()
    {
        using World world = new();
        var entities = new List<Entity>();
        for (int i = 0; i < 20_000; i++)
            entities.Add(i % 3 == 0
                ? world.Create(new Position(i, 0), new Velocity(1, 0))
                : world.Create(new Position(i, 0), new Velocity(1, 0), new Health(i)));

        NativeQueryView view = world.CreateQuery().With<Position>().With<Velocity>().Build().CreateNativeView<Position, Velocity>(rowsPerBatch: 256);
        try
        {
            // what an IJobParallelFor over batches does: each worker copies the job and runs one batch
            var job = new Move { Scale = 3 };
            Parallel.For(0, view.BatchCount, batch =>
            {
                Move copy = job;
                view.ForEachInBatch<Move, Position, Velocity>(batch, ref copy);
            });
            Assert.That(view.IsValid(), Is.True);
        }
        finally
        {
            view.Dispose();
        }

        for (int i = 0; i < entities.Count; i++)
            Assert.That(entities[i].Get<Position>().X, Is.EqualTo(i + 3f));
    }

    [Test]
    public void View_EntityIdsMatchTheWorld()
    {
        using World world = new();
        var expected = new HashSet<Entity>();
        for (int i = 0; i < 100; i++)
            expected.Add(world.Create(new Health(i)));
        for (int i = 0; i < 40; i++)
            expected.Add(world.Create(new Health(i * 3), new Position(0, 0)));
        // delete a few so that rows are swapped and ids are not dense
        var deleted = expected.Where((_, i) => i % 7 == 0).ToList();
        foreach (var e in deleted)
        {
            e.Delete();
            expected.Remove(e);
        }

        using NativeQueryView view = world.CreateQuery().With<Health>().Build().CreateNativeView<Health>(rowsPerBatch: 16);
        var collect = new CollectIds { Seen = [] };
        view.ForEachWithEntity<CollectIds, Health>(ref collect);
        Assert.That(collect.Seen.SetEquals(expected), Is.True);

        var fromArchetypes = new HashSet<Entity>();
        for (int a = 0; a < view.ArchetypeCount; a++)
        {
            NativeArchetypeView archetype = view.GetArchetype(a);
            for (int row = 0; row < archetype.Count; row++)
            {
                Entity entity = archetype.GetEntity(row);
                Assert.That(archetype.GetEntityId(row), Is.EqualTo(entity.EntityID));
                Assert.That(entity.World, Is.SameAs(world));
                fromArchetypes.Add(entity);
            }
            Assert.Throws<IndexOutOfRangeException>(() => archetype.GetEntity(archetype.Count));
        }
        Assert.That(fromArchetypes.SetEquals(expected), Is.True);
    }

    [Test]
    public void View_InvalidatedByResizeAndByRowCountChange()
    {
        using World world = new();
        Entity first = world.Create(new Position(1, 1), new Velocity(0, 0));
        Query query = world.CreateQuery().With<Position>().With<Velocity>().Build();

        NativeQueryView view = query.CreateNativeView<Position, Velocity>();
        try
        {
            Assert.That(view.IsValid(), Is.True);
            int capacity = view.GetArchetype(0).Header->Capacity;
            // fill to capacity and one more: the archetype must grow, which moves every column
            for (int i = 0; i < capacity; i++)
                world.Create(new Position(0, 0), new Velocity(0, 0));
            Assert.That(view.IsValid(), Is.False);
            Assert.That(view.IsArchetypeValid(0), Is.False);
            Assert.That(view.GetArchetype(0).IsValid, Is.False);
        }
        finally
        {
            view.Dispose();
        }
        Assert.That(view.IsCreated, Is.False);
        Assert.That(view.IsValid(), Is.False);

        view = query.CreateNativeView<Position, Velocity>();
        try
        {
            Assert.That(view.IsValid(), Is.True);
            uint version = view.GetArchetype(0).Header->StructureVersion;
            first.Delete();
            // no buffer moved, but the row count changed
            Assert.That(view.GetArchetype(0).Header->StructureVersion, Is.EqualTo(version));
            Assert.That(view.IsValid(), Is.False);
        }
        finally
        {
            view.Dispose();
        }
    }

    [Test]
    public void View_ValidAcrossComponentWrites()
    {
        using World world = new();
        Entity e = world.Create(new Position(1, 1), new Velocity(0, 0));
        using NativeQueryView view = world.CreateQuery().With<Position>().Build().CreateNativeView<Position>();
        e.Get<Position>().X = 42;
        Assert.That(view.IsValid(), Is.True);
        Assert.That(view.GetArchetype(0).GetComponents<Position>(0)[0].X, Is.EqualTo(42f));
    }

    [Test]
    public void View_ArchetypeWithoutAnOptionalComponentGetsNullAndIsSkipped()
    {
        using World world = new();
        Entity still = world.Create(new Position(1, 0));
        Entity moving = world.Create(new Position(2, 0), new Velocity(5, 5));

        using NativeQueryView view = world.CreateQuery().With<Position>().Build().CreateNativeView<Position, Velocity>();
        Assert.That(view.ArchetypeCount, Is.EqualTo(2));
        int withVelocity = 0;
        for (int a = 0; a < view.ArchetypeCount; a++)
        {
            NativeArchetypeView archetype = view.GetArchetype(a);
            Assert.That(archetype.Has(0), Is.True);
            if (archetype.Has(1))
            {
                withVelocity++;
                Assert.That(archetype.GetComponents<Velocity>(1) != null, Is.True);
            }
            else
            {
                Assert.That(archetype.GetComponents<Velocity>(1) == null, Is.True);
            }
        }
        Assert.That(withVelocity, Is.EqualTo(1));

        var move = new Move { Scale = 1 };
        view.ForEach<Move, Position, Velocity>(ref move);
        Assert.That(still.Get<Position>().X, Is.EqualTo(1f));
        Assert.That(moving.Get<Position>().X, Is.EqualTo(7f));
    }

    [Test]
    public void View_GetComponentsByIdAndSizeChecks()
    {
        using World world = new();
        world.Create(new Position(3, 4), new Health(9), new Label("managed"));
        using NativeQueryView view = world.CreateQuery().With<Position>().Build().CreateNativeView<Position>();
        NativeArchetypeView archetype = view.GetArchetype(0);

        Assert.That(archetype.GetComponents<Health>(Component<Health>.ID)[0].Value, Is.EqualTo(9));
        Assert.That(archetype.GetComponents<Velocity>(Component<Velocity>.ID) == null, Is.True);
        // a column of a type with references is never handed out
        Assert.That(archetype.GetComponents<byte>(Component<Label>.ID) == null, Is.True);
        Assert.Throws<InvalidOperationException>(() => view.GetArchetype(0).GetComponents<Health>(0));
        Assert.Throws<IndexOutOfRangeException>(() => view.GetArchetype(0).GetComponents<Position>(1));
        Assert.Throws<InvalidOperationException>(() => view.GetArchetype(0).GetComponents<long>(Component<Health>.ID));
    }

    [Test]
    public void View_RejectsManagedSparseAndSparseRules()
    {
        using World world = new();
        world.Create(new Position(0, 0), new Label("a"));
        Query query = world.CreateQuery().With<Position>().Build();

        Assert.Throws<ArgumentException>(() => query.CreateNativeView([Component<Label>.ID]).Dispose());
        Assert.Throws<ArgumentException>(() => query.CreateNativeView<Marker>().Dispose());
        Assert.Throws<ArgumentException>(() => query.CreateNativeView(ReadOnlySpan<ComponentID>.Empty).Dispose());
        Assert.Throws<ArgumentOutOfRangeException>(() => query.CreateNativeView<Position>(0).Dispose());

        Query sparse = world.CreateQuery().With<Position>().With<Marker>().Build();
        Assert.Throws<NotSupportedException>(() => sparse.CreateNativeView<Position>().Dispose());
    }

    [Test]
    public void View_ExcludesDisabledArchetypesLikeTheQuery()
    {
        using World world = new();
        world.Create(new Health(1));
        world.Create(new Health(2)).Tag(typeof(Disable));

        using NativeQueryView enabled = world.CreateQuery().With<Health>().Build().CreateNativeView<Health>();
        Assert.That(enabled.RowCount, Is.EqualTo(1));

        using NativeQueryView all = world.CreateQuery([Rule.IncludeDisabledRule, Rule.HasComponent(Component<Health>.ID)]).CreateNativeView<Health>();
        Assert.That(all.RowCount, Is.EqualTo(2));
    }

    [Test]
    public void View_EmptyQuery()
    {
        using World world = new();
        using NativeQueryView view = world.CreateQuery().With<Velocity>().Without<Position>().Build().CreateNativeView<Velocity>();
        Assert.That(view.IsCreated, Is.True);
        Assert.That(view.ArchetypeCount, Is.EqualTo(0));
        Assert.That(view.BatchCount, Is.EqualTo(0));
        Assert.That(view.IsValid(), Is.True);
        var move = new SumRows();
        view.RunArchetypes(ref move);
        Assert.That(move.Archetypes, Is.Zero);
    }

    [Test]
    public void View_DefaultIsNotCreatedAndDisposeIsIdempotent()
    {
        NativeQueryView view = default;
        Assert.That(view.IsCreated, Is.False);
        Assert.That(view.IsValid(), Is.False);
        view.Dispose();
        Assert.That(sizeof(NativeQueryView), Is.LessThanOrEqualTo(80));
    }

    [Test]
    public void Lookup_ReadsAndWritesByEntity()
    {
        using World world = new();
        var entities = new List<Entity>();
        for (int i = 0; i < 64; i++)
            entities.Add(i % 2 == 0 ? world.Create(new Health(i)) : world.Create(new Health(i), new Position(i, i)));
        Entity dead = world.Create(new Health(-1));
        dead.Delete();
        using World other = new();
        Entity foreign = other.Create(new Health(1000));

        using NativeEntityLookup lookup = world.CreateNativeEntityLookup();
        NativeComponentLookup<Health> health = lookup.GetComponentLookup<Health>();
        NativeComponentLookup<Position> position = lookup.GetComponentLookup<Position>();

        for (int i = 0; i < entities.Count; i++)
        {
            Entity e = entities[i];
            Assert.That(lookup.Exists(e), Is.True);
            Assert.That(health.TryGetComponent(e, out Health h), Is.True);
            Assert.That(h.Value, Is.EqualTo(i));
            Assert.That(position.HasComponent(e), Is.EqualTo(i % 2 == 1));
            health[e].Value += 100;
        }

        for (int i = 0; i < entities.Count; i++)
            Assert.That(entities[i].Get<Health>().Value, Is.EqualTo(i + 100));

        Assert.That(lookup.Exists(dead), Is.False);
        Assert.That(health.HasComponent(dead), Is.False);
        Assert.That(lookup.Exists(foreign), Is.False);
        Assert.That(health.GetPointer(foreign) == null, Is.True);
        Assert.That(health.GetPointer(default) == null, Is.True);
        Assert.Throws<InvalidOperationException>(() => position[entities[0]].X = 1);
        Assert.That(lookup.IsValid(), Is.True);
    }

    [Test]
    public void Lookup_ReadsLiveTableAcrossStructuralChanges()
    {
        using World world = new();
        Entity a = world.Create(new Health(1));
        using NativeEntityLookup lookup = world.CreateNativeEntityLookup();
        NativeComponentLookup<Health> health = lookup.GetComponentLookup<Health>();
        NativeComponentLookup<Position> position = lookup.GetComponentLookup<Position>();
        Assert.That(lookup.IsValid(), Is.True);
        Assert.That(position.HasComponent(a), Is.False);

        // archetype move: the lookup follows the entity to its new row
        a.Add(new Position(3, 4));
        Assert.That(lookup.IsValid(), Is.True);
        Assert.That(position[a].X, Is.EqualTo(3));
        Assert.That(health[a].Value, Is.EqualTo(1));

        // entities created after the lookup, enough to grow the entity table by several pages
        var later = new List<Entity>();
        for (int i = 0; i < 20_000; i++)
            later.Add(world.Create(new Health(i)));
        for (int i = 0; i < later.Count; i += 997)
            Assert.That(health[later[i]].Value, Is.EqualTo(i));

        // a deleted entity and a recycled id with a new version
        a.Delete();
        Assert.That(lookup.Exists(a), Is.False);
        Entity recycled = world.Create(new Health(77));
        Assert.That(recycled.EntityID, Is.EqualTo(a.EntityID));
        Assert.That(health.HasComponent(a), Is.False);
        Assert.That(health[recycled].Value, Is.EqualTo(77));
    }

    [Test]
    public void Lookup_SeesDeferredCreationsAndResolution()
    {
        using World world = new();
        Entity seed = world.Create(new Health(5));
        using NativeEntityLookup lookup = world.CreateNativeEntityLookup();
        NativeComponentLookup<Health> health = lookup.GetComponentLookup<Health>();
        Entity deferred = default;
        Entity deferredOther = default;
        world.Query<Health>().Delegate((ref Health _) =>
        {
            // one row that spills into the deferred creation buffer, one in a brand new archetype
            deferred = world.Create(new Health(9));
            deferredOther = world.Create(new Health(10), new Position(1, 2));
            Assert.That(health[deferred].Value, Is.EqualTo(9));
            Assert.That(health[deferredOther].Value, Is.EqualTo(10));
        });
        Assert.That(health[deferred].Value, Is.EqualTo(9));
        Assert.That(health[deferredOther].Value, Is.EqualTo(10));
        Assert.That(lookup.GetComponentLookup<Position>()[deferredOther].Y, Is.EqualTo(2));
        Assert.That(health[seed].Value, Is.EqualTo(5));
    }

    [Test]
    public void Lookup_IsInvalidAfterWorldDispose()
    {
        World world = new();
        Entity e = world.Create(new Health(1));
        NativeEntityLookup lookup = world.CreateNativeEntityLookup();
        NativeComponentLookup<Health> health = lookup.GetComponentLookup<Health>();
        Assert.That(lookup.IsValid(), Is.True);
        world.Dispose();
        Assert.That(lookup.IsValid(), Is.False);
        Assert.That(lookup.Exists(e), Is.False);
        Assert.That(health.GetPointer(e) == null, Is.True);
        lookup.Dispose();
        Assert.That(lookup.IsCreated, Is.False);
    }

    [Test]
    public void Lookup_RejectsSparseAndDisposedWorld()
    {
        World world = new();
        using (NativeEntityLookup lookup = world.CreateNativeEntityLookup())
            Assert.Throws<ArgumentException>(() => lookup.GetComponentLookup<Marker>());
        Assert.Throws<InvalidOperationException>(() => default(NativeEntityLookup).GetComponentLookup<Health>());
        world.Dispose();
        Assert.Throws<ObjectDisposedException>(() => world.CreateNativeEntityLookup());
    }
}
