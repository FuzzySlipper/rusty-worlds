using System.Globalization;
using System.Numerics;
using Crossroads.Village;
using RustyWorlds.Actors;
using RustyWorlds.Time;

namespace Crossroads.Tests.Village;

/// <summary>
/// It must not matter how time is cut up. One night with everything the village has in it is slept in one go, and then cut at
/// random moments, saved and loaded on the way. When a night comes out otherwise, the first moment that differs is named.
/// </summary>
public sealed class CutTests
{
    private const double Hour = Hours.Hour, Night = 12, Mark = Hour / 2;

    // Close to the gateway, so that both the village and the moor are around.
    private static readonly Vector3 Camp = new(-13, 0, -6);
    private static readonly string[] People = ["guard", "keeper", "folk-1", "folk-2", "folk-3", "folk-4", "wolf-1", "wolf-2"];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void However_a_night_is_cut_and_saved_it_is_the_same_night(bool homely) => VillagePlay.Run(homely, play =>
    {
        VillageSave evening = Evening(play);
        List<Moment> whole = Sleep(play, evening, _ => double.PositiveInfinity, _ => false);
        // Everything that can happen in a night has happened in this one.
        string all = string.Join('\n', whole.Select(moment => moment.Told));
        foreach (string part in (string[])["begins to rain", "rain stops", "stopped festering", "starving", "wet and cold", "comes upon your camp", "slept for 12 hours", .. homely ? (string[])["folk-1 gets up", "folk-2 gets up"] : []])
            Assert.Contains(part, all);

        // How things stood on the way is only known of a night that was cut, so all others are held against this one.
        List<Moment> noted = Sleep(play, evening, _ => Hour, _ => false);
        Assert.Equal(24, noted.Count(moment => moment.Stood.Length > 0));
        for (int seed = 0; seed < 12; seed++)
        {
            Random dice = new(seed);
            // From a few seconds to a few hours at a time.
            double most = Hour * Math.Pow(10, 1 - dice.NextDouble() * 2.5);
            Same($"seed {seed}", noted, Sleep(play, evening, _ => dice.NextDouble() * most, _ => seed % 3 != 0 && dice.Next(6) == 0));
        }
        Same("by the half hour, against one go", whole, [.. noted.Where((moment, i) => moment.Stood.Length == 0 || i == noted.Count - 1)]);
    }, hour: 21);

    /// <summary>The people were written down at five to two, and everything else five minutes later.</summary>
    [Fact]
    public void Parts_of_a_save_written_down_at_different_moments_give_the_same_night() => VillagePlay.Run(homely: true, play =>
    {
        VillageSave evening = Evening(play);
        List<Moment> noted = Sleep(play, evening, _ => Hour, _ => false);
        PeopleSave? people = null;
        List<Moment> parted = Sleep(play, evening, now => now < 25.9 * Hour ? 25.9 * Hour - now : now < 26 * Hour ? 26 * Hour - now : Hour, now =>
        {
            if (Math.Abs(now - 25.9 * Hour) < 1) people = play.Village.Save().People;
            return people is not null && Math.Abs(now - 26 * Hour) < 1;
        }, save => save with { People = people! });
        Assert.NotNull(people);
        Same("in parts", noted, parted);
    }, hour: 21);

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
    /// Sleeps twelve hours from there, and goes back to sleep whenever something breaks it. The wolf that comes is killed. How
    /// things stand is noted at every half hour, except in one go, and at the end.
    /// </summary>
    private static List<Moment> Sleep(VillagePlay play, VillageSave evening, Func<double, double> piece, Func<double, bool> saves, Func<VillageSave, VillageSave>? parted = null)
    {
        play.Load(evening);
        List<Moment> moments = [];
        long told = evening.Happened;
        double begun = play.Village.Hours.Now, mark = begun;
        Passing came = play.Village.Hours.Rest(Night, 0);
        while (came != Passing.Over)
        {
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
            .. People.Select(who => ($"{who}'s health", village.HealthOf(village.Of(who)))), .. People.Select(who => ($"{who}'s fate", (double)village.Ledger.FateOf(village.Of(who)))),
        ]);
    }

    /// <summary>Goes through two nights side by side and names the first moment that differs, and in what.</summary>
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
