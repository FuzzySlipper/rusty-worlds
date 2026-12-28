using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Living;
using static RustyWorlds.Tests.Living.Ward;

namespace RustyWorlds.Tests.Living;

/// <summary>Places that do something to whoever is in them. Nobody mends here, so that what a zone took can be counted.</summary>
public sealed class ZonesTests
{
    // Four points as one steps in, and then every two minutes.
    private static readonly EffectKind
        Burns = new("burns") { Every = 2, AtOnce = true, Takes = static (_, _) => 4 },
        Chokes = new("chokes") { Every = 2, Takes = static (_, time) => time + 1 },
        Numb = new("numb") { Changes = [new(Strength, -3)] };

    private static readonly ZoneShape Pool = ZoneShape.Round(2, 1.5f);
    private static readonly ZoneKind
        Oil = new("oil", Burns, Pool),
        Gas = new("gas", Chokes, Pool),
        Ice = new("ice", Numb, Pool) { Lingers = 5 },
        Ward_ = new("ward", Burns, Pool) { WithOwner = true },
        Campfire = new("campfire", Burns, Pool) { OfPlace = true };

    private static Ward Yard(params string[] names)
    {
        Ward ward = new([Burns, Chokes, Numb], zones: [Oil, Gas, Ice, Ward_, Campfire]) { MendsBy = (_, _) => 0 };
        ward.Admit(names);
        return ward;
    }

    private static Zone Lay(Ward ward, ZoneKind kind, double? lasts = null, float east = 0, ActorId? by = null) => ward.Zones.Lay(kind, Place, new Vector3(east, 0, 0), lasts, by: by);

    [Fact]
    public void It_acts_as_one_steps_in_and_then_once_a_beat_until_one_steps_out()
    {
        Ward ward = Yard("ann", "bob");
        ward.Stand("bob", 5);
        Lay(ward, Oil);
        ward.Play(.5, .5);
        Assert.Equal((96, 100), (ward.LifeOf("ann"), ward.LifeOf("bob")));
        ward.Play(3.6, .1);
        Assert.Equal(92, ward.LifeOf("ann"));
        ward.Play(.5, .1);
        Assert.Equal(88, ward.LifeOf("ann"));
        Assert.Equal(.5, ward.Zones.Since(ward.Of("ann"), Oil));
        ward.Stand("ann", 5);
        ward.Play(20, .1);
        Assert.Equal(88, ward.LifeOf("ann"));
        Assert.Null(ward.On("ann", "burns"));
        Assert.Null(ward.Zones.Since(ward.Of("ann"), Oil));
        Assert.Contains(ward.Told, static line => line.EndsWith("ann CauseGone burns", StringComparison.Ordinal));
    }

    /// <summary>Somebody hops out and in again all the time, and comes to the same harm as somebody who stays, whatever the hopping.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(7)]
    public void Stepping_out_and_in_neither_saves_nor_hurts_twice(int every)
    {
        foreach (ZoneKind kind in (ZoneKind[])[Oil, Gas])
        {
            Ward ward = Yard("stays", "hops");
            Lay(ward, kind);
            for (int i = 0; i < 100; i++)
            {
                ward.Stand("hops", i / every % 2 == 0 ? 0 : 5);
                ward.Play(.1, .1);
                Assert.True(ward.LifeOf("hops") >= ward.LifeOf("stays"), $"{kind}, after {i} steps: {ward.LifeOf("hops")} against {ward.LifeOf("stays")}");
            }
            ward.Stand("hops", 0);
            ward.Play(2, .1);
            // Being out at the very moment puts it off until they are back, which is less than a beat over all of it.
            Assert.InRange(ward.On("stays", kind.Does.Name)!.Times - ward.On("hops", kind.Does.Name)!.Times, 0, every == 1 ? 1 : 2);
        }
    }

    [Fact]
    public void Whoever_was_out_for_longer_than_a_beat_begins_anew()
    {
        Ward ward = Yard("ann");
        Lay(ward, Gas);
        ward.Play(6.5, .5);
        Assert.Equal(100 - 1 - 2 - 3, ward.LifeOf("ann"));
        ward.Stand("ann", 5);
        ward.Play(3, .5);
        ward.Stand("ann", 0);
        ward.Play(3, .5);
        Assert.Equal(94 - 1, ward.LifeOf("ann"));
    }

    [Fact]
    public void Two_of_a_kind_on_one_spot_are_one_for_as_long_as_the_longer_lasts()
    {
        Ward ward = Yard("ann");
        Lay(ward, Oil, 3);
        Lay(ward, Oil, 9, east: 1);
        Lay(ward, Gas, 3);
        ward.Play(1, .5);
        Assert.Equal(96, ward.LifeOf("ann"));
        ward.Play(30, .5);
        // Five times fire, and gas once.
        Assert.Equal(100 - 5 * 4 - 1, ward.LifeOf("ann"));
        Assert.Equal(0, ward.Zones.All.Length);
    }

    /// <summary>Two people's oil on one spot burns as one, and each blow belongs to whoever's still burns.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void When_the_first_is_over_the_harm_is_of_whoever_laid_the_other(bool atOnce)
    {
        Ward ward = Yard("ann", "bob", "cid");
        ward.Stand("bob", 20);
        ward.Stand("cid", 30);
        Lay(ward, Oil, 3, by: ward.Of("bob"));
        Lay(ward, Oil, 9, east: 1, by: ward.Of("cid"));
        ward.Play(1, .5);
        if (atOnce) ward.Sleep(30);
        else ward.Play(30, .5);
        // One beat for both, as if it were one fire: twice while bob's burnt, and three times after that.
        Assert.Equal((8, 12), (ward.By["bob"], ward.By["cid"]));
        Assert.Equal(80, ward.LifeOf("ann"));

        // And whether it may hurt them is asked again: cid's doesn't.
        ward = Yard("ann", "bob", "cid");
        ward.Harmless = static name => name == "cid";
        ward.Stand("bob", 20);
        ward.Stand("cid", 30);
        Lay(ward, Oil, 3, by: ward.Of("bob"));
        Lay(ward, Oil, 9, east: 1, by: ward.Of("cid"));
        ward.Play(1, .5);
        if (atOnce) ward.Sleep(30);
        else ward.Play(30, .5);
        Assert.Equal(92, ward.LifeOf("ann"));
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(1.9f, 0, true)]
    [InlineData(2.1f, 0, false)]
    [InlineData(0, 1.4f, true)]
    [InlineData(0, 3, false)]
    [InlineData(0, -.2f, true)]
    [InlineData(0, -2.5f, false)]
    public void One_is_in_it_with_ones_feet(float east, float up, bool within)
    {
        Ward ward = Yard("ann");
        ward.Stand("ann", east, up);
        Lay(ward, Oil);
        ward.Play(1);
        Assert.Equal(within ? 96 : 100, ward.LifeOf("ann"));
    }

    [Fact]
    public void A_box_is_turned_as_it_looks()
    {
        Ward ward = Yard();
        // Half a metre to each side and three ahead: it looks north, and then east.
        ZoneKind strip = new("strip", Burns, ZoneShape.Box(new(.5f, 3), 1));
        Zone north = ward.Zones.Lay(strip, Place, default), east = ward.Zones.Lay(strip, Place, default, yaw: MathF.PI / 2);
        Assert.Equal((true, false), (north.Holds(new(0, 0, -2.9f)), north.Holds(new(2.9f, 0, 0))));
        Assert.Equal((false, true), (east.Holds(new(0, 0, -2.9f)), east.Holds(new(2.9f, 0, 0))));
    }

    /// <summary>The same hours in one do the same however they pass, also with a save in the middle, and it is over at its own moment.</summary>
    [Theory]
    [InlineData("at once")]
    [InlineData("by the minute")]
    [InlineData("saved every three minutes")]
    public void Hours_in_one_are_the_same_however_they_pass(string how)
    {
        Ward ward = Yard("ann", "bob");
        Lay(ward, Gas, 15);
        Lay(ward, Ice, 21);
        ward.Stand("bob", 5);
        ward.Play(.001, .001);
        switch (how)
        {
            case "at once": ward.Sleep(60); break;
            case "by the minute": ward.Play(60, .5); break;
            default:
                for (int i = 0; i < 20; i++)
                {
                    ward.Play(3, .5);
                    ward = Again(ward);
                }
                break;
        }
        Assert.Equal(100 - (1 + 2 + 3 + 4 + 5 + 6 + 7), ward.LifeOf("ann"), 1e-6);
        Assert.Equal((100, 10), (ward.LifeOf("bob"), ward.StrengthOf("ann")));
        // Numb fingers last five minutes longer than the ice.
        Assert.Contains(ward.Told, static line => line == "26 ann RanOut numb");
        Assert.Single(ward.Told, static line => line.EndsWith("ann begins chokes", StringComparison.Ordinal));

        static Ward Again(Ward ward)
        {
            Vector3 ann = ward.Roster.StandingOf(ward.Of("ann")).Feet, bob = ward.Roster.StandingOf(ward.Of("bob")).Feet;
            (Func<ActorId, double, double> mends, ward) = (ward.MendsBy, ward.SaveAndLoad("ann", "bob"));
            ward.MendsBy = mends;
            ward.Roster.Walk(ward.Of("ann"), ann, 0);
            ward.Roster.Walk(ward.Of("bob"), bob, 0);
            return ward;
        }
    }

    [Fact]
    public void What_it_does_goes_on_a_little_after_one_has_stepped_out()
    {
        Ward ward = Yard("ann");
        Lay(ward, Ice);
        ward.Play(10);
        Assert.Equal(7, ward.StrengthOf("ann"));
        ward.Stand("ann", 5);
        ward.Play(4);
        Assert.Equal(7, ward.StrengthOf("ann"));
        // Back in, it lasts again for as long as they stay.
        ward.Stand("ann", 0);
        ward.Play(20);
        Assert.Equal(7, ward.StrengthOf("ann"));
        ward.Stand("ann", 5);
        ward.Play(7);
        Assert.Equal(10, ward.StrengthOf("ann"));
        Assert.Single(ward.Told, static line => line.EndsWith("begins numb", StringComparison.Ordinal));
    }

    [Fact]
    public void The_game_spares_whom_it_likes_and_says_where_a_fire_really_is()
    {
        Ward ward = Yard("mage", "ann", "bob");
        (ward.Spared, ward.Burns) = ((zone, name) => zone.By == ward.Of(name), static feet => feet.X < 1);
        ward.Stand("bob", 1.5f);
        Lay(ward, Oil, by: ward.Of("mage"));
        ward.Play(1);
        Assert.Equal((100, 96, 100), (ward.LifeOf("mage"), ward.LifeOf("ann"), ward.LifeOf("bob")));
        Assert.Equal(ward.Of("mage"), ward.On("ann", "burns")!.By);
    }

    [Fact]
    public void One_that_goes_with_somebody_is_wherever_they_are_and_over_when_they_have_left()
    {
        Ward ward = Yard("mage", "ann", "bob");
        ward.Stand("bob", 10);
        Zone zone = ward.Zones.LayWith(ward.Of("mage"), Ice, by: ward.Of("mage"));
        ward.Play(1);
        Assert.Equal((7, 10), (ward.StrengthOf("ann"), ward.StrengthOf("bob")));
        ward.Stand("mage", 10);
        ward.Play(8);
        Assert.Equal((10, 7), (ward.StrengthOf("ann"), ward.StrengthOf("bob")));
        ward.Leave("mage");
        ward.Play(8);
        Assert.Equal((true, 10), (zone.Over, ward.StrengthOf("bob")));
    }

    [Fact]
    public void It_outlives_its_owner_unless_it_goes_with_them()
    {
        Ward ward = Yard("deer", "ann");
        ward.Stand("deer", 5);
        Zone oil = Lay(ward, Oil, by: ward.Of("deer")), shield = Lay(ward, Ward_, by: ward.Of("deer"));
        ward.Harm.Hurt(ward.Of("deer"), new Blow(1000, "an axe"));
        Assert.Equal((false, true), (oil.Over, shield.Over));
    }

    [Fact]
    public void Nobody_takes_it_along_when_they_are_left_behind()
    {
        Ward ward = Yard("ann");
        Lay(ward, Oil);
        ward.Play(1);
        ward.Roster.Send(ward.Of("ann"), Whereabouts.Nowhere("on the road"));
        ward.Roster.Step(ward.Roster.Now);
        Assert.Equal(Presence.Away, ward.Roster.PresenceOf(ward.Of("ann")));
        // Saved in the very step in which they left, before the zone has seen that they are gone.
        ward = ward.SaveAndLoad();
        ward.MendsBy = (_, _) => 0;
        ward.Play(60);
        Assert.Null(ward.On("ann", "burns"));
        Assert.Equal(96, ward.LifeOf("ann"));
    }

    [Fact]
    public void What_is_part_of_a_place_is_laid_by_the_game_and_not_saved()
    {
        Ward ward = Yard("ann");
        Lay(ward, Campfire);
        ward.Play(1, .5);
        ward = ward.SaveAndLoad("ann");
        ward.MendsBy = (_, _) => 0;
        Assert.Equal(0, ward.Zones.All.Length);
        Lay(ward, Campfire);
        ward.Play(1, .5);
        // Half a minute in, and then at two and a half: loading is no new step into it.
        Assert.Equal(96, ward.LifeOf("ann"));
        ward.Play(1, .5);
        Assert.Equal(92, ward.LifeOf("ann"));
    }

    [Fact]
    public void Somebody_who_goes_down_in_it_and_somebody_who_is_cured_in_it()
    {
        Ward ward = Yard("ann", "deer");
        Lay(ward, Oil);
        ward.Play(1);
        // Water puts it out, and they still stand in it. They burn again, and no more often than before.
        Assert.Equal(1, ward.Bodies.EndAll(ward.Of("ann"), static effect => effect.Kind == Burns, Ending.TakenOff));
        ward.Play(.5, .1);
        Assert.Equal(96, ward.LifeOf("ann"));
        Assert.NotNull(ward.On("ann", "burns"));
        ward.Sleep(200);
        Assert.Equal((Fate.Down, Fate.Dead), (ward.Ledger.FateOf(ward.Of("ann")), ward.Ledger.FateOf(ward.Of("deer"))));
        ward.Play(5);
    }

    [Fact]
    public void Whoever_has_the_same_from_elsewhere_has_that_first()
    {
        Ward ward = Yard("ann");
        ward.Give("ann", Burns, lasts: 5);
        Lay(ward, Oil);
        ward.Play(4.5, .5);
        Assert.Null(ward.On("ann", "burns")!.From);
        Assert.Equal(88, ward.LifeOf("ann"));
        // They have been in the oil since the first step all the same, also after a save.
        Assert.Equal(.5, ward.Zones.Since(ward.Of("ann"), Oil));
        ward = ward.SaveAndLoad("ann");
        Assert.Equal(.5, ward.Zones.Since(ward.Of("ann"), Oil));
        ward.Play(1, .5);
        Assert.Equal(Oil.From, ward.On("ann", "burns")!.From);
        Assert.Equal(.5, ward.Zones.Since(ward.Of("ann"), Oil));
        // Out for less than a beat is as if they had stayed, and longer isn't.
        ward.Stand("ann", 5);
        ward.Play(1, .5);
        Assert.Null(ward.Zones.Since(ward.Of("ann"), Oil));
        ward.Stand("ann", 0);
        ward.Play(.5, .5);
        Assert.Equal(.5, ward.Zones.Since(ward.Of("ann"), Oil));
        ward.Stand("ann", 5);
        ward.Play(4, .5);
        ward.Stand("ann", 0);
        ward.Play(.5, .5);
        Assert.Equal(ward.Clock.Now, ward.Zones.Since(ward.Of("ann"), Oil));
        // And it isn't taken with the oil when they leave.
        ward = Yard("ann");
        ward.Give("ann", Burns, lasts: 50);
        Lay(ward, Oil);
        ward.Play(1);
        ward.Stand("ann", 5);
        ward.Play(1);
        Assert.NotNull(ward.On("ann", "burns"));
    }

    [Fact]
    public void The_game_may_end_one_while_another_acts()
    {
        Ward ward = Yard("ann", "bob");
        Zone ice = Lay(ward, Ice), oil = Lay(ward, Oil, 3);
        ward.Over = zone => { if (zone == oil) ward.Zones.End(ice); };
        ward.Play(2);
        ward.Sleep(20);
        Assert.Equal((0, 10), (ward.Zones.All.Length, ward.StrengthOf("ann")));
        Assert.Contains(ward.Told, static line => line == "8 bob RanOut numb");
    }

    /// <summary>What a developer sees of them: each with the time it has left, and who is in one or waits before it.</summary>
    [Fact]
    public void They_are_drawn_with_who_is_in_one_and_who_waits()
    {
        Ward ward = Yard("ann", "bob", "cid");
        Lay(ward, Oil, lasts: 30);
        Lay(ward, Campfire, east: 9);
        ward.Zones.Lay(new ZoneKind("balm", new("balm"), ZoneShape.Box(new(1, 2), 1)) { Shunned = false }, Place, new(0, 0, 9), yaw: MathF.PI / 2);
        ward.Stand("bob", 2.5f);
        ward.Stand("cid", 6);
        ward.Play(4);
        Assert.False(ward.Zones.MayStep(ward.Roster.WalkerOf(ward.Of("bob")), new(1.9f, 0, 0)));
        Developing.Seen seen = new(new ZonesOverlay(ward.Zones, ward.Roster, static time => $"{time:0} min"));
        seen.Overlays.Switch("zones", true);
        seen.Draw(place: Place, at: new(0, 0, 14));
        Assert.Equal(["balm", "campfire", "in oil, 3 min", "oil, 26 min", "waits, 0 min"], seen.Words("zones").Order(StringComparer.Ordinal));
        // One that helps is green, and as it is turned it goes further from side to side than ahead.
        OverlayItem[] edges = [.. seen.Of("zones", Ink.Fine).Where(static one => one.Shape == OverlayShape.Segment)];
        Assert.Equal((2, 1), (MathF.Round(edges.Max(static one => MathF.Abs(one.A.X)), 3), MathF.Round(edges.Max(static one => MathF.Abs(one.A.Z - 9)), 3)));
        // Whoever stands in one reads it at the edge of the view.
        seen.Draw(place: Place, at: default, fromWithin: true);
        Assert.Contains("You: in oil, 3 min", seen.Words("zones"));
        seen.Draw(place: "elsewhere", at: default);
        Assert.Empty(seen.Sets["zones"]);
    }

    [Fact]
    public void A_step_with_a_hundred_people_in_and_about_them_takes_no_new_memory()
    {
        string[] names = [.. Enumerable.Range(0, 100).Select(static i => $"n{i}")];
        Ward ward = Yard(names);
        for (int i = 0; i < 100; i++) ward.Stand(names[i], i / 10f);
        for (int i = 0; i < 5; i++) Lay(ward, i % 2 == 0 ? Ice : Oil, east: 2 * i);
        ward.Play(30);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) ward.Zones.Step();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
