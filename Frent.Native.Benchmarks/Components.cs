namespace Frent.Native.Benchmarks;

public struct Position
{
    public float X, Y, Z;
    public Position(float x, float y, float z) { X = x; Y = y; Z = z; }
}

public struct Velocity
{
    public float X, Y, Z;
    public Velocity(float x, float y, float z) { X = x; Y = y; Z = z; }
}

/// <summary>Per-entity scalar (the per-entity counterpart of <see cref="ChunkScale"/>).</summary>
public struct Scale { public float Value; public Scale(float v) => Value = v; }

/// <summary>Used as a chunk component through <c>ChunkComponentType&lt;ChunkScale&gt;</c>.</summary>
public struct ChunkScale { public float Value; public ChunkScale(float v) => Value = v; }

/// <summary>Per-entity integer id, the naive baseline for a shared component filter.</summary>
public struct TeamId { public int Value; public TeamId(int v) => Value = v; }

// Tags used to spread entities over many archetypes (bit i of the archetype number adds tag Ti).
public struct T0 { }
public struct T1 { }
public struct T2 { }
public struct T3 { }
public struct T4 { }
public struct T5 { }

/// <summary>Tag used by the structural round-trip baselines.</summary>
public struct Marker { }

/// <summary>Separates the entity groups of one world so their queries do not overlap.</summary>
public struct GroupB { }

internal static class Tags
{
    public static readonly ComponentType[] All =
    {
        ComponentType<T0>.Value, ComponentType<T1>.Value, ComponentType<T2>.Value,
        ComponentType<T3>.Value, ComponentType<T4>.Value, ComponentType<T5>.Value,
    };

    /// <summary>Base types plus the tags selected by the bits of <paramref name="archetypeNumber"/>.</summary>
    public static ComponentType[] With(ComponentType[] baseTypes, int archetypeNumber)
    {
        var list = new List<ComponentType>(baseTypes);
        for (int bit = 0; bit < All.Length; bit++)
            if ((archetypeNumber & (1 << bit)) != 0) list.Add(All[bit]);
        return list.ToArray();
    }
}

public struct MoveJob : IForEach<Position, Velocity>
{
    public void Execute(ref Position p, ref Velocity v)
    {
        p.X += v.X; p.Y += v.Y; p.Z += v.Z;
    }
}

public struct InitVelocityJob : IForEach<Velocity>
{
    public void Execute(ref Velocity v)
    {
        v.X = 1f; v.Y = 0.5f; v.Z = 0.25f;
    }
}
