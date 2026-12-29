#if FRENT_BURST
global using BurstDiscard = Unity.Burst.BurstDiscardAttribute;
#else
global using BurstDiscard = Frent.Native.ManagedOnlyAttribute;
#endif
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Frent.Native
{
    /// <summary>
    /// The little state that belongs to the process and not to a world. Burst code cannot read C# statics, so the build for
    /// Unity (<c>FRENT_BURST</c>, see Frent.Unity/build-plugins.sh) keeps it in a Burst <c>SharedStatic</c>. Every other build
    /// uses plain statics.
    /// </summary>
    internal unsafe struct SharedState
    {
        /// <summary>
        /// Counts how often this code was loaded into the process. Shared statics may outlive a code reload in the Editor;
        /// a type looked up by Burst code before one carries an older number and does not count.
        /// </summary>
        public int Epoch;

        /// <summary>Every registered component type, by type index.</summary>
        public ComponentType* Types;
        public int TypeCapacity;
        public int TypeCount;

        /// <summary>The host's completion for callers without a managed runtime (<see cref="HostJobSystem.SetNativeComplete"/>).</summary>
        public delegate* unmanaged[Cdecl]<NativeWorld*, ComponentAccess*, void> HostComplete;

        /// <summary>Completes jobs on .NET threads for such callers. Returns 0, or 1 when one of the jobs threw.</summary>
        public delegate* unmanaged[Cdecl]<void*, ComponentAccess*, int> CompleteOwn;

        /// <summary><see cref="EntityReferences.CopyOffsets"/> for such callers.</summary>
        public delegate* unmanaged[Cdecl]<int, int*, int> EntityOffsets;

        /// <summary><see cref="TypeRegistry.CopyFieldMask"/> for such callers: type index, value size, output; returns 0 or 1.</summary>
        public delegate* unmanaged[Cdecl]<int, int, byte*, int> FieldMask;

        /// <summary><see cref="EntityReferences.Version"/>.</summary>
        public int EntityRefsVersion;

#if FRENT_BURST
        private struct Key { }
        private static readonly Unity.Burst.SharedStatic<SharedState> s_data = Unity.Burst.SharedStatic<SharedState>.GetOrCreate<Key>();
        public static ref SharedState Data => ref s_data.Data;
#else
        private static SharedState s_data;
        public static ref SharedState Data => ref s_data;
#endif

        /// <summary>Managed code, once per load, before anything else touches the state.</summary>
        public static int StartEpoch()
        {
            ref SharedState s = ref Data;
            int epoch = s.Epoch + 1;
            s = default; // the table of an earlier load is left alone: code of that load may still read it
            s.Epoch = epoch == 0 ? 1 : epoch;
#if FRENT_BURST
            s.CompleteOwn = ManagedCalls.CompleteOwn();
            s.EntityOffsets = ManagedCalls.EntityOffsets();
            s.FieldMask = ManagedCalls.FieldMask();
#endif
            return s.Epoch;
        }

        /// <summary>Adds a registered type. The caller holds the registry's lock; readers take none.</summary>
        public static void AddType(ComponentType type)
        {
            ref SharedState s = ref Data;
            int index = type.TypeIndex;
            if (index >= s.TypeCapacity)
            {
                int capacity = Math.Max(256, s.TypeCapacity * 2);
                var table = (ComponentType*)Marshal.AllocHGlobal((IntPtr)((long)capacity * sizeof(ComponentType)));
                Mem.Clear(table, (long)capacity * sizeof(ComponentType));
                if (s.Types != null) Mem.Copy(table, s.Types, (long)s.TypeCapacity * sizeof(ComponentType));
                // the old table stays: another thread may be reading it (all of them together are smaller than the new one)
                fixed (ComponentType** types = &s.Types) Volatile.Write(ref *(IntPtr*)types, (IntPtr)table);
                s.TypeCapacity = capacity;
            }
            s.Types[index] = type;
            Volatile.Write(ref s.TypeCount, index);
        }

        /// <summary>The type with this index (invalid for an unknown one). Any code, on any thread.</summary>
        public static ComponentType GetType(int index)
        {
            ref SharedState s = ref Data;
            return index > 0 && index <= Volatile.Read(ref s.TypeCount) ? s.Types[index] : default;
        }

        /// <summary>Completes the world's jobs on .NET threads for Burst code, which cannot wait for them itself.</summary>
        public static void CompleteOwnJobs(void* world, in ComponentAccess access)
        {
            int failed;
            fixed (ComponentAccess* a = &access) failed = Data.CompleteOwn(world, a);
            if (failed != 0) throw new InvalidOperationException("Frent: a job on .NET threads threw. Complete it in managed code to see its exception.");
        }
    }

#if FRENT_BURST
    /// <summary>A <see cref="ComponentType"/> that Burst code can look up by its C# type.</summary>
    internal struct TypeSlot
    {
        public ComponentType Type;
        public int Epoch;
    }

    internal static class TypeSlots<TKey>
    {
        private struct Key { }
        private static readonly Unity.Burst.SharedStatic<TypeSlot> s_slot = Unity.Burst.SharedStatic<TypeSlot>.GetOrCreate<Key>();

        public static bool TryGet(out ComponentType type)
        {
            StartRegistry();
            ref TypeSlot slot = ref s_slot.Data;
            type = slot.Type;
            int epoch = Volatile.Read(ref SharedState.Data.Epoch);
            return epoch != 0 && Volatile.Read(ref slot.Epoch) == epoch;
        }

        /// <summary>Managed code: the first read after a code reload must not take a slot of the code before it.</summary>
        [BurstDiscard]
        private static void StartRegistry() => _ = TypeRegistry.Epoch;

        public static void Set(ComponentType type)
        {
            ref TypeSlot slot = ref s_slot.Data;
            slot.Type = type;
            Volatile.Write(ref slot.Epoch, SharedState.Data.Epoch);
        }

        [System.Diagnostics.CodeAnalysis.DoesNotReturn]
        public static void ThrowUnknown() => throw new InvalidOperationException(
            "Frent: Burst code used a component type that no managed code has used yet. Touch ComponentType<T>.Value once first, for example in OnCreate, or build a query with the type.");
    }

    /// <summary>Managed code behind native function pointers, for Burst code on the main thread.</summary>
    internal static unsafe class ManagedCalls
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CompleteOwnFn(void* world, ComponentAccess* access);

        private static readonly CompleteOwnFn s_completeOwn = CompleteOwnJobs; // kept alive for the lifetime of the process

        public static delegate* unmanaged[Cdecl]<void*, ComponentAccess*, int> CompleteOwn()
            => (delegate* unmanaged[Cdecl]<void*, ComponentAccess*, int>)Marshal.GetFunctionPointerForDelegate(s_completeOwn);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int EntityOffsetsFn(int typeIndex, int* output);

        private static readonly EntityOffsetsFn s_entityOffsets = CopyEntityOffsets;

        public static delegate* unmanaged[Cdecl]<int, int*, int> EntityOffsets()
            => (delegate* unmanaged[Cdecl]<int, int*, int>)Marshal.GetFunctionPointerForDelegate(s_entityOffsets);

        [AOT.MonoPInvokeCallback(typeof(EntityOffsetsFn))]
        private static int CopyEntityOffsets(int typeIndex, int* output) => EntityReferences.CopyOffsets(typeIndex, output);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int FieldMaskFn(int typeIndex, int size, byte* output);

        private static readonly FieldMaskFn s_fieldMask = CopyFieldMask;

        public static delegate* unmanaged[Cdecl]<int, int, byte*, int> FieldMask()
            => (delegate* unmanaged[Cdecl]<int, int, byte*, int>)Marshal.GetFunctionPointerForDelegate(s_fieldMask);

        [AOT.MonoPInvokeCallback(typeof(FieldMaskFn))]
        private static int CopyFieldMask(int typeIndex, int size, byte* output) => TypeRegistry.CopyFieldMask(TypeRegistry.Get(typeIndex), output) ? 1 : 0;

        [AOT.MonoPInvokeCallback(typeof(CompleteOwnFn))]
        private static int CompleteOwnJobs(void* world, ComponentAccess* access)
        {
            try
            {
                JobSync.CompleteOwnConflicting((WorldData*)world, *access);
                return 0;
            }
            catch (Exception) // must not cross native code; the caller throws one of its own
            {
                return 1;
            }
        }
    }
#else
    /// <summary>Stands where the build for Unity has Burst's <c>[BurstDiscard]</c>: Burst drops calls to such a method.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class ManagedOnlyAttribute : Attribute { }
#endif
}

#if FRENT_BURST
namespace Unity.Burst
{
    /// <summary>Burst knows this attribute by its name. Unity's own is in an assembly that this one would otherwise need.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class BurstDiscardAttribute : Attribute { }
}
#endif
