using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>What a hit does to people in a roster, once the game wants the nine steps: they flinch, stagger, are pushed and lose their own blow.</summary>
public sealed class StruckTests
{
    private const float Seconds = .05f;

    [Theory]
    [InlineData(false, DoingIs.Flinch)]
    [InlineData(true, DoingIs.Stagger)]
    public void One_who_is_struck_between_the_warning_and_the_hit_point_loses_the_blow(bool heavy, DoingIs becomes)
    {
        Hamlet game = Field();
        OneWish mind = new("nothing");
        ActorId guard = Put(game, "guard", 0), captain = Put(game, "captain", 1);
        Give(game, captain, mind);
        game.Attacks["cut"] = game.Attacks["cut"] with { Heavy = heavy, Push = .4f };
        // He began a little later, so his hit point is still to come.
        Assert.True(game.Strikes.Begin(guard, "cut", at: captain));
        game.Strikes.Step(Seconds);
        Assert.True(game.Strikes.Begin(captain, "cut", at: guard));
        while (game.LifeOf(captain) == 20) game.Strikes.Step(Seconds);
        Doing doing = DoingOf(game, captain);
        Assert.Equal((becomes, null, Stance.Standing), (doing.Is, doing.Attack, doing.Now));
        for (int i = 0; i < 60; i++) game.Strikes.Step(Seconds);
        Assert.Equal((10, 17, DoingIs.Free), (game.LifeOf(guard), game.LifeOf(captain), doing.Is));
        Assert.Contains(mind.Heard, news => news.Kind == NewsKind.BrokeOff && news.Who == guard);
        LoggedStrike lost = Assert.Single(game.Log.Last, logged => logged.Why == WhyMissed.BrokenOff);
        Assert.Contains($"a hit had them {(heavy ? "stagger" : "flinch")}", lost.Says);
    }

    [Fact]
    public void A_game_can_have_them_give_a_blow_up()
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), captain = Put(game, "captain", 1);
        Assert.True(game.Strikes.Begin(guard, "cut", at: captain));
        game.Strikes.Step(Seconds);
        DoingOf(game, guard).Stops();
        for (int i = 0; i < 20; i++) game.Strikes.Step(Seconds);
        Assert.Equal((20, DoingIs.Free, null), (game.LifeOf(captain), DoingOf(game, guard).Is, DoingOf(game, guard).At));
        Assert.Contains("because they gave it up", Assert.Single(game.Log.Last).Says);
    }

    [Fact]
    public void Whoever_flinches_or_staggers_can_begin_nothing_until_it_is_over()
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), captain = Put(game, "captain", 1);
        game.Attacks["cut"] = game.Attacks["cut"] with { Heavy = true };
        OneWish mind = new("nothing");
        Give(game, captain, mind);
        Strike(game, guard, "cut", steps: 5);
        Assert.True(game.Strikes.Begin(captain, "cut", at: guard));
        Assert.Equal((NewsKind.Refused, "busy"), (mind.Heard[^1].Kind, mind.Heard[^1].Why));
        for (int i = 0; i < 20; i++) game.Strikes.Step(Seconds);
        Assert.True(game.Strikes.Begin(captain, "cut", at: guard));
        Assert.Equal(NewsKind.Began, mind.Heard[^1].Kind);
    }

    /// <summary>With the steps a friend's blow and one that can't harm them ask nothing of a guard.</summary>
    [Fact]
    public void A_blow_that_may_not_hurt_them_does_not_tire_their_guard()
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), captain = Put(game, "captain", 1);
        int asked = 0;
        game.AsksGuard = (ref Impact<BlowAt> hit) => (asked, hit.Stops) = (asked + 1, 1);
        game.Attacks["cut"] = game.Attacks["cut"] with { Push = 1 };
        game.Steps!.Allows = static (ref Impact<BlowAt> hit) => hit.Spare("a friend");
        Strike(game, guard, "cut");
        Assert.Equal((0, WhyMissed.ByTheRules, "a friend"), (asked, WhyMissed.ByTheRules, game.Log.Last[^1].Why));
        game.Steps.Allows = null;
        game.Immune = who => who == captain;
        Strike(game, guard, "cut");
        Assert.Equal((0, null, 20), (asked, DoingOf(game, captain, orNone: true), game.LifeOf(captain)));
        game.Immune = _ => false;
        Strike(game, guard, "cut");
        Assert.Equal((1, 20), (asked, game.LifeOf(captain)));
        // Half of it gets through.
        game.AsksGuard = static (ref Impact<BlowAt> hit) => hit.Stops = .5f;
        Strike(game, guard, "cut");
        Assert.Equal(18.5, game.LifeOf(captain));
    }

    /// <summary>What a game puts after a step is asked in a roster as it is without one, and after the harm it knows how much was lost.</summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(0f)]
    public void Every_step_and_all_that_was_put_after_them_is_asked_once_and_in_order(float stops)
    {
        Hamlet game = Field();
        List<string> asked = [];
        HitSteps<BlowAt> steps = game.Steps!;
        HitRule<BlowAt> Says(string what) => (ref Impact<BlowAt> hit) => asked.Add($"{what} {hit.Lost}");
        (steps.Allows, steps.Noticed, steps.Aside, steps.Strength, steps.Critical, steps.Armour, steps.Stays, steps.Push) = (Says("1"), Says("2"), Says("3"), Says("4"), Says("5"), Says("6"), Says("8"), Says("9"));
        foreach (HitStep step in Enum.GetValues<HitStep>()) steps.After(step, $"after {step}", Says($"{(int)step}+"));
        game.AsksGuard = (ref Impact<BlowAt> hit) => hit.Stops = stops;
        ActorId guard = Put(game, "guard", 0);
        Put(game, "captain", 1);
        Strike(game, guard, "cut");
        int lost = stops > 0 ? 0 : 3;
        Assert.Equal(["1 0", "1+ 0", "2 0", "2+ 0", "3 0", "3+ 0", "4 0", "4+ 0", "5 0", "5+ 0", "6 0", "6+ 0", $"7+ {lost}", $"8 {lost}", $"8+ {lost}", $"9 {lost}", $"9+ {lost}"], asked);
    }

    /// <summary>Whose weapon a guard turned aside is open for as long as the game says, counted from the hit point, and can't strike in that time.</summary>
    [Theory]
    [InlineData(0f, 1.2f, 1.2f)]
    [InlineData(.2f, 1.2f, 1.2f)]
    [InlineData(0f, .1f, .5f)]
    public void Whose_weapon_was_turned_aside_strikes_no_sooner_than_that_is_over(float lasts, float opens, float free)
    {
        const float step = .01f;
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), captain = Put(game, "captain", 1);
        game.Attacks["cut"] = game.Attacks["cut"] with { Recovery = .5f, Lasts = lasts };
        game.AsksGuard = (ref Impact<BlowAt> hit) =>
        {
            hit.Stops = 1;
            DoingOf(game, hit.Of.By).Opens(opens);
        };
        Doing doing = new();
        Assert.True(game.Roster.TryGet(guard, out Actor? actor));
        actor.Add(doing);
        Assert.True(game.Strikes.Begin(guard, "cut", at: captain));
        float open = 0, clock = 0;
        do
        {
            game.Strikes.Step(step);
            clock += step;
            if (doing.Is == DoingIs.Recovery) open += step;
            if (doing.Is != DoingIs.Recovery) continue;
            Assert.True(doing.IsOpen);
            game.Strikes.Begin(guard, "cut", at: captain);
            Assert.Equal(1u, doing.Count);
        }
        while (doing.Is != DoingIs.Free && clock < 5);
        Assert.Equal(free, open, .021f);
        Assert.Equal(.2f + lasts + free, clock, .021f);
        Assert.False(doing.IsOpen);
        game.Strikes.Begin(guard, "cut", at: captain);
        Assert.Equal(2u, doing.Count);
    }

    /// <summary>However somebody goes down, they are down at once, their blow is gone, and it is written in one place.</summary>
    [Theory]
    [InlineData("on purpose", false)]
    [InlineData("cold", false)]
    [InlineData("on purpose", true)]
    [InlineData("cold", true)]
    public void Somebody_who_goes_down_during_their_own_blow_hurts_nobody(string how, bool steps)
    {
        Hamlet game = Field();
        if (!steps) game.Steps = null;
        ActorId guard = Put(game, "guard", 0), captain = Put(game, "captain", 1);
        Assert.True(game.Strikes.Begin(captain, "cut", Vector3.UnitZ, guard));
        for (int i = 0; i < 3; i++) game.Strikes.Step(Seconds);
        Doing doing = DoingOf(game, captain);
        Assert.Equal(DoingIs.Warning, doing.Is);
        uint changes = doing.Changes;
        if (how == "cold") game.Harm.Hurt(captain, Blow.Everything("cold"));
        else game.Harm.KillOnPurpose(captain, "the story");
        Assert.Equal((DoingIs.Down, null, 1, changes + 1, DoingIs.Free), (doing.Is, doing.Attack, doing.Over, doing.Changes, doing.State.Is));
        for (int i = 0; i < 60; i++) game.Strikes.Step(Seconds);
        Assert.Equal((10, DoingIs.Down), (game.LifeOf(guard), doing.Is));
    }

    /// <summary>What follows from a death may take them out of the roster, in the middle of the blow that killed them.</summary>
    [Fact]
    public void One_whom_the_blow_takes_out_of_here_is_no_trouble()
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), child = Put(game, "child", 1);
        game.Attacks["cut"] = game.Attacks["cut"] with { Heavy = true, Push = 1 };
        game.OnDeath = who => game.Roster.Remove(who, "carried off");
        game.Reels = who => new() { Weight = game.Roster.TryGet(who, out Actor? actor) ? actor.Get<Body>().Size.Height : throw new InvalidOperationException() };
        Strike(game, guard, "cut");
        Strike(game, guard, "cut");
        game.Roster.Step(game.Roster.Now);
        Assert.False(game.Roster.TryGet(child, out _));
        Assert.Equal("", game.Log.Last[^1].Why);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Down_is_in_the_ledger_and_comes_and_goes_with_it_also_after_loading(bool older)
    {
        Hamlet game = new() { Steps = new(), Safe = _ => true };
        ActorId guard = game.PutGuard();
        Assert.True(game.Roster.TryGet(guard, out Actor? actor));
        Doing doing = new();
        actor.Add(doing);
        game.Strikes.Step(Seconds);
        game.Harm.Hurt(guard, Blow.Everything("fall"));
        Assert.Equal(DoingIs.Down, doing.Is);
        for (int i = 0; i < 20; i++) game.Strikes.Step(Seconds);
        game.Roster.Step(game.Roster.Now);
        Hamlet loaded = new(game.Ledger.Read(), game.Roster.Now) { Steps = new(), Safe = _ => true };
        loaded.PutGuard();
        Assert.True(loaded.Roster.TryGet(guard, out Actor? again));
        Doing fresh = new() { State = older ? doing.State with { Fallen = null } : doing.State };
        again.Add(fresh);
        loaded.Strikes.Step(Seconds);
        game.Strikes.Step(Seconds);
        Assert.Equal((Fate.Down, DoingIs.Down), (loaded.Ledger.FateOf(guard), fresh.Is));
        // They go on falling where they were. By an older save, which doesn't say, they lie there already.
        if (older) Assert.True(fresh.Lasted >= 1000);
        else Assert.Equal(doing.Lasted, fresh.Lasted);
        loaded.Harm.Heal(guard, 5, "rest");
        Assert.Equal((Fate.Alive, DoingIs.Free), (loaded.Ledger.FateOf(guard), fresh.Is));
        // Nothing but their health puts them down.
        Assert.Throws<InvalidOperationException>(() => fresh.Takes(HitDoes.Fall, default, new()));
    }

    [Fact]
    public void Cold_takes_health_and_has_nobody_flinch_unless_the_game_says_so()
    {
        Hamlet game = Field();
        ActorId captain = Put(game, "captain", 0);
        Assert.True(game.Strikes.Begin(captain, "cut"));
        game.Strikes.Step(Seconds);
        game.Harm.Hurt(captain, new Blow(1, "cold"));
        Doing doing = DoingOf(game, captain);
        Assert.Equal((DoingIs.Warning, 1u), (doing.Is, doing.Hurts));
        game.OnHurt = who => DoingOf(game, who).Takes(HitDoes.Stagger, default, game.Reels(who));
        game.Harm.Hurt(captain, new Blow(1, "fall"));
        Assert.Equal(DoingIs.Stagger, doing.Is);
    }

    [Fact]
    public void Somebody_has_one_clock()
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), captain = Put(game, "captain", 1);
        Assert.True(game.Strikes.Begin(guard, "cut"));
        Assert.Throws<InvalidOperationException>(() => DoingOf(game, guard).Step(Seconds));
        Assert.Throws<InvalidOperationException>(() => DoingOf(game, guard).Begin(new BlowTimes(1, 0, 1)));
        // And the other way round.
        Doing own = new();
        own.Step(Seconds);
        Assert.True(game.Roster.TryGet(captain, out Actor? actor));
        actor.Add(own);
        Assert.Throws<InvalidOperationException>(() => game.Strikes.Step(Seconds));
    }

    [Theory]
    [InlineData("cut", -1, 0)]
    [InlineData("cut", 0, 1)]
    [InlineData("shoot", 0, 1)]
    public void They_are_pushed_the_way_the_weapon_went(string deed, float right, float ahead)
    {
        Hamlet game = Field();
        ActorId guard = Put(game, "guard", 0), captain = Put(game, "captain", 1);
        game.Attacks[deed] = game.Attacks[deed] with { Way = new(right, 0, ahead), Push = .4f };
        game.Reels = who => new() { Weight = 2 };
        Vector3 moved = default;
        Assert.True(game.Strikes.Begin(guard, deed, -Vector3.UnitZ));
        for (int i = 0; i < 60; i++)
        {
            game.Strikes.Step(Seconds);
            moved += DoingOf(game, captain, orNone: true)?.Goes() ?? default;
        }
        // Whoever strikes looks towards -Z, with X to the right.
        Assert.True(Vector3.Distance(new(right * .2f, 0, -ahead * .2f), moved) < 1e-5f, $"{moved}");
    }

    [Fact]
    public void Without_the_steps_a_hit_does_its_harm_and_nothing_else()
    {
        Hamlet game = Field();
        game.Steps = null;
        game.Attacks["cut"] = game.Attacks["cut"] with { Heavy = true, Push = 3 };
        ActorId guard = Put(game, "guard", 0), captain = Put(game, "captain", 1);
        Assert.True(game.Strikes.Begin(guard, "cut", at: captain));
        game.Strikes.Step(Seconds);
        Assert.True(game.Strikes.Begin(captain, "cut", at: guard));
        for (int i = 0; i < 60; i++) game.Strikes.Step(Seconds);
        Assert.Equal((7, 17, false), (game.LifeOf(guard), game.LifeOf(captain), DoingOf(game, captain).IsPushed));
    }

    /// <summary>A kick that throws somebody down without taking their health has no place to be written yet, and says so.</summary>
    [Fact]
    public void A_fall_that_costs_no_health_is_an_error_here()
    {
        Hamlet game = Field();
        game.Steps!.Push = static (ref Impact<BlowAt> hit) => hit.Does = HitDoes.Fall;
        ActorId guard = Put(game, "guard", 0);
        Put(game, "captain", 1);
        Assert.Throws<InvalidOperationException>(() => Strike(game, guard, "cut"));
    }

    [Fact]
    public void Harm_that_a_game_would_take_itself_is_an_error_here()
    {
        Hamlet game = Field();
        game.Steps!.Harm = static (ref Impact<BlowAt> _) => { };
        ActorId guard = Put(game, "guard", 0);
        Put(game, "captain", 1);
        Assert.Throws<InvalidOperationException>(() => Strike(game, guard, "cut"));
    }

    /// <summary>Nothing at all while nothing happens to anybody, and no more for a hit than one without the nine steps.</summary>
    [Fact]
    public void It_makes_no_memory()
    {
        (long quiet, long struck) = Makes(steps: true);
        (long before, long plain) = Makes(steps: false);
        Assert.Equal((0, 0), (quiet, before));
        Assert.Equal(plain, struck);

        static (long Quiet, long Struck) Makes(bool steps)
        {
            Hamlet game = Field();
            game.Log.Switch(false);
            game.Steps!.Armour = static (ref Impact<BlowAt> hit) => hit.Harm = .01;
            if (!steps) game.Steps = null;
            game.Attacks["cut"] = game.Attacks["cut"] with { Push = .2f };
            ActorId guard = Put(game, "guard", 0), captain = Put(game, "captain", 5);
            // One who is there and is at nothing has the part as well.
            Assert.True(game.Strikes.Begin(captain, "cut"));
            game.Roster.Walk(captain, new(0, 0, -1), 0);
            (long quiet, long struck) = (long.MaxValue, long.MaxValue);
            for (int i = 0; i < 6; i++)
            {
                for (int step = 0; step < 20; step++) game.Strikes.Step(Seconds);
                Assert.True(game.Strikes.Begin(guard, "cut", -Vector3.UnitZ, captain));
                game.Strikes.Step(Seconds);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int step = 0; step < 15; step++) game.Strikes.Step(Seconds);
                struck = Math.Min(struck, GC.GetAllocatedBytesForCurrentThread() - before);
                before = GC.GetAllocatedBytesForCurrentThread();
                for (int step = 0; step < 40; step++) game.Strikes.Step(Seconds);
                quiet = Math.Min(quiet, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            Assert.True(game.LifeOf(captain) < 20);
            return (quiet, struck);
        }
    }

    private static Hamlet Field()
    {
        Hamlet game = new() { Steps = new() };
        game.Log.Switch(true);
        return game;
    }

    private static ActorId Put(Hamlet game, string kind, float ahead)
    {
        ActorId who = game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, new Vector3(0, 0, -ahead)));
        game.Roster.Step(game.Roster.Now);
        return who;
    }

    private static void Give(Hamlet game, ActorId who, IMind mind)
    {
        Assert.True(game.Roster.TryGet(who, out Actor? actor));
        actor.Add(mind);
    }

    private static Doing DoingOf(Hamlet game, ActorId who) => DoingOf(game, who, orNone: false)!;
    private static Doing? DoingOf(Hamlet game, ActorId who, bool orNone) =>
        game.Roster.TryGet(who, out Actor? actor) && actor.TryGet(out Doing? doing) ? doing : orNone ? null : throw new InvalidOperationException();

    private static void Strike(Hamlet game, ActorId who, string deed, int steps = 60)
    {
        Assert.True(game.Strikes.Begin(who, deed, -Vector3.UnitZ));
        for (int i = 0; i < steps; i++) game.Strikes.Step(Seconds);
    }
}
