using System;
using System.Collections.Generic;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace Unity.Collections
{
    public unsafe struct SortJob<T, U> where T : unmanaged where U : IComparer<T>
    {
        public T* Data;
        public int Length;
        public U Comp;

        public JobHandle Schedule(JobHandle inputDeps = default)
            => new RunSortJob { Data = Data, Length = Length, Comp = Comp }.Schedule(inputDeps);

        private struct RunSortJob : IJob
        {
            public T* Data;
            public int Length;
            public U Comp;
            public void Execute() => NativeSortExtension.Sort(Data, Length, Comp);
        }
    }

    public static unsafe class NativeSortExtension
    {
        public struct DefaultComparer<T> : IComparer<T> where T : struct, IComparable<T>
        {
            public readonly int Compare(T x, T y) => x.CompareTo(y);
        }

        public static void Sort<T>(T* array, int length) where T : unmanaged, IComparable<T>
            => Sort(array, length, default(DefaultComparer<T>));

        public static void Sort<T, U>(T* array, int length, U comp) where T : unmanaged where U : IComparer<T>
        {
            if (length <= 1) return;
            new Span<T>(array, length).Sort(comp);
        }

        public static void Sort<T>(this NativeArray<T> array) where T : unmanaged, IComparable<T>
            => Sort((T*)array._buffer, array._length, default(DefaultComparer<T>));

        public static void Sort<T, U>(this NativeArray<T> array, U comp) where T : unmanaged where U : IComparer<T>
            => Sort((T*)array._buffer, array._length, comp);

        public static void Sort<T>(this NativeList<T> list) where T : unmanaged, IComparable<T>
            => Sort(list._data->Ptr, list._data->m_length, default(DefaultComparer<T>));

        public static void Sort<T, U>(this NativeList<T> list, U comp) where T : unmanaged where U : IComparer<T>
            => Sort(list._data->Ptr, list._data->m_length, comp);

        public static void Sort<T>(this UnsafeList<T> list) where T : unmanaged, IComparable<T>
            => Sort(list.Ptr, list.m_length, default(DefaultComparer<T>));

        public static void Sort<T, U>(this UnsafeList<T> list, U comp) where T : unmanaged where U : IComparer<T>
            => Sort(list.Ptr, list.m_length, comp);

        public static SortJob<T, DefaultComparer<T>> SortJob<T>(this NativeArray<T> array) where T : unmanaged, IComparable<T>
            => new SortJob<T, DefaultComparer<T>> { Data = (T*)array._buffer, Length = array._length, Comp = default };

        public static SortJob<T, U> SortJob<T, U>(this NativeArray<T> array, U comp) where T : unmanaged where U : IComparer<T>
            => new SortJob<T, U> { Data = (T*)array._buffer, Length = array._length, Comp = comp };
    }
}
