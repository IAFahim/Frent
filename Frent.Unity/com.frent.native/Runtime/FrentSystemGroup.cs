using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Jobs;
using Unity.Profiling;

namespace Frent.Native.UnityBridge
{
    using JobHandle = global::Unity.Jobs.JobHandle;

    /// <summary>
    /// A system that runs on Unity's job system: once per frame <see cref="OnUpdate"/> is called on the main thread,
    /// schedules its jobs with <see cref="FrentSystemContext.Dependency"/> as their input dependency, and returns the
    /// handle of its last job. Implement it on a struct; state in the struct persists between frames.
    /// </summary>
    public interface IFrentJobSystem
    {
        /// <summary>Main thread, once, when the system is added: build queries and capture component types here.</summary>
        void OnCreate(ref FrentSystemContext context);

        /// <summary>
        /// Main thread, once per frame: schedule jobs that depend on <see cref="FrentSystemContext.Dependency"/> and return
        /// the handle that completes when all of them are done (or <c>context.Dependency</c> when nothing was scheduled).
        /// Touch only what the system's <see cref="SystemDesc"/> declares; record structural changes in
        /// <see cref="FrentSystemContext.CommandBuffer"/>. With <c>[BurstCompile]</c> on it and on the struct, the
        /// group runs it as Burst code (the struct must be internal or public and hold no managed field).
        /// </summary>
        JobHandle OnUpdate(ref FrentSystemContext context);

        /// <summary>Main thread, once, when the group is disposed, after every job completed.</summary>
        void OnDestroy(ref FrentSystemContext context);
    }

    /// <summary>What a <see cref="IFrentJobSystem"/> gets on each call.</summary>
    public struct FrentSystemContext
    {
        /// <summary>The world the group runs on.</summary>
        public NativeWorld World;

        /// <summary>This system's id: pass it to <see cref="SystemDesc.After"/> of systems added later.</summary>
        public SystemId System;

        /// <summary>
        /// What the system declared. Pass it to <c>job.ScheduleParallel(query, context.Access, context.Dependency)</c> so that
        /// the job safety checks use the same access as the dependency graph.
        /// </summary>
        public SystemDesc Access;

        /// <summary>
        /// The jobs of every system this one depends on (conflicting systems added earlier, and <c>After</c>), plus the
        /// group's input dependency. Schedule the system's first jobs with it.
        /// </summary>
        public JobHandle Dependency;

        /// <summary>
        /// This system's command buffer. Record from jobs through <c>AsParallelWriter()</c> (sort key = chunk index) or on
        /// the main thread in <see cref="IFrentJobSystem.OnUpdate"/>. Played back at the group's sync point, after every job,
        /// in system registration order. Do not dispose it.
        /// </summary>
        public EntityCommandBuffer CommandBuffer;

        /// <summary>The frame's delta time passed to <see cref="FrentSystemGroup.Update"/>.</summary>
        public float DeltaTime;

        /// <summary>The world's <see cref="NativeWorld.GlobalVersion"/> at this system's previous update (0 before the first).</summary>
        public uint LastSystemVersion;
    }

    /// <summary>
    /// Runs <see cref="IFrentJobSystem"/>s as Unity jobs chained with <see cref="JobHandle"/> dependencies. The dependency
    /// graph is Frent.Native's own: each system is registered with its <see cref="SystemDesc"/> in a
    /// <see cref="SystemScheduler"/>, which is only used for its graph (conflicting systems run in registration order, the
    /// others at the same time, explicit <c>After</c> edges, transitively reduced). The scheduler's own .NET thread-pool
    /// runner is never started.
    /// <para>
    /// Each frame: <see cref="Update"/> calls every system's <see cref="IFrentJobSystem.OnUpdate"/> in registration order
    /// on the main thread, each with the combined handles of its dependencies; the jobs run on Unity's workers.
    /// <see cref="CompleteAndPlayBack"/> (the sync point) completes them and plays every system's command buffer back in
    /// registration order. <see cref="FrentWorldBehaviour"/> does both for you.
    /// </para>
    /// <para>
    /// An exclusive system (<see cref="SystemDesc.Exclusive"/>) is a sync point inside the frame: the group completes its
    /// dependencies (every system added before it) before calling it, so it may change the world's structure directly on
    /// the main thread.
    /// </para>
    /// </summary>
    public sealed class FrentSystemGroup : IDisposable
    {
        abstract class SystemBox
        {
            public SystemId Id;
            public SystemDesc Access;
            public EntityCommandBuffer CommandBuffer;
            public JobHandle Handle;
            public uint LastSystemVersion;
            public SystemId[] Dependencies;
            public ProfilerMarker Marker;
            public abstract Type Type { get; }
            public abstract void Create(ref FrentSystemContext context);
            public abstract JobHandle Update(ref FrentSystemContext context);
            public abstract void Destroy(ref FrentSystemContext context);
        }

        sealed class SystemBox<T> : SystemBox where T : struct, IFrentJobSystem
        {
            public T System;
            readonly unsafe void* burstUpdate = FrentBurstSystems.Compile<T>();
            public override Type Type => typeof(T);
            public override void Create(ref FrentSystemContext context) => System.OnCreate(ref context);
            public override unsafe JobHandle Update(ref FrentSystemContext context)
                => burstUpdate != null && BurstCompiler.IsEnabled ? FrentBurstSystems.Run(burstUpdate, ref System, ref context) : System.OnUpdate(ref context);
            public override void Destroy(ref FrentSystemContext context) => System.OnDestroy(ref context);
        }

        /// <summary>The node registered in the core scheduler: it carries the description, it never runs.</summary>
        struct GraphNode : ISystem
        {
            public void Update(ref SystemContext context)
            {
                throw new InvalidOperationException("FrentSystemGroup uses SystemScheduler for its dependency graph only.");
            }
        }

        readonly SystemScheduler graph;
        readonly List<SystemBox> systems = new List<SystemBox>();
        NativeWorld world;
        JobHandle frameHandle;
        bool dependenciesCurrent;
        bool frameScheduled;
        bool disposed;

        /// <summary>Creates an empty group for <paramref name="world"/>; its graph uses the world's allocator.</summary>
        public FrentSystemGroup(in NativeWorld world)
        {
            if (!world.IsCreated)
                throw new ArgumentException("The NativeWorld is not created.", nameof(world));
            this.world = world;
            graph = new SystemScheduler(world.Allocator);
        }

        /// <summary>Number of systems.</summary>
        public int Count => systems.Count;

        /// <summary>The world the systems run on.</summary>
        public NativeWorld World => world;

        /// <summary>True between <see cref="Update"/> and the next <see cref="CompleteAndPlayBack"/>.</summary>
        public bool HasScheduledFrame => frameScheduled;

        /// <summary>The handle of every job the last <see cref="Update"/> scheduled.</summary>
        public JobHandle FrameHandle => frameHandle;

        /// <summary>
        /// Adds a system and calls its <see cref="IFrentJobSystem.OnCreate"/>. Systems added later run after the earlier
        /// ones they conflict with. Main thread, outside a frame (no jobs of the group running).
        /// </summary>
        public SystemId Add<T>(T system, in SystemDesc access) where T : struct, IFrentJobSystem
        {
            ThrowIfDisposed();
            if (frameScheduled)
                throw new InvalidOperationException("FrentSystemGroup.Add while a frame is scheduled; call CompleteAndPlayBack first.");
            SystemId id = graph.Add(new GraphNode(), in access);
            SystemBox<T> box = new SystemBox<T>
            {
                System = system,
                Id = id,
                Access = access,
                CommandBuffer = world.CreateCommandBuffer(),
                Marker = new ProfilerMarker(typeof(T).Name),
            };
            systems.Add(box);
            dependenciesCurrent = false;
            FrentSystemContext context = ContextFor(box, 0f, default);
            box.Create(ref context);
            return id;
        }

        /// <summary>The system's struct, by reference (main thread, outside a frame).</summary>
        public ref T Get<T>(SystemId id) where T : struct, IFrentJobSystem
        {
            if (Box(id) is SystemBox<T> typed)
                return ref typed.System;
            throw new InvalidCastException("System " + id.Index + " is not a " + typeof(T).Name + ".");
        }

        /// <summary>The struct type of the system at <paramref name="index"/>, in registration order.</summary>
        public Type GetSystemType(int index) => systems[index].Type;

        /// <summary>The direct dependencies of a system in the graph (transitively reduced), in registration order.</summary>
        public SystemId[] GetDependencies(SystemId id)
        {
            Box(id);
            return graph.GetDependencies(id);
        }

        /// <summary>The handle of the jobs a system scheduled in the last <see cref="Update"/>.</summary>
        public JobHandle GetHandle(SystemId id) => Box(id).Handle;

        /// <summary>
        /// Calls every system's <see cref="IFrentJobSystem.OnUpdate"/> in registration order on the main thread, each with
        /// <paramref name="inputDependency"/> combined with the handles of the systems it depends on, and returns the
        /// combined handle of every scheduled job. The Profiler shows each system by its type name. Throws when the previous frame was not completed with
        /// <see cref="CompleteAndPlayBack"/>.
        /// </summary>
        public JobHandle Update(float deltaTime, JobHandle inputDependency = default)
        {
            ThrowIfDisposed();
            if (frameScheduled)
                throw new InvalidOperationException("FrentSystemGroup.Update: the previous frame is still scheduled; call CompleteAndPlayBack first.");
            RefreshDependencies();
            frameScheduled = true;
            frameHandle = inputDependency;
            for (int i = 0; i < systems.Count; i++)
                systems[i].Handle = default;

            for (int i = 0; i < systems.Count; i++)
            {
                SystemBox box = systems[i];
                JobHandle dependency = inputDependency;
                SystemId[] dependsOn = box.Dependencies;
                for (int d = 0; d < dependsOn.Length; d++)
                    dependency = JobHandle.CombineDependencies(dependency, systems[dependsOn[d].Index].Handle);
                if (box.Access.IsExclusive)
                {
                    // every earlier system conflicts with an exclusive one, so this completes the whole frame so far
                    dependency.Complete();
                    dependency = default;
                }

                FrentSystemContext context = ContextFor(box, deltaTime, dependency);
                uint versionAtUpdate = world.GlobalVersion;
                JobHandle scheduled;
                try
                {
                    using (box.Marker.Auto())
                        scheduled = box.Update(ref context);
                }
                catch
                {
                    // keep what was scheduled so far completable by CompleteAndPlayBack
                    box.Handle = dependency;
                    frameHandle = JobHandle.CombineDependencies(frameHandle, dependency);
                    throw;
                }
                box.Handle = scheduled;
                box.LastSystemVersion = versionAtUpdate;
                frameHandle = JobHandle.CombineDependencies(frameHandle, scheduled);
            }
            JobHandle.ScheduleBatchedJobs();
            return frameHandle;
        }

        /// <summary>Completes every job of the last <see cref="Update"/> without playing the command buffers back.</summary>
        public void Complete()
        {
            frameHandle.Complete();
        }

        /// <summary>
        /// The sync point: completes every job of the last <see cref="Update"/>, then plays every system's command buffer back
        /// in registration order (each buffer keeps its memory for the next frame). The playback waits for every other job
        /// of the world too.
        /// </summary>
        public void CompleteAndPlayBack()
        {
            ThrowIfDisposed();
            frameHandle.Complete();
            frameHandle = default;
            frameScheduled = false;
            for (int i = 0; i < systems.Count; i++)
                systems[i].CommandBuffer.Playback(ref world);
        }

        /// <summary>
        /// Completes the last frame's jobs, calls every system's <see cref="IFrentJobSystem.OnDestroy"/> in reverse
        /// registration order, and frees the command buffers and the graph. Unplayed commands are discarded.
        /// </summary>
        public void Dispose()
        {
            if (disposed)
                return;
            frameHandle.Complete();
            frameHandle = default;
            frameScheduled = false;
            Exception firstError = null;
            for (int i = systems.Count - 1; i >= 0; i--)
            {
                SystemBox box = systems[i];
                try
                {
                    FrentSystemContext context = ContextFor(box, 0f, default);
                    box.Destroy(ref context);
                }
                catch (Exception e)
                {
                    if (firstError == null)
                        firstError = e;
                }
                box.CommandBuffer.Dispose();
            }
            systems.Clear();
            graph.Dispose();
            disposed = true;
            if (firstError != null)
                throw new AggregateException("A system threw in OnDestroy.", firstError);
        }

        void RefreshDependencies()
        {
            if (dependenciesCurrent)
                return;
            for (int i = 0; i < systems.Count; i++)
                systems[i].Dependencies = graph.GetDependencies(systems[i].Id);
            dependenciesCurrent = true;
        }

        FrentSystemContext ContextFor(SystemBox box, float deltaTime, JobHandle dependency)
        {
            return new FrentSystemContext
            {
                World = world,
                System = box.Id,
                Access = box.Access,
                Dependency = dependency,
                CommandBuffer = box.CommandBuffer,
                DeltaTime = deltaTime,
                LastSystemVersion = box.LastSystemVersion,
            };
        }

        SystemBox Box(SystemId id)
        {
            if ((uint)id.Index >= (uint)systems.Count)
                throw new ArgumentOutOfRangeException(nameof(id));
            return systems[id.Index];
        }

        void ThrowIfDisposed()
        {
            if (disposed)
                throw new ObjectDisposedException(nameof(FrentSystemGroup));
        }
    }
}
