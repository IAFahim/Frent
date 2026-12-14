namespace Frent.Native.Benchmarks;

public struct Position
{
    public float X, Y, Z;
}

public struct Velocity
{
    public float X, Y, Z;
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
