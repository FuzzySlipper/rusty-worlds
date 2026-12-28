using System.Numerics;
using Crossroads.Barrels;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;

namespace Crossroads.Tests.Barrels;

/// <summary>The street with the barrels, on the Engine's own walls.</summary>
public sealed class BarrelsTests
{
    /// <summary>One arrow sets off all four, one after another, and it is all the doing of whoever shot.</summary>
    [Fact]
    public void One_arrow_sets_off_the_whole_row() => Loaded.Play("barrels", stage =>
    {
        BarrelsGame game = ((BarrelsScene)stage.Scene).Game;
        game.TheyRun = false;
        stage.Player.LookAt(BarrelsGame.BarrelsAt[0] + new Vector3(0, .5f, 0));
        Assert.Null(stage.Ask(new("shoot")));
        List<int> stood = [];
        for (int i = 0; i < 180; i++)
        {
            stage.Step(default, 1f / 60);
            stage.Scene.Publish();
            if (stood.Count == 0 || stood[^1] != game.All.Count) stood.Add(game.All.Count);
        }
        Assert.Equal([4, 3, 2, 1, 0], stood);
        Assert.Equal(4, game.Blasts.Count);
        Assert.Equal(game.Player, game.Blasts.Last!.Value.By);
        // Nothing kills the neighbour, who stood in the open, and round the corner nobody gets anything.
        Assert.Equal(Fate.Down, FateOf(game, "neighbour"));
        Assert.Equal((Fate.Alive, BarrelsGame.Whole), (FateOf(game, "cousin"), game.HealthOf(Of(game, "cousin"))));
        Assert.Equal(Fate.Dead, FateOf(game, "Ned"));
    });

    /// <summary>Whoever sets off the second one while the first has it burning already has it go off now, and not once more later.</summary>
    [Fact]
    public void Each_barrel_goes_off_once_however_it_is_set_off() => Loaded.Play("barrels", stage =>
    {
        BarrelsGame game = ((BarrelsScene)stage.Scene).Game;
        Assert.Null(stage.Ask(new("set-off", "barrel-1")));
        Assert.Contains(game.Blasts.Lit.ToArray(), one => one.Thing?.Key == 2);
        Assert.Null(stage.Ask(new("set-off", "barrel-2")));
        Assert.Equal(2, game.Blasts.Count);
        for (int i = 0; i < 120; i++) stage.Step(default, 1f / 60);
        Assert.Equal((4, 0, 0), (game.Blasts.Count, game.All.Count, game.Blasts.Lit.Length));
    });

    /// <summary>Behind the low wall only the head is in its way, and behind the high one nothing is. Through a thin wall half of it gets, if one has it so.</summary>
    [Fact]
    public void A_wall_covers_as_much_as_it_is_high() => Loaded.Play("barrels", stage =>
    {
        BarrelsGame game = ((BarrelsScene)stage.Scene).Game;
        Assert.Null(stage.Ask(new("set-off", "barrel-2")));
        BurstMet keeper = Met(game, "keeper");
        Assert.Equal((1, 0, 0), (keeper.Head.Gets, keeper.Chest.Gets, keeper.Feet.Gets));
        Assert.InRange(keeper.Share, .05f, .15f);
        Assert.Null(game.Blasts.Last!.Value.By);
        Assert.Null(stage.Ask(new("restart")));
        game = ((BarrelsScene)stage.Scene).Game;
        Assert.Null(stage.Ask(new("set-off", "barrel-4")));
        Assert.Equal(0, Met(game, "Ivy").Share);
        Assert.Null(stage.Ask(new("restart")));
        game = ((BarrelsScene)stage.Scene).Game;
        Assert.Null(stage.Ask(new("thin-walls")));
        Assert.Null(stage.Ask(new("set-off", "barrel-4")));
        Assert.Equal(.5f, Met(game, "Ivy").Chest.Gets);
        // The houses are thick.
        Assert.Null(stage.Ask(new("restart")));
        game = ((BarrelsScene)stage.Scene).Game;
        Assert.Null(stage.Ask(new("thin-walls")));
        Assert.Null(stage.Ask(new("wide", Much: 6)));
        Assert.Equal(6, game.Reach);
        Assert.Null(stage.Ask(new("set-off", "barrel-1")));
        Assert.Equal(0, Met(game, "cousin").Chest.Gets);
    });

    /// <summary>The key held down lights it and let go throws it. Kept too long it goes off in the hand, and takes the player along with it.</summary>
    [Fact]
    public void A_flask_is_lit_held_and_thrown() => Loaded.InTheWindow("barrels", (product, window) =>
    {
        BarrelsGame game = ((BarrelsScene)product.Stage.Scene).Game;
        product.Stage.Play.Waits = false;
        window.Update(1);
        window.Send(Window.Edge(KeyboardControl.KeyJ, InputEdge.Pressed));
        window.Update(60);
        Assert.Equal((1, true), (game.Blasts.Lit.Length, game.Holds));
        window.Send(Window.Edge(KeyboardControl.KeyJ, InputEdge.Released));
        window.Update(30);
        Assert.Equal((1, false), (game.Blasts.Lit.Length, game.Holds));
        float left = game.Blasts.Lit[0].Fuse;
        Assert.InRange(left, .9f, 1.2f);
        window.Update((int)(left * 60) + 3);
        Assert.Equal((1, BarrelsGame.Flask), (game.Blasts.Count, game.Blasts.Last!.Value.Of.Name));
        Assert.True(game.Blasts.Last.Value.At.Z < 4);
        // It lands among the barrels.
        window.Update(90);
        int before = game.Blasts.Count;
        Vector3 feet = product.Stage.Player.Feet;
        window.Send(Window.Edge(KeyboardControl.KeyJ, InputEdge.Pressed));
        window.Update(170);
        Assert.Equal((before + 1, BarrelsGame.Flask), (game.Blasts.Count, game.Blasts.Last!.Value.Of.Name));
        Assert.NotNull(product.Stage.Scene.Held);
        Assert.InRange(Vector3.Distance(feet, product.Stage.Player.Feet), .5f, 3);
    });

    /// <summary>Whoever it would reach is told of it and runs. In the menu one can have them stand there.</summary>
    [Fact]
    public void People_run_from_it() => Loaded.Play("barrels", stage =>
    {
        BarrelsGame game = ((BarrelsScene)stage.Scene).Game;
        ActorId ned = Of(game, "Ned");
        Vector3 stood = game.Roster.StandingOf(ned).Feet;
        game.Blasts.Lights(new Lit(new Charge(new Attack(BarrelsGame.Flask, 3.5f, 0, 0)), BarrelsGame.Street, stood + new Vector3(0, .1f, .8f), null) { Fuse = 1.5f });
        for (int i = 0; i < 80; i++) stage.Step(default, 1f / 60);
        Assert.True(Vector3.Distance(stood, game.Roster.StandingOf(ned).Feet) > 1);
    });

    private static ActorId Of(BarrelsGame game, string name) => game.Ledger.Know(ActorOrigin.Named(name));
    private static Fate FateOf(BarrelsGame game, string name) => game.Ledger.FateOf(Of(game, name));

    private static BurstMet Met(BarrelsGame game, string name)
    {
        foreach (BurstMet one in game.Blasts.LastMet) if (one.Who == Of(game, name)) return one;
        throw new InvalidOperationException($"It didn't reach as far as {name}.");
    }
}
