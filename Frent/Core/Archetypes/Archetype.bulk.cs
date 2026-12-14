using Frent.Collections;
using Frent.Updating;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Frent.Core.Archetypes;

// Whole-archetype row moves used by the by-query structural operations (Query.Tag, Query.AddComponent, Query.DeleteAll, ...).
// None of these call user code: destroyers, initers and events are the caller's job (see World.bulk.cs).
// They are only valid while no deferred creation is pending on either archetype.
unsafe partial class Archetype
{
    /// <summary>
    /// True when <paramref name="destination"/> is empty and has exactly the columns of this archetype in the same order,
    /// so a move of every row can swap the buffers instead of copying them (a tag-only change).
    /// </summary>
    internal bool CanSwapStorageWith(Archetype destination)
    {
#if DEBUG
        Debug.Assert(!destination._isTempCreationArchetype);
#endif
        if (destination.NextComponentIndex != 0 || ReferenceEquals(destination, this))
            return false;
        var mine = Components;
        var theirs = destination.Components;
        if (mine.Length != theirs.Length)
            return false;
        for (int i = 1; i < mine.Length; i++)
            if (!ReferenceEquals(mine[i].BufferManager, theirs[i].BufferManager))
                return false;
        return true;
    }

    /// <summary>
    /// Moves every row to the empty <paramref name="destination"/> by exchanging column buffers, entity rows, sparse bitsets and link ids.
    /// Only the entity table (archetype slot; rows keep their index) and link references are touched per entity.
    /// </summary>
    internal void SwapStorageWith(World world, Archetype destination)
    {
        Debug.Assert(CanSwapStorageWith(destination));
        ComponentStorageRecord[] mine = Components;
        ComponentStorageRecord[] theirs = destination.Components;
        for (int i = 1; i < mine.Length; i++)
        {
            ref ComponentStorageRecord a = ref mine[i];
            ref ComponentStorageRecord b = ref theirs[i];
            (a.Buffer, b.Buffer) = (b.Buffer, a.Buffer);
            void* native = a.Native;
            a.Native = b.Native;
            b.Native = native;
        }

        ArchetypeHeader* ha = Header;
        ArchetypeHeader* hb = destination.Header;
        EntityIDOnly* entityRows = ha->Entities;
        ha->Entities = hb->Entities;
        hb->Entities = entityRows;
        (ha->Capacity, hb->Capacity) = (hb->Capacity, ha->Capacity);
        (ha->Count, hb->Count) = (hb->Count, ha->Count);
        ha->SyncColumns(mine);
        hb->SyncColumns(theirs);

        (_sparseBits, destination._sparseBits) = (destination._sparseBits, _sparseBits);
        (_worldLinkIDs, destination._worldLinkIDs) = (destination._worldLinkIDs, _worldLinkIDs);

        int count = hb->Count;
        int slot = destination.RegistrySlot;
        EntityIDOnly* entities = hb->Entities;
        for (int i = 0; i < count; i++)
            world.EntityTable.UnsafeIndexNoResize(entities[i].ID).ArchetypeSlot = slot;

        destination.UpdateLinkReferencesForRows(world, 0, count);
    }

    /// <summary>
    /// Moves rows [0, <paramref name="count"/>) to the end of <paramref name="destination"/> and returns the first destination row.
    /// Columns in both archetypes are block copied (one copy per column), columns only in this archetype are dropped without calling destroyers,
    /// and columns only in the destination are left for the caller to write. The last remaining rows of this archetype fill the hole at the front.
    /// The entity table, sparse bitsets and link references are updated.
    /// </summary>
    internal int MoveRowsTo(World world, Archetype destination, int count)
    {
        Debug.Assert(!ReferenceEquals(destination, this));
        int oldCount = NextComponentIndex;
        Debug.Assert((uint)count <= (uint)oldCount);

        if (count == oldCount && CanSwapStorageWith(destination))
        {
            SwapStorageWith(world, destination);
            return 0;
        }

        int dstStart = destination.NextComponentIndex;
        int dstEnd = dstStart + count;
        if (dstEnd > destination.Header->Capacity)
            destination.Resize((int)BitOperations.RoundUpToPowerOf2((uint)dstEnd));

        GetMovePlan(destination).ExecuteBulk(this, count, dstStart);

        EntityIDOnly* dstEntities = destination.Header->Entities;
        Buffer.MemoryCopy(Header->Entities, dstEntities + dstStart, (long)count * sizeof(EntityIDOnly), (long)count * sizeof(EntityIDOnly));

        // sparse bitsets
        int srcBits = Math.Min(_sparseBits.Length, count);
        if (srcBits != 0)
        {
            destination._sparseBits.EnsureLength(dstStart + srcBits);
            _sparseBits.Span.Slice(0, srcBits).CopyTo(destination._sparseBits.Span.Slice(dstStart));
        }
        destination.ClearBitsetRange(dstStart + srcBits, dstEnd);

        // links
        int srcLinks = Math.Min(_worldLinkIDs.Length, count);
        if (srcLinks != 0)
        {
            Span<int> from = _worldLinkIDs.Span.Slice(0, srcLinks);
            for (int i = 0; i < from.Length; i++)
            {
                int linkId = from[i];
                if (linkId == 0)
                    continue;
                from[i] = 0;
                destination._worldLinkIDs.GetOrGrow(dstStart + i) = linkId;
                world.UpdateLinkReferences(linkId, destination, dstStart + i);
            }
        }

        int slot = destination.RegistrySlot;
        for (int i = dstStart; i < dstEnd; i++)
        {
            ref EntityLocation location = ref world.EntityTable.UnsafeIndexNoResize(dstEntities[i].ID);
            location.ArchetypeSlot = slot;
            location.Index = i;
        }
        destination.NextComponentIndex = dstEnd;

        FillFrontHole(world, count, oldCount);
        return dstStart;
    }

    /// <summary>
    /// Removes rows [0, <paramref name="count"/>) without calling destroyers, clearing their sparse bitsets and link ids, and fills the hole with the last rows.
    /// The entity table entries of the removed entities are not touched.
    /// </summary>
    internal void RemoveFrontRows(World world, int count)
    {
        int oldCount = NextComponentIndex;
        Debug.Assert((uint)count <= (uint)oldCount);

        ClearBitsetRange(0, count);
        int links = Math.Min(_worldLinkIDs.Length, count);
        if (links != 0)
            _worldLinkIDs.Span.Slice(0, links).Clear();

        FillFrontHole(world, count, oldCount);
    }

    /// <summary>
    /// Rows [0, <paramref name="hole"/>) have left; moves the last min(hole, remaining) rows into the front so rows stay dense,
    /// then clears managed references past the new count.
    /// </summary>
    private void FillFrontHole(World world, int hole, int oldCount)
    {
        int remaining = oldCount - hole;
        int fill = Math.Min(hole, remaining);
        int fillFrom = oldCount - fill;
        ComponentStorageRecord[] columns = Components;

        if (fill != 0)
        {
            // the source rows [fillFrom, oldCount) never overlap the target rows [0, fill), since fillFrom >= hole >= fill
            for (int i = 1; i < columns.Length; i++)
                columns[i].CopyTo(fillFrom, in columns[i], 0, fill);

            EntityIDOnly* entities = Header->Entities;
            Buffer.MemoryCopy(entities + fillFrom, entities, (long)fill * sizeof(EntityIDOnly), (long)fill * sizeof(EntityIDOnly));
            for (int i = 0; i < fill; i++)
                world.EntityTable.UnsafeIndexNoResize(entities[i].ID).Index = i;

            int bits = _sparseBits.Length;
            if (bits > fillFrom)
            {
                int copy = Math.Min(bits, oldCount) - fillFrom;
                _sparseBits.Span.Slice(fillFrom, copy).CopyTo(_sparseBits.Span);
                ClearBitsetRange(copy, fill);
            }
            else
            {
                ClearBitsetRange(0, fill);
            }

            if (_worldLinkIDs.Length > fillFrom)
            {
                Span<int> links = _worldLinkIDs.Span;
                int end = Math.Min(links.Length, oldCount);
                for (int i = fillFrom; i < end; i++)
                {
                    int linkId = links[i];
                    if (linkId == 0)
                        continue;
                    links[i] = 0;
                    int row = i - fillFrom;
                    links[row] = linkId;
                    world.UpdateLinkReferences(linkId, this, row);
                }
            }
        }

        // managed columns keep copies of rows that left; drop them so the GC can collect what they reference
        for (int i = 1; i < columns.Length; i++)
            columns[i].ClearRange(remaining, oldCount - remaining);

        NextComponentIndex = remaining;
    }

    private void ClearBitsetRange(int start, int end)
    {
        end = Math.Min(end, _sparseBits.Length);
        if (end > start)
            _sparseBits.Span.Slice(start, end - start).Clear();
    }

    private void UpdateLinkReferencesForRows(World world, int start, int end)
    {
        end = Math.Min(end, _worldLinkIDs.Length);
        if (end <= start)
            return;
        Span<int> links = _worldLinkIDs.Span;
        for (int i = start; i < end; i++)
        {
            if (links[i] != 0)
                world.UpdateLinkReferences(links[i], this, i);
        }
    }

    /// <summary>Makes sure rows [Count, Count + <paramref name="extra"/>) exist, growing to a power of two.</summary>
    internal void EnsureFreeRows(int extra)
    {
        int needed = NextComponentIndex + extra;
        if (needed > Header->Capacity)
            Resize((int)BitOperations.RoundUpToPowerOf2((uint)needed));
    }
}
