using System.Numerics;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Living;
using static RustyWorlds.Tests.Living.Ward;

namespace RustyWorlds.Tests.Living;

/// <summary>Effects and wounds on anyone's body, over any stretch of time.</summary>
public sealed class BodiesTests
{
    private static readonly EffectKind
        Venom = new("venom") { Same = "poison", Every = 1, Takes = static (_, _) => .1, Second = SecondDose.LongerOne },
        Fever = new("fever") { Every = Day, Takes = static (_, _) => 2, Acts = static day => day.Effect.Kind.ToString(), Changes = [new(Strength, -1)], Second = SecondDose.Nothing },
        Vigour = new("vigour") { Changes = [new(Strength, 2)], Second = new(Keeps.Sum, Keeps.Had) },
        Ring = new("ring") { Changes = [new(MostLife, 20)], Second = SecondDose.Beside };

    /// <summary>With everything on one body: a poison that begins later, a disease, a potion, a ring, and getting up in between.</summary>
    [Theory]
    [InlineData("by the hour")]
    [InlineData("in uneven pieces")]
    [InlineData("step by step")]
    [InlineData("saved every five hours")]
    public void The_same_hours_end_the_same_however_they_are_cut(string how)
    {
        Ward whole = Sick(), cut = Sick();
        whole.Sleep(3 * Day);
        switch (how)
        {
            case "by the hour": cut.Sleep(3 * Day, Hour); break;
            case "in uneven pieces": cut.Sleep(3 * Day, 71.3); break;
            case "step by step": cut.Play(3 * Day, .7); break;
            default:
                for (int i = 0; i < 15; i++)
                {
                    cut.Sleep(Math.Min(5 * Hour, 3 * Day - cut.Clock.Now));
                    cut = cut.SaveAndLoad("player");
                }
                break;
        }
        Assert.Contains(whole.Told, static line => line.Contains("Down: venom"));
        Assert.Equal(whole.Told, cut.Told);
        Assert.Equal(whole.LifeOf("player"), cut.LifeOf("player"), 1e-6);
        Assert.Equal(whole.StrengthOf("player"), cut.StrengthOf("player"));
        foreach ((string cause, double lost) in whole.Lost) Assert.Equal(lost, cut.Lost[cause], 1e-6);
        // The one that is still on them knows what it has cost them, also after a save.
        Assert.All((Ward[])[whole, cut], static ward => Assert.Equal(ward.Lost["player by fever"], ward.On("player", "fever")!.Taken, 1e-6));

        static Ward Sick()
        {
            Ward ward = new([Venom, Fever, Vigour, Ring]);
            ward.Admit("player");
            ward.Give("player", Venom, lasts: 30 * Hour, after: 100);
            ward.Give("player", Fever);
            ward.Give("player", Vigour, lasts: 40 * Hour);
            ward.Give("player", Ring, from: "left hand");
            return ward;
        }
    }

    /// <summary>Kinds made up at random, on someone who sleeps, plays or is away, against the same worked out in one go.</summary>
    [Fact]
    public void Whatever_the_effects_are_the_cut_makes_no_difference()
    {
        for (int seed = 0; seed < 150; seed++)
        {
            Random random = new(seed);
            // In half of them something can happen at the very end.
            double Length = 2 * Day + seed % 2 * .5;
            // And some harm of some sizes can't touch them.
            int spared = random.Next(3) == 0 ? random.Next(1, 6) : 0;
            // Halfway the game changes its mind about that, and about when they get up.
            int later = random.Next(2) == 0 ? spared : random.Next(1, 6), more = random.Next(-10, 10);
            List<EffectKind> kinds = [];
            for (int i = random.Next(1, 5); i > 0; i--)
            {
                int most = random.Next(1, 12), acts = random.Next(4), own = seed * 10 + i;
                kinds.Add(new EffectKind($"kind {i}")
                {
                    Every = random.Next(1, 90), AtOnce = random.Next(2) == 0, Leaves = random.Next(3) == 0 ? 1 : 0,
                    Takes = (effect, time) => new Random(HashCode(own, effect.Number, time)).Next(-most / 3, most + 1),
                    Acts = acts == 0 ? static _ => { } : null, Changes = random.Next(2) == 0 ? [new(MostLife, random.Next(-30, 30))] : [],
                    WhenDown = (Then)random.Next(3),
                });
            }
            (double Lasts, double After)[] doses = [.. kinds.Select(_ => ((double)random.Next(1, 3000), (double)random.Next(3) * random.Next(200)))];
            double? enough = random.Next(2) == 0 ? 25 : null;
            string expected = Run(static (ward, time) => ward.Sleep(time));
            Assert.Equal(expected, Run(static (ward, time) => ward.Sleep(time, 97.7)));
            Assert.Equal(expected, Run(static (ward, time) => ward.Sleep(time, 60)));
            // Steps that add up to the very moment at which the others end.
            Assert.Equal(expected, Run(static (ward, time) => ward.Play(time, 3.125)));
            Assert.Equal(expected, Run(static (ward, time) =>
            {
                ward.Leave("player");
                ward.Play(time, time);
            }));
            Assert.Equal(expected, Run(static (ward, time) =>
            {
                ward.Roster.Sleep(ward.Of("player"));
                ward.Roster.Step(ward.Roster.Now);
                for (int i = 0; i < 2; i++)
                {
                    ward.Play(time / 2, time / 2);
                    ward.LifeOf("player");
                }
            }));

            string Run(Action<Ward, double> pass)
            {
                Ward ward = new(kinds) { Enough = _ => enough, Holds = blow => blow.Amount == spared };
                ward.Admit("player");
                for (int i = 0; i < kinds.Count; i++) ward.Give("player", kinds[i], lasts: doses[i].Lasts, after: doses[i].After);
                pass(ward, Length / 2);
                // Whoever changes something about someone looks at them for it.
                ward.LifeOf("player");
                (ward.Holds, ward.Enough) = (blow => blow.Amount == later, _ => enough + more);
                pass(ward, Length / 2);
                double life = ward.LifeOf("player");
                return $"seed {seed}\n{string.Join("\n", ward.Told)}\nlife {Math.Round(life, 4)} lost {string.Join(", ", ward.Lost.OrderBy(static each => each.Key).Select(static each => $"{each.Key} {Math.Round(each.Value, 4)}"))}";
            }
        }

        static int HashCode(int one, long two, long three) => (int)((one * 73856093L ^ two * 19349663L ^ three * 83492791L) & 0x7fffffff);
    }

    /// <summary>What the page lists: which time and which strength are left, right after the second dose.</summary>
    [Theory]
    [InlineData("numbness", 10, 1, 6, 1, 8, 1)]
    [InlineData("spores", 10, 1, 10, 1, 10, 1)]
    [InlineData("poison, longer", 10, 2, 20, 1, 20, 1)]
    [InlineData("poison, shorter", 10, 2, 5, 9, 8, 2)]
    [InlineData("light", 10, 1, 10, 3, 18, 1)]
    [InlineData("shield", 10, 5, 10, 4, 18, 5)]
    [InlineData("drain", 0, 3, 0, 4, 0, 7)]
    [InlineData("blessing", 10, 5, 4, 1, 4, 1)]
    [InlineData("infection", 10, 1, 99, 9, 8, 1)]
    public void A_second_dose_does_what_the_game_says_and_leaves_nothing_over(string what, double lasts, double strength, double again, double stronger, double left, double strong)
    {
        SecondDose second = what.Split(',')[0] switch
        {
            "numbness" => new(Keeps.Greater, Keeps.Had),
            "spores" => new(Keeps.New, Keeps.Had),
            "poison" => SecondDose.LongerOne,
            "light" => new(Keeps.Sum, Keeps.Had),
            "shield" => new(Keeps.Sum, Keeps.Sum),
            "drain" => new(Keeps.Had, Keeps.Sum),
            "blessing" => SecondDose.Replaces,
            _ => SecondDose.Nothing,
        };
        EffectKind kind = new(what) { Second = second, Most = what == "shield" ? static had => had.First : null, Changes = [new(Strength, -1)] };
        Ward ward = new([kind]);
        ward.Admit("player");
        // The shield has soaked up two of its five by then.
        ward.Give("player", kind, strength, lasts > 0 ? lasts : null);
        if (what == "shield") ward.Bodies.Weaken(ward.Of("player"), what, 2);
        ward = ward.SaveAndLoad("player");
        ward.Play(2);
        ward.Give("player", kind, stronger, again > 0 ? again : null);
        ward = ward.SaveAndLoad("player");
        Assert.Equal(lasts > 0 ? left : null, ward.LeftOf("player", what));
        Assert.Equal((strong, 10 - strong), (ward.On("player", what)!.Strength, ward.StrengthOf("player")));

        if (lasts > 0) ward.Sleep(left);
        else Assert.Equal(2, ward.Bodies.Weaken(ward.Of("player"), what, strong + 2));
        Assert.Equal((null, 10), (ward.On("player", what), ward.StrengthOf("player")));
        Assert.DoesNotContain(ward.Ledger.Read().Entries, static entry => entry.Kept is not null);
    }

    /// <summary>
    /// Someone away bleeds through the night: visited only at the moments <see cref="Bodies.NextFor"/> names, they fall and wake
    /// at the exact same moments as someone here, as when visited at every beat, and as when the night is cut and saved — for both
    /// mortal and protected people.
    /// </summary>
    [Theory]
    [InlineData("guard", false)]
    [InlineData("guard", true)]
    [InlineData("deer", false)]
    [InlineData("deer", true)]
    public void Someone_away_visited_only_at_next_for_moments_falls_at_the_same_moment_as_here_every_beat_and_saved(string who, bool protect)
    {
        EffectKind bleed = new("bleed") { Same = "poison", Every = 1, Takes = static (_, _) => .5 };
        const double Night = 8 * Hour;

        string here = Run("here"), byNext = Run("next"), everyBeat = Run("beat"), cutAndSaved = Run("saved");
        Assert.Equal(here, byNext);
        Assert.Equal(here, everyBeat);
        Assert.Equal(here, cutAndSaved);

        string Run(string mode)
        {
            Ward ward = Make();
            ActorId id = ward.Of(who);
            if (protect) ward.Ledger.Protect(id, true);
            ward.Admit(who);
            ward.Give(who, bleed, lasts: Night);
            if (mode != "here") ward.Leave(who);

            int visits = 0;
            List<(double Clock, Fate Fate)> stopped = [];
            Fate fallFate = !protect && who == "deer" ? Fate.Dead : Fate.Down;
            switch (mode)
            {
                case "here":
                    ward.Sleep(Night);
                    break;
                case "beat":
                    for (int m = 1; m <= Night; m++)
                    {
                        ward.Sleep(1);
                        ward.LifeOf(who);
                    }
                    break;
                case "next":
                    AdvanceByNext(ref ward, id, Night, saveAt: null, ref visits, stopped);
                    Assert.InRange(visits, 1, 6);
                    Assert.Contains(stopped, stop => Math.Abs(stop.Clock - 200) < 1e-9 && stop.Fate == fallFate);
                    if (fallFate == Fate.Down) Assert.Contains(stopped, stop => Math.Abs(stop.Clock - (200 + 3 * Hour)) < 1e-9 && stop.Fate == Fate.Alive);
                    break;
                case "saved":
                    AdvanceByNext(ref ward, id, Night, saveAt: 120, ref visits, stopped);
                    Assert.InRange(visits, 2, 8);
                    Assert.Contains(stopped, stop => Math.Abs(stop.Clock - 200) < 1e-9 && stop.Fate == fallFate);
                    if (fallFate == Fate.Down) Assert.Contains(stopped, stop => Math.Abs(stop.Clock - (200 + 3 * Hour)) < 1e-9 && stop.Fate == Fate.Alive);
                    break;
            }

            Fate fate = ward.Ledger.FateOf(id);
            double life = ward.LifeOf(who);
            if (protect) Assert.NotEqual(Fate.Dead, fate);
            else if (who == "deer") Assert.Equal(Fate.Dead, fate);
            return $"{fate}|{Math.Round(life, 6)}|{string.Join(';', ward.Told)}";
        }

        Ward Make() => new([bleed]) { MendsBy = static (_, _) => 0 };

        void AdvanceByNext(ref Ward ward, ActorId id, double until, double? saveAt, ref int visits, List<(double Clock, Fate Fate)> stopped)
        {
            bool saved = false;
            double? next = ward.Bodies.NextFor(id);
            visits++;
            while (ward.Clock.Now < until - 1e-9)
            {
                double stop = until;
                if (next is double at && at < stop) stop = at;
                if (!saved && saveAt is double cut && cut < stop) stop = cut;
                ward.Sleep(stop - ward.Clock.Now);
                if (!saved && saveAt is double cutAt && Math.Abs(ward.Clock.Now - cutAt) < 1e-9)
                {
                    saved = true;
                    ward = ward.SaveAndLoad();
                    id = ward.Of(who);
                }
                if (next is double due && ward.Clock.Now >= due - 1e-9)
                {
                    next = ward.Bodies.NextFor(id);
                    stopped.Add((ward.Clock.Now, ward.Ledger.FateOf(id)));
                    visits++;
                }
            }
            // Catch up final moment (such as bleed ending right at Night).
            if (next is double last && last <= until + 1e-9)
            {
                _ = ward.Bodies.NextFor(id);
                stopped.Add((ward.Clock.Now, ward.Ledger.FateOf(id)));
                visits++;
            }
        }
    }

    [Fact]
    public void NextFor_processes_due_periodic_gauge_on_away_actor_so_repeated_calls_advance()
    {
        GaugeMark cold = new("cold", .5, .25);
        GaugeKind chill = new("chill", TrackId.Parse("chill")) { Empty = true, Every = 10, Marks = [cold] };
        Ward quiet = new([]) { Has = [chill], RateBy = static (_, _, _, _) => 0 };
        ActorId guard = quiet.Of("guard");
        Assert.Equal(10d, quiet.Bodies.NextFor(guard));
        Assert.Equal(10d, quiet.Bodies.NextFor(guard));

        Ward freezing = new([]) { Has = [chill], RateBy = static (_, _, _, _) => 10 };
        ActorId scout = freezing.Of("guard");
        Assert.Equal(5d, freezing.Bodies.NextFor(scout));
        Assert.Equal(5d, freezing.Bodies.NextFor(scout));
        freezing.Sleep(5);
        Assert.Equal(10d, freezing.Bodies.NextFor(scout));
        Assert.Equal(["5 guard is cold"], freezing.Told);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NextFor_preserves_time_baseline_for_watched_untouched_away_actor_across_visits_and_save(bool saved)
    {
        GaugeMark hungry = new("hungry", .3, .5), starving = new("starving", 0, .1);
        GaugeKind food = new("food", TrackId.Parse("food")) { Marks = [hungry, starving] };
        Ward ward = new([]) { Has = [food], RateBy = static (_, _, _, _) => -1 };
        ActorId guard = ward.Of("guard"), unwatched = ward.Of("other");
        Assert.Equal(70d, ward.Bodies.NextFor(guard));
        // Unwatched untouched away actors are not tracked or saved.
        Assert.DoesNotContain(ward.Ledger.Read().Entries, entry => entry.Id == unwatched);

        if (saved)
        {
            ward.Sleep(35);
            ward = ward.SaveAndLoad();
            guard = ward.Of("guard");
            ward.Sleep(35);
        }
        else ward.Sleep(70);

        Assert.Equal(100d, ward.Bodies.NextFor(guard));
        Assert.Equal(["70 guard is hungry"], ward.Told);
        Assert.Equal(30d, ward.AmountOf("guard", food), 1e-6);
    }

    [Fact]
    public void NextFor_reckons_away_effects_looks_ahead_in_chunks_and_ignores_unwatched_people()
    {
        // Effects that wait or end while away do not schedule phantom wake-ups while the carrier is away.
        EffectKind waits = new("waits") { Every = 1, Takes = static (_, _) => 1, WhenAway = Then.Waits };
        EffectKind ends = new("ends") { Every = 1, Takes = static (_, _) => 1, WhenAway = Then.Ends };
        EffectKind slow = new("slow") { Same = "poison", Every = 1, Takes = static (_, _) => .02 };
        Ward ward = new([waits, ends, slow]) { MendsBy = static (_, _) => 0 };
        ward.Admit("guard", "other");
        ActorId guard = ward.Of("guard"), other = ward.Of("other");
        ward.Give("guard", waits, lasts: 30);
        ward.Give("guard", ends, lasts: 30);
        ward.Give("other", slow, lasts: 10 * Day);
        ward.Leave("guard");
        ward.Leave("other");

        Assert.Null(ward.Bodies.NextFor(guard));
        Assert.Equal("0 guard LeftBehind ends", ward.Told[^1]);
        // Slow bleed (0.02/min from 100 -> 5000 min) exceeds LooksAhead (2048): NextFor returns intermediate check-ins and still lands on 5000.
        int checks = 0;
        double? next = ward.Bodies.NextFor(other);
        while (next is double at && at < 5000)
        {
            Assert.True(at > ward.Clock.Now);
            ward.Sleep(at - ward.Clock.Now);
            next = ward.Bodies.NextFor(other);
            checks++;
        }
        Assert.Equal(5000d, next);
        ward.Sleep(5000 - ward.Clock.Now);
        double? afterFall = ward.Bodies.NextFor(other);
        Assert.Equal(Fate.Down, ward.Ledger.FateOf(other));
        Assert.Equal(5000 + 3 * Hour, afterFall);
        Assert.InRange(checks, 2, 4);

        // Guard was untouched while watching only other, and waiting effect still has its full 30 minutes left on return.
        Assert.Equal(30d, ward.LeftOf("guard", "waits"));
        Assert.Equal(100d, ward.LifeOf("guard"));

        // Dead or removed returns null.
        ward.Harm.KillOnPurpose(guard, "test");
        Assert.Null(ward.Bodies.NextFor(guard));
    }

    [Fact]
    public void NextFor_advances_past_intermediate_look_ahead_stops_for_an_asleep_actor()
    {
        EffectKind slow = new("slow") { Same = "poison", Every = 1, Takes = static (_, _) => .02 };
        Ward ward = new([slow]) { MendsBy = static (_, _) => 0 };
        ward.Admit("guard");
        ActorId guard = ward.Of("guard");
        ward.Give("guard", slow, lasts: 10 * Day);
        ward.Roster.Sleep(guard);
        ward.Roster.Step(ward.Roster.Now);
        Assert.Equal(Presence.Asleep, ward.Roster.PresenceOf(guard));

        int checks = 0;
        double? next = ward.Bodies.NextFor(guard);
        while (next is double at && at < 5000)
        {
            Assert.True(at > ward.Clock.Now, $"Asleep look-ahead stalled at {at} (clock {ward.Clock.Now}).");
            ward.Sleep(at - ward.Clock.Now);
            next = ward.Bodies.NextFor(guard);
            checks++;
            Assert.True(checks < 10, $"Too many asleep look-ahead chunks; stuck at {next}.");
        }
        Assert.Equal(5000d, next);
        ward.Sleep(5000 - ward.Clock.Now);
        double? afterFall = ward.Bodies.NextFor(guard);
        Assert.Equal(Fate.Down, ward.Ledger.FateOf(guard));
        Assert.Equal(5000 + 3 * Hour, afterFall);
        Assert.InRange(checks, 2, 4);
    }

    [Fact]
    public void Two_rings_work_side_by_side_and_each_goes_with_its_own_finger()
    {
        Ward ward = new([Ring]);
        ward.Admit("player");
        ward.Give("player", Ring, from: "left");
        ward.Give("player", Ring, from: "right");
        Assert.Equal(140, ward.Read("player", static actor => actor.Get<StatsComponent>().GetStat(MostLife).Value));
        Assert.Equal(1, ward.Bodies.EndAll(ward.Of("player"), static effect => effect.From == "left", Ending.CauseGone));
        Assert.Equal(120, ward.Read("player", static actor => actor.Get<StatsComponent>().GetStat(MostLife).Value));
        Assert.Equal("0 player CauseGone ring", ward.Told[^1]);
    }

    [Fact]
    public void An_animal_a_guard_and_the_player_lose_the_same_to_the_same_poison()
    {
        Ward ward = new([Venom]);
        ward.Admit("deer", "guard", "player");
        foreach (string who in (string[])["deer", "guard", "player"]) ward.Give(who, Venom, lasts: 200);
        ward.Sleep(150.5);
        foreach (string who in (string[])["deer", "guard", "player"]) Assert.Equal(15, ward.On(who, "poison")!.Taken, 1e-9);
        ward.Play(99.5);
        foreach (string who in (string[])["deer", "guard", "player"])
        {
            Assert.Equal(20, ward.Lost[$"{who} by venom"], 1e-9);
            Assert.Equal(80 + 50 * .05, ward.LifeOf(who), 1e-9);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(7)]
    public void Someone_poisoned_and_left_behind_falls_on_the_second_day_and_is_up_and_mending_on_the_tenth(int visits)
    {
        Ward ward = new([Venom]);
        ward.Admit("guard");
        ward.Give("guard", Venom, lasts: 2 * Day);
        ward.Leave("guard");
        for (int i = 0; i < visits; i++)
        {
            ward.Play(10 * Day / visits, 10 * Day / visits);
            ward.LifeOf("guard");
        }
        // A tenth of a point a minute from a hundred takes a thousand minutes. Awake again after three hours, they have five
        // points, which last fifty minutes more, and so on until the poison is over after 2880.
        Assert.Equal(["0 guard begins venom", "1000 guard Down: venom", "1000 guard begins out cold", "1180 guard RanOut out cold", "1180 guard Alive: waking"], ward.Told[..5]);
        Assert.Contains($"{2 * Day} guard RanOut venom", ward.Told);
        Assert.Equal(Fate.Alive, ward.Ledger.FateOf(ward.Of("guard")));
        Assert.Equal(100, ward.LifeOf("guard"));
    }

    [Fact]
    public void A_poison_that_waits_while_its_carrier_is_away_has_as_much_time_left_when_they_are_back()
    {
        EffectKind waits = new("waits") { Every = 1, Takes = static (_, _) => 1, WhenAway = Then.Waits }, ends = new("ends") { WhenAway = Then.Ends };
        Ward ward = new([waits, ends]) { MendsBy = static (_, _) => 0 };
        ward.Admit("guard");
        ward.Give("guard", waits, lasts: 30);
        ward.Give("guard", ends);
        ward.Play(10.5);
        ward.Leave("guard");
        ward.Play(5 * Day, 5 * Day);
        Assert.Equal((90, 19.5), (ward.LifeOf("guard"), ward.LeftOf("guard", "waits")));
        Assert.Equal("10.5 guard LeftBehind ends", ward.Told[^1]);
        ward = ward.SaveAndLoad("guard");
        ward.Play(50);
        Assert.Equal((70, null), (ward.LifeOf("guard"), ward.On("guard", "waits")));
        Assert.Equal($"{5 * Day + 30} guard RanOut waits", ward.Told[^1]);
    }

    /// <summary>Paralysis for three rounds holds for three, whether the first comes at once or after a minute.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Three_rounds_are_three_rounds(bool atOnce)
    {
        List<double> acted = [];
        EffectKind kind = new("rounds") { Every = 1, AtOnce = atOnce, Acts = acting =>
        {
            Assert.Equal(acting.At, acting.Effect.At(acting.Time));
            acted.Add(acting.At);
        } };
        Ward ward = new([kind]);
        ward.Admit("player");
        ward.Give("player", kind, lasts: 3, after: 5);
        ward.Sleep(100);
        Assert.Equal(atOnce ? [5, 6, 7] : [6, 7, 8], acted);
        Assert.Equal("8 player RanOut rounds", ward.Told[^1]);
    }

    [Fact]
    public void The_month_is_not_cut_into_its_minutes_and_a_harm_is_told_once_for_each_stretch()
    {
        EffectKind slow = new("slow") { Every = 1, Takes = static (_, _) => .01 };
        Ward ward = new([slow]);
        ward.Admit("player", "guard", "deer");
        foreach (string who in (string[])["player", "guard", "deer"]) ward.Give(who, slow);
        ward.Sleep(30 * Day + .5);
        Assert.InRange(ward.Stretches, 1, 200);
        Assert.Equal(30 * Day * .01, ward.Lost["guard by slow"], 1e-6);
        Assert.Equal(100, ward.LifeOf("guard"), 1e-9);
    }

    /// <summary>Daylight takes something every minute from whoever has this, from seven until eight in the evening.</summary>
    private static readonly EffectKind Pallor = new("pallor") { Every = 1, Takes = static (pallor, time) => pallor.At(time) % Day is >= 7 * Hour and < 20 * Hour ? .02 : 0 };

    /// <summary>
    /// They go into a cell at noon, with an illness that daylight makes worse and a rash for three days. The roof is a rule of
    /// the game. Let out at noon or at midnight, they are the same, and the rash has run its whole course in there.
    /// </summary>
    [Fact]
    public void A_month_in_a_cell_does_the_same_whether_it_ends_by_day_or_by_night()
    {
        EffectKind rash = new("rash") { Every = 1, Takes = static (_, _) => .002 };
        foreach (Ward ward in (Ward[])[After(30 * Day), After(30.5 * Day), After(30.5 * Day, piece: 7 * Hour)])
        {
            Assert.Equal(100 - 3 * Day * .002, ward.LifeOf("player"), 1e-6);
            Assert.Null(ward.On("player", "rash"));
            Assert.Equal(0, ward.On("player", "pallor")!.Taken);
            // Out in the open again it is the daylight that counts, and not how long they were in there.
            double had = ward.LifeOf("player");
            ward.Holds = static _ => false;
            ward.Sleep(Day);
            Assert.Equal(had - 13 * Hour * .02, ward.LifeOf("player"), 1e-6);
        }

        Ward After(double lasts, double piece = double.PositiveInfinity)
        {
            Ward ward = new([Pallor, rash], start: 12 * Hour) { MendsBy = static (_, _) => 0, Holds = static blow => blow.Cause == "pallor" };
            ward.Admit("player");
            ward.Give("player", Pallor);
            ward.Give("player", rash, lasts: 3 * Day);
            ward.Sleep(lasts, piece);
            return ward;
        }
    }

    /// <summary>The clock knows nothing of dawn and dusk here, and still every minute of daylight counts and none of the night.</summary>
    [Fact]
    public void What_goes_by_daylight_takes_the_same_asleep_awake_and_far_away()
    {
        Ward asleep = Pale(), pieces = Pale(), awake = Pale(), away = Pale();
        asleep.Sleep(3 * Day);
        pieces.Sleep(3 * Day, 71.3);
        awake.Play(3 * Day, .7);
        away.Leave("player");
        away.Sleep(3 * Day);
        foreach (Ward ward in (Ward[])[asleep, pieces, awake, away]) Assert.Equal(100 - 3 * 13 * Hour * .02, ward.LifeOf("player"), 1e-6);
        Assert.Throws<InvalidOperationException>(() => asleep.Give("player", Vigour)!.At(0));

        static Ward Pale()
        {
            Ward ward = new([Pallor, Vigour], start: 12 * Hour) { MendsBy = static (_, _) => 0 };
            ward.Admit("player");
            ward.Give("player", Pallor);
            return ward;
        }
    }

    [Fact]
    public void Healing_begins_at_the_moment_the_poison_ends_and_the_last_point_can_be_spared()
    {
        EffectKind hunger = new("hunger") { Same = "poison", Every = 10, Takes = static (_, _) => 30, Leaves = 1 };
        Ward ward = new([hunger]);
        ward.Admit("player");
        ward.Give("player", hunger, lasts: 100);
        ward.Sleep(100);
        Assert.Equal((1, Fate.Alive), (ward.LifeOf("player"), ward.Ledger.FateOf(ward.Of("player"))));
        ward.Sleep(100);
        Assert.Equal(6, ward.LifeOf("player"), 1e-9);
    }

    [Fact]
    public void Someone_down_is_not_killed_by_what_brought_them_down_and_gets_up_with_enough()
    {
        EffectKind heavy = new("heavy") { Same = "poison", Every = 1, Takes = static (_, _) => 10 };
        Ward ward = new([heavy]) { Enough = static _ => 25 };
        ward.Admit("player");
        ward.Give("player", heavy, lasts: 60);
        ward.Sleep(Day);
        Assert.Equal(["10 player Down: heavy", "60 player RanOut heavy", "560 player Alive: time"], ward.Told[1..]);
    }

    [Fact]
    public void What_ends_with_a_fall_or_a_death_says_so_and_what_waits_goes_on_afterwards()
    {
        EffectKind grip = new("grip") { WhenDown = Then.Ends }, luck = new("luck") { WhenDown = Then.Waits }, mark = new("mark") { WhenDead = Then.Waits };
        Ward ward = new([grip, luck, mark]);
        ward.Admit("player", "deer");
        foreach (string who in (string[])["player", "deer"]) foreach (EffectKind kind in (EffectKind[])[grip, luck, mark]) ward.Give(who, kind, lasts: 500);
        ward.Told.Clear();
        ward.Harm.Hurt(ward.Of("player"), Blow.Everything("a fall"));
        ward.Harm.Hurt(ward.Of("deer"), Blow.Everything("a fall"));
        Assert.Equal(["0 player Down: a fall", "0 player CarrierFell grip", "0 player begins out cold", "0 deer Dead: a fall", "0 deer CarrierDied grip", "0 deer CarrierDied luck"], ward.Told);
        ward.Sleep(180 + 100);
        Assert.Equal((400, 220), (ward.LeftOf("player", "luck"), ward.LeftOf("player", "mark")));
    }

    /// <summary>No time passes for the dead. What stays on a body is as it was when they died, whoever looks at it whenever, and also when they died of it far away.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_stays_on_a_dead_body_is_as_it_was_when_they_died(bool away)
    {
        EffectKind mark = new("mark") { WhenDead = Then.Waits }, bane = new("bane") { Every = 100, Takes = static (_, _) => 100, WhenDead = Then.Waits };
        Ward ward = new([mark, bane]);
        ward.Admit("deer");
        ward.Give("deer", mark, lasts: 500);
        ward.Give("deer", bane);
        if (away) ward.Leave("deer");
        ward.Play(2000, away ? 2000 : 10);
        Assert.Equal((400, 1L), (ward.LeftOf("deer", "mark"), ward.On("deer", "bane")!.Times));
        ward = ward.SaveAndLoad("deer");
        ward.Play(2000, 10);
        Assert.Equal((400, 1L), (ward.LeftOf("deer", "mark"), ward.On("deer", "bane")!.Times));
        Assert.Equal("100 deer Dead: bane", ward.Told[^1]);
        // It can still be taken off.
        Assert.True(ward.Bodies.End(ward.Of("deer"), ward.On("deer", "mark")!, Ending.TakenOff));
        Assert.Throws<ArgumentOutOfRangeException>(static () => new EffectKind("mark") { WhenDead = Then.GoesOn });
    }

    /// <summary>Whoever comes back at the very moment an effect ends finds it over, as if they had been there.</summary>
    [Fact]
    public void A_visit_at_the_moment_an_effect_ends_finds_its_last_time_done_and_the_effect_over()
    {
        EffectKind sting = new("sting") { Every = 1, Takes = static (_, _) => 1 };
        Ward ward = new([sting]) { MendsBy = static (_, _) => 0 };
        ward.Admit("there", "away", "asleep");
        foreach (string who in (string[])["there", "away", "asleep"]) ward.Give(who, sting, lasts: 3);
        ward.Leave("away");
        ward.Roster.Sleep(ward.Of("asleep"));
        ward.Roster.Step(ward.Roster.Now);
        ward.Play(2);
        foreach (string who in (string[])["there", "away", "asleep"]) Assert.Equal((98, 1.0), (ward.LifeOf(who), ward.LeftOf(who, "sting")));
        ward.Play(1);
        foreach (string who in (string[])["there", "away", "asleep"]) Assert.Equal((97, null), (ward.LifeOf(who), ward.On(who, "sting")));
        Assert.Equal(3, ward.Told.Count(static line => line.StartsWith("3 ", StringComparison.Ordinal) && line.EndsWith("RanOut sting", StringComparison.Ordinal)));
    }

    /// <summary>A shield may hold off small harm and not large, and that has nothing to do with how the time is cut.</summary>
    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(1.5)]
    [InlineData(.4)]
    public void Whether_a_harm_may_touch_them_is_asked_for_each_amount(double piece)
    {
        EffectKind growing = new("growing") { Every = 1, Takes = static (_, time) => time + 1 };
        Ward ward = new([growing]) { MendsBy = static (_, _) => 0, Holds = static blow => blow.Amount < 2 };
        ward.Admit("player");
        ward.Give("player", growing);
        ward.Sleep(4.5, piece);
        Assert.Equal(100 - 2 - 3 - 4, ward.LifeOf("player"));
        // The last of it is less than the harm that takes it, and brings them down all the same.
        using (Visit visit = ward.Roster.Visit(ward.Of("player"))) visit.Actor.Get<StatsComponent>().GetTrack(Life).SetCurrent(1);
        ward.Sleep(1, piece);
        Assert.Contains("5 player Down: growing", ward.Told);
    }

    /// <summary>
    /// Nobody tells the bodies that someone took their armour off. They fall by what it held off all the same, at the right
    /// moment, though the time ahead had been worked out with it.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Armour_taken_off_or_put_on_between_two_stretches_counts_from_then_on(bool plays, bool loads)
    {
        EffectKind bane = new("bane") { Every = 1, Takes = static (_, _) => 100 };
        Ward ward = new([bane]) { MendsBy = static (_, _) => 0, Holds = static _ => true };
        ward.Admit("guard");
        ward.Give("guard", bane, lasts: 10);
        ward.Sleep(1);
        ward.Holds = static _ => false;
        if (loads) ward = ward.SaveAndLoad("guard");
        Pass(2);
        Assert.Equal(["0 guard begins bane", "2 guard Down: bane"], ward.Told[..2]);

        ward = new([bane]) { MendsBy = static (_, _) => 0 };
        ward.Admit("guard");
        ward.Give("guard", bane, lasts: 10);
        ward.Sleep(.5);
        ward.Holds = static _ => true;
        if (loads) ward = ward.SaveAndLoad("guard");
        Pass(20);
        Assert.Equal(["0 guard begins bane", "10 guard RanOut bane"], ward.Told);
        Assert.Equal(100, ward.LifeOf("guard"));

        void Pass(double minutes)
        {
            if (plays) ward.Play(minutes, .25);
            else ward.Sleep(minutes);
        }
    }

    /// <summary>The same for how much someone needs to get up.</summary>
    [Fact]
    public void Whoever_lies_there_gets_up_by_the_rule_that_holds_when_it_is_time()
    {
        Ward ward = new([]) { MendsBy = static (_, _) => 1, Enough = static _ => 50 };
        ward.Admit("guard");
        ward.Harm.Hurt(ward.Of("guard"), Blow.Everything("a fall"));
        ward.Sleep(10);
        ward.Enough = static _ => 20;
        ward.Sleep(30);
        Assert.Equal(["0 guard Down: a fall", "20 guard Alive: time"], ward.Told);
    }

    /// <summary>And for the most someone can have: with less room to heal in, the next bite brings them down and not the one after.</summary>
    [Fact]
    public void Whoever_can_have_less_from_now_on_falls_the_sooner()
    {
        EffectKind bite = new("bite") { Every = 100, Takes = static (_, _) => 150 };
        Ward ward = new([bite]) { MendsBy = static (_, _) => 1 };
        ward.Admit("guard");
        CanHave(300);
        ward.Give("guard", bite);
        ward.Sleep(10);
        CanHave(120);
        Assert.Equal(110, ward.LifeOf("guard"));
        ward.Sleep(150);
        Assert.Equal("100 guard Down: bite", ward.Told[1]);

        void CanHave(double most) => ward.Read("guard", actor => actor.Get<StatsComponent>().GetStat(Ward.MostLife).BaseValue = most);
    }

    /// <summary>Harm of another size each time is worked out no further ahead than is worth asking about again, and still in one go.</summary>
    [Fact]
    public void Harm_that_is_never_the_same_twice_does_the_same_however_the_time_is_cut()
    {
        EffectKind wild = new("wild") { Every = 1, Takes = static (_, time) => .1 + time * 1e-4 };
        Assert.Equal(Run(static ward => ward.Sleep(1000)), Run(static ward => ward.Play(1000, .7)));

        string Run(Action<Ward> pass)
        {
            Ward ward = new([wild]) { MendsBy = static (_, _) => 0 };
            ward.Admit("guard");
            ward.Give("guard", wild);
            pass(ward);
            Assert.Contains("guard Down: wild", string.Join('\n', ward.Told));
            return string.Join('\n', ward.Told);
        }
    }

    /// <summary>Someone who doesn't mend by themselves is healed by something, and gets up at that moment, here or away.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Someone_down_whom_an_effect_heals_gets_up_as_soon_as_it_is_enough(bool away)
    {
        EffectKind balm = new("balm") { Every = 10, Takes = static (_, _) => -2 };
        Ward ward = new([balm]) { MendsBy = static (_, _) => 0, Enough = static _ => 5 };
        ward.Admit("guard");
        ward.Harm.Hurt(ward.Of("guard"), Blow.Everything("a fall"));
        ward.Give("guard", balm);
        if (away) ward.Leave("guard");
        ward.Play(65, away ? 65 : 1);
        Assert.Equal(12, ward.LifeOf("guard"));
        Assert.Equal(["0 guard Down: a fall", "0 guard begins balm", "30 guard Alive: balm"], ward.Told);
    }

    [Fact]
    public void In_another_shape_an_effect_changes_the_new_numbers_or_is_over_and_the_old_ones_are_as_they_were()
    {
        EffectKind form = new("form") { Changes = [new(Strength, 1)], WhenRenewed = Then.Ends };
        Ward ward = new([Vigour, form]);
        ward.Admit("player");
        ward.Give("player", Vigour);
        ward.Give("player", form);
        StatsComponent own = ward.Read("player", static actor => actor.Get<StatsComponent>()), wolf = Numbers(60, 20);
        Assert.Equal(13, own.GetStat(Strength).Value);
        ward.Harm.Renew(ward.Of("player"), wolf, Renewal.Kept, "the moon");
        Assert.Equal((10, 22), (own.GetStat(Strength).Value, wolf.GetStat(Strength).Value));
        Assert.Equal("0 player CarrierChanged form", ward.Told[^1]);
        ward.Harm.Renew(ward.Of("player"), own, Renewal.Fresh, "dawn");
        Assert.Equal((10, 20), (own.GetStat(Strength).Value, wolf.GetStat(Strength).Value));
    }

    [Fact]
    public void What_may_not_hurt_them_takes_nothing_and_health_that_shrinks_to_nothing_brings_them_down()
    {
        EffectKind wither = new("wither") { Changes = [new(MostLife, -100)] };
        Ward ward = new([Venom, wither]) { Holds = static blow => blow.Cause == "venom" };
        ward.Admit("player", "guard");
        ward.Give("player", Venom, lasts: 60);
        ward.Sleep(60);
        Assert.Equal(100, ward.LifeOf("player"));
        ward.Give("guard", wither, lasts: 10);
        Assert.Equal(Fate.Down, ward.Ledger.FateOf(ward.Of("guard")));
    }

    [Fact]
    public void One_that_has_not_begun_is_not_at_work_and_can_be_cured_without_a_word()
    {
        Ward ward = new([Venom]);
        ward.Admit("player");
        ward.Give("player", Venom, lasts: 60, after: 60);
        Assert.False(ward.Read("player", static actor => actor.Get<Condition>().Has("poison")));
        Assert.Equal(120, ward.LeftOf("player", "poison"));
        Assert.Equal(1, ward.Bodies.EndAll(ward.Of("player"), static effect => effect.Kind.Same == "poison", Ending.Cured));
        ward.Sleep(Day);
        Assert.Empty(ward.Told);
        Assert.Equal(100, ward.LifeOf("player"));
    }

    [Fact]
    public void An_ordinary_step_with_a_hundred_carriers_takes_no_new_memory()
    {
        EffectKind faint = new("faint") { Every = 7, Takes = static (_, _) => .01 };
        Ward ward = new([faint, Vigour, Ring]);
        string[] names = [.. Enumerable.Range(0, 100).Select(static i => $"guard {i}")];
        ward.Admit(names);
        foreach (string name in names)
        {
            ward.Give(name, faint);
            ward.Give(name, Vigour, lasts: 100 * Day);
            ward.Give(name, Ring);
        }
        ward.Play(30, .02);
        foreach (string name in names) Assert.Equal(3, ward.Read(name, static actor => actor.Get<Condition>().Effects.Length));
        double until = ward.Clock.Now;
        Assert.Equal(0, Memory.Least(20, () => { foreach (ActorId who in ward.Roster.Awake) if (ward.Roster.TryGet(who, out Actor? actor)) ward.Bodies.Live(who, actor, until + 3); _ = ward.Bodies.Next; ward.Bodies.Happen(until); until += 3; }));
    }
}
