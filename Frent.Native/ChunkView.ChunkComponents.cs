using System.Runtime.CompilerServices;

namespace Frent.Native
{
    public unsafe partial struct ChunkView
    {
        /// <summary>True when this chunk has the chunk component <paramref name="type"/>. Job-callable.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool HasChunkComponent(ComponentType type)
            => ChunkComponentOps.ValuePtr(_chunk, _archetype, type.TypeIndex) != null;

        /// <summary>Pointer to this chunk's value of the chunk component <paramref name="type"/>, or null when absent. Job-callable.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly T* GetChunkComponentPtr<T>(ComponentType type) where T : unmanaged
        {
            ChunkChecks.Validate<T>(type);
#if FRENT_SAFETY
            SafetyChecks.ChunkRead(_safetyAccess, type.TypeIndex);
#endif
            return (T*)ChunkComponentOps.ValuePtr(_chunk, _archetype, type.TypeIndex);
        }

        /// <summary>
        /// Reference to this chunk's value of the chunk component <paramref name="type"/> (a <see cref="ChunkComponentType{T}"/>
        /// value), shared by every entity in the chunk. Job-callable: with FRENT_NATIVE_CHECKS a missing type throws; without
        /// checks the result is undefined then. Does not bump the change version: call <see cref="MarkChanged"/> after writing
        /// through it, or use <see cref="SetChunkComponent{T}"/>.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly ref T GetChunkComponent<T>(ComponentType type) where T : unmanaged
        {
            ChunkChecks.Validate<T>(type);
#if FRENT_SAFETY
            SafetyChecks.ChunkRead(_safetyAccess, type.TypeIndex);
#endif
            T* p = (T*)ChunkComponentOps.ValuePtr(_chunk, _archetype, type.TypeIndex);
            Checks.Assert(p != null, "GetChunkComponent: the chunk lacks the chunk component.");
            return ref *p;
        }

        /// <summary>
        /// Writes this chunk's value of the chunk component <paramref name="type"/> and sets the chunk's change version for it
        /// to the world's current global version. Job-callable. With FRENT_NATIVE_CHECKS a missing type throws; without checks
        /// nothing is written then.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly void SetChunkComponent<T>(ComponentType type, in T value) where T : unmanaged
        {
            ChunkChecks.Validate<T>(type);
#if FRENT_SAFETY
            SafetyChecks.ChunkWrite(_safetyAccess, type.TypeIndex);
#endif
            T copy = value;
            bool written = ChunkComponentOps.Write(_chunk, _archetype, type.TypeIndex, &copy, _archetype->World->GlobalVersion);
            Checks.Assert(written, "SetChunkComponent: the chunk lacks the chunk component.");
        }
    }
}
