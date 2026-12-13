using Frent.Collections;
using Frent.Components;
using Frent.Core;
using System.Runtime.CompilerServices;

namespace Frent.Tests;

internal class NativeLinkKindTests
{
    internal struct First : ILink;
    internal struct Second : ILink;
    internal struct Third : ILink;
    internal struct Fourth : ILink;
    internal struct Fifth : ILink;

    [Test]
    public void InlineAndOverflowKindsSurviveOuterGrowthAndResetOnReuse()
    {
        Assert.That(RuntimeHelpers.IsReferenceOrContainsReferences<NativeLinkKinds>(), Is.False);
        using World world = new();
        var a = world.Create(1);
        var b = world.Create(2);
        LinkID[] kinds = [Link<First>.ID, Link<Second>.ID, Link<Third>.ID, Link<Fourth>.ID, Link<Fifth>.ID];
        foreach (var kind in kinds) a.Link(kind, b);

        for (int i = 0; i < 512; i++)
            world.Create(i).Link<First>(world.Create(-i));

        a.Add(4L);
        b.Add(3L);
        foreach (var kind in kinds)
        {
            Assert.That(a.HasOutgoingLink(kind, b), Is.True);
            Assert.That(b.HasIncomingLink(kind), Is.True);
            Assert.That(a.TryLink(kind, b), Is.False);
        }

        a.Delete();
        foreach (var kind in kinds)
            Assert.That(b.HasIncomingLink(kind), Is.False);
        var reused = world.Create(3);
        reused.Link<First>(b);
        Assert.That(reused.HasOutgoingLink<First>(b), Is.True);
        for (int i = 1; i < kinds.Length; i++)
            Assert.That(reused.HasOutgoingLink(kinds[i]), Is.False);
    }
}
