using Frent.Core;
namespace Frent.Tests;
public class SharedTransitionKeyTests
{
    private struct Anchor<T>;
    private struct Marker;
    [TestCase(false)]
    [TestCase(true)]
    public void SameTransitionIdUsesEachSourceArchetype(bool reverse)
    {
        Type[] keys = new[] { typeof(byte), typeof(sbyte), typeof(short), typeof(ushort), typeof(int),
            typeof(uint), typeof(long), typeof(ulong), typeof(float), typeof(double), typeof(char),
            typeof(decimal) }.Select(t => typeof(Anchor<>).MakeGenericType(t)).ToArray();
        Component.RegisterComponent<int>();
        using var w0 = new World();
        using var w1 = new World();
        (Entity Entity, object Anchor)[][] rows = [new (Entity, object)[12], new (Entity, object)[12]];
        for (int d = 0; d < 12; d++)
            for (int w = 0; w < 2; w++)
            {
                int i = (w == 0) == reverse ? 11 - d : d;
                object anchor = new();
                var entity = (w == 0 ? w0 : w1).Create(anchor);
                Assert.That(entity.Tag(keys[i]), Is.True);
                rows[w][i] = (entity, anchor);
            }

        for (int p = 0; p < 8; p++)
            for (int d = 0; d < 12; d++)
                for (int w = 0; w < 2; w++)
                {
                    int i = ((w == 0) == ((p & 1) != 0)) == reverse ? d : 11 - d;
                    var (e, anchor) = rows[w][i];
                    int payload = 1 + i + 16 * w + 32 * p;
                    e.AddAs(typeof(int), payload);
                    Check(keys[i], e, anchor, p, w, 0);
                    Assert.That(e.Get<int>(), Is.EqualTo(payload));
                    Assert.That(e.Tag(typeof(Marker)), Is.True);
                    Check(keys[i], e, anchor, p, w, 1);
                    Assert.That(e.Get<int>(), Is.EqualTo(payload));
                    e.Remove(typeof(int));
                    Check(keys[i], e, anchor, p, w, 2);
                    Assert.That(e.Has<int>(), Is.False);
                    Assert.That(e.Tagged<Marker>(), Is.True);
                    Assert.That(e.Untag(typeof(Marker)), Is.True);
                    Check(keys[i], e, anchor, p, w, 3);
                    Assert.That(e.Tagged<Marker>(), Is.False);
                }
    }

    private static void Check(Type key, Entity e, object anchor, int pass, int world, int operation)
    {
        Assert.That(e.Tagged(key), Is.True, $"pass={pass} world={world} op={operation} expectedTag={key}");
        Assert.That(e.Get<object>(), Is.SameAs(anchor));
    }
}
