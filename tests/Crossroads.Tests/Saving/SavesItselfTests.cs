using System.Text.RegularExpressions;
using Crossroads.Causeway;
using Crossroads.Parish;
using Crossroads.Player;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Tests.Parish;
using Crossroads.Tests.Scenes;
using Crossroads.Wagon;
using Rusty.Engine.Testing;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Saving;

/// <summary>Crossroads saves itself (docs/saving.md), over the real Engine, in the words a player types and with real files.</summary>
public sealed class SavesItselfTests : IDisposable
{
    private const float Seconds = 1f / 60;
    private readonly string folder = Directory.CreateTempSubdirectory("crossroads-saves").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>
    /// They set out for the chapel, visit the ruin and come back. Each is saved for what it was, no world time passes for it, and there are
    /// never more than three. The one made by hand stays as it was.
    /// </summary>
    [Fact]
    public void Arriving_and_setting_out_are_saved_and_a_save_made_by_hand_stays() => TripsTests.Play((stage, _) =>
    {
        TripsTests.Pass(stage, 60);
        TripsTests.Do(stage, "save");
        byte[] mine = stage.Saves.In(Saves.ByHand)!.Bytes;
        TripsTests.Pass(stage, 1300);
        TripsTests.Arrive(stage, "journey chapel");
        TripsTests.Pass(stage, 1300);
        Assert.Equal(["auto-1: before a journey", "auto-2: arriving"], Autosaves(stage));
        Assert.Equal((ParishMap.Hamlet, ParishMap.Chapel), (stage.Saves.In("auto-1")!.Where, stage.Saves.In("auto-2")!.Where));
        TripsTests.Arrive(stage, "visit ruin");
        // The one for the ruin had to wait until the one for the chapel was long enough ago, and so has this one.
        TripsTests.Pass(stage, 2600);
        TripsTests.Do(stage, "rest week");
        double played = stage.Played;
        stage.Play.Waits = true;
        TripsTests.Pass(stage, 10);
        Assert.Equal((played, false), (stage.Played, stage.Saves.Autosave.IsBeingMade));
        Assert.Equal(["auto-2: arriving", "auto-3: arriving", "auto-1: before a rest"], Autosaves(stage));
        Assert.Equal(mine, stage.Saves.In(Saves.ByHand)!.Bytes);
    });

    /// <summary>On foot into the cave and out again, with no door and no journey. The mouth of the cave is on the heath, which they come to first.</summary>
    [Fact]
    public void Going_in_and_coming_out_are_saved() => TripsTests.Play((stage, _) =>
    {
        TripsTests.Pass(stage, 1300);
        foreach (string to in new[] { "cave-mouth", "east", "cave-mouth" })
        {
            TripsTests.Do(stage, $"go {to}");
            TripsTests.Pass(stage, 1300);
        }
        Assert.Equal(["auto-1: arriving", "auto-2: going in or out", "auto-3: going in or out"], Autosaves(stage));
        Assert.Equal([ParishMap.Heath, ParishMap.Cave, ParishMap.Heath], stage.Saves.Kept.Select(game => game.Where));
    });

    /// <summary>Every one of them can be gone on from, also in a program that begins anew, and the world is then the one that was saved.</summary>
    [Fact]
    public void Each_can_be_loaded_after_the_game_was_closed()
    {
        Dictionary<string, string> texts = [];
        InAProgram(stage =>
        {
            TripsTests.Do(stage, "start parish");
            PassAndWrite(stage, 1300);
            TripsTests.Arrive(stage, "journey chapel");
            PassAndWrite(stage, 1300);
            TripsTests.Do(stage, "start village");
            TripsTests.Pass(stage, 30);
            TripsTests.Do(stage, "save");
            stage.Saves.Quit();
            foreach (SavedGame game in stage.Saves.Kept) texts[game.Slot] = game.Text;
            Assert.Equal(["auto-1: before a journey", "auto-2: arriving", "auto-3: quitting"], Autosaves(stage));
        });
        InAProgram(stage =>
        {
            Assert.Equal(["auto-1", "auto-2", Saves.ByHand, "auto-3"], stage.Saves.Kept.Select(game => game.Slot));
            foreach (SavedGame game in stage.Saves.Kept.ToArray())
            {
                TripsTests.Do(stage, $"load {game.Slot}");
                Assert.Equal((game.Scene, game.Played, OnTheFloor(texts[game.Slot])), (stage.Name, stage.Played, OnTheFloor(stage.Scene.Written()!)));
                if (game.Scene == "parish") TripsTests.Wait(stage);
                Assert.Equal(game.Where, stage.Scene.Where);
                Assert.True(stage.Step(default, Seconds));
            }
        });
    }

    /// <summary>Somebody is after them, or they are in the air: it waits, and is made once that is over.</summary>
    [Fact]
    public void Nothing_is_saved_in_a_fall_or_while_a_blow_is_under_way() => TripsTests.Play((stage, _) =>
    {
        TripsTests.Pass(stage, 1300);
        TripsTests.Do(stage, "jump");
        TripsTests.Pass(stage, 3);
        stage.Saves.Autosave.Ask(Saves.Arriving);
        TripsTests.Pass(stage, 5);
        Assert.True(stage.Player.InTheAir);
        Assert.Equal(("a jump or a fall", 0), (stage.Saves.Autosave.NotNow, stage.Saves.Kept.Count));
        TripsTests.Pass(stage, 90);
        Assert.Equal(["auto-1: arriving"], Autosaves(stage));

        TripsTests.Do(stage, "start raid");
        TripsTests.Pass(stage, 1300);
        stage.Saves.Autosave.Ask(Saves.Arriving);
        TripsTests.Pass(stage, 5);
        Assert.NotNull(stage.Saves.Autosave.NotNow);
        Assert.Single(stage.Saves.Kept);
    });

    /// <summary>An arrow in the air leaves the player free to act, but no save has it. So it waits until the arrow is down.</summary>
    [Fact]
    public void Nothing_is_saved_while_an_arrow_flies() => TripsTests.Play((stage, _) =>
    {
        TripsTests.Do(stage, "start village");
        TripsTests.Pass(stage, 1300);
        TripsTests.Do(stage, "shoot");
        int steps = 0;
        while (stage.Play.BusyWith is not null || !stage.Play.UnderWay.Contains("your arrow"))
        {
            Assert.True(steps++ < 300, "No arrow flew.");
            TripsTests.Pass(stage, 1);
        }
        stage.Saves.Autosave.Ask(Saves.Arriving);
        TripsTests.Pass(stage, 1);
        Assert.Equal(("something a save would lose", 0), (stage.Saves.Autosave.NotNow, stage.Saves.Kept.Count));
        TripsTests.Pass(stage, 600);
        Assert.Equal(["auto-1: arriving"], Autosaves(stage));
    });

    /// <summary>They have put the gun out of action, and its gunner strikes back by the clock, which is no attack of anybody's. It waits until that is over, and is made if they got away.</summary>
    [Fact]
    public void Nothing_is_saved_while_the_gunner_strikes() => TripsTests.Play((stage, _) =>
    {
        TripsTests.Do(stage, "start causeway");
        FightSave Fight() => ((WagonScene)stage.Scene).Game.Fight!.Now;
        TripsTests.Pass(stage, 1300);
        stage.Player.Place(new(-6, .75f, -34.9f), 0);
        TripsTests.Pass(stage, 30);
        TripsTests.Do(stage, "disable gun");
        for (int i = 0; Fight().BlowFalls is null; i++)
        {
            Assert.True(i < 300, "The gunner never struck.");
            TripsTests.Pass(stage, 1);
        }
        stage.Player.Place(new(-6, .75f, -28), 0);
        TripsTests.Pass(stage, 30);
        Assert.Equal((true, false, true), (Fight().BlowFalls is not null, stage.Play.UnderWay.Any(), stage.Scene.Held is null));
        stage.Saves.Autosave.Ask(Saves.Arriving);
        TripsTests.Pass(stage, 5);
        stage.Saves.Quit();
        Assert.Equal(("a blow", 0), (stage.Saves.Autosave.NotNow, stage.Saves.Kept.Count));
        TripsTests.Pass(stage, 200);
        Assert.Equal((null, null), (Fight().BlowFalls, stage.Scene.Held));
        Assert.Equal(["auto-1: arriving"], Autosaves(stage));
    });

    /// <summary>The game is closed and can't be saved: the disk is full, they are falling, or it breaks down. Then nobody is there to be told, so they are when they next begin, and only that once.</summary>
    [Theory]
    [InlineData("disk")]
    [InlineData("fall")]
    [InlineData("crash")]
    public void Whoever_was_not_saved_as_the_game_closed_is_told_the_next_time(string why)
    {
        InAProgram(stage =>
        {
            Assert.Equal((null, ""), (stage.Saves.Lost, stage.Saves.Sign));
            TripsTests.Do(stage, "start village");
            TripsTests.Pass(stage, 30);
            TripsTests.Do(stage, "save");
            if (why == "disk") TripsTests.Do(stage, "autosave fails");
            if (why == "fall")
            {
                TripsTests.Do(stage, "jump");
                TripsTests.Pass(stage, 5);
            }
            if (why != "crash") stage.Saves.Quit();
            Assert.Equal(Saves.ByHand, Assert.Single(stage.Saves.Kept).Slot);
        });
        InAProgram(stage =>
        {
            Assert.StartsWith("The game wasn't saved when it was last closed. The newest save is mine: village, by hand,", stage.Saves.Lost);
            stage.Saves.Shown(60);
            Assert.Equal(stage.Saves.Lost, stage.Saves.Sign);
            TripsTests.Do(stage, "saves");
            Assert.StartsWith("The game wasn't saved when it was last closed. mine:", ((ITypedGame)stage).Outcome);
            TripsTests.Do(stage, "load mine");
            Assert.Equal("", stage.Saves.Sign);
            TripsTests.Pass(stage, 30);
            stage.Saves.Quit();
        });
        InAProgram(stage => Assert.Equal((null, 2), (stage.Saves.Lost, stage.Saves.Kept.Count)));
    }

    /// <summary>Nothing can be written: they are told once, the old ones are still there, and what was due is saved once it works again.</summary>
    [Fact]
    public void A_save_that_cant_be_written_costs_none_of_the_others() => InAProgram(stage =>
    {
        TripsTests.Do(stage, "start parish");
        PassAndWrite(stage, 1300);
        TripsTests.Arrive(stage, "visit chapel");
        PassAndWrite(stage, 1300);
        byte[] before = stage.Saves.In("auto-1")!.Bytes;
        TripsTests.Do(stage, "autosave fails");
        TripsTests.Arrive(stage, "visit ruin");
        TripsTests.Pass(stage, 5);
        Assert.StartsWith("The game couldn't be saved.", stage.Saves.Sign);
        Assert.StartsWith("The game couldn't be saved.", ((ITypedGame)stage).Outcome);
        stage.Saves.Shown(20);
        PassAndWrite(stage, 1300);
        Assert.Equal(("", true), (stage.Saves.Sign, stage.Saves.Autosave.IsDue));
        Assert.Equal(before, Assert.Single(stage.Saves.Kept).Bytes);
        TripsTests.Do(stage, "autosave works");
        PassAndWrite(stage, 1300);
        Assert.Equal(["auto-1: arriving", "auto-2: arriving"], Autosaves(stage));
    });

    [Fact]
    public void Switched_off_it_saves_nothing_not_even_on_quitting() => TripsTests.Play((stage, _) =>
    {
        TripsTests.Do(stage, "autosave off");
        TripsTests.Pass(stage, 1300);
        TripsTests.Arrive(stage, "visit ruin");
        TripsTests.Pass(stage, 1300);
        stage.Saves.Quit();
        Assert.Empty(stage.Saves.Kept);
    });

    /// <summary>The window is closed while they play, with the console open, or in a pause. The next time the game is begun, that save is on the list and can be gone on from.</summary>
    [Theory]
    [InlineData("playing")]
    [InlineData("console")]
    [InlineData("pause")]
    public void Closing_the_window_saves_the_game(string at)
    {
        InAWindow((product, window) =>
        {
            product.Stage.Start("village");
            window.Update(30);
            if (at == "console") product.Console.Open();
            if (at == "pause") Assert.Null(product.Stage.Ask(new("pause")));
            window.Update(2);
            Assert.Equal(at != "playing", product.Stage.Play.HeldBy is not null);
            product.Shutdown();
        });
        InAWindow((product, window) =>
        {
            Assert.Null(product.Stage.Saves.Lost);
            Assert.Equal((Saves.Quitting, "village"), (Assert.Single(Assert.Single(product.Stage.Saves.Kept).Reasons), product.Stage.Saves.Kept[0].Scene));
            Assert.Null(product.Stage.Ask(new("load", "auto-1")));
            while (product.Stage.Loading!.IsOpen) window.Send();
            Assert.Equal("village", product.Stage.Name);
            window.Update(2);
        });

        void InAWindow(Action<CrossroadsProduct, Window> play)
        {
            using EngineTestHost host = EngineTestHost.Create(new EngineTestHostOptions { PersistenceRoot = folder });
            host.Call(engine =>
            {
                using CrossroadsProduct product = new(engine);
                product.Start();
                play(product, new Window(engine, product, atOnce: 1));
            });
        }
    }

    /// <summary>Somebody who stands is two centimetres above the floor, and somebody who is set down is on it. Nothing else may differ.</summary>
    private static string OnTheFloor(string text) => Regex.Replace(text, @"""Y"":0\.0[12]\d*,", @"""Y"":0,");

    /// <summary>The disk takes real time, and a test plays twenty seconds in much less. So whatever was begun is let be written before anybody looks.</summary>
    private static void PassAndWrite(Stage stage, int steps)
    {
        TripsTests.Pass(stage, steps);
        for (int tries = 0; stage.Saves.Autosave.IsBeingMade && !stage.Saves.Fails; tries++)
        {
            Assert.True(tries < 5000, "The disk never wrote it.");
            Thread.Sleep(1);
            stage.Saves.Look();
        }
    }

    private static string[] Autosaves(Stage stage) => [.. stage.Saves.Kept.Where(game => game.Slot != Saves.ByHand).Select(game => $"{game.Slot}: {string.Join(", ", game.Reasons)}")];

    private void InAProgram(Action<Stage> play)
    {
        using EngineTestHost host = EngineTestHost.Create(new EngineTestHostOptions { PersistenceRoot = folder });
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "room", OnDisk.Open(engine)!);
            play(stage);
        });
    }
}
