using Frent.Collections;
using Frent.Core;
using Frent.Core.Archetypes;
using Frent.Updating.Runners;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Updating;

internal partial class UpdateFilter : IComponentUpdateFilter
{
    /*  In each world, there are n archetype that match the filter, where n >= 0.
     *  In each archetype there are m component types that match the filter, where m >= 0.
     *  In each component type in the archetype, o methods that match the filter, where o > 0.
     *  In each method there are p attributes, one of which is the attribute type we are filtering by.
     *  My head hurts.
     */

    private readonly World _world;
    private readonly Type _attributeType;


    private int _lastRegisteredComponentID;
    private readonly ShortSparseSet<ArchetypeUpdateSpan> _matchedArchetypes = new();

    private ArchetypeUpdateMethod[] _methods = new ArchetypeUpdateMethod[8];
    private int _methodsCount;

    private SparseUpdateMethod[] _sparseMethods = new SparseUpdateMethod[4];
    private int _sparseMethodsCount;

    private ulong _componentBloomFilter;
    private UpdateFilterMode _mode;

    private UpdateFilterParallelManager? _parallel;

    public UpdateFilter(World world, Type attributeType, UpdateFilterMode mode)
    {
        _attributeType = attributeType;
        _world = world;
        _mode = mode;

        foreach (var archetype in world.EnabledArchetypes)
            ArchetypeAdded(archetype);

        if (typeof(MultithreadUpdateTypeAttribute).IsAssignableFrom(attributeType))
        {
            _parallel = new UpdateFilterParallelManager(this);
        }
    }

    public void Update()
    {
        if (_lastRegisteredComponentID < Component.ComponentTable.Count)
            RegisterNewComponents();

        if (_parallel is { } inst)
        {
            _world._parallelUpdateActive = true;
            try
            {
                inst.Update();
            }
            finally
            {
                _world._parallelUpdateActive = false;
            }
        }
        else
        {
            var sparseUpdates = _sparseMethods.AsSpan(0, _sparseMethodsCount);
            foreach (ref var method in sparseUpdates)
                method.InitialCount = method.SparseSet.Count;

            int recordIndex = 0;

            try
            {
                SingleThreadedArchetype(ref recordIndex);
            }
            catch (NullReferenceException) // translate null reference exceptions into missing component exceptions
            {
                if (CreateExceptionArchetype(recordIndex) is { } e)
                    throw e;
                throw;
            }

            int entityId = 0;
            int sparseRecordIndex = 0;

            try
            {
                SingleThreadedSparse(sparseUpdates, ref sparseRecordIndex, ref entityId);
            }
            catch (NullReferenceException)
            {
                if (CreateExceptionSparse(entityId, sparseRecordIndex) is { } e)
                    throw e;
                throw;
            }
        }
    }

    private void SingleThreadedArchetype(ref int archetypeRecordIndex)
    {
        Span<ArchetypeUpdateMethod> records = _methods.AsSpan();
        World world = _world;

        Span<ArchetypeUpdateSpan> archetypes = _matchedArchetypes.AsSpan();
        for(archetypeRecordIndex = 0; archetypeRecordIndex < archetypes.Length; archetypeRecordIndex++)
        {
            ref ArchetypeUpdateSpan archetypeRecord = ref archetypes.UnsafeSpanIndex(archetypeRecordIndex);

            Archetype archetype = archetypeRecord.Archetype;
            int start = archetypeRecord.Start;
            int length = archetypeRecord.Length;

            if (archetype.EntityCount == 0)
                continue;

            ref ComponentStorageRecord archetypeFirst = ref MemoryMarshal.GetArrayDataReference(archetype.Components);
            foreach (ref var item in records.Slice(start, length))
            {
                Debug.Assert(item.Index < archetype.Components.Length);

                item.Runner.RunArchetypical(in Unsafe.Add(ref archetypeFirst, item.Index), archetype, world, 0, archetype.EntityCount);
            }
        }
    }

    private void SingleThreadedSparse(ReadOnlySpan<SparseUpdateMethod> sparseUpdates, ref int i, ref int sparseEntityId)
    {
        World world = _world;

        for(i = 0; i < sparseUpdates.Length; i++)
        {
            SparseUpdateMethod method = sparseUpdates[i];

            if (method.InitialCount == 0)
                continue;

            method.Runner.RunSparse(method.SparseSet, world, method.InitialCount, ref sparseEntityId);
        }
    }

    private bool Matches(in UpdateMethodData method) => _mode switch
    {
        UpdateFilterMode.Attribute => method.Attributes.Length != 0 && method.AttributeIsDefined(_attributeType),
        UpdateFilterMode.Exclusive => method.Attributes.Length == 0,
        UpdateFilterMode.AllMethods => true,
        _ => throw new InvalidOperationException()
    };

    private void RegisterNewComponents()
    {
        for (ref int i = ref _lastRegisteredComponentID; i < Component.ComponentTable.Count; i++)
        {
            ref var component = ref Component.ComponentTable[i];
            foreach (ref readonly var method in component.UpdateMethods.AsSpan())
            {
                if (!Matches(in method))
                    continue;

                if (component.SparseComponentIndex == 0)
                {
                    _componentBloomFilter |= 1UL << (i & 63);
                    break;
                }

                MemoryHelpers.GetValueOrResize(ref _sparseMethods, _sparseMethodsCount++) =
                    new SparseUpdateMethod(method.Runner, _world.WorldSparseSetTable[component.SparseComponentIndex]);
            }
        }
    }

    // these methods are cold
    private MissingComponentException? CreateExceptionArchetype(int matchedArchetypeIndex)
    {
        ArchetypeUpdateSpan record = _matchedArchetypes.AsSpan()[matchedArchetypeIndex];
        return FrentExceptions.CreateExceptionArchetype(_world, record.Archetype, _methods.AsSpan(record.Start, record.Length));
    }

    private MissingComponentException? CreateExceptionSparse(int entityId, int recordId)
    {
        SparseUpdateMethod sparseMethod = _sparseMethods[recordId];
        return FrentExceptions.CreateExceptionSparse(_world, sparseMethod.SparseSet, entityId, u => Matches(in u));
    }

    internal void ArchetypeAdded(Archetype archetype, bool enabled = true)
    {
        if (_lastRegisteredComponentID < Component.ComponentTable.Count)
            RegisterNewComponents();
        if (!enabled || _componentBloomFilter == 0)
            return;

        ImmutableArray<ComponentID> components = archetype.ID.Types;
        int start = _methodsCount;
        for (int i = 0; i < components.Length; i++)
        {
            if ((_componentBloomFilter & (1UL << (components[i].RawIndex & 63))) == 0)
                continue;

            ref var component = ref components[i].Metadata;
            if (component.SparseComponentIndex != 0)
                continue;

            var methods = component.UpdateMethods;
            var filters = component.UpdateMethodFilters;
            for (int j = 0; j < methods.Length; j++)
            {
                ref readonly var method = ref methods[j];
                if (!Matches(in method) || (j < filters.Length && !filters[j].FilterArchetype(archetype)))
                    continue;

                MemoryHelpers.GetValueOrResize(ref _methods, _methodsCount++) =
                    new ArchetypeUpdateMethod(method.Runner, i + 1, j);
            }
        }

        if (_methodsCount != start)
            _matchedArchetypes[archetype.ID.RawIndex] = new(archetype, start, _methodsCount - start);
    }

    public void UpdateSubset(ReadOnlySpan<ArchetypeDeferredUpdateRecord> archetypes, ReadOnlySpan<int> ids)
    {
        if (_lastRegisteredComponentID < Component.ComponentTable.Count)
            RegisterNewComponents();

        Span<ArchetypeUpdateMethod> records = _methods.AsSpan();
        World world = _world;
        var archetypeSet = _matchedArchetypes;

        foreach (var (archetype, _, previousEntityCount) in archetypes)
        {
            ref ComponentStorageRecord archetypeFirst = ref MemoryMarshal.GetArrayDataReference(archetype.Components);

            if (!archetypeSet.TryGet(archetype.ID.RawIndex, out var archetypeSpan))
                continue;

            var (_, start, length) = archetypeSpan;
            int entitiesToUpdate = archetype.EntityCount - previousEntityCount;

            foreach (ref var item in records.Slice(start, length))
            {
                Debug.Assert(item.Index < archetype.Components.Length);

                item.Runner.RunArchetypical(in Unsafe.Add(ref archetypeFirst, item.Index), archetype, world, previousEntityCount, entitiesToUpdate);
            }
        }

        foreach (var sparseMethod in _sparseMethods.AsSpan(0, _sparseMethodsCount))
        {
            int entityId = 0;
            sparseMethod.Runner.RunSparseSubset(sparseMethod.SparseSet, world, ids, ref entityId);
        }
    }

    /// <summary>
    /// An update method for a component type in the context of a specific archetype. The runner executes and the index is the index of the component buffer.
    /// </summary>
    internal readonly struct ArchetypeUpdateMethod(IRunner runner, int index, int metadataIndex)
    {
        public readonly IRunner Runner = runner;
        public readonly int Index = index;

        // UpdateMethodData[MetadataIndex].Runner == Runner
        // Maps backwards to metadata for exception handling
        public readonly int MetadataIndex = metadataIndex;
    }

    internal struct SparseUpdateMethod(IRunner runner, ComponentSparseSetBase sparseSet)
    {
        public readonly IRunner Runner = runner;
        public readonly ComponentSparseSetBase SparseSet = sparseSet;
        public int InitialCount;
    }

    internal readonly struct ArchetypeUpdateSpan(Archetype archetype, int start, int length)
    {
        public readonly Archetype Archetype = archetype;
        public readonly int Start = start;
        public readonly int Length = length;

        public void Deconstruct(out Archetype archetype, out int start, out int length)
        {
            archetype = Archetype;
            start = Start;
            length = Length;
        }
    }
}
