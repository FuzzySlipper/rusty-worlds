using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Settling;
using Xunit;

namespace Crossroads.Tests.Bodily;

/// <summary>That the faces of the shipped bodies blink, talk and sleep, over the real Engine. It takes the shapes and doesn't say what it makes of them, so that is for pictures.</summary>
public sealed class FacesTests
{
    private const float Second = 1 / 60f;

    private static void With(Action<Bodies, BoxWorld, string[]> play)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            play(bodies, world, [.. table.People.GroupBy(one => one.Value, one => one.Key).Select(those => those.First())]);
        });
    }

    [Theory]
    [InlineData(nameof(Move.Idle))]
    [InlineData(nameof(Move.Listen))]
    [InlineData(nameof(Move.Talk))]
    [InlineData(nameof(Move.Lie))]
    public void EverybodyBlinksWhoeverTalksMovesTheirMouthAndWhoeverSleepsHasTheirEyesShut(string named) => With((bodies, world, people) =>
    {
        Move move = Enum.Parse<Move>(named);
        (float Least, float Most, float Mouth)[] seen = [.. people.Select(_ => (1f, 0f, 0f))];
        for (int step = 0; step < 60 * 14; step++)
        {
            for (int i = 0; i < people.Length; i++) bodies.Show((ulong)i, people[i], move, new(i * .8f, 0, 0), 0, step * (double)Second);
            world.Publish();
            for (int i = 0; i < people.Length; i++)
            {
                (float left, float right, float open, float round) = bodies.FaceOf((ulong)i)!.Value;
                Assert.Equal(left, right);
                if (step > 60 * 3) seen[i] = (MathF.Min(seen[i].Least, left), MathF.Max(seen[i].Most, left), MathF.Max(seen[i].Mouth, MathF.Max(open, round)));
            }
        }
        Assert.All(seen, one => Assert.Equal((move == Move.Lie ? 1 : 0, true, move == Move.Talk), (one.Least, one.Most > .95f, one.Mouth > .4f)));
        if (move != Move.Talk) Assert.All(seen, one => Assert.Equal(0, one.Mouth));
    });

    [Fact]
    public void WhoeverTalksOnTheirSeatMovesTheirMouthToo() => With((bodies, world, people) =>
    {
        float mouth = 0;
        Settled sits = default;
        sits.Put(Settles.In);
        for (int step = 0; step < 60 * 6; step++)
        {
            bodies.Show(1, people[0], new Seated(new(0, .45f, 0), 0, sits), new(0, 0, -.4f), step * (double)Second, gestures: Move.Talk);
            world.Publish();
            mouth = MathF.Max(mouth, bodies.FaceOf(1)!.Value.Open);
        }
        Assert.InRange(mouth, .4f, 1);
    });

    [Fact]
    public void WhoeverSpeaksWithTheirHandsAtSomethingElseMovesTheirMouthForAsLongAsTheySpeak() => With((bodies, world, people) =>
    {
        foreach (Move move in (Move[])[Move.Lifts, Move.Hammers, Move.Wipes])
        {
            float said = 0, after = 0;
            for (int step = 0; step < 60 * 6; step++)
            {
                double now = (int)move * 100 + step * (double)Second;
                bodies.Show(1, people[0], move, default, 0, now, into: step / 360f);
                if (step < 90) bodies.Speaks(1);
                world.Publish();
                (_, _, float open, float round) = bodies.FaceOf(1)!.Value;
                if (step < 90) said = MathF.Max(said, MathF.Max(open, round));
                else if (step > 90 + 60) after = MathF.Max(after, MathF.Max(open, round));
            }
            Assert.InRange(said, .3f, 1);
            Assert.Equal(0, after);
        }
    });

    [Fact]
    public void NobodyAsksForAFaceThatIsTooFarAwayToBeSeen() => With((bodies, world, people) =>
    {
        // At 14 m they still have the body with a face, and past 18 m they don't.
        for (int step = 0; step < 60 * 14; step++)
        {
            bodies.Show(1, people[0], Move.Talk, new(14, 0, 0), 0, step * (double)Second);
            bodies.Show(2, people[0], Move.Talk, new(40, 0, 0), 0, step * (double)Second);
            world.Publish();
            Assert.Equal((0, 0, 0, 0), bodies.FaceOf(1));
            Assert.Null(bodies.FaceOf(2));
        }
        // Whoever slept all the while has their eyes shut on the first picture on which one sees them.
        for (int step = 0; step < 2; step++)
        {
            bodies.SeenFrom = new(step * 14, 0, 0);
            bodies.Show(3, people[1], Move.Lie, new(14, 0, 0), 0, 1000 + step * 60);
            world.Publish();
        }
        Assert.Equal(1, bodies.FaceOf(3)!.Value.Left);
    });

    [Fact]
    public void AFaceMakesNoGarbage() => With((bodies, world, people) =>
    {
        int step = 0;
        Memory.None(() =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int end = step + 60 * 8; step < end; step++)
            {
                for (int i = 0; i < people.Length; i++) bodies.Show((ulong)i, people[i], i % 2 == 0 ? Move.Talk : Move.Idle, new(i, 0, 0), 0, step * (double)Second);
                world.Publish();
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
    });
}
