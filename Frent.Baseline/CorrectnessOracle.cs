using System.Runtime.CompilerServices;
using Frent;
using Frent.Systems;

namespace Frent.Baseline;

internal static class CorrectnessOracle
{
    const int N = Structural.N;
    const int Interior = N / 2 + 17;

    internal static void Run()
    {
        CheckReads();
        CheckStructural();
        CheckUpdates(x => x.Single());
        CheckUpdates(x => x.Parallel());
        Console.WriteLine("PASS: 10 benchmark methods; 16,384 entities per full batch; 6 interior fault controls");
    }

    static int Payload(int i) => 97 * i - 103;
    static int Delta(int i) => i % 23 + 1;

    static void CheckReads()
    {
        var reads = new Reads();
        reads.Setup();
        try
        {
            var items = ReadWorld(reads).Query<A,B,C,D>();
            long expectedOne = 0, expectedTwo = 0, expectedFour = 0, expectedFilter = 0;
            var seen = new bool[N];
            var filtered = new bool[N];
            foreach (var (entity,a,b,c,d) in items.EnumerateWithEntities<A,B,C,D>())
            {
                int i = a.Value.Value;
                Require(i >= 0 && i < N && !seen[i], "read population", i);
                Require(entity.Has<Skip>() == ((i & 1) != 0), "skip membership", i);
                Require(b.Value.Value == i && c.Value.Value == i && d.Value.Value == i, "read setup payload", i);
                seen[i] = true;
                b.Value = new B(7 * i - 13);
                c.Value = new C(11 * i + 47);
                d.Value = new D(13 * i - 19);
            }
            foreach (var (entity,a) in ReadFilter(reads).EnumerateWithEntities<A>())
            {
                int i = a.Value.Value;
                Require(i >= 0 && i < N && (i & 1) == 0 && !filtered[i] && !entity.Has<Skip>(), "filtered population", i);
                filtered[i] = true;
            }
            for (int i = 0; i < N; i++)
            {
                Require(seen[i] && filtered[i] == ((i & 1) == 0), "exact read membership", i);
                expectedOne += i;
                expectedTwo += 8 * i - 13;
                expectedFour += 32 * i + 15;
                if ((i & 1) == 0) expectedFilter += i;
            }
            Require(reads.One() == expectedOne, "one-component sum", -1);
            Require(reads.Two() == expectedTwo, "two-component sum", -1);
            Require(reads.Four() == expectedFour, "four-component sum", -1);
            Require(reads.Filter() == expectedFilter, "filter sum", -1);
        }
        finally { reads.Cleanup(); }
    }

    static void CheckStructural()
    {
        var ops = new Structural();
        ops.Init();
        ops.SetupEmpty();
        try
        {
            var world = StructuralWorld(ops);
            var ids = StructuralIds(ops);
            Require(ops.Create() == N, "create return count", -1);
            CheckLive(world, ids, false, _ => 0);
            foreach (var (e,i) in ids.Select((e,i) => (e,i))) e.Get<A>() = new A(Payload(i));
            ConfirmRejected("payload", () => ids[Interior].Get<A>() = default, () => CheckLive(world, ids, false, Payload), () => ids[Interior].Get<A>() = new A(Payload(Interior)));

            ops.Add();
            CheckLive(world, ids, true, Payload);
            ConfirmRejected("component membership", () => ids[Interior].Remove<Extra>(), () => CheckLive(world, ids, true, Payload), () => ids[Interior].Add(default(Extra)));

            ops.Remove();
            CheckLive(world, ids, false, Payload);
            ConfirmRejected("component membership", () => ids[Interior].Add(default(Extra)), () => CheckLive(world, ids, false, Payload), () => ids[Interior].Remove<Extra>());

            Require(ops.Destroy() == 0, "destroy return count", -1);
            CheckDead(world, ids);
        }
        finally { ops.Cleanup(); }

        ops.SetupFull();
        try
        {
            var ids = StructuralIds(ops);
            for (int i = 0; i < ids.Length; i++) if (i != Interior) ids[i].Delete();
            ConfirmRejected("dead membership", () => { }, () => CheckDead(StructuralWorld(ops), ids), () => ids[Interior].Delete());
            CheckDead(StructuralWorld(ops), ids);
        }
        finally { ops.Cleanup(); }
    }

    static void CheckLive(World world, Entity[] ids, bool hasExtra, Func<int,int> expected)
    {
        var members = new HashSet<Entity>();
        for (int i = 0; i < N; i++)
        {
            Entity e = ids[i];
            Require(e.IsAlive && members.Add(e), "unique live membership", i);
            Require(e.Has<A>() && e.Has<Extra>() == hasExtra, "component membership", i);
            Require(e.Get<A>().Value == expected(i), "payload", i);
        }
        foreach (var (entity,a) in world.Query<A>().EnumerateWithEntities<A>())
            Require(members.Remove(entity), "unexpected or duplicate query entity", a.Value.Value);
        Require(world.EntityCount == N && members.Count == 0, "world live count", -1);
    }

    static void CheckDead(World world, Entity[] ids)
    {
        for (int i = 0; i < ids.Length; i++)
            Require(!ids[i].IsAlive, "dead membership", i);
        foreach (var _ in world.Query<A>()) throw new Failed("unexpected query survivor", -1);
        Require(world.EntityCount == 0, "world dead count", -1);
    }

    static void CheckUpdates(Action<Updates> update)
    {
        var job = new Updates();
        job.Setup();
        try
        {
            var world = UpdateWorld(job);
            var query = world.Query<Step,int>();
            var ids = new Entity[N];
            int count = 0;
            foreach (var (entity,step,increment) in query.EnumerateWithEntities<Step,int>())
            {
                Require(count < N && step.Value.Count == 0 && increment.Value == 1, "update setup", count);
                ids[count] = entity;
                step.Value.Count = Payload(count);
                increment.Value = Delta(count++);
            }
            Require(count == N && ids.Distinct().Count() == N, "update input membership", count);

            void Verify()
            {
                var members = new HashSet<Entity>();
                for (int i = 0; i < N; i++)
                {
                    var e = ids[i];
                    Require(e.IsAlive && members.Add(e), "update live membership", i);
                    Require(e.Has<Step>() && e.Has<int>() && e.Get<int>() == Delta(i), "update argument", i);
                    Require(e.Get<Step>().Count == Payload(i) + Delta(i), "update count", i);
                }
                foreach (var (e,_,_) in query.EnumerateWithEntities<Step,int>())
                    Require(members.Remove(e), "unexpected or duplicate update member", -1);
                Require(world.EntityCount == N && members.Count == 0, "update world count", -1);
            }

            update(job);
            Verify();
            ConfirmRejected("update count", () => ids[Interior].Get<Step>().Count = Payload(Interior), Verify,
                () => ids[Interior].Get<Step>().Count = Payload(Interior) + Delta(Interior));
        }
        finally { job.Cleanup(); }
    }

    static void ConfirmRejected(string check, Action inject, Action verify, Action revert)
    {
        inject();
        try { verify(); }
        catch (Failed error) when (error.Message == check && error.Index == Interior) { return; }
        finally { revert(); }
        throw new InvalidOperationException($"Oracle missed injected {check} fault at index {Interior}.");
    }

    static void Require(bool condition, string check, int index)
    {
        if (!condition) throw new Failed(check, index);
    }

    sealed class Failed(string check, int index) : Exception(check) { internal int Index => index; }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "world")] static extern ref World ReadWorld(Reads instance);
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "filtered")] static extern ref Query ReadFilter(Reads instance);
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "world")] static extern ref World StructuralWorld(Structural instance);
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "ids")] static extern ref Entity[] StructuralIds(Structural instance);
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "world")] static extern ref World UpdateWorld(Updates instance);
}
