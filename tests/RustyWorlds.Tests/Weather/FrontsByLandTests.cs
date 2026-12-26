using System.Numerics;
using System.Text.Json;
using RustyWorlds.Land;
using RustyWorlds.Weather;

namespace RustyWorlds.Tests.Weather;

/// <summary>
/// The fronts that a game had before they came here, for four made-up worlds: recorded with its own code, its own five kinds and its own ground. The move
/// is right when they come out the same.
/// </summary>
public sealed class FrontsByLandTests
{
    private const double Peak = .75;

    private sealed record Kind(string Name, double Radius, double Pace, double Lasts, double Square, double Slot, double Chance, double[] Born, double[] BornHigh, double[] Holds, double[] HoldsHigh);
    private sealed record World(ulong Seed, double Wind, double Across, JsonElement[][] Fronts);
    private sealed record Recorded(Kind[] Kinds, World[] Worlds);

    private static readonly Recorded Before = JsonSerializer.Deserialize<Recorded>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Weather", "fronts-by-land.json")), JsonSerializerOptions.Web)!;

    /// <summary>One of eleven climates in each square of nine kilometres, and a fifth of the land high up.</summary>
    private static (int Climate, bool High) Ground(double x, double z)
    {
        long atX = (long)Math.Floor(x / 9000), atZ = (long)Math.Floor(z / 9000);
        int climate = (int)(LandNoise.Unit(77, atX, atZ) * 10.999);
        return (climate, climate != 0 && LandNoise.Unit(78, atX, atZ) < .2);
    }

    private static FrontsByLand<(int Climate, bool High)> Make(World world)
    {
        WeatherScale scale = WeatherScale.For(world.Across);
        return new(world.Seed, Ground, Wind, [.. Before.Kinds.Select(kind => new LandWeather<(int Climate, bool High)>(new(kind.Name, default),
            at => (at.High ? kind.BornHigh : kind.Born)[at.Climate], at => (at.High ? kind.HoldsHigh : kind.Holds)[at.Climate])
        {
            Radius = kind.Radius, MetresAnHour = kind.Pace, Lasts = kind.Lasts, Square = kind.Square, Slot = kind.Slot, Chance = kind.Chance,
        })], scale);

        Vector2 Wind(double x, double z)
        {
            double wave = 150_000 * scale.Lengths, angle = world.Wind + .6 * LandNoise.Fbm(world.Seed ^ 0x5851F42D4C957F2DUL, x / wave, z / wave, 2, .5);
            return new((float)Math.Cos(angle), (float)Math.Sin(angle));
        }
    }

    [Fact]
    public void The_same_seed_gives_the_same_fronts_as_before_they_came_here()
    {
        int many = 0;
        foreach (World world in Before.Worlds)
        {
            FrontsByLand<(int Climate, bool High)> fronts = Make(world);
            foreach (var hour in world.Fronts.GroupBy(front => front[0].GetDouble()))
            {
                List<Front> now = fronts.Near(5000, -3000, 60_000 * WeatherScale.For(world.Across).Lengths, hour.Key, hour.Key);
                foreach (JsonElement[] was in hour)
                {
                    double N(int i) => was[i].GetDouble();
                    Front front = Assert.Single(now, one => one.Id == $"{was[1]},{was[2]},{was[3]},{was[4]}");
                    double third = front.Born + front.Lasts / 3, late = front.Born + front.Lasts * .85;
                    Assert.Equal(N(5), front.Born, 1e-5);
                    Assert.Equal(N(6), front.Ends, 1e-5);
                    Assert.Equal(N(7), front.Radius, 1e-5);
                    // It was rounded to what a float holds of a hundred kilometres before.
                    Assert.Equal(N(8), front.Middle(front.Born).X, .02);
                    Assert.Equal(N(9), front.Middle(front.Born).Z, .02);
                    Assert.Equal(N(10), front.Middle(late).X, .02);
                    Assert.Equal(N(11), front.Middle(late).Z, .02);
                    Assert.Equal(N(12), front.Strength(third), 1e-5);
                    Assert.Equal(N(13), front.Strength(late), 1e-5);
                    Assert.Equal(N(14), front.Covers(N(10) + front.Radius * .8, N(11), late), 1e-4);
                    many++;
                }
                Assert.Equal(hour.Count(), now.Count);
            }
        }
        Assert.Equal(77, many);
    }

    [Fact]
    public void Neither_a_push_nor_its_end_changes_what_was_before_it_also_where_the_land_decides_how_long_a_front_lasts()
    {
        World world = Before.Worlds[0];
        int others = 0;
        foreach (Front own in Make(world).Near(0, 0, 50_000, 130, 180).Take(20))
        {
            // None of them at a full hour of its life, where its points are.
            double begins = own.Born + own.Lasts * .37, again = own.Born + own.Lasts * .53, ends = own.Born + own.Lasts * .71;
            PushedFronts pushed = new(Make(world));
            Front before = pushed.Find(own.Id)!;
            Same(before, () => pushed.Push(own.Id, begins, new(9000, -14_000), by: "one"), begins);
            Same(pushed.Find(own.Id)!, () => pushed.Push(own.Id, again, new(-20_000, 3000), by: "other"), again);
            Same(pushed.Find(own.Id)!, () => pushed.Stop("one", ends), ends);
            if (Math.Abs(pushed.Find(own.Id)!.Strength(ends + 1) - own.Strength(ends + 1)) > .01) others++;

            void Same(Front was, Action act, double at)
            {
                act();
                Front now = pushed.Find(own.Id)!;
                for (double hours = own.Born; hours <= at; hours += .13)
                {
                    Assert.Equal(was.Strength(hours), now.Strength(hours), 1e-9);
                    Assert.Equal(was.Middle(hours).X, now.Middle(hours).X, 1e-6);
                }
                Assert.Equal(was.Strength(at), now.Strength(at), 1e-9);
            }
        }
        // Over other ground they do last otherwise.
        Assert.NotEqual(0, others);
    }

    [Fact]
    public void A_front_is_found_again_by_its_name_by_somebody_who_has_never_asked()
    {
        World world = Before.Worlds[0];
        foreach (Front front in Make(world).Near(0, 0, 50_000, 130, 180))
        {
            Front again = Assert.IsType<Front>(Make(world).Find(front.Id));
            Assert.Equal(front.Middle(front.Born + 5), again.Middle(front.Born + 5));
            Assert.Equal(front.Strength(front.Born + 5), again.Strength(front.Born + 5));
        }
        Assert.Null(Make(world).Find("hail,0,0,0"));
        Assert.Null(Make(world).Find("anything"));
    }

    [Fact]
    public void A_kind_with_a_season_is_only_born_in_it()
    {
        LandWeather<int> summer = new(Kinds.Rain, _ => 1, _ => 1) { Radius = 10_000, MetresAnHour = 1000, Lasts = 10, Square = 30_000, Slot = 10, Chance = 1, When = hour => hour % 1000 < 500 ? 1 : 0 };
        List<Front> all = new FrontsByLand<int>(5, (_, _) => 0, (_, _) => Vector2.UnitX, [summer]).Near(0, 0, 0, 0, 2000);
        Assert.NotEmpty(all);
        Assert.All(all, front => Assert.True(front.Born % 1000 < 500));
        Assert.Contains(all, front => front.Born > 1000);
    }

    [Fact]
    public void One_that_is_pushed_over_other_ground_lasts_there_as_that_ground_has_it()
    {
        // Woods in the south, and a desert north of 40 kilometres over which it dies.
        LandWeather<bool> rain = new(Kinds.Rain, desert => desert ? 0 : 1, desert => desert ? 0 : 1) { Radius = 10_000, MetresAnHour = 1000, Lasts = 40, Square = 30_000, Slot = 40, Chance = 1 };
        FrontsByLand<bool> fronts = new(9, (_, z) => z > 40_000, (_, _) => Vector2.UnitX, [rain]);
        Front own = fronts.Near(0, 0, 10_000, 100, 100).First(front => front.Strength(front.Born + 20) > .9);
        PushedFronts pushed = new(fronts);
        pushed.Push(own.Id, own.Born + 9, new(0, 20_000), by: "wind");
        pushed.Stop("wind", own.Born + 13);
        Front now = pushed.Find(own.Id)!;
        Assert.Equal(own.Strength(own.Born + 8), now.Strength(own.Born + 8));
        Assert.Equal(1, own.Strength(own.Born + 20), 3);
        Assert.Equal(0, now.Strength(own.Born + 20), 3);
    }
}
