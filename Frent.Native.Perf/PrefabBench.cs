// j. Prefabs: instantiate (single, batch, command buffer), linked entity groups, singleton access.
using Frent.Native;

namespace Frent.Native.Perf;

/// <summary>Child of a linked group: points at its root (a registered entity reference, remapped by Instantiate).</summary>
public struct ParentRef
{
    public Entity Value;
}

public struct SingletonConfig
{
    public int Value;
}

public static unsafe partial class Program
{
    private const int GroupSize = 10;

    /// <summary>A 3-component prefab: Position, Velocity, Rotation plus the Prefab tag.</summary>
    private static Entity MakePrefab3(NativeWorld w)
    {
        Entity p = w.CreateEntity(new Position(1, 2, 3), new Velocity(1, 1, 1), new Rotation { W = 1 });
        w.AddComponent<Prefab>(p);
        return p;
    }

    /// <summary>A root with Position and a LinkedEntityGroup of itself plus 9 children (Position, ParentRef), all prefabs.</summary>
    private static Entity MakeGroupPrefab(NativeWorld w)
    {
        Entity root = w.CreateEntity(new Position(0, 0, 0));
        w.AddComponent<Prefab>(root);
        var members = new Entity[GroupSize];
        members[0] = root;
        for (int i = 1; i < GroupSize; i++)
        {
            Entity c = w.CreateEntity(new Position(i, 0, 0), new ParentRef { Value = root });
            w.AddComponent<Prefab>(c);
            members[i] = c;
        }
        var group = w.AddBuffer<LinkedEntityGroup>(root);
        foreach (Entity m in members) group.Add(m);
        return root;
    }

    private static IEnumerable<Row> Prefabs()
    {
        EntityReferences.Register<ParentRef>();
        var list = new List<Row>();
        var handles = new Entity[N];
        NativeWorld w = default;
        Entity prefab = default;

        // reference: the same three components created from values
        list.Add(Measure("j. Instantiate (reference)", "world.CreateEntity<Position, Velocity, Rotation>(..) per entity", N, 2, 11,
            setup: () => { w = NativeWorld.Create(); },
            run: () =>
            {
                var world = w;
                for (int i = 0; i < N; i++) world.CreateEntity(new Position(1, 2, 3), new Velocity(1, 1, 1), new Rotation { W = 1 });
            },
            teardown: () => w.Dispose(), unit: "ns/entity"));

        list.Add(Measure("j. Instantiate single", "world.Instantiate(prefab) per entity, 3-comp prefab", N, 2, 11,
            setup: () => { w = NativeWorld.Create(); prefab = MakePrefab3(w); },
            run: () =>
            {
                var world = w; Entity p = prefab;
                for (int i = 0; i < N; i++) world.Instantiate(p);
            },
            teardown: () => w.Dispose(), unit: "ns/entity"));

        list.Add(Measure("j. Instantiate batch", "world.Instantiate(prefab, Entity*, N), 3-comp prefab", N, 2, 11,
            setup: () => { w = NativeWorld.Create(); prefab = MakePrefab3(w); },
            run: () =>
            {
                fixed (Entity* o = handles) w.Instantiate(prefab, o, N);
            },
            teardown: () => w.Dispose(), unit: "ns/entity"));

        list.Add(Measure("j. Instantiate batch", "world.Instantiate(prefab, N), handles discarded", N, 2, 11,
            setup: () => { w = NativeWorld.Create(); prefab = MakePrefab3(w); },
            run: () => w.Instantiate(prefab, N),
            teardown: () => w.Dispose(), unit: "ns/entity"));

        // steady state: chunks and the entity table already resident (copies destroyed by query between runs)
        var reuse = NativeWorld.Create();
        Entity rp = MakePrefab3(reuse);
        var copies = reuse.Query().With<Position>().Build();
        list.Add(Measure("j. Instantiate batch (reused world)", "Instantiate(prefab, Entity*, N) after DestroyEntities(query)", N, 2, 11,
            setup: () => reuse.DestroyEntities(copies),
            run: () =>
            {
                fixed (Entity* o = handles) reuse.Instantiate(rp, o, N);
            },
            teardown: null, unit: "ns/entity"));
        list.Add(Measure("j. Create bulk (reference, reused world)", "CreateEntities(archetype P+V+R, Entity*, N) (zeroed)", N, 2, 11,
            setup: () => reuse.DestroyEntities(copies),
            run: () =>
            {
                var arch = reuse.GetOrCreateArchetype(ComponentType<Position>.Value, ComponentType<Velocity>.Value, ComponentType<Rotation>.Value);
                fixed (Entity* o = handles) reuse.CreateEntities(arch, o, N);
            },
            teardown: null, unit: "ns/entity"));
        reuse.Dispose();

        // linked group of 10 (root + 9 children pointing at it); the root's group buffer spills (10 > 8 inline)
        int groups = N / GroupSize;
        list.Add(Measure("j. Instantiate group of 10", "world.Instantiate(root) per group (ns per group)", groups, 2, 11,
            setup: () => { w = NativeWorld.Create(); prefab = MakeGroupPrefab(w); },
            run: () =>
            {
                var world = w; Entity p = prefab;
                for (int i = 0; i < groups; i++) world.Instantiate(p);
            },
            teardown: () => w.Dispose(), unit: "ns/group"));
        list.Add(Measure("j. Instantiate group of 10", "world.Instantiate(root, Entity*, N/10) batch (ns per group)", groups, 2, 11,
            setup: () => { w = NativeWorld.Create(); prefab = MakeGroupPrefab(w); },
            run: () =>
            {
                fixed (Entity* o = handles) w.Instantiate(prefab, o, groups);
            },
            teardown: () => w.Dispose(), unit: "ns/group"));
        list.Add(Measure("j. Destroy group of 10", "world.DestroyEntity(root) per group (ns per group)", groups, 2, 11,
            setup: () =>
            {
                w = NativeWorld.Create(); prefab = MakeGroupPrefab(w);
                fixed (Entity* o = handles) w.Instantiate(prefab, o, groups);
            },
            run: () =>
            {
                var world = w; var hs = handles;
                for (int i = 0; i < groups; i++) world.DestroyEntity(hs[i]);
            },
            teardown: () => w.Dispose(), unit: "ns/group"));

        // command buffer: record Instantiate + Set on the deferred copy, play back
        list.Add(Measure("j. ECB Instantiate", "ecb.Instantiate(prefab) + SetComponent(deferred, Velocity) + Playback", AddRemoveN, 2, 21,
            setup: () => { w = NativeWorld.Create(); prefab = MakePrefab3(w); },
            run: () =>
            {
                var ecb = w.CreateCommandBuffer();
                for (int i = 0; i < AddRemoveN; i++)
                {
                    Entity d = ecb.Instantiate(prefab);
                    ecb.SetComponent(d, new Velocity(i, 0, 0));
                }
                ecb.Playback(ref w);
                ecb.Dispose();
            },
            teardown: () => w.Dispose(), unit: "ns/entity"));

        // singleton read through the world (finds the cached query, then the one entity)
        var sw = NativeWorld.Create();
        for (int i = 0; i < 1000; i++) sw.CreateEntity(new Position(i, 0, 0), new Velocity());
        sw.CreateEntity(new SingletonConfig { Value = 3 });
        for (int i = 0; i < 16; i++) sw.Query().With<Position>().WithAny<Velocity>().Build(); // a few other queries
        var sq = sw.Query().With<SingletonConfig>().Build();
        list.Add(Measure("j. Singleton", "world.GetSingleton<SingletonConfig>()", AddRemoveN, 3, 31, null, () =>
        {
            var world = sw; int s = 0;
            for (int i = 0; i < AddRemoveN; i++) s += world.GetSingleton<SingletonConfig>().Value;
            Sink += s;
        }, null, "ns/op"));
        list.Add(Measure("j. Singleton", "query.GetSingleton<SingletonConfig>() (query held)", AddRemoveN, 3, 31, null, () =>
        {
            var q = sq; int s = 0;
            for (int i = 0; i < AddRemoveN; i++) s += q.GetSingleton<SingletonConfig>().Value;
            Sink += s;
        }, null, "ns/op"));
        sw.Dispose();
        return list;
    }
}
