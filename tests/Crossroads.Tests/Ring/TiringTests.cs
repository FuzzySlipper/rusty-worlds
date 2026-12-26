using System.Numerics;
using Crossroads.Ring;
using Crossroads.Tests.Scenes;
using Asked = RustyWorlds.Playing.Asked;

namespace Crossroads.Tests.Ring;

/// <summary>What a guard costs: nothing while it is fresh, and then more and more. docs/fighting.md, "What a guard costs".</summary>
public sealed class TiringTests
{
    private const float Step = 1f / 60;

    /// <summary>
    /// The made-up player guards for three minutes. In time before each blow it can go on for ever, and never pays more than next to nothing.
    /// Held all the time its guard breaks, and tapping gets it no further.
    /// </summary>
    [Fact]
    public void Guarding_without_end_goes_by_timing_only()
    {
        foreach (string who in RingValues.Enemies)
        {
            RingValues values = new();
            values.Choose(who);
            List<MadeUp.Guarding> all = MadeUp.Guards(values);
            string says = $"{who}\n{MadeUp.Say(all)}";
            Assert.All(all.Where(one => one.Does == "timed"), one => Assert.True(one is { Broke: 0, Least: > 55, Struck: 0, Stopped: > 30 }, says));
            Assert.All(all.Where(one => one.Does is "held" or "tapped"), one => Assert.True(one is { Broke: > 0, Struck: > 0 }, says));
        }
    }

    /// <summary>Were it fresh again at once, one could tap for ever. That is what the value for it is there for.</summary>
    [Fact]
    public void Tapping_would_cost_nothing_if_it_were_fresh_at_once()
    {
        RingValues values = new();
        Slide(values, "guard.rests", 10);
        List<MadeUp.Guarding> all = MadeUp.Guards(values);
        Assert.All(all.Where(one => one.Does == "tapped"), one => Assert.True(one.Broke == 0, MadeUp.Say(all)));
    }

    /// <summary>The cost has no jump anywhere, only ever grows, begins at nothing and ends at the whole. What holding costs is the same in long steps and in short ones.</summary>
    [Theory]
    [InlineData(.6f, 1.4f, 2)]
    [InlineData(.2f, .3f, 1)]
    [InlineData(0, 3, 5)]
    public void It_grows_smoothly(float grace, float grows, float bends)
    {
        TiringValues tires = new(grace, grows, bends, 1, Flat: false);
        BreathValues breath = new(1000, 0, 1, 25);
        const float piece = .001f;
        float before = 0;
        Breath fine = new(), coarse = new();
        for (int i = 1; i * piece < grace + grows + 1; i++)
        {
            float now = tires.After(i * piece);
            Assert.InRange(now - before, 0, bends / grows * piece * 1.05f);
            before = now;
            fine.Step(piece, true, 5, breath, tires);
        }
        Assert.Equal(1, before);
        Assert.Equal(0, tires.After(grace));
        for (float left = grace + grows + 1; left > 1e-4f; left -= .25f) coarse.Step(MathF.Min(left, .25f), true, 5, breath, tires);
        Assert.Equal(5 * (grows / (bends + 1) + 1), 1000 - coarse.Left(breath), .02f);
        Assert.Equal(coarse.Left(breath), fine.Left(breath), .05f);
    }

    /// <summary>A fresh one stops a blow for nothing, whatever it would cost, and breath goes on coming back under it. A tired one pays, and it is told what and why.</summary>
    [Fact]
    public void A_fresh_guard_stops_a_blow_for_nothing()
    {
        foreach ((float before, bool fresh) in ((float, bool)[])[(.4f, true), (.75f, false), (5, false)])
        {
            RingFight fight = Begins(Blow.Above);
            Slide(fight.Values, "above.costsGuard", 60, RingValues.Sword);
            Slide(fight.Values, "guard.holds", 0);
            Slide(fight.Values, "threatens", 2.4f, RingValues.Sword);
            Seen? seen = null;
            Stopped? told = null;
            for (int i = 0; i < 1200 && told is null; i++)
            {
                if (before > 4 || fight.Foes[0].HitsIn <= before) if (!fight.Yours.Holds) fight.Yours.Asks(true);
                fight.Step(Step, default, Vector3.UnitY * 1.65f, -Vector3.UnitZ);
                if (fight.Stops.Count > 0) (told, seen) = (fight.Stops.Single(), fight.Last);
            }
            Stopped stop = told!.Value;
            Assert.Equal((1, 0, Blow.Above, true), (stop.By, stop.At, stop.Blow, stop.Hard));
            Assert.Equal(stop, seen!.Stopped);
            Assert.Equal(60 * stop.Tired, stop.Cost, .001f);
            Assert.Equal(60 - stop.Cost, fight.Yours.Breath, .001f);
            Assert.Equal(fresh, stop.Tired == 0);
            Assert.Equal(before > 4, stop.Broke);
            if (before < 4) Assert.Equal(before - .03f, stop.Up, .04f);
            if (before > 4) Assert.Equal(1, stop.Tired);
            if (fresh) Assert.StartsWith("Your guard stopped it fresh, for nothing. It was up 0.", seen.Says);
            else if (!stop.Broke) Assert.Contains(stop.Cost < .5f ? "for next to nothing" : $"for {stop.Cost:0} breath", seen.Says);
        }
    }

    [Fact]
    public void Under_a_fresh_guard_breath_goes_on_coming_back()
    {
        BreathValues breath = new(60, 8, 1, 25);
        TiringValues tires = new(.6f, 1.4f, 2, 1, Flat: false);
        foreach (bool flat in (bool[])[false, true])
        {
            Breath own = new();
            own.Spend(30, breath);
            own.Step(1, false, 5, breath, tires);
            float before = own.Left(breath);
            for (int i = 0; i < 30; i++) own.Step(Step, true, 5, breath, tires with { Flat = flat });
            Assert.Equal(flat ? -2.5f : 4, own.Left(breath) - before, .01f);
        }
    }

    /// <summary>His guard goes by the same rule: one that has just come up stops a blow for nothing, and one that he has held for long pays.</summary>
    [Fact]
    public void His_guard_tires_as_yours_does()
    {
        foreach (bool late in (bool[])[false, true])
        {
            RingFight fight = Begins(null, far: 1.8f);
            foreach ((string name, float to) in ((string, float)[])[("guard.often", 1), ("guard.against", 0), ("guard.lasts", 4), ("threatens", 1.8f), ("waits", 3)]) Slide(fight.Values, name, to, RingValues.Sword);
            Fighter he = fight.Foes[0];
            float up = 0;
            while (fight.Stops.Count == 0)
            {
                if (he.Does is Doing.Raising or Doing.Guarding) up += Step;
                if (he.Does == Doing.Guarding && (!late || up > 2.2f)) fight.Strike(hard: true);
                fight.Step(Step, default, Vector3.UnitY * 1.65f, Vector3.Normalize(he.Feet + Vector3.UnitY * 1.2f - Vector3.UnitY * 1.65f));
                Assert.True(up < 30);
            }
            Stopped stop = fight.Stops.Single();
            Assert.Equal((0, 1, Blow.Above, true), (stop.By, stop.At, stop.Blow, stop.Hard));
            Assert.Equal(late ? (1, 18) : (0, 0), (stop.Tired, stop.Cost));
            Assert.Contains(late ? "for 18 breath" : "stopped it fresh, for nothing", fight.YourCame);
        }
    }

    /// <summary>Your own blows cost breath if the sliders say so, as they fall. One that you break off costs nothing, and at first none does.</summary>
    [Fact]
    public void Your_own_blows_can_cost_breath()
    {
        RingFight fight = Begins(null, far: 5);
        Slide(fight.Values, "threatens", 5, RingValues.Sword);
        Strikes(hard: true);
        Assert.Equal(60, fight.Yours.Breath);
        Slide(fight.Values, "costs", 6);
        Slide(fight.Values, "costsHard", 14);
        Slide(fight.Values, "breath.back", 0);
        Strikes(hard: false);
        Assert.Equal(54, fight.Yours.Breath, .001f);
        Strikes(hard: true);
        Assert.Equal(40, fight.Yours.Breath, .001f);
        fight.Strike(hard: true);
        Steps(5);
        fight.Yours.Asks(true);
        fight.Yours.Asks(false);
        Steps(60);
        Assert.Equal(40, fight.Yours.Breath, .001f);

        void Strikes(bool hard)
        {
            Assert.True(fight.Strike(hard));
            Steps(100);
        }

        void Steps(int many)
        {
            for (int i = 0; i < many; i++) fight.Step(Step, default, Vector3.UnitY * 1.65f, Vector3.UnitX);
        }
    }

    /// <summary>What is chosen above the sliders: the page's cost, the flat one from before, or everything as in Dagger.</summary>
    [Fact]
    public void As_before_it_costs_the_whole_from_the_start()
    {
        RingValues values = new();
        Assert.Equal(RingValues.AsThePage, values.GuardsLike);
        foreach (string like in (string[])[RingValues.AsBefore, RingValues.AsDagger, RingValues.AsThePage])
        {
            values.Guards(like);
            Assert.Equal(like, values.GuardsLike);
        }
        values.Guards(RingValues.AsBefore);
        RingFight fight = new(values, null, 1);
        fight.Begin(new(0, 0, -5), default);
        fight.Yours.Asks(true);
        for (int i = 0; i < 60; i++) fight.Step(Step, default, Vector3.UnitY * 1.65f, Vector3.UnitX);
        Assert.Equal(55, fight.Yours.Breath, .01f);
    }

    /// <summary>A guard that tires, breaks and comes back is the same in a world that waits as in one that runs.</summary>
    [Fact]
    public void It_is_the_same_whether_the_world_runs_or_waits()
    {
        string[] all = new string[2];
        int[] steps = new int[4];
        foreach (bool waits in (bool[])[true, false])
            Loaded.Play("ring", stage =>
            {
                RingScene scene = (RingScene)stage.Scene;
                Slide(scene.Values, "holds", 0, RingValues.Ring);
                stage.Play.Waits = waits;
                for (int nth = 0; nth < steps.Length; nth++)
                {
                    Assert.Null(stage.Ask(Asked.Read(nth == 2 ? "guard 20" : "guard 2.5")!.Value));
                    if (waits) while (stage.Step(default, Step)) steps[nth]++;
                    else for (int i = 0; i < steps[nth]; i++) Assert.True(stage.Step(default, Step));
                }
                Assert.True(steps.Sum() > 1200);
                all[waits ? 0 : 1] = scene.Fight.Everything;
            });
        Assert.Equal(all[0], all[1]);
    }

    [Theory]
    [InlineData(RingValues.AsBefore)]
    [InlineData(RingValues.AsDagger)]
    public void One_that_costs_the_whole_from_the_start_is_never_called_fresh(string like)
    {
        RingFight fight = Begins(Blow.Above);
        fight.Values.Guards(like);
        // Dagger's is only a chance, and this one has to stop the blow.
        Slide(fight.Values, "dagger.chance", 100);
        Fighter he = fight.Foes[0];
        while (fight.Stopped == 0)
        {
            Assert.Equal(0, fight.Struck);
            if (!fight.Yours.Holds && he.HitsIn <= .3f) fight.Yours.Asks(true);
            fight.Step(1f / 60, default, Vector3.UnitY * 1.65f, -Vector3.UnitZ);
        }
        System.Text.Json.Nodes.JsonObject blow = RingPanel.Of(fight.Last)!;
        Assert.True(blow["guard"]!.AsObject().ContainsKey("tired"));
        Assert.Null(blow["guard"]!["tired"]);
        Assert.Null(blow["moments"]!.AsArray()[^1]!.AsArray()[18]);
        Assert.DoesNotContain("fresh", fight.Last!.Says, StringComparison.Ordinal);
        if (like == RingValues.AsBefore) Assert.Equal(15, (double)blow["guard"]!["cost"]!, 1);
    }

    private static void Slide(RingValues values, string name, float to, string owner = RingValues.You) => values.Set(RingValues.All.First(dial => dial.Owner == owner && dial.Name == name), to);

    private static RingFight Begins(Blow? blow, float far = 2.4f)
    {
        RingValues values = new();
        RingFight fight = new(values, null, 1) { Only = blow };
        foreach (string name in (string[])["guard.often", "guard.against"]) Slide(values, name, 0, RingValues.Sword);
        fight.Begin(new(0, 0, -far), default);
        return fight;
    }
}
