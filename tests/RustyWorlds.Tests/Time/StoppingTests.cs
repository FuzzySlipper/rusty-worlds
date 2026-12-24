using RustyWorlds.Time;

namespace RustyWorlds.Tests.Time;

/// <summary>What becomes of a night that is stopped, held, left waiting or followed by something else.</summary>
public sealed class StoppingTests
{
    private const double Night = 8;

    /// <summary>However long you are up, the hours you had left are still to be slept.</summary>
    [Theory]
    [InlineData(.25)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(30)]
    public void The_hours_left_stay_left_however_long_the_player_is_up(double up)
    {
        foreach (double piece in Pieces)
        {
            Camp camp = Woken(out Passage sleep);
            camp.Clock.Step(up);
            Assert.Equal((5.0, 3.0), (sleep.Passed, sleep.Left));
            // Saved while they are up, and taken up again after loading.
            camp = camp.SaveAndLoad();
            sleep = camp.Clock.Passage!;
            Assert.Equal(Passing.Over, Sleep(camp, piece));
            Assert.Equal(27 + up + 3, camp.Clock.Now, 9);
            Assert.Equal((Night, 1), (Math.Round(sleep.Passed, 9), camp.Mornings));
        }
    }

    /// <summary>A story of two hours that begins an hour before you would wake.</summary>
    [Fact]
    public void An_hour_inside_the_night_may_last_beyond_the_end_it_had()
    {
        foreach (double piece in Pieces)
        {
            Camp camp = new() { VisitorAt = 29, MayStop = (_, _) => false };
            camp.OnVisit = _ => camp.Clock.Begin("story", 2);
            Passage sleep = camp.Clock.Begin("sleep", Night);
            Assert.Equal(Passing.Over, Sleep(camp, piece));
            Assert.Equal((32.0, Night), (Math.Round(camp.Clock.Now, 9), Math.Round(sleep.Passed, 9)));
        }
    }

    [Fact]
    public void What_is_begun_after_a_stop_ends_by_itself_and_leaves_the_stopped_one_waiting()
    {
        foreach (double piece in Pieces)
        {
            Camp camp = Woken(out Passage sleep);
            camp.Clock.Step(2);
            Passage march = camp.Clock.Begin("march", 4);
            Assert.Null(march.Within);
            // The march is saved with the sleep that waits below it.
            camp.Clock.Pass(1);
            camp = camp.SaveAndLoad();
            Assert.Equal(Passing.Over, Sleep(camp, piece));
            Assert.Equal(33, camp.Clock.Now, 9);
            Assert.Equal(("sleep", 3.0, 0), (camp.Clock.Passage!.Doing, camp.Clock.Passage.Left, camp.Mornings));
            Assert.Equal("33: march ends after 4", camp.Told[^1]);

            // Only when it is taken up does it go on, and then with all that was left.
            Assert.Equal(Passing.Over, Sleep(camp, piece));
            Assert.Equal((36.0, 1), (Math.Round(camp.Clock.Now, 9), camp.Mornings));
            Assert.Null(camp.Clock.Passage);
        }
    }

    /// <summary>The camp follows from arriving, so it is time of the same journey, but not of the sleep that waits below.</summary>
    [Fact]
    public void What_begins_at_the_end_of_another_follows_it_by_itself()
    {
        foreach (double piece in Pieces)
        {
            Camp camp = Woken(out Passage sleep);
            Passage? rest = null;
            camp.OnEnd = passage => rest = passage.Doing == "march" ? camp.Clock.Begin("camp", 1) : rest;
            camp.Clock.Begin("march", 2);
            Assert.Equal(Passing.Over, Sleep(camp, piece));
            Assert.Equal((30.0, 1.0), (Math.Round(camp.Clock.Now, 9), Math.Round(rest!.Passed, 9)));
            Assert.Null(rest.Within);
            Assert.Same(sleep, camp.Clock.Passage);
        }
    }

    [Fact]
    public void A_night_that_waits_can_be_given_up_while_something_else_passes()
    {
        foreach (double piece in Pieces)
        {
            Camp camp = Woken(out Passage sleep);
            camp.VisitorAt = 28;
            camp.MayStop = (_, _) => false;
            camp.OnVisit = _ => sleep.GiveUp();
            Passage march = camp.Clock.Begin("march", 4);
            Assert.Equal(Passing.Over, Sleep(camp, piece));
            Assert.Null(camp.Clock.Passage);
            Assert.Equal((true, 5.0, false, 4.0), (sleep.GivenUp, sleep.Passed, march.GivenUp, Math.Round(march.Passed, 9)));
            Assert.Contains("28: sleep ends after 5", camp.Told);
            Assert.Equal("31: march ends after 4", camp.Told[^1]);
        }
    }

    /// <summary>Arriving is what happens at the end of a journey, and the invitation waits for being there.</summary>
    [Fact]
    public void Whatever_waits_for_more_than_time_can_be_asked_once_the_end_has_happened()
    {
        foreach (double piece in Pieces)
        {
            bool there = false;
            List<double> invited = [];
            Camp camp = new() { MayStop = (_, _) => false };
            camp.Looks = at =>
            {
                if (!there || invited.Count > 0) return false;
                invited.Add(at);
                camp.Clock.Begin("feast", 1);
                return true;
            };
            camp.OnEnd = passage =>
            {
                if (passage.Doing != "march") return;
                there = true;
                camp.Clock.Look();
                // Not before everything that belongs to the end is done.
                Assert.Empty(invited);
            };
            camp.Clock.Begin("march", 5);
            Assert.Equal(Passing.Over, Sleep(camp, piece));
            Assert.Equal([27.0], invited.Select(at => Math.Round(at, 9)));
            Assert.Equal("28: feast ends after 1", camp.Told[^1]);
        }
    }

    [Fact]
    public void What_holds_the_world_from_a_moment_on_holds_it_at_that_moment()
    {
        foreach (double piece in Pieces)
        {
            Camp camp = new() { VisitorAt = 27, MayStop = (_, _) => false };
            camp.OnVisit = _ => camp.HeldBy = "a talk";
            Passage sleep = camp.Clock.Begin("sleep", Night);
            Assert.Equal(Passing.Held, Sleep(camp, piece));
            // The player sees the world now, so whatever is to be seen has been seen to.
            Assert.Equal((27.0, 1, 5.0), (camp.Clock.Now, camp.Stops, sleep.Passed));
            Assert.Equal(Passing.Held, camp.Clock.Pass(piece));
            Assert.Equal((27.0, 1), (camp.Clock.Now, camp.Stops));
            camp.HeldBy = null;
            Assert.Equal(Passing.Over, Sleep(camp, piece));
            Assert.Equal((30.0, 2), (Math.Round(camp.Clock.Now, 9), camp.Stops));
        }
    }

    /// <summary>In play too: the talk opens in the middle of a step, and what is begun then begins at that moment.</summary>
    [Fact]
    public void A_step_of_play_ends_at_a_moment_that_holds_the_world_or_takes_time_at_once()
    {
        Camp camp = new() { VisitorAt = 23.5 };
        camp.OnVisit = _ => camp.HeldBy = "a talk";
        camp.Clock.Pace = .5;
        Assert.True(camp.Clock.Step(8));
        Assert.Equal((23.5, 3.0), (camp.Clock.Now, camp.Clock.Played));
        Assert.False(camp.Clock.Step(8));
        (camp.HeldBy, camp.VisitorAt) = (null, 24.5);
        camp.OnVisit = _ => camp.Clock.Begin("lesson", 2);
        Assert.True(camp.Clock.Step(8));
        Assert.Equal((24.5, 5.0), (camp.Clock.Now, camp.Clock.Played));
        Assert.Equal(Passing.Over, camp.Clock.Pass());
        Assert.Equal((26.5, 5.0), (camp.Clock.Now, camp.Clock.Played));
    }

    /// <summary>
    /// Whatever happens in the middle of a step reads the seconds played up to then, as it reads the time. So a cooldown that
    /// is asked about or begun there doesn't depend on how long a step is.
    /// </summary>
    [Theory]
    [InlineData(8.0)]
    [InlineData(3.0, 1.0, 4.0)]
    [InlineData(1.0, 1.5, 1.0, 4.5)]
    public void What_happens_in_a_step_of_play_reads_the_seconds_played_so_far(params double[] steps)
    {
        List<(string What, double Now, double Played)> read = [];
        Camp camp = new() { VisitorAt = 23.5 };
        camp.OnVisit = _ => Note("a visitor");
        camp.Looks = _ =>
        {
            Note("a look");
            return false;
        };
        camp.Clock.Pace = .5;
        foreach (double seconds in steps) camp.Clock.Step(seconds);
        Assert.Equal([("a look", 23, 2), ("a visitor", 23.5, 3), ("a look", 23.5, 3), ("a look", 24, 4)], read.Where(one => one.Now <= 24));
        Assert.Equal(steps.Sum(), camp.Clock.Played);

        void Note(string what) => read.Add((what, camp.Clock.Now, camp.Clock.Played));
    }

    /// <summary>It is told of a stretch wherever time was cut, so whatever it said would happen at another time each night.</summary>
    [Fact]
    public void Something_steady_can_not_stop_begin_or_end_anything()
    {
        Refused(clock => clock.Interrupt("cold", "You wake cold."));
        Refused(clock => clock.Begin("story", 1));
        Refused(clock => clock.Look());
        Refused(clock => clock.Passage!.Finish());
        Refused(clock => clock.Passage!.GiveUp());

        static void Refused(Action<Clock> says)
        {
            Clock clock = null!;
            clock = new Clock(new Quiet(), [new Steady("chill", _ => says(clock))], 0);
            clock.Begin("sleep", 8);
            Assert.Contains("'chill'", Assert.Throws<InvalidOperationException>(() => clock.Pass()).Message);
        }
    }

    /// <summary>
    /// Healing by the whole hour of rest: the time rested is itself something that grows, and each whole hour of it is due. So
    /// two minutes across the hour don't pay for one, and a broken rest loses nothing.
    /// </summary>
    [Fact]
    public void What_is_earned_by_the_hour_is_counted_by_how_long_it_was_done()
    {
        foreach (double piece in Pieces)
        {
            Clock clock = null!;
            Level rested = new(0, 22.4, Most: 1000);
            List<double> healed = [];
            clock = new Clock(new Quiet(),
            [
                new Steady("rested", stretch => rested = rested.Pass(stretch, Rate())),
                new Due("a whole hour of rest", () => rested.Reaches(healed.Count + 1, clock.Now, Rate()), at => healed.Add(Math.Round(at, 9))),
            ], 22.4);
            Rest(3.5);
            clock.Step(2);
            Rest(1);
            Assert.Equal([23.4, 24.4, 25.4, 28.4], healed);

            double Rate() => clock.Doing == "rest" ? 1 : 0;
            void Rest(double hours)
            {
                clock.Begin("rest", hours);
                while (clock.Pass(piece) == Passing.GoesOn) { }
            }
        }
    }

    private static readonly double[] Pieces = [double.PositiveInfinity, 1, .3, .07];

    /// <summary>Asleep since ten, and woken at three with three hours left.</summary>
    private static Camp Woken(out Passage sleep)
    {
        Camp camp = new() { VisitorAt = 27 };
        sleep = camp.Clock.Begin("sleep", Night);
        Assert.Equal(Passing.Stopped, camp.Clock.Pass());
        camp.MayStop = (_, _) => false;
        return camp;
    }

    private static Passing Sleep(Camp camp, double piece)
    {
        Passing passing;
        do passing = camp.Clock.Pass(piece);
        while (passing == Passing.GoesOn);
        return passing;
    }

    private sealed class Quiet : ITimeRules;
}
