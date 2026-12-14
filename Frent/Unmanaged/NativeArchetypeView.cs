using Frent.Core;
using Frent.Core.Archetypes;
using System.Runtime.CompilerServices;

namespace Frent.Unmanaged;

/// <summary>
/// One archetype of a <see cref="NativeQueryView"/>, as a job sees it: a row count, the entity of each row and a
/// pointer to each requested column. Blittable; every member may be called from a Burst job.
/// </summary>
/// <remarks>
/// Column pointers are read from the archetype's native header when you ask for them, so they are the current ones.
/// <see cref="Count"/> is the row count captured when the view was created. The view is only valid until the next
/// structural change of the world (see <see cref="NativeQueryView"/>); <see cref="IsValid"/> is a cheap check for it.
/// </remarks>
public readonly unsafe struct NativeArchetypeView
{
    internal readonly ArchetypeHeader* Header;
    // archetype-local column index per view slot; 0 when the archetype lacks the component
    internal readonly int* ColumnIndices;
    internal readonly int* SlotSizes;
    internal readonly int ComponentCount;
    internal readonly uint StructureVersion;
    internal readonly ushort WorldID;

    /// <summary>Number of rows (entities) in this archetype when the view was created.</summary>
    public readonly int Count;

    /// <summary>Index of this archetype in its <see cref="NativeQueryView"/>.</summary>
    public readonly int ArchetypeIndex;

    internal NativeArchetypeView(ArchetypeHeader* header, int* columnIndices, int* slotSizes, int componentCount,
        uint structureVersion, ushort worldID, int count, int archetypeIndex)
    {
        Header = header;
        ColumnIndices = columnIndices;
        SlotSizes = slotSizes;
        ComponentCount = componentCount;
        StructureVersion = structureVersion;
        WorldID = worldID;
        Count = count;
        ArchetypeIndex = archetypeIndex;
    }

    /// <summary>
    /// <see langword="true"/> while no buffer of this archetype has moved and its row count is the one captured
    /// when the view was created.
    /// </summary>
    /// <remarks>
    /// A moved buffer (the archetype grew) always makes this <see langword="false"/>. A sequence of structural changes
    /// that leaves the row count as it was (one entity removed, another added) is not detected.
    /// </remarks>
    public bool IsValid => Header->StructureVersion == StructureVersion && Header->Count == Count;

    /// <summary>
    /// Returns the first element of the column for the component in view slot <paramref name="slot"/> (the position of
    /// the type in the list the view was created with, from 0), or <see langword="null"/> when this archetype does not
    /// have that component. Rows <c>0</c> to <c><see cref="Count"/> - 1</c> are valid.
    /// </summary>
    /// <exception cref="IndexOutOfRangeException"><paramref name="slot"/> is not a slot of the view.</exception>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> does not have the size of the slot's component.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T* GetComponents<T>(int slot) where T : unmanaged
    {
        if ((uint)slot >= (uint)ComponentCount)
            NativeViewChecks.ThrowIndexOutOfRange();
        if (SlotSizes[slot] != sizeof(T))
            NativeViewChecks.ThrowSizeMismatch();
        int column = ColumnIndices[slot];
        return column == 0 ? null : (T*)Header->Columns[column];
    }

    /// <summary>
    /// Returns the first element of the column for <paramref name="component"/>, which need not be one the view was
    /// created with, or <see langword="null"/> when this archetype does not store it in native memory
    /// (absent, or a type that contains managed references).
    /// </summary>
    /// <remarks>Read <see cref="Component{T}.ID"/> on the main thread and pass the value into the job.</remarks>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> does not have the size of the component.</exception>
    public T* GetComponents<T>(ComponentID component) where T : unmanaged
    {
        int column = Header->FindColumn(component.RawIndex);
        if (column == 0)
            return null;
        int size = Header->ColumnSizes[column];
        if (size == 0)
            return null;
        if (size != sizeof(T))
            NativeViewChecks.ThrowSizeMismatch();
        return (T*)Header->Columns[column];
    }

    /// <summary>Whether this archetype has the component in view slot <paramref name="slot"/>.</summary>
    public bool Has(int slot)
    {
        if ((uint)slot >= (uint)ComponentCount)
            NativeViewChecks.ThrowIndexOutOfRange();
        return ColumnIndices[slot] != 0;
    }

    /// <summary>The entity stored in row <paramref name="row"/>.</summary>
    /// <exception cref="IndexOutOfRangeException"><paramref name="row"/> is not below <see cref="Count"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Entity GetEntity(int row)
    {
        if ((uint)row >= (uint)Count)
            NativeViewChecks.ThrowIndexOutOfRange();
        EntityIDOnly id = Header->Entities[row];
        return new Entity(WorldID, id.Version, id.ID);
    }

    /// <summary>The entity id (the slot in the world's entity table) stored in row <paramref name="row"/>.</summary>
    /// <exception cref="IndexOutOfRangeException"><paramref name="row"/> is not below <see cref="Count"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public int GetEntityId(int row)
    {
        if ((uint)row >= (uint)Count)
            NativeViewChecks.ThrowIndexOutOfRange();
        return Header->Entities[row].ID;
    }
}
