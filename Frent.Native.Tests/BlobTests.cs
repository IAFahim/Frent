namespace Frent.Native.Tests;

public struct CurveKey { public float Time, Value; }
public struct CurveBlob
{
    public int Version;
    public BlobArray<CurveKey> Keys;
    public BlobString Name;
    public BlobPtr<CurveMeta> Meta;
    public BlobArray<BlobArray<int>> Jagged;
    public BlobArray<BlobString> Tags;
}
public struct CurveMeta { public double Scale; public BlobArray<long> Ids; }
public struct WithBlob { public BlobAssetReference<CurveBlob> Curve; public int Extra; }

public unsafe class BlobTests : WorldTest
{
    private static BlobAssetReference<CurveBlob> Build(int keys, string name, NativeAllocator alloc, int chunkSize = BlobBuilder.DefaultChunkSize)
    {
        var b = new BlobBuilder(alloc, chunkSize);
        try
        {
            ref CurveBlob root = ref b.ConstructRoot<CurveBlob>();
            root.Version = 7;
            var k = b.Allocate(ref root.Keys, keys);
            for (int i = 0; i < keys; i++) k[i] = new CurveKey { Time = i, Value = i * 2 };
            b.AllocateString(ref root.Name, name);
            ref CurveMeta meta = ref b.Allocate(ref root.Meta);
            meta.Scale = 1.5;
            b.Construct(ref meta.Ids, new long[] { 10, 20, 30 });
            var jag = b.Allocate(ref root.Jagged, 4);
            for (int i = 0; i < 4; i++)
            {
                var row = b.Allocate(ref jag[i], i);
                for (int j = 0; j < i; j++) row[j] = i * 10 + j;
            }
            var tags = b.Allocate(ref root.Tags, 2);
            b.AllocateString(ref tags[0], "hot");
            b.AllocateString(ref tags[1], "");
            return b.CreateBlobAssetReference<CurveBlob>(alloc);
        }
        finally
        {
            b.Dispose();
        }
    }

    private static void Check(ref CurveBlob c, int keys, string name)
    {
        Assert.That(c.Version, Is.EqualTo(7));
        Assert.That(c.Keys.Length, Is.EqualTo(keys));
        for (int i = 0; i < keys; i++) Assert.That(c.Keys[i].Value, Is.EqualTo(i * 2));
        Assert.That(c.Name.ToString(), Is.EqualTo(name));
        Assert.That(c.Name.Length, Is.EqualTo(System.Text.Encoding.UTF8.GetByteCount(name)));
        Assert.That(c.Name.GetUnsafePtr()[c.Name.Length], Is.EqualTo(0), "null-terminated");
        Assert.That(c.Meta.IsValid, Is.True);
        Assert.That(c.Meta.Value.Scale, Is.EqualTo(1.5));
        Assert.That(c.Meta.Value.Ids.ToArray(), Is.EqualTo(new long[] { 10, 20, 30 }));
        Assert.That(c.Jagged.Length, Is.EqualTo(4));
        for (int i = 0; i < 4; i++)
        {
            Assert.That(c.Jagged[i].Length, Is.EqualTo(i));
            for (int j = 0; j < i; j++) Assert.That(c.Jagged[i][j], Is.EqualTo(i * 10 + j));
        }
        Assert.That(c.Jagged[0].GetUnsafePtr() == null, Is.True);
        Assert.That(c.Tags[0].ToString(), Is.EqualTo("hot"));
        Assert.That(c.Tags[1].ToString(), Is.EqualTo(""));
    }

    [TestCase(0)]
    [TestCase(5)]
    [TestCase(20000)] // bigger than half a chunk: its own builder chunk
    public void BuildAndRead(int keys)
    {
        var blob = Build(keys, "curve ä", NativeAllocator.Default);
        try
        {
            Assert.That(blob.IsCreated, Is.True);
            Check(ref blob.Value, keys, "curve ä");
            Assert.That(blob.Length, Is.GreaterThanOrEqualTo(sizeof(CurveBlob) + keys * sizeof(CurveKey)));
            Assert.That((nint)blob.GetUnsafePtr() % 16, Is.EqualTo((nint)0));
        }
        finally
        {
            blob.Dispose();
        }
        Assert.That(blob.IsCreated, Is.False);
    }

    [Test]
    public void HashIsContentBasedAndPositionIndependent()
    {
        var a = Build(100, "x", NativeAllocator.Default);
        var b = Build(100, "x", NativeAllocator.Default, chunkSize: 300); // different builder chunking, same layout
        var c = Build(100, "y", NativeAllocator.Default);
        try
        {
            Assert.That(a.Hash, Is.EqualTo(b.Hash));
            Assert.That(a.Hash, Is.Not.EqualTo(c.Hash));
            Assert.That(a != b, Is.True);
            Assert.That(new ReadOnlySpan<byte>(a.GetUnsafePtr(), a.Length).SequenceEqual(new ReadOnlySpan<byte>(b.GetUnsafePtr(), b.Length)), Is.True);
        }
        finally
        {
            a.Dispose();
            b.Dispose();
            c.Dispose();
        }
    }

    [Test]
    public void SerializeRoundTrip()
    {
        var a = Build(64, "serialized", NativeAllocator.Default);
        byte[] bytes = a.Serialize();
        Assert.That(bytes.Length, Is.EqualTo(a.SerializedSize));
        ulong hash = a.Hash;
        a.Dispose();

        var b = BlobAssetReference<CurveBlob>.Deserialize(bytes);
        try
        {
            Assert.That(b.Hash, Is.EqualTo(hash));
            Check(ref b.Value, 64, "serialized");
            // an unaligned copy of the bytes loads too
            byte* raw = stackalloc byte[bytes.Length + 1];
            bytes.AsSpan().CopyTo(new Span<byte>(raw + 1, bytes.Length));
            Assert.That(BlobAssetReference<CurveBlob>.TryDeserialize(raw + 1, bytes.Length, NativeAllocator.Default, out var c), Is.True);
            Check(ref c.Value, 64, "serialized");
            c.Dispose();
        }
        finally
        {
            b.Dispose();
        }

        // corruption, truncation and a wrong root type are refused
        byte[] bad = (byte[])bytes.Clone();
        bad[^5] ^= 1;
        Assert.Throws<ArgumentException>(() => BlobAssetReference<CurveBlob>.Deserialize(bad));
        Assert.Throws<ArgumentException>(() => BlobAssetReference<CurveBlob>.Deserialize(bytes.AsSpan(0, bytes.Length - 1).ToArray()));
        Assert.Throws<ArgumentException>(() => BlobAssetReference<CurveKey>.Deserialize(bytes));
        Assert.Throws<ArgumentException>(() => BlobAssetReference<CurveBlob>.Deserialize(new byte[3]));
    }

    [Test]
    public void BlobInComponentReadFromJob()
    {
        var blob = Build(10, "job", NativeAllocator.Default);
        try
        {
            for (int i = 0; i < 1000; i++) World.CreateEntity(new WithBlob { Curve = blob, Extra = i });
            var job = new SumKeys();
            World.Query().With<WithBlob>().Build().ScheduleParallelForEach<SumKeys, WithBlob>(job, new ScheduleOptions { MinItemsPerThread = 64 });
            var check = new SumKeys();
            World.Query().With<WithBlob>().Build().ForEach<SumKeys, WithBlob>(ref check);
            Assert.That(check.Total, Is.EqualTo(1000 * 90f));
        }
        finally
        {
            blob.Dispose();
        }
    }

    private struct SumKeys : IForEach<WithBlob>
    {
        public float Total;
        public void Execute(ref WithBlob w)
        {
            ref CurveBlob c = ref w.Curve.Value;
            for (int i = 0; i < c.Keys.Length; i++) Total += c.Keys[i].Value;
        }
    }

    [Test]
    public void CreateFromValueAndBuilderMisuse()
    {
        var v = BlobAssetReference<CurveKey>.Create(new CurveKey { Time = 1, Value = 2 }, NativeAllocator.Default);
        Assert.That(v.Value.Value, Is.EqualTo(2));
        Assert.That(v.Length, Is.EqualTo(sizeof(CurveKey)));
        v.Dispose();
        v.Dispose(); // a second dispose of the same handle is a no-op

        var b = new BlobBuilder(NativeAllocator.Default);
        try
        {
            Assert.Throws<InvalidOperationException>(() => b.CreateBlobAssetReference<CurveBlob>(NativeAllocator.Default));
            b.ConstructRoot<CurveBlob>();
            Assert.Throws<InvalidOperationException>(() => b.ConstructRoot<CurveBlob>());
            Assert.Throws<InvalidOperationException>(() => b.CreateBlobAssetReference<CurveKey>(NativeAllocator.Default));
            Assert.Throws<ArgumentException>(() =>
            {
                CurveBlob outside = default;
                b.Allocate(ref outside.Keys, 3);
            }, "a field outside the builder's memory");
        }
        finally
        {
            b.Dispose();
        }
    }

    [Test]
    public void ManySmallAllocationsPatchCorrectly()
    {
        // a real stress: 3000 pointers, each to its own small allocation, built with a tiny chunk size
        var builder = new BlobBuilder(NativeAllocator.Default, 256);
        try
        {
            ref PtrList r = ref builder.ConstructRoot<PtrList>();
            var items = builder.Allocate(ref r.Items, 3000);
            for (int i = 0; i < 3000; i++) builder.Allocate(ref items[i]) = i * 3L;
            var result = builder.CreateBlobAssetReference<PtrList>(NativeAllocator.Default);
            for (int i = 0; i < 3000; i++) Assert.That(result.Value.Items[i].Value, Is.EqualTo(i * 3L));
            result.Dispose();
        }
        finally
        {
            builder.Dispose();
        }
    }

    public struct PtrList { public BlobArray<BlobPtr<long>> Items; }
}
