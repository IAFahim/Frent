using System.Numerics;
using System.Runtime.InteropServices;

namespace Frent.Collections;

internal unsafe struct NativeArray<T> : IDisposable where T : unmanaged
{
    private nint _allocation;
    private int _length;
    private bool _disposed;

    internal readonly int Length => _length;
    internal readonly nuint Address => Align(_allocation);
    internal readonly Span<T> Span => new((void*)Address, _length);
    internal readonly ref T this[int index] => ref Span[index];

    private static nuint Align(nint allocation) => ((nuint)allocation + 63) & ~(nuint)63;

    internal ref T GetOrGrow(int index)
    {
        if ((uint)index >= (uint)_length)
            Grow(index);
        return ref this[index];
    }

    private void Grow(int index)
    {
        if (index < 0)
            throw new ArgumentOutOfRangeException(nameof(index));
        EnsureLength(checked((int)BitOperations.RoundUpToPowerOf2((uint)index + 1)));
    }

    internal void EnsureLength(int length)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(NativeArray<T>));
        if (length <= _length)
            return;
        nint bytes = checked((nint)length * sizeof(T) + 63);
        nint next = Marshal.AllocHGlobal(bytes);
        var target = new Span<T>((void*)Align(next), length);
        Span.CopyTo(target);
        target.Slice(_length).Clear();
        Marshal.FreeHGlobal(_allocation);
        _allocation = next;
        _length = length;
    }

    public void Dispose()
    {
        Marshal.FreeHGlobal(_allocation);
        _allocation = 0;
        _length = 0;
        _disposed = true;
    }
}
