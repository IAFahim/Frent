#if FRENT_SAFETY
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
#endif

namespace Frent.Native
{
    /// <summary>
    /// Job conflict detection. Builds compiled with <c>FRENT_SAFETY</c> (Debug builds of Frent.Native) track, per world
    /// and per component type, which scheduled jobs read and write what until they are completed, and throw
    /// <see cref="System.InvalidOperationException"/> when code would race with such a job: main-thread component access,
    /// a job scheduled without a dependency on a conflicting job, a lookup used for a write it was not created for, a
    /// scheduled job touching a type its <see cref="ComponentAccess"/> does not declare, a command buffer played back while a
    /// job still records into it, and systems that touch types their <see cref="SystemDesc"/> does not declare. Release
    /// builds compile all of it away: no field, branch or call is left on any path.
    /// </summary>
    public static class JobSafety
    {
        /// <summary>True when this build of Frent.Native was compiled with <c>FRENT_SAFETY</c> (Debug builds).</summary>
        public static bool Enabled
        {
            get
            {
#if FRENT_SAFETY
                return true;
#else
                return false;
#endif
            }
        }
    }

#if FRENT_SAFETY
    /// <summary>
    /// Safety state carried by <see cref="ComponentLookup{T}"/> and <see cref="BufferLookup{T}"/> (safety builds only).
    /// The scheduler sets <see cref="InJob"/> on the copy a job runs with, so the lookup knows when it is used outside a job.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct LookupSafety
    {
        public const int ReadOnly = 1;
        public const int InJob = 2;

        public IntPtr World;      // WorldData*
        public int TypeIndex;
        public int Flags;
    }

    /// <summary>Per-type counters of a world: [2 * type] = jobs that read it, [2 * type + 1] = jobs that write it.</summary>
    internal struct SafetyTable
    {
        public int Capacity;
        public int Pad;
        // followed by 2 * Capacity ints
    }

    /// <summary>
    /// The native part of a world's safety state (WorldData.Safety): counts of uncompleted jobs per type, read lock-free by
    /// job-callable code (a lookup used outside a job) and by the main-thread checks.
    /// </summary>
    internal unsafe struct SafetyCounters
    {
        public int Nodes;         // uncompleted jobs registered for this world
        public int Everything;    // ... of which touch everything (empty access set)
        public SafetyTable* Table;
    }

    /// <summary>Job-callable checks (pointer code, constant messages).</summary>
    internal static unsafe class SafetyChecks
    {
        public const string LookupReadOnly = "Job safety: the ComponentLookup was created read-only and cannot write.";
        public const string BufferLookupReadOnly = "Job safety: the BufferLookup was created read-only and cannot write.";
        public const string BufferReadOnly = "Job safety: the DynamicBuffer comes from a read-only BufferLookup and cannot be changed.";
        public const string BufferStale = "DynamicBuffer used after its entity moved to another row or was destroyed (a structural change since the handle was taken). Get the buffer again.";

        /// <summary>True when an uncompleted job of the world writes the type (or, for a write, reads or writes it).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Blocked(WorldData* w, int type, bool write)
        {
            SafetyCounters* c = w->Safety;
            if (c == null || c->Nodes == 0) return false;
            if (c->Everything != 0) return true;
            SafetyTable* t = c->Table;
            if (t == null || (uint)type >= (uint)t->Capacity) return false;
            int* d = (int*)(t + 1) + 2 * type;
            return d[1] != 0 || (write && d[0] != 0);
        }

        /// <summary>A lookup read outside a job: no uncompleted job may write the type.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void LookupRead(in LookupSafety s)
        {
            if ((s.Flags & LookupSafety.InJob) != 0 || s.World == IntPtr.Zero) return;
            if (Blocked((WorldData*)s.World, s.TypeIndex, write: false)) ThrowLookupRead();
        }

        /// <summary>A lookup write: rejected on a read-only lookup; outside a job no uncompleted job may touch the type.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void LookupWrite(in LookupSafety s, bool buffer)
        {
            if ((s.Flags & LookupSafety.ReadOnly) != 0)
            {
                // literal messages only (Burst-compatible job code)
                if (buffer) throw new InvalidOperationException(BufferLookupReadOnly);
                throw new InvalidOperationException(LookupReadOnly);
            }
            if ((s.Flags & LookupSafety.InJob) != 0 || s.World == IntPtr.Zero) return;
            if (Blocked((WorldData*)s.World, s.TypeIndex, write: true)) ThrowLookupWrite();
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowLookupRead() => throw new InvalidOperationException(
            "Job safety: a scheduled job that writes this component type has not been completed. Complete it (JobHandle.Complete, " +
            "world.CompleteJobs) before reading the type through a lookup outside a job.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowLookupWrite() => throw new InvalidOperationException(
            "Job safety: a scheduled job that reads or writes this component type has not been completed. Complete it " +
            "(JobHandle.Complete, world.CompleteJobs) before writing the type through a lookup outside a job.");

        /// <summary>A scheduled chunk job reads <paramref name="type"/>: its access set must declare it (null = not checked).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ChunkRead(ComponentAccess* access, int type)
        {
            if (access != null && !access->ReadsIndex(type) && !access->WritesIndex(type)) ThrowChunkRead();
        }

        /// <summary>A scheduled chunk job writes <paramref name="type"/>: its access set must declare it written.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ChunkWrite(ComponentAccess* access, int type)
        {
            if (access != null && !access->WritesIndex(type)) ThrowChunkWrite();
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowChunkRead() => throw new InvalidOperationException(
            "Job safety: a scheduled chunk job reads a component type that its ComponentAccess does not declare. Declare it " +
            "with ComponentAccess.Read or Write, so that the job waits for the jobs that write it.");

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowChunkWrite() => throw new InvalidOperationException(
            "Job safety: a scheduled chunk job writes a component type that its ComponentAccess does not declare as written. " +
            "Declare it with ComponentAccess.Write, so that the job waits for the jobs that read or write it.");
    }

    /// <summary>The lookups and command buffers found in one job struct (stack scratch).</summary>
    internal unsafe struct SafetyScan
    {
        public const int MaxLookups = 16;
        public const int MaxEcbs = 4;

        public int LookupCount;
        public fixed long LookupWorld[MaxLookups];
        public fixed int LookupType[MaxLookups];
        public fixed int LookupFlags[MaxLookups];
        public int EcbCount;
        public fixed long Ecb[MaxEcbs];

        public void AddLookup(LookupSafety* s)
        {
            if (LookupCount == MaxLookups) return;
            LookupWorld[LookupCount] = (long)s->World;
            LookupType[LookupCount] = s->TypeIndex;
            LookupFlags[LookupCount] = s->Flags;
            LookupCount++;
        }

        public void AddEcb(void* data)
        {
            for (int i = 0; i < EcbCount; i++) if (Ecb[i] == (long)data) return;
            if (EcbCount < MaxEcbs) Ecb[EcbCount++] = (long)data;
        }

        /// <summary>The access the lookups of world <paramref name="w"/> imply: read-only lookups read, the others write.</summary>
        public readonly ComponentAccess AccessFor(WorldData* w)
        {
            var a = default(ComponentAccess);
            for (int i = 0; i < LookupCount; i++)
            {
                if (LookupWorld[i] != (long)w) continue;
                if ((LookupFlags[i] & LookupSafety.ReadOnly) != 0) a.AddReadIndexInternal(LookupType[i]);
                else a.AddWriteIndexInternal(LookupType[i]);
            }
            return a;
        }
    }

    /// <summary>
    /// Where the lookups and command buffers sit inside a job struct, found once per type by reflection: every
    /// <see cref="ComponentLookup{T}"/>, <see cref="BufferLookup{T}"/>, <see cref="EntityCommandBuffer"/> and
    /// <see cref="EntityCommandBuffer.ParallelWriter"/> field, nested structs included. The offsets are found by writing a
    /// marker into each field of a boxed default value and searching the unboxed bytes, so readonly fields work too and
    /// scheduling reads them with pointer code (no allocation).
    /// </summary>
    internal static unsafe class SafetyLayout<T>
    {
        public static readonly int[] Lookups;
        public static readonly int[] Ecbs;

        static SafetyLayout()
        {
            var lookupPaths = new List<FieldInfo[]>();
            var ecbPaths = new List<FieldInfo[]>();
            SafetyLayoutBuilder.Collect(typeof(T), new List<FieldInfo>(), lookupPaths, ecbPaths, 0);
            Lookups = new int[lookupPaths.Count];
            Ecbs = new int[ecbPaths.Count];
            if (lookupPaths.Count + ecbPaths.Count == 0) return;
            object box = default(T)!;
            for (int k = 0; k < lookupPaths.Count; k++) SafetyLayoutBuilder.Mark(box, lookupPaths[k], 0, k, ecb: false);
            for (int k = 0; k < ecbPaths.Count; k++) SafetyLayoutBuilder.Mark(box, ecbPaths[k], 0, k, ecb: true);
            T value = (T)box;
#pragma warning disable CS8500 // address and size of a (possibly) managed struct: only its unmanaged fields are read
            byte* p = (byte*)&value;
            int size = sizeof(T);
#pragma warning restore CS8500
            for (int k = 0; k < Lookups.Length; k++) Lookups[k] = SafetyLayoutBuilder.FindLookup(p, size, k);
            for (int k = 0; k < Ecbs.Length; k++) Ecbs[k] = SafetyLayoutBuilder.FindEcb(p, size, k);
        }
    }

    internal static unsafe class SafetyLayoutBuilder
    {
        private const int LookupMagic = 0x6A0B5AFE;
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        public static void Collect(Type t, List<FieldInfo> path, List<FieldInfo[]> lookups, List<FieldInfo[]> ecbs, int depth)
        {
            if (depth > 12) return;
            foreach (FieldInfo f in t.GetFields(Fields))
            {
                Type ft = f.FieldType;
                if (!ft.IsValueType || ft.IsPrimitive || ft.IsEnum || ft.IsPointer) continue;
                if (f.IsDefined(typeof(FixedBufferAttribute), false)) continue;
                path.Add(f);
                if (ft.IsGenericType && (ft.GetGenericTypeDefinition() == typeof(ComponentLookup<>) || ft.GetGenericTypeDefinition() == typeof(BufferLookup<>)))
                    lookups.Add(path.ToArray());
                else if (ft == typeof(EntityCommandBuffer) || ft == typeof(EntityCommandBuffer.ParallelWriter))
                    ecbs.Add(path.ToArray());
                else if (!Skip(ft))
                    Collect(ft, path, lookups, ecbs, depth + 1);
                path.RemoveAt(path.Count - 1);
            }
        }

        private static bool Skip(Type t)
            => t == typeof(Entity) || t == typeof(ComponentType) || t == typeof(ComponentAccess) || t == typeof(NativeQuery)
            || t == typeof(NativeWorld) || t == typeof(ChunkView) || t == typeof(JobHandle) || t == typeof(LookupSafety)
            || (t.Namespace != null && t.Namespace.StartsWith("System", StringComparison.Ordinal));

        /// <summary>Writes marker <paramref name="k"/> into the field at the end of <paramref name="path"/> inside the boxed struct.</summary>
        public static void Mark(object box, FieldInfo[] path, int i, int k, bool ecb)
        {
            FieldInfo f = path[i];
            object child = f.GetValue(box)!;
            if (i < path.Length - 1) Mark(child, path, i + 1, k, ecb);
            else if (ecb)
            {
                FieldInfo data = f.FieldType.GetField("_data", Fields)!;
                data.SetValue(child, Pointer.Box((void*)EcbMarker(k), data.FieldType));
            }
            else
            {
                FieldInfo sf = f.FieldType.GetField("_safety", Fields)!;
                object s = sf.GetValue(child)!;
                typeof(LookupSafety).GetField(nameof(LookupSafety.TypeIndex))!.SetValue(s, 0x5AFE0000 | k);
                typeof(LookupSafety).GetField(nameof(LookupSafety.Flags))!.SetValue(s, LookupMagic);
                sf.SetValue(child, s);
            }
            f.SetValue(box, child);
        }

        private static nint EcbMarker(int k) => IntPtr.Size == 8 ? unchecked((nint)0x5AFEEC0000000000L) + k : (nint)0x5AFEEC00 + k;

        public static int FindLookup(byte* p, int size, int k)
        {
            for (int off = 0; off + 8 <= size; off += 4)
                if (*(int*)(p + off) == (0x5AFE0000 | k) && *(int*)(p + off + 4) == LookupMagic)
                    return off - IntPtr.Size; // the TypeIndex field follows World
            throw new InvalidOperationException("Job safety: could not locate a lookup field in a job struct.");
        }

        public static int FindEcb(byte* p, int size, int k)
        {
            nint m = EcbMarker(k);
            for (int off = 0; off + IntPtr.Size <= size; off += IntPtr.Size)
                if (*(nint*)(p + off) == m) return off;
            throw new InvalidOperationException("Job safety: could not locate a command buffer field in a job struct.");
        }

        /// <summary>
        /// Reads the lookups and command buffers of <paramref name="value"/> into <paramref name="scan"/>; with
        /// <paramref name="markInJob"/> marks its lookups as running inside a job (the copy the job runs with).
        /// </summary>
        public static void Scan<T>(ref T value, SafetyScan* scan, bool markInJob)
        {
            int[] lookups = SafetyLayout<T>.Lookups;
            int[] ecbs = SafetyLayout<T>.Ecbs;
            if (lookups.Length == 0 && ecbs.Length == 0) return;
#pragma warning disable CS8500
            fixed (T* pv = &value)
            {
                byte* p = (byte*)pv;
#pragma warning restore CS8500
                for (int i = 0; i < lookups.Length; i++)
                {
                    var s = (LookupSafety*)(p + lookups[i]);
                    if (s->World == IntPtr.Zero) continue; // a default (never created) lookup
                    scan->AddLookup(s);
                    if (markInJob) s->Flags |= LookupSafety.InJob;
                }
                for (int i = 0; i < ecbs.Length; i++)
                {
                    void* d = *(void**)(p + ecbs[i]);
                    if (d != null) scan->AddEcb(d);
                }
            }
        }
    }

    /// <summary>Display names of job types for safety messages (registered once per type).</summary>
    internal static class SafetyNames
    {
        private static readonly object s_lock = new object();
        private static readonly List<string> s_names = new List<string> { "a job" };

        public static string Get(int id)
        {
            lock (s_lock) return (uint)id < (uint)s_names.Count ? s_names[id] : "a job";
        }

        public static int Register(Type t)
        {
            // the library's job bodies wrap the user's job: name that one
            if (t.IsGenericType && t.Namespace == "Frent.Native"
                && (t.Name.StartsWith("ForEachBody", StringComparison.Ordinal) || t.Name.StartsWith("ForEachWithEntityBody", StringComparison.Ordinal)
                    || t.Name.StartsWith("ChunkJobBody", StringComparison.Ordinal) || t.Name.StartsWith("ParallelForBody", StringComparison.Ordinal)))
                t = t.GetGenericArguments()[0];
            string name = Pretty(t);
            lock (s_lock)
            {
                s_names.Add(name);
                return s_names.Count - 1;
            }
        }

        public static string Pretty(Type t)
        {
            string n = t.Name;
            int tick = n.IndexOf('`');
            if (tick >= 0) n = n.Substring(0, tick);
            if (t.IsGenericType)
            {
                var sb = new StringBuilder(n).Append('<');
                Type[] args = t.GetGenericArguments();
                for (int i = 0; i < args.Length; i++) sb.Append(i == 0 ? "" : ", ").Append(Pretty(args[i]));
                n = sb.Append('>').ToString();
            }
            return t.IsNested && t.DeclaringType != null && !t.DeclaringType.IsGenericType ? Pretty(t.DeclaringType) + "." + n : n;
        }

        public static string Type(int typeIndex) => ComponentType.GetManagedType(typeIndex) is Type t ? Pretty(t) : "type #" + typeIndex;
    }

    internal static class SafetyName<T>
    {
        public static readonly int Id = SafetyNames.Register(typeof(T));
    }

    /// <summary>
    /// What a system touches while it runs (safety builds). The scheduler installs one per system on the thread that runs
    /// the system's Update; the main-thread entry points (component access, queries, schedules, structural changes) report
    /// to it, and the scheduler compares the result with the system's <see cref="SystemDesc"/>.
    /// </summary>
    internal sealed unsafe class SystemAccessRecorder
    {
        [ThreadStatic] private static SystemAccessRecorder? t_current;

        public WorldData* World;
        private ulong[] _reads = new ulong[4];
        private ulong[] _writes = new ulong[4];
        public bool Structural;
        public bool Everything;

        public static SystemAccessRecorder? Current
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => t_current;
        }

        public static SystemAccessRecorder? Install(SystemAccessRecorder? r)
        {
            SystemAccessRecorder? prev = t_current;
            t_current = r;
            return prev;
        }

        public void Reset(WorldData* w)
        {
            World = w;
            Array.Clear(_reads, 0, _reads.Length);
            Array.Clear(_writes, 0, _writes.Length);
            Structural = Everything = false;
        }

        public void Read(WorldData* w, int type)
        {
            if (w != World) return;
            Set(ref _reads, type);
        }

        public void Write(WorldData* w, int type)
        {
            if (w != World) return;
            Set(ref _writes, type);
        }

        public void Access(WorldData* w, in ComponentAccess access)
        {
            if (w != World) return;
            if (access.IsEverything) Everything = true;
            for (int i = 0; i < access.ReadCount; i++) Set(ref _reads, access.GetRead(i));
            for (int i = 0; i < access.WriteCount; i++) Set(ref _writes, access.GetWrite(i));
        }

        public void Lookups(SafetyScan* scan)
        {
            for (int i = 0; i < scan->LookupCount; i++)
            {
                if (scan->LookupWorld[i] != (long)World) continue;
                if ((scan->LookupFlags[i] & LookupSafety.ReadOnly) != 0) Set(ref _reads, scan->LookupType[i]);
                else Set(ref _writes, scan->LookupType[i]);
            }
        }

        private static void Set(ref ulong[] bits, int type)
        {
            if ((type >> 6) >= bits.Length) Array.Resize(ref bits, Math.Max(bits.Length * 2, (type >> 6) + 1));
            bits[type >> 6] |= 1UL << (type & 63);
        }

        private static bool Has(ulong[] bits, int type) => (type >> 6) < bits.Length && (bits[type >> 6] & (1UL << (type & 63))) != 0;

        /// <summary>The ways the recorded accesses leave <paramref name="desc"/>; null when they stay inside it.</summary>
        public string? Compare(in SystemDesc desc, Type systemType)
        {
            if (desc.IsExclusive) return null;
            List<string>? problems = null;
            if (Structural) (problems ??= new List<string>()).Add("makes structural changes on the world (use the command buffer, or declare the system Exclusive())");
            if (Everything) (problems ??= new List<string>()).Add("schedules a job with an empty ComponentAccess, which touches every type (declare the system Exclusive(), or give the job its types)");
            var access = ComponentAccess.FromSystem(desc);
            for (int w = 0; w < _writes.Length; w++)
                for (ulong m = _writes[w]; m != 0; m &= m - 1)
                {
                    int t = (w << 6) | Bits.TrailingZeroCount(m);
                    if (!access.WritesIndex(t))
                        (problems ??= new List<string>()).Add($"writes {SafetyNames.Type(t)} (declare it with .Write<{SafetyNames.Type(t)}>())");
                }
            for (int w = 0; w < _reads.Length; w++)
                for (ulong m = _reads[w]; m != 0; m &= m - 1)
                {
                    int t = (w << 6) | Bits.TrailingZeroCount(m);
                    if (Has(_writes, t)) continue;
                    if (!access.WritesIndex(t) && !access.ReadsIndex(t))
                        (problems ??= new List<string>()).Add($"reads {SafetyNames.Type(t)} (declare it with .Read<{SafetyNames.Type(t)}>())");
                }
            return problems == null ? null : $"System {SafetyNames.Pretty(systemType)} " + string.Join("; ", problems) + ", which its SystemDesc does not declare.";
        }
    }

    /// <summary>
    /// The process-wide registry of uncompleted jobs (safety builds). One node per job record handed out as a
    /// <see cref="JobHandle"/> (world jobs, <see cref="NativeJobs.Schedule{TJob}(TJob, int, JobHandle)"/> jobs and combined
    /// handles), keyed by (record, generation), with the logical dependencies of the job: its dependsOn handle and, for
    /// world jobs, the earlier jobs whose access conflicts with its own (the world's tracker orders it after those). A node
    /// lives until the job is completed: <see cref="JobHandle.Complete"/> on it or on a job that depends on it, or a world
    /// sync point that waits for it (CompleteJobs, CompleteAllJobs, a structural change on its types). Until then its
    /// access counts in its world's <see cref="SafetyCounters"/>, as in Unity's safety system, so a race is reported
    /// whether or not the job happens to have finished already. Main-thread .NET code only (managed, under one lock).
    /// </summary>
    internal static unsafe class SafetyRegistry
    {
        private const byte KindTracked = 1, KindUntracked = 2, KindGlue = 3;
        private const int MaxTouch = 58;

        private struct Node
        {
            public long Job;          // JobRecord*
            public int Gen;
            public int Serial;        // bumped when the slot is freed (stale references read as released)
            public int Mark;
            public byte InUse, Kind, Everything, TouchAll;
            public IntPtr World;      // WorldData* (0 for glue)
            public int Prev, Next;    // the world's node list
            public int NameId;
            public ComponentAccess Access;
            public int TouchCount;
            public fixed int Touch[MaxTouch];
            public int EcbCount;
            public fixed long Ecb[SafetyScan.MaxEcbs];
            public int DepCount;
            public fixed long Deps[8];
            public long[]? More;      // deps beyond 8 (kept with the slot for reuse)
        }

        private sealed class WorldState
        {
            public WorldData* W;
            public SafetyCounters* Counters;
            public int Head = -1;
            public int Count;
            public int Untracked;
            public long[] Writer = new long[64];           // per type: last uncompleted world job that writes it
            public List<long>?[] Readers = new List<long>?[64]; // per type: world jobs reading it since that write
            public long LastAll;                           // last world job with an empty access set
            public readonly List<IntPtr> Retired = new List<IntPtr>();
        }

        private static readonly object s_lock = new object();
        private static Node[] s_nodes = new Node[64];
        private static int s_high;
        private static int s_free = -1;
        private static int s_glue;
        private static int s_glueLimit = 4096;
        private static int s_ecbNodes;
        private static int s_epoch;
        private static readonly Dictionary<(long, int), int> s_byHandle = new Dictionary<(long, int), int>();
        private static readonly Dictionary<IntPtr, WorldState> s_worlds = new Dictionary<IntPtr, WorldState>();
        private static int[] s_stack = new int[64];
        private static readonly List<int> s_tmp = new List<int>();
        private static readonly List<long> s_deps = new List<long>();

        // ------------------------------------------------------------------ helpers

        private static long Ref(int i) => ((long)s_nodes[i].Serial << 32) | (uint)i;

        private static int Resolve(long r)
        {
            if (r == 0) return -1;
            int i = (int)(uint)r;
            if ((uint)i >= (uint)s_high) return -1;
            ref Node n = ref s_nodes[i];
            return n.InUse != 0 && n.Serial == (int)(r >> 32) ? i : -1;
        }

        private static int Find(JobHandle h)
            => h._job != null && s_byHandle.TryGetValue(((long)h._job, h._generation), out int i) ? i : -1;

        private static bool IsDone(ref Node n) => JobRecord.IsDone((JobRecord*)n.Job, n.Gen);

        private static WorldState? StateOf(WorldData* w) => w != null && s_worlds.TryGetValue((IntPtr)w, out WorldState? s) ? s : null;

        private static WorldState GetState(WorldData* w)
        {
            if (s_worlds.TryGetValue((IntPtr)w, out WorldState? s)) return s;
            s = new WorldState { W = w };
            s.Counters = (SafetyCounters*)RawMem.Alloc(sizeof(SafetyCounters));
            *s.Counters = default;
            s_worlds[(IntPtr)w] = s;
            w->Safety = s.Counters;
            EnsureTypes(s, Math.Max(63, TypeRegistry.Count));
            return s;
        }

        private static void EnsureTypes(WorldState s, int maxType)
        {
            SafetyTable* old = s.Counters->Table;
            if (old != null && maxType < old->Capacity) return;
            int cap = Math.Max(64, old == null ? 64 : old->Capacity * 2);
            while (cap <= maxType) cap *= 2;
            var t = (SafetyTable*)RawMem.Alloc(sizeof(SafetyTable) + 2L * cap * sizeof(int));
            Mem.Clear(t, sizeof(SafetyTable) + 2L * cap * sizeof(int));
            t->Capacity = cap;
            if (old != null)
            {
                Mem.Copy(t + 1, old + 1, 2L * old->Capacity * sizeof(int));
                s.Retired.Add((IntPtr)old); // lookups may still read it on another thread
            }
            Volatile.Write(ref *(IntPtr*)&s.Counters->Table, (IntPtr)t);
            if (s.Writer.Length < cap)
            {
                Array.Resize(ref s.Writer, cap);
                Array.Resize(ref s.Readers, cap);
            }
        }

        private static int* Counts(WorldState s, int type) => (int*)(s.Counters->Table + 1) + 2 * type;

        private static int MaxType(in ComponentAccess a) => a.MaxTypeIndex();

        private static int NewNode()
        {
            int i;
            if (s_free >= 0)
            {
                i = s_free;
                s_free = s_nodes[i].Next;
            }
            else
            {
                if (s_high == s_nodes.Length) Array.Resize(ref s_nodes, s_nodes.Length * 2);
                i = s_high++;
                s_nodes[i].Serial = 1;
            }
            ref Node n = ref s_nodes[i];
            long[]? more = n.More;
            int serial = n.Serial;
            n = default;
            n.More = more;
            n.Serial = serial;
            n.InUse = 1;
            n.Prev = n.Next = -1;
            return i;
        }

        private static void AddDep(int i, long dep)
        {
            ref Node n = ref s_nodes[i];
            for (int k = 0; k < n.DepCount; k++) if (GetDep(ref n, k) == dep) return;
            if (n.DepCount < 8) n.Deps[n.DepCount] = dep;
            else
            {
                if (n.More == null || n.More.Length < n.DepCount - 7) Array.Resize(ref n.More, Math.Max(8, (n.DepCount - 7) * 2));
                n.More[n.DepCount - 8] = dep;
            }
            n.DepCount++;
        }

        private static long GetDep(ref Node n, int k) => k < 8 ? n.Deps[k] : n.More![k - 8];

        private static void Link(WorldState s, int i)
        {
            ref Node n = ref s_nodes[i];
            n.Prev = -1;
            n.Next = s.Head;
            if (s.Head >= 0) s_nodes[s.Head].Prev = i;
            s.Head = i;
            s.Count++;
        }

        private static void Unlink(WorldState s, int i)
        {
            ref Node n = ref s_nodes[i];
            if (n.Prev >= 0) s_nodes[n.Prev].Next = n.Next; else s.Head = n.Next;
            if (n.Next >= 0) s_nodes[n.Next].Prev = n.Prev;
            s.Count--;
        }

        private static void Count(WorldState s, ref Node n, int delta)
        {
            s.Counters->Nodes += delta;
            if (n.Everything != 0)
            {
                s.Counters->Everything += delta;
                return;
            }
            for (int k = 0; k < n.Access.ReadCount; k++) Counts(s, n.Access.GetRead(k))[0] += delta;
            for (int k = 0; k < n.Access.WriteCount; k++) Counts(s, n.Access.GetWrite(k))[1] += delta;
        }

        private static void Free(int i)
        {
            ref Node n = ref s_nodes[i];
            if (n.World != IntPtr.Zero && s_worlds.TryGetValue(n.World, out WorldState? s))
            {
                Count(s, ref n, -1);
                Unlink(s, i);
                if (n.Kind == KindUntracked) s.Untracked--;
            }
            if (n.Kind == KindGlue) s_glue--;
            if (n.EcbCount > 0) s_ecbNodes--;
            s_byHandle.Remove((n.Job, n.Gen));
            n.InUse = 0;
            n.Serial++;
            if (n.Serial == 0) n.Serial = 1;
            n.Next = s_free;
            s_free = i;
        }

        /// <summary>Releases node <paramref name="root"/> and every node it (transitively) depends on.</summary>
        private static void ReleaseWalk(int root)
        {
            int top = 0;
            Push(ref top, root);
            while (top > 0)
            {
                int i = s_stack[--top];
                ref Node n = ref s_nodes[i];
                if (n.InUse == 0) continue;
                for (int k = 0; k < n.DepCount; k++)
                {
                    int d = Resolve(GetDep(ref n, k));
                    if (d >= 0) Push(ref top, d);
                }
                Free(i);
            }
        }

        private static void Push(ref int top, int i)
        {
            if (top == s_stack.Length) Array.Resize(ref s_stack, s_stack.Length * 2);
            s_stack[top++] = i;
        }

        /// <summary>Marks every node reachable from <see cref="s_deps"/> with a fresh epoch; returns it.</summary>
        private static int MarkAncestors()
        {
            int epoch = ++s_epoch;
            int top = 0;
            for (int k = 0; k < s_deps.Count; k++)
            {
                int d = Resolve(s_deps[k]);
                if (d >= 0) Push(ref top, d);
            }
            while (top > 0)
            {
                int i = s_stack[--top];
                ref Node n = ref s_nodes[i];
                if (n.Mark == epoch) continue;
                n.Mark = epoch;
                for (int k = 0; k < n.DepCount; k++)
                {
                    int d = Resolve(GetDep(ref n, k));
                    if (d >= 0 && s_nodes[d].Mark != epoch) Push(ref top, d);
                }
            }
            return epoch;
        }

        /// <summary>The logical dependencies of a new job (into <see cref="s_deps"/>).</summary>
        private static void ComputeDeps(WorldState? s, bool tracked, in ComponentAccess access, JobHandle dependsOn)
        {
            s_deps.Clear();
            int d = Find(dependsOn);
            if (d >= 0) s_deps.Add(Ref(d));
            if (!tracked || s == null) return;
            if (Resolve(s.LastAll) >= 0) s_deps.Add(s.LastAll);
            if (access.IsEverything)
            {
                for (int i = s.Head; i >= 0; i = s_nodes[i].Next)
                    if (s_nodes[i].Kind == KindTracked) s_deps.Add(Ref(i));
                return;
            }
            for (int k = 0; k < access.ReadCount; k++)
            {
                int t = access.GetRead(k);
                if (t < s.Writer.Length && Resolve(s.Writer[t]) >= 0) s_deps.Add(s.Writer[t]);
            }
            for (int k = 0; k < access.WriteCount; k++)
            {
                int t = access.GetWrite(k);
                if (t >= s.Writer.Length) continue;
                if (Resolve(s.Writer[t]) >= 0) s_deps.Add(s.Writer[t]);
                List<long>? readers = s.Readers[t];
                if (readers == null) continue;
                foreach (long r in readers) if (Resolve(r) >= 0) s_deps.Add(r);
            }
        }

        private static bool Conflicts(ref Node n, in ComponentAccess access)
            => n.Everything != 0 || access.IsEverything || n.Access.ConflictsWith(access);

        /// <summary>A type both sets touch with at least one write (0 when one side is "everything").</summary>
        private static int ConflictType(in ComponentAccess a, in ComponentAccess b, out bool aWrites)
        {
            for (int k = 0; k < a.WriteCount; k++)
            {
                int t = a.GetWrite(k);
                if (b.WritesIndex(t) || b.ReadsIndex(t)) { aWrites = true; return t; }
            }
            for (int k = 0; k < a.ReadCount; k++)
            {
                int t = a.GetRead(k);
                if (b.WritesIndex(t)) { aWrites = false; return t; }
            }
            aWrites = !a.IsEverything ? a.WriteCount > 0 : true;
            return 0;
        }

        private static string Describe(ref Node n)
        {
            string name = SafetyNames.Get(n.NameId);
            return n.Kind == KindUntracked ? name + " (scheduled with NativeJobs.Schedule, which the world does not track)" : name;
        }

        // ------------------------------------------------------------------ scheduling

        /// <summary>
        /// Before a job starts: reads the lookups and command buffers of its struct (and marks its lookups as running in a
        /// job), checks them against the declared access of a world job, and checks that no uncompleted job the world's
        /// tracker does not order it after conflicts with it. <paramref name="w"/> = null for an untracked job.
        /// </summary>
        public static void BeforeSchedule<TBody>(ref TBody body, bool hasBody, WorldData* w, in ComponentAccess access, JobHandle dependsOn, int nameId, SafetyScan* scan)
        {
            if (hasBody) SafetyLayoutBuilder.Scan(ref body, scan, markInJob: true);
            SystemAccessRecorder? rec = SystemAccessRecorder.Current;
            if (w != null)
            {
                rec?.Access(w, access);
                rec?.Lookups(scan);
                if (!access.IsEverything)
                {
                    for (int i = 0; i < scan->LookupCount; i++)
                    {
                        if (scan->LookupWorld[i] != (long)w) continue;
                        int t = scan->LookupType[i];
                        bool ro = (scan->LookupFlags[i] & LookupSafety.ReadOnly) != 0;
                        if (ro ? access.ReadsIndex(t) || access.WritesIndex(t) : access.WritesIndex(t)) continue;
                        throw new InvalidOperationException(ro
                            ? $"Job safety: {SafetyNames.Get(nameId)} reads {SafetyNames.Type(t)} through a read-only lookup, but its ComponentAccess does not declare {SafetyNames.Type(t)}. Add ComponentAccess.Read<{SafetyNames.Type(t)}>() (AndRead), so that it waits for the jobs that write it."
                            : $"Job safety: {SafetyNames.Get(nameId)} holds a writable lookup of {SafetyNames.Type(t)}, but its ComponentAccess does not write {SafetyNames.Type(t)}. Add ComponentAccess.Write<{SafetyNames.Type(t)}>() (AndWrite), or create the lookup read-only (GetComponentLookup<{SafetyNames.Type(t)}>(readOnly: true)) if the job only reads it.");
                    }
                }
            }
            WorldData* target = w != null ? w : scan->LookupCount > 0 ? (WorldData*)scan->LookupWorld[0] : null;
            if (target == null) return;
            ComponentAccess mine = w != null ? access : scan->AccessFor(target);
            if (w == null && mine.IsEverything) return; // untracked and no lookup of that world... (cannot happen) or nothing to check
            lock (s_lock)
            {
                WorldState? s = StateOf(target);
                if (s == null || s.Count == 0) return;
                if (w != null && s.Untracked == 0) return; // the tracker orders a world job after every conflicting world job
                s_tmp.Clear();
                for (int i = s.Head; i >= 0; i = s_nodes[i].Next)
                {
                    ref Node n = ref s_nodes[i];
                    if (w != null && n.Kind != KindUntracked) continue;
                    if (Conflicts(ref n, mine)) s_tmp.Add(i);
                }
                if (s_tmp.Count == 0) return;
                ComputeDeps(s, w != null, mine, dependsOn);
                int epoch = MarkAncestors();
                foreach (int i in s_tmp)
                {
                    ref Node n = ref s_nodes[i];
                    if (n.Mark == epoch) continue;
                    int t = ConflictType(mine, n.Access, out bool mineWrites);
                    string what = t == 0 ? "touches every component type" : (mineWrites ? "writes " : "reads ") + SafetyNames.Type(t);
                    string theirs = n.Everything != 0 || t == 0 ? "touches every component type" : (n.Access.WritesIndex(t) ? "writes it" : "reads it");
                    throw new InvalidOperationException(
                        $"Job safety: cannot schedule {SafetyNames.Get(nameId)}: it {what}, and {Describe(ref n)}, scheduled before and not completed, {theirs}. " +
                        $"{SafetyNames.Get(nameId)} does not depend on it: pass its JobHandle as dependsOn (JobHandle.CombineDependencies for several), or complete it first.");
                }
            }
        }

        /// <summary>
        /// After a job was created: registers its node. <paramref name="w"/> = null for an untracked job (its world, if any,
        /// comes from its lookups). <paramref name="query"/> adds the query's types to what structural changes check.
        /// </summary>
        public static void AfterSchedule(JobHandle h, WorldData* w, in ComponentAccess access, QueryData* query, JobHandle dependsOn, int nameId, SafetyScan* scan)
        {
            if (h._job == null) return;
            WorldData* target = w != null ? w : scan->LookupCount > 0 ? (WorldData*)scan->LookupWorld[0] : null;
            lock (s_lock)
            {
                WorldState? s = target != null ? GetState(target) : null;
                bool tracked = w != null;
                ComponentAccess mine = tracked ? access : target != null ? scan->AccessFor(target) : default;
                ComputeDeps(s, tracked, mine, dependsOn);
                int i = NewNode();
                ref Node n = ref s_nodes[i];
                n.Job = (long)h._job;
                n.Gen = h._generation;
                n.NameId = nameId;
                n.Kind = tracked ? KindTracked : target != null ? KindUntracked : KindGlue;
                n.World = (IntPtr)target;
                n.Access = mine;
                n.Everything = (byte)(tracked && access.IsEverything ? 1 : 0);
                for (int k = 0; k < scan->EcbCount; k++) n.Ecb[n.EcbCount++] = scan->Ecb[k];
                if (n.EcbCount > 0) s_ecbNodes++;
                foreach (long d in s_deps) AddDep(i, d);
                s_byHandle[(n.Job, n.Gen)] = i;
                if (s == null)
                {
                    s_glue++;
                    if (s_glue > s_glueLimit) PruneGlue();
                    return;
                }
                // what structural changes look at: its access, plus the types its query matches on
                if (n.Everything != 0) n.TouchAll = 1;
                for (int k = 0; k < mine.ReadCount; k++) AddTouch(ref n, mine.GetRead(k));
                for (int k = 0; k < mine.WriteCount; k++) AddTouch(ref n, mine.GetWrite(k));
                if (query != null)
                {
                    QueryDesc* d = &query->Desc;
                    if (d->AllCount == 0 && d->AnyCount == 0 && d->DisabledCount == 0 && d->PresentCount == 0) n.TouchAll = 1;
                    for (int k = 0; k < d->AllCount; k++) AddTouch(ref n, d->GetAll(k));
                    for (int k = 0; k < d->AnyCount; k++) AddTouch(ref n, d->GetAny(k));
                    for (int k = 0; k < d->DisabledCount; k++) AddTouch(ref n, d->GetDisabled(k));
                    for (int k = 0; k < d->PresentCount; k++) AddTouch(ref n, d->GetPresent(k));
                    for (int k = 0; k < query->FilterCount; k++) AddTouch(ref n, query->FilterType[k]);
                }
                EnsureTypes(s, Math.Max(MaxType(mine), 1));
                Link(s, i);
                Count(s, ref n, +1);
                if (!tracked)
                {
                    s.Untracked++;
                    return;
                }
                // the world's order: later world jobs come after this one where they conflict with it
                long me = Ref(i);
                if (access.IsEverything)
                {
                    s.LastAll = me;
                    Array.Clear(s.Writer, 0, s.Writer.Length);
                    foreach (List<long>? list in s.Readers) list?.Clear();
                    return;
                }
                for (int k = 0; k < access.ReadCount; k++)
                {
                    int t = access.GetRead(k);
                    List<long> list = s.Readers[t] ??= new List<long>();
                    if (list.Count >= 32) list.RemoveAll(r => Resolve(r) < 0);
                    list.Add(me);
                }
                for (int k = 0; k < access.WriteCount; k++)
                {
                    int t = access.GetWrite(k);
                    s.Writer[t] = me;
                    s.Readers[t]?.Clear();
                }
            }
        }

        private static void AddTouch(ref Node n, int type)
        {
            if (n.TouchAll != 0) return;
            for (int k = 0; k < n.TouchCount; k++) if (n.Touch[k] == type) return;
            if (n.TouchCount == MaxTouch)
            {
                n.TouchAll = 1;
                return;
            }
            n.Touch[n.TouchCount++] = type;
        }

        /// <summary>Glue nodes (combined handles, jobs of no world) that lead to no uncompleted node are dropped.</summary>
        private static void PruneGlue()
        {
            for (int i = 0; i < s_high; i++)
            {
                ref Node n = ref s_nodes[i];
                if (n.InUse == 0 || n.Kind != KindGlue || !IsDone(ref n)) continue;
                bool live = false;
                for (int k = 0; k < n.DepCount && !live; k++) live = Resolve(GetDep(ref n, k)) >= 0;
                if (!live) Free(i);
            }
            if (s_glue > s_glueLimit / 2) s_glueLimit *= 2;
        }

        /// <summary>A combined handle: completing it completes (releases) every input.</summary>
        public static void Combine(JobHandle h, JobHandle* inputs, int count)
        {
            if (h._job == null) return;
            lock (s_lock)
            {
                if (Find(h) >= 0) return;
                int i = NewNode();
                ref Node n = ref s_nodes[i];
                n.Job = (long)h._job;
                n.Gen = h._generation;
                n.Kind = KindGlue;
                for (int k = 0; k < count; k++)
                {
                    int d = Find(inputs[k]);
                    if (d >= 0) AddDep(i, Ref(d));
                }
                s_byHandle[(n.Job, n.Gen)] = i;
                s_glue++;
                if (s_glue > s_glueLimit) PruneGlue();
            }
        }

        // ------------------------------------------------------------------ completing

        /// <summary><see cref="JobHandle.Complete"/>: the job and everything it depends on are completed.</summary>
        public static void Release(JobHandle h)
        {
            if (h._job == null) return;
            lock (s_lock)
            {
                int i = Find(h);
                if (i >= 0) ReleaseWalk(i);
            }
        }

        /// <summary>After world sync points: releases the finished world jobs that <paramref name="access"/> conflicts with (all with an empty set).</summary>
        public static void AfterComplete(WorldData* w, in ComponentAccess access)
        {
            if (w->Safety == null || w->Safety->Nodes == 0) return;
            lock (s_lock)
            {
                WorldState? s = StateOf(w);
                if (s == null) return;
                s_tmp.Clear();
                for (int i = s.Head; i >= 0; i = s_nodes[i].Next)
                {
                    ref Node n = ref s_nodes[i];
                    if (n.Kind == KindTracked && IsDone(ref n) && Conflicts(ref n, access)) s_tmp.Add(i);
                }
                foreach (int i in s_tmp) ReleaseWalk(i);
            }
        }

        /// <summary>
        /// After a structural change (or a main-thread write that syncs one type) waited for the world jobs that touch
        /// <paramref name="mask"/> or <paramref name="extra"/>: releases them, and throws when a job the world does not
        /// track (so nobody waited for it) touches those types.
        /// </summary>
        public static void AfterSync(WorldData* w, ulong* mask, int words, int extra, bool structural)
        {
            if (structural) { SystemAccessRecorder? r = SystemAccessRecorder.Current; if (r != null && r.World == w) r.Structural = true; }
            if (w->Safety == null || w->Safety->Nodes == 0) return;
            lock (s_lock)
            {
                WorldState? s = StateOf(w);
                if (s == null) return;
                s_tmp.Clear();
                for (int i = s.Head; i >= 0; i = s_nodes[i].Next)
                {
                    ref Node n = ref s_nodes[i];
                    if (n.Kind == KindTracked && IsDone(ref n) && Touches(ref n, mask, words, extra)) s_tmp.Add(i);
                }
                foreach (int i in s_tmp) ReleaseWalk(i);
                if (s.Untracked == 0) return;
                for (int i = s.Head; i >= 0; i = s_nodes[i].Next)
                {
                    ref Node n = ref s_nodes[i];
                    if (n.Kind != KindUntracked || !Touches(ref n, mask, words, extra)) continue;
                    int t = 0;
                    for (int k = 0; k < n.TouchCount && t == 0; k++)
                        if (n.Touch[k] == extra || ((n.Touch[k] >> 6) < words && (mask[n.Touch[k] >> 6] & (1UL << (n.Touch[k] & 63))) != 0)) t = n.Touch[k];
                    throw new InvalidOperationException(
                        $"Job safety: {(structural ? "a structural change" : "a main-thread write")} touches {(t == 0 ? "the types" : SafetyNames.Type(t))} while {Describe(ref n)}, which " +
                        $"uses {(t == 0 ? "them" : "it")} through a lookup, has not been completed. The world does not wait for such jobs: complete its JobHandle first.");
                }
            }
        }

        private static bool Touches(ref Node n, ulong* mask, int words, int extra)
        {
            if (n.Everything != 0 || n.TouchAll != 0) return true;
            for (int k = 0; k < n.TouchCount; k++)
            {
                int t = n.Touch[k];
                if (t == extra || ((t >> 6) < words && (mask[t >> 6] & (1UL << (t & 63))) != 0)) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ main-thread checks

        /// <summary>Main-thread (non-job) read of <paramref name="type"/>: no uncompleted job of the world may write it.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void MainRead(WorldData* w, int type)
        {
            SystemAccessRecorder? r = SystemAccessRecorder.Current;
            if (r != null) r.Read(w, type);
            if (SafetyChecks.Blocked(w, type, write: false)) ThrowMain(w, type, write: false);
        }

        /// <summary>Main-thread (non-job) write of <paramref name="type"/>: no uncompleted job of the world may read or write it.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void MainWrite(WorldData* w, int type)
        {
            SystemAccessRecorder? r = SystemAccessRecorder.Current;
            if (r != null) r.Write(w, type);
            if (SafetyChecks.Blocked(w, type, write: true)) ThrowMain(w, type, write: true);
        }

        private static void MainTouch(WorldData* w, int type)
        {
            SystemAccessRecorder? r = SystemAccessRecorder.Current;
            if (r != null) r.Read(w, type);
            if (SafetyChecks.Blocked(w, type, write: true)) ThrowMain(w, type, write: true);
        }

        /// <summary><see cref="MainRun{TBody}(WorldData*, QueryData*, int, int, int, int, ref TBody)"/> for jobs over five or six components.</summary>
        public static void MainRun<TBody>(WorldData* w, QueryData* query, int w1, int w2, int w3, int w4, int w5, int w6, ref TBody body)
        {
            if (w != null)
            {
                if (w5 > 0) MainTouch(w, w5);
                if (w6 > 0) MainTouch(w, w6);
            }
            MainRun(w, query, w1, w2, w3, w4, ref body);
        }

        /// <summary>
        /// A blocking run (ForEach, RunChunks, ScheduleParallel*, ParallelFor) on the calling thread and its helpers: the
        /// query's types are read, <paramref name="w1"/>..<paramref name="w4"/> (0 = none) written, and the lookups of the
        /// job struct read or written; no uncompleted job may conflict with any of them.
        /// </summary>
        public static void MainRun<TBody>(WorldData* w, QueryData* query, int w1, int w2, int w3, int w4, ref TBody body)
        {
            SafetyScan scan;
            scan.LookupCount = 0;
            scan.EcbCount = 0;
            SafetyLayoutBuilder.Scan(ref body, &scan, markInJob: false);
            if (w != null)
            {
                // ForEach parameters: checked as writes (the loop passes them by ref and bumps their change versions), but
                // recorded for a system as reads, as SystemDesc.FromQuery declares them; a system declares Write<T>() for
                // the ones it changes, which the recorder cannot tell apart
                if (w1 > 0) MainTouch(w, w1);
                if (w2 > 0) MainTouch(w, w2);
                if (w3 > 0) MainTouch(w, w3);
                if (w4 > 0) MainTouch(w, w4);
                if (query != null)
                {
                    QueryDesc* d = &query->Desc;
                    for (int i = 0; i < d->AllCount; i++) MainRead(w, d->GetAll(i));
                    for (int i = 0; i < d->AnyCount; i++) MainRead(w, d->GetAny(i));
                    for (int i = 0; i < d->DisabledCount; i++) MainRead(w, d->GetDisabled(i));
                    for (int i = 0; i < d->PresentCount; i++) MainRead(w, d->GetPresent(i));
                    for (int i = 0; i < query->FilterCount; i++) MainRead(w, query->FilterType[i]);
                }
            }
            for (int i = 0; i < scan.LookupCount; i++)
            {
                var lw = (WorldData*)scan.LookupWorld[i];
                if ((scan.LookupFlags[i] & LookupSafety.ReadOnly) != 0) MainRead(lw, scan.LookupType[i]);
                else MainWrite(lw, scan.LookupType[i]);
            }
        }

        /// <summary>A lookup created on a system's thread counts as an access of the system.</summary>
        public static void LookupCreated(WorldData* w, int type, bool readOnly)
        {
            SystemAccessRecorder? r = SystemAccessRecorder.Current;
            if (r == null) return;
            if (readOnly) r.Read(w, type); else r.Write(w, type);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ThrowMain(WorldData* w, int type, bool write)
        {
            string job = "a job";
            lock (s_lock)
            {
                WorldState? s = StateOf(w);
                if (s != null)
                {
                    for (int i = s.Head; i >= 0; i = s_nodes[i].Next)
                    {
                        ref Node n = ref s_nodes[i];
                        if (n.Everything != 0 || n.Access.WritesIndex(type) || (write && n.Access.ReadsIndex(type)))
                        {
                            job = Describe(ref n);
                            break;
                        }
                    }
                }
            }
            string ty = SafetyNames.Type(type);
            throw new InvalidOperationException(
                $"Job safety: cannot {(write ? "write" : "read")} {ty} outside a job: {job}, scheduled and not completed, " +
                $"{(write ? "reads or writes" : "writes")} it. Complete its JobHandle, or call world.CompleteJobs(ComponentAccess.{(write ? "Write" : "Read")}<{ty}>()) first.");
        }

        // ------------------------------------------------------------------ command buffers

        /// <summary>Playback or dispose of a command buffer: no uncompleted job may still record into it.</summary>
        public static void CheckCommandBuffer(void* data, bool dispose)
        {
            if (Volatile.Read(ref s_ecbNodes) == 0 || data == null) return;
            lock (s_lock)
            {
                for (int i = 0; i < s_high; i++)
                {
                    ref Node n = ref s_nodes[i];
                    if (n.InUse == 0 || n.EcbCount == 0) continue;
                    for (int k = 0; k < n.EcbCount; k++)
                    {
                        if (n.Ecb[k] != (long)data) continue;
                        throw new InvalidOperationException(
                            $"Job safety: cannot {(dispose ? "dispose" : "play back")} the command buffer: {Describe(ref n)}, which records into it, " +
                            "has not been completed. Complete its JobHandle first (in a system: ctx.AddJobHandleForProducer).");
                    }
                }
            }
        }

        // ------------------------------------------------------------------ worlds

        /// <summary>Before a world is disposed: jobs it does not track (so it cannot wait for them) must be completed.</summary>
        public static void BeforeDisposeWorld(WorldData* w)
        {
            if (w->Safety == null) return;
            lock (s_lock)
            {
                WorldState? s = StateOf(w);
                if (s == null || s.Untracked == 0) return;
                for (int i = s.Head; i >= 0; i = s_nodes[i].Next)
                {
                    ref Node n = ref s_nodes[i];
                    if (n.Kind != KindUntracked) continue;
                    throw new InvalidOperationException(
                        $"Job safety: cannot dispose the world: {Describe(ref n)} holds a lookup of it and has not been completed. Complete its JobHandle first.");
                }
            }
        }

        /// <summary>After the world's jobs finished, before its memory is freed: drops its nodes and counters.</summary>
        public static void DisposeWorld(WorldData* w)
        {
            if (w->Safety == null) return;
            lock (s_lock)
            {
                WorldState? s = StateOf(w);
                if (s != null)
                {
                    while (s.Head >= 0) ReleaseWalk(s.Head);
                    foreach (IntPtr p in s.Retired) RawMem.Free((void*)p);
                    RawMem.Free(s.Counters->Table);
                    RawMem.Free(s.Counters);
                    s_worlds.Remove((IntPtr)w);
                }
                w->Safety = null;
            }
        }

        /// <summary>Uncompleted jobs registered for the world (tests and diagnostics).</summary>
        public static int CountFor(WorldData* w)
        {
            lock (s_lock) return StateOf(w)?.Count ?? 0;
        }
    }
#endif
}
