using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Native.Tests;

[NonParallelizable]
public unsafe class QueryOwnershipTests
{
    private enum Kind { Alloc, Reject, Free }
    private readonly record struct Event(Kind Operation, nuint Size, nuint Align);
    private readonly record struct Balance(long Bytes, int Blocks);
    private readonly record struct Refusal(nuint? Size, nuint Align);

    [Flags]
    private enum Fault
    {
        None = 0, SlotCapacity = 1, EventCapacity = 2, InvalidAlignment = 4,
        AllocationReturnedNull = 8, AllocateException = 16, FreeException = 32,
        UnownedPointer = 64, SizeAlignmentMismatch = 128, CleanupException = 256,
    }

    private readonly record struct Block(nint Pointer, nuint Size, nuint Align);

    private sealed class Ledger
    {
        public readonly Block[] Blocks;
        private readonly Event[] _events;
        public Refusal? RejectOne;
        public bool InjectAllocationException;
        public Fault Faults;
        public int EventCount { get; private set; }

        public Ledger(int blocks = 64, int events = 128)
        {
            Blocks = new Block[blocks];
            _events = new Event[events];
        }

        public bool HasEventRoom()
        {
            if (EventCount < _events.Length) return true;
            Faults |= Fault.EventCapacity;
            return false;
        }

        public void Record(Kind kind, nuint size, nuint align)
        {
            if (HasEventRoom()) _events[EventCount++] = new(kind, size, align);
        }

        public Event[] EventsSince(int start) => _events.AsSpan(start, EventCount - start).ToArray();

        public Balance Balance
        {
            get
            {
                long bytes = 0;
                int count = 0;
                foreach (Block block in Blocks)
                {
                    if (block.Pointer == 0) continue;
                    bytes += checked((long)block.Size);
                    ++count;
                }
                return new(bytes, count);
            }
        }

        public void ReclaimOrphans()
        {
            for (int i = 0; i < Blocks.Length; ++i)
            {
                if (Blocks[i].Pointer == 0) continue;
                try
                {
                    NativeMemory.AlignedFree((void*)Blocks[i].Pointer);
                    Blocks[i] = default;
                }
                catch (Exception) { Faults |= Fault.CleanupException; }
            }
        }
    }

    // NativeAllocator supplies no client-data pointer. This nonparallel fixture activates a preallocated ledger
    // per world and uses the host allocator directly, so a deliberately red run leaves Default untouched.
    private static Ledger? s_active;

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void* Allocate(nuint size, nuint align)
    {
        Ledger? ledger = s_active;
        if (ledger is null) return null;
        void* unpublished = null;
        try
        {
            if (!ledger.HasEventRoom()) return null;
            if (align == 0 || (align & (align - 1)) != 0)
            {
                ledger.Faults |= Fault.InvalidAlignment;
                return null;
            }
            if (ledger.RejectOne is { } rule && align == rule.Align && (rule.Size is null || size == rule.Size))
            {
                ledger.RejectOne = null;
                ledger.Record(Kind.Reject, size, align);
                return null;
            }

            int slot = 0;
            while (slot < ledger.Blocks.Length && ledger.Blocks[slot].Pointer != 0) ++slot;
            if (slot == ledger.Blocks.Length)
            {
                ledger.Faults |= Fault.SlotCapacity;
                return null;
            }

            if (ledger.InjectAllocationException)
            {
                ledger.InjectAllocationException = false;
                throw new OutOfMemoryException();
            }
            unpublished = NativeMemory.AlignedAlloc(size == 0 ? 1u : size, align < 16 ? 16u : align);
            if (unpublished == null)
            {
                ledger.Faults |= Fault.AllocationReturnedNull;
                return null;
            }
            ledger.Blocks[slot] = new((nint)unpublished, size, align);
            ledger.Record(Kind.Alloc, size, align);
            return unpublished;
        }
        catch (Exception)
        {
            ledger.Faults |= Fault.AllocateException;
            // If native allocation completed but accounting could not, no ECS caller owns this pointer.
            if (unpublished != null)
            {
                try
                {
                    NativeMemory.AlignedFree(unpublished);
                    for (int i = 0; i < ledger.Blocks.Length; ++i)
                        if (ledger.Blocks[i].Pointer == (nint)unpublished) ledger.Blocks[i] = default;
                }
                catch (Exception) { ledger.Faults |= Fault.CleanupException; }
            }
            return null;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void Free(void* pointer, nuint size, nuint align)
    {
        Ledger? ledger = s_active;
        if (ledger is null) return;
        try
        {
            if (pointer != null)
            {
                for (int i = 0; i < ledger.Blocks.Length; ++i)
                {
                    Block block = ledger.Blocks[i];
                    if (block.Pointer != (nint)pointer) continue;
                    if (block.Size != size || block.Align != align) ledger.Faults |= Fault.SizeAlignmentMismatch;
                    // Free recorded ownership even when metadata is wrong or the diagnostic trace is full.
                    NativeMemory.AlignedFree((void*)block.Pointer);
                    ledger.Blocks[i] = default;
                    ledger.Record(Kind.Free, size, align);
                    return;
                }
            }
            ledger.Faults |= Fault.UnownedPointer;
        }
        catch (Exception) { ledger.Faults |= Fault.FreeException; }
    }

    private static Balance WithTrackedWorld(Action<NativeWorld, Ledger> exercise)
    {
        var ledger = new Ledger();
        Assert.That(Interlocked.CompareExchange(ref s_active, ledger, null), Is.Null);
        NativeWorld world = default;
        Balance afterDispose = default;
        try
        {
            world = NativeWorld.Create(16, new NativeAllocator { Allocate = &Allocate, Free = &Free });
            exercise(world, ledger);
        }
        finally
        {
            try
            {
                if (world.IsCreated) world.Dispose();
                afterDispose = ledger.Balance;
            }
            finally
            {
                // Check retention and callback faults only after recovering any stock orphans.
                ledger.ReclaimOrphans();
                Interlocked.Exchange(ref s_active, null);
            }
        }
        Assert.That(ledger.Faults, Is.EqualTo(Fault.None), "allocator bookkeeping faults after native cleanup");
        return afterDispose;
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RejectingNonEnableableDisabledQueryOwnsNoNativeBlock(bool direct)
    {
        Balance before = default, immediate = default;
        int calls = -1;
        var disposed = WithTrackedWorld((world, ledger) =>
        {
            world.CreateEntity(new Position(7, 0, 0));
            before = ledger.Balance;
            int start = ledger.EventCount, count = world._data->QueryCount;
            Action invalid = direct
                ? () => world.CreateQuery(default(QueryDesc).WithDisabled(ComponentType<Position>.Value))
                : () => world.Query().WithDisabled<Position>().Build();
            for (int i = 0; i < 4; i++)
                Assert.That(Assert.Throws<ArgumentException>(() => invalid())!.Message, Does.Contain("Position is not enableable"));
            immediate = ledger.Balance;
            calls = ledger.EventCount - start;
            Assert.That(world._data->QueryCount, Is.EqualTo(count), "invalid query was cached");

            var ignored = world.Query().WithDisabled<Position>().WithOptions(QueryOptions.IgnoreEnabledState).Build();
            Assert.That(ignored.CalculateEntityCount(), Is.EqualTo(1), "IgnoreEnabledState makes the filter presence-only");
            Entity e = world.CreateEntity(new EnA(5));
            world.SetComponentEnabled<EnA>(e, false);
            var disabled = world.Query().WithDisabled<EnA>().Build();
            Assert.That(disabled.CalculateEntityCount(), Is.EqualTo(1));
            world.SetComponentEnabled<EnA>(e, true);
            Assert.That(disabled.CalculateEntityCount(), Is.Zero);
        });
        TestContext.WriteLine($"Invalid requests: direct={direct}, events={calls}, delta={immediate.Bytes - before.Bytes} B/{immediate.Blocks - before.Blocks} blocks, disposed={disposed.Bytes} B/{disposed.Blocks} blocks.");
        Assert.Multiple(() =>
        {
            Assert.That(immediate, Is.EqualTo(before), "invalid query must not retain native memory");
            Assert.That(calls, Is.Zero, "invalid query must not request native memory");
            Assert.That(disposed, Is.EqualTo(default(Balance)), "world disposal must leave no orphan");
        });
    }

    private static QueryDesc MatchingQuery(int bits)
    {
        var desc = default(QueryDesc).WithAll(ComponentType<Position>.Value);
        if ((bits & 1) != 0) desc.AddNone(ComponentType<TagA>.Value);
        if ((bits & 2) != 0) desc.AddNone(ComponentType<TagB>.Value);
        if ((bits & 4) != 0) desc.AddNone(ComponentType<Health>.Value);
        if ((bits & 8) != 0) desc.AddNone(ComponentType<Velocity>.Value);
        return desc;
    }

    [Test]
    public void CatalogGrowthRefusalFreesUnpublishedQueryAndCanRetry()
    {
        Balance before = default, immediate = default;
        Event[] trace = Array.Empty<Event>();
        var rejection = new Event(Kind.Reject, (nuint)(16 * sizeof(nint)), 16);
        var disposed = WithTrackedWorld((world, ledger) =>
        {
            Entity e = world.CreateEntity(new Position(7, 0, 0));
            var cached = new NativeQuery[8];
            for (int i = 0; i < cached.Length; i++) cached[i] = world.CreateQuery(MatchingQuery(i));
            Assert.That(world._data->QueryCount, Is.EqualTo(8));
            Assert.That(world._data->QueryCapacity, Is.EqualTo(8));
            nint oldTable = (nint)world._data->Queries;

            before = ledger.Balance;
            int start = ledger.EventCount;
            ledger.RejectOne = new(rejection.Size, rejection.Align);
            Assert.Throws<OutOfMemoryException>(() => world.CreateQuery(MatchingQuery(8)));
            trace = ledger.EventsSince(start);
            immediate = ledger.Balance;
            Assert.That(ledger.RejectOne, Is.Null, "fault was not injected");
            Assert.That(trace, Has.Length.GreaterThanOrEqualTo(2));
            Assert.That(trace[0].Operation, Is.EqualTo(Kind.Alloc));
            Assert.That(trace[0].Align, Is.EqualTo((nuint)64));
            Assert.That(trace[1], Is.EqualTo(rejection), "must refuse the catalog reserve after allocating the query");
            Assert.That((nint)world._data->Queries, Is.EqualTo(oldTable));
            Assert.That(world._data->QueryCount, Is.EqualTo(8));
            Assert.That(world._data->QueryCapacity, Is.EqualTo(8));
            Assert.That(world.GetComponent<Position>(e).X, Is.EqualTo(7));
            for (int i = 0; i < cached.Length; i++)
            {
                Assert.That(cached[i].CalculateEntityCount(), Is.EqualTo(1));
                Assert.That((nint)world.CreateQuery(MatchingQuery(i))._query, Is.EqualTo((nint)cached[i]._query));
            }
            var retry = world.CreateQuery(MatchingQuery(8));
            Assert.That(retry.CalculateEntityCount(), Is.EqualTo(1));
            Assert.That((nint)world.CreateQuery(MatchingQuery(8))._query, Is.EqualTo((nint)retry._query));
            Assert.That(world._data->QueryCount, Is.EqualTo(9));
            Assert.That(world._data->QueryCapacity, Is.EqualTo(16));
        });
        TestContext.WriteLine($"Catalog refusal: {string.Join(", ", trace)}, delta={immediate.Bytes - before.Bytes} B/{immediate.Blocks - before.Blocks} blocks, disposed={disposed.Bytes} B/{disposed.Blocks} blocks.");
        Assert.Multiple(() =>
        {
            Assert.That(immediate, Is.EqualTo(before), "failed reserve must not strand the unpublished query");
            Assert.That(trace, Has.Length.EqualTo(3));
            if (trace.Length == 3) Assert.That(trace[2], Is.EqualTo(trace[0] with { Operation = Kind.Free }));
            Assert.That(disposed, Is.EqualTo(default(Balance)), "world disposal must leave no orphan");
        });
    }

    // Exercise diagnostics across the actual Cdecl boundary using only small, safe requests.
    private static void CheckAllocatorContainment()
    {
        delegate* unmanaged[Cdecl]<nuint, nuint, void*> allocate = &Allocate;
        delegate* unmanaged[Cdecl]<void*, nuint, nuint, void> free = &Free;

        var ledger = new Ledger(blocks: 1, events: 4);
        bool badAlignment, caughtAllocation, rejected, firstSucceeded, blockedSlot;
        Balance firstBalance;
        Assert.That(Interlocked.CompareExchange(ref s_active, ledger, null), Is.Null);
        try
        {
            badAlignment = allocate(16, 24) == null;
            ledger.InjectAllocationException = true;
            caughtAllocation = allocate(16, 16) == null && !ledger.InjectAllocationException;
            ledger.RejectOne = new(16, 16);
            rejected = allocate(16, 16) == null && ledger.RejectOne is null;
            void* first = allocate(16, 16);
            firstSucceeded = first != null;
            blockedSlot = allocate(16, 16) == null;
            free(null, 16, 16);
            if (first != null) free(first, 32, 16);
            firstBalance = ledger.Balance;
        }
        finally
        {
            ledger.ReclaimOrphans();
            Interlocked.Exchange(ref s_active, null);
        }

        var shortTrace = new Ledger(blocks: 1, events: 1);
        bool secondSucceeded, blockedEvent;
        Balance secondBalance;
        Assert.That(Interlocked.CompareExchange(ref s_active, shortTrace, null), Is.Null);
        try
        {
            void* pointer = allocate(16, 16);
            secondSucceeded = pointer != null;
            blockedEvent = allocate(16, 16) == null;
            if (pointer != null) free(pointer, 16, 16);
            secondBalance = shortTrace.Balance;
        }
        finally
        {
            shortTrace.ReclaimOrphans();
            Interlocked.Exchange(ref s_active, null);
        }

        Assert.Multiple(() =>
        {
            Assert.That(badAlignment && caughtAllocation && rejected && firstSucceeded && blockedSlot, Is.True);
            Assert.That(ledger.Faults, Is.EqualTo(Fault.InvalidAlignment | Fault.AllocateException |
                Fault.SlotCapacity | Fault.UnownedPointer | Fault.SizeAlignmentMismatch));
            Assert.That(firstBalance, Is.EqualTo(default(Balance)));
            Assert.That(ledger.EventsSince(0).Select(e => e.Operation), Is.EqualTo(new[] { Kind.Reject, Kind.Alloc, Kind.Free }));
            Assert.That(secondSucceeded && blockedEvent, Is.True);
            Assert.That(shortTrace.Faults, Is.EqualTo(Fault.EventCapacity));
            Assert.That(secondBalance, Is.EqualTo(default(Balance)), "a full trace must not suppress a real free");
        });
        TestContext.WriteLine("Allocator containment guards passed: bad align, caught synthetic OOM, precise refusal, slot/event overflow, and free bookkeeping.");
    }

    [Test]
    public void InvalidDisabledFilterPrecedesAllocationFailure()
    {
        CheckAllocatorContainment();
        Exception? error = null;
        bool pending = false;
        int calls = -1;
        var disposed = WithTrackedWorld((world, ledger) =>
        {
            var invalid = world.Query().WithDisabled<Position>();
            int start = ledger.EventCount;
            ledger.RejectOne = new(null, 64);
            try { _ = invalid.Build(); }
            catch (Exception caught) { error = caught; }
            pending = ledger.RejectOne is not null;
            ledger.RejectOne = null;
            calls = ledger.EventCount - start;
        });
        TestContext.WriteLine($"Invalid filter with armed refusal: exception={error?.GetType().Name}, pending={pending}, events={calls}, disposed={disposed.Bytes} B/{disposed.Blocks} blocks.");
        Assert.Multiple(() =>
        {
            Assert.That(error, Is.TypeOf<ArgumentException>(), "descriptor validation precedes any allocation");
            Assert.That(pending, Is.True, "invalid descriptor does not consume the armed allocation failure");
            Assert.That(calls, Is.Zero);
            Assert.That(disposed, Is.EqualTo(default(Balance)));
        });
    }
}
