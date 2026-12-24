using RustyWorlds.Time;

namespace RustyWorlds.Tests.Time;

/// <summary>One night, from ten in the evening until six: how time passes, stops, goes on and is cut into pieces.</summary>
public sealed class NightTests
{
    private const double Night = 8;

    [Fact]
    public void A_night_stops_when_someone_comes_and_the_rest_of_it_follows()
    {
        Camp camp = new() { PoisonUntil = 25, VisitorAt = 27 };
        Passage sleep = camp.Clock.Begin("sleep", Night);
        Assert.Equal(Passing.Stopped, camp.Clock.Pass());

        // Three in the morning: healing began at one, when the poison ended, and it has rained for an hour.
        Assert.Equal((27.0, 5.0, 3.0), (camp.Clock.Now, sleep.Passed, sleep.Left));
        Assert.Equal(new Interruption("visitor", "Someone comes."), camp.Clock.StoppedBy);
        Assert.Equal(8, camp.Wounds.At(27), 12);
        Assert.Equal(.2, camp.Wet.At(27), 12);
        Assert.Equal(["23: an hour strikes", "24: an hour strikes", "25: the poison ends", "25: an hour strikes", "26: an hour strikes", "27: someone comes", "27: an hour strikes"], camp.Told);
        Assert.Equal(0, camp.Mornings);

        // A quarter of an hour of play, and back to sleep: there were three hours left, and there still are.
        Assert.True(camp.Clock.Step(.25));
        Assert.Equal((5.0, 3.0), (sleep.Passed, sleep.Left));
        Assert.Equal(Passing.Over, camp.Clock.Pass());
        Assert.Equal((30.25, 8.0, 0.0), (camp.Clock.Now, sleep.Passed, sleep.Left));
        Assert.Equal(4.75, camp.Wounds.At(30.25), 12);
        Assert.Equal(.4 - .225, camp.Wet.At(30.25), 12);
        Assert.Equal(1, camp.Mornings);
        Assert.Null(camp.Clock.Passage);
    }

    [Fact]
    public void A_night_that_is_given_up_ends_there_and_what_was_to_come_is_still_to_come()
    {
        Camp camp = new() { VisitorAt = 27 };
        Passage sleep = camp.Clock.Begin("sleep", Night);
        camp.Clock.Pass();
        sleep.GiveUp();
        Assert.Equal((true, 5.0, 0), (sleep.GivenUp, sleep.Passed, camp.Mornings));
        Assert.Equal("27: sleep ends after 5", camp.Told[^1]);
        Assert.Null(camp.Clock.Passage);
        Assert.Equal(.2, camp.Wet.At(27), 12);
        camp.Clock.Step(1);
        Assert.Equal(.4, camp.Wet.At(28), 12);
    }

    /// <summary>Whatever pieces the night is cut into, and however often it is saved, it is the same night to the last digit.</summary>
    [Fact]
    public void However_the_night_is_cut_it_ends_in_the_same_world()
    {
        (string World, string[] Told) whole = Sleep(_ => double.PositiveInfinity, saves: false);
        Same("by the hour", Sleep(_ => 1, saves: false));
        Same("by the minute", Sleep(_ => 1 / 60.0, saves: false));
        for (int seed = 0; seed < 40; seed++)
        {
            Random dice = new(seed);
            // Now long pieces and now short ones, so that some lie between two moments and some take in several.
            double most = Math.Pow(10, dice.NextDouble() * -3) * 3;
            Same($"seed {seed}", Sleep(_ => dice.NextDouble() * most, saves: seed % 2 == 1));
        }

        void Same(string how, (string World, string[] Told) cut)
        {
            for (int i = 0; i < Math.Max(whole.Told.Length, cut.Told.Length); i++)
                Assert.True(whole.Told.ElementAtOrDefault(i) == cut.Told.ElementAtOrDefault(i), $"{how}: in one go '{whole.Told.ElementAtOrDefault(i)}', cut '{cut.Told.ElementAtOrDefault(i)}'.");
            Assert.True(whole.World == cut.World, $"{how}:\n{whole.World}\n{cut.World}");
        }

        static (string, string[]) Sleep(Func<int, double> piece, bool saves)
        {
            Camp camp = new() { PoisonUntil = 25.3, VisitorAt = 27.1 };
            camp.Clock.Begin("sleep", 14);
            for (int i = 0; camp.Clock.Passage is not null; i++)
            {
                camp.Clock.Pass(piece(i));
                if (saves && i % 7 == 0) camp = camp.SaveAndLoad();
            }
            return (camp.World(), [.. camp.Told]);
        }
    }

    [Fact]
    public void An_hour_that_passes_inside_the_night_is_added_to_it_and_everyone_is_told_of_it_once()
    {
        Camp camp = new() { VisitorAt = 25 };
        Passage? story = null;
        camp.OnVisit = _ =>
        {
            story = camp.Clock.Begin("story", 1);
            Assert.Throws<InvalidOperationException>(() => camp.Clock.Pass());
            // It passes when everything at this moment has happened.
            Assert.Equal(25, camp.Clock.Now);
            // Until then, whoever asks for the player finds them asleep.
            Assert.False(camp.Clock.Interrupt("quest", "It is time."));
        };
        List<string> stops = [];
        camp.MayStop = (_, passage) =>
        {
            stops.Add(passage.Doing);
            return false;
        };
        Passage sleep = camp.Clock.Begin("sleep", Night);
        Assert.Equal(Passing.Over, camp.Clock.Pass());
        Assert.Equal((31.0, 8.0, 1.0), (camp.Clock.Now, sleep.Passed, story!.Passed));
        Assert.Same(sleep, story.Within);
        // The visitor, the quest, and an empty stomach just as they wake.
        Assert.Equal(["sleep", "sleep", "sleep"], stops);
        // Asleep one uses up half as much as in a story.
        Assert.Equal(5 - 8 * .5 - 1, camp.Food.At(31), 12);
        Assert.Equal(["25: someone comes", "25: an hour strikes", "26: an hour strikes", "26: story ends after 1"], camp.Told.Skip(2).Take(4));
        Assert.Equal("31: sleep ends after 8", camp.Told[^1]);
        Assert.Equal(9, camp.Told.Count(line => line.EndsWith("strikes", StringComparison.Ordinal)));
    }

    [Fact]
    public void What_waits_for_more_than_time_is_asked_when_something_happened_and_not_where_time_was_cut()
    {
        List<double> asked = [];
        Camp camp = new() { PoisonUntil = 22.5, Looks = Ask };
        camp.Clock.Begin("sleep", 1.25);
        while (camp.Clock.Pass(.01) == Passing.GoesOn) { }
        Assert.Equal([22.5, 23, 23.25], asked);
        camp.Clock.Look();
        Assert.Equal([22.5, 23, 23.25, 23.25], asked);

        bool Ask(double at)
        {
            asked.Add(at);
            return false;
        }
    }

    [Fact]
    public void Nothing_passes_while_the_world_is_held()
    {
        Camp camp = new();
        camp.Clock.Begin("journey", 2);
        camp.Clock.Pass(.5);
        camp.HeldBy = "a menu";
        Assert.Equal(Passing.Held, camp.Clock.Pass(.5));
        Assert.False(camp.Clock.Step(1));
        Assert.Equal((22.5, 0.0), (camp.Clock.Now, camp.Clock.Played));
        camp.HeldBy = null;
        Assert.Equal(Passing.Over, camp.Clock.Pass());
        Assert.True(camp.Clock.Step(1));
        // Only play is play time.
        Assert.Equal((25.0, 1.0), (camp.Clock.Now, camp.Clock.Played));
    }

    /// <summary>The wounds were written down at a quarter past two, and everything else at half past.</summary>
    [Fact]
    public void Parts_saved_at_different_moments_meet_at_the_latest_of_them()
    {
        Camp whole = Asleep(), parted = Asleep();
        whole.Clock.Pass();
        parted.Clock.Pass(4.25);
        (Level, double) wounds = (parted.Wounds, parted.Clock.Now);
        parted.Clock.Pass(.25);
        parted = parted.SaveAndLoad(wounds);
        Assert.Equal(26.5, parted.Clock.Now);
        Assert.Equal(Passing.Over, parted.Clock.Pass());
        Assert.Equal(whole.World(), parted.World());
        Assert.Equal(whole.Told, parted.Told);

        static Camp Asleep()
        {
            Camp camp = new() { PoisonUntil = 25 };
            camp.Clock.Begin("sleep", Night);
            return camp;
        }
    }

    /// <summary>
    /// The other way round: the clock was saved just before one o'clock, and the wounds just after it. What happens at one is
    /// told at one all the same, and whatever it begins or makes due counts from then. Whoever asks between two calls never
    /// sees the time go back.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_a_part_saved_later_has_gone_past_still_happens_at_its_own_moment(bool savedAgain)
    {
        Camp whole = Asleep(), parted = Asleep(), later = Asleep();
        whole.Clock.Pass();
        parted.Clock.Pass(2.999);
        later.Clock.Pass(3.001);
        parted = parted.SaveAndLoad((later.Wounds, later.Clock.Now));
        // Saved again before any time has passed, each part still says how far it had got itself.
        if (savedAgain) parted = parted.SaveAndLoad();
        Assert.Equal(25.001, parted.Clock.Now, 9);
        List<double> poisoned = [];
        parted.OnVisit = at =>
        {
            poisoned.Add(parted.Clock.Now);
            parted.HeldBy = "a talk";
        };
        parted.VisitorAt = 25;
        Assert.Equal(Passing.Stopped, parted.Clock.Pass());
        Assert.Equal([25.0], poisoned);
        Assert.Equal(25.001, parted.Clock.Now, 9);
        parted.HeldBy = null;
        Assert.Equal(Passing.Over, parted.Clock.Pass());
        Assert.Equal(whole.World(), parted.World());
        Assert.Equal(whole.Told, parted.Told.Where(told => told != "25: someone comes"));

        static Camp Asleep()
        {
            Camp camp = new() { PoisonUntil = 25 };
            camp.Clock.Begin("sleep", Night);
            return camp;
        }
    }

    /// <summary>The clock was saved while you slept, and the wounds a little later, when you were already awake.</summary>
    [Fact]
    public void A_sleep_that_ended_between_two_parts_of_a_save_is_over()
    {
        Camp camp = new(), later = new();
        camp.Clock.Begin("sleep", 4.4);
        camp.Clock.Pass(4.25);
        later.Clock.Begin("rest", 4.5);
        later.Clock.Pass();
        camp = camp.SaveAndLoad((later.Wounds, later.Clock.Now));
        Assert.Equal(26.5, camp.Clock.Now);
        Assert.Equal(Passing.Over, camp.Clock.Pass(.01));
        Assert.Equal((26.5, 1), (camp.Clock.Now, camp.Mornings));
        Assert.Equal(5.5, camp.Wounds.At(26.5), 12);
        Assert.Equal(.1, camp.Wet.At(26.5), 12);
    }

    [Fact]
    public void An_ordinary_step_in_which_nothing_is_due_uses_no_new_memory()
    {
        Camp camp = new() { PoisonUntil = 25 };
        camp.Clock.Pace = 1 / 3600.0;
        for (int i = 0; i < 100; i++) camp.Clock.Step(1 / 60.0);
        // .NET's own count can be out by a block that nobody used, so the least of a few tries is what counts.
        long least = Enumerable.Range(0, 5).Min(_ =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) camp.Clock.Step(1 / 60.0);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
        Assert.Equal(0, least);
    }

    [Fact]
    public void Something_that_stays_due_is_named_and_does_not_hang_the_game()
    {
        Clock clock = new(new Quiet(), [new Due("rent", () => 1, _ => { })], 0);
        Assert.Contains("'rent'", Assert.Throws<InvalidOperationException>(() => clock.Step(2)).Message);
    }

    /// <summary>A river steps by the hour, whenever someone looks.</summary>
    [Fact]
    public void Work_done_later_comes_out_the_same_however_often_someone_looks()
    {
        List<double> once = [], often = [];
        Assert.True(new Backlog(1, 22.5, once.Add).CatchUp(30.2));
        Backlog river = new(1, 22.5, often.Add);
        for (double now = 22.5; now < 30.2; now += .37) river.CatchUp(now, most: 1);
        Assert.True(river.CatchUp(30.2));
        Assert.Equal([23, 24, 25, 26, 27, 28, 29, 30], once);
        Assert.Equal(once, often);
        Assert.Equal(30, river.Reached);
    }

    private sealed class Quiet : ITimeRules;
}
