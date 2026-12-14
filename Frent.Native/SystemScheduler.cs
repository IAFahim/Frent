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
    {
        private abstract class Box
        {
            public abstract void Update(ref SystemContext context);
        }

        private sealed class Box<T> : Box where T : struct, ISystem
        {
            public T System;
            public override void Update(ref SystemContext context) => System.Update(ref context);
        }

        private readonly NativeAllocator _allocator;
        private readonly List<Box> _systems = new List<Box>();
        private readonly List<EntityCommandBuffer> _buffers = new List<EntityCommandBuffer>();
        private SystemDesc* _descs;
        private int _descCapacity;
        private SystemGraphData* _graph;
        private int _generation;
        private uint[] _lastVersion = new uint[8]; // per system: the world version when it last finished

        // run state (guarded by _lock)
        private readonly object _lock = new object();
        private readonly Queue<int> _ready = new Queue<int>();
        private int _running;
        private int _finished;
        private int _workers; // live worker count (helpers + caller); not reset between runs
        private int _maxWorkers;
        private bool _inRun;
        private Exception? _error;
        private NativeWorld _world;
        private ScheduleOptions _options;
        private readonly ManualResetEventSlim _allDone = new ManualResetEventSlim(true);
        private readonly WaitCallback _helper;

        /// <summary>Creates a scheduler whose native data (graph, command buffers) uses <paramref name="allocator"/>.</summary>
        public SystemScheduler(NativeAllocator allocator)
        {
            if (!allocator.IsValid) throw new ArgumentException("Allocator is not valid.");
            _allocator = allocator;
            _helper = _ => Work(helper: true);
        }

        /// <summary>Creates a scheduler that uses the default allocator.</summary>
        public SystemScheduler() : this(NativeAllocator.Default) { }

        /// <summary>Number of registered systems.</summary>
        public int Count => _systems.Count;

        /// <summary>Registers a system. Systems registered later run after the earlier ones they conflict with.</summary>
        public SystemId Add<T>(T system, in SystemDesc desc) where T : struct, ISystem
        {
            ThrowIfRunning();
            int index = _systems.Count;
            for (int i = 0; i < desc.AfterCount; i++)
                if ((uint)desc.GetAfter(i).Index >= (uint)index) throw new ArgumentException("SystemDesc.After must name a system registered earlier.");
            if (index == _descCapacity)
            {
                int cap = _descCapacity == 0 ? 8 : _descCapacity * 2;
                _descs = (SystemDesc*)Mem.Realloc(_allocator, _descs, (long)_descCapacity * sizeof(SystemDesc),
                    (long)cap * sizeof(SystemDesc), (long)index * sizeof(SystemDesc));
                _descCapacity = cap;
            }
            _descs[index] = desc;
            _systems.Add(new Box<T> { System = system });
            if (index == _lastVersion.Length) Array.Resize(ref _lastVersion, index * 2);
            _buffers.Add(EntityCommandBuffer.Create(_allocator));
            FreeGraph();
            return new SystemId(index);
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
            if (_graph == null) _graph = SystemGraph.Build(_allocator, _descs, _systems.Count);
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
            if (_systems.Count > 0) KickHelpers(reserve: 0);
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
                _error = null;
                _inRun = false;
            }
            if (error != null)
            {
                foreach (var b in _buffers) b.Clear();
                throw new AggregateException("A system threw.", error);
            }
            NativeWorld world = _world;
            foreach (var b in _buffers) b.Playback(ref world);
        }

        /// <summary>Runs every system once (the calling thread helps), waits, and plays back the command buffers.</summary>
        public void Run(NativeWorld world, in ScheduleOptions options = default)
        {
            Start(world, options);
            if (_systems.Count > 0)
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
            RefreshQueries(world._data);
            _maxWorkers = options.MaxThreads > 0 ? options.MaxThreads : Environment.ProcessorCount;
            int n = _systems.Count;
            lock (_lock)
            {
                _generation = unchecked(_generation + 1); // handles compare with wrap-around arithmetic
                if (_generation == 0) _generation = 1;     // 0 is the initial Done value
                _ready.Clear();
                _running = 0;
                _finished = 0;
                _error = null;
                _inRun = true;
                for (int i = 0; i < n; i++)
                {
                    _graph->Remaining[i] = _graph->DepStart[i + 1] - _graph->DepStart[i];
                    if (_graph->Remaining[i] == 0) _ready.Enqueue(i);
                }
                if (n > 0) _allDone.Reset();
            }
        }

        /// <summary>Queues one helper per ready system beyond <paramref name="reserve"/> (taken by the calling thread).</summary>
        private void KickHelpers(int reserve)
        {
            int toStart;
            lock (_lock)
            {
                toStart = Math.Min(_ready.Count - reserve, _maxWorkers - _workers);
                if (toStart <= 0) return;
                _workers += toStart;
            }
            for (int i = 0; i < toStart; i++) ThreadPool.UnsafeQueueUserWorkItem(_helper, null);
        }

        private void Work(bool helper)
        {
            int n = _systems.Count;
            while (true)
            {
                int sys = -1;
                lock (_lock)
                {
                    if (_error == null && _ready.Count > 0)
                    {
                        sys = _ready.Dequeue();
                        _running++;
                    }
                    else if (helper || _finished == n || (_error != null && _running == 0))
                    {
                        _workers--;
                        return;
                    }
                }
                if (sys < 0)
                {
                    // the caller waits for running systems; one of them may make more systems ready
                    lock (_lock)
                    {
                        while (!(_error == null && _ready.Count > 0) && _finished < n && !(_error != null && _running == 0))
                            Monitor.Wait(_lock);
                    }
                    continue;
                }

                Exception? failure = null;
                try
                {
                    var ctx = new SystemContext
                    {
                        World = _world,
                        System = new SystemId(sys),
                        Dependency = new DependencyHandle(_graph->Done, _graph->Deps + _graph->DepStart[sys],
                            _graph->DepStart[sys + 1] - _graph->DepStart[sys], _generation),
                        CommandBuffer = _buffers[sys],
                        Options = _options,
                        LastSystemVersion = _lastVersion[sys],
                    };
                    _systems[sys].Update(ref ctx);
                    // an exclusive system may have changed the structure; refresh before its successors start
                    if (_descs[sys].IsExclusive) RefreshQueries(_world._data);
                }
                catch (Exception ex)
                {
                    failure = ex;
                }

                int newlyReady = 0;
                lock (_lock)
                {
                    _running--;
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
                                _ready.Enqueue(succ);
                                newlyReady++;
                            }
                        }
                    }
                    if (_finished == n)
                        _allDone.Set();
                    else if (_error != null && _running == 0)
                    {
                        // the run is over: release every handle of this run so nobody waits on skipped systems
                        // (Complete still throws)
                        for (int i = 0; i < n; i++) Volatile.Write(ref _graph->Done[i], _generation);
                        _allDone.Set();
                    }
                    Monitor.PulseAll(_lock);
                }
                if (newlyReady > 1) KickHelpers(reserve: 1); // this thread takes one; helpers for the rest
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

        private void FreeGraph()
        {
            SystemGraph.Free(_allocator, _graph);
            _graph = null;
        }

        /// <summary>Frees the graph, the descriptions and every system's command buffer.</summary>
        public void Dispose()
        {
            if (_inRun)
            {
                try { Complete(); } catch (AggregateException) { }
            }
            FreeGraph();
            Mem.Free(_allocator, _descs, (long)_descCapacity * sizeof(SystemDesc));
            _descs = null;
            _descCapacity = 0;
            for (int i = 0; i < _buffers.Count; i++)
            {
                var b = _buffers[i];
                b.Dispose();
            }
            _buffers.Clear();
            _systems.Clear();
        }
    }
}
