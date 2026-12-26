#if NET8_0_OR_GREATER
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Frent.Native
{
    /// <summary>
    /// Called by code that Frent.Native.Generator writes. The .NET compiler runs a per-row <c>Execute</c> one row at a
    /// time; for jobs whose arithmetic allows it the generator writes a kernel that handles a vector of rows at once, with
    /// the same results bit for bit. Every ForEach row loop asks for the job's kernel first and runs the rows it leaves
    /// over through <c>Execute</c>. Not in the netstandard2.1 build: for Burst, com.frent.native has its own.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static unsafe class ForEachKernels
    {
        private sealed class Provider
        {
            public nint Find;
        }

        // Weak keys, and each job asks only its own assembly: an unloaded assembly's kernels can never be called.
        private static readonly ConditionalWeakTable<Assembly, Provider> s_providers = new();

        /// <summary>
        /// Registers an assembly's kernels (from its module initializer). <paramref name="find"/> gets a job type and the
        /// <c>IForEach</c> interface it runs through, and returns a
        /// <c>delegate*&lt;ref TJob, T1*, ..., int, int&gt;</c> (rows in, rows handled out), or null.
        /// </summary>
        public static void Register(Assembly assembly, delegate*<Type, Type, void*> find)
            => s_providers.AddOrUpdate(assembly, new Provider { Find = (nint)find });

        internal static void* Find(Type job, Type loop)
        {
            RuntimeHelpers.RunModuleConstructor(job.Module.ModuleHandle);
            return s_providers.TryGetValue(job.Assembly, out Provider? p) ? ((delegate*<Type, Type, void*>)p.Find)(job, loop) : null;
        }

        /// <summary>Most values per row (floats of one component) a kernel handles.</summary>
        public const int MaxStride = 16;

        private static readonly int* s_masks32 = CreateMasks<int>();
        private static readonly long* s_masks64 = CreateMasks<long>();

        // For each stride k: k vectors plus k values, all bits set at every k-th value.
        private static T* CreateMasks<T>() where T : unmanaged, IBinaryInteger<T>
        {
            int width = Vector<T>.Count;
            var table = (T*)NativeMemory.AllocZeroed((nuint)MaskStart(MaxStride + 1, width), (nuint)sizeof(T));
            for (int k = 1; k <= MaxStride; k++)
                for (int i = 0; i < k * (width + 1); i += k)
                    table[MaskStart(k, width) + i] = -T.One;
            return table;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static int MaskStart(int stride, int width) => stride * (stride - 1) / 2 * (width + 1);

        /// <summary>
        /// For rows of <paramref name="stride"/> packed 4-byte values: all bits set where vector number
        /// <paramref name="vector"/> holds value number <paramref name="lane"/> of a row.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<int> LaneMask32(int stride, int lane, int vector)
            => *(Vector<int>*)(s_masks32 + MaskStart(stride, Vector<int>.Count) + vector % stride * Vector<int>.Count + stride - lane);

        /// <summary><see cref="LaneMask32"/> for 8-byte values.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<long> LaneMask64(int stride, int lane, int vector)
            => *(Vector<long>*)(s_masks64 + MaskStart(stride, Vector<long>.Count) + vector % stride * Vector<long>.Count + stride - lane);

        /// <summary>Math.Min for every value: NaN wins, and -0 is less than +0 (Vector.Min differs per CPU before .NET 9).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<T> Min<T>(Vector<T> a, Vector<T> b)
            => Vector.ConditionalSelect(Vector.Equals(a, b), a | b,
                Vector.ConditionalSelect(Vector.LessThan(a, b) | ~Vector.Equals(a, a), a, b));

        /// <summary>Math.Max for every value: NaN wins, and +0 is greater than -0.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static Vector<T> Max<T>(Vector<T> a, Vector<T> b)
            => Vector.ConditionalSelect(Vector.Equals(a, b), a & b,
                Vector.ConditionalSelect(Vector.LessThan(b, a) | ~Vector.Equals(a, a), a, b));
    }
}
#endif
