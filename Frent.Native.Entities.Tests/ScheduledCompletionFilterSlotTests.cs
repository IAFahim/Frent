using System;
using System.Threading;
using NUnit.Framework;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;

namespace UnityCompatTests
{
    [NonParallelizable]
    public sealed class ScheduledCompletionFilterSlotTests
    {
        private const string Fault = "nested child failed";
        private static int before, inFilter, inHandler;

        private struct Child : IJob
        {
            public void Execute()
            {
                // Do not finish until the parent has released its slot to wait.
                // The child owns the only remaining slot (also when pumped inline).
                if (!JobThreadSlots.IsHeld || !SpinWait.SpinUntil(() => JobThreadSlots.HeldCount == 1, 10000))
                    throw new TimeoutException("parent did not release its worker slot");
                throw new InvalidOperationException(Fault);
            }
        }

        private struct Parent : IJob
        {
            public void Execute()
            {
                before = JobsUtility.ThreadIndex + 1;
                JobHandle child = new Child().Schedule();
                try { child.Complete(); }
                catch (AggregateException e) when (Observe(e)) { inHandler = JobThreadSlots.State.Slot; }
            }

            private static bool Observe(AggregateException e)
            {
                // A lazy ThreadIndex read here could acquire a second lease on a broken build.
                inFilter = JobThreadSlots.State.Slot;
                return e.InnerExceptions.Count == 1 && e.InnerException is InvalidOperationException { Message: Fault };
            }
        }

        [Test]
        public void CallerFilterSeesOriginalSlotWhenNestedCompletionThrows()
        {
            Assert.That(JobThreadSlots.HeldCount, Is.Zero);
            before = inFilter = inHandler = -1;
            JobHandle parent = new Parent().Schedule();
            Assert.That(SpinWait.SpinUntil(() => parent.IsCompleted, 20000), Is.True);
            parent.Complete();
            Assert.That(before, Is.GreaterThan(1), "must run on a worker");
            Assert.That(inHandler, Is.EqualTo(before));
            Assert.That(JobThreadSlots.HeldCount, Is.Zero);
            Assert.That(inFilter, Is.EqualTo(before), "restore the worker slot before searching caller filters");
        }
    }
}
