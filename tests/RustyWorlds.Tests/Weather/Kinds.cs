using Rusty.Engine;
using RustyWorlds.Weather;

namespace RustyWorlds.Tests.Weather;

/// <summary>Some kinds of weather for the tests.</summary>
internal static class Kinds
{
    internal static readonly WeatherKind Fine = new("fine", default), Rain = new("rain", Wet(3)), Downpour = new("downpour", Wet(12)), Snow = new("snow", Wet(2) with { Warmth = -20 }), Cloud = new("cloud", Wet(0));

    private static WeatherBrings Wet(float rain) => new(Cover: 1, Kind: 1, Base: 900, Top: 4000, Darkness: .7f, High: .5f, Rain: rain, Fog: 0, FogHeight: 0, Gust: 4, Warmth: 0);

    /// <summary>One that goes straight on from a point, whole from its first hour to its last.</summary>
    internal static Front Straight(string id, WeatherKind kind, double x, double z, double goesX, double goesZ, double born, double lasts, double radius) =>
        new(id, kind, born, lasts, [new(x, z, 1), new(x + goesX * lasts, z + goesZ * lasts, 1)], radius);

    internal static List<Front> Near(this IFronts fronts, double x, double z, double about, double from, double to)
    {
        List<Front> all = [];
        fronts.Near(x, z, about, from, to, all);
        return all;
    }
}
