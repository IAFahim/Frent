using Frent.Native;
using Frent.Native.UnityBridge;
using Frent.Native.UnityBridge.EditorTests;
using NUnit.Framework;
using Unity.Burst;
using Unity.Jobs;

[assembly: RegisterGenericJobType(typeof(ForEachJob<CountRowExecutes, EditorTestExecutes, EditorTestKernelRows>))]
[assembly: RegisterGenericJobType(typeof(ForEachKernelJob<CountRowExecutes, CountKernelRows, EditorTestExecutes, EditorTestKernelRows>))]

namespace Frent.Native.UnityBridge.EditorTests
{
    public struct EditorTestExecutes { public int Count; }

    public struct EditorTestKernelRows { public int Count; }

    public struct CountRowExecutes : IForEach<EditorTestExecutes, EditorTestKernelRows>
    {
        public int Add;

        public void Execute(ref EditorTestExecutes executes, ref EditorTestKernelRows kernelRows) => executes.Count += Add;
    }

    /// <summary>Written by hand here, by Frent.Native.Generator in a project: blocks of 8 rows, the rest go through Execute.</summary>
    public unsafe struct CountKernelRows : IForEachKernel<CountRowExecutes, EditorTestExecutes, EditorTestKernelRows>
    {
        public int Rows([NoAlias] ref CountRowExecutes job, [NoAlias] EditorTestExecutes* rows1, [NoAlias] EditorTestKernelRows* rows2, int rowCount)
        {
            int done = rowCount & ~7;
            for (int row = 0; row < done; row++)
                rows2[row].Count += job.Add;
            return done;
        }
    }

    public sealed class ForEachKernelEditModeTests
    {
        [Test]
        public void ScheduleForEachRunsARegisteredKernelAndExecuteForTheRowsItLeaves()
        {
            BurstForEachKernels.Register<CountRowExecutes, CountKernelRows, EditorTestExecutes, EditorTestKernelRows>();
            FrentUnityAllocator allocator = new FrentUnityAllocator();
            NativeWorld world = allocator.CreateWorld(64);
            try
            {
                const int entityCount = 5003;
                Entity[] entities = new Entity[entityCount];
                for (int i = 0; i < entityCount; i++)
                    entities[i] = world.CreateEntity(new EditorTestExecutes(), new EditorTestKernelRows());
                NativeQuery query = world.Query().With<EditorTestExecutes>().With<EditorTestKernelRows>().Build();

                query.ScheduleForEach<CountRowExecutes, EditorTestExecutes, EditorTestKernelRows>(new CountRowExecutes { Add = 3 }, world).Complete();

                int kernelRowsExpected = 0, kernelRows = 0;
                for (int i = 0; i < query.UpdateChunkCache(); i++)
                    kernelRowsExpected += query.GetChunk(i).Count & ~7;
                for (int i = 0; i < entityCount; i++)
                {
                    int execute = world.GetComponent<EditorTestExecutes>(entities[i]).Count, kernel = world.GetComponent<EditorTestKernelRows>(entities[i]).Count;
                    Assert.AreEqual(3, execute + kernel, "every row is handled once, by Execute or by the kernel");
                    if (kernel != 0)
                        kernelRows++;
                }
                // without Burst your own Execute runs for every row, so that breakpoints in it work
                Assert.AreEqual(BurstCompiler.IsEnabled ? kernelRowsExpected : 0, kernelRows);
            }
            finally
            {
                FrentJobSafety.DisposeWorld(ref world);
            }
        }
    }
}
