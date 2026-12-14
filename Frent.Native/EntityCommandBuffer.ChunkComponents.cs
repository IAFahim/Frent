using System.Runtime.CompilerServices;

namespace Frent.Native
{
    // Chunk components in a command buffer. The explicit-type commands work through the regular members:
    // AddComponent<T>(e, chunkType, value) moves the entity and then writes the value to the chunk it ends up in,
    // AddComponent(e, chunkType) moves it and keeps that chunk's value, SetComponent<T>(e, chunkType, value) writes the
    // entity's (final) chunk value, RemoveComponent(e, chunkType) is structural. The overloads below read
    // ChunkComponentType<T> and are main thread / .NET only.
    public unsafe partial struct EntityCommandBuffer
    {
        /// <summary>Records adding the chunk component <typeparamref name="T"/>; the entity sees the value of the chunk it lands in. Main thread.</summary>
        public readonly void AddChunkComponent<T>(Entity e) where T : unmanaged
            => EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpAddZero, e, ChunkComponentType<T>.Value, null);

        /// <summary>Records adding the chunk component <typeparamref name="T"/> and writing <paramref name="value"/> to the entity's final chunk. Main thread.</summary>
        public readonly void AddChunkComponent<T>(Entity e, in T value) where T : unmanaged
        {
            T copy = value;
            EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpAdd, e, ChunkComponentType<T>.Value, &copy);
        }

        /// <summary>Records writing <paramref name="value"/> to the entity's (final) chunk; throws at playback when it lacks <typeparamref name="T"/>. Main thread.</summary>
        public readonly void SetChunkComponent<T>(Entity e, in T value) where T : unmanaged
        {
            T copy = value;
            EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpSet, e, ChunkComponentType<T>.Value, &copy);
        }

        /// <summary>Records removing the chunk component <typeparamref name="T"/>. Main thread.</summary>
        public readonly void RemoveChunkComponent<T>(Entity e) where T : unmanaged
            => EcbOps.WriteTyped(_data, 0, 0, EcbOps.OpRemove, e, ChunkComponentType<T>.Value, null);

        public readonly partial struct ParallelWriter
        {
            /// <summary>Records adding the chunk component <typeparamref name="T"/> (.NET only: reads <see cref="ChunkComponentType{T}"/>).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void AddChunkComponent<T>(int sortKey, Entity e) where T : unmanaged
                => EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpAddZero, e, ChunkComponentType<T>.Value, null);

            /// <summary>Records adding the chunk component <typeparamref name="T"/> with a value for the entity's final chunk (.NET only).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void AddChunkComponent<T>(int sortKey, Entity e, in T value) where T : unmanaged
            {
                T copy = value;
                EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpAdd, e, ChunkComponentType<T>.Value, &copy);
            }

            /// <summary>Records writing the entity's (final) chunk value of <typeparamref name="T"/> (.NET only).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void SetChunkComponent<T>(int sortKey, Entity e, in T value) where T : unmanaged
            {
                T copy = value;
                EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpSet, e, ChunkComponentType<T>.Value, &copy);
            }

            /// <summary>Records removing the chunk component <typeparamref name="T"/> (.NET only).</summary>
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void RemoveChunkComponent<T>(int sortKey, Entity e) where T : unmanaged
                => EcbOps.WriteTyped(_data, Slot(sortKey), sortKey, EcbOps.OpRemove, e, ChunkComponentType<T>.Value, null);
        }
    }
}
