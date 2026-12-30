using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;

namespace Crossroads.FieldOfWar;

internal enum WindMode : byte { Light, None }

/// <summary>
/// Manages black powder smoke (<see cref="IPowderSmokeService"/>), muzzle flashes, pooled flash lights, ball strikes,
/// wind switches, and zero-allocation batched <see cref="IPowderSmokeService.ReadAlong(PowderSmokeLinesRequest, Memory{float})"/> queries.
/// </summary>
internal sealed class PowderField : IDisposable
{
    // One heavy volley cloud per 6 muskets (144 g = 6 × 24 g dense black powder) so the Engine's 384-cloud cap fills
    // the valley & melee with thick, lingering walls instead of churning out tiny 9 g puffs immediately.
    internal const float SectionMusketGrams = 24f, GunGrams = 2_400f;
    private const int FlashLightCount = 24;
    private const float FlashSeconds = 0.09f;
    private static readonly Vector3 FlashColor = new(1f, 0.62f, 0.28f);

    private readonly IEngineContext engine;
    private readonly Light[] lights = new Light[FlashLightCount];
    private readonly ulong[] lightIds = new ulong[FlashLightCount];
    private readonly (Vector3 At, float Strength, float Reach, float Left)[] flashes = new (Vector3, float, float, float)[FlashLightCount];
    private readonly List<PowderShot> queuedShots = new(256);
    private int nextLight;
    private ulong particleSeed = 700_000;
    private bool smokeEnabled = true;

    internal PowderField(IEngineContext engine)
    {
        this.engine = engine;
        engine.PowderSmoke.SetLook(default);
        for (int i = 0; i < FlashLightCount; i++)
        {
            lightIds[i] = BoxWorld.NextLight();
            lights[i] = engine.Graphics.CreateLight(MakeLight(i));
        }
        SetWind(WindMode.Light);
    }

    internal double BurntGrams { get; private set; }
    internal WindMode Wind { get; private set; } = WindMode.Light;
    internal bool Enabled => smokeEnabled;
    internal int CloudCount { get; private set; }
    internal int PeakCloudCount { get; private set; }
    internal bool HitCloudCap { get; private set; }

    internal void SetEnabled(bool enabled)
    {
        smokeEnabled = enabled;
        engine.PowderSmoke.SetLook(new PowderSmokeLook(default, 0f, 0f, !enabled));
        if (!enabled)
        {
            engine.PowderSmoke.Clear();
            queuedShots.Clear();
            CloudCount = 0;
        }
    }

    internal void SetWind(WindMode mode)
    {
        Wind = mode;
        if (mode == WindMode.None)
            engine.CameraView.SetWind(new WindRequest(Vector2.Zero, 0f, 0f));
        else
            // Light wind blowing ALONG the firing lines (+X, gentle drift) so upwind volley smoke rolls down the ranks and across the melee pocket.
            engine.CameraView.SetWind(new WindRequest(Vector2.Normalize(new Vector2(0.97f, -0.24f)), 0.26f, 0.14f));
    }

    internal void Clear()
    {
        engine.PowderSmoke.Clear();
        queuedShots.Clear();
        BurntGrams = 0;
        CloudCount = 0;
        PeakCloudCount = 0;
        HitCloudCap = false;
    }

    internal void Fire(Vector3 muzzle, Vector3 direction, float grams, float flashLength, bool light, bool particles, bool emitSmoke = true)
    {
        if (smokeEnabled && emitSmoke && grams > 0f)
        {
            float aboveGround = MathF.Max(muzzle.Y - FieldLand.MeshHeight(muzzle.X, muzzle.Z), 0.1f);
            queuedShots.Add(new PowderShot(muzzle, direction, grams, aboveGround));
            BurntGrams += grams;
        }
        if (particles)
        {
            engine.Presentation.EmitParticles(ParticleEffects.MuzzleFlash(muzzle, direction, ++particleSeed, flashLength));
            engine.Presentation.EmitParticles(ParticleEffects.MuzzleSparks(muzzle, direction, ++particleSeed, flashLength, (uint)(12 + 24 * flashLength)));
        }
        if (light)
        {
            flashes[nextLight] = (muzzle + direction * (flashLength * 0.4f), 55f * flashLength * flashLength, 8f + 8f * flashLength, FlashSeconds);
            nextLight = (nextLight + 1) % FlashLightCount;
        }
    }

    internal void Puff(Vector3 at, Vector3 direction, float grams)
    {
        if (!smokeEnabled) return;
        float aboveGround = MathF.Max(at.Y - FieldLand.MeshHeight(at.X, at.Z), 0.1f);
        queuedShots.Add(new PowderShot(at, direction, grams, aboveGround));
        BurntGrams += grams;
    }

    internal void Strike(Vector3 at, float size)
    {
        engine.Presentation.EmitParticles(ParticleEffects.Impact(at, Vector3.UnitY, ++particleSeed, size));
    }

    internal void Step(float seconds)
    {
        if (queuedShots.Count > 0)
        {
            engine.PowderSmoke.Fire(new PowderShotsRequest(queuedShots.ToArray()));
            queuedShots.Clear();
        }
        for (int i = 0; i < FlashLightCount; i++)
        {
            if (flashes[i].Left <= 0f) continue;
            flashes[i].Left = MathF.Max(0f, flashes[i].Left - seconds);
            engine.Graphics.UpdateLight(new LightUpdateRequest(lights[i], MakeLight(i)));
        }
    }

    internal void RefreshCloudCount()
    {
        if (!smokeEnabled)
        {
            CloudCount = 0;
            return;
        }
        int count = engine.PowderSmoke.Read().Length;
        CloudCount = count;
        if (count > PeakCloudCount) PeakCloudCount = count;
        if (count >= 384) HitCloudCap = true;
    }

    /// <summary>Zero-allocation batched transmittance query along <paramref name="count"/> lines.</summary>
    internal void ReadAlongBatch(PowderSmokeLine[] lines, int count, float[] results)
    {
        if (count <= 0) return;
        if (!smokeEnabled)
        {
            Array.Fill(results, 1f, 0, count);
            return;
        }
        engine.PowderSmoke.ReadAlong(new PowderSmokeLinesRequest(lines.AsMemory(0, count)), results.AsMemory(0, count));
    }

    private LightRequest MakeLight(int i)
    {
        (Vector3 at, float strength, float reach, float left) = flashes[i];
        float share = left > 0f ? MathF.Pow(Math.Clamp(left / FlashSeconds, 0f, 1f), 2.2f) : 0f;
        return new LightRequest(lightIds[i], false, 0, new LightDescriptor(
            LightKind.Point, FlashColor, strength * share, share > 0f, at, Vector3.UnitY, true, MathF.Max(reach, 1f), 2f, 0, 0, LightShadowIntent.Disabled));
    }

    public void Dispose()
    {
        foreach (Light light in lights) light.Dispose();
    }
}
