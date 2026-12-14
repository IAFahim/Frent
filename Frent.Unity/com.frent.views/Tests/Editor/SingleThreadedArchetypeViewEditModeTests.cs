using System.Collections.Generic;
using Frent;
using Frent.Unmanaged;
using Frent.Unmanaged.UnityBridge;
using Frent.Unmanaged.UnityBridge.EditorTests;
using NUnit.Framework;
using Unity.Jobs;

[assembly: RegisterGenericJobType(typeof(ArchetypeViewJob<NumberRowsAcrossArchetypes>))]

namespace Frent.Unmanaged.UnityBridge.EditorTests
{
    /// <summary>Numbers rows from one running count, so a second job copy (a count restarting at 1) shows as a repeat.</summary>
    public unsafe struct NumberRowsAcrossArchetypes : INativeArchetypeJob
    {
        public int RowsNumberedSoFar;
        public int ArchetypesVisited;

        public void Execute(in NativeArchetypeView archetype)
        {
            NativeArchetypeView rows = archetype;
            ViewTestStamp* stamps = rows.GetComponents<ViewTestStamp>(0);
            for (int row = 0; row < rows.Count; row++)
                stamps[row].EntityIdPlusOne = ++RowsNumberedSoFar;
            ArchetypesVisited++;
        }
    }

    /// <summary>The single-threaded IJob path over a view: <see cref="ArchetypeViewJob{TJob}"/>.</summary>
    public sealed class SingleThreadedArchetypeViewEditModeTests
    {
        [Test]
        public void SingleThreadedArchetypeJobNumbersRowsAcrossArchetypesWithOneJobCopy()
        {
            using (World world = new World())
            {
                List<Entity> spawned = new List<Entity>();
                for (int i = 0; i < 3000; i++)
                {
                    spawned.Add(i % 3 == 0
                        ? world.Create(new ViewTestStamp())
                        : i % 3 == 1
                            ? world.Create(new ViewTestStamp(), new ViewTestHealth())
                            : world.Create(new ViewTestStamp(), new ViewTestPosition()));
                }

                NativeQueryView view = world.CreateQuery().With<ViewTestStamp>().Build().CreateNativeView<ViewTestStamp>();
                try
                {
                    Assert.IsTrue(view.ArchetypeCount >= 3, "the test needs several archetypes");
                    view.ScheduleArchetypesSingleThreaded(new NumberRowsAcrossArchetypes()).Complete();

                    bool[] numberSeen = new bool[spawned.Count + 1];
                    foreach (Entity entity in spawned)
                    {
                        int number = entity.Get<ViewTestStamp>().EntityIdPlusOne;
                        Assert.IsTrue(number >= 1 && number <= spawned.Count, "every row is numbered from one running count");
                        Assert.IsFalse(numberSeen[number], "no number repeats, so one job copy ran over all archetypes");
                        numberSeen[number] = true;
                    }

                    NumberRowsAcrossArchetypes counted = new NumberRowsAcrossArchetypes();
                    view.RunArchetypesSingleThreaded(ref counted);
                    Assert.AreEqual(spawned.Count, counted.RowsNumberedSoFar, "the final job state comes back to the caller");
                    Assert.AreEqual(view.ArchetypeCount, counted.ArchetypesVisited);
                }
                finally
                {
                    view.Dispose();
                }
            }
        }
    }
}
