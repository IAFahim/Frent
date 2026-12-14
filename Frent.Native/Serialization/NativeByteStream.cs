using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace Frent.Native
{
    internal unsafe struct ByteWriterData
    {
        public byte* Ptr;
        public long Length;
        public long Capacity;
        public NativeAllocator Allocator;
    }

    /// <summary>
    /// A growable byte stream in native memory (a pointer, a length and a capacity). Copies of the handle share the same
    /// stream. Values are written in the machine's byte order without alignment padding unless <see cref="Align"/> is
    /// called. <see cref="WorldSerializer"/> writes into it; <see cref="ToArray"/> and <see cref="CopyTo(Stream)"/> hand
    /// the bytes to managed code. Free it with <see cref="Dispose"/>.
    /// </summary>
    public unsafe struct NativeByteWriter : IDisposable
    {
        internal ByteWriterData* _data;

        /// <summary>Creates an empty stream with the default allocator.</summary>
        public static NativeByteWriter Create(long initialCapacity = 4096) => Create(initialCapacity, NativeAllocator.Default);

        /// <summary>Creates an empty stream whose memory comes from <paramref name="allocator"/>.</summary>
        public static NativeByteWriter Create(long initialCapacity, NativeAllocator allocator)
        {
            if (!allocator.IsValid) throw new ArgumentException("Allocator is not valid.", nameof(allocator));
            if (initialCapacity < 64) initialCapacity = 64;
            var d = (ByteWriterData*)Mem.AllocZeroed(allocator, sizeof(ByteWriterData));
            d->Allocator = allocator;
            d->Ptr = (byte*)Mem.Alloc(allocator, initialCapacity, 16);
            d->Capacity = initialCapacity;
            return new NativeByteWriter { _data = d };
        }

        /// <summary>True until <see cref="Dispose"/>.</summary>
        public readonly bool IsCreated => _data != null;

        /// <summary>Bytes written so far.</summary>
        public readonly long Length => _data->Length;

        /// <summary>Bytes the stream can hold before it grows.</summary>
        public readonly long Capacity => _data->Capacity;

        /// <summary>Pointer to the first byte (16-byte aligned). Valid until the stream grows or is disposed.</summary>
        public readonly byte* GetUnsafePtr() => _data->Ptr;

        /// <summary>Makes room for at least <paramref name="capacity"/> bytes in total.</summary>
        public readonly void EnsureCapacity(long capacity)
        {
            if (capacity > _data->Capacity) Grow(capacity);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private readonly void Grow(long needed)
        {
            ByteWriterData* d = _data;
            long cap = d->Capacity * 2;
            if (cap < needed) cap = needed;
            d->Ptr = (byte*)Mem.Realloc(d->Allocator, d->Ptr, d->Capacity, cap, d->Length, 16);
            d->Capacity = cap;
        }

        /// <summary>
        /// Appends <paramref name="length"/> uninitialized bytes and returns a pointer to them, valid until the next write.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly byte* Allocate(long length)
        {
            ByteWriterData* d = _data;
            long end = d->Length + length;
            if (end > d->Capacity) Grow(end);
            byte* p = d->Ptr + d->Length;
            d->Length = end;
            return p;
        }

        /// <summary>Appends a value (its raw bytes).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void Write<T>(in T value) where T : unmanaged
        {
            byte* p = Allocate(sizeof(T));
            fixed (T* v = &value) Mem.CopySmall(p, v, sizeof(T));
        }

        /// <summary>Appends <paramref name="length"/> bytes from <paramref name="data"/>.</summary>
        public readonly void WriteBytes(void* data, long length)
        {
            if (length <= 0) return;
            Mem.Copy(Allocate(length), data, length);
        }

        /// <summary>Appends zero bytes until <see cref="Length"/> is a multiple of <paramref name="alignment"/> (a power of two).</summary>
        public readonly void Align(int alignment)
        {
            long pad = (-_data->Length) & (alignment - 1);
            if (pad > 0) Mem.Clear(Allocate(pad), pad);
        }

        /// <summary>Forgets the contents (the memory is kept).</summary>
        public readonly void Clear() => _data->Length = 0;

        /// <summary>Copies the contents into a managed array (main thread).</summary>
        public readonly byte[] ToArray()
        {
            var bytes = new byte[_data->Length];
            fixed (byte* p = bytes) Mem.Copy(p, _data->Ptr, _data->Length);
            return bytes;
        }

        /// <summary>Writes the contents to a managed stream (main thread).</summary>
        public readonly void CopyTo(Stream stream)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            long done = 0, n = _data->Length;
#if NET5_0_OR_GREATER
            while (done < n)
            {
                int part = (int)Math.Min(n - done, 1 << 30);
                stream.Write(new ReadOnlySpan<byte>(_data->Ptr + done, part));
                done += part;
            }
#else
            var buffer = new byte[(int)Math.Min(n, 1 << 20) + 1];
            while (done < n)
            {
                int part = (int)Math.Min(n - done, buffer.Length);
                fixed (byte* p = buffer) Mem.Copy(p, _data->Ptr + done, part);
                stream.Write(buffer, 0, part);
                done += part;
            }
#endif
        }

        /// <summary>Frees the stream.</summary>
        public void Dispose()
        {
            if (_data == null) return;
            NativeAllocator a = _data->Allocator;
            Mem.Free(a, _data->Ptr, _data->Capacity, 16);
            Mem.Free(a, _data, sizeof(ByteWriterData));
            _data = null;
        }
    }

    /// <summary>
    /// A read cursor over bytes in memory the caller owns (a pointer and a length). Every read is bounds checked: the
    /// <c>Try</c> methods return false, the others throw <see cref="EndOfStreamException"/> with a constant message.
    /// </summary>
    public unsafe struct NativeByteReader
    {
        private readonly byte* _ptr;
        private readonly long _length;
        private long _position;

        /// <summary>Reads <paramref name="length"/> bytes starting at <paramref name="data"/>.</summary>
        public NativeByteReader(byte* data, long length)
        {
            if (length < 0 || (data == null && length != 0)) throw new ArgumentException("Invalid data range.");
            _ptr = data;
            _length = length;
            _position = 0;
        }

        /// <summary>Total bytes.</summary>
        public readonly long Length => _length;

        /// <summary>Bytes consumed so far.</summary>
        public long Position
        {
            readonly get => _position;
            set
            {
                if (value < 0 || value > _length) throw new ArgumentOutOfRangeException(nameof(value), "Position is outside the data.");
                _position = value;
            }
        }

        /// <summary>Bytes left.</summary>
        public readonly long Remaining => _length - _position;

        /// <summary>Pointer to the first byte.</summary>
        public readonly byte* GetUnsafePtr() => _ptr;

        /// <summary>Pointer to the current position.</summary>
        public readonly byte* Current => _ptr + _position;

        /// <summary>Reads a value; false (position unchanged) when fewer than sizeof(T) bytes are left.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryRead<T>(out T value) where T : unmanaged
        {
            if (_length - _position < sizeof(T))
            {
                value = default;
                return false;
            }
            T v;
            Mem.CopySmall(&v, _ptr + _position, sizeof(T));
            value = v;
            _position += sizeof(T);
            return true;
        }

        /// <summary>Reads a value; throws when fewer than sizeof(T) bytes are left.</summary>
        public T Read<T>() where T : unmanaged
        {
            if (!TryRead(out T v)) ThrowEnd();
            return v;
        }

        /// <summary>Returns a pointer to the next <paramref name="length"/> bytes and skips them; null (position unchanged) when they are not there.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public byte* TryReadBytes(long length)
        {
            if (length < 0 || _length - _position < length) return null;
            byte* p = _ptr + _position;
            _position += length;
            return p;
        }

        /// <summary>Returns a pointer to the next <paramref name="length"/> bytes and skips them; throws when they are not there.</summary>
        public byte* ReadBytes(long length)
        {
            byte* p = TryReadBytes(length);
            if (p == null && length != 0) ThrowEnd();
            return p;
        }

        /// <summary>Skips padding until <see cref="Position"/> is a multiple of <paramref name="alignment"/>; false when the data ends first.</summary>
        public bool TryAlign(int alignment)
        {
            long pad = (-_position) & (alignment - 1);
            if (_length - _position < pad) return false;
            _position += pad;
            return true;
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        private static void ThrowEnd() => throw new EndOfStreamException("NativeByteReader: the data ends early.");
    }
}
