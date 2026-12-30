using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;

namespace RustyWorlds.Tests.Actors;

/// <summary>An attack that is a cast: its clock, holding it ready, what breaks it, when it is paid for and where it goes.</summary>
public sealed class CastTests
{
    private const float Seconds = 1 / 60f;
    private static readonly Vector3 North = -Vector3.UnitZ;

    private static readonly Attack
        Heals = new("heals", 0, .5f, .3f) { Cast = new(CastTo.Oneself) { Holds = float.PositiveInfinity } },
        Mends = new("mends", 3, .5f, .3f) { Cast = new(CastTo.Somebody) },
        Shocks = new("shocks", 3, .5f, .3f) { Cast = new(CastTo.Somebody) { Harms = true } },
        Oil = new("oil", 10, 1, .3f) { Cast = new(CastTo.Spot) { Harms = true } },
        Fire = new("fire", 30, 1, .3f) { Speed = 20, Starts = .5f, Cast = new(CastTo.Line) { Harms = true, Bursts = Ball, Holds = 5 } },
        Ring = new("ring", 0, .5f, .3f) { Cast = new(CastTo.Around) { Harms = true, Bursts = Ball } },
        Bow = new("bow", 40, .8f, .3f) { Speed = 30, Cast = new(CastTo.Line) { Harms = true, Holds = 3, Release = .05f } };

    private static Charge Ball => new(new Attack("fireball", 3, 0, 0)) { Even = true };

    internal sealed class Mage
    {
        internal Mage(Hamlet? hamlet = null)
        {
            (Game, Powder) = BlastTests.Field(game: hamlet);
            foreach (Attack one in (Attack[])[Heals, Mends, Shocks, Oil, Fire, Ring, Bow]) Game.Attacks[one.Name] = one;
            Who = BlastTests.Put(Game, 0, 0);
            Powder.Spares = met => met == Who;
            Game.LetsGo = _ => ++Paid > 0;
            Game.Log.Switch(true);
            Hears(Who, Mind);
        }

        internal Hamlet Game { get; }
        internal BlastTests.Powder Powder { get; }
        internal ActorId Who { get; }
        internal OneWish Mind { get; } = new("nothing");
        internal int Paid { get; private set; }
        internal Doing Doing => DoingOf(Who);
        internal IEnumerable<string?> Whys(NewsKind kind) => Mind.Heard.Where(news => news.Kind == kind).Select(static news => news.Why);

        internal Doing DoingOf(ActorId who)
        {
            Assert.True(Game.Roster.TryGet(who, out Actor? actor));
            if (!actor.TryGet(out Doing? doing)) actor.Add(doing = new Doing());
            return doing;
        }

        private void Hears(ActorId who, IMind mind)
        {
            Assert.True(Game.Roster.TryGet(who, out Actor? actor));
            actor.Add(mind);
        }

        internal bool Begins(string what, Vector3? aim = null, ActorId? at = null, bool holds = false)
        {
            uint count = Doing.Count;
            Assert.True(Game.Strikes.Begin(Who, what, aim, at, holds));
            return Doing.Count != count;
        }

        internal void Goes(float seconds)
        {
            for (int i = 0; i < MathF.Round(seconds / Seconds); i++) Game.Strikes.Step(Seconds);
        }

        internal void Walks(ActorId who, float x, float z) => Game.Roster.Walk(who, new(x, 0, z), 0);
    }

    [Fact]
    public void It_leaves_the_hand_after_the_warning_and_is_paid_for_then()
    {
        Mage mage = new();
        Assert.True(mage.Begins("heals"));
        Assert.Equal((DoingIs.Warning, false), (mage.Doing.Is, mage.Doing.MayRun));
        mage.Goes(.45f);
        Assert.Equal((0, 0), (mage.Paid, mage.Game.Cast.Count));
        mage.Goes(.1f);
        Assert.Equal((1, mage.Who, mage.Who), (mage.Paid, Assert.Single(mage.Game.Cast).By, mage.Game.Cast[0].Who));
        Assert.Equal((DoingIs.Recovery, true), (mage.Doing.Is, mage.Doing.MayRun));
        // In the middle of a swing nobody casts, and the other way round.
        Assert.False(mage.Begins("cut"));
        mage.Goes(.3f);
        Assert.Equal((DoingIs.Free, 1), (mage.Doing.Is, mage.Game.Cast.Count));
        Assert.DoesNotContain(NewsKind.Missed, mage.Mind.Heard.Select(static news => news.Kind));
        Assert.Equal(20, mage.Game.LifeOf(mage.Who));
    }

    [Fact]
    public void A_short_one_slows_nobody()
    {
        Mage mage = new();
        mage.Game.Attacks["heals"] = Heals with { Cast = Heals.Cast! with { Slows = false } };
        Assert.True(mage.Begins("heals"));
        Assert.True(mage.Doing.MayRun);
    }

    /// <summary>What breaks a blow breaks it, but for a flinch. Whoever loses it has paid for nothing.</summary>
    [Theory]
    [InlineData("light", false, false)]
    [InlineData("light", true, true)]
    [InlineData("heavy", false, true)]
    [InlineData("deadly", false, true)]
    [InlineData("silenced", false, true)]
    public void What_breaks_it(string how, bool flinchBreaks, bool breaks)
    {
        foreach (bool ready in (bool[])[false, true])
        {
            Mage mage = new() { Game = { Steps = new() } };
            mage.Game.Attacks["heals"] = Heals with { Cast = Heals.Cast! with { FlinchBreaks = flinchBreaks } };
            ActorId foe = BlastTests.Put(mage.Game, 0, -1);
            mage.Game.HarmOf = _ => how == "deadly" ? 1000 : 3;
            mage.Game.Attacks["cut"] = new Attack("cut", 2, .1f, .1f) { Heavy = how == "heavy" };
            Assert.True(mage.Begins("heals", holds: ready));
            mage.Goes(ready ? .6f : .2f);
            Assert.Equal(ready ? "heals" : null, mage.Doing.Ready?.Name);
            if (how == "silenced") mage.Game.Breaking = _ => "silenced";
            else Assert.True(mage.Game.Strikes.Begin(foe, "cut", at: mage.Who));
            mage.Goes(.15f);
            mage.Game.Strikes.LetsGo(mage.Who);
            mage.Goes(2);
            Assert.True((breaks ? 0 : 1, breaks ? 0 : 1) == (mage.Paid, mage.Game.Cast.Count), $"{how}, ready {ready}: paid {mage.Paid}, cast {mage.Game.Cast.Count}.");
            if (how == "deadly") continue;
            Assert.Equal(breaks, mage.Mind.Heard.Any(static news => news.Kind == NewsKind.BrokeOff));
            Assert.Equal(DoingIs.Free, mage.Doing.Is);
        }
    }

    /// <summary>A flinch takes nobody's cast, but a light hit is still seen on them: it jolts them.</summary>
    [Fact]
    public void A_light_hit_goes_over_it()
    {
        Mage mage = new() { Game = { Steps = new() } };
        HitDoes? does = null;
        mage.Game.Steps!.Push = (ref Impact<BlowAt> hit) => does = hit.Does;
        ActorId foe = BlastTests.Put(mage.Game, 0, -1);
        Assert.True(mage.Begins("fire", North));
        Assert.True(mage.Game.Strikes.Begin(foe, "cut", at: mage.Who));
        mage.Goes(.3f);
        Assert.Equal((HitDoes.Jolt, 17), (does, mage.Game.LifeOf(mage.Who)));
        Assert.Equal(DoingIs.Warning, mage.Doing.Is);
    }

    [Fact]
    public void Whoever_can_not_pay_or_is_silenced_never_begins_and_hears_why()
    {
        Mage mage = new();
        mage.Game.Tired = true;
        Assert.False(mage.Begins("heals"));
        mage.Game.Tired = false;
        mage.Game.Breaking = _ => "silenced";
        Assert.False(mage.Begins("heals"));
        Assert.True(mage.Begins("cut"));
        Assert.Equal(["tired", "silenced"], mage.Whys(NewsKind.Refused));
        // One who could pay and can't any more has the motion, and nothing leaves the hand.
        mage = new();
        mage.Game.LetsGo = _ => false;
        foreach (string what in (string[])["heals", "fire"])
        {
            Assert.True(mage.Begins(what));
            mage.Goes(2);
        }
        Assert.Equal((0, 0), (mage.Game.Cast.Count, mage.Game.Strikes.Shots.Length));
        Assert.Equal(["not paid for", "not paid for"], mage.Whys(NewsKind.Missed));
    }

    [Fact]
    public void It_can_be_held_ready_and_let_go_later()
    {
        Mage mage = new();
        Assert.True(mage.Begins("heals", holds: true));
        mage.Goes(.6f);
        Assert.Contains(mage.Mind.Heard, static news => news.Kind == NewsKind.Ready);
        // For ever, and they are free meanwhile.
        mage.Goes(60);
        Assert.Equal((DoingIs.Free, "heals", true, 0), (mage.Doing.Is, mage.Doing.Ready?.Name, mage.Doing.MayRun, mage.Paid));
        Assert.InRange(mage.Doing.ReadyFor, 59, 61);
        Assert.True(mage.Game.Strikes.LetsGo(mage.Who));
        mage.Goes(.1f);
        Assert.Equal((DoingIs.Warning, true, 0), (mage.Doing.Is, mage.Doing.IsRelease, mage.Paid));
        mage.Goes(.1f);
        Assert.Equal((1, 1, null), (mage.Paid, mage.Game.Cast.Count, mage.Doing.Ready));
        mage.Goes(5);
        Assert.Single(mage.Game.Cast);
        Assert.False(mage.Game.Strikes.LetsGo(mage.Who));
        // Let go before it is ready, it goes as soon as it is.
        Assert.True(mage.Begins("heals", holds: true));
        mage.Goes(.1f);
        Assert.True(mage.Game.Strikes.LetsGo(mage.Who));
        mage.Goes(.35f);
        Assert.Single(mage.Game.Cast);
        mage.Goes(.3f);
        Assert.Equal(2, mage.Game.Cast.Count);
        // One that can't be held goes by itself, whatever was asked.
        Assert.True(new Mage() is var other && other.Begins("mends", at: other.Who, holds: true));
        other.Goes(.6f);
        Assert.Single(other.Game.Cast);
    }

    [Fact]
    public void It_can_be_put_away_for_nothing_and_not_be_held_for_longer_than_the_game_allows()
    {
        Mage mage = new();
        foreach (float after in (float[])[.2f, 2])
        {
            Assert.True(mage.Begins("heals", holds: true));
            mage.Goes(after);
            Assert.True(mage.Game.Strikes.PutsAway(mage.Who));
            Assert.Equal((DoingIs.Free, null), (mage.Doing.Is, mage.Doing.Ready));
        }
        Assert.False(mage.Game.Strikes.PutsAway(mage.Who));
        Assert.True(mage.Begins("bow", North, holds: true));
        mage.Goes(3.7f);
        Assert.Equal("bow", mage.Doing.Ready?.Name);
        mage.Goes(.3f);
        Assert.Null(mage.Doing.Ready);
        Assert.Equal(["held too long"], mage.Whys(NewsKind.PutAway));
        Assert.Equal((0, 0), (mage.Paid, mage.Game.Strikes.Shots.Length));
        // Once it has left the hand there is nothing to put away.
        Assert.True(mage.Begins("heals"));
        mage.Goes(.6f);
        Assert.False(mage.Game.Strikes.PutsAway(mage.Who));
    }

    /// <summary>A drawn bow takes both hands. A spell in the mind may take none, and stays while they strike with something else.</summary>
    [Fact]
    public void With_free_hands_they_can_strike_while_they_hold_it()
    {
        Mage mage = new();
        ActorId foe = BlastTests.Put(mage.Game, 0, -1);
        Assert.True(mage.Begins("bow", North, holds: true));
        mage.Goes(1);
        Assert.False(mage.Begins("cut", at: foe));
        mage.Game.Strikes.PutsAway(mage.Who);
        mage.Game.Attacks["heals"] = Heals with { Cast = Heals.Cast! with { HandsFree = true } };
        Assert.True(mage.Begins("heals", holds: true));
        mage.Goes(1);
        Assert.True(mage.Begins("cut", at: foe));
        // Let go in the middle of the swing, it waits until that is over.
        Assert.True(mage.Game.Strikes.LetsGo(mage.Who));
        mage.Goes(.3f);
        Assert.Equal((17, "heals", 0), (mage.Game.LifeOf(foe), mage.Doing.Ready?.Name, mage.Game.Cast.Count));
        mage.Goes(.5f);
        Assert.Single(mage.Game.Cast);
    }

    // Where it goes.

    [Theory]
    [InlineData("near", null)]
    [InlineData("far", "too far")]
    [InlineData("behind a wall", "between")]
    [InlineData("dead", "gone")]
    [InlineData("nobody", "nobody near")]
    public void To_somebody_within_reach(string they, string? why)
    {
        foreach (string what in (string[])["mends", "shocks"])
        {
            foreach (bool points in (bool[])[false, true])
            {
                Mage mage = new();
                ActorId met = BlastTests.Put(mage.Game, 0, they == "nobody" ? 30 : -2);
                if (they == "nobody" && !points) continue;
                Assert.True(mage.Begins(what, points ? North : null, points ? null : met));
                mage.Goes(.2f);
                if (they == "far") mage.Walks(met, 0, -4);
                if (they == "behind a wall") mage.Game.Walls.Add((new(-2, 0, -1.2f), new(2, 3, -1)));
                if (they == "dead") mage.Game.Harm.Hurt(met, Blow.Everything("cold"));
                mage.Goes(.5f);
                Assert.True((why is null ? 1 : 0) == mage.Paid, $"{what}, {they}, points {points}: paid {mage.Paid}.");
                Assert.Equal([.. why is null ? [] : new[] { points ? "nobody near" : why }], mage.Whys(NewsKind.Missed));
                if (why is not null) continue;
                Assert.Equal((met, new Vector3(0, 0, -2)), (mage.Game.Cast.Single().Who, mage.Game.Cast[0].At.Feet));
                Assert.Equal(what == "shocks" ? 17 : 20, mage.Game.LifeOf(met));
                Assert.True(Assert.Single(mage.Game.Log.Last).Landed);
            }
        }
    }

    /// <summary>Harm spares a friend, and a healing hand is just for them.</summary>
    [Fact]
    public void Harm_is_not_cast_at_a_friend()
    {
        Mage mage = new();
        ActorId friend = BlastTests.Put(mage.Game, 0, -2);
        foreach (ActorId who in (ActorId[])[mage.Who, friend])
        {
            Assert.True(mage.Game.Roster.TryGet(who, out Actor? actor));
            actor.Add(new Side("gate"));
        }
        foreach (string what in (string[])["shocks", "mends"])
        {
            Assert.True(mage.Begins(what, at: friend));
            mage.Goes(1);
        }
        Assert.Equal((1, 20), (mage.Paid, mage.Game.LifeOf(friend)));
        Assert.Equal(("mends", friend), (mage.Game.Cast.Single().With.Name, mage.Game.Cast[0].Who));
        Assert.Equal(["spared"], mage.Whys(NewsKind.Missed));
    }

    [Fact]
    public void To_a_spot_on_the_ground()
    {
        Mage mage = new();
        mage.Game.Walls.Add((new(-20, -1, -20), new(20, 0, 20)));
        // Down at the floor, against a wall, and beyond its reach: the ground below its end, and there is none over a pit.
        Vector3 down = new(0, -.9f, -3);
        Assert.Equal(new Vector3(0, 0, -3), Aimed(down)!.Value, new BlastTests.Close(.01f));
        mage.Game.Walls.Add((new(-2, 0, -5), new(2, 3, -4)));
        Assert.Equal(new Vector3(0, 0, -3.9f), Aimed(North)!.Value, new BlastTests.Close(.01f));
        Assert.Equal(new Vector3(10, 0, 0), Aimed(Vector3.UnitX)!.Value, new BlastTests.Close(.01f));
        mage.Game.Walls[0] = (new(-20, -1, -20), new(5, 0, 20));
        Assert.Null(Aimed(Vector3.UnitX));
        Assert.Equal((3, "no ground there"), (mage.Paid, mage.Whys(NewsKind.Missed).Single()));

        Vector3? Aimed(Vector3 way)
        {
            Spot? shown = mage.Game.Strikes.SpotOf(mage.Who, Oil, way);
            int count = mage.Game.Cast.Count;
            Assert.True(mage.Begins("oil", way));
            mage.Goes(1.5f);
            Assert.Equal(shown?.Feet, mage.Game.Cast.Count > count ? mage.Game.Cast[^1].At.Feet : null);
            return shown?.Feet;
        }
    }

    /// <summary>It goes with whoever it is meant for until a little before it leaves the hand. Whoever steps aside after that isn't where it goes.</summary>
    [Theory]
    [InlineData(.4f, true)]
    [InlineData(.8f, false)]
    public void One_can_step_aside(float when, bool follows)
    {
        foreach (string what in (string[])["oil", "fire"])
        {
            Mage mage = new();
            mage.Game.Attacks["fire"] = Fire with { Cast = Fire.Cast! with { Bursts = null } };
            ActorId foe = BlastTests.Put(mage.Game, 0, -6);
            Assert.True(mage.Begins(what, at: foe));
            mage.Goes(when);
            Assert.Equal(follows ? DoingIs.Warning : DoingIs.Committed, mage.Doing.Is);
            mage.Walks(foe, 3, -6);
            mage.Goes(2);
            if (what == "fire") Assert.Equal(follows ? 17 : 20, mage.Game.LifeOf(foe));
            else Assert.Equal(follows ? 3 : 0, mage.Game.Cast.Single().At.Feet.X);
        }
    }

    /// <summary>Along a line and then a blast: it hurts by that alone, and the game hears of the end once everybody has had their share.</summary>
    [Fact]
    public void Along_a_line_until_it_bursts()
    {
        Mage mage = new();
        ActorId hit = BlastTests.Put(mage.Game, 0, -8), beside = BlastTests.Put(mage.Game, 1.5f, -8);
        Assert.True(mage.Begins("fire", North));
        mage.Goes(2);
        Assert.Equal((1, 1), (mage.Powder.Over, mage.Game.Ended.Count));
        Assert.Equal((mage.Who, EndedOn.Somebody), (mage.Powder.Went[0].By, mage.Game.Ended[0].On));
        Assert.Equal((10, 10), (mage.Game.LifeOf(hit), mage.Game.LifeOf(beside)));
        Assert.Contains("hit", Assert.Single(mage.Game.Log.Last).Says);
        // Against a wall it bursts too, and whoever is behind that is safe.
        mage.Game.Walls.Add((new(-9, 0, -5), new(9, 3, -4)));
        Assert.True(mage.Begins("fire", North));
        mage.Goes(2);
        Assert.Equal((2, 10), (mage.Powder.Over, mage.Game.LifeOf(hit)));
    }

    [Fact]
    public void About_oneself()
    {
        Mage mage = new();
        ActorId near = BlastTests.Put(mage.Game, 2, 0), far = BlastTests.Put(mage.Game, 5, 0);
        Assert.True(mage.Begins("ring"));
        mage.Goes(.6f);
        Assert.Equal((1, 10, 20, 20), (mage.Paid, mage.Game.LifeOf(near), mage.Game.LifeOf(far), mage.Game.LifeOf(mage.Who)));
    }

    [Fact]
    public void A_game_that_says_two_things_at_once_hears_of_it_as_it_begins()
    {
        Mage mage = new();
        foreach (Attack wrong in (Attack[])[Heals with { Speed = 3 }, Fire with { Speed = 0 }, Ring with { Cast = new(CastTo.Around) }, Mends with { Lasts = 1 }, Mends with { Cast = new(CastTo.Somebody) { Bursts = Ball } }])
        {
            mage.Game.Attacks["wrong"] = wrong;
            Assert.Throws<InvalidOperationException>(() => mage.Begins("wrong"));
        }
    }

    /// <summary>One that doesn't harm stops at a friend, and hurts nobody. A bolt that harms goes past them.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Along_a_line_to_a_friend(bool harms)
    {
        Mage mage = new();
        ActorId friend = BlastTests.Put(mage.Game, 0, -4), foe = BlastTests.Put(mage.Game, 0, -8);
        foreach (ActorId who in (ActorId[])[mage.Who, friend])
        {
            Assert.True(mage.Game.Roster.TryGet(who, out Actor? actor));
            actor.Add(new Side("gate"));
        }
        mage.Game.Attacks["bolt"] = new("bolt", 30, .2f, .3f) { Speed = 20, Cast = new(CastTo.Line) { Harms = harms } };
        Assert.True(mage.Begins("bolt", North));
        mage.Goes(2);
        Assert.Equal(harms ? foe : friend, Assert.Single(mage.Game.Ended).Who);
        Assert.Equal((20, harms ? 17 : 20), (mage.Game.LifeOf(friend), mage.Game.LifeOf(foe)));
        Assert.Contains(mage.Mind.Heard, news => news.Kind == NewsKind.Landed && news.Who == mage.Game.Ended[0].Who);
        Assert.True(Assert.Single(mage.Game.Log.Last).Landed);
    }

    /// <summary>A second one that is made ready takes the place of the first, which is put away for nothing.</summary>
    [Fact]
    public void One_is_held_ready_at_a_time()
    {
        Mage mage = new();
        foreach (string what in (string[])["heals", "fire"]) mage.Game.Attacks[what] = mage.Game.Attacks[what] with { Cast = mage.Game.Attacks[what].Cast! with { HandsFree = true } };
        Assert.True(mage.Begins("heals", holds: true));
        mage.Goes(1);
        Assert.True(mage.Begins("fire", North, holds: true));
        mage.Goes(.5f);
        Assert.Equal("heals", mage.Doing.Ready?.Name);
        mage.Goes(.6f);
        Assert.Equal(("fire", 0), (mage.Doing.Ready?.Name, mage.Paid));
        Assert.Equal(["for another"], mage.Whys(NewsKind.PutAway));
    }

    /// <summary>Whoever sleeps, leaves or dies holds nothing ready any more. Whoever only loses the one they strike at does.</summary>
    [Fact]
    public void What_is_ready_goes_with_whoever_holds_it()
    {
        Mage mage = new();
        ActorId you = BlastTests.Put(mage.Game, 0, -1);
        mage.Game.Presses = who => who == you ? new PressureValues { Pause = 2, AtOnce = 1, Knows = 5 } : null;
        mage.Game.Attacks["heals"] = Heals with { Cast = Heals.Cast! with { HandsFree = true } };
        Assert.True(mage.Begins("heals", holds: true));
        mage.Goes(1);
        Assert.True(mage.Begins("cut", at: you));
        mage.Game.Harm.Hurt(you, Blow.Everything("cold"));
        mage.Goes(.1f);
        Assert.Equal((DoingIs.Free, "heals"), (mage.Doing.Is, mage.Doing.Ready?.Name));
        Doing doing = mage.Doing;
        mage.Game.Roster.Sleep(mage.Who);
        mage.Game.Roster.Step(mage.Game.Roster.Now);
        mage.Goes(.1f);
        mage.Game.Roster.Wake(mage.Who);
        mage.Game.Roster.Step(mage.Game.Roster.Now);
        mage.Goes(.1f);
        Assert.Null(doing.Ready);
    }

    /// <summary>However long a step is, it comes to the same moment, spot and price.</summary>
    [Fact]
    public void Long_steps_and_short_ones_come_to_the_same()
    {
        List<(double, int)> ends = [];
        foreach (int steps in (int[])[20, 60, 144])
        {
            Mage mage = new();
            ActorId foe = BlastTests.Put(mage.Game, 1, -8);
            Assert.True(mage.Begins("fire", at: foe));
            for (int i = 0; i < steps * 2; i++) mage.Game.Strikes.Step(1f / steps);
            ends.Add((mage.Game.LifeOf(foe), mage.Paid));
        }
        Assert.Equal([(10, 1), (10, 1), (10, 1)], ends);
    }

    // Whose turn it is.

    /// <summary>One that harms waits for its turn as a blow does, also one that bursts: shot to miss it would hurt all the same. One that doesn't harm needs none.</summary>
    [Fact]
    public void Whose_turn_it_is_counts_it_too()
    {
        Mage mage = new();
        ActorId foe = BlastTests.Put(mage.Game, 0, -1), you = BlastTests.Put(mage.Game, 1, -1);
        mage.Game.Attacks["cut"] = new Attack("cut", 3, 1.05f, .3f);
        mage.Game.Presses = who => who == you ? new PressureValues { Pause = 2, AtOnce = 1, Knows = 5, UnknownLast = false, FirstMisses = true } : null;
        Assert.True(mage.Game.Strikes.Begin(foe, "cut", at: you));
        Assert.False(mage.Begins("shocks", at: you));
        Assert.False(mage.Begins("fire", at: you));
        Assert.True(mage.Begins("mends", at: you));
        mage.Goes(.9f);
        Assert.Equal(you, mage.Game.Cast.Single().Who);
        // Made ready it needs no turn. That is asked as they let go, and they go on wanting it.
        Assert.True(mage.Begins("fire", at: you, holds: true));
        mage.Goes(.1f);
        Assert.True(mage.Game.Strikes.LetsGo(mage.Who));
        mage.Goes(.95f);
        Assert.Equal("fire", (mage.Doing.Ready ?? mage.Doing.Attack)?.Name);
        double before = mage.Game.LifeOf(you);
        Assert.Equal(17, before);
        mage.Goes(1);
        Assert.Equal((1, 7), (mage.Powder.Over, mage.Game.LifeOf(you)));
    }

    /// <summary>While somebody makes ready a harmful cast at you, nobody else may begin, and once they lose it the turn is free.</summary>
    [Fact]
    public void A_broken_one_gives_its_turn_back()
    {
        Mage mage = new();
        ActorId foe = BlastTests.Put(mage.Game, 0, -1), you = BlastTests.Put(mage.Game, 1, -1);
        mage.Game.Presses = who => who == you ? new PressureValues { Pause = 2, AtOnce = 1, Knows = 5, Apart = 0 } : null;
        Assert.True(mage.Begins("fire", at: you));
        mage.Goes(.2f);
        mage.Game.Strikes.Begin(foe, "cut", at: you);
        Assert.Null(mage.DoingOf(foe).Attack);
        mage.Doing.Takes(HitDoes.Stagger, default, new());
        mage.Game.Strikes.Begin(foe, "cut", at: you);
        Assert.NotNull(mage.DoingOf(foe).Attack);
    }

    /// <summary>Whoever wakes and strikes at once, before anything has passed for them, has still lost what they held ready.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Sleep_takes_it_also_from_whoever_begins_something_at_once(bool handsFree)
    {
        Mage mage = new();
        mage.Game.Attacks["bow"] = Bow with { Cast = Bow.Cast! with { HandsFree = handsFree } };
        Assert.True(mage.Begins("bow", North, holds: true));
        mage.Goes(1);
        Assert.Equal("bow", mage.Doing.Ready?.Name);
        mage.Game.Roster.Sleep(mage.Who);
        mage.Game.Roster.Step(mage.Game.Roster.Now);
        mage.Goes(.1f);
        mage.Game.Roster.Wake(mage.Who);
        mage.Game.Roster.Step(mage.Game.Roster.Now);
        Assert.True(mage.Begins("cut"));
        Assert.Null(mage.Doing.Ready);
        mage.Goes(1);
        Assert.False(mage.Game.Strikes.LetsGo(mage.Who));
        mage.Goes(1);
        Assert.Equal((0, 0), (mage.Paid, mage.Game.Strikes.Shots.Length));
    }

    /// <summary>A game that has them flinch by itself, and not by the road of a hit, takes no cast from them either. It pushes them, and an ordinary blow is lost to it as ever.</summary>
    [Theory]
    [InlineData("heals", false, false)]
    [InlineData("heals", true, true)]
    [InlineData("cut", false, true)]
    public void A_flinch_that_the_game_says_breaks_only_what_it_may(string what, bool flinchBreaks, bool breaks)
    {
        foreach (bool release in what == "cut" ? (bool[])[false] : [false, true])
        {
            Mage mage = new();
            mage.Game.Attacks["heals"] = Heals with { Cast = Heals.Cast! with { FlinchBreaks = flinchBreaks } };
            Assert.True(mage.Begins(what, holds: release));
            mage.Goes(release ? 1 : .1f);
            if (release)
            {
                Assert.True(mage.Game.Strikes.LetsGo(mage.Who));
                mage.Goes(.05f);
                Assert.True(mage.Doing.IsRelease);
            }
            Assert.Equal(breaks, mage.Doing.Takes(HitDoes.Flinch, Vector3.UnitX, new()));
            Assert.Equal((breaks ? DoingIs.Flinch : DoingIs.Warning, breaks), (mage.Doing.Is, mage.Doing.Attack is null));
            mage.Goes(.1f);
            Assert.True(mage.Doing.Goes().X > 0);
            mage.Goes(2);
            Assert.Equal(breaks ? 0 : 1, mage.Game.Cast.Count);
        }
    }

    /// <summary>However many wait for their turn with what they hold ready, asking again at each step takes no new memory.</summary>
    [Fact]
    public void Waiting_for_the_turn_takes_no_new_memory()
    {
        Mage mage = new();
        mage.Game.Log.Switch(false);
        ActorId foe = BlastTests.Put(mage.Game, 0, -1), you = BlastTests.Put(mage.Game, 1, -1);
        mage.Game.Attacks["fire"] = Fire with { Cast = Fire.Cast! with { Holds = float.PositiveInfinity } };
        mage.Game.Attacks["cut"] = new Attack("cut", 3, 1000, .3f);
        mage.Game.Presses = who => who == you ? Pressed : null;
        List<ActorId> waiting = [];
        for (int i = 0; i < 20; i++)
        {
            waiting.Add(BlastTests.Put(mage.Game, i * 2, 20));
            Assert.True(mage.Game.Strikes.Begin(waiting[i], "fire", at: you, holds: true));
        }
        Assert.True(mage.Game.Strikes.Begin(foe, "cut", at: you));
        mage.Goes(2);
        foreach (ActorId who in waiting) Assert.True(mage.Game.Strikes.LetsGo(who));
        mage.Goes(1);
        Assert.Equal(0, Memory.Least(4, () =>
        {
            for (int i = 0; i < 100; i++) mage.Game.Strikes.Step(Seconds);
        }));
        Assert.All(waiting, who => Assert.Equal("fire", mage.DoingOf(who).Ready?.Name));
    }

    private static readonly PressureValues Pressed = new() { Pause = 2, AtOnce = 1, Knows = 5 };

    /// <summary>A hundred who hold something ready take no new memory at a step.</summary>
    [Fact]
    public void Holding_it_ready_takes_no_new_memory()
    {
        Mage mage = new();
        mage.Game.Log.Switch(false);
        for (int i = 0; i < 100; i++) Assert.True(mage.Game.Strikes.Begin(BlastTests.Put(mage.Game, i * 2, 20), "heals", holds: true));
        mage.Goes(1);
        Assert.Equal(0, Memory.Least(4, () =>
        {
            for (int i = 0; i < 100; i++) mage.Game.Strikes.Step(Seconds);
        }));
    }

    /// <summary>
    /// When a game overrides <see cref="IStrikeRules.OriginOf"/> (for instance, authoritative gaze eyes),
    /// cast selection (<see cref="Strikes.Ahead"/>), cast release (<see cref="CastTo.Somebody"/>), kept-up casts
    /// (<see cref="Keeping"/>) and ground spot previews (<see cref="Strikes.SpotOf"/>) all use that same origin.
    /// </summary>
    [Fact]
    public void OriginOf_governs_cast_selection_release_keeping_and_spot_over_low_cover()
    {
        Attack beamSomebody = new("tether", 8, .3f, .2f)
        {
            Cast = new(CastTo.Somebody) { Harms = false, Keeps = new(.25f) { Longest = 1f } },
        };
        Attack shockFar = Shocks with { Reach = 8 };

        // 1. With OriginOf at eye height (1.65 m) over a 1.1 m waist-high barrier: Ahead, instant CastTo.Somebody,
        //    kept-up CastTo.Somebody and SpotOf all see cleanly over the cover.
        Mage eyeMage = new();
        eyeMage.Game.Attacks["shocks"] = shockFar;
        eyeMage.Game.Attacks["tether"] = beamSomebody;
        eyeMage.Game.Walls.Add((new(-20, -1, -20), new(20, 0, 20)));
        eyeMage.Game.Walls.Add((new(-2, 0, -2.2f), new(2, 1.1f, -1.8f)));
        ActorId foe = BlastTests.Put(eyeMage.Game, 0, -4);
        eyeMage.Game.Origin = (who, _, own) => who == eyeMage.Who ? own.Feet + Vector3.UnitY * 1.65f : null;

        Vector3 eyeOrigin = new(0, 1.65f, 0);
        Vector3 foeMid = eyeMage.Game.Roster.StandingOf(foe).Middle;
        Vector3 aimAtFoe = Vector3.Normalize(foeMid - eyeOrigin);

        Assert.Equal(foe, eyeMage.Game.Strikes.Ahead(eyeMage.Who, shockFar, aimAtFoe));
        Assert.True(eyeMage.Begins("shocks", aimAtFoe));
        eyeMage.Goes(1f);
        Assert.Equal(foe, Assert.Single(eyeMage.Game.Cast).Who);
        Assert.Empty(eyeMage.Whys(NewsKind.Missed));

        // Kept-up CastTo.Somebody begins, records OriginOf as its start, and stays upheld across beats over the cover.
        Assert.True(eyeMage.Begins("tether", aimAtFoe));
        eyeMage.Goes(.7f);
        Assert.Single(eyeMage.Game.Strikes.KeptUp.ToArray());
        Assert.Equal(1.65f, eyeMage.Game.Strikes.KeptUp[0].From.Y, 3);
        Assert.True(eyeMage.Game.Cast.Count(c => c.With.Name == "tether" && c.Who == foe) >= 2);
        Assert.Empty(eyeMage.Whys(NewsKind.Missed));

        // SpotOf aims from OriginOf (1.65 m) over the 1.1 m barrier onto the ground at z = -7.
        Vector3 aimAtFloor = Vector3.Normalize(new Vector3(0, 0, -7) - eyeOrigin);
        Spot? spotFromEyes = eyeMage.Game.Strikes.SpotOf(eyeMage.Who, Oil, aimAtFloor);
        Assert.NotNull(spotFromEyes);
        Assert.InRange(spotFromEyes!.Value.Feet.Z, -7.2f, -6.8f);

        // 2. Without OriginOf (default chest height 0.9 m): Ahead, CastTo.Somebody, kept-up cast and SpotOf
        //    all agree that the 1.1 m barrier blocks line of sight from chest height.
        Mage chestMage = new();
        chestMage.Game.Attacks["shocks"] = shockFar;
        chestMage.Game.Attacks["tether"] = beamSomebody;
        chestMage.Game.Walls.Add((new(-20, -1, -20), new(20, 0, 20)));
        chestMage.Game.Walls.Add((new(-2, 0, -2.2f), new(2, 1.1f, -1.8f)));
        ActorId blockedFoe = BlastTests.Put(chestMage.Game, 0, -4);

        Assert.Null(chestMage.Game.Strikes.Ahead(chestMage.Who, shockFar, aimAtFoe));
        Assert.True(chestMage.Begins("shocks", aimAtFoe, at: blockedFoe));
        chestMage.Goes(1f);
        Assert.Empty(chestMage.Game.Cast);
        Assert.Contains(WhyMissed.Between, chestMage.Whys(NewsKind.Missed));

        Assert.True(chestMage.Begins("tether", aimAtFoe, at: blockedFoe));
        chestMage.Goes(.7f);
        Assert.Empty(chestMage.Game.Strikes.KeptUp.ToArray());

        Spot? spotFromChest = chestMage.Game.Strikes.SpotOf(chestMage.Who, Oil, aimAtFloor);
        Assert.True(spotFromChest is null || spotFromChest.Value.Feet.Z > -2.5f);
    }
}
