using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Frent.Native;
using Unity.Collections;
using Unity.Core;
using Unity.Jobs;
using JobHandle = Unity.Jobs.JobHandle;

namespace Unity.Entities
{
    [Flags]
    public enum WorldFlags
    {
        None = 0,
        Live = 1,
        Editor = 2,
        Game = 4,
        Simulation = 8
    }

    [Flags]
    public enum WorldSystemFilterFlags
    {
        Default = 1,
        LocalSimulation = 2,
        ClientSimulation = 4,
        ServerSimulation = 8,
        Editor = 16,
        All = -1
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
    public sealed class UpdateInGroupAttribute : Attribute
    {
        public Type GroupType { get; }
        public bool OrderFirst { get; set; }
        public bool OrderLast { get; set; }
        public UpdateInGroupAttribute(Type groupType) => GroupType = groupType;
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class UpdateBeforeAttribute : Attribute
    {
        public Type SystemType { get; }
        public UpdateBeforeAttribute(Type systemType) => SystemType = systemType;
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class UpdateAfterAttribute : Attribute
    {
        public Type SystemType { get; }
        public UpdateAfterAttribute(Type systemType) => SystemType = systemType;
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class CreateBeforeAttribute : Attribute
    {
        public Type SystemType { get; }
        public CreateBeforeAttribute(Type systemType) => SystemType = systemType;
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class CreateAfterAttribute : Attribute
    {
        public Type SystemType { get; }
        public CreateAfterAttribute(Type systemType) => SystemType = systemType;
    }

    [AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
    public sealed class DisableAutoCreationAttribute : Attribute
    {
    }

    /// <summary>Declares a concrete generic unmanaged ISystem for standalone world discovery.</summary>
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    public class RegisterGenericSystemTypeAttribute : Attribute
    {
        public Type ConcreteType;
        public RegisterGenericSystemTypeAttribute(Type type) => ConcreteType = type ?? throw new ArgumentNullException(nameof(type));
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
    public sealed class RequireMatchingQueriesForUpdateAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct)]
    public sealed class WorldSystemFilterAttribute : Attribute
    {
        public WorldSystemFilterFlags FilterFlags { get; }
        public WorldSystemFilterFlags DefaultFlags { get; }
        public WorldSystemFilterAttribute(WorldSystemFilterFlags filterFlags, WorldSystemFilterFlags defaultFlags = WorldSystemFilterFlags.Default)
        {
            FilterFlags = filterFlags;
            DefaultFlags = defaultFlags;
        }
    }

    public interface ISystem
    {
        void OnCreate(ref SystemState state) { }
        void OnUpdate(ref SystemState state) { }
        void OnDestroy(ref SystemState state) { }
    }

    public interface ISystemStartStop
    {
        void OnStartRunning(ref SystemState state);
        void OnStopRunning(ref SystemState state);
    }

    public readonly struct SystemHandle : IEquatable<SystemHandle>, IComparable<SystemHandle>
    {
        internal readonly int Index;
        internal readonly uint WorldSeqNo;

        internal SystemHandle(int index, uint worldSeqNo)
        {
            Index = index;
            WorldSeqNo = worldSeqNo;
        }

        public static SystemHandle Null => default;
        public bool IsValid => Index > 0;

        public void Update(WorldUnmanaged world) => world.UpdateSystem(this);

        public bool Equals(SystemHandle other) => Index == other.Index && WorldSeqNo == other.WorldSeqNo;
        public override bool Equals(object? obj) => obj is SystemHandle o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(Index, WorldSeqNo);
        public int CompareTo(SystemHandle other) => Index.CompareTo(other.Index);
        public static bool operator ==(SystemHandle a, SystemHandle b) => a.Equals(b);
        public static bool operator !=(SystemHandle a, SystemHandle b) => !a.Equals(b);
    }

    internal static unsafe class SystemStateContext
    {
        [ThreadStatic] internal static SystemState* Current;
    }

    internal unsafe struct WorldRuntime
    {
        public const int EntityScratchSlots = 128;

        public NativeWorld World;
        public GCHandle ManagedWorldHandle;
        public Entity* EntityScratch;
        public int* SubPrefixes;
        public int SubPrefixCapacity;
        public QueryData** QuerySlots;
        public int QuerySlotCapacity;
        public JobHandle LastDependency;
        public uint CurrentLastSystemVersion;
        public TimeData Time;
        public uint SeqNo;

        public readonly World ManagedWorld => (World)ManagedWorldHandle.Target!;

        public void CompleteAllJobs()
        {
            LastDependency.Complete();
            LastDependency = default;
            World.CompleteAllJobs();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void TrackJob(JobHandle h, JobHandle consumedDep)
        {
            if (LastDependency.IsCompleted || LastDependency == consumedDep)
                LastDependency = h;
            else
                LastDependency = JobHandle.CombineDependencies(LastDependency, h);
        }

        public EntityQuery GetOrCreateQuerySlot(int slot, in QueryDesc desc)
        {
            if (slot >= QuerySlotCapacity)
            {
                int next = QuerySlotCapacity == 0 ? 16 : QuerySlotCapacity;
                while (next <= slot) next *= 2;
                var newArr = (QueryData**)Mem.AllocZeroed(World._data->Allocator, (long)next * sizeof(void*));
                if (QuerySlots != null)
                {
                    Mem.Copy(newArr, QuerySlots, (long)QuerySlotCapacity * sizeof(void*));
                    Mem.Free(World._data->Allocator, QuerySlots, (long)QuerySlotCapacity * sizeof(void*));
                }
                QuerySlots = newArr;
                QuerySlotCapacity = next;
            }
            QueryData* q = QuerySlots[slot];
            if (q == null)
            {
                q = WorldOps.GetOrCreateQuery(World._data, desc);
                QuerySlots[slot] = q;
            }
            fixed (WorldRuntime* self = &this)
                return new EntityQuery(new NativeQuery(World._data, q), self);
        }

        public void Dispose()
        {
            CompleteAllJobs();
            NativeAllocator alloc = World._data->Allocator;
            if (EntityScratch != null)
            {
                Mem.Free(alloc, EntityScratch, (long)EntityScratchSlots * ArchetypeChunk.MaxEntitiesPerChunk * sizeof(Entity));
                EntityScratch = null;
            }
            if (SubPrefixes != null)
            {
                Mem.Free(alloc, SubPrefixes, (long)SubPrefixCapacity * sizeof(int));
                SubPrefixes = null;
                SubPrefixCapacity = 0;
            }
            if (QuerySlots != null)
            {
                Mem.Free(alloc, QuerySlots, (long)QuerySlotCapacity * sizeof(void*));
                QuerySlots = null;
                QuerySlotCapacity = 0;
            }
            World.Dispose();
            if (ManagedWorldHandle.IsAllocated) ManagedWorldHandle.Free();
        }
    }

    public unsafe struct SystemState
    {
        internal WorldRuntime* _runtime;
        internal SystemHandle _handle;
        internal uint _lastSystemVersion;
        internal byte _enabled;
        internal byte _wasRunning;
        internal QueryData** _requiredQueries;
        internal int _requiredCount;
        internal int _requiredCapacity;

        public bool Enabled
        {
            readonly get => _enabled != 0;
            set => _enabled = value ? (byte)1 : (byte)0;
        }

        public readonly uint GlobalSystemVersion => _runtime->World.GlobalVersion;
        public readonly uint LastSystemVersion => _lastSystemVersion;
        public readonly EntityManager EntityManager => new EntityManager(_runtime->World, _runtime);
        public readonly World World => _runtime->ManagedWorld;
        public readonly WorldUnmanaged WorldUnmanaged => new WorldUnmanaged(_runtime);
        public readonly Allocator WorldUpdateAllocator => Allocator.Temp;
        public readonly SystemHandle SystemHandle => _handle;
        public readonly ref TimeData Time => ref _runtime->Time;

        public JobHandle Dependency
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            readonly get => _runtime->LastDependency;
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            set => _runtime->LastDependency = value;
        }

        public readonly void CompleteDependency() => _runtime->CompleteAllJobs();

        public void RequireForUpdate(EntityQuery query)
        {
            if (_requiredCount == _requiredCapacity)
            {
                int next = _requiredCapacity == 0 ? 4 : _requiredCapacity * 2;
                NativeAllocator alloc = _runtime->World._data->Allocator;
                var buf = (QueryData**)Mem.Alloc(alloc, (long)next * sizeof(void*));
                if (_requiredQueries != null)
                {
                    Mem.Copy(buf, _requiredQueries, (long)_requiredCount * sizeof(void*));
                    Mem.Free(alloc, _requiredQueries, (long)_requiredCapacity * sizeof(void*));
                }
                _requiredQueries = buf;
                _requiredCapacity = next;
            }
            _requiredQueries[_requiredCount++] = query.Native._query;
        }

        public void RequireForUpdate<T>() where T : unmanaged
            => RequireForUpdate(GetEntityQuery(ComponentType.ReadOnly<T>()));

        internal void DisposeRequired()
        {
            if (_requiredQueries != null && _runtime != null && _runtime->World.IsCreated)
                Mem.Free(_runtime->World._data->Allocator, _requiredQueries, (long)_requiredCapacity * sizeof(void*));
            _requiredQueries = null;
            _requiredCount = 0;
            _requiredCapacity = 0;
        }

        public readonly bool ShouldRunSystem()
        {
            if (_enabled == 0) return false;
            if (_requiredQueries == null) return true;
            for (int i = 0; i < _requiredCount; i++)
            {
                var q = new NativeQuery(_runtime->World._data, _requiredQueries[i]);
                if (q.IsEmpty) return false;
            }
            return true;
        }

        public readonly EntityQuery GetEntityQuery(params ComponentType[] types) => EntityManager.CreateEntityQuery(types);
        public readonly EntityQuery GetEntityQuery(EntityQueryDesc desc) => EntityManager.CreateEntityQuery(desc);
        public readonly EntityQuery GetEntityQuery(params EntityQueryDesc[] descs)
        {
            if (descs == null || descs.Length < 2) return EntityManager.CreateEntityQuery(descs!);
            Span<NativeQuery> clauses = descs.Length <= 16 ? stackalloc NativeQuery[descs.Length] : new NativeQuery[descs.Length];
            for (int i = 0; i < clauses.Length; i++) clauses[i] = _runtime->World.CreateQuery(descs[i].ToNativeDesc());
            return World.GetOrRegisterSystemMultiQuery(_handle, clauses);
        }
        public readonly EntityQuery GetEntityQuery(in QueryDesc desc) => EntityManager.CreateEntityQuery(in desc);
        public readonly EntityQuery GetEntityQuery(EntityQueryBuilder builder) => EntityManager.CreateEntityQuery(builder);

        public readonly ComponentTypeHandle<T> GetComponentTypeHandle<T>(bool isReadOnly = false) where T : unmanaged
            => EntityManager.GetComponentTypeHandle<T>(isReadOnly);

        public readonly BufferTypeHandle<T> GetBufferTypeHandle<T>(bool isReadOnly = false) where T : unmanaged, IBufferElementData
            => EntityManager.GetBufferTypeHandle<T>(isReadOnly);

        public readonly EntityTypeHandle GetEntityTypeHandle() => EntityManager.GetEntityTypeHandle();

        public readonly SharedComponentTypeHandle<T> GetSharedComponentTypeHandle<T>() where T : unmanaged, ISharedComponentData
            => EntityManager.GetSharedComponentTypeHandle<T>();

        public readonly DynamicComponentTypeHandle GetDynamicComponentTypeHandle(ComponentType type)
            => new DynamicComponentTypeHandle(type.Native, _runtime->World.GlobalVersion, type.IsReadOnly);

        public readonly ComponentLookup<T> GetComponentLookup<T>(bool isReadOnly = false) where T : unmanaged, IComponentData
            => EntityManager.GetComponentLookup<T>(isReadOnly);

        public readonly BufferLookup<T> GetBufferLookup<T>(bool isReadOnly = false) where T : unmanaged, IBufferElementData
            => EntityManager.GetBufferLookup<T>(isReadOnly);

        public readonly EntityStorageInfoLookup GetEntityStorageInfoLookup()
            => EntityManager.GetEntityStorageInfoLookup();
    }

    public readonly unsafe struct WorldUnmanaged
    {
        internal readonly WorldRuntime* Runtime;

        internal WorldUnmanaged(WorldRuntime* runtime) => Runtime = runtime;

        public bool IsCreated => Runtime != null && Runtime->World.IsCreated;
        public World World => Runtime->ManagedWorld;
        public ref TimeData Time => ref Runtime->Time;
        public EntityManager EntityManager => new EntityManager(Runtime->World, Runtime);

        public void UpdateSystem(SystemHandle handle) => Runtime->ManagedWorld.UpdateSystemByHandle(handle);

        public SystemHandle GetExistingUnmanagedSystem<T>() where T : unmanaged, ISystem
            => Runtime->ManagedWorld.GetExistingSystem<T>();

        public SystemHandle CreateUnmanagedSystem<T>() where T : unmanaged, ISystem
            => Runtime->ManagedWorld.CreateSystem<T>();

        public SystemHandle GetOrCreateUnmanagedSystem<T>() where T : unmanaged, ISystem
            => Runtime->ManagedWorld.GetOrCreateSystem<T>();

        public bool IsSystemValid(SystemHandle handle)
            => Runtime != null && Runtime->ManagedWorld.IsSystemValid(handle);

        public ref SystemState ResolveSystemStateRef(SystemHandle handle)
            => ref Runtime->ManagedWorld.GetEntry(handle).State;

        public ref T GetUnsafeSystemRef<T>(SystemHandle handle) where T : unmanaged, ISystem
            => ref ((UnmanagedSystemEntry<T>)Runtime->ManagedWorld.GetEntry(handle)).Instance;
    }

    internal abstract class SystemEntry
    {
        public SystemHandle Handle;
        public Type SystemType = null!;
        public SystemState State;
        public Entity SystemEntity;
        public bool Created;
        internal List<int>? CompoundQuerySlots;
        public abstract void Create();
        public abstract void Update();
        public abstract void Destroy();
    }

    internal static class SystemStartStopDispatch<T> where T : struct, ISystem
    {
        private delegate void LifecycleFn(ref T instance, ref SystemState state);
        private static readonly LifecycleFn? s_start = Build(nameof(CallStart));
        private static readonly LifecycleFn? s_stop = Build(nameof(CallStop));

        private static void CallStart<TSys>(ref TSys instance, ref SystemState state) where TSys : struct, ISystem, ISystemStartStop
            => instance.OnStartRunning(ref state);

        private static void CallStop<TSys>(ref TSys instance, ref SystemState state) where TSys : struct, ISystem, ISystemStartStop
            => instance.OnStopRunning(ref state);

        private static LifecycleFn? Build(string methodName)
        {
            if (!typeof(ISystemStartStop).IsAssignableFrom(typeof(T))) return null;
            MethodInfo m = typeof(SystemStartStopDispatch<T>).GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(typeof(T));
            return (LifecycleFn)m.CreateDelegate(typeof(LifecycleFn));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Start(ref T instance, ref SystemState state) => s_start?.Invoke(ref instance, ref state);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Stop(ref T instance, ref SystemState state) => s_stop?.Invoke(ref instance, ref state);
    }

    internal sealed unsafe class UnmanagedSystemEntry<T> : SystemEntry where T : struct, ISystem
    {
        public T Instance;

        public override void Create()
        {
            State._runtime->CurrentLastSystemVersion = State._lastSystemVersion;
            SystemState* prev = SystemStateContext.Current;
            fixed (SystemState* s = &State)
            {
                SystemStateContext.Current = s;
                try
                {
                    Instance.OnCreate(ref State);
                }
                finally
                {
                    SystemStateContext.Current = prev;
                }
            }
            Created = true;
        }

        public override unsafe void Update()
        {
            WorldRuntime* rt = State._runtime;
            bool shouldRun = State.ShouldRunSystem();
            bool wasRunning = State._wasRunning != 0;
            if (!shouldRun)
            {
                if (wasRunning)
                {
                    State._wasRunning = 0;
                    SystemState* prevStop = SystemStateContext.Current;
                    fixed (SystemState* s = &State)
                    {
                        SystemStateContext.Current = s;
                        try { SystemStartStopDispatch<T>.Stop(ref Instance, ref State); }
                        finally { SystemStateContext.Current = prevStop; }
                    }
                }
                return;
            }
            rt->CurrentLastSystemVersion = State._lastSystemVersion;
            SystemState* prev = SystemStateContext.Current;
            fixed (SystemState* s = &State)
            {
                SystemStateContext.Current = s;
                try
                {
                    if (!wasRunning)
                    {
                        State._wasRunning = 1;
                        SystemStartStopDispatch<T>.Start(ref Instance, ref State);
                    }
                    Instance.OnUpdate(ref State);
                }
                finally
                {
                    SystemStateContext.Current = prev;
                }
            }
            uint v = rt->World._data->GlobalVersion;
            State._lastSystemVersion = v;
            uint next = v + 1;
            rt->World._data->GlobalVersion = next == 0 ? 1u : next;
        }

        public override void Destroy()
        {
            if (!Created) return;
            SystemState* prev = SystemStateContext.Current;
            fixed (SystemState* s = &State)
            {
                SystemStateContext.Current = s;
                try
                {
                    if (State._wasRunning != 0)
                    {
                        State._wasRunning = 0;
                        SystemStartStopDispatch<T>.Stop(ref Instance, ref State);
                    }
                    Instance.OnDestroy(ref State);
                }
                finally
                {
                    SystemStateContext.Current = prev;
                }
            }
            State.DisposeRequired();
            Created = false;
        }
    }

    internal sealed class GroupEntry
    {
        public ComponentSystemGroup Group = null!;
        public Type GroupType = null!;
    }

    public unsafe class ComponentSystemGroup
    {
        public World World { get; internal set; } = null!;
        public EntityManager EntityManager => World.EntityManager;
        protected EntityQuery GetEntityQuery(params ComponentType[] types) => EntityManager.CreateEntityQuery(types);
        protected EntityQuery GetEntityQuery(EntityQueryDesc desc) => EntityManager.CreateEntityQuery(desc);
        internal readonly List<object> Items = new List<object>();
        internal bool NeedsSort = true;
        public bool EnableSystemSorting { get; set; } = true;
        internal int PreEcbSlot = -1;
        internal int PostEcbSlot = -1;

        public void AddSystemToUpdateList(SystemHandle handle)
        {
            SystemEntry entry = World.GetEntry(handle);
            if (!Items.Contains(entry))
            {
                Items.Add(entry);
                NeedsSort = true;
            }
        }

        public void AddSystemToUpdateList(ComponentSystemGroup group)
        {
            if (!Items.Contains(group))
            {
                Items.Add(group);
                NeedsSort = true;
            }
        }

        public void RemoveSystemFromUpdateList(SystemHandle handle)
        {
            SystemEntry entry = World.GetEntry(handle);
            if (Items.Remove(entry)) NeedsSort = true;
        }

        public void SortSystems()
        {
            if (!EnableSystemSorting || !NeedsSort) return;
            NeedsSort = false;
            int n = Items.Count;
            if (n <= 1) return;

            var types = new Type[n];
            var bucket = new int[n];
            for (int i = 0; i < n; i++)
            {
                Type t = Items[i] is SystemEntry se ? se.SystemType : Items[i].GetType();
                types[i] = t;
                var inGroup = t.GetCustomAttribute<UpdateInGroupAttribute>();
                if (inGroup != null && inGroup.GroupType == GetType())
                {
                    if (inGroup.OrderFirst) bucket[i] = 0;
                    else if (inGroup.OrderLast) bucket[i] = 2;
                    else bucket[i] = 1;
                }
                else bucket[i] = 1;
            }

            var adj = new List<int>[n];
            var indeg = new int[n];
            for (int i = 0; i < n; i++) adj[i] = new List<int>();

            var indexByType = new Dictionary<Type, int>(n);
            for (int i = 0; i < n; i++) indexByType[types[i]] = i;

            for (int i = 0; i < n; i++)
            {
                foreach (UpdateBeforeAttribute attr in types[i].GetCustomAttributes<UpdateBeforeAttribute>())
                {
                    if (indexByType.TryGetValue(attr.SystemType, out int j) && j != i && bucket[i] == bucket[j])
                    {
                        adj[i].Add(j);
                        indeg[j]++;
                    }
                }
                foreach (UpdateAfterAttribute attr in types[i].GetCustomAttributes<UpdateAfterAttribute>())
                {
                    if (indexByType.TryGetValue(attr.SystemType, out int j) && j != i && bucket[i] == bucket[j])
                    {
                        adj[j].Add(i);
                        indeg[i]++;
                    }
                }
            }

            var sorted = new List<object>(n);
            var used = new bool[n];
            for (int b = 0; b <= 2; b++)
            {
                for (int step = 0; step < n; step++)
                {
                    int pick = -1;
                    for (int i = 0; i < n; i++)
                    {
                        if (!used[i] && bucket[i] == b && indeg[i] == 0)
                        {
                            pick = i;
                            break;
                        }
                    }
                    if (pick < 0) break;
                    used[pick] = true;
                    sorted.Add(Items[pick]);
                    foreach (int nxt in adj[pick]) indeg[nxt]--;
                }
            }
            for (int i = 0; i < n; i++)
                if (!used[i]) sorted.Add(Items[i]);

            Items.Clear();
            Items.AddRange(sorted);
        }

        protected virtual void OnCreate() { }

        internal void InvokeOnCreate() => OnCreate();

        protected virtual void OnUpdate()
        {
            if (PreEcbSlot >= 0) World.GetEcbBucket(PreEcbSlot).Playback(World.EntityManager);
            if (NeedsSort) SortSystems();
            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i] is SystemEntry se) se.Update();
                else if (Items[i] is ComponentSystemGroup grp) grp.Update();
            }
            if (PostEcbSlot >= 0) World.GetEcbBucket(PostEcbSlot).Playback(World.EntityManager);
        }

        public virtual void Update() => OnUpdate();
    }

    public sealed class InitializationSystemGroup : ComponentSystemGroup
    {
    }

    public sealed class SimulationSystemGroup : ComponentSystemGroup
    {
    }

    [UpdateInGroup(typeof(SimulationSystemGroup), OrderFirst = true)]
    public sealed class FixedStepSimulationSystemGroup : ComponentSystemGroup
    {
        public float Timestep { get; set; } = 1f / 60f;
        private double _accumulator;

        public override unsafe void Update()
        {
            WorldRuntime* rt = World._runtime;
            double savedElapsed = rt->Time.ElapsedTime;
            float savedDt = rt->Time.DeltaTime;
            _accumulator += savedDt;
            while (_accumulator >= Timestep)
            {
                _accumulator -= Timestep;
                rt->Time = new TimeData(savedElapsed, Timestep);
                base.Update();
            }
            rt->Time = new TimeData(savedElapsed, savedDt);
        }
    }

    [UpdateInGroup(typeof(SimulationSystemGroup))]
    public sealed class LateSimulationSystemGroup : ComponentSystemGroup
    {
    }

    public sealed class PresentationSystemGroup : ComponentSystemGroup
    {
    }

    public sealed unsafe class World : IDisposable
    {
        internal const int EcbBeginInit = 0;
        internal const int EcbEndInit = 1;
        internal const int EcbBeginFixed = 2;
        internal const int EcbEndFixed = 3;
        internal const int EcbBeginSim = 4;
        internal const int EcbEndSim = 5;
        internal const int EcbBeginPresentation = 6;
        private const int EcbSlotCount = 7;

        private static ulong s_nextSeqNo;
        public static World? DefaultGameObjectInjectionWorld { get; set; }

        internal WorldRuntime* _runtime;
        private readonly List<SystemEntry> _systems = new List<SystemEntry>();
        private readonly Dictionary<Type, SystemEntry> _systemByType = new Dictionary<Type, SystemEntry>();
        private readonly Dictionary<Type, ComponentSystemGroup> _groups = new Dictionary<Type, ComponentSystemGroup>();
        private readonly Dictionary<Type, EntityCommandBufferSystem> _ecbSystems = new Dictionary<Type, EntityCommandBufferSystem>();
        private readonly EcbBucket[] _ecbBuckets = new EcbBucket[EcbSlotCount];
        private Dictionary<Entity, string>? _entityNames;
        internal List<NativeQuery[]>? _multiQueries;

        internal int RegisterMultiQuery(NativeQuery[] queries)
        {
            _multiQueries ??= new List<NativeQuery[]>();
            _multiQueries.Add(queries);
            return _multiQueries.Count;
        }

        private const int LinearCompoundQueryLimit = 8;

        private static int CompareCompoundQueryKeys(ReadOnlySpan<NativeQuery> left, ReadOnlySpan<NativeQuery> right)
        {
            int cmp = left.Length.CompareTo(right.Length);
            if (cmp != 0) return cmp;
            for (int i = 0; i < left.Length; i++)
            {
                cmp = ((nuint)left[i]._query).CompareTo((nuint)right[i]._query);
                if (cmp != 0) return cmp;
                cmp = ((nuint)left[i]._world).CompareTo((nuint)right[i]._world);
                if (cmp != 0) return cmp;
                cmp = left[i].ChangeVersion.CompareTo(right[i].ChangeVersion);
                if (cmp != 0) return cmp;
            }
            return 0;
        }

        internal EntityQuery GetOrRegisterSystemMultiQuery(SystemHandle handle, ReadOnlySpan<NativeQuery> clauses)
        {
            SystemEntry entry = GetEntry(handle);
            var slots = entry.CompoundQuerySlots;
            int insertAt = -1;
            if (slots != null && slots.Count > LinearCompoundQueryLimit)
            {
                int lo = 0, hi = slots.Count - 1;
                while (lo <= hi)
                {
                    int mid = lo + ((hi - lo) >> 1);
                    int slot = slots[mid];
                    NativeQuery[] cached = GetMultiQuery(slot);
                    int cmp = CompareCompoundQueryKeys(cached, clauses);
                    if (cmp == 0) return new EntityQuery(cached[0], _runtime, slot);
                    if (cmp < 0) lo = mid + 1;
                    else hi = mid - 1;
                }
                insertAt = lo;
            }
            else if (slots != null)
                foreach (int slot in slots)
                {
                    NativeQuery[] cached = GetMultiQuery(slot);
                    if (cached.Length != clauses.Length) continue;
                    int i = 0;
                    for (; i < clauses.Length; i++)
                        if (cached[i]._query != clauses[i]._query || cached[i]._world != clauses[i]._world ||
                            cached[i].ChangeVersion != clauses[i].ChangeVersion) break;
                    if (i == clauses.Length) return new EntityQuery(cached[0], _runtime, slot);
                }
            var queries = clauses.ToArray();
            int registered = RegisterMultiQuery(queries);
            slots ??= entry.CompoundQuerySlots = new List<int>();
            if (insertAt >= 0) slots.Insert(insertAt, registered);
            else
            {
                slots.Add(registered);
                if (slots.Count == LinearCompoundQueryLimit + 1)
                {
                    for (int i = 1; i < slots.Count; i++)
                    {
                        int slot = slots[i], j = i;
                        NativeQuery[] key = GetMultiQuery(slot);
                        while (j > 0 && CompareCompoundQueryKeys(GetMultiQuery(slots[j - 1]), key) > 0)
                        {
                            slots[j] = slots[j - 1];
                            j--;
                        }
                        slots[j] = slot;
                    }
                }
            }
            return new EntityQuery(queries[0], _runtime, registered);
        }

        internal NativeQuery[] GetMultiQuery(int slot) => _multiQueries![slot - 1];

        internal string GetEntityName(Entity entity)
            => _entityNames != null && _entityNames.TryGetValue(entity, out string? name) ? name : string.Empty;

        internal void SetEntityName(Entity entity, string name)
        {
            _entityNames ??= new Dictionary<Entity, string>();
            if (string.IsNullOrEmpty(name)) _entityNames.Remove(entity);
            else _entityNames[entity] = name;
        }

        internal bool IsSystemValid(SystemHandle handle)
            => _runtime != null && handle.Index > 0 && handle.Index <= _systems.Count && handle.WorldSeqNo == _runtime->SeqNo && _systems[handle.Index - 1].Created;

        internal Entity GetOrCreateSystemEntity(SystemHandle handle)
        {
            SystemEntry e = GetEntry(handle);
            if (e.SystemEntity == Entity.Null)
                e.SystemEntity = EntityManager.CreateEntity();
            return e.SystemEntity;
        }

        public string Name { get; }
        public WorldFlags Flags { get; }
        public bool IsCreated => _runtime != null && _runtime->World.IsCreated;
        public WorldUnmanaged Unmanaged => new WorldUnmanaged(_runtime);
        public EntityManager EntityManager => new EntityManager(_runtime->World, _runtime);
        public ref TimeData Time => ref _runtime->Time;

        public ulong SequenceNumber { get; }

        public World(string name, WorldFlags flags = WorldFlags.Game | WorldFlags.Live)
        {
            var sequence = System.Threading.Interlocked.Increment(ref s_nextSeqNo);
            if (sequence > uint.MaxValue) throw new InvalidOperationException("World sequence capacity exhausted.");
            SequenceNumber = sequence;
            Name = name;
            Flags = flags;
            _ = JobThreadIndex.Current;
            NativeWorld nw = NativeWorld.Create(1024);
            nw._data->PrefabTypeIndex = ComponentType<Prefab>.Value.TypeIndex;
            nw._data->DisabledTypeIndex = ComponentType<Disabled>.Value.TypeIndex;
            nw._data->LinkedGroupTypeIndex = ComponentType<LinkedEntityGroup>.Value.TypeIndex;
            nw._data->CapChunkComponentCapacity = ArchetypeChunk.MaxEntitiesPerChunk;

            _runtime = (WorldRuntime*)Mem.AllocZeroed(nw._data->Allocator, sizeof(WorldRuntime), 64);
            _runtime->World = nw;
            _runtime->ManagedWorldHandle = GCHandle.Alloc(this);
            _runtime->EntityScratch = (Entity*)Mem.Alloc(nw._data->Allocator, (long)WorldRuntime.EntityScratchSlots * ArchetypeChunk.MaxEntitiesPerChunk * sizeof(Entity), 64);
            _runtime->SeqNo = (uint)SequenceNumber;

            for (int i = 0; i < EcbSlotCount; i++) _ecbBuckets[i] = new EcbBucket();

            var init = CreateGroup<InitializationSystemGroup>(EcbBeginInit, EcbEndInit);
            var sim = CreateGroup<SimulationSystemGroup>(EcbBeginSim, EcbEndSim);
            var fixedSim = CreateGroup<FixedStepSimulationSystemGroup>(EcbBeginFixed, EcbEndFixed);
            var lateSim = CreateGroup<LateSimulationSystemGroup>(-1, -1);
            var pres = CreateGroup<PresentationSystemGroup>(EcbBeginPresentation, -1);
            sim.AddSystemToUpdateList(fixedSim);
            sim.AddSystemToUpdateList(lateSim);
            RegisterEcbSystem(new BeginInitializationEntityCommandBufferSystem(), new BeginInitializationEntityCommandBufferSystem.Singleton());
            RegisterEcbSystem(new EndInitializationEntityCommandBufferSystem(), new EndInitializationEntityCommandBufferSystem.Singleton());
            RegisterEcbSystem(new BeginFixedStepSimulationEntityCommandBufferSystem(), new BeginFixedStepSimulationEntityCommandBufferSystem.Singleton());
            RegisterEcbSystem(new EndFixedStepSimulationEntityCommandBufferSystem(), new EndFixedStepSimulationEntityCommandBufferSystem.Singleton());
            RegisterEcbSystem(new BeginSimulationEntityCommandBufferSystem(), new BeginSimulationEntityCommandBufferSystem.Singleton());
            RegisterEcbSystem(new EndSimulationEntityCommandBufferSystem(), new EndSimulationEntityCommandBufferSystem.Singleton());
            RegisterEcbSystem(new BeginPresentationEntityCommandBufferSystem(), new BeginPresentationEntityCommandBufferSystem.Singleton());
            _ = init;
            _ = pres;
        }

        private T CreateGroup<T>(int preEcb, int postEcb) where T : ComponentSystemGroup, new()
        {
            var g = new T { World = this, PreEcbSlot = preEcb, PostEcbSlot = postEcb };
            _groups[typeof(T)] = g;
            g.InvokeOnCreate();
            return g;
        }

        private void RegisterEcbSystem<TSys, TSing>(TSys sys, TSing singleton)
            where TSys : EntityCommandBufferSystem
            where TSing : unmanaged, IComponentData
        {
            _ecbSystems[typeof(TSys)] = sys;
            EntityManager.CreateSingleton(singleton);
        }

        internal EcbBucket GetEcbBucket(int slot) => _ecbBuckets[slot];

        public T GetOrCreateSystemManaged<T>() where T : ComponentSystemGroup, new()
        {
            if (_groups.TryGetValue(typeof(T), out ComponentSystemGroup? existing))
                return (T)existing;
            var g = new T { World = this };
            _groups[typeof(T)] = g;
            g.InvokeOnCreate();
            var inGroup = typeof(T).GetCustomAttribute<UpdateInGroupAttribute>();
            if (inGroup != null && _groups.TryGetValue(inGroup.GroupType, out ComponentSystemGroup? parent))
                parent.AddSystemToUpdateList(g);
            return g;
        }

        public T GetExistingSystemManaged<T>() where T : class
        {
            if (_ecbSystems.TryGetValue(typeof(T), out EntityCommandBufferSystem? ecb)) return (T)(object)ecb;
            if (_groups.TryGetValue(typeof(T), out ComponentSystemGroup? grp)) return (T)(object)grp;
            throw new InvalidOperationException($"System {typeof(T).Name} not found in world {Name}.");
        }

        public SystemHandle GetOrCreateSystem<T>() where T : struct, ISystem
        {
            if (_systemByType.TryGetValue(typeof(T), out SystemEntry? existing))
                return existing.Handle;
            return CreateSystemEntry<T>();
        }

        public SystemHandle CreateSystem<T>() where T : unmanaged, ISystem
        {
            if (_runtime == null) throw new ObjectDisposedException(nameof(World));
            _runtime->CompleteAllJobs();
            return CreateSystemEntry<T>();
        }

        /// <summary>Creates a distinct unmanaged ISystem from a closed runtime type, using the existing world lifecycle.</summary>
        /// <remarks>This managed reflection path is intended for world setup, not Burst code or a per-tick hot path.</remarks>
        public SystemHandle CreateSystem(Type systemType)
        {
            if (_runtime == null) throw new ObjectDisposedException(nameof(World));
            ArgumentNullException.ThrowIfNull(systemType);
            if (!systemType.IsValueType || systemType.IsByRefLike || !typeof(ISystem).IsAssignableFrom(systemType) || systemType.ContainsGenericParameters)
                throw new ArgumentException("Expected a closed unmanaged ISystem type.", nameof(systemType));
            var method = typeof(World).GetMethod(nameof(CreateSystemFromType), BindingFlags.Instance | BindingFlags.NonPublic)!;
            try { return (SystemHandle)method.MakeGenericMethod(systemType).Invoke(this, null)!; }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }
        }

        private SystemHandle CreateSystemFromType<T>() where T : struct, ISystem
        {
            if (RuntimeHelpers.IsReferenceOrContainsReferences<T>())
                throw new ArgumentException("Expected an unmanaged ISystem type.");
            _runtime->CompleteAllJobs();
            return CreateSystemEntry<T>();
        }

        private SystemHandle CreateSystemEntry<T>() where T : struct, ISystem
        {
            var entry = new UnmanagedSystemEntry<T>
            {
                SystemType = typeof(T),
                Handle = new SystemHandle(_systems.Count + 1, _runtime->SeqNo)
            };
            entry.State = new SystemState
            {
                _runtime = _runtime,
                _handle = entry.Handle,
                _lastSystemVersion = 0,
                _enabled = 1
            };
            _systems.Add(entry);
            _systemByType.TryAdd(typeof(T), entry);
            entry.Create();
            return entry.Handle;
        }

        public SystemHandle GetExistingSystem<T>() where T : struct, ISystem
            => _systemByType.TryGetValue(typeof(T), out SystemEntry? e) ? e.Handle : SystemHandle.Null;

        public void Update()
        {
            GetOrCreateSystemManaged<InitializationSystemGroup>().Update();
            GetOrCreateSystemManaged<SimulationSystemGroup>().Update();
            GetOrCreateSystemManaged<PresentationSystemGroup>().Update();
        }

        internal SystemEntry GetEntry(SystemHandle handle)
        {
            SystemEntry entry = _systems[handle.Index - 1];
            if (entry.Handle.WorldSeqNo != handle.WorldSeqNo) ThrowForeignSystemHandle(handle);
            return entry;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ThrowForeignSystemHandle(SystemHandle handle)
            => throw new ArgumentException("System handle belongs to a different world.", nameof(handle));

        internal void UpdateSystemByHandle(SystemHandle handle)
        {
            if (handle.Index <= 0 || handle.Index > _systems.Count) return;
            SystemEntry entry = _systems[handle.Index - 1];
            if (entry.Handle.WorldSeqNo != handle.WorldSeqNo) return;
            entry.Update();
        }

        public void Dispose()
        {
            if (_runtime == null) return;
            _runtime->CompleteAllJobs();
            for (int i = _systems.Count - 1; i >= 0; i--) _systems[i].Destroy();
            _systems.Clear();
            _systemByType.Clear();
            for (int i = 0; i < EcbSlotCount; i++) _ecbBuckets[i].Dispose();
            NativeAllocator alloc = _runtime->World._data->Allocator;
            WorldRuntime* rt = _runtime;
            _runtime = null;
            rt->Dispose();
            Mem.Free(alloc, rt, sizeof(WorldRuntime), 64);
            if (ReferenceEquals(DefaultGameObjectInjectionWorld, this)) DefaultGameObjectInjectionWorld = null;
        }
    }

    public static class ChangeVersionUtility
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool DidChange(uint changeVersion, uint requiredVersion)
            => (int)(changeVersion - requiredVersion) > 0;
    }

    public static class DefaultWorldInitialization
    {
        private static bool IsUnmanagedRegistration<T>() where T : struct => !RuntimeHelpers.IsReferenceOrContainsReferences<T>();

        internal static void ValidateRegisteredSystemType(Type t)
        {
            ArgumentNullException.ThrowIfNull(t);
            if (!t.IsConstructedGenericType || t.ContainsGenericParameters || !t.IsValueType || t.IsByRefLike || !typeof(ISystem).IsAssignableFrom(t))
                throw new ArgumentException($"{t}: RegisterGenericSystemType requires a closed unmanaged ISystem.");
            var probe = typeof(DefaultWorldInitialization).GetMethod(nameof(IsUnmanagedRegistration), BindingFlags.NonPublic | BindingFlags.Static)!;
            if (!(bool)probe.MakeGenericMethod(t).Invoke(null, null)!)
                throw new ArgumentException($"{t}: RegisterGenericSystemType requires an unmanaged ISystem.");
        }

        public static NativeList<SystemTypeIndex> GetAllSystemTypeIndices(WorldSystemFilterFlags filterFlags, bool requireExecuteAlways = false)
        {
            var list = new NativeList<SystemTypeIndex>(32, Allocator.Temp);
            var seen = new HashSet<Type>();
            void AddCandidate(Type t)
            {
                if (t == null || t.IsAbstract || t.ContainsGenericParameters) return;
                if (t.GetCustomAttribute<DisableAutoCreationAttribute>() != null) return;
                bool isSys = t.IsValueType && typeof(ISystem).IsAssignableFrom(t);
                bool isGrp = t.IsClass && typeof(ComponentSystemGroup).IsAssignableFrom(t);
                if (!isSys && !isGrp) return;
                var filter = t.GetCustomAttribute<WorldSystemFilterAttribute>();
                if (filter != null && (filter.FilterFlags & filterFlags) == 0) return;
                if (seen.Add(t)) list.Add(TypeManager.GetSystemTypeIndex(t));
            }
            try
            {
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type[] types;
                    try { types = asm.GetTypes(); }
                    catch (ReflectionTypeLoadException ex)
                    {
                        var nonNull = new List<Type>(ex.Types.Length);
                        for (int k = 0; k < ex.Types.Length; k++) if (ex.Types[k] != null) nonNull.Add(ex.Types[k]!);
                        types = nonNull.ToArray();
                    }
                    foreach (Type t in types) AddCandidate(t);
                    foreach (var declaration in asm.GetCustomAttributes<RegisterGenericSystemTypeAttribute>())
                    {
                        var t = declaration.ConcreteType;
                        ValidateRegisteredSystemType(t);
                        TypeManager.GetSystemTypeIndex(t);
                        if (t.Assembly.GetCustomAttribute<DisableAutoCreationAttribute>() == null) AddCandidate(t);
                    }
                }
                return list;
            }
            catch { list.Dispose(); throw; }
        }

        public static void AddSystemsToRootLevelSystemGroups(World world, IReadOnlyList<Type> systemTypes)
        {
            var methodGetSys = typeof(World).GetMethod(nameof(World.GetOrCreateSystem), Type.EmptyTypes)!;
            var methodGetGrp = typeof(World).GetMethod(nameof(World.GetOrCreateSystemManaged), Type.EmptyTypes)!;
            for (int i = 0; i < systemTypes.Count; i++)
            {
                Type t = systemTypes[i];
                if (t.IsClass && typeof(ComponentSystemGroup).IsAssignableFrom(t))
                {
                    methodGetGrp.MakeGenericMethod(t).Invoke(world, null);
                }
                else if (t.IsValueType && typeof(ISystem).IsAssignableFrom(t))
                {
                    var handle = (SystemHandle)methodGetSys.MakeGenericMethod(t).Invoke(world, null)!;
                    var inGroup = t.GetCustomAttribute<UpdateInGroupAttribute>();
                    Type grpType = inGroup?.GroupType ?? typeof(SimulationSystemGroup);
                    var grp = (ComponentSystemGroup)methodGetGrp.MakeGenericMethod(grpType).Invoke(world, null)!;
                    grp.AddSystemToUpdateList(handle);
                }
            }
        }
    }
}
