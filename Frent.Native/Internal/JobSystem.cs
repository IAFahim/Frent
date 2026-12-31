using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Frent.Native
{
    // Asynchronous jobs: native job records (state word, dependencies, continuation list) in a process-wide slot pool,
    // managed work items (one pool per body type) that carry the job struct, and the claim-or-wait runner.
    //
    // State word: generation << 32 | state. A handle stores (record, generation); once a record is recycled its generation
    // moves on, so stale handles read as complete. Every claim is a 64-bit CAS that includes the generation (no ABA).
    //
    // Invariants:
    //  * A record is claimed (Pending -> Running) only when every dependency is Done (or recycled).
    //  * A record's Pending counter = 1 start guard + registered dependencies still unfinished. A finishing dependency
    //    decrements it before it publishes Done, so "all deps Done" implies Pending == 0 after the guard is released.
    //  * A finishing record closes its continuation list, handles every dependent, then publishes Done, then recycles
    //    itself unless it holds an error (errors keep the record until something observes them).

    /// <summary>Job record states (low 32 bits of <see cref="JobRecord.Word"/>).</summary>
    internal static class JobState
    {
        public const int Free = 0;
        public const int Pending = 1;
        public const int Running = 2;
        public const int Done = 3;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static long Make(int generation, int state) => ((long)generation << 32) | (uint)state;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int Generation(long word) => (int)(word >> 32);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int State(long word) => (int)(word & 0xFFFFFFFF);
    }

    /// <summary>One native job record. 192 bytes, never freed (stale handles keep pointing at it).</summary>
    [StructLayout(LayoutKind.Sequential, Size = 192)]
    internal unsafe struct JobRecord
    {
        public const int MaxDeps = 8;

        public long Word;                     // generation << 32 | state
        public int Pending;                   // start guard + unfinished registered dependencies
        public int ItemId;                    // managed work item, -1 = no body (combined handle / empty job)
        public int HasError;
        public int DepCount;
        public int ContLock;                  // spin lock over Continuations / ContClosed
        public int ContClosed;
        public JobContinuation* Continuations;
        public JobTracker* Tracker;           // world tracker whose InFlight counts this job (null = none)
        public JobRecord* NextFree;
        public fixed long DepPtr[MaxDeps];
        public fixed int DepGen[MaxDeps];

        /// <summary>Job-callable: true when the record no longer runs generation <paramref name="generation"/>.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsDone(JobRecord* r, int generation)
        {
            long w = Volatile.Read(ref r->Word);
            return (int)(w >> 32) != generation || (int)(w & 0xFFFFFFFF) == JobState.Done;
        }
    }

    /// <summary>A dependent waiting on a record (singly linked, pooled).</summary>
    internal unsafe struct JobContinuation
    {
        public JobRecord* Job;
        public JobContinuation* Next;
    }

    /// <summary>A one-word spin lock: one CAS to enter, a volatile store to leave. Pointer/ref code only.</summary>
    internal static class NativeSpinLock
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Enter(ref int word)
        {
            if (Interlocked.CompareExchange(ref word, 1, 0) != 0) EnterSlow(ref word);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void EnterSlow(ref int word)
        {
            var sw = new SpinWait();
            while (Volatile.Read(ref word) != 0 || Interlocked.CompareExchange(ref word, 1, 0) != 0)
            {
                Wait(ref sw);
#if FRENT_BURST
                Unity.Burst.Intrinsics.Common.Pause();
#endif
            }
        }

        // never Sleep(1): holders keep the lock for a few instructions, a 1 ms sleep would be a stall
        [BurstDiscard]
        private static void Wait(ref SpinWait sw)
        {
#if NETCOREAPP3_0_OR_GREATER
            sw.SpinOnce(sleep1Threshold: -1);
#else
            if (sw.NextSpinWillYield) Thread.Yield(); else sw.SpinOnce();
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Exit(ref int word) => Volatile.Write(ref word, 0);
    }

    /// <summary>Process-wide native memory that is never returned to the default allocator's statistics.</summary>
    internal static unsafe class RawMem
    {
        public static void* Alloc(long bytes)
        {
#if NET6_0_OR_GREATER
            void* p = NativeMemory.AlignedAlloc((nuint)bytes, 64);
#else
            void* p = (void*)Marshal.AllocHGlobal((IntPtr)bytes);
#endif
            if (p == null) throw new OutOfMemoryException("Frent.Native: native allocation failed.");
            return p;
        }

        public static void Free(void* p)
        {
            if (p == null) return;
#if NET6_0_OR_GREATER
            NativeMemory.AlignedFree(p);
#else
            Marshal.FreeHGlobal((IntPtr)p);
#endif
        }
    }

    /// <summary>
    /// Process-wide pool of job records and continuation nodes. Pages are never freed, so a stale <see cref="JobHandle"/>
    /// can always read its record's generation. Guarded by one native spin lock.
    /// </summary>
    internal static unsafe class JobPool
    {
        private const int RecordsPerPage = 256;
        private const int ContinuationsPerPage = 1024;

        private static int s_lock;
        internal static readonly object CompletionGate = new object();
        private static JobRecord* s_freeRecords;
        private static JobContinuation* s_freeContinuations;
        private static long s_recordCount;

        /// <summary>Records allocated so far (diagnostics).</summary>
        public static long RecordCount => Interlocked.Read(ref s_recordCount);

        public static JobRecord* RentRecord()
        {
            while (true)
            {
                NativeSpinLock.Enter(ref s_lock);
                JobRecord* r = s_freeRecords;
                if (r != null) s_freeRecords = r->NextFree;
                NativeSpinLock.Exit(ref s_lock);
                if (r != null)
                {
                    r->NextFree = null;
                    return r;
                }
                AddRecordPage();
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AddRecordPage()
        {
            var page = (JobRecord*)RawMem.Alloc((long)RecordsPerPage * sizeof(JobRecord));
            Mem.Clear(page, (long)RecordsPerPage * sizeof(JobRecord));
            for (int i = 0; i < RecordsPerPage; i++)
            {
                page[i].Word = JobState.Make(1, JobState.Free);
                page[i].NextFree = i + 1 < RecordsPerPage ? page + i + 1 : null;
            }
            NativeSpinLock.Enter(ref s_lock);
            page[RecordsPerPage - 1].NextFree = s_freeRecords;
            s_freeRecords = page;
            NativeSpinLock.Exit(ref s_lock);
            Interlocked.Add(ref s_recordCount, RecordsPerPage);
        }

        /// <summary>Bumps the generation (stale handles now read complete) and returns the record to the pool.</summary>
        public static void ReturnRecord(JobRecord* r)
        {
            int g = JobState.Generation(Volatile.Read(ref r->Word)) + 1;
            if (g == 0) g = 1;
            Volatile.Write(ref r->Word, JobState.Make(g, JobState.Free));
            NativeSpinLock.Enter(ref s_lock);
            r->NextFree = s_freeRecords;
            s_freeRecords = r;
            NativeSpinLock.Exit(ref s_lock);
        }

        public static JobContinuation* RentContinuation()
        {
            while (true)
            {
                NativeSpinLock.Enter(ref s_lock);
                JobContinuation* c = s_freeContinuations;
                if (c != null) s_freeContinuations = c->Next;
                NativeSpinLock.Exit(ref s_lock);
                if (c != null)
                {
                    c->Next = null;
                    return c;
                }
                AddContinuationPage();
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void AddContinuationPage()
        {
            var page = (JobContinuation*)RawMem.Alloc((long)ContinuationsPerPage * sizeof(JobContinuation));
            for (int i = 0; i < ContinuationsPerPage; i++)
            {
                page[i].Job = null;
                page[i].Next = i + 1 < ContinuationsPerPage ? page + i + 1 : null;
            }
            NativeSpinLock.Enter(ref s_lock);
            page[ContinuationsPerPage - 1].Next = s_freeContinuations;
            s_freeContinuations = page;
            NativeSpinLock.Exit(ref s_lock);
        }

        public static void ReturnContinuation(JobContinuation* c)
        {
            c->Job = null;
            NativeSpinLock.Enter(ref s_lock);
            c->Next = s_freeContinuations;
            s_freeContinuations = c;
            NativeSpinLock.Exit(ref s_lock);
        }
    }

    /// <summary>
    /// Managed side of a job with a body: the job struct, the split plan and a native snapshot buffer. One pool per body
    /// type; items are registered once (their id is stored in the native record) and go back to their pool as soon as the
    /// job finished. Thread-pool threads reach jobs through <see cref="JobQueue"/>, never through the item.
    /// </summary>
    internal abstract unsafe class JobItem
    {
        private static JobItem?[] s_items = new JobItem?[64];
        private static int s_itemCount;
        private static readonly object s_registryLock = new object();

        internal readonly int Id;
        private void* _buffer;
        private long _bufferBytes;

        protected JobItem()
        {
            lock (s_registryLock)
            {
                if (s_itemCount == s_items.Length)
                {
                    var grown = new JobItem?[s_items.Length * 2];
                    Array.Copy(s_items, grown, s_items.Length);
                    Volatile.Write(ref s_items, grown);
                }
                Id = s_itemCount;
                s_items[Id] = this;
                Volatile.Write(ref s_itemCount, Id + 1);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static JobItem Get(int id) => Volatile.Read(ref s_items)[id]!;

        /// <summary>A native buffer of at least <paramref name="bytes"/> bytes owned by this item (kept for reuse).</summary>
        public void* EnsureBuffer(long bytes)
        {
            if (bytes > _bufferBytes)
            {
                RawMem.Free(_buffer);
                long size = Math.Max(bytes, Math.Max(256, _bufferBytes * 2));
                _buffer = RawMem.Alloc(size);
                _bufferBytes = size;
            }
            return _buffer;
        }

#if FRENT_SAFETY
        private ComponentAccess* _safetyAccess;

        /// <summary>
        /// A native copy of a scheduled chunk job's access set that its chunk views check against (null when the set is
        /// empty, which allows everything). Owned by the item, kept for reuse.
        /// </summary>
        public ComponentAccess* SafetyAccess(in ComponentAccess access)
        {
            if (access.IsEverything) return null;
            if (_safetyAccess == null) _safetyAccess = (ComponentAccess*)RawMem.Alloc(sizeof(ComponentAccess));
            *_safetyAccess = access;
            return _safetyAccess;
        }

#endif
        /// <summary>Runs the body (fans out through the parallel runner). May throw.</summary>
        public abstract void RunBody();

        /// <summary>Returns the item to its pool (the job finished or was never scheduled).</summary>
        public abstract void Release();
    }

    internal enum InitialPoolGrowth
    {
        Default,
        ExactThird,
        ExactSecondAndThird
    }

    /// <summary>A pooled work item for one body type.</summary>
    internal sealed unsafe class JobItem<TBody> : JobItem where TBody : struct, IRangeBody
    {
        private static JobItem<TBody>[] s_stack = new JobItem<TBody>[64];
        private static int s_count;
        private static int s_lock;
        private static int s_created;

        public TBody Body;
        public int Total;
        public int Batch;
        public int Helpers;

        private JobItem() { }

        /// <summary>
        /// An item from the pool. Allocates only when the pool is empty (warm-up); it then creates as many items as exist
        /// already (up to 64), so the pool doubles and settles at the peak number of unfinished jobs of this type.
        /// </summary>
        public static JobItem<TBody> Rent() => Rent(InitialPoolGrowth.Default);

        internal static JobItem<TBody> Rent(InitialPoolGrowth growth)
        {
            JobItem<TBody>? item = null;
            NativeSpinLock.Enter(ref s_lock);
            if (s_count > 0)
            {
                item = s_stack[--s_count];
                s_stack[s_count] = null!;
            }
            NativeSpinLock.Exit(ref s_lock);
            if (item == null)
            {
                item = new JobItem<TBody>();
                int created = Interlocked.Increment(ref s_created);
                int extra = (created == 2 && growth == InitialPoolGrowth.ExactSecondAndThird) ||
                    (created == 3 && growth != InitialPoolGrowth.Default) ? 0 : Math.Min(64, created) - 1;
                for (int i = 0; i < extra; i++)
                {
                    Interlocked.Increment(ref s_created);
                    new JobItem<TBody>().Release();
                }
            }
            return item;
        }

        public override void RunBody()
        {
            if (Total > 0) ParallelRunner<TBody>.Run(ref Body, Total, Batch, Helpers);
        }

        public override void Release()
        {
            Body = default;
            NativeSpinLock.Enter(ref s_lock);
            if (s_count == s_stack.Length)
            {
                // warm-up only: the pool grows to the peak number of jobs of this type in flight at once
                var grown = new JobItem<TBody>[s_stack.Length * 2];
                Array.Copy(s_stack, grown, s_count);
                s_stack = grown;
            }
            s_stack[s_count++] = this;
            NativeSpinLock.Exit(ref s_lock);
        }
    }

    /// <summary>
    /// The process-wide ready queue: a native ring of (record, generation) under a spin lock, drained by "pump" work items
    /// on the .NET thread pool (netstandard2.1: on <c>BackgroundThreads</c>). At most max(2, <see cref="Environment.ProcessorCount"/>) pumps run at once; each loops until
    /// the queue is empty, so one queue entry per ready job costs no allocation and an entry whose job already ran inline
    /// (or on another pump) is skipped by its generation. On .NET Core 3+ the one pump object is an
    /// <c>IThreadPoolWorkItem</c> queued as many times as pumps run; netstandard2.1 posts it to
    /// <c>BackgroundThreads</c> instead, since that target's thread pool allocates a work item per queue. Neither allocates.
    /// </summary>
    internal static unsafe class JobQueue
    {
        private static int s_lock;
        private static JobHandle* s_ring;
        private static int s_capacity;
        private static int s_head;
        private static int s_count;
        private static int s_active;
        private static int s_idle;                    // 1 while a pump that ran out of work lingers for a short while
        private static readonly long s_lingerTicks = Math.Max(1, System.Diagnostics.Stopwatch.Frequency / 50000); // 20 us
        private static readonly int s_maxPumps = Math.Max(2, Environment.ProcessorCount);
        private static readonly Pump s_pump = new Pump();

        public static void Enqueue(JobRecord* r, int generation)
        {
            NativeSpinLock.Enter(ref s_lock);
            if (s_count == s_capacity) Grow();
            int tail = s_head + s_count;
            if (tail >= s_capacity) tail -= s_capacity;
            s_ring[tail] = new JobHandle(r, generation);
            s_count++;
            NativeSpinLock.Exit(ref s_lock);
            if (ThreadSupport.Available) Wake();
            else DrainInline();
        }

        private static bool s_drainingInline;

        /// <summary>
        /// Single-threaded runtimes (WebAssembly without threads): runs the ready jobs on this thread right away. A job
        /// that finishes inside the loop makes its continuations ready, and they join the same loop instead of nesting.
        /// </summary>
        private static void DrainInline()
        {
            if (s_drainingInline) return;
            s_drainingInline = true;
            try
            {
                while (TryDequeue(out JobHandle h))
                    JobRunner.Complete(h._job, h._generation, fromPool: true);
            }
            finally
            {
                s_drainingInline = false;
            }
        }

        private static void Grow()
        {
            int newCap = s_capacity == 0 ? 256 : s_capacity * 2;
            var n = (JobHandle*)RawMem.Alloc((long)newCap * sizeof(JobHandle));
            for (int i = 0; i < s_count; i++)
            {
                int at = s_head + i;
                if (at >= s_capacity) at -= s_capacity;
                n[i] = s_ring[at];
            }
            RawMem.Free(s_ring);
            s_ring = n;
            s_capacity = newCap;
            s_head = 0;
        }

        private static bool TryDequeue(out JobHandle h)
        {
            NativeSpinLock.Enter(ref s_lock);
            if (s_count == 0)
            {
                NativeSpinLock.Exit(ref s_lock);
                h = default;
                return false;
            }
            h = s_ring[s_head];
            s_head = s_head + 1 == s_capacity ? 0 : s_head + 1;
            s_count--;
            NativeSpinLock.Exit(ref s_lock);
            return true;
        }

        /// <summary>Starts one more pump unless the maximum already runs (a running pump may be busy with a long job).</summary>
        private static void Wake()
        {
            // full fence: the s_count store above must be visible before s_active is read (pairs with the Interlocked
            // decrement in Drain, which re-reads s_count afterwards); otherwise a pump could leave while this enqueue
            // still sees it active, stranding the job
            Interlocked.MemoryBarrier();
            if (Volatile.Read(ref s_idle) >= Volatile.Read(ref s_count)) return; // lingering pumps will take it
            while (true)
            {
                int a = Volatile.Read(ref s_active);
                if (a >= s_maxPumps) return;
                if (Interlocked.CompareExchange(ref s_active, a + 1, a) == a) break;
            }
            s_pump.Queue();
        }

        private static void Drain()
        {
            while (true)
            {
                while (TryDequeue(out JobHandle h))
                    JobRunner.Complete(h._job, h._generation, fromPool: true);
                if (Linger()) continue;
                Interlocked.Decrement(ref s_active);
                // an Enqueue that saw every pump busy did not wake one: re-enter if work arrived after the last dequeue
                if (Volatile.Read(ref s_count) == 0) return;
                int a = Volatile.Read(ref s_active);
                if (a >= s_maxPumps || Interlocked.CompareExchange(ref s_active, a + 1, a) != a) return;
            }
        }

        /// <summary>
        /// Spins for a short while (about 20 us) waiting for more work, so a burst of schedules reuses a running pump
        /// instead of queueing a thread-pool work item (and often waking a thread) per job. True when work arrived.
        /// </summary>
        private static bool Linger()
        {
            // one lingering pump at most: more would compete with the scheduling thread for cores
            if (Interlocked.CompareExchange(ref s_idle, 1, 0) != 0) return false;
            long deadline = System.Diagnostics.Stopwatch.GetTimestamp() + s_lingerTicks;
            bool found = false;
            while (true)
            {
                if (Volatile.Read(ref s_count) != 0) { found = true; break; }
                if (System.Diagnostics.Stopwatch.GetTimestamp() > deadline) break;
                Thread.SpinWait(20);
            }
            Interlocked.Decrement(ref s_idle);
            return found;
        }

        private sealed class Pump
#if NETCOREAPP3_0_OR_GREATER
            : IThreadPoolWorkItem
#else
            : IBackgroundWork
#endif
        {
            public void Queue()
            {
#if NETCOREAPP3_0_OR_GREATER
                ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false);
#else
                BackgroundThreads.Post(this);
#endif
            }

#if NETCOREAPP3_0_OR_GREATER
            public void Execute() => Drain();
#else
            public void RunBackground() => Drain();
#endif
        }
    }

    /// <summary>
    /// Exceptions of finished jobs, keyed by record. Error path only (allocates). A record that holds an error is not
    /// recycled until the error is taken by <see cref="JobHandle.Complete"/>, absorbed by a dependent that finished, or
    /// swept by its world's CompleteAllJobs / Dispose.
    /// </summary>
    internal static unsafe class JobErrors
    {
        private struct Entry
        {
            public Exception Error;
            public IntPtr World;
        }

        private static readonly object s_lock = new object();
        private static readonly Dictionary<IntPtr, List<Entry>> s_map = new Dictionary<IntPtr, List<Entry>>();

        private static void Flatten(Exception ex, IntPtr world, List<Entry> into)
        {
            if (ex is AggregateException agg)
            {
                foreach (Exception inner in agg.InnerExceptions) Flatten(inner, world, into);
            }
            else
            {
                into.Add(new Entry { Error = ex, World = world });
            }
        }

        /// <summary>Records the record's own exception. Called by the finisher before Done is published.</summary>
        public static void Add(JobRecord* r, Exception ex)
        {
            IntPtr world = r->Tracker != null ? (IntPtr)r->Tracker->World : IntPtr.Zero;
            lock (s_lock)
            {
                if (!s_map.TryGetValue((IntPtr)r, out List<Entry>? list))
                    s_map[(IntPtr)r] = list = new List<Entry>();
                Flatten(ex, world, list);
                r->HasError = 1;
            }
        }

        /// <summary>Moves the unobserved errors of <paramref name="r"/>'s finished dependencies into <paramref name="r"/>.</summary>
        public static void Absorb(JobRecord* r)
        {
            lock (s_lock)
            {
                for (int i = 0; i < r->DepCount; i++)
                {
                    var d = (JobRecord*)r->DepPtr[i];
                    int dg = r->DepGen[i];
                    long w = Volatile.Read(ref d->Word);
                    if (JobState.Generation(w) != dg || JobState.State(w) != JobState.Done || d->HasError == 0) continue;
                    if (s_map.TryGetValue((IntPtr)d, out List<Entry>? from))
                    {
                        s_map.Remove((IntPtr)d);
                        if (!s_map.TryGetValue((IntPtr)r, out List<Entry>? list))
                            s_map[(IntPtr)r] = list = new List<Entry>();
                        list.AddRange(from);
                        r->HasError = 1;
                    }
                    d->HasError = 0;
                    JobPool.ReturnRecord(d);
                }
            }
        }

        /// <summary>True when any dependency of <paramref name="r"/> holds an error (cheap pre-check, no lock).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool AnyDependencyFailed(JobRecord* r)
        {
            for (int i = 0; i < r->DepCount; i++)
            {
                var d = (JobRecord*)r->DepPtr[i];
                if (Volatile.Read(ref d->HasError) != 0 && JobState.Generation(Volatile.Read(ref d->Word)) == r->DepGen[i]) return true;
            }
            return false;
        }

        /// <summary>Takes the errors of a finished record (and recycles it). Null when it holds none.</summary>
        public static List<Exception>? Take(JobRecord* r, int generation, List<Exception>? into)
        {
            if (Volatile.Read(ref r->HasError) == 0) return into;
            lock (s_lock)
            {
                long w = Volatile.Read(ref r->Word);
                if (JobState.Generation(w) != generation || JobState.State(w) != JobState.Done || r->HasError == 0) return into;
                if (s_map.TryGetValue((IntPtr)r, out List<Entry>? list))
                {
                    s_map.Remove((IntPtr)r);
                    into ??= new List<Exception>();
                    foreach (Entry e in list) into.Add(e.Error);
                }
                r->HasError = 0;
                JobPool.ReturnRecord(r);
            }
            return into;
        }

        /// <summary>Takes every stored error that a job of <paramref name="world"/> threw, wherever it is held now.</summary>
        public static List<Exception>? TakeByWorld(WorldData* world, List<Exception>? into)
        {
            lock (s_lock)
            {
                if (s_map.Count == 0) return into;
                List<IntPtr>? emptied = null;
                foreach (KeyValuePair<IntPtr, List<Entry>> kv in s_map)
                {
                    List<Entry> list = kv.Value;
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        if (list[i].World != (IntPtr)world) continue;
                        into ??= new List<Exception>();
                        into.Add(list[i].Error);
                        list.RemoveAt(i);
                    }
                    if (list.Count == 0) (emptied ??= new List<IntPtr>()).Add(kv.Key);
                }
                if (emptied != null)
                {
                    foreach (IntPtr key in emptied)
                    {
                        var r = (JobRecord*)key;
                        // a holder that is still finishing keeps its (now empty) entry; a later sweep or Take recycles it
                        if (JobState.State(Volatile.Read(ref r->Word)) != JobState.Done) continue;
                        s_map.Remove(key);
                        if (r->HasError == 0) continue;
                        r->HasError = 0;
                        JobPool.ReturnRecord(r);
                    }
                }
            }
            return into;
        }
    }

    /// <summary>Blocking wait for a running job: a short spin, then a shared monitor that finishers pulse.</summary>
    internal static unsafe class JobGate
    {
        private static int s_waiters;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Notify()
        {
            if (Volatile.Read(ref s_waiters) != 0) NotifySlow();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void NotifySlow()
        {
            object gate = JobPool.CompletionGate;
            lock (gate) Monitor.PulseAll(gate);
        }

        public static void Wait(JobRecord* r, int generation)
        {
            var sw = new SpinWait();
            for (int i = 0; i < 40; i++)
            {
                if (JobRecord.IsDone(r, generation)) return;
#if NETCOREAPP3_0_OR_GREATER
                sw.SpinOnce(sleep1Threshold: -1);
#else
                if (sw.NextSpinWillYield) Thread.Yield(); else sw.SpinOnce();
#endif
            }
            Interlocked.Increment(ref s_waiters);
            try
            {
                object gate = JobPool.CompletionGate;
                lock (gate)
                {
                    while (!JobRecord.IsDone(r, generation))
                        Monitor.Wait(gate, 1);
                }
            }
            finally
            {
                Interlocked.Decrement(ref s_waiters);
            }
        }
    }

    /// <summary>Creates, starts, claims, runs and finishes job records.</summary>
    internal static unsafe class JobRunner
    {
        /// <summary>
        /// Takes a record from the pool and fills it (state Pending, start guard set). <paramref name="deps"/> must hold at
        /// most <see cref="JobRecord.MaxDeps"/> handles. Call <see cref="Start"/> before publishing the handle anywhere.
        /// </summary>
        public static JobRecord* Create(int itemId, JobHandle* deps, int depCount, JobTracker* tracker)
        {
            JobRecord* r = JobPool.RentRecord();
            int g = JobState.Generation(r->Word);
            r->Pending = 1;
            r->ItemId = itemId;
            r->HasError = 0;
            r->DepCount = depCount;
            r->ContClosed = 0;
            r->Continuations = null;
            r->Tracker = tracker;
            for (int i = 0; i < depCount; i++)
            {
                r->DepPtr[i] = (long)deps[i]._job;
                r->DepGen[i] = deps[i]._generation;
            }
            Volatile.Write(ref r->Word, JobState.Make(g, JobState.Pending));
            return r;
        }

        /// <summary>
        /// Keeps the handles that still name a live record (a finished record that holds an error stays, so a dependent
        /// absorbs it) and drops duplicates. Returns the new count.
        /// </summary>
        public static int Filter(JobHandle* deps, int count)
        {
            int k = 0;
            for (int i = 0; i < count; i++)
            {
                JobHandle h = deps[i];
                if (h._job == null) continue;
                long w = Volatile.Read(ref h._job->Word);
                if (JobState.Generation(w) != h._generation) continue;
                if (JobState.State(w) == JobState.Done && Volatile.Read(ref h._job->HasError) == 0) continue;
                bool dup = false;
                for (int j = 0; j < k; j++)
                {
                    if (deps[j]._job == h._job && deps[j]._generation == h._generation) { dup = true; break; }
                }
                if (!dup) deps[k++] = h;
            }
            return k;
        }

        /// <summary>
        /// Folds filtered handles into at most <see cref="JobRecord.MaxDeps"/> by grouping them under combined records.
        /// Returns the new count (in place).
        /// </summary>
        public static int Reduce(JobHandle* deps, int count)
        {
            while (count > JobRecord.MaxDeps)
            {
                int k = 0;
                for (int i = 0; i < count; i += JobRecord.MaxDeps)
                {
                    int n = Math.Min(JobRecord.MaxDeps, count - i);
                    if (n == 1)
                    {
                        deps[k++] = deps[i];
                        continue;
                    }
                    JobRecord* r = Create(-1, deps + i, n, null);
                    var h = new JobHandle(r, JobState.Generation(r->Word));
                    Start(r);
                    deps[k++] = h;
                }
                count = k;
            }
            return count;
        }

        /// <summary>A handle that completes when every handle in <paramref name="deps"/> completed (modifies the array).</summary>
        public static JobHandle Combine(JobHandle* deps, int count)
        {
            count = Filter(deps, count);
            if (count == 0) return default;
            if (count == 1 && JobState.State(Volatile.Read(ref deps[0]._job->Word)) != JobState.Done) return deps[0];
            count = Reduce(deps, count);
            JobRecord* r = Create(-1, deps, count, null);
            var h = new JobHandle(r, JobState.Generation(r->Word));
            Start(r);
            return h;
        }

        /// <summary>
        /// Registers the record on its unfinished dependencies, then releases the start guard (which makes it ready when
        /// nothing is left). Must run before the record's handle is visible to any other thread.
        /// </summary>
        public static void Start(JobRecord* r)
        {
            for (int i = 0; i < r->DepCount; i++)
            {
                var d = (JobRecord*)r->DepPtr[i];
                int dg = r->DepGen[i];
                if (JobRecord.IsDone(d, dg)) continue;
                JobContinuation* node = JobPool.RentContinuation();
                node->Job = r;
                bool added = false, closing = false;
                NativeSpinLock.Enter(ref d->ContLock);
                if (JobState.Generation(Volatile.Read(ref d->Word)) == dg)
                {
                    if (d->ContClosed == 0)
                    {
                        node->Next = d->Continuations;
                        d->Continuations = node;
                        Interlocked.Increment(ref r->Pending);
                        added = true;
                    }
                    else closing = true;
                }
                NativeSpinLock.Exit(ref d->ContLock);
                if (!added)
                {
                    JobPool.ReturnContinuation(node);
                    // the dependency is between closing its list and publishing Done: a short wait keeps the invariant
                    // "Pending == 0 implies every dependency is Done"
                    if (closing) WaitBrief(d, dg);
                }
            }
            if (Interlocked.Decrement(ref r->Pending) == 0) Ready(r);
        }

        private static void WaitBrief(JobRecord* d, int dg)
        {
            var sw = new SpinWait();
            while (!JobRecord.IsDone(d, dg))
            {
#if NETCOREAPP3_0_OR_GREATER
                sw.SpinOnce(sleep1Threshold: -1);
#else
                if (sw.NextSpinWillYield) Thread.Yield(); else sw.SpinOnce();
#endif
            }
        }

        /// <summary>Called by the thread that released the last pending count (outside any Finish).</summary>
        private static void Ready(JobRecord* r)
        {
            int g = JobState.Generation(Volatile.Read(ref r->Word));
            if (r->ItemId < 0)
            {
                if (TryClaim(r, g))
                {
                    JobRecord* next = Finish(r, null, inlineContinuation: false);
                    Checks.Assert(next == null, "unexpected inline continuation");
                }
                return;
            }
            JobQueue.Enqueue(r, g);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TryClaim(JobRecord* r, int g)
        {
            long pending = JobState.Make(g, JobState.Pending);
            return Interlocked.CompareExchange(ref r->Word, JobState.Make(g, JobState.Running), pending) == pending;
        }

        /// <summary>
        /// Claim-or-wait: makes sure the job (rootGen of root) is complete when it returns. Unclaimed dependencies are run
        /// inline (depth-first, with an explicit stack), claimed ones are waited for. From a pool work item
        /// (<paramref name="fromPool"/>) a root that another thread already runs is not waited for.
        /// </summary>
        public static void Complete(JobRecord* root, int rootGen, bool fromPool)
        {
            if (root == null || JobRecord.IsDone(root, rootGen)) return;
            const int StackCap = 32;
            JobRecord** stack = stackalloc JobRecord*[StackCap];
            int* gens = stackalloc int[StackCap];
            int cap = StackCap;
            JobRecord** heapStack = null;
            int* heapGens = null;
            int top = 0;
            stack[top] = root;
            gens[top++] = rootGen;
            try
            {
                while (top > 0)
                {
                    JobRecord* r = stack[top - 1];
                    int g = gens[top - 1];
                    long w = Volatile.Read(ref r->Word);
                    int s = JobState.State(w);
                    if (JobState.Generation(w) != g || s == JobState.Done) { top--; continue; }
                    if (s == JobState.Running)
                    {
                        if (fromPool && top == 1) return; // someone else runs our job: nothing to do here
                        JobGate.Wait(r, g);
                        top--;
                        continue;
                    }

                    // Pending: find an unfinished dependency
                    JobRecord* next = null;
                    int nextGen = 0;
                    bool waited = false;
                    int n = r->DepCount;
                    for (int i = 0; i < n; i++)
                    {
                        var d = (JobRecord*)r->DepPtr[i];
                        int dg = r->DepGen[i];
                        long dw = Volatile.Read(ref d->Word);
                        if (JobState.Generation(dw) != dg || JobState.State(dw) == JobState.Done) continue;
                        if (JobState.State(dw) == JobState.Running)
                        {
                            JobGate.Wait(d, dg);
                            waited = true;
                            break;
                        }
                        next = d;
                        nextGen = dg;
                        break;
                    }
                    if (JobState.Generation(Volatile.Read(ref r->Word)) != g) { top--; continue; } // finished meanwhile
                    if (waited) continue;
                    if (next != null)
                    {
                        if (top == cap)
                        {
                            int newCap = cap * 2;
                            var ns = (JobRecord**)RawMem.Alloc((long)newCap * sizeof(void*));
                            var ng = (int*)RawMem.Alloc((long)newCap * sizeof(int));
                            Mem.Copy(ns, stack, (long)top * sizeof(void*));
                            Mem.Copy(ng, gens, (long)top * sizeof(int));
                            RawMem.Free(heapStack);
                            RawMem.Free(heapGens);
                            stack = heapStack = ns;
                            gens = heapGens = ng;
                            cap = newCap;
                        }
                        stack[top] = next;
                        gens[top++] = nextGen;
                        continue;
                    }
                    if (TryClaim(r, g))
                    {
                        RunClaimed(r, inlineContinuation: fromPool && top == 1);
                        top--;
                    }
                }
            }
            finally
            {
                RawMem.Free(heapStack);
                RawMem.Free(heapGens);
            }
        }

        /// <summary>
        /// Runs a claimed job (every dependency is Done) and finishes it. With <paramref name="inlineContinuation"/> (pool
        /// threads) a dependent that became ready is claimed and run on this thread too, in a loop.
        /// </summary>
        private static void RunClaimed(JobRecord* r, bool inlineContinuation)
        {
            while (r != null)
            {
                int id = r->ItemId;
                JobItem? item = id >= 0 ? JobItem.Get(id) : null;
                Exception? error = null;
                if (item != null)
                {
                    try
                    {
                        item.RunBody();
                    }
                    catch (Exception ex)
                    {
                        error = ex;
                    }
                }
                item?.Release();
                JobRecord* next = Finish(r, error, inlineContinuation);
                r = next;
            }
        }

        /// <summary>
        /// Finishes a claimed record whose body ran: absorbs dependency errors, stores its own, leaves its world's in-flight
        /// count, hands every dependent its turn (combined records are finished here, job items are queued or, for one of
        /// them, returned for an inline run), publishes Done and recycles the record unless it holds an error.
        /// </summary>
        private static JobRecord* Finish(JobRecord* first, Exception? error, bool inlineContinuation)
        {
            const int Cap = 16;
            JobRecord** work = stackalloc JobRecord*[Cap];
            JobHandle* ready = stackalloc JobHandle[Cap];
            int workCount = 0, readyCount = 0;
            int workCap = Cap, readyCap = Cap;
            JobRecord** heapWork = null;
            JobHandle* heapReady = null;
            JobRecord* inlineNext = null;
            work[workCount++] = first;
            try
            {
                while (workCount > 0)
                {
                    JobRecord* x = work[--workCount];
                    if (JobErrors.AnyDependencyFailed(x)) JobErrors.Absorb(x);
                    if (x == first && error != null) JobErrors.Add(x, error);
                    JobTracker* t = x->Tracker;
                    if (t != null) Interlocked.Decrement(ref t->InFlight);

                    NativeSpinLock.Enter(ref x->ContLock);
                    x->ContClosed = 1;
                    JobContinuation* c = x->Continuations;
                    x->Continuations = null;
                    NativeSpinLock.Exit(ref x->ContLock);

                    while (c != null)
                    {
                        JobContinuation* nextNode = c->Next;
                        JobRecord* d = c->Job;
                        JobPool.ReturnContinuation(c);
                        c = nextNode;
                        if (Interlocked.Decrement(ref d->Pending) != 0) continue;
                        // d cannot be claimed by anyone else before x publishes Done, so its generation is stable here
                        int dg = JobState.Generation(Volatile.Read(ref d->Word));
                        if (d->ItemId < 0)
                        {
                            if (!TryClaim(d, dg)) continue;
                            if (workCount == workCap)
                            {
                                Grow(ref work, ref heapWork, workCount, ref workCap);
                            }
                            work[workCount++] = d;
                        }
                        else if (inlineContinuation && inlineNext == null && TryClaim(d, dg))
                        {
                            inlineNext = d;
                        }
                        else
                        {
                            if (readyCount == readyCap) GrowHandles(ref ready, ref heapReady, readyCount, ref readyCap);
                            ready[readyCount++] = new JobHandle(d, dg);
                        }
                    }

                    bool keep = x->HasError != 0;
                    long w = Volatile.Read(ref x->Word);
                    Volatile.Write(ref x->Word, JobState.Make(JobState.Generation(w), JobState.Done));
                    JobGate.Notify();
                    if (!keep) JobPool.ReturnRecord(x);
                }
                // after Done, so a thread that picks one up does not find x still running
                for (int i = 0; i < readyCount; i++) JobQueue.Enqueue(ready[i]._job, ready[i]._generation);
            }
            finally
            {
                RawMem.Free(heapWork);
                RawMem.Free(heapReady);
            }
            return inlineNext;
        }

        private static void Grow(ref JobRecord** buf, ref JobRecord** heap, int count, ref int cap)
        {
            int newCap = cap * 2;
            var n = (JobRecord**)RawMem.Alloc((long)newCap * sizeof(void*));
            Mem.Copy(n, buf, (long)count * sizeof(void*));
            RawMem.Free(heap);
            buf = heap = n;
            cap = newCap;
        }

        private static void GrowHandles(ref JobHandle* buf, ref JobHandle* heap, int count, ref int cap)
        {
            int newCap = cap * 2;
            var n = (JobHandle*)RawMem.Alloc((long)newCap * sizeof(JobHandle));
            Mem.Copy(n, buf, (long)count * sizeof(JobHandle));
            RawMem.Free(heap);
            buf = heap = n;
            cap = newCap;
        }

#if FRENT_SAFETY
        /// <summary>A record of its own that completes with <paramref name="h"/> (job safety: combined handles stay distinct).</summary>
        public static JobHandle Glue(JobHandle h)
        {
            JobHandle* deps = stackalloc JobHandle[1];
            deps[0] = h;
            int n = Filter(deps, 1);
            JobRecord* r = Create(-1, deps, n, null);
            var g = new JobHandle(r, JobState.Generation(r->Word));
            Start(r);
            return g;
        }

#endif
        /// <summary>Schedules a job that no world tracks: its only dependency is <paramref name="dependsOn"/>.</summary>
        public static JobHandle ScheduleDetached(JobItem? item, JobHandle dependsOn)
        {
            JobHandle* deps = stackalloc JobHandle[1];
            deps[0] = dependsOn;
            int n = Filter(deps, 1);
            JobRecord* r = Create(item != null ? item.Id : -1, deps, n, null);
            var h = new JobHandle(r, JobState.Generation(r->Word));
            Start(r);
            return h;
        }

        /// <summary>Waits for a job without taking its errors (structural sync).</summary>
        public static void Wait(JobHandle h) => Complete(h._job, h._generation, fromPool: false);

        /// <summary>Completes a job and takes its errors into <paramref name="errors"/>.</summary>
        public static List<Exception>? CompleteAndTake(JobHandle h, List<Exception>? errors)
        {
            if (h._job == null) return errors;
            Complete(h._job, h._generation, fromPool: false);
            return JobErrors.Take(h._job, h._generation, errors);
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void Throw(List<Exception> errors)
            => throw new AggregateException("One or more jobs threw.", errors);
    }
}
