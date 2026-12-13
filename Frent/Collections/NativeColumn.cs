using Frent.Core.Memory;
using System.Runtime.CompilerServices;

namespace Frent.Collections;

internal unsafe struct NativeColumn<T> where T : unmanaged
{
    private T* _items;
    private int _length;

    public NativeColumn(int length)
    {
        _items = (T*)NativeStorage.Allocate(Bytes(length));
        _length = length;
    }

    public readonly int Length => _length;

    public readonly ref T this[int index]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ref _items[(nint)(uint)index];
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly ref T UnsafeArrayIndex(int index) => ref _items[(nint)(uint)index];

    public readonly ref T DataReference => ref *_items;

    public readonly Span<T> AsSpan() => new(_items, _length);

    public readonly Span<T> AsSpan(int start) => AsSpan().Slice(start);

    public readonly Span<T> AsSpan(int start, int length) => AsSpan().Slice(start, length);

    public void Resize(int length)
    {
        _items = (T*)NativeStorage.Grow(_items, Bytes(length));
        _length = length;
    }

    public void Free()
    {
        void* items = _items;
        NativeStorage.Free(ref items);
        _items = null;
        _length = 0;
    }

    private static nuint Bytes(int length) => checked((nuint)length * (nuint)sizeof(T));
}
