using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Burst;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using UnityEngine;

namespace FrentParity
{
    public struct A : IComponentData { public int Value; }
    public struct B : IComponentData { public int Value; }
    public struct C : IComponentData { public int Value; }
    public struct D : IComponentData { public int Value; }
    public struct Skip : IComponentData { }
    public struct Extra : IComponentData { }
    public struct Step : IComponentData { public int Count; }
    public struct Amount : IComponentData { public int Value; }

    [BurstCompile]
    struct SumOne : IJobChunk
    {
        [ReadOnly] public ComponentTypeHandle<A> A;
        public NativeReference<long> Sum;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            var a = chunk.GetNativeArray(ref A);
            long s = 0;
            for (int i = 0; i < a.Length; i++) s += a[i].Value;
            Sum.Value += s;
        }
    }

    [BurstCompile]
    struct SumTwo : IJobChunk
    {
        [ReadOnly] public ComponentTypeHandle<A> A;
        [ReadOnly] public ComponentTypeHandle<B> B;
        public NativeReference<long> Sum;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            var a = chunk.GetNativeArray(ref A);
            var b = chunk.GetNativeArray(ref B);
            long s = 0;
            for (int i = 0; i < a.Length; i++) s += a[i].Value + b[i].Value;
            Sum.Value += s;
        }
    }

    [BurstCompile]
    struct SumFour : IJobChunk
    {
        [ReadOnly] public ComponentTypeHandle<A> A;
        [ReadOnly] public ComponentTypeHandle<B> B;
        [ReadOnly] public ComponentTypeHandle<C> C;
        [ReadOnly] public ComponentTypeHandle<D> D;
        public NativeReference<long> Sum;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            var a = chunk.GetNativeArray(ref A);
            var b = chunk.GetNativeArray(ref B);
            var c = chunk.GetNativeArray(ref C);
            var d = chunk.GetNativeArray(ref D);
            long s = 0;
            for (int i = 0; i < a.Length; i++) s += a[i].Value + b[i].Value + c[i].Value + d[i].Value;
            Sum.Value += s;
        }
    }

    [BurstCompile]
    struct Tick : IJobChunk
    {
        public ComponentTypeHandle<Step> Step;
        [ReadOnly] public ComponentTypeHandle<Amount> Amount;

        public void Execute(in ArchetypeChunk chunk, int unfilteredChunkIndex, bool useEnabledMask, in v128 chunkEnabledMask)
        {
            var step = chunk.GetNativeArray(ref Step);
            var amount = chunk.GetNativeArray(ref Amount);
            for (int i = 0; i < step.Length; i++)
            {
                var s = step[i];
                s.Count += amount[i].Value;
                step[i] = s;
            }
        }
    }

    public static class Bench
    {
        public const int N = 16384;
        const int Warmup = 3;
        const int Iterations = 15;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoRun()
        {
            if (Application.isEditor) return;
            string output = ArgValue("-frentBenchOut");
            if (output == null) return;
            int code = Run(output);
            Application.Quit(code);
        }

        public static string ArgValue(string name)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }

        public static int Run(string outputPath)
        {
            var rows = new List<string> { "Workload,Entities,MedianUs,MeanUs,MinUs,Check" };
            bool ok = true;
            ok &= Reads(rows);
            ok &= Structural(rows);
            ok &= Updates(rows);
            var header = $"# Unity {Application.unityVersion}, {SystemInfo.processorType}, {SystemInfo.processorCount} logical, {(Application.isEditor ? "editor" : "player")}, {(Debug.isDebugBuild ? "debug" : "release")} build";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputPath)));
            File.WriteAllText(outputPath, header + "\n" + string.Join("\n", rows) + "\n");
            Debug.Log("FrentParity results\n" + File.ReadAllText(outputPath));
            return ok ? 0 : 1;
        }

        static void Record(List<string> rows, string name, int entities, List<double> samples, bool check)
        {
            samples.Sort();
            double mean = 0;
            foreach (var s in samples) mean += s;
            mean /= samples.Count;
            rows.Add(string.Join(",", name, entities.ToString(CultureInfo.InvariantCulture), F(samples[samples.Count / 2]), F(mean), F(samples[0]), check ? "pass" : "FAIL"));
        }

        static string F(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);

        static double Us(Stopwatch sw) => sw.ElapsedTicks * 1_000_000.0 / Stopwatch.Frequency;

        static bool Reads(List<string> rows)
        {
            using var world = new World("FrentParityReads");
            var em = world.EntityManager;
            var full = em.CreateArchetype(typeof(A), typeof(B), typeof(C), typeof(D));
            var skipped = em.CreateArchetype(typeof(A), typeof(B), typeof(C), typeof(D), typeof(Skip));
            for (int i = 0; i < N; i++)
            {
                var e = em.CreateEntity((i & 1) != 0 ? skipped : full);
                em.SetComponentData(e, new A { Value = i });
                em.SetComponentData(e, new B { Value = i });
                em.SetComponentData(e, new C { Value = i });
                em.SetComponentData(e, new D { Value = i });
            }

            var one = em.CreateEntityQuery(ComponentType.ReadOnly<A>());
            var two = em.CreateEntityQuery(ComponentType.ReadOnly<A>(), ComponentType.ReadOnly<B>());
            var four = em.CreateEntityQuery(ComponentType.ReadOnly<A>(), ComponentType.ReadOnly<B>(), ComponentType.ReadOnly<C>(), ComponentType.ReadOnly<D>());
            var filter = new EntityQueryBuilder(Allocator.Temp).WithAll<A>().WithNone<Skip>().Build(em);
            using var sum = new NativeReference<long>(Allocator.Persistent);

            long tri = (long)N * (N - 1) / 2;
            long evens = 0;
            for (int i = 0; i < N; i += 2) evens += i;

            bool ok = true;
            ok &= ReadRow(rows, "Reads.One", N, tri, sum, () => new SumOne { A = em.GetComponentTypeHandle<A>(true), Sum = sum }.Run(one));
            ok &= ReadRow(rows, "Reads.Two", N, tri * 2, sum, () => new SumTwo { A = em.GetComponentTypeHandle<A>(true), B = em.GetComponentTypeHandle<B>(true), Sum = sum }.Run(two));
            ok &= ReadRow(rows, "Reads.Four", N, tri * 4, sum, () => new SumFour { A = em.GetComponentTypeHandle<A>(true), B = em.GetComponentTypeHandle<B>(true), C = em.GetComponentTypeHandle<C>(true), D = em.GetComponentTypeHandle<D>(true), Sum = sum }.Run(four));
            ok &= ReadRow(rows, "Reads.Filter", N / 2, evens, sum, () => new SumOne { A = em.GetComponentTypeHandle<A>(true), Sum = sum }.Run(filter));
            return ok;
        }

        static bool ReadRow(List<string> rows, string name, int entities, long expected, NativeReference<long> sum, Action body)
        {
            var samples = new List<double>();
            bool check = true;
            for (int i = 0; i < Warmup + Iterations; i++)
            {
                sum.Value = 0;
                var sw = Stopwatch.StartNew();
                body();
                sw.Stop();
                check &= sum.Value == expected;
                if (i >= Warmup) samples.Add(Us(sw));
            }
            Record(rows, name, entities, samples, check);
            return check;
        }

        static bool Structural(List<string> rows)
        {
            bool ok = true;
            var entities = new NativeArray<Entity>(N, Allocator.Persistent);
            try
            {
                ok &= StructuralRow(rows, "Structural.Create", entities, false, false,
                    em => { var at = em.CreateArchetype(typeof(A)); for (int i = 0; i < N; i++) entities[i] = em.CreateEntity(at); },
                    em => em.UniversalQuery.CalculateEntityCount() == N);
                ok &= StructuralRow(rows, "Structural.Destroy", entities, true, false,
                    em => { for (int i = 0; i < N; i++) em.DestroyEntity(entities[i]); },
                    em => em.UniversalQuery.CalculateEntityCount() == 0);
                ok &= StructuralRow(rows, "Structural.Add", entities, true, false,
                    em => { for (int i = 0; i < N; i++) em.AddComponent<Extra>(entities[i]); },
                    em => em.HasComponent<Extra>(entities[0]) && em.HasComponent<Extra>(entities[N - 1]));
                ok &= StructuralRow(rows, "Structural.Remove", entities, true, true,
                    em => { for (int i = 0; i < N; i++) em.RemoveComponent<Extra>(entities[i]); },
                    em => !em.HasComponent<Extra>(entities[0]) && !em.HasComponent<Extra>(entities[N - 1]) && em.HasComponent<A>(entities[N - 1]));
                ok &= StructuralRow(rows, "Structural.CreateBatch", entities, false, false,
                    em => em.CreateEntity(em.CreateArchetype(typeof(A)), entities),
                    em => em.UniversalQuery.CalculateEntityCount() == N);
            }
            finally
            {
                entities.Dispose();
            }
            return ok;
        }

        static bool StructuralRow(List<string> rows, string name, NativeArray<Entity> entities, bool fill, bool extra, Action<EntityManager> body, Func<EntityManager, bool> verify)
        {
            var samples = new List<double>();
            bool check = true;
            for (int i = 0; i < Warmup + Iterations; i++)
            {
                using var world = new World("FrentParityStructural");
                var em = world.EntityManager;
                if (fill)
                {
                    em.CreateEntity(em.CreateArchetype(typeof(A)), entities);
                    if (extra)
                        for (int j = 0; j < N; j++) em.AddComponent<Extra>(entities[j]);
                }
                var sw = Stopwatch.StartNew();
                body(em);
                sw.Stop();
                check &= verify(em);
                if (i >= Warmup) samples.Add(Us(sw));
            }
            Record(rows, name, N, samples, check);
            return check;
        }

        static bool Updates(List<string> rows)
        {
            using var world = new World("FrentParityUpdates");
            var em = world.EntityManager;
            var at = em.CreateArchetype(typeof(Step), typeof(Amount));
            var entities = em.CreateEntity(at, N, Allocator.Temp);
            for (int i = 0; i < N; i++) em.SetComponentData(entities[i], new Amount { Value = 1 });
            var first = entities[0];
            var last = entities[N - 1];
            var query = em.CreateEntityQuery(ComponentType.ReadWrite<Step>(), ComponentType.ReadOnly<Amount>());

            bool ok = true;
            ok &= UpdateRow(rows, "Updates.Single", em, first, last, () => new Tick { Step = em.GetComponentTypeHandle<Step>(false), Amount = em.GetComponentTypeHandle<Amount>(true) }.Run(query));
            ok &= UpdateRow(rows, "Updates.Parallel", em, first, last, () => new Tick { Step = em.GetComponentTypeHandle<Step>(false), Amount = em.GetComponentTypeHandle<Amount>(true) }.ScheduleParallel(query, default).Complete());
            return ok;
        }

        static bool UpdateRow(List<string> rows, string name, EntityManager em, Entity first, Entity last, Action body)
        {
            var samples = new List<double>();
            for (int i = 0; i < Warmup + Iterations; i++)
            {
                int before = em.GetComponentData<Step>(first).Count;
                var sw = Stopwatch.StartNew();
                body();
                sw.Stop();
                if (em.GetComponentData<Step>(first).Count != before + 1 || em.GetComponentData<Step>(last).Count != before + 1)
                {
                    Record(rows, name, N, samples.Count == 0 ? new List<double> { Us(sw) } : samples, false);
                    return false;
                }
                if (i >= Warmup) samples.Add(Us(sw));
            }
            Record(rows, name, N, samples, true);
            return true;
        }
    }
}
