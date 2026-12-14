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
    /// PreviousParent and Child are cleanup components (<see cref="ICleanupComponent"/>): a destroyed child keeps its
    /// PreviousParent and a destroyed parent keeps its Child buffer until this system has run, so destroys are found
    /// directly from the pending entities (<see cref="CleanupEntity"/>), with no scan of the hierarchy. This system removes
    /// both from pending entities, which frees them (unless they hold other cleanup components). Until it runs, a destroyed
    /// child or parent still exists (<see cref="NativeWorld.Exists"/> is true, with <see cref="CleanupEntity"/>).
    /// Steady frames with no hierarchy change cost a few chunk version checks. As a scheduler system it is
    /// <see cref="SystemDesc.Exclusive"/> (<see cref="Describe"/>).
    /// <para>The struct is a handle to native state shared by its copies; create it with <see cref="Create"/>, call
    /// <see cref="Dispose"/> once.</para>
    /// </summary>
    public unsafe struct ParentSystem : ISystem, IDisposable
    {
        private const int OpAdd = 0;     // Parent added: no PreviousParent yet
        private const int OpCopy = 1;    // PreviousParent copied from another entity (instantiate): not in any buffer
        private const int OpMove = 2;    // Parent changed
        private const int OpRemove = 3;  // Parent removed, or the child was destroyed (pending with PreviousParent)
        private const int OpOrphan = 4;  // parent dead, destroyed, null or self: drop Parent

        private struct Op
        {
            public Entity Child;
            public Entity Old;   // buffer to remove the child from (null: none)
            public Entity New;   // buffer to append the child to (null: none)
            public int Kind;
            public int Registered; // orphan only: the child was registered, so its LocalToWorld was computed under a parent
        }

        private struct State
        {
            public WorldData* World;
            public NativeAllocator Allocator;
            public uint LastVersion;
            public int HasRun;
            public int KeepWorld;
            public NativeQuery New;          // Parent, no PreviousParent
            public NativeQuery Existing;     // Parent and PreviousParent
            public NativeQuery Removed;      // PreviousParent, no Parent (live children that lost Parent, destroyed children)
            public NativeQuery DeadParents;  // Child buffer and CleanupEntity (destroyed parents)
            public NativeQuery Holders;      // Child buffer, no CleanupEntity
            public ComponentType Parent;
            public ComponentType PreviousParent;
            public ComponentType Child;
            public ComponentType LocalTransform;
            public ComponentType LocalToWorld;
            public ComponentType PostTransform;
            // Per entity slot: the version of the holder whose Child buffer this system created or validated (0: none).
            // A holder whose entry does not match got its buffer some other way, a copy made by instantiate (which copies
            // the buffer with entries registered with the original) or a load, and is validated entry by entry.
            public int* Owners;
            public int OwnersCapacity;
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
            s->DeadParents = world.Query().With<Child>().With<CleanupEntity>().Build();
            s->Holders = world.Query().With<Child>().Without<CleanupEntity>().Build();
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

            EnsureOwners(s, w->EntityHighWater);
            var ops = default(ScratchList<Op>);
            var emptied = default(ScratchList<Entity>);
            try
            {
                // ---- what changed (destroyed children are in Removed, destroyed parents in DeadParents)
                GatherNew(s, ref ops, alloc);
                GatherExisting(s, ref ops, alloc, since, scanAll: full);
                GatherRemoved(s, ref ops, alloc);
                bool deadParents = GatherDeadParents(s, ref ops, alloc);

                if (ops.Count > 0) Apply(s, world, ref ops, ref emptied, alloc);
                // destroyed parents drop their (cleanup) Child buffer: frees them unless they hold other cleanup components
                if (deadParents) world.RemoveComponent(s->DeadParents, s->Child);
                Validate(s, ref emptied, alloc, since, all: full);

                for (int i = 0; i < emptied.Count; i++)
                {
                    Entity p = emptied.Ptr[i];
                    if (!TransformAccess.IsLive(w, p)) continue;
                    BufferHeader* h = HeaderOf(w, p, s->Child.TypeIndex);
                    if (h != null && h->Length == 0)
                    {
                        world.RemoveComponent(p, s->Child);
                        s->Owners[p.Index] = 0;
                    }
                }

                s->LastVersion = w->GlobalVersion;
                s->HasRun = 1;
            }
            finally
            {
                ops.Free(alloc);
                emptied.Free(alloc);
            }
        }

        private static void EnsureOwners(State* s, int need)
        {
            if (need <= s->OwnersCapacity) return;
            int cap = Math.Max(1024, s->OwnersCapacity);
            while (cap < need) cap *= 2;
            var p = (int*)Mem.AllocZeroed(s->Allocator, (long)cap * sizeof(int));
            if (s->Owners != null)
            {
                Mem.Copy(p, s->Owners, (long)s->OwnersCapacity * sizeof(int));
                Mem.Free(s->Allocator, s->Owners, (long)s->OwnersCapacity * sizeof(int));
            }
            s->Owners = p;
            s->OwnersCapacity = cap;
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
                    bool valid = p != e && TransformAccess.IsLive(w, p);
                    ops.Add(alloc, new Op { Child = e, New = valid ? p : default, Kind = valid ? OpAdd : OpOrphan });
                }
            }
        }

        private static void GatherExisting(State* s, ref ScratchList<Op> ops, in NativeAllocator alloc, uint since, bool scanAll)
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
                    Entity old = registered ? previous[i].Value : default;
                    // Unchanged registration: the parent held this child in its (cleanup) Child buffer, so it is live, or
                    // destroyed and pending with that buffer, which GatherDeadParents handles. No lookup needed (a chunk
                    // also changes when an unrelated row moves into it, so this is the common case).
                    if (registered && p == old && !scanAll) continue;
                    if (p == e || !TransformAccess.IsLive(w, p))
                    {
                        // a registered child of a destroyed parent is orphaned by GatherDeadParents (from the parent's buffer)
                        if (registered && p == old && TransformAccess.IsPendingWith(w, p, s->Child.TypeIndex)) continue;
                        ops.Add(alloc, new Op { Child = e, Old = old, Kind = OpOrphan, Registered = registered ? 1 : 0 });
                    }
                    else if (!registered)
                        ops.Add(alloc, new Op { Child = e, New = p, Kind = OpCopy });
                    else if (p != old)
                        ops.Add(alloc, new Op { Child = e, Old = old, New = p, Kind = OpMove });
                }
            }
        }

        /// <summary>Children that lost Parent: removed by the user, or destroyed (pending entities keep PreviousParent).</summary>
        private static void GatherRemoved(State* s, ref ScratchList<Op> ops, in NativeAllocator alloc)
        {
            foreach (ChunkView chunk in s->Removed.GetChunkIterator())
            {
                PreviousParent* previous = chunk.GetComponents<PreviousParent>(s->PreviousParent);
                for (int i = 0; i < chunk.Count; i++)
                {
                    Entity e = chunk.Entities[i];
                    bool registered = previous[i].IsFor(e);
                    ops.Add(alloc, new Op { Child = e, Old = registered ? previous[i].Value : default, Kind = OpRemove });
                }
            }
        }

        /// <summary>
        /// Destroyed parents (pending entities that kept their Child buffer): their live children that are still registered
        /// with them and still name them as Parent become orphans. A child that was given another Parent, lost its Parent or
        /// was destroyed too is handled by the other gathers. Returns true when there is any destroyed parent.
        /// </summary>
        private static bool GatherDeadParents(State* s, ref ScratchList<Op> ops, in NativeAllocator alloc)
        {
            WorldData* w = s->World;
            int parentType = s->Parent.TypeIndex, prevType = s->PreviousParent.TypeIndex;
            bool any = false;
            foreach (ChunkView chunk in s->DeadParents.GetChunkIterator())
            {
                any = true;
                BufferAccessor<Child> buffers = chunk.GetBufferAccessor<Child>(s->Child);
                for (int r = 0; r < chunk.Count; r++)
                {
                    Entity holder = chunk.Entities[r];
                    DynamicBuffer<Child> buffer = buffers[r];
                    Entity* items = (Entity*)buffer.AsPointer();
                    for (int j = 0, n = buffer.Length; j < n; j++)
                    {
                        Entity c = items[j];
                        if (!TransformAccess.Locate(w, c, out ChunkHeader* ch, out ArchetypeData* a, out int row)) continue;
                        int parentOff = TransformAccess.Offset(a, parentType), prevOff = TransformAccess.Offset(a, prevType);
                        if (parentOff < 0 || prevOff < 0) continue; // destroyed too, or lost Parent: in Removed
                        PreviousParent* pp = (PreviousParent*)((byte*)ch + prevOff) + row;
                        if (pp->Value != holder || !pp->IsFor(c)) continue; // a stale entry
                        if (((Parent*)((byte*)ch + parentOff))[row].Value != holder) continue; // moved on: in Existing
                        ops.Add(alloc, new Op { Child = c, Kind = OpOrphan, Registered = 1 });
                    }
                }
            }
            return any;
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
                if (s->KeepWorld != 0 && op[i].Registered != 0) KeepWorld(s, world, e);
                world.RemoveComponent(e, s->Parent);
                world.RemoveComponent(e, s->PreviousParent);
            }

            // 2. new children get PreviousParent in bulk (the New query now holds exactly the OpAdd entities)
            if (s->New.CalculateEntityCountWithoutFiltering() > 0) world.AddComponent<PreviousParent>(s->New);

            // 3. record the registration, and give new parents a Child buffer
            for (int i = 0; i < n; i++)
            {
                int k = op[i].Kind;
                if (k != OpAdd && k != OpCopy && k != OpMove) continue;
                var pp = (PreviousParent*)world.GetComponentPtr(op[i].Child, s->PreviousParent);
                *pp = new PreviousParent(op[i].New, op[i].Child);
                if (!world.HasComponent(op[i].New, s->Child))
                {
                    world.AddBuffer<Child>(op[i].New);
                    s->Owners[op[i].New.Index] = op[i].New.Version; // new parents are live, so below the high-water mark
                }
            }

            // 4. buffer edits (no structural change from here on, until the bulk remove below)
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

            // 5. children whose Parent was removed, and destroyed children, drop PreviousParent in bulk (this frees a
            // destroyed child unless it is a destroyed parent too, or holds other cleanup components)
            if (s->Removed.CalculateEntityCountWithoutFiltering() > 0) world.RemoveComponent(s->Removed, s->PreviousParent);
        }

        /// <summary>
        /// Removes children from their old parents' buffers, grouped per parent (sorted by parent index). A destroyed old
        /// parent is skipped: its buffer goes with it.
        /// </summary>
        private static void RemoveFromBuffers(State* s, Op* op, int n, ref ScratchList<Entity> emptied, in NativeAllocator alloc)
        {
            WorldData* w = s->World;
            int count = 0;
            for (int i = 0; i < n; i++) if (!op[i].Old.IsNull && TransformAccess.IsLive(w, op[i].Old)) count++;
            if (count == 0) return;
            long* keys = (long*)Mem.Alloc(alloc, (long)count * sizeof(long));
            long* set = null;
            int setCap = 0;
            try
            {
                int m = 0;
                for (int i = 0; i < n; i++)
                    if (!op[i].Old.IsNull && TransformAccess.IsLive(w, op[i].Old)) keys[m++] = ((long)op[i].Old.Index << 32) | (uint)i;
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
        /// Removes Child entries that are dead or not registered with the holder: the stale entries a copy of a parent
        /// (instantiate, load) brings along. Looks at the live holders in chunks whose Child column changed since the
        /// previous update (a copy lands in a changed chunk) and, there, only at holders this system did not give their
        /// buffer (the owner table), so its own buffer edits cost one table read per row. After
        /// <see cref="RequestFullUpdate"/> every entry of every holder is checked. Destroys need no validation: they are
        /// found from the pending entities.
        /// </summary>
        private static void Validate(State* s, ref ScratchList<Entity> emptied, in NativeAllocator alloc, uint since, bool all)
        {
            WorldData* w = s->World;
            int prevType = s->PreviousParent.TypeIndex;
            int* owners = s->Owners;
            int ownersCap = s->OwnersCapacity;
            long* set = null;   // entries kept so far in the row (a copy that a child then moved to may list it twice)
            int setCap = 0;
            try
            {
                foreach (ChunkView chunk in s->Holders.GetChunkIterator())
                {
                    if (!all && !chunk.DidChange(s->Child, since)) continue;
                    BufferAccessor<Child> buffers = chunk.GetBufferAccessor<Child>(s->Child);
                    int* indices = chunk.Entities.Indices;
                    bool changed = false;
                    for (int r = 0; r < chunk.Count; r++)
                    {
                        Entity holder = chunk.Entities[r];
                        int slot = indices[r];
                        if (!all && slot < ownersCap && owners[slot] == holder.Version) continue;
                        DynamicBuffer<Child> buffer = buffers[r];
                        Entity* items = (Entity*)buffer.AsPointer();
                        int len = buffer.Length, write = 0;
                        int need = 16;
                        while (need < len * 2) need *= 2;
                        if (need > setCap)
                        {
                            if (set != null) Mem.Free(alloc, set, (long)setCap * sizeof(long));
                            set = (long*)Mem.Alloc(alloc, (long)need * sizeof(long));
                            setCap = need;
                        }
                        for (int j = 0; j < need; j++) set[j] = -1;
                        for (int j = 0; j < len; j++)
                        {
                            Entity c = items[j];
                            if (TransformAccess.Locate(w, c, out ChunkHeader* ch, out ArchetypeData* a, out int row))
                            {
                                int off = TransformAccess.Offset(a, prevType);
                                if (off >= 0)
                                {
                                    PreviousParent* pp = (PreviousParent*)((byte*)ch + off) + row;
                                    if (pp->Value == holder && pp->IsFor(c) && !SetContains(set, need, c))
                                    {
                                        SetAdd(set, need, c);
                                        items[write++] = c;
                                        continue;
                                    }
                                }
                            }
                        }
                        if (slot < ownersCap) owners[slot] = write > 0 ? holder.Version : 0;
                        if (write == len) continue;
                        buffer._header->Length = write;
                        changed = true;
                        if (write == 0) emptied.Add(alloc, holder);
                    }
                    if (changed) chunk.MarkChanged(s->Child, w->GlobalVersion);
                }
            }
            finally
            {
                if (set != null) Mem.Free(alloc, set, (long)setCap * sizeof(long));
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
            if (s->Owners != null) Mem.Free(s->Allocator, s->Owners, (long)s->OwnersCapacity * sizeof(int));
            Mem.Free(s->Allocator, s, sizeof(State));
            _state = null;
        }
    }
}
