using Frent.HeadToHead.Libraries;

namespace Frent.HeadToHead;

/// <summary>The five libraries, by the benchmark method name used for each.</summary>
public static class Libs
{
    public const string FrentMaster = nameof(FrentMaster);
    public const string FrentBranch = nameof(FrentBranch);
    public const string FrentNative = nameof(FrentNative);
    public const string Arch = nameof(Arch);
    public const string Friflo = nameof(Friflo);

    public static readonly string[] All = [FrentMaster, FrentBranch, FrentNative, Arch, Friflo];

    public static IEcsBench Create(string name) => name switch
    {
        FrentMaster => new FrentMasterImpl.FrentBench(),
        FrentBranch => new FrentBranchImpl.FrentBench(),
        FrentNative => new NativeBench(),
        Arch => new ArchBench(),
        Friflo => new FrifloBench(),
        _ => throw new ArgumentException($"unknown library '{name}'", nameof(name)),
    };
}

/// <summary>Correctness checks that throw (and so fail the benchmark case) on any mismatch.</summary>
public static class Verify
{
    /// <summary>Sum of X + Y + Z for Position(i, 0, 0), i = 0..n-1, after <paramref name="passes"/> passes of p += (1, 1, 1).</summary>
    public static double ExpectedChecksum(int n, int passes) => (double)n * (n - 1) / 2 + 3.0 * n * passes;

    public static void Equal(double expected, double actual, string what, IEcsBench lib, int n)
    {
        if (expected != actual)
            throw new InvalidOperationException($"CORRECTNESS FAILURE [{lib.Name}, N={n:N0}] {what}: expected {expected:R}, got {actual:R}");
    }

    /// <summary>Runs every scenario once on fresh worlds and checks the results. Leaves no world behind.</summary>
    public static void All(IEcsBench lib, int n, bool includeParallel = true)
    {
        CreateDestroyAndIterate(lib, n);
        AddRemove(lib, n);
        QueryWide(lib, n);
        if (lib.HasBulk) Bulk(lib, n);
        if (includeParallel && lib.HasParallel) Parallel(lib, n);
    }

    public static void CreateDestroyAndIterate(IEcsBench lib, int n)
    {
        lib.Reserve(n);
        lib.NewWorld();
        lib.CreateStored(n);
        Equal(n, lib.EntityCount, "entity count after create", lib, n);
        lib.PrepareIterate();
        Equal(ExpectedChecksum(n, 0), lib.Checksum(), "checksum after create", lib, n);
        lib.Iterate();
        Equal(ExpectedChecksum(n, 1), lib.Checksum(), "checksum after one Iterate", lib, n);
        Equal(1f, lib.Probe(), "probe (entity 0 Position.X) after one Iterate", lib, n);
        lib.DestroyStored();
        Equal(0, lib.EntityCount, "entity count after destroy", lib, n);
        lib.DisposeWorld();
    }

    public static void AddRemove(IEcsBench lib, int n)
    {
        lib.Reserve(n);
        lib.NewWorld();
        lib.CreateStored(n);
        lib.AddHealthStored();
        Equal(n, lib.CountHealth(), "entities with Health after add", lib, n);
        Equal(n, lib.EntityCount, "entity count after add", lib, n);
        lib.RemoveHealthStored();
        Equal(0, lib.CountHealth(), "entities with Health after remove", lib, n);
        Equal(n, lib.EntityCount, "entity count after remove", lib, n);
        Equal(ExpectedChecksum(n, 0), lib.Checksum(), "checksum after add/remove (component data must survive the moves)", lib, n);
        lib.DisposeWorld();
    }

    public static void QueryWide(IEcsBench lib, int n)
    {
        lib.Reserve(n);
        lib.NewWorld();
        lib.CreateStored(n);
        lib.PrepareQueryWide();
        lib.TagByQuery();
        Equal(n, lib.CountTagged(), "tagged entities after tag-by-query", lib, n);
        lib.UntagByQuery();
        Equal(0, lib.CountTagged(), "tagged entities after untag-by-query", lib, n);
        Equal(n, lib.EntityCount, "entity count after query-wide tag/untag", lib, n);
        Equal(ExpectedChecksum(n, 0), lib.Checksum(), "checksum after query-wide tag/untag", lib, n);
        lib.DisposeWorld();
    }

    public static void Bulk(IEcsBench lib, int n)
    {
        lib.Reserve(n);
        lib.NewWorld();
        lib.PrepareBulk();
        lib.CreateBulk(n);
        Equal(n, lib.EntityCount, "entity count after bulk create", lib, n);
        Equal(0, lib.Checksum(), "checksum after bulk create (zeroed components)", lib, n);
        lib.DestroyBulk();
        Equal(0, lib.EntityCount, "entity count after bulk destroy", lib, n);
        lib.DisposeWorld();
    }

    public static void Parallel(IEcsBench lib, int n)
    {
        lib.PopulateParallel(n);
        lib.PrepareParallel();
        Equal(ExpectedChecksum(n, 0), lib.ChecksumParallel(), "checksum of the parallel world", lib, n);
        lib.IterateParallel();
        Equal(ExpectedChecksum(n, 1), lib.ChecksumParallel(), "checksum after one parallel Iterate", lib, n);
        lib.IterateParallel();
        Equal(ExpectedChecksum(n, 2), lib.ChecksumParallel(), "checksum after two parallel Iterates", lib, n);
        lib.DisposeWorld();
    }
}
