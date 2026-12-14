using Frent.Core;
using Frent.Core.Memory;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Collections;

/// <summary>
/// The unmanaged per-world state that unmanaged readers (<see cref="Unmanaged.NativeEntityLookup"/>) hold a pointer to.
/// One block per world id; the block is never freed, only reset, so a stale pointer always reads a well-formed (empty
/// or newer) world.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WorldNativeState
{
    /// <summary>Entity table page directory, see <see cref="NativeEntityTable"/>. Moves when the table grows.</summary>
    public EntityLocation** Pages;
    /// <summary>Allocated pages; entity ids below <c>PageCount &lt;&lt; PageShift</c> are readable.</summary>
    public int PageCount;
    /// <summary>Changes every time this block is handed to a new world and when that world is disposed.</summary>
    public uint Generation;
    public ushort WorldID;
    /// <summary>1 while the owning world is alive.</summary>
    public byte IsAlive;

    private static nint[] _states = new nint[64];

    /// <summary>
    /// World id -> that world's entity table page directory (<c>EntityLocation**</c>), or 0 when it has none or is
    /// disposed. Lets <see cref="Entity"/> reach its location without loading the <see cref="World"/> object first,
    /// which keeps the dependent-load chain of <c>Get</c>/<c>Has</c> as short as with the old managed table.
    /// </summary>
    internal static nint[] Directories = new nint[64];
#if NET9_0_OR_GREATER
    private static readonly Lock _lock = new Lock();
#else
    private static readonly object _lock = new object();
#endif

    internal static WorldNativeState* Acquire(ushort worldId)
    {
        lock (_lock)
        {
            if (worldId >= _states.Length)
                Array.Resize(ref _states, Math.Max(_states.Length * 2, worldId + 1));
            if (worldId >= Directories.Length)
            {
                var grown = new nint[Math.Max(Directories.Length * 2, worldId + 1)];
                Array.Copy(Directories, grown, Directories.Length);
                Volatile.Write(ref Directories, grown);
            }
            Directories[worldId] = 0;
            var state = (WorldNativeState*)_states[worldId];
            if (state == null)
            {
                state = (WorldNativeState*)NativeAlloc.AllocZeroed((nuint)sizeof(WorldNativeState));
                _states[worldId] = (nint)state;
            }
            state->Pages = null;
            state->PageCount = 0;
            state->WorldID = worldId;
            state->Generation++;
            state->IsAlive = 1;
            return state;
        }
    }

    internal static void PublishPages(WorldNativeState* state, EntityLocation** pages, int pageCount)
    {
        state->Pages = pages;
        state->PageCount = pageCount;
        lock (_lock)
            Directories[state->WorldID] = (nint)pages;
    }

    /// <summary>The location of <paramref name="entityId"/> in world <paramref name="worldId"/>. No checks at all.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ref EntityLocation UnsafeLocation(ushort worldId, int entityId)
    {
        EntityLocation** pages = (EntityLocation**)Directories.UnsafeArrayIndex(worldId);
        // unsigned: no sign extension on the address math
        return ref pages[(uint)entityId >> NativeEntityTable.PageShift][(uint)entityId & NativeEntityTable.PageMask];
    }
}

/// <summary>
/// The entity id -> <see cref="EntityLocation"/> table of a world, in native memory.
/// </summary>
/// <remarks>
/// <para>
/// Locations live in fixed-size pages that never move once allocated, so a <c>ref EntityLocation</c> stays valid (and
/// live) across any number of entity creations until the world is disposed. Growth only appends pages and, rarely,
/// reallocates the small page directory. Slack is under one page.
/// </para>
/// <para>Do not copy this struct; it is a mutable field of <see cref="World"/>.</para>
/// </remarks>
internal unsafe struct NativeEntityTable
{
    internal const int PageShift = 10;
    internal const int PageSize = 1 << PageShift;     // 1024 locations, 12 KB; 1M entities need an 8 KB directory
    internal const int PageMask = PageSize - 1;

    private EntityLocation** _pages;
    private int _pageCount;
    private int _directoryLength;
    private WorldNativeState* _state;
    private bool _disposed;

    internal readonly WorldNativeState* State => _state;

    /// <summary>Pages are allocated on first use, so an empty world holds no table memory.</summary>
    public NativeEntityTable(ushort worldId)
    {
        _state = WorldNativeState.Acquire(worldId);
    }

    /// <summary>Number of entity ids that can be indexed without growing.</summary>
    public readonly int Capacity => _pageCount << PageShift;

    public ref EntityLocation this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            if ((uint)index < (uint)(_pageCount << PageShift))
                return ref _pages[(uint)index >> PageShift][(uint)index & PageMask];
            return ref GrowFor(index);
        }
    }

    /// <summary>No bounds check. <paramref name="index"/> must be below <see cref="Capacity"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ref EntityLocation UnsafeIndexNoResize(int index)
    {
        Debug.Assert((uint)index < (uint)Capacity);
        return ref _pages[(uint)index >> PageShift][(uint)index & PageMask];
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private ref EntityLocation GrowFor(int index)
    {
        if (index < 0)
            throw new ArgumentOutOfRangeException(nameof(index));
        EnsureCapacity(index + 1);
        return ref _pages[index >> PageShift][index & PageMask];
    }

    public void EnsureCapacity(int size)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(World));
        if (size <= Capacity)
            return;
        int pagesNeeded = (int)(((uint)size + PageMask) >> PageShift);
        if (pagesNeeded > _directoryLength)
        {
            // the old directory stays readable until the new one is published, then is freed
            int newLength = Math.Max(Math.Max(_directoryLength * 2, 4), pagesNeeded);
            var next = (EntityLocation**)NativeAlloc.AllocZeroed((nuint)newLength * (nuint)sizeof(void*));
            for (int i = 0; i < _pageCount; i++)
                next[i] = _pages[i];
            for (int i = _pageCount; i < pagesNeeded; i++)
                next[i] = (EntityLocation*)NativeAlloc.AllocZeroed((nuint)PageSize * (nuint)sizeof(EntityLocation));
            EntityLocation** old = _pages;
            int oldLength = _directoryLength;
            _pages = next;
            _directoryLength = newLength;
            _pageCount = pagesNeeded;
            WorldNativeState.PublishPages(_state, next, pagesNeeded);
            NativeAlloc.Free(old, (nuint)oldLength * (nuint)sizeof(void*));
            return;
        }
        for (int i = _pageCount; i < pagesNeeded; i++)
            _pages[i] = (EntityLocation*)NativeAlloc.AllocZeroed((nuint)PageSize * (nuint)sizeof(EntityLocation));
        _pageCount = pagesNeeded;
        _state->PageCount = pagesNeeded;
    }

    /// <summary>Frees every page. Further growth throws; further reads are invalid.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _state->IsAlive = 0;
        WorldNativeState.PublishPages(_state, null, 0);
        _state->Generation++;

        for (int i = 0; i < _pageCount; i++)
            NativeAlloc.Free(_pages[i], (nuint)PageSize * (nuint)sizeof(EntityLocation));
        NativeAlloc.Free(_pages, (nuint)_directoryLength * (nuint)sizeof(void*));
        _pages = null;
        _pageCount = 0;
        _directoryLength = 0;
    }
}
