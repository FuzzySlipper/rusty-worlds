using RustyWorlds.Settling;

namespace RustyWorlds.Tests.Settling;

public sealed class SettledTests
{
    private const float Second = 1 / 60f;
    private static readonly Passage Chair = new(2.3f, 2.2f);

    private static void Go(ref Settled one, bool wants, float seconds, bool ready = true, float each = Second)
    {
        for (int i = 0; i < MathF.Round(seconds / each); i++) one.Step(wants, ready, Chair, each);
    }

    [Fact]
    public void TheySitDownStaySeatedAndGetUp()
    {
        Settled one = new();
        Go(ref one, true, 1);
        Assert.Equal(Settles.GetsIn, one.Stage);
        Assert.Equal(1 / 2.3f, one.Into, .01f);
        Go(ref one, true, 1.5f);
        Assert.Equal(Settles.In, one.Stage);
        Go(ref one, true, 100);
        Assert.Equal(Settles.In, one.Stage);
        Go(ref one, false, 1.1f);
        Assert.Equal((Settles.GetsOut, true), (one.Stage, one.IsAt));
        Assert.Equal(.5f, one.Into, .01f);
        Go(ref one, false, 1.2f);
        Assert.Equal(Settles.Out, one.Stage);
    }

    [Fact]
    public void NobodySitsDownBeforeTheyStandRight()
    {
        Settled one = new();
        Go(ref one, true, 5, ready: false);
        Assert.False(one.IsAt);
    }

    [Fact]
    public void WhoeverThinksBetterOfItEarlyGoesBackAndLateSitsFirst()
    {
        Settled early = new(), late = new();
        Go(ref early, true, .6f);
        Go(ref early, false, .7f);
        Assert.Equal(Settles.Out, early.Stage);
        Go(ref late, true, 1.8f);
        float before = late.Into;
        Go(ref late, false, .2f);
        Assert.True(late.Stage == Settles.GetsIn && late.Into > before);
        Go(ref late, false, .5f);
        Assert.Equal(Settles.GetsOut, late.Stage);
    }

    /// <summary>A stage may end anywhere, but how much is to be seen never leaps.</summary>
    [Fact]
    public void ItTakesAsLongInPicturesOfAnyLength()
    {
        Settled often = new(), seldom = new();
        Go(ref often, true, 3);
        Go(ref often, false, 1, each: 1 / 100f);
        Go(ref seldom, true, 3, each: .5f);
        Go(ref seldom, false, 1, each: .25f);
        Assert.Equal(often.Stage, seldom.Stage);
        Assert.Equal(often.Into, seldom.Into, .001f);
    }

    [Fact]
    public void WhileTheWorldWaitsNobodyMoves()
    {
        Settled one = new();
        Go(ref one, true, 1);
        float before = one.Into;
        one.Step(false, true, Chair, 0);
        Assert.Equal((Settles.GetsIn, before), (one.Stage, one.Into));
    }

    [Fact]
    public void PiecesArePlayedToTheirEndAndNoneFollowsItself()
    {
        Repertoire counter = new(new(7, 2.6f, 3, 2, 4), new(8, 2.8f), new(9, 2.8f));
        foreach (ulong who in (ulong[])[1, 2, 3])
        {
            Repertoire.At at = default;
            counter.Step(ref at, who, 0);
            (int does, float into, HashSet<int> seen, int changes) = (at.Does, at.Into, [], 0);
            for (int i = 0; i < 60 * 120; i++)
            {
                counter.Step(ref at, who, Second);
                seen.Add(at.Does);
                if (at.Does != does)
                {
                    changes++;
                    Assert.True(into > .98f, $"{does} was broken off at {into:0.00}.");
                }
                (does, into) = (at.Does, at.Into);
            }
            Assert.Equal([7, 8, 9], seen.Order());
            Assert.InRange(changes, 15, 40);
        }
    }

    [Fact]
    public void TwoBesideEachOtherDontDoItInStepAndOneDoesTheSameEachTime()
    {
        Repertoire counter = new(new(0, 2, 1, 1, 3), new(1, 3));
        (int, float)[] Plays(ulong who)
        {
            Repertoire.At at = default;
            List<(int, float)> all = [];
            for (int i = 0; i < 600; i++)
            {
                counter.Step(ref at, who, Second);
                all.Add((at.Does, at.Into));
            }
            return [.. all];
        }
        Assert.Equal(Plays(5), Plays(5));
        Assert.True(Plays(5).Zip(Plays(6)).Count(both => both.First == both.Second) < 60);
    }

    [Fact]
    public void TwoWhoStandTogetherSpeakByTurnsAndNeverAtOnce()
    {
        Exchange talk = new();
        (int one, int other, int nobody) = (0, 0, 0);
        for (double now = 0; now < 600; now += .25)
        {
            (bool speaks, bool answers) = talk.At(4, 9, now);
            Assert.Equal((answers, speaks), talk.At(9, 4, now));
            Assert.False(speaks && answers);
            if (speaks) one++;
            else if (answers) other++;
            else nobody++;
        }
        Assert.InRange(one, 600, 1300);
        Assert.InRange(other, 600, 1300);
        Assert.InRange(nobody, 200, 800);
    }
}
