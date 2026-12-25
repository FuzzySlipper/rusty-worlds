using System.Numerics;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Village;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;

namespace Crossroads.Tests.Scenes;

/// <summary>A world that waits for the player, in every scene, and the same deeds in a world that runs.</summary>
public sealed class WaitingTests
{
    private const float Step = 1f / 60;

    public static TheoryData<string> Names => new(SceneList.All.Select(scene => scene.Name));

    [Theory]
    [MemberData(nameof(Names))]
    public void However_long_you_stand_and_look_nothing_changes(string scene) => Play(scene, stage =>
    {
        stage.Play.Waits = true;
        // They land first, from the hand's breadth they start above the floor.
        Assert.InRange(Live(stage, default, 600), 0, 60);
        Assert.Equal("The world waits for you.", stage.TimeInWords);
        string stood = Window.All(stage);
        for (int i = 0; i < 600; i++)
        {
            stage.Player.LookBy(7, i % 2 == 0 ? 20 : -20);
            stage.Hold(default);
            Assert.False(stage.Step(Step));
            stage.Player.Publish(1);
            stage.Scene.Publish();
        }
        Assert.Equal(stood, Window.All(stage));
    });

    [Theory]
    [MemberData(nameof(Names))]
    public void It_goes_on_only_for_as_long_as_you_walk(string scene) => Play(scene, stage =>
    {
        stage.Play.Waits = true;
        Live(stage, default, 600);
        Vector3 stood = stage.Player.Feet;
        Assert.Equal(40, Live(stage, Forward, 40));
        // And until they have come to a halt, or they would slide on with whatever they do next.
        Assert.InRange(Live(stage, default, 600), 1, 30);
        Assert.True(Vector3.Distance(stood, stage.Player.Feet) > 1);
        Assert.Equal(0, Live(stage, default, 600));
    });

    [Fact]
    public void A_swing_passes_exactly_its_own_time_and_an_arrow_flies_until_it_lands() => Play("village", stage =>
    {
        Crossroads.Village.Village village = ((VillageScene)stage.Scene).Village;
        stage.Play.Waits = true;
        Live(stage, default, 600);
        double played = village.Hours.Clock.Played;
        stage.Ask(new("strike"));
        Assert.Equal("The world waits, but for your attack.", stage.TimeInWords);
        int steps = Live(stage, default, 1);
        Attack swing = Swing(village)!;
        steps += Live(stage, default, 600);
        Assert.InRange(steps * Step, swing.Whole - Step, swing.Whole + 2 * Step);
        Assert.Equal(steps * Step, village.Hours.Clock.Played - played, 4);

        // Shot into the sky over the moor, the arrow is in the air for longer than the arms are busy.
        stage.Player.LookBy(0, 10);
        stage.Ask(new("shoot"));
        steps = Live(stage, default, 1);
        Attack shot = Swing(village)!;
        steps += Live(stage, default, 600);
        Assert.True(steps * Step > shot.Whole + 2 * Step, $"{steps} steps");
        Assert.Equal(0, village.Strikes.Shots.Length);
    });

    /// <summary>Paused, until the player can act again: that is when the arms are free, with the arrow still in the air, and the next shot begins at once.</summary>
    [Fact]
    public void By_hand_until_you_can_act_again_does_not_wait_for_the_arrow() => Play("village", stage =>
    {
        Crossroads.Village.Village village = ((VillageScene)stage.Scene).Village;
        Live(stage, default, 30);
        stage.Player.LookBy(0, 10);
        stage.Hold(default);
        Assert.Null(stage.Ask(new("shoot")));
        int steps = Live(stage, default, 1);
        stage.Paused = true;
        Assert.True(stage.LetPassUntilReady(30));
        Attack shot = Swing(village)!;
        steps += Live(stage, default, 2000);
        Assert.InRange(steps * Step, shot.Whole - Step, shot.Whole + 2 * Step);
        Assert.Single(village.Strikes.Shots.ToArray());
        Assert.Equal(("your arrow", null, "the pause key"), (stage.Play.TakenBy, stage.Play.BusyWith, stage.Play.HeldBy));
        Assert.Null(Swing(village));
        stage.Paused = false;
        Assert.Null(stage.Ask(new("shoot")));
        Assert.Equal(1, Live(stage, default, 1));
        Assert.NotNull(Swing(village));
        Assert.Single(village.Strikes.Shots.ToArray());
    });

    /// <summary>A raider hangs in the middle of a blow while the player looks round, and lands it once they go on.</summary>
    [Fact]
    public void Nobody_elses_blow_keeps_a_waiting_world_going() => Play("raid", stage =>
    {
        Crossroads.Village.Village village = ((VillageScene)stage.Scene).Village;
        for (int i = 0; i < 3600 && !village.Raiders.Any(who => Swinging(village, who)); i++) stage.Step(default, Step);
        Assert.Contains(village.Raiders, who => Swinging(village, who));
        stage.Play.Waits = true;
        Live(stage, default, 60);
        string stood = Window.All(stage);
        Assert.Equal(0, Live(stage, default, 600));
        Assert.Equal(stood, Window.All(stage));
        Assert.True(stage.LetPassUntilNews(30));
        long happened = stage.Scene.Happened;
        Assert.InRange(Live(stage, default, 4000), 1, 1800);
        Assert.NotEqual(happened, stage.Scene.Happened);
    });

    /// <summary>
    /// A fight in the raid: the same things done at the same moments of play, in a world that runs, in one that waits and is
    /// let go on by hand in pieces, and in one with a menu open now and then.
    /// </summary>
    [Fact]
    public void The_same_deeds_at_the_same_moments_end_in_the_same_world_whether_it_runs_or_waits()
    {
        List<string> runs = Fight(waits: false, seed: null);
        Assert.Equal(10, runs.Distinct().Count());
        foreach ((bool waits, int seed) in ((bool, int)[])[(true, 1), (true, 2), (false, 3)])
        {
            List<string> other = Fight(waits, seed);
            for (int i = 0; i < runs.Count; i++)
                Assert.True(runs[i] == other[i], $"Waiting {waits}, seed {seed}: after {i + 1} s of play it should be\n{runs[i]}\nand it is\n{other[i]}");
        }
    }

    private static List<string> Fight(bool waits, int? seed)
    {
        List<string> stood = [];
        Play("raid", stage =>
        {
            stage.Play.Waits = waits;
            bool open = false;
            int stoodStill = 0;
            stage.Play.Holds("a map", () => open);
            Random dice = new(seed ?? 0);
            for (int step = 0; step < 600; step++)
            {
                if (step % 97 == 20) stage.Player.LookBy(step % 2 == 0 ? 25 : -40, 0);
                if (step % 60 == 30) stage.Ask(new("strike"));
                if (step % 150 == 100) stage.Ask(new("shoot"));
                if (step == 400) stage.Ask(new("use"));
                stage.Hold(step % 200 < 110 ? Forward : default);
                if (seed is not null && dice.Next(20) == 0)
                {
                    // They open the map, or think for a while.
                    open = dice.Next(2) == 0;
                    for (int i = 0; i < 30 && (open || !stage.Play.Goes); i++, stoodStill++) Assert.False(stage.Step(Step));
                    open = false;
                }
                if (!stage.Play.Goes) stage.Play.LetPass(dice.NextDouble());
                Assert.True(stage.Step(Step));
                if (step % 60 == 59) stood.Add(Window.All(stage));
            }
            Assert.Equal(seed is not null, stoodStill > 300);
            // It was a fight: blows fell, somebody went down, and the player was hit and shot an arrow.
            Crossroads.Village.Village village = ((VillageScene)stage.Scene).Village;
            Assert.Contains(village.Happenings, one => one is { What: "hit", Who: "player" });
            Assert.Contains(village.Happenings, one => one is { What: "miss", By: "player", With: "arrow" });
            Assert.Contains(village.Happenings, one => one is { What: "down" });
        });
        return stood;
    }

    [Fact]
    public void A_second_by_hand_in_one_go_and_in_sixty_steps_comes_to_the_same()
    {
        string[] stood = [ByHand(1, 1), ByHand(60, 0), ByHand(2, .5)];
        Assert.Single(stood.Distinct());

        static string ByHand(int times, double seconds)
        {
            string stood = "";
            Play("raid", stage =>
            {
                for (int i = 0; i < 300; i++) stage.Step(default, Step);
                stage.Paused = true;
                Assert.Equal("The world is held by the pause key.", stage.TimeInWords);
                int steps = 0;
                for (int i = 0; i < times; i++)
                {
                    Assert.True(stage.Play.LetPass(seconds));
                    steps += Live(stage, default, 600);
                }
                Assert.Equal(60, steps);
                stood = Window.All(stage);
            });
            return stood;
        }
    }

    /// <summary>The line is all there is to it. Whatever is pressed and however the world goes, everything stands still until it closes.</summary>
    [Theory]
    [MemberData(nameof(Names))]
    public void A_new_screen_stops_the_world_with_one_line(string scene) => Play(scene, stage =>
    {
        bool open = false;
        stage.Play.Holds("a new screen", () => open);
        for (int i = 0; i < 30; i++) stage.Step(Forward, Step);
        string stood = Window.All(stage);
        open = true;
        Assert.Equal(0, Live(stage, Forward, 300));
        Assert.False(stage.Play.LetPass(1));
        Assert.Equal((stood, "The world is held by a new screen."), (Window.All(stage), stage.TimeInWords));
        open = false;
        Assert.Equal(30, Live(stage, Forward, 30));
        Assert.NotEqual(stood, Window.All(stage));
    });

    [Fact]
    public void The_way_to_the_town_passes_by_itself_in_a_waiting_world_and_a_rest_at_once() => Play("village", stage =>
    {
        Crossroads.Village.Village village = ((VillageScene)stage.Scene).Village;
        stage.Play.Waits = true;
        Live(stage, default, 600);
        stage.Ask(new("rest"));
        Assert.Contains(village.Happenings, one => VillageWords.Say(one) == "You slept for 6 hours.");
        Assert.Equal(0, Live(stage, default, 600));
        village.Hours.SetOut(0);
        Assert.Equal("The world waits, but for the way to the town.", stage.TimeInWords);
        Assert.InRange(Live(stage, default, 5000), 1000, 1500);
        Assert.Equal(1, village.Hours.Dealings.Journeys);
    });

    /// <summary>
    /// The product as the window runs it, by its keys. The Engine admits steps at the rate it was last given, and here also
    /// more of them at a time than were wanted, as a slow machine does.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void In_the_window_the_keys_choose_and_the_Engine_gets_the_rate(uint atOnce)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using CrossroadsProduct product = new(engine);
            Window window = new(engine, product, atOnce);
            product.Start();
            Assert.Equal(1, window.Rate);
            window.Start(KeyboardControl.Digit5);
            Assert.Equal("village", product.Stage.Name);
            Assert.Equal(30 * atOnce, window.Played(30));

            window.Tap(KeyboardControl.KeyT);
            window.Update(30);
            Assert.Equal((0d, "The world waits for you."), (window.Rate, product.Stage.TimeInWords));
            // Updates go on while the world stands still, and with them all that is in the player's own time: the view turns.
            float before = product.Stage.Player.YawDegrees;
            window.Send(new ProductInputEvent { Kind = InputEventKind.PointerDelta, X = 100 });
            Assert.InRange(MathF.Abs(product.Stage.Player.YawDegrees - before), 5, 20);
            Assert.Equal(0, window.Rate);
            window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyW, Edge = InputEdge.Pressed });
            Assert.Equal(1, window.Rate);
            Assert.Equal(20 * atOnce, window.Played(20));
            window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyW, Edge = InputEdge.Released });
            window.Update(30);
            Assert.Equal((0d, 0d), (window.Rate, window.Played(100)));

            // A step, half a second, and until the blow is done, however many steps the Engine sends.
            Assert.Equal(1, window.Played(20, KeyboardControl.KeyN));
            Assert.Equal(30, window.Played(60, KeyboardControl.KeyH));
            window.Tap(KeyboardControl.KeyJ);
            window.Tap(KeyboardControl.KeyP);
            Assert.Equal((0d, "The world is held by the pause key."), (window.Played(20), product.Stage.TimeInWords));
            Assert.NotNull(product.Stage.Play.BusyWith);
            Assert.InRange(window.Played(200, KeyboardControl.KeyG), 25, 60);
            Assert.Null(product.Stage.Play.BusyWith);
            window.Tap(KeyboardControl.KeyP);
            Assert.Equal("The world waits for you.", product.Stage.TimeInWords);

            // Another scene waits too, and it is a new game that starts afresh. To run again takes one key.
            window.Start(KeyboardControl.Digit1);
            window.Update(60);
            Assert.Equal(("room", 0d, true), (product.Stage.Name, window.Rate, product.Stage.Play.Waits));
            window.Tap(KeyboardControl.KeyT);
            Assert.Equal(1, window.Rate);
            product.Restart();
            Assert.Equal(1, window.Rate);
        });
    }

    private static FpsInputFrame Forward => new(new Vector2(0, 1), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);

    private static void Play(string scene, Action<Stage> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), scene);
            play(stage);
        });
    }

    /// <summary>So many updates with a step each, if the world goes on. Returns how many steps it did.</summary>
    private static int Live(Stage stage, FpsInputFrame held, int updates)
    {
        int steps = 0;
        for (int i = 0; i < updates; i++) if (stage.Step(held, Step)) steps++;
        return steps;
    }

    private static Attack? Swing(Crossroads.Village.Village village) => village.Roster.TryGet(village.Player, out Rusty.Engine.Entities.Actor? actor) ? actor.Get<Doing>().Attack : null;
    private static bool Swinging(Crossroads.Village.Village village, ActorId who) => village.Roster.TryGet(who, out Rusty.Engine.Entities.Actor? actor) && actor.TryGet(out Doing? doing) && doing.Attack is { } attack && doing.Into < attack.WindUp;
}
