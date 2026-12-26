using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Unity.Collections.LowLevel.Unsafe;

namespace Unity.Collections
{
    public enum CopyError
    {
        None = 0,
        Truncation = 1
    }

    internal static unsafe class FixedStringHelper
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static CopyError CopyFromString(byte* dst, ref ushort length, int maxBytes, ReadOnlySpan<char> source)
        {
            Span<byte> target = new Span<byte>(dst, maxBytes);
            int maxChars = source.Length;
            int bytes = Encoding.UTF8.GetByteCount(source);
            if (bytes <= maxBytes)
            {
                int written = Encoding.UTF8.GetBytes(source, target);
                length = (ushort)written;
                if (written < maxBytes) dst[written] = 0;
                return CopyError.None;
            }
            int fit = maxChars;
            while (fit > 0 && Encoding.UTF8.GetByteCount(source.Slice(0, fit)) > maxBytes)
                fit--;
            int w = fit > 0 ? Encoding.UTF8.GetBytes(source.Slice(0, fit), target) : 0;
            length = (ushort)w;
            if (w < maxBytes) dst[w] = 0;
            return CopyError.Truncation;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static CopyError CopyFromBytes(byte* dst, ref ushort length, int maxBytes, byte* src, int srcLen)
        {
            int copy = srcLen <= maxBytes ? srcLen : maxBytes;
            if (copy > 0) UnsafeUtility.MemCpy(dst, src, copy);
            length = (ushort)copy;
            if (copy < maxBytes) dst[copy] = 0;
            return srcLen <= maxBytes ? CopyError.None : CopyError.Truncation;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void AppendBytes(byte* dst, ref ushort length, int maxBytes, byte* src, int srcLen)
        {
            int rem = maxBytes - length;
            int copy = srcLen <= rem ? srcLen : rem;
            if (copy > 0)
            {
                UnsafeUtility.MemCpy(dst + length, src, copy);
                length = (ushort)(length + copy);
                if (length < maxBytes) dst[length] = 0;
            }
        }

        public static void AppendString(byte* dst, ref ushort length, int maxBytes, ReadOnlySpan<char> value)
        {
            int rem = maxBytes - length;
            if (rem <= 0 || value.IsEmpty) return;
            Span<byte> target = new Span<byte>(dst + length, rem);
            int fit = value.Length;
            while (fit > 0 && Encoding.UTF8.GetByteCount(value.Slice(0, fit)) > rem) fit--;
            if (fit > 0)
            {
                length = (ushort)(length + Encoding.UTF8.GetBytes(value.Slice(0, fit), target));
                if (length < maxBytes) dst[length] = 0;
            }
        }

        public static void AppendInt(byte* dst, ref ushort length, int maxBytes, int value)
        {
            Span<char> buf = stackalloc char[16];
            if (value.TryFormat(buf, out int written))
                AppendString(dst, ref length, maxBytes, buf.Slice(0, written));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool EqualBytes(byte* a, int lenA, byte* b, int lenB)
        {
            if (lenA != lenB) return false;
            return new ReadOnlySpan<byte>(a, lenA).SequenceEqual(new ReadOnlySpan<byte>(b, lenB));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int CompareBytes(byte* a, int lenA, byte* b, int lenB)
            => new ReadOnlySpan<byte>(a, lenA).SequenceCompareTo(new ReadOnlySpan<byte>(b, lenB));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int HashBytes(byte* a, int len)
        {
            var hc = new HashCode();
            hc.AddBytes(new ReadOnlySpan<byte>(a, len));
            return hc.ToHashCode();
        }

        public static string ToManagedString(byte* a, int len)
            => len == 0 ? string.Empty : Encoding.UTF8.GetString(a, len);
    }

    [StructLayout(LayoutKind.Sequential, Size = 32)]
    public unsafe struct FixedString32Bytes : IEquatable<FixedString32Bytes>, IComparable<FixedString32Bytes>, IEquatable<string>
    {
        public const int UTF8MaxLengthInBytes = 29;
        internal ushort utf8LengthInBytes;
        internal fixed byte bytes[30];

        public FixedString32Bytes(string source) : this()
        {
            if (source != null) CopyFromTruncated(source);
        }

        public readonly int Length { get => utf8LengthInBytes; }
        public readonly int Capacity => UTF8MaxLengthInBytes;
        public readonly bool IsEmpty => utf8LengthInBytes == 0;
        public readonly byte this[int index] { get { fixed (byte* p = bytes) return p[index]; } }
        public readonly byte* GetUnsafePtr() => (byte*)Unsafe.AsPointer(ref Unsafe.AsRef(in bytes[0]));
        public void Clear() { utf8LengthInBytes = 0; bytes[0] = 0; }
        public CopyError CopyFromTruncated(string source) { fixed (byte* p = bytes) return FixedStringHelper.CopyFromString(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, source.AsSpan()); }
        public CopyError CopyFromTruncated(FixedString32Bytes source) { fixed (byte* p = bytes) return FixedStringHelper.CopyFromBytes(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, source.bytes, source.utf8LengthInBytes); }
        public void Append(string value) { if (value != null) fixed (byte* p = bytes) FixedStringHelper.AppendString(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, value.AsSpan()); }
        public void Append(int value) { fixed (byte* p = bytes) FixedStringHelper.AppendInt(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, value); }
        public void Append(char value) { fixed (byte* p = bytes) FixedStringHelper.AppendString(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, MemoryMarshal.CreateReadOnlySpan(ref value, 1)); }
        public void Append(byte value) { fixed (byte* p = bytes) FixedStringHelper.AppendBytes(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, &value, 1); }
        public void Append(in FixedString32Bytes value) { fixed (byte* p = bytes) fixed (byte* s = value.bytes) FixedStringHelper.AppendBytes(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, s, value.utf8LengthInBytes); }
        public readonly bool Equals(FixedString32Bytes other) { fixed (byte* p = bytes) return FixedStringHelper.EqualBytes(p, utf8LengthInBytes, other.bytes, other.utf8LengthInBytes); }
        public readonly bool Equals(string? other) => other != null && ToString() == other;
        public readonly int CompareTo(FixedString32Bytes other) { fixed (byte* p = bytes) return FixedStringHelper.CompareBytes(p, utf8LengthInBytes, other.bytes, other.utf8LengthInBytes); }
        public override readonly bool Equals(object? obj) => obj is FixedString32Bytes o ? Equals(o) : obj is string s && Equals(s);
        public override readonly int GetHashCode() { fixed (byte* p = bytes) return FixedStringHelper.HashBytes(p, utf8LengthInBytes); }
        public override readonly string ToString() { fixed (byte* p = bytes) return FixedStringHelper.ToManagedString(p, utf8LengthInBytes); }
        public static implicit operator FixedString32Bytes(string s) => new FixedString32Bytes(s);
        public static bool operator ==(FixedString32Bytes a, FixedString32Bytes b) => a.Equals(b);
        public static bool operator !=(FixedString32Bytes a, FixedString32Bytes b) => !a.Equals(b);
    }

    [StructLayout(LayoutKind.Sequential, Size = 64)]
    public unsafe struct FixedString64Bytes : IEquatable<FixedString64Bytes>, IComparable<FixedString64Bytes>, IEquatable<string>
    {
        public const int UTF8MaxLengthInBytes = 61;
        internal ushort utf8LengthInBytes;
        internal fixed byte bytes[62];

        public FixedString64Bytes(string source) : this()
        {
            if (source != null) CopyFromTruncated(source);
        }

        public readonly int Length => utf8LengthInBytes;
        public readonly int Capacity => UTF8MaxLengthInBytes;
        public readonly bool IsEmpty => utf8LengthInBytes == 0;
        public readonly byte this[int index] { get { fixed (byte* p = bytes) return p[index]; } }
        public readonly byte* GetUnsafePtr() => (byte*)Unsafe.AsPointer(ref Unsafe.AsRef(in bytes[0]));
        public void Clear() { utf8LengthInBytes = 0; bytes[0] = 0; }
        public CopyError CopyFromTruncated(string source) { fixed (byte* p = bytes) return FixedStringHelper.CopyFromString(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, source.AsSpan()); }
        public void Append(string value) { if (value != null) fixed (byte* p = bytes) FixedStringHelper.AppendString(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, value.AsSpan()); }
        public void Append(int value) { fixed (byte* p = bytes) FixedStringHelper.AppendInt(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, value); }
        public void Append(char value) { fixed (byte* p = bytes) FixedStringHelper.AppendString(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, MemoryMarshal.CreateReadOnlySpan(ref value, 1)); }
        public void Append(byte value) { fixed (byte* p = bytes) FixedStringHelper.AppendBytes(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, &value, 1); }
        public void Append(in FixedString32Bytes value) { fixed (byte* p = bytes) fixed (byte* s = value.bytes) FixedStringHelper.AppendBytes(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, s, value.utf8LengthInBytes); }
        public void Append(in FixedString64Bytes value) { fixed (byte* p = bytes) fixed (byte* s = value.bytes) FixedStringHelper.AppendBytes(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, s, value.utf8LengthInBytes); }
        public readonly bool Equals(FixedString64Bytes other) { fixed (byte* p = bytes) return FixedStringHelper.EqualBytes(p, utf8LengthInBytes, other.bytes, other.utf8LengthInBytes); }
        public readonly bool Equals(string? other) => other != null && ToString() == other;
        public readonly int CompareTo(FixedString64Bytes other) { fixed (byte* p = bytes) return FixedStringHelper.CompareBytes(p, utf8LengthInBytes, other.bytes, other.utf8LengthInBytes); }
        public override readonly bool Equals(object? obj) => obj is FixedString64Bytes o ? Equals(o) : obj is string s && Equals(s);
        public override readonly int GetHashCode() { fixed (byte* p = bytes) return FixedStringHelper.HashBytes(p, utf8LengthInBytes); }
        public override readonly string ToString() { fixed (byte* p = bytes) return FixedStringHelper.ToManagedString(p, utf8LengthInBytes); }
        public static implicit operator FixedString64Bytes(string s) => new FixedString64Bytes(s);
        public static implicit operator FixedString64Bytes(FixedString32Bytes s)
        {
            var r = default(FixedString64Bytes);
            FixedStringHelper.CopyFromBytes(r.bytes, ref r.utf8LengthInBytes, UTF8MaxLengthInBytes, s.bytes, s.utf8LengthInBytes);
            return r;
        }
        public static bool operator ==(FixedString64Bytes a, FixedString64Bytes b) => a.Equals(b);
        public static bool operator !=(FixedString64Bytes a, FixedString64Bytes b) => !a.Equals(b);
    }

    [StructLayout(LayoutKind.Sequential, Size = 128)]
    public unsafe struct FixedString128Bytes : IEquatable<FixedString128Bytes>, IComparable<FixedString128Bytes>, IEquatable<string>
    {
        public const int UTF8MaxLengthInBytes = 125;
        internal ushort utf8LengthInBytes;
        internal fixed byte bytes[126];

        public FixedString128Bytes(string source) : this()
        {
            if (source != null) CopyFromTruncated(source);
        }

        public readonly int Length => utf8LengthInBytes;
        public readonly int Capacity => UTF8MaxLengthInBytes;
        public readonly bool IsEmpty => utf8LengthInBytes == 0;
        public readonly byte this[int index] { get { fixed (byte* p = bytes) return p[index]; } }
        public readonly byte* GetUnsafePtr() => (byte*)Unsafe.AsPointer(ref Unsafe.AsRef(in bytes[0]));
        public void Clear() { utf8LengthInBytes = 0; bytes[0] = 0; }
        public CopyError CopyFromTruncated(string source) { fixed (byte* p = bytes) return FixedStringHelper.CopyFromString(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, source.AsSpan()); }
        public void Append(string value) { if (value != null) fixed (byte* p = bytes) FixedStringHelper.AppendString(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, value.AsSpan()); }
        public void Append(int value) { fixed (byte* p = bytes) FixedStringHelper.AppendInt(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, value); }
        public void Append(char value) { fixed (byte* p = bytes) FixedStringHelper.AppendString(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, MemoryMarshal.CreateReadOnlySpan(ref value, 1)); }
        public void Append(byte value) { fixed (byte* p = bytes) FixedStringHelper.AppendBytes(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, &value, 1); }
        public void Append(in FixedString64Bytes value) { fixed (byte* p = bytes) fixed (byte* s = value.bytes) FixedStringHelper.AppendBytes(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, s, value.utf8LengthInBytes); }
        public void Append(in FixedString128Bytes value) { fixed (byte* p = bytes) fixed (byte* s = value.bytes) FixedStringHelper.AppendBytes(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, s, value.utf8LengthInBytes); }
        public readonly bool Equals(FixedString128Bytes other) { fixed (byte* p = bytes) return FixedStringHelper.EqualBytes(p, utf8LengthInBytes, other.bytes, other.utf8LengthInBytes); }
        public readonly bool Equals(string? other) => other != null && ToString() == other;
        public readonly int CompareTo(FixedString128Bytes other) { fixed (byte* p = bytes) return FixedStringHelper.CompareBytes(p, utf8LengthInBytes, other.bytes, other.utf8LengthInBytes); }
        public override readonly bool Equals(object? obj) => obj is FixedString128Bytes o ? Equals(o) : obj is string s && Equals(s);
        public override readonly int GetHashCode() { fixed (byte* p = bytes) return FixedStringHelper.HashBytes(p, utf8LengthInBytes); }
        public override readonly string ToString() { fixed (byte* p = bytes) return FixedStringHelper.ToManagedString(p, utf8LengthInBytes); }
        public static implicit operator FixedString128Bytes(string s) => new FixedString128Bytes(s);
        public static implicit operator FixedString128Bytes(FixedString64Bytes s)
        {
            var r = default(FixedString128Bytes);
            FixedStringHelper.CopyFromBytes(r.bytes, ref r.utf8LengthInBytes, UTF8MaxLengthInBytes, s.bytes, s.utf8LengthInBytes);
            return r;
        }
        public static bool operator ==(FixedString128Bytes a, FixedString128Bytes b) => a.Equals(b);
        public static bool operator !=(FixedString128Bytes a, FixedString128Bytes b) => !a.Equals(b);
    }

    [StructLayout(LayoutKind.Sequential, Size = 512)]
    public unsafe struct FixedString512Bytes : IEquatable<FixedString512Bytes>, IComparable<FixedString512Bytes>, IEquatable<string>
    {
        public const int UTF8MaxLengthInBytes = 509;
        internal ushort utf8LengthInBytes;
        internal fixed byte bytes[510];

        public FixedString512Bytes(string source) : this()
        {
            if (source != null) CopyFromTruncated(source);
        }

        public readonly int Length => utf8LengthInBytes;
        public readonly int Capacity => UTF8MaxLengthInBytes;
        public readonly bool IsEmpty => utf8LengthInBytes == 0;
        public readonly byte this[int index] { get { fixed (byte* p = bytes) return p[index]; } }
        public readonly byte* GetUnsafePtr() => (byte*)Unsafe.AsPointer(ref Unsafe.AsRef(in bytes[0]));
        public void Clear() { utf8LengthInBytes = 0; bytes[0] = 0; }
        public CopyError CopyFromTruncated(string source) { fixed (byte* p = bytes) return FixedStringHelper.CopyFromString(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, source.AsSpan()); }
        public void Append(string value) { if (value != null) fixed (byte* p = bytes) FixedStringHelper.AppendString(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, value.AsSpan()); }
        public void Append(int value) { fixed (byte* p = bytes) FixedStringHelper.AppendInt(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, value); }
        public void Append(char value) { fixed (byte* p = bytes) FixedStringHelper.AppendString(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, MemoryMarshal.CreateReadOnlySpan(ref value, 1)); }
        public void Append(byte value) { fixed (byte* p = bytes) FixedStringHelper.AppendBytes(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, &value, 1); }
        public void Append(in FixedString128Bytes value) { fixed (byte* p = bytes) fixed (byte* s = value.bytes) FixedStringHelper.AppendBytes(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, s, value.utf8LengthInBytes); }
        public void Append(in FixedString512Bytes value) { fixed (byte* p = bytes) fixed (byte* s = value.bytes) FixedStringHelper.AppendBytes(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, s, value.utf8LengthInBytes); }
        public readonly bool Equals(FixedString512Bytes other) { fixed (byte* p = bytes) return FixedStringHelper.EqualBytes(p, utf8LengthInBytes, other.bytes, other.utf8LengthInBytes); }
        public readonly bool Equals(string? other) => other != null && ToString() == other;
        public readonly int CompareTo(FixedString512Bytes other) { fixed (byte* p = bytes) return FixedStringHelper.CompareBytes(p, utf8LengthInBytes, other.bytes, other.utf8LengthInBytes); }
        public override readonly bool Equals(object? obj) => obj is FixedString512Bytes o ? Equals(o) : obj is string s && Equals(s);
        public override readonly int GetHashCode() { fixed (byte* p = bytes) return FixedStringHelper.HashBytes(p, utf8LengthInBytes); }
        public override readonly string ToString() { fixed (byte* p = bytes) return FixedStringHelper.ToManagedString(p, utf8LengthInBytes); }
        public static implicit operator FixedString512Bytes(string s) => new FixedString512Bytes(s);
        public static bool operator ==(FixedString512Bytes a, FixedString512Bytes b) => a.Equals(b);
        public static bool operator !=(FixedString512Bytes a, FixedString512Bytes b) => !a.Equals(b);
    }

    [StructLayout(LayoutKind.Sequential, Size = 4096)]
    public unsafe struct FixedString4096Bytes : IEquatable<FixedString4096Bytes>, IComparable<FixedString4096Bytes>, IEquatable<string>
    {
        public const int UTF8MaxLengthInBytes = 4093;
        internal ushort utf8LengthInBytes;
        internal fixed byte bytes[4094];

        public FixedString4096Bytes(string source) : this()
        {
            if (source != null) CopyFromTruncated(source);
        }

        public readonly int Length => utf8LengthInBytes;
        public readonly int Capacity => UTF8MaxLengthInBytes;
        public readonly bool IsEmpty => utf8LengthInBytes == 0;
        public readonly byte this[int index] { get { fixed (byte* p = bytes) return p[index]; } }
        public readonly byte* GetUnsafePtr() => (byte*)Unsafe.AsPointer(ref Unsafe.AsRef(in bytes[0]));
        public void Clear() { utf8LengthInBytes = 0; bytes[0] = 0; }
        public CopyError CopyFromTruncated(string source) { fixed (byte* p = bytes) return FixedStringHelper.CopyFromString(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, source.AsSpan()); }
        public void Append(string value) { if (value != null) fixed (byte* p = bytes) FixedStringHelper.AppendString(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, value.AsSpan()); }
        public void Append(int value) { fixed (byte* p = bytes) FixedStringHelper.AppendInt(p, ref utf8LengthInBytes, UTF8MaxLengthInBytes, value); }
        public readonly bool Equals(FixedString4096Bytes other) { fixed (byte* p = bytes) return FixedStringHelper.EqualBytes(p, utf8LengthInBytes, other.bytes, other.utf8LengthInBytes); }
        public readonly bool Equals(string? other) => other != null && ToString() == other;
        public readonly int CompareTo(FixedString4096Bytes other) { fixed (byte* p = bytes) return FixedStringHelper.CompareBytes(p, utf8LengthInBytes, other.bytes, other.utf8LengthInBytes); }
        public override readonly bool Equals(object? obj) => obj is FixedString4096Bytes o ? Equals(o) : obj is string s && Equals(s);
        public override readonly int GetHashCode() { fixed (byte* p = bytes) return FixedStringHelper.HashBytes(p, utf8LengthInBytes); }
        public override readonly string ToString() { fixed (byte* p = bytes) return FixedStringHelper.ToManagedString(p, utf8LengthInBytes); }
        public static implicit operator FixedString4096Bytes(string s) => new FixedString4096Bytes(s);
        public static bool operator ==(FixedString4096Bytes a, FixedString4096Bytes b) => a.Equals(b);
        public static bool operator !=(FixedString4096Bytes a, FixedString4096Bytes b) => !a.Equals(b);
    }

    internal static unsafe class FixedListHelper
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int PaddingBytes<T>() where T : unmanaged
        {
            int tz = System.Numerics.BitOperations.TrailingZeroCount((uint)sizeof(T));
            int pad = (1 << tz) - 2;
            if (pad < 0) return 0;
            return pad > 6 ? 6 : pad;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int StorageBytes<T>(int totalSize) where T : unmanaged
            => totalSize - 2 - PaddingBytes<T>();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static int CalcCapacity<T>(int totalSize) where T : unmanaged
            => StorageBytes<T>(totalSize) / sizeof(T);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Add<T>(byte* buf, int totalSize, ref ushort length, in T item) where T : unmanaged
        {
            int cap = CalcCapacity<T>(totalSize);
            if (length >= cap) throw new IndexOutOfRangeException("FixedList capacity exceeded.");
            ((T*)(buf + PaddingBytes<T>()))[length++] = item;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void RemoveAt<T>(byte* buf, ref ushort length, int index) where T : unmanaged
        {
            if ((uint)index >= length) throw new ArgumentOutOfRangeException(nameof(index));
            T* p = (T*)(buf + PaddingBytes<T>());
            int tail = length - index - 1;
            if (tail > 0) UnsafeUtility.MemMove(p + index, p + index + 1, (long)tail * sizeof(T));
            length--;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void RemoveAtSwapBack<T>(byte* buf, ref ushort length, int index) where T : unmanaged
        {
            if ((uint)index >= length) throw new ArgumentOutOfRangeException(nameof(index));
            T* p = (T*)(buf + PaddingBytes<T>());
            int last = --length;
            if (index < last) p[index] = p[last];
        }

        public static int IndexOf<T>(byte* buf, int length, in T item) where T : unmanaged
        {
            T* p = (T*)(buf + PaddingBytes<T>());
            var cmp = EqualityComparer<T>.Default;
            for (int i = 0; i < length; i++)
                if (cmp.Equals(p[i], item)) return i;
            return -1;
        }
    }

    public struct FixedListEnumerator<T> : IEnumerator<T> where T : unmanaged
    {
        private unsafe readonly T* _ptr;
        private readonly int _length;
        private int _index;

        internal unsafe FixedListEnumerator(T* ptr, int length)
        {
            _ptr = ptr;
            _length = length;
            _index = -1;
        }

        public bool MoveNext() => ++_index < _length;
        public void Reset() => _index = -1;
        public unsafe readonly T Current => _ptr[_index];
        readonly object IEnumerator.Current => Current;
        public void Dispose() { }
    }

    [StructLayout(LayoutKind.Explicit, Size = 32)]
    internal unsafe struct FixedBytes32Align8
    {
        [FieldOffset(0)] public ulong Align;
        [FieldOffset(0)] public ushort Length;
        [FieldOffset(2)] public fixed byte Buffer[30];
    }

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    internal unsafe struct FixedBytes64Align8
    {
        [FieldOffset(0)] public ulong Align;
        [FieldOffset(0)] public ushort Length;
        [FieldOffset(2)] public fixed byte Buffer[62];
    }

    [StructLayout(LayoutKind.Explicit, Size = 128)]
    internal unsafe struct FixedBytes128Align8
    {
        [FieldOffset(0)] public ulong Align;
        [FieldOffset(0)] public ushort Length;
        [FieldOffset(2)] public fixed byte Buffer[126];
    }

    [StructLayout(LayoutKind.Explicit, Size = 512)]
    internal unsafe struct FixedBytes512Align8
    {
        [FieldOffset(0)] public ulong Align;
        [FieldOffset(0)] public ushort Length;
        [FieldOffset(2)] public fixed byte Buffer[510];
    }

    [StructLayout(LayoutKind.Explicit, Size = 4096)]
    internal unsafe struct FixedBytes4096Align8
    {
        [FieldOffset(0)] public ulong Align;
        [FieldOffset(0)] public ushort Length;
        [FieldOffset(2)] public fixed byte Buffer[4094];
    }

    [StructLayout(LayoutKind.Sequential, Size = 32)]
    public unsafe struct FixedList32Bytes<T> : IEnumerable<T>, INativeList<T> where T : unmanaged
    {
        private const int TotalBytes = 32;
        internal FixedBytes32Align8 _data;

        public int Length { readonly get => _data.Length; set => _data.Length = (ushort)value; }
        public int Capacity { readonly get => FixedListHelper.CalcCapacity<T>(TotalBytes); set { } }
        public readonly bool IsEmpty => _data.Length == 0;
        public readonly T this[int index] { get { fixed (byte* p = _data.Buffer) return ((T*)(p + FixedListHelper.PaddingBytes<T>()))[index]; } set { fixed (byte* p = _data.Buffer) ((T*)(p + FixedListHelper.PaddingBytes<T>()))[index] = value; } }
        public ref T ElementAt(int index) { fixed (byte* p = _data.Buffer) return ref ((T*)(p + FixedListHelper.PaddingBytes<T>()))[index]; }
        public void Add(in T item) { fixed (byte* p = _data.Buffer) FixedListHelper.Add(p, TotalBytes, ref _data.Length, in item); }
        public void AddNoResize(in T item) { fixed (byte* p = _data.Buffer) FixedListHelper.Add(p, TotalBytes, ref _data.Length, in item); }
        public void RemoveAt(int index) { fixed (byte* p = _data.Buffer) FixedListHelper.RemoveAt<T>(p, ref _data.Length, index); }
        public void RemoveAtSwapBack(int index) { fixed (byte* p = _data.Buffer) FixedListHelper.RemoveAtSwapBack<T>(p, ref _data.Length, index); }
        public void Clear() => _data.Length = 0;
        public readonly int IndexOf(T item) { fixed (byte* p = _data.Buffer) return FixedListHelper.IndexOf(p, _data.Length, in item); }
        public readonly bool Contains(T item) => IndexOf(item) >= 0;
        public readonly FixedListEnumerator<T> GetEnumerator() { fixed (byte* p = _data.Buffer) return new FixedListEnumerator<T>((T*)(p + FixedListHelper.PaddingBytes<T>()), _data.Length); }
        readonly IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        readonly IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [StructLayout(LayoutKind.Sequential, Size = 64)]
    public unsafe struct FixedList64Bytes<T> : IEnumerable<T>, INativeList<T> where T : unmanaged
    {
        private const int TotalBytes = 64;
        internal FixedBytes64Align8 _data;

        public int Length { readonly get => _data.Length; set => _data.Length = (ushort)value; }
        public int Capacity { readonly get => FixedListHelper.CalcCapacity<T>(TotalBytes); set { } }
        public readonly bool IsEmpty => _data.Length == 0;
        public readonly T this[int index] { get { fixed (byte* p = _data.Buffer) return ((T*)(p + FixedListHelper.PaddingBytes<T>()))[index]; } set { fixed (byte* p = _data.Buffer) ((T*)(p + FixedListHelper.PaddingBytes<T>()))[index] = value; } }
        public ref T ElementAt(int index) { fixed (byte* p = _data.Buffer) return ref ((T*)(p + FixedListHelper.PaddingBytes<T>()))[index]; }
        public void Add(in T item) { fixed (byte* p = _data.Buffer) FixedListHelper.Add(p, TotalBytes, ref _data.Length, in item); }
        public void AddNoResize(in T item) { fixed (byte* p = _data.Buffer) FixedListHelper.Add(p, TotalBytes, ref _data.Length, in item); }
        public void RemoveAt(int index) { fixed (byte* p = _data.Buffer) FixedListHelper.RemoveAt<T>(p, ref _data.Length, index); }
        public void RemoveAtSwapBack(int index) { fixed (byte* p = _data.Buffer) FixedListHelper.RemoveAtSwapBack<T>(p, ref _data.Length, index); }
        public void Clear() => _data.Length = 0;
        public readonly int IndexOf(T item) { fixed (byte* p = _data.Buffer) return FixedListHelper.IndexOf(p, _data.Length, in item); }
        public readonly bool Contains(T item) => IndexOf(item) >= 0;
        public readonly FixedListEnumerator<T> GetEnumerator() { fixed (byte* p = _data.Buffer) return new FixedListEnumerator<T>((T*)(p + FixedListHelper.PaddingBytes<T>()), _data.Length); }
        readonly IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        readonly IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [StructLayout(LayoutKind.Sequential, Size = 128)]
    public unsafe struct FixedList128Bytes<T> : IEnumerable<T>, INativeList<T> where T : unmanaged
    {
        private const int TotalBytes = 128;
        internal FixedBytes128Align8 _data;

        public int Length { readonly get => _data.Length; set => _data.Length = (ushort)value; }
        public int Capacity { readonly get => FixedListHelper.CalcCapacity<T>(TotalBytes); set { } }
        public readonly bool IsEmpty => _data.Length == 0;
        public readonly T this[int index] { get { fixed (byte* p = _data.Buffer) return ((T*)(p + FixedListHelper.PaddingBytes<T>()))[index]; } set { fixed (byte* p = _data.Buffer) ((T*)(p + FixedListHelper.PaddingBytes<T>()))[index] = value; } }
        public ref T ElementAt(int index) { fixed (byte* p = _data.Buffer) return ref ((T*)(p + FixedListHelper.PaddingBytes<T>()))[index]; }
        public void Add(in T item) { fixed (byte* p = _data.Buffer) FixedListHelper.Add(p, TotalBytes, ref _data.Length, in item); }
        public void AddNoResize(in T item) { fixed (byte* p = _data.Buffer) FixedListHelper.Add(p, TotalBytes, ref _data.Length, in item); }
        public void RemoveAt(int index) { fixed (byte* p = _data.Buffer) FixedListHelper.RemoveAt<T>(p, ref _data.Length, index); }
        public void RemoveAtSwapBack(int index) { fixed (byte* p = _data.Buffer) FixedListHelper.RemoveAtSwapBack<T>(p, ref _data.Length, index); }
        public void Clear() => _data.Length = 0;
        public readonly int IndexOf(T item) { fixed (byte* p = _data.Buffer) return FixedListHelper.IndexOf(p, _data.Length, in item); }
        public readonly bool Contains(T item) => IndexOf(item) >= 0;
        public readonly FixedListEnumerator<T> GetEnumerator() { fixed (byte* p = _data.Buffer) return new FixedListEnumerator<T>((T*)(p + FixedListHelper.PaddingBytes<T>()), _data.Length); }
        readonly IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        readonly IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [StructLayout(LayoutKind.Sequential, Size = 512)]
    public unsafe struct FixedList512Bytes<T> : IEnumerable<T>, INativeList<T> where T : unmanaged
    {
        private const int TotalBytes = 512;
        internal FixedBytes512Align8 _data;

        public int Length { readonly get => _data.Length; set => _data.Length = (ushort)value; }
        public int Capacity { readonly get => FixedListHelper.CalcCapacity<T>(TotalBytes); set { } }
        public readonly bool IsEmpty => _data.Length == 0;
        public readonly T this[int index] { get { fixed (byte* p = _data.Buffer) return ((T*)(p + FixedListHelper.PaddingBytes<T>()))[index]; } set { fixed (byte* p = _data.Buffer) ((T*)(p + FixedListHelper.PaddingBytes<T>()))[index] = value; } }
        public ref T ElementAt(int index) { fixed (byte* p = _data.Buffer) return ref ((T*)(p + FixedListHelper.PaddingBytes<T>()))[index]; }
        public void Add(in T item) { fixed (byte* p = _data.Buffer) FixedListHelper.Add(p, TotalBytes, ref _data.Length, in item); }
        public void AddNoResize(in T item) { fixed (byte* p = _data.Buffer) FixedListHelper.Add(p, TotalBytes, ref _data.Length, in item); }
        public void RemoveAt(int index) { fixed (byte* p = _data.Buffer) FixedListHelper.RemoveAt<T>(p, ref _data.Length, index); }
        public void RemoveAtSwapBack(int index) { fixed (byte* p = _data.Buffer) FixedListHelper.RemoveAtSwapBack<T>(p, ref _data.Length, index); }
        public void Clear() => _data.Length = 0;
        public readonly int IndexOf(T item) { fixed (byte* p = _data.Buffer) return FixedListHelper.IndexOf(p, _data.Length, in item); }
        public readonly bool Contains(T item) => IndexOf(item) >= 0;
        public readonly FixedListEnumerator<T> GetEnumerator() { fixed (byte* p = _data.Buffer) return new FixedListEnumerator<T>((T*)(p + FixedListHelper.PaddingBytes<T>()), _data.Length); }
        readonly IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        readonly IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    [StructLayout(LayoutKind.Sequential, Size = 4096)]
    public unsafe struct FixedList4096Bytes<T> : IEnumerable<T>, INativeList<T> where T : unmanaged
    {
        private const int TotalBytes = 4096;
        internal FixedBytes4096Align8 _data;

        public int Length { readonly get => _data.Length; set => _data.Length = (ushort)value; }
        public int Capacity { readonly get => FixedListHelper.CalcCapacity<T>(TotalBytes); set { } }
        public readonly bool IsEmpty => _data.Length == 0;
        public readonly T this[int index] { get { fixed (byte* p = _data.Buffer) return ((T*)(p + FixedListHelper.PaddingBytes<T>()))[index]; } set { fixed (byte* p = _data.Buffer) ((T*)(p + FixedListHelper.PaddingBytes<T>()))[index] = value; } }
        public ref T ElementAt(int index) { fixed (byte* p = _data.Buffer) return ref ((T*)(p + FixedListHelper.PaddingBytes<T>()))[index]; }
        public void Add(in T item) { fixed (byte* p = _data.Buffer) FixedListHelper.Add(p, TotalBytes, ref _data.Length, in item); }
        public void AddNoResize(in T item) { fixed (byte* p = _data.Buffer) FixedListHelper.Add(p, TotalBytes, ref _data.Length, in item); }
        public void RemoveAt(int index) { fixed (byte* p = _data.Buffer) FixedListHelper.RemoveAt<T>(p, ref _data.Length, index); }
        public void RemoveAtSwapBack(int index) { fixed (byte* p = _data.Buffer) FixedListHelper.RemoveAtSwapBack<T>(p, ref _data.Length, index); }
        public void Clear() => _data.Length = 0;
        public readonly int IndexOf(T item) { fixed (byte* p = _data.Buffer) return FixedListHelper.IndexOf(p, _data.Length, in item); }
        public readonly bool Contains(T item) => IndexOf(item) >= 0;
        public readonly FixedListEnumerator<T> GetEnumerator() { fixed (byte* p = _data.Buffer) return new FixedListEnumerator<T>((T*)(p + FixedListHelper.PaddingBytes<T>()), _data.Length); }
        readonly IEnumerator<T> IEnumerable<T>.GetEnumerator() => GetEnumerator();
        readonly IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
