using Frent.Core;
using Frent.Core.Archetypes;
using Frent.Core.Memory;
using Frent.Systems;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Unmanaged;

/// <summary>
/// A blittable, read-and-write view over the archetypes that match a <see cref="Query"/>, for code that cannot touch
/// managed objects: Unity Burst jobs, native code, other threads. It reads Frent's own storage and copies no component.
/// </summary>
/// <remarks>
/// <para>
/// Create one on the main thread with <see cref="Query.CreateNativeView{T1}(int)"/> (up to four types) or
/// <see cref="Query.CreateNativeView(ReadOnlySpan{ComponentID}, int)"/>. The types you name become the view's slots
/// 0, 1, 2, ... in that order. Every type must be an unmanaged, non-sparse component: columns of types that contain
/// managed references are managed arrays and cannot be part of a view. The query must not have sparse rules.
/// </para>
/// <para>
/// The view holds one native block: one record per matching archetype (a pointer to the archetype's native header,
/// the row count and the header's structure version, both captured now), the archetype-local column index of each
/// slot per archetype, and a split of the rows into batches of at most <see cref="RowsPerBatch"/> rows that never
/// cross an archetype. Creating one costs O(archetypes x slots), independent of the entity count.
/// </para>
/// <para><b>Lifetime rules.</b></para>
/// <list type="number">
/// <item>A view is valid until the next structural change of its world: creating, deleting or moving an entity
/// (adding or removing a component or tag), or anything that resizes an archetype. A resize reallocates the columns
/// and the entity rows, and a removal swaps another entity into the removed row. Complete every job that uses the view
/// before such a change, and create a new view after it.</item>
/// <item>Archetypes created after the view do not appear in it, even when they match the query.</item>
/// <item>Component values may be read and written through the view (from any number of jobs that do not write the
/// same rows) while no structural change happens. Nothing detects a race between jobs.</item>
/// <item>Dispose the view on the main thread, after every job that uses it, and before the world is disposed.
/// Copies of the struct share one block: dispose exactly one of them, once.</item>
/// <item><see cref="IsValid"/> and <see cref="NativeArchetypeView.IsValid"/> are cheap checks. They always detect a
/// moved buffer and a changed row count, but not a set of changes that leaves every row count as it was.</item>
/// </list>
/// <para>
/// Every member except <see cref="Dispose"/> may be called from a job. Exceptions thrown by job-callable members have
/// constant messages.
/// </para>
/// </remarks>
public unsafe partial struct NativeQueryView : IDisposable
{
    /// <summary>The number of rows per batch used when you do not name one.</summary>
    public const int DefaultRowsPerBatch = 1024;

    [StructLayout(LayoutKind.Sequential)]
    internal struct ViewArchetype
    {
        public ArchetypeHeader* Header;
        public int Count;
        public uint StructureVersion;
    }

    internal ViewArchetype* Archetypes;     // [ArchetypeCount]
    internal int* Columns;                  // [ArchetypeCount * ComponentCount]
    internal int* SlotSizes;                // [ComponentCount]
    internal int* BatchStarts;              // [ArchetypeCount + 1], prefix sum of batches per archetype
    internal void* Block;
    internal nuint BlockBytes;
    private int _archetypeCount;
    private int _componentCount;
    private int _rowCount;
    private int _rowsPerBatch;
    private ushort _worldID;

    /// <summary>Whether this view holds memory (created and not yet disposed).</summary>
    public readonly bool IsCreated => Block != null;

    /// <summary>Number of archetypes that matched the query when the view was created, empty ones included.</summary>
    public readonly int ArchetypeCount => _archetypeCount;

    /// <summary>Number of component slots (the types the view was created with).</summary>
    public readonly int ComponentCount => _componentCount;

    /// <summary>Total rows over every archetype, captured when the view was created.</summary>
    public readonly int RowCount => _rowCount;

    /// <summary>Largest number of rows in one batch.</summary>
    public readonly int RowsPerBatch => _rowsPerBatch;

    /// <summary>Number of batches; use it as the length of a parallel-for over <see cref="GetBatch(int)"/>.</summary>
    public readonly int BatchCount => _archetypeCount == 0 ? 0 : BatchStarts[_archetypeCount];

    /// <summary>Returns archetype <paramref name="archetypeIndex"/> of the view.</summary>
    /// <exception cref="IndexOutOfRangeException"><paramref name="archetypeIndex"/> is not below <see cref="ArchetypeCount"/>.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly NativeArchetypeView GetArchetype(int archetypeIndex)
    {
        if ((uint)archetypeIndex >= (uint)_archetypeCount)
            NativeViewChecks.ThrowIndexOutOfRange();
        ViewArchetype* record = Archetypes + archetypeIndex;
        return new NativeArchetypeView(record->Header, Columns + archetypeIndex * _componentCount, SlotSizes, _componentCount,
            record->StructureVersion, _worldID, record->Count, archetypeIndex);
    }

    /// <summary>
    /// Returns batch <paramref name="batchIndex"/>: rows <see cref="NativeRowBatch.StartRow"/> to
    /// <see cref="NativeRowBatch.StartRow"/> + <see cref="NativeRowBatch.Count"/> - 1 of one archetype.
    /// </summary>
    /// <exception cref="IndexOutOfRangeException"><paramref name="batchIndex"/> is not below <see cref="BatchCount"/>.</exception>
    public readonly NativeRowBatch GetBatch(int batchIndex)
    {
        if ((uint)batchIndex >= (uint)BatchCount)
            NativeViewChecks.ThrowIndexOutOfRange();

        // largest archetype index whose first batch is <= batchIndex; empty archetypes are skipped because the next
        // archetype has the same first batch
        int low = 0;
        int high = _archetypeCount - 1;
        int* starts = BatchStarts;
        while (low < high)
        {
            int mid = (low + high + 1) >> 1;
            if (starts[mid] <= batchIndex)
                low = mid;
            else
                high = mid - 1;
        }

        int startRow = (batchIndex - starts[low]) * _rowsPerBatch;
        int count = Archetypes[low].Count - startRow;
        if (count > _rowsPerBatch)
            count = _rowsPerBatch;
        return new NativeRowBatch(low, startRow, count);
    }

    /// <summary>Whether archetype <paramref name="archetypeIndex"/> passes <see cref="NativeArchetypeView.IsValid"/>.</summary>
    public readonly bool IsArchetypeValid(int archetypeIndex)
    {
        if ((uint)archetypeIndex >= (uint)_archetypeCount)
            NativeViewChecks.ThrowIndexOutOfRange();
        ViewArchetype* record = Archetypes + archetypeIndex;
        return record->Header->StructureVersion == record->StructureVersion && record->Header->Count == record->Count;
    }

    /// <summary>
    /// <see langword="true"/> while every archetype of the view passes <see cref="NativeArchetypeView.IsValid"/>.
    /// O(archetypes). Does not see archetypes created after the view.
    /// </summary>
    public readonly bool IsValid()
    {
        if (Block == null)
            return false;
        for (int i = 0; i < _archetypeCount; i++)
        {
            ViewArchetype* record = Archetypes + i;
            if (record->Header->StructureVersion != record->StructureVersion || record->Header->Count != record->Count)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Runs <paramref name="job"/> once per archetype of the view on the calling thread, in archetype order.
    /// </summary>
    public readonly void RunArchetypes<TJob>(ref TJob job) where TJob : struct, INativeArchetypeJob
    {
        for (int i = 0; i < _archetypeCount; i++)
        {
            NativeArchetypeView archetype = GetArchetype(i);
            job.Execute(in archetype);
        }
    }

    /// <summary>Frees the view's native block. Main thread only, after every job that uses the view.</summary>
    public void Dispose()
    {
        if (Block != null)
            NativeAlloc.Free(Block, BlockBytes);
        this = default;
    }

    internal static NativeQueryView Create(QueryImpl query, ReadOnlySpan<ComponentID> components, int rowsPerBatch)
    {
        if (rowsPerBatch <= 0)
            throw new ArgumentOutOfRangeException(nameof(rowsPerBatch), "Rows per batch must be positive.");
        if (query.HasSparseRules)
            throw new NotSupportedException("A native view cannot filter rows by sparse components; remove the sparse rules from the query.");
        if (components.Length == 0)
            throw new ArgumentException("Name at least one component type.", nameof(components));

        Span<int> sizes = components.Length <= 32 ? stackalloc int[components.Length] : new int[components.Length];
        for (int i = 0; i < components.Length; i++)
        {
            ComponentID component = components[i];
            if (component.IsSparseComponent)
                throw new ArgumentException($"{component.Type.Name} is a sparse component; sparse components are not stored in archetype columns.", nameof(components));
            int size = component.Metadata.Factory.NativeElementSize;
            if (size == 0)
                throw new ArgumentException($"{component.Type.Name} contains managed references; its columns are managed arrays and cannot be part of a native view.", nameof(components));
            sizes[i] = size;
        }

        Span<Archetype> archetypes = query.AsSpan();
        int archetypeCount = archetypes.Length;
        int componentCount = components.Length;

        nuint archetypeBytes = Align((nuint)archetypeCount * (nuint)sizeof(ViewArchetype));
        nuint columnBytes = Align((nuint)archetypeCount * (nuint)componentCount * sizeof(int));
        nuint sizeBytes = Align((nuint)componentCount * sizeof(int));
        nuint batchBytes = Align((nuint)(archetypeCount + 1) * sizeof(int));
        nuint total = archetypeBytes + columnBytes + sizeBytes + batchBytes;

        byte* block = (byte*)NativeAlloc.AllocZeroed(total);
        NativeQueryView view = default;
        view.Block = block;
        view.BlockBytes = total;
        view.Archetypes = (ViewArchetype*)block;
        view.Columns = (int*)(block + archetypeBytes);
        view.SlotSizes = (int*)(block + archetypeBytes + columnBytes);
        view.BatchStarts = (int*)(block + archetypeBytes + columnBytes + sizeBytes);
        view._archetypeCount = archetypeCount;
        view._componentCount = componentCount;
        view._rowsPerBatch = rowsPerBatch;
        view._worldID = query.World.WorldID;

        for (int slot = 0; slot < componentCount; slot++)
            view.SlotSizes[slot] = sizes[slot];

        long rows = 0;
        int batches = 0;
        for (int a = 0; a < archetypeCount; a++)
        {
            ArchetypeHeader* header = archetypes[a].Header;
            ViewArchetype* record = view.Archetypes + a;
            record->Header = header;
            record->Count = header->Count;
            record->StructureVersion = header->StructureVersion;

            int* columns = view.Columns + a * componentCount;
            for (int slot = 0; slot < componentCount; slot++)
            {
                int column = header->FindColumn(components[slot].RawIndex);
                // a managed column (size 0) never matches an unmanaged slot; the size check above already excludes it
                columns[slot] = column != 0 && header->ColumnSizes[column] == sizes[slot] ? column : 0;
            }

            view.BatchStarts[a] = batches;
            rows += header->Count;
            batches += (header->Count + rowsPerBatch - 1) / rowsPerBatch;
        }
        view.BatchStarts[archetypeCount] = batches;
        view._rowCount = checked((int)rows);
        return view;
    }

    private static nuint Align(nuint bytes) => (bytes + 15) & ~(nuint)15;
}

/// <summary>A run of rows of one archetype of a <see cref="NativeQueryView"/>.</summary>
public readonly struct NativeRowBatch
{
    /// <summary>Index of the archetype in the view.</summary>
    public readonly int ArchetypeIndex;
    /// <summary>First row of the batch in the archetype.</summary>
    public readonly int StartRow;
    /// <summary>Number of rows in the batch; at least 1.</summary>
    public readonly int Count;

    internal NativeRowBatch(int archetypeIndex, int startRow, int count)
    {
        ArchetypeIndex = archetypeIndex;
        StartRow = startRow;
        Count = count;
    }
}

/// <summary>Code that runs once per archetype of a <see cref="NativeQueryView"/>.</summary>
/// <remarks>For Burst, implement it on an unmanaged struct.</remarks>
public interface INativeArchetypeJob
{
    /// <summary>Called once per archetype of the view, empty ones included.</summary>
    void Execute(in NativeArchetypeView archetype);
}
