using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Settling;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Settling;

public sealed class GivingTests
{
    private const float Second = 1 / 60f;
    private static readonly Gift Loaf = new(.8f, .6f, 5);

    /// <summary>A game in which one has a loaf for another, and each of them needs some seconds to where they meet.</summary>
    private sealed class Lane(float giver, float taker)
    {
        internal Giving Two;
        internal bool Wants = true, Kept, IsTakers;
        internal float Giver = giver, Taker = taker;
        internal int Went;
        internal readonly List<Gives> Was = [Gives.Nothing];

        internal void Go(float seconds)
        {
            for (int i = 0; i < MathF.Round(seconds / Second); i++)
            {
                (Giver, Taker) = (Giver - Second, Taker - Second);
                float before = Two.Into;
                Gives was = Two.Stage;
                if (Two.Step(Loaf, Wants, Giver <= 0, Taker <= 0, Kept, Second)) (IsTakers, Wants, Went) = (true, false, Went + 1);
                // Hands never jump: they go on from where they were, and what is reached out is what is drawn back.
                Assert.InRange(MathF.Abs(Out(Two.Stage, Two.Into) - Out(was, before)), 0, Second / .6f + 1e-3f);
                if (Was[^1] != Two.Stage) Was.Add(Two.Stage);
            }
        }

        private static float Out(Gives stage, float into) => stage switch { Gives.Reaches => into, Gives.DrawsBack => 1 - into, _ => 0 };
    }

    [Fact]
    public void TheyReachOutWhenBothAreThereAndItGoesOverOnce()
    {
        Lane lane = new(1, 3);
        lane.Go(2.9f);
        Assert.Equal((Gives.Comes, false), (lane.Two.Stage, lane.Two.IsBusy));
        lane.Go(.8f);
        Assert.True(lane is { Two: { Stage: Gives.Reaches, IsBusy: true }, IsTakers: false });
        lane.Go(3);
        Assert.Equal([Gives.Nothing, Gives.Comes, Gives.Reaches, Gives.DrawsBack, Gives.Nothing], lane.Was);
        Assert.Equal((true, 1, false), (lane.IsTakers, lane.Went, lane.Two.Meets));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhoeverWaitsInVainGivesItUpAndKeepsTheThing(bool giverWaits)
    {
        Lane lane = new(giverWaits ? 0 : 100, giverWaits ? 100 : 0);
        lane.Go(4.8f);
        Assert.True(lane.Two is { Stage: Gives.Comes, GaveUp: false });
        lane.Go(10);
        Assert.True(lane is { Two: { Meets: false, GaveUp: true }, IsTakers: false });
        // When the game wants it again later, they try again.
        (lane.Wants, lane.Giver, lane.Taker) = (false, 1, 1);
        lane.Go(.5f);
        lane.Wants = true;
        lane.Go(4);
        Assert.True(lane is { Went: 1, Two: { Meets: false, GaveUp: false } });
    }

    [Fact]
    public void NobodyWaitsForWhoeverIsOnTheWayAsLongAsBothAre()
    {
        Lane lane = new(30, 31);
        lane.Go(35);
        Assert.Equal(1, lane.Went);
    }

    [Fact]
    public void WhoeverIsCalledAwayTakesTheirHandBackFirstAndTheThingStaysWhereItWas()
    {
        Lane lane = new(0, 0);
        lane.Go(.5f);
        Assert.Equal(Gives.Reaches, lane.Two.Stage);
        lane.Wants = false;
        lane.Go(.3f);
        Assert.True(lane.Two.IsBusy);
        lane.Go(.4f);
        Assert.True(lane is { Went: 0, IsTakers: false, Two.Meets: false });
    }

    [Fact]
    public void WhoeverIsSpokenToLowersTheirHandAndTheyGoOnAfterwards()
    {
        Lane lane = new(0, 0);
        lane.Go(.5f);
        lane.Kept = true;
        lane.Go(9);
        Assert.True(lane is { Went: 0, Two: { Stage: Gives.Comes, GaveUp: false } });
        lane.Kept = false;
        lane.Go(2);
        Assert.True(lane is { Went: 1, IsTakers: true });
    }

    [Fact]
    public void OnceItHasGoneOverTheyDrawBackWhateverHappens()
    {
        Lane lane = new(0, 0);
        lane.Go(.9f);
        Assert.Equal((Gives.DrawsBack, 1), (lane.Two.Stage, lane.Went));
        lane.Kept = true;
        lane.Go(.7f);
        Assert.False(lane.Two.Meets);
    }

    [Fact]
    public void TwoGoOnFromASaveWhereTheyWere()
    {
        Giving two = default;
        two.Put(Gives.Reaches, .75f);
        int steps = 1;
        while (!two.Step(Loaf, true, true, true, false, Second)) steps++;
        Assert.InRange(steps * Second, .2f, .24f);
    }

    [Fact]
    public void WhoeverWaitsWaitsAsLongWithASaveInBetweenAndDoesNotBeginAgainAfterwards()
    {
        Gift gift = Loaf with { Waits = 5 };
        Giving straight = default, saved = default;
        int ends = 0;
        for (int step = 1; step <= 60 * 8; step++)
        {
            straight.Step(gift, true, true, false, false, Second);
            saved.Step(gift, true, true, false, false, Second);
            // Somebody saves and loads in every step.
            Giving loaded = default;
            loaded.Put(saved.Stage, saved.Into, saved.Waited, saved.GaveUp);
            saved = loaded;
            Assert.Equal((straight.Stage, straight.GaveUp, straight.Waited), (saved.Stage, saved.GaveUp, saved.Waited));
            if (ends == 0 && saved.GaveUp) ends = step;
        }
        Assert.InRange(ends * Second, 4.95f, 5.05f);
        // The other comes after all, but nobody waits for them any more until the game wants it anew.
        for (int step = 0; step < 60 * 5; step++) Assert.False(saved.Step(gift, true, true, true, false, Second) || saved.Meets);
        saved.Step(gift, false, true, true, false, Second);
        saved.Step(gift, true, true, true, false, Second);
        Assert.Equal(Gives.Reaches, saved.Stage);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NothingIsLeftOfTheWaitOnceTheOtherIsThereOrItIsOff(bool comes)
    {
        Giving two = default;
        for (int step = 0; step < 60; step++) two.Step(Loaf, true, true, false, false, Second);
        Assert.InRange(two.Waited, .95f, 1.05f);
        two.Step(Loaf, comes, true, comes, false, Second);
        Assert.Equal((comes ? Gives.Reaches : Gives.Nothing, 0), (two.Stage, two.Waited));
    }

    [Fact]
    public void TheyStandFaceToFace()
    {
        Vector3 middle = new(3, 1, -2);
        (Spot giver, Spot taker) = Loaf.Stand("lane", middle, 2.1f);
        Assert.Equal(1.1f, Vector3.Distance(giver.Feet, taker.Feet), 4);
        Assert.Equal(middle, (giver.Feet + taker.Feet) / 2);
        foreach ((Spot one, Spot other) in ((Spot, Spot)[])[(giver, taker), (taker, giver)])
            Assert.Equal(1, Vector3.Dot(Facing.Forward(one.Yaw), Vector3.Normalize(other.Feet - one.Feet)), 4);
    }
}
