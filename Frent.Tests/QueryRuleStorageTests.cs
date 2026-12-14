using Frent.Components;
using Frent.Core;
using Frent.Systems;

namespace Frent.Tests;

internal partial class QueryRuleStorageTests
{
    internal partial struct Include : ISparseComponent;
    internal partial struct Exclude : ISparseComponent;

    [Test]
    public void RulesContinueFilteringNewArchetypesAndSparseChanges()
    {
        using var world = new World();
        var dense = world.CreateQuery([Rule.HasComponent(Component<int>.ID)]);
        var sparse = world.CreateQuery([Rule.HasComponent(Component<Include>.ID), Rule.NotComponent(Component<Exclude>.ID)]);
        var mixed = world.CreateQuery([
            Rule.HasComponent(Component<Include>.ID),
            Rule.HasComponent(Component<int>.ID),
            Rule.NotComponent(Component<Exclude>.ID),
            Rule.IncludeDisabledRule]);

        var enabled = world.Create(1, new Include());
        var disabled = world.Create(2, new Include());
        disabled.Tag<Disable>();
        var other = world.Create("other", new Include());
        var excluded = world.Create(3, new Include(), new Exclude());

        CollectionAssert.AreEquivalent(new[] { enabled, excluded }, Read(dense));
        CollectionAssert.AreEquivalent(new[] { enabled, other }, Read(sparse));
        CollectionAssert.AreEquivalent(new[] { enabled, disabled }, Read(mixed));
        excluded.Remove<Exclude>();
        CollectionAssert.AreEquivalent(new[] { enabled, disabled, excluded }, Read(mixed));
    }

    private static List<Entity> Read(Query query)
    {
        List<Entity> result = [];
        foreach (var entity in query.EnumerateWithEntities())
            result.Add(entity);
        return result;
    }
}
