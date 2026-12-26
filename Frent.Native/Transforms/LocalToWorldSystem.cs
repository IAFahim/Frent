using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Frent.Native.Mathematics;

namespace Frent.Native.Transforms
{
    /// <summary>
    /// Pass 1 of <see cref="LocalToWorldSystem"/>: for every chunk of children (entities with <see cref="Parent"/>) whose
    /// LocalTransform, PostTransformMatrix or Parent column changed, marks each row's ancestors in a per-entity dirty table,
    /// climbing until it reaches a root or an ancestor that is already marked. The walk (pass 3) uses the marks to skip
    /// subtrees in which nothing changed. Run it over <see cref="LocalToWorldPass.ChildrenQuery"/>. Burst-compatible:
    /// pointers and integers only; concurrent marking is a benign race (every writer stores 1).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct MarkTransformHierarchyJob : IChunkJob
    {
        internal WorldData* World;
        internal byte* Dirty;
        internal int* AnyMarked;
        internal ComponentType LocalTransformType;
        internal ComponentType PostTransformType;
        internal ComponentType ParentType;
        internal uint Since;

        /// <inheritdoc/>
        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            if (!chunk.DidChange(LocalTransformType, Since) && !chunk.DidChange(ParentType, Since)
                && !chunk.DidChange(PostTransformType, Since)) return;
            Parent* parents = chunk.GetComponents<Parent>(ParentType);
            if (parents == null) return;
            WorldData* w = World;
            byte* dirty = Dirty;
            int parentType = ParentType.TypeIndex;
            bool marked = false;
            for (int i = 0, n = chunk.Count; i < n; i++)
            {
                Entity p = parents[i].Value;
                // climb: mark p, then p's parent, ... stop at a root, a dead entity or an entity that is already marked
                // (whoever marked it climbs on from there, and a cycle stops after one lap).
                while (TransformAccess.Locate(w, p, out ChunkHeader* c, out ArchetypeData* a, out int row))
                {
                    if (dirty[p.Index] != 0) break;
                    dirty[p.Index] = 1;
                    marked = true;
                    int off = TransformAccess.Offset(a, parentType);
                    if (off < 0) break;
                    p = ((Parent*)((byte*)c + off))[row].Value;
                }
            }
            if (marked) *AnyMarked = 1;
        }
    }

    /// <summary>
    /// Pass 2 of <see cref="LocalToWorldSystem"/>: computes <see cref="LocalToWorld"/> of roots (entities with
    /// LocalTransform and LocalToWorld and no Parent) in chunks whose LocalTransform or PostTransformMatrix changed, and
    /// marks the LocalToWorld column changed. Run it over <see cref="LocalToWorldPass.RootsQuery"/>. Burst-compatible.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct RootLocalToWorldJob : IChunkJob
    {
        internal ComponentType LocalTransformType;
        internal ComponentType PostTransformType;
        internal ComponentType LocalToWorldType;
        internal uint Since;
        internal uint Version;
        internal int Full;

        /// <inheritdoc/>
        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            if (Full == 0 && !chunk.DidChange(LocalTransformType, Since) && !chunk.DidChange(PostTransformType, Since)) return;
            LocalTransform* lt = chunk.GetComponents<LocalTransform>(LocalTransformType);
            LocalToWorld* ltw = chunk.GetComponents<LocalToWorld>(LocalToWorldType);
            PostTransformMatrix* ptm = chunk.GetComponents<PostTransformMatrix>(PostTransformType);
            int n = chunk.Count;
            if (ptm == null)
            {
                for (int i = 0; i < n; i++) ltw[i].Value = lt[i].ToMatrix();
            }
            else
            {
                for (int i = 0; i < n; i++)
                {
                    float4x4 trs = lt[i].ToMatrix();
                    TransformMath.Mul(&trs, &ptm[i].Value, &ltw[i].Value);
                }
            }
            chunk.MarkChanged(LocalToWorldType, Version);
        }
    }

    /// <summary>
    /// A parent whose children the walk handed to the wide pass (<see cref="WideChildLocalToWorldJob"/>) because its
    /// Child buffer is long: the children, the parent's world matrix and whether it was recomputed. 32 bytes.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct WideTransformNode
    {
        internal Entity* Children;
        internal float4x4* ParentLtw;
        internal int Count;
        internal int ParentChanged;
        internal int Start;   // index of the first child in the wide pass's flat range
        internal int Pad;
    }

    /// <summary>
    /// Pass 3 of <see cref="LocalToWorldSystem"/>: for each root that has children (<see cref="LocalTransform"/> is not
    /// required on the root; its <see cref="LocalToWorld"/> is read), walks the hierarchy depth-first through the
    /// <see cref="Child"/> buffers and writes <c>LocalToWorld(child) = LocalToWorld(parent) * local(child)</c>. A child is
    /// recomputed when its parent was recomputed or its own chunk's LocalTransform, PostTransformMatrix or Parent column
    /// changed (a <see cref="Static"/> child only for the latter); its subtree is entered only when it was recomputed or
    /// pass 1 marked it, so unchanged subtrees are skipped. Every root's tree is independent, so chunks of roots run in
    /// parallel. When the pass was begun with wide splitting, a parent (root or not) with at least the split threshold of
    /// children is not walked here but handed to the wide pass, which splits its children over the threads. Run it over
    /// <see cref="LocalToWorldPass.RootsWithChildrenQuery"/>. Burst-compatible: an explicit stack (32 frames inline, then
    /// a block from the world's allocator), pointers only, one atomic increment per handed-over parent.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct ChildLocalToWorldJob : IChunkJob
    {
        internal WorldData* World;
        internal byte* Dirty;
        internal ComponentType LocalToWorldType;
        internal ComponentType ChildType;
        internal ComponentType LocalTransformType;
        internal ComponentType PostTransformType;
        internal int LocalTransformIndex;
        internal int PostTransformIndex;
        internal int ParentIndex;
        internal int LocalToWorldIndex;
        internal int ChildIndex;
        internal int StaticIndex;
        internal uint Since;
        internal uint Version;
        internal int Full;
        // wide splitting (SplitThreshold 0: off): parents with at least SplitThreshold children go to WideOut
        internal int SplitThreshold;
        internal int WideCapacity;
        internal WideTransformNode* WideOut;
        internal int* WideOutCount;

        private struct Frame
        {
            public Entity* Children;
            public float4x4* ParentLtw;
            public int Count;
            public int Next;
            public int ParentChanged;
        }

        private const int InlineFrames = 32;

        private struct InlineStack
        {
#pragma warning disable CS0649
            public fixed byte Bytes[InlineFrames * 32]; // sizeof(Frame) == 32
#pragma warning restore CS0649
        }

        /// <inheritdoc/>
        [SkipLocalsInit]
        public void Execute(in ChunkView chunk, int chunkIndexInQuery)
        {
            // The roots' matrices changed when their LocalTransform or PostTransformMatrix changed (pass 2 recomputed them),
            // or, for roots without LocalTransform, when their owner wrote LocalToWorld. Pass 2's own LocalToWorld writes
            // are not a reason: they follow from the first two.
            bool rootsChanged = Full != 0 || chunk.DidChange(LocalTransformType, Since) || chunk.DidChange(PostTransformType, Since)
                || (!chunk.Has(LocalTransformType) && chunk.DidChange(LocalToWorldType, Since));
            LocalToWorld* ltw = chunk.GetComponents<LocalToWorld>(LocalToWorldType);
            BufferAccessor<Child> children = chunk.GetBufferAccessor<Child>(ChildType);
            if (ltw == null || !children.IsCreated) return;
            int* indices = chunk.Entities.Indices;

            InlineStack inline;
            Frame* stack = (Frame*)inline.Bytes;
            int capacity = InlineFrames;
            Frame* heap = null;
            for (int r = 0, n = chunk.Count; r < n; r++)
            {
                if (!rootsChanged && Dirty[indices[r]] == 0) continue;
                DynamicBuffer<Child> buffer = children[r];
                int length = buffer.Length;
                if (length == 0) continue;
                var kids = (Entity*)buffer.AsPointer();
                if (length >= SplitThreshold && SplitThreshold > 0 && TryHandOver(kids, length, &ltw[r].Value, rootsChanged)) continue;
                stack[0] = new Frame
                {
                    Children = kids,
                    Count = length,
                    ParentLtw = &ltw[r].Value,
                    ParentChanged = rootsChanged ? 1 : 0,
                };
                int depth = 1;
                Walk(ref stack, ref depth, ref capacity, ref heap);
            }
            if (heap != null) Mem.Free(World->Allocator, heap, (long)capacity * sizeof(Frame));
        }

        /// <summary>
        /// Wide pass body: walks children [<paramref name="start"/>, <paramref name="end"/>) of the flat range that the
        /// handed-over parents <paramref name="nodes"/> span (sorted by <see cref="WideTransformNode.Start"/>).
        /// </summary>
        [SkipLocalsInit]
        internal void ExecuteWide(WideTransformNode* nodes, int nodeCount, int start, int end)
        {
            int lo = 0, hi = nodeCount - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (nodes[mid].Start <= start) lo = mid;
                else hi = mid - 1;
            }
            InlineStack inline;
            Frame* stack = (Frame*)inline.Bytes;
            int capacity = InlineFrames;
            Frame* heap = null;
            for (int i = lo, pos = start; pos < end && i < nodeCount; i++)
            {
                WideTransformNode* node = nodes + i;
                int from = pos - node->Start;
                int to = Math.Min(node->Count, end - node->Start);
                if (to > from)
                {
                    stack[0] = new Frame
                    {
                        Children = node->Children + from,
                        Count = to - from,
                        ParentLtw = node->ParentLtw,
                        ParentChanged = node->ParentChanged,
                    };
                    int depth = 1;
                    Walk(ref stack, ref depth, ref capacity, ref heap);
                }
                pos = node->Start + to;
            }
            if (heap != null) Mem.Free(World->Allocator, heap, (long)capacity * sizeof(Frame));
        }

        /// <summary>Appends a parent to the wide pass's list; false when the list is full (the caller walks it itself).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool TryHandOver(Entity* children, int count, float4x4* parentLtw, bool parentChanged)
        {
            int i = System.Threading.Interlocked.Increment(ref *WideOutCount) - 1;
            if (i >= WideCapacity) return false;
            WideOut[i] = new WideTransformNode { Children = children, ParentLtw = parentLtw, Count = count, ParentChanged = parentChanged ? 1 : 0 };
            return true;
        }

        private void Walk(ref Frame* stack, ref int depth, ref int capacity, ref Frame* heap)
        {
            WorldData* w = World;
            byte* dirty = Dirty;
            uint since = Since, version = Version;
            bool full = Full != 0;
            int split = SplitThreshold > 0 ? SplitThreshold : int.MaxValue;
            // per-archetype column layout, cached across siblings (they usually share an archetype and a chunk)
            ArchetypeData* cachedArch = null;
            int ltwOff = -1, ltOff = -1, ptmOff = -1, childOff = -1, childSize = 0;
            int ltwCol = -1, ltCol = -1, ptmCol = -1, parentCol = -1, staticCol = -1;
            ChunkHeader* cachedChunk = null;
            bool cachedChanged = false;
            while (depth > 0)
            {
                Frame* top = stack + (depth - 1);
                if (top->Next == top->Count)
                {
                    depth--;
                    continue;
                }
                Entity e = top->Children[top->Next++];
                if (!TransformAccess.Locate(w, e, out ChunkHeader* c, out ArchetypeData* a, out int row)) continue;
                if (a != cachedArch)
                {
                    cachedArch = a;
                    ltwOff = TransformAccess.Offset(a, LocalToWorldIndex);
                    ltOff = TransformAccess.Offset(a, LocalTransformIndex);
                    ptmOff = TransformAccess.Offset(a, PostTransformIndex);
                    ltwCol = TransformAccess.Column(a, LocalToWorldIndex);
                    ltCol = TransformAccess.Column(a, LocalTransformIndex);
                    ptmCol = TransformAccess.Column(a, PostTransformIndex);
                    parentCol = TransformAccess.Column(a, ParentIndex);
                    staticCol = TransformAccess.Column(a, StaticIndex);
                    int childCol = TransformAccess.Column(a, ChildIndex);
                    childOff = childCol >= 0 ? a->Offsets[childCol] : -1;
                    childSize = childCol >= 0 ? a->Sizes[childCol] : 0;
                    cachedChunk = null;
                }
                if (ltwOff < 0) continue; // no LocalToWorld: the subtree has nothing to inherit from

                // recomputed when the parent was (unless static) or the entity's own chunk changed
                bool changed = full || (top->ParentChanged != 0 && staticCol < 0);
                if (!changed)
                {
                    if (c != cachedChunk)
                    {
                        cachedChunk = c;
                        uint* v = TransformAccess.Versions(c);
                        cachedChanged = (ltCol >= 0 && (int)(v[ltCol] - since) > 0)
                            || (parentCol >= 0 && (int)(v[parentCol] - since) > 0)
                            || (ptmCol >= 0 && (int)(v[ptmCol] - since) > 0)
                            || (staticCol >= 0 && (int)(v[staticCol] - since) > 0);
                    }
                    changed = cachedChanged;
                }

                float4x4* mine = (float4x4*)((byte*)c + ltwOff) + row;
                if (changed)
                {
                    float4x4* ptm = ptmOff >= 0 ? &((PostTransformMatrix*)((byte*)c + ptmOff))[row].Value : null;
                    if (ltOff >= 0)
                    {
                        var lt = (LocalTransform*)((byte*)c + ltOff) + row;
                        if (ptm == null)
                        {
                            TransformMath.MulTrs(top->ParentLtw, lt, mine);
                        }
                        else
                        {
                            float4x4 tmp;
                            TransformMath.MulTrs(top->ParentLtw, lt, &tmp);
                            TransformMath.Mul(&tmp, ptm, mine);
                        }
                    }
                    else if (ptm != null) TransformMath.Mul(top->ParentLtw, ptm, mine);
                    else *mine = *top->ParentLtw;
                    TransformAccess.Versions(c)[ltwCol] = version;
                }
                else if (dirty[e.Index] == 0)
                {
                    continue; // nothing in this subtree changed
                }

                if (childOff < 0) continue;
                var h = (BufferHeader*)((byte*)c + childOff + (nint)row * childSize);
                int length = h->Length;
                if (length == 0) continue;
                Entity* kids = TransformAccess.Elements<Entity>(h);
                if (length >= split && TryHandOver(kids, length, mine, changed)) continue;
                if (depth == capacity) Grow(ref stack, ref capacity, ref heap, depth);
                stack[depth++] = new Frame
                {
                    Children = kids,
                    Count = length,
                    ParentLtw = mine,
                    ParentChanged = changed ? 1 : 0,
                };
            }
        }

        private void Grow(ref Frame* stack, ref int capacity, ref Frame* heap, int used)
        {
            int cap = capacity * 2;
            var p = (Frame*)Mem.Alloc(World->Allocator, (long)cap * sizeof(Frame));
            Mem.Copy(p, stack, (long)used * sizeof(Frame));
            if (heap != null) Mem.Free(World->Allocator, heap, (long)capacity * sizeof(Frame));
            heap = p;
            stack = p;
            capacity = cap;
        }
    }

    /// <summary>
    /// The wide pass of <see cref="LocalToWorldSystem"/>: walks the children of the parents that the walk
    /// (<see cref="ChildLocalToWorldJob"/>) handed over, as one flat index range split over the threads (an
    /// <see cref="IParallelForJob"/>, run with <see cref="NativeJobs.ParallelFor{TJob}(ref TJob, int, in ScheduleOptions)"/>).
    /// It may hand over parents again, for the next round. See <see cref="LocalToWorldSystem.NextWideBatch"/>.
    /// Burst-compatible.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct WideChildLocalToWorldJob : IParallelForJob
    {
        internal ChildLocalToWorldJob Inner;
        internal WideTransformNode* Nodes;
        internal int NodeCount;

        /// <inheritdoc/>
        public void Execute(int start, int end, int threadIndex) => Inner.ExecuteWide(Nodes, NodeCount, start, end);
    }

    /// <summary>
    /// One update of <see cref="LocalToWorldSystem"/> split into its three chunk jobs, for callers that schedule the jobs
    /// themselves (for example as Unity <c>IJobParallelFor</c> over <see cref="NativeQuery.GetChunk"/>, after
    /// <see cref="NativeQuery.UpdateChunkCache"/>). Run the passes in order, each to completion: <see cref="MarkJob"/> over
    /// <see cref="ChildrenQuery"/> (skip when <see cref="RunMark"/> is false), <see cref="RootJob"/> over
    /// <see cref="RootsQuery"/>, <see cref="ChildJob"/> over <see cref="RootsWithChildrenQuery"/>; when the pass was
    /// begun with wide splitting, then, while <see cref="LocalToWorldSystem.NextWideBatch"/> returns true,
    /// <see cref="WideJob"/> over [0, count); then call <see cref="LocalToWorldSystem.EndUpdate"/>. No structural change
    /// may happen in between.
    /// </summary>
    public struct LocalToWorldPass
    {
        /// <summary>Entities with <see cref="Parent"/>.</summary>
        public NativeQuery ChildrenQuery;
        /// <summary>Entities with LocalTransform and LocalToWorld and no Parent.</summary>
        public NativeQuery RootsQuery;
        /// <summary>Entities with a Child buffer and LocalToWorld and no Parent.</summary>
        public NativeQuery RootsWithChildrenQuery;
        /// <summary>Pass 1.</summary>
        public MarkTransformHierarchyJob MarkJob;
        /// <summary>Pass 2.</summary>
        public RootLocalToWorldJob RootJob;
        /// <summary>Pass 3.</summary>
        public ChildLocalToWorldJob ChildJob;
        /// <summary>Pass 3, wide rounds (only with wide splitting; set up by <see cref="LocalToWorldSystem.NextWideBatch"/>).</summary>
        public WideChildLocalToWorldJob WideJob;
        /// <summary>False on a full update (everything is recomputed, so pass 1 has nothing to do).</summary>
        public bool RunMark;
        /// <summary>True when this update recomputes every LocalToWorld (first update, or after <see cref="LocalToWorldSystem.RequestFullUpdate"/>).</summary>
        public bool Full;
    }

    /// <summary>
    /// Computes <see cref="LocalToWorld"/> for every entity with LocalToWorld: roots from their LocalTransform (and
    /// PostTransformMatrix), children from their parent's LocalToWorld through the <see cref="Child"/> buffers that
    /// <see cref="ParentSystem"/> maintains (run that system first). Only chunks whose LocalTransform, PostTransformMatrix or
    /// Parent column changed since the previous update are recomputed, plus everything below them; unchanged subtrees are
    /// skipped. Change detection uses chunk change versions, so call <see cref="NativeWorld.IncrementVersion"/> once per
    /// frame and mark columns you write through raw pointers with <see cref="ChunkView.MarkChanged"/>.
    /// <para>
    /// The struct is a handle to native state shared by its copies (the scheduler keeps a copy); create it with
    /// <see cref="Create"/> and call <see cref="Dispose"/> once on any copy. As a scheduler system it reads LocalTransform,
    /// PostTransformMatrix, Parent and Child and writes LocalToWorld (<see cref="Describe"/>).
    /// </para>
    /// </summary>
    public unsafe struct LocalToWorldSystem : ISystem, IDisposable
    {
        private struct State
        {
            public WorldData* World;
            public NativeAllocator Allocator; // the world's, kept here so Dispose works after the world is gone
            public byte* Dirty;            // one byte per entity slot, plus the AnyMarked int at the end
            public int DirtyCapacity;
            public uint LastVersion;
            public int HasRun;
            public int InUpdate;
            public NativeQuery Children;
            public NativeQuery Roots;
            public NativeQuery RootsWithChildren;
            public ComponentType LocalTransform;
            public ComponentType PostTransform;
            public ComponentType Parent;
            public ComponentType LocalToWorld;
            public ComponentType Child;
            public ComponentType Static;
            public int SplitThreshold;     // Run's wide splitting threshold (0: off)
            public WideTransformNode* Wide; // two lists of WideCapacity nodes, then two counts
            public int WideCapacity;
            public int WideCurrent;         // the list the last walk round wrote
        }

        private State* _state;

        /// <summary>Creates the system for <paramref name="world"/> (creates its queries; main thread).</summary>
        public static LocalToWorldSystem Create(NativeWorld world)
        {
            if (!world.IsCreated) throw new ArgumentException("World is not created.", nameof(world));
            var s = (State*)Mem.AllocZeroed(world.Allocator, sizeof(State));
            s->World = world._data;
            s->Allocator = world.Allocator;
            s->LocalTransform = ComponentType<LocalTransform>.Value;
            s->PostTransform = ComponentType<PostTransformMatrix>.Value;
            s->Parent = ComponentType<Parent>.Value;
            s->LocalToWorld = ComponentType<LocalToWorld>.Value;
            s->Child = ComponentType<Child>.Value;
            s->Static = ComponentType<Static>.Value;
            s->SplitThreshold = DefaultWideSplitThreshold;
            s->Children = world.Query().With<Parent>().Build();
            s->Roots = world.Query().With<LocalTransform>().With<LocalToWorld>().Without<Parent>().Build();
            s->RootsWithChildren = world.Query().With<Child>().With<LocalToWorld>().Without<Parent>().Build();
            return new LocalToWorldSystem { _state = s };
        }

        /// <summary>
        /// The scheduler description: reads LocalTransform, PostTransformMatrix, Parent and Child, writes LocalToWorld.
        /// Main thread.
        /// </summary>
        public static SystemDesc Describe()
            => default(SystemDesc).Read<LocalTransform>().Read<PostTransformMatrix>().Read<Parent>().Read<Child>().Write<LocalToWorld>();

        /// <summary>True until <see cref="Dispose"/>.</summary>
        public readonly bool IsCreated => _state != null;

        /// <summary>Makes the next update recompute every LocalToWorld.</summary>
        public readonly void RequestFullUpdate() => _state->HasRun = 0;

        /// <summary>The default of <see cref="WideSplitThreshold"/>.</summary>
        public const int DefaultWideSplitThreshold = 256;

        /// <summary>
        /// <see cref="Run(NativeWorld, in ScheduleOptions)"/> hands a parent with at least this many children to the wide
        /// pass, which splits its children over the threads (a hierarchy whose fan-out is under one root or one node is
        /// otherwise walked by one thread). 0 turns splitting off; it is also off when the options allow one thread.
        /// Default <see cref="DefaultWideSplitThreshold"/>.
        /// </summary>
        public int WideSplitThreshold
        {
            readonly get => _state->SplitThreshold;
            set => _state->SplitThreshold = value < 0 ? 0 : value;
        }

        /// <inheritdoc/>
        public void Update(ref SystemContext context) => Run(context.World, context.Options);

        /// <summary>Runs one update with default <see cref="ScheduleOptions"/> (all cores, small work inline).</summary>
        public readonly void Run(NativeWorld world) => Run(world, default);

        /// <summary>
        /// Runs one update: the three passes with <see cref="NativeQuery.ScheduleParallel{TJob}(TJob, in ScheduleOptions)"/>
        /// (blocking). <see cref="ScheduleOptions.Threads(int)"/> with 1 runs everything on the calling thread.
        /// </summary>
        public readonly void Run(NativeWorld world, in ScheduleOptions options)
        {
            // wide splitting only pays off with more than one thread
            int threads = !ThreadSupport.Available ? 1 : options.MaxThreads > 0 ? options.MaxThreads : Environment.ProcessorCount;
            LocalToWorldPass pass = BeginUpdate(world, splitWide: threads > 1);
            State* s = _state;
            try
            {
                long minPer = options.MinItemsPerThread > 0 ? options.MinItemsPerThread : ScheduleOptions.DefaultMinItemsPerThread;
                uint since = pass.RootJob.Since;
                // Each pass is planned on the rows it will actually touch (rows of changed chunks), so a quiet frame wakes
                // no thread and a small change runs inline.
                if (pass.RunMark)
                {
                    long changed = ChangedRows(pass.ChildrenQuery, s->LocalTransform, s->PostTransform, s->Parent, since, out long total);
                    if (changed > 0) pass.ChildrenQuery.ScheduleParallel(pass.MarkJob, Scaled(options, minPer, total, changed));
                }
                {
                    long total, changed;
                    if (pass.Full) total = changed = pass.RootsQuery.CalculateEntityCountWithoutFiltering();
                    else changed = ChangedRows(pass.RootsQuery, s->LocalTransform, s->PostTransform, s->PostTransform, since, out total);
                    if (changed > 0) pass.RootsQuery.ScheduleParallel(pass.RootJob, Scaled(options, minPer, total, changed));
                }

                // The walk runs when a root with children changed or pass 1 marked something. Its cost is the part of the
                // hierarchy it enters, not the number of roots: plan it on roots + children (an upper bound).
                long roots = pass.RootsWithChildrenQuery.CalculateEntityCountWithoutFiltering();
                if (roots > 0 && (pass.Full || *(int*)(s->Dirty + s->DirtyCapacity) != 0 || AnyRootChanged(pass.RootsWithChildrenQuery, s, since)))
                {
                    long work = roots + pass.ChildrenQuery.CalculateEntityCountWithoutFiltering();
                    pass.RootsWithChildrenQuery.ScheduleParallel(pass.ChildJob, Scaled(options, minPer, roots, work));
                    // parents with many children were handed over: walk their children as one flat range, round by round
                    while (NextWideBatch(ref pass, out int count)) NativeJobs.ParallelFor(ref pass.WideJob, count, options);
                }
            }
            finally
            {
                EndUpdate(pass);
            }
        }

        /// <summary>Options whose per-thread minimum is scaled so that <paramref name="units"/> query rows that stand for <paramref name="work"/> items split like <paramref name="work"/> rows would.</summary>
        private static ScheduleOptions Scaled(in ScheduleOptions options, long minPer, long units, long work)
        {
            ScheduleOptions o = options;
            o.MinItemsPerThread = (int)Math.Max(1, Math.Min(int.MaxValue, minPer * units / Math.Max(1, work)));
            return o;
        }

        private static long ChangedRows(NativeQuery query, ComponentType a, ComponentType b, ComponentType c, uint since, out long total)
        {
            long changed = 0;
            total = 0;
            foreach (ChunkView chunk in query.GetChunkIterator())
            {
                total += chunk.Count;
                if (chunk.DidChange(a, since) || chunk.DidChange(b, since) || chunk.DidChange(c, since)) changed += chunk.Count;
            }
            return changed;
        }

        private static bool AnyRootChanged(NativeQuery query, State* s, uint since)
        {
            foreach (ChunkView chunk in query.GetChunkIterator())
                if (chunk.DidChange(s->LocalTransform, since) || chunk.DidChange(s->PostTransform, since)
                    || (!chunk.Has(s->LocalTransform) && chunk.DidChange(s->LocalToWorld, since))) return true;
            return false;
        }

        /// <summary>
        /// Main thread: prepares one update (sizes the dirty table, captures versions) and returns its jobs and queries.
        /// Schedule them as <see cref="LocalToWorldPass"/> describes, then call <see cref="EndUpdate"/>. No wide splitting.
        /// </summary>
        public readonly LocalToWorldPass BeginUpdate(NativeWorld world) => BeginUpdate(world, false);

        /// <summary>
        /// Main thread: like <see cref="BeginUpdate(NativeWorld)"/>; with <paramref name="splitWide"/> the walk hands
        /// parents with at least <see cref="WideSplitThreshold"/> children to the wide pass, and the caller must run the
        /// wide rounds (<see cref="NextWideBatch"/>) after <see cref="LocalToWorldPass.ChildJob"/>.
        /// </summary>
        public readonly LocalToWorldPass BeginUpdate(NativeWorld world, bool splitWide)
        {
            State* s = _state;
            if (s == null) throw new ObjectDisposedException(nameof(LocalToWorldSystem));
            if (world._data != s->World) throw new ArgumentException("The system was created for another world.", nameof(world));
            if (s->InUpdate != 0) throw new InvalidOperationException("LocalToWorldSystem: EndUpdate was not called after BeginUpdate.");
            WorldData* w = s->World;
            int need = w->EntityHighWater;
            if (need > s->DirtyCapacity)
            {
                int cap = Math.Max(1024, s->DirtyCapacity);
                while (cap < need) cap *= 2;
                if (s->Dirty != null) Mem.Free(w->Allocator, s->Dirty, s->DirtyCapacity + 64L);
                s->Dirty = (byte*)Mem.AllocZeroed(w->Allocator, cap + 64L);
                s->DirtyCapacity = cap;
            }
            bool full = s->HasRun == 0;
            uint version = w->GlobalVersion;
            // Changes are detected against the version of the previous update minus one, so writes made after the previous
            // update but still at its version (later systems of the same frame, command buffer playback) are not missed.
            uint since = s->LastVersion - 1;
            int* anyMarked = (int*)(s->Dirty + s->DirtyCapacity);
            *anyMarked = 0;
            int split = splitWide ? s->SplitThreshold : 0;
            if (split > 0)
            {
                // every handed-over parent has >= split children and every child has one parent, so a round hands over
                // at most children / split parents (a full list only makes the walk keep the parent itself)
                long bound = s->Children.CalculateEntityCountWithoutFiltering() / split + 16;
                if (bound > s->WideCapacity) GrowWide(s, (int)Math.Min(bound, int.MaxValue / 64));
                s->WideCurrent = 0;
                *WideCount(s, 0) = 0;
            }
            s->InUpdate = 1;
            return new LocalToWorldPass
            {
                ChildrenQuery = s->Children,
                RootsQuery = s->Roots,
                RootsWithChildrenQuery = s->RootsWithChildren,
                RunMark = !full,
                Full = full,
                MarkJob = new MarkTransformHierarchyJob
                {
                    World = w,
                    Dirty = s->Dirty,
                    AnyMarked = anyMarked,
                    LocalTransformType = s->LocalTransform,
                    PostTransformType = s->PostTransform,
                    ParentType = s->Parent,
                    Since = since,
                },
                RootJob = new RootLocalToWorldJob
                {
                    LocalTransformType = s->LocalTransform,
                    PostTransformType = s->PostTransform,
                    LocalToWorldType = s->LocalToWorld,
                    Since = since,
                    Version = version,
                    Full = full ? 1 : 0,
                },
                ChildJob = new ChildLocalToWorldJob
                {
                    World = w,
                    Dirty = s->Dirty,
                    LocalToWorldType = s->LocalToWorld,
                    ChildType = s->Child,
                    LocalTransformType = s->LocalTransform,
                    PostTransformType = s->PostTransform,
                    LocalTransformIndex = s->LocalTransform.TypeIndex,
                    PostTransformIndex = s->PostTransform.TypeIndex,
                    ParentIndex = s->Parent.TypeIndex,
                    LocalToWorldIndex = s->LocalToWorld.TypeIndex,
                    ChildIndex = s->Child.TypeIndex,
                    StaticIndex = s->Static.TypeIndex,
                    SplitThreshold = split,
                    WideCapacity = split > 0 ? s->WideCapacity : 0,
                    WideOut = split > 0 ? s->Wide : null,
                    WideOutCount = split > 0 ? WideCount(s, 0) : null,
                    Since = since,
                    Version = version,
                    Full = full ? 1 : 0,
                },
            };
        }

        private static int* WideCount(State* s, int list) => (int*)(s->Wide + 2L * s->WideCapacity) + list;

        private static void GrowWide(State* s, int capacity)
        {
            int cap = Math.Max(64, s->WideCapacity);
            while (cap < capacity) cap *= 2;
            if (s->Wide != null) Mem.Free(s->Allocator, s->Wide, 2L * s->WideCapacity * sizeof(WideTransformNode) + 64);
            s->Wide = (WideTransformNode*)Mem.AllocZeroed(s->Allocator, 2L * cap * sizeof(WideTransformNode) + 64);
            s->WideCapacity = cap;
        }

        /// <summary>
        /// Main thread, wide splitting only: prepares the next wide round from the parents the previous round (first the
        /// <see cref="LocalToWorldPass.ChildJob"/>) handed over. Returns false when there is none; otherwise
        /// <paramref name="count"/> is the number of their children, and <see cref="LocalToWorldPass.WideJob"/> must be run
        /// over [0, count) to completion (for example with <see cref="NativeJobs.ParallelFor{TJob}(ref TJob, int, in ScheduleOptions)"/>)
        /// before the next call.
        /// </summary>
        public readonly bool NextWideBatch(ref LocalToWorldPass pass, out int count)
        {
            count = 0;
            State* s = _state;
            if (s == null || s->InUpdate == 0 || pass.ChildJob.SplitThreshold <= 0) return false;
            int cur = s->WideCurrent;
            int n = Math.Min(*WideCount(s, cur), s->WideCapacity);
            if (n == 0) return false;
            WideTransformNode* nodes = s->Wide + (long)cur * s->WideCapacity;
            long total = 0;
            for (int i = 0; i < n; i++)
            {
                nodes[i].Start = (int)total;
                total += nodes[i].Count;
            }
            int next = 1 - cur;
            *WideCount(s, next) = 0;
            ChildLocalToWorldJob inner = pass.ChildJob;
            inner.WideOut = s->Wide + (long)next * s->WideCapacity;
            inner.WideOutCount = WideCount(s, next);
            pass.WideJob = new WideChildLocalToWorldJob { Inner = inner, Nodes = nodes, NodeCount = n };
            s->WideCurrent = next;
            count = (int)total;
            return true;
        }

        /// <summary>Main thread: finishes an update started with <see cref="BeginUpdate(NativeWorld)"/> (clears the dirty marks, records the version).</summary>
        public readonly void EndUpdate(in LocalToWorldPass pass)
        {
            State* s = _state;
            if (s == null || s->InUpdate == 0) return;
            int* anyMarked = (int*)(s->Dirty + s->DirtyCapacity);
            if (*anyMarked != 0)
            {
                Mem.Clear(s->Dirty, Math.Min(s->DirtyCapacity, s->World->EntityHighWater));
                *anyMarked = 0;
            }
            s->LastVersion = pass.ChildJob.Version;
            s->HasRun = 1;
            s->InUpdate = 0;
        }

        /// <summary>Frees the native state (call once, on any copy; the queries belong to the world).</summary>
        public void Dispose()
        {
            State* s = _state;
            if (s == null) return;
            NativeAllocator alloc = s->Allocator;
            if (s->Dirty != null) Mem.Free(alloc, s->Dirty, s->DirtyCapacity + 64L);
            if (s->Wide != null) Mem.Free(alloc, s->Wide, 2L * s->WideCapacity * sizeof(WideTransformNode) + 64);
            Mem.Free(alloc, s, sizeof(State));
            _state = null;
        }
    }
}
