using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Wagon;
using Rusty.Engine.Input;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Roads;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Wagon;

/// <summary>What a wagon that has a body does about yours, and what you can do about it.</summary>
public sealed class BesideTheWagonTests
{
    /// <summary>You lay down where the wagon is when you wake, or its driver. It isn't put on top of you, and loses no time.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(WagonGame.Trace)]
    public void Whoever_stands_where_it_would_be_does_not_get_it_on_top_of_them(float behind) => WagonPlay.Run(play =>
    {
        play.Go(new(14 - behind, 0, 0));
        play.RestTo(10);
        Assert.Equal((false, 1), (play.Game.Way!.InPlay, play.Game.Roster.Here.Count));
        play.Goes = WagonPlay.Beside;
        play.PlayTo(11);
        Assert.Equal((true, 4), (play.Game.Way.InPlay, play.Game.Roster.Here.Count));
        play.PlayTo(65);
        Assert.Equal(60, play.When("arrived"), 6);
    });

    [Fact]
    public void Whoever_steps_in_between_the_driver_and_the_wagon_stops_it() => WagonPlay.Run(play =>
    {
        play.PlayTo(10);
        play.Go(new(14 - .65f, 0, 0));
        play.PlayTo(15);
        Assert.Equal(new Held(Halt.InTheWay, "player"), play.Game.Way!.Held);
        Assert.InRange(play.Metres, 14, 14.1);
        Assert.False(Within(play.Game, play.Feet, -.03f));
        play.Goes = WagonPlay.Beside;
        play.PlayTo(70);
        Assert.InRange(play.When("arrived"), 64.8, 65.1);
    });

    /// <summary>A log lies straight ahead at the first bend, where the road turns away from it. No step ends just at the bend.</summary>
    [Fact]
    public void What_lies_just_beyond_a_bend_stops_it_wherever_a_step_ends() => WagonPlay.Run(play =>
    {
        play.Goes = WagonPlay.Beside;
        play.PlayTo(10.017);
        string log = play.Game.PutDown(WagonMap.Log, new(WagonMap.Place, new(28.69f + WagonMap.LogSize.X / 2, 0, 0)));
        play.PlayTo(30);
        Assert.Equal(new Held(Halt.InTheWay, log, Stays: true), play.Game.Way!.Held);
        Assert.Equal(27.99, play.Metres, .002);
    });

    /// <summary>It goes two metres aside, away from whoever shoves it, with its driver, and comes back those two metres by itself.</summary>
    [Fact]
    public void A_shove_costs_it_the_way_back() => WagonPlay.Run(play =>
    {
        play.PlayTo(10);
        play.Go(new(play.Wagon.X, 0, 1.4f));
        Assert.Null(play.Game.Uses.Begin(play.Game.Player, WagonMap.Wagon, "shove"));
        play.PlayTo(play.Now + .6);
        Assert.InRange(play.Game.Roster.StandingOf(play.Driver).Feet.Z, -2, -1.5);
        play.Goes = WagonPlay.Beside;
        play.PlayTo(65);
        Assert.Equal(60 + 2 / WagonGame.Speed, play.When("arrived"), .05);
    });

    /// <summary>The view that flies knows only the still ground, so the scene says that neither the wagon nor its driver is a place to stand.</summary>
    [Fact]
    public void Nobody_is_set_down_in_it_or_in_its_driver() => Loaded.InTheWindow("wagon", (product, window) =>
    {
        Stage stage = product.Stage;
        WagonGame game = ((WagonScene)stage.Scene).Game;
        Vector3 feet = stage.Player.Feet, driver = game.Roster.StandingOf(game.Way!.People[0]).Feet;
        foreach (Vector3 at in new[] { game.Things.WhereIs(WagonMap.Wagon)!.Value.Feet, driver })
        {
            stage.View.GoOver(at.X, at.Z, 6, default);
            window.Tap(Keys.SetDown.Key.Keyboard);
            Assert.Equal((true, "There is no room to stand under you.", feet), (stage.View.IsUp, stage.View.WhyNot, stage.Player.Feet));
        }
        stage.View.GoOver(driver.X, driver.Z + 2, 6, default);
        window.Tap(Keys.SetDown.Key.Keyboard);
        Assert.False(stage.View.IsUp);
        Assert.Equal(driver.Z + 2, stage.Player.Feet.Z, 2);
    });

    /// <summary>In the scene, with the body that keys move: they walk at it for as long as it takes to go by.</summary>
    [Fact]
    public void Nobody_walks_into_it() => Loaded.Play("wagon", stage =>
    {
        WagonGame game = ((WagonScene)stage.Scene).Game;
        stage.Player.Place(new(6, .05f, 1.5f), 0);
        for (int i = 0; i < 600 && game.Things.WhereIs(WagonMap.Wagon)!.Value.Feet.X < 5.5f; i++) stage.Step(default, 1 / 60f);
        float nearest = float.MaxValue;
        int beside = 0;
        for (int i = 0; i < 180; i++)
        {
            stage.Step(default(FpsInputFrame) with { Movement = new Vector2(0, 1) }, 1 / 60f);
            Assert.False(Within(game, stage.Player.Feet, -.03f), $"In the wagon after {i} steps, at {stage.Player.Feet}.");
            if (Within(game, stage.Player.Feet, .1f)) beside++;
            nearest = MathF.Min(nearest, MathF.Abs(stage.Player.Feet.Z));
        }
        Assert.True(beside > 20, $"They were beside it for {beside} steps, and {nearest} m from the middle of the road.");
    });

    /// <summary>A pack that only counts the weight, beside the store: things have places there too, with another row when one is full, and a save keeps them.</summary>
    [Fact]
    public void A_pack_that_goes_by_weight_has_places_beside_the_store() => Loaded.Play("wagon", stage =>
    {
        WagonGame game = ((WagonScene)stage.Scene).Game;
        stage.Player.Place(game.Things.WhereIs(WagonMap.Store)!.Value.Feet with { Y = .05f } + new Vector3(-1.2f, 0, 0), 0);
        stage.Step(default, 1 / 60f);
        Assert.Null(stage.Ask(new("pack")));
        Search search = stage.Hands!.Search!;
        Assert.Equal(("beans 11 | - | - | - | - | - | - | -", "weighs 11 of 34", "weighs 11"), (Laid(search.Mine), stage.Scene.Holds(own: true), stage.Scene.About(search.Mine.Places[0]!.Value.Lot)));
        foreach (int some in (int[])[1, 1, 1, 1, 1, 2, 2]) Assert.Null(stage.Ask(new("split", "beans", some)));
        Assert.Equal("beans 2 | beans 1 | beans 1 | beans 1 | beans 1 | beans 1 | beans 2 | beans 2 | - | - | - | - | - | - | - | -", Laid(search.Mine));
        // By the keys: the last pile goes into the new row.
        search.Choose(ofOwn: true, 7);
        Assert.Null(search.PickUp());
        search.Go(0, 1);
        Assert.Null(search.PutDown());
        Assert.Equal("beans 2 | beans 1 | beans 1 | beans 1 | beans 1 | beans 1 | beans 2 | - | - | - | - | - | - | - | - | beans 2", Laid(search.Mine));
        search.Close();
        stage.Reload();
        Assert.Null(stage.Ask(new("search", "store")));
        search = stage.Hands!.Search!;
        Assert.Equal(("store", "beans 2 | beans 1 | beans 1 | beans 1 | beans 1 | beans 1 | beans 2 | - | - | - | - | - | - | - | - | beans 2"), (search.Showing, Laid(search.Mine)));
        // Over to the store and back into another place.
        search.Choose(ofOwn: true, 15);
        Assert.Null(search.PickUp());
        search.Turn();
        Assert.Null(search.PutDown());
        Assert.Equal((2ul, "beans 2 | beans 1 | beans 1 | beans 1 | beans 1 | beans 1 | beans 2 | -"), (search.Inside.Single().Lot.Count, Laid(search.Mine)));
        search.Choose(ofOwn: false, 0);
        Assert.Null(search.PickUp());
        search.Choose(ofOwn: true, 7);
        Assert.Null(search.PutDown());
        Assert.Null(stage.Ask(new("sort")));
        Assert.Equal("beans 11 | - | - | - | - | - | - | -", Laid(search.Mine));

        static string Laid(SearchSide side) => string.Join(" | ", side.Places.Select(there => there is SearchLine line ? $"{line.Name} {line.Lot.Count}" : "-"));
    });

    /// <summary>Whether somebody's body is in the wagon, or this near to it.</summary>
    private static bool Within(WagonGame game, Vector3 feet, float near)
    {
        if (!game.Things.TryGet(WagonMap.Wagon, out Usable wagon)) return false;
        (Vector3 off, Vector3 ahead) = (feet - wagon.Placed.At, Facing.Forward(wagon.Placed.Turn));
        float along = Vector3.Dot(off, ahead), aside = Vector3.Dot(off, new(-ahead.Z, 0, ahead.X));
        Vector2 outside = Vector2.Max(new(MathF.Abs(aside) - WagonMap.CartSize.X / 2, MathF.Abs(along) - WagonMap.CartSize.Z / 2), default);
        return outside.Length() < .3f + near;
    }
}
