using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Core.Memory;

internal static unsafe class NativeStorage
{
    internal const int Alignment = 64;

    private struct Header
    {
        public nint Raw;
        public void* Previous;
        public nuint Bytes;
    }

    public static void* Allocate(nuint bytes, void* previous = null)
    {
        void* data = AllocateUninitialized(bytes, previous);
        Unsafe.InitBlockUnaligned(data, 0, checked((uint)bytes));
        return data;
    }

    private static void* AllocateUninitialized(nuint bytes, void* previous)
    {
        nuint total = bytes + (nuint)sizeof(Header) + Alignment;
        nint raw = Marshal.AllocHGlobal(checked((nint)total));
        nuint data = ((nuint)raw + (nuint)sizeof(Header) + Alignment - 1) & ~(nuint)(Alignment - 1);
        Header* header = (Header*)data - 1;
        header->Raw = raw;
        header->Previous = previous;
        header->Bytes = bytes;
        return (void*)data;
    }

    public static nuint Capacity(void* data) => data is null ? 0 : ((Header*)data - 1)->Bytes;

    public static void* Grow(void* data, nuint bytes)
    {
        void* next = AllocateUninitialized(bytes, data);
        nuint copy = Capacity(data);
        if (copy > bytes)
            copy = bytes;
        if (copy != 0)
            Buffer.MemoryCopy(data, next, bytes, copy);
        Unsafe.InitBlockUnaligned((byte*)next + copy, 0, checked((uint)(bytes - copy)));
        return next;
    }

    public static void Free(ref void* data)
    {
        void* current = data;
        data = null;
        while (current is not null)
        {
            Header* header = (Header*)current - 1;
            void* previous = header->Previous;
            Marshal.FreeHGlobal(header->Raw);
            current = previous;
        }
    }

    public static void ReleaseRetired(void* data)
    {
        if (data is null)
            return;
        Header* header = (Header*)data - 1;
        void* retired = header->Previous;
        header->Previous = null;
        Free(ref retired);
    }
}
