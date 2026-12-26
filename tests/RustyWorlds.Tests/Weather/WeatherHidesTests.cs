using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;
using RustyWorlds.Presentation;
using RustyWorlds.Tests.Noticing;
using RustyWorlds.Weather;

namespace RustyWorlds.Tests.Weather;

public sealed class WeatherHidesTests
{
    private static readonly WeatherHides Hides = new(SeesInRain: 600, SeesInSnow: 150, Drowns: 4);

    private static WeatherAir Air(float rain = 0, float snow = 0, float fog = 0, Vector2 wind = default) => new() { Rain = rain, Snow = snow, Fog = fog, Wind = wind };

    [Fact]
    public void In_twice_as_much_rain_one_sees_half_as_far_and_dry_air_hides_nothing()
    {
        Assert.Equal((0, float.PositiveInfinity), (Hides.Density(Air()), Hides.Sees(Air())));
        Assert.Equal((600, 50), (Hides.Sees(Air(rain: 1)), Hides.Sees(Air(rain: 12))));
        Assert.Equal(75, Hides.Sees(Air(rain: 2, snow: 1)), .001);
        Assert.Equal(30, Hides.Sees(Air(fog: .1f)), .001);
        // Rain in fog hides more than either.
        Assert.True(Hides.Sees(Air(rain: 12, fog: .06f)) < Math.Min(Hides.Sees(Air(rain: 12)), Hides.Sees(Air(fog: .06f))));
    }

    [Fact]
    public void Each_has_its_name_and_what_changes_nothing_is_not_said()
    {
        Influences see = new(), hear = new();
        Hides.See(Air(), 20, see);
        Hides.Hear(Air(), hear);
        Assert.Empty(see.Each.Concat(hear.Each));
        Hides.See(Air(rain: 12), 25, see);
        Assert.Equal((WeatherHides.Rain, .368f), (Assert.Single(see.Each).Name, MathF.Round(see.All, 3)));
        Hides.Hear(Air(rain: 4), hear);
        Assert.Equal((WeatherHides.Rain, .5f), (Assert.Single(hear.Each).Name, hear.All));
        // Snow falls without a sound.
        Influences quiet = new();
        Hides.Hear(Air(rain: 4, snow: 1), quiet);
        Assert.Equal(1, quiet.All);
    }

    /// <summary>The same guard and the same thief, by the weather that a front brings, as the Engine says it.</summary>
    [Fact]
    public void In_a_cloudburst_a_guard_sees_nobody_at_forty_metres_and_hears_no_steps() => Watch.Run(watch =>
    {
        WeatherAir air = default;
        watch.Outside = () => (Hides, air);
        watch.Put(40);
        Assert.InRange(watch.Until(Awareness.Knows), 1, 20);
        Forget();
        Steps();
        Assert.Single(watch.Knows.Of(Watch.Guard, watch.Now));
        Forget();

        air = Air(rain: 12);
        watch.Put(40);
        Assert.Equal(double.PositiveInfinity, watch.Until(Awareness.Uneasy));
        Assert.Contains("rain × 0.0", watch.Notices.Explain(Watch.Guard, Watch.Thief)!.ToString(), StringComparison.Ordinal);
        Steps();
        Assert.Empty(watch.Knows.Of(Watch.Guard, watch.Now));
        // Close by it helps nobody.
        watch.Put(5);
        Assert.InRange(watch.Until(Awareness.Knows), 0, 1.5);

        void Forget()
        {
            watch.There.Clear();
            watch.Knows.Forget(Watch.Guard);
            watch.Notices.Forget(Watch.Guard);
        }

        // Ten metres behind their back.
        void Steps()
        {
            watch.There.Clear();
            for (int i = 0; i < 6; i++)
            {
                watch.Notices.Sounds(new(Watch.Thief, new(0, 0, 10), 12, new("steps", "steps") { At = watch.Now }), watch.Now);
                watch.Step(.5);
            }
        }
    });

    [Fact]
    public void As_many_drops_fall_as_it_rains_hard_and_the_wind_slants_them()
    {
        Rainfall falls = new() { Drops = 10_000, Hardest = 12 };
        Assert.Equal(0u, falls.Of(Air(wind: new(5, 0))).Drops);
        PrecipitationRequest hard = falls.Of(Air(rain: 12, wind: new(5, -2))), light = falls.Of(Air(rain: 3)), harder = falls.Of(Air(rain: 40)), snow = falls.Of(Air(rain: 3, snow: 1));
        Assert.Equal((10_000u, 5_000u, 10_000u), (hard.Drops, light.Drops, harder.Drops));
        Assert.Equal((new Vector3(5, -falls.DropFalls, -2), PrecipitationShape.Streak), (hard.Velocity, hard.Shape));
        Assert.Equal((new Vector3(0, -falls.FlakeFalls, 0), PrecipitationShape.Flake), (snow.Velocity, snow.Shape));
    }
}
