using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Presentation;

namespace Crossroads.Scenes;

/// <summary>
/// The sky by day over a scene out of doors: blue, with clouds that drift, a sun that throws shadows, and air that lies pale before
/// whatever is far off. Any scene gets it by giving one to its <see cref="BoxWorld"/>, which then has no lights of its own. The view has it
/// while the player is in the scene (<see cref="IsSeen"/>), and the next one finds the view as it was. It is late morning, until the scene
/// says what hour it is (<see cref="IsHour"/>).
/// </summary>
internal sealed class DaySky : IDisposable
{
    /// <summary>How far the sun's shadows are drawn, in metres.</summary>
    private const float ShadowsTo = 140;

    /// <summary>Where the sun stands: as high as in the late morning, so that hills have a lit side and a dark one.</summary>
    private static readonly Vector3 TowardSun = Vector3.Normalize(new Vector3(.62f, .56f, .48f));

    private static readonly Rainfall Falls = new();
    private static readonly Color Air = Color.FromSrgb(.62f, .76f, .90f), Haze = Color.FromSrgb(.98f, .93f, .82f), Grey = Color.FromSrgb(.47f, .50f, .54f);

    private readonly IEngineContext engine;
    private readonly Light sun;
    private readonly ulong sunId = BoxWorld.NextLight();
    private readonly float sees;
    private bool isSeen;
    private double? hour;
    private float day = 1, rain;
    private bool drops;

    /// <param name="sees">At this distance, in metres, hardly anything can be told from the sky.</param>
    internal DaySky(IEngineContext engine, float sees = 9000)
    {
        (this.engine, this.sees) = (engine, sees);
        sun = engine.Graphics.CreateLight(new LightRequest(sunId, false, 0, Shines(TowardSun, new(1, .95f, .86f), 2.6f)));
    }

    private static LightDescriptor Shines(Vector3 from, Vector3 color, float strong) =>
        new(LightKind.Directional, color, strong, true, Vector3.Zero, -from, true, ShadowsTo, 0, 0, 0, LightShadowIntent.Requested, 2048, 0, true);

    /// <summary>
    /// Has the sun stand where it does at this hour, from 0 to 24: up in the east at six, highest at noon, and down in the west at six. At
    /// night a moon is there instead, by which one can still find one's way. Nothing changes within a minute of the day.
    /// </summary>
    internal void IsHour(double now)
    {
        if (hour is double was && Math.Abs(now - was) < 1 / 60d) return;
        hour = now;
        (float up, float along) = MathF.SinCos((float)((now - 6) / 12 * Math.PI));
        day = Math.Clamp((up + .12f) / .45f, 0, 1);
        // Low light is red.
        engine.Graphics.UpdateLight(new(sun, new LightRequest(sunId, false, 0, up > -.05f
            ? Shines(Vector3.Normalize(new(along, MathF.Max(up, .08f), .48f)), Vector3.Lerp(new(1, .62f, .36f), new(1, .95f, .86f), day), 2.6f * MathF.Max(day, .1f))
            : Shines(Vector3.Normalize(new(-.4f, .8f, .45f)), new(.62f, .74f, 1), .7f))));
        if (isSeen) Shows();
    }

    /// <summary>Has it rain so hard, in millimetres an hour, or not at all: a grey sky, a weak sun and drops about the player. It is for the late morning: a scene that says what hour it is has no rain.</summary>
    /// <param name="underRoof">Whether there is a roof over the player. Then no drops fall about them, though it goes on raining.</param>
    internal void Rains(float hard, bool underRoof = false)
    {
        if (hard == rain && drops == !underRoof) return;
        (rain, drops) = (hard, !underRoof);
        engine.Graphics.UpdateLight(new(sun, new LightRequest(sunId, false, 0, Shines(TowardSun, new(1, .95f, .86f), hard > 0 ? .5f : 2.6f))));
        if (isSeen) Shows();
    }

    private void Shows()
    {
        ICameraViewService view = engine.CameraView;
        float light = float.Lerp(.1f, 1, day);
        bool wet = rain > 0;
        Color air = wet ? Grey : new(Air.R * light, Air.G * light, Air.B * MathF.Min(1, light * 1.3f), 1);
        view.SetBackgroundColor(new(air));
        view.SetSkyLight(new(Intensity: wet ? 1.3f : float.Lerp(1.1f, .75f, day)));
        view.SetClouds(new(Coverage: wet ? 1 : .42f, Drift: new Vector2(7, 3), Altitude: 1100, Scale: 620, Color: Vector3.One * light));
        view.SetPrecipitation(Falls.Of(default(WeatherAir) with { Rain = drops ? rain : 0 }));
        view.SetWetness(new(wet ? .7f : 0, wet ? .4f : 0));
        // Two parts in a hundred are left at the end of it.
        view.SetFog(new(FogMode.ExponentialSquared, air, 0, 0, 2 / (wet ? MathF.Min(sees, 700) : sees)));
        view.SetAtmosphere(new(FogBaseHeight: 0, FogFalloffHeight: 0, HazeColor: wet ? air : new(Haze.R * light, Haze.G * light, Haze.B * light, 1), HazeExponent: 10, SunRadiusDegrees: 1.3f, SunHalo: wet ? 0 : .3f * day));
    }

    /// <summary>Gives the view this sky, or takes it away again.</summary>
    internal void IsSeen(bool seen)
    {
        isSeen = seen;
        ICameraViewService view = engine.CameraView;
        if (!seen)
        {
            view.ClearSkyBackground(default);
            view.SetSkyLight(default);
            // None at all, though even they have a size.
            view.SetClouds(new(Coverage: 0, Vector2.Zero, Altitude: 1, Scale: 1, Vector3.One));
            view.SetPrecipitation(default);
            view.SetWetness(new(0, 0));
            view.SetFog(new(FogMode.Off, default, 0, 0, 0));
            view.SetAtmosphere(default);
            view.SetToneMapping(new(ToneMappingOperator.None, 1));
            return;
        }
        Shows();
        view.SetToneMapping(new(ToneMappingOperator.Neutral, 1));
    }

    public void Dispose() => sun.Dispose();
}
