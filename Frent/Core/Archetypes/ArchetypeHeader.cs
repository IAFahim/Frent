using Frent.Core.Memory;
using Frent.Updating;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Core.Archetypes;

/// <summary>
/// The unmanaged half of an <see cref="Archetype"/>. Lives in native memory so that Burst jobs,
/// native code and unmanaged views can read an archetype without touching a managed object.
/// </summary>
/// <remarks>
/// The header address never changes for the lifetime of the archetype; the buffers it points to
/// move when the archetype grows. <see cref="StructureVersion"/> changes every time any buffer moves.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct ArchetypeHeader
{
    /// <summary>Live row count (or the pending deferred count for a deferred creation archetype).</summary>
    public int Count;
    /// <summary>Row capacity of <see cref="Entities"/> and every column.</summary>
    public int Capacity;
    /// <summary>Entity id + version per row.</summary>
    public EntityIDOnly* Entities;
    /// <summary>Column base pointers indexed by archetype-local component index. Slot 0 is always null. Managed columns are null.</summary>
    public void** Columns;
    /// <summary>Global raw component id per archetype-local column index. Slot 0 is unused.</summary>
    public ushort* ColumnComponentIds;
    /// <summary>Element size in bytes per column. 0 marks a managed column that unmanaged code cannot touch.</summary>
    public int* ColumnSizes;
    /// <summary>Number of real columns (excluding the null slot 0).</summary>
    public int ColumnCount;
    /// <summary>Changes whenever <see cref="Entities"/> or any column pointer moves.</summary>
    public uint StructureVersion;
    /// <summary>Global archetype id (<see cref="ArchetypeID.RawIndex"/>).</summary>
    public ushort ArchetypeRawId;
    /// <summary>1 when this is the temporary buffer archetype used for deferred creation.</summary>
    public byte IsDeferredCreation;
    /// <summary>1 when the archetype carries the <see cref="Disable"/> tag.</summary>
    public byte IsDisabled;
    /// <summary>Slot of the owning managed <see cref="Archetype"/> in the archetype registry.</summary>
    public int OwnerIndex;
    /// <summary>World id of the owning world.</summary>
    public ushort WorldID;
    internal byte NeedsDeletePlan;

    private static nuint AllocationSize(int slots) =>
        (nuint)(sizeof(ArchetypeHeader) + slots * (sizeof(void*) + sizeof(int) + sizeof(ushort)));

    internal static ArchetypeHeader* Allocate(ArchetypeID id, ComponentStorageRecord[] components, bool deferredCreation, int capacity)
    {
        int slots = components.Length;
        var header = (ArchetypeHeader*)NativeAlloc.AllocZeroed(AllocationSize(slots));
        header->ColumnCount = slots - 1;
        header->Columns = (void**)(header + 1);
        header->ColumnSizes = (int*)(header->Columns + slots);
        header->ColumnComponentIds = (ushort*)(header->ColumnSizes + slots);
        header->ArchetypeRawId = (ushort)id.RawIndex;
        header->IsDeferredCreation = deferredCreation ? (byte)1 : (byte)0;
        header->IsDisabled = GlobalWorldTables.HasTag(id, Tag<Disable>.ID) ? (byte)1 : (byte)0;

        var types = id.Types;
        for (int i = 1; i < slots; i++)
        {
            header->ColumnComponentIds[i] = (ushort)types[i - 1].RawIndex;
            ComponentBufferManager manager = components[i].BufferManager;
            int size = manager.NativeElementSize;
            header->ColumnSizes[i] = size;
            header->Columns[i] = deferredCreation && size != 0 ? ComponentStorageRecord.EmptyColumn : components[i].Native;
            if (header->NeedsDeletePlan == 0 && (size == 0 || manager.HasDestroyer))
                header->NeedsDeletePlan = 1;
        }

        header->Capacity = capacity;
        header->Entities = (EntityIDOnly*)NativeAlloc.AllocZeroed((nuint)capacity * (nuint)sizeof(EntityIDOnly));
        header->StructureVersion = 1;
        return header;
    }

    /// <summary>
    /// Copies column pointers from the managed storage records. Called after any column (re)allocation.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void SyncColumns(ComponentStorageRecord[] components)
    {
        for (int i = 1; i < components.Length; i++)
            Columns[i] = components[i].Native;
        StructureVersion++;
    }

    internal void ResizeEntities(int newCapacity)
    {
        // rows past Count are always written before they are read
        Entities = (EntityIDOnly*)NativeAlloc.ReallocUninitialized(Entities,
            (nuint)Capacity * (nuint)sizeof(EntityIDOnly),
            (nuint)newCapacity * (nuint)sizeof(EntityIDOnly));
        Capacity = newCapacity;
        StructureVersion++;
    }

    /// <summary>Returns the archetype-local column index of a raw component id, or 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly int FindColumn(int rawComponentId)
    {
        ushort* ids = ColumnComponentIds;
        for (int i = 1; i <= ColumnCount; i++)
            if (ids[i] == rawComponentId)
                return i;
        return 0;
    }

    internal static void Free(ArchetypeHeader* header)
    {
        if (header is null)
            return;
        int slots = header->ColumnCount + 1;
        NativeAlloc.Free(header->Entities, (nuint)header->Capacity * (nuint)sizeof(EntityIDOnly));
        NativeAlloc.Free(header, AllocationSize(slots));
    }
}
