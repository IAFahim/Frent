using System.Buffers;
using System.Runtime.CompilerServices;

namespace Frent.Collections;

/// <summary>
/// A stack of unmanaged items whose buffers come from <see cref="ArrayPool{T}.Shared"/>.
/// </summary>
/// <remarks>
/// Used for the command buffer queues, which can grow to one item per entity during a large deferred query.
/// Growing rents the next buffer and returns the old one, and <see cref="ReturnToPool"/> hands the buffer back once the owner is done,
/// so a world that is created and disposed repeatedly (or a command buffer that is played back repeatedly) does not leave
/// a doubling series of large arrays behind for the GC. A buffer that is never returned is simply collected.
/// </remarks>
internal struct PooledStack<T> where T : unmanaged
{
    private T[] _buffer;
    private int _count;

    public PooledStack()
    {
        _buffer = [];
        _count = 0;
    }

    public readonly int Count => _count;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Push(in T item)
    {
        T[] buffer = _buffer;
        int count = _count;
        if ((uint)count < (uint)buffer.Length)
        {
            buffer[count] = item;
            _count = count + 1;
            return;
        }
        GrowAndPush(item);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void GrowAndPush(in T item)
    {
        T[] old = _buffer;
        T[] next = ArrayPool<T>.Shared.Rent(Math.Max(16, old.Length * 2));
        old.AsSpan(0, _count).CopyTo(next);
        if (old.Length != 0)
            ArrayPool<T>.Shared.Return(old);
        _buffer = next;
        next[_count++] = item;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryPop(out T value)
    {
        int count = _count;
        if (count == 0)
        {
            value = default;
            return false;
        }
        _count = --count;
        value = _buffer[count];
        return true;
    }

    public readonly Span<T> AsSpan() => _buffer.AsSpan(0, _count);

    public void Clear() => _count = 0;

    /// <summary>Empties the stack and returns its buffer to the pool.</summary>
    public void ReturnToPool()
    {
        T[] old = _buffer;
        _buffer = [];
        _count = 0;
        if (old.Length != 0)
            ArrayPool<T>.Shared.Return(old);
    }
}
