using System;
using System.Runtime.CompilerServices;
using Frent.Native;

namespace Unity.Entities.LowLevel.Unsafe
{
    public readonly unsafe struct UnsafeUntypedBufferAccessor
    {
        private readonly byte* _basePtr;
        private readonly WorldData* _world;
        private readonly int _stride;
        private readonly int _elementSize;
        private readonly int _length;

        internal UnsafeUntypedBufferAccessor(byte* basePtr, WorldData* world, int stride, int elementSize, int length)
        {
            _basePtr = basePtr;
            _world = world;
            _stride = stride;
            _elementSize = elementSize;
            _length = length;
        }

        public int Length => _length;
        public int ElementSize => _elementSize;
        public bool IsCreated => _basePtr != null;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private BufferHeader* HeaderAt(int index) => (BufferHeader*)(_basePtr + (long)index * _stride);

        public void* GetUnsafePtr(int index)
        {
            BufferHeader* h = HeaderAt(index);
            return h->Pointer != null ? h->Pointer : (byte*)h + BufferHeader.Size;
        }

        public void* GetUnsafeReadOnlyPtr(int index) => GetUnsafePtr(index);

        public int GetElementCount(int index) => HeaderAt(index)->Length;
        public int GetBufferLength(int index) => HeaderAt(index)->Length;

        public void ResizeUninitialized(int index, int length)
        {
            BufferHeader* h = HeaderAt(index);
            int inlineCap = (_stride - BufferHeader.Size) / _elementSize;
            if (length <= h->Capacity)
            {
                h->Length = length;
                return;
            }
            if (length <= inlineCap && h->Pointer == null)
            {
                h->Length = length;
                return;
            }
            int nextCap = h->Capacity < inlineCap ? inlineCap : h->Capacity;
            if (nextCap < 4) nextCap = 4;
            while (nextCap < length) nextCap *= 2;
            void* next = Mem.Alloc(_world->Allocator, (long)nextCap * _elementSize, 16);
            void* old = h->Pointer != null ? h->Pointer : (byte*)h + BufferHeader.Size;
            if (h->Length > 0)
                Buffer.MemoryCopy(old, next, (long)nextCap * _elementSize, (long)h->Length * _elementSize);
            if (h->Pointer != null)
                Mem.Free(_world->Allocator, h->Pointer, (long)h->Capacity * _elementSize, 16);
            h->Pointer = (byte*)next;
            h->Capacity = nextCap;
            h->Length = length;
        }
    }
}

namespace Unity.Entities
{
    public readonly unsafe struct UntypedBufferAccessor
    {
        private readonly LowLevel.Unsafe.UnsafeUntypedBufferAccessor _inner;

        internal UntypedBufferAccessor(LowLevel.Unsafe.UnsafeUntypedBufferAccessor inner) => _inner = inner;

        public int Length => _inner.Length;
        public int ElementSize => _inner.ElementSize;
        public bool IsCreated => _inner.IsCreated;
        public void* GetUnsafePtr(int index) => _inner.GetUnsafePtr(index);
        public void* GetUnsafeReadOnlyPtr(int index) => _inner.GetUnsafeReadOnlyPtr(index);
        public int GetElementCount(int index) => _inner.GetElementCount(index);
        public int GetBufferLength(int index) => _inner.GetBufferLength(index);
        public void ResizeUninitialized(int index, int length) => _inner.ResizeUninitialized(index, length);

        public static implicit operator UntypedBufferAccessor(LowLevel.Unsafe.UnsafeUntypedBufferAccessor inner) => new UntypedBufferAccessor(inner);
        public static implicit operator LowLevel.Unsafe.UnsafeUntypedBufferAccessor(UntypedBufferAccessor acc) => acc._inner;
    }
}
