using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Weather;

namespace Crossroads.Causeway;

/// <summary>How the weather comes on the morning of the downpour.</summary>
internal enum Storm
{
    /// <summary>Over the horizon, and it is at the depot at 09:36.</summary>
    Comes,

    /// <summary>The same storm, but it is over the store when that has burnt for half a minute.</summary>
    Early,

    /// <summary>One kind for each day and no fronts, drawn from a table. On the first day it rains.</summary>
    ByTheDay,
}

/// <summary>Which weather there is on that morning, and what it does.</summary>
internal static class DownpourSkies
{
    internal const string TheStorm = "storm", ItsClouds = "storm-clouds";

    /// <summary>How many seconds an hour of the clock has, and how far apart the moments are at which the weather changes for the rules.</summary>
    internal const double Hour = 3600, Every = 10;

    private const double MetresAnHour = 30_000, Reaches = 5_000;

    internal static readonly WeatherKind Fine = new("fine", new(Cover: .3f, Kind: 1, Base: 1300, Top: 2100, Darkness: .1f, High: .1f, Rain: 0, Fog: 0, FogHeight: 0, Gust: 0, Warmth: 0)),
        Rain = new("rain", new(Cover: 1, Kind: .1f, Base: 700, Top: 3200, Darkness: .6f, High: .8f, Rain: 6, Fog: 0, FogHeight: 0, Gust: 2, Warmth: -3)),
        Cloudburst = new("cloudburst", new(Cover: 1, Kind: 1.6f, Base: 650, Top: 9000, Darkness: .9f, High: .5f, Rain: 12, Fog: 0, FogHeight: 0, Gust: 9, Warmth: -5)) { StrikesAnHour = 120 };

    /// <summary>Which lightning it has. With this one the old tree is struck while it rains.</summary>
    internal const ulong Strikes = 44642;

    /// <summary>What a developer can have at once, for how many hours, and how far about them, in metres: as far as they could see it end.</summary>
    internal static readonly WeatherKind[] AtOnce = [Fine, Rain, Cloudburst];
    internal static readonly string[] Names = [.. AtOnce.Select(kind => kind.Name)];
    internal const double Stays = 24, StaysAbout = 60_000;

    /// <summary>What towers about the storm and goes with it. It brings no rain, so for the people it isn't there.</summary>
    private static readonly WeatherKind Towers = new("towers", new(Cover: .75f, Kind: 1.3f, Base: 900, Top: 5500, Darkness: .75f, High: .6f, Rain: 0, Fog: 0, FogHeight: 0, Gust: 0, Warmth: 0));

    /// <summary>The air between the fronts: a few clouds, and a light wind from the west.</summary>
    internal static readonly WeatherFair Fair = WeatherFair.Mild with { Wind = new(4, .5f), ValleyFog = 0 };

    /// <summary>In a cloudburst one sees fifty metres, and a step is heard a quarter as far.</summary>
    internal static readonly WeatherHides Hides = new(SeesInRain: 600, SeesInSnow: 150, Drowns: 4);

    internal static IFronts Of(Storm storm) => storm switch
    {
        Storm.ByTheDay => new FrontsByDay((_, _) => "here", (_, day) => day == 0 ? Rain : Table.Of((int)(((ulong)day * 0x9E3779B97F4A7C15 >> 32) % 100))),
        _ => new FrontsByHand(Over(storm, TheStorm, Cloudburst, Reaches, core: .8), Over(storm, ItsClouds, Towers, Reaches * 1.9, core: .3)),
    };

    private static readonly WeatherOdds Table = new((Fine, 70), (Rain, 30));

    /// <summary>What comes over the depot from the west, and is right above it at that time.</summary>
    private static Front Over(Storm storm, string id, WeatherKind kind, double reaches, double core)
    {
        double middle = storm == Storm.Early ? CausewayMap.At(9, 32, 15) : CausewayMap.At(9, 44, 55);
        const double comes = 3, goes = 5;
        double at = middle / Hour;
        return new(id, kind, at - comes, comes + goes, [new(-MetresAnHour * comes, 0, 1), new(MetresAnHour * goes, 0, 1)], reaches, core) { Grows = .1, Fades = .2 };
    }

    /// <summary>What somebody at the mast does to it: away to the north, as fast as a cart at a gallop.</summary>
    internal static readonly Vector2 Away = new(0, -22_000);
}
