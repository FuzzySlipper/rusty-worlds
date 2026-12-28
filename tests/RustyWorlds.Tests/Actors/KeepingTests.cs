using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using Mage = RustyWorlds.Tests.Actors.CastTests.Mage;

namespace RustyWorlds.Tests.Actors;

/// <summary>A cast that is kept up: its beats and what they cost, what ends it, and that all of it is one thing.</summary>
public sealed class KeepingTests
{
    private const float Seconds = 1 / 60f;
    private static readonly Vector3 North = -Vector3.UnitZ;

    private static readonly Attack
        Beam = new("beam", 10, .5f, .4f) { Cast = new(CastTo.Line) { Harms = true, Keeps = new(.25f) { Longest = 2, Turns = 1 } } },
        Drain = new("drain", 6, .5f, .4f) { Cast = new(CastTo.Somebody) { Harms = true, Keeps = new(.25f) { Longest = 2 } } },
        Shield = new("shield", 0, .5f, .4f) { Cast = new(CastTo.Oneself) { Keeps = new(.25f) } };

    private static Mage One()
    {
        Mage mage = new();
        foreach (Attack one in (Attack[])[Beam, Drain, Shield]) mage.Game.Attacks[one.Name] = one;
        mage.Game.HarmOf = static _ => 1;
        return mage;
    }

    [Fact]
    public void It_acts_as_it_leaves_the_hand_and_then_at_every_beat()
    {
        Mage mage = One();
        int asked = 0;
        mage.Game.Pays = beat => beat == ++asked;
        ActorId foe = BlastTests.Put(mage.Game, 0, -4);
        Assert.True(mage.Begins("beam", North));
        mage.Goes(.45f);
        Assert.Equal((DoingIs.Warning, 0, 20), (mage.Doing.Is, mage.Paid, mage.Game.LifeOf(foe)));
        mage.Goes(.1f);
        Assert.Equal((DoingIs.Keeping, 1, 0, 19), (mage.Doing.Is, mage.Paid, asked, mage.Game.LifeOf(foe)));
        Assert.False(mage.Doing.MayRun);
        // Nothing else can be begun in the meantime.
        Assert.False(mage.Begins("cut"));
        mage.Goes(1);
        Assert.Equal((1, 4, 15), (mage.Paid, asked, mage.Game.LifeOf(foe)));
        Assert.Equal([0, 1, 2, 3, 4], mage.Game.Cast.Select(static cast => cast.Beat));
        KeptUp up = Assert.Single(mage.Game.Strikes.KeptUp.ToArray());
        Assert.Equal((mage.Who, (ActorId?)foe, 5), (up.By, up.Who, up.Beats));
        Assert.InRange(up.Far, 3, 4);
        Assert.InRange(up.For, 1.02f, 1.08f);
    }

    /// <summary>Held to the last, something may come of it. The recovery follows, and only then are they free.</summary>
    [Fact]
    public void Held_to_the_last()
    {
        Mage mage = One();
        ActorId foe = BlastTests.Put(mage.Game, 0, -4);
        Assert.True(mage.Begins("beam", North));
        mage.Goes(2.6f);
        (KeptUp cast, string? why) = Assert.Single(mage.Game.Kept);
        Assert.Equal((null, 2f, 8, 12d), (why, cast.For, cast.Beats, mage.Game.LifeOf(foe)));
        Assert.Equal((DoingIs.Recovery, true, 0), (mage.Doing.Is, mage.Doing.MayRun, mage.Game.Strikes.KeptUp.Length));
        Assert.False(mage.Begins("cut"));
        mage.Goes(.35f);
        Assert.Equal(DoingIs.Free, mage.Doing.Is);
        Assert.Equal([null], mage.Whys(NewsKind.Ended));
    }

    [Theory]
    [InlineData("let go", "let go")]
    [InlineData("unpaid", WhyMissed.NotPaid)]
    [InlineData("silenced", "silenced")]
    [InlineData("gone", WhyMissed.Gone)]
    [InlineData("too far", WhyMissed.TooFar)]
    [InlineData("behind a wall", WhyMissed.Between)]
    public void What_ends_it(string how, string says)
    {
        Mage mage = One();
        ActorId foe = BlastTests.Put(mage.Game, 0, -4);
        Assert.True(mage.Begins("drain", at: foe));
        mage.Goes(.8f);
        Assert.Equal((DoingIs.Keeping, 18), (mage.Doing.Is, mage.Game.LifeOf(foe)));
        switch (how)
        {
            case "let go": Assert.True(mage.Game.Strikes.LetsGo(mage.Who)); break;
            case "unpaid": mage.Game.Pays = static _ => false; break;
            case "silenced": mage.Game.Breaking = static _ => "silenced"; break;
            case "gone": mage.Game.Harm.Hurt(foe, Blow.Everything("cold")); break;
            case "too far": mage.Walks(foe, 0, -9); break;
            default: mage.Game.Walls.Add((new(-2, 0, -2.2f), new(2, 3, -2))); break;
        }
        mage.Goes(.3f);
        (KeptUp cast, string? why) = Assert.Single(mage.Game.Kept);
        Assert.Equal((says, 2, DoingIs.Recovery), (why, cast.Beats, mage.Doing.Is));
        Assert.Equal([says], mage.Whys(how == "silenced" ? NewsKind.BrokeOff : NewsKind.Ended));
        mage.Goes(.4f);
        Assert.Equal(DoingIs.Free, mage.Doing.Is);
        Assert.Equal(2, mage.Game.Cast.Count);
    }

    /// <summary>Whoever loses their target on the very last step hasn't held it to the last.</summary>
    [Theory]
    [InlineData("gone", WhyMissed.Gone)]
    [InlineData("too far", WhyMissed.TooFar)]
    [InlineData("behind a wall", WhyMissed.Between)]
    public void Lost_on_the_last_step(string how, string says)
    {
        Mage mage = One();
        ActorId foe = BlastTests.Put(mage.Game, 0, -4);
        Assert.True(mage.Begins("drain", at: foe));
        mage.Game.Strikes.Step(2.49f);
        Assert.Equal(DoingIs.Keeping, mage.Doing.Is);
        if (how == "gone") mage.Game.Harm.Hurt(foe, Blow.Everything("cold"));
        else if (how == "too far") mage.Walks(foe, 0, -9);
        else mage.Game.Walls.Add((new(-2, 0, -2.2f), new(2, 3, -2)));
        mage.Game.Strikes.Step(.02f);
        Assert.Equal(says, Assert.Single(mage.Game.Kept).Why);
        Assert.Equal([says], mage.Whys(NewsKind.Ended));
        Assert.Equal(DoingIs.Recovery, mage.Doing.Is);
        mage.Goes(.45f);
        Assert.Equal(DoingIs.Free, mage.Doing.Is);
    }

    /// <summary>At its end the game hears where a beam is then: whom it meets, how far it goes and which way. That is so for whoever has just stepped out of it, and when all of it was in one step.</summary>
    [Fact]
    public void The_end_of_a_beam_is_told_as_it_is_then()
    {
        Mage mage = One();
        ActorId foe = BlastTests.Put(mage.Game, 0, -4);
        Assert.True(mage.Begins("beam", North));
        mage.Game.Strikes.Step(2.49f);
        Assert.Equal((ActorId?)foe, mage.Game.Strikes.KeptUp[0].Who);
        mage.Walks(foe, 4, 0);
        mage.Game.Strikes.Step(.02f);
        (KeptUp cast, string? why) = Assert.Single(mage.Game.Kept);
        Assert.Equal((null, (ActorId?)null, 10f), (why, cast.Who, cast.Far));

        mage = One();
        foe = BlastTests.Put(mage.Game, 0, -4);
        Assert.True(mage.Begins("beam", North));
        mage.Game.Strikes.Step(4);
        (cast, why) = Assert.Single(mage.Game.Kept);
        Assert.Equal((null, (ActorId?)foe, 8, 12), (why, cast.Who, cast.Beats, mage.Game.LifeOf(foe)));
        Assert.InRange(cast.Far, 3, 4);

        mage = One();
        Assert.True(mage.Begins("beam", North));
        mage.Goes(.55f);
        mage.Game.Strikes.Aim(mage.Who, Vector3.UnitX);
        mage.Game.Strikes.Step(3);
        Assert.InRange(Vector3.Distance(Vector3.UnitX, Assert.Single(mage.Game.Kept).Cast.Way), 0, .001f);
    }

    /// <summary>A stagger or a fall takes it from them, and the game hears of it. A light hit doesn't.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void What_breaks_it(bool heavy, bool breaks)
    {
        Mage mage = One();
        mage.Game.Steps = new();
        ActorId foe = BlastTests.Put(mage.Game, 0, -1);
        mage.Game.Attacks["cut"] = new Attack("cut", 2, .1f, .1f) { Heavy = heavy };
        Assert.True(mage.Begins("shield"));
        mage.Goes(.8f);
        Assert.True(mage.Game.Strikes.Begin(foe, "cut", at: mage.Who));
        mage.Goes(.2f);
        Assert.Equal(breaks ? [WhyMissed.BrokenOff] : [], mage.Game.Kept.Select(static one => one.Why));
        Assert.Equal(breaks ? DoingIs.Stagger : DoingIs.Keeping, mage.Doing.Is);
        Assert.Equal(breaks ? 0 : 1, mage.Game.Strikes.KeptUp.Length);
        Assert.Equal(breaks, mage.Mind.Heard.Any(static news => news.Kind == NewsKind.BrokeOff));
    }

    [Fact]
    public void Whoever_dies_or_sleeps_keeps_nothing_up()
    {
        foreach (bool dies in (bool[])[false, true])
        {
            Mage mage = One();
            Assert.True(mage.Begins("shield"));
            mage.Goes(.8f);
            if (dies) mage.Game.Harm.Hurt(mage.Who, Blow.Everything("cold"));
            else
            {
                mage.Game.Roster.Sleep(mage.Who);
                mage.Game.Roster.Step(mage.Game.Roster.Now);
            }
            mage.Goes(.1f);
            Assert.Equal(WhyMissed.BrokenOff, Assert.Single(mage.Game.Kept).Why);
            Assert.Equal(0, mage.Game.Strikes.KeptUp.Length);
        }
    }

    /// <summary>Let go before it has left the hand, it still does, once.</summary>
    [Fact]
    public void A_tap_is_one_beat()
    {
        Mage mage = One();
        ActorId foe = BlastTests.Put(mage.Game, 0, -4);
        Assert.True(mage.Begins("beam", North));
        mage.Goes(.1f);
        Assert.True(mage.Game.Strikes.LetsGo(mage.Who));
        mage.Goes(.5f);
        Assert.Equal((19, 1, "let go"), (mage.Game.LifeOf(foe), mage.Game.Cast.Count, Assert.Single(mage.Game.Kept).Why));
        Assert.Equal(DoingIs.Recovery, mage.Doing.Is);
        Assert.False(mage.Game.Strikes.LetsGo(mage.Who));
    }

    [Fact]
    public void One_that_is_not_paid_for_or_reaches_nobody_never_begins()
    {
        foreach (bool pays in (bool[])[false, true])
        {
            Mage mage = One();
            ActorId foe = BlastTests.Put(mage.Game, 0, pays ? -9 : -4);
            if (!pays) mage.Game.LetsGo = static _ => false;
            Assert.True(mage.Begins("drain", at: foe));
            mage.Goes(.6f);
            Assert.Equal([pays ? WhyMissed.TooFar : WhyMissed.NotPaid], mage.Whys(NewsKind.Missed));
            Assert.Equal((DoingIs.Recovery, 0, 0), (mage.Doing.Is, mage.Game.Cast.Count, mage.Game.Kept.Count));
            mage.Goes(.4f);
            Assert.Equal(DoingIs.Free, mage.Doing.Is);
        }
    }

    /// <summary>It turns after where they look, slowly, and whoever steps out of it isn't hurt until it has come round.</summary>
    [Fact]
    public void A_beam_turns_slowly()
    {
        Mage mage = One();
        ActorId foe = BlastTests.Put(mage.Game, 0, -4);
        Assert.True(mage.Begins("beam", North));
        mage.Goes(.55f);
        Assert.Equal(19, mage.Game.LifeOf(foe));
        mage.Walks(foe, 4, 0);
        mage.Game.Strikes.Aim(mage.Who, Vector3.UnitX);
        mage.Goes(1);
        Assert.Equal(19, mage.Game.LifeOf(foe));
        // One radian in a second, from north towards the east.
        Assert.InRange(MathF.Atan2(mage.Game.Strikes.KeptUp[0].Way.X, -mage.Game.Strikes.KeptUp[0].Way.Z), .9f, 1.1f);
        mage.Goes(.8f);
        Assert.True(mage.Game.LifeOf(foe) < 19);
    }

    /// <summary>It meets whoever is first in it, and nobody behind a wall.</summary>
    [Fact]
    public void A_beam_meets_the_first_in_its_way()
    {
        Mage mage = One();
        ActorId far = BlastTests.Put(mage.Game, 0, -8), near = BlastTests.Put(mage.Game, 3, -4);
        Assert.True(mage.Begins("beam", North));
        mage.Goes(.55f);
        Assert.Equal((19, 20), (mage.Game.LifeOf(far), mage.Game.LifeOf(near)));
        mage.Walks(near, 0, -4);
        mage.Goes(.25f);
        Assert.Equal((19, 19), (mage.Game.LifeOf(far), mage.Game.LifeOf(near)));
        mage.Game.Walls.Add((new(-2, 0, -2.2f), new(2, 3, -2)));
        mage.Goes(.5f);
        Assert.Equal((19, 19), (mage.Game.LifeOf(far), mage.Game.LifeOf(near)));
        Assert.InRange(mage.Game.Strikes.KeptUp[0].Far, 1, 2.5f);
        Assert.Null(mage.Game.Strikes.KeptUp[0].Who);
    }

    /// <summary>One flinch, one piece of news and one line in the log, and the pause after it is that of all it has taken.</summary>
    [Fact]
    public void All_of_it_is_one_thing()
    {
        Mage mage = One();
        List<HitDoes?> does = [];
        mage.Game.Steps = new();
        mage.Game.Steps.Push = (ref Impact<BlowAt> hit) => does.Add(hit.Does);
        ActorId foe = BlastTests.Put(mage.Game, 0, -4);
        mage.Game.Presses = who => who == foe ? new PressureValues { Pause = 2, AtOnce = 1, Knows = 5, FromBehind = 1 } : null;
        Assert.True(mage.Begins("drain", at: foe));
        mage.Goes(2.6f);
        Assert.Equal((12, 8), (mage.Game.LifeOf(foe), does.Count));
        Assert.Equal(HitDoes.Flinch, does[0]);
        Assert.All(does.Skip(1), static one => Assert.Equal(HitDoes.Nothing, one));
        // 8 of 20 is four tenths, for two seconds each, and the last beat was a quarter of a second before the end.
        Assert.InRange(mage.Game.Strikes.PressureOn(foe)!.Left, 7.5f, 7.8f);
        Assert.Single(mage.Mind.Heard, static news => news.Kind == NewsKind.Landed);
        LoggedStrike line = Assert.Single(mage.Game.Log.Last);
        Assert.True(line.Landed);
        Assert.Equal(8, Assert.Single(line.Struck).Harm);
    }

    /// <summary>Whoever the game spares, behind a shield for example, isn't met by it. Their caster hears of that once, and once it is down it is as if it had only begun.</summary>
    [Fact]
    public void A_shield_stops_it_for_as_long_as_it_is_up()
    {
        Mage mage = One();
        List<HitDoes?> does = [];
        mage.Game.Steps = new();
        mage.Game.Steps.Push = (ref Impact<BlowAt> hit) => does.Add(hit.Does);
        ActorId foe = BlastTests.Put(mage.Game, 0, -4);
        mage.Game.Misses = static _ => "a shield";
        Assert.True(mage.Begins("beam", at: foe));
        mage.Goes(1.1f);
        Assert.Equal((20, 3, 0), (mage.Game.LifeOf(foe), mage.Game.Cast.Count, does.Count));
        Assert.Single(mage.Mind.Heard, static news => news.Kind == NewsKind.Missed);
        mage.Game.Misses = static _ => null;
        mage.Goes(.5f);
        Assert.Equal((18, HitDoes.Flinch, HitDoes.Nothing), (mage.Game.LifeOf(foe), does[0], does[1]));
        Assert.Single(mage.Mind.Heard, static news => news.Kind == NewsKind.Landed);
    }

    /// <summary>It goes where they are when their caster commits himself, a little before it leaves the hand, and not where they were when it began.</summary>
    [Fact]
    public void A_beam_goes_with_whoever_it_is_meant_for()
    {
        Mage mage = One();
        ActorId foe = BlastTests.Put(mage.Game, 0, -4);
        Assert.True(mage.Begins("beam", at: foe));
        mage.Goes(.05f);
        mage.Walks(foe, 4, 0);
        mage.Goes(.5f);
        Assert.Equal(19, mage.Game.LifeOf(foe));
    }

    /// <summary>However long a step is, it comes to the same beats and the same end.</summary>
    [Fact]
    public void Long_steps_and_short_ones_come_to_the_same()
    {
        List<(double, int, float)> ends = [];
        foreach (int steps in (int[])[2, 20, 60, 144])
        {
            Mage mage = One();
            ActorId foe = BlastTests.Put(mage.Game, 0, -4);
            Assert.True(mage.Begins("drain", at: foe));
            for (int i = 0; i < steps * 4; i++) mage.Game.Strikes.Step(1f / steps);
            (KeptUp cast, string? why) = Assert.Single(mage.Game.Kept);
            Assert.Null(why);
            Assert.Equal(DoingIs.Free, mage.Doing.Is);
            ends.Add((mage.Game.LifeOf(foe), cast.Beats, cast.For));
        }
        Assert.All(ends, static one => Assert.Equal((12, 8, 2), one));
    }

    /// <summary>What they keep up is their turn, and nobody else's until it is over.</summary>
    [Fact]
    public void It_is_their_turn_for_as_long_as_they_keep_it_up()
    {
        Mage mage = One();
        ActorId you = BlastTests.Put(mage.Game, 0, -4), other = BlastTests.Put(mage.Game, 1, -4);
        mage.Game.Presses = who => who == you ? new PressureValues { Pause = 0, AtOnce = 1, Knows = 5, FromBehind = 1 } : null;
        Assert.True(mage.Begins("drain", at: you));
        mage.Goes(1);
        Attack cut = new("cut", 3, .3f, .3f);
        Assert.False(mage.Game.Strikes.HasTurn(other, cut, you));
        mage.Game.Strikes.LetsGo(mage.Who);
        mage.Goes(.1f);
        Assert.True(mage.Game.Strikes.HasTurn(other, cut, you));
    }

    /// <summary>A save keeps nothing of it but the recovery that follows.</summary>
    [Fact]
    public void A_save_ends_it()
    {
        Mage mage = One();
        Assert.True(mage.Begins("shield"));
        mage.Goes(.8f);
        Doing back = new() { State = mage.Doing.State };
        Assert.Equal(DoingIs.Free, back.Is);
    }

    [Fact]
    public void A_game_that_says_two_things_at_once_hears_of_it_as_it_begins()
    {
        Mage mage = One();
        Keeping keeps = new(.25f);
        foreach (Attack wrong in (Attack[])[Beam with { Speed = 20 }, new("wrong", 5, .5f, .3f) { Cast = new(CastTo.Spot) { Keeps = keeps } }, new("wrong", 5, .5f, .3f) { Cast = new(CastTo.Around) { Keeps = keeps } }])
        {
            mage.Game.Attacks["wrong"] = wrong;
            Assert.Throws<InvalidOperationException>(() => mage.Begins("wrong"));
        }
        Assert.Throws<ArgumentOutOfRangeException>(static () => new Keeping(0));
        Assert.Throws<ArgumentOutOfRangeException>(static () => new Keeping(1) { Longest = 0 });
    }

    /// <summary>
    /// A hundred who each keep something up take no new memory at a step. Only the wall of this test does, for each ray that it is asked for: one a step and one more a
    /// beat, and none for what goes to oneself.
    /// </summary>
    [Theory]
    [InlineData("beam", true)]
    [InlineData("mends", true)]
    [InlineData("shield", false)]
    public void Keeping_it_up_takes_no_new_memory(string what, bool asks)
    {
        Mage mage = One();
        mage.Game.Log.Switch(false);
        mage.Game.Attacks["beam"] = Beam with { Cast = Beam.Cast! with { Keeps = new(.25f) } };
        mage.Game.Attacks["mends"] = Drain with { Cast = new(CastTo.Somebody) { Keeps = new(.25f) } };
        for (int i = 0; i < 100; i++)
        {
            ActorId who = BlastTests.Put(mage.Game, i * 9, 20), met = BlastTests.Put(mage.Game, i * 9, 32);
            if (what == "mends") mage.Walks(met, i * 9, 18);
            Assert.True(mage.Game.Strikes.Begin(who, what, what == "mends" ? null : North, what == "mends" ? met : null));
        }
        mage.Goes(2);
        mage.Game.Cast.EnsureCapacity(10_000);
        mage.Game.Barriers.Clear(Reaching.Look, default, North);
        long before = GC.GetAllocatedBytesForCurrentThread();
        mage.Game.Barriers.Clear(Reaching.Look, default, North);
        long ray = GC.GetAllocatedBytesForCurrentThread() - before, least = long.MaxValue;
        // Once in a while the runtime gets something ready for itself. That isn't in every round.
        for (int round = 0; round < 4; round++)
        {
            mage.Game.Cast.Clear();
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) mage.Game.Strikes.Step(Seconds);
            long all = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.InRange(mage.Game.Cast.Count, 600, 700);
            least = Math.Min(least, all - (asks ? (100 * 100 + mage.Game.Cast.Count) * ray : 0));
        }
        Assert.Equal(0, least);
    }
}
