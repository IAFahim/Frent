using System.Runtime.CompilerServices;

namespace Frent.Native
{
    public unsafe partial struct ChunkView
    {
        /// <summary>
        /// The value index of the shared component <paramref name="type"/> for every entity of this chunk (all rows of a chunk
        /// share it; 0 = default), or -1 when the chunk lacks it. Job-callable (no locks).
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly int GetSharedComponentIndex(ComponentType type)
        {
            int col = SharedOps.SharedColumnOf(_archetype, type.TypeIndex);
            return col < 0 ? -1 : _archetype->SharedValues[col];
        }

        /// <summary>The value index of the shared component <typeparamref name="T"/> in this chunk, or -1 when absent. Job-callable (.NET: reads <see cref="SharedComponentType{T}"/>).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly int GetSharedComponentIndex<T>() where T : unmanaged
            => GetSharedComponentIndex(SharedComponentType<T>.Value);

        /// <summary>
        /// The value of the shared component <paramref name="type"/> (a <see cref="SharedComponentType{T}"/> value) for every
        /// entity of this chunk, read from the world's value store without locks. Job-callable: with FRENT_NATIVE_CHECKS a
        /// missing type throws; without checks the result is default then.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly T GetSharedComponent<T>(ComponentType type) where T : unmanaged
        {
            Checks.Assert(type.IsShared && (type.ElementSize == sizeof(T) || type.ElementSize == 0), "ComponentType is not a shared component of T.");
            int idx = GetSharedComponentIndex(type);
            Checks.Assert(idx >= 0, "GetSharedComponent: the chunk lacks the shared component.");
            T* p = idx < 0 ? null : (T*)SharedOps.ValuePtr(_archetype->World, type.TypeIndex, idx);
            return p == null ? default : *p;
        }

        /// <summary>
        /// The value of the shared component <typeparamref name="T"/> in this chunk (see <see cref="GetSharedComponent{T}(ComponentType)"/>).
        /// .NET: reads <see cref="SharedComponentType{T}"/>; under Burst pass the type captured on the main thread instead.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly T GetSharedComponent<T>() where T : unmanaged
            => GetSharedComponent<T>(SharedComponentType<T>.Value);

        /// <summary>True when this chunk has the shared component <paramref name="type"/>. Job-callable.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public readonly bool HasSharedComponent(ComponentType type) => SharedOps.SharedColumnOf(_archetype, type.TypeIndex) >= 0;
    }
}
