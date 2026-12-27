using System.Numerics;
using RustyWorlds.Presentation;
using RustyWorlds.Weather;

namespace RustyWorlds.Tests.Weather;

/// <summary>When and where lightning strikes, and when it is heard. The clock counts seconds, as many games' do.</summary>
public sealed class LightningTests
{
    private const double Hour = 3600;
    private static readonly WeatherKind Storm = Kinds.Downpour with { Name = "storm", StrikesAnHour = 120 };

    /// <summary>A storm of 12 km to each side that goes east for ten hours, and is over the middle in the fifth.</summary>
    private static FrontsByHand One(WeatherKind? kind = null) => new(Kinds.Straight("one", kind ?? Storm, -50_000, 0, 10_000, 0, 0, 10, 12_000));

    private static List<Strike> All(Lightning lightning, double x, double z, double about, double after, double until)
    {
        List<Strike> all = [];
        lightning.Between(x, z, about, after, until, all);
        return all;
    }

    [Fact]
    public void Each_strike_is_the_same_for_whoever_asks_from_wherever_and_in_whatever_pieces()
    {
        List<Strike> all = All(new(One(), 7, Hour), 0, 0, 60_000, 0, 10 * Hour);
        Assert.InRange(all.Count, 2000, 6000);
        Assert.Equal(all.OrderBy(one => one.At), all);
        // Step by step, as a game asks while it is played, and from another game that begins now.
        Lightning other = new(One(), 7, Hour);
        List<Strike> pieces = [];
        for (double at = 0; at < 10 * Hour; at += 7.3) other.Between(0, 0, 60_000, at, Math.Min(at + 7.3, 10 * Hour), pieces);
        Assert.Equal(all.Select(Of), pieces.Select(Of));
        // Somebody else, twenty kilometres off, has those of them that are near to there.
        Assert.Equal(all.Where(one => one.From(14_000, -15_000) <= 9_000).Select(Of), All(other, 14_000, -15_000, 9_000, 0, 10 * Hour).Select(Of));
        // Another seed has others.
        Assert.Empty(All(new(One(), 8, Hour), 0, 0, 60_000, 0, 10 * Hour).Select(Of).Intersect(all.Select(Of)));
    }

    private static (string, double, double, double, double) Of(Strike one) => (one.Front.Id, one.At, one.X, one.Z, one.Draw);

    [Fact]
    public void As_many_strike_as_the_kind_says_and_only_under_its_front()
    {
        // It lies still, and is whole over a disc of 12 of its 20 kilometres.
        Front still = new("still", Storm, 0, 100, [new(0, 0, 1), new(0, 0, 1)], 20_000);
        List<Strike> all = All(new(new FrontsByHand(still), 3, Hour), 0, 0, 40_000, 0, 100 * Hour);
        double whole = Math.PI * 12 * 12 / 100;
        Assert.Equal(120, all.Count(one => one.From(0, 0) <= 12_000) / whole / 100, 3.0);
        Assert.All(all, one => Assert.True(still.Covers(one.X, one.Z, one.At / Hour) > 0));
        // Towards its edge there are fewer: in this ring it is half as strong on average.
        double ring = Math.PI * (20 * 20 - 12 * 12) / 100;
        Assert.InRange(all.Count(one => one.From(0, 0) > 12_000) / ring / 100, 50, 62);
        // At half its strength it has half as many, and each of those it would have had anyway.
        List<Strike> weak = All(new(new FrontsByHand(new Front("still", Storm, 0, 100, [new(0, 0, .5), new(0, 0, .5)], 20_000)), 3, Hour), 0, 0, 40_000, 0, 100 * Hour);
        Assert.Equal(.5, weak.Count / (double)all.Count, .02);
        Assert.Empty(weak.Select(one => (one.At, one.X, one.Z)).Except(all.Select(one => (one.At, one.X, one.Z))));
    }

    [Fact]
    public void Nothing_strikes_unless_the_game_asks_for_it()
    {
        Assert.Empty(All(new(One(Kinds.Downpour), 7, Hour), 0, 0, 60_000, 0, 10 * Hour));
        Assert.Throws<ArgumentOutOfRangeException>(() => Storm with { StrikesAnHour = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => Storm with { StrikesAnHour = double.NaN });
    }

    [Fact]
    public void Whoever_pushes_the_storm_takes_its_lightning_along_and_changes_none_that_was()
    {
        List<Strike> before = All(new(One(), 7, Hour), 0, 0, 90_000, 0, 10 * Hour);
        PushedFronts fronts = new(One());
        Lightning lightning = new(fronts, 7, Hour);
        int revision = lightning.Revision;
        fronts.Push("one", 4, new Vector2(0, -12_000));
        Assert.NotEqual(revision, lightning.Revision);
        List<Strike> after = All(lightning, 0, 0, 90_000, 0, 10 * Hour);
        Assert.Equal(before.Where(one => one.At <= 4 * Hour).Select(Of), after.Where(one => one.At <= 4 * Hour).Select(Of));
        // Five hours later it is sixty kilometres north, and so is every strike.
        Assert.All(after.Where(one => one.At > 9 * Hour), one => Assert.InRange(one.Z, -84_000, -48_000));
        Assert.Contains(after, one => one.At > 9 * Hour);
    }

    [Fact]
    public void By_the_day_it_strikes_only_in_the_climate_that_has_the_storm()
    {
        FrontsByDay days = new((x, _) => x < 1000 ? "woods" : "desert", (climate, day) => climate == "woods" && day == 1 ? Storm : Kinds.Fine);
        Lightning lightning = new(days, 7, Hour);
        List<Strike> all = All(lightning, 0, 0, 20_000, 0, 72 * Hour);
        Assert.NotEmpty(all);
        Assert.All(all, one => Assert.True(one.X < 1000 && one.At is >= 24 * Hour and < 48 * Hour));
        // Whoever stands in the sun of the desert sees them too, the same ones.
        Assert.Equal(all.Where(one => one.From(5000, 0) <= 15_000).Select(Of), All(lightning, 5000, 0, 15_000, 0, 72 * Hour).Select(Of));
    }

    /// <summary>Two strips, each narrower than the squares into which the ground is cut. One lies across the edge of two squares, and the other at the side of one.</summary>
    [Theory]
    [InlineData(0, 1000)]
    [InlineData(3700, 4300)]
    public void By_the_day_a_small_climate_has_as_much_lightning_as_a_large_one(double from, double to)
    {
        FrontsByDay days = new((x, _) => x >= from && x < to ? "woods" : "desert", (climate, day) => climate == "woods" && day == 1 ? Storm : Kinds.Fine);
        Lightning lightning = new(days, 7, Hour);
        List<Strike> all = All(lightning, 2000, 0, 30_000, 0, 72 * Hour);
        Assert.All(all, one => Assert.True(one.X >= from && one.X < to && one.At is >= 24 * Hour and < 48 * Hour));
        Assert.Equal(120, all.Count / ((to - from) * 60_000 / 1e8) / 24, 12.0);
        // From near by, from far away and piece by piece they are the same ones.
        Assert.Equal(all.Where(one => one.From(500, 9000) <= 3000).Select(Of), All(lightning, 500, 9000, 3000, 0, 72 * Hour).Select(Of));
        List<Strike> pieces = [];
        for (double at = 0; at < 72 * Hour; at += 777.7) new Lightning(days, 7, Hour).Between(2000, 0, 30_000, at, Math.Min(at + 777.7, 72 * Hour), pieces);
        Assert.Equal(all.Select(Of), pieces.Select(Of));
    }

    [Fact]
    public void By_the_day_a_kind_with_more_than_is_tried_for_is_refused_until_the_game_says_so()
    {
        FrontsByDay days = new((_, _) => "woods", (_, _) => Storm with { StrikesAnHour = 900 });
        Assert.Contains("MostByDay", Assert.Throws<InvalidOperationException>(() => All(new(days, 7, Hour), 0, 0, 20_000, 0, 24 * Hour)).Message);
        int all = All(new(days, 7, Hour) { MostByDay = 1000 }, 0, 0, 10_000, 0, 24 * Hour).Count;
        Assert.Equal(900, all / Math.PI / 24, 25.0);
    }

    [Fact]
    public void A_line_on_the_clock_has_every_strike_near_a_place_at_its_moment()
    {
        List<Strike> all = All(new(One(), 7, Hour), 0, 0, 1500, 0, 10 * Hour);
        Assert.InRange(all.Count, 5, 60);
        foreach (double piece in (double[])[10 * Hour, 1234.5, 61])
        {
            Struck game = new(One(), 0);
            for (double at = 0; at < 10 * Hour; at += piece) game.Pass(piece);
            Assert.Equal(all.Select(Of), game.Had.Take(all.Count).Select(Of));
            Assert.All(game.Had.Zip(game.Moments), one => Assert.Equal(one.First.At, one.Second));
        }
        // From a save, which has nothing of it but the time.
        Struck later = new(One(), all[2].At);
        later.Pass(5 * Hour);
        Assert.Equal(Of(all[3]), Of(later.Had[0]));
    }

    [Fact]
    public void A_storm_that_is_pushed_off_in_time_no_longer_strikes_there()
    {
        PushedFronts fronts = new(One());
        Struck game = new(fronts, 0);
        game.Pass(3 * Hour);
        fronts.Push("one", 3, new Vector2(0, -30_000));
        game.Pass(7 * Hour);
        Assert.Empty(game.Had);
    }

    /// <summary>A game in which nothing but lightning about one place is on the list.</summary>
    private sealed class Struck : RustyWorlds.Time.ITimeRules
    {
        private readonly RustyWorlds.Time.Clock clock;

        internal Struck(IFronts fronts, double now) =>
            clock = new(this, [new Lightning(fronts, 7, Hour).Line("lightning", 0, 0, 1500, now, strike => { Had.Add(strike); Moments.Add(clock!.Now); })], now);

        internal List<Strike> Had { get; } = [];
        internal List<double> Moments { get; } = [];

        internal void Pass(double seconds)
        {
            clock.Begin("rest", seconds);
            clock.Pass();
        }
    }

    [Fact]
    public void Thunder_comes_three_seconds_later_for_each_kilometre()
    {
        Lightning lightning = new(One(), 7, Hour);
        Thunder thunder = new(lightning, 10);
        List<Strike> flashes = [], seen = [];
        List<Clap> claps = [], heard = [];
        const double step = 1 / 60.0;
        double from = 4.9 * Hour;
        for (int i = 0; i < 20 * 60 * 60; i++)
        {
            // A second of play is two of the world, and the thunder goes by those of play.
            thunder.Step(from + i * step * 2, step, 0, 0, flashes, claps);
            seen.AddRange(flashes);
            heard.AddRange(claps);
        }
        double until = from + (20 * 60 * 60 - 1) * step * 2;
        Assert.Equal(All(lightning, 0, 0, 30_000, from, until).Select(Of), seen.Select(Of));
        Assert.NotEmpty(heard);
        Assert.All(heard, clap => Assert.InRange(clap.After - clap.Metres / 340, 0, step + 1e-9));
        // Every one that was near enough has been heard, but for those still on their way.
        Assert.Equal(seen.Count(one => one.From(0, 0) is <= 15_000 and double far && one.At + 2 * far / 340 < until - .1), heard.Count(one => one.Strike.At + 2 * one.Metres / 340 < until - .1));
    }

    [Fact]
    public void In_hours_that_pass_at_once_nobody_sees_or_hears_it()
    {
        Thunder thunder = new(new(One(), 7, Hour), 10);
        List<Strike> flashes = [];
        List<Clap> claps = [];
        thunder.Step(4.9 * Hour, .1, 0, 0, flashes, claps);
        thunder.Add(new(One().Find("one")!, 0, 3400, 0, .5));
        thunder.Step(4.9 * Hour, .1, 0, 0, flashes, claps);
        Assert.Single(flashes);
        // While the world stands still it comes no nearer.
        for (int i = 0; i < 600; i++) thunder.Step(4.9 * Hour, 0, 0, 0, flashes, claps);
        Assert.Empty(claps);
        // They sleep for an hour, and it isn't there any more.
        for (int i = 0; i < 200; i++)
        {
            thunder.Step(5.9 * Hour, .1, 0, 0, flashes, claps);
            Assert.Empty(flashes);
            Assert.Empty(claps);
        }
    }

    [Fact]
    public void A_step_of_play_makes_no_new_memory()
    {
        Thunder thunder = new(new(One(), 7, Hour), 10);
        List<Strike> flashes = new(64);
        List<Clap> claps = new(64);
        double at = 4.5 * Hour;
        void AMinute()
        {
            for (int i = 0; i < 3600; i++) thunder.Step(at += 1 / 60.0, 1 / 60.0, 0, 0, flashes, claps);
        }
        for (int i = 0; i < 10; i++) AMinute();
        Assert.InRange(Memory.Least(10, AMinute), 0, 2000);
    }

    [Fact]
    public void A_flash_is_brightest_at_once_and_flickers_no_more_than_twice()
    {
        LightningFlash flash = new();
        for (double draw = 0; draw <= 1; draw += .05)
        {
            float[] all = [.. Enumerable.Range(0, 500).Select(i => flash.Of(i / 1000.0, 0, draw))];
            Assert.Equal(all.Max(), all[0]);
            // Light that goes on and off more than three times in a second is dangerous to some.
            Assert.Equal(1, Enumerable.Range(1, 499).Count(i => all[i] > all[i - 1]));
            Assert.Equal(0, Enumerable.Range(1, 499).Count(i => (flash with { Twice = false }).Of(i / 1000.0, 0, draw) > (flash with { Twice = false }).Of((i - 1) / 1000.0, 0, draw)));
        }
        Assert.Equal((0, 0), (flash.Of(-.1, 0, .5), flash.Of(.5, 0, .5)));
        Assert.Equal(flash.Of(0, 0, .5) / 2, flash.Of(0, flash.Half, .5), .001);
    }
}
