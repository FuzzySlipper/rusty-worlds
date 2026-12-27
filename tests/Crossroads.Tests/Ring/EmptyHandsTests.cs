using System.Numerics;
using Crossroads.Ring;
using Xunit;
using DoingIs = RustyWorlds.Actors.DoingIs;
using GuardIs = RustyWorlds.Actors.GuardIs;
using GuardedBlow = RustyWorlds.Actors.GuardedBlow;
using WeaponArm = RustyWorlds.Actors.WeaponArm;

namespace Crossroads.Tests.Ring;

/// <summary>What a game can say about guards, by who guards and who strikes, and Crossroads' own example of it: empty hands (docs/fighting-in-code.md).</summary>
public sealed class EmptyHandsTests
{
    private const float Step = 1f / 60;

    [Theory]
    [InlineData(.15f)]
    [InlineData(1.5f)]
    public void Empty_hands_hold_off_fists_however_long_they_are_up(float before)
    {
        RingFight fight = Begins(RingValues.Fists, Blow.Thrust, empty: true);
        Seen blow = Next(fight, before);
        Assert.Equal(Came.Stopped, blow.Came);
        Assert.Equal(0, blow.Stopped!.Value.Opens);
    }

    [Fact]
    public void They_turn_a_sword_aside_in_their_first_moments_and_he_is_open_for_it()
    {
        RingFight fight = Begins(RingValues.Sword, Blow.Above, empty: true);
        Seen blow = Next(fight, .15f);
        Assert.Equal(Came.Stopped, blow.Came);
        Assert.Equal((0f, EmptyHands.OpenFor), (blow.Stopped!.Value.Cost, blow.Stopped.Value.Opens));
        Assert.EndsWith("His weapon was turned aside, and he is open.", blow.Says, StringComparison.Ordinal);
        fight.Yours.Asks(false);
        Fighter he = fight.Foes[0];
        for (float passed = 0; passed < EmptyHands.OpenFor - .05f; passed += Step)
        {
            Goes(fight);
            Assert.True(he.Is is DoingIs.Strike or DoingIs.Recovery, $"{he.Is} after {passed}");
        }
    }

    [Fact]
    public void Held_up_longer_they_let_it_through_and_the_sentence_says_why()
    {
        RingFight fight = Begins(RingValues.Sword, Blow.Above, empty: true);
        Seen blow = Next(fight, .5f);
        Assert.True(blow.Came is Came.Blade or Came.Smear);
        Assert.Equal(Guarded.Through, blow.Guard);
        Assert.EndsWith(" You had your hands up too long to turn a sword.", blow.Says, StringComparison.Ordinal);
        Assert.Equal(fight.Values.Breath.Most, fight.Yours.Breath);
    }

    [Fact]
    public void What_is_written_down_of_a_blow_has_the_hands_that_decided()
    {
        // You begin with a sword, and put it away while he draws back.
        RingFight fight = Begins(RingValues.Sword, Blow.Above, empty: false);
        while (fight.Foes[0].HitsIn is null) Goes(fight);
        fight.Values.Takes(RingValues.Empty);
        Seen blow = Next(fight, .5f);
        Assert.Equal(Guarded.Through, blow.Guard);
        fight.Values.Takes(RingValues.WithSword);
        for (int i = 0; i < 30; i++) Goes(fight);
        Assert.Equal(RingValues.Empty, (string)blow.Values["hands"]!);
    }

    [Fact]
    public void Two_who_strike_at_the_same_guard_get_two_answers()
    {
        RingFight fight = Begins(RingValues.Fists, null, empty: true, values => { values.Joined(RingValues.InFront); values.JoinedBy(RingValues.Sword); });
        Assert.Equal((Held.Nothing, Held.Sword), (fight.Foes[0].Kind.Holds, fight.Foes[1].Kind.Holds));
        fight.Yours.Asks(true);
        HashSet<(int By, Came Came)> came = [];
        for (int i = 0; i < 60 * 12; i++)
        {
            Goes(fight);
            foreach (Fighter foe in fight.Foes) if (foe.Last is { Came: not Came.UnderWay } last && !fight.Yours.Winded && fight.Yours.Counts) came.Add((foe.Number, last.Came is Came.Blade ? Came.Smear : last.Came));
        }
        Assert.Contains((1, Came.Stopped), came);
        Assert.Contains((2, Came.Smear), came);
        Assert.DoesNotContain((1, Came.Smear), came);
        Assert.DoesNotContain((2, Came.Stopped), came);
    }

    [Fact]
    public void With_a_sword_in_your_hand_the_rule_changes_nothing()
    {
        int stopped = 0;
        foreach (string who in (string[])[RingValues.Sword, RingValues.Axe, RingValues.Rat, RingValues.Giant])
            Assert.Equal(After(who, GuardRules.Usual), After(who, EmptyHands.Rules));

        Assert.True(stopped > 10, $"{stopped} stopped");

        string After(string who, GuardRules rules)
        {
            RingFight fight = Begins(who, null, empty: false, rules: rules);
            for (int i = 0; i < 60 * 40; i++)
            {
                if (i % 70 == 0) fight.Yours.Asks(true);
                if (i % 70 == 40) fight.Yours.Asks(false);
                if (i % 70 == 45) fight.Strike(hard: i % 140 == 45);
                Goes(fight);
            }
            stopped += fight.Stopped;
            return fight.Everything;
        }
    }

    [Fact]
    public void He_turns_your_sword_aside_by_the_same_rule_and_can_hold_off_only_your_fists()
    {
        // As he has just raised his hands, your sword is turned aside, and you can neither strike nor guard for a while.
        RingFight fight = Guards(empty: false, after: .02f);
        Assert.EndsWith("Your weapon was turned aside, and you are open.", fight.YourCame, StringComparison.Ordinal);
        fight.Yours.Asks(true);
        for (float passed = 0; passed < EmptyHands.OpenFor - .05f; passed += Step)
        {
            Goes(fight);
            Assert.Equal(0, fight.Yours.Height);
            Assert.False(fight.Strike(hard: false));
        }
        Assert.Equal(YourSide.TurnedAway, fight.Yours.WasHeldBack);
        for (int i = 0; i < 30; i++) Goes(fight);
        Assert.True(fight.Yours.Counts);

        // Up for longer, they don't stop it any more.
        Assert.EndsWith("He had his hands up too long to turn a sword.", Guards(empty: false, after: .6f).YourCame, StringComparison.Ordinal);
        // And your fists he can hold off either way.
        foreach (float after in (float[])[.02f, .6f]) Assert.Equal((1, 0), (Guards(empty: true, after).YouWereStopped, Guards(empty: true, after).YouStruck));

        static RingFight Guards(bool empty, float after)
        {
            RingFight fight = Begins(RingValues.Fists, null, empty, values =>
            {
                Slide(values, "guard.often", 1, RingValues.Fists);
                Slide(values, "waits", 5, RingValues.Fists);
                Slide(values, "warning", .2f);
            }, far: 1.4f);
            Fighter he = fight.Foes[0];
            for (int i = 0; i < 60 * 60 && he.GuardIs != GuardIs.Rising; i++) Goes(fight);
            Assert.Equal(GuardIs.Rising, he.GuardIs);
            for (float passed = 0; passed < after; passed += Step) Goes(fight);
            // From near enough for an empty hand.
            Vector3 near = he.Feet + Vector3.Normalize(-he.Feet) * 1.2f;
            Assert.True(fight.Strike(hard: false));
            while (fight.YourCame is null) Goes(fight, near);
            return fight;
        }
    }

    [Fact]
    public void Raised_in_time_they_last_without_end_and_neither_holding_nor_tapping_does()
    {
        RingValues values = new();
        values.Takes(RingValues.Empty);
        foreach (string who in (string[])[RingValues.Sword, RingValues.Axe])
        {
            values.Choose(who);
            Dictionary<string, MadeUp.Guarding> ways = MadeUp.Guards(values).Where(one => one.Foes == 1).ToDictionary(one => one.Does);
            Assert.True(ways["timed"] is { Struck: 0, Broke: 0, Stopped: > 20 }, $"{who}: {ways["timed"]}");
            // Out of breath they come up again by themselves, now and then just in time.
            Assert.True(ways["held"].Struck > 20 * ways["held"].Stopped && ways["held"].Struck > 20, $"{who}: {ways["held"]}");
            Assert.True(ways["tapped"].Struck > 3 * ways["tapped"].Stopped, $"{who}: {ways["tapped"]}");
        }
    }

    [Fact]
    public void One_sees_whether_hands_are_up_to_turn_a_weapon_or_to_cover()
    {
        RingFight fight = Begins(RingValues.Sword, null, empty: true);
        fight.Yours.Asks(true);
        for (float up = 0; up < 1; up += Step)
        {
            Goes(fight);
            bool first = up + Step < EmptyHands.Turns - .01f;
            if (up > .15f && MathF.Abs(up - EmptyHands.Turns) > .1f) Near(first ? EmptyHands.Reaching : EmptyHands.Covering, fight.Yours.ArmDrawn());
            if (first) Assert.True(fight.Yours.AtFirst);
        }
        Assert.False(fight.Yours.AtFirst);

        static void Near(WeaponArm one, WeaponArm other) => Assert.True(Vector3.Distance(one.Hand, other.Hand) < .02f, $"{one} {other}");
    }

    // What a game can say beyond that example.

    [Fact]
    public void A_game_can_let_a_guard_take_a_part_of_a_blow_and_ask_another_price()
    {
        List<(GuardedBlow Blow, Exchange Of)> asked = [];
        GuardRules half = new() { Meets = (ref GuardedBlow blow, ref Exchange of) => { asked.Add((blow, of)); (blow.Stops, blow.Costs) = (.5f, 7); } };
        RingFight fight = Begins(RingValues.Axe, Blow.Above, empty: false, rules: half);
        Seen blow = Next(fight, .3f);
        Assert.True(blow.Came is Came.Blade or Came.Smear);
        Assert.EndsWith(" Your guard took 50 percent of it.", blow.Says, StringComparison.Ordinal);
        Assert.Equal(fight.Values.Breath.Most - 7, fight.Yours.Breath, 2);
        // It was asked once, and told who and with what, and what usually comes of it.
        (GuardedBlow told, Exchange of) = Assert.Single(asked);
        Assert.Equal((1, Held.Axe, Blow.Above, true, 0, Held.Sword, 1f, 0f, false), (of.By, of.With, of.Blow, of.Hard, of.At, of.Holds, told.Stops, told.Costs, told.Breaks));
        Assert.InRange(told.Up, .2f, .35f);
        Assert.InRange(told.Off, -5, 5);
    }

    [Fact]
    public void A_game_can_break_a_guard_or_keep_one_whole()
    {
        RingFight breaks = Begins(RingValues.Sword, Blow.Above, empty: false, rules: new() { Meets = static (ref GuardedBlow blow, ref Exchange of) => blow.Breaks = true });
        Assert.Equal(Came.Broke, Next(breaks, .2f).Came);
        Assert.True(breaks.Yours.Winded);

        // A blow that would take the last breath of a tired guard doesn't break this one.
        RingFight whole = Begins(RingValues.Giant, Blow.Above, empty: false, values => { values.Guards(RingValues.AsBefore); Slide(values, "breath.most", 25); Slide(values, "guard.holds", 0); },
            rules: new() { Meets = static (ref GuardedBlow blow, ref Exchange of) => { Assert.True(blow.Breaks); blow.Breaks = false; } });
        Assert.Equal(Came.Stopped, Next(whole, .2f).Came);
        Assert.False(whole.Yours.Winded);
    }

    [Fact]
    public void A_game_can_say_who_may_guard_and_with_which_values()
    {
        RingFight none = Begins(RingValues.Sword, Blow.Above, empty: true, rules: new() { Raises = static (ref RaisedGuard guard) => guard.Forbids = guard.Holds == Held.Nothing ? "you have nothing to guard with" : null });
        Seen blow = Next(none, .3f);
        Assert.Equal(0, none.Yours.Height);
        Assert.EndsWith("you have nothing to guard with.", blow.Says, StringComparison.Ordinal);

        // This one stays fresh for longer, whoever has it, and covers all round.
        RingFight wide = Begins(RingValues.Sword, null, empty: false, rules: new() { Raises = static (ref RaisedGuard guard) => guard.Values = guard.Values with { Grace = 2, Covers = 180 } });
        wide.Yours.Asks(true);
        for (float up = 0; up < 1.9f; up += Step) Goes(wide);
        Assert.Equal(0, wide.Yours.Tired);
        Assert.Equal(Guarded.Stopped, wide.Yours.Covers(new(0, 0, 3), out float off));
        Assert.True(MathF.Abs(off) > 170);
    }

    [Fact]
    public void A_game_can_have_a_guard_cover_a_side_that_it_usually_does_not()
    {
        RingFight fight = Begins(RingValues.Sword, Blow.Above, empty: false, rules: new() { Meets = static (ref GuardedBlow blow, ref Exchange of) => { Assert.Equal(0, blow.Stops); blow.Stops = 1; } });
        fight.Yours.Asks(true);
        for (int i = 0; i < 60 * 20 && fight.Struck + fight.Stopped == 0; i++) Goes(fight, looks: Vector3.UnitZ);
        Assert.Equal((0, 1), (fight.Struck, fight.Stopped));
    }

    private static void Slide(RingValues values, string name, float to, string owner = RingValues.You) => values.Set(RingValues.All.First(dial => dial.Owner == owner && dial.Name == name), to);

    private static RingFight Begins(string who, Blow? only, bool empty, Action<RingValues>? with = null, GuardRules? rules = null, float? far = null)
    {
        RingValues values = new();
        values.Choose(who);
        values.Takes(empty ? RingValues.Empty : RingValues.WithSword);
        with?.Invoke(values);
        RingFight fight = new(values, null) { Only = only, Rules = rules ?? EmptyHands.Rules };
        fight.Begin(new(0, 0, -(far ?? values.Foe.Threatens)), default);
        return fight;
    }

    private static void Goes(RingFight fight, Vector3 feet = default, Vector3? looks = null) =>
        fight.Step(Step, feet, feet + Vector3.UnitY * 1.65f, looks ?? Vector3.Normalize(fight.Foes[0].Feet + Vector3.UnitY * 1.2f - feet - Vector3.UnitY * 1.65f));

    /// <summary>His next blow, with the guard raised so long before its hit point and held.</summary>
    private static Seen Next(RingFight fight, float before)
    {
        Fighter he = fight.Foes[0];
        for (int i = 0; i < 60 * 30; i++)
        {
            if (!fight.Yours.Holds && he.HitsIn <= before) fight.Yours.Asks(true);
            Goes(fight);
            if (he.Last is { Came: not Came.UnderWay } last) return last;
        }
        throw new InvalidOperationException("No blow came in half a minute.");
    }
}
