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
    /// Pass 3 of <see cref="LocalToWorldSystem"/>: for each root that has children (<see cref="LocalTransform"/> is not
    /// required on the root; its <see cref="LocalToWorld"/> is read), walks the hierarchy depth-first through the
    /// <see cref="Child"/> buffers and writes <c>LocalToWorld(child) = LocalToWorld(parent) * local(child)</c>. A child is
    /// recomputed when its parent was recomputed or its own chunk's LocalTransform, PostTransformMatrix or Parent column
    /// changed; its subtree is entered only when it was recomputed or pass 1 marked it, so unchanged subtrees are skipped.
    /// Every root's tree is independent, so chunks of roots run in parallel. Run it over
    /// <see cref="LocalToWorldPass.RootsWithChildrenQuery"/>. Burst-compatible: an explicit stack (32 frames inline, then
    /// a block from the world's allocator), pointers only.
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
        internal uint Since;
        internal uint Version;
        internal int Full;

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
                if (buffer.Length == 0) continue;
                stack[0] = new Frame
                {
                    Children = (Entity*)buffer.AsPointer(),
                    Count = buffer.Length,
                    ParentLtw = &ltw[r].Value,
                    ParentChanged = rootsChanged ? 1 : 0,
                };
                int depth = 1;
                Walk(ref stack, ref depth, ref capacity, ref heap);
            }
            if (heap != null) Mem.Free(World->Allocator, heap, (long)capacity * sizeof(Frame));
        }

        private void Walk(ref Frame* stack, ref int depth, ref int capacity, ref Frame* heap)
        {
            WorldData* w = World;
            byte* dirty = Dirty;
            uint since = Since, version = Version;
            bool full = Full != 0;
            // per-archetype column layout, cached across siblings (they usually share an archetype and a chunk)
            ArchetypeData* cachedArch = null;
            int ltwOff = -1, ltOff = -1, ptmOff = -1, childOff = -1, childSize = 0;
            int ltwCol = -1, ltCol = -1, ptmCol = -1, parentCol = -1;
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
                    int childCol = TransformAccess.Column(a, ChildIndex);
                    childOff = childCol >= 0 ? a->Offsets[childCol] : -1;
                    childSize = childCol >= 0 ? a->Sizes[childCol] : 0;
                }
                if (ltwOff < 0) continue; // no LocalToWorld: the subtree has nothing to inherit from

                bool changed = top->ParentChanged != 0 || full;
                if (!changed)
                {
                    if (c != cachedChunk)
                    {
                        cachedChunk = c;
                        uint* v = TransformAccess.Versions(c);
                        cachedChanged = (ltCol >= 0 && (int)(v[ltCol] - since) > 0)
                            || (parentCol >= 0 && (int)(v[parentCol] - since) > 0)
                            || (ptmCol >= 0 && (int)(v[ptmCol] - since) > 0);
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
                if (h->Length == 0) continue;
                if (depth == capacity) Grow(ref stack, ref capacity, ref heap, depth);
                stack[depth++] = new Frame
                {
                    Children = TransformAccess.Elements<Entity>(h),
                    Count = h->Length,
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
    /// One update of <see cref="LocalToWorldSystem"/> split into its three chunk jobs, for callers that schedule the jobs
    /// themselves (for example as Unity <c>IJobParallelFor</c> over <see cref="NativeQuery.GetChunk"/>, after
    /// <see cref="NativeQuery.UpdateChunkCache"/>). Run the passes in order, each to completion: <see cref="MarkJob"/> over
    /// <see cref="ChildrenQuery"/> (skip when <see cref="RunMark"/> is false), <see cref="RootJob"/> over
    /// <see cref="RootsQuery"/>, <see cref="ChildJob"/> over <see cref="RootsWithChildrenQuery"/>; then call
    /// <see cref="LocalToWorldSystem.EndUpdate"/>. No structural change may happen in between.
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
            LocalToWorldPass pass = BeginUpdate(world);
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
        /// Schedule them as <see cref="LocalToWorldPass"/> describes, then call <see cref="EndUpdate"/>.
        /// </summary>
        public readonly LocalToWorldPass BeginUpdate(NativeWorld world)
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
                    Since = since,
                    Version = version,
                    Full = full ? 1 : 0,
                },
            };
        }

        /// <summary>Main thread: finishes an update started with <see cref="BeginUpdate"/> (clears the dirty marks, records the version).</summary>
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
            Mem.Free(alloc, s, sizeof(State));
            _state = null;
        }
    }
}
