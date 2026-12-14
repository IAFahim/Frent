using Frent.Components;

namespace Frent.Tests;

internal class LinkIdReuseTests
{
    internal struct ReuseLink : ILink;
    internal struct OtherLink : ILink;

    [Test]
    public void RecycledLinkIdsPreserveLifoAcrossNativeRowGrowth()
    {
        using World world = new();
        var ids = new int[65];
        for (int i = 0; i < ids.Length; ++i)
        {
            ids[i] = world.CreateLinkID();
            world.RememberAssociatedLinkKind(ids[i], Frent.Core.Link<ReuseLink>.ID);
        }
        foreach (int id in ids)
            world.RecycleLinkID(id);
        for (int i = ids.Length - 1; i >= 0; --i)
        {
            int id = world.CreateLinkID();
            Assert.That(id, Is.EqualTo(ids[i]));
            Assert.That(world.AssociatedLinkCount(id), Is.Zero);
            world.RememberAssociatedLinkKind(id, Frent.Core.Link<OtherLink>.ID);
            Assert.That(world.AssociatedLinkKind(id, 0), Is.EqualTo(Frent.Core.Link<OtherLink>.ID));
        }
        Assert.That(world.CreateLinkID(), Is.EqualTo(ids[^1] + 1));
    }

    [Test]
    public void ReusingDeletedLinkRowsDoesNotRestoreOldEdges()
    {
        using World world = new();
        var sink = world.Create(0);
        var prior = new Entity[34];
        for (int i = 0; i < prior.Length; ++i)
        {
            prior[i] = world.Create(i);
            prior[i].Link<ReuseLink>(sink);
        }
        foreach (var entity in prior)
            entity.Delete();
        Assert.That(sink.HasIncomingLink<ReuseLink>(), Is.False);

        foreach (var _ in prior)
        {
            var entity = world.Create(1);
            entity.Link<OtherLink>(sink);
            Assert.That(entity.HasOutgoingLink<OtherLink>(sink), Is.True);
            Assert.That(entity.HasOutgoingLink<ReuseLink>(), Is.False);
        }
        Assert.That(sink.HasIncomingLink<OtherLink>(), Is.True);
    }
}
