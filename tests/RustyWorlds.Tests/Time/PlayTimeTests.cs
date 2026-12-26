using RustyWorlds.Time;

namespace RustyWorlds.Tests.Time;

/// <summary>Whether the world goes on, in a small game: a swing of 30 steps, a wolf that never stops snapping, a menu, loading ground, a pack and a pause key.</summary>
public sealed class PlayTimeTests
{
    private const double Step = 1.0 / 60;

    private sealed class Game
    {
        internal PlayTime Play { get; } = new();
        internal bool Menu, Loading, Paused, Walking, Pack;
        internal Behind Behind;
        internal double Slowed = 1;
        internal int Swing, Arrow, Steps, Bites;

        internal Game(bool waits)
        {
            Play.Waits = waits;
            Play.Holds("a menu", () => Menu);
            Play.Holds("ground that is loading", () => Loading);
            Play.Holds("the pause key", () => Paused, alsoByHand: false);
            Play.Screen("your pack", () => Pack, () => Behind);
            Play.Takes("walking", () => Walking, canAct: true);
            Play.Takes("your arrow", () => Arrow > 0, canAct: true);
            Play.Takes("your swing", () => Swing > 0);
            Play.Changes("a heavy blow", () => Slowed);
        }

        /// <summary>As many updates of the window as this. Returns how many steps the world went on.</summary>
        internal int Update(int updates)
        {
            int before = Steps;
            for (int i = 0; i < updates && Play.Goes; i++)
            {
                Steps++;
                if (Swing > 0) Swing--;
                if (Arrow > 0) Arrow--;
                if (Steps % 50 == 0) Bites++;
                Play.Passed(Step);
            }
            return Steps - before;
        }
    }

    [Fact]
    public void A_developers_command_finds_the_world_free_and_everything_after_it_finds_it_held()
    {
        Game game = new(waits: true) { Menu = true, Loading = true, Paused = true };
        Assert.Equal(((string?)null, (string?)null), game.Play.Unheld(() => (game.Play.HeldBy, game.Play.HeldFast)));
        Assert.Equal(("a menu", "a menu"), (game.Play.HeldBy, game.Play.HeldFast));
        Assert.Throws<InvalidOperationException>(() => game.Play.Unheld<int>(() => throw new InvalidOperationException()));
        Assert.Equal("a menu", game.Play.HeldBy);
        Assert.Equal(0, game.Update(5));
    }

    [Fact]
    public void A_world_that_runs_goes_on_by_itself_and_one_that_waits_only_for_as_long_as_you_do_something()
    {
        Assert.Equal(100, new Game(waits: false).Update(100));
        Game game = new(waits: true);
        Assert.Equal((0, 0d, null), (game.Update(100), game.Play.Rate, game.Play.HeldBy));
        game.Swing = 30;
        Assert.Equal((true, "your swing", 1d), (game.Play.Goes, game.Play.TakenBy, game.Play.Rate));
        Assert.Equal((30, 0), (game.Update(100), game.Update(100)));
        game.Walking = true;
        Assert.Equal(70, game.Update(70));
        game.Walking = false;
        // The wolf has bitten twice meanwhile, and doesn't keep the world going.
        Assert.Equal((0, 2), (game.Update(100), game.Bites));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Whatever_holds_the_world_holds_it_in_the_middle_of_a_swing_and_says_what_it_is(bool waits)
    {
        Game game = new(waits) { Swing = 30 };
        game.Update(10);
        game.Menu = true;
        Assert.Equal((0, "a menu", 0d, 20), (game.Update(100), game.Play.HeldBy, game.Play.Rate, game.Swing));
        (game.Menu, game.Loading) = (false, true);
        Assert.Equal((0, "ground that is loading"), (game.Update(100), game.Play.HeldBy));
        game.Loading = false;
        Assert.Equal(waits ? 20 : 100, game.Update(100));
    }

    [Fact]
    public void A_second_by_hand_is_sixty_steps_in_one_go_or_one_at_a_time_and_goes_on_past_a_pause()
    {
        Game game = new(waits: true);
        Assert.True(game.Play.LetPass(1));
        Assert.Equal((60, 0), (game.Update(1000), game.Update(1000)));
        int one = 0;
        for (int i = 0; i < 60; i++)
        {
            Assert.True(game.Play.LetPass(0));
            one += game.Update(1000);
        }
        Assert.Equal(60, one);
        game.Paused = true;
        Assert.Equal(("the pause key", 0), (game.Play.HeldBy, game.Update(10)));
        game.Play.LetPass(.5);
        Assert.Null(game.Play.HeldBy);
        Assert.Equal((30, "the pause key"), (game.Update(1000), game.Play.HeldBy));
        // The same with a step of single precision, as the Engine's steps are given to most of a game.
        game.Play.LetPass(1);
        int steps = 0;
        for (; game.Play.Goes; steps++) game.Play.Passed(1f / 60);
        Assert.Equal(60, steps);
    }

    [Fact]
    public void By_hand_until_you_can_act_again_or_until_something_happens()
    {
        // Their arrow is still in the air when they can act again, and it doesn't make them wait.
        Game game = new(waits: true) { Swing = 30, Arrow = 45, Paused = true };
        Assert.Equal("your swing", game.Play.BusyWith);
        Assert.True(game.Play.LetPass(10, () => game.Play.BusyWith is null));
        Assert.Equal((30, 15), (game.Update(1000), game.Arrow));
        Assert.Equal(("your arrow", null), (game.Play.TakenBy, game.Play.BusyWith));
        // They can act already, so nothing passes.
        Assert.True(game.Play.LetPass(10, () => game.Play.BusyWith is null));
        Assert.Equal(0, game.Update(1000));
        // Once they don't pause, a waiting world goes on until it has landed.
        game.Paused = false;
        Assert.Equal((15, 0), (game.Update(1000), game.Arrow));
        game.Paused = true;
        game.Update(1000);
        int bites = game.Bites;
        game.Play.LetPass(10, () => game.Bites > bites);
        Assert.Equal((5, 1), (game.Update(1000), game.Bites));
        // Or until it has been long enough.
        game.Play.LetPass(.25, () => false);
        Assert.Equal(15, game.Update(1000));
        game.Play.LetPass(10);
        game.Update(5);
        game.Play.Stop();
        Assert.Equal(0, game.Update(1000));
    }

    [Fact]
    public void Time_by_hand_does_not_get_past_a_menu_and_waits_for_the_ground()
    {
        Game game = new(waits: true) { Menu = true };
        Assert.False(game.Play.LetPass(1));
        game.Menu = false;
        Assert.Equal(0, game.Update(100));
        game.Play.LetPass(1);
        game.Update(20);
        game.Loading = true;
        Assert.Equal(0, game.Update(100));
        game.Loading = false;
        Assert.Equal(40, game.Update(100));
    }

    /// <summary>One value for each screen, and nothing else here knows that it is open.</summary>
    [Theory]
    [InlineData(false, Behind.GoesOn, 100, 100)]
    [InlineData(false, Behind.Waits, 0, 30)]
    [InlineData(false, Behind.Held, 0, 0)]
    [InlineData(true, Behind.GoesOn, 0, 30)]
    [InlineData(true, Behind.Waits, 0, 30)]
    [InlineData(true, Behind.Held, 0, 0)]
    public void Behind_a_screen_the_world_goes_on_or_waits_or_is_held(bool waits, Behind behind, int looking, int swinging)
    {
        Game game = new(waits) { Pack = true, Behind = behind };
        Assert.Equal(looking, game.Update(100));
        game.Swing = 30;
        Assert.Equal(swinging, game.Update(100));
        string? held = behind == Behind.Held ? "your pack" : null;
        Assert.Equal((held, held, behind == Behind.Waits ? "your pack" : null), (game.Play.HeldBy, game.Play.HeldFast, game.Play.WaitsBehind));
        // By hand it goes on behind every one but the last.
        Assert.Equal(held is null, game.Play.LetPass(1));
        Assert.Equal(held is null ? waits || behind == Behind.Waits ? 60 : 100 : 0, game.Update(100));
        game.Pack = false;
        Assert.Equal((null, null), (game.Play.HeldBy, game.Play.WaitsBehind));
    }

    [Fact]
    public void With_two_screens_open_the_stricter_one_counts()
    {
        PlayTime play = new();
        bool map = true;
        play.Screen("your pack", () => true, Behind.Waits);
        play.Screen("a list", () => true, Behind.GoesOn);
        play.Screen("the map", () => map, Behind.Held);
        Assert.Equal((false, "the map"), (play.Goes, play.HeldBy));
        map = false;
        Assert.Equal((false, null, "your pack"), (play.Goes, play.HeldBy, play.WaitsBehind));
        Assert.Contains("your pack", Assert.Throws<ArgumentException>(() => play.Holds("your pack", () => true)).Message);
        Assert.Contains("the map", Assert.Throws<ArgumentException>(() => play.Screen("the map", () => true, Behind.Waits)).Message);
        Assert.Throws<ArgumentOutOfRangeException>(() => play.Screen("another", () => true, (Behind)7));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_is_begun_in_a_pause_lets_its_time_pass_and_then_it_is_paused_again(bool waits)
    {
        Game game = new(waits) { Paused = true, Swing = 30 };
        Assert.Equal((0, null), (game.Update(100), game.Play.PassesFor));
        game.Play.Begins("your swing");
        Assert.Equal(("your swing", null, 1d), (game.Play.PassesFor, game.Play.HeldBy, game.Play.Rate));
        Assert.Equal((30, "the pause key"), (game.Update(100), game.Play.HeldBy));
        // Another one, however it came about, isn't let pass by what was said of the first.
        game.Swing = 30;
        Assert.Equal(0, game.Update(100));
        // What isn't under way takes no time, and neither does what nobody has a line for.
        game.Play.Begins("walking");
        game.Play.Begins("time by hand");
        Assert.Equal(0, game.Update(100));
    }

    [Fact]
    public void What_was_under_way_before_the_pause_is_held_by_it()
    {
        Game game = new(waits: false) { Swing = 30 };
        game.Play.Begins("your swing");
        game.Update(10);
        game.Paused = true;
        Assert.Equal((0, 20), (game.Update(100), game.Swing));
        // Begun in the pause, it is stopped like time by hand, and stays where it is.
        game.Play.Begins("your swing");
        Assert.Equal(5, game.Update(5));
        Assert.Equal((true, false), (game.Play.Stop(), game.Play.Stop()));
        Assert.Equal((0, 15), (game.Update(100), game.Swing));
        game.Paused = false;
        Assert.Equal(100, game.Update(100));
    }

    [Fact]
    public void In_a_pause_the_longer_of_what_they_do_and_of_time_by_hand_passes_and_a_menu_holds_both()
    {
        Game game = new(waits: true) { Paused = true, Swing = 30 };
        game.Play.Begins("your swing");
        game.Play.LetPass(1);
        Assert.Equal((60, 0), (game.Update(100), game.Swing));
        game.Swing = 30;
        game.Play.LetPass(.25);
        game.Play.Begins("your swing");
        Assert.Equal((30, 0), (game.Update(100), game.Swing));
        game.Swing = 30;
        game.Play.Begins("your swing");
        game.Menu = true;
        Assert.Equal((0, "a menu"), (game.Update(100), game.Play.HeldBy));
        game.Menu = false;
        Assert.Equal((30, "the pause key"), (game.Update(100), game.Play.HeldBy));
        // Behind a menu nothing is begun at all.
        (game.Menu, game.Swing) = (true, 30);
        game.Play.Begins("your swing");
        game.Menu = false;
        Assert.Equal(0, game.Update(100));
    }

    [Fact]
    public void Slowness_changes_how_soon_a_step_comes_and_not_how_many_there_are()
    {
        Game game = new(waits: true) { Slowed = .25, Swing = 30 };
        game.Play.Changes("running fast", () => 2);
        Assert.Equal((.5, .5), (game.Play.Speed, game.Play.Rate));
        Assert.Equal((30, 0d), (game.Update(100), game.Play.Rate));
        (game.Slowed, game.Walking) = (1, true);
        // The Engine goes no faster than the clock on the wall.
        Assert.Equal((2d, 1d), (game.Play.Speed, game.Play.Rate));
        game.Slowed = 0;
        Assert.Contains("a heavy blow", Assert.Throws<InvalidOperationException>(() => game.Play.Speed).Message);
    }

    [Fact]
    public void Each_part_adds_its_line_once()
    {
        Game game = new(waits: false);
        Assert.Contains("a menu", Assert.Throws<ArgumentException>(() => game.Play.Takes("a menu", () => true)).Message);
        Assert.Throws<ArgumentOutOfRangeException>(() => game.Play.LetPass(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => game.Play.LetPass(-1));
    }

    /// <summary>
    /// It is asked before every step, so it costs no memory. A collection that another test sets off can make .NET count a
    /// block that nobody used, so the least of a few tries is what counts.
    /// </summary>
    [Fact]
    public void Asking_allocates_nothing()
    {
        Game game = new(waits: true) { Walking = true, Paused = true, Pack = true, Behind = Behind.Waits };
        game.Play.Begins("walking");
        game.Play.LetPass(1000, () => game.Menu);
        game.Update(200);
        double rates = 0;
        long least = Enumerable.Range(0, 5).Min(_ =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            game.Update(1000);
            rates += game.Play.Rate;
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
        Assert.Equal((0, 5d), (least, rates));
    }
}
