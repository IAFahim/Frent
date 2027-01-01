using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Threading;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;

namespace FrentScheduleCopyProbe
{
    internal static unsafe class Program
    {
        private const int Words = 1612;
        private const int Count = 4;
        private const int Tag = 17;
        private const int Salt = 23;
        private static readonly Dictionary<ushort, OpCode> Codes = typeof(OpCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(x => x.FieldType == typeof(OpCode))
            .Select(x => (OpCode)x.GetValue(null)!)
            .GroupBy(x => unchecked((ushort)x.Value))
            .ToDictionary(x => x.Key, x => x.First());

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void WaitFor(ref int gate)
        {
            long deadline = Stopwatch.GetTimestamp() + 10 * Stopwatch.Frequency;
            SpinWait spin = default;
            while (Volatile.Read(ref gate) == 0)
            {
                if (Stopwatch.GetTimestamp() >= deadline) throw new TimeoutException("Probe gate was not released");
                spin.SpinOnce();
            }
        }

        private struct GateJob : IJob
        {
            public int* Gate;
            public void Execute() => WaitFor(ref *Gate);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SmallBody : IJobParallelForDefer
        {
            public int* Output;
            public int Value;
            public int Extra;

            public void Execute(int index)
            {
                Require(JobsUtility.IsExecutingJob && (uint)index < Count, "small job context");
                WaitFor(ref Output[Count]);
                Output[index] = Value + Extra + index;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LargeBody : IJobParallelForDefer
        {
            public int* Output;
            public int Value;
            public int Extra;
            public fixed int Data[Words];

            public void Execute(int index)
            {
                Require(JobsUtility.IsExecutingJob && (uint)index < Count, "large job context");
                WaitFor(ref Output[Count]);
                int sum = Value + Extra;
                fixed (int* data = Data)
                {
                    for (int i = 0; i < Words; i++) sum += data[i];
                }
                Output[index] = sum + index;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunSmall(bool pending)
        {
            int* output = stackalloc int[Count + 1];
            for (int i = 0; i <= Count; i++) output[i] = 0;
            var job = new SmallBody { Output = output, Value = Tag, Extra = Salt };
            int count = pending ? 0 : Count;
            int dependencyGate = 0;
            JobHandle dependency = default;
            JobHandle handle = default;
            try
            {
                if (pending)
                {
                    dependency = new GateJob { Gate = &dependencyGate }.Schedule();
                    Require(!dependency.IsCompleted, "small pending dependency was already complete");
                }
                handle = job.Schedule(&count, 1, dependency);
                Volatile.Write(ref job.Value, -200);
                Volatile.Write(ref job.Extra, -300);
                Require(Volatile.Read(ref job.Value) == -200 && Volatile.Read(ref job.Extra) == -300, "small caller mutation");
                Volatile.Write(ref count, pending ? Count : 0);
            }
            finally
            {
                Volatile.Write(ref dependencyGate, 1);
                Volatile.Write(ref output[Count], 1);
                try { handle.Complete(); } finally { dependency.Complete(); }
            }
            int witness = 0;
            for (int i = 0; i < Count; i++)
            {
                Require(output[i] == Tag + Salt + i, "small captured value or count");
                witness += output[i];
            }
            Console.WriteLine($"OUTPUT type=small route={(pending ? "pending-nested" : "completed")} count={Count} digest={witness}");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunLarge(bool pending)
        {
            int* output = stackalloc int[Count + 1];
            for (int i = 0; i <= Count; i++) output[i] = 0;
            var job = new LargeBody { Output = output, Value = Tag, Extra = Salt };
            for (int i = 0; i < Words; i++) job.Data[i] = 3 * i + 7;
            int count = pending ? 0 : Count;
            int dependencyGate = 0;
            JobHandle dependency = default;
            JobHandle handle = default;
            try
            {
                if (pending)
                {
                    dependency = new GateJob { Gate = &dependencyGate }.Schedule();
                    Require(!dependency.IsCompleted, "large pending dependency was already complete");
                }
                handle = job.Schedule(&count, 1, dependency);
                Volatile.Write(ref job.Value, -200);
                Volatile.Write(ref job.Extra, -300);
                Volatile.Write(ref job.Data[0], -700);
                Volatile.Write(ref job.Data[Words - 1], -900);
                Require(Volatile.Read(ref job.Value) == -200 && Volatile.Read(ref job.Extra) == -300 &&
                    Volatile.Read(ref job.Data[0]) == -700 && Volatile.Read(ref job.Data[Words - 1]) == -900, "large caller mutation");
                Volatile.Write(ref count, pending ? Count : 0);
            }
            finally
            {
                Volatile.Write(ref dependencyGate, 1);
                Volatile.Write(ref output[Count], 1);
                try { handle.Complete(); } finally { dependency.Complete(); }
            }
            int expected = Tag + Salt + 3 * Words * (Words - 1) / 2 + 7 * Words;
            int witness = 0;
            for (int i = 0; i < Count; i++)
            {
                Require(output[i] == expected + i, "large captured value, full payload or count");
                witness += output[i];
            }
            Console.WriteLine($"OUTPUT type=large route={(pending ? "pending-nested" : "completed")} count={Count} digest={witness}");
        }

        private static string Hex(byte[] bytes) => Convert.ToHexString(bytes).ToLowerInvariant();

        private static void Image(string label, Assembly assembly, string expected)
        {
            string path = Path.GetFullPath(assembly.Location);
            Require(path == Path.Combine(Path.GetFullPath(AppContext.BaseDirectory), label + ".dll"), "unexpected assembly path: " + label);
            string sha = Hex(SHA256.HashData(File.ReadAllBytes(path)));
            Require(sha == expected, "unexpected assembly hash: " + label);
            string tfm = assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName ?? "";
            Require(tfm == ".NETCoreApp,Version=v10.0", "unexpected TFM: " + label);
            Console.WriteLine($"IMAGE name={label} sha256={sha} tfm={tfm}");
        }

        private static int Size(Type type)
        {
            var method = typeof(System.Runtime.CompilerServices.Unsafe).GetMethod(nameof(System.Runtime.CompilerServices.Unsafe.SizeOf), BindingFlags.Public | BindingFlags.Static)!;
            return (int)method.MakeGenericMethod(type).Invoke(null, null)!;
        }

        private static int I32(byte[] il, int offset)
        {
            Require(offset >= 0 && offset <= il.Length - 4, "truncated IL operand");
            return BitConverter.ToInt32(il, offset);
        }

        private static void Dump(string label, MethodInfo method)
        {
            MethodBody body = method.GetMethodBody() ?? throw new InvalidOperationException("IL body absent: " + label);
            byte[] il = body.GetILAsByteArray() ?? throw new InvalidOperationException("IL absent: " + label);
            Type declaring = method.DeclaringType ?? throw new InvalidOperationException("IL declaring type absent");
            Type[] typeArgs = declaring.IsGenericType ? declaring.GetGenericArguments() : Type.EmptyTypes;
            Type[] methodArgs = method.IsGenericMethod ? method.GetGenericArguments() : Type.EmptyTypes;
            Console.WriteLine($"IL_BEGIN label={label} owner={declaring.FullName} method={method} token={method.MetadataToken:x8} len={il.Length} raw={Hex(il)} maxstack={body.MaxStackSize} initlocals={body.InitLocals}");
            foreach (var parameter in method.GetParameters())
                Console.WriteLine($"IL_PARAM index={parameter.Position} type={parameter.ParameterType} byref={parameter.ParameterType.IsByRef} in={parameter.IsIn} out={parameter.IsOut}");
            foreach (var local in body.LocalVariables)
                Console.WriteLine($"IL_LOCAL index={local.LocalIndex} type={local.LocalType} pinned={local.IsPinned}");
            for (int at = 0; at < il.Length;)
            {
                int offset = at;
                ushort code = il[at++];
                if (code == 0xfe)
                {
                    Require(at < il.Length, "truncated IL prefix");
                    code = (ushort)(0xfe00 | il[at++]);
                }
                Require(Codes.TryGetValue(code, out OpCode op), "unknown IL opcode");
                int n = op.OperandType switch
                {
                    OperandType.InlineNone => 0,
                    OperandType.ShortInlineI or OperandType.ShortInlineBrTarget or OperandType.ShortInlineVar => 1,
                    OperandType.InlineVar => 2,
                    OperandType.InlineI or OperandType.InlineBrTarget or OperandType.ShortInlineR or OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineType or OperandType.InlineTok or OperandType.InlineString or OperandType.InlineSig => 4,
                    OperandType.InlineI8 or OperandType.InlineR => 8,
                    OperandType.InlineSwitch => checked(4 + 4 * I32(il, at)),
                    _ => throw new InvalidOperationException("unsupported IL operand " + op.OperandType)
                };
                Require(n >= 0 && n <= il.Length - at, "truncated IL");
                string value = Hex(il.AsSpan(at, n).ToArray());
                if (op.OperandType is OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineType or OperandType.InlineTok)
                {
                    int token = I32(il, at);
                    MemberInfo member = (op.OperandType switch
                    {
                        OperandType.InlineField => method.Module.ResolveField(token, typeArgs, methodArgs),
                        OperandType.InlineMethod => method.Module.ResolveMethod(token, typeArgs, methodArgs),
                        OperandType.InlineType => method.Module.ResolveType(token, typeArgs, methodArgs),
                        _ => method.Module.ResolveMember(token, typeArgs, methodArgs)
                    }) ?? throw new InvalidOperationException("unresolved IL member");
                    value += " " + member.DeclaringType?.FullName + "::" + member;
                }
                else if (op.OperandType == OperandType.InlineString)
                    value += " " + method.Module.ResolveString(I32(il, at));
                else if (op.OperandType == OperandType.InlineSig)
                    value += " " + Hex(method.Module.ResolveSignature(I32(il, at)));
                Console.WriteLine($"IL {offset:x4} {op.Name} {value}");
                at += n;
            }
            Console.WriteLine("IL_END label=" + label);
        }

        private static void Inspect(string label, Type user, int userSize, int adapterSize, bool candidate)
        {
            Assembly entities = typeof(JobExtensions).Assembly;
            Assembly native = typeof(Frent.Native.NativeJobs).Assembly;
            Type adapter = entities.GetType("Unity.Jobs.ParallelForDeferAdapter`1", true)!.MakeGenericType(user);
            Type body = native.GetType("Frent.Native.ParallelForBody`1", true)!.MakeGenericType(adapter);
            Require(Size(user) == userSize && Size(adapter) == adapterSize && Size(body) == adapterSize, "wrong instantiated body sizes");
            Console.WriteLine($"SIZE type={label} user={Size(user)} adapter={Size(adapter)} pooled_body={Size(body)}");
            var schedule = typeof(JobExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Single(x => x.Name == "Schedule" && x.IsGenericMethodDefinition && x.GetGenericArguments().Length == 1
                    && x.GetParameters().Length == 4 && x.GetParameters()[1].ParameterType == typeof(int*))
                .MakeGenericMethod(user);
            var helper = typeof(Frent.Native.NativeJobs).GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
                .Single(x => x.Name == "ScheduleWithInitialGrowth" && x.GetParameters().Length == 5)
                .MakeGenericMethod(adapter);
            var prepare = typeof(Frent.Native.NativeJobs).GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
                .Single(x => x.Name == "PrepareParallelFor" && x.GetParameters().Length == 4)
                .MakeGenericMethod(adapter);
            ParameterInfo growthJob = helper.GetParameters()[0];
            ParameterInfo prepareJob = prepare.GetParameters()[0];
            Require(growthJob.ParameterType.IsByRef == candidate && !growthJob.IsIn && !growthJob.IsOut, "wrong helper signature");
            Require(prepareJob.ParameterType.IsByRef == candidate && prepareJob.IsIn == candidate && !prepareJob.IsOut, "wrong prepare signature");
            Dump(label + ":public-pointer-schedule", schedule);
            Dump(label + ":nested-execute", adapter.GetMethod("Execute", BindingFlags.Public | BindingFlags.Instance)!);
            Dump(label + ":growth-helper", helper);
            Dump(label + ":prepare-helper", prepare);
        }

        public static int Main(string[] args)
        {
            Require(args.Length == 3 && (args[0] == "stock" || args[0] == "candidate"), "usage: Probe stock|candidate native-sha entities-sha");
            Require(IntPtr.Size == 8 && RuntimeInformation.ProcessArchitecture == Architecture.X64, "probe requires x64");
            Console.WriteLine($"ENV arm={args[0]} runtime={RuntimeInformation.FrameworkDescription} arch={RuntimeInformation.ProcessArchitecture} pointer={IntPtr.Size}");
            Image("Frent.Native", typeof(Frent.Native.NativeJobs).Assembly, args[1]);
            Image("Frent.Native.Entities", typeof(JobExtensions).Assembly, args[2]);
            Console.WriteLine("PROBE_SHA " + Hex(SHA256.HashData(File.ReadAllBytes(Assembly.GetExecutingAssembly().Location))));
            int saved = JobsUtility.JobWorkerCount;
            JobsUtility.JobWorkerCount = 2;
            try
            {
                RunSmall(false);
                RunSmall(true);
                RunLarge(false);
                RunLarge(true);
            }
            finally { JobsUtility.JobWorkerCount = saved; }
            bool candidate = args[0] == "candidate";
            Inspect("small", typeof(SmallBody), 16, 32, candidate);
            Inspect("large", typeof(LargeBody), 6464, 6480, candidate);
            Console.WriteLine("FRENT_COPY_SHAPE_DONE");
            return 0;
        }
    }
}
