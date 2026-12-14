using System;
using Frent.Native.Mathematics;

namespace Frent.Native.Transforms
{
    /// <summary>
    /// Keeps the <see cref="Child"/> buffers in step with the <see cref="Parent"/> components. On each update it finds
    /// entities whose Parent was added, changed or removed, children whose parent was destroyed, and destroyed children,
    /// and then makes the structural changes itself on the calling thread: it adds or removes the internal
    /// <see cref="PreviousParent"/>, adds a Child buffer to an entity when its first child arrives, removes the buffer when
    /// the last child leaves, and appends or removes entries. It must run before <see cref="LocalToWorldSystem"/>.
    /// <para>Rules:</para>
    /// <list type="bullet">
    /// <item>A child whose parent is destroyed, is <see cref="Entity.Null"/> or is the child itself loses its Parent (and
    /// PreviousParent) and becomes a root. Its LocalTransform is left as it was, so it is now read as a world transform,
    /// unless <see cref="KeepWorldTransformOfOrphans"/> is set: then LocalTransform is set from the child's last
    /// LocalToWorld (uniform-scale decomposition, keeping its PostTransformMatrix). Its own children stay attached.</item>
    /// <item>A destroyed child is removed from its parent's buffer; a parent that has no child left loses the buffer.</item>
    /// <item>Children are kept in the order in which this system attached them (query order within one update).</item>
    /// <item>Cycles (A under B under A) are not detected; entities in a cycle are not updated by LocalToWorldSystem.</item>
    /// </list>
    /// Without cleanup components, destroys are detected from counts: when the number of entities that hold PreviousParent
    /// (or a Child buffer) differs from what the previous update left, or a holder chunk changed, the system checks every
    /// Child buffer for dead children (or every child for a dead parent). Steady frames with no hierarchy change cost a few
    /// chunk version checks. As a scheduler system it is <see cref="SystemDesc.Exclusive"/> (<see cref="Describe"/>).
    /// <para>The struct is a handle to native state shared by its copies; create it with <see cref="Create"/>, call
    /// <see cref="Dispose"/> once.</para>
    /// </summary>
    public unsafe struct ParentSystem : ISystem, IDisposable
    {
        private const int OpAdd = 0;     // Parent added: no PreviousParent yet
        private const int OpCopy = 1;    // PreviousParent copied from another entity (instantiate): not in any buffer
        private const int OpMove = 2;    // Parent changed
        private const int OpRemove = 3;  // Parent removed
        private const int OpOrphan = 4;  // parent dead, null or self: drop Parent

        private struct Op
        {
            public Entity Child;
            public Entity Old;   // buffer to remove the child from (null: none)
            public Entity New;   // buffer to append the child to (null: none)
            public int Kind;
        }

        private struct State
        {
            public WorldData* World;
            public NativeAllocator Allocator;
            public uint LastVersion;
            public int HasRun;
            public int LastPreviousCount;
            public int LastHolderCount;
            public int KeepWorld;
            public NativeQuery New;        // Parent, no PreviousParent
            public NativeQuery Existing;   // Parent and PreviousParent
            public NativeQuery Removed;    // PreviousParent, no Parent
            public NativeQuery Previous;   // PreviousParent
            public NativeQuery Holders;    // Child buffer
            public ComponentType Parent;
            public ComponentType PreviousParent;
            public ComponentType Child;
            public ComponentType LocalTransform;
            public ComponentType LocalToWorld;
            public ComponentType PostTransform;
        }

        private State* _state;

        /// <summary>Creates the system for <paramref name="world"/> (creates its queries; main thread).</summary>
        public static ParentSystem Create(NativeWorld world)
        {
            if (!world.IsCreated) throw new ArgumentException("World is not created.", nameof(world));
            var s = (State*)Mem.AllocZeroed(world.Allocator, sizeof(State));
            s->World = world._data;
            s->Allocator = world.Allocator;
            s->Parent = ComponentType<Parent>.Value;
            s->PreviousParent = ComponentType<PreviousParent>.Value;
            s->Child = ComponentType<Child>.Value;
            s->LocalTransform = ComponentType<LocalTransform>.Value;
            s->LocalToWorld = ComponentType<LocalToWorld>.Value;
            s->PostTransform = ComponentType<PostTransformMatrix>.Value;
            s->New = world.Query().With<Parent>().Without<PreviousParent>().Build();
            s->Existing = world.Query().With<Parent>().With<PreviousParent>().Build();
            s->Removed = world.Query().With<PreviousParent>().Without<Parent>().Build();
            s->Previous = world.Query().With<PreviousParent>().Build();
            s->Holders = world.Query().With<Child>().Build();
            return new ParentSystem { _state = s };
        }

        /// <summary>The scheduler description: exclusive (the system makes structural changes). Main thread.</summary>
        public static SystemDesc Describe() => default(SystemDesc).Exclusive();

        /// <summary>True until <see cref="Dispose"/>.</summary>
        public readonly bool IsCreated => _state != null;

        /// <summary>
        /// When true, a child that loses its parent because the parent was destroyed (or Parent points at a dead entity)
        /// gets its LocalTransform set from its last LocalToWorld, so it stays where it was. Default false (the
        /// LocalTransform is kept and read as a world transform from then on).
        /// </summary>
        public bool KeepWorldTransformOfOrphans
        {
            readonly get => _state->KeepWorld != 0;
            set => _state->KeepWorld = value ? 1 : 0;
        }

        /// <summary>Makes the next update check every child and every Child buffer.</summary>
        public readonly void RequestFullUpdate() => _state->HasRun = 0;

        /// <inheritdoc/>
        public void Update(ref SystemContext context) => Run(context.World);

        /// <summary>Runs one update on the calling thread (main thread: it makes structural changes).</summary>
        public readonly void Run(NativeWorld world)
        {
            State* s = _state;
            if (s == null) throw new ObjectDisposedException(nameof(ParentSystem));
            if (world._data != s->World) throw new ArgumentException("The system was created for another world.", nameof(world));
            WorldData* w = s->World;
            NativeAllocator alloc = s->Allocator;
            bool full = s->HasRun == 0;
            uint since = s->LastVersion - 1;

            var ops = default(ScratchList<Op>);
            var emptied = default(ScratchList<Entity>);
            try
            {
                // ---- what changed
                bool holdersChanged = full || s->Holders.CalculateEntityCountWithoutFiltering() != s->LastHolderCount
                    || AnyChanged(s->Holders, s->Child, since);
                int copies = 0;
                GatherNew(s, ref ops, alloc);
                GatherExisting(s, ref ops, alloc, since, scanAll: holdersChanged, ref copies);
                GatherRemoved(s, ref ops, alloc, ref copies);
                bool deadChildren = full || s->Previous.CalculateEntityCountWithoutFiltering() != s->LastPreviousCount + copies;

                if (ops.Count > 0) Apply(s, world, ref ops, ref emptied, alloc);
                Validate(s, ref emptied, alloc, since, all: deadChildren);

                for (int i = 0; i < emptied.Count; i++)
                {
                    Entity p = emptied.Ptr[i];
                    if (!TransformAccess.IsAlive(w, p)) continue;
                    BufferHeader* h = HeaderOf(w, p, s->Child.TypeIndex);
                    if (h != null && h->Length == 0) world.RemoveComponent(p, s->Child);
                }

                s->LastPreviousCount = s->Previous.CalculateEntityCountWithoutFiltering();
                s->LastHolderCount = s->Holders.CalculateEntityCountWithoutFiltering();
                s->LastVersion = w->GlobalVersion;
                s->HasRun = 1;
            }
            finally
            {
                ops.Free(alloc);
                emptied.Free(alloc);
            }
        }

        private static bool AnyChanged(NativeQuery query, ComponentType type, uint since)
        {
            foreach (ChunkView chunk in query.GetChunkIterator())
                if (chunk.DidChange(type, since)) return true;
            return false;
        }

        private static void GatherNew(State* s, ref ScratchList<Op> ops, in NativeAllocator alloc)
        {
            WorldData* w = s->World;
            foreach (ChunkView chunk in s->New.GetChunkIterator())
            {
                Parent* parents = chunk.GetComponents<Parent>(s->Parent);
                for (int i = 0; i < chunk.Count; i++)
                {
                    Entity e = chunk.Entities[i];
                    Entity p = parents[i].Value;
                    bool valid = p != e && TransformAccess.IsAlive(w, p);
                    ops.Add(alloc, new Op { Child = e, New = valid ? p : default, Kind = valid ? OpAdd : OpOrphan });
                }
            }
        }

        private static void GatherExisting(State* s, ref ScratchList<Op> ops, in NativeAllocator alloc, uint since, bool scanAll, ref int copies)
        {
            WorldData* w = s->World;
            foreach (ChunkView chunk in s->Existing.GetChunkIterator())
            {
                if (!scanAll && !chunk.DidChange(s->Parent, since) && !chunk.DidChange(s->PreviousParent, since)) continue;
                Parent* parents = chunk.GetComponents<Parent>(s->Parent);
                PreviousParent* previous = chunk.GetComponents<PreviousParent>(s->PreviousParent);
                for (int i = 0; i < chunk.Count; i++)
                {
                    Entity e = chunk.Entities[i];
                    Entity p = parents[i].Value;
                    bool registered = previous[i].IsFor(e);
                    if (!registered) copies++;
                    Entity old = registered ? previous[i].Value : default;
                    if (p == e || !TransformAccess.IsAlive(w, p))
                        ops.Add(alloc, new Op { Child = e, Old = old, Kind = OpOrphan });
                    else if (!registered)
                        ops.Add(alloc, new Op { Child = e, New = p, Kind = OpCopy });
                    else if (p != old)
                        ops.Add(alloc, new Op { Child = e, Old = old, New = p, Kind = OpMove });
                }
            }
        }

        private static void GatherRemoved(State* s, ref ScratchList<Op> ops, in NativeAllocator alloc, ref int copies)
        {
            foreach (ChunkView chunk in s->Removed.GetChunkIterator())
            {
                PreviousParent* previous = chunk.GetComponents<PreviousParent>(s->PreviousParent);
                for (int i = 0; i < chunk.Count; i++)
                {
                    Entity e = chunk.Entities[i];
                    bool registered = previous[i].IsFor(e);
                    if (!registered) copies++;
                    ops.Add(alloc, new Op { Child = e, Old = registered ? previous[i].Value : default, Kind = OpRemove });
                }
            }
        }

        private static void Apply(State* s, NativeWorld world, ref ScratchList<Op> ops, ref ScratchList<Entity> emptied, in NativeAllocator alloc)
        {
            WorldData* w = s->World;
            Op* op = ops.Ptr;
            int n = ops.Count;

            // 1. orphans leave the hierarchy (structural, one by one; rare)
            for (int i = 0; i < n; i++)
            {
                if (op[i].Kind != OpOrphan) continue;
                Entity e = op[i].Child;
                // only a registered child has a LocalToWorld that was computed under its parent
                if (s->KeepWorld != 0 && !op[i].Old.IsNull) KeepWorld(s, world, e);
                world.RemoveComponent(e, s->Parent);
                world.RemoveComponent(e, s->PreviousParent);
            }

            // 2. new children get PreviousParent in bulk (the New query now holds exactly the OpAdd entities)
            if (s->New.CalculateEntityCountWithoutFiltering() > 0) world.AddComponent<PreviousParent>(s->New);
            // 3. children whose Parent was removed drop PreviousParent in bulk
            if (s->Removed.CalculateEntityCountWithoutFiltering() > 0) world.RemoveComponent(s->Removed, s->PreviousParent);

            // 4. record the registration, and give new parents a Child buffer
            for (int i = 0; i < n; i++)
            {
                int k = op[i].Kind;
                if (k != OpAdd && k != OpCopy && k != OpMove) continue;
                var pp = (PreviousParent*)world.GetComponentPtr(op[i].Child, s->PreviousParent);
                *pp = new PreviousParent(op[i].New, op[i].Child);
                if (!world.HasComponent(op[i].New, s->Child)) world.AddBuffer<Child>(op[i].New);
            }

            // 5. buffer edits (no structural change from here on)
            RemoveFromBuffers(s, op, n, ref emptied, alloc);
            for (int i = 0; i < n; i++)
            {
                int k = op[i].Kind;
                if (k != OpAdd && k != OpCopy && k != OpMove) continue;
                BufferHeader* h = HeaderOf(w, op[i].New, s->Child.TypeIndex);
                var buffer = new DynamicBuffer<Child>(h, w, ColumnSizeOf(w, op[i].New, s->Child.TypeIndex));
                if (k == OpCopy && IndexOf(buffer, op[i].Child) >= 0) continue;
                buffer.Add(new Child { Value = op[i].Child });
                MarkBufferChanged(w, op[i].New, s->Child.TypeIndex);
            }
        }

        /// <summary>Removes children from their old parents' buffers, grouped per parent (sorted by parent index).</summary>
        private static void RemoveFromBuffers(State* s, Op* op, int n, ref ScratchList<Entity> emptied, in NativeAllocator alloc)
        {
            WorldData* w = s->World;
            int count = 0;
            for (int i = 0; i < n; i++) if (!op[i].Old.IsNull && TransformAccess.IsAlive(w, op[i].Old)) count++;
            if (count == 0) return;
            long* keys = (long*)Mem.Alloc(alloc, (long)count * sizeof(long));
            long* set = null;
            int setCap = 0;
            try
            {
                int m = 0;
                for (int i = 0; i < n; i++)
                    if (!op[i].Old.IsNull && TransformAccess.IsAlive(w, op[i].Old)) keys[m++] = ((long)op[i].Old.Index << 32) | (uint)i;
                HeapSort(keys, m);
                int childType = s->Child.TypeIndex;
                for (int g = 0; g < m;)
                {
                    int parentIndex = (int)(keys[g] >> 32);
                    int end = g + 1;
                    while (end < m && (int)(keys[end] >> 32) == parentIndex) end++;
                    Entity parent = op[(int)(uint)keys[g]].Old;
                    BufferHeader* h = HeaderOf(w, parent, childType);
                    if (h != null)
                    {
                        Entity* items = TransformAccess.Elements<Entity>(h);
                        if (end - g == 1)
                        {
                            Entity c = op[(int)(uint)keys[g]].Child;
                            for (int j = 0; j < h->Length; j++)
                            {
                                if (items[j] != c) continue;
                                for (int k = j + 1; k < h->Length; k++) items[k - 1] = items[k]; // keep the order
                                h->Length--;
                                break;
                            }
                        }
                        else
                        {
                            // several children leave one parent: put them in a small hash set, compact the buffer once
                            int need = 16;
                            while (need < (end - g) * 2) need *= 2;
                            if (need > setCap)
                            {
                                if (set != null) Mem.Free(alloc, set, (long)setCap * sizeof(long));
                                set = (long*)Mem.Alloc(alloc, (long)need * sizeof(long));
                                setCap = need;
                            }
                            for (int j = 0; j < need; j++) set[j] = -1;
                            for (int j = g; j < end; j++) SetAdd(set, need, op[(int)(uint)keys[j]].Child);
                            int write = 0;
                            for (int j = 0; j < h->Length; j++)
                                if (!SetContains(set, need, items[j])) items[write++] = items[j];
                            h->Length = write;
                        }
                        MarkBufferChanged(w, parent, childType);
                        if (h->Length == 0) emptied.Add(alloc, parent);
                    }
                    g = end;
                }
            }
            finally
            {
                Mem.Free(alloc, keys, (long)count * sizeof(long));
                if (set != null) Mem.Free(alloc, set, (long)setCap * sizeof(long));
            }
        }

        /// <summary>
        /// Removes Child entries that are dead or not registered with the holder (stale copies, entries of entities that
        /// moved on). Checks the holders in chunks whose Child column changed since the previous update, or all of them.
        /// </summary>
        private static void Validate(State* s, ref ScratchList<Entity> emptied, in NativeAllocator alloc, uint since, bool all)
        {
            WorldData* w = s->World;
            int prevType = s->PreviousParent.TypeIndex;
            foreach (ChunkView chunk in s->Holders.GetChunkIterator())
            {
                if (!all && !chunk.DidChange(s->Child, since)) continue;
                BufferAccessor<Child> buffers = chunk.GetBufferAccessor<Child>(s->Child);
                bool changed = false;
                for (int r = 0; r < chunk.Count; r++)
                {
                    Entity holder = chunk.Entities[r];
                    DynamicBuffer<Child> buffer = buffers[r];
                    Entity* items = (Entity*)buffer.AsPointer();
                    int len = buffer.Length, write = 0;
                    for (int j = 0; j < len; j++)
                    {
                        Entity c = items[j];
                        if (TransformAccess.Locate(w, c, out ChunkHeader* ch, out ArchetypeData* a, out int row))
                        {
                            int off = TransformAccess.Offset(a, prevType);
                            if (off >= 0)
                            {
                                PreviousParent* pp = (PreviousParent*)((byte*)ch + off) + row;
                                if (pp->Value == holder && pp->IsFor(c))
                                {
                                    items[write++] = c;
                                    continue;
                                }
                            }
                        }
                    }
                    if (write == len) continue;
                    buffer._header->Length = write;
                    changed = true;
                    if (write == 0) emptied.Add(alloc, holder);
                }
                if (changed) chunk.MarkChanged(s->Child, w->GlobalVersion);
            }
        }

        private static void KeepWorld(State* s, NativeWorld world, Entity e)
        {
            var ltw = (LocalToWorld*)world.GetComponentPtr(e, s->LocalToWorld);
            var lt = (LocalTransform*)world.GetComponentPtr(e, s->LocalTransform);
            if (ltw == null || lt == null) return;
            float4x4 m = ltw->Value;
            var ptm = (PostTransformMatrix*)world.GetComponentPtr(e, s->PostTransform);
            if (ptm != null) m = math.mul(m, math.inverse(ptm->Value));
            *lt = LocalTransform.FromMatrix(m);
            ChunkVersionsBump(s->World, e, s->LocalTransform.TypeIndex);
        }

        private static BufferHeader* HeaderOf(WorldData* w, Entity e, int typeIndex)
        {
            if (!TransformAccess.Locate(w, e, out ChunkHeader* c, out ArchetypeData* a, out int row)) return null;
            return TransformAccess.Buffer(a, c, typeIndex, row);
        }

        private static int ColumnSizeOf(WorldData* w, Entity e, int typeIndex)
        {
            TransformAccess.Locate(w, e, out _, out ArchetypeData* a, out _);
            return a->Sizes[TransformAccess.Column(a, typeIndex)];
        }

        private static void MarkBufferChanged(WorldData* w, Entity e, int typeIndex) => ChunkVersionsBump(w, e, typeIndex);

        private static void ChunkVersionsBump(WorldData* w, Entity e, int typeIndex)
        {
            if (!TransformAccess.Locate(w, e, out ChunkHeader* c, out ArchetypeData* a, out _)) return;
            int col = TransformAccess.Column(a, typeIndex);
            if (col >= 0) TransformAccess.Versions(c)[col] = w->GlobalVersion;
        }

        private static int IndexOf(DynamicBuffer<Child> buffer, Entity e)
        {
            Entity* items = (Entity*)buffer.AsPointer();
            for (int i = 0, n = buffer.Length; i < n; i++) if (items[i] == e) return i;
            return -1;
        }

        private static long Key(Entity e) => (long)(uint)e.Index | ((long)e.Version << 32);

        private static void SetAdd(long* set, int cap, Entity e)
        {
            long k = Key(e);
            int i = (int)(((uint)e.Index * 0x9E3779B9u) & (uint)(cap - 1));
            while (set[i] != -1 && set[i] != k) i = (i + 1) & (cap - 1);
            set[i] = k;
        }

        private static bool SetContains(long* set, int cap, Entity e)
        {
            long k = Key(e);
            int i = (int)(((uint)e.Index * 0x9E3779B9u) & (uint)(cap - 1));
            while (set[i] != -1)
            {
                if (set[i] == k) return true;
                i = (i + 1) & (cap - 1);
            }
            return false;
        }

        private static void HeapSort(long* a, int n)
        {
            for (int i = n / 2 - 1; i >= 0; i--) SiftDown(a, i, n);
            for (int end = n - 1; end > 0; end--)
            {
                long t = a[0]; a[0] = a[end]; a[end] = t;
                SiftDown(a, 0, end);
            }
        }

        private static void SiftDown(long* a, int i, int n)
        {
            while (true)
            {
                int l = 2 * i + 1;
                if (l >= n) return;
                int m = l + 1 < n && a[l + 1] > a[l] ? l + 1 : l;
                if (a[i] >= a[m]) return;
                long t = a[i]; a[i] = a[m]; a[m] = t;
                i = m;
            }
        }

        /// <summary>Frees the native state (call once, on any copy; the queries belong to the world).</summary>
        public void Dispose()
        {
            State* s = _state;
            if (s == null) return;
            Mem.Free(s->Allocator, s, sizeof(State));
            _state = null;
        }
    }
}
