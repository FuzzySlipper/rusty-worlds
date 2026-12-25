using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Living;
using static RustyWorlds.Tests.Living.Ward;

namespace RustyWorlds.Tests.Living;

/// <summary>What a body has that rises and falls with the clock: food, wetness, chill, tiredness, stamina and breath.</summary>
public sealed class GaugesTests
{
    private static readonly GaugeMark Hungry = new("hungry", .3, .5), Starving = new("starving", 0, .1), Cold = new("cold", .5, .25), Worn = new("worn out", 1, .8), Choking = new("choking", 0, .05);

    private static readonly GaugeKind
        Food = new("food", TrackId.Parse("food")) { Marks = [Hungry, Starving] },
        Wet = new("wet", TrackId.Parse("wet")) { Empty = true },
        // How chilled one gets goes by how wet one is, and how hungry by both.
        Chill = new("chill", TrackId.Parse("chill")) { Empty = true, Every = 10, Marks = [Cold] },
        Tired = new("tired", TrackId.Parse("tired")) { Empty = true, Marks = [Worn] },
        Breath = new("breath", TrackId.Parse("breath")) { Marks = [Choking] };

    private static readonly EffectKind
        Hunger = new("hunger") { Every = 30, Takes = static (_, _) => 1, Leaves = 1 },
        Drowning = new("drowning") { Every = 1, Takes = static (_, _) => 10, AtOnce = true },
        Venom = new("venom") { Same = "poison", Every = 1, Takes = static (_, _) => .02 };

    /// <summary>With everything on one body, in weather that changes, and with one thing leading to another.</summary>
    [Theory]
    [InlineData("by the hour")]
    [InlineData("in uneven pieces")]
    [InlineData("step by step")]
    [InlineData("saved every five hours")]
    public void The_same_hours_end_the_same_however_they_are_cut(string how)
    {
        for (int seed = 0; seed < 12; seed++)
        {
            Ward whole = Out(seed), cut = Out(seed);
            whole.Sleep(3 * Day);
            switch (how)
            {
                case "by the hour": cut.Sleep(3 * Day, Hour); break;
                case "in uneven pieces": cut.Sleep(3 * Day, 71.3); break;
                case "step by step": cut.Play(3 * Day, .7); break;
                default:
                    // Never when the chill is looked at anew anyway.
                    while (cut.Clock.Now < 3 * Day)
                    {
                        cut.Sleep(Math.Min(5 * Hour + 3.7, 3 * Day - cut.Clock.Now));
                        cut = cut.SaveAndLoad("player");
                    }
                    break;
            }
            Assert.Equal(whole.Told, cut.Told);
            foreach (string mark in (string[])["is hungry", "is starving", "is cold", "is cold no longer"]) Assert.Contains(whole.Told, line => line.EndsWith(mark, StringComparison.Ordinal));
            foreach (GaugeKind kind in whole.Has) Assert.Equal(whole.AmountOf("player", kind), cut.AmountOf("player", kind), 1e-6);
            Assert.Equal(whole.LifeOf("player"), cut.LifeOf("player"), 1e-6);
            Assert.InRange(whole.LifeOf("player"), 1, 99);
        }

        static Ward Out(int seed)
        {
            Random random = new(seed);
            double dry = random.Next(450, 650), rains = random.Next(300, 500), eats = random.Next(4, 9) / 100.0, chills = random.Next(20, 40) / 100.0;
            bool Rains(double at) => at % (dry + rains) >= dry;
            Ward ward = new([Hunger, Venom])
            {
                Has = [Food, Wet, Chill],
                Turns = at => Math.Floor(at / (dry + rains)) * (dry + rains) is double from && at < from + dry - 1e-9 ? from + dry : from + dry + rains,
                RateBy = (ward, actor, gauge, at) => gauge == Wet ? Rains(at + 1e-9) ? .5 : -.4
                    : gauge == Chill ? Of(actor, Wet) is double wet and > 0 ? chills * wet / 100 : -.5
                    : -eats * (actor.Get<Condition>().Is(Cold) ? 2 : 1),
                MendsBy = static (_, usual) => usual / 2,
                Marked = (ward, who, mark, reached) =>
                {
                    if (mark != Starving) return;
                    if (reached) ward.Bodies.Give(who, Hunger);
                    else ward.Bodies.EndAll(who, static effect => effect.Kind == Hunger, Ending.CauseGone);
                },
            };
            ward.Admit("player");
            ward.Give("player", Venom, lasts: 20 * Hour, after: 77);
            return ward;
        }
    }

    /// <summary>Nobody sees them for ten days, and their hunger still comes on its own day, with a save on the way.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Somebody_left_behind_is_told_of_a_mark_on_its_own_day(bool saved)
    {
        Ward ward = new([]) { Has = [Food], RateBy = static (_, _, _, _) => -10 / Day };
        ward.Admit("guard");
        ward.Play(Hour);
        ward.Leave("guard");
        ward.Play(4 * Day, Day);
        if (saved)
        {
            Assert.Equal(100 - 10 * (4 + 1 / 24.0), ward.AmountOf("guard", Food), 1e-6);
            ward = ward.SaveAndLoad();
        }
        ward.Play(6 * Day, Day);
        ward.Admit("guard");
        Assert.Equal([$"{7 * Day} guard is hungry", $"{10 * Day} guard is starving"], ward.Told);
        // Fed by somebody, they are neither at once. Fed a little, they are still hungry.
        Assert.Equal(20, ward.Bodies.Change(ward.Of("guard"), Food, 20), 1e-9);
        Assert.Equal(80, ward.Bodies.Change(ward.Of("guard"), Food, 200), 1e-9);
        Assert.Equal(["guard is starving no longer", "guard is hungry no longer"], ward.Told.Skip(2).Select(static line => line[(line.IndexOf(' ') + 1)..]));
        ward.Play(7 * Day + 1, Day);
        Assert.EndsWith("guard is hungry", ward.Told[^1]);
    }

    /// <summary>Half of what they can have comes sooner when they can have more. Nobody tells the bodies about the new number.</summary>
    [Fact]
    public void A_mark_moves_with_how_much_they_can_have()
    {
        GaugeMark half = new("half empty", .5, .6);
        GaugeKind wind = new("wind", TrackId.Parse("wind")) { Marks = [half] };
        Stat most = new(100);
        Ward ward = new([]) { Has = [wind], HasIt = static (_, _) => false, RateBy = static (_, _, _, _) => -1 };
        ward.Admit("player");
        using (Visit visit = ward.Roster.Visit(ward.Of("player")))
        {
            visit.Actor.Get<StatsComponent>().AddTrack(wind.Track, new Track(most));
            visit.Actor.Remove<Condition>();
            Condition.Give(visit.Actor, null, _ => throw new InvalidOperationException(), [wind]);
        }
        ward.Sleep(10);
        most.BaseValue = 160;
        ward.Sleep(60);
        Assert.Equal(["20 player is half empty"], ward.Told);
    }

    /// <summary>The amounts are the Engine's, and a spell of the game's may take some of one without asking here.</summary>
    [Fact]
    public void An_amount_that_the_game_changes_itself_comes_to_its_mark_when_it_really_does()
    {
        Ward ward = new([]) { Has = [Food], RateBy = static (_, _, _, _) => -10 / Hour };
        ward.Admit("player");
        ward.Play(Hour);
        Assert.Equal(7 * Hour, ward.Bodies.Next!.Value, 1e-9);
        ward.Read("player", static actor =>
        {
            actor.Get<StatsComponent>().GetTrack(Food.Track).SetCurrent(50);
            return 0;
        });
        Assert.Equal(3 * Hour, ward.Bodies.Next!.Value, 1e-9);
        ward.Sleep(4 * Hour);
        Assert.Equal([$"{3 * Hour} player is hungry"], ward.Told);
    }

    [Fact]
    public void Three_rests_of_two_hours_take_away_as_much_tiredness_as_one_of_six()
    {
        double[] left = [Rested(1), Rested(3)];
        Assert.Equal(100 - 6 * 10, left[0], 1e-9);
        Assert.Equal(left[0], left[1], 1e-9);

        static double Rested(int times)
        {
            bool rests = false;
            Ward ward = new([]) { Has = [Tired], RateBy = (_, _, _, _) => rests ? -10 / Hour : 0 };
            ward.Admit("player");
            // Every metre of the way there costs the same, and the last ones nothing more: they are worn out already.
            for (int metre = 0; metre < 12_000; metre++) ward.Bodies.Change(ward.Of("player"), Tired, .01);
            Assert.EndsWith("player is worn out", Assert.Single(ward.Told));
            for (int i = 0; i < times; i++)
            {
                rests = true;
                ward.Sleep(6 * Hour / times);
                rests = false;
                ward.Play(20);
            }
            Assert.EndsWith("player is worn out no longer", ward.Told[^1]);
            return ward.AmountOf("player", Tired);
        }
    }

    /// <summary>
    /// What a climb costs is counted by the second of play, and what the game wrote in seconds is turned into its clock's time.
    /// So a day twice as long changes nothing that a player feels.
    /// </summary>
    [Fact]
    public void The_same_climb_with_a_day_twice_as_long_ends_at_the_same_height()
    {
        foreach (double pace in (double[])[1, .5, 20])
        {
            (int height, int quiet, int full, int numb) = Climbs(pace);
            // Ten a second out of a hundred, after a hold that takes a quarter of the bar.
            Assert.Equal(450, height);
            // Two seconds of quiet, eight more until it is full, and ten of numbness, to a step.
            Assert.InRange(quiet, 2 * 60, 2 * 60 + 1);
            Assert.InRange(full, 10 * 60 - 1, 10 * 60 + 1);
            Assert.InRange(numb, 10 * 60, 10 * 60 + 1);
        }

        // In minutes of the clock for each second of play. The answers are in steps, sixty a second.
        static (int, int, int, int) Climbs(double pace)
        {
            const double second = 1 / 60.0;
            GaugeKind stamina = new("stamina", TrackId.Parse("stamina")) { Quiet = 2 * pace };
            EffectKind numb = new("numb");
            Ward ward = new([numb]) { Has = [stamina], RateBy = (_, actor, _, _) => actor.Get<Condition>().Has("numb") ? 0 : 12.5 / pace };
            ward.Clock.Pace = pace;
            ward.Admit("player");
            ActorId who = ward.Of("player");
            Assert.Equal(-25, ward.Bodies.Change(who, stamina, -25));
            int height = Until(() => ward.Bodies.Change(who, stamina, -10 * second) == 0 || ward.AmountOf("player", stamina) < 1e-9) + 1;
            int quiet = Until(() => ward.AmountOf("player", stamina) > 1e-9) - 1;
            int full = quiet + Until(() => ward.AmountOf("player", stamina) == 100);
            // Numb for ten seconds, in which nothing comes back.
            ward.Bodies.Change(who, stamina, -50);
            ward.Give("player", numb, lasts: 10 * pace);
            int numbed = Until(() => ward.On("player", "numb") is null);
            // One step's worth at most.
            Assert.InRange(ward.AmountOf("player", stamina), 50 - 1e-9, 50 + 12.5 * second + 1e-9);
            return (height, quiet, full, numbed);

            int Until(Func<bool> done)
            {
                int steps = 0;
                for (; !done(); steps++)
                {
                    Assert.True(steps < 10_000, "It goes on for ever.");
                    ward.Clock.Step(second);
                }
                return steps;
            }
        }
    }

    [Fact]
    public void Under_water_they_choke_until_they_come_up_and_a_ghost_does_not_breathe()
    {
        bool under = true;
        Ward ward = new([Drowning])
        {
            Has = [Breath], HasIt = static (name, _) => name != "ghost", RateBy = (_, _, _, _) => under ? -20 : 50,
            Marked = static (ward, who, _, reached) =>
            {
                if (reached) ward.Bodies.Give(who, Drowning);
                else ward.Bodies.EndAll(who, static _ => true, Ending.CauseGone);
            },
        };
        ward.Admit("player", "ghost");
        ward.Play(4.9, .1);
        Assert.Equal(100, ward.LifeOf("player"));
        ward.Play(2.2, .1);
        // At five, six and seven, and then they are up.
        under = false;
        ward.Play(1, .1);
        Assert.InRange(ward.LifeOf("player"), 70, 70.2);
        Assert.Equal((50.0, 100.0), (Math.Round(ward.AmountOf("player", Breath), 6), ward.LifeOf("ghost")));
        Assert.Equal(["5 player is choking", "5 player begins drowning", "7.2 player is choking no longer", "7.2 player CauseGone drowning"], ward.Told);
        Assert.Equal(0, ward.Bodies.Change(ward.Of("ghost"), Breath, -10));
        Assert.Null(ward.Read("ghost", static actor => actor.Get<Condition>().Of(Breath)));
    }

    /// <summary>The game may set every cost to nothing.</summary>
    [Fact]
    public void With_every_cost_set_to_nothing_nobody_tires_hungers_or_chokes()
    {
        Ward ward = new([]) { Has = [Food, Wet, Tired, Breath] };
        ward.Admit("player");
        foreach (GaugeKind kind in ward.Has) Assert.Equal(0, ward.Bodies.Change(ward.Of("player"), kind, 0));
        ward.Sleep(30 * Day);
        ward.Play(Hour);
        Assert.Equal((100, 0, 0, 100), (ward.AmountOf("player", Food), ward.AmountOf("player", Wet), ward.AmountOf("player", Tired), ward.AmountOf("player", Breath)));
        Assert.Empty(ward.Told);
        Assert.Null(ward.Bodies.Next);
        // Somebody with whom all is well takes no room in a save.
        Assert.Null(ward.Read("player", Condition.Read));
    }

    /// <summary>A potion makes the bar longer, and other numbers leave it as full as it was.</summary>
    [Fact]
    public void How_much_they_can_have_is_one_of_their_numbers()
    {
        EffectKind potion = new("potion") { Changes = [new(MostLife, 50)] };
        GaugeKind life = new("vigour", TrackId.Parse("vigour")) { Marks = [new("spent", .1, .5)] };
        Ward ward = new([potion]) { Has = [life], HasIt = static (_, _) => false };
        ward.Admit("player");
        // Their vigour is as much as their life can be.
        using (Visit visit = ward.Roster.Visit(ward.Of("player")))
        {
            StatsComponent numbers = visit.Actor.Get<StatsComponent>();
            numbers.AddTrack(life.Track, new Track(numbers.GetStat(MostLife)));
            visit.Actor.Remove<Condition>();
            Condition.Give(visit.Actor, null, _ => potion, [life]);
        }
        ward.Give("player", potion, lasts: 100);
        ward.Bodies.Change(ward.Of("player"), life, 50);
        Assert.Equal(150, ward.AmountOf("player", life));
        ward.Sleep(200);
        Assert.Equal(100, ward.AmountOf("player", life));

        ward.Bodies.Change(ward.Of("player"), life, -75);
        StatsComponent other = Numbers(40, 10);
        other.AddTrack(life.Track, new Track(other.GetStat(MostLife)));
        ward.Harm.Renew(ward.Of("player"), other, new Renewal(Carried.Scaled, Carried.Kept, Carried.Kept), "another shape");
        Assert.Equal(10, ward.AmountOf("player", life), 1e-9);
        Assert.Equal(-6, ward.Bodies.Change(ward.Of("player"), life, -6), 1e-9);
        Assert.EndsWith("player is spent", ward.Told[^1]);
        // A longer bar that is half full is a shorter one that is half full, whatever made it longer.
        ward.Bodies.Change(ward.Of("player"), life, 100);
        ward.Give("player", potion, lasts: 100);
        ward.Bodies.Change(ward.Of("player"), life, 5);
        Assert.Equal(45, ward.AmountOf("player", life), 1e-9);
        StatsComponent third = Numbers(100, 10);
        third.AddTrack(life.Track, new Track(third.GetStat(MostLife)));
        ward.Harm.Renew(ward.Of("player"), third, new Renewal(Carried.Scaled, Carried.Kept, Carried.Kept), "their own shape");
        Assert.Equal(150 / 2, ward.AmountOf("player", life), 1e-9);
    }

    /// <summary>
    /// Whoever becomes a ghost under water stops breathing and choking at once, and what the choking had brought about is over.
    /// A person again, they begin with full lungs, and run out of air anew.
    /// </summary>
    [Fact]
    public void Other_numbers_take_gauges_away_and_give_them()
    {
        Ward ward = new([Drowning])
        {
            Has = [Breath, Tired], RateBy = static (_, _, gauge, _) => gauge == Breath ? -20 : 0,
            Marked = static (ward, who, mark, reached) =>
            {
                if (mark != Choking) return;
                if (reached) ward.Bodies.Give(who, Drowning);
                else ward.Bodies.EndAll(who, static _ => true, Ending.CauseGone);
            },
        };
        ward.Admit("player");
        ward.Bodies.Change(ward.Of("player"), Tired, 40);
        ward.Play(6.5, .5);
        Assert.Equal(80, ward.LifeOf("player"), .2);
        StatsComponent ghostly = Numbers(100, 10);
        ghostly.AddTrack(Tired.Track, new Track(50));
        Renewal same = new(Carried.Kept, Carried.Kept, Carried.Kept);
        ward.Harm.Renew(ward.Of("player"), ghostly, same, "death's door");
        Assert.False(ward.Read("player", static actor => actor.Get<Condition>().Is(Choking)));
        Assert.Null(ward.Read("player", static actor => actor.Get<Condition>().Of(Breath)));
        Assert.Equal(["6.5 player is choking no longer", "6.5 player CauseGone drowning"], ward.Told[^2..]);
        Assert.Equal(20, ward.AmountOf("player", Tired));
        ward.Play(10, .5);
        Assert.Equal("6.5 player CauseGone drowning", ward.Told[^1]);

        StatsComponent alive = Numbers(100, 10);
        foreach (GaugeKind kind in ward.Has) alive.AddTrack(kind.Track, new Track(100));
        ward.Harm.Renew(ward.Of("player"), alive, same, "a second chance");
        Assert.Equal((100.0, 40.0), (ward.AmountOf("player", Breath), ward.AmountOf("player", Tired)));
        ward.Play(5.5, .5);
        Assert.Equal(["21.5 player is choking", "21.5 player begins drowning"], ward.Told[^2..]);

        // Whoever begins anew has reached no mark and waits for nothing, with the same gauges.
        StatsComponent newborn = Numbers(100, 10);
        foreach (GaugeKind kind in ward.Has) newborn.AddTrack(kind.Track, new Track(100));
        ward.Harm.Renew(ward.Of("player"), newborn, Renewal.Fresh, "a new life");
        Assert.False(ward.Read("player", static actor => actor.Get<Condition>().Is(Choking)));
        Assert.Equal((100.0, 0.0), (ward.AmountOf("player", Breath), ward.AmountOf("player", Tired)));
        Assert.Equal(100, ward.LifeOf("player"));
    }

    [Fact]
    public void Everything_on_somebody_is_in_one_list_with_its_strength_and_the_time_it_has_left()
    {
        bool rests = false;
        Ward ward = new([Venom]) { Has = [Food, Tired], RateBy = (_, _, gauge, _) => gauge == Tired && rests ? -.1 : 0 };
        ward.Admit("player");
        ward.Give("player", Venom, 3, lasts: 100);
        ward.Bodies.Change(ward.Of("player"), Tired, 100);
        ward.Bodies.Change(ward.Of("player"), Food, -80);
        Assert.Equal([("venom", 3, 100.0), ("hungry", .2, null), ("worn out", 1, null)], Listed());
        // What they do now counts at once, before any more time has passed.
        rests = true;
        Assert.Equal(("worn out", 1, 200.0), Listed()[^1]);
        Assert.Equal(("worn out", 1, 200.0), Loaded()[^1]);
        ward.Sleep(40);
        Assert.Equal([("venom", 3, 60.0), ("hungry", .2, null), ("worn out", .96, 160.0)], Listed());
        rests = false;
        Assert.Equal(("worn out", .96, null), Listed()[^1]);
        // Looking at it has changed nothing of what is to come.
        rests = true;
        Listed();
        ward.Sleep(200);
        Assert.Equal("200 player is worn out no longer", ward.Told[^1]);

        List<(string, double, double?)> Loaded()
        {
            Ward was = ward;
            ward = ward.SaveAndLoad("player");
            var listed = Listed();
            ward = was;
            return listed;
        }

        List<(string, double, double?)> Listed()
        {
            List<Sign> all = [];
            ward.Bodies.List(ward.Of("player"), all);
            return [.. all.Select(static sign => (sign.Name, Math.Round(sign.Strength, 6), sign.Left is double left ? Math.Round(left, 6) : (double?)null))];
        }
    }

    /// <summary>The time that is left has the quiet moment in it. One that goes by another amount keeps the rate it was last told.</summary>
    [Fact]
    public void The_time_left_counts_the_quiet_moment_and_the_rate_that_holds()
    {
        GaugeMark winded = new("winded", .1, .5);
        GaugeKind stamina = new("stamina", TrackId.Parse("stamina")) { Quiet = 2, Marks = [winded] };
        double warms = -1;
        Ward ward = new([]) { Has = [stamina, Chill], RateBy = (_, _, gauge, _) => gauge == stamina ? 10 : warms };
        ward.Admit("player");
        ward.Bodies.Change(ward.Of("player"), Chill, 60);
        ward.Bodies.Change(ward.Of("player"), stamina, -100);
        Assert.Equal([("winded", 7), ("cold", 35)], Left());
        ward.Play(1, .25);
        warms = -5;
        Assert.Equal([("winded", 6), ("cold", 34)], Left());
        ward.Play(2, .25);
        Assert.Equal([("winded", 4), ("cold", 32)], Left());

        List<(string, double?)> Left()
        {
            List<Sign> all = [];
            ward.Bodies.List(ward.Of("player"), all);
            return [.. all.Select(static sign => (sign.Name, sign.Left is double left ? Math.Round(left, 6) : (double?)null))];
        }
    }

    [Fact]
    public void An_ordinary_step_with_a_hundred_who_hunger_and_tire_takes_no_new_memory()
    {
        Ward ward = new([]) { Has = [Food, Wet, Chill, Tired, Breath], RateBy = static (_, actor, gauge, _) => gauge == Chill ? Of(actor, Wet) / 1000 : gauge.Empty ? .001 : -.001 };
        string[] names = [.. Enumerable.Range(0, 100).Select(static i => $"guard {i}")];
        ward.Admit(names);
        ward.Play(30, .02);
        double until = ward.Clock.Now;
        ActorId one = ward.Of(names[0]);
        Assert.Equal(0, Memory.Least(20, () =>
        {
            foreach (ActorId who in ward.Roster.Awake) if (ward.Roster.TryGet(who, out Actor? actor)) ward.Bodies.Live(who, actor, until + .02);
            _ = ward.Bodies.Next;
            ward.Bodies.Happen(until);
            ward.Bodies.Change(one, Tired, .001);
            until += .02;
        }));
    }

    [Fact]
    public void A_mark_has_to_get_better_than_where_it_was_reached()
    {
        Assert.Throws<ArgumentOutOfRangeException>(static () => new GaugeMark("cold", .5, .5));
        Assert.Throws<ArgumentOutOfRangeException>(static () => new GaugeMark("cold", 1.5, .5));
        Assert.True(Hungry.Low);
        Assert.False(Cold.Low);
    }

    private static double Of(Actor actor, GaugeKind kind) => actor.Get<StatsComponent>().GetTrack(kind.Track).Current;
}
