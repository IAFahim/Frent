using Frent.Collections;
using Frent.Core;
using Frent.Core.Archetypes;
using Frent.Updating;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Frent;

partial class World
{
    /*  
     *  This file contains all core functions related to structual changes on the world
     *  The only core structual change function not here is the normal create function, since it needs to be source generated
     *  These functions take all the data it needs, with no validation that an entity is alive
     */

    internal void RemoveArchetypicalComponent(Entity entity, ref EntityLocation lookup, ComponentID componentID)
    {
        Archetype destination = RemoveComponentLookup.FindAdjacentArchetypeID(componentID, lookup.ArchetypeID, this, ArchetypeEdgeType.RemoveComponent)
            .Archetype(this);

        MoveEntityToArchetypeRemove(entity, ref lookup, destination);
    }

    internal void AddArchetypicalComponent(Entity entity, ref EntityLocation lookup, ComponentID componentID, out EntityLocation entityLocation, out Archetype destination)
    {
        destination = AddComponentLookup.FindAdjacentArchetypeID(componentID, lookup.ArchetypeID, this, ArchetypeEdgeType.AddComponent)
            .Archetype(this);

        MoveEntityToArchetypeAdd(entity, ref lookup, out entityLocation, destination);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void MoveEntityToArchetypeAdd(Entity entity, ref EntityLocation currentLookup, out EntityLocation nextLocation, Archetype destination)
    {
        Debug.Assert(currentLookup.Archetype.Components.Length < destination.Components.Length);
        MoveEntityToArchetypeCore(entity, ref currentLookup, out nextLocation, destination);
    }

    /// <remarks>
    /// Does not handle events. Calls Destroy implicitly
    /// </remarks>>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void MoveEntityToArchetypeRemove(Entity entity, ref EntityLocation currentLookup, Archetype destination)
    {
        Debug.Assert(currentLookup.Archetype.Components.Length > destination.Components.Length);
        MoveEntityToArchetypeCore(entity, ref currentLookup, out _, destination);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void MoveEntityToArchetypeIso(Entity entity, ref EntityLocation currentLookup, Archetype destination)
    {
        Debug.Assert(currentLookup.Archetype.Components.Length == destination.Components.Length);
        MoveEntityToArchetypeCore(entity, ref currentLookup, out _, destination);
    }

    /// <summary>
    /// Moves an entity's row from its current archetype to <paramref name="destination"/>.
    /// Components in both archetypes are moved, components only in the source are destroyed (destroyer called),
    /// components only in the destination are left for the caller to write.
    /// </summary>
    [SkipLocalsInit]
    private void MoveEntityToArchetypeCore(Entity entity, ref EntityLocation currentLookup, out EntityLocation nextLocation, Archetype destination)
    {
        //NOTE: when moving EntityLocation between archetypes, version and flags cannot change
        Archetype from = currentLookup.Archetype;
        ArchetypeMovePlan plan = from.GetMovePlan(destination);
        int row = currentLookup.Index;

        destination.CreateEntityLocation(currentLookup.Flags, out nextLocation).Init(entity);
        nextLocation.Version = currentLookup.Version;

        Archetype.CopyBitset(from, destination, row, nextLocation.Index);

        EntityIDOnly movedDown = from.DeleteEntityFromEntityArray(row, out int deletedIndex);

        Archetype.MoveLinks(this, from, destination, row, deletedIndex, nextLocation.Index);

        plan.Execute(from, row, deletedIndex, nextLocation.Index);

        ref var displacedEntityLocation = ref EntityTable.UnsafeIndexNoResize(movedDown.ID);
        // displacedEntityLocation.Archetype = currentLookup.Archetype;
        displacedEntityLocation.Index = row;

        currentLookup.ArchetypeSlot = destination.RegistrySlot;
        currentLookup.Index = nextLocation.Index;
    }

    #region Delete
    //Delete
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void DeleteEntity(Entity entity, ref EntityLocation entityLocation)
    {
        EntityFlags check = entityLocation.Flags | WorldEventFlags;
        if ((check & EntityFlags.Events) != 0)
        {
            if (!InvokeDeleteEvents(entity, entityLocation))
                return;
            entityLocation = ref EntityTable.UnsafeIndexNoResize(entity.EntityID);
        }
        DeleteEntityWithoutEvents(entity, ref entityLocation);
    }

    //let the jit decide whether or not to inline
    private bool InvokeDeleteEvents(Entity entity, EntityLocation entityLocation)
    {
        EntityDeletedEvent.Invoke(entity);
        if (EntityTable.UnsafeIndexNoResize(entity.EntityID).Version != entity.EntityVersion)
            return false;

        if (entityLocation.HasFlag(EntityFlags.OnDelete))
        {
            foreach (var @event in EventLookup.GetValueRefOrNullRef(entity.EntityIDOnly).Delete.AsSpan())
            {
                @event.Invoke(entity);
                if (EntityTable.UnsafeIndexNoResize(entity.EntityID).Version != entity.EntityVersion)
                    return false;
            }
        }
        EventLookup.Remove(entity.EntityIDOnly);
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void DeleteEntityWithoutEvents(Entity entity, ref EntityLocation currentLookup)
    {
        if (currentLookup.HasFlag(EntityFlags.HasHadSparseComponents))
        {
            CleanupSparseComponents(entity, ref currentLookup);
            currentLookup = ref EntityTable.UnsafeIndexNoResize(entity.EntityID);
        }

        // entity is guaranteed to be alive here
        // entity is alive; Archetype is not null
        if (currentLookup.HasFlag(EntityFlags.HasHadLinks))
        {
            int worldLinkId = currentLookup.Archetype.GetExistingLinkID(currentLookup.Index);
            UnlinkAll(worldLinkId);
            RecycleLinkID(worldLinkId);
        }
        EntityIDOnly replacedEntity = currentLookup.Archetype!.DeleteEntity(this, currentLookup.Index);

        Debug.Assert(replacedEntity.ID < EntityTable.Capacity);
        Debug.Assert(entity.EntityID < EntityTable.Capacity);

        currentLookup = ref EntityTable.UnsafeIndexNoResize(entity.EntityID);
        ref var replaced = ref EntityTable.UnsafeIndexNoResize(replacedEntity.ID);
        replaced.Index = currentLookup.Index;
        // replaced.Archetype = currentLookup.Archetype;

        currentLookup.ArchetypeSlot = 0;
        currentLookup.Version++;

        if (currentLookup.Version != ushort.MaxValue)
        {
            // don't let versions overflow
            // add entity to free list
            _freeListCount++;
            currentLookup.Index = _freelist;
            _freelist = entity.EntityID;
        }
    }

    internal void RemoveEntityPlaceholder(ref EntityLocation currentLookup)
    {
        if (currentLookup.HasFlag(EntityFlags.HasHadLinks))
        {
            int worldLinkId = currentLookup.Archetype.GetExistingLinkID(currentLookup.Index);
            UnlinkAll(worldLinkId);
            RecycleLinkID(worldLinkId);
        }
        EntityIDOnly replacedEntity = currentLookup.Archetype!.DeleteEntity(this, currentLookup.Index);

        ref var replaced = ref EntityTable.UnsafeIndexNoResize(replacedEntity.ID);
        replaced.Index = currentLookup.Index;
        // replaced.Archetype = currentLookup.Archetype;
    }

    internal void CleanupSparseComponents(Entity entity, ref EntityLocation currentLookup)
    {
        var bitset = currentLookup.ReadBitset();

        Span<ComponentSparseSetBase> lookup = WorldSparseSetTable.AsSpan();
        foreach (int offset in bitset)
        {
            var set = lookup.UnsafeSpanIndex(offset);
            set.Remove(entity.EntityID, true);
        }
    }
    #endregion
}
