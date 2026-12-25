using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Village;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Village;

/// <summary>
/// The first example in docs/actions.md: "You tap a button for a bandage. The swing isn't over yet, so the bandage goes on a moment
/// later. A second tap changes nothing: You aren't hurt."
/// </summary>
public sealed class BandageTests
{
    /// <summary>How many steps a blow keeps the player from anything else, and how many a bandage does.</summary>
    private const int Blow = 36, Bandage = 90;

    /// <summary>Two games at the same moment of a swing. In one it is asked for with a key or a button, in the other in words once the swing is over.</summary>
    [Theory]
    [InlineData("number", false)]
    [InlineData("number", true)]
    [InlineData("controller", false)]
    [InlineData("controller", true)]
    [InlineData("words", false)]
    [InlineData("words", true)]
    [InlineData("pack", false)]
    [InlineData("pack", true)]
    public void Tapped_in_the_middle_of_a_swing_it_goes_on_when_that_is_over_and_a_second_tap_changes_nothing(string way, bool waits) => InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        stage.Play.Waits = waits;
        Crossroads.Village.Village village = Of(stage);
        window.Update(60);
        village.Harm.Hurt(village.Player, new(20, "a fall"));
        if (way == "controller") for (int i = 0; i < 4; i++) Tap(window, ControllerButton.Button15);
        if (way == "pack")
        {
            Tap(window, KeyboardControl.KeyI);
            Assert.True(stage.Hands!.IsOpen);
        }
        if (way == "pack") Assert.Null(stage.Ask(new("strike")));
        else Tap(window, KeyboardControl.KeyJ);
        window.Update(Blow - 10);
        Assert.True(village.Attacking);
        Assert.Equal((.8, "3 bandage"), (Math.Round(village.HealthOf(village.Player), 2), $"{village.PackOf(village.Player)}"));
        Apply();
        Assert.Equal("3 bandage", $"{village.PackOf(village.Player)}");
        if (way is "words" or "pack")
        {
            // Whoever types or reads a list is told, and asks again.
            Assert.Equal((RefusalKind.NotReady, "You are still at something else."), (stage.Refused!.Kind, stage.Refused.Why));
            window.Update(20);
            Assert.False(village.Attacking);
            Apply();
        }
        else window.Update(20);
        Assert.Equal((1d, "2 bandage"), (village.HealthOf(village.Player), $"{village.PackOf(village.Player)}"));
        Assert.Equal("You put on a bandage, and have 100% health.", Said(stage));
        Assert.InRange(village.Uses.Owed(village.Player), .1f, 1.5f);
        // A waiting world hears of what is typed one update later.
        window.Update(Bandage + 1);
        Assert.Equal(0, village.Uses.Owed(village.Player));
        Apply();
        window.Update(2);
        Assert.Equal((RefusalKind.AgainstTheRules, "You aren't hurt.", "2 bandage", 0f), (stage.Refused!.Kind, stage.Refused.Why, $"{village.PackOf(village.Player)}", village.Uses.Owed(village.Player)));

        void Apply()
        {
            switch (way)
            {
                case "number": Tap(window, KeyboardControl.Digit4); break;
                case "controller": Tap(window, ControllerButton.Button3); break;
                case "words": stage.Ask(stage.Actions.Read("apply bandage")!.Value); break;
                default: Tap(window, KeyboardControl.KeyE); break;
            }
        }
    });

    /// <summary>A blow takes 36 steps and a hard one 60, and a strike is kept for only 18. Whoever taps twice means one.</summary>
    [Theory]
    [InlineData("strike", 1)]
    [InlineData("strike", 5)]
    [InlineData("strike-hard", 5)]
    [InlineData("shoot", 5)]
    public void However_early_in_a_blow_it_is_tapped_it_goes_on_when_that_is_over(string blow, int after) => InTheWindow("village", (product, window) =>
    {
        Crossroads.Village.Village village = Of(product.Stage);
        window.Update(60);
        village.Harm.Hurt(village.Player, new(60, "a fall"));
        Assert.Null(product.Stage.Ask(new(blow)));
        window.Update(after);
        Tap(window, KeyboardControl.Digit4);
        window.Update(2);
        Tap(window, KeyboardControl.Digit4);
        Assert.Equal((true, "3 bandage"), (village.Attacking, $"{village.PackOf(village.Player)}"));
        for (int i = 0; i < 120 && village.Attacking; i++) window.Update(1);
        window.Update(1);
        Assert.Equal((false, "2 bandage", .65), (village.Attacking, $"{village.PackOf(village.Player)}", Math.Round(village.HealthOf(village.Player), 2)));
        // Twice in a hurry is still one.
        Tap(window, KeyboardControl.Digit4);
        window.Update(2 * Bandage);
        Assert.Equal(("2 bandage", RefusalKind.NotReady), ($"{village.PackOf(village.Player)}", product.Stage.Refused?.Kind));
    });

    /// <summary>The blow only begins with the next step, and still they are at it. The other way round the blow has to wait.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_blow_and_a_bandage_in_one_update_come_one_after_the_other(bool blowFirst) => InTheWindow("village", (product, window) =>
    {
        Crossroads.Village.Village village = Of(product.Stage);
        window.Update(60);
        village.Harm.Hurt(village.Player, new(20, "a fall"));
        ProductInputEvent[] blow = Taps(KeyboardControl.KeyJ), bandage = Taps(KeyboardControl.Digit4);
        window.Send(blowFirst ? [.. blow, .. bandage] : [.. bandage, .. blow]);
        window.Update(5);
        Assert.Equal((blowFirst, !blowFirst), (village.Attacking, village.Uses.Owed(village.Player) > 0));
        Assert.Equal(blowFirst ? "3 bandage" : "2 bandage", $"{village.PackOf(village.Player)}");
        window.Update(Blow);
        Assert.Equal((false, "2 bandage"), (village.Attacking, $"{village.PackOf(village.Player)}"));
    });

    /// <summary>More than do any good are refused, before any is used up or takes its time. In the open pack the list says so.</summary>
    [Theory]
    [InlineData(20, 1, "One bandage is enough.")]
    [InlineData(25, 1, "One bandage is enough.")]
    [InlineData(26, 2, "Two bandages are enough.")]
    [InlineData(50, 2, "Two bandages are enough.")]
    [InlineData(60, 3, null)]
    public void Nobody_puts_on_more_than_do_any_good(double hurt, int enough, string? why) => Play("village", stage =>
    {
        Crossroads.Village.Village village = Of(stage);
        for (int i = 0; i < 30; i++) stage.Step(default, 1f / 60);
        village.Harm.Hurt(village.Player, new(hurt, "a fall"));
        double health = village.HealthOf(village.Player);
        Assert.Null(stage.Ask(new("pack")));
        Search search = stage.Hands!.Search!;
        for (int i = 0; i < 2; i++) search.More(1);
        Assert.Equal((3ul, why), (search.Many, search.Offered[search.Doing].WhyNot));
        search.Close();
        if (why is not null)
        {
            Assert.Equal((RefusalKind.AgainstTheRules, why), (stage.Ask(new("apply", "bandage", 3))!.Kind, stage.Refused!.Why));
            Assert.Equal(("3 bandage", 0f, health), ($"{village.PackOf(village.Player)}", village.Uses.Owed(village.Player), village.HealthOf(village.Player)));
        }
        Assert.Null(stage.Ask(new("apply", "bandage", enough)));
        Assert.Equal((enough == 3 ? "nothing" : $"{3 - enough} bandage", 1.5f * enough, 1d), ($"{village.PackOf(village.Player)}", village.Uses.Owed(village.Player), village.HealthOf(village.Player)));
    });

    /// <summary>In a pause they can put a bandage on, for it is in their pack, and ask for no blow, before it or after.</summary>
    [Fact]
    public void In_a_pause_they_put_one_on_and_get_no_blow() => Play("village", stage =>
    {
        Crossroads.Village.Village village = Of(stage);
        for (int i = 0; i < 30; i++) stage.Step(default, 1f / 60);
        village.Harm.Hurt(village.Player, new(50, "a fall"));
        Assert.Null(stage.Ask(new("pause")));
        Assert.Equal("The world is held by the pause key.", stage.Ask(new("shoot"))?.Why);
        Assert.Null(stage.Ask(new("apply", "bandage")));
        Assert.Equal("The world is held by the pause key.", stage.Ask(new("shoot"))?.Why);
        Assert.Null(stage.Ask(new("pause")));
        Assert.Equal(RefusalKind.NotReady, stage.Ask(new("shoot"))?.Kind);
    });

    /// <summary>Whoever pauses in the middle of a blow and opens their pack is told why the key does nothing there. Once the blow is over, it offers the bandage again.</summary>
    [Fact]
    public void In_the_middle_of_a_blow_the_pack_says_why_not() => InTheWindow("village", (product, window) =>
    {
        const string Offers = "Left mouse: Put on\n", Refuses = "Left mouse: Put on: You are still at something else.\n";
        Stage stage = product.Stage;
        Crossroads.Village.Village village = Of(stage);
        window.Update(60);
        village.Harm.Hurt(village.Player, new(50, "a fall"));
        Tap(window, KeyboardControl.KeyJ);
        Tap(window, KeyboardControl.KeyP);
        Tap(window, KeyboardControl.KeyI);
        Assert.Contains(Refuses, stage.Hands!.Shown);
        Tap(window, KeyboardControl.KeyE);
        Assert.Equal((true, true, "3 bandage"), (stage.Paused, village.Attacking, $"{village.PackOf(village.Player)}"));
        Tap(window, KeyboardControl.KeyQ);
        Tap(window, KeyboardControl.KeyP);
        window.Update(Blow);
        Assert.False(village.Attacking);
        Tap(window, KeyboardControl.KeyP);
        Tap(window, KeyboardControl.KeyI);
        Assert.Contains(Offers, stage.Hands!.Shown);
        // What they have put on takes its time, which stands there already.
        Tap(window, KeyboardControl.KeyE);
        Assert.Equal("2 bandage", $"{village.PackOf(village.Player)}");
        Assert.Contains(Offers + "What you have done takes 1.5 s.", stage.Hands!.Shown);
    });

    [Fact]
    public void Until_it_is_on_they_do_nothing_else_and_a_blow_pressed_just_before_that_is_struck() => InTheWindow("village", (product, window) =>
    {
        Stage stage = product.Stage;
        Crossroads.Village.Village village = Of(stage);
        window.Update(60);
        village.Harm.Hurt(village.Player, new(50, "a fall"));
        Tap(window, KeyboardControl.Digit4);
        window.Update(2);
        foreach (string line in (string[])["strike", "strike hard", "shoot", "rest", "rest 6", "go north 2", "jump", "apply bandage"])
            Assert.Equal((line, RefusalKind.NotReady), (line, stage.Actions.WouldRefuse(stage.Actions.Read(line)!.Value)?.Kind));
        window.Update(Bandage - 12);
        Assert.True(village.Uses.Busy(village.Player));
        Tap(window, KeyboardControl.KeyJ);
        Assert.False(village.Attacking);
        window.Update(12);
        Assert.True(village.Attacking);
        Assert.Equal((.75, 0f), (Math.Round(village.HealthOf(village.Player), 2), village.Uses.Owed(village.Player)));
    });

    /// <summary>A wolf bites them all the while. It is as long until they can strike back, and they have no more health then.</summary>
    [Fact]
    public void Pausing_to_put_on_a_row_of_them_does_not_pay_off()
    {
        (double Left, int Steps, int Blows) inPlay = Fight(false), paused = Fight(true);
        Assert.Equal(3 * Bandage, inPlay.Steps);
        Assert.True(inPlay.Blows > 0, "The wolf never bit.");
        Assert.Equal(inPlay, paused);

        static (double, int, int) Fight(bool pauses)
        {
            (double, int, int) came = default;
            Play("village", stage =>
            {
                Crossroads.Village.Village village = Of(stage);
                stage.Player.Place(VillageMap.Den + new Vector3(0, .05f, 6), 0);
                Until(() => village.Roster.PresenceOf(village.Of("wolf-1")) == Presence.Awake);
                village.TakeAway(village.Of("wolf-2"), "not in this one");
                Until(() => village.HealthOf(village.Player) < 1);
                village.Harm.Heal(village.Player, 1000, "the test");
                village.Harm.Hurt(village.Player, new(75, "a fall"));
                int steps = 0;
                if (pauses) Assert.Null(stage.Ask(new("pause")));
                for (int i = 0; i < 3; i++)
                {
                    Assert.Null(stage.Ask(new("apply", "bandage")));
                    if (!pauses) UntilReady();
                }
                Assert.Equal("nothing", $"{village.PackOf(village.Player)}");
                if (pauses)
                {
                    foreach (string line in (string[])["strike", "shoot", "rest"]) Assert.Equal((line, RefusalKind.QuestionWaiting), (line, stage.Ask(new(line))?.Kind));
                    Assert.Null(stage.Ask(new("pause")));
                    UntilReady();
                }
                Assert.Null(stage.Ask(new("strike")));
                List<Happening> all = [];
                stage.Scene.HappenedSince(0, all);
                came = (village.HealthOf(village.Player), steps, all.Count(one => one.What == "hit" && one.Who == "player"));

                void UntilReady()
                {
                    for (; stage.Play.BusyWith is not null; steps++) Assert.True(stage.Step(default, 1f / 60));
                }

                void Until(Func<bool> so)
                {
                    for (int i = 0; i < 1200 && !so(); i++) stage.Step(default, 1f / 60);
                    Assert.True(so());
                }
            });
            return came;
        }
    }

    [Fact]
    public void After_a_load_they_have_what_is_left_and_still_owe_the_rest() => Play("village", stage =>
    {
        Crossroads.Village.Village village = Of(stage);
        village.Harm.Hurt(village.Player, new(60, "a fall"));
        Assert.Null(stage.Ask(stage.Actions.Read("apply bandage 2")!.Value));
        Assert.Equal("You put on 2 bandages, and have 90% health.", Said(stage));
        for (int i = 0; i < Bandage; i++) stage.Step(default, 1f / 60);
        stage.Reload();
        village = Of(stage);
        Assert.Equal(("1 bandage", 1.5, .9), ($"{village.PackOf(village.Player)}", Math.Round(village.Uses.Owed(village.Player), 3), Math.Round(village.HealthOf(village.Player), 2)));
        Assert.Equal(RefusalKind.NotReady, stage.Ask(new("strike"))?.Kind);
        for (int i = 0; i < Bandage; i++) stage.Step(default, 1f / 60);
        Assert.Null(stage.Ask(new("strike")));
        Assert.Empty(village.Warned);
    });

    /// <summary>What they take off a body lies in the same pack. Nothing in the village is ever put down, so nobody is told that they could.</summary>
    [Fact]
    public void Their_pack_has_whatever_they_find_and_no_word_for_putting_it_down() => Play("village", stage =>
    {
        Crossroads.Village.Village village = Of(stage);
        for (int i = 0; i < 30; i++) stage.Step(default, 1f / 60);
        Held had = village.Search(village.Keeper);
        Assert.Null(stage.Ask(new("pack")));
        Assert.Equal(3 + had.Tools.Length, stage.Hands!.Search!.Own.Count);
        Assert.DoesNotContain(stage.Actions.All, action => action.Name is "drop" or "put" or "take");
        Assert.Empty(village.Warned);
    });

    private static Crossroads.Village.Village Of(Stage stage) => ((VillageScene)stage.Scene).Village;

    private static string Said(Stage stage)
    {
        List<Happening> all = [];
        stage.Scene.HappenedSince(0, all);
        return VillageWords.Say(all.Last(one => one.What == "bandage"));
    }

    private static ProductInputEvent[] Taps(ActionControl control) => [Edge(control, InputEdge.Pressed), Edge(control, InputEdge.Released)];
    private static void Tap(Window window, ActionControl control) => window.Send(Taps(control));

    private static ProductInputEvent Edge(ActionControl control, InputEdge edge) => Window.Edge(control, edge);

    private static void InTheWindow(string scene, Action<CrossroadsProduct, Window> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using CrossroadsProduct product = new(engine);
            Window window = new(engine, product, 1);
            product.Start();
            product.Stage.Start(scene);
            play(product, window);
        });
    }

    private static void Play(string scene, Action<Stage> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new Crossroads.Player.PlayerTuning(), scene);
            play(stage);
        });
    }
}
