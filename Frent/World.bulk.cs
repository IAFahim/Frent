using Frent.Collections;
using Frent.Core;
using Frent.Core.Archetypes;
using Frent.Systems;
using System.Buffers;
using System.Runtime.CompilerServices;

namespace Frent;

// By-query structural changes (Query.Tag<T>, Query.Untag<T>, Query.AddComponent<T>, Query.RemoveComponent<T>, Query.DeleteAll).
//
// Fast path (structural changes allowed, no sparse rules on the query, archetypical component or tag):
//  1. plan: for every matching archetype that needs the change, find the destination through the world's edge cache
//  2. pre callbacks (remove, delete): events per entity, then destroyers, while structural changes are deferred
//  3. move: each archetype moves all of its rows at once (Archetype.MoveRowsTo / RemoveFrontRows): one block copy per column,
//     or a buffer swap for tag-only changes into an empty archetype, and one pass over the entity table
//  4. post callbacks (add, tag, untag): initers and events per entity, still deferred
// Callbacks run in query order (archetype by archetype, row by row), and only when a callback or a subscriber exists.
// Structural changes made by callbacks are deferred until the whole operation is done, like during a query.
//
// When structural changes are not allowed (an active query or update), the operation is queued per entity on the world's
// command buffer for the entities the query matches now, as the per-entity calls would be.
// Queries with sparse rules, and sparse components, use the per-entity path.
partial class World
{
    private enum BulkKind : byte
    {
        AddTag,
        RemoveTag,
        AddComponent,
        RemoveComponent,
        Delete,
    }

    private struct BulkMove
    {
        public Archetype Source;
        public Archetype? Destination;
        public int Count;
        public int DestinationStart;
    }

    #region Tag / Untag
    internal void BulkTag<T>(QueryImpl query)
    {
        TagID tag = Core.Tag<T>.ID;
        if (!AllowStructualChanges || query.HasSparseRules)
        {
            Entity[] entities = CollectEntities(query, BulkKind.AddTag, tag.RawValue, out int count);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    Entity e = entities[i];
                    if (e.IsAlive && !e.Tagged(tag))
                        e.Tag<T>();
                }
            }
            finally
            {
                ArrayPool<Entity>.Shared.Return(entities);
            }
            return;
        }

        BulkMove[] moves = RentMoves(query);
        EnterDisallowState();
        try
        {
            int moveCount = PlanMoves(query, moves, BulkKind.AddTag, tag.RawValue);
            ExecuteMoves(moves, moveCount);

            if (Tagged.HasListeners || EventLookup.Count != 0)
            {
                for (int m = 0; m < moveCount; m++)
                {
                    ref BulkMove move = ref moves[m];
                    for (int row = move.DestinationStart, end = row + move.Count; row < end; row++)
                        InvokeTagEvents(ref Tagged, move.Destination!, row, tag, EntityFlags.Tagged, untag: false);
                }
            }
        }
        finally
        {
            ArrayPool<BulkMove>.Shared.Return(moves, clearArray: true);
            ExitDisallowState(null);
        }
    }

    internal void BulkUntag<T>(QueryImpl query)
    {
        TagID tag = Core.Tag<T>.ID;
        if (!AllowStructualChanges || query.HasSparseRules)
        {
            Entity[] entities = CollectEntities(query, BulkKind.RemoveTag, tag.RawValue, out int count);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    Entity e = entities[i];
                    if (e.IsAlive && e.Tagged(tag))
                        e.Untag<T>();
                }
            }
            finally
            {
                ArrayPool<Entity>.Shared.Return(entities);
            }
            return;
        }

        BulkMove[] moves = RentMoves(query);
        EnterDisallowState();
        try
        {
            int moveCount = PlanMoves(query, moves, BulkKind.RemoveTag, tag.RawValue);
            ExecuteMoves(moves, moveCount);

            if (Untagged.HasListeners || EventLookup.Count != 0)
            {
                for (int m = 0; m < moveCount; m++)
                {
                    ref BulkMove move = ref moves[m];
                    for (int row = move.DestinationStart, end = row + move.Count; row < end; row++)
                        InvokeTagEvents(ref Untagged, move.Destination!, row, tag, EntityFlags.Untagged, untag: true);
                }
            }
        }
        finally
        {
            ArrayPool<BulkMove>.Shared.Return(moves, clearArray: true);
            ExitDisallowState(null);
        }
    }

    // same order as Entity.Tag<T> / Entity.Untag<T>: world event, then the entity's own events
    private void InvokeTagEvents(ref TagEvent worldEvent, Archetype archetype, int row, TagID tag, EntityFlags flag, bool untag)
    {
        EntityIDOnly id = archetype.GetEntitySpan()[row];
        Entity entity = id.ToEntity(this);
        worldEvent.Invoke(entity, tag);
        if (EntityTable.UnsafeIndexNoResize(id.ID).HasFlag(flag))
        {
            ref var events = ref EventLookup.GetValueRefOrNullRef(id);
            if (!Unsafe.IsNullRef(ref events))
                (untag ? events.Untag : events.Tag).Invoke(entity, tag);
        }
    }
    #endregion

    #region Add / Remove
    internal void BulkAdd<T>(QueryImpl query, in T value)
    {
        ComponentID component = Component<T>.ID;
        if (!AllowStructualChanges || query.HasSparseRules || Component<T>.IsSparseComponent)
        {
            Entity[] entities = CollectEntities(query, BulkKind.AddComponent, component.RawIndex, out int count);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    Entity e = entities[i];
                    if (e.IsAlive && !e.Has<T>())
                        e.Add<T>(value);
                }
            }
            finally
            {
                ArrayPool<Entity>.Shared.Return(entities);
            }
            return;
        }

        BulkMove[] moves = RentMoves(query);
        EnterDisallowState();
        try
        {
            int moveCount = PlanMoves(query, moves, BulkKind.AddComponent, component.RawIndex);
            for (int m = 0; m < moveCount; m++)
            {
                ref BulkMove move = ref moves[m];
                move.DestinationStart = move.Source.MoveRowsTo(this, move.Destination!, move.Count);
                move.Destination!.GetComponentStorage<T>()
                    .AsSpan<T>(move.DestinationStart + move.Count)
                    .Slice(move.DestinationStart)
                    .Fill(value);
            }

            if (Component<T>.Initer is not null || ComponentAddedEvent.HasListeners || EventLookup.Count != 0)
            {
                for (int m = 0; m < moveCount; m++)
                {
                    ref BulkMove move = ref moves[m];
                    for (int row = move.DestinationStart, end = row + move.Count; row < end; row++)
                        InvokeAddCallbacks<T>(move.Destination!, row);
                }
            }
        }
        finally
        {
            ArrayPool<BulkMove>.Shared.Return(moves, clearArray: true);
            ExitDisallowState(null);
        }
    }

    // same order as Entity.Add<T>: initer, world event, then the entity's own events
    private void InvokeAddCallbacks<T>(Archetype archetype, int row)
    {
        EntityIDOnly id = archetype.GetEntitySpan()[row];
        Entity entity = id.ToEntity(this);
        Component<T>.Initer?.Invoke(entity, ref Unsafe.Add(ref archetype.GetComponentDataReference<T>(), row));

        EntityFlags flags = EntityTable.UnsafeIndexNoResize(id.ID).Flags;
        if (!EntityLocation.HasEventFlag(flags | WorldEventFlags, EntityFlags.AddComp | EntityFlags.AddGenericComp))
            return;

        if (ComponentAddedEvent.HasListeners)
            ComponentAddedEvent.InvokeInternal(entity, Component<T>.ID);

        if (EntityLocation.HasEventFlag(flags, EntityFlags.AddComp | EntityFlags.AddGenericComp))
        {
            ref var events = ref EventLookup.GetValueRefOrNullRef(id);
            events.Add.NormalEvent.Invoke(entity, Component<T>.ID);
            if (EntityLocation.HasEventFlag(flags, EntityFlags.AddGenericComp))
                events.Add.GenericEvent!.Invoke(entity, ref Unsafe.Add(ref archetype.GetComponentDataReference<T>(), row));
        }
    }

    internal void BulkRemove<T>(QueryImpl query)
    {
        ComponentID component = Component<T>.ID;
        if (!AllowStructualChanges || query.HasSparseRules || Component<T>.IsSparseComponent)
        {
            Entity[] entities = CollectEntities(query, BulkKind.RemoveComponent, component.RawIndex, out int count);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    Entity e = entities[i];
                    if (e.IsAlive && e.Has<T>())
                        e.Remove<T>();
                }
            }
            finally
            {
                ArrayPool<Entity>.Shared.Return(entities);
            }
            return;
        }

        BulkMove[] moves = RentMoves(query);
        EnterDisallowState();
        try
        {
            int moveCount = PlanMoves(query, moves, BulkKind.RemoveComponent, component.RawIndex);

            // same order as Entity.Remove<T>: world event, the entity's own events, then the destroyer
            if (ComponentRemovedEvent.HasListeners || EventLookup.Count != 0)
            {
                for (int m = 0; m < moveCount; m++)
                {
                    ref BulkMove move = ref moves[m];
                    for (int row = 0; row < move.Count; row++)
                        InvokeRemoveEvents<T>(move.Source, row);
                }
            }

            if (Component<T>.Destroyer is { } destroyer)
            {
                for (int m = 0; m < moveCount; m++)
                {
                    ref BulkMove move = ref moves[m];
                    ref T first = ref move.Source.GetComponentDataReference<T>();
                    for (int row = 0; row < move.Count; row++)
                        destroyer.Invoke(ref Unsafe.Add(ref first, row));
                }
            }

            ResolvePendingCreationsForBulk();
            ExecuteMoves(moves, moveCount);
        }
        finally
        {
            ArrayPool<BulkMove>.Shared.Return(moves, clearArray: true);
            ExitDisallowState(null);
        }
    }

    private void InvokeRemoveEvents<T>(Archetype archetype, int row)
    {
        EntityIDOnly id = archetype.GetEntitySpan()[row];
        EntityFlags flags = EntityTable.UnsafeIndexNoResize(id.ID).Flags;
        if (!EntityLocation.HasEventFlag(flags | WorldEventFlags, EntityFlags.RemoveComp | EntityFlags.RemoveGenericComp))
            return;

        Entity entity = id.ToEntity(this);
        if (ComponentRemovedEvent.HasListeners)
            ComponentRemovedEvent.InvokeInternal(entity, Component<T>.ID);

        if (EntityLocation.HasEventFlag(flags, EntityFlags.RemoveComp | EntityFlags.RemoveGenericComp))
        {
            ref var events = ref EventLookup.GetValueRefOrNullRef(id);
            events.Remove.NormalEvent.Invoke(entity, Component<T>.ID);
            if (EntityLocation.HasEventFlag(flags, EntityFlags.RemoveGenericComp))
                events.Remove.GenericEvent!.Invoke(entity, ref Unsafe.Add(ref archetype.GetComponentDataReference<T>(), row));
        }
    }
    #endregion

    #region Delete
    internal void BulkDelete(QueryImpl query)
    {
        if (!AllowStructualChanges || query.HasSparseRules)
        {
            Entity[] entities = CollectEntities(query, BulkKind.Delete, 0, out int count);
            try
            {
                for (int i = 0; i < count; i++)
                    entities[i].Delete();
            }
            finally
            {
                ArrayPool<Entity>.Shared.Return(entities);
            }
            return;
        }

        BulkMove[] moves = RentMoves(query);
        EnterDisallowState();
        try
        {
            int moveCount = PlanMoves(query, moves, BulkKind.Delete, 0);

            // same order as Entity.Delete: world event, then the entity's own delete events
            if (EntityDeletedEvent.HasListeners || EventLookup.Count != 0)
            {
                for (int m = 0; m < moveCount; m++)
                {
                    ref BulkMove move = ref moves[m];
                    for (int row = 0; row < move.Count; row++)
                        InvokeDeleteEventsForBulk(move.Source, row);
                }
            }

            // then per entity: sparse components, links, destroyers (in the per-entity column order), and the entity table
            for (int m = 0; m < moveCount; m++)
            {
                ref BulkMove move = ref moves[m];
                DeleteRowsForBulk(move.Source, move.Count);
            }

            ResolvePendingCreationsForBulk();

            for (int m = 0; m < moveCount; m++)
            {
                ref BulkMove move = ref moves[m];
                move.Source.RemoveFrontRows(this, move.Count);
            }
        }
        finally
        {
            ArrayPool<BulkMove>.Shared.Return(moves, clearArray: true);
            ExitDisallowState(null);
        }
    }

    private void InvokeDeleteEventsForBulk(Archetype archetype, int row)
    {
        EntityIDOnly id = archetype.GetEntitySpan()[row];
        EntityFlags flags = EntityTable.UnsafeIndexNoResize(id.ID).Flags;
        if (((flags | WorldEventFlags) & EntityFlags.Events) == 0)
            return;

        Entity entity = id.ToEntity(this);
        EntityDeletedEvent.Invoke(entity);
        if ((flags & EntityFlags.OnDelete) != 0)
        {
            ref var events = ref EventLookup.GetValueRefOrNullRef(id);
            if (!Unsafe.IsNullRef(ref events))
            {
                foreach (var @event in events.Delete.AsSpan())
                    @event.Invoke(entity);
            }
        }
    }

    private void DeleteRowsForBulk(Archetype archetype, int count)
    {
        ArchetypeMovePlan? plan = archetype.DeletePlan;
        bool destroyers = plan?.DropsHaveDestroyers == true;
        bool hasEventRecords = EventLookup.Count != 0;
        for (int row = 0; row < count; row++)
        {
            EntityIDOnly id = archetype.GetEntitySpan()[row];
            ref EntityLocation location = ref EntityTable.UnsafeIndexNoResize(id.ID);
            EntityFlags flags = location.Flags;

            if (hasEventRecords && ((flags | WorldEventFlags) & EntityFlags.Events) != 0)
                EventLookup.Remove(id);

            if ((flags & EntityFlags.HasHadSparseComponents) != 0)
            {
                CleanupSparseComponents(id.ToEntity(this), ref location);
                location = ref EntityTable.UnsafeIndexNoResize(id.ID);
            }

            if ((flags & EntityFlags.HasHadLinks) != 0)
            {
                int worldLinkId = archetype.GetExistingLinkID(row);
                UnlinkAll(worldLinkId);
                RecycleLinkID(worldLinkId);
            }

            if (destroyers)
            {
                plan!.CallDropDestroyers(archetype, row);
                location = ref EntityTable.UnsafeIndexNoResize(id.ID);
            }

            location.ArchetypeSlot = 0;
            location.Version++;
            if (location.Version != ushort.MaxValue)
            {
                // don't let versions overflow; add the id to the free list
                _freeListCount++;
                location.Index = _freelist;
                _freelist = id.ID;
            }
        }
    }
    #endregion

    #region Shared
    private static BulkMove[] RentMoves(QueryImpl query) => ArrayPool<BulkMove>.Shared.Rent(Math.Max(1, query.ArchetypeCount));

    /// <summary>
    /// Records every archetype of the query that has rows and needs the change, with its destination.
    /// Archetypes created here (new destinations) are attached to the query after the ones that existed when the operation started, and are not visited.
    /// </summary>
    private int PlanMoves(QueryImpl query, BulkMove[] moves, BulkKind kind, ushort rawId)
    {
        int archetypeCount = Math.Min(query.ArchetypeCount, moves.Length);
        int moveCount = 0;
        for (int i = 0; i < archetypeCount; i++)
        {
            // re-read the span: finding a destination can create an archetype, which can grow the query's list
            Archetype source = query.AsSpan()[i];
            int rows = source.EntityCount;
            if (rows == 0 || !NeedsChange(source, kind, rawId))
                continue;

            ArchetypeID from = source.ID;
            Archetype? destination = kind switch
            {
                BulkKind.AddTag => AddTagLookup.FindAdjacentArchetypeID(new TagID(rawId), from, this, ArchetypeEdgeType.AddTag).Archetype(this),
                BulkKind.RemoveTag => RemoveTagLookup.FindAdjacentArchetypeID(new TagID(rawId), from, this, ArchetypeEdgeType.RemoveTag).Archetype(this),
                BulkKind.AddComponent => AddComponentLookup.FindAdjacentArchetypeID(new ComponentID(rawId), from, this, ArchetypeEdgeType.AddComponent).Archetype(this),
                BulkKind.RemoveComponent => RemoveComponentLookup.FindAdjacentArchetypeID(new ComponentID(rawId), from, this, ArchetypeEdgeType.RemoveComponent).Archetype(this),
                _ => null,
            };

            moves[moveCount++] = new BulkMove { Source = source, Destination = destination, Count = rows };
        }
        return moveCount;
    }

    private static bool NeedsChange(Archetype archetype, BulkKind kind, ushort rawId) => kind switch
    {
        BulkKind.AddTag => !archetype.HasTag(new TagID(rawId)),
        BulkKind.RemoveTag => archetype.HasTag(new TagID(rawId)),
        BulkKind.AddComponent => archetype.GetComponentIndex(new ComponentID(rawId)) == 0,
        BulkKind.RemoveComponent => archetype.GetComponentIndex(new ComponentID(rawId)) != 0,
        _ => true,
    };

    private void ExecuteMoves(BulkMove[] moves, int moveCount)
    {
        for (int m = 0; m < moveCount; m++)
        {
            ref BulkMove move = ref moves[m];
            move.DestinationStart = move.Source.MoveRowsTo(this, move.Destination!, move.Count);
        }
    }

    /// <summary>
    /// Places entities that callbacks created (deferred) during the pre callbacks, so the rows to move are dense before they move.
    /// New rows are appended after the rows the operation planned, so the planned row ranges stay valid.
    /// </summary>
    private void ResolvePendingCreationsForBulk()
    {
        if (DeferredCreationArchetypes.Count == 0)
            return;
        foreach (var (archetype, tmp, _) in DeferredCreationArchetypes.AsSpan())
            archetype.ResolveDeferredEntityCreations(this, tmp);
        DeferredCreationArchetypes.ClearWithoutClearingGCReferences();
        DeferredCreationEntities.Clear();
    }

    /// <summary>
    /// The entities the query matches now that need the change, in query order. For sparse components the per-row bitset decides.
    /// The returned array is rented from <see cref="ArrayPool{T}.Shared"/>.
    /// </summary>
    private Entity[] CollectEntities(QueryImpl query, BulkKind kind, ushort rawId, out int count)
    {
        int sparseIndex = 0;
        if (kind is BulkKind.AddComponent or BulkKind.RemoveComponent)
            sparseIndex = new ComponentID(rawId).SparseIndex;

        int total = 0;
        foreach (Archetype archetype in query.AsSpan())
            total += archetype.EntityCount;

        Entity[] result = ArrayPool<Entity>.Shared.Rent(Math.Max(1, total));
        count = 0;

        bool sparseRules = query.HasSparseRules;
        Bitset include = query.IncludeMask;
        Bitset exclude = query.ExcludeMask;

        foreach (Archetype archetype in query.AsSpan())
        {
            if (sparseIndex == 0 && !NeedsChange(archetype, kind, rawId))
                continue;

            Span<EntityIDOnly> rows = archetype.GetEntitySpan();
            for (int i = 0; i < rows.Length; i++)
            {
                if (sparseRules || sparseIndex != 0)
                {
                    ref readonly Bitset bits = ref archetype.GetBitsetNoLazy(i);
                    if (sparseRules && !Bitset.Filter(ref Unsafe.AsRef(in bits), include.AsVector(), exclude.AsVector()))
                        continue;
                    if (sparseIndex != 0 && bits.IsSet(sparseIndex) == (kind == BulkKind.AddComponent))
                        continue;
                }
                result[count++] = rows[i].ToEntity(this);
            }
        }
        return result;
    }
    #endregion
}
