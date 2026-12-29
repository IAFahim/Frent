using System.Runtime.InteropServices;

namespace Frent.Native.Tests;

public struct ChunkBounds { public float Min, Max; public ChunkBounds(float min, float max) { Min = min; Max = max; } }
public struct ChunkTick { public int Value; public ChunkTick(int v) => Value = v; }
public struct ChunkSum { public long Sum; public int Rows; }
public struct ChunkEmpty { }
public unsafe struct BigChunkData { public fixed int Data[256]; } // 1 KiB
public unsafe struct HugeChunkData { public fixed byte Data[16 * 1024]; }
public unsafe struct HalfChunkDataA { public fixed byte Data[8 * 1024]; }
public unsafe struct HalfChunkDataB { public fixed byte Data[8 * 1024]; }
public struct Aligned64Chunk { public long A, B; }

public unsafe class ChunkComponentTests : WorldTest
{
    static ComponentType Tick => ChunkComponentType<ChunkTick>.Value;
    static ComponentType Bounds => ChunkComponentType<ChunkBounds>.Value;
    static ComponentType P => ComponentType<Position>.Value;
    static ComponentType H => ComponentType<Health>.Value;

    Archetype PosTick() => World.GetOrCreateArchetype(P, Tick);

    static int TickOfChunk(ChunkView c) => c.GetChunkComponent<ChunkTick>(Tick).Value;

    Entity[] Create(Archetype a, int count)
    {
        var es = new Entity[count];
        World.CreateEntities(a, es);
        return es;
    }

    /// <summary>Creates entities with Health = i so that rows can be identified after moves.</summary>
    Entity[] CreateNumbered(Archetype a, int count)
    {
        var es = Create(a, count);
        for (int i = 0; i < count; i++) World.SetComponent(es[i], new Health(i));
        return es;
    }

    // ------------------------------------------------------------------ registration and layout

    [Test]
    public void RegistrationAndLayout()
    {
        Assert.That(Tick.Kind, Is.EqualTo(ComponentKind.Chunk));
        Assert.That(Tick.IsChunkComponent && Tick.IsTag, Is.True);
        Assert.That((Tick.Size, Tick.ElementSize), Is.EqualTo((0, 4)));
        Assert.That(Tick, Is.Not.EqualTo(ComponentType<ChunkTick>.Value));

        var plain = World.GetOrCreateArchetype(P);
        var withTick = PosTick();
        Assert.That(withTick.ComponentCount, Is.EqualTo(2));
        // the value region costs chunk space but no per-row space
        Assert.That(withTick.ChunkCapacity, Is.LessThanOrEqualTo(plain.ChunkCapacity));
        Assert.That(plain.ChunkCapacity - withTick.ChunkCapacity, Is.LessThanOrEqualTo(2));

        var e = World.CreateEntity(withTick);
        var ch = withTick.GetChunk(0);
        byte* value = (byte*)ch.GetChunkComponentPtr<ChunkTick>(Tick);
        Assert.That((long)value % 16, Is.EqualTo(0));
        Assert.That((nint)World.GetChunkComponentPtr(e, Tick), Is.EqualTo((nint)value));
        // the value sits between the version slots and the entity column
        Assert.That(value > (byte*)ch._chunk + ChunkHeader.VersionsOffset && value < (byte*)ch.Entities.Indices, Is.True);
        Assert.That(ch.HasChunkComponent(Tick) && !ch.HasChunkComponent(Bounds), Is.True);
        Assert.That(ch.GetChunkComponentPtr<ChunkBounds>(Bounds) == null, Is.True);
    }

    // ------------------------------------------------------------------ per entity

    [Test]
    public void AddSetGetRemoveOnOneEntity()
    {
        var e = World.CreateEntity(new Position(1, 2, 3));
        Assert.That(World.HasChunkComponent<ChunkTick>(e), Is.False);
        Assert.That(World.TryGetChunkComponent<ChunkTick>(e, out _), Is.False);
        Assert.Throws<InvalidOperationException>(() => World.GetChunkComponent<ChunkTick>(e));
        Assert.Throws<InvalidOperationException>(() => World.SetChunkComponent(e, new ChunkTick(1)));

        World.AddChunkComponent<ChunkTick>(e);
        Assert.That(World.HasChunkComponent<ChunkTick>(e) && World.HasChunkComponent(e, Tick), Is.True);
        Assert.That(World.HasComponent<ChunkTick>(e), Is.False, "the per-entity registration of the struct is a different type");
        Assert.That(World.GetChunkComponent<ChunkTick>(e).Value, Is.EqualTo(0), "a new chunk starts at default");
        Assert.That(World.GetComponent<Position>(e).Y, Is.EqualTo(2));

        World.SetChunkComponent(e, new ChunkTick(42));
        Assert.That(World.GetChunkComponent<ChunkTick>(e).Value, Is.EqualTo(42));
        World.GetChunkComponent<ChunkTick>(e).Value++;
        Assert.That(World.TryGetChunkComponent<ChunkTick>(e, out var t) && t.Value == 43, Is.True);

        // adding again with a value only writes it
        World.AddChunkComponent(e, new ChunkTick(7));
        Assert.That(World.GetChunkComponent<ChunkTick>(e).Value, Is.EqualTo(7));
        World.AddChunkComponent<ChunkTick>(e); // present, no value: keeps it
        Assert.That(World.GetChunkComponent<ChunkTick>(e).Value, Is.EqualTo(7));

        World.RemoveChunkComponent<ChunkTick>(e);
        Assert.That(World.HasChunkComponent<ChunkTick>(e), Is.False);
        Assert.That(World.GetComponent<Position>(e).Z, Is.EqualTo(3));
        World.RemoveChunkComponent<ChunkTick>(e); // absent: no-op
    }

    [Test]
    public void ValueIsSharedByTheChunk()
    {
        var a = PosTick();
        var es = Create(a, a.ChunkCapacity + 5); // two chunks
        Assert.That(a.ChunkCount, Is.EqualTo(2));
        World.SetChunkComponent(es[0], new ChunkTick(1));
        World.SetChunkComponent(es[^1], new ChunkTick(2));
        for (int i = 0; i < es.Length; i++)
            Assert.That(World.GetChunkComponent<ChunkTick>(es[i]).Value, Is.EqualTo(i < a.ChunkCapacity ? 1 : 2));
        Assert.That(TickOfChunk(a.GetChunk(0)), Is.EqualTo(1));
        Assert.That(TickOfChunk(a.GetChunk(1)), Is.EqualTo(2));

        // a new entity lands in the partial chunk and sees its value
        var late = World.CreateEntity(a);
        Assert.That(World.GetChunkComponent<ChunkTick>(late).Value, Is.EqualTo(2));
    }

    [Test]
    public void AddWithValueOverwritesTheDestinationChunk()
    {
        var a = World.GetOrCreateArchetype(P, Tick);
        var resident = World.CreateEntity(a);
        World.SetChunkComponent(resident, new ChunkTick(5));

        var mover = World.CreateEntity(new Position(4, 5, 6));
        World.AddChunkComponent(mover, new ChunkTick(9));
        Assert.That(World.GetArchetype(mover), Is.EqualTo(a));
        Assert.That(a.ChunkCount, Is.EqualTo(1));
        Assert.That(World.GetChunkComponent<ChunkTick>(resident).Value, Is.EqualTo(9), "same chunk, same value");

        var other = World.CreateEntity(new Position());
        World.AddChunkComponent<ChunkTick>(other);
        Assert.That(World.GetChunkComponent<ChunkTick>(other).Value, Is.EqualTo(9), "no value: sees the chunk's value");
    }

    [Test]
    public void UntypedAddMatchesTypedAdd()
    {
        var e = World.CreateEntity(new Position());
        var v = new ChunkTick(31);
        World.AddComponent(e, Tick, &v);
        Assert.That(World.GetChunkComponent<ChunkTick>(e).Value, Is.EqualTo(31));
        World.AddComponent(e, Tick, null); // present: keeps
        Assert.That(World.GetChunkComponent<ChunkTick>(e).Value, Is.EqualTo(31));
        var w = new ChunkTick(32);
        World.AddComponent(e, Tick, &w); // present: writes
        Assert.That(World.GetChunkComponent<ChunkTick>(e).Value, Is.EqualTo(32));
        World.RemoveComponent(e, Tick);
        Assert.That(World.HasChunkComponent<ChunkTick>(e), Is.False);

        var x = new ChunkTick(33);
        World.AddChunkComponent(e, Tick, &x);
        Assert.That(*(ChunkTick*)World.GetChunkComponentPtr(e, Tick), Is.EqualTo(new ChunkTick(33)));
        World.RemoveChunkComponent(e, Tick);
        World.AddChunkComponent(e, Tick); // the two-argument overload is the untyped add, not AddChunkComponent<ComponentType>
        Assert.That(World.HasChunkComponent<ChunkTick>(e), Is.True);
        Assert.That(World.HasChunkComponent<ComponentType>(e), Is.False);
        World.RemoveChunkComponent(e, Tick);
        Assert.Throws<ArgumentException>(() => World.AddChunkComponent(e, H));
        Assert.Throws<ArgumentException>(() => World.RemoveChunkComponent(e, H));
    }

    [Test]
    public void ExplicitTypeOverloads()
    {
        var e = World.CreateEntity(PosTick());
        World.SetChunkComponent(e, Tick, new ChunkTick(3));
        Assert.That(World.GetChunkComponent<ChunkTick>(e, Tick).Value, Is.EqualTo(3));
        World.GetChunkComponent<ChunkTick>(e, Tick).Value = 4;
        Assert.That(World.GetChunkComponent<ChunkTick>(e).Value, Is.EqualTo(4));
        World.DestroyEntity(e);
        Assert.That(World.GetChunkComponentPtr(e, Tick) == null, Is.True);
        Assert.That(World.HasChunkComponent(e, Tick), Is.False);
    }

    // ------------------------------------------------------------------ interactions with row moves

    [Test]
    public void SwapBackOnDestroyKeepsValuesWithChunks()
    {
        var a = World.GetOrCreateArchetype(P, H, Tick);
        int cap = a.ChunkCapacity;
        var es = CreateNumbered(a, cap + 3);
        a.GetChunk(0).SetChunkComponent(Tick, new ChunkTick(100));
        a.GetChunk(1).SetChunkComponent(Tick, new ChunkTick(200));

        // destroying a row of chunk 0 moves the archetype's last row (from chunk 1) into it
        Entity last = es[^1];
        World.DestroyEntity(es[3]);
        Assert.That(World.GetChunkComponent<ChunkTick>(last).Value, Is.EqualTo(100), "the moved row sees its new chunk's value");
        Assert.That(World.GetComponent<Health>(last).Value, Is.EqualTo(cap + 2));
        Assert.That(TickOfChunk(a.GetChunk(0)), Is.EqualTo(100));
        Assert.That(TickOfChunk(a.GetChunk(1)), Is.EqualTo(200));

        // empty the second chunk: it goes to the pool, chunk 0 keeps its value
        World.DestroyEntity(es[cap]);
        World.DestroyEntity(es[cap + 1]);
        Assert.That(a.ChunkCount, Is.EqualTo(1));
        Assert.That(TickOfChunk(a.GetChunk(0)), Is.EqualTo(100));
        for (int i = 0; i < cap; i++)
            if (i != 3) Assert.That(World.GetChunkComponent<ChunkTick>(es[i]).Value, Is.EqualTo(100));
    }

    [Test]
    public void NewChunksAreZeroedIncludingPooledChunks()
    {
        var a = World.GetOrCreateArchetype(P, Bounds, Tick);
        var es = Create(a, a.ChunkCapacity * 2);
        for (int c = 0; c < a.ChunkCount; c++)
        {
            a.GetChunk(c).SetChunkComponent(Tick, new ChunkTick(-1));
            a.GetChunk(c).SetChunkComponent(Bounds, new ChunkBounds(float.NaN, 123));
        }
        World.DestroyEntities(World.Query().With(Tick).Build());
        Assert.That(World.FreeChunkCount, Is.GreaterThanOrEqualTo(2));

        // the same archetype reuses the pooled chunk (stale bytes) and must see defaults
        var e = World.CreateEntity(a);
        Assert.That(World.GetChunkComponent<ChunkTick>(e).Value, Is.EqualTo(0));
        Assert.That(World.GetChunkComponent<ChunkBounds>(e).Max, Is.EqualTo(0));
        // so does another archetype whose value region overlaps
        var b = World.GetOrCreateArchetype(Tick);
        var f = World.CreateEntity(b);
        Assert.That(World.GetChunkComponent<ChunkTick>(f).Value, Is.EqualTo(0));
        // and bulk creation
        var more = Create(a, a.ChunkCapacity + 1);
        Assert.That(World.GetChunkComponent<ChunkTick>(more[^1]).Value, Is.EqualTo(0));
    }

    [Test]
    public void MovedEntitySeesItsDestinationChunk()
    {
        var src = World.GetOrCreateArchetype(P, Tick);
        var dst = World.GetOrCreateArchetype(P, H, Tick);
        var s = World.CreateEntity(src);
        World.SetChunkComponent(s, new ChunkTick(5));

        // destination has a partial chunk: the entity joins it and sees its value
        var resident = World.CreateEntity(dst);
        World.SetChunkComponent(resident, new ChunkTick(7));
        World.AddComponent(s, new Health(1));
        Assert.That(World.GetArchetype(s), Is.EqualTo(dst));
        Assert.That(World.GetChunkComponent<ChunkTick>(s).Value, Is.EqualTo(7));
        Assert.That(dst.ChunkCount, Is.EqualTo(1));

        // destination has no room: a new chunk opened by the move keeps the source chunk's value
        var s2 = World.CreateEntity(src);
        World.SetChunkComponent(s2, new ChunkTick(11));
        World.DestroyEntity(resident);
        World.DestroyEntity(s);
        Assert.That(dst.ChunkCount, Is.EqualTo(0));
        World.AddComponent(s2, new Health(2));
        Assert.That(World.GetChunkComponent<ChunkTick>(s2).Value, Is.EqualTo(11));

        // a chunk component the source lacks starts at default even when the source had others
        var t = World.CreateEntity(src);
        World.SetChunkComponent(t, new ChunkTick(13));
        World.AddChunkComponent<ChunkBounds>(t);
        Assert.That(World.GetChunkComponent<ChunkBounds>(t).Max, Is.EqualTo(0));
        Assert.That(World.GetChunkComponent<ChunkTick>(t).Value, Is.EqualTo(13));

        // tag add on one entity (row copy into a new chunk) keeps the value the same way
        World.AddComponent<TagA>(t);
        Assert.That(World.GetChunkComponent<ChunkTick>(t).Value, Is.EqualTo(13));
        World.RemoveComponent<TagA>(t);
        Assert.That(World.GetChunkComponent<ChunkTick>(t).Value, Is.EqualTo(13));
    }

    [Test]
    public void BulkTagAddRelabelsAndKeepsValues()
    {
        var a = World.GetOrCreateArchetype(P, H, Tick);
        int cap = a.ChunkCapacity;
        var es = CreateNumbered(a, cap * 3 - 4);
        for (int c = 0; c < 3; c++) a.GetChunk(c).SetChunkComponent(Tick, new ChunkTick(10 + c));

        World.AddComponent<TagA>(World.Query().With(Tick).Build());
        var tagged = World.GetArchetype(es[0]);
        Assert.That(tagged.Has(ComponentType<TagA>.Value), Is.True);
        Assert.That(tagged.ChunkCount, Is.EqualTo(3));
        for (int i = 0; i < es.Length; i++)
            Assert.That(World.GetChunkComponent<ChunkTick>(es[i]).Value, Is.EqualTo(10 + i / cap), "relabel keeps every row in its chunk");

        // and back again
        World.RemoveComponent<TagA>(World.Query().With(Tick).Build());
        for (int i = 0; i < es.Length; i += 7)
            Assert.That(World.GetChunkComponent<ChunkTick>(es[i]).Value, Is.EqualTo(10 + i / cap));
    }

    [Test]
    public void BulkDifferentLayoutMoveInheritsFromTheOpeningChunk()
    {
        var a = World.GetOrCreateArchetype(P, H, Tick, Bounds);
        int cap = a.ChunkCapacity;
        var es = CreateNumbered(a, cap * 3 - 1);
        for (int c = 0; c < 3; c++)
        {
            a.GetChunk(c).SetChunkComponent(Tick, new ChunkTick(1 + c));
            a.GetChunk(c).SetChunkComponent(Bounds, new ChunkBounds(c, 10 + c));
        }
        var before = es.Select(e => World.GetChunkComponent<ChunkTick>(e).Value).ToArray();

        World.AddComponent(World.Query().With(Tick).Build(), new Velocity(1, 1, 1)); // different layout: rows move in runs
        var dst = World.GetArchetype(es[0]);
        Assert.That(dst.Has(ComponentType<Velocity>.Value), Is.True);
        Assert.That(dst.EntityCount, Is.EqualTo(es.Length));
        for (int c = 0; c < dst.ChunkCount; c++)
        {
            var ch = dst.GetChunk(c);
            int firstHealth = World.GetComponent<Health>(ch.Entities[0]).Value;
            Assert.That(TickOfChunk(ch), Is.EqualTo(before[firstHealth]), "a new chunk takes the values of the source chunk whose rows open it");
            Assert.That(ch.GetChunkComponent<ChunkBounds>(Bounds).Max, Is.EqualTo(10 + firstHealth / cap));
        }
        // the first destination chunk lines up with the first source chunk
        Assert.That(World.GetChunkComponent<ChunkTick>(es[0]).Value, Is.EqualTo(1));

        // bulk remove of one chunk component: the other one is inherited the same way
        World.RemoveChunkComponent<ChunkBounds>(World.Query().With(Tick).Build());
        var dst2 = World.GetArchetype(es[0]);
        Assert.That(dst2.Has(Bounds), Is.False);
        for (int c = 0; c < dst2.ChunkCount; c++)
        {
            var ch = dst2.GetChunk(c);
            int firstHealth = World.GetComponent<Health>(ch.Entities[0]).Value;
            Assert.That(TickOfChunk(ch), Is.EqualTo(World.GetChunkComponent<ChunkTick>(ch.Entities[0]).Value));
            Assert.That(TickOfChunk(ch), Is.AnyOf(1, 2, 3));
            _ = firstHealth;
        }
        Assert.That(World.GetChunkComponent<ChunkTick>(es[0]).Value, Is.EqualTo(1));
        for (int i = 0; i < es.Length; i++) Assert.That(World.GetComponent<Health>(es[i]).Value, Is.EqualTo(i));
    }

    [Test]
    public void BulkAddWithValueWritesEveryReceivingChunk()
    {
        var withTick = World.GetOrCreateArchetype(P, Tick);
        var plain = World.GetOrCreateArchetype(P);
        var other = World.GetOrCreateArchetype(H); // not matched

        // the destination already has a partial chunk whose resident the query does not match
        var resident = World.CreateEntity(withTick);
        World.SetChunkComponent(resident, new ChunkTick(-5));
        var full = Create(World.GetOrCreateArchetype(P, Bounds, Tick), 2); // matched only by the second query
        World.SetChunkComponent(full[0], new ChunkTick(-6));
        var plainEs = Create(plain, withTick.ChunkCapacity + 10);
        var unmatched = World.CreateEntity(other);

        World.AddChunkComponent(World.Query().With(P).WithoutChunkComponent<ChunkTick>().Build(), new ChunkTick(77));
        foreach (var e in plainEs) Assert.That(World.GetChunkComponent<ChunkTick>(e).Value, Is.EqualTo(77));
        Assert.That(World.GetArchetype(plainEs[0]), Is.EqualTo(withTick));
        Assert.That(withTick.ChunkCount, Is.EqualTo(2));
        Assert.That(World.GetChunkComponent<ChunkTick>(resident).Value, Is.EqualTo(77), "the receiving partial chunk is shared with the resident");
        Assert.That(World.GetChunkComponent<ChunkTick>(full[1]).Value, Is.EqualTo(-6), "chunks that received nothing keep their value");
        Assert.That(World.HasChunkComponent<ChunkTick>(unmatched), Is.False);

        // archetypes that already have it get the value in every chunk
        World.AddChunkComponent(World.Query().With(Bounds).Build(), new ChunkTick(78));
        Assert.That(World.GetChunkComponent<ChunkTick>(full[1]).Value, Is.EqualTo(78));
        Assert.That(World.GetChunkComponent<ChunkTick>(resident).Value, Is.EqualTo(77));

        // without a value: an existing partial chunk keeps its value, new chunks start at default
        var p2 = World.GetOrCreateArchetype(P, ComponentType<TagC>.Value);
        var dst2 = World.GetOrCreateArchetype(P, ComponentType<TagC>.Value, Tick);
        var r2 = World.CreateEntity(dst2);
        World.SetChunkComponent(r2, new ChunkTick(8));
        var movers = Create(p2, dst2.ChunkCapacity + 1);
        World.AddChunkComponent<ChunkTick>(World.Query().With<TagC>().Without(Tick).Build());
        Assert.That(dst2.ChunkCount, Is.EqualTo(2));
        Assert.That(World.GetChunkComponent<ChunkTick>(movers[0]).Value, Is.EqualTo(8));
        Assert.That(World.GetChunkComponent<ChunkTick>(movers[^1]).Value, Is.EqualTo(0));

        // untyped bulk add behaves the same: value => receiving chunks, null => keep
        var v = new ChunkTick(9);
        World.AddComponent(World.Query().With<TagC>().Build(), Tick, &v);
        Assert.That(World.GetChunkComponent<ChunkTick>(movers[0]).Value, Is.EqualTo(9));
        Assert.That(World.GetChunkComponent<ChunkTick>(movers[^1]).Value, Is.EqualTo(9));
        World.AddComponent(World.Query().With<TagC>().Build(), Tick, null);
        Assert.That(World.GetChunkComponent<ChunkTick>(movers[^1]).Value, Is.EqualTo(9));
        World.RemoveChunkComponent(World.Query().With<TagC>().Build(), Tick);
        Assert.That(World.HasChunkComponent<ChunkTick>(movers[0]), Is.False);
        World.AddChunkComponent(World.Query().With<TagC>().Build(), Tick);
        Assert.That(World.GetChunkComponent<ChunkTick>(movers[0]).Value, Is.EqualTo(0));
    }

    [Test]
    public void BulkSetWritesEveryMatchingChunk()
    {
        var a = World.GetOrCreateArchetype(P, Tick);
        var b = World.GetOrCreateArchetype(P, H, Tick);
        var c = World.GetOrCreateArchetype(P);
        var ea = Create(a, a.ChunkCapacity * 2 + 1);
        var eb = Create(b, 5);
        var ec = Create(c, 5);
        World.IncrementVersion();
        uint since = World.GlobalVersion - 1;
        World.SetChunkComponent(World.Query().With(P).Build(), new ChunkTick(4)); // c is skipped
        foreach (var e in ea.Concat(eb)) Assert.That(World.GetChunkComponent<ChunkTick>(e).Value, Is.EqualTo(4));
        Assert.That(World.HasChunkComponent<ChunkTick>(ec[0]), Is.False);
        for (int i = 0; i < a.ChunkCount; i++) Assert.That(a.GetChunk(i).DidChange(Tick, since), Is.True);
        Assert.That(c.GetChunk(0).DidChange(P, since), Is.False);

        var v = new ChunkTick(6);
        World.SetChunkComponent(World.Query().WithChunkComponent<ChunkTick>().Build(), Tick, &v);
        Assert.That(World.GetChunkComponent<ChunkTick>(eb[2]).Value, Is.EqualTo(6));
        var pq = World.Query().With(P).Build();
        Assert.Throws<ArgumentException>(() => World.SetChunkComponent(pq, H, null));
    }

    // ------------------------------------------------------------------ large and aligned values

    [Test]
    public void LargeAndAlignedValues()
    {
        var big = ChunkComponentType<BigChunkData>.Value;
        Assert.That(big.ElementSize, Is.EqualTo(1024));
        var a = World.GetOrCreateArchetype(P, big);
        Assert.That(a.ChunkCapacity, Is.LessThan(World.GetOrCreateArchetype(P).ChunkCapacity));
        var es = CreateNumbered(World.GetOrCreateArchetype(P, H, big), 1);
        var e = es[0];
        ref var data = ref World.GetChunkComponent<BigChunkData>(e);
        data.Data[0] = 1;
        data.Data[255] = 255;
        World.AddComponent(e, new Velocity(1, 2, 3)); // new chunk inherits all 1024 bytes
        Assert.That(World.GetChunkComponent<BigChunkData>(e).Data[255], Is.EqualTo(255));
        Assert.That(World.GetChunkComponent<BigChunkData>(e).Data[0], Is.EqualTo(1));
        var value = new BigChunkData();
        value.Data[128] = 128;
        World.SetChunkComponent(e, value);
        Assert.That(World.GetChunkComponent<BigChunkData>(e).Data[255], Is.EqualTo(0));
        Assert.That(World.GetChunkComponent<BigChunkData>(e).Data[128], Is.EqualTo(128));
        Assert.That(World.GetComponent<Velocity>(e).Z, Is.EqualTo(3));

        // a 64-byte aligned chunk component (forced alignment on the registered index)
        var reg = ChunkComponentType<Aligned64Chunk>.Value;
        var al = new ComponentType(reg.TypeIndex, 0, 64, reg.Info);
        var arch = World.GetOrCreateArchetype(P, Tick, al);
        var x = World.CreateEntity(arch);
        byte* pa = (byte*)World.GetChunkComponentPtr(x, al);
        Assert.That((long)pa % 64, Is.EqualTo(0));
        Assert.That((long)World.GetChunkComponentPtr(x, Tick) % 16, Is.EqualTo(0));
        World.SetChunkComponent(x, new Aligned64Chunk { A = 1, B = 2 });
        World.SetChunkComponent(x, new ChunkTick(3));
        Assert.That(World.GetChunkComponent<Aligned64Chunk>(x).B, Is.EqualTo(2));
        Assert.That(World.GetChunkComponent<ChunkTick>(x).Value, Is.EqualTo(3));

        // an empty chunk component is a valid (value-less) type
        World.AddChunkComponent<ChunkEmpty>(x);
        Assert.That(World.HasChunkComponent<ChunkEmpty>(x), Is.True);
        Assert.That(World.GetChunkComponent<ChunkTick>(x).Value, Is.EqualTo(3), "inherited on the move");
    }

    [Test]
    public void ValuesThatDoNotFitThrow()
    {
        // a value larger than half a chunk is refused when the type is registered
        var ex = Assert.Catch<Exception>(() => _ = ChunkComponentType<HugeChunkData>.Value);
        Assert.That(ex is TypeInitializationException ? ex.InnerException : ex, Is.InstanceOf<ArgumentException>());
        // values that pass registration but do not fit together are refused when the archetype is created
        var a = ChunkComponentType<HalfChunkDataA>.Value;
        var b = ChunkComponentType<HalfChunkDataB>.Value;
        int before = World.ArchetypeCount;
        Assert.That(World.GetOrCreateArchetype(P, a).ChunkCapacity, Is.GreaterThan(0));
        Assert.Throws<ArgumentException>(() => World.GetOrCreateArchetype(P, a, b));
        Assert.That(World.ArchetypeCount, Is.EqualTo(before + 1), "nothing half-created");
    }

    // ------------------------------------------------------------------ buffers + chunk components

    [Test]
    public void BuffersAndChunkComponentsTogether()
    {
        var buf = ComponentType<Elem>.Value;
        var a = World.GetOrCreateArchetype(P, H, buf, Tick);
        var es = CreateNumbered(a, a.ChunkCapacity + 4);
        a.GetChunk(0).SetChunkComponent(Tick, new ChunkTick(1));
        a.GetChunk(1).SetChunkComponent(Tick, new ChunkTick(2));
        for (int i = 0; i < es.Length; i++)
        {
            var b = World.GetBuffer<Elem>(es[i]);
            for (int k = 0; k < (i % 3 == 0 ? 10 : 2); k++) b.Add(new Elem(i * 100 + k)); // some on the heap
        }

        World.DestroyEntity(es[0]); // swap-back of a heap buffer
        Assert.That(World.GetChunkComponent<ChunkTick>(es[^1]).Value, Is.EqualTo(1));
        Assert.That(World.GetBuffer<Elem>(es[^1])[0].V, Is.EqualTo((es.Length - 1) * 100));

        World.AddComponent(es[3], new Velocity()); // single move into a new chunk
        Assert.That(World.GetChunkComponent<ChunkTick>(es[3]).Value, Is.EqualTo(1));
        Assert.That(World.GetBuffer<Elem>(es[3]).Length, Is.EqualTo(10));

        World.RemoveComponent<Elem>(World.Query().With(Tick).Build()); // bulk, frees blocks, keeps chunk values
        Assert.That(World.HasBuffer<Elem>(es[3]), Is.False);
        Assert.That(World.GetChunkComponent<ChunkTick>(es[1]).Value, Is.AnyOf(1, 2));
        World.AddComponent(World.Query().With(Tick).Build(), ComponentType<Elem>.Value, null);
        Elem* twenty = stackalloc Elem[20];
        World.GetBuffer<Elem>(es[6]).AddRange(twenty, 20);
        World.RemoveChunkComponent<ChunkTick>(World.Query().With(Tick).Build());
        Assert.That(World.GetBuffer<Elem>(es[6]).Length, Is.EqualTo(20));
        // teardown checks that every heap block was freed
    }

    // ------------------------------------------------------------------ change versions

    [Test]
    public void ChangeVersions()
    {
        var a = World.GetOrCreateArchetype(P, Tick);
        var es = Create(a, a.ChunkCapacity + 1);
        World.IncrementVersion();
        World.IncrementVersion();
        uint since = World.GlobalVersion - 1;
        var c0 = a.GetChunk(0);
        var c1 = a.GetChunk(1);
        Assert.That(c0.DidChange(Tick, since) || c1.DidChange(Tick, since), Is.False);

        World.GetChunkComponent<ChunkTick>(es[0]).Value = 1; // ref: no bump
        Assert.That(c0.DidChange(Tick, since), Is.False);
        World.SetChunkComponent(es[0], new ChunkTick(2));
        Assert.That(c0.DidChange(Tick, since), Is.True);
        Assert.That(c0.DidChange(P, since), Is.False, "only the chunk component's column");
        Assert.That(c1.DidChange(Tick, since), Is.False, "only that chunk");

        c1.SetChunkComponent(Tick, new ChunkTick(3));
        Assert.That(c1.DidChange(Tick, since), Is.True);
        Assert.That(c1.GetChangeVersion(Tick), Is.EqualTo(World.GlobalVersion));

        World.IncrementVersion();
        since = World.GlobalVersion - 1;
        World.SetChunkComponent(es[^1], Tick, new ChunkTick(4));
        Assert.That(c1.DidChange(Tick, since) && !c0.DidChange(Tick, since), Is.True);
        World.AddChunkComponent(es[0], new ChunkTick(5)); // present + value: a set
        Assert.That(c0.DidChange(Tick, since), Is.True);
    }

    // ------------------------------------------------------------------ jobs

    struct SumIntoChunk : IChunkJob
    {
        public ComponentType Health, Sum, Tick;
        public void Execute(in ChunkView chunk, int index)
        {
            var h = chunk.GetComponents<Health>(Health);
            long s = 0;
            for (int i = 0; i < chunk.Count; i++) s += h[i].Value;
            int tick = chunk.GetChunkComponent<ChunkTick>(Tick).Value; // read
            chunk.SetChunkComponent(Sum, new ChunkSum { Sum = s + tick, Rows = chunk.Count });
            chunk.GetChunkComponent<ChunkTick>(Tick).Value = index; // write through the ref
            chunk.MarkChanged(Tick, 99);
        }
    }

    [Test]
    public void ScheduleParallelReadsAndWritesChunkValues()
    {
        var sum = ChunkComponentType<ChunkSum>.Value;
        var a = World.GetOrCreateArchetype(P, H, Tick, sum);
        int n = a.ChunkCapacity * 40 + 17;
        var es = CreateNumbered(a, n);
        for (int c = 0; c < a.ChunkCount; c++) a.GetChunk(c).SetChunkComponent(Tick, new ChunkTick(1000));

        var q = World.Query().With(H).WithChunkComponent<ChunkSum>().Build();
        q.ScheduleParallel(new SumIntoChunk { Health = H, Sum = sum, Tick = Tick }, ScheduleOptions.Threads(4, 1));

        long total = 0;
        int rows = 0;
        int chunks = q.UpdateChunkCache();
        Assert.That(chunks, Is.EqualTo(41));
        for (int i = 0; i < chunks; i++)
        {
            var ch = q.GetChunk(i);
            var s = ch.GetChunkComponent<ChunkSum>(sum);
            total += s.Sum - 1000;
            rows += s.Rows;
            Assert.That(ch.GetChunkComponent<ChunkTick>(Tick).Value, Is.EqualTo(i));
            Assert.That(ch.GetChangeVersion(Tick), Is.EqualTo(99u));
        }
        Assert.That(rows, Is.EqualTo(n));
        Assert.That(total, Is.EqualTo((long)n * (n - 1) / 2));
    }

    // ------------------------------------------------------------------ queries

    struct CountTick : IForEach<ChunkTick> { public int Visits; public void Execute(ref ChunkTick t) => Visits++; }
    struct TouchEmpty : IForEach<ChunkEmpty> { public void Execute(ref ChunkEmpty t) { } }

    [Test]
    public void QueriesFilterByChunkComponents()
    {
        Create(World.GetOrCreateArchetype(P, Tick), 3);
        Create(World.GetOrCreateArchetype(P), 5);
        Create(World.GetOrCreateArchetype(P, Bounds), 7);
        Assert.That(World.Query().WithChunkComponent<ChunkTick>().Build().CalculateEntityCount(), Is.EqualTo(3));
        Assert.That(World.Query().With(P).WithoutChunkComponent<ChunkTick>().Build().CalculateEntityCount(), Is.EqualTo(12));
        Assert.That(World.Query().WithAnyChunkComponent<ChunkTick>().WithAnyChunkComponent<ChunkBounds>().Build().CalculateEntityCount(), Is.EqualTo(10));
        Assert.That(World.Query().With<ChunkTick>().Build().CalculateEntityCount(), Is.EqualTo(0), "the per-entity type is distinct");

        // ForEach passes per-entity columns by ref: the per-entity registration of ChunkTick is a different type, so the
        // chunk-component archetypes have no such column and are skipped; a zero-size type still throws
        var q = World.Query().WithChunkComponent<ChunkTick>().Build();
        var job = new CountTick();
        q.ForEach<CountTick, ChunkTick>(ref job);
        Assert.That(job.Visits, Is.EqualTo(0));
        var empty = new TouchEmpty();
        Assert.Throws<InvalidOperationException>(() => q.ForEach<TouchEmpty, ChunkEmpty>(ref empty));
    }

    // ------------------------------------------------------------------ command buffer

    [Test]
    public void CommandBufferAddSetRemove()
    {
        var resident = World.CreateEntity(PosTick());
        World.SetChunkComponent(resident, new ChunkTick(3));
        var a = World.CreateEntity(new Position(1, 0, 0));
        var b = World.CreateEntity(new Position(2, 0, 0));
        var c = World.CreateEntity(PosTick());
        var ecb = World.CreateCommandBuffer();
        try
        {
            ecb.AddChunkComponent<ChunkTick>(a);         // joins the resident's chunk, keeps 3
            ecb.AddComponent(b, new Velocity(7, 7, 7));   // a normal command between chunk payloads
            ecb.AddComponent(b, Tick, new ChunkTick(9));  // explicit type with a value
            ecb.AddComponent(b, new Health(4));
            ecb.Playback(ref World);
            Assert.That(World.GetChunkComponent<ChunkTick>(a).Value, Is.EqualTo(3));
            Assert.That(World.GetComponent<Velocity>(b).Y, Is.EqualTo(7));
            Assert.That(World.GetComponent<Health>(b).Value, Is.EqualTo(4));
            Assert.That(World.GetChunkComponent<ChunkTick>(b).Value, Is.EqualTo(9));
            Assert.That(World.GetChunkComponent<ChunkTick>(resident).Value, Is.EqualTo(3));

            // set writes the entity's chunk (shared with resident, a and c)
            ecb.SetChunkComponent(c, new ChunkTick(21));
            ecb.SetComponent(c, P, new Position(5, 5, 5));
            ecb.Playback(ref World);
            Assert.That(World.GetChunkComponent<ChunkTick>(resident).Value, Is.EqualTo(21));
            Assert.That(World.GetComponent<Position>(c).X, Is.EqualTo(5));

            // set-only buffers with a chunk component skip the fast path and still bump the version
            World.IncrementVersion();
            uint since = World.GlobalVersion - 1;
            ecb.SetComponent(a, Tick, new ChunkTick(22));
            ecb.Playback(ref World);
            Assert.That(World.GetChunkComponent<ChunkTick>(c).Value, Is.EqualTo(22));
            Assert.That(World.GetArchetype(c).GetChunk(0).DidChange(Tick, since), Is.True);

            // add with a value on a present chunk component is a set; remove is structural
            ecb.AddChunkComponent(a, new ChunkTick(23));
            ecb.RemoveChunkComponent<ChunkTick>(b);
            ecb.Playback(ref World);
            Assert.That(World.GetChunkComponent<ChunkTick>(resident).Value, Is.EqualTo(23));
            Assert.That(World.HasChunkComponent<ChunkTick>(b), Is.False);
            Assert.That(World.GetComponent<Health>(b).Value, Is.EqualTo(4));

            // set on a missing chunk component throws at playback
            ecb.SetChunkComponent(b, new ChunkTick(1));
            Assert.Throws<InvalidOperationException>(() => ecb.Playback(ref World));
        }
        finally { ecb.Dispose(); }
    }

    [Test]
    public void CommandBufferDeferredAndParallel()
    {
        var withTick = PosTick();
        var ecb = World.CreateCommandBuffer();
        try
        {
            var d1 = ecb.CreateEntity(World.GetOrCreateArchetype(P));
            ecb.AddChunkComponent(d1, new ChunkTick(50));
            ecb.SetComponent(d1, P, new Position(1, 1, 1));
            var d2 = ecb.CreateEntity(withTick);
            ecb.SetComponent(d2, Tick, new ChunkTick(51)); // same chunk as d1: last write wins
            ecb.Playback(ref World);
            var created = World.Query().WithChunkComponent<ChunkTick>().Build();
            Assert.That(created.CalculateEntityCount(), Is.EqualTo(2));
            Assert.That(withTick.ChunkCount, Is.EqualTo(1));
            Assert.That(TickOfChunk(withTick.GetChunk(0)), Is.EqualTo(51));

            // parallel writers, several commands per entity (multi-step move), sorted by key
            var es = Create(World.GetOrCreateArchetype(P, ComponentType<TagA>.Value), 8);
            var pw = ecb.AsParallelWriter();
            for (int i = 0; i < es.Length; i++)
            {
                var w = i % 2 == 0 ? pw : pw.ForThread(i % 3);
                w.RemoveComponent(i, es[i], ComponentType<TagA>.Value);
                w.AddChunkComponent(i, es[i], new ChunkTick(100 + i));
                w.AddComponent(i, es[i], H, new Health(i));
            }
            ecb.Playback(ref World);
            var dst = World.GetArchetype(es[0]);
            Assert.That(dst.Has(H) && dst.Has(Tick) && !dst.Has(ComponentType<TagA>.Value), Is.True);
            // all eight landed in one chunk; the highest sort key wrote last
            Assert.That(dst.ChunkCount, Is.EqualTo(1));
            Assert.That(World.GetChunkComponent<ChunkTick>(es[0]).Value, Is.EqualTo(107));
            for (int i = 0; i < es.Length; i++) Assert.That(World.GetComponent<Health>(es[i]).Value, Is.EqualTo(i));

            pw.SetChunkComponent(0, es[0], new ChunkTick(1));
            pw.RemoveChunkComponent<ChunkTick>(1, es[1]);
            pw.AddChunkComponent<ChunkBounds>(2, es[2]);
            ecb.Playback(ref World);
            Assert.That(World.GetChunkComponent<ChunkTick>(es[3]).Value, Is.EqualTo(1));
            Assert.That(World.HasChunkComponent<ChunkTick>(es[1]), Is.False);
            Assert.That(World.GetChunkComponent<ChunkBounds>(es[2]).Max, Is.EqualTo(0));
            Assert.That(World.GetChunkComponent<ChunkTick>(es[2]).Value, Is.EqualTo(1), "new chunk inherits the shared chunk component");
        }
        finally { ecb.Dispose(); }
    }

    // ------------------------------------------------------------------ enableable components + chunk components

    [Test]
    public void EnableableStatesAndChunkValuesSurviveMoves()
    {
        var enA = ComponentType<EnA>.Value;
        var enTag = ComponentType<EnTag>.Value;
        var a = World.GetOrCreateArchetype(P, H, enA, enTag, Tick);
        int cap = a.ChunkCapacity;
        Assert.That(cap, Is.GreaterThan(0));
        var live = CreateNumbered(a, cap + 5).ToList();
        a.GetChunk(0).SetChunkComponent(Tick, new ChunkTick(1));
        a.GetChunk(1).SetChunkComponent(Tick, new ChunkTick(2));
        var ch0 = a.GetChunk(0);
        Assert.That((byte*)ch0.GetChunkComponentPtr<ChunkTick>(Tick) < (byte*)ch0.Entities.Indices, Is.True, "value region before the entity column");

        static bool EnAOn(int h) => h % 3 != 0;
        static bool TagOn(int h) => h % 5 != 0;
        foreach (var e in live)
        {
            int h = World.GetComponent<Health>(e).Value;
            World.SetComponentEnabled<EnA>(e, EnAOn(h));
            World.SetComponentEnabled<EnTag>(e, TagOn(h));
        }
        void CheckStates(string what)
        {
            foreach (var e in live)
            {
                int h = World.GetComponent<Health>(e).Value;
                Assert.That(World.IsComponentEnabled<EnA>(e), Is.EqualTo(EnAOn(h)), what);
                Assert.That(World.IsComponentEnabled<EnTag>(e), Is.EqualTo(TagOn(h)), what);
            }
        }
        Dictionary<Entity, int> Ticks() => live.Where(e => World.HasChunkComponent<ChunkTick>(e)).ToDictionary(e => e, e => World.GetChunkComponent<ChunkTick>(e).Value);

        // swap-back: the last row (chunk 1) fills a hole in chunk 0 and sees chunk 0's value; enable bits move with it
        var last = live[^1];
        World.DestroyEntity(live[1]);
        live.RemoveAt(1);
        Assert.That(World.GetChunkComponent<ChunkTick>(last).Value, Is.EqualTo(1));
        Assert.That((TickOfChunk(a.GetChunk(0)), TickOfChunk(a.GetChunk(1))), Is.EqualTo((1, 2)));
        CheckStates("swap-back");

        // single move into a new chunk: inherits the source chunk's value
        World.AddComponent(live[2], new Velocity(1, 1, 1));
        Assert.That(World.GetChunkComponent<ChunkTick>(live[2]).Value, Is.EqualTo(1));
        CheckStates("single move");

        // bulk tag add (no enabled-state filter): chunks are relabelled, values and bits stay with the rows
        var before = Ticks();
        World.AddComponent<TagA>(World.Query().With(Tick).Build());
        Assert.That(Ticks(), Is.EqualTo(before));
        CheckStates("relabel");

        // bulk add filtered by the enabled state: only entities with EnA enabled get Bounds, with the value
        var enabledOnly = World.Query().With<EnA>().WithChunkComponent<ChunkTick>().Build();
        int expected = live.Count(e => EnAOn(World.GetComponent<Health>(e).Value));
        Assert.That(enabledOnly.CalculateEntityCount(), Is.EqualTo(expected));
        var tagged = World.GetArchetype(live[0]);
        var chunkValues = Enumerable.Range(0, tagged.ChunkCount).Select(c => ((nint)tagged.GetChunk(c)._chunk, TickOfChunk(tagged.GetChunk(c)))).ToArray();
        World.AddChunkComponent(enabledOnly, new ChunkBounds(0, 9));
        foreach (var e in live)
        {
            bool on = EnAOn(World.GetComponent<Health>(e).Value);
            Assert.That(World.HasChunkComponent<ChunkBounds>(e), Is.EqualTo(on));
            if (on) Assert.That(World.GetChunkComponent<ChunkBounds>(e).Max, Is.EqualTo(9));
        }
        // the entities left behind were compacted by swap-back; the chunks that remain kept their values
        Assert.That(tagged.ChunkCount, Is.GreaterThan(0));
        for (int c = 0; c < tagged.ChunkCount; c++)
            Assert.That(((nint)tagged.GetChunk(c)._chunk, TickOfChunk(tagged.GetChunk(c))), Is.EqualTo(chunkValues[c]));
        CheckStates("filtered bulk add");

        // bulk set filtered by the enabled state: a chunk whose rows all fail the filter is not written
        var b = World.GetOrCreateArchetype(P, H, enA, Tick);
        var off = CreateNumbered(b, 3);
        foreach (var e in off) World.SetComponentEnabled<EnA>(e, false);
        b.GetChunk(0).SetChunkComponent(Tick, new ChunkTick(-1));
        World.IncrementVersion();
        uint since = World.GlobalVersion - 1;
        World.SetChunkComponent(World.Query().With<EnA>().WithChunkComponent<ChunkTick>().Build(), new ChunkTick(50));
        Assert.That(TickOfChunk(b.GetChunk(0)), Is.EqualTo(-1));
        Assert.That(b.GetChunk(0).DidChange(Tick, since), Is.False);
        foreach (var e in live)
            if (EnAOn(World.GetComponent<Health>(e).Value)) Assert.That(World.GetChunkComponent<ChunkTick>(e).Value, Is.EqualTo(50));
        // a chunk with some passing rows is written whole: the disabled rows that share it see the value too
        var mixed = World.GetOrCreateArchetype(P, H, enA, Tick);
        World.SetComponentEnabled<EnA>(off[1], true);
        World.SetChunkComponent(World.Query().With<EnA>().WithChunkComponent<ChunkTick>().Build(), new ChunkTick(51));
        Assert.That(World.GetChunkComponent<ChunkTick>(off[0]).Value, Is.EqualTo(51));
        Assert.That(mixed, Is.EqualTo(b));
        // ignoring the enabled state writes every chunk of the matching archetypes
        World.SetComponentEnabled<EnA>(off[1], false);
        World.SetChunkComponent(World.Query().With<EnA>().WithChunkComponent<ChunkTick>().WithOptions(QueryOptions.IgnoreEnabledState).Build(), new ChunkTick(52));
        Assert.That(TickOfChunk(b.GetChunk(0)), Is.EqualTo(52));
        CheckStates("bulk set");
    }

    // ------------------------------------------------------------------ dynamic buffers + chunk components: layout and edges

    [Test]
    public void BufferAndChunkColumnsShareTheLayout()
    {
        var buf = ComponentType<Elem>.Value;
        var enBuf = ComponentType<EnElem>.Value;
        var plain = World.GetOrCreateArchetype(P, H, buf, enBuf);
        var a = World.GetOrCreateArchetype(P, H, buf, enBuf, Tick, Bounds);
        int cap = a.ChunkCapacity;
        Assert.That(cap, Is.GreaterThan(0).And.LessThanOrEqualTo(plain.ChunkCapacity));
        var es = CreateNumbered(a, cap * 2 + 3);
        for (int c = 0; c < a.ChunkCount; c++)
        {
            a.GetChunk(c).SetChunkComponent(Tick, new ChunkTick(10 + c));
            a.GetChunk(c).SetChunkComponent(Bounds, new ChunkBounds(c, 100 + c));
        }
        int Len(int h) => h % 2 == 0 ? 6 : 3; // 6 spills to the heap (inline capacity 4)
        for (int i = 0; i < es.Length; i++)
        {
            var b = World.GetBuffer<Elem>(es[i]);
            for (int k = 0; k < Len(i); k++) b.Add(new Elem(i * 10 + k));
            World.GetBuffer<EnElem>(es[i]).Add(new EnElem { V = i });
            if (i % 4 == 0) World.SetComponentEnabled<EnElem>(es[i], false);
        }

        // every chunk: the two values sit side by side between the version slots and the entity column, the buffer
        // columns (headers + inline elements) after the entity column and inside the chunk
        for (int c = 0; c < a.ChunkCount; c++)
        {
            var ch = a.GetChunk(c);
            byte* start = (byte*)ch._chunk;
            byte* t = (byte*)ch.GetChunkComponentPtr<ChunkTick>(Tick);
            byte* bo = (byte*)ch.GetChunkComponentPtr<ChunkBounds>(Bounds);
            byte* ents = (byte*)ch.Entities.Indices;
            Assert.That(t >= start + ChunkHeader.VersionsOffset + a.ComponentCount * sizeof(uint) && bo >= start + ChunkHeader.VersionsOffset, Is.True);
            Assert.That(Math.Abs(t - bo), Is.GreaterThanOrEqualTo(sizeof(ChunkBounds)));
            Assert.That(t + sizeof(ChunkTick) <= ents && bo + sizeof(ChunkBounds) <= ents, Is.True);
            for (int r = 0; r < ch.Count; r += Math.Max(1, ch.Count - 1))
            {
                byte* h1 = (byte*)World.GetBuffer<Elem>(ch.Entities[r])._header;
                byte* h2 = (byte*)World.GetBuffer<EnElem>(ch.Entities[r])._header;
                Assert.That(h1 >= ents + cap * sizeof(int) && h1 + buf.Size <= start + 16 * 1024, Is.True);
                Assert.That(h2 >= ents + cap * sizeof(int) && h2 + enBuf.Size <= start + 16 * 1024, Is.True);
            }
        }

        void CheckAll(string what)
        {
            for (int i = 0; i < es.Length; i++)
            {
                var b = World.GetBuffer<Elem>(es[i]);
                Assert.That(b.Length, Is.EqualTo(Len(i)), what);
                Assert.That(b[b.Length - 1].V, Is.EqualTo(i * 10 + Len(i) - 1), what);
                Assert.That(World.GetBuffer<EnElem>(es[i])[0].V, Is.EqualTo(i), what);
                Assert.That(World.IsComponentEnabled<EnElem>(es[i]), Is.EqualTo(i % 4 != 0), what);
            }
        }
        var ptrs = es.Select(e => (nint)World.GetChunkComponentPtr(e, Tick)).ToArray();

        // a tag keeps the layout (same version-slot granule): the bulk add relabels whole chunks, values included
        Assert.That(a.ComponentCount + 1, Is.LessThanOrEqualTo(16));
        World.AddComponent<TagA>(World.Query().With(Tick).Build());
        Assert.That(es.Select(e => (nint)World.GetChunkComponentPtr(e, Tick)), Is.EqualTo(ptrs), "relabelled in place");
        for (int i = 0; i < es.Length; i++)
            Assert.That(World.GetChunkComponent<ChunkTick>(es[i]).Value, Is.EqualTo(10 + i / cap));
        CheckAll("relabel");

        // a data column changes the layout: rows move in runs, every opened chunk inherits its first source chunk
        World.AddComponent(World.Query().With(Tick).Build(), new Velocity(1, 2, 3));
        var moved = World.GetArchetype(es[0]);
        Assert.That(moved.Has(ComponentType<Velocity>.Value) && moved.ChunkCount >= 3, Is.True);
        for (int c = 0; c < moved.ChunkCount; c++)
        {
            var ch = moved.GetChunk(c);
            int firstSource = World.GetComponent<Health>(ch.Entities[0]).Value / cap; // source chunk of the opening row
            Assert.That(TickOfChunk(ch), Is.EqualTo(10 + firstSource));
            Assert.That(ch.GetChunkComponent<ChunkBounds>(Bounds).Max, Is.EqualTo(100 + firstSource));
        }
        Assert.That(World.GetChunkComponent<ChunkTick>(es[0]).Value, Is.EqualTo(10));
        CheckAll("bulk copy");

        // single-entity removal of one chunk component: the buffers move, the other value is inherited
        int keep = World.GetChunkComponent<ChunkTick>(es[cap + 1]).Value;
        World.RemoveChunkComponent<ChunkBounds>(es[cap + 1]);
        Assert.That(World.GetChunkComponent<ChunkTick>(es[cap + 1]).Value, Is.EqualTo(keep));
        Assert.That(World.GetArchetype(es[cap + 1]).EntityCount, Is.EqualTo(1));
        CheckAll("single move");

        // bulk removal and re-add of the buffer while the chunk values stay
        World.RemoveComponent<EnElem>(World.Query().With(Tick).Build());
        Assert.That(World.GetChunkComponent<ChunkTick>(es[0]).Value, Is.EqualTo(10));
        World.RemoveChunkComponent<ChunkTick>(World.Query().With(Tick).Build());
        for (int i = 0; i < es.Length; i++) Assert.That(World.GetBuffer<Elem>(es[i]).Length, Is.EqualTo(Len(i)));
        // teardown checks that every heap block was freed
    }

    // ------------------------------------------------------------------ command buffer groups

    [Test]
    public void CommandBufferGroupsWithChunkComponents()
    {
        var ecb = World.CreateCommandBuffer();
        try
        {
            // remove + add in one group: no move, the chunk keeps its value; with a value, the value is written
            var e = World.CreateEntity(PosTick());
            World.SetChunkComponent(e, new ChunkTick(5));
            ecb.RemoveChunkComponent<ChunkTick>(e);
            ecb.AddChunkComponent<ChunkTick>(e);
            ecb.Playback(ref World);
            Assert.That(ecb._data->LastMoves, Is.EqualTo(0));
            Assert.That(World.GetChunkComponent<ChunkTick>(e).Value, Is.EqualTo(5));
            ecb.RemoveChunkComponent<ChunkTick>(e);
            ecb.AddChunkComponent(e, new ChunkTick(8));
            ecb.Playback(ref World);
            Assert.That(World.GetChunkComponent<ChunkTick>(e).Value, Is.EqualTo(8));

            // several structural steps, an enabled-state change and chunk writes in one group: one move, the values land
            // in the final chunk
            var en = World.CreateEntity(World.GetOrCreateArchetype(P, ComponentType<EnA>.Value, Tick));
            World.SetChunkComponent(en, new ChunkTick(30));
            ecb.AddComponent(en, new Velocity(1, 2, 3));
            ecb.SetComponentEnabled<EnA>(en, false);
            ecb.AddChunkComponent(en, new ChunkBounds(1, 2));
            ecb.Playback(ref World);
            Assert.That(ecb._data->LastMoves, Is.EqualTo(1));
            Assert.That(World.GetChunkComponent<ChunkTick>(en).Value, Is.EqualTo(30), "the opened chunk inherits");
            Assert.That(World.GetChunkComponent<ChunkBounds>(en).Max, Is.EqualTo(2));
            Assert.That(World.IsComponentEnabled<EnA>(en), Is.False);
            Assert.That(World.GetComponent<Velocity>(en).Z, Is.EqualTo(3));
            ecb.SetChunkComponent(en, new ChunkTick(31));
            ecb.RemoveComponent<Velocity>(en);
            ecb.SetComponentEnabled<EnA>(en, true);
            ecb.Playback(ref World);
            Assert.That(World.GetChunkComponent<ChunkTick>(en).Value, Is.EqualTo(31));
            Assert.That(World.IsComponentEnabled<EnA>(en), Is.True);

            // set then remove in one group: removed, no error; add with a value then remove on a deferred entity
            ecb.SetChunkComponent(en, new ChunkTick(32));
            ecb.RemoveChunkComponent<ChunkTick>(en);
            var d = ecb.CreateEntity(World.GetOrCreateArchetype(P));
            ecb.AddChunkComponent(d, new ChunkTick(3));
            ecb.RemoveChunkComponent<ChunkTick>(d);
            ecb.AddChunkComponent<ChunkBounds>(d);
            ecb.Playback(ref World);
            Assert.That(World.HasChunkComponent<ChunkTick>(en), Is.False);
            var created = World.Query().WithChunkComponent<ChunkBounds>().WithoutChunkComponent<ChunkTick>().Build();
            Assert.That(created.CalculateEntityCount(), Is.EqualTo(2));

            // explicit-type (Burst-safe) parallel writer overloads; the higher sort key plays last
            var x = World.CreateEntity(new Position());
            var pw = ecb.AsParallelWriter();
            pw.SetComponent(7, x, Tick, new ChunkTick(71));
            pw.AddComponent(3, x, Tick, new ChunkTick(70));
            pw.ForThread(1).AddComponent(5, x, Bounds);
            ecb.Playback(ref World);
            Assert.That(World.GetChunkComponent<ChunkTick>(x).Value, Is.EqualTo(71));
            Assert.That(World.HasChunkComponent<ChunkBounds>(x), Is.True);
            pw.RemoveComponent(0, x, Tick);
            ecb.Playback(ref World);
            Assert.That(World.HasChunkComponent<ChunkTick>(x), Is.False);
        }
        finally { ecb.Dispose(); }
    }

    // ------------------------------------------------------------------ change versions (documented behaviour)

    /// <summary>
    /// A chunk component's change version is per chunk. It is set to the global version by every write that goes through
    /// the API (set, add with a value, bulk set, bulk add with a value, command buffer set/add) in exactly the chunks
    /// written, and, like every other column of a chunk, whenever rows arrive in the chunk (creation, moves, swap-back),
    /// since the set of entities sharing the value changed. Writes through a ref do not bump it (MarkChanged does).
    /// </summary>
    [Test]
    public void ChangeVersionsFollowWritesAndArrivingRows()
    {
        var a = PosTick();
        int cap = a.ChunkCapacity;
        var es = Create(a, cap + 3);
        World.IncrementVersion();
        uint since = World.GlobalVersion - 1;
        var c0 = a.GetChunk(0);
        var c1 = a.GetChunk(1);

        // a row arriving in a chunk (creation) marks the chunk value changed
        var late = World.CreateEntity(a);
        Assert.That(c1.DidChange(Tick, since) && !c0.DidChange(Tick, since), Is.True);

        // removing the archetype's last row does not; a swap-back that fills a hole does, in the receiving chunk
        World.IncrementVersion();
        since = World.GlobalVersion - 1;
        World.DestroyEntity(late);
        Assert.That(c0.DidChange(Tick, since) || c1.DidChange(Tick, since), Is.False);
        World.DestroyEntity(es[0]);
        Assert.That(c0.DidChange(Tick, since) && !c1.DidChange(Tick, since), Is.True);

        // command buffer set: only the entity's chunk
        World.IncrementVersion();
        since = World.GlobalVersion - 1;
        var ecb = World.CreateCommandBuffer();
        try
        {
            ecb.SetChunkComponent(c1.Entities[0], new ChunkTick(1));
            ecb.Playback(ref World);
        }
        finally { ecb.Dispose(); }
        Assert.That(c1.DidChange(Tick, since) && !c0.DidChange(Tick, since), Is.True);
        Assert.That(c1.DidChange(P, since), Is.False, "the set-only command does not touch other columns");

        // bulk add with a value: the receiving chunks only
        var other = World.GetOrCreateArchetype(P, Bounds);
        var movers = Create(other, 2);
        World.IncrementVersion();
        since = World.GlobalVersion - 1;
        World.AddChunkComponent(World.Query().WithChunkComponent<ChunkBounds>().Build(), new ChunkTick(4));
        var dst = World.GetArchetype(movers[0]);
        Assert.That(dst.GetChunk(0).DidChange(Tick, since), Is.True);
        Assert.That(c0.DidChange(Tick, since) || c1.DidChange(Tick, since), Is.False);

        // a ref write does not bump; MarkChanged does
        World.IncrementVersion();
        since = World.GlobalVersion - 1;
        c0.GetChunkComponent<ChunkTick>(Tick).Value = 9;
        Assert.That(c0.DidChange(Tick, since), Is.False);
        c0.MarkChanged(Tick, World.GlobalVersion);
        Assert.That(c0.DidChange(Tick, since), Is.True);
    }

    // ------------------------------------------------------------------ randomized invariants

    /// <summary>
    /// Random structural operations; after each one: every chunk that is still in the same archetype kept its chunk values
    /// unless the operation wrote them, every live entity reads its own chunk's value, and per-entity data survives.
    /// </summary>
    [TestCase(1)]
    [TestCase(7)]
    [TestCase(1234)]
    public void RandomOperationsKeepValuesWithChunks(int seed)
    {
        var rng = new Random(seed);
        var live = new List<Entity>();
        var health = new Dictionary<Entity, int>();
        var tagA = ComponentType<TagA>.Value;
        var vel = ComponentType<Velocity>.Value;
        var ecb = World.CreateCommandBuffer();
        int next = 0;
        try
        {
            for (int step = 0; step < 1000; step++)
            {
                // snapshot: chunk -> (archetype, tick, bounds)
                var snap = new Dictionary<nint, (Archetype, int, float)>();
                for (int ai = 0; ai < World.ArchetypeCount; ai++)
                {
                    var a = World.GetArchetype(ai);
                    if (!a.Has(Tick)) continue;
                    for (int c = 0; c < a.ChunkCount; c++)
                    {
                        var ch = a.GetChunk(c);
                        snap[(nint)ch._chunk] = (a, TickOfChunk(ch), a.Has(Bounds) ? ch.GetChunkComponent<ChunkBounds>(Bounds).Max : 0);
                    }
                }

                bool wroteValues = false;
                Entity Pick() => live[rng.Next(live.Count)];
                int op = rng.Next(100);
                if (op < 25 || live.Count < 4)
                {
                    int n = 1 + rng.Next(rng.Next(2) == 0 ? 3 : 120);
                    var arch = rng.Next(3) switch
                    {
                        0 => World.GetOrCreateArchetype(P, H, Tick),
                        1 => World.GetOrCreateArchetype(P, H, Tick, Bounds),
                        _ => World.GetOrCreateArchetype(P, H),
                    };
                    foreach (var e in Create(arch, n)) { World.SetComponent(e, new Health(next)); health[e] = next++; live.Add(e); }
                }
                else if (op < 40)
                {
                    int i = rng.Next(live.Count);
                    World.DestroyEntity(live[i]);
                    health.Remove(live[i]);
                    live[i] = live[^1];
                    live.RemoveAt(live.Count - 1);
                }
                else if (op < 50)
                {
                    var e = Pick();
                    if (rng.Next(2) == 0) World.AddComponent<TagA>(e); else World.RemoveComponent<TagA>(e);
                }
                else if (op < 58)
                {
                    var e = Pick();
                    if (rng.Next(2) == 0) World.AddComponent(e, new Velocity(1, 2, 3)); else World.RemoveComponent<Velocity>(e);
                }
                else if (op < 64)
                {
                    var e = Pick();
                    switch (rng.Next(3))
                    {
                        case 0: World.AddChunkComponent<ChunkTick>(e); break;
                        case 1: World.RemoveChunkComponent<ChunkTick>(e); break;
                        default: World.AddChunkComponent<ChunkBounds>(e); break;
                    }
                }
                else if (op < 74)
                {
                    var e = Pick();
                    if (World.HasChunkComponent<ChunkTick>(e)) { World.SetChunkComponent(e, new ChunkTick(rng.Next())); wroteValues = true; }
                }
                else if (op < 82)
                {
                    var q = World.Query().With(H).Build();
                    switch (rng.Next(4))
                    {
                        case 0: World.AddComponent(q, tagA, null); break;                       // relabel
                        case 1: World.RemoveComponent(q, tagA); break;
                        case 2: World.AddComponent(q, vel, null); break;                        // run copies
                        default: World.RemoveComponent(q, vel); break;
                    }
                }
                else if (op < 86)
                {
                    if (rng.Next(2) == 0) World.RemoveChunkComponent<ChunkBounds>(World.Query().With(Bounds).Build());
                    else World.AddChunkComponent<ChunkBounds>(World.Query().With(Tick).Build());
                }
                else if (op < 90)
                {
                    World.SetChunkComponent(World.Query().With(Tick).Build(), new ChunkTick(rng.Next()));
                    wroteValues = true;
                }
                else
                {
                    // command buffer batch
                    int k = 1 + rng.Next(20);
                    for (int j = 0; j < k; j++)
                    {
                        var e = Pick();
                        switch (rng.Next(5))
                        {
                            case 0: ecb.AddComponent(e, tagA); break;
                            case 1: ecb.RemoveComponent(e, tagA); break;
                            case 2: ecb.AddComponent(e, vel); break;
                            case 3: ecb.RemoveComponent(e, Tick); break;
                            default: ecb.AddComponent(e, Tick); break;
                        }
                    }
                    if (rng.Next(3) == 0) { ecb.AddChunkComponent(Pick(), new ChunkTick(rng.Next())); wroteValues = true; }
                    ecb.Playback(ref World);
                }

                // invariants
                for (int ai = 0; ai < World.ArchetypeCount; ai++)
                {
                    var a = World.GetArchetype(ai);
                    if (!a.Has(Tick)) continue;
                    for (int c = 0; c < a.ChunkCount; c++)
                    {
                        var ch = a.GetChunk(c);
                        if (!snap.TryGetValue((nint)ch._chunk, out var before) || before.Item1 != a) continue;
                        if (!wroteValues && TickOfChunk(ch) != before.Item2) Assert.Fail($"step {step}: chunk value changed");
                        if (a.Has(Bounds) && ch.GetChunkComponent<ChunkBounds>(Bounds).Max != before.Item3) Assert.Fail($"step {step}: bounds changed");
                    }
                }
                if (step % 100 == 0 || step > 990)
                {
                    Assert.That(World.EntityCount, Is.EqualTo(live.Count));
                    int bad = 0;
                    foreach (var e in live)
                    {
                        if (World.GetComponent<Health>(e).Value != health[e]) bad++;
                        var a = World.GetArchetype(e);
                        if (!a.Has(Tick)) { if (World.GetChunkComponentPtr(e, Tick) != null) bad++; continue; }
                        // the entity's value pointer is its own chunk's value
                        byte* p = (byte*)World.GetChunkComponentPtr(e, Tick);
                        bool found = false;
                        for (int c = 0; c < a.ChunkCount && !found; c++)
                        {
                            var ch = a.GetChunk(c);
                            if (ch.GetChunkComponentPtr<ChunkTick>(Tick) != (ChunkTick*)p) continue;
                            for (int r = 0; r < ch.Count && !found; r++) found = ch.Entities[r] == e;
                        }
                        if (!found) bad++;
                    }
                    Assert.That(bad, Is.EqualTo(0), $"step {step}");
                }
                // keep some Bounds values non-default so inheritance and relabels are exercised
                if (step % 10 == 0)
                {
                    var q = World.Query().With(Bounds).Build();
                    World.SetChunkComponent(q, new ChunkBounds(0, step));
                }
            }
        }
        finally { ecb.Dispose(); }
    }

    // ------------------------------------------------------------------ memory

    [Test]
    public void NoLeaksAfterDispose()
    {
        World.Dispose();
        long baseline = NativeAllocator.DefaultLiveBytes;
        var w = NativeWorld.Create();
        try
        {
            var a = w.GetOrCreateArchetype(P, H, Tick, ChunkComponentType<BigChunkData>.Value, ComponentType<Elem>.Value);
            var es = new Entity[a.ChunkCapacity * 5];
            w.CreateEntities(a, es);
            Elem* nine = stackalloc Elem[9];
            foreach (var e in es) w.GetBuffer<Elem>(e).AddRange(nine, 9);
            w.AddComponent(w.Query().With(Tick).Build(), new Velocity());
            w.RemoveChunkComponent<ChunkTick>(w.Query().With(H).Build());
            w.AddChunkComponent(w.Query().With(H).Build(), new ChunkTick(1));
            for (int i = 0; i < es.Length; i += 3) w.DestroyEntity(es[i]);
            var ecb = w.CreateCommandBuffer();
            for (int i = 1; i < es.Length; i += 3) ecb.SetChunkComponent(es[i], new ChunkTick(i));
            ecb.Playback(ref w);
            ecb.Dispose();
        }
        finally { w.Dispose(); }
        Assert.That(NativeAllocator.DefaultLiveBytes, Is.EqualTo(baseline));
    }
}
