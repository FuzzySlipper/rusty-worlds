using Rusty.Engine;
using RustyWorlds.Noticing;

namespace RustyWorlds.Weather;

/// <summary>
/// How much the weather hides, and how much of a sound it drowns, by the game's own numbers. The same numbers make the picture (<see cref="Density"/>) and
/// what anybody notices, so nobody is seen through rain that the player can't see through.
/// </summary>
/// <param name="SeesInRain">How far one sees in rain of one millimetre an hour, in metres. In twice as much it is half as far.</param>
/// <param name="SeesInSnow">The same for snow, by the water in it.</param>
/// <param name="Drowns">At so many millimetres an hour, half of a sound gets through.</param>
public sealed record WeatherHides(float SeesInRain, float SeesInSnow, float Drowns)
{
    /// <summary>What counts, as whoever asks why is told.</summary>
    public const string Rain = "rain", Snow = "snow", Fog = "fog";

    /// <summary>
    /// How thick the air is, as the density of <see cref="FogMode.ExponentialSquared"/>: two parts in a hundred are left of what is seen at <see cref="Sees"/>.
    /// 0 when nothing falls and there is no fog.
    /// </summary>
    public float Density(in WeatherAir air)
    {
        (float rain, float snow, float fog) = Of(air);
        return MathF.Sqrt(rain * rain + snow * snow + fog * fog);
    }

    /// <summary>How far one sees in it, in metres, or infinitely far.</summary>
    public float Sees(in WeatherAir air) => 2 / Density(air);

    /// <summary>What it leaves of something that is so many metres off, for <see cref="INoticingRules.Sees"/>.</summary>
    public void See(in WeatherAir air, float metres, Influences influences)
    {
        ArgumentNullException.ThrowIfNull(influences);
        (float rain, float snow, float fog) = Of(air);
        influences.Add(Rain, Left(rain));
        influences.Add(Snow, Left(snow));
        influences.Add(Fog, Left(fog));

        float Left(float density) => MathF.Exp(-density * density * metres * metres);
    }

    /// <summary>What it leaves of a sound, for <see cref="INoticingRules.Hears"/>. Snow falls without one.</summary>
    public void Hear(in WeatherAir air, Influences influences)
    {
        ArgumentNullException.ThrowIfNull(influences);
        influences.Add(Rain, Drowns / (Drowns + air.Rain * (1 - air.Snow)));
    }

    // The Engine says how much a metre of its fog takes of the light. Three times that far one in twenty parts is left, and that is where it ends here.
    private (float Rain, float Snow, float Fog) Of(in WeatherAir air) => (2 * air.Rain * (1 - air.Snow) / SeesInRain, 2 * air.Rain * air.Snow / SeesInSnow, 2 * air.Fog / 3);
}
