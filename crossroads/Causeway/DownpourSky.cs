using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Presentation;
using RustyWorlds.Weather;

namespace Crossroads.Causeway;

/// <summary>
/// The sky over the downpour. The clouds, the rain under them and the wet ground are the Engine's, drawn from the same fronts that the rules go by. This has
/// the light, the air and what falls round the camera. The view has it while the player is in the scene, and the next one finds the view as it was.
/// </summary>
internal sealed class DownpourSky : IDisposable
{
    /// <summary>How far the sun's shadows are drawn, and at what distance hardly anything can be told from the sky on a clear day, in metres.</summary>
    private const float ShadowsTo = 140, Clear = 16_000, ShedReaches = 8;

    /// <summary>How far about the player the fronts are drawn, in metres, and how far ahead the Engine has them, in seconds.</summary>
    private const double About = 60_000, Ahead = DownpourSkies.Hour;

    private static readonly Vector3 TowardSun = Vector3.Normalize(new Vector3(.62f, .56f, .48f)), Sunny = new(.36f, .54f, .79f), Grey = new(.098f, .101f, .107f);
    private static readonly Rainfall Falls = new();

    private readonly IEngineContext engine;
    private readonly ulong sunId = BoxWorld.NextLight();
    private readonly Light sun, open, aside;
    private (double At, double Rate) clock = (double.NaN, 0);
    private (double At, int Changed) shown = (double.NaN, 0);
    private bool seen;

    // How thick the air is and what colour it has without a flash, and how bright the flash is that is in the view.
    private (Vector3 Tone, float Dull, float Thick, WeatherAir Air) looks;
    private float lit;

    internal DownpourSky(IEngineContext engine)
    {
        this.engine = engine;
        sun = engine.Graphics.CreateLight(new LightRequest(sunId, false, 0, Sun(1)));
        // Under a roof the sky doesn't reach. The Engine goes by that for where it rains and what gets wet, and only about the shed is there a roof.
        open = engine.Graphics.CreateLight(new LightRequest(BoxWorld.NextLight(), false, 0,
            new LightDescriptor(LightKind.Ambient, new Vector3(.8f, .88f, 1), .12f, true, DownpourMap.ShedAt, Vector3.Zero, true, ShedReaches, 0, 0, 0, LightShadowIntent.Requested)));
        // What comes in from the side all the same.
        aside = engine.Graphics.CreateLight(new LightRequest(BoxWorld.NextLight(), false, 0, LightDescriptor.Hemisphere(new Vector3(.7f, .75f, .82f), new Vector3(.5f, .5f, .48f), .5f)));
    }

    /// <summary>Gives the view this sky, or takes it away again.</summary>
    internal void IsSeen(bool seen, SpatialSession session)
    {
        this.seen = seen;
        (clock, shown) = ((double.NaN, 0), (double.NaN, 0));
        ICameraViewService view = engine.CameraView;
        if (seen)
        {
            view.SetToneMapping(new(ToneMappingOperator.Neutral, 1));
            view.SetWetness(new(Wetness: 0, Puddles: .45f));
            engine.Weather.Show(session, Sunny);
            return;
        }
        engine.Weather.Hide();
        view.ClearSkyBackground(default);
        view.SetSkyLight(default);
        view.SetClouds(new(Coverage: 0, Vector2.Zero, Altitude: 1, Scale: 1, Vector3.One));
        view.SetFog(new(FogMode.Off, default, 0, 0, 0));
        view.SetAtmosphere(default);
        view.SetWetness(new(0, 0));
        view.SetPrecipitation(default);
        view.SetToneMapping(new(ToneMappingOperator.None, 1));
    }

    /// <summary>The sky at a moment, for whoever stands there.</summary>
    /// <param name="skies">The weather, which gives the Engine the fronts.</param>
    /// <param name="changed">How often somebody has changed what comes. It shows at once, also while the time stands.</param>
    /// <param name="at">The time, by the scene's clock.</param>
    /// <param name="rate">How many of its seconds go by in one.</param>
    /// <param name="eyes">Where they stand.</param>
    /// <param name="flash">How bright the lightning is just now, from 0 to 1.</param>
    internal void Show(Skies skies, int changed, double at, double rate, Vector3 eyes, float flash)
    {
        if (!seen) return;
        // The Engine counts on by itself. It is told when the hours jump, and when they go faster or not at all.
        double off = at - clock.At;
        if (clock.Rate != rate || !(off >= 0) || off > Again)
        {
            engine.Weather.SetClock(new(at / DownpourSkies.Hour, rate / DownpourSkies.Hour));
            clock = (at, rate);
        }
        // What hangs over the player changes slowly.
        if (Math.Abs(at - shown.At) < Looks && shown.Changed == changed)
        {
            if (flash != lit) Lit(flash);
            return;
        }
        shown = (at, changed);
        skies.Show(eyes.X, eyes.Z, About, at, Ahead);
        WeatherAir air = engine.Weather.Ask(eyes.X, eyes.Z, at / DownpourSkies.Hour);
        float dull = MathF.Min(1, MathF.Max(air.Cover * air.Darkness, air.Rain / Pours)), thick = DownpourSkies.Hides.Density(air);
        looks = (Vector3.Lerp(Sunny, Grey, dull), dull, thick, air);
        ICameraViewService view = engine.CameraView;
        engine.Graphics.UpdateLight(new(sun, new LightRequest(sunId, false, 0, Sun(1 - .92f * dull))));
        view.SetSkyLight(new(Intensity: float.Lerp(.75f, 1.8f, dull)));
        view.SetPrecipitation(Falls.Of(air));
        view.SetWind(new(air.Wind, MathF.Min(1, air.Wind.LengthSquared() / 144), .5f));
        Lit(flash);
    }

    /// <summary>
    /// The air and the clouds, brighter for a moment when lightning strikes. All of the clouds light up alike: a storm that comes from fronts can't be lit from within
    /// yet (Engine #12916).
    /// </summary>
    private void Lit(float flash)
    {
        lit = flash;
        (Vector3 tone, float dull, float thick, WeatherAir air) = looks;
        tone = Vector3.Lerp(tone, Flashes, .55f * flash);
        Color color = new(tone.X, tone.Y, tone.Z, 1);
        ICameraViewService view = engine.CameraView;
        view.SetBackgroundColor(new(color));
        // The Engine takes the cover from the fronts. The one given here stands until its first map of them is there, and on a card that can't hold one.
        view.SetClouds(new(air.Cover, air.Wind, Altitude: 1300, Scale: 1700, Color: Vector3.One * (1 + .45f * dull) + Flashes * (2 * flash), Thickness: 1200, CloudKind.Cumulus, 6) { Wisps = .3f });
        view.SetFog(new(FogMode.ExponentialSquared, color, 0, 0, MathF.Sqrt(thick * thick + 4 / (Clear * Clear))));
        view.SetAtmosphere(new(FogBaseHeight: 0, FogFalloffHeight: 0, HazeColor: color, HazeExponent: 10, SunRadiusDegrees: 1.3f, SunHalo: .3f * (1 - dull)));
    }

    /// <summary>The colour of a flash.</summary>
    internal static readonly Vector3 Flashes = new(.75f, .83f, 1);

    /// <summary>How often it looks what hangs over the player, and how often it tells the Engine the hour again, in seconds of the scene's clock.</summary>
    private const double Looks = .5, Again = 60;

    /// <summary>In so much rain nothing is left of the sun, in millimetres an hour.</summary>
    private const float Pours = 7;

    private static LightDescriptor Sun(float strong) => new(LightKind.Directional, new Vector3(1, .95f, .86f), 2.6f * strong, true, Vector3.Zero, -TowardSun, true, ShadowsTo, 0, 0, 0, LightShadowIntent.Requested, 2048, 0, true);

    public void Dispose()
    {
        aside.Dispose();
        open.Dispose();
        sun.Dispose();
    }
}
