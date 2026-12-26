using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Unity.Burst
{
    public enum FloatMode
    {
        Default = 0,
        Strict = 1,
        Deterministic = 2,
        Fast = 3
    }

    public enum FloatPrecision
    {
        Standard = 0,
        High = 1,
        Medium = 2,
        Low = 3
    }

    public enum OptimizeFor
    {
        Default = 0,
        Performance = 1,
        Size = 2,
        FastCompilation = 3,
        Balanced = 4
    }

    [AttributeUsage(AttributeTargets.Assembly | AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method)]
    public sealed class BurstCompileAttribute : Attribute
    {
        public FloatMode FloatMode { get; set; }
        public FloatPrecision FloatPrecision { get; set; }
        public OptimizeFor OptimizeFor { get; set; }
        public bool CompileSynchronously { get; set; }
        public bool Debug { get; set; }
        public bool DisableSafetyChecks { get; set; }
        public bool DisableDirectCall { get; set; }

        public BurstCompileAttribute() { }

        public BurstCompileAttribute(FloatPrecision floatPrecision, FloatMode floatMode)
        {
            FloatPrecision = floatPrecision;
            FloatMode = floatMode;
        }
    }

    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Property)]
    public sealed class BurstDiscardAttribute : Attribute
    {
    }

    [AttributeUsage(AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Parameter | AttributeTargets.ReturnValue)]
    public sealed class NoAliasAttribute : Attribute
    {
    }

    public static class BurstCompiler
    {
        public static bool IsEnabled => false;

        public static FunctionPointer<T> CompileFunctionPointer<T>(T delegateMethod) where T : class
            => new FunctionPointer<T>(Marshal.GetFunctionPointerForDelegate(delegateMethod));

        public static void VerifyDelegateIsNotMulticast<T>(T delegateMethod) where T : class { }

        public static class Options
        {
            public static bool EnableBurstCompilation { get; set; }
            public static bool EnableBurstSafetyChecks { get; set; }
        }
    }

    public readonly struct FunctionPointer<T> where T : class
    {
        private readonly IntPtr _ptr;

        public FunctionPointer(IntPtr ptr) => _ptr = ptr;

        public IntPtr Value => _ptr;

        public bool IsCreated => _ptr != IntPtr.Zero;

        public T Invoke => Marshal.GetDelegateForFunctionPointer<T>(_ptr);
    }

    public readonly unsafe struct SharedStatic<T> where T : struct
    {
        private readonly void* _buffer;

        private SharedStatic(void* buffer) => _buffer = buffer;

        public ref T Data
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => ref Unsafe.AsRef<T>(_buffer);
        }

        public unsafe void* UnsafeDataPointer => _buffer;

        private static class Storage<TContext> where TContext : new()
        {
            internal static readonly IntPtr Ptr = Alloc();

            private static IntPtr Alloc()
            {
                int size = Unsafe.SizeOf<T>();
                if (size < 16) size = 16;
                return (IntPtr)NativeMemory.AlignedAlloc((nuint)size, 64);
            }
        }

        public static SharedStatic<T> GetOrCreate<TContext>(uint alignment = 0)
            => new SharedStatic<T>((void*)Storage<Holder<TContext>>.Ptr);

        public static SharedStatic<T> GetOrCreate<TContext, TSubContext>(uint alignment = 0)
            => new SharedStatic<T>((void*)Storage<Holder2<TContext, TSubContext>>.Ptr);

        private struct Holder<TCtx> { }
        private struct Holder2<TCtx, TSub> { }
    }
}
