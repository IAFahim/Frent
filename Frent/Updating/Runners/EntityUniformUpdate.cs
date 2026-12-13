using Frent.Collections;
using Frent.Components;
using Frent.Core;
using Frent.Core.Archetypes;
using Frent.Variadic.Generator;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Updating.Runners;

/// <inheritdoc cref="GenerationServices"/>
public sealed class EntityUniformUpdateRunner<TPredicate, TComp, TUniform>(Delegate? f) : RunnerBase(f), IRunner
    where TPredicate : IFilterPredicate
    where TComp : IEntityUniformUpdate<TUniform>
{

    void IRunner.RunArchetypical(in ComponentStorageRecord array, Archetype b, World world, int start, int length)
    {
        ref EntityIDOnly entityIds = ref Unsafe.Add(ref b.GetEntityDataReference(), start);
        ref TComp comp = ref Unsafe.Add(ref IRunner.GetComponentStorageDataReference<TComp>(in array), start);

        Entity entity = world.DefaultWorldEntity;
        TUniform uniform = GetUniformOrValueTuple<TUniform>(world.UniformProvider);

        for (int row = start, end = start + length; row < end; row++, entityIds = ref Unsafe.Add(ref entityIds, 1), comp = ref Unsafe.Add(ref comp, 1))
        {
            entityIds.SetEntity(ref entity);

            if (!NonePredicate.ApplyPredicate<TPredicate>(b, row))
                continue;

            comp.Update(entity, uniform);
        }
    }

    void IRunner.RunSparse(ComponentSparseSetBase sparseSet, World world, int count, ref int _)
    {
        using var receiverLease = ComponentSparseSet<TComp>.Borrow(world);
        Entity entity = world.DefaultWorldEntity;
        TUniform uniform = GetUniformOrValueTuple<TUniform>(world.UniformProvider);

        ref int entityId = ref sparseSet.GetEntityIDsDataReference();
        ref TComp component = ref UnsafeExtensions.UnsafeCast<ComponentSparseSet<TComp>>(sparseSet).GetComponentDataReference();

        for (int i = count; i > 0; i--, component = ref Unsafe.Add(ref component, 1), entityId = ref Unsafe.Add(ref entityId, 1))
        {
            entity.EntityID = entityId;
            // I'm ok with pulling from the entity table
            // since the fact that they requested the entity implies that they are likely to use it too
            // not worth adding extra overhead to sparse sets
            ref var record = ref world.EntityTable[entityId];
            entity.EntityVersion = record.Version;

            if (record.Archetype.HasTag<Disable>() || !NonePredicate.ApplyPredicate<TPredicate>(world, entity.EntityID))
                continue;

            component.Update(entity, uniform);
        }
    }

    void IRunner.RunSparseSubset(ComponentSparseSetBase sparseSet, World world, ReadOnlySpan<int> idsToUpdate, ref int _)
    {
        using var receiverLease = ComponentSparseSet<TComp>.Borrow(world);
        var components = UnsafeExtensions.UnsafeCast<ComponentSparseSet<TComp>>(sparseSet);
        ref TComp component = ref Unsafe.NullRef<TComp>();
        ReadOnlySpan<int> map = sparseSet.SparseSpan();

        Entity entity = world.DefaultWorldEntity;
        TUniform uniform = default!;
        bool hasUniform = false;

        foreach (var entityId in idsToUpdate)
        {
            if (!((uint)entityId < (uint)map.Length))
            {
                continue;
            }

            entity.EntityID = entityId;
            ref var record = ref world.EntityTable[entityId];
            entity.EntityVersion = record.Version;

            int denseIndex = map[entityId];

            // ids in idsToUpdate are not guarenteed to be in this set
            if (denseIndex < 0)
            {
                continue;
            }

            if (record.Archetype.HasTag<Disable>() || !NonePredicate.ApplyPredicate<TPredicate>(world, entity.EntityID))
                continue;

            if (!hasUniform)
            {
                uniform = GetUniformOrValueTuple<TUniform>(world.UniformProvider);
                component = ref components.GetComponentDataReference();
                map = components.SparseSpan();
                hasUniform = true;
            }

            Unsafe.Add(ref component, denseIndex).Update(entity, uniform);
        }
    }
}


/// <inheritdoc cref="GenerationServices"/>
[Variadic(nameof(IRunner))]
public sealed class EntityUniformUpdateRunner<TPredicate, TComp, TUniform, TArg>(Delegate? f) : RunnerBase(f), IRunner
    where TPredicate : IFilterPredicate
    where TComp : IEntityUniformUpdate<TUniform, TArg>
{
    void IRunner.RunArchetypical(in ComponentStorageRecord array, Archetype b, World world, int start, int length)
    {
        using var argumentLease = ComponentSparseSet<TArg>.Borrow(world);
        ref EntityIDOnly entityIds = ref Unsafe.Add(ref b.GetEntityDataReference(), start);
        ref TComp comp = ref Unsafe.Add(ref IRunner.GetComponentStorageDataReference<TComp>(in array), start);

        ref ComponentSparseSetBase first = ref MemoryMarshal.GetArrayDataReference(world.WorldSparseSetTable);

        ref TArg sparseFirst = ref IRunner.InitSparse<TArg>(ref first, out Span<int> sparseArgArray);
        ref TArg arg = ref VariadicHelpers.ArchetypeRefOrNullRef<TArg>(b, start);

        Entity entity = world.DefaultWorldEntity;
        TUniform uniform = GetUniformOrValueTuple<TUniform>(world.UniformProvider);

        Span<Bitset> bitsets = b.SparseBitsetSpan();
        // TODO: double check that the jit register promotes this.
        // This needs to stay in a ymm register on x86
        Bitset includeBits = BitsetHelper<TArg>.BitsetOf;

        int end = length + start;
        for (int i = start; i < end; i++)
        {
            entityIds.SetEntity(ref entity);
            bool shouldRun = true;
            if (Component<TArg>.IsSparseComponent)
            {
                if ((uint)i < (uint)bitsets.Length)
                {
                    ref var bitset = ref bitsets[i];
                    Bitset.AssertHasSparseComponents(ref bitset, ref includeBits);

                    // we source our bitset from here so no double lookup
                    if (typeof(TPredicate) != typeof(NonePredicate) && default(TPredicate)!.SkipEntity(ref MemoryMarshal.GetArrayDataReference(b.ComponentTagTable), in bitset))
                        shouldRun = false;
                }
                else
                {// has no sparse components, but we expected at least 1
                    FrentExceptions.Throw_NullReferenceException();
                }
            }
            // get bitset manually
            else if (!NonePredicate.ApplyPredicate<TPredicate>(b, i))
            {
                shouldRun = false;
            }

            if (Component<TArg>.IsSparseComponent)
            {
                int index = sparseArgArray.UnsafeSpanIndex(entity.EntityID);
                arg = ref Unsafe.Add(ref sparseFirst, index);
            }

            if (shouldRun)
            {
                comp.Update(entity, uniform, ref arg);
            }

            entityIds = ref Unsafe.Add(ref entityIds, 1);
            comp = ref Unsafe.Add(ref comp, 1);

            if (!Component<TArg>.IsSparseComponent) arg = ref Unsafe.Add(ref arg, 1);
        }
    }

    void IRunner.RunSparse(ComponentSparseSetBase sparseSet, World world, int count, ref int id)
    {
        using var receiverLease = ComponentSparseSet<TComp>.Borrow(world);
        using var argumentLease = ComponentSparseSet<TArg>.Borrow(world);
        ref int entityId = ref sparseSet.GetEntityIDsDataReference();
        ref TComp component = ref UnsafeExtensions.UnsafeCast<ComponentSparseSet<TComp>>(sparseSet).GetComponentDataReference();

        ref ComponentSparseSetBase first = ref MemoryMarshal.GetArrayDataReference(world.WorldSparseSetTable);

        // folded   
        ref TArg sparseFirst = ref IRunner.InitSparse<TArg>(ref first, out Span<int> sparseArgArray);

        Entity entity = world.DefaultWorldEntity;
        TUniform uniform = GetUniformOrValueTuple<TUniform>(world.UniformProvider);

        for (int i = count; i > 0; i--, component = ref Unsafe.Add(ref component, 1), entityId = ref Unsafe.Add(ref entityId, 1))
        {
            if (world.EntityTable[entityId].Archetype.HasTag<Disable>())
                continue;

            entity.EntityID = entityId;
            id = entityId;
            // entity version set in GetCachedLookup

            Archetype archetype;
            var entityData = Component<TArg>.IsSparseComponent
                ? entity.GetCachedLookupAndAssertSparseComponent(world, BitsetHelper<TArg>.BitsetOf, out archetype)
                : entity.GetCachedLookup(world, out archetype);

            bool shouldRun = NonePredicate.ApplyPredicate<TPredicate>(world, entityId);

            ref TArg arg = ref VariadicHelpers.GetRefSparseOrArchetypical(ref sparseFirst, sparseArgArray, in entity, in entityData);

            if (shouldRun)
            {
                component.Update(entity, uniform, ref arg);
            }

        }
    }

    void IRunner.RunSparseSubset(ComponentSparseSetBase sparseSet, World world, ReadOnlySpan<int> idsToUpdate, ref int id)
    {
        using var receiverLease = ComponentSparseSet<TComp>.Borrow(world);
        using var argumentLease = ComponentSparseSet<TArg>.Borrow(world);
        var components = UnsafeExtensions.UnsafeCast<ComponentSparseSet<TComp>>(sparseSet);
        ref TComp component = ref Unsafe.NullRef<TComp>();

        ReadOnlySpan<int> map = sparseSet.SparseSpan();

        ref TArg sparseFirst = ref Unsafe.NullRef<TArg>();
        Span<int> sparseArgArray = default;

        Entity entity = world.DefaultWorldEntity;
        TUniform uniform = default!;
        bool hasUniform = false;

        foreach (var entityId in idsToUpdate)
        {
            if (!((uint)entityId < (uint)map.Length))
                continue;

            int denseIndex = map[entityId];

            if (denseIndex < 0 || world.EntityTable[entityId].Archetype.HasTag<Disable>())
                continue;

            entity.EntityID = entityId;
            id = entityId;
            // entity version set in GetCachedLookup

            Archetype archetype;
            var entityData = Component<TArg>.IsSparseComponent
                ? entity.GetCachedLookupAndAssertSparseComponent(world, BitsetHelper<TArg>.BitsetOf, out archetype)
                : entity.GetCachedLookup(world, out archetype);

            if (typeof(TPredicate) != typeof(NonePredicate) && default(TPredicate)!.SkipEntity(ref MemoryMarshal.GetArrayDataReference(archetype.ComponentTagTable), in archetype.GetBitset((int)entityData.Index)))
                continue;

            if (!hasUniform)
            {
                uniform = GetUniformOrValueTuple<TUniform>(world.UniformProvider);
                component = ref components.GetComponentDataReference();
                map = components.SparseSpan();
                ref ComponentSparseSetBase first = ref MemoryMarshal.GetArrayDataReference(world.WorldSparseSetTable);
                sparseFirst = ref IRunner.InitSparse<TArg>(ref first, out sparseArgArray);
                entityData = entity.GetCachedLookup(world, out _);
                hasUniform = true;
            }

            ref TArg arg = ref VariadicHelpers.GetRefSparseOrArchetypical(ref sparseFirst, sparseArgArray, in entity, in entityData);

            Unsafe.Add(ref component, denseIndex).Update(entity, uniform, ref arg);
        }
    }
}
