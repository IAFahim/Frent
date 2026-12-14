using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Frent.Native
{
    /// <summary>Identifies a system inside one <see cref="SystemScheduler"/> (its registration index).</summary>
    public readonly struct SystemId : IEquatable<SystemId>
    {
        /// <summary>Registration index (0-based).</summary>
        public readonly int Index;

        internal SystemId(int index) => Index = index;

        /// <inheritdoc/>
        public bool Equals(SystemId other) => Index == other.Index;
        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is SystemId s && Equals(s);
        /// <inheritdoc/>
        public override int GetHashCode() => Index;
        /// <inheritdoc/>
        public override string ToString() => $"System({Index})";
    }

    /// <summary>
    /// Blittable description of what a system touches: the component types it reads and writes, whether it must run alone
    /// (structural changes, or anything else outside the declared sets), and systems it must run after. Two systems
    /// conflict when either is exclusive, or one writes a type the other reads or writes; the scheduler orders conflicting
    /// systems by registration order and lets the others run at the same time.
    /// </summary>
    public unsafe struct SystemDesc
    {
        /// <summary>Capacity of the read list and of the write list.</summary>
        public const int MaxTypes = 32;

        /// <summary>Capacity of the explicit run-after list.</summary>
        public const int MaxAfter = 8;

        private fixed int _reads[MaxTypes];
        private fixed int _writes[MaxTypes];
        private fixed int _after[MaxAfter];
        private int _readCount;
        private int _writeCount;
        private int _afterCount;
        private int _exclusive;

        /// <summary>Number of read-only types.</summary>
        public readonly int ReadCount => _readCount;
        /// <summary>Number of written types.</summary>
        public readonly int WriteCount => _writeCount;
        /// <summary>Number of explicit predecessors.</summary>
        public readonly int AfterCount => _afterCount;
        /// <summary>True when the system conflicts with every other system.</summary>
        public readonly bool IsExclusive => _exclusive != 0;

        /// <summary>Type index of the i-th read-only type (ascending).</summary>
        public readonly int GetRead(int i) => _reads[i];
        /// <summary>Type index of the i-th written type (ascending).</summary>
        public readonly int GetWrite(int i) => _writes[i];
        /// <summary>The i-th explicit predecessor.</summary>
        public readonly SystemId GetAfter(int i) => new SystemId(_after[i]);

        /// <summary>
        /// A description that reads every type the query requires or filters on (All and Any lists). Upgrade the types the
        /// system changes with <see cref="Write(ComponentType)"/>. None types only filter archetypes, which only structural
        /// changes affect, and structural changes need <see cref="Exclusive"/> anyway.
        /// </summary>
        public static SystemDesc FromQuery(in QueryDesc query)
        {
            var d = default(SystemDesc);
            d.ReadQuery(query);
            return d;
        }

        /// <summary>
        /// Adds the query's All, Any, WithDisabled, WithPresent and change-filter types as reads, plus its None types that
        /// are enableable (the query reads their enable bits). Types already written stay written. Main thread.
        /// </summary>
        public SystemDesc ReadQuery(in QueryDesc query)
        {
            for (int i = 0; i < query.AllCount; i++) AddRead(query.GetAll(i));
            for (int i = 0; i < query.AnyCount; i++) AddRead(query.GetAny(i));
            for (int i = 0; i < query.DisabledCount; i++) AddRead(query.GetDisabled(i));
            for (int i = 0; i < query.PresentCount; i++) AddRead(query.GetPresent(i));
            for (int i = 0; i < query.ChangeFilterCount; i++) AddRead(query.GetChangeFilter(i));
            if ((query.Options & QueryOptions.IgnoreEnabledState) == 0)
                for (int i = 0; i < query.NoneCount; i++)
                    if ((TypeRegistry.GetInfo(query.GetNone(i)) & ComponentType.FlagEnableable) != 0) AddRead(query.GetNone(i));
            return this;
        }

        /// <summary>Declares a read-only type (no-op when already written). Returns the updated copy for chaining.</summary>
        public SystemDesc Read(ComponentType type)
        {
            AddRead(type.TypeIndex);
            return this;
        }

        /// <summary>Declares a written type (moves it out of the read list). Returns the updated copy for chaining.</summary>
        public SystemDesc Write(ComponentType type)
        {
            AddWrite(type.TypeIndex);
            return this;
        }

        /// <summary>Declares a read-only type (main thread: reads <see cref="ComponentType{T}"/>).</summary>
        public SystemDesc Read<T>() where T : unmanaged => Read(ComponentType<T>.Value);

        /// <summary>Declares a written type (main thread: reads <see cref="ComponentType{T}"/>).</summary>
        public SystemDesc Write<T>() where T : unmanaged => Write(ComponentType<T>.Value);

        /// <summary>Makes the system run alone: every other system finishes before it starts or starts after it ends.</summary>
        public SystemDesc Exclusive()
        {
            _exclusive = 1;
            return this;
        }

        /// <summary>Makes the system run after <paramref name="system"/> (which must be registered earlier).</summary>
        public SystemDesc After(SystemId system)
        {
            if (system.Index < 0) throw new ArgumentException("Invalid system id.");
            for (int i = 0; i < _afterCount; i++) if (_after[i] == system.Index) return this;
            if (_afterCount == MaxAfter) throw new InvalidOperationException("SystemDesc: too many After entries (8).");
            _after[_afterCount++] = system.Index;
            return this;
        }

        private void AddRead(int t)
        {
            if (t <= 0) throw new ArgumentException("Invalid component type.");
            fixed (int* w = _writes) if (IndexOf(w, _writeCount, t) >= 0) return;
            fixed (int* r = _reads) _readCount = Insert(r, _readCount, t);
        }

        private void AddWrite(int t)
        {
            if (t <= 0) throw new ArgumentException("Invalid component type.");
            fixed (int* r = _reads)
            {
                int at = IndexOf(r, _readCount, t);
                if (at >= 0)
                {
                    for (int i = at; i < _readCount - 1; i++) r[i] = r[i + 1];
                    _readCount--;
                }
            }
            fixed (int* w = _writes) _writeCount = Insert(w, _writeCount, t);
        }

        private static int IndexOf(int* list, int count, int t)
        {
            for (int i = 0; i < count; i++) if (list[i] == t) return i;
            return -1;
        }

        private static int Insert(int* list, int count, int t)
        {
            int i = 0;
            while (i < count && list[i] < t) i++;
            if (i < count && list[i] == t) return count;
            if (count == MaxTypes) throw new InvalidOperationException("SystemDesc: too many component types (32).");
            for (int k = count; k > i; k--) list[k] = list[k - 1];
            list[i] = t;
            return count + 1;
        }

        /// <summary>True when the two systems may not run at the same time. Pointer and integer code only.</summary>
        public readonly bool ConflictsWith(in SystemDesc other)
        {
            if (_exclusive != 0 || other._exclusive != 0) return true;
            fixed (int* aw = _writes)
            fixed (int* ar = _reads)
            fixed (int* bw = other._writes)
            fixed (int* br = other._reads)
            {
                return Intersects(aw, _writeCount, bw, other._writeCount)
                    || Intersects(aw, _writeCount, br, other._readCount)
                    || Intersects(ar, _readCount, bw, other._writeCount);
            }
        }

        /// <summary>True when this system must run after <paramref name="earlier"/> because of an explicit After.</summary>
        internal readonly bool RunsAfter(int earlier)
        {
            for (int i = 0; i < _afterCount; i++) if (_after[i] == earlier) return true;
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool Intersects(int* a, int na, int* b, int nb)
        {
            int i = 0, j = 0;
            while (i < na && j < nb)
            {
                if (a[i] == b[j]) return true;
                if (a[i] < b[j]) i++;
                else j++;
            }
            return false;
        }
    }

    /// <summary>
    /// Waits on a set of systems of one <see cref="SystemScheduler"/> run. Blittable: it holds pointers to native completion
    /// counters, so a job can poll <see cref="IsCompleted"/>. <c>default</c> is always complete.
    /// </summary>
    public readonly unsafe struct DependencyHandle
    {
        private readonly int* _done;     // per system: the run generation that last completed it
        private readonly int* _systems;  // the systems this handle waits on
        private readonly int _count;
        private readonly int _generation;

        internal DependencyHandle(int* done, int* systems, int count, int generation)
        {
            _done = done;
            _systems = systems;
            _count = count;
            _generation = generation;
        }

        /// <summary>Number of systems this handle waits on.</summary>
        public int Count => _count;

        /// <summary>True once every system of the handle finished in this run (or a later one). Job-callable.</summary>
        public bool IsCompleted
        {
            get
            {
                for (int i = 0; i < _count; i++)
                    if ((int)(Volatile.Read(ref _done[_systems[i]]) - _generation) < 0) return false;
                return true;
            }
        }

        /// <summary>Blocks the calling thread until <see cref="IsCompleted"/> (spins, then yields). .NET only.</summary>
        public void Complete()
        {
            if (IsCompleted) return;
            var spin = new SpinWait();
            while (!IsCompleted) spin.SpinOnce();
        }
    }

    /// <summary>What a running system gets: the world, its own command buffer and the handle of its dependencies.</summary>
    public unsafe struct SystemContext
    {
        /// <summary>The world the scheduler runs on.</summary>
        public NativeWorld World;

        /// <summary>This system.</summary>
        public SystemId System;

        /// <summary>The systems this one depends on. Complete when <see cref="ISystem.Update"/> starts.</summary>
        public DependencyHandle Dependency;

        /// <summary>
        /// This system's command buffer. Record directly from the system's own thread, or through
        /// <see cref="EntityCommandBuffer.AsParallelWriter"/> from its jobs. Played back after the run, in system order.
        /// </summary>
        public EntityCommandBuffer CommandBuffer;

        /// <summary>Options the system should pass to its own parallel calls (the scheduler's thread limit).</summary>
        public ScheduleOptions Options;

        /// <summary>
        /// The world's <see cref="NativeWorld.GlobalVersion"/> when this system last finished (0 before its first run). Pass it
        /// to <see cref="NativeQuery.WithChangeVersion"/> to see only chunks written since then, by other systems, the main
        /// thread or command buffer playback; the system's own writes of its previous run are not reported again. The
        /// scheduler advances the version after every system, so later writes always carry a newer version than this.
        /// </summary>
        public uint LastSystemVersion;

        internal SystemExtra* _extra;

        /// <summary>
        /// This system's buffer for a playback point of a <see cref="SystemPipeline"/>: the commands play back when the
        /// pipeline reaches the point (the next time it does, so a point sorted before this system plays them in the next
        /// update). Each system has its own buffer per point, so systems running at the same time never share one; the point
        /// plays the buffers in system order. Pointer code only after the first call per point (which allocates the buffer).
        /// </summary>
        public readonly EntityCommandBuffer GetCommandBuffer(PlaybackPoint point)
        {
            SystemExtra* x = _extra;
            if (x == null || (uint)point.Index >= (uint)x->PointCount) ThrowNoPoint();
            EcbData* d = x->Points[point.Index];
            if (d == null) x->Points[point.Index] = d = EcbOps.Create(x->Allocator);
            return new EntityCommandBuffer(d);
        }

        /// <summary>
        /// Registers a job that writes into this system's command buffers (its own or a playback point's). The scheduler
        /// completes it before it plays those buffers back. Combine several jobs, or call this once per job.
        /// </summary>
        public readonly void AddJobHandleForProducer(JobHandle job)
        {
            SystemExtra* x = _extra;
            if (x == null) ThrowNoPoint();
            x->Producer = x->Producer.Equals(default(JobHandle)) ? job : JobHandle.CombineDependencies(x->Producer, job);
        }

        private static void ThrowNoPoint()
            => throw new InvalidOperationException("Frent.Native: this playback point is not part of the system's pipeline.");
    }

    /// <summary>Per-system native state the scheduler keeps beside the description (playback point buffers, producer jobs).</summary>
    internal unsafe struct SystemExtra
    {
        public EcbData** Points;      // [PointCount] lazily created buffers, one per playback point
        public int PointCount;
        public NativeAllocator Allocator;
        public JobHandle Producer;    // jobs writing into this system's buffers since it last started
        public EcbData* Own;          // the system's own buffer when a pipeline keeps it (null: the scheduler owns one)
    }

    /// <summary>A system: a struct functor the scheduler calls once per run. State in the struct persists between runs.</summary>
    public interface ISystem
    {
        /// <summary>Runs the system. Touch only the components declared in its <see cref="SystemDesc"/>.</summary>
        void Update(ref SystemContext context);
    }
}
