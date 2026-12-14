using System.Runtime.CompilerServices;

namespace Frent.Native
{
    // Shared components in a command buffer. At playback (main thread) the value is interned and the entity's group walks
    // the archetype graph to the value's archetype, so several commands for one entity still move it once. The explicit-type
    // members work too: AddComponent<T>(e, sharedType, value), SetComponent<T>(e, sharedType, value), AddComponent(e,
    // sharedType) (default value) and RemoveComponent(e, sharedType). The overloads below read SharedComponentType<T>.
    public unsafe partial struct EntityCommandBuffer
    {
        /// <summary>Records adding the shared component <typeparamref name="T"/> with <paramref name="value"/> (sets it when present). Main thread.</summary>
        public readonly void AddSharedComponent<T>(Entity e, T value) where T : unmanaged
            => EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpAdd, e, SharedComponentType<T>.Value, &value);

        /// <summary>Records adding the shared component <typeparamref name="T"/> at its default value (no-op when present). Main thread.</summary>
        public readonly void AddSharedComponent<T>(Entity e) where T : unmanaged
            => EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpAddZero, e, SharedComponentType<T>.Value, null);

        /// <summary>Records setting the shared component <typeparamref name="T"/>; throws at playback when the entity lacks it. Main thread.</summary>
        public readonly void SetSharedComponent<T>(Entity e, T value) where T : unmanaged
            => EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpSet, e, SharedComponentType<T>.Value, &value);

        /// <summary>Records removing the shared component <typeparamref name="T"/>. Main thread.</summary>
        public readonly void RemoveSharedComponent<T>(Entity e) where T : unmanaged
            => EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpRemove, e, SharedComponentType<T>.Value, null);

        public readonly partial struct ParallelWriter
        {
            /// <summary>Records adding the shared component <typeparamref name="T"/> with a value (.NET only: reads <see cref="SharedComponentType{T}"/>).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void AddSharedComponent<T>(int sortKey, Entity e, T value) where T : unmanaged
                => EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpAdd, e, SharedComponentType<T>.Value, &value);

            /// <summary>Records adding the shared component <typeparamref name="T"/> at its default value (.NET only).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void AddSharedComponent<T>(int sortKey, Entity e) where T : unmanaged
                => EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpAddZero, e, SharedComponentType<T>.Value, null);

            /// <summary>Records setting the shared component <typeparamref name="T"/> (.NET only).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void SetSharedComponent<T>(int sortKey, Entity e, T value) where T : unmanaged
                => EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpSet, e, SharedComponentType<T>.Value, &value);

            /// <summary>Records removing the shared component <typeparamref name="T"/> (.NET only).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void RemoveSharedComponent<T>(int sortKey, Entity e) where T : unmanaged
                => EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpRemove, e, SharedComponentType<T>.Value, null);
        }
    }
}
