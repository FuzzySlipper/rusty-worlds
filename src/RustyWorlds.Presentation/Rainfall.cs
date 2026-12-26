using System.Numerics;
using Rusty.Engine;

namespace RustyWorlds.Presentation;

/// <summary>
/// The rain or snow that falls round the camera, from what the weather is there: how many drops, how large, and how the wind slants them. What it looks like is
/// the game's, and so is whether there is a roof overhead.
/// </summary>
/// <example><code>
/// engine.CameraView.SetPrecipitation(falls.Of(engine.Weather.Ask(eye.X, eye.Z, hours)));
/// </code></example>
public sealed record Rainfall
{
    /// <summary>How many drops fall about the camera at the most, and how hard it rains then, in millimetres an hour. Less has a little more than its share, or a drizzle wouldn't be seen.</summary>
    public uint Drops { get; init; } = 14_000;
    public float Hardest { get; init; } = 12;

    /// <summary>How fast a drop and a flake fall, in metres a second, and how large they are, in metres.</summary>
    public float DropFalls { get; init; } = 10;
    public float FlakeFalls { get; init; } = 1.4f;
    public float DropSize { get; init; } = .018f;
    public float FlakeSize { get; init; } = .035f;

    public Color DropColor { get; init; } = new(.75f, .8f, .88f, .3f);
    public Color FlakeColor { get; init; } = new(.85f, .88f, .94f, .8f);

    /// <summary>For how long a drop leaves its streak, in seconds.</summary>
    public float Streak { get; init; } = .045f;

    /// <summary>How far to each side of the camera and how far above and below it falls, in metres.</summary>
    public float Radius { get; init; } = 20;
    public float Height { get; init; } = 14;

    /// <summary>Above this share of snow it falls as flakes.</summary>
    public float SnowsFrom { get; init; } = .5f;

    /// <summary>For <see cref="ICameraViewService.SetPrecipitation"/>. In dry air none fall.</summary>
    public PrecipitationRequest Of(in WeatherAir air)
    {
        bool snows = air.Snow > SnowsFrom;
        uint many = air.Rain <= 0 ? 0 : (uint)(Drops * MathF.Sqrt(MathF.Min(1, air.Rain / Hardest)));
        return new(many, snows ? PrecipitationShape.Flake : PrecipitationShape.Streak, new Vector3(air.Wind.X, -(snows ? FlakeFalls : DropFalls), air.Wind.Y),
            snows ? FlakeSize : DropSize, Streak, snows ? FlakeColor : DropColor, false, Radius, Height);
    }
}
