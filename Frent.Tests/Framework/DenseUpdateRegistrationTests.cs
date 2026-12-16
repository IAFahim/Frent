using Frent.Components;
using Frent.Core;
using Frent.Updating;
using static NUnit.Framework.Assert;

namespace Frent.Tests.Framework;

internal partial class DenseUpdateRegistrationTests
{
    [Test]
    public void UnusedDenseTypesDoNotAllocatePerWorld()
    {
        _ = Component<Later>.ID;
        Measure<Common>();
        Measure<Extended>();
        long common = Measure<Common>();
        long extended = Measure<Extended>();
        That(extended, Is.LessThanOrEqualTo(common));

        static long Measure<T>() where T : UpdateTypeAttribute
        {
            using World world = new();
            Entity existing = world.Create(new Present());
            long before = GC.GetAllocatedBytesForCurrentThread();
            world.Update<T>();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            That(existing.Get<Present>().Count, Is.EqualTo(1));
            return bytes;
        }
    }

    [Test]
    public void LateArchetypesKeepMethodOrderAndFilters()
    {
        using World world = new();
        world.Update<Extended>();
        world.Update(exclusiveUpdate: true);
        world.Update();

        Entity plain = world.Create(new Later(), 1, 1f);
        Entity eligible = world.Create(new Later(), 1, 1f);
        eligible.Tag<Eligible>();
        world.Update<Extended>();
        That(plain.Get<Later>().Trace, Is.EqualTo(1));
        That(eligible.Get<Later>().Trace, Is.EqualTo(13));
        world.Update(exclusiveUpdate: true);
        That(plain.Get<Later>().Trace, Is.EqualTo(12));
        That(eligible.Get<Later>().Trace, Is.EqualTo(132));
        world.Update();
        That(plain.Get<Later>().Trace, Is.EqualTo(1212));
        That(eligible.Get<Later>().Trace, Is.EqualTo(132123));
    }

    [Test]
    public void MissingDependencyUsesOriginalMethodIndex()
    {
        using World world = new();
        world.Update<Extended>();
        Entity entity = world.Create(new Later());
        entity.Tag<Eligible>();
        var failure = Throws<MissingComponentException>(world.Update<Extended>);
        That(failure!.InvalidEntity, Is.EqualTo(entity));
        That(failure.ComponentType, Is.EqualTo(typeof(Later)));
        That(failure.MissingComponent, Is.EqualTo(typeof(float)));

        entity.Add(1f);
        world.Update<Extended>();
        That(entity.Get<Later>().Trace, Is.EqualTo(113));
    }

    private class Common : UpdateTypeAttribute;
    private class Extended : UpdateTypeAttribute;
    private struct Eligible;

    private partial struct Present : IUpdate
    {
        public int Count;

        [Common, Extended]
        public void Update() => Count++;
    }

    private partial struct Later : IUpdate, IUpdate<int>, IUpdate<float>
    {
        public int Trace;

        [Extended]
        public void Update() => Trace = Trace * 10 + 1;

        public void Update(ref int _) => Trace = Trace * 10 + 2;

        [Extended, IncludesTags(typeof(Eligible))]
        public void Update(ref float _) => Trace = Trace * 10 + 3;
    }
}
