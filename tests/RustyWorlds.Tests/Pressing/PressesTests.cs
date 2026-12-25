using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using static RustyWorlds.Tests.Pressing.Bout;

namespace RustyWorlds.Tests.Pressing;

/// <summary>From a finger to a deed: no press is lost and none counts twice, whatever the machine and the world are doing.</summary>
public sealed class PressesTests
{
    private readonly Bout bout = new();

    public static TheoryData<string> Paces => ["ten a second", "sixty a second", "three hundred a second", "uneven"];

    /// <summary>
    /// The same second and a half of blows at any pace: a tap, one that comes while the first is under way, and one held long
    /// enough to be hard. A key goes down and comes up before the update in which its step is made.
    /// </summary>
    [Theory]
    [MemberData(nameof(Paces))]
    public void Every_press_counts_once_at_any_pace(string pace)
    {
        Dictionary<int, Action> at = new() { [6] = () => bout.Tap(Blow), [18] = () => bout.Tap(Foot), [60] = () => bout.Down(Attack), [90] = () => bout.Up(Attack) };
        Random uneven = new(3);
        while (bout.Steps < 180)
        {
            // Only at a step on which every pace has an update can it be the same for all.
            if (at.Remove(bout.Steps, out Action? press)) press();
            bout.Update(pace switch { "ten a second" => 6, "sixty a second" => 1, "three hundred a second" => uneven.Next(5) == 0 ? 1 : 0, _ => Math.Min(uneven.Next(0, 6), at.Keys.Append(int.MaxValue).Min() - bout.Steps) });
        }
        Assert.Equal(["strike 6", "kick 36", "strike-hard 90"], bout.Done);
        Assert.Empty(bout.Told);
    }

    [Fact]
    public void One_press_strikes_once_however_long_it_is_held()
    {
        bout.Down(Blow);
        bout.Updates(300);
        bout.Up(Blow);
        bout.Updates(300);
        Assert.Equal(["strike 0"], bout.Done);
    }

    [Fact]
    public void A_key_that_went_down_and_up_between_two_steps_has_been_pressed_as_often_as_it_was()
    {
        bout.Tap(Blow);
        bout.Tap(Blow);
        bout.Updates(100);
        Assert.Equal(["strike 0", $"strike {Strike}"], bout.Done);
    }

    [Fact]
    public void Two_at_the_same_moment_are_done_in_the_order_in_which_they_came()
    {
        bout.Tap(Foot);
        bout.Tap(Blow);
        bout.Updates(100);
        Assert.Equal(["kick 0", $"strike {Kick}"], bout.Done);
    }

    /// <summary>A blow of thirty steps, and a press that is kept for ten.</summary>
    [Theory]
    [InlineData(29, true)]
    [InlineData(20, true)]
    [InlineData(19, false)]
    [InlineData(2, false)]
    public void A_press_a_moment_too_early_is_done_and_one_much_too_early_is_not(int after, bool done)
    {
        bout.Keeps = (_, why) => why.Kind == RefusalKind.NotReady ? 10 * Seconds : 0;
        bout.Tap(Blow);
        bout.Updates(after);
        bout.Tap(Foot);
        Assert.Equal(new Asked("kick"), bout.Keys.Kept);
        bout.Updates(100);
        Assert.Null(bout.Keys.Kept);
        Assert.Equal(done ? ["strike 0", "kick 30"] : ["strike 0"], bout.Done);
        // Either it is done or they are told why not, and never both.
        Assert.Equal(done ? [] : ["kick: You are still at your last blow."], bout.Told);
        Assert.Equal(done ? null : "kick", bout.Keys.Last?.Asked.Do);
    }

    [Fact]
    public void It_can_also_be_kept_until_they_can_act_again_or_not_at_all()
    {
        bout.Down(Attack);
        bout.Updates(25);
        bout.Up(Attack);
        bout.Update();
        bout.Tap(Foot);
        bout.Updates(Hard + 5);
        Assert.Equal(["strike-hard 25", $"kick {25 + Hard}"], bout.Done);
        bout.Updates(100);
        bout.Keeps = (_, _) => 0;
        bout.Done.Clear();
        bout.Tap(Blow);
        bout.Tap(Foot);
        Assert.Null(bout.Keys.Kept);
        Assert.Equal((new Asked("kick"), "You are still at your last blow."), (bout.Keys.Last!.Value.Asked, bout.Keys.Last.Value.Why.Why));
        bout.Updates(100);
        Assert.Single(bout.Done);
    }

    [Fact]
    public void Only_the_last_one_is_kept_and_pressing_the_same_again_is_no_news()
    {
        bout.Tap(Blow);
        bout.Update();
        for (int i = 0; i < 4; i++) bout.Tap(Blow);
        bout.Tap(Foot);
        bout.Tap(Foot);
        bout.Updates(200);
        Assert.Equal(["strike 0", $"kick {Strike}"], bout.Done);
        Assert.Equal(["strike: You are still at your last blow."], bout.Told);
    }

    [Fact]
    public void What_is_kept_does_not_run_out_while_the_world_stands_still()
    {
        bout.Keeps = (_, why) => why.Kind == RefusalKind.NotReady ? 10 * Seconds : 0;
        bout.Tap(Blow);
        bout.Updates(25);
        bout.Tap(Foot);
        bout.Menu = true;
        bout.Updates(1000);
        Assert.Equal((25, new Asked("kick")), (bout.Steps, bout.Keys.Kept));
        bout.Menu = false;
        bout.Updates(100);
        Assert.Equal(["strike 0", "kick 30"], bout.Done);
    }

    /// <summary>
    /// A game that is paused refuses all that is asked for. What was kept before that waits with the world, and what is pressed in
    /// the pause comes to nothing and is told why, also when it would have been kept.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pause_keeps_what_was_pressed_before_it_and_takes_nothing_new(bool isStillDown)
    {
        bout.Tap(Blow);
        bout.Updates(25);
        if (isStillDown) bout.Down(Shield);
        else bout.Tap(Foot);
        bout.Paused = true;
        bout.Updates(10);
        bout.Tap(Climb);
        Assert.Equal((new Asked("climb"), "It is paused."), (bout.Keys.Last?.Asked, bout.Keys.Last?.Why.Why));
        bout.Updates(1000);
        Assert.Equal(25, bout.Steps);
        Assert.Equal(["strike 0"], bout.Done);
        bout.Paused = false;
        bout.AtTheWall = true;
        bout.Updates(100);
        Assert.Equal(["strike 0", isStillDown ? "guard 30" : "kick 30"], bout.Done);
        Assert.Empty(bout.Told);
    }

    /// <summary>They let go while it is paused. The shield comes down and the bow is lowered once the world goes on, and nobody shoots.</summary>
    [Fact]
    public void What_was_begun_before_a_pause_and_let_go_in_it_ends_after_it()
    {
        foreach ((PlayerKey key, string begins, string ends, string[] told) in ((PlayerKey, string, string, string[])[])[(Shield, "guard", "lower-guard", []), (Bow, "draw", "lower-bow", ["shoot: It is paused."])])
        {
            Bout bout = new();
            bout.Down(key);
            bout.Updates(40);
            bout.Paused = true;
            bout.Up(key);
            bout.Updates(1000);
            Assert.Equal([$"{begins} 0"], bout.Done);
            Assert.Equal(told, bout.Told);
            bout.Paused = false;
            bout.Updates(20);
            Assert.Equal([$"{begins} 0", $"{ends} 41"], bout.Done);
            Assert.False(bout.Guards || bout.DrawnFor is not null);
        }
    }

    /// <summary>
    /// They let go in the pause and press again, in the pause or right as it is over. What they had begun ends once all the same,
    /// nobody shoots with the first draw, and only what was pressed after the pause begins anew.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pressing_again_in_a_pause_brings_nothing_back(bool afterIt)
    {
        foreach ((PlayerKey key, string begins, string ends) in ((PlayerKey, string, string)[])[(Shield, "guard", "lower-guard"), (Bow, "draw", "lower-bow")])
        {
            Bout bout = new();
            bout.Down(key);
            bout.Updates(40);
            bout.Paused = true;
            bout.Up(key);
            if (afterIt) bout.Paused = false;
            bout.Down(key);
            bout.Updates(3);
            if (!afterIt)
            {
                Assert.Equal((new Asked(begins), "It is paused."), (bout.Keys.Last?.Asked, bout.Keys.Last?.Why.Why));
                Assert.Equal([$"{begins} 0"], bout.Done);
                bout.Paused = false;
                bout.Updates(40);
                // It is still down, and does nothing until it is pressed again.
                bout.Up(key);
                bout.Updates(40);
                Assert.Equal([$"{begins} 0", $"{ends} 41"], bout.Done);
                Assert.False(bout.Guards || bout.DrawnFor is not null);
                continue;
            }
            bout.Up(key);
            bout.Updates(40);
            // A guard that was still up stays up. The bow was lowered, and is hardly drawn again.
            if (key == Shield) Assert.Equal(["guard 0", "lower-guard 43"], bout.Done);
            else Assert.Equal(["draw 0", "lower-bow 40", "draw 40"], bout.Done.Take(3));
        }
    }

    /// <summary>A blow they draw back for when the pause comes: let go in the pause it comes to nothing, and after it they strike.</summary>
    [Fact]
    public void A_blow_drawn_back_for_across_a_pause_is_struck_only_after_it()
    {
        bout.Down(Attack);
        bout.Updates(10);
        bout.Paused = true;
        bout.Updates(100);
        bout.Up(Attack);
        Assert.Equal((new Asked("strike"), "It is paused."), (bout.Keys.Last?.Asked, bout.Keys.Last?.Why.Why));
        bout.Down(Attack);
        bout.Paused = false;
        bout.Updates(25);
        bout.Up(Attack);
        Assert.Equal(["strike-hard 35"], bout.Done);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_waiting_world_goes_on_just_as_long_as_what_was_pressed(bool waits)
    {
        bout.Time.Waits = waits;
        bout.Updates(10);
        int began = bout.Steps;
        Assert.Equal(waits ? 0 : 10, began);
        bout.Tap(Blow);
        bout.Updates(5);
        bout.Tap(Foot);
        bout.Updates(200);
        Assert.Equal([$"strike {began}", $"kick {began + Strike}"], bout.Done);
        Assert.Equal(waits ? Strike + Kick : 215, bout.Steps);
    }

    /// <summary>Dagger #9614: an enemy who kept striking once locked the player out.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Whatever_is_pressed_while_a_blow_lands_on_them_comes_after_it_and_never_once_they_have_fallen(bool falls)
    {
        bout.Struck();
        bout.Updates(3);
        bout.Tap(Blow);
        bout.Updates(3);
        bout.Fallen = falls;
        bout.Updates(100);
        Assert.Equal(falls ? [] : [$"strike {Stagger}"], bout.Done);
        Assert.Equal(falls ? ["strike: You are down."] : [], bout.Told);
    }

    /// <summary>Dagger #11411: a guard asked for during one's own blow comes up straight after it, and a tap raises it for a moment.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_guard_asked_for_during_a_blow_comes_up_after_it_whether_it_is_held_or_tapped(bool tapped)
    {
        bout.Time.Waits = true;
        bout.Tap(Blow);
        bout.Updates(4);
        bout.Down(Shield);
        if (tapped) bout.Up(Shield);
        bout.Updates(Strike);
        Assert.True(bout.Guards);
        bout.Updates(100);
        Assert.Equal(!tapped, bout.Guards);
        if (tapped) Assert.Equal(["strike 0", $"guard {Strike}", $"lower-guard {Strike}"], bout.Done);
        // Holding it takes time, so that it tires them in a world that waits as well.
        Assert.Equal(tapped ? GuardAtLeast : 104, bout.Tired);
        int steps = bout.Steps;
        bout.Up(Shield);
        bout.Updates(100);
        Assert.False(bout.Guards);
        Assert.Equal(tapped ? steps : steps + 1, bout.Steps);
        Assert.Empty(bout.Told);
    }

    [Fact]
    public void A_blow_pressed_while_a_guard_is_wanted_goes_first_and_the_guard_comes_up_after_it()
    {
        bout.Tap(Blow);
        bout.Update();
        bout.Down(Shield);
        bout.Tap(Foot);
        bout.Updates(100);
        Assert.Equal(["strike 0", $"kick {Strike}", $"guard {Strike + Kick}"], bout.Done);
        // One that was let go before the later press could be done is the earlier of two, and only the last is kept.
        bout.Up(Shield);
        bout.Updates(100);
        bout.Done.Clear();
        bout.Tap(Blow);
        bout.Down(Shield);
        bout.Tap(Foot);
        bout.Up(Shield);
        bout.Updates(100);
        Assert.Equal(["strike", "kick"], bout.Done.Select(one => one.Split(' ')[0]));
        Assert.Equal(["guard: You are still at your last blow."], bout.Told);
    }

    [Theory]
    [InlineData(0, "strike")]
    [InlineData(19, "strike")]
    [InlineData(20, "strike-hard")]
    [InlineData(300, "strike-hard")]
    public void Letting_go_does_what_the_time_it_was_held_says_and_a_waiting_world_goes_on_meanwhile(int held, string deed)
    {
        bout.Time.Waits = true;
        bout.Down(Attack);
        Assert.Equal(0, bout.Steps);
        bout.Updates(held);
        Assert.Equal((held, 0), (bout.Steps, bout.Done.Count));
        Assert.Equal(held * Seconds, bout.Keys.Drawing!.Value.Seconds, 9);
        bout.Up(Attack);
        Assert.Null(bout.Keys.Drawing);
        Assert.Equal([$"{deed} {held}"], bout.Done);
    }

    [Theory]
    [InlineData(Draws)]
    [InlineData(5)]
    public void A_bow_shoots_when_it_is_let_go_and_drawn(int held)
    {
        bout.Time.Waits = true;
        bout.Down(Bow);
        bout.Updates(held);
        bout.Up(Bow);
        bout.Updates(100);
        Assert.Equal(["draw 0", $"shoot {Draws}"], bout.Done);
        Assert.Equal(Draws, bout.Steps);
    }

    /// <summary>Dagger #10592 and #10870: a screen opens, a line is typed, the window loses the keyboard, each with everything held.</summary>
    [Fact]
    public void Whoever_loses_the_keys_loses_what_was_held_and_kept_and_strikes_no_blow()
    {
        bout.Down(Shield);
        bout.Down(Bow);
        bout.Updates(Draws);
        bout.Tap(Blow);
        bout.Down(Attack);
        bout.Updates(3);
        bout.Tap(Foot);
        bout.Done.Clear();
        bout.Keys.Lose("the pack");
        Assert.Equal(["lower-guard 27", "lower-bow 27"], bout.Done);
        Assert.Equal(["kick: That came to nothing, because the pack took the keys.", "strike: That came to nothing, because the pack took the keys."], bout.Told);
        Assert.Equal((null, null), (bout.Keys.Kept, bout.Keys.Drawing));
        bout.Done.Clear();
        bout.Updates(100);
        Assert.False(bout.Guards);
        // What is still down when they have the keys again does nothing, and neither does letting it go.
        bout.Keys.Regain();
        foreach (PlayerKey key in (PlayerKey[])[Shield, Bow, Attack]) bout.Up(key);
        bout.Updates(100);
        Assert.Empty(bout.Done);
        bout.Tap(Attack);
        Assert.Single(bout.Done);
    }

    /// <summary>
    /// J was down when the console opened and still is. They draw back with the mouse, and lift J. That was no part of this
    /// blow, which goes on until the mouse is let go.
    /// </summary>
    [Fact]
    public void A_button_that_lost_its_key_lets_go_of_nothing_that_another_began()
    {
        bout.Down(Attack, "J");
        bout.Down(Shield, "Q");
        bout.Updates(3);
        bout.Keys.Lose("the console");
        bout.Keys.Regain();
        bout.Done.Clear();
        bout.Down(Attack, "mouse");
        bout.Down(Shield, "R");
        bout.Updates(3);
        bout.Up(Attack, "J");
        bout.Up(Shield, "Q");
        Assert.Equal((Attack, true), (bout.Keys.Drawing?.Key, bout.Guards));
        bout.Updates(20);
        bout.Up(Shield, "R");
        bout.Updates(20);
        Assert.False(bout.Guards);
        bout.Up(Attack, "mouse");
        bout.Updates(20);
        Assert.Equal("strike-hard", bout.Done[^1].Split(' ')[0]);
        Assert.DoesNotContain(bout.Done, done => done.StartsWith("strike "));
    }

    /// <summary>With two buttons down for one key the last to come up lets go, and one that is told of twice still is one.</summary>
    [Fact]
    public void Of_two_buttons_for_one_key_the_last_lets_go()
    {
        bout.Down(Shield, "Q");
        bout.Down(Shield, "Q");
        bout.Down(Shield, "R");
        bout.Up(Shield, "Q");
        bout.Up(Shield, "Q");
        bout.Updates(40);
        Assert.True(bout.Guards);
        bout.Up(Shield, "R");
        bout.Updates(40);
        Assert.False(bout.Guards);
    }

    [Fact]
    public void What_is_pressed_while_a_screen_has_the_keys_has_its_reason()
    {
        bout.Keys.Lose("the pack");
        bout.Tap(Blow);
        bout.Tap(Attack);
        bout.Keys.Press(new("kick"));
        bout.Updates(100);
        Assert.Empty(bout.Done);
        Assert.Equal(["strike", "strike", "kick"], bout.Told.Select(one => one.Split(':')[0]));
        Assert.All(bout.Told, one => Assert.EndsWith(": The keys belong to the pack now.", one));
    }

    [Fact]
    public void A_shot_that_is_lost_before_it_could_be_loosed_leaves_no_bow_drawn()
    {
        bout.Down(Bow);
        bout.Updates(3);
        bout.Up(Bow);
        Assert.Equal(new Asked("shoot"), bout.Keys.Kept);
        bout.Keys.Lose("the console");
        Assert.Null(bout.DrawnFor);
        Assert.Equal(["draw 0", "lower-bow 3"], bout.Done);
    }

    [Fact]
    public void Several_buttons_for_the_same_are_down_as_long_as_one_of_them_is()
    {
        bout.Down(Shield);
        bout.Down(Shield);
        bout.Updates(30);
        bout.Up(Shield);
        bout.Updates(30);
        Assert.True(bout.Guards);
        bout.Up(Shield);
        bout.Updates(30);
        Assert.False(bout.Guards);
        Assert.Equal(["guard 0", "lower-guard 60"], bout.Done);
    }

    /// <summary>Wandering #9143: the reason is another one there, and the game gives it a time of its own.</summary>
    [Theory]
    [InlineData(29, true)]
    [InlineData(31, false)]
    public void A_climb_pressed_just_before_the_wall_takes_hold(int early, bool holds)
    {
        bout.Keeps = (asked, why) => asked.Do == "climb" && why.Kind == RefusalKind.TooFar ? .5 : 0;
        bout.Tap(Climb);
        bout.Updates(early);
        bout.AtTheWall = true;
        bout.Updates(100);
        Assert.Equal(holds ? [$"climb {early + 1}"] : [], bout.Done);
        Assert.Equal(holds ? [] : ["climb: There is nothing to climb here."], bout.Told);
    }

    /// <summary>Wandering #9879: a button beside you, a boat, the wall.</summary>
    [Fact]
    public void A_key_for_several_things_does_only_the_first_that_fits()
    {
        bout.Keeps = (asked, why) => asked.Do == "climb" && why.Kind == RefusalKind.TooFar ? .5 : 0;
        bout.Tap(Reach);
        Assert.Equal(new Asked("climb"), bout.Keys.Kept);
        bout.Updates(10);
        bout.AtTheWall = true;
        bout.Updates(10);
        Assert.Equal(["climb 11"], bout.Done);
        bout.AtTheWall = false;
        bout.Keeps = (_, _) => 0;
        bout.Tap(Reach);
        Assert.Equal("There is nothing to pull here.", bout.Keys.Last?.Why.Why);
    }

    /// <summary>Wandering #11390: nothing moves until the ground is there, and in a waiting world nothing moves then either.</summary>
    [Fact]
    public void What_is_asked_for_while_the_ground_loads_is_done_once_it_is_there()
    {
        bout.Time.Waits = bout.Loads = true;
        bout.Tap(Blow);
        bout.Updates(500);
        Assert.Equal((0, 0), (bout.Steps, bout.Done.Count));
        bout.Loads = false;
        bout.Updates(100);
        Assert.Equal(["strike 0"], bout.Done);
        Assert.Equal(Strike, bout.Steps);
    }

    /// <summary>Wandering #8904.</summary>
    [Fact]
    public void What_makes_no_sense_is_refused_once()
    {
        bout.Tap(PlayerKey.Once(new Asked("fly")));
        bout.Updates(100);
        Assert.Equal((1, "There is no 'fly'."), (bout.Asks, bout.Keys.Last?.Why.Why));
        Assert.Throws<ArgumentException>(() => PlayerKey.Once());
        Assert.Throws<ArgumentOutOfRangeException>(() => PlayerKey.LetGo(new("strike"), new("strike-hard"), after: 0));
    }

    /// <summary>Somebody under a low beam who crouches while they hold a key: they stand up as soon as there is room, and never without.</summary>
    [Fact]
    public void What_cannot_end_yet_ends_as_soon_as_it_can()
    {
        List<string> done = [];
        bool beam = true;
        Refusal? Would(Asked asked) => asked.Do == "stand" && beam ? new(RefusalKind.NotReady, "There is no room to stand up here.") : null;
        Presses keys = new(asked => { if (Would(asked) is Refusal no) return no; done.Add(asked.Do); return null; }, Would);
        PlayerKey crouch = PlayerKey.While(new("crouch"), new("stand"));
        keys.Down(crouch);
        keys.Up(crouch);
        for (int i = 0; i < 10; i++) keys.Stepped(Seconds);
        Assert.Equal(["crouch"], done);
        // Pressed again meanwhile, they mean to stay down.
        keys.Down(crouch);
        beam = false;
        keys.Stepped(Seconds);
        Assert.Equal(["crouch"], done);
        beam = true;
        keys.Lose("the pack");
        keys.Stepped(Seconds);
        beam = false;
        keys.Stepped(Seconds);
        Assert.Equal(["crouch", "stand"], done);
    }

    [Fact]
    public void Another_scene_begins_with_nothing_held_or_kept()
    {
        Presses keys = null!;
        List<string> done = [];
        bool ready = false;
        // What was kept begins another scene as it is done.
        Refusal? Would(Asked _) => ready ? null : new(RefusalKind.NotReady, "Not yet.");
        keys = new(asked => { if (Would(asked) is Refusal no) return no; done.Add(asked.Do); keys.Forget(); return null; }, Would);
        keys.Down(Shield);
        keys.Down(Attack);
        keys.Press(new("go-in"));
        ready = true;
        for (int i = 0; i < 10; i++) keys.Stepped(Seconds);
        Assert.Equal(["go-in"], done);
        Assert.Equal((null, null), (keys.Kept, keys.Drawing));
    }

    [Fact]
    public void A_step_in_which_nothing_is_pressed_uses_no_memory_and_asks_for_nothing()
    {
        bout.Tap(Blow);
        bout.Down(Shield);
        bout.Updates(100);
        int asks = bout.Asks;
        Assert.Equal(0, Memory.Least(5, () => { for (int i = 0; i < 1000; i++) bout.Keys.Stepped(Seconds); }));
        bout.Down(Attack);
        Assert.Equal(0, Memory.Least(5, () => { for (int i = 0; i < 1000; i++) bout.Keys.Stepped(Seconds); }));
        Assert.Equal(asks, bout.Asks);
    }
}
