using Frent.Collections;
using Frent.Core;
using Frent.Core.Archetypes;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent;

/// <summary>
/// Where an entity lives. 12 bytes, blittable: the world's table of these lives in native memory
/// (<see cref="NativeEntityTable"/>), so unmanaged code can read it and the GC never scans it.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct EntityLocation
{
    //96 bits
    // When entity is dead:
    //  ArchetypeSlot is 0 (Archetype is null).
    //  Version is the next version to use.
    //  Index -1 if end of linked list, n where EntityTable[n] is the next free node.
    //  Flags undefined.

    /// <summary><see cref="ArchetypeRegistry"/> slot of the archetype (or deferred creation buffer) holding the row; 0 when dead.</summary>
    internal int ArchetypeSlot;
    internal int Index;
    internal EntityFlags Flags;
    internal ushort Version;

    /// <summary>The archetype that holds this entity's row, or <see langword="null"/> when the entity is dead.</summary>
    internal Archetype Archetype
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        readonly get => ArchetypeRegistry.Get(ArchetypeSlot);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        set => ArchetypeSlot = value is null ? 0 : value.RegistrySlot;
    }

    internal readonly bool IsAlive => ArchetypeSlot != 0;

    internal readonly ArchetypeID ArchetypeID => Archetype.ID;

    public EntityLocation(Archetype archetype, int index)
    {
        Archetype = archetype;
        Index = index;
        //Flags = EntityFlags.None;
    }

    public EntityLocation(Archetype archetype, int index, EntityFlags flags)
    {
        Archetype = archetype;
        Index = index;
        Flags = flags;
    }

    public static EntityLocation Default { get; } = new EntityLocation(null!, int.MaxValue);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool HasFlag(EntityFlags entityFlags)
    {
        var res = (Flags & entityFlags) != EntityFlags.None;
        return res;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool HasEventFlag(EntityFlags entityFlags, EntityFlags target)
    {
        var res = (entityFlags & target) != EntityFlags.None;
        return res;
    }

    /// <remarks>
    /// May resize the internal bitset buffer
    /// </remarks>
    public ref Bitset GetBitset() => ref Archetype.GetBitset(Index);
    public readonly Bitset ReadBitset() => Archetype.GetBitsetNoLazy(Index);
}

[Flags]
internal enum EntityFlags : ushort
{
    None = 0,

    Tagged = 1 << 0,
    Untagged = 1 << 1,

    AddComp = 1 << 2,

    AddGenericComp = 1 << 3,

    RemoveComp = 1 << 4,

    RemoveGenericComp = 1 << 5,

    OnDelete = 1 << 6,

    WorldCreate = 1 << 7,

    Events = Tagged | Untagged | AddComp | RemoveComp | OnDelete | WorldCreate
        | OnIncomingLinked | OnOutgoingLinked | OnIncomingUnlinked | OnOutgoingUnlinked,

    HasHadSparseComponents = 1 << 8,

    // incoming has to be outgoing + 1
    HasHadOutgoingLinks = 1 << 9,
    HasHadIncomingLinks = 1 << 10,

    HasHadLinks = HasHadIncomingLinks | HasHadOutgoingLinks,

    OnIncomingLinked = 1 << 11,
    OnOutgoingLinked = 1 << 12,
    OnIncomingUnlinked = 1 << 13,
    OnOutgoingUnlinked = 1 << 14,
}