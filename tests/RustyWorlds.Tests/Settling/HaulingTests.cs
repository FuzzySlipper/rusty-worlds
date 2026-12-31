using RustyWorlds.Settling;

namespace RustyWorlds.Tests.Settling;

public sealed class HaulingTests
{
    private const float Second = 1 / 60f, Walks = 3;
    private static readonly Load Crate = new(1.8f, 1.5f, .6f, .4f);

    /// <summary>A game with crates at one place that belong at another, and somebody who needs three seconds from one to the other.</summary>
    private sealed class Yard(int crates)
    {
        internal Hauling One;
        internal int Left = crates, Brought;
        internal bool Wants = true, Kept;
        internal readonly List<Hauls> Was = [Hauls.Nothing];
        private float walked;

        internal void Go(float seconds)
        {
            for (int i = 0; i < MathF.Round(seconds / Second); i++)
            {
                bool had = One.Has(Crate);
                walked = One.Walks && !Kept ? walked + Second : One.Walks ? walked : 0;
                if (One.Step(Crate, Wants && Left > 0, walked >= Walks, Kept, Second)) Brought++;
                if (!had && One.Has(Crate)) Left--;
                if (Was[^1] != One.Stage) Was.Add(One.Stage);
            }
        }
    }

    [Fact]
    public void TheyBringOneAfterTheOtherUntilNoneIsLeft()
    {
        Yard yard = new(2);
        yard.Go(30);
        Hauls[] once = [Hauls.Comes, Hauls.TakesUp, Hauls.Carries, Hauls.PutsDown];
        // Whoever has put one down goes for the next in the step after that.
        Assert.Equal([Hauls.Nothing, .. once, Hauls.Nothing, .. once, Hauls.Nothing], yard.Was);
        Assert.Equal((0, 2), (yard.Left, yard.Brought));
    }

    [Fact]
    public void WhoeverHasALoadBringsItToItsPlaceBeforeTheyDoAnythingElse()
    {
        Yard yard = new(5);
        yard.Go(Walks + .5f);
        Assert.Equal(Hauls.TakesUp, yard.One.Stage);
        yard.Wants = false;
        yard.Go(2);
        Assert.True(yard.One is { Stage: Hauls.Carries, IsBusy: true });
        yard.Go(10);
        Assert.Equal((Hauls.Nothing, 4, 1), (yard.One.Stage, yard.Left, yard.Brought));
    }

    [Fact]
    public void WhoeverHasNoneYetGoesAtOnce()
    {
        Yard yard = new(5);
        yard.Go(1);
        Assert.True(yard.One is { Stage: Hauls.Comes, IsBusy: false });
        yard.Wants = false;
        yard.Go(Second);
        Assert.Equal((Hauls.Nothing, 5), (yard.One.Stage, yard.Left));
    }

    [Fact]
    public void WhoeverIsSpokenToTakesItUpFirstAndThenWaitsWithItInTheirHands()
    {
        Yard yard = new(1);
        yard.Go(Walks + .5f);
        yard.Kept = true;
        yard.Go(20);
        Assert.Equal((Hauls.Carries, true, 0), (yard.One.Stage, yard.One.Has(Crate), yard.Brought));
        yard.Kept = false;
        yard.Go(10);
        Assert.Equal(1, yard.Brought);
    }

    [Fact]
    public void NobodyWhoIsKeptSetsOutOrTakesAnythingUp()
    {
        Hauling one = new();
        one.Step(Crate, true, true, kept: true, 1);
        Assert.Equal(Hauls.Nothing, one.Stage);
        one.Put(Hauls.Comes);
        one.Step(Crate, true, true, kept: true, 1);
        Assert.Equal(Hauls.Comes, one.Stage);
    }

    /// <summary>It is in the hands or lies somewhere, and never both.</summary>
    [Fact]
    public void ItIsInTheirHandsFromWhenTheyHoldItUntilTheyLetGo()
    {
        Hauling one = new();
        (Hauls, float, bool)[] cases = [(Hauls.Nothing, 0, false), (Hauls.Comes, 0, false), (Hauls.TakesUp, .59f, false), (Hauls.TakesUp, .61f, true), (Hauls.Carries, 0, true), (Hauls.PutsDown, .39f, true), (Hauls.PutsDown, .41f, false)];
        foreach ((Hauls stage, float into, bool has) in cases)
        {
            one.Put(stage, into);
            Assert.Equal((has, into), (one.Has(Crate), one.Into));
        }
    }
}
