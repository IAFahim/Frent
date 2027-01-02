using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Frent.Native
{
    /// <summary>
    /// A handle to an asynchronously scheduled job. Blittable: a pointer to a native job record plus the record's
    /// generation, so a handle that outlived its job (the record was recycled) reads as complete. <c>default</c> is complete.
    /// <see cref="IsCompleted"/> is job-callable (pointer code only); <see cref="Complete"/> runs on .NET threads: it runs
    /// the job (and any dependency nobody started yet) on the calling thread, or waits for the thread that runs it, and
    /// rethrows the job's exceptions (and those of finished dependencies nobody observed yet) in an
    /// <see cref="AggregateException"/>.
    /// </summary>
    public readonly unsafe struct JobHandle : IEquatable<JobHandle>
    {
        internal readonly JobRecord* _job;
        internal readonly int _generation;

        internal JobHandle(JobRecord* job, int generation)
        {
            _job = job;
            _generation = generation;
        }

        /// <summary>True when the job finished (or the handle is <c>default</c> or stale). Job-callable.</summary>
        public bool IsCompleted
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => _job == null || JobRecord.IsDone(_job, _generation);
        }

        /// <summary>
        /// Makes sure the job finished: claims and runs it (and its unstarted dependencies) on this thread when no thread
        /// started it yet, otherwise waits. Rethrows its exceptions once (later calls return normally). .NET only; may be
        /// called from inside another job.
        /// </summary>
        public void Complete()
        {
            if (_job == null) return;
            JobRunner.Complete(_job, _generation, fromPool: false);
#if FRENT_SAFETY
            SafetyRegistry.Release(this);
#endif
            List<Exception>? errors = JobErrors.Take(_job, _generation, null);
            if (errors != null) JobRunner.Throw(errors);
        }

        /// <summary>A handle that completes when both complete.</summary>
        public static JobHandle CombineDependencies(JobHandle a, JobHandle b)
        {
            JobHandle* h = stackalloc JobHandle[2];
            h[0] = a;
            h[1] = b;
            return Combine(h, 2);
        }

        /// <summary>A handle that completes when all three complete.</summary>
        public static JobHandle CombineDependencies(JobHandle a, JobHandle b, JobHandle c)
        {
            JobHandle* h = stackalloc JobHandle[3];
            h[0] = a;
            h[1] = b;
            h[2] = c;
            return Combine(h, 3);
        }

        /// <summary>A handle that completes when every handle in [<paramref name="handles"/>, +<paramref name="count"/>) completes.</summary>
        public static JobHandle CombineDependencies(JobHandle* handles, int count)
        {
            if (count <= 0) return default;
            const int StackMax = 64;
            JobHandle* onStack = stackalloc JobHandle[StackMax];
            JobHandle* copy = count <= StackMax ? onStack : (JobHandle*)RawMem.Alloc((long)count * sizeof(JobHandle));
            try
            {
                for (int i = 0; i < count; i++) copy[i] = handles[i];
                return Combine(copy, count);
            }
            finally
            {
                if (copy != onStack) RawMem.Free(copy);
            }
        }

        /// <summary>
        /// Combines <paramref name="handles"/> (a scratch copy: the runner filters it in place). With job safety the result
        /// is always a record of its own, so that completing it completes (releases) every input.
        /// </summary>
        private static JobHandle Combine(JobHandle* handles, int count)
        {
#if FRENT_SAFETY
            const int StackMax = 64;
            JobHandle* onStack = stackalloc JobHandle[StackMax];
            JobHandle* inputs = count <= StackMax ? onStack : (JobHandle*)RawMem.Alloc((long)count * sizeof(JobHandle));
            try
            {
                for (int i = 0; i < count; i++) inputs[i] = handles[i];
                JobHandle h = JobRunner.Combine(handles, count);
                bool own = h._job != null;
                for (int i = 0; i < count && own; i++) own = inputs[i] != h;
                if (!own) h = JobRunner.Glue(h);
                SafetyRegistry.Combine(h, inputs, count);
                return h;
            }
            finally
            {
                if (inputs != onStack) RawMem.Free(inputs);
            }
#else
            return JobRunner.Combine(handles, count);
#endif
        }

        /// <summary>A handle that completes when every handle in <paramref name="handles"/> completes (main-thread convenience).</summary>
        public static JobHandle CombineDependencies(ReadOnlySpan<JobHandle> handles)
        {
            fixed (JobHandle* p = handles) return CombineDependencies(p, handles.Length);
        }

        /// <summary>Completes every handle and rethrows all their exceptions together.</summary>
        public static void CompleteAll(JobHandle* handles, int count)
        {
            List<Exception>? errors = null;
            for (int i = 0; i < count; i++) errors = JobRunner.CompleteAndTake(handles[i], errors);
#if FRENT_SAFETY
            for (int i = 0; i < count; i++) SafetyRegistry.Release(handles[i]);
#endif
            if (errors != null) JobRunner.Throw(errors);
        }

        /// <summary>Completes every handle and rethrows all their exceptions together (main-thread convenience).</summary>
        public static void CompleteAll(ReadOnlySpan<JobHandle> handles)
        {
            fixed (JobHandle* p = handles) CompleteAll(p, handles.Length);
        }

        /// <inheritdoc/>
        public bool Equals(JobHandle other) => _job == other._job && _generation == other._generation;
        /// <inheritdoc/>
        public override bool Equals(object? obj) => obj is JobHandle h && Equals(h);
        /// <inheritdoc/>
        public override int GetHashCode() => ((nint)_job).GetHashCode() * 31 + _generation;
        /// <summary>Same record and generation.</summary>
        public static bool operator ==(JobHandle a, JobHandle b) => a.Equals(b);
        /// <summary>Different record or generation.</summary>
        public static bool operator !=(JobHandle a, JobHandle b) => !a.Equals(b);
        /// <inheritdoc/>
        public override string ToString() => _job == null ? "JobHandle(complete)" : $"JobHandle({(nint)_job:X}:{_generation}{(IsCompleted ? ", complete" : "")})";
    }

    /// <summary>
    /// Blittable description of the component types a job reads and writes: two sorted lists of up to
    /// <see cref="MaxTypes"/> type indices (declaring a write removes the read). The world's dependency tracker makes a job
    /// wait for the last writer of each type it reads and for the last writer and the readers of each type it writes.
    /// An empty set (<c>default</c>, <see cref="Everything"/>) means "touches everything": the job waits for every job in
    /// flight, every later job waits for it, and every structural change completes it first.
    /// </summary>
    public unsafe struct ComponentAccess : IEquatable<ComponentAccess>
    {
        /// <summary>Capacity of the read list and of the write list.</summary>
        public const int MaxTypes = 32;

        private fixed int _reads[MaxTypes];
        private fixed int _writes[MaxTypes];
        private int _readCount;
        private int _writeCount;

        /// <summary>Number of read-only types.</summary>
        public readonly int ReadCount => _readCount;
        /// <summary>Number of written types.</summary>
        public readonly int WriteCount => _writeCount;
        /// <summary>True when no type is declared: the job is treated as touching everything.</summary>
        public readonly bool IsEverything => _readCount == 0 && _writeCount == 0;
        /// <summary>Type index of the i-th read-only type (ascending).</summary>
        public readonly int GetRead(int i) => _reads[i];
        /// <summary>Type index of the i-th written type (ascending).</summary>
        public readonly int GetWrite(int i) => _writes[i];

        /// <summary>The empty set: touches everything.</summary>
        public static ComponentAccess Everything => default;

        /// <summary>Reads <paramref name="type"/>.</summary>
        public static ComponentAccess Read(ComponentType type) { var a = default(ComponentAccess); a.AddRead(type); return a; }
        /// <summary>Writes <paramref name="type"/>.</summary>
        public static ComponentAccess Write(ComponentType type) { var a = default(ComponentAccess); a.AddWrite(type); return a; }
        /// <summary>Reads <typeparamref name="T"/> (main thread: reads <see cref="ComponentType{T}"/>).</summary>
        public static ComponentAccess Read<T>() where T : unmanaged => Read(ComponentType<T>.Value);
        /// <summary>Writes <typeparamref name="T"/> (main thread: reads <see cref="ComponentType{T}"/>).</summary>
        public static ComponentAccess Write<T>() where T : unmanaged => Write(ComponentType<T>.Value);

        /// <summary>
        /// Reads every type the query looks at: its All, Any, WithDisabled and WithPresent types, plus its enableable None
        /// types (it reads their enable bits) unless the query ignores the enabled state. The same set as
        /// <see cref="SystemDesc.ReadQuery"/>.
        /// </summary>
        public static ComponentAccess FromQuery(in QueryDesc query) { var a = default(ComponentAccess); a.AddQuery(query); return a; }

        /// <summary>
        /// What a chunk job over the query may do when it declares nothing: it writes every All and Any type and reads the
        /// other types the query looks at. <see cref="Everything"/> when they are more than <see cref="MaxTypes"/>.
        /// </summary>
        public static ComponentAccess FromChunkJob(in QueryDesc query)
        {
            var a = default(ComponentAccess);
            if (query.AllCount + query.AnyCount + query.DisabledCount + query.PresentCount + query.NoneCount > MaxTypes) return a;
            for (int i = 0; i < query.AllCount; i++) a.AddWriteIndex(query.GetAll(i));
            for (int i = 0; i < query.AnyCount; i++) a.AddWriteIndex(query.GetAny(i));
            a.AddQuery(query);
            return a;
        }

        /// <summary>The access a system declares is what each of its jobs may touch.</summary>
        public static implicit operator ComponentAccess(in SystemDesc system) => FromSystem(system);

        /// <summary>The reads and writes of a system description (an exclusive system touches everything).</summary>
        public static ComponentAccess FromSystem(in SystemDesc system)
        {
            var a = default(ComponentAccess);
            if (system.IsExclusive) return a;
            for (int i = 0; i < system.ReadCount; i++) a.AddReadIndex(system.GetRead(i));
            for (int i = 0; i < system.WriteCount; i++) a.AddWriteIndex(system.GetWrite(i));
            return a;
        }

        /// <summary>A copy that also reads <paramref name="type"/>.</summary>
        public readonly ComponentAccess AndRead(ComponentType type) { var a = this; a.AddRead(type); return a; }
        /// <summary>A copy that also writes <paramref name="type"/>.</summary>
        public readonly ComponentAccess AndWrite(ComponentType type) { var a = this; a.AddWrite(type); return a; }
        /// <summary>A copy that also reads <typeparamref name="T"/>.</summary>
        public readonly ComponentAccess AndRead<T>() where T : unmanaged => AndRead(ComponentType<T>.Value);
        /// <summary>A copy that also writes <typeparamref name="T"/>.</summary>
        public readonly ComponentAccess AndWrite<T>() where T : unmanaged => AndWrite(ComponentType<T>.Value);
        /// <summary>A copy that also reads the query's types (see <see cref="FromQuery"/>).</summary>
        public readonly ComponentAccess AndQuery(in QueryDesc query) { var a = this; a.AddQuery(query); return a; }

        /// <summary>Union (a type written by either side is written).</summary>
        public static ComponentAccess operator |(in ComponentAccess a, in ComponentAccess b)
        {
            var r = a;
            for (int i = 0; i < b._readCount; i++) r.AddReadIndex(b._reads[i]);
            for (int i = 0; i < b._writeCount; i++) r.AddWriteIndex(b._writes[i]);
            return r;
        }

        /// <summary>Adds a read-only type (no-op when already written).</summary>
        public void AddRead(ComponentType type) => AddReadIndex(type.TypeIndex);
        /// <summary>Adds a written type (moves it out of the read list).</summary>
        public void AddWrite(ComponentType type) => AddWriteIndex(type.TypeIndex);

        /// <summary>Adds the query's types as reads (see <see cref="FromQuery"/>; types already written stay written).</summary>
        public void AddQuery(in QueryDesc query)
        {
            for (int i = 0; i < query.AllCount; i++) AddReadIndex(query.GetAll(i));
            for (int i = 0; i < query.AnyCount; i++) AddReadIndex(query.GetAny(i));
            for (int i = 0; i < query.DisabledCount; i++) AddReadIndex(query.GetDisabled(i));
            for (int i = 0; i < query.PresentCount; i++) AddReadIndex(query.GetPresent(i));
            if ((query.Options & QueryOptions.IgnoreEnabledState) == 0)
                for (int i = 0; i < query.NoneCount; i++)
                    if ((TypeRegistry.GetInfo(query.GetNone(i)) & ComponentType.FlagEnableable) != 0) AddReadIndex(query.GetNone(i));
        }

        /// <summary>True when the type is in the read list.</summary>
        public readonly bool Reads(ComponentType type) { fixed (int* r = _reads) return IndexOf(r, _readCount, type.TypeIndex) >= 0; }
        /// <summary>True when the type is in the write list.</summary>
        public readonly bool Writes(ComponentType type) { fixed (int* w = _writes) return IndexOf(w, _writeCount, type.TypeIndex) >= 0; }

        /// <summary>True when two jobs with these sets must not run at the same time. Pointer code only.</summary>
        public readonly bool ConflictsWith(in ComponentAccess other)
        {
            if (IsEverything || other.IsEverything) return true;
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

        /// <summary>True when type index <paramref name="t"/> is in the read list. Pointer code only.</summary>
        internal readonly bool ReadsIndex(int t) { fixed (int* r = _reads) return IndexOf(r, _readCount, t) >= 0; }
        /// <summary>True when type index <paramref name="t"/> is in the write list. Pointer code only.</summary>
        internal readonly bool WritesIndex(int t) { fixed (int* w = _writes) return IndexOf(w, _writeCount, t) >= 0; }
        internal void AddReadIndexInternal(int t) => AddReadIndex(t);
        internal void AddWriteIndexInternal(int t) => AddWriteIndex(t);

        internal readonly int MaxTypeIndex()
        {
            int m = 0;
            if (_readCount > 0) m = _reads[_readCount - 1];
            if (_writeCount > 0 && _writes[_writeCount - 1] > m) m = _writes[_writeCount - 1];
            return m;
        }

        private void AddReadIndex(int t)
        {
            if (t <= 0) throw new ArgumentException("Invalid component type.");
            fixed (int* w = _writes) if (IndexOf(w, _writeCount, t) >= 0) return;
            fixed (int* r = _reads) _readCount = Insert(r, _readCount, t);
        }

        private void AddWriteIndex(int t)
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
            if (count == MaxTypes) throw new InvalidOperationException("ComponentAccess: too many component types (32).");
            for (int k = count; k > i; k--) list[k] = list[k - 1];
            list[i] = t;
            return count + 1;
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

        /// <inheritdoc/>
        public readonly bool Equals(ComponentAccess other)
        {
            if (_readCount != other._readCount || _writeCount != other._writeCount) return false;
            for (int i = 0; i < _readCount; i++) if (_reads[i] != other._reads[i]) return false;
            for (int i = 0; i < _writeCount; i++) if (_writes[i] != other._writes[i]) return false;
            return true;
        }

        /// <inheritdoc/>
        public override readonly bool Equals(object? obj) => obj is ComponentAccess a && Equals(a);

        /// <inheritdoc/>
        public override readonly int GetHashCode()
        {
            int h = _readCount * 31 + _writeCount;
            for (int i = 0; i < _readCount; i++) h = h * 31 + _reads[i];
            for (int i = 0; i < _writeCount; i++) h = h * 37 + _writes[i];
            return h;
        }
    }

    public static partial class NativeJobs
    {
        /// <summary>
        /// Schedules <paramref name="job"/> over [0, <paramref name="count"/>) to run asynchronously after
        /// <paramref name="dependsOn"/>, fanned out over thread-pool threads like
        /// <see cref="ParallelFor{TJob}(ref TJob, int, in ScheduleOptions)"/>. No world tracks it: complete it before any
        /// structural change of a world it touches (or use <see cref="NativeWorld.ScheduleParallelFor{TJob}(TJob, int, in ComponentAccess, JobHandle)"/>).
        /// </summary>
        public static JobHandle Schedule<TJob>(TJob job, int count, JobHandle dependsOn = default) where TJob : struct, IParallelForJob
            => Schedule(job, count, dependsOn, default);

        /// <summary><see cref="Schedule{TJob}(TJob, int, JobHandle)"/> with explicit split options.</summary>
        public static unsafe JobHandle Schedule<TJob>(TJob job, int count, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IParallelForJob
            => ScheduleWithInitialGrowth(job, count, dependsOn, options, InitialPoolGrowth.Default);

        internal static unsafe JobHandle ScheduleWithInitialGrowth<TJob>(TJob job, int count, JobHandle dependsOn, in ScheduleOptions options, InitialPoolGrowth growth)
            where TJob : struct, IParallelForJob
        {
#if FRENT_SAFETY
            SafetyScan scan = default;
            SafetyRegistry.BeforeSchedule(ref job, true, null, default, dependsOn, SafetyName<TJob>.Id, &scan);
            JobHandle h = JobRunner.ScheduleDetached(PrepareParallelFor(job, count, options, growth), dependsOn);
            SafetyRegistry.AfterSchedule(h, null, default, null, dependsOn, SafetyName<TJob>.Id, &scan);
            return h;
#else
            return JobRunner.ScheduleDetached(PrepareParallelFor(job, count, options, growth), dependsOn);
#endif
        }

        internal static JobItem? PrepareParallelFor<TJob>(TJob job, int count, in ScheduleOptions options) where TJob : struct, IParallelForJob
            => PrepareParallelFor(job, count, options, InitialPoolGrowth.Default);

        private static JobItem? PrepareParallelFor<TJob>(TJob job, int count, in ScheduleOptions options, InitialPoolGrowth growth)
            where TJob : struct, IParallelForJob
        {
            if (count <= 0) return null;
            var item = JobItem<ParallelForBody<TJob>>.Rent(growth);
            int workers = options.Plan(count, count, out int batch);
            item.Body = new ParallelForBody<TJob> { Job = job };
            item.Total = count;
            item.Batch = batch;
            item.Helpers = workers - 1;
            return item;
        }
    }

    public unsafe partial struct NativeWorld
    {
        /// <summary>
        /// Completes every job scheduled on this world and rethrows, in one <see cref="AggregateException"/>, every exception
        /// those jobs threw that no <see cref="JobHandle.Complete"/> observed yet. Main thread.
        /// </summary>
        public readonly void CompleteAllJobs() => JobSync.CompleteAll(_data);

        /// <summary>
        /// Completes the jobs that conflict with <paramref name="access"/>: the writers of its read types, the writers and
        /// readers of its written types, and jobs with an empty access set (an empty <paramref name="access"/> completes
        /// everything). Use it before touching components from the main thread. Rethrows their exceptions.
        /// </summary>
        public readonly void CompleteJobs(in ComponentAccess access) => JobSync.CompleteConflicting(_data, access);

        /// <summary>Number of jobs scheduled on this world that have not finished yet (without the host engine's, see <see cref="HostJobSystem"/>).</summary>
        public readonly int JobsInFlight => _data->Jobs == null ? 0 : System.Threading.Volatile.Read(ref _data->Jobs->InFlight) - _data->HostJobs;

        /// <summary>
        /// Schedules an <see cref="IParallelForJob"/> over [0, <paramref name="count"/>) that the world's dependency tracker
        /// knows about: it runs after <paramref name="dependsOn"/> and after the jobs <paramref name="access"/> conflicts with,
        /// and structural changes that touch its types complete it first.
        /// </summary>
        public readonly JobHandle ScheduleParallelFor<TJob>(TJob job, int count, in ComponentAccess access, JobHandle dependsOn = default)
            where TJob : struct, IParallelForJob
            => ScheduleParallelFor(job, count, access, dependsOn, default);

        /// <summary><see cref="ScheduleParallelFor{TJob}(TJob, int, in ComponentAccess, JobHandle)"/> with explicit split options.</summary>
        public readonly JobHandle ScheduleParallelFor<TJob>(TJob job, int count, in ComponentAccess access, JobHandle dependsOn, in ScheduleOptions options)
            where TJob : struct, IParallelForJob
        {
#if FRENT_SAFETY
            SafetyScan scan = default;
            SafetyRegistry.BeforeSchedule(ref job, true, _data, access, dependsOn, SafetyName<TJob>.Id, &scan);
            JobHandle h = JobSync.Schedule(_data, NativeJobs.PrepareParallelFor(job, count, options), access, null, dependsOn);
            SafetyRegistry.AfterSchedule(h, _data, access, null, dependsOn, SafetyName<TJob>.Id, &scan);
            return h;
#else
            return JobSync.Schedule(_data, NativeJobs.PrepareParallelFor(job, count, options), access, null, dependsOn);
#endif
        }
    }

    public unsafe partial struct NativeQuery
    {
        /// <summary>
        /// Schedules <paramref name="job"/> over the query's chunks to run asynchronously, fanned out over thread-pool
        /// threads like <see cref="ScheduleParallel{TJob}(TJob, in ScheduleOptions)"/>, and returns at once. The chunk list
        /// is copied now (chunk indices refer to that copy). The job runs after <paramref name="dependsOn"/> and after the
        /// jobs that <paramref name="access"/> conflicts with (the world tracks it: last writer of each read type, last
        /// writer and readers of each written type). Structural changes complete it first when they touch its types or its
        /// query's types. An empty <paramref name="access"/> touches everything. .NET threads; thread-safe against other
        /// schedules (not against structural changes).
        /// </summary>
        public readonly JobHandle Schedule<TJob>(TJob job, in ComponentAccess access, JobHandle dependsOn = default) where TJob : struct, IChunkJob
            => Schedule(job, access, dependsOn, default);

        /// <summary><see cref="Schedule{TJob}(TJob, in ComponentAccess, JobHandle)"/> with explicit split options.</summary>
        public readonly JobHandle Schedule<TJob>(TJob job, in ComponentAccess access, JobHandle dependsOn, in ScheduleOptions options) where TJob : struct, IChunkJob
        {
#if FRENT_SAFETY
            SafetyScan scan = default;
            SafetyRegistry.BeforeSchedule(ref job, true, _world, access, dependsOn, SafetyName<TJob>.Id, &scan);
#endif
            var item = JobItem<ChunkJobBody<TJob>>.Rent();
            int count = Snapshot(item, withStarts: false, out ChunkHeader** chunks, out _, out long entities);
            JobItem? used = null;
            if (count > 0)
            {
                int workers = options.Plan(entities, count, out int batch);
                item.Body = new ChunkJobBody<TJob> { Job = job, Chunks = chunks, Query = _query };
#if FRENT_SAFETY
                item.Body.SafetyAccess = item.SafetyAccess(access);
#endif
                item.Total = count;
                item.Batch = batch;
                item.Helpers = workers - 1;
                used = item;
            }
            else item.Release();
#if FRENT_SAFETY
            JobHandle h = JobSync.Schedule(_world, used, access, _query, dependsOn);
            SafetyRegistry.AfterSchedule(h, _world, access, _query, dependsOn, SafetyName<TJob>.Id, &scan);
            return h;
#else
            return JobSync.Schedule(_world, used, access, _query, dependsOn);
#endif
        }

        /// <summary>
        /// Copies the matching chunks (and, with <paramref name="withStarts"/>, the prefix sums of their entity counts) into
        /// the item's buffer. Reads the query's match list (refreshing it only when archetypes were added), never its flat
        /// chunk cache, so concurrent schedules on a refreshed query only read shared data.
        /// </summary>
        internal readonly int Snapshot(JobItem item, bool withStarts, out ChunkHeader** chunks, out int* starts, out long entities)
        {
            WorldOps.UpdateMatches(_world, _query);
            QueryData* q = _query;
            int count = 0;
            entities = 0;
            for (int i = 0; i < q->MatchCount; i++)
            {
                count += q->Matches[i]->ChunkCount;
                entities += q->Matches[i]->EntityCount;
            }
            if (withStarts && entities > int.MaxValue) throw new InvalidOperationException("Too many entities for one parallel range.");
            long bytes = (long)count * sizeof(void*) + (withStarts ? (long)(count + 1) * sizeof(int) : 0);
            var buf = (byte*)item.EnsureBuffer(bytes < 16 ? 16 : bytes);
            chunks = (ChunkHeader**)buf;
            starts = withStarts ? (int*)(buf + (long)count * sizeof(void*)) : null;
            int k = 0;
            int total = 0;
            for (int i = 0; i < q->MatchCount; i++)
            {
                ArchetypeData* a = q->Matches[i];
                for (int c = 0; c < a->ChunkCount; c++)
                {
                    ChunkHeader* ch = a->Chunks[c];
                    chunks[k] = ch;
                    if (starts != null) starts[k] = total;
                    total += ch->Count;
                    k++;
                }
            }
            if (starts != null) starts[k] = total;
            return k;
        }

        /// <summary>Shared tail of the generated ScheduleForEach overloads.</summary>
        internal readonly JobHandle ScheduleRange<TBody>(JobItem<TBody> item, ref EntitySpace space, in ComponentAccess access, JobHandle dependsOn, in ScheduleOptions options)
            where TBody : struct, IRangeBody
        {
#if FRENT_SAFETY
            SafetyScan scan = default;
            try
            {
                SafetyRegistry.BeforeSchedule(ref item.Body, true, _world, access, dependsOn, SafetyName<TBody>.Id, &scan);
            }
            catch
            {
                item.Release();
                throw;
            }
#endif
            int count = Snapshot(item, withStarts: true, out ChunkHeader** chunks, out int* starts, out long entities);
            JobItem? used = null;
            if (count > 0 && entities > 0)
            {
                space = new EntitySpace { Chunks = chunks, Starts = starts, ChunkCount = count };
                int workers = options.Plan(entities, (int)entities, out int batch);
                if (workers > 1 && batch < 64) batch = 64;
                item.Total = (int)entities;
                item.Batch = batch;
                item.Helpers = workers - 1;
                used = item;
            }
            else item.Release();
#if FRENT_SAFETY
            JobHandle h = JobSync.Schedule(_world, used, access, _query, dependsOn);
            SafetyRegistry.AfterSchedule(h, _world, access, _query, dependsOn, SafetyName<TBody>.Id, &scan);
            return h;
#else
            return JobSync.Schedule(_world, used, access, _query, dependsOn);
#endif
        }
    }
}
