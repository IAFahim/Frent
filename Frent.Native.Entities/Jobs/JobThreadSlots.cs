using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Frent.Native;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace Unity.Jobs
{
    internal static unsafe class JobThreadSlots
    {
        private const int Stride = 32;
        private const int Held = 1;
        private const int Returning = 2;
        private const int SpinRounds = 20;

        internal struct ThreadState
        {
            public int Slot;
            public int Home;
            public bool Owner;
            public bool Caller;
            public bool InJob;
            public bool Executing;
        }

        [ThreadStatic] private static ThreadState t_state;

        public static readonly int Count = Math.Min(128, Math.Max(2, Environment.ProcessorCount) + 1);
        private static readonly int* s_words = AllocateWords();
        private static readonly object s_gate = new object();
        private static Thread? s_owner;
        private static int s_waiters;

        internal static ref ThreadState State
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => ref t_state;
        }

        public static bool IsHeld
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => t_state.Slot != 0;
        }

        public static int HeldCount
        {
            get
            {
                int held = 0;
                for (int i = 1; i < Count; i++) held += Volatile.Read(ref s_words[i * Stride]) != 0 ? 1 : 0;
                return held;
            }
        }

        public static int Current
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                ref ThreadState state = ref t_state;
                if (state.Slot != 0) return state.Slot - 1;
                return state.InJob ? Take(ref state) : 0;
            }
        }

        private static int* AllocateWords()
        {
            nuint bytes = (nuint)(Count * Stride * sizeof(int));
            var words = (int*)NativeMemory.AlignedAlloc(bytes, Stride * sizeof(int));
            NativeMemory.Clear(words, bytes);
            return words;
        }

        private static int Take(ref ThreadState state)
        {
            if (state.Home == 0) Classify(ref state);
            int slot = state.Home - 1;
            if (!state.Owner && !TryTake(slot))
            {
                slot = TakeSlow(slot);
                state.Home = slot + 1;
            }
            state.Slot = slot + 1;
            return slot;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void TakeBeforeWorkerJob(ref ThreadState state)
        {
            if (state.Home == 0) Classify(ref state);
            if (!state.Caller) Take(ref state);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Classify(ref ThreadState state)
        {
            Thread thread = Thread.CurrentThread;
            bool background = thread.IsThreadPoolThread || (thread.IsBackground && thread.Name != null && thread.Name.StartsWith("Frent.Native ", StringComparison.Ordinal));
            state.Caller = !background;
            if (!background)
            {
                lock (s_gate)
                {
                    if (s_owner == null || !s_owner.IsAlive)
                    {
                        s_owner = thread;
                        state.Owner = true;
                        state.Home = 1;
                        return;
                    }
                }
            }
            state.Home = 2 + Math.Max(0, NativeJobs.CurrentThreadIndex) % (Count - 1);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool TryTake(int slot)
        {
            ref int word = ref s_words[slot * Stride];
            return Volatile.Read(ref word) == 0 && Interlocked.CompareExchange(ref word, Held, 0) == 0;
        }

        private static bool TryTakeAny(int home, out int slot)
        {
            slot = home;
            for (int i = 1; i < Count; i++)
            {
                if (TryTake(slot)) return true;
                if (++slot == Count) slot = 1;
            }
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int TakeSlow(int home)
        {
            int slot;
            SpinWait spin = default;
            for (int i = 0; i < SpinRounds; i++)
            {
                if (TryTakeAny(home, out slot)) return slot;
                spin.SpinOnce(sleep1Threshold: -1);
            }
            Interlocked.Increment(ref s_waiters);
            try
            {
                lock (s_gate)
                {
                    while (!TryTakeAny(home, out slot)) Monitor.Wait(s_gate);
                    return slot;
                }
            }
            finally { Interlocked.Decrement(ref s_waiters); }
        }

        internal static void Give(ref ThreadState state)
        {
            int slot = state.Slot - 1;
            state.Slot = 0;
            if (state.Owner) return;
            Interlocked.Decrement(ref s_words[slot * Stride]);
            if (Volatile.Read(ref s_waiters) != 0) WakeWaiters();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WakeWaiters()
        {
            lock (s_gate) Monitor.PulseAll(s_gate);
        }

        public static void CompleteWithoutSlot(Frent.Native.JobHandle handle)
        {
            ref ThreadState state = ref t_state;
            int slot = state.Slot - 1;
            Give(ref state);
            // Exception filters in the caller run before an unhandled exception
            // unwinds finally blocks. Restore the slot before letting them run.
            try
            {
                try { handle.Complete(); }
                finally
                {
                    if (!state.Owner) TakeBack(slot);
                    state.Slot = slot + 1;
                }
            }
            catch { throw; }
        }

        private static void TakeBack(int slot)
        {
            ref int word = ref s_words[slot * Stride];
            if (Interlocked.CompareExchange(ref word, Held, 0) == 0) return;
            Interlocked.Add(ref word, Returning);
            SpinWait spin = default;
            for (int i = 0; i < SpinRounds; i++)
            {
                if (TryReturn(ref word)) return;
                spin.SpinOnce(sleep1Threshold: -1);
            }
            Interlocked.Increment(ref s_waiters);
            try
            {
                lock (s_gate)
                {
                    while (!TryReturn(ref word)) Monitor.Wait(s_gate);
                }
            }
            finally { Interlocked.Decrement(ref s_waiters); }
        }

        private static bool TryReturn(ref int word)
        {
            int seen = Volatile.Read(ref word);
            return (seen & Held) == 0 && Interlocked.CompareExchange(ref word, seen - Returning + Held, seen) == seen;
        }
    }

    internal readonly ref struct JobScope
    {
        private readonly ref JobThreadSlots.ThreadState _state;
        private readonly bool _inJob;
        private readonly bool _executing;
        private readonly bool _held;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private JobScope(ref JobThreadSlots.ThreadState state)
        {
            _state = ref state;
            _inJob = state.InJob;
            _executing = state.Executing;
            _held = state.Slot != 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static JobScope Enter()
        {
            ref JobThreadSlots.ThreadState state = ref JobThreadSlots.State;
            var scope = new JobScope(ref state);
            if (!state.Caller && state.Slot == 0) JobThreadSlots.TakeBeforeWorkerJob(ref state);
            state.InJob = true;
            state.Executing = true;
            return scope;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static JobScope EnterRun()
        {
            ref JobThreadSlots.ThreadState state = ref JobThreadSlots.State;
            var scope = new JobScope(ref state);
            state.InJob = true;
            return scope;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Exit()
        {
            ref JobThreadSlots.ThreadState state = ref _state;
            if (!_held && state.Slot != 0) JobThreadSlots.Give(ref state);
            state.InJob = _inJob;
            state.Executing = _executing;
        }
    }

    internal static unsafe class ThreadIndexInjector<T> where T : struct
    {
        private static readonly int[] s_offsets = JobFieldOffsets.ThreadIndices<T>();
        public static readonly bool HasFields = s_offsets.Length != 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Inject(ref T job)
        {
            if (HasFields) Write(ref job, JobThreadSlots.Current);
        }

        private static void Write(ref T job, int slot)
        {
            ref byte start = ref Unsafe.As<T, byte>(ref job);
            foreach (int offset in s_offsets) Unsafe.WriteUnaligned(ref Unsafe.Add(ref start, offset), slot);
        }
    }

    internal static class JobFieldOffsets
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const int Marker = 0x5A3C6D1B;

        public static int[] ThreadIndices<T>() where T : struct
        {
            var offsets = new List<int>();
            CollectThreadIndices<T>(typeof(T), new List<FieldInfo>(), offsets);
            return offsets.Count == 0 ? Array.Empty<int>() : offsets.ToArray();
        }

        public static int[] ArrayLengths<T>() where T : struct
        {
            var offsets = new List<int>();
            foreach (FieldInfo field in typeof(T).GetFields(Fields))
            {
                Type type = field.FieldType;
                if (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(NativeArray<>)) continue;
                offsets.Add(OffsetOf<T>(new List<FieldInfo> { field, type.GetField(nameof(NativeArray<int>._length), Fields)! }));
            }
            return offsets.Count == 0 ? Array.Empty<int>() : offsets.ToArray();
        }

        private static void CollectThreadIndices<T>(Type type, List<FieldInfo> path, List<int> offsets) where T : struct
        {
            foreach (FieldInfo field in type.GetFields(Fields))
            {
                Type fieldType = field.FieldType;
                path.Add(field);
                if (fieldType == typeof(int))
                {
                    if (field.IsDefined(typeof(NativeSetThreadIndexAttribute), false)) offsets.Add(OffsetOf<T>(path));
                }
                else if (fieldType.IsValueType && !fieldType.IsPrimitive && !fieldType.IsEnum && Nullable.GetUnderlyingType(fieldType) == null)
                {
                    CollectThreadIndices<T>(fieldType, path, offsets);
                }
                path.RemoveAt(path.Count - 1);
            }
        }

        private static int OffsetOf<T>(List<FieldInfo> path) where T : struct
        {
            object job = RuntimeHelpers.GetUninitializedObject(typeof(T));
            Mark(job, path, 0);
            ref byte start = ref Unsafe.As<T, byte>(ref Unsafe.Unbox<T>(job));
            for (int offset = 0; offset <= Unsafe.SizeOf<T>() - sizeof(int); offset++)
                if (Unsafe.ReadUnaligned<int>(ref Unsafe.Add(ref start, offset)) == Marker) return offset;
            throw new InvalidOperationException("No managed offset for " + typeof(T) + "." + path[path.Count - 1].Name + ".");
        }

        private static void Mark(object owner, List<FieldInfo> path, int depth)
        {
            FieldInfo field = path[depth];
            if (depth == path.Count - 1)
            {
                field.SetValue(owner, Marker);
                return;
            }
            object inner = field.GetValue(owner)!;
            Mark(inner, path, depth + 1);
            field.SetValue(owner, inner);
        }
    }
}
