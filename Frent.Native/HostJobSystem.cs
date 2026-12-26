using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Frent.Native
{
    /// <summary>
    /// Lets the job system of the engine that hosts the worlds (Unity's C# Job System, through the com.frent.native package)
    /// run jobs on a <see cref="NativeWorld"/> as safely as the world's own jobs. The engine schedules with its own handles,
    /// which the world's dependency tracker cannot see, so the two sides tell each other three things:
    /// <list type="bullet">
    /// <item>the host calls <see cref="BeforeSchedule"/>, then schedules, then calls <see cref="JobsRunning"/>;</item>
    /// <item>while host jobs may be running, the world calls <see cref="Complete"/> before everything on the main thread that
    /// must not overlap them: a structural change, a command buffer playback, a dispose, a component read or write, a
    /// main-thread query loop, and a job of this library that conflicts with them;</item>
    /// <item>the host calls <see cref="JobsCompleted"/> once none of its jobs uses the world any more.</item>
    /// </list>
    /// A plain .NET program never connects a host and pays nothing for this. Main thread only, except where noted.
    /// </summary>
    public abstract class HostJobSystem
    {
        private static HostJobSystem? s_current;

        /// <summary>The connected host, or null (plain .NET).</summary>
        public static HostJobSystem? Current => s_current;

        /// <summary>
        /// Connects <paramref name="host"/> for every world of the process. A second host replaces the first one, which must
        /// have no job left on any world.
        /// </summary>
        public static void Connect(HostJobSystem host)
        {
            s_current = host ?? throw new ArgumentNullException(nameof(host));
            _ = TypeRegistry.Epoch; // starts the state that Burst code shares with this code
        }

        /// <summary>
        /// Gives the host a second entrance for callers without a managed runtime: in Unity, Burst code that touches a world
        /// on the main thread. It does what <see cref="Complete"/> does. Call it right after <see cref="Connect"/>. It also
        /// registers the component types that this library itself uses, because Burst code can only look them up.
        /// </summary>
        public static unsafe void SetNativeComplete(delegate* unmanaged[Cdecl]<NativeWorld*, ComponentAccess*, void> complete)
        {
            SharedState.Data.HostComplete = complete;
            _ = ComponentType<Prefab>.Value;
            _ = ComponentType<LinkedEntityGroup>.Value;
            _ = ComponentType<CleanupEntity>.Value;
            _ = ComponentType<Transforms.LocalTransform>.Value;
            _ = ComponentType<Transforms.LocalToWorld>.Value;
            _ = ComponentType<Transforms.PostTransformMatrix>.Value;
            _ = ComponentType<Transforms.Parent>.Value;
            _ = ComponentType<Transforms.PreviousParent>.Value;
            _ = ComponentType<Transforms.Child>.Value;
            _ = ComponentType<Transforms.Static>.Value;
        }

        /// <summary>
        /// What the host keeps with <paramref name="world"/>, or null: native memory of its own, which it frees in
        /// <see cref="WorldDisposing"/>.
        /// </summary>
        public static unsafe void* GetState(NativeWorld world) => world._data->HostState;

        /// <summary>Sets <see cref="GetState"/>. The host then hears of the world's dispose (<see cref="Watch"/>).</summary>
        public static unsafe void SetState(NativeWorld world, void* state)
        {
            world._data->HostState = state;
            Watch(world);
        }

        /// <summary>
        /// Completes the host's jobs on <paramref name="world"/> that conflict with <paramref name="access"/>: the writers of
        /// its read types, the readers and writers of its written types, and every job when it is
        /// <see cref="ComponentAccess.IsEverything"/> (a structural change or a dispose). Called on the thread that touches the
        /// world, normally the main thread.
        /// </summary>
        protected internal abstract void Complete(NativeWorld world, in ComponentAccess access);

        /// <summary>
        /// The world is about to free its memory. Every host job was completed by a <see cref="Complete"/> call before; drop
        /// what the host keeps about the world. Called only for worlds that <see cref="Watch"/> or <see cref="JobsRunning"/>
        /// was called for.
        /// </summary>
        protected internal virtual void WorldDisposing(NativeWorld world) { }

        /// <summary>
        /// Call before scheduling a host job that touches <paramref name="access"/>: waits for the world's own .NET jobs that
        /// conflict with it and rethrows their errors. Cheap when none is running.
        /// </summary>
        public static unsafe void BeforeSchedule(NativeWorld world, in ComponentAccess access)
        {
            WorldData* w = world._data;
            if (w->Jobs == null || Volatile.Read(ref w->Jobs->InFlight) <= w->HostJobs) return;
            bool managed = false;
            CompleteOwn(w, access, ref managed);
            if (!managed) SharedState.CompleteOwnJobs(w, access);
        }

        [BurstDiscard]
        private static unsafe void CompleteOwn(WorldData* w, in ComponentAccess access, ref bool managed)
        {
            managed = true;
            JobSync.CompleteOwnConflicting(w, access);
        }

        /// <summary>
        /// The host keeps something about <paramref name="world"/>, so it wants to hear of its dispose
        /// (<see cref="WorldDisposing"/>), whether a host job ever runs on it or not.
        /// </summary>
        public static unsafe void Watch(NativeWorld world) => JobSync.GetOrCreate(world._data)->HostSeen = 1;

        /// <summary>
        /// The world has host jobs that may still run: from now on it calls <see cref="Complete"/> where they must be done
        /// first. No-op when it already does.
        /// </summary>
        public static unsafe void JobsRunning(NativeWorld world)
        {
            CheckConnected();
            WorldData* w = world._data;
            JobTracker* t = JobSync.GetOrCreate(w);
            t->HostSeen = 1;
            if (w->HostJobs != 0) return;
            w->HostJobs = 1;
            Interlocked.Increment(ref t->InFlight); // tables the main thread replaces meanwhile are retired, not freed
        }

        [BurstDiscard]
        private static void CheckConnected()
        {
            if (s_current == null) throw new InvalidOperationException("No host job system is connected (HostJobSystem.Connect).");
        }

        /// <summary>No host job uses the world any more. No-op when none was announced.</summary>
        public static unsafe void JobsCompleted(NativeWorld world)
        {
            WorldData* w = world._data;
            if (w->HostJobs == 0) return;
            w->HostJobs = 0;
            Interlocked.Decrement(ref w->Jobs->InFlight);
            JobSync.FreeRetiredWhenIdle(w);
        }

        /// <summary>True while the world's host jobs may still run (see <see cref="JobsRunning"/>).</summary>
        public static unsafe bool HasJobs(NativeWorld world) => HostSync.Running(world._data);
    }

    /// <summary>The world's side of <see cref="HostJobSystem"/>: completes host jobs before main-thread work that conflicts with them.</summary>
    internal static unsafe class HostSync
    {
        /// <summary>True while host jobs may run.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Running(WorldData* w) => w->HostJobs != 0;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Complete(WorldData* w, in ComponentAccess access)
        {
            bool managed = false;
            CompleteManaged(w, access, ref managed);
            if (managed || SharedState.Data.HostComplete == null) return;
            var world = new NativeWorld(w);
            fixed (ComponentAccess* a = &access) SharedState.Data.HostComplete(&world, a);
        }

        [BurstDiscard]
        private static void CompleteManaged(WorldData* w, in ComponentAccess access, ref bool managed)
        {
            managed = true;
            HostJobSystem.Current?.Complete(new NativeWorld(w), access);
        }

        /// <summary>Before a structural change (or anything else that must not overlap any job).</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void CompleteAll(WorldData* w) => Complete(w, ComponentAccess.Everything);

        /// <summary>Before the main thread reads a component of type <paramref name="type"/>.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Read(WorldData* w, int type)
        {
            if (type <= 0) return;
            var access = default(ComponentAccess);
            access.AddReadIndexInternal(type);
            Complete(w, access);
        }

        /// <summary>Before the main thread reads a <typeparamref name="T"/>.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Read<T>(WorldData* w) where T : unmanaged => Read(w, ComponentType<T>.Value.TypeIndex);

        /// <summary>Before the main thread writes a <typeparamref name="T"/>.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Write<T>(WorldData* w) where T : unmanaged => Write(w, ComponentType<T>.Value.TypeIndex);

        /// <summary>Before the main thread writes a component of type <paramref name="type"/>.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Write(WorldData* w, int type)
        {
            if (type <= 0) return;
            var access = default(ComponentAccess);
            access.AddWriteIndexInternal(type);
            Complete(w, access);
        }

        /// <summary>Before the main thread gets spans over these columns; bit i of <paramref name="readOnly"/> set = column i + 1 is only read.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Columns(WorldData* w, int readOnly, int t1, int t2 = 0, int t3 = 0, int t4 = 0, int t5 = 0, int t6 = 0)
        {
            int* types = stackalloc int[6] { t1, t2, t3, t4, t5, t6 };
            var access = default(ComponentAccess);
            for (int i = 0; i < 6; i++)
            {
                if (types[i] <= 0) continue;
                if ((readOnly >> i & 1) != 0) access.AddReadIndexInternal(types[i]);
                else access.AddWriteIndexInternal(types[i]);
            }
            if (!access.IsEverything) Complete(w, access);
        }

        /// <summary>
        /// Before the calling thread walks <paramref name="q"/> and writes the given types (0 = none); the query's other types
        /// count as reads.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Run(WorldData* w, QueryData* q, int t1, int t2 = 0, int t3 = 0, int t4 = 0, int t5 = 0, int t6 = 0)
        {
            var access = default(ComponentAccess);
            if (AddQuery(ref access, q))
            {
                if (t1 > 0) access.AddWriteIndexInternal(t1);
                if (t2 > 0) access.AddWriteIndexInternal(t2);
                if (t3 > 0) access.AddWriteIndexInternal(t3);
                if (t4 > 0) access.AddWriteIndexInternal(t4);
                if (t5 > 0) access.AddWriteIndexInternal(t5);
                if (t6 > 0) access.AddWriteIndexInternal(t6);
            }
            Complete(w, access);
        }

        /// <summary>Before the calling thread gets whole chunks of <paramref name="q"/>: any of its All and Any types may be written.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Chunks(WorldData* w, QueryData* q)
        {
            Complete(w, ComponentAccess.FromChunkJob(q->Desc));
        }

        /// <summary>Before the calling thread counts or lists the entities of <paramref name="q"/>: it reads the filtered enable bits only.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Entities(WorldData* w, QueryData* q)
        {
            var access = default(ComponentAccess);
            for (int i = 0; i < q->FilterCount; i++) access.AddReadIndexInternal(q->FilterType[i]);
            if (q->HasEnableableAny != 0)
                for (int i = 0; i < q->Desc.AnyCount; i++) access.AddReadIndexInternal(q->Desc.GetAny(i));
            if (!access.IsEverything) Complete(w, access);
        }

        /// <summary>Before a job of this library with <paramref name="access"/> over <paramref name="q"/> (nullable) starts.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void BeforeOwnJob(WorldData* w, in ComponentAccess access, QueryData* q)
        {
            ComponentAccess all = access;
            if (!all.IsEverything && q != null) AddQuery(ref all, q);
            Complete(w, all);
        }

        /// <summary>Adds the query's types; false (and <see cref="ComponentAccess.Everything"/>) when they do not fit the set.</summary>
        private static bool AddQuery(ref ComponentAccess access, QueryData* q)
        {
            QueryDesc* d = &q->Desc;
            int types = d->AllCount + d->AnyCount + d->DisabledCount + d->PresentCount + d->NoneCount;
            if (access.ReadCount + access.WriteCount + types > ComponentAccess.MaxTypes)
            {
                access = ComponentAccess.Everything;
                return false;
            }
            access.AddQuery(*d);
            return true;
        }
    }
}
