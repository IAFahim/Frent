using Frent.Core;
using System;

namespace Frent.Collections;

internal struct NativeLinkKinds : IDisposable
{
    private LinkID _first, _second;
    private NativeArray<LinkID> _overflow;
    private int _countOrNext;
    internal readonly int Count => Math.Max(_countOrNext, 0);

    internal readonly LinkID this[int index] => (uint)index >= (uint)Count
        ? throw new ArgumentOutOfRangeException(nameof(index))
        : index == 0 ? _first : index == 1 ? _second : _overflow[index - 2];

    internal void Remember(LinkID kind)
    {
        for (int i = 0; i < Count; ++i)
            if (this[i] == kind)
                return;

        if (Count == 0) _first = kind;
        else if (Count == 1) _second = kind;
        else _overflow.GetOrGrow(Count - 2) = kind;
        ++_countOrNext;
    }

    internal void Recycle(int next) => _countOrNext = ~next;

    internal int Reuse()
    {
        int next = ~_countOrNext;
        _countOrNext = 0;
        return next;
    }

    public void Dispose() => _overflow.Dispose();
}
