using System.Numerics;
using Crossroads.Market;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using RustyWorlds.Actors;
using RustyWorlds.Living;

namespace Crossroads.Tests.Market;

/// <summary>Burning oil in the lane on market day, on the Engine's own walls.</summary>
public sealed class MarketTests
{
    private const float Step = 1f / 60;

    /// <summary>Everybody who has seen it goes round behind the stalls and gets where they were going. Only Ned, who sees nothing, walks into it, and he gets out alive.</summary>
    [Fact]
    public void Twelve_people_get_past_it() => Loaded.Play("market", stage =>
    {
        MarketGame game = Of(stage);
        HashSet<string> late = [], round = [];
        Dictionary<string, HashSet<bool>> ends = [];
        for (int i = 0; i < 60 * 45; i++)
        {
            stage.Step(default, Step);
            foreach (ActorId who in game.Goers)
            {
                string name = game.NameOf(who);
                Vector3 at = game.Roster.StandingOf(who).Feet;
                if (at.Z is > 6.5f or < -3.6f) (ends.TryGetValue(name, out HashSet<bool>? seen) ? seen : ends[name] = []).Add(at.Z > 0);
                // Those that were in the lane when it fell had a moment to get out.
                if (game.Now > MarketGame.SpillsAt + 3 && !game.Zones.All.IsEmpty && InTheOil(game, at)) late.Add(name);
                if (MathF.Abs(at.X) > 2.9f && MathF.Abs(at.Z) < 2) round.Add(name);
            }
        }
        Assert.Equal([MarketGame.Drunk], late);
        Assert.All(MarketGame.Names, name => Assert.Equal(2, ends[name].Count));
        Assert.InRange(round.Count, 8, 12);
        Assert.All(game.Goers, who => Assert.Equal(Fate.Alive, game.Ledger.FateOf(who)));
        Assert.InRange(game.HealthOf(Who(game, MarketGame.Drunk)), 1, MarketGame.Whole - 3);
    });

    /// <summary>With the way round shut they wait before it, have enough after a while and run through. Those who are told to be patient never go in.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void With_no_way_round_they_wait(bool patient) => Loaded.Play("market", stage =>
    {
        MarketGame game = Of(stage);
        Assert.Null(stage.Ask(new("carts")));
        if (patient) Assert.Null(stage.Ask(new("patient")));
        int waited = 0;
        HashSet<string> through = [];
        for (int i = 0; i < 60 * 40; i++)
        {
            stage.Step(default, Step);
            waited = Math.Max(waited, game.Goers.Count(game.IsWaiting));
            foreach (ActorId who in game.Goers)
                if (game.Now > MarketGame.SpillsAt + 3 && InTheOil(game, game.Roster.StandingOf(who).Feet)) through.Add(game.NameOf(who));
        }
        Assert.Equal(2, game.All.Count);
        Assert.InRange(waited, 1, 12);
        if (patient) Assert.Equal([MarketGame.Drunk], through);
        else Assert.InRange(through.Count, 8, 12);
    });

    /// <summary>A save in the middle of it goes on exactly as the game did that was never saved: the same fire, the same people in it, and what they know of it.</summary>
    [Fact]
    public void A_save_in_the_middle_has_the_same_fire() => Loaded.Play("market", stage =>
    {
        for (int i = 0; i < 60 * 5; i++) stage.Step(default, Step);
        MarketGame game = Of(stage);
        Assert.Contains(game.Goers, game.IsBurning);
        string text = stage.Scene.Written()!;
        double left = game.Zones.All[0].Left(game.Now)!.Value;
        string[] burning = [.. game.Goers.Where(game.IsBurning).Select(game.NameOf)];
        Vector3[] stood = [.. game.Goers.Select(who => game.Roster.StandingOf(who).Feet)];
        double[] health = [.. game.Goers.Select(game.HealthOf)];
        stage.Reload();
        MarketGame loaded = Of(stage);
        Assert.NotSame(game, loaded);
        Assert.Equal(1, loaded.Zones.All.Length);
        Assert.Equal(left, loaded.Zones.All[0].Left(loaded.Now)!.Value, 6);
        Assert.Equal(burning, loaded.Goers.Where(loaded.IsBurning).Select(loaded.NameOf));
        Assert.Equal(stood, loaded.Goers.Select(who => loaded.Roster.StandingOf(who).Feet));
        Assert.Equal(health, loaded.Goers.Select(loaded.HealthOf));
        Assert.Equal(text, stage.Scene.Written());
        // Whoever knew of it still does, and keeps out.
        HashSet<string> late = [];
        for (int i = 0; i < 60 * 20; i++)
        {
            stage.Step(default, Step);
            foreach (ActorId who in loaded.Goers) if (i > 60 && InTheOil(loaded, loaded.Roster.StandingOf(who).Feet)) late.Add(loaded.NameOf(who));
        }
        Assert.Subset(new HashSet<string> { MarketGame.Drunk }, late);
    });

    /// <summary>A jar breaks where it lands, and hurts whoever threw it as well, unless they have it otherwise. A minute at once has it burn out.</summary>
    [Fact]
    public void A_jar_burns_where_it_lands() => Loaded.Play("market", stage =>
    {
        MarketGame game = Of(stage);
        stage.Player.LookAt(stage.Player.Feet + new Vector3(0, 0, -1.2f));
        Assert.Null(stage.Ask(new("throw")));
        for (int i = 0; i < 90; i++) stage.Step(default, Step);
        Zone fire = Assert.Single(game.Zones.All.ToArray());
        Assert.Equal(game.Player, fire.By);
        Assert.True(game.IsBurning(game.Player));
        Assert.InRange(game.HealthOf(game.Player), 1, MarketGame.Whole - 1);
        Assert.Equal("You are burning.", stage.Actions.WouldRefuse(new(MarketGame.Waits))?.Why);
        Assert.Null(stage.Ask(new("fireproof")));
        for (int i = 0; i < 90; i++) stage.Step(default, Step);
        Assert.False(game.IsBurning(game.Player));
        while (game.NoTime is not null) stage.Step(default, Step);
        Assert.Null(stage.Ask(new(MarketGame.Waits)));
        Assert.True(game.Zones.All.IsEmpty || game.Zones.All[0].Until > game.Now);
        Assert.DoesNotContain(game.Zones.All.ToArray(), one => one == fire);
    });

    /// <summary>People get out of the way of a ring of fire that goes with somebody.</summary>
    [Fact]
    public void They_get_out_of_the_way_of_a_ring_of_fire() => Loaded.Play("market", stage =>
    {
        MarketGame game = Of(stage);
        for (int i = 0; i < 60; i++) stage.Step(default, Step);
        Assert.Null(stage.Ask(new("ring-of-fire")));
        Assert.True(game.HasRing);
        // Up to the southern end of the lane, where half of them come or go.
        HashSet<string> burnt = [];
        for (int i = 0; i < 60 * 12; i++)
        {
            stage.Step(stage.Player.Feet.Z > 6.5f ? new() { Movement = Vector2.UnitY } : default, Step);
            Assert.False(game.IsBurning(game.Player));
        }
        foreach (ActorId who in game.Goers)
            if (game.NameOf(who) != MarketGame.Drunk) Assert.True(Vector2.Distance(Flat(game.Roster.StandingOf(who).Feet), Flat(stage.Player.Feet)) > 1.6f, game.NameOf(who));

        static Vector2 Flat(Vector3 at) => new(at.X, at.Z);
    });

    private static MarketGame Of(Stage stage) => ((MarketScene)stage.Scene).Game;
    private static ActorId Who(MarketGame game, string name) => game.Goers.Single(who => game.NameOf(who) == name);
    private static bool InTheOil(MarketGame game, Vector3 at) => new Vector2(at.X - MarketGame.LampFalls.X, at.Z - MarketGame.LampFalls.Z).Length() < MarketGame.Oil.Shape.Radius - .02f && game.Now < MarketGame.SpillsAt + MarketGame.LampBurns;
}
