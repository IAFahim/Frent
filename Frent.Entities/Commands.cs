using System.Collections.Concurrent;
using Unity.Collections;
using Native = Frent.Native;

namespace Unity.Entities;

// The job holds only a slot ID and generation. A copied writer can't use a buffer after playback or disposal.
internal sealed class CommandSlot
{
    private static readonly ConcurrentDictionary<long, CommandSlot> Slots = new();
    private static long _next;
    private readonly long _id = Interlocked.Increment(ref _next);
    internal readonly World? Owner;
    internal Native.EntityCommandBuffer Commands = Native.EntityCommandBuffer.Create(Native.NativeAllocator.Default);
    private long _generation;
    private bool _played;

    internal CommandSlot(World? owner)
    {
        Owner = owner;
        Slots.TryAdd(_id, this);
    }

    internal EntityCommandBuffer Open()
    {
        _played = false;
        return new(_id, ++_generation);
    }

    internal static CommandSlot Get(long id, long generation)
    {
        if (!Slots.TryGetValue(id, out var slot) || slot._generation != generation)
            throw new ObjectDisposedException(nameof(EntityCommandBuffer));
        return slot;
    }

    internal Native.EntityCommandBuffer Writer => !_played ? Commands :
        throw new InvalidOperationException("This command buffer has already played back.");

    internal void Playback(World target)
    {
        var world = target.StructuralAccess;
        if (_played) throw new InvalidOperationException("This command buffer has already played back.");
        _played = true;
        Commands.Playback(ref world);
    }

    internal void Reset()
    {
        _generation++;
        Commands.Clear();
    }

    internal void Release()
    {
        if (Slots.TryRemove(_id, out _)) Commands.Dispose();
    }
}

public readonly struct EntityCommandBuffer : IDisposable
{
    private readonly long _id;
    private readonly long _generation;

    internal EntityCommandBuffer(long id, long generation) { _id = id; _generation = generation; }

    public EntityCommandBuffer(Allocator allocator)
    {
        if (allocator is not (Allocator.Temp or Allocator.TempJob or Allocator.Persistent))
            throw new ArgumentOutOfRangeException(nameof(allocator));
        this = new CommandSlot(null).Open();
    }

    private CommandSlot Slot => CommandSlot.Get(_id, _generation);
    private Native.EntityCommandBuffer Writer => Slot.Writer;

    public bool IsEmpty => Writer.IsEmpty;
    public unsafe Entity CreateEntity() => Native.EcbOps.WriteCreateEmpty(Writer._data, 0, 0);
    public Entity Instantiate(Entity source) => Writer.Instantiate(source.Handle);
    public void DestroyEntity(Entity entity) => Writer.DestroyEntity(entity.Handle);
    public void AddComponent<T>(Entity entity) where T : unmanaged, IComponentData
        => Writer.AddComponent(entity.Handle, Native.ComponentType<T>.Value);
    public void AddComponent<T>(Entity entity, T value) where T : unmanaged, IComponentData
        => Writer.AddComponent(entity.Handle, value);
    public void RemoveComponent<T>(Entity entity) where T : unmanaged, IComponentData
        => Writer.RemoveComponent<T>(entity.Handle);
    public void SetComponent<T>(Entity entity, T value) where T : unmanaged, IComponentData
        => Writer.SetComponent(entity.Handle, value);
    public void SetComponentEnabled<T>(Entity entity, bool enabled) where T : unmanaged, IEnableableComponent
        => Writer.SetComponentEnabled<T>(entity.Handle, enabled);
    public void AddBuffer<T>(Entity entity) where T : unmanaged, IBufferElementData => Writer.AddBuffer<T>(entity.Handle);
    public void AppendToBuffer<T>(Entity entity, T value) where T : unmanaged, IBufferElementData
        => Writer.AppendToBuffer(entity.Handle, value);

    public ParallelWriter AsParallelWriter() => new(this);

    public void Playback(EntityManager manager)
    {
        var slot = Slot;
        if (slot.Owner != null) throw new InvalidOperationException("The world owns playback of this command buffer.");
        slot.Playback(manager.Owner);
    }

    public void Dispose()
    {
        if (_id == 0) return;
        var slot = Slot;
        if (slot.Owner != null) throw new InvalidOperationException("The world owns disposal of this command buffer.");
        try { SystemAPI.ActiveWorld?.CompleteJobs(); }
        finally { slot.Release(); }
    }

    public readonly struct ParallelWriter
    {
        private readonly EntityCommandBuffer _commands;
        internal ParallelWriter(EntityCommandBuffer commands) => _commands = commands;
        private Native.EntityCommandBuffer.ParallelWriter Writer => _commands.Writer.AsParallelWriter();

        public unsafe Entity CreateEntity(int sortKey)
            => Native.EcbOps.WriteCreateEmpty(_commands.Writer._data, Native.EcbOps.Lane(sortKey), sortKey);
        public Entity Instantiate(int sortKey, Entity source) => Writer.Instantiate(sortKey, source.Handle);
        public void DestroyEntity(int sortKey, Entity entity) => Writer.DestroyEntity(sortKey, entity.Handle);
        public void AddComponent<T>(int sortKey, Entity entity) where T : unmanaged, IComponentData
            => Writer.AddComponent(sortKey, entity.Handle, Native.ComponentType<T>.Value);
        public void AddComponent<T>(int sortKey, Entity entity, T value) where T : unmanaged, IComponentData
            => Writer.AddComponent(sortKey, entity.Handle, value);
        public void RemoveComponent<T>(int sortKey, Entity entity) where T : unmanaged, IComponentData
            => Writer.RemoveComponent<T>(sortKey, entity.Handle);
        public void SetComponent<T>(int sortKey, Entity entity, T value) where T : unmanaged, IComponentData
            => Writer.SetComponent(sortKey, entity.Handle, value);
        public void SetComponentEnabled<T>(int sortKey, Entity entity, bool enabled) where T : unmanaged, IEnableableComponent
            => Writer.SetComponentEnabled<T>(sortKey, entity.Handle, enabled);
        public void AddBuffer<T>(int sortKey, Entity entity) where T : unmanaged, IBufferElementData
            => Writer.AddBuffer(sortKey, entity.Handle, Native.ComponentType<T>.Value);
        public void AppendToBuffer<T>(int sortKey, Entity entity, T value) where T : unmanaged, IBufferElementData
            => Writer.AppendToBuffer(sortKey, entity.Handle, value);
    }
}

public readonly struct WorldUnmanaged
{
    internal readonly World Owner;
    internal WorldUnmanaged(World owner) => Owner = owner;
    public EntityManager EntityManager => Owner.EntityManager;
}

public sealed class EndSimulationEntityCommandBufferSystem
{
    public readonly struct Singleton : IComponentData
    {
        public EntityCommandBuffer CreateCommandBuffer(WorldUnmanaged world)
            => world.Owner.CommandsAtEndOfSimulation();
    }
}

public sealed partial class World
{
    private readonly List<CommandSlot> _endSimulation = [];
    private int _recorded;

    internal EntityCommandBuffer CommandsAtEndOfSimulation()
    {
        if (!ReferenceEquals(SystemAPI.Current, this))
            throw new InvalidOperationException("The command buffer belongs to a different world.");
        if (_recorded == _endSimulation.Count) _endSimulation.Add(new CommandSlot(this));
        return _endSimulation[_recorded++].Open();
    }

    private void FlushCommands(bool playback)
    {
        if (_recorded == 0) return;
        try
        {
            CompleteJobs();
            if (playback)
                for (int i = 0; i < _recorded; ++i) _endSimulation[i].Playback(this);
        }
        finally
        {
            for (int i = 0; i < _recorded; ++i) _endSimulation[i].Reset();
            _recorded = 0;
        }
    }
}
