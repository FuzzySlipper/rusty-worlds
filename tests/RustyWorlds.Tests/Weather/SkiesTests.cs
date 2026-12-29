using System.Numerics;
using System.Reflection;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Weather;

namespace RustyWorlds.Tests.Weather;

/// <summary>What the weather is, asked of the real Engine. The clock counts seconds, as many games' do.</summary>
public sealed class SkiesTests
{
    private const double Hour = 3600;
    private static readonly WeatherOdds Row = new((Kinds.Fine, 40), (Kinds.Cloud, 20), (Kinds.Rain, 30), (Kinds.Downpour, 10));

    private static void With(Action<IWeatherService> does)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            engine.Weather.SetFair(WeatherFair.Mild);
            does(engine.Weather);
        });
    }

    private static FrontsByOdds Passing(ulong seed = 4) => new(seed, new(2400, 700), 60_000, (_, _, _) => Row);

    [Fact]
    public void The_Engine_has_as_much_of_a_front_over_a_place_as_is_worked_out_here() => With(engine =>
    {
        // Over flat land, what falls is the front's own rain times how much of it covers the place.
        LandWeather<int> rain = new(Kinds.Rain, _ => 1, _ => .8) { Radius = 12_000, MetresAnHour = 1500, Lasts = 36, Square = 40_000, Slot = 12, Chance = .35 };
        PushedFronts fronts = new(new FrontsByLand<int>(5, (_, _) => 0, (_, _) => Vector2.UnitX, [rain]));
        Skies skies = new(engine, fronts, Hour, 60);
        Front one = fronts.Near(0, 0, 0, 100, 200)[0];
        fronts.Push(one.Id, one.Born + 9.3, new(0, 800), -.02, "mast");
        fronts.Stop("mast", one.Born + 15.1);
        int wet = 0;
        for (int i = 0; i < 600; i++)
        {
            double x = i % 7 * 5000 - 15_000, z = i % 5 * 4000 - 8000, at = (100 + i / 4.0) * Hour;
            Outside there = skies.At(x, z, at);
            float most = there.Fronts.Count > 0 ? (float)there.Fronts[0].Much : 0;
            Assert.Equal(3 * most, there.Air.Rain, .02);
            if (most > .1) wet++;
        }
        Assert.InRange(wet, 50, 550);
    });

    [Fact]
    public void A_thousand_forecasts_come_true() => With(engine =>
    {
        Skies skies = new(engine, Passing(), Hour, 60);
        int told = 0, near = 0;
        for (int i = 0; told < 1000; i++)
        {
            double x = i * 3100 % 90_000, z = i * 7300 % 70_000, now = i * 5.1 * Hour, until = now + 72 * Hour;
            foreach (Stay stay in skies.Coming(x, z, now, until))
            {
                told++;
                // Whoever goes there finds it there from the moment that was said, and not before.
                if (stay.From > now)
                {
                    Assert.True(Much(stay.From + 120) >= .3, $"{stay} hasn't come.");
                    Assert.True(Much(stay.From - 120) < .3, $"{stay} was there before.");
                    near++;
                }
                Assert.True(Much((Math.Max(now, stay.From) + stay.Until) / 2) >= .3 - 1e-9);
                Assert.True(Much(stay.Until + 120) < .3, $"{stay} is still there.");
                double Much(double at) => skies.At(x, z, at).Fronts.FirstOrDefault(one => one.Front.Id == stay.Front.Id).Much;
            }
        }
        Assert.True(near > 500);
    });

    [Fact]
    public void As_much_has_fallen_however_the_hours_are_cut_and_whenever_somebody_asks() => With(engine =>
    {
        Skies skies = new(engine, Passing(), Hour, 10) { Measured = 900 }, later = new(engine, Passing(), Hour, 10) { Measured = 900 };
        double from = 1000 * Hour + 77, to = 1090 * Hour + 1234;
        double all = skies.Fell(0, 0, from, to)!.Value, cut = 0;
        Assert.True(all > 5);
        double[] edges = [from, from + 1, 1003 * Hour, 1033.3 * Hour, 1033.31 * Hour, 1060 * Hour, to];
        for (int i = 0; i + 1 < edges.Length; i++) cut += skies.Fell(0, 0, edges[i], edges[i + 1])!.Value;
        Assert.Equal(all, cut, 3);
        // Weeks later, after asking about other places and other times.
        for (int i = 0; i < 50; i++) later.At(i * 9000, -i * 4000, (1500 + i * 9) * Hour);
        Assert.Equal(all, later.Fell(0, 0, from, to)!.Value, 6);
        Assert.Equal(0, skies.Fell(0, 0, to, from));
    });

    /// <summary>After a long rest a game may ask about many tracks at once, under a sky with hundreds of fronts. Then it is the questions that cost.</summary>
    [Fact]
    public void What_has_fallen_costs_one_look_at_the_fronts_and_no_more_than_the_few_over_the_place() => With(engine =>
    {
        IWeatherService told = Told.Of(engine, out Told its);
        Looked passing = new(Passing());
        PushedFronts fronts = new(passing, Kinds.Rain);
        Skies skies = new(told, fronts, Hour, 60) { Measured = 900 };
        double from = 500 * Hour, to = 520 * Hour;
        skies.Show(0, 0, 300_000, to, Hour);
        int drawn = its.Has.Length;
        Assert.True(drawn > 40);
        // Where something falls all that time or some of it, and what each question about all of the air says of that. The very edge of a front doesn't count.
        (double X, double Z, double Fell)[] places = [.. Enumerable.Range(0, 12).Select(i => (X: i * 20_000.0 - 120_000, Z: i * 9000.0 - 50_000))
            .Select(at => (at.X, at.Z, Enumerable.Range(0, 80).Select(i => skies.At(at.X, at.Z, from + i * 900))
                .Where(then => then.Fronts.Any(one => one.Much >= 1e-3 && one.Front.Kind.Brings.Rain > 0)).Sum(then => (double)then.Air.Rain * 900 / Hour)))];
        Assert.InRange(places.Count(one => one.Fell > 1), 3, 11);
        long handed = skies.Handed;
        WeatherFront[] had = its.Has;
        foreach ((double x, double z, double fell) in places)
        {
            (passing.Times, its.Most) = (0, 0);
            Assert.Equal(fell, skies.Fell(x, z, from, to)!.Value, 1e-9);
            Assert.Equal(1, passing.Times);
            Assert.InRange(its.Most, fell > 0 ? 1 : 0, 12);
            // And then it has what it had, so what is drawn goes on.
            Assert.Equal(had, its.Has);
        }
        Assert.Equal(handed, skies.Handed);

        // What somebody does before one question about what has fallen and the next about the air reaches both.
        (double wetX, double wetZ, _) = places.MaxBy(one => one.Fell);
        fronts.Have(null, wetX, wetZ, 510, 24, 60_000);
        Assert.Equal(0, skies.Fell(wetX, wetZ, 510 * Hour, to)!.Value);
        Assert.True(skies.Fell(wetX, wetZ, from, 510 * Hour) > 0);
        Assert.Equal(0, skies.At(wetX, wetZ, to).Air.Rain);
    });

    /// <summary>A track that is washed away needn't know of the rain after that, and every other keeps its number.</summary>
    [Fact]
    public void Once_enough_has_fallen_nothing_more_is_asked_and_less_comes_to_the_same_number() => With(engine =>
    {
        IWeatherService told = Told.Of(engine, out Told its);
        Skies skies = new(told, Passing(), Hour, 60) { Measured = 900 };
        double from = 500 * Hour, to = 520 * Hour;
        int left = 0, gone = 0;
        for (int i = 0; i < 12; i++)
        {
            double x = i * 20_000 - 120_000, z = i * 9000 - 50_000;
            // What has fallen by each moment at which something falls.
            List<double> by = [0];
            foreach (Outside then in Enumerable.Range(0, 80).Select(one => skies.At(x, z, from + one * 900)))
                if (then.Fronts.Any(one => one.Much >= 1e-3 && one.Front.Kind.Brings.Rain > 0)) by.Add(by[^1] + (double)then.Air.Rain * 900 / Hour);
            its.Asked = 0;
            double all = skies.Fell(x, z, from, to)!.Value;
            Assert.Equal(by.Count - 1, its.Asked);
            foreach (double enough in new[] { .1, 2, all / 2, all + .01 }.Where(one => one > 0))
            {
                its.Asked = 0;
                double fell = skies.Fell(x, z, from, to, enough)!.Value;
                int needs = by.FindIndex(so => so >= enough);
                Assert.Equal(needs < 0 ? by.Count - 1 : needs, its.Asked);
                if (needs < 0) Assert.Equal(all, fell);
                else Assert.InRange(fell, enough, all);
                if (needs < 0 && all > 0) left++;
                if (needs > 0 && needs < by.Count - 1) gone++;
            }
        }
        Assert.True(left > 5 && gone > 10, $"{left} left, {gone} gone");
    });

    /// <summary>Counts how often somebody looks for fronts.</summary>
    private sealed class Looked(IFronts fronts) : IFronts
    {
        internal int Times { get; set; }

        public void Near(double x, double z, double about, double from, double to, List<Front> into)
        {
            Times++;
            fronts.Near(x, z, about, from, to, into);
        }

        public Front? Find(string id) => fronts.Find(id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(.3)]
    public void What_the_Engine_had_before_a_push_or_its_end_it_still_has_after_it(double grows) => With(engine =>
    {
        PushedFronts fronts = new(new FrontsByHand(new Front("rain", Kinds.Rain, 0, 24, [new(0, 0, 1), new(0, 0, 1)], 5000) { Grows = grows, Fades = grows }));
        Skies skies = new(engine, fronts, Hour, 10);
        // None of these is where the Engine has a point of its way.
        Before(181, () => fronts.Push("rain", 181 / Hour, new(22_000, 0), by: "one"));
        Before(467, () => fronts.Push("rain", 467 / Hour, new(0, -9000), -.4, "other"));
        Before(1003, () => fronts.Stop("one", 1003 / Hour));
        Before(5000, () => fronts.Stop("other", 5000 / Hour));
        // And it did go: what it brings is where it was pushed to.
        (double x, double z) = fronts.Find("rain")!.Middle(8);
        Assert.InRange(x, 5000, 6000);
        Assert.Equal(3 * fronts.Find("rain")!.Strength(8), skies.At(x, z, 8 * Hour).Air.Rain, .01);

        void Before(double at, Action act)
        {
            float[] was = Rains();
            act();
            Assert.Equal(was, Rains(), (one, other) => MathF.Abs(one - other) < 1e-5f);
            Assert.True(grows > 0 || was.Any(rain => rain > .5f));

            // Every ten seconds until then, at the edge and in the middle.
            float[] Rains() => [.. Enumerable.Range(0, (int)(at / 10) + 1).SelectMany(i => new[] { -3500.0, 0, 4000 }.Select(there => skies.At(there, 0, i * 10).Air.Rain))];
        }
    });

    [Fact]
    public void What_has_fallen_by_a_time_doesnt_change_by_what_somebody_does_after_it() => With(engine =>
    {
        PushedFronts fronts = new(new FrontsByHand(new Front("rain", Kinds.Rain, 0, 24, [new(0, 0, 1), new(0, 0, 1)], 5000)));
        Skies skies = new(engine, fronts, Hour, 10) { Measured = 900 };
        double first = skies.Fell(0, 0, 0, 120)!.Value, all = skies.Fell(0, 0, 0, 180)!.Value;
        Assert.Equal(3 * 120 / Hour, first, .001);
        fronts.Push("rain", 180 / Hour, new(400_000, 0));
        Assert.Equal(first, skies.Fell(0, 0, 0, 120)!.Value, 1e-6);
        Assert.Equal(all, skies.Fell(0, 0, 0, 180)!.Value, 1e-6);
        // It is gone within a minute or so, and it comes to the same in pieces, also in one in which it isn't there any more.
        double hour = skies.Fell(0, 0, 0, Hour)!.Value;
        Assert.Equal(hour, all + skies.Fell(0, 0, 180, 700)!.Value + skies.Fell(0, 0, 700, 901)!.Value + skies.Fell(0, 0, 901, Hour)!.Value, 1e-6);
        Assert.Equal(0, skies.Fell(0, 0, 900, Hour)!.Value, 1e-6);
    });

    [Fact]
    public void What_somebody_does_to_the_weather_of_a_day_stays_in_its_climate() => With(engine =>
    {
        PushedFronts fronts = new(new FrontsByDay((x, _) => x < 0 ? "woods" : "desert", (climate, _) => climate == "woods" ? Kinds.Rain : Kinds.Fine));
        Skies skies = new(engine, fronts, Hour, 60);
        fronts.Push("woods@0", 1, default, -.1);
        Assert.Equal("desert@0", Assert.Single(fronts.Near(5000, 0, 0, 2, 2)).Id);
        Assert.Equal(0, skies.At(5000, 0, 2 * Hour).Air.Rain);
        Assert.Equal(3 * .9, skies.At(-5000, 0, 2 * Hour).Air.Rain, .01);
        Assert.Equal(3, skies.At(-5000, 0, Hour).Air.Rain, .01);
        // The day after is as it would have been.
        Assert.Equal(3, skies.At(-5000, 0, 26 * Hour).Air.Rain, .01);
    });

    [Fact]
    public void What_fell_before_a_forgotten_push_isnt_known_and_not_dry() => With(engine =>
    {
        PushedFronts fronts = new(new FrontsByHand(Kinds.Straight("storm", Kinds.Rain, -20_000, 0, 10_000, 0, 100, 10, 8000)));
        Skies skies = new(engine, fronts, Hour, 60);
        fronts.Push("storm", 101, new(0, 100));
        Assert.True(skies.Fell(0, 0, 100 * Hour, 110 * Hour) > 1);
        fronts.Forget(300, 48);
        Assert.Null(skies.Fell(0, 0, 100 * Hour, 200 * Hour));
        Assert.Equal(0, skies.Fell(0, 0, 111 * Hour, 200 * Hour));
    });

    [Fact]
    public void A_turned_storm_is_another_from_then_on_also_for_the_Engine() => With(engine =>
    {
        PushedFronts fronts = new(new FrontsByHand(Kinds.Straight("storm", Kinds.Rain, -50_000, 0, 10_000, 0, 100, 12, 8000)));
        Skies skies = new(engine, fronts, Hour, 60);
        skies.Show(0, 0, 100_000, 101 * Hour, 12 * Hour);
        Assert.Equal(3, skies.At(0, 0, 105 * Hour).Air.Rain, 2);
        IReadOnlyList<Stay> said = skies.Coming(0, 0, 101 * Hour, 112 * Hour);
        fronts.Push("storm", 102, new(0, 6000), by: "mast");
        Assert.Equal(0, skies.At(0, 0, 105 * Hour).Air.Rain, 2);
        Assert.Equal(3, skies.At(0, 18_000, 105 * Hour).Air.Rain, 2);
        // What was said stays as it was said. Whoever asks again hears something else.
        Assert.Equal(103.9, Assert.Single(said).From / Hour, .5);
        Assert.Empty(skies.Coming(0, 0, 102 * Hour, 112 * Hour));
    });

    [Fact]
    public void The_first_moment_of_hard_rain_and_the_first_dry_one_are_found_before_they_come() => With(engine =>
    {
        Skies skies = new(engine, new FrontsByHand(Kinds.Straight("storm", Kinds.Rain, -50_000, 0, 20_000, 0, 9, 6, 4000)), Hour, 10);
        double begins = skies.When(0, 0, 9 * Hour, 24 * Hour, at => at.Air.Rain >= 2)!.Value;
        Assert.Equal(0, begins % 10);
        Assert.True(skies.At(0, 0, begins).Air.Rain >= 2);
        Assert.True(skies.At(0, 0, begins - 10).Air.Rain < 2);
        double over = skies.When(0, 0, begins, 24 * Hour, at => at.Air.Rain < .05f)!.Value;
        Assert.InRange(over - begins, 300, 1500);
        Assert.Null(skies.When(0, 0, over, 24 * Hour, at => at.Air.Rain >= 2));
        // What holds between two moments is what held at the first.
        Assert.Equal(skies.At(0, 0, begins).Air, skies.At(0, 0, begins + 9.99).Air);
    });

    [Fact]
    public void A_shower_too_short_to_count_is_passed_over_from_the_start() => With(engine =>
    {
        Skies skies = new(engine, new FrontsByHand(
            new Front("cloud", Kinds.Cloud, 0, 24, [new(-100_000, 0, .8), new(140_000, 0, .8)], 90_000), Kinds.Straight("shower", Kinds.Downpour, -100_000, 0, 20_000, 0, 5, 12, 5000)), Hour, 60);
        double over = 10 * Hour;
        Assert.Equal("shower", skies.Strongest(0, 0, over)!.Value.Front.Id);
        Assert.Equal("cloud", skies.Strongest(0, 0, over, least: 2 * Hour)!.Value.Front.Id);
        // You still get wet.
        Assert.True(skies.At(0, 0, over).Air.Rain > 5);
    });

    [Fact]
    public void Whether_a_shower_counted_goes_by_what_was_known_then_and_not_by_who_pushes_it_later() => With(engine =>
    {
        // It is over the place for about an hour from a quarter past three, and an hour is what counts.
        PushedFronts fronts = new(new FrontsByHand(Kinds.Straight("storm", Kinds.Downpour, -40_000, 0, 10_000, 0, 0, 12, 7000)));
        Skies skies = new(engine, fronts, Hour, 60);
        Stay all = Assert.Single(skies.Coming(0, 0, 0, 12 * Hour, 1e-3));
        double begins = all.From, soon = begins + 300;
        Assert.InRange(all.Until - begins, Hour, 2 * Hour);
        Assert.NotNull(skies.Strongest(0, 0, soon, least: Hour));
        // Pushed off soon after, it has counted, and goes on counting for as long as it is still there.
        fronts.Push("storm", (begins + 600) / Hour, new(0, 60_000), by: "mast");
        Assert.True(Assert.Single(skies.Coming(0, 0, 0, 12 * Hour, 1e-3)).Until - begins < .5 * Hour);
        Assert.NotNull(skies.Strongest(0, 0, soon, least: Hour));
        Assert.NotNull(skies.Strongest(0, 0, begins + 720, least: Hour));

        // One that somebody holds back over the place counts from then on, and not before.
        PushedFronts held = new(new FrontsByHand(Kinds.Straight("shower", Kinds.Downpour, -40_000, 0, 10_000, 0, 0, 12, 4000)));
        Skies others = new(engine, held, Hour, 60);
        double comes = Assert.Single(others.Coming(0, 0, 0, 12 * Hour, 1e-3)).From;
        held.Push("shower", (comes + 900) / Hour, new(-10_000, 0), by: "witch");
        Assert.Null(others.Strongest(0, 0, comes + 600, least: Hour));
        Assert.NotNull(others.Strongest(0, 0, comes + 1200, least: Hour));
    });

    [Fact]
    public void Whoever_is_on_their_way_meets_the_fronts_that_are_where_they_will_be() => With(engine =>
    {
        Skies skies = new(engine, new FrontsByHand(Kinds.Straight("storm", Kinds.Rain, -30_000, 0, 10_000, 0, 0, 24, 8000)), Hour, 60);
        // One stays and is caught, and the other walks on before it.
        Assert.Equal("storm", Assert.Single(skies.Met(Enumerable.Range(0, 11).Select(hour => new Waypoint(0, 0, hour * Hour)))).Front.Id);
        Assert.Empty(skies.Met(Enumerable.Range(0, 11).Select(hour => new Waypoint(hour * 11_000, 0, hour * Hour))));
    });

    [Fact]
    public void By_the_day_two_climates_side_by_side_each_have_their_own() => With(engine =>
    {
        Skies skies = new(engine, new FrontsByDay((x, _) => x < 0 ? "woods" : "desert", (climate, day) => climate == "woods" && day % 2 == 0 ? Kinds.Rain : Kinds.Fine), Hour, 600);
        for (int turn = 0; turn < 2; turn++)
        {
            for (int day = 2; day < 8; day++)
            {
                Assert.Equal(day % 2 == 0 ? 3 : 0, skies.At(-1000, 0, (day * 24 + 12) * Hour).Air.Rain, 2);
                Assert.Equal(0, skies.At(1000, 0, (day * 24 + 12) * Hour).Air.Rain, 2);
                Assert.Equal(day % 2 == 0 ? 3 : 0, skies.At(-1000, 0, day * 24 * Hour).Air.Rain, 2);
            }
            // And the same while the weather of one of them is drawn.
            skies.Show(1000, 0, 50_000, 60 * Hour, 12 * Hour);
        }
    });

    /// <summary>At any second and not only at the fixed moments: it is there at once, and all that had fallen by then is as it was, whether it was dry or rained.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Weather_that_a_developer_has_is_there_at_once_and_what_has_fallen_by_then_stays(bool rained) => With(engine =>
    {
        PushedFronts fronts = new(new FrontsByHand(rained ? [new Front("rain", Kinds.Rain, 90, 30, [new(0, 0, 1), new(0, 0, 1)], 60_000) { Grows = .3, Fades = .3 }] : []), Kinds.Rain, Kinds.Downpour);
        Skies skies = new(engine, fronts, Hour, 10) { Measured = 60 };
        double start = 100 * Hour, now = start + 9;
        foreach (WeatherKind? kind in new[] { Kinds.Downpour, null, Kinds.Rain, Kinds.Downpour, null })
        {
            skies.Show(0, 0, 60_000, now, Hour);
            double[] was = Fallen();
            float[] rains = Rains();
            fronts.Have(kind, 0, 0, now / Hour, 24, 60_000);
            skies.Show(0, 0, 60_000, now, Hour);
            Assert.Equal(was, Fallen(), (one, other) => Math.Abs(one - other) < 1e-7);
            Assert.Equal(rains, Rains(), (one, other) => Math.Abs(one - other) < 1e-5);
            Assert.Equal((kind?.Name, kind?.Brings.Rain ?? 0), (skies.At(0, 0, now).Kind?.Name, MathF.Round(skies.At(0, 0, now).Air.Rain, 3)));
            // From then on it falls as it does, for all of the time it was to stay.
            float falls = kind?.Brings.Rain ?? 0;
            Assert.Equal(falls * 47 / Hour, skies.Fell(0, 0, now, now + 47)!.Value, 1e-5);
            Assert.Equal(skies.Fell(0, 0, start, now + 200)!.Value, skies.Fell(0, 0, start, now)!.Value + skies.Fell(0, 0, now, now + 200)!.Value, 1e-7);
            Assert.Equal(kind?.Name, skies.At(0, 0, now + 24 * Hour - 11).Kind?.Name);
            now += 77.3;
        }
        // Whoever waits for it to change is told of just that moment, and in one place as in the other.
        double sudden = now + 3.21;
        fronts.Have(Kinds.Downpour, 0, 0, sudden / Hour, 24, 60_000);
        Assert.Equal(sudden, skies.When(0, 0, now, now + Hour, air => air.Air.Rain > 6)!.Value, 1e-6);

        double[] Fallen() => [.. new[] { 0, 5, 9, 30, 60, 61 }.Select(back => skies.Fell(0, 0, start - 600, now - back)!.Value)];
        float[] Rains() => [.. Enumerable.Range(0, 60).Select(i => now - .001 - i * 10).Select(at => skies.At(0, 0, at).Air.Rain)];
    });

    /// <summary>It ends as exactly as it began, for the rules, for what falls and for whoever waits for it, and one that another has replaced ends nothing any more.</summary>
    [Fact]
    public void Weather_that_a_developer_has_is_over_when_its_time_is() => With(engine =>
    {
        PushedFronts fronts = new(new FrontsByHand(), Kinds.Rain, Kinds.Downpour);
        Skies skies = new(engine, fronts, Hour, 10) { Measured = 60 };
        double begins = 100 * Hour + 1, ends = begins + 24 * Hour;
        fronts.Have(Kinds.Downpour, 0, 0, begins / Hour, 24, 60_000);
        Assert.Equal(12, skies.At(0, 0, ends - .01).Air.Rain, .01);
        Outside after = skies.At(0, 0, ends + .01);
        Assert.Equal((0f, null), (after.Air.Rain, after.Kind));
        Assert.Equal(ends, skies.When(0, 0, begins, ends + Hour, air => air.Air.Rain < 1)!.Value, 1e-6);
        Assert.Equal(12 * 24, skies.Fell(0, 0, begins - Hour, ends + Hour)!.Value, 1e-3);
        Assert.Equal(12 * 5 / Hour, skies.Fell(0, 0, ends - 5, ends + 59)!.Value, 1e-6);
        Assert.Equal(0, skies.Fell(0, 0, ends, ends + 59)!.Value, 1e-9);

        double other = begins + 33.3;
        fronts.Have(Kinds.Rain, 0, 0, other / Hour, 24, 60_000);
        Assert.Equal([begins, other, other + 24 * Hour], fronts.Sudden.Select(hours => hours * Hour), (one, two) => Math.Abs(one - two) < 1e-6);
        Assert.Equal((12 * 33.3 + 3 * (24 * Hour)) / Hour, skies.Fell(0, 0, begins - Hour, other + 25 * Hour)!.Value, 1e-3);
    });

    /// <summary>Weather that is set outright is drawn at once, each time once, and whatever is done to it in play passes over as the Engine has it.</summary>
    [Fact]
    public void Only_weather_that_is_set_outright_is_drawn_at_once() => With(engine =>
    {
        IWeatherService told = Told.Of(engine, out Func<int> atOnce);
        Front storm = new("storm", Kinds.Rain, 90, 30, [new(0, 0, 1), new(0, 0, 1)], 60_000);
        PushedFronts fronts = new(new FrontsByHand(storm), Kinds.Rain, Kinds.Downpour);
        Skies skies = new(told, fronts, Hour, 10);
        double now = 100 * Hour;
        Shown(1, "the first there is");
        now += 600;
        Shown(0, "time went on");
        fronts.Call(Kinds.Downpour, -40_000, 0, new(20_000, 0), 100, 8, 9000);
        Shown(0, "called in play");
        fronts.Push("storm", 100, new(0, 500), by: "mast");
        fronts.Stop("mast", 101);
        Shown(0, "pushed in play");
        // The time stands, and somebody asks before it is drawn. By then the Engine has the fronts, and nothing of them is drawn.
        foreach (WeatherKind? kind in new[] { null, Kinds.Downpour, Kinds.Downpour, null, null })
        {
            fronts.Have(kind, 0, 0, now / Hour, 24, 60_000);
            int before = atOnce();
            skies.At(0, 0, now);
            Assert.Equal(before, atOnce());
            Shown(1, $"{kind?.Name ?? "none"} at once");
        }
        fronts.Restore(fronts.Read());
        Shown(1, "read from a save");

        void Shown(int times, string after)
        {
            int before = atOnce();
            for (int i = 0; i < 3; i++) skies.Show(0, 0, 60_000, now + i, Hour);
            Assert.True(atOnce() == before + times, $"{after}: {atOnce() - before} times");
        }
    });

    /// <summary>The real weather, with a count kept of how often it was to be drawn at once.</summary>
    public class Told : DispatchProxy
    {
        private IWeatherService real = null!;
        private int atOnce;

        /// <summary>The fronts it was given last, and the most it had at any question.</summary>
        internal WeatherFront[] Has { get; private set; } = [];
        internal int Most { get; set; }

        /// <summary>How often it was asked.</summary>
        internal int Asked { get; set; }

        internal static IWeatherService Of(IWeatherService real, out Func<int> atOnce)
        {
            IWeatherService service = Of(real, out Told its);
            atOnce = () => its.atOnce;
            return service;
        }

        internal static IWeatherService Of(IWeatherService real, out Told its)
        {
            IWeatherService service = Create<IWeatherService, Told>();
            its = (Told)(object)service;
            its.real = real;
            return service;
        }

        protected override object? Invoke(MethodInfo? method, object?[]? arguments)
        {
            if (method!.Name == nameof(IWeatherService.DrawAtOnce)) atOnce++;
            if (arguments is [WeatherFrontsRequest given]) Has = given.Fronts.ToArray();
            if (arguments is [WeatherAskRequest, ..])
            {
                Asked++;
                Most = Math.Max(Most, Has.Length);
            }
            return method.Invoke(real, arguments);
        }
    }

    [Fact]
    public void Showing_the_same_weather_again_costs_the_Engine_nothing() => With(engine =>
    {
        PushedFronts fronts = new(Passing(), Kinds.Rain);
        Skies skies = new(engine, fronts, Hour, 60) { Most = 40 };
        skies.Show(0, 0, 100_000, 500 * Hour, 6 * Hour);
        long handed = skies.Handed;
        for (int minute = 0; minute < 30; minute++) skies.Show(0, 0, 100_000, 500 * Hour + minute, 6 * Hour);
        Assert.Equal(handed, skies.Handed);
        // Asking all over the world and its past never makes the Engine keep more than the game allows, beside what is drawn.
        int drawn = skies.Given;
        for (int i = 0; i < 300; i++) skies.At(i * 40_000, 0, (100 + i) * Hour);
        Assert.InRange(skies.Given, drawn, drawn + 40);
        fronts.Call(Kinds.Rain, 0, 0, new(1000, 0), 500, 10, 9000);
        skies.Show(0, 0, 100_000, 500 * Hour, 6 * Hour);
        Assert.Equal(drawn + 1, skies.Given);
    });
}
