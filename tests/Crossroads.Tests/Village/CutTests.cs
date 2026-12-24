using System.Globalization;
using System.Numerics;
using Crossroads.Village;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
using RustyWorlds.Time;

namespace Crossroads.Tests.Village;

/// <summary>
/// It must not matter how time is cut up. A night on the moor, and a night at the inn with two journeys after it, have
/// everything the village has in them. Each passes in one go, and is then cut at random moments, saved and loaded on the way.
/// When it comes out otherwise, the first moment that differs is named.
/// </summary>
public sealed class CutTests
{
    private const double Hour = Hours.Hour, Mark = Hour / 2;

    // Close to the gateway, so that both the village and the moor are around.
    private static readonly Vector3 Camp = new(-13, 0, -6);

    /// <summary>What the player does, one after another. Each begins something, and none of it passes yet.</summary>
    private static readonly Func<VillagePlay, Passing>[] ANight = [play => play.Village.Hours.Rest(12, 0)], AtTheInn =
    [
        play => play.Village.Hours.SleepUntilMorning(0),
        play =>
        {
            play.Go(VillageMap.Gateway);
            return play.Village.Hours.SetOut(0);
        },
        play => play.Village.Hours.SetOut(0),
    ];
    private static readonly string[] People = ["guard", "keeper", "folk-1", "folk-2", "folk-3", "folk-4", "wolf-1", "wolf-2"];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void However_a_night_is_cut_and_saved_it_is_the_same_night(bool homely) => VillagePlay.Run(homely, play =>
    {
        VillageSave evening = Evening(play);
        List<Moment> whole = Live(play, evening, ANight, _ => double.PositiveInfinity, _ => false);
        // Everything that can happen in a night has happened in this one.
        string all = string.Join('\n', whole.Select(moment => moment.Told));
        foreach (string part in (string[])["begins to rain", "rain stops", "stopped festering", "starving", "wet and cold", "comes upon your camp", "slept for 12 hours", .. homely ? (string[])["folk-1 gets up", "folk-2 gets up"] : []])
            Assert.Contains(part, all);

        Assert.Equal(24, CutAtRandom(play, evening, ANight, whole, seeds: 12));
    }, hour: 21);

    /// <summary>A story in the night, rent that runs out, fresh apples, an errand's deadline on the road, two lessons, and rain on the way home.</summary>
    [Fact]
    public void However_a_night_at_the_inn_and_two_journeys_are_cut_they_come_out_the_same() => VillagePlay.Run(homely: true, play =>
    {
        play.Go(VillageMap.Inn);
        play.Village.Take(play.Village.Keeper, "coin", 2);
        play.Village.Take(play.Village.Keeper, "apple", 2);
        play.Village.Hours.HireRoom();
        VillageSave evening = play.Village.Save();
        evening = evening with { Hours = evening.Hours with { Dealings = evening.Hours.Dealings with { RoomUntil = 26.5 * Hour, Asked = true, ErrandUntil = 36 * Hour } } };
        List<Moment> whole = Live(play, evening, AtTheInn, _ => double.PositiveInfinity, _ => false);
        string all = string.Join('\n', whole.Select(moment => moment.Told));
        foreach (string part in (string[])["storyteller", "story is over", "no longer paid for", "fresh apples", "waited long enough", "come to the town", "learned something in 3 hours", "begins to rain", "eat an apple", "home again"])
            Assert.Contains(part, all);
        Dealings came = play.Village.Hours.Dealings;
        Assert.Equal((1, 2, 2, false), (came.Nights, came.Lessons, came.Journeys, came.Kept));
        CutAtRandom(play, evening, AtTheInn, whole, seeds: 8);
    }, hour: 21);

    /// <summary>Holds what was cut in many ways against what was cut at the marks, and that against one go. Returns how many marks there were.</summary>
    private static int CutAtRandom(VillagePlay play, VillageSave from, Func<VillagePlay, Passing>[] deeds, List<Moment> whole, int seeds)
    {
        // How things stood on the way is only known of a night that was cut, so all others are held against this one.
        List<Moment> noted = Live(play, from, deeds, _ => Hour, _ => false);
        for (int seed = 0; seed < seeds; seed++)
        {
            Random dice = new(seed);
            // From a few seconds to a few hours at a time.
            double most = Hour * Math.Pow(10, 1 - dice.NextDouble() * 2.5);
            Same($"seed {seed}", noted, Live(play, from, deeds, _ => dice.NextDouble() * most, _ => seed % 3 != 0 && dice.Next(6) == 0));
        }
        Same("by the half hour, against one go", whole, [.. noted.Where((moment, i) => moment.Stood.Length == 0 || i == noted.Count - 1)]);
        return noted.Count(moment => moment.Stood.Length > 0);
    }

    /// <summary>The people were written down at five to two, and everything else five minutes later.</summary>
    [Fact]
    public void Parts_of_a_save_written_down_at_different_moments_give_the_same_night() => VillagePlay.Run(homely: true, play =>
    {
        VillageSave evening = Evening(play);
        List<Moment> noted = Live(play, evening, ANight, _ => Hour, _ => false);
        PeopleSave? people = null;
        List<Moment> parted = Live(play, evening, ANight, now => now < 25.9 * Hour ? 25.9 * Hour - now : now < 26 * Hour ? 26 * Hour - now : Hour, now =>
        {
            if (Math.Abs(now - 25.9 * Hour) < 1) people = play.Village.Save().People;
            return people is not null && Math.Abs(now - 26 * Hour) < 1;
        }, save => save with { People = people! });
        Assert.NotNull(people);
        Same("in parts", noted, parted);
    }, hour: 21);

    /// <summary>
    /// A bite stops festering between the two parts of a save, and from then on the wound heals. How fast is the hours' to
    /// say, and the wound is among the people, so neither part alone knows what the seconds between them were worth.
    /// </summary>
    [Theory]
    [InlineData(-1, 1)]
    [InlineData(1, -1)]
    [InlineData(-600, 900)]
    [InlineData(900, -600)]
    public void A_wound_heals_the_same_when_a_poison_ends_between_two_parts_of_a_save(double people, double hours) => VillagePlay.Run(homely: true, play =>
    {
        play.Go(VillageMap.Stall);
        play.Village.Harm.Hurt(play.Village.Player, new Blow(60, "teeth", play.Village.Of("wolf-1")));
        double ends = play.Village.Hours.PoisonedUntil!.Value;
        play.Village.Hours.Rest(8, 0);
        VillageSave evening = play.Village.Save();
        Assert.Equal(Passing.Over, play.Village.Hours.GoOn());
        double morning = play.Village.HealthOf(play.Village.Player);
        Assert.InRange(morning, .5, .99);

        play.Load(new(At(people).People, At(hours).Hours, 0, []));
        Assert.Equal(ends + Math.Max(people, hours), play.Village.Hours.Now, 6);
        Assert.Equal(Passing.Over, play.Village.Hours.GoOn());
        Assert.Equal(morning, play.Village.HealthOf(play.Village.Player), 9);

        VillageSave At(double seconds)
        {
            play.Load(evening);
            Assert.Equal(Passing.GoesOn, play.Village.Hours.GoOn(ends + seconds - play.Village.Hours.Now));
            return play.Village.Save();
        }
    }, hour: 22);

    /// <summary>The evening before: the player bitten and nearly starved, two villagers down, the guard hurt, and a deer dead.</summary>
    private static VillageSave Evening(VillagePlay play)
    {
        Crossroads.Village.Village village = play.Village;
        play.Go(Camp);
        village.Harm.Hurt(village.Player, new Blow(3, "teeth", village.Of("wolf-1")));
        village.Harm.Hurt(village.Guard, new Blow(12, "a fall"));
        village.Harm.Hurt(village.Of("folk-1"), Blow.Everything("a fall"));
        village.Harm.Hurt(village.Of("folk-2"), Blow.Everything("a fall"));
        village.Harm.Heal(village.Of("folk-1"), 11, "a drink");
        village.Harm.Heal(village.Of("folk-2"), 7.3, "a drink");
        village.Take(village.Keeper, "apple", 1);
        play.Step();
        VillageSave save = village.Save();
        return save with { Hours = save.Hours with { Fed = new Level(.15, village.Hours.Now) } };
    }

    /// <summary>What happened at a moment, or how things stood at one.</summary>
    private sealed record Moment(double At, string Told, params (string Of, double Is)[] Stood);

    /// <summary>
    /// Does one thing after another from there, and goes back to it whenever something breaks it. The wolf that comes is
    /// killed. How things stand is noted at every half hour, except in one go, and at the end.
    /// </summary>
    private static List<Moment> Live(VillagePlay play, VillageSave from, Func<VillagePlay, Passing>[] deeds, Func<double, double> piece, Func<double, bool> saves, Func<VillageSave, VillageSave>? parted = null)
    {
        play.Load(from);
        play.Feet = play.Village.Roster.StandingOf(play.Village.Player).Feet;
        List<Moment> moments = [];
        long told = from.Happened;
        double mark = play.Village.Hours.Now;
        int done = 0;
        Passing came = Passing.Over;
        while (came != Passing.Over || done < deeds.Length)
        {
            if (came == Passing.Over) came = deeds[done++](play);
            Hours hours = play.Village.Hours;
            if (came == Passing.Stopped)
            {
                if (hours.Clock.StoppedBy?.By == "wolf") play.Village.Harm.Hurt(play.Village.Of("wolf-1"), Blow.Everything("sword", play.Village.Player));
                came = Passing.GoesOn;
            }
            if (saves(hours.Now))
            {
                VillageSave save = play.Village.Save();
                play.Load(parted?.Invoke(save) ?? save);
                hours = play.Village.Hours;
            }
            double asked = piece(hours.Now);
            // The marks fall on the same moments in every run but the one in one go.
            if (!double.IsInfinity(asked))
            {
                while (mark <= hours.Now + 1e-6) mark += Mark;
                asked = Math.Min(asked, mark - hours.Now);
            }
            came = hours.GoOn(asked);
            Assert.NotEqual(Passing.Held, came);
            Note();
            if (Math.Abs(hours.Now - mark) < 1e-6 && came == Passing.GoesOn) moments.Add(Stands(play));
        }
        moments.Add(Stands(play));
        return moments;

        void Note()
        {
            foreach (Happening one in play.Village.Happenings.Where(one => one.Number > told)) moments.Add(new Moment(one.At, one.Said));
            told = play.Village.Happenings[^1].Number;
        }
    }

    /// <summary>Every amount there is, at this moment.</summary>
    private static Moment Stands(VillagePlay play)
    {
        Crossroads.Village.Village village = play.Village;
        Hours hours = village.Hours;
        return new Moment(hours.Now, "how things stand",
        [
            ("ground", hours.Ground.At(hours.Now)), ("wet", hours.Wet.At(hours.Now)), ("chill", hours.Chill), ("cold", hours.Cold ? 1 : 0), ("fed", hours.Fed.At(hours.Now)), ("starving", hours.Hungry ? 1 : 0),
            ("poisoned until", hours.PoisonedUntil ?? 0), ("player's health", village.HealthOf(village.Player)),
            ("road", hours.Dealings.Road?.At(hours.Now) ?? 0), ("room", hours.Dealings.RoomUntil ?? 0), ("errand", hours.Dealings.ErrandUntil ?? 0),
            ("good nights", hours.Dealings.Nights), ("lessons", hours.Dealings.Lessons), ("journeys", hours.Dealings.Journeys),
            ("coins", Count(village.Player, "coin")), ("apples", Count(village.Player, "apple")), ("the stall's apples", Count(village.Keeper, "apple")),
            .. People.Select(who => ($"{who}'s health", village.HealthOf(village.Of(who)))), .. People.Select(who => ($"{who}'s fate", (double)village.Ledger.FateOf(village.Of(who)))),
        ]);

        double Count(ActorId who, string item) => village.PackOf(who).Stacks.Where(stack => stack.Item == item).Sum(stack => (double)stack.Quantity);
    }

    /// <summary>Goes through two of them side by side and names the first moment that differs, and in what.</summary>
    private static void Same(string how, List<Moment> right, List<Moment> cut)
    {
        for (int i = 0; i < Math.Max(right.Count, cut.Count); i++)
        {
            Moment? one = right.ElementAtOrDefault(i), other = cut.ElementAtOrDefault(i);
            bool same = one is not null && other is not null && one.Told == other.Told && Math.Abs(one.At - other.At) < 1e-3;
            string[] off = !same ? [] : [.. one!.Stood.Zip(other!.Stood).Where(pair => !(Math.Abs(pair.First.Is - pair.Second.Is) < 1e-6)).Select(pair => $"{pair.First.Of} is {pair.Second.Is:R} and should be {pair.First.Is:R}")];
            double first = Math.Min(one?.At ?? double.MaxValue, other?.At ?? double.MaxValue);
            Assert.True(same && off.Length == 0, string.Create(CultureInfo.InvariantCulture,
                $"{how}: the first moment that differs is {VillageFacts.TimeOf(first)} ({first:0.###}): {(same ? string.Join(", ", off) : $"{Words(other)}, and it should be {Words(one)}")}."));
        }

        static string Words(Moment? moment) => moment is null ? "nothing more" : $"'{moment.Told}' at {VillageFacts.TimeOf(moment.At)}";
    }
}
