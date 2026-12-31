using Frent.Collections;
using Frent.Components;
using Frent.Core;
using Frent.Core.Archetypes;
using Frent.Updating;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace Frent.Marshalling;

/// <summary>
/// Unsafe methods to write even faster code! Users are expected to know what they are doing and improper usage can result in corrupting world state and segfaults.
/// </summary>
/// <remarks>The APIs in this class are less stable, as many depend on implementation details.</remarks>
public static class WorldMarshal
{
    /// <summary>
    /// Gets a component of an entity, without checking if the entity has the component or if the world belongs to the entity.
    /// </summary>
    /// <remarks>Component must be an archetypical component.</remarks>
    /// <returns>A reference to the component in memory.</returns>
    public static ref T GetComponent<T>(World world, Entity entity) => ref Get<T>(world, entity.EntityID);

    /// <summary>
    /// Gets raw span over the entire buffer of a component type for an archetype.
    /// </summary>
    /// <typeparam name="T">The type of component to get.</typeparam>
    /// <param name="world">The world that the entity belongs to.</param>
    /// <param name="entity">The entity whose component buffer to get.</param>
    /// <param name="index">The index of the entity's component.</param>
    /// <remarks>Component must be an archetypical component.</remarks>
    /// <returns>The entire unsliced raw buffer. May be larger than the number of entities in an archetype.</returns>
    public static Span<T> GetRawBuffer<T>(World world, Entity entity, out int index)
    {
        EntityLocation location = world.EntityTable.UnsafeIndexNoResize(entity.EntityID);
        index = location.Index;
        return location.Archetype.GetComponentStorage<T>().AsSpan<T>(location.Archetype.Capacity);
    }

    /// <summary>
    /// Gets a component of an entity from a raw entityID.
    /// </summary>
    /// <remarks>Component must be an archetypical component.</remarks>
    /// <returns>A reference to the component in memory.</returns>
    public static ref T Get<T>(World world, int entityID)
    {
        EntityLocation location = world.EntityTable.UnsafeIndexNoResize(entityID);

        Archetype archetype = location.Archetype;

        int compIndex = archetype.GetComponentIndex<T>();

        //Components[0] null; trap
        ComponentStorageRecord storage = archetype.Components.UnsafeArrayIndex(compIndex);
        return ref storage.UnsafeIndex<T>(location.Index);
    }

    /// <summary>Gets the live sparse rows, including rows appended during an update.</summary>
    /// <remarks>
    /// Reacquire row indexes and component references after structural changes. Do not retain either beyond the callback that obtained them.
    /// This view does not make references stable when a standalone query callback grows a sparse set.
    /// </remarks>
    public static SparseRows<T> GetSparseRows<T>(World world) where T : ISparseComponent
    {
        int index = Component<T>.SparseSetComponentIndex;
        return new SparseRows<T>((ComponentSparseSet<T>)world.WorldSparseSetTable[index]);
    }

    /// <summary>A stack-only view of live sparse rows. It does not own or copy the component data.</summary>
    /// <remarks>Structural changes can invalidate row indexes and references returned by this view.</remarks>
    public readonly ref struct SparseRows<T> where T : ISparseComponent
    {
        private readonly ComponentSparseSet<T>? _set;
        internal SparseRows(ComponentSparseSet<T> set) => _set = set;

        /// <summary>The number of live rows.</summary>
        public int Count => _set?.Count ?? 0;

        /// <summary>Whether a fresh contiguous raw span is available.</summary>
        public bool IsContiguous => _set is not null && !_set.IsSplit;

        /// <summary>Reads or writes the actual component at the given live row.</summary>
        public ref T this[int row]
        {
            get
            {
                if ((uint)row >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(row));
                return ref _set!.DenseRow(row);
            }
        }

        /// <summary>Gets the raw entity ID for a live row.</summary>
        public int EntityIdAt(int row)
        {
            if ((uint)row >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(row));
            return _set!.IDSpan()[row];
        }

        /// <summary>Finds the current row for a raw entity ID, or minus one if absent.</summary>
        public int IndexOfId(int id)
        {
            if (_set is null) return -1;
            var sparse = _set.SparseSpan();
            if ((uint)id >= (uint)sparse.Length) return -1;
            int row = sparse[id];
            return (uint)row < (uint)Count ? row : -1;
        }
    }

    /// <summary>
    /// Gets the raw sparse set data for a component from a world.
    /// </summary>
    /// <typeparam name="T">The type of component to get/</typeparam>
    /// <param name="world">The world to get the sparse set from.</param>
    /// <param name="components">The raw unsliced buffer of components.</param>
    /// <param name="ids">A record of which entity a component belongs to in the <paramref name="components"/> span.</param>
    /// <param name="sparse">A mapping from an entity's id to the component index in the <paramref name="components"/> span.</param>
    /// <returns>The number of entities with a component of type <typeparamref name="T"/> in the <paramref name="world"/>.</returns>
    /// <remarks>
    /// Discard the returned spans after a structural change or when the callback that obtained them returns.
    /// If an update callback has just grown this set, this call moves its rows, so later writes to that callback's receiver or arguments of type <typeparamref name="T"/> are lost. <see cref="GetSparseRows{T}(World)"/> avoids that.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><see cref="World.UseStableSparseUpdates"/> is on and an update has split this set. Use <see cref="GetSparseRows{T}(World)"/> for writable access.</exception>
    public static int GetSparseSet<T>(World world, out Span<T> components, out Span<int> ids, out Span<int> sparse)
        where T : ISparseComponent
    {
        int index = Component<T>.SparseSetComponentIndex;
        ComponentSparseSet<T> set = UnsafeExtensions.UnsafeCast<ComponentSparseSet<T>>(world.WorldSparseSetTable[index]);
        set.MakeContiguous(world, "Sparse rows are split during an update.");
        set.EnsureInitialStorage();
        components = set.Dense;
        ids = set.IDSpan();
        sparse = set.SparseSpan();
        return set.Count;
    }

    /// <summary>
    /// Creates an entity with a specific ID. 
    /// </summary>
    /// <remarks>Can create holes in the entity table!</remarks>
    /// <returns>An <see cref="Entity"/> instance.</returns>
    public static Entity CreateEntityWithID(World world, int entityId)
    {
        ref EntityLocation entityLoc = ref world.EntityTable[entityId];

        if (entityLoc.Archetype is not null)
            throw new InvalidOperationException("Entity with this Id exists already.");

        world.NextEntityID = Math.Max(world.NextEntityID, entityId + 1);

        ref EntityIDOnly archetypeRecord = ref world.DefaultArchetype.CreateEntityLocation(EntityFlags.None, out entityLoc);

        Entity result = new(world.WorldID, entityLoc.Version, entityId);
        archetypeRecord.Init(result);

        return result;
    }

    /// <summary>
    /// Copies an entity and its component data into another world.
    /// </summary>
    /// <param name="destinationWorld">The world that receives the copied entity.</param>
    /// <param name="entity">The entity to copy.</param>
    /// <param name="callIniters">Whether to invoke init callbacks on copied components.</param>
    /// <param name="callEvents">Whether to invoke the destination world's entity created event.</param>
    /// <returns>The copied entity in <paramref name="destinationWorld"/>.</returns>
    /// <remarks>When structural changes are disallowed on <paramref name="destinationWorld"/>, the copy is deferred like <see cref="World.Create()"/> and materializes when the active update or enumeration ends.</remarks>
    public static Entity MoveEntityAcrossWorlds(World destinationWorld, Entity entity, bool callIniters, bool callEvents)
    {
        EntityLocation eloc = entity.AssertIsAlive(out World sourceWorld);
        if (sourceWorld == destinationWorld)
            return entity;
        return destinationWorld.CopyEntityFrom(sourceWorld, eloc, entity.EntityID, callIniters, callEvents);
    }
}
