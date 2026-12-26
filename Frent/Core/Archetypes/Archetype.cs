using Frent.Buffers;
using Frent.Collections;
using Frent.Core.Archetypes;
using Frent.Updating;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Core.Archetypes;

[DebuggerDisplay(AttributeHelpers.DebuggerDisplay)]
internal sealed unsafe partial class Archetype
{
    internal int ComponentTypeCount => Header->ColumnCount;
    internal ArchetypeID ID => _archetypeID;
    internal ImmutableArray<ComponentID> ArchetypeTypeArray => _archetypeID.Types;
    internal ImmutableArray<TagID> ArchetypeTagArray => _archetypeID.Tags;
    internal int Capacity => Header->Capacity;
    internal string DebuggerDisplayString => $"Archetype Count: {EntityCount} Types: {string.Join(", ", ArchetypeTypeArray.Select(t => t.Type.Name))} Tags: {string.Join(", ", ArchetypeTagArray.Select(t => t.Type.Name))}";
    internal int EntityCount => NextComponentIndex;
    internal ref Bitset GetBitset(int index) => ref _sparseBits.GetOrGrow(index);

    internal ref readonly Bitset GetBitsetNoLazy(int index)
    {
        if ((uint)index < (uint)_sparseBits.Length)
            return ref _sparseBits[index];
        return ref Bitset.Zero;
    }

    internal void ClearBitset(int index)
    {
        if ((uint)index < (uint)_sparseBits.Length)
            _sparseBits[index] = default;
    }

    internal readonly struct BitsetRows(Archetype owner)
    {
        internal int Length => owner._sparseBits.Length;
        internal ref Bitset this[int index] => ref owner._sparseBits[index];
    }

    internal BitsetRows SparseBits => new(this);

    internal void ReleaseMetadata()
    {
        _sparseBits.Dispose();
        _worldLinkIDs.Dispose();
    }

    /// <summary>
    /// Frees every native buffer owned by this archetype. Component destroyers are not called.
    /// Only call once the world is disposed and no entity references this archetype.
    /// </summary>
    internal void ReleaseNativeStorage()
    {
        if (_nativeReleased)
            return;
        _nativeReleased = true;
        var components = Components;
        int capacity = Header->Capacity;
        for (int i = 1; i < components.Length; i++)
            components[i].BufferManager.Release(ref components[i], this, capacity, isDeferredCreate: true);
        Header->Count = 0;
        Header->ResizeEntities(0);
        Header->SyncColumns(components);
        // The header itself stays allocated until the finalizer runs, so that stale reads after dispose see an empty archetype.
    }

    internal void ReleaseUnregisteredDeferredArchetype()
    {
        Debug.Assert(RegistrySlot == 0 && Header->IsDeferredCreation != 0 && Header->Count == 0);
        ReleaseMetadata();
        ReleaseNativeStorage();
        GC.SuppressFinalize(this);
        ArchetypeHeader.Free(Header);
    }

    ~Archetype()
    {
        ArchetypeHeader.Free(Header);
    }

    private bool _nativeReleased;

    private ArchetypeMovePlan? _deletePlan;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private ArchetypeMovePlan CreateDeletePlan() => _deletePlan = ArchetypeMovePlan.Create(this, null);

    internal ArchetypeMovePlan? DeletePlan => Header->NeedsDeletePlan == 0 ? null : _deletePlan ?? CreateDeletePlan();

    // Move plans from this archetype to each destination it has moved rows to. The last used plan is checked first,
    // which hits for every repeated add/remove/tag of the same component from the same archetype.
    private ArchetypeMovePlan? _lastMovePlan;
    private Dictionary<Archetype, ArchetypeMovePlan>? _movePlans;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ArchetypeMovePlan GetMovePlan(Archetype destination)
    {
        ArchetypeMovePlan? plan = _lastMovePlan;
        if (plan is not null && ReferenceEquals(plan.Destination, destination))
            return plan;
        return GetMovePlanSlow(destination);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private ArchetypeMovePlan GetMovePlanSlow(Archetype destination)
    {
        if (_movePlans is not { } plans)
        {
            if (_lastMovePlan is not { } first)
                return _lastMovePlan = ArchetypeMovePlan.Create(this, destination);
            _movePlans = plans = new() { { first.Destination!, first } };
        }
        if (!plans.TryGetValue(destination, out ArchetypeMovePlan? plan))
        {
            plan = ArchetypeMovePlan.Create(this, destination);
            plans.Add(destination, plan);
        }
        return _lastMovePlan = plan;
    }

    internal Span<T> GetComponentSpan<T>()
    {
        var components = Components;
        int index = GetComponentIndex<T>();
        if (index == 0)
        {
            FrentExceptions.Throw_ComponentNotFoundException<T>();
        }
        return components.UnsafeArrayIndex(index).AsSpan<T>(NextComponentIndex);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ref T GetComponentDataReference<T>()
    {
        int index = GetComponentIndex<T>();
        return ref Components.UnsafeArrayIndex(index).DataReference<T>();
    }


    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ref EntityIDOnly CreateEntityLocation(EntityFlags flags, out EntityLocation entityLocation)
    {
        // header is loaded once: writes through it can alias, so property reads would reload it every time
        ArchetypeHeader* header = Header;
        int index = NextComponentIndex;
        if (header->Capacity == index)
            Resize(header->Capacity * 2);

        entityLocation.ArchetypeSlot = RegistrySlot;
        entityLocation.Index = index;
        entityLocation.Flags = flags;
        Unsafe.SkipInit(out entityLocation.Version);

        header->Count = index + 1;
        return ref header->Entities[index];
    }

    /// <summary>
    /// Note! Entity location version is not set! 
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ref EntityIDOnly CreateDeferredEntityLocation(World world, Archetype deferredCreationArchetype, int entityId, scoped ref EntityLocation entityLocation,
        out ComponentStorageRecord[] writeStorage,
        out Archetype inserted)
    {
        if (deferredCreationArchetype.DeferredEntityCount == 0)
            world.DeferredCreationArchetypes.Push(new(this, deferredCreationArchetype, EntityCount));

        int pending = deferredCreationArchetype.DeferredEntityCount++;
        if (this == world.DefaultArchetype)
        {
            inserted = deferredCreationArchetype;
            return ref CreateDeferredEntityLocationTempBuffers(world, entityId, deferredCreationArchetype, pending, ref entityLocation, out writeStorage);
        }

        int futureSlot = NextComponentIndex + pending;

        int spillStart = deferredCreationArchetype.DeferredSpillStart;
        if (spillStart == 0 && futureSlot < Header->Capacity)
        {//hot path: we have space and can directly place into existing array
            writeStorage = Components;
            entityLocation.Index = futureSlot;
            entityLocation.ArchetypeSlot = RegistrySlot;
            entityLocation.Flags = default;
            inserted = this;
            return ref Header->Entities[futureSlot];
        }

        if (spillStart == 0)
            deferredCreationArchetype.DeferredSpillStart = spillStart = futureSlot;

        inserted = deferredCreationArchetype;
        return ref CreateDeferredEntityLocationTempBuffers(world, entityId, deferredCreationArchetype, futureSlot - spillStart, ref entityLocation, out writeStorage);
    }

    // Only to be called by CreateDeferredEntityLocation
    // Allow the jit to inline that method more easily
    private ref EntityIDOnly CreateDeferredEntityLocationTempBuffers(World world, int entityId, Archetype deferredCreationArchetype, int temporarySlot, scoped ref EntityLocation entityLocation, out ComponentStorageRecord[] writeStorage)
    {
        Debug.Assert(temporarySlot >= 0);
        if (temporarySlot >= deferredCreationArchetype.Header->Capacity)
            deferredCreationArchetype.ResizeCreateComponentBuffers(this, world, entityId);

        entityLocation.Index = temporarySlot;
        entityLocation.ArchetypeSlot = deferredCreationArchetype.RegistrySlot;
        entityLocation.Flags = default;
        writeStorage = deferredCreationArchetype.Components;

        return ref deferredCreationArchetype.Header->Entities[entityLocation.Index];
    }

    internal int GetExistingOrCreateLinkID(World world, int row)
    {
        ref int slot = ref _worldLinkIDs.GetOrGrow(row);
        return slot != 0 ? slot : (slot = world.CreateLinkID());
    }

    internal int GetExistingLinkID(int row)
    {
        Debug.Assert((uint)row < (uint)_worldLinkIDs.Length);
        return _worldLinkIDs[row];
    }

    internal void ResolveDeferredEntityCreations(World world, Archetype deferredCreationArchetype)
    {
        Debug.Assert(deferredCreationArchetype._archetypeID == _archetypeID);
        Debug.Assert(deferredCreationArchetype.DeferredEntityCount != 0);
        Debug.Assert(deferredCreationArchetype._worldLinkIDs.Length == 0);
        int previousComponentCount = NextComponentIndex;
        int totalCount = previousComponentCount + deferredCreationArchetype.DeferredEntityCount;
        int spillStart = deferredCreationArchetype.DeferredSpillStart;
        int spillCount = spillStart == 0 ? 0 : totalCount - spillStart;
        if (this == world.DefaultArchetype)
        {
            spillStart = previousComponentCount;
            spillCount = deferredCreationArchetype.DeferredEntityCount;
        }
        if (spillCount > 0)
        {
            if (totalCount > Header->Capacity)
                Resize((int)BitOperations.RoundUpToPowerOf2((uint)totalCount));

            var destination = Components;
            var source = deferredCreationArchetype.Components;
            for (int i = 1; i < destination.Length; i++)
                source[i].CopyTo(0, in destination[i], spillStart, spillCount);

            new Span<EntityIDOnly>(deferredCreationArchetype.Header->Entities, spillCount)
                .CopyTo(new Span<EntityIDOnly>(Header->Entities + spillStart, Header->Capacity - spillStart));

            int srcLen = deferredCreationArchetype._sparseBits.Length;
            int numBitsetsToCopy = Math.Min(spillCount, srcLen);

            int copiedEnd = spillStart + numBitsetsToCopy;
            if (numBitsetsToCopy != 0)
            {
                _sparseBits.EnsureLength(copiedEnd);
                deferredCreationArchetype._sparseBits.Span.Slice(0, numBitsetsToCopy)
                    .CopyTo(_sparseBits.Span.Slice(spillStart));
            }
            if (copiedEnd < _sparseBits.Length)
                _sparseBits.Span.Slice(copiedEnd, Math.Min(_sparseBits.Length, totalCount) - copiedEnd).Clear();
        }

        NextComponentIndex = totalCount;

        EntityIDOnly* entities = Header->Entities;
        int entitiesLength = Header->Capacity;
        int slot = RegistrySlot;
        for (int i = previousComponentCount; i < entitiesLength && i < NextComponentIndex; i++)
        {
            ref var entityLocationToResolve = ref world.EntityTable.UnsafeIndexNoResize(entities[i].ID);
            entityLocationToResolve.ArchetypeSlot = slot;
            entityLocationToResolve.Index = i;
        }

        if (spillCount > 0)
        {
            foreach (var component in deferredCreationArchetype.Components.AsSpan(1))
                component.BufferManager.ClearCopiedReferences(in component, spillCount);
        }

        deferredCreationArchetype.DeferredSpillStart = 0;
        deferredCreationArchetype.DeferredEntityCount = 0;
    }


    private void Resize(int newLen)
    {
        int oldLen = Header->Capacity;
        var runners = Components;
        for (int i = 1; i < runners.Length; i++)
            runners[i].ResizeBuffer(oldLen, newLen);
        Header->ResizeEntities(newLen);
        Header->SyncColumns(runners);
    }

    private void ResizeCreateComponentBuffers(Archetype source, World world, int entityId)
    {
#if DEBUG
        Debug.Assert(_isTempCreationArchetype);
#endif
        int newLen = checked(Math.Max(1, Header->Capacity) * 2);
        if (Header->Capacity != 0 || Header->ColumnCount == 0)
        {
            Resize(newLen);
            return;
        }

        var live = source.Components;
        var runners = MissingComponentSlot;
        int next = 1;
        try
        {
            runners = new ComponentStorageRecord[live.Length];
            for (; next < live.Length; next++)
                runners[next] = live[next].BufferManager.Create(newLen);
            Header->ResizeEntities(newLen);
        }
        catch
        {
            for (int i = 1; i < next; i++)
                if (runners[i].Native != null)
                    runners[i].Release(this, newLen, true);
            DeferredSpillStart = 0;
            if (--DeferredEntityCount == 0)
                world.DeferredCreationArchetypes.Pop();
            world.ReturnUnpublishedEntity(entityId);
            throw;
        }

        Components = runners;
        Header->SyncColumns(runners);
        ArchetypeRegistry.SyncDeferredColumns(this);
    }

    public void EnsureCapacity(int count)
    {
        if (Header->Capacity >= count)
        {
            return;
        }

        Resize(count);
    }

    /// <summary>
    /// This method doesn't modify component storages
    /// </summary>
    internal EntityIDOnly DeleteEntityFromEntityArray(int index, out int deletedIndex)
    {
        Debug.Assert(NextComponentIndex > 0);
        ArchetypeHeader* header = Header;
        int last = --NextComponentIndex;
        deletedIndex = last;

        CopyBitset(this, this, last, index);
        EntityIDOnly* entities = header->Entities;
        return entities[index] = entities[last];
    }

    internal EntityIDOnly DeleteEntity(World world, int index)
    {
        NextComponentIndex--;
        Debug.Assert(NextComponentIndex >= 0);
        DeleteComponentData args = new(index, NextComponentIndex);

        ArchetypeHeader* header = Header;
        if (header->NeedsDeletePlan != 0)
            (_deletePlan ?? CreateDeletePlan()).ExecuteDelete(this, args.ToIndex, args.FromIndex);
        else if (args.ToIndex != args.FromIndex)
        {
            for (int i = header->ColumnCount; i > 0; i--)
            {
                nuint size = (nuint)header->ColumnSizes[i];
                byte* column = (byte*)header->Columns[i];
                ArchetypeMovePlan.CopyElement(column + (nuint)args.ToIndex * size, column + (nuint)args.FromIndex * size, size);
            }
        }

        CopyBitset(this, this, args.FromIndex, args.ToIndex);
        MoveLinks(world, this, null, args.ToIndex, args.FromIndex, 0);
        return header->Entities[args.ToIndex] = header->Entities[args.FromIndex];
    }


    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int GetComponentIndex<T>()
    {
        var index = Component<T>.ID.RawIndex;
        return ComponentTagTable.UnsafeArrayIndex(index) & GlobalWorldTables.IndexBits;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ref ComponentStorageRecord GetComponentStorage<T>()
    {
        // ref return: avoids copying the record (and lets the JIT keep the column pointer load single)
        return ref Components.UnsafeArrayIndex(GetComponentIndex<T>());
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ComponentStorageRecord GetComponentStorage(ComponentID componentId)
    {
        return Components.UnsafeArrayIndex(GetComponentIndex(componentId));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int GetComponentIndex(ComponentID component)
    {
        return ComponentTagTable.UnsafeArrayIndex(component.RawIndex) & GlobalWorldTables.IndexBits;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool HasTag<T>()
    {
        var index = Tag<T>.ID.RawValue;
        // & instead of >> saves 1 instruction
        return (ComponentTagTable.UnsafeArrayIndex(index) & GlobalWorldTables.HasTagMask) != 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool HasTag(TagID tagID)
    {
        return (ComponentTagTable.UnsafeArrayIndex(tagID.RawValue) & GlobalWorldTables.HasTagMask) != 0;
    }

    internal Span<EntityIDOnly> GetEntitySpan()
    {
        Debug.Assert(NextComponentIndex <= Header->Capacity);
        return new Span<EntityIDOnly>(Header->Entities, NextComponentIndex);
    }

    internal ref EntityIDOnly GetEntityDataReference() => ref Unsafe.AsRef<EntityIDOnly>(Header->Entities);
}