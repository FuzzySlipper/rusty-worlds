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
    /// While something happens, both clocks read the moment at which it happens: in play, while time passes at once, and while
    /// whatever was saved apart catches up. So no deadline and no cooldown that begins there goes by how the time was cut.
    /// </summary>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void While_something_happens_both_clocks_read_its_moment(bool asleep, bool loaded, bool cut)
    {
        const double pace = .5, before = 100;
        List<(string What, double At, double Now, double Played)> read = [];
        double? visitor = 23.5;
        Clock clock = null!;
        clock = new Clock(new Quiet(),
        [
            new Due("visitor", () => visitor, at =>
            {
                visitor = null;
                Note("visitor", at);
            }),
            new Every("hour", 1, at => Note("hour", at)),
            new Turns("rain", time => time < 24.25 ? 24.25 : null),
            new Steady("wounds", _ => { }) { From = loaded ? 24.5 : double.NaN },
            new LooksAgain("errand", at =>
            {
                Note("look", at);
                return false;
            }),
            new AtTheEnd("morning", sleep => Note("morning", sleep.Began + sleep.Length!.Value)),
        ], new ClockState(22, before)) { Pace = pace };
        double began = clock.Now, last = began;
        Assert.Equal(loaded ? 24.5 : 22, began);
        if (asleep) clock.Begin("sleep", 4);
        // Four hours of it, which are eight seconds of play.
        foreach (double part in cut ? (double[])[3, .25, 4.75] : [8])
        {
            if (asleep) clock.Pass(part * pace);
            else clock.Step(part);
            Assert.True(clock.Now >= last, "Between two calls the time went back.");
            last = clock.Now;
        }

        Assert.Equal((began + 4, asleep ? before : before + 8), (clock.Now, clock.Played));
        Assert.Contains(read, one => one is { What: "visitor", At: 23.5 });
        Assert.Contains(read, one => one is { What: "look", At: 24.25 });
        Assert.Equal(loaded ? 6 : 4, read.Count(one => one.What == "hour"));
        Assert.Equal(asleep ? 1 : 0, read.Count(one => one.What == "morning"));
        Assert.All(read, one => Assert.Equal((one.At, asleep ? before : before + Math.Max(0, one.At - began) / pace), (one.Now, one.Played)));

        void Note(string what, double at) => read.Add((what, at, clock.Now, clock.Played));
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
