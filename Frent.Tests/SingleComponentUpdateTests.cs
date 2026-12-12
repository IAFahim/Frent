using Frent.Components;
using Frent.Core;
using Frent.Updating;
using NUnit.Framework;

namespace Frent.Tests;

internal class SingleComponentUpdateTests
{
    [TestCase(0, false), TestCase(1, false), TestCase(2, false), TestCase(3, false)]
    [TestCase(0, true), TestCase(1, true), TestCase(2, true), TestCase(3, true)]
    public void TargetedUpdateRunsEachMatchingMethodOnce(int tags, bool warm)
    {
        using var world = new World();
        if (warm) world.UpdateComponent(Component<SingleTargetProbe>.ID);
        var entity = world.Create(new SingleTargetProbe(), 0, 0L);
        if ((tags & 1) != 0) entity.Tag<SingleTargetA>();
        if ((tags & 2) != 0) entity.Tag<SingleTargetB>();
        world.UpdateComponent(Component<SingleTargetProbe>.ID);
        int trace = entity.Get<SingleTargetProbe>().Trace;
        Assert.That(trace, tags switch
        {
            0 => Is.EqualTo(1),
            1 => Is.EqualTo(12),
            2 => Is.EqualTo(13),
            _ => (NUnit.Framework.Constraints.IResolveConstraint)Is.AnyOf(123, 132)
        });
    }
}

internal struct SingleTargetA;
internal struct SingleTargetB;
internal struct SingleTargetProbe : IUpdate, IUpdate<int>, IUpdate<long>
{
    public int Trace;
    public void Update() => Trace = Trace * 10 + 1;
    [IncludesTags(typeof(SingleTargetA))] public void Update(ref int _) => Trace = Trace * 10 + 2;
    [IncludesTags(typeof(SingleTargetB))] public void Update(ref long _) => Trace = Trace * 10 + 3;
}
