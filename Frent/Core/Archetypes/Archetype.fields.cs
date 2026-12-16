using Frent.Collections;
using Frent.Updating;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Frent.Core.Archetypes;

unsafe partial class Archetype(ArchetypeID archetypeID, ComponentStorageRecord[] components, bool isTempCreateArchetype)
{
    //8
    internal ComponentStorageRecord[] Components { get; private set; } = isTempCreateArchetype ? MissingComponentSlot : components;

    //8
    // Native half of the archetype: row count, capacity, entity ids and column pointers.
    // Entity ids include version so we dont need to lookup the world table every time.
    // The header address is stable for the archetype's lifetime; unmanaged code (Burst jobs) reads it directly.
    internal readonly ArchetypeHeader* Header = ArchetypeHeader.Allocate(archetypeID, components, isTempCreateArchetype, isTempCreateArchetype ? 0 : 1);

    //4
    // ArchetypeRegistry slot; what EntityLocation stores instead of a reference to this archetype. 0 until the world registers it.
    internal int RegistrySlot;

    //8
    //information for tag existence & component index per id
    //updated by static methods
    //saves a lookup on hot paths
    internal byte[] ComponentTagTable = GlobalWorldTables.ComponentTagLocationTable[archetypeID.RawIndex];


    // 8
    // lazy per entity data on what sparse components an entity has based on sparse index.
    // we store this here since it's used in entity filtering in systems
    // also get to save some memory
    // even if it does increase archetype overhead a bit
    private NativeArray<Bitset> _sparseBits;
    // lazy per entity data on an entity's world link table id
    // entities do not have a link id until a link is created which is permanent after it is set
    // Usage is roughly World.LinkTables[LinkID][_globalLinkIDs[Archetype Row]];
    private NativeArray<int> _worldLinkIDs;
    //2
    private readonly ArchetypeID _archetypeID = archetypeID;
    //4
    // The next component index or deferred entity count lives in Header->Count.
    // You can think of it as a discrimminated union. Next component index is the non-deferred count of a normal archetype.
    // Deferred entity count is the total number of deferred entities, some of which may be stored directly on the normal archetype.
    private int _deferredSpillStartOrNextEnabled;

    private ref int DeferredSpillStart
    {
        get
        {
#if DEBUG
            Debug.Assert(_isTempCreationArchetype);
#endif
            return ref _deferredSpillStartOrNextEnabled;
        }
    }

    internal ref int NextEnabledArchetype
    {
        get
        {
#if DEBUG
            Debug.Assert(!_isTempCreationArchetype);
#endif
            return ref _deferredSpillStartOrNextEnabled;
        }
    }

#if DEBUG
    private ref int NextComponentIndex
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            Debug.Assert(!_isTempCreationArchetype, "NextComponentIndex called on non-temp creation archetype");
            return ref Header->Count;
        }
    }

    private ref int DeferredEntityCount
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            Debug.Assert(_isTempCreationArchetype, "DeferredEntityCount called on temp creation archetype");
            return ref Header->Count;
        }
    }

    private readonly bool _isTempCreationArchetype = isTempCreateArchetype;
#else
    private ref int NextComponentIndex => ref Header->Count;
    private ref int DeferredEntityCount => ref Header->Count;
#endif
}