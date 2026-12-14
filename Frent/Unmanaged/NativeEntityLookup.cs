using Frent.Collections;
using Frent.Core;
using Frent.Core.Archetypes;
using Frent.Core.Memory;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Unmanaged;

/// <summary>
/// A blittable view of where every entity of a <see cref="World"/> lives (archetype header and row), so that a Burst
/// job can find an entity's components by <see cref="Entity"/>. Use <see cref="GetComponentLookup{T}"/> for typed
/// random access.
/// </summary>
/// <remarks>
/// <para>
/// The lookup reads the world's live entity table, which is in native memory: creating one costs O(1) and allocates
/// nothing, and it stays correct for as long as the world is alive, across any number of frames and structural
/// changes (entities created, deleted or moved after it was made are seen as they are at the time of the read).
/// Lookups are O(1) plus a scan of the archetype's column ids (<see cref="NativeComponentLookup{T}"/>). Component
/// values are not copied: a lookup reads and writes the archetype columns in place.
/// </para>
/// <para>
/// The rule that remains is the one of <see cref="NativeQueryView"/>: no structural change (create, delete, add or
/// remove a component or tag) may happen while a job that uses the lookup is running, because those move rows and
/// can reallocate the table's page directory and the archetype buffers. Copies are cheap and share nothing that
/// needs freeing; <see cref="Dispose"/> only clears the copy it is called on.
/// </para>
/// <para>
/// After the world is disposed, <see cref="IsValid"/> returns <see langword="false"/> and every entity reads as not
/// found. An entity that is waiting in a deferred creation buffer (created during an update) is found in that buffer.
/// </para>
/// </remarks>
public unsafe struct NativeEntityLookup : IDisposable
{
    internal WorldNativeState* State;
    internal ArchetypeHeader*** Archetypes;
    internal uint Generation;
    internal ushort WorldID;

    /// <summary>Whether this lookup was created and not yet disposed.</summary>
    public readonly bool IsCreated => State != null;

    /// <summary>Whether <paramref name="entity"/> is alive in the world now.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly bool Exists(Entity entity) => Find(entity, out _) != null;

    /// <summary>
    /// <see langword="true"/> while the lookup is created and its world has not been disposed. O(1). Structural changes
    /// no longer invalidate a lookup; they only must not overlap a job that uses it.
    /// </summary>
    public readonly bool IsValid() => State != null && State->Generation == Generation && State->IsAlive != 0;

    /// <summary>
    /// Returns a typed lookup that shares this view. Main thread only (it reads the component id); the result may be
    /// copied into any number of jobs.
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

    /// <summary>Clears this copy. There is nothing to free; kept so existing <c>using</c> code compiles.</summary>
    public void Dispose()
    {
        this = default;
    }

    /// <summary>Returns the header of the archetype holding <paramref name="entity"/>, or null; <paramref name="row"/> is its row.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly ArchetypeHeader* Find(Entity entity, out int row)
    {
        row = 0;
        WorldNativeState* state = State;
        if (state == null || entity.WorldID != WorldID || state->Generation != Generation)
            return null;
        int id = entity.EntityID;
        if ((uint)id >= (uint)state->PageCount << NativeEntityTable.PageShift)
            return null;
        EntityLocation* location = state->Pages[id >> NativeEntityTable.PageShift] + (id & NativeEntityTable.PageMask);
        if (location->ArchetypeSlot == 0 || location->Version != entity.EntityVersion)
            return null;
        row = location->Index;
        return ArchetypeRegistry.GetHeader(Archetypes, location->ArchetypeSlot);
    }

    internal static NativeEntityLookup Create(World world)
    {
        WorldNativeState* state = world.EntityTable.State;
        return new NativeEntityLookup
        {
            State = state,
            Archetypes = ArchetypeRegistry.Directory,
            Generation = state->Generation,
            WorldID = world.WorldID,
        };
    }
}

/// <summary>
/// Random access to component <typeparamref name="T"/> of any entity, from a Burst job. Made by
/// <see cref="NativeEntityLookup.GetComponentLookup{T}"/>; shares that view and its rules.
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

    /// <summary>The entity view this lookup reads.</summary>
    public NativeEntityLookup Entities => _entities;

    /// <summary>
    /// Returns a pointer to <paramref name="entity"/>'s <typeparamref name="T"/>, or <see langword="null"/> when the
    /// entity is not alive or does not have the component.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T* GetPointer(Entity entity)
    {
        ArchetypeHeader* header = _entities.Find(entity, out int row);
        if (header == null)
            return null;
        int column = header->FindColumn(_componentRawIndex);
        if (column == 0 || header->ColumnSizes[column] != sizeof(T))
            return null;
        return (T*)header->Columns[column] + row;
    }

    /// <summary>Whether <paramref name="entity"/> is alive and has <typeparamref name="T"/>.</summary>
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
    /// <exception cref="InvalidOperationException">The entity is not alive or does not have the component.</exception>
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
