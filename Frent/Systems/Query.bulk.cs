namespace Frent.Systems;

// By-query structural changes. The implementation is in World.bulk.cs.
partial class Query
{
    /// <summary>
    /// Adds the tag <typeparamref name="T"/> to every entity this query matches that does not have it yet.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Whole archetypes move at once: one block copy per component column (or, when the tagged archetype is empty and has the same columns,
    /// an exchange of the column buffers), plus one pass over the moved entities' locations. This is much faster than calling
    /// <see cref="Entity.Tag{T}()"/> on every entity.
    /// </para>
    /// <para>
    /// Events (<see cref="World.TagTagged"/> and the entity's own tag events) fire per entity, after all entities have moved, in query order (archetype by archetype, row by row),
    /// and only when there are subscribers. Structural changes made by event handlers are deferred until this call returns, as during a query.
    /// </para>
    /// <para>
    /// While structural changes are deferred (inside a query, an update or an event handler of another by-query change), the change is queued per entity
    /// on the world's command buffer for the entities this query matches at the time of the call, exactly as the per-entity calls would be,
    /// and is applied when the deferral ends. Queries with sparse component rules use the per-entity path.
    /// </para>
    /// </remarks>
    public void Tag<T>() => Impl.World.BulkTag<T>(Impl);

    /// <summary>
    /// Removes the tag <typeparamref name="T"/> from every entity this query matches that has it.
    /// </summary>
    /// <remarks>
    /// The same rules as <see cref="Tag{T}()"/> apply. Events (<see cref="World.TagUntagged"/> and the entity's own untag events) fire per entity after all entities have moved.
    /// </remarks>
    public void Untag<T>() => Impl.World.BulkUntag<T>(Impl);

    /// <summary>
    /// Adds a component <typeparamref name="T"/> set to <paramref name="value"/> to every entity this query matches that does not have one yet.
    /// </summary>
    /// <param name="value">The value every new component starts with.</param>
    /// <remarks>
    /// The same rules as <see cref="Tag{T}()"/> apply. After all entities have moved, per entity and in query order: the component's init callback
    /// (<see cref="Components.IInitable"/>), <see cref="World.ComponentAdded"/>, then the entity's own add events. Sparse components are added per entity.
    /// </remarks>
    public void AddComponent<T>(in T value) => Impl.World.BulkAdd(Impl, in value);

    /// <summary>
    /// Removes the component <typeparamref name="T"/> from every entity this query matches that has one.
    /// </summary>
    /// <remarks>
    /// The same rules as <see cref="Tag{T}()"/> apply. Before anything moves, per entity and in query order: <see cref="World.ComponentRemoved"/> and the entity's own
    /// remove events (while the component can still be read), then the destroy callbacks (<see cref="Components.IDestroyable"/>). Sparse components are removed per entity.
    /// </remarks>
    public void RemoveComponent<T>() => Impl.World.BulkRemove<T>(Impl);

    /// <summary>
    /// Deletes every entity this query matches.
    /// </summary>
    /// <remarks>
    /// The same rules as <see cref="Tag{T}()"/> apply. First <see cref="World.EntityDeleted"/> and the entities' own delete events fire for every entity, in query order;
    /// then, per entity, sparse components are removed, links are removed and destroy callbacks run, in the same order as <see cref="Entity.Delete()"/>;
    /// then the rows are dropped one archetype at a time.
    /// </remarks>
    public void DeleteAll() => Impl.World.BulkDelete(Impl);
}
