using Frent.Updating;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Core.Archetypes;

/// <summary>
/// Precomputed recipe for moving one row from a source archetype to a destination archetype.
/// </summary>
/// <remarks>
/// Built once per (source, destination) pair and cached on the source archetype, so a structural change does not
/// walk the component maps or call into <see cref="ComponentBufferManager"/> for native columns.
/// <para>
/// Native columns (no managed references) are moved with raw byte copies using the element sizes in <see cref="ArchetypeHeader.ColumnSizes"/>.
/// Managed columns, and removed columns whose type has a destroyer, still go through the virtual
/// <see cref="ComponentBufferManager"/> methods so reference clearing and destroy callbacks behave exactly as before.
/// </para>
/// <para>
/// <see cref="_ops"/> layout, in segments:
/// <list type="bullet">
/// <item>[0, <see cref="_nativeMoveEnd"/>): (srcColumn, dstColumn, elementSize) triples for native columns present in both archetypes.</item>
/// <item>[<see cref="_nativeMoveEnd"/>, <see cref="_managedMoveEnd"/>): (srcColumn, dstColumn) pairs for managed columns present in both.</item>
/// <item>[<see cref="_managedMoveEnd"/>, <see cref="_nativeDropEnd"/>): (srcColumn, elementSize) pairs for native columns only in the source with no destroyer (swap back only).</item>
/// <item>[<see cref="_nativeDropEnd"/>, length): srcColumn for every other column only in the source (virtual Delete: destroyer + swap back + clear).</item>
/// </list>
/// </para>
/// </remarks>
internal sealed unsafe class ArchetypeMovePlan
{
    /// <summary>The destination archetype, or <see langword="null"/> for a delete plan (every column is dropped).</summary>
    internal readonly Archetype? Destination;
    private readonly int[] _ops;
    private readonly int _nativeMoveEnd;
    private readonly int _managedMoveEnd;
    private readonly int _nativeDropEnd;
    private readonly bool _hasSlowOps;

    /// <summary><see langword="true"/> when a column only in the source (every column, for a delete plan) has a destroy callback.</summary>
    internal readonly bool DropsHaveDestroyers;

    private ArchetypeMovePlan(Archetype? destination, int[] ops, int nativeMoveEnd, int managedMoveEnd, int nativeDropEnd, bool dropsHaveDestroyers)
    {
        Destination = destination;
        _ops = ops;
        _nativeMoveEnd = nativeMoveEnd;
        _managedMoveEnd = managedMoveEnd;
        _nativeDropEnd = nativeDropEnd;
        _hasSlowOps = nativeMoveEnd != ops.Length;
        DropsHaveDestroyers = dropsHaveDestroyers;
    }

    /// <summary>
    /// Creates the plan for moving a row of <paramref name="from"/> to <paramref name="to"/>, or for deleting a row when <paramref name="to"/> is <see langword="null"/>.
    /// </summary>
    internal static ArchetypeMovePlan Create(Archetype from, Archetype? to)
    {
        ComponentStorageRecord[] fromComponents = from.Components;
        byte[]? toMap = to?.ComponentTagTable;
        var fromTypes = from.ArchetypeTypeArray;

        var nativeMoves = new List<int>();
        var managedMoves = new List<int>();
        var nativeDrops = new List<int>();
        var slowDrops = new List<int>();
        bool dropsHaveDestroyers = false;

        foreach (int src in ColumnOrder(fromComponents.Length, to is null))
        {
            int dst = toMap is null ? 0 : toMap[fromTypes[src - 1].RawIndex] & GlobalWorldTables.IndexBits;
            ComponentBufferManager manager = fromComponents[src].BufferManager;
            int size = manager.NativeElementSize;

            if (dst != 0)
            {
                Debug.Assert(to!.Components[dst].BufferManager == manager);
                if (size != 0)
                {
                    nativeMoves.Add(src);
                    nativeMoves.Add(dst);
                    nativeMoves.Add(size);
                }
                else
                {
                    managedMoves.Add(src);
                    managedMoves.Add(dst);
                }
            }
            else if (size != 0 && !manager.HasDestroyer)
            {
                nativeDrops.Add(src);
                nativeDrops.Add(size);
            }
            else
            {
                slowDrops.Add(src);
                dropsHaveDestroyers |= manager.HasDestroyer;
            }
        }

        int nativeMoveEnd = nativeMoves.Count;
        int managedMoveEnd = nativeMoveEnd + managedMoves.Count;
        int nativeDropEnd = managedMoveEnd + nativeDrops.Count;
        nativeMoves.AddRange(managedMoves);
        nativeMoves.AddRange(nativeDrops);
        nativeMoves.AddRange(slowDrops);
        return new ArchetypeMovePlan(to, nativeMoves.ToArray(), nativeMoveEnd, managedMoveEnd, nativeDropEnd, dropsHaveDestroyers);
    }

    /// <summary>
    /// The order columns are visited in, which is the order destroy callbacks run in.
    /// Moves visit columns in ascending order (as the old per column move loop did).
    /// Deletes keep the order of the old unrolled <c>Archetype.DeleteEntity</c>: columns 9 and up ascending, then 8 down to 1.
    /// </summary>
    private static IEnumerable<int> ColumnOrder(int length, bool delete)
    {
        if (!delete)
        {
            for (int i = 1; i < length; i++)
                yield return i;
            yield break;
        }

        for (int i = 9; i < length; i++)
            yield return i;
        for (int i = Math.Min(length - 1, 8); i >= 1; i--)
            yield return i;
    }

    /// <summary>
    /// Moves row <paramref name="row"/> of <paramref name="from"/> to row <paramref name="newRow"/> of <see cref="Destination"/>,
    /// then fills the hole with row <paramref name="last"/> (the previous last row of <paramref name="from"/>).
    /// Columns only present in <paramref name="from"/> are destroyed (destroyer + swap back). New destination columns are left untouched.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Execute(Archetype from, int row, int last, int newRow)
    {
        Debug.Assert(Destination is not null);
        void** fromColumns = from.Header->Columns;
        void** toColumns = Destination!.Header->Columns;

        ref int ops = ref MemoryMarshal.GetArrayDataReference(_ops);
        int end = _nativeMoveEnd;

        if (row != last)
        {
            for (int i = 0; i < end; i += 3)
            {
                nuint size = (nuint)Unsafe.Add(ref ops, i + 2);
                byte* column = (byte*)fromColumns[Unsafe.Add(ref ops, i)];
                byte* source = column + (nuint)row * size;
                CopyElement((byte*)toColumns[Unsafe.Add(ref ops, i + 1)] + (nuint)newRow * size, source, size);
                CopyElement(source, column + (nuint)last * size, size);
            }
        }
        else
        {
            for (int i = 0; i < end; i += 3)
            {
                nuint size = (nuint)Unsafe.Add(ref ops, i + 2);
                CopyElement(
                    (byte*)toColumns[Unsafe.Add(ref ops, i + 1)] + (nuint)newRow * size,
                    (byte*)fromColumns[Unsafe.Add(ref ops, i)] + (nuint)row * size,
                    size);
            }
        }

        if (_hasSlowOps)
            ExecuteSlow(from, row, last, newRow);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ExecuteSlow(Archetype from, int row, int last, int newRow)
    {
        ComponentStorageRecord[] fromRunners = from.Components;
        int[] ops = _ops;

        if (_nativeMoveEnd < _managedMoveEnd)
        {
            ComponentStorageRecord[] destRunners = Destination!.Components;
            for (int i = _nativeMoveEnd; i < _managedMoveEnd; i += 2)
                destRunners[ops[i + 1]].PullComponentFromAndClear(in fromRunners[ops[i]], newRow, row, last);
        }

        if (row != last)
        {
            void** fromColumns = from.Header->Columns;
            for (int i = _managedMoveEnd; i < _nativeDropEnd; i += 2)
            {
                nuint size = (nuint)ops[i + 1];
                byte* column = (byte*)fromColumns[ops[i]];
                CopyElement(column + (nuint)row * size, column + (nuint)last * size, size);
            }
        }

        if (_nativeDropEnd < ops.Length)
            ExecuteSlowDrops(from, row, last);
    }

    /// <summary>
    /// Moves rows [0, <paramref name="count"/>) of <paramref name="from"/> to rows [<paramref name="destinationStart"/>, + <paramref name="count"/>) of <see cref="Destination"/>:
    /// one block copy per native column and one <see cref="Array.Copy(Array, int, Array, int, int)"/> per managed column present in both archetypes.
    /// Columns only in the source are not touched: no destroyer is called (the caller runs <see cref="CallDropDestroyers"/> first),
    /// and the caller fills or clears the source rows afterwards.
    /// </summary>
    internal void ExecuteBulk(Archetype from, int count, int destinationStart)
    {
        Debug.Assert(Destination is not null);
        if (count == 0)
            return;
        void** fromColumns = from.Header->Columns;
        void** toColumns = Destination!.Header->Columns;
        int[] ops = _ops;

        for (int i = 0; i < _nativeMoveEnd; i += 3)
        {
            long bytes = (long)count * ops[i + 2];
            Buffer.MemoryCopy(
                fromColumns[ops[i]],
                (byte*)toColumns[ops[i + 1]] + (nuint)destinationStart * (nuint)ops[i + 2],
                bytes,
                bytes);
        }

        if (_nativeMoveEnd < _managedMoveEnd)
        {
            ComponentStorageRecord[] fromRunners = from.Components;
            ComponentStorageRecord[] destRunners = Destination.Components;
            for (int i = _nativeMoveEnd; i < _managedMoveEnd; i += 2)
                fromRunners[ops[i]].CopyTo(0, in destRunners[ops[i + 1]], destinationStart, count);
        }
    }

    /// <summary>
    /// Calls the destroy callbacks of the columns this plan drops for one row, in the same column order as <see cref="Execute"/> and <see cref="ExecuteDelete"/>.
    /// The row itself is not moved or cleared.
    /// </summary>
    internal void CallDropDestroyers(Archetype from, int row)
    {
        ComponentStorageRecord[] fromRunners = from.Components;
        int[] ops = _ops;
        for (int i = _nativeDropEnd; i < ops.Length; i++)
        {
            ref ComponentStorageRecord column = ref fromRunners[ops[i]];
            if (column.BufferManager.HasDestroyer)
                column.CallDestroyer(row);
        }
    }

    /// <summary>
    /// Deletes row <paramref name="row"/> of <paramref name="from"/>: destroys every component and fills the hole with row <paramref name="last"/>.
    /// Only valid on a delete plan (<see cref="Destination"/> is <see langword="null"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ExecuteDelete(Archetype from, int row, int last)
    {
        Debug.Assert(Destination is null && _nativeMoveEnd == 0 && _managedMoveEnd == 0);
        if (row != last)
        {
            void** fromColumns = from.Header->Columns;
            ref int ops = ref MemoryMarshal.GetArrayDataReference(_ops);
            int end = _nativeDropEnd;
            for (int i = 0; i < end; i += 2)
            {
                nuint size = (nuint)Unsafe.Add(ref ops, i + 1);
                byte* column = (byte*)fromColumns[Unsafe.Add(ref ops, i)];
                CopyElement(column + (nuint)row * size, column + (nuint)last * size, size);
            }
        }

        if (_nativeDropEnd != _ops.Length)
            ExecuteSlowDrops(from, row, last);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ExecuteSlowDrops(Archetype from, int row, int last)
    {
        ComponentStorageRecord[] fromRunners = from.Components;
        int[] ops = _ops;
        DeleteComponentData deleteData = new DeleteComponentData(row, last);
        for (int i = _nativeDropEnd; i < ops.Length; i++)
            fromRunners[ops[i]].Delete(deleteData);
    }

    /// <summary>
    /// Copies one component of <paramref name="size"/> bytes between two non overlapping locations.
    /// Small sizes use overlapping 4/8/16 byte moves instead of a memmove call.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void CopyElement(byte* destination, byte* source, nuint size)
    {
        if (size <= 16)
        {
            if (size >= 8)
            {
                // 8..16 bytes: first and last 8, possibly overlapping
                ulong a = Unsafe.ReadUnaligned<ulong>(source);
                ulong b = Unsafe.ReadUnaligned<ulong>(source + size - 8);
                Unsafe.WriteUnaligned(destination, a);
                Unsafe.WriteUnaligned(destination + size - 8, b);
            }
            else if (size >= 4)
            {
                uint a = Unsafe.ReadUnaligned<uint>(source);
                uint b = Unsafe.ReadUnaligned<uint>(source + size - 4);
                Unsafe.WriteUnaligned(destination, a);
                Unsafe.WriteUnaligned(destination + size - 4, b);
            }
            else
            {
                for (nuint i = 0; i < size; i++)
                    destination[i] = source[i];
            }
        }
        else if (size <= 32)
        {
            // 17..32 bytes: first and last 16, possibly overlapping
            ulong a = Unsafe.ReadUnaligned<ulong>(source);
            ulong b = Unsafe.ReadUnaligned<ulong>(source + 8);
            ulong c = Unsafe.ReadUnaligned<ulong>(source + size - 16);
            ulong d = Unsafe.ReadUnaligned<ulong>(source + size - 8);
            Unsafe.WriteUnaligned(destination, a);
            Unsafe.WriteUnaligned(destination + 8, b);
            Unsafe.WriteUnaligned(destination + size - 16, c);
            Unsafe.WriteUnaligned(destination + size - 8, d);
        }
        else
        {
            Unsafe.CopyBlockUnaligned(destination, source, (uint)size);
        }
    }
}
