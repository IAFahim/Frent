using BenchmarkDotNet.Attributes;
using Frent.Components;
using Frent.Systems;

namespace Frent.Baseline;

[MemoryDiagnoser]
public class RowMoves
{
    const int Count = 16384;
    private readonly Entity[] rows = new Entity[Count];
    private World world = null!;

    public readonly record struct Flag(int Value) : ISparseComponent;
    public struct Edge : ILink;

    [IterationSetup]
    public void Setup()
    {
        world = new();
        var warm = world.Create(new A(-1));
        warm.Add(default(Extra));
        world.EnsureCapacity(warm.Type, Count);
        warm.Delete();
        for (int i = 0; i < Count; i++)
            rows[i] = world.Create(new A(i), new Flag(~i));
        for (int i = 0; i < Count; i += 2)
            rows[i].Link<Edge>(rows[i + 1]);
    }

    [Benchmark]
    public void MoveLinkedSparse()
    {
        foreach (var row in rows)
            row.Add(default(Extra));
    }

    [IterationCleanup]
    public void Verify()
    {
        try
        {
            int matched = 0;
            var query = world.CreateQuery().With<A>().With<Flag>().With<Extra>().Build();
            foreach (var row in query.EnumerateWithEntities())
            {
                int i = row.Get<A>().Value;
                if (row != rows[i] || row.Get<Flag>().Value != ~i ||
                    ((i & 1) == 0 && !row.HasOutgoingLink<Edge>(rows[i + 1])))
                    throw new InvalidOperationException();
                matched++;
            }
            if (matched != Count || world.EntityCount != Count)
                throw new InvalidOperationException();
        }
        finally
        {
            world.Dispose();
        }
    }
}
