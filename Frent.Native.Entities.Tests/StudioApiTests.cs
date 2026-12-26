using System;
using System.Collections.Generic;
using System.Runtime.Intrinsics.X86;
using NUnit.Framework;
using Unity.Burst.Intrinsics;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Profiling;
using Unity.Scripting.LifecycleManagement;
using ComponentType = Unity.Entities.ComponentType;
using Entity = Unity.Entities.Entity;
using JobHandle = Unity.Jobs.JobHandle;

namespace Frent.Native.Entities.Tests;

[TestFixture]
public unsafe class StudioApiTests
{
    public struct TagA : IComponentData { }
    public struct Counter : IComponentData { public int Value; }
    public struct SampleElem : global::Unity.Entities.IBufferElementData { public int X; }
    public struct EnableableFlag : IComponentData, IEnableableComponent { public int V; }

    [AutoStaticsCleanup]
    public partial struct StartStopSys : Unity.Entities.ISystem, ISystemStartStop
    {
        public int Starts;
        public int Updates;
        public int Stops;

        public void OnCreate(ref SystemState state) => state.RequireForUpdate<TagA>();
        public void OnStartRunning(ref SystemState state) => Starts++;
        public void OnUpdate(ref SystemState state) => Updates++;
        public void OnStopRunning(ref SystemState state) => Stops++;
    }

    private struct ForJob : IJobFor
    {
        public NativeArray<int> Out;
        public void Execute(int index) => Out[index] = index * 3 + 1;
    }

    private struct ThreadIdxJob : IJobParallelFor
    {
        [NativeSetThreadIndex] public int ThreadIndex = -1;
        public NativeArray<int> Seen;
        public ThreadIdxJob(NativeArray<int> seen) { ThreadIndex = -1; Seen = seen; }
        public void Execute(int index) => Seen[index] = ThreadIndex;
    }

    private struct DeferCountWriter : IJob
    {
        public NativeList<int> List;
        public void Execute()
        {
            List.Add(10);
            List.Add(20);
            List.Add(30);
        }
    }

    private struct DeferSquareJob : IJobParallelForDefer
    {
        public NativeList<int> List;
        public void Execute(int index) => List[index] = List[index] * List[index];
    }

    private struct QueueWriterJob : IJobParallelFor
    {
        public NativeQueue<int>.ParallelWriter Writer;
        public void Execute(int index) => Writer.Enqueue(index);
    }

    private struct StreamWriterJob : IJobParallelFor
    {
        public NativeStream.Writer Writer;
        public void Execute(int index)
        {
            Writer.BeginForEachIndex(index);
            Writer.Write(index * 10);
            Writer.Write(index * 10 + 1);
            Writer.EndForEachIndex();
        }
    }

    [Test]
    public void FixedStringsAndListsWork()
    {
        FixedString32Bytes s32 = "hello";
        s32.Append("!");
        Assert.That(s32.ToString(), Is.EqualTo("hello!"));
        FixedString64Bytes s64 = s32;
        s64.Append(42);
        Assert.That(s64.ToString(), Is.EqualTo("hello!42"));
        Assert.That(new FixedString128Bytes("abc") == new FixedString128Bytes("abc"), Is.True);
        Assert.That(new FixedString512Bytes("x").Length, Is.EqualTo(1));
        Assert.That(new FixedString4096Bytes("y").IsEmpty, Is.False);

        var fl = new FixedList64Bytes<int>();
        fl.Add(3); fl.Add(1); fl.Add(2);
        Assert.That(fl.Length, Is.EqualTo(3));
        Assert.That(fl.Contains(2), Is.True);
        fl.RemoveAt(1);
        Assert.That(fl[0], Is.EqualTo(3));
        Assert.That(fl[1], Is.EqualTo(2));
        fl.RemoveAtSwapBack(0);
        Assert.That(fl[0], Is.EqualTo(2));
        Assert.That(fl.Length, Is.EqualTo(1));
    }

    [Test]
    public void NativeQueueHashSetMultiMapBitArrayStreamWork()
    {
        long before = UnsafeUtility.LiveBlocks;
        using (var q = new NativeQueue<int>(Allocator.TempJob))
        {
            new QueueWriterJob { Writer = q.AsParallelWriter() }.Schedule(256, 16).Complete();
            Assert.That(q.Count, Is.EqualTo(256));
            int sum = 0;
            while (q.TryDequeue(out int v)) sum += v;
            Assert.That(sum, Is.EqualTo(255 * 256 / 2));
        }
        using (var hs = new NativeHashSet<int>(4, Allocator.TempJob))
        {
            Assert.That(hs.Add(5), Is.True);
            Assert.That(hs.Add(5), Is.False);
            Assert.That(hs.Contains(5), Is.True);
            Assert.That(hs.Remove(5), Is.True);
            Assert.That(hs.IsEmpty, Is.True);
        }
        using (var mm = new NativeParallelMultiHashMap<int, int>(4, Allocator.TempJob))
        {
            mm.Add(1, 10);
            mm.Add(1, 20);
            mm.Add(2, 30);
            Assert.That(mm.CountValuesForKey(1), Is.EqualTo(2));
            int sum = 0;
            if (mm.TryGetFirstValue(1, out int v, out var it))
            {
                sum += v;
                while (mm.TryGetNextValue(out v, ref it)) sum += v;
            }
            Assert.That(sum, Is.EqualTo(30));
        }
        using (var bits = new NativeBitArray(128, Allocator.TempJob))
        {
            bits.Set(5, true);
            bits.Set(70, true);
            Assert.That(bits.CountBits(0, 128), Is.EqualTo(2));
            Assert.That(bits.TestAny(64, 16), Is.True);
            Assert.That(bits.TestAll(5, 2), Is.False);
        }
        using (var stream = new NativeStream(16, Allocator.TempJob))
        {
            new StreamWriterJob { Writer = stream.AsWriter() }.Schedule(16, 4).Complete();
            Assert.That(stream.Count(), Is.EqualTo(32));
            var r = stream.AsReader();
            int total = 0;
            for (int i = 0; i < 16; i++)
            {
                int cnt = r.BeginForEachIndex(i);
                for (int j = 0; j < cnt; j++) total += r.Read<int>();
                r.EndForEachIndex();
            }
            Assert.That(total, Is.EqualTo(2416));
        }
        Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(before));
    }

    [Test]
    public void UnsafeContainersAndSortWork()
    {
        long before = UnsafeUtility.LiveBlocks;
        var list = UnsafeList<int>.Create(4, Allocator.TempJob);
        list->Add(9); list->Add(3); list->Add(7); list->Add(1); list->Add(5);
        list->Sort();
        Assert.That((*list)[0], Is.EqualTo(1));
        Assert.That((*list)[4], Is.EqualTo(9));
        UnsafeList<int>.Destroy(list);

        using (var arr = new NativeArray<int>(new[] { 8, 2, 5, 1 }, Allocator.TempJob))
        {
            arr.SortJob().Schedule().Complete();
            Assert.That(arr[0], Is.EqualTo(1));
            Assert.That(arr[3], Is.EqualTo(8));
        }
        Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(before));
    }

    [Test]
    public void JobsForDeferThreadIndexAndDisposeWork()
    {
        long before = UnsafeUtility.LiveBlocks;
        var arr = new NativeArray<int>(64, Allocator.TempJob);
        global::Unity.Jobs.JobHandle h = new ForJob { Out = arr }.ScheduleParallel(64, 8);
        h.Complete();
        Assert.That(arr[10], Is.EqualTo(31));
        arr.Dispose(h).Complete();

        using (var seen = new NativeArray<int>(64, Allocator.TempJob))
        {
            for (int i = 0; i < seen.Length; i++) seen[i] = -99;
            new ThreadIdxJob { Seen = seen }.Schedule(64, 8).Complete();
            for (int i = 0; i < seen.Length; i++) Assert.That(seen[i], Is.GreaterThanOrEqualTo(0));
        }

        var list = new NativeList<int>(8, Allocator.TempJob);
        global::Unity.Jobs.JobHandle w = new DeferCountWriter { List = list }.Schedule();
        global::Unity.Jobs.JobHandle sq = new DeferSquareJob { List = list }.Schedule(list, 1, w);
        sq.Complete();
        Assert.That(list.Length, Is.EqualTo(3));
        Assert.That(list[0], Is.EqualTo(100));
        Assert.That(list[1], Is.EqualTo(400));
        Assert.That(list[2], Is.EqualTo(900));
        list.Dispose(sq).Complete();

        Assert.That(UnsafeUtility.LiveBlocks, Is.EqualTo(before));
    }

    [Test]
    public void TypeManagerUntypedBuffersStartStopAndMultiPlaybackWork()
    {
        TypeIndex ti = TypeManager.GetTypeIndex<Counter>();
        TypeInfo info = TypeManager.GetTypeInfo(ti);
        Assert.That(info.TypeSize, Is.EqualTo(sizeof(Counter)));
        Assert.That(TypeManager.GetTypeIndexFromStableTypeHash(info.StableTypeHash), Is.EqualTo(ti));
        Assert.That(TypeManager.GetType(ti), Is.EqualTo(typeof(Counter)));

        using var world = new Unity.Entities.World("Test");
        SystemHandle sh = world.GetOrCreateSystem<StartStopSys>();
        ref StartStopSys sys = ref world.Unmanaged.GetUnsafeSystemRef<StartStopSys>(sh);
        sh.Update(world.Unmanaged);
        Assert.That(sys.Starts, Is.EqualTo(0));
        Assert.That(sys.Updates, Is.EqualTo(0));

        global::Unity.Entities.Entity e = world.EntityManager.CreateEntity(global::Unity.Entities.ComponentType.ReadWrite<TagA>(), global::Unity.Entities.ComponentType.ReadWrite<SampleElem>());
        world.EntityManager.GetBuffer<SampleElem>(e).Add(new SampleElem { X = 77 });
        sh.Update(world.Unmanaged);
        Assert.That(sys.Starts, Is.EqualTo(1));
        Assert.That(sys.Updates, Is.EqualTo(1));

        using (EntityQuery q = world.EntityManager.CreateEntityQuery(global::Unity.Entities.ComponentType.ReadOnly<SampleElem>()))
        {
            using NativeArray<ArchetypeChunk> chunks = q.ToArchetypeChunkArray(Allocator.Temp);
            DynamicComponentTypeHandle dh = world.EntityManager.GetDynamicComponentTypeHandle(global::Unity.Entities.ComponentType.ReadOnly<SampleElem>());
            UntypedBufferAccessor acc = chunks[0].GetUntypedBufferAccessor(ref dh);
            Assert.That(acc.GetElementCount(0), Is.EqualTo(1));
            Assert.That(*(int*)acc.GetUnsafeReadOnlyPtr(0), Is.EqualTo(77));
        }

        using var ecb = new Unity.Entities.EntityCommandBuffer(Allocator.Temp, PlaybackPolicy.SinglePlayback);
        ecb.AddComponent<Counter>(e);
        ecb.Playback(world.EntityManager);
        Assert.Throws<InvalidOperationException>(() => ecb.Playback(world.EntityManager));

        world.EntityManager.DestroyEntity(e);
        sh.Update(world.Unmanaged);
        Assert.That(sys.Stops, Is.EqualTo(1));

        using var marker = new ProfilerMarker("Test").Auto();
        Assert.That(UnityEngine.Hash128.Compute("studio").isValid, Is.True);
        if (Unity.Burst.Intrinsics.X86.Avx2.IsAvx2Supported)
        {
            v256 a = Unity.Burst.Intrinsics.X86.Avx.mm256_set1_ps(2f);
            v256 b = Unity.Burst.Intrinsics.X86.Avx.mm256_set1_ps(3f);
            v256 c = Unity.Burst.Intrinsics.X86.Avx.mm256_add_ps(a, b);
            Assert.That(c.Float0, Is.EqualTo(5f));
            Assert.That(c.Float7, Is.EqualTo(5f));
        }
    }

    [Test]
    public void XxHash3Hash64MatchesUnity7AndCoversAllLengths()
    {
        byte* studio = stackalloc byte[6] { (byte)'s', (byte)'t', (byte)'u', (byte)'d', (byte)'i', (byte)'o' };
        var hStudio = xxHash3.Hash64(studio, 6);
        ulong packed = hStudio.x | ((ulong)hStudio.y << 32);
        Assert.That(packed, Is.EqualTo(0xAFCB27F54912045CUL));

        int[] lengths = { 0, 2, 12, 48, 200, 300 };
        byte[] buf = new byte[300];
        for (int i = 0; i < buf.Length; i++) buf[i] = (byte)(i * 37 + 13);
        fixed (byte* p = buf)
        {
            var seen = new HashSet<ulong>();
            foreach (int len in lengths)
            {
                var h0 = xxHash3.Hash64(p, len);
                var h0Again = xxHash3.Hash64(p, len);
                Assert.That(h0, Is.EqualTo(h0Again));
                ulong v0 = h0.x | ((ulong)h0.y << 32);
                Assert.That(seen.Add(v0), Is.True);

                var hSeed = xxHash3.Hash64(p, len, new Unity.Mathematics.uint2(0x12345678u, 0x9ABCDEF0u));
                ulong vSeed = hSeed.x | ((ulong)hSeed.y << 32);
                Assert.That(vSeed, Is.Not.EqualTo(v0));
            }
        }
    }
}
