namespace Frent.HeadToHead;

/// <summary>
/// One ECS library behind a common set of scenario steps. Every implementation keeps at most one world.
/// Entities are created as Position(i, 0, 0) + Velocity(1, 1, 1) for i = 0..n-1 (memory mode uses i = start..).
/// The hot loops live inside each implementation, so the interface call costs one virtual call per N operations.
/// </summary>
public interface IEcsBench : IDisposable
{
    /// <summary>Display name, e.g. "Arch".</summary>
    string Name { get; }

    /// <summary>The API used for each scenario, for the report.</summary>
    IReadOnlyDictionary<string, string> Apis { get; }

    /// <summary>Disposes any current world and creates a fresh, empty one.</summary>
    void NewWorld();

    /// <summary>Disposes the current world, if any.</summary>
    void DisposeWorld();

    /// <summary>Live entities in the world.</summary>
    int EntityCount { get; }

    // ---- population / CreateDestroy -------------------------------------------------------------

    /// <summary>Makes sure the handle array can hold <paramref name="n"/> entities (allocates outside timed code).</summary>
    void Reserve(int n);

    /// <summary>Creates n entities one by one (per-entity API) and stores their handles.</summary>
    void CreateStored(int n);

    /// <summary>Destroys every stored entity one by one (per-entity API).</summary>
    void DestroyStored();

    /// <summary>Creates n entities without keeping handles (memory mode); values Position(start + i, 0, 0).</summary>
    void CreateUnstored(int start, int n);

    /// <summary>True when the library has a bulk create API.</summary>
    bool HasBulk { get; }

    /// <summary>Looks up archetypes/queries the bulk API needs, outside the timed region.</summary>
    void PrepareBulk() { }

    /// <summary>Creates n zero-initialised Position+Velocity entities with the bulk API.</summary>
    void CreateBulk(int n);

    /// <summary>Destroys all Position+Velocity entities with the bulk API (or per entity when there is none; see Apis).</summary>
    void DestroyBulk();

    // ---- Iterate -------------------------------------------------------------------------------

    /// <summary>Builds queries and anything else Iterate needs; call after the world is populated.</summary>
    void PrepareIterate();

    /// <summary>One pass p += v over all entities, single thread.</summary>
    void Iterate();

    /// <summary>Sum of X + Y + Z over all Positions, read through the library's own query API.</summary>
    double Checksum();

    /// <summary>A cheap value read from one entity, returned from benchmarks so the work cannot be dropped.</summary>
    float Probe();

    // ---- MultithreadIterate --------------------------------------------------------------------

    /// <summary>True when the library has its own parallel iteration API.</summary>
    bool HasParallel { get; }

    /// <summary>Creates a fresh world for the parallel scenario with n entities (some libraries need different component types).</summary>
    void PopulateParallel(int n);

    /// <summary>Builds the parallel job/scheduler; call after PopulateParallel.</summary>
    void PrepareParallel();

    /// <summary>One pass p += v over all entities spread over all cores.</summary>
    void IterateParallel();

    /// <summary>Checksum of the parallel world.</summary>
    double ChecksumParallel();

    // ---- AddRemove -----------------------------------------------------------------------------

    /// <summary>Adds Health to every stored entity, one by one.</summary>
    void AddHealthStored();

    /// <summary>Removes Health from every stored entity, one by one.</summary>
    void RemoveHealthStored();

    /// <summary>Entities that have Health.</summary>
    int CountHealth();

    // ---- QueryWide -----------------------------------------------------------------------------

    /// <summary>Builds the queries for the tag scenario; call after the world is populated.</summary>
    void PrepareQueryWide();

    /// <summary>Adds the Tag to every entity that matches Position without Tag, with the library's by-query API.</summary>
    void TagByQuery();

    /// <summary>Removes the Tag from every entity that matches Position with Tag, with the library's by-query API.</summary>
    void UntagByQuery();

    /// <summary>Entities that have the Tag.</summary>
    int CountTagged();
}
