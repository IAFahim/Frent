using System;

namespace Frent.Native
{
    public unsafe struct NativeAllocator
    {
        public delegate* unmanaged[Cdecl]<nuint, nuint, void*> Allocate;
        public delegate* unmanaged[Cdecl]<void*, nuint, nuint, void> Free;
        public bool IsValid => Allocate != null && Free != null;
    }

    public unsafe partial struct NativeQuery
    {
        public readonly int UpdateChunkCache() => throw new NotImplementedException();
        public readonly int CachedChunkCount => throw new NotImplementedException();
        public readonly ChunkView GetChunk(int chunkIndexInQuery) => throw new NotImplementedException();
    }
}
