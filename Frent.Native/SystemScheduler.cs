using System;
using System.Collections.Generic;
using System.Threading;

namespace Frent.Native
{
    /// <summary>
    /// Runs a set of <see cref="ISystem"/> struct functors over one world. Each system declares what it touches in a
    /// <see cref="SystemDesc"/>; conflicting systems run in registration order, the others run at the same time on the
    /// .NET thread pool (plus the calling thread in <see cref="Run"/>). A system starts as soon as every system it depends on
    /// has finished; there is no barrier between levels. Each system has its own <see cref="EntityCommandBuffer"/>; the
    /// buffers are played back after the run in registration order, so the result equals running the systems one after
    /// another in registration order.
    /// <para>
    /// The dependency graph (<see cref="GetDependencies"/>, <see cref="GetLevel"/>) is native data built with pointer code,
    /// so a Unity system group can read it to chain JobHandles. This class itself is .NET-side orchestration: it holds the
    /// systems in managed boxes and uses a lock; nothing it calls from a job is managed.
    /// </para>
    /// <para>
    /// Rules for systems: create queries before the run (creating one changes the world); make structural changes through
    /// <see cref="SystemContext.CommandBuffer"/>, or directly only in a system declared <see cref="SystemDesc.Exclusive"/>;
    /// do not call <see cref="NativeWorld.IncrementVersion"/> from a non-exclusive system. Query caches are refreshed before
    /// the run and after each exclusive system, so systems running at the same time only read shared queries.
    /// </para>
    /// <para>
    /// Change versions: the scheduler bumps <see cref="NativeWorld.GlobalVersion"/> each time a system finishes and hands
    /// every system its <see cref="SystemContext.LastSystemVersion"/>, so <c>query.WithChangeVersion(ctx.LastSystemVersion)</c>
    /// sees exactly the chunks written since the system last ran. Declare change-filtered types as reads
    /// (<see cref="SystemDesc.ReadQuery"/> does), so their writers run strictly before or after the system.
    /// </para>
    /// </summary>
    public sealed unsafe class SystemScheduler : IDisposable
#if NETCOREAPP3_0_OR_GREATER
        , IThreadPoolWorkItem
#else
        , IBackgroundWork
#endif
    {
        internal abstract class Box
        {
            public abstract void Update(ref SystemContext context);
            public abstract Type SystemType { get; }
        }

        internal sealed class Box<T> : Box where T : struct, ISystem
        {
            public T System;
            public override void Update(ref SystemContext context) => System.Update(ref context);
            public override Type SystemType => typeof(T);
        }

        private readonly NativeAllocator _allocator;
        private readonly List<Box> _systems = new List<Box>();
        private readonly List<EntityCommandBuffer> _buffers = new List<EntityCommandBuffer>();
        private SystemDesc* _descs;
        private int _descCapacity;
        private SystemExtra** _extras;            // [_descCapacity] per system (owned or the pipeline's)
        private readonly List<bool> _ownsExtra = new List<bool>();
        private readonly List<int> _orderEdges = new List<int>(); // extra (before, after) pairs
        private ComponentAccess* _access;         // [_accessCount] built with the graph: what each system touches
        private int _accessCount;
        private SystemGraphData* _graph;
        private int _generation;
        private uint* _lastVersion;
#if FRENT_SAFETY
        private readonly List<SystemAccessRecorder> _recorders = new List<SystemAccessRecorder>(); // per system (safety builds)
#endif

        // run state (guarded by _lock)
        private readonly object _lock = new object();
        private int _readyHead;
        private int _readyTail;
        private int _running;
        private int _finished;
        private long _readyCost;  // sum of CostOf over _ready
        private int _signal;  // bumped (under the lock) whenever a system finishes; spinning workers watch it
        private int _workers; // live worker count (helpers + caller); not reset between runs
        private int _maxWorkers;
        private bool _inRun;
        private Exception? _error;
        private NativeWorld _world;
        private ScheduleOptions _options;
        private readonly ManualResetEventSlim _allDone = new ManualResetEventSlim(true);

        /// <summary>Creates a scheduler whose native data (graph, command buffers) uses <paramref name="allocator"/>.</summary>
        public SystemScheduler(NativeAllocator allocator)
        {
            if (!allocator.IsValid) throw new ArgumentException("Allocator is not valid.");
            _allocator = allocator;
        }

        /// <summary>Creates a scheduler that uses the default allocator.</summary>
        public SystemScheduler() : this(NativeAllocator.Default) { }

        /// <summary>Number of registered systems.</summary>
        public int Count => _systems.Count;

        /// <summary>Registers a system. Systems registered later run after the earlier ones they conflict with.</summary>
        public SystemId Add<T>(T system, in SystemDesc desc) where T : struct, ISystem
            => AddBox(new Box<T> { System = system }, desc, null);

        /// <summary>Registers a boxed system; <paramref name="extra"/> is the caller's per-system state (null = own one).</summary>
        internal SystemId AddBox(Box box, in SystemDesc desc, SystemExtra* extra)
        {
            ThrowIfRunning();
            int index = _systems.Count;
            for (int i = 0; i < desc.AfterCount; i++)
                if ((uint)desc.GetAfter(i).Index >= (uint)index) throw new ArgumentException("SystemDesc.After must name a system registered earlier.");
            if (index == _descCapacity)
            {
                int cap = _descCapacity == 0 ? 8 : checked(_descCapacity * 2);
                var versions = (uint*)Mem.Alloc(_allocator, (long)cap * sizeof(uint));
                try
                {
                    if (index != 0) Mem.Copy(versions, _lastVersion, (long)index * sizeof(uint));
                    _descs = (SystemDesc*)Mem.Realloc(_allocator, _descs, (long)_descCapacity * sizeof(SystemDesc),
                        (long)cap * sizeof(SystemDesc), (long)index * sizeof(SystemDesc));
                    _extras = (SystemExtra**)Mem.Realloc(_allocator, _extras, (long)_descCapacity * sizeof(void*),
                        (long)cap * sizeof(void*), (long)index * sizeof(void*));
                }
                catch
                {
                    Mem.Free(_allocator, versions, (long)cap * sizeof(uint));
                    throw;
                }
                Mem.Free(_allocator, _lastVersion, (long)_descCapacity * sizeof(uint));
                _lastVersion = versions;
                _descCapacity = cap;
            }
            _lastVersion[index] = 0;
            _descs[index] = desc;
            _ownsExtra.Add(extra == null);
            if (extra == null)
            {
                extra = (SystemExtra*)Mem.AllocZeroed(_allocator, sizeof(SystemExtra));
                extra->Allocator = _allocator;
            }
            _extras[index] = extra;
            _systems.Add(box);
#if FRENT_SAFETY
            _recorders.Add(new SystemAccessRecorder());
#endif
            // a pipeline keeps each system's own buffer across rebuilds; a plain scheduler owns it
            _buffers.Add(extra->Own != null ? new EntityCommandBuffer(extra->Own) : EntityCommandBuffer.Create(_allocator));
            FreeGraph();
            return new SystemId(index);
        }

        /// <summary>
        /// Makes <paramref name="after"/> run after <paramref name="before"/> (registered earlier) without using one of the
        /// description's eight After slots.
        /// </summary>
        internal void AddOrderEdge(SystemId before, SystemId after)
        {
            ThrowIfRunning();
            if ((uint)before.Index >= (uint)after.Index || after.Index >= _systems.Count)
                throw new ArgumentException("The first system must be registered before the second.");
            _orderEdges.Add(before.Index);
            _orderEdges.Add(after.Index);
            FreeGraph();
        }

        /// <summary>The system's struct, by reference (to read or change its state between runs).</summary>
        public ref T Get<T>(SystemId id) where T : struct, ISystem
        {
            if (_systems[id.Index] is Box<T> b) return ref b.System;
            throw new InvalidCastException($"System {id.Index} is not a {typeof(T).Name}.");
        }

        /// <summary>The description a system was registered with.</summary>
        public SystemDesc GetDesc(SystemId id) => _descs[Check(id)];

        /// <summary>Builds the dependency graph now (it is built on demand otherwise).</summary>
        public void Build()
        {
            if (_graph != null) return;
            int n = _systems.Count;
            int pairs = _orderEdges.Count / 2;
            int* edges = stackalloc int[Math.Max(2, pairs <= 256 ? _orderEdges.Count : 2)];
            if (pairs > 256) edges = (int*)Mem.Alloc(_allocator, _orderEdges.Count * sizeof(int));
            try
            {
                for (int i = 0; i < _orderEdges.Count; i++) edges[i] = _orderEdges[i];
                _graph = SystemGraph.Build(_allocator, _descs, n, edges, pairs);
            }
            finally
            {
                if (pairs > 256) Mem.Free(_allocator, edges, _orderEdges.Count * sizeof(int));
            }
            _access = (ComponentAccess*)Mem.Alloc(_allocator, Math.Max(1, n) * (long)sizeof(ComponentAccess));
            _accessCount = Math.Max(1, n);
            for (int i = 0; i < n; i++) _access[i] = ComponentAccess.FromSystem(_descs[i]);

            // the order the dispatcher produces with one worker: ready systems in FIFO order, starting in registration order
            for (int i = 0; i < n; i++) _graph->Cost[i] = -1;
            int* rem = _graph->Remaining;
            int head = 0, tail = 0;
            for (int i = 0; i < n; i++)
            {
                rem[i] = _graph->DepStart[i + 1] - _graph->DepStart[i];
                if (rem[i] == 0) _graph->Serial[tail++] = i;
            }
            while (head < tail)
            {
                int sys = _graph->Serial[head++];
                for (int k = _graph->SuccStart[sys]; k < _graph->SuccStart[sys + 1]; k++)
                    if (--rem[_graph->Succs[k]] == 0) _graph->Serial[tail++] = _graph->Succs[k];
            }
        }

        /// <summary>Number of levels: level 0 holds the systems with no dependency; systems on one level never conflict.</summary>
        public int LevelCount { get { Build(); return _graph->LevelCount; } }

        /// <summary>The level of a system (longest dependency chain before it).</summary>
        public int GetLevel(SystemId id) { Build(); return _graph->Level[Check(id)]; }

        /// <summary>The systems on <paramref name="level"/>, in registration order.</summary>
        public SystemId[] GetSystemsOnLevel(int level)
        {
            Build();
            if ((uint)level >= (uint)_graph->LevelCount) throw new ArgumentOutOfRangeException(nameof(level));
            int s = _graph->LevelStart[level], e = _graph->LevelStart[level + 1];
            var result = new SystemId[e - s];
            for (int i = s; i < e; i++) result[i - s] = new SystemId(_graph->ByLevel[i]);
            return result;
        }

        /// <summary>The direct dependencies of a system (transitively reduced), in registration order.</summary>
        public SystemId[] GetDependencies(SystemId id)
        {
            Build();
            int i = Check(id);
            var result = new SystemId[_graph->DepStart[i + 1] - _graph->DepStart[i]];
            for (int k = 0; k < result.Length; k++) result[k] = new SystemId(_graph->Deps[_graph->DepStart[i] + k]);
            return result;
        }

        /// <summary>
        /// A handle that completes when <paramref name="id"/> has finished in the current (or latest) run. Valid until the
        /// scheduler changes (Add) or is disposed.
        /// </summary>
        public DependencyHandle GetHandle(SystemId id)
        {
            Build();
            return new DependencyHandle(_graph->Done, _graph->Identity + Check(id), 1, _generation);
        }

        /// <summary>A handle that completes when every system has finished in the current (or latest) run.</summary>
        public DependencyHandle GetHandleForAll()
        {
            Build();
            return new DependencyHandle(_graph->Done, _graph->Identity, _graph->Count, _generation);
        }

        /// <summary>
        /// Starts a run on the thread pool and returns at once; the systems with no dependency start first. Call
        /// <see cref="Complete"/> before touching the world, then the command buffers are played back.
        /// </summary>
        public DependencyHandle Schedule(NativeWorld world, in ScheduleOptions options = default)
        {
            Start(world, options);
            if (_systems.Count > 0)
            {
                if (ThreadSupport.Available) KickHelpers(reserve: 0);
                else RunSerial(); // no thread will pick the run up: do it now, Complete then only plays back
            }
            return GetHandleForAll();
        }

        /// <summary>
        /// Waits for the run started by <see cref="Schedule"/>, rethrows the first system exception (in an
        /// <see cref="AggregateException"/>), and plays back every system's command buffer in registration order.
        /// </summary>
        public void Complete()
        {
            if (!_inRun) return;
            _allDone.Wait();
            Exception? error;
            lock (_lock)
            {
                error = _error;
                _readyHead = _readyTail = 0;
                _error = null;
                _inRun = false;
            }
            if (error != null)
            {
                foreach (var b in _buffers) b.Clear();
                throw new AggregateException("A system threw.", error);
            }
            NativeWorld world = _world;
            for (int i = 0; i < _buffers.Count; i++)
            {
                EntityCommandBuffer b = _buffers[i];
                _extras[i]->Producer.Complete(); // jobs that write into the buffer
                if (!EcbOps.IsEmpty(b._data)) b.Playback(ref world);
            }
        }

        /// <summary>Runs every system once (the calling thread helps), waits, and plays back the command buffers.</summary>
        public void Run(NativeWorld world, in ScheduleOptions options = default)
        {
            Start(world, options);
            if (_systems.Count == 1 || (_systems.Count > 0 && _maxWorkers <= 1))
            {
                RunSerial();
            }
            else if (_systems.Count > 0)
            {
                lock (_lock) _workers++; // the caller is one of the workers
                KickHelpers(reserve: 1);
                Work(helper: false);
            }
            Complete();
        }

        private void Start(NativeWorld world, in ScheduleOptions options)
        {
            ThrowIfRunning();
            if (!world.IsCreated) throw new ArgumentException("World is not created.");
            Build();
            _world = world;
            _options = options;
            if (HostSync.Running(world._data)) HostSync.CompleteAll(world._data); // systems run on other threads, where a host cannot complete its jobs
            RefreshQueries(world._data);
            _maxWorkers = !ThreadSupport.Available ? 1 : options.MaxThreads > 0 ? options.MaxThreads : Environment.ProcessorCount;
            int n = _systems.Count;
            lock (_lock)
            {
                _generation = unchecked(_generation + 1); // handles compare with wrap-around arithmetic
                if (_generation == 0) _generation = 1;     // 0 is the initial Done value
                _readyHead = _readyTail = 0;
                _readyCost = 0;
                _running = 0;
                _finished = 0;
                _error = null;
                _inRun = true;
                for (int i = 0; i < n; i++)
                {
                    _graph->Remaining[i] = _graph->DepStart[i + 1] - _graph->DepStart[i];
                    if (_graph->Remaining[i] == 0) { _graph->Ready[_readyTail++] = i; _readyCost += CostOf(i); }
                }
                if (n > 0) _allDone.Reset();
            }
        }

        /// <summary>
        /// Queues one helper per ready system beyond <paramref name="reserve"/> (taken by the calling thread), but no more
        /// than the ready systems' measured run time pays for: waking a pool thread costs about <see cref="KickTicks"/>,
        /// so systems known to be tiny run on the threads that are already working. Systems not yet measured count as big.
        /// </summary>
        private void KickHelpers(int reserve)
        {
            int toStart;
            lock (_lock)
            {
                if (!_inRun) return;
                toStart = Math.Min((_readyTail - _readyHead) - reserve, _maxWorkers - _workers);
                if (toStart <= 0) return;
                long worth = _readyCost / KickTicks;
                if (worth < toStart) toStart = (int)worth;
                if (toStart <= 0 && _workers == 0) toStart = 1; // Schedule: someone has to run them
                if (toStart <= 0) return;
                _workers += toStart;
            }
#if NETCOREAPP3_0_OR_GREATER
            for (int i = 0; i < toStart; i++) ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false);
#else
            for (int i = 0; i < toStart; i++) BackgroundThreads.Post(this);
#endif
        }

        private void Work(bool helper)
        {
            bool spun = false;
            while (true)
            {
                int sys = -1, seen = 0;
                lock (_lock)
                {
                    if (_inRun && _error == null && _readyHead < _readyTail)
                    {
                        sys = _graph->Ready[_readyHead++];
                        _readyCost -= CostOf(sys);
                        _running++;
                    }
                    else if (!_inRun || (helper && spun) || _finished == _graph->Count || (_error != null && _running == 0))
                    {
                        _workers--;
                        return;
                    }
                    else
                    {
                        seen = _signal;
                    }
                }
                if (sys < 0)
                {
                    // Nothing ready yet, but running systems may release more soon: spin briefly rather than give the
                    // thread back (a helper) or sleep (the caller), since a pool hand-off or a wake-up costs microseconds.
                    if (SpinFor(seen)) continue;
                    if (helper)
                    {
                        spun = true; // leaves on the next pass unless work appeared meanwhile
                        continue;
                    }
                    // the caller waits for running systems; one of them may make more systems ready
                    lock (_lock)
                    {
                        while (_inRun && !(_error == null && _readyHead < _readyTail) && _finished < _graph->Count && !(_error != null && _running == 0))
                            Monitor.Wait(_lock);
                    }
                    continue;
                }

                spun = false;
                Exception? failure = null;
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                try
                {
                    RunOne(sys);
                }
                catch (Exception ex)
                {
                    failure = ex;
                }

                long took = System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                int newlyReady = 0;
                lock (_lock)
                {
                    _running--;
                    _graph->Cost[sys] = _graph->Cost[sys] < 0 ? took : (_graph->Cost[sys] * 3 + took) >> 2; // moving average
                    if (failure != null)
                    {
                        _error ??= failure;
                    }
                    else
                    {
                        // writes after this point (successors, other systems, the main thread, playback) carry a newer
                        // version than the one this system filters with next run
                        _lastVersion[sys] = AdvanceVersion(_world._data) - 1;
                        Volatile.Write(ref _graph->Done[sys], _generation);
                        _finished++;
                        for (int k = _graph->SuccStart[sys]; k < _graph->SuccStart[sys + 1]; k++)
                        {
                            int succ = _graph->Succs[k];
                            if (--_graph->Remaining[succ] == 0)
                            {
                                _graph->Ready[_readyTail++] = succ;
                                _readyCost += CostOf(succ);
                                newlyReady++;
                            }
                        }
                    }
                    int n = _graph->Count;
                    if (_finished == n)
                        _allDone.Set();
                    else if (_error != null && _running == 0)
                    {
                        // the run is over: release every handle of this run so nobody waits on skipped systems
                        // (Complete still throws)
                        for (int i = 0; i < n; i++) Volatile.Write(ref _graph->Done[i], _generation);
                        _allDone.Set();
                    }
                    Volatile.Write(ref _signal, _signal + 1);
                    Monitor.PulseAll(_lock);
                }
                if (newlyReady > 1) KickHelpers(reserve: 1); // this thread takes one; helpers for the rest
            }
        }

        /// <summary>Spins up to about 20 µs for <see cref="_signal"/> to move past <paramref name="seen"/>.</summary>
        private bool SpinFor(int seen)
        {
            long until = System.Diagnostics.Stopwatch.GetTimestamp() + SpinTicks;
            do
            {
                for (int i = 0; i < 16; i++)
                {
                    if (Volatile.Read(ref _signal) != seen) return true;
                    Thread.SpinWait(4);
                }
            } while (System.Diagnostics.Stopwatch.GetTimestamp() < until);
            return Volatile.Read(ref _signal) != seen;
        }

        private static readonly long SpinTicks = System.Diagnostics.Stopwatch.Frequency / 50_000;

        /// <summary>About what a helper's wake-up costs (10 µs): ready work below this is not worth another thread.</summary>
        private static readonly long KickTicks = Math.Max(1, System.Diagnostics.Stopwatch.Frequency / 100_000);

        private long CostOf(int sys) => _graph->Cost[sys] < 0 ? KickTicks : _graph->Cost[sys];

        private void RunOne(int sys)
        {
            // wait only for the async jobs that touch what this system reads or writes
            WorldData* wd = _world._data;
            if (JobSync.Pending(wd)) JobSync.CompleteConflicting(wd, _access[sys]);
            SystemExtra* extra = _extras[sys];
            extra->Producer = default;
            var ctx = new SystemContext
            {
                World = _world,
                System = new SystemId(sys),
                Dependency = new DependencyHandle(_graph->Done, _graph->Deps + _graph->DepStart[sys],
                    _graph->DepStart[sys + 1] - _graph->DepStart[sys], _generation),
                CommandBuffer = _buffers[sys],
                Options = _options,
                LastSystemVersion = _lastVersion[sys],
                _extra = extra,
            };
#if FRENT_SAFETY
            // record what the system touches and compare it with its SystemDesc
            SystemAccessRecorder rec = _recorders[sys];
            rec.Reset(wd);
            SystemAccessRecorder? prev = SystemAccessRecorder.Install(rec);
            try
            {
                _systems[sys].Update(ref ctx);
            }
            finally
            {
                SystemAccessRecorder.Install(prev);
            }
            string? mismatch = rec.Compare(_descs[sys], _systems[sys].SystemType);
            if (mismatch != null) throw new InvalidOperationException("Job safety: " + mismatch);
#else
            _systems[sys].Update(ref ctx);
#endif
            // an exclusive system may have changed the structure; refresh before its successors start
            if (_descs[sys].IsExclusive) RefreshQueries(_world._data);
        }

        /// <summary>
        /// One worker: runs every system on the calling thread in the order the dispatcher would use with one worker
        /// (computed at Build), with no locks or hand-offs between systems.
        /// </summary>
        private void RunSerial()
        {
            int n = _systems.Count;
            int* order = _graph->Serial;
            Exception? failure = null;
            for (int k = 0; k < n; k++)
            {
                int sys = order[k];
                try
                {
                    RunOne(sys);
                }
                catch (Exception ex)
                {
                    failure = ex;
                    break;
                }
                _lastVersion[sys] = AdvanceVersion(_world._data) - 1; // see Work
                Volatile.Write(ref _graph->Done[sys], _generation);
            }
            lock (_lock)
            {
                if (failure != null)
                {
                    _error = failure;
                    for (int i = 0; i < n; i++) Volatile.Write(ref _graph->Done[i], _generation);
                }
                else
                {
                    _finished = n;
                }
                _readyHead = _readyTail = 0;
                _allDone.Set();
            }
        }

        /// <summary>Atomically bumps the world's version (skipping 0) and returns the new value.</summary>
        private static uint AdvanceVersion(WorldData* w)
        {
            int* v = (int*)&w->GlobalVersion;
            while (true)
            {
                int old = Volatile.Read(ref *v);
                int next = old + 1 == 0 ? 1 : old + 1;
                if (Interlocked.CompareExchange(ref *v, next, old) == old) return (uint)next;
            }
        }

        /// <summary>
        /// Brings every query's archetype matches and flat chunk list up to date before systems run, so concurrent
        /// systems that share a (cached) query only read it. Systems must not change the world's structure while running.
        /// </summary>
        private static void RefreshQueries(WorldData* w)
        {
            for (int i = 0; i < w->QueryCount; i++) WorldOps.UpdateChunkCache(w, w->Queries[i]);
            for (int i = 0; i < w->QueryCount; i++) SharedOps.UpdateVariantCaches(w, w->Queries[i]); // shared value filtered variants
        }

        private int Check(SystemId id)
        {
            if ((uint)id.Index >= (uint)_systems.Count) throw new ArgumentOutOfRangeException(nameof(id));
            return id.Index;
        }

        private void ThrowIfRunning()
        {
            if (_inRun) throw new InvalidOperationException("The scheduler is running; call Complete first.");
        }

#if NETCOREAPP3_0_OR_GREATER
        void IThreadPoolWorkItem.Execute() => Work(helper: true);
#else
        void IBackgroundWork.RunBackground() => Work(helper: true);
#endif

        private void FreeGraph()
        {
            SystemGraph.Free(_allocator, _graph);
            _graph = null;
            if (_access != null) Mem.Free(_allocator, _access, _accessCount * (long)sizeof(ComponentAccess));
            _access = null;
        }

        /// <summary>Frees the graph, the descriptions and every system's command buffer.</summary>
        public void Dispose()
        {
            if (_inRun)
            {
                try { Complete(); } catch (AggregateException) { }
            }
            int count = _systems.Count;
            if (_access != null) { Mem.Free(_allocator, _access, _accessCount * (long)sizeof(ComponentAccess)); _access = null; }
            SystemGraph.Free(_allocator, _graph);
            _graph = null;
            for (int i = 0; i < _buffers.Count; i++)
            {
                if (!_ownsExtra[i]) continue; // the pipeline's
                var b = _buffers[i];
                b.Dispose();
            }
            for (int i = 0; i < count; i++)
                if (_ownsExtra[i]) Mem.Free(_allocator, _extras[i], sizeof(SystemExtra));
            Mem.Free(_allocator, _extras, (long)_descCapacity * sizeof(void*));
            _extras = null;
            _ownsExtra.Clear();
            Mem.Free(_allocator, _descs, (long)_descCapacity * sizeof(SystemDesc));
            _descs = null;
            Mem.Free(_allocator, _lastVersion, (long)_descCapacity * sizeof(uint));
            _lastVersion = null;
            _descCapacity = 0;
            _buffers.Clear();
            _systems.Clear();
#if FRENT_SAFETY
            _recorders.Clear();
#endif
        }
    }
}
