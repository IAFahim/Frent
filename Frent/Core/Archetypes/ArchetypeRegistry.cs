using Frent.Core.Memory;
using Frent.Updating;
using System.Runtime.CompilerServices;

namespace Frent.Core.Archetypes;

/// <summary>
/// Process-wide slot numbers for live archetypes, so that an <see cref="EntityLocation"/> can name its archetype with a
/// 32-bit slot instead of a managed reference.
/// </summary>
/// <remarks>
/// <para>
/// Every <see cref="Archetype"/> (normal and deferred creation buffer) of a live world holds one slot from
/// <see cref="World.ArchetypeAdded"/> until the world is disposed. Slot 0 is never handed out; it means "no archetype"
/// (a dead entity).
/// </para>
/// <para>
/// Two views of the same slots: a managed <see cref="Archetype"/> array for Frent's own code, and a native, paged
/// <see cref="ArchetypeHeader"/> pointer directory for unmanaged readers (<see cref="Unmanaged.NativeEntityLookup"/>).
/// The directory address and every page address are fixed for the life of the process, so a job may read them while
/// another thread registers archetypes of another world. The managed array is replaced (copied) when it grows; old
/// copies stay correct for every slot they contain.
/// </para>
/// </remarks>
internal static unsafe class ArchetypeRegistry
{
    internal const int PageShift = 10;
    internal const int PageSize = 1 << PageShift;
    internal const int PageMask = PageSize - 1;
    internal const int MaxPages = 4096; // 4M concurrently live archetypes across all worlds; the directory is 32 KB

    /// <summary>
    /// What hot paths need from an archetype, one entry per slot, so that <c>Entity.Get</c>/<c>Has</c> reach the
    /// component index table and the columns with the same number of dependent loads as when the location held the
    /// archetype reference itself.
    /// </summary>
    internal struct Entry
    {
        public Archetype? Archetype;
        public byte[]? ComponentTagTable;
        public ComponentStorageRecord[]? Components;
    }

    /// <summary>Slot -> archetype. Slot 0 is always empty.</summary>
    internal static Entry[] Entries = new Entry[64];

    /// <summary>Page directory: <c>Directory[slot &gt;&gt; PageShift][slot &amp; PageMask]</c> is the slot's header.</summary>
    internal static readonly ArchetypeHeader*** Directory = (ArchetypeHeader***)NativeAlloc.AllocZeroed((nuint)(MaxPages * sizeof(void*)));

    private static int _nextSlot = 1;
    private static int[] _freeSlots = new int[16];
    private static int _freeCount;

#if NET9_0_OR_GREATER
    private static readonly Lock _lock = new Lock();
#else
    private static readonly object _lock = new object();
#endif

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Archetype Get(int slot) => Entries.UnsafeArrayIndex(slot).Archetype!;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ref Entry GetEntry(int slot) => ref Entries.UnsafeArrayIndex(slot);

    /// <summary>Call after <see cref="Archetype.ComponentTagTable"/> of a registered archetype was replaced.</summary>
    internal static void SyncComponentTagTable(Archetype archetype)
    {
        if (archetype.RegistrySlot == 0)
            return;
        lock (_lock)
            Entries[archetype.RegistrySlot].ComponentTagTable = archetype.ComponentTagTable;
    }

    internal static void SyncDeferredColumns(Archetype archetype)
    {
        lock (_lock)
            Entries[archetype.RegistrySlot].Components = archetype.Components;
    }

    internal static int Register(Archetype archetype)
    {
        lock (_lock)
        {
            int slot;
            if (_freeCount > 0)
            {
                slot = _freeSlots[--_freeCount];
            }
            else
            {
                slot = _nextSlot;
                if ((slot >> PageShift) >= MaxPages)
                    throw new InvalidOperationException($"More than {MaxPages * PageSize - 1} archetypes are alive across all worlds.");
                _nextSlot = slot + 1;
            }

            Entry[] entries = Entries;
            if (slot >= entries.Length)
            {
                var grown = new Entry[entries.Length * 2];
                Array.Copy(entries, grown, entries.Length);
                Volatile.Write(ref Entries, grown);
                entries = grown;
            }

            ref ArchetypeHeader** page = ref Directory[slot >> PageShift];
            if (page is null)
                page = (ArchetypeHeader**)NativeAlloc.AllocZeroed((nuint)(PageSize * sizeof(void*)));

            page[slot & PageMask] = archetype.Header;
            entries[slot] = new Entry
            {
                Archetype = archetype,
                ComponentTagTable = archetype.ComponentTagTable,
                Components = archetype.Components,
            };
            return slot;
        }
    }

    internal static void Unregister(int slot)
    {
        if (slot == 0)
            return;
        lock (_lock)
        {
            Entries[slot] = default;
            Directory[slot >> PageShift][slot & PageMask] = null;
            if (_freeCount == _freeSlots.Length)
                Array.Resize(ref _freeSlots, _freeSlots.Length * 2);
            _freeSlots[_freeCount++] = slot;
        }
    }

    /// <summary>The header of <paramref name="slot"/>, or null. Safe to call from any thread.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ArchetypeHeader* GetHeader(ArchetypeHeader*** directory, int slot)
    {
        ArchetypeHeader** page = directory[(uint)slot >> PageShift];
        return page == null ? null : page[slot & PageMask];
    }
}
