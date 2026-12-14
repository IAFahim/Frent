using System;

// Public core members the glue uses that DESIGN.md's API list does not name (or names only in prose). Each one exists in
// Frent.Native on branch unmanaged-core as of 2026-12-14; REQUIRED_CORE_API.md says why the glue needs it.
namespace Frent.Native
{
    public unsafe struct NativeAllocator
    {
        public delegate* unmanaged[Cdecl]<nuint, nuint, void*> Allocate;
        public delegate* unmanaged[Cdecl]<void*, nuint, nuint, void> Free;
        public bool IsValid => throw new NotImplementedException();
        public static NativeAllocator Default => throw new NotImplementedException();
        public static long DefaultLiveBlocks => throw new NotImplementedException();
        public static long DefaultLiveBytes => throw new NotImplementedException();
    }

    public unsafe partial struct NativeWorld
    {
        // A3
        public static NativeWorld Create(int initialEntityCapacity, NativeAllocator allocator) => throw new NotImplementedException();
        public readonly NativeAllocator Allocator => throw new NotImplementedException();

        // E1: world identity for the safety registry (archetype 0 of a world never moves while the world lives)
        public readonly Archetype EmptyArchetype => throw new NotImplementedException();

        // E2: the structure fingerprint read by the best-effort structural-change check
        public readonly int ArchetypeCount => throw new NotImplementedException();
        public readonly int TotalChunkCount => throw new NotImplementedException();
        public readonly int FreeChunkCount => throw new NotImplementedException();

        public readonly bool HasComponent(Entity entity, ComponentType type) => throw new NotImplementedException();
        public readonly void* GetComponentPtr(Entity entity, ComponentType type) => throw new NotImplementedException();
        public readonly ComponentLookup<T> GetComponentLookup<T>(ComponentType type, bool readOnly = false) where T : unmanaged => throw new NotImplementedException();
    }
}
