using Frent.Core;
using Frent.Core.Archetypes;
using Frent.Core.Memory;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Unmanaged;

/// <summary>
/// A blittable snapshot of where every entity of a <see cref="World"/> lives (archetype header and row), so that a
/// Burst job can find an entity's components by <see cref="Entity"/>. Use <see cref="GetComponentLookup{T}"/> for
/// typed random access.
/// </summary>
/// <remarks>
/// <para>
/// Frent's entity table holds a managed <c>Archetype</c> reference per entity, which a job cannot read. This type
/// copies the table once, on the main thread, into native memory: 12 bytes per entity id ever handed out, plus one
/// pointer per archetype slot. Creating it costs O(entities + archetypes); lookups are O(1) plus a scan of the
/// archetype's column ids (<see cref="NativeComponentLookup{T}"/>). Component values are not copied: a lookup reads
/// and writes the archetype columns in place.
/// </para>
/// <para>The lifetime rules of <see cref="NativeQueryView"/> apply, more strictly: every structural change (create,
/// delete, add or remove a component or tag) makes the snapshot stale, because it moves rows. Dispose it on the main
/// thread after every job that uses it and before the world is disposed; copies share one block.
/// <see cref="IsValid"/> detects moved buffers and changed row counts only.</para>
/// <para>
/// The snapshot exists because <c>EntityLocation</c> is managed. Once the entity table itself is unmanaged
/// (a location of archetype header pointer, row, flags and version per entity), a lookup can read it directly and
/// needs neither the copy nor the O(entities) creation cost.
/// </para>
/// <para>
/// Entities created after the snapshot are not found. An entity that was waiting in a deferred creation buffer when
/// the snapshot was taken is found in that buffer.
/// </para>
/// </remarks>
public unsafe struct NativeEntityLookup : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct EntityRecord
    {
        public int ArchetypeSlot;   // -1 when the entity id is not alive
        public int Row;
        public ushort Version;
    }

    internal EntityRecord* Records;           // [EntityCapacity]
    internal ArchetypeHeader** Headers;       // [ArchetypeSlots]; normal archetypes by raw id, then deferred buffers
    internal int* Counts;                     // [ArchetypeSlots], captured row counts
    internal uint* StructureVersions;         // [ArchetypeSlots]
    internal void* Block;
    internal nuint BlockBytes;
    internal int EntityCapacity;
    internal int ArchetypeSlots;
    internal ushort WorldID;

    /// <summary>Whether this lookup holds memory (created and not yet disposed).</summary>
    public readonly bool IsCreated => Block != null;

    /// <summary>Whether <paramref name="entity"/> was alive in this world when the snapshot was taken.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool Exists(Entity entity) => Find(entity) != null;

    /// <summary>
    /// <see langword="true"/> while no archetype buffer has moved and every row count is the one captured. O(archetypes).
    /// A set of structural changes that leaves every row count as it was is not detected.
    /// </summary>
    public readonly bool IsValid()
    {
        if (Block == null)
            return false;
        for (int i = 0; i < ArchetypeSlots; i++)
        {
            ArchetypeHeader* header = Headers[i];
            if (header != null && (header->StructureVersion != StructureVersions[i] || header->Count != Counts[i]))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Returns a typed lookup that shares this snapshot. Main thread only (it reads the component id); the result
    /// may be copied into any number of jobs. Do not use it after this lookup is disposed.
    /// </summary>
    /// <exception cref="ArgumentException"><typeparamref name="T"/> is a sparse component.</exception>
    public readonly NativeComponentLookup<T> GetComponentLookup<T>() where T : unmanaged
    {
        if (!IsCreated)
            NativeViewChecks.ThrowNotCreated();
        if (Component<T>.IsSparseComponent)
            throw new ArgumentException($"{typeof(T).Name} is a sparse component; sparse components are not stored in archetype columns.");
        return new NativeComponentLookup<T>(this, Component<T>.ID.RawIndex);
    }

    /// <summary>Frees the snapshot. Main thread only, after every job that uses it or a lookup made from it.</summary>
    public void Dispose()
    {
        if (Block != null)
            NativeAlloc.Free(Block, BlockBytes);
        this = default;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly EntityRecord* Find(Entity entity)
    {
        if (entity.WorldID != WorldID || (uint)entity.EntityID >= (uint)EntityCapacity)
            return null;
        EntityRecord* record = Records + entity.EntityID;
        if (record->ArchetypeSlot < 0 || record->Version != entity.EntityVersion)
            return null;
        return record;
    }

    internal static NativeEntityLookup Create(World world)
    {
        World.WorldArchetypeTableItem[] table = world.WorldArchetypeTable;
        int tableLength = table.Length;
        int archetypeSlots = checked(tableLength * 2);
        EntityLocation[] locations = world.EntityTable._buffer;
        int entityCapacity = Math.Min(world.NextEntityID, locations.Length);

        nuint recordBytes = Align((nuint)entityCapacity * (nuint)sizeof(EntityRecord));
        nuint headerBytes = Align((nuint)archetypeSlots * (nuint)sizeof(ArchetypeHeader*));
        nuint countBytes = Align((nuint)archetypeSlots * sizeof(int));
        nuint versionBytes = Align((nuint)archetypeSlots * sizeof(uint));
        nuint total = recordBytes + headerBytes + countBytes + versionBytes + 16;

        byte* block = (byte*)NativeAlloc.AllocZeroed(total);
        NativeEntityLookup lookup = default;
        lookup.Block = block;
        lookup.BlockBytes = total;
        lookup.Records = (EntityRecord*)block;
        lookup.Headers = (ArchetypeHeader**)(block + recordBytes);
        lookup.Counts = (int*)(block + recordBytes + headerBytes);
        lookup.StructureVersions = (uint*)(block + recordBytes + headerBytes + countBytes);
        lookup.EntityCapacity = entityCapacity;
        lookup.ArchetypeSlots = archetypeSlots;
        lookup.WorldID = world.WorldID;

        for (int i = 0; i < tableLength; i++)
        {
            Capture(ref lookup, i, table[i].Archetype);
            Capture(ref lookup, tableLength + i, table[i].DeferredCreationArchetype);
        }

        for (int id = 0; id < entityCapacity; id++)
        {
            ref EntityLocation location = ref locations[id];
            EntityRecord* record = lookup.Records + id;
            Archetype? archetype = location.Archetype;
            if (archetype is null)
            {
                record->ArchetypeSlot = -1;
                continue;
            }
            int raw = archetype.ID.RawIndex;
            int slot = archetype.Header->IsDeferredCreation != 0 ? tableLength + raw : raw;
            if ((uint)raw >= (uint)tableLength || lookup.Headers[slot] != archetype.Header)
            {
                record->ArchetypeSlot = -1;
                continue;
            }
            record->ArchetypeSlot = slot;
            record->Row = location.Index;
            record->Version = location.Version;
        }

        return lookup;
    }

    private static void Capture(ref NativeEntityLookup lookup, int slot, Archetype? archetype)
    {
        if (archetype is null)
            return;
        ArchetypeHeader* header = archetype.Header;
        lookup.Headers[slot] = header;
        lookup.Counts[slot] = header->Count;
        lookup.StructureVersions[slot] = header->StructureVersion;
    }

    private static nuint Align(nuint bytes) => (bytes + 15) & ~(nuint)15;
}

/// <summary>
/// Random access to component <typeparamref name="T"/> of any entity, from a Burst job. Made by
/// <see cref="NativeEntityLookup.GetComponentLookup{T}"/>; shares that snapshot and its lifetime rules.
/// </summary>
/// <remarks>Reads and writes go to the archetype column in place. Nothing detects two jobs writing one entity.</remarks>
public readonly unsafe struct NativeComponentLookup<T> where T : unmanaged
{
    private readonly NativeEntityLookup _entities;
    private readonly ushort _componentRawIndex;

    internal NativeComponentLookup(NativeEntityLookup entities, ushort componentRawIndex)
    {
        _entities = entities;
        _componentRawIndex = componentRawIndex;
    }

    /// <summary>The snapshot this lookup reads.</summary>
    public NativeEntityLookup Entities => _entities;

    /// <summary>
    /// Returns a pointer to <paramref name="entity"/>'s <typeparamref name="T"/>, or <see langword="null"/> when the
    /// entity was not alive in the snapshot or does not have the component.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T* GetPointer(Entity entity)
    {
        NativeEntityLookup.EntityRecord* record = _entities.Find(entity);
        if (record == null)
            return null;
        ArchetypeHeader* header = _entities.Headers[record->ArchetypeSlot];
        int column = header->FindColumn(_componentRawIndex);
        if (column == 0 || header->ColumnSizes[column] != sizeof(T))
            return null;
        return (T*)header->Columns[column] + record->Row;
    }

    /// <summary>Whether <paramref name="entity"/> was alive in the snapshot and has <typeparamref name="T"/>.</summary>
    public bool HasComponent(Entity entity) => GetPointer(entity) != null;

    /// <summary>Copies <paramref name="entity"/>'s <typeparamref name="T"/> into <paramref name="value"/> when it has one.</summary>
    public bool TryGetComponent(Entity entity, out T value)
    {
        T* pointer = GetPointer(entity);
        if (pointer == null)
        {
            value = default;
            return false;
        }
        value = *pointer;
        return true;
    }

    /// <summary>A reference to <paramref name="entity"/>'s <typeparamref name="T"/>.</summary>
    /// <exception cref="InvalidOperationException">The entity was not alive in the snapshot or does not have the component.</exception>
    public ref T this[Entity entity]
    {
        get
        {
            T* pointer = GetPointer(entity);
            if (pointer == null)
                NativeViewChecks.ThrowMissingComponent();
            return ref *pointer;
        }
    }
}
