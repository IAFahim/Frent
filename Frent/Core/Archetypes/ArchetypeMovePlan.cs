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
    private readonly byte _gap;
    private readonly sbyte _shift;
    private const int IdentityGap = byte.MaxValue;
    private const int InlineMapGap = byte.MaxValue - 1;
    private const uint PackedMaxNativeSize = uint.MaxValue >> 7;

    /// <summary><see langword="true"/> when a column only in the source (every column, for a delete plan) has a destroy callback.</summary>
    internal readonly bool DropsHaveDestroyers;

    private ArchetypeMovePlan(Archetype destination, int gap, int shift)
    {
        Destination = destination;
        _ops = Array.Empty<int>();
        _gap = (byte)gap;
        _shift = (sbyte)shift;
    }

    private ArchetypeMovePlan(Archetype destination, int inlineMap)
    {
        Destination = destination;
        _ops = Array.Empty<int>();
        _gap = InlineMapGap;
        _nativeMoveEnd = inlineMap;
    }

    private static int SingleGap(ArchetypeHeader* shorter, ArchetypeHeader* longer)
    {
        ushort* a = shorter->ColumnComponentIds;
        ushort* b = longer->ColumnComponentIds;
        int count = shorter->ColumnCount;
        int gap = 1;
        while (gap <= count && a[gap] == b[gap])
            gap++;
        if (shorter->ColumnCount == longer->ColumnCount)
            return gap > count ? gap : 0;
        for (int i = gap; i <= count; i++)
            if (a[i] != b[i + 1])
                return 0;
        return gap;
    }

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
        if (to is not null && from.Header->NeedsDeletePlan == 0 && to.Header->NeedsDeletePlan == 0)
        {
            int shift = to.Header->ColumnCount - from.Header->ColumnCount;
            int gap = shift switch
            {
                0 => SingleGap(from.Header, to.Header),
                1 => SingleGap(from.Header, to.Header),
                -1 => SingleGap(to.Header, from.Header),
                _ => 0
            };
            if (gap != 0)
                return new ArchetypeMovePlan(to, gap, shift);
        }

        if (to is not null && from.ArchetypeTypeArray == to.ArchetypeTypeArray)
            return new ArchetypeMovePlan(to, IdentityGap, 0);

        ComponentStorageRecord[] fromComponents = from.Components;
        byte[]? toMap = to?.ComponentTagTable;
        var fromTypes = from.ArchetypeTypeArray;

        int columns = fromComponents.Length - 1;
        if (columns is > 0 and <= 4 && to is not null && to.Components.Length > fromComponents.Length)
        {
            int inlineMap = 0;
            bool hasManaged = false;
            for (int i = 0; i < columns; i++)
            {
                int dst = toMap![fromTypes[i].RawIndex] & GlobalWorldTables.IndexBits;
                if (dst == 0)
                {
                    inlineMap = 0;
                    break;
                }
                inlineMap |= dst << (i * 8);
                hasManaged |= from.Header->ColumnSizes[i + 1] == 0;
            }
            if (inlineMap != 0 && hasManaged)
                return new ArchetypeMovePlan(to, inlineMap);
        }

        Span<int> scratch = stackalloc int[8 * columns];
        Span<int> nativeMoves = scratch.Slice(0, 3 * columns);
        Span<int> managedMoves = scratch.Slice(3 * columns, 2 * columns);
        Span<int> nativeDrops = scratch.Slice(5 * columns, 2 * columns);
        Span<int> slowDrops = scratch.Slice(7 * columns, columns);
        int nativeMoveCount = 0, managedMoveCount = 0, nativeDropCount = 0, slowDropCount = 0;
        bool dropsHaveDestroyers = false;
        int highDeleteColumns = Math.Max(columns - 8, 0);

        for (int i = 0; i < columns; i++)
        {
            int src = to is not null ? i + 1 : i < highDeleteColumns ? i + 9 : columns - i;
            int dst = toMap is null ? 0 : toMap[fromTypes[src - 1].RawIndex] & GlobalWorldTables.IndexBits;
            ComponentBufferManager manager = fromComponents[src].BufferManager;
            int size = manager.NativeElementSize;

            if (dst != 0)
            {
                Debug.Assert(to!.Components[dst].BufferManager == manager);
                if (size != 0)
                {
                    nativeMoves[nativeMoveCount++] = src;
                    nativeMoves[nativeMoveCount++] = dst;
                    nativeMoves[nativeMoveCount++] = size;
                }
                else
                {
                    managedMoves[managedMoveCount++] = src;
                    managedMoves[managedMoveCount++] = dst;
                }
            }
            else if (size != 0 && !manager.HasDestroyer)
            {
                nativeDrops[nativeDropCount++] = src;
                nativeDrops[nativeDropCount++] = size;
            }
            else
            {
                slowDrops[slowDropCount++] = src;
                dropsHaveDestroyers |= manager.HasDestroyer;
            }
        }

        if (to is not null && columns != 0 && nativeMoveCount == 3 * columns
            && managedMoveCount == 0 && nativeDropCount == 0 && slowDropCount == 0)
        {
            bool canPack = true;
            for (int i = 0; i < columns; i++)
            {
                int at = 3 * i;
                uint target = (uint)nativeMoves[at + 1];
                uint size = (uint)nativeMoves[at + 2];
                if (nativeMoves[at] != i + 1 || target == 0 || target > 127 || size == 0 || size > PackedMaxNativeSize)
                {
                    canPack = false;
                    break;
                }
            }
            if (canPack)
            {
                int[] packed = new int[columns];
                for (int i = 0; i < columns; i++)
                    packed[i] = unchecked((int)(((uint)nativeMoves[3 * i + 2] << 7) | (uint)nativeMoves[3 * i + 1]));
                return new ArchetypeMovePlan(to, packed, -columns, columns, columns, false);
            }
        }

        int nativeMoveEnd = nativeMoveCount;
        int managedMoveEnd = nativeMoveEnd + managedMoveCount;
        int nativeDropEnd = managedMoveEnd + nativeDropCount;
        int length = nativeDropEnd + slowDropCount;
        int[] ops = length == 0 ? Array.Empty<int>() : new int[length];
        nativeMoves.Slice(0, nativeMoveCount).CopyTo(ops);
        managedMoves.Slice(0, managedMoveCount).CopyTo(ops.AsSpan(nativeMoveEnd));
        nativeDrops.Slice(0, nativeDropCount).CopyTo(ops.AsSpan(managedMoveEnd));
        slowDrops.Slice(0, slowDropCount).CopyTo(ops.AsSpan(nativeDropEnd));
        return new ArchetypeMovePlan(to, ops, nativeMoveEnd, managedMoveEnd, nativeDropEnd, dropsHaveDestroyers);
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
        int gap = _gap;
        if (gap == 0)
        {
            ExecuteMapped(from, row, last, newRow);
            return;
        }
        if (gap >= InlineMapGap)
        {
            if (gap == IdentityGap)
                ExecuteIdentity(from, row, last, newRow);
            else
                ExecuteInlineMap(from, row, last, newRow);
            return;
        }

        void** fromColumns = from.Header->Columns;
        void** toColumns = Destination!.Header->Columns;
        int* sizes = from.Header->ColumnSizes;
        int stop = from.Header->ColumnCount + 1;
        int end = gap, dst = 1, src = 1;
        if (row == last)
        {
            while (true)
            {
                for (; src < end; src++, dst++)
                {
                    nuint size = (nuint)sizes[src];
                    byte* a = (byte*)fromColumns[src] + (nuint)row * size;
                    byte* b = (byte*)toColumns[dst] + (nuint)newRow * size;
                    if (size == 1)
                        *b = *a;
                    else if (size == 2)
                        Unsafe.WriteUnaligned(b, Unsafe.ReadUnaligned<ushort>(a));
                    else
                        CopyElement(b, a, size);
                }
                if (src >= stop)
                    return;
                if (_shift < 0)
                    src++;
                else
                    dst++;
                end = stop;
            }
        }

        for (; src < stop; src++)
        {
            nuint size = (nuint)sizes[src];
            byte* column = (byte*)fromColumns[src];
            byte* source = column + (nuint)row * size;
            if (src != gap || _shift >= 0)
            {
                dst = src < gap ? src : src + _shift;
                CopyElement((byte*)toColumns[dst] + (nuint)newRow * size, source, size);
            }
            CopyElement(source, column + (nuint)last * size, size);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ExecuteIdentity(Archetype from, int row, int last, int newRow)
    {
        ArchetypeHeader* src = from.Header;
        ArchetypeHeader* dst = Destination!.Header;
        for (int i = 1; i <= src->ColumnCount; i++)
        {
            nuint size = (nuint)src->ColumnSizes[i];
            if (size == 0)
                continue;
            byte* column = (byte*)src->Columns[i];
            byte* value = column + (nuint)row * size;
            CopyElement((byte*)dst->Columns[i] + (nuint)newRow * size, value, size);
            if (row != last)
                CopyElement(value, column + (nuint)last * size, size);
        }

        var fromRunners = from.Components;
        var toRunners = Destination.Components;
        for (int i = 1; i <= src->ColumnCount; i++)
            if (src->ColumnSizes[i] == 0)
                toRunners[i].PullComponentFromAndClear(in fromRunners[i], newRow, row, last);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int InlineDestination(int sourceColumn) => (_nativeMoveEnd >> ((sourceColumn - 1) * 8)) & byte.MaxValue;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ExecuteInlineMap(Archetype from, int row, int last, int newRow)
    {
        ArchetypeHeader* src = from.Header;
        ArchetypeHeader* dst = Destination!.Header;
        for (int i = 1; i <= src->ColumnCount; i++)
        {
            nuint size = (nuint)src->ColumnSizes[i];
            if (size == 0)
                continue;
            byte* column = (byte*)src->Columns[i];
            byte* value = column + (nuint)row * size;
            CopyElement((byte*)dst->Columns[InlineDestination(i)] + (nuint)newRow * size, value, size);
            if (row != last)
                CopyElement(value, column + (nuint)last * size, size);
        }

        var fromRunners = from.Components;
        var toRunners = Destination.Components;
        for (int i = 1; i <= src->ColumnCount; i++)
            if (src->ColumnSizes[i] == 0)
                toRunners[InlineDestination(i)].PullComponentFromAndClear(in fromRunners[i], newRow, row, last);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ExecutePackedNative(Archetype from, int row, int last, int newRow)
    {
        void** fromColumns = from.Header->Columns;
        void** toColumns = Destination!.Header->Columns;
        for (int i = 0; i < _ops.Length; i++)
        {
            uint op = unchecked((uint)_ops[i]);
            nuint size = (nuint)(op >> 7);
            byte* column = (byte*)fromColumns[i + 1];
            byte* source = column + (nuint)row * size;
            CopyElement((byte*)toColumns[(int)(op & 127)] + (nuint)newRow * size, source, size);
            if (row != last)
                CopyElement(source, column + (nuint)last * size, size);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ExecuteMapped(Archetype from, int row, int last, int newRow)
    {
        if (_nativeMoveEnd < 0)
        {
            ExecutePackedNative(from, row, last, newRow);
            return;
        }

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
        if (_gap >= InlineMapGap)
        {
            if (_gap == InlineMapGap)
            {
                ExecuteInlineMapBulk(from, count, destinationStart);
                return;
            }
            int columns = from.Header->ColumnCount;
            int* sizes = from.Header->ColumnSizes;
            for (int i = 1; i <= columns; i++)
            {
                int size = sizes[i];
                if (size == 0)
                    continue;
                long bytes = (long)count * size;
                Buffer.MemoryCopy(fromColumns[i], (byte*)toColumns[i] + (nuint)destinationStart * (nuint)size, bytes, bytes);
            }

            var fromRunners = from.Components;
            var toRunners = Destination.Components;
            for (int i = 1; i <= columns; i++)
                if (sizes[i] == 0)
                    fromRunners[i].CopyTo(0, in toRunners[i], destinationStart, count);
            return;
        }
        if (_gap != 0)
        {
            int* sizes = from.Header->ColumnSizes;
            for (int i = 1; i <= from.Header->ColumnCount; i++)
            {
                if (i == _gap && _shift < 0)
                    continue;
                int dst = i < _gap ? i : i + _shift;
                long bytes = (long)count * sizes[i];
                Buffer.MemoryCopy(fromColumns[i], (byte*)toColumns[dst] + (nuint)destinationStart * (nuint)sizes[i], bytes, bytes);
            }
            return;
        }
        if (_nativeMoveEnd < 0)
        {
            for (int i = 0; i < _ops.Length; i++)
            {
                uint op = unchecked((uint)_ops[i]);
                nuint size = (nuint)(op >> 7);
                long bytes = (long)count * (long)size;
                Buffer.MemoryCopy(fromColumns[i + 1],
                    (byte*)toColumns[(int)(op & 127)] + (nuint)destinationStart * size, bytes, bytes);
            }
            return;
        }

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

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ExecuteInlineMapBulk(Archetype from, int count, int destinationStart)
    {
        ArchetypeHeader* src = from.Header;
        ArchetypeHeader* dst = Destination!.Header;
        for (int i = 1; i <= src->ColumnCount; i++)
        {
            int size = src->ColumnSizes[i];
            if (size == 0)
                continue;
            long bytes = (long)count * size;
            Buffer.MemoryCopy(src->Columns[i], (byte*)dst->Columns[InlineDestination(i)] + (nuint)destinationStart * (nuint)size, bytes, bytes);
        }

        var fromRunners = from.Components;
        var toRunners = Destination.Components;
        for (int i = 1; i <= src->ColumnCount; i++)
            if (src->ColumnSizes[i] == 0)
                fromRunners[i].CopyTo(0, in toRunners[InlineDestination(i)], destinationStart, count);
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
