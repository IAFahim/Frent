using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Frent.Native
{
    /// <summary>Per component type: the last job that writes it and the jobs that read it since that write.</summary>
    internal unsafe struct JobTypeState
    {
        public const int MaxReaders = 8;

        public JobRecord* Writer;
        public int WriterGen;
        public int ReaderCount;
        public fixed long ReaderPtr[MaxReaders];
        public fixed int ReaderGen[MaxReaders];
    }

    /// <summary>A job of the world that may still run, with every component type it touches (for structural sync).</summary>
    internal unsafe struct JobInFlightEntry
    {
        public const int MaxTypes = 58;

        public JobRecord* Job;
        public int Gen;
        public int All;               // 1 = touches every archetype (empty access, or a query that requires no type)
        public int Count;
        public fixed int Types[MaxTypes];
    }

    /// <summary>A table the main thread replaced while jobs ran (they may still read the old copy).</summary>
    internal unsafe struct RetiredBlock
    {
        public void* Ptr;
        public long Bytes;
        public int Align;
    }

    /// <summary>
    /// The per-world dependency tracker, in the world's native memory, created by the first scheduled job.
    /// Registration (any thread) takes <see cref="Lock"/>; the safe-type cache is main-thread only.
    /// </summary>
    internal unsafe struct JobTracker
    {
        public int InFlight;          // world jobs scheduled and not finished (decremented by the finishing thread), plus WorldData.HostJobs
        public int Lock;              // native spin lock over everything below except the safe-type cache
        public long RegisterEpoch;    // bumped by every registration
        public WorldData* World;

        public JobTypeState* Types;   // by type index
        public int TypeCapacity;
        public JobRecord* LastAll;    // last job with an empty access set (touches everything)
        public int LastAllGen;

        public JobInFlightEntry* Entries;
        public int EntryCount;
        public int EntryCapacity;

        public RetiredBlock* Retired;
        public int RetiredCount;
        public int RetiredCapacity;

        // main thread: types that no job in flight touches, valid while SafeEpoch == RegisterEpoch
        public ulong* SafeTypes;
        public int SafeWords;
        public long SafeEpoch;

        public int HostSeen;          // main thread: 1 once a host ever announced a job (it hears about the dispose)
    }

    /// <summary>Dependency tracking and selective structural-change synchronisation for one world's jobs.</summary>
    internal static unsafe class JobSync
    {
        // ------------------------------------------------------------------ tracker lifetime

        /// <summary>
        /// True when a main-thread write must go through the sync calls below: jobs of the world are in flight, or (job
        /// safety) uncompleted jobs are registered or a system's accesses are being recorded on this thread.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Pending(WorldData* w)
        {
#if FRENT_SAFETY
            return (w->Jobs != null && w->Jobs->InFlight != 0) || (w->Safety != null && w->Safety->Nodes != 0) || SystemAccessRecorder.Current != null;
#else
            return w->Jobs != null && w->Jobs->InFlight != 0;
#endif
        }

        public static JobTracker* GetOrCreate(WorldData* w)
        {
            JobTracker* t = (JobTracker*)Volatile.Read(ref *(IntPtr*)&w->Jobs);
            if (t != null) return t;
            var created = (JobTracker*)Mem.AllocZeroed(w->Allocator, sizeof(JobTracker), 64);
            created->World = w;
            created->SafeEpoch = -1;
            IntPtr prev = Interlocked.CompareExchange(ref *(IntPtr*)&w->Jobs, (IntPtr)created, IntPtr.Zero);
            if (prev != IntPtr.Zero)
            {
                Mem.Free(w->Allocator, created, sizeof(JobTracker), 64);
                return (JobTracker*)prev;
            }
            return created;
        }

        /// <summary>World dispose: waits for every job of the world, drops their unobserved errors, frees the tracker.</summary>
        public static void DisposeWorld(WorldData* w)
        {
            JobTracker* t = w->Jobs;
            if (t == null) return;
            if (t->HostSeen != 0)
            {
                if (w->HostJobs != 0) HostSync.CompleteAll(w); // throws, with the world untouched, when the host cannot complete them here
                HostJobSystem.Current?.WorldDisposing(new NativeWorld(w));
            }
            WaitAll(t);
            JobErrors.TakeByWorld(w, null);
            NativeAllocator a = w->Allocator;
            FreeRetired(t, force: true);
            Mem.Free(a, t->Retired, (long)t->RetiredCapacity * sizeof(RetiredBlock));
            Mem.Free(a, t->Types, (long)t->TypeCapacity * sizeof(JobTypeState));
            Mem.Free(a, t->Entries, (long)t->EntryCapacity * sizeof(JobInFlightEntry));
            Mem.Free(a, t->SafeTypes, (long)t->SafeWords * sizeof(ulong));
            Mem.Free(a, t, sizeof(JobTracker), 64);
            w->Jobs = null;
        }

        // ------------------------------------------------------------------ scheduling

        /// <summary>
        /// Registers a new job of world <paramref name="w"/> with the tracker and starts it. Its dependencies are
        /// <paramref name="dependsOn"/> plus the automatic ones from <paramref name="access"/>: the writers of its read types,
        /// the writer and readers of its written types, and the last job with an empty access set; an empty access set
        /// depends on every job in flight. <paramref name="query"/> (nullable) adds the types the query looks at (All, Any,
        /// WithDisabled, WithPresent and the enableable types whose enable bits it filters on) to the set used for
        /// structural and enable-bit sync. <paramref name="item"/> = null for a job without a body.
        /// </summary>
        public static JobHandle Schedule(WorldData* w, JobItem? item, in ComponentAccess access, QueryData* query, JobHandle dependsOn)
        {
            JobTracker* t = GetOrCreate(w);
            if (w->HostJobs != 0) HostSync.BeforeOwnJob(w, access, query);
            bool everything = access.IsEverything;
            int maxType = access.MaxTypeIndex();
            JobHandle h;
            NativeSpinLock.Enter(ref t->Lock);
            try
            {
                if (t->InFlight == 0 && t->RetiredCount > 0) FreeRetired(t, force: false);
                if (maxType >= t->TypeCapacity) GrowTypes(t, maxType + 1);

                int cap = everything ? t->EntryCount + 2 : 2 + access.ReadCount + access.WriteCount * (1 + JobTypeState.MaxReaders);
                const int StackDeps = 128;
                JobHandle* onStack = stackalloc JobHandle[StackDeps];
                JobHandle* deps = cap <= StackDeps ? onStack : (JobHandle*)RawMem.Alloc((long)cap * sizeof(JobHandle));
                try
                {
                    int n = 0;
                    deps[n++] = dependsOn;
                    deps[n++] = new JobHandle(t->LastAll, t->LastAllGen);
                    if (everything)
                    {
                        for (int i = 0; i < t->EntryCount; i++)
                            deps[n++] = new JobHandle(t->Entries[i].Job, t->Entries[i].Gen);
                    }
                    else
                    {
                        for (int i = 0; i < access.ReadCount; i++)
                        {
                            JobTypeState* s = t->Types + access.GetRead(i);
                            deps[n++] = new JobHandle(s->Writer, s->WriterGen);
                        }
                        for (int i = 0; i < access.WriteCount; i++)
                        {
                            JobTypeState* s = t->Types + access.GetWrite(i);
                            deps[n++] = new JobHandle(s->Writer, s->WriterGen);
                            for (int r = 0; r < s->ReaderCount; r++)
                                deps[n++] = new JobHandle((JobRecord*)s->ReaderPtr[r], s->ReaderGen[r]);
                        }
                    }
                    n = JobRunner.Filter(deps, n);
                    n = JobRunner.Reduce(deps, n);
                    JobRecord* rec = JobRunner.Create(item != null ? item.Id : -1, deps, n, t);
                    h = new JobHandle(rec, JobState.Generation(rec->Word));

                }
                finally
                {
                    if (deps != onStack) RawMem.Free(deps);
                }

                // register as the newest writer / reader
                if (everything)
                {
                    t->LastAll = h._job;
                    t->LastAllGen = h._generation;
                    for (int i = 0; i < t->TypeCapacity; i++)
                    {
                        t->Types[i].Writer = null;
                        t->Types[i].ReaderCount = 0;
                    }
                }
                else
                {
                    for (int i = 0; i < access.ReadCount; i++) AddReader(t->Types + access.GetRead(i), h);
                    for (int i = 0; i < access.WriteCount; i++)
                    {
                        JobTypeState* s = t->Types + access.GetWrite(i);
                        s->Writer = h._job;
                        s->WriterGen = h._generation;
                        s->ReaderCount = 0;
                    }
                }

                AddEntry(t, h, access, query);
                Interlocked.Increment(ref t->InFlight);
                Volatile.Write(ref t->RegisterEpoch, t->RegisterEpoch + 1);
                // start while the handle is still private to this thread (nobody can complete it under our feet)
                JobRunner.Start(h._job);
            }
            finally
            {
                NativeSpinLock.Exit(ref t->Lock);
            }
            return h;
        }

        private static void AddReader(JobTypeState* s, JobHandle h)
        {
            // drop readers that finished
            int k = 0;
            for (int i = 0; i < s->ReaderCount; i++)
            {
                var r = (JobRecord*)s->ReaderPtr[i];
                int g = s->ReaderGen[i];
                if (JobState.Generation(Volatile.Read(ref r->Word)) != g) continue;
                s->ReaderPtr[k] = (long)r;
                s->ReaderGen[k++] = g;
            }
            s->ReaderCount = k;
            if (k == JobTypeState.MaxReaders)
            {
                // full: fold the readers into one combined handle
                JobHandle* all = stackalloc JobHandle[JobTypeState.MaxReaders];
                for (int i = 0; i < k; i++) all[i] = new JobHandle((JobRecord*)s->ReaderPtr[i], s->ReaderGen[i]);
                JobHandle c = JobRunner.Combine(all, k);
                k = 0;
                if (c._job != null)
                {
                    s->ReaderPtr[0] = (long)c._job;
                    s->ReaderGen[0] = c._generation;
                    k = 1;
                }
            }
            s->ReaderPtr[k] = (long)h._job;
            s->ReaderGen[k] = h._generation;
            s->ReaderCount = k + 1;
        }

        private static void GrowTypes(JobTracker* t, int needed)
        {
            int newCap = Math.Max(needed, Math.Max(16, TypeRegistry.Count + 1));
            if (newCap < t->TypeCapacity * 2) newCap = t->TypeCapacity * 2;
            var n = (JobTypeState*)Mem.AllocZeroed(t->World->Allocator, (long)newCap * sizeof(JobTypeState));
            if (t->Types != null)
            {
                Mem.Copy(n, t->Types, (long)t->TypeCapacity * sizeof(JobTypeState));
                Mem.Free(t->World->Allocator, t->Types, (long)t->TypeCapacity * sizeof(JobTypeState));
            }
            t->Types = n;
            t->TypeCapacity = newCap;
        }

        /// <summary>Removes entries of jobs that finished and hold no error. Caller holds the lock.</summary>
        private static void Prune(JobTracker* t)
        {
            int k = 0;
            for (int i = 0; i < t->EntryCount; i++)
            {
                JobInFlightEntry* e = t->Entries + i;
                if (JobState.Generation(Volatile.Read(ref e->Job->Word)) != e->Gen) continue;
                if (k != i) t->Entries[k] = *e;
                k++;
            }
            t->EntryCount = k;
        }

        private static void AddEntry(JobTracker* t, JobHandle h, in ComponentAccess access, QueryData* query)
        {
            if (t->EntryCount == t->EntryCapacity)
            {
                Prune(t);
                if (t->EntryCount == t->EntryCapacity)
                {
                    int newCap = t->EntryCapacity == 0 ? 16 : t->EntryCapacity * 2;
                    t->Entries = (JobInFlightEntry*)Mem.Realloc(t->World->Allocator, t->Entries,
                        (long)t->EntryCapacity * sizeof(JobInFlightEntry), (long)newCap * sizeof(JobInFlightEntry),
                        (long)t->EntryCount * sizeof(JobInFlightEntry));
                    t->EntryCapacity = newCap;
                }
            }
            JobInFlightEntry* e = t->Entries + t->EntryCount++;
            e->Job = h._job;
            e->Gen = h._generation;
            e->Count = 0;
            e->All = access.IsEverything ? 1 : 0;
            QueryDesc* d = query != null ? &query->Desc : null;
            if (d != null && d->AllCount == 0 && d->AnyCount == 0 && d->DisabledCount == 0 && d->PresentCount == 0) e->All = 1;
            if (e->All != 0) return;
            for (int i = 0; i < access.ReadCount; i++) AddEntryType(e, access.GetRead(i));
            for (int i = 0; i < access.WriteCount; i++) AddEntryType(e, access.GetWrite(i));
            if (d != null)
            {
                for (int i = 0; i < d->AllCount; i++) AddEntryType(e, d->GetAll(i));
                for (int i = 0; i < d->AnyCount; i++) AddEntryType(e, d->GetAny(i));
                for (int i = 0; i < d->DisabledCount; i++) AddEntryType(e, d->GetDisabled(i));
                for (int i = 0; i < d->PresentCount; i++) AddEntryType(e, d->GetPresent(i));
                // enable-bit constraints (enableable With, WithDisabled, enableable Without; none with IgnoreEnabledState)
                for (int i = 0; i < query->FilterCount; i++) AddEntryType(e, query->FilterType[i]);
            }
        }

        private static void AddEntryType(JobInFlightEntry* e, int type)
        {
            if (e->All != 0) return;
            for (int i = 0; i < e->Count; i++) if (e->Types[i] == type) return;
            if (e->Count == JobInFlightEntry.MaxTypes)
            {
                e->All = 1; // conservative
                return;
            }
            e->Types[e->Count++] = type;
        }

        // ------------------------------------------------------------------ completing

        /// <summary>Waits for every job of the world (without taking errors).</summary>
        private static void WaitAll(JobTracker* t)
        {
            const int Batch = 64;
            JobHandle* batch = stackalloc JobHandle[Batch];
            while (true)
            {
                int n = 0;
                NativeSpinLock.Enter(ref t->Lock);
                Prune(t);
                for (int i = 0; i < t->EntryCount && n < Batch; i++)
                {
                    JobInFlightEntry* e = t->Entries + i;
                    if (!JobRecord.IsDone(e->Job, e->Gen)) batch[n++] = new JobHandle(e->Job, e->Gen);
                }
                NativeSpinLock.Exit(ref t->Lock);
                if (n == 0) break;
                for (int i = 0; i < n; i++) JobRunner.Wait(batch[i]);
            }
        }

        /// <summary><c>NativeWorld.CompleteAllJobs</c>: waits for every job and rethrows every error a job of the world threw.</summary>
        public static void CompleteAll(WorldData* w)
        {
            JobTracker* t = w->Jobs;
            if (t == null)
            {
#if FRENT_SAFETY
                SafetyRegistry.AfterComplete(w, ComponentAccess.Everything);
#endif
                return;
            }
            if (w->HostJobs != 0) HostSync.CompleteAll(w);
            CompleteOwnConflicting(w, ComponentAccess.Everything);
        }

        private static void CompleteAllOwn(WorldData* w, JobTracker* t)
        {
            WaitAll(t);
            List<Exception>? errors = JobErrors.TakeByWorld(w, null);
            NativeSpinLock.Enter(ref t->Lock);
            Prune(t);
            if (t->InFlight == 0) FreeRetired(t, force: false);
            NativeSpinLock.Exit(ref t->Lock);
#if FRENT_SAFETY
            SafetyRegistry.AfterComplete(w, ComponentAccess.Everything);
#endif
            if (errors != null) JobRunner.Throw(errors);
        }

        /// <summary>
        /// <c>NativeWorld.CompleteJobs(access)</c>: completes the jobs that conflict with <paramref name="access"/> (writers of
        /// its reads, writers and readers of its writes, jobs with an empty access set; everything when it is empty), those of
        /// the host included, and rethrows their errors.
        /// </summary>
        public static void CompleteConflicting(WorldData* w, in ComponentAccess access)
        {
            if (HostSync.Running(w)) HostSync.Complete(w, access);
            CompleteOwnConflicting(w, access);
        }

        /// <summary><see cref="CompleteConflicting"/> without the host's jobs. Burst code has managed code do it.</summary>
        public static void CompleteOwnConflicting(WorldData* w, in ComponentAccess access)
        {
            bool managed = false;
            CompleteOwnManaged(w, access, ref managed);
            if (!managed && w->Jobs != null) SharedState.CompleteOwnJobs(w, access);
        }

        [BurstDiscard]
        private static void CompleteOwnManaged(WorldData* w, in ComponentAccess access, ref bool managed)
        {
            managed = true;
            JobTracker* t = w->Jobs;
            if (t == null)
            {
#if FRENT_SAFETY
                SafetyRegistry.AfterComplete(w, access);
#endif
                return;
            }
            if (access.IsEverything)
            {
                CompleteAllOwn(w, t);
                return;
            }
            int cap = 1 + access.ReadCount + access.WriteCount * (1 + JobTypeState.MaxReaders);
            JobHandle* deps = (JobHandle*)RawMem.Alloc((long)cap * sizeof(JobHandle));
            List<Exception>? errors = null;
            try
            {
                int n = 0;
                NativeSpinLock.Enter(ref t->Lock);
                deps[n++] = new JobHandle(t->LastAll, t->LastAllGen);
                for (int i = 0; i < access.ReadCount; i++)
                {
                    int ti = access.GetRead(i);
                    if (ti >= t->TypeCapacity) continue;
                    deps[n++] = new JobHandle(t->Types[ti].Writer, t->Types[ti].WriterGen);
                }
                for (int i = 0; i < access.WriteCount; i++)
                {
                    int ti = access.GetWrite(i);
                    if (ti >= t->TypeCapacity) continue;
                    JobTypeState* s = t->Types + ti;
                    deps[n++] = new JobHandle(s->Writer, s->WriterGen);
                    for (int r = 0; r < s->ReaderCount; r++)
                        deps[n++] = new JobHandle((JobRecord*)s->ReaderPtr[r], s->ReaderGen[r]);
                }
                NativeSpinLock.Exit(ref t->Lock);
                for (int i = 0; i < n; i++) errors = JobRunner.CompleteAndTake(deps[i], errors);
            }
            finally
            {
                RawMem.Free(deps);
            }
#if FRENT_SAFETY
            SafetyRegistry.AfterComplete(w, access);
#endif
            if (errors != null) JobRunner.Throw(errors);
        }

        // ------------------------------------------------------------------ structural sync (main thread)

        /// <summary>Before a structural change on archetype <paramref name="a"/>.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Archetype(WorldData* w, ArchetypeData* a) => Sync(w, a->Mask, a->MaskWords, 0, structural: true);

        /// <summary>Before a structural change from <paramref name="a"/> to <paramref name="a"/> plus <paramref name="type"/>.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void ArchetypeAndType(WorldData* w, ArchetypeData* a, int type) => Sync(w, a->Mask, a->MaskWords, type, structural: true);

        /// <summary>
        /// Before a main-thread write that is not structural but touches one type everywhere it lives: an enable bit of
        /// <paramref name="type"/> flips (<c>SetComponentEnabled</c>), or a dynamic buffer of <paramref name="type"/> is
        /// handed out for resizing (<c>GetBuffer</c>; growing reallocates heap memory a job may read). Completes the jobs
        /// that read or write the type (and jobs that touch everything), not the others.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Type(WorldData* w, int type)
        {
            ulong none = 0;
            Sync(w, &none, 0, type, structural: false);
        }

        /// <summary>Before a bulk change of the archetypes in <paramref name="list"/> (each gaining or losing <paramref name="type"/>).</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Archetypes(WorldData* w, ArchetypeData** list, int count, int type)
        {
            int words = 1;
            for (int i = 0; i < count; i++) if (list[i]->MaskWords > words) words = list[i]->MaskWords;
            ulong* onStack = stackalloc ulong[64];
            ulong* mask = words <= 64 ? onStack : (ulong*)Mem.Alloc(w->Allocator, (long)words * sizeof(ulong));
            try
            {
                Mem.Clear(mask, (long)words * sizeof(ulong));
                for (int i = 0; i < count; i++)
                {
                    ArchetypeData* a = list[i];
                    if (a->EntityCount == 0) continue;
                    for (int k = 0; k < a->MaskWords; k++) mask[k] |= a->Mask[k];
                }
                Sync(w, mask, words, type, structural: true);
            }
            finally
            {
                if (words > 64) Mem.Free(w->Allocator, mask, (long)words * sizeof(ulong));
            }
        }

        /// <summary>
        /// Before a command buffer plays back: one pass over the ordered commands builds the set of types the playback can
        /// touch (current archetype of each live entity a structural command names, command types, created archetypes);
        /// matching jobs complete once. Set, SetEnabled and Append never move the entity, so they add only their type.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void BeforePlayback(WorldData* w, byte** cmds, int n)
        {
            int words = (TypeRegistry.Count >> 6) + 1;
            for (int i = 0; i < w->ArchetypeCount; i++)
                if (w->Archetypes[i]->MaskWords > words) words = w->Archetypes[i]->MaskWords;
            ulong* onStack = stackalloc ulong[64];
            ulong* mask = words <= 64 ? onStack : (ulong*)Mem.Alloc(w->Allocator, (long)words * sizeof(ulong));
            try
            {
                Mem.Clear(mask, (long)words * sizeof(ulong));
                ArchetypeData* last = null;
                for (int i = 0; i < n; i++)
                {
                    byte* p = cmds[i];
                    int op = *p & 15;
                    if (op == EcbOps.OpKey) continue;
                    ArchetypeData* a = null;
                    if (op == EcbOps.OpCreate)
                    {
                        a = *(ArchetypeData**)(p + 9);
                    }
                    else if (op == EcbOps.OpSet || op == EcbOps.OpSetEnabled || op == EcbOps.OpAppend)
                    {
                        // in place: the value, the enable bit or the buffer (an append may reallocate it) of one type
                        int ti = *(ushort*)(p + 9);
                        if ((ti >> 6) < words) mask[ti >> 6] |= 1UL << (ti & 63);
                    }
                    else
                    {
                        Entity e = *(Entity*)(p + 1);
                        if (e.Index >= 0)
                        {
                            EntityRecord* r = WorldOps.TryGetRecord(w, e);
                            if (r != null) a = w->ChunkTable[r->ChunkId].Archetype;
                        }
                        if (op != EcbOps.OpDestroy)
                        {
                            int ti = *(ushort*)(p + 9);
                            if ((ti >> 6) < words) mask[ti >> 6] |= 1UL << (ti & 63);
                        }
                    }
                    if (a != null && a != last)
                    {
                        for (int k = 0; k < a->MaskWords; k++) mask[k] |= a->Mask[k];
                        last = a;
                    }
                }
                Sync(w, mask, words, 0, structural: true);
            }
            finally
            {
                if (words > 64) Mem.Free(w->Allocator, mask, (long)words * sizeof(ulong));
            }
        }

        /// <summary>Waits for the world's jobs that touch the types (see <see cref="SyncMask"/>); job safety then releases them.</summary>
        private static void Sync(WorldData* w, ulong* mask, int words, int extra, bool structural)
        {
            if (HostSync.Running(w))
            {
                // a structural change may move any table a host job reads, so it completes them all, as Unity's EntityManager does
                if (structural) HostSync.CompleteAll(w);
                else HostSync.Write(w, extra);
            }
            if (w->Jobs != null) SyncMask(w, mask, words, extra);
#if FRENT_SAFETY
            SafetyRegistry.AfterSync(w, mask, words, extra, structural);
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool Has(ulong* mask, int words, int type)
            => (type >> 6) < words && (mask[type >> 6] & (1UL << (type & 63))) != 0;

        [BurstDiscard]
        private static void WaitForAll(JobHandle* jobs, int count, ref bool managed)
        {
            managed = true;
            for (int i = 0; i < count; i++) JobRunner.Wait(jobs[i]);
        }

        /// <summary>
        /// Completes (waits for, without taking errors) every in-flight job that touches a type in
        /// <paramref name="mask"/> or <paramref name="extra"/> (0 = none), and every job with an empty access set. Remembers
        /// the synced types until the next registration, so repeated changes to the same archetypes cost one compare.
        /// </summary>
        private static void SyncMask(WorldData* w, ulong* mask, int words, int extra)
        {
            JobTracker* t = w->Jobs;
            long epoch = Volatile.Read(ref t->RegisterEpoch);
            if (t->SafeEpoch == epoch && IsSafe(t, mask, words, extra)) return;

            const int Batch = 64;
            JobHandle* batch = stackalloc JobHandle[Batch];
            while (true)
            {
                int n = 0;
                NativeSpinLock.Enter(ref t->Lock);
                Prune(t);
                for (int i = 0; i < t->EntryCount && n < Batch; i++)
                {
                    JobInFlightEntry* e = t->Entries + i;
                    if (JobRecord.IsDone(e->Job, e->Gen)) continue;
                    bool hit = e->All != 0;
                    for (int k = 0; !hit && k < e->Count; k++)
                    {
                        int ti = e->Types[k];
                        hit = ti == extra || Has(mask, words, ti);
                    }
                    if (hit) batch[n++] = new JobHandle(e->Job, e->Gen);
                }
                NativeSpinLock.Exit(ref t->Lock);
                if (n == 0) break;
                bool managed = false;
                WaitForAll(batch, n, ref managed);
                if (managed) continue;
                SharedState.CompleteOwnJobs(w, ComponentAccess.Everything);
                break;
            }

            if (Volatile.Read(ref t->RegisterEpoch) == epoch)
            {
                int need = Math.Max(words, (extra >> 6) + 1);
                if (need > t->SafeWords)
                {
                    int newWords = Math.Max(need, Math.Max(4, (TypeRegistry.Count >> 6) + 1));
                    var s = (ulong*)Mem.AllocZeroed(w->Allocator, (long)newWords * sizeof(ulong));
                    if (t->SafeTypes != null)
                    {
                        if (t->SafeEpoch == epoch) Mem.Copy(s, t->SafeTypes, (long)t->SafeWords * sizeof(ulong));
                        Mem.Free(w->Allocator, t->SafeTypes, (long)t->SafeWords * sizeof(ulong));
                    }
                    t->SafeTypes = s;
                    t->SafeWords = newWords;
                }
                else if (t->SafeEpoch != epoch)
                {
                    Mem.Clear(t->SafeTypes, (long)t->SafeWords * sizeof(ulong));
                }
                for (int k = 0; k < words; k++) t->SafeTypes[k] |= mask[k];
                if (extra > 0) t->SafeTypes[extra >> 6] |= 1UL << (extra & 63);
                t->SafeEpoch = epoch;
            }
            if (Volatile.Read(ref t->InFlight) == 0 && t->RetiredCount > 0)
            {
                NativeSpinLock.Enter(ref t->Lock);
                if (t->InFlight == 0) FreeRetired(t, force: false);
                NativeSpinLock.Exit(ref t->Lock);
            }
        }

        private static bool IsSafe(JobTracker* t, ulong* mask, int words, int extra)
        {
            ulong* safe = t->SafeTypes;
            int sw = t->SafeWords;
            for (int k = 0; k < words; k++)
            {
                ulong m = mask[k];
                if (m == 0) continue;
                if (k >= sw || (m & ~safe[k]) != 0) return false;
            }
            return extra == 0 || Has(safe, sw, extra);
        }

        // ------------------------------------------------------------------ tables that jobs may read

        /// <summary>
        /// Frees a world table (entity table, chunk table) that was just replaced by a bigger copy. While jobs are in flight
        /// the old block is kept until they finish, because a job may still hold a pointer into it.
        /// </summary>
        public static void FreeOrRetire(WorldData* w, void* p, long bytes, int align)
        {
            JobTracker* t = w->Jobs;
            if (p == null) return;
            if (t == null || Volatile.Read(ref t->InFlight) == 0)
            {
                Mem.Free(w->Allocator, p, bytes, align);
                return;
            }
            NativeSpinLock.Enter(ref t->Lock);
            if (t->RetiredCount == t->RetiredCapacity)
            {
                int newCap = t->RetiredCapacity == 0 ? 8 : t->RetiredCapacity * 2;
                t->Retired = (RetiredBlock*)Mem.Realloc(w->Allocator, t->Retired, (long)t->RetiredCapacity * sizeof(RetiredBlock),
                    (long)newCap * sizeof(RetiredBlock), (long)t->RetiredCount * sizeof(RetiredBlock));
                t->RetiredCapacity = newCap;
            }
            t->Retired[t->RetiredCount++] = new RetiredBlock { Ptr = p, Bytes = bytes, Align = align };
            NativeSpinLock.Exit(ref t->Lock);
        }

        /// <summary><see cref="Mem.Realloc"/> for a table jobs may read: the old block goes through <see cref="FreeOrRetire"/>.</summary>
        public static void* Realloc(WorldData* w, void* old, long oldSize, long newSize, long usedBytes, int align = 16)
        {
            void* p = Mem.Alloc(w->Allocator, newSize, align);
            if (old != null)
            {
                Mem.Copy(p, old, usedBytes);
                FreeOrRetire(w, old, oldSize, align);
            }
            return p;
        }

        /// <summary>Frees the retired blocks when no job is in flight (after the host's jobs ended).</summary>
        public static void FreeRetiredWhenIdle(WorldData* w)
        {
            JobTracker* t = w->Jobs;
            if (t->RetiredCount == 0 || Volatile.Read(ref t->InFlight) != 0) return;
            NativeSpinLock.Enter(ref t->Lock);
            FreeRetired(t, force: false);
            NativeSpinLock.Exit(ref t->Lock);
        }

        /// <summary>Frees retired blocks. Caller holds the lock (or owns the tracker exclusively) and InFlight is 0.</summary>
        private static void FreeRetired(JobTracker* t, bool force)
        {
            if (!force && Volatile.Read(ref t->InFlight) != 0) return;
            for (int i = 0; i < t->RetiredCount; i++)
                Mem.Free(t->World->Allocator, t->Retired[i].Ptr, t->Retired[i].Bytes, t->Retired[i].Align);
            t->RetiredCount = 0;
        }
    }
}
