using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Frent.Native
{
    /// <summary>
    /// Runs systems in a tree of groups, ordered by <see cref="UpdateInGroupAttribute"/> (with OrderFirst / OrderLast),
    /// <see cref="UpdateBeforeAttribute"/> and <see cref="UpdateAfterAttribute"/>, with command buffer playback points between
    /// them. The order is sorted once (on the first update after a change) and cached as a flat plan of stages:
    /// <list type="bullet">
    /// <item>a <b>segment</b>: the consecutive systems of one group with no subgroup or playback point between them. A segment
    /// runs on a <see cref="SystemScheduler"/>, so its systems run in parallel where their <see cref="SystemDesc"/>s allow it;
    /// conflicting systems keep the sorted order, and the ordering attributes between two systems of the segment become
    /// graph edges. Each system's own <see cref="SystemContext.CommandBuffer"/> plays back when its segment ends, so the next
    /// group (and the next subgroup) sees the structural changes;</item>
    /// <item>a <b>playback point</b>: plays every system's buffer for that point (see
    /// <see cref="SystemContext.GetCommandBuffer(PlaybackPoint)"/>), in the order the systems recorded them: systems after
    /// the point (recorded in the previous update) first, then the systems before it.</item>
    /// </list>
    /// Orders between systems of different groups apply to their ancestors under the closest common group. Unknown order
    /// targets and orders that contradict OrderFirst / OrderLast are ignored and listed in <see cref="Warnings"/>; cycles
    /// throw. Before a system starts, async jobs (see <see cref="JobHandle"/>) that touch what it declares are completed;
    /// jobs registered with <see cref="SystemContext.AddJobHandleForProducer"/> complete before their buffers play back.
    /// <para>
    /// .NET-side orchestration (managed class, boxes the systems); every per-system and per-point state that systems and
    /// jobs see is native. <see cref="Update(NativeWorld, in ScheduleOptions)"/> does not allocate after the first update.
    /// </para>
    /// </summary>
    public sealed unsafe class SystemPipeline : IDisposable
    {
        private enum Kind : byte { Group, System, Point }

        private sealed class Node
        {
            public Kind Kind;
            public Type? Type;
            public int Parent = -1;
            public bool First, Last;
            public string Name = "";
            public readonly List<int> Children = new List<int>();
            public readonly List<Type> Before = new List<Type>();
            public readonly List<Type> After = new List<Type>();

            // system
            public SystemScheduler.Box? Box;
            public SystemDesc Desc;
            public SystemExtra* Extra;
            public int Scheduler = -1;    // stage index of its segment
            public SystemId Local;        // id inside that segment's scheduler

            // point
            public int Point = -1;

            // group: stage range in the plan
            public int StageStart, StageEnd;
        }

        private sealed class Stage
        {
            public SystemScheduler? Scheduler; // segment
            public int Point = -1;             // playback point
            public int SystemPosition;         // systems placed before this stage (points start playback there)
        }

        private readonly NativeAllocator _allocator;
        private readonly List<Node> _nodes = new List<Node>();
        private readonly Dictionary<Type, int> _byType = new Dictionary<Type, int>();
        private readonly List<int> _systemNodes = new List<int>();  // by registration
        private readonly List<int> _pointNodes = new List<int>();   // by point index
        private readonly List<string> _warnings = new List<string>();
        private Stage[] _stages = Array.Empty<Stage>();
        private int _stageCount;
        private SystemExtra** _order;    // systems in execution order
        private int _orderCount;
        private bool _built;
        private bool _running;

        /// <summary>Creates a pipeline whose native data uses <paramref name="allocator"/>.</summary>
        public SystemPipeline(NativeAllocator allocator)
        {
            if (!allocator.IsValid) throw new ArgumentException("Allocator is not valid.");
            _allocator = allocator;
            _nodes.Add(new Node { Kind = Kind.Group, Name = "Root" }); // node 0
        }

        /// <summary>Creates a pipeline that uses the default allocator.</summary>
        public SystemPipeline() : this(NativeAllocator.Default) { }

        /// <summary>Number of registered systems.</summary>
        public int SystemCount => _systemNodes.Count;

        /// <summary>Orders that were ignored at the last build (unknown targets, contradictions with OrderFirst/OrderLast).</summary>
        public IReadOnlyList<string> Warnings { get { Build(); return _warnings; } }

        /// <summary>Number of stages of the cached plan (segments plus playback points).</summary>
        public int StageCount { get { Build(); return _stageCount; } }

        // ------------------------------------------------------------------ registration

        /// <summary>
        /// Registers a system. Its group and order come from the attributes on <typeparamref name="T"/>; without
        /// <see cref="UpdateInGroupAttribute"/> it goes into <see cref="SimulationGroup"/>. One instance per system type.
        /// </summary>
        public PipelineSystemId Add<T>(T system, in SystemDesc desc) where T : struct, ISystem
            => AddCore(typeof(T), new SystemScheduler.Box<T> { System = system }, desc, null);

        /// <summary>Registers a system in <paramref name="group"/>, overriding its <see cref="UpdateInGroupAttribute"/> group.</summary>
        public PipelineSystemId Add<T>(T system, in SystemDesc desc, Type group) where T : struct, ISystem
        {
            if (group == null) throw new ArgumentNullException(nameof(group));
            return AddCore(typeof(T), new SystemScheduler.Box<T> { System = system }, desc, group);
        }

        private PipelineSystemId AddCore(Type type, SystemScheduler.Box box, in SystemDesc desc, Type? group)
        {
            ThrowIfRunning();
            if (_byType.ContainsKey(type)) throw new InvalidOperationException($"{type.Name} is already registered in this pipeline.");
            if (desc.AfterCount != 0)
                throw new ArgumentException("SystemDesc.After refers to SystemScheduler ids; use UpdateAfter/UpdateBefore attributes in a pipeline.");
            var node = new Node { Kind = Kind.System, Type = type, Name = type.Name, Box = box, Desc = desc };
            ReadOrder(node, type, group, typeof(SimulationGroup));
            node.Extra = (SystemExtra*)Mem.AllocZeroed(_allocator, sizeof(SystemExtra));
            node.Extra->Allocator = _allocator;
            node.Extra->Own = EcbOps.Create(_allocator); // the system's own buffer, kept across rebuilds
            int index = AddNode(node, type);
            _systemNodes.Add(index);
            Invalidate();
            return new PipelineSystemId(_systemNodes.Count - 1);
        }

        /// <summary>Registers a group type (groups named by attributes are registered on their own).</summary>
        public void AddGroup<TGroup>() where TGroup : struct, ISystemGroup
        {
            ThrowIfRunning();
            EnsureGroup(typeof(TGroup), 0);
        }

        /// <summary>
        /// The playback point for <typeparamref name="TPoint"/>, registering it (and its group) on first use. Pass the value to
        /// systems, which record with <see cref="SystemContext.GetCommandBuffer(PlaybackPoint)"/>.
        /// </summary>
        public PlaybackPoint GetPlaybackPoint<TPoint>() where TPoint : struct, ICommandBufferPoint
        {
            Type type = typeof(TPoint);
            if (_byType.TryGetValue(type, out int existing)) return new PlaybackPoint(_nodes[existing].Point);
            ThrowIfRunning();
            var node = new Node { Kind = Kind.Point, Type = type, Name = type.Name, Point = _pointNodes.Count };
            ReadOrder(node, type, null, typeof(SimulationGroup));
            int index = AddNode(node, type);
            _pointNodes.Add(index);
            Invalidate();
            return new PlaybackPoint(node.Point);
        }

        /// <summary>The system's struct, by reference (to read or change its state between updates).</summary>
        public ref T Get<T>(PipelineSystemId id) where T : struct, ISystem
        {
            if ((uint)id.Index >= (uint)_systemNodes.Count) throw new ArgumentOutOfRangeException(nameof(id));
            if (_nodes[_systemNodes[id.Index]].Box is SystemScheduler.Box<T> b) return ref b.System;
            throw new InvalidCastException($"System {id.Index} is not a {typeof(T).Name}.");
        }

        private int AddNode(Node node, Type type)
        {
            int index = _nodes.Count;
            _nodes.Add(node);
            _byType.Add(type, index);
            _nodes[node.Parent].Children.Add(index);
            return index;
        }

        /// <summary>A type's ordering attributes, read by reflection once per type and process.</summary>
        private sealed class OrderInfo
        {
            public UpdateInGroupAttribute? InGroup;
            public Type[] Before = Type.EmptyTypes;
            public Type[] After = Type.EmptyTypes;

            private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, OrderInfo> Cache =
                new System.Collections.Concurrent.ConcurrentDictionary<Type, OrderInfo>();

            public static OrderInfo Of(Type type) => Cache.GetOrAdd(type, t => new OrderInfo
            {
                InGroup = t.GetCustomAttribute<UpdateInGroupAttribute>(false),
                Before = t.GetCustomAttributes<UpdateBeforeAttribute>(false).Select(a => a.Target).ToArray(),
                After = t.GetCustomAttributes<UpdateAfterAttribute>(false).Select(a => a.Target).ToArray(),
            });
        }

        private void ReadOrder(Node node, Type type, Type? groupOverride, Type defaultGroup)
        {
            OrderInfo info = OrderInfo.Of(type);
            var inGroup = info.InGroup;
            Type? group = groupOverride ?? inGroup?.GroupType ?? (defaultGroup == typeof(void) ? null : defaultGroup);
            node.First = inGroup?.OrderFirst ?? false;
            node.Last = inGroup?.OrderLast ?? false;
            if (node.First && node.Last) throw new InvalidOperationException($"{type.Name} is both OrderFirst and OrderLast.");
            node.Before.AddRange(info.Before);
            node.After.AddRange(info.After);
            node.Parent = group == null ? 0 : EnsureGroup(group, 0);
        }

        private int EnsureGroup(Type type, int depth)
        {
            if (_byType.TryGetValue(type, out int existing))
            {
                if (_nodes[existing].Kind != Kind.Group) throw new InvalidOperationException($"{type.Name} is not a group.");
                return existing;
            }
            if (!typeof(ISystemGroup).IsAssignableFrom(type)) throw new ArgumentException($"{type.Name} does not implement ISystemGroup.");
            if (depth > 64) throw new InvalidOperationException($"Group nesting through {type.Name} is a cycle.");
            var node = new Node { Kind = Kind.Group, Type = type, Name = type.Name };
            OrderInfo info = OrderInfo.Of(type);
            var inGroup = info.InGroup;
            node.First = inGroup?.OrderFirst ?? false;
            node.Last = inGroup?.OrderLast ?? false;
            node.Before.AddRange(info.Before);
            node.After.AddRange(info.After);
            int parent = inGroup == null ? 0 : EnsureGroup(inGroup.GroupType, depth + 1);
            if (_byType.TryGetValue(type, out existing)) return existing; // registered while walking a cycle
            node.Parent = parent;
            return AddNode(node, type);
        }

        // ------------------------------------------------------------------ build (sorted once, cached)

        /// <summary>Sorts every group and builds the stage plan now (done on the first update otherwise).</summary>
        public void Build()
        {
            if (_built) return;
            ThrowIfRunning();
            FreePlan();
            _warnings.Clear();

            // ordering edges per group, between the children that contain the two ends
            var edges = new Dictionary<int, List<int>>();
            for (int i = 1; i < _nodes.Count; i++)
            {
                Node n = _nodes[i];
                foreach (Type t in n.Before) AddOrder(edges, i, t, before: true);
                foreach (Type t in n.After) AddOrder(edges, i, t, before: false);
            }

            // sort every group's children
            var sorted = new List<int>[_nodes.Count];
            for (int g = 0; g < _nodes.Count; g++)
            {
                if (_nodes[g].Kind != Kind.Group) continue;
                sorted[g] = SortGroup(g, edges.TryGetValue(g, out var list) ? list : null);
            }

            // flatten into stages
            var stages = new List<Stage>();
            var order = new List<int>();
            var segment = new List<int>();
            Flatten(0, sorted, stages, order, segment);
            CloseSegment(stages, order, segment, edges);
            _stages = stages.ToArray();
            _stageCount = _stages.Length;

            // per-system point buffers (grown when points were added; recorded commands are kept)
            int points = _pointNodes.Count;
            foreach (int s in _systemNodes)
            {
                SystemExtra* x = _nodes[s].Extra;
                if (x->PointCount < points)
                {
                    x->Points = (EcbData**)Mem.Realloc(_allocator, x->Points, (long)x->PointCount * sizeof(void*),
                        (long)points * sizeof(void*), (long)x->PointCount * sizeof(void*));
                    for (int p = x->PointCount; p < points; p++) x->Points[p] = null;
                    x->PointCount = points;
                }
            }
            _orderCount = order.Count;
            _order = (SystemExtra**)Mem.Alloc(_allocator, Math.Max(1, _orderCount) * (long)sizeof(void*));
            for (int i = 0; i < _orderCount; i++) _order[i] = _nodes[order[i]].Extra;
            BuildSchedulers();
            _built = true;
        }

        /// <summary>
        /// Builds every segment's dependency graph. Segments are independent, so with enough systems they are built on the
        /// thread pool at the same time (the allocator is already called from job threads, so it is thread-safe).
        /// </summary>
        private void BuildSchedulers()
        {
            int segments = 0;
            foreach (var st in _stages) if (st.Scheduler != null) segments++;
            if (segments < 2 || _systemNodes.Count < ParallelBuildSystems)
            {
                foreach (var st in _stages) st.Scheduler?.Build();
                return;
            }
            var list = new SystemScheduler[segments];
            int k = 0;
            foreach (var st in _stages) if (st.Scheduler != null) list[k++] = st.Scheduler;
            // biggest first so the long graphs start early
            Array.Sort(list, (a, b) => b.Count.CompareTo(a.Count));
            try
            {
                System.Threading.Tasks.Parallel.ForEach(list, s => s.Build());
            }
            catch (AggregateException ex) when (ex.InnerExceptions.Count == 1)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
            }
        }

        /// <summary>Pipelines with at least this many systems build their segments in parallel.</summary>
        internal static int ParallelBuildSystems = 64;

        private void AddOrder(Dictionary<int, List<int>> edges, int node, Type target, bool before)
        {
            if (!_byType.TryGetValue(target, out int other))
            {
                // built-in groups and points order themselves against each other; one that is not used is not a mistake
                if (target.Assembly == typeof(SystemPipeline).Assembly) return;
                _warnings.Add($"{_nodes[node].Name}: order target {target.Name} is not registered; ignored.");
                return;
            }
            if (other == node) return;
            // walk both up to the closest common group
            int a = node, b = other;
            int da = Depth(a), db = Depth(b);
            while (da > db) { a = _nodes[a].Parent; da--; }
            while (db > da) { b = _nodes[b].Parent; db--; }
            if (a == b)
                throw new InvalidOperationException($"{_nodes[node].Name} cannot be ordered against {_nodes[other].Name}: one contains the other.");
            while (_nodes[a].Parent != _nodes[b].Parent) { a = _nodes[a].Parent; b = _nodes[b].Parent; }
            int group = _nodes[a].Parent;
            if (!edges.TryGetValue(group, out var list)) edges[group] = list = new List<int>();
            // a holds node, b holds the target
            if (before) { list.Add(a); list.Add(b); }
            else { list.Add(b); list.Add(a); }
        }

        private int Depth(int node)
        {
            int d = 0;
            while (node != 0) { node = _nodes[node].Parent; d++; }
            return d;
        }

        private List<int> SortGroup(int g, List<int>? groupEdges)
        {
            List<int> children = _nodes[g].Children; // registration order
            int n = children.Count;
            var result = new List<int>(n);
            if (n == 0) return result;
            var local = new Dictionary<int, int>(n);
            for (int i = 0; i < n; i++) local[children[i]] = i;
            int edgeCount = groupEdges == null ? 0 : groupEdges.Count / 2;
            int scratchInts = SystemSorter.ScratchInts(n, edgeCount);
            long bytes = (long)n + (long)sizeof(int) * (2L * edgeCount + n + scratchInts) + n;
            byte* block = (byte*)Mem.Alloc(_allocator, Math.Max(16, bytes));
            try
            {
                byte* bucket = block;
                byte* stuck = bucket + n;
                int* e = (int*)Mem.AlignUp8(stuck + n);
                int* order = e + 2 * edgeCount;
                int* scratch = order + n;
                for (int i = 0; i < n; i++)
                {
                    Node c = _nodes[children[i]];
                    bucket[i] = (byte)(c.First ? 0 : c.Last ? 2 : 1);
                }
                for (int k = 0; k < edgeCount; k++)
                {
                    e[2 * k] = local[groupEdges![2 * k]];
                    e[2 * k + 1] = local[groupEdges[2 * k + 1]];
                }
                int cycle = SystemSorter.Sort(n, bucket, e, edgeCount, order, scratch, stuck, out int ignored);
                if (cycle >= 0)
                {
                    var names = new List<string>();
                    for (int i = 0; i < n; i++) if (stuck[i] != 0 && bucket[i] == bucket[cycle]) names.Add(_nodes[children[i]].Name);
                    throw new InvalidOperationException($"Ordering cycle in {_nodes[g].Name}: {string.Join(", ", names)}.");
                }
                if (ignored != 0)
                    for (int k = 0; k < edgeCount; k++)
                        if (bucket[e[2 * k]] > bucket[e[2 * k + 1]])
                            _warnings.Add($"{_nodes[g].Name}: {_nodes[children[e[2 * k]]].Name} before {_nodes[children[e[2 * k + 1]]].Name} contradicts OrderFirst/OrderLast; ignored.");
                for (int i = 0; i < n; i++) result.Add(children[order[i]]);
            }
            finally
            {
                Mem.Free(_allocator, block, Math.Max(16, bytes));
            }
            return result;
        }

        private void Flatten(int g, List<int>[] sorted, List<Stage> stages, List<int> order, List<int> segment)
        {
            Node group = _nodes[g];
            CloseSegment(stages, order, segment, null);
            group.StageStart = stages.Count;
            foreach (int c in sorted[g])
            {
                Node child = _nodes[c];
                switch (child.Kind)
                {
                    case Kind.System:
                        segment.Add(c);
                        break;
                    case Kind.Point:
                        CloseSegment(stages, order, segment, null);
                        stages.Add(new Stage { Point = child.Point, SystemPosition = order.Count });
                        break;
                    default:
                        Flatten(c, sorted, stages, order, segment);
                        break;
                }
            }
            CloseSegment(stages, order, segment, null);
            group.StageEnd = stages.Count;
        }

        private void CloseSegment(List<Stage> stages, List<int> order, List<int> segment, Dictionary<int, List<int>>? unused)
        {
            if (segment.Count == 0) return;
            var scheduler = new SystemScheduler(_allocator);
            int stageIndex = stages.Count;
            var local = new Dictionary<int, SystemId>(segment.Count);
            foreach (int s in segment)
            {
                Node n = _nodes[s];
                n.Scheduler = stageIndex;
                n.Local = scheduler.AddBox(n.Box!, n.Desc, n.Extra);
                local[s] = n.Local;
                order.Add(s);
            }
            // OrderFirst / middle / OrderLast are kept even between systems that touch different types
            for (int i = 0; i < segment.Count; i++)
                for (int j = i + 1; j < segment.Count; j++)
                    if (Bucket(_nodes[segment[i]]) < Bucket(_nodes[segment[j]]))
                        scheduler.AddOrderEdge(_nodes[segment[i]].Local, _nodes[segment[j]].Local);
            // explicit orders between two systems of this segment become graph edges (the sort already put them in order)
            foreach (int s in segment)
            {
                Node n = _nodes[s];
                foreach (Type t in n.Before)
                    if (_byType.TryGetValue(t, out int o) && local.TryGetValue(o, out var oid) && n.Local.Index < oid.Index) scheduler.AddOrderEdge(n.Local, oid);
                foreach (Type t in n.After)
                    if (_byType.TryGetValue(t, out int o) && local.TryGetValue(o, out var oid) && oid.Index < n.Local.Index) scheduler.AddOrderEdge(oid, n.Local);
            }
            stages.Add(new Stage { Scheduler = scheduler, SystemPosition = order.Count });
            segment.Clear();
        }

        private static int Bucket(Node n) => n.First ? 0 : n.Last ? 2 : 1;

        // ------------------------------------------------------------------ running

        /// <summary>Runs every stage once: segments in parallel inside, playback points in between.</summary>
        public void Update(NativeWorld world, in ScheduleOptions options = default)
        {
            Build();
            RunStages(world, options, 0, _stageCount);
        }

        /// <summary>Runs only the stages of <typeparamref name="TGroup"/> (and its subgroups), e.g. a root group per frame phase.</summary>
        public void Update<TGroup>(NativeWorld world, in ScheduleOptions options = default) where TGroup : struct, ISystemGroup
        {
            Build();
            if (!_byType.TryGetValue(typeof(TGroup), out int g) || _nodes[g].Kind != Kind.Group) return;
            RunStages(world, options, _nodes[g].StageStart, _nodes[g].StageEnd);
        }

        private void RunStages(NativeWorld world, in ScheduleOptions options, int from, int to)
        {
            if (!world.IsCreated) throw new ArgumentException("World is not created.");
            ThrowIfRunning();
            _running = true;
            try
            {
                for (int i = from; i < to; i++)
                {
                    Stage st = _stages[i];
                    if (st.Scheduler != null) st.Scheduler.Run(world, options);
                    else PlayPoint(world, st.Point, st.SystemPosition);
                }
            }
            finally
            {
                _running = false;
            }
        }

        private void PlayPoint(NativeWorld world, int point, int position)
        {
            int n = _orderCount;
            for (int k = 0; k < n; k++)
            {
                int i = position + k;
                if (i >= n) i -= n;
                SystemExtra* x = _order[i];
                EcbData* d = x->Points[point];
                if (d == null) continue;
                x->Producer.Complete(); // jobs still writing into the buffer
                if (!EcbOps.IsEmpty(d)) EcbOps.Playback(d, world._data);
            }
        }

        /// <summary>Names of the systems and playback points in the order they run (diagnostics; allocates).</summary>
        public string[] GetExecutionOrder()
        {
            Build();
            var result = new List<string>();
            for (int i = 0; i < _stageCount; i++)
            {
                Stage st = _stages[i];
                if (st.Scheduler == null) { result.Add(_nodes[_pointNodes[st.Point]].Name); continue; }
                for (int k = 0; k < st.Scheduler.Count; k++)
                    foreach (int s in _systemNodes)
                        if (_nodes[s].Scheduler == i && _nodes[s].Local.Index == k) { result.Add(_nodes[s].Name); break; }
            }
            return result.ToArray();
        }

        /// <summary>The sorted children (systems, groups, points) of <typeparamref name="TGroup"/> (diagnostics; allocates).</summary>
        public string[] GetGroupOrder<TGroup>() where TGroup : struct, ISystemGroup
        {
            Build();
            if (!_byType.TryGetValue(typeof(TGroup), out int g)) return Array.Empty<string>();
            var edges = new Dictionary<int, List<int>>();
            var saved = new List<string>(_warnings);
            for (int i = 1; i < _nodes.Count; i++)
            {
                foreach (Type t in _nodes[i].Before) AddOrder(edges, i, t, before: true);
                foreach (Type t in _nodes[i].After) AddOrder(edges, i, t, before: false);
            }
            _warnings.Clear();
            _warnings.AddRange(saved);
            var list = SortGroup(g, edges.TryGetValue(g, out var l) ? l : null);
            _warnings.Clear();
            _warnings.AddRange(saved);
            var names = new string[list.Count];
            for (int i = 0; i < names.Length; i++) names[i] = _nodes[list[i]].Name;
            return names;
        }

        /// <summary>The segment scheduler a system runs on (its level and dependencies inside the segment).</summary>
        public SystemScheduler GetScheduler(PipelineSystemId id)
        {
            Build();
            Node n = _nodes[_systemNodes[id.Index]];
            return _stages[n.Scheduler].Scheduler!;
        }

        private void Invalidate() => _built = false;

        private void ThrowIfRunning()
        {
            if (_running) throw new InvalidOperationException("The pipeline is running.");
        }

        private void FreePlan()
        {
            for (int i = 0; i < _stageCount; i++) _stages[i].Scheduler?.Dispose();
            _stages = Array.Empty<Stage>();
            _stageCount = 0;
            if (_order != null) Mem.Free(_allocator, _order, Math.Max(1, _orderCount) * (long)sizeof(void*));
            _order = null;
            _orderCount = 0;
        }

        /// <summary>Frees the plan, every system's playback point buffers and the segment schedulers.</summary>
        public void Dispose()
        {
            FreePlan();
            foreach (int s in _systemNodes)
            {
                SystemExtra* x = _nodes[s].Extra;
                if (x == null) continue;
                x->Producer.Complete();
                for (int p = 0; p < x->PointCount; p++) if (x->Points[p] != null) EcbOps.Destroy(x->Points[p]);
                if (x->Points != null) Mem.Free(_allocator, x->Points, (long)x->PointCount * sizeof(void*));
                if (x->Own != null) EcbOps.Destroy(x->Own);
                Mem.Free(_allocator, x, sizeof(SystemExtra));
                _nodes[s].Extra = null;
            }
            _built = false;
        }
    }
}
