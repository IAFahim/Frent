using System;
using System.Runtime.CompilerServices;
using System.Threading;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Jobs;

namespace Unity.Entities
{
    public interface IJobEntity
    {
    }

    public interface IJobEntityChunkBeginEnd
    {
        bool OnChunkBegin(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask);
        void OnChunkEnd(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask, bool chunkWasExecuted);
    }

    [AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class WithAllAttribute : Attribute
    {
        public Type[] Types { get; }
        public WithAllAttribute(params Type[] types) => Types = types;
    }

    [AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class WithAnyAttribute : Attribute
    {
        public Type[] Types { get; }
        public WithAnyAttribute(params Type[] types) => Types = types;
    }

    [AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class WithNoneAttribute : Attribute
    {
        public Type[] Types { get; }
        public WithNoneAttribute(params Type[] types) => Types = types;
    }

    [AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class WithAbsentAttribute : Attribute
    {
        public Type[] Types { get; }
        public WithAbsentAttribute(params Type[] types) => Types = types;
    }

    [AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class WithDisabledAttribute : Attribute
    {
        public Type[] Types { get; }
        public WithDisabledAttribute(params Type[] types) => Types = types;
    }

    [AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class WithPresentAttribute : Attribute
    {
        public Type[] Types { get; }
        public WithPresentAttribute(params Type[] types) => Types = types;
    }

    [AttributeUsage(AttributeTargets.Struct, AllowMultiple = true)]
    public sealed class WithOptionsAttribute : Attribute
    {
        public EntityQueryOptions Options { get; }
        public WithOptionsAttribute(EntityQueryOptions options) => Options = options;
        public WithOptionsAttribute(params EntityQueryOptions[] options)
        {
            EntityQueryOptions combined = 0;
            for (int i = 0; i < options.Length; i++) combined |= options[i];
            Options = combined;
        }
    }

    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Parameter, AllowMultiple = true)]
    public sealed class WithChangeFilterAttribute : Attribute
    {
        public Type[] Types { get; }
        public WithChangeFilterAttribute(params Type[] types) => Types = types;
    }

    [AttributeUsage(AttributeTargets.Parameter)]
    public sealed class ChunkIndexInQueryAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Parameter)]
    public sealed class EntityIndexInChunkAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Parameter)]
    public sealed class EntityIndexInQueryAttribute : Attribute
    {
    }

    public static unsafe class InternalJobEntityRuntime
    {
        private static int s_nextSlot;

        public static int AllocateSlot() => Interlocked.Increment(ref s_nextSlot) - 1;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ref SystemState CurrentState()
        {
            SystemState* ptr = SystemStateContext.Current;
            if (ptr == null)
                throw new InvalidOperationException("IJobEntity overload without EntityQuery requires an active ISystem OnUpdate context.");
            return ref *ptr;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static EntityManager GetEntityManager(in EntityQuery query)
            => query.Runtime->ManagedWorld.EntityManager;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static EntityQuery GetOrCreateCachedQuery(ref SystemState state, int slot, in Frent.Native.QueryDesc desc)
            => state._runtime->GetOrCreateQuerySlot(slot, in desc);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static JobHandle CurrentDependency(ref SystemState state) => state.Dependency;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void SetDependency(ref SystemState state, JobHandle dep) => state.Dependency = dep;

        public static NativeArray<int> BuildBaseEntityIndices(EntityQuery query)
            => query.CalculateBaseEntityIndexArray(Allocator.TempJob);
    }
}
