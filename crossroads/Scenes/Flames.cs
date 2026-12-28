using System.Numerics;
using Rusty.Engine;

namespace Crossroads.Scenes;

/// <summary>The light that torches and lanterns throw about them. Of more than there is room for, the nearest shine.</summary>
internal sealed class Flames : IDisposable
{
    private const int Most = 4;
    private static readonly Vector3 Warm = new(1, .72f, .38f);

    private readonly IEngineContext engine;
    private readonly (ulong Id, Light Light)[] lights = new (ulong, Light)[Most];
    private readonly Vector3?[] shown = new Vector3?[Most];

    internal Flames(IEngineContext engine)
    {
        this.engine = engine;
        for (int i = 0; i < Most; i++)
        {
            ulong id = BoxWorld.NextLight();
            lights[i] = (id, engine.Graphics.CreateLight(new LightRequest(id, false, 0, Of(null))));
        }
    }

    /// <param name="at">Where they burn. It is sorted by how near they are.</param>
    /// <param name="from">From where one looks.</param>
    internal void Show(List<Vector3> at, Vector3 from)
    {
        if (at.Count > Most) at.Sort((one, other) => Vector3.DistanceSquared(one, from).CompareTo(Vector3.DistanceSquared(other, from)));
        for (int i = 0; i < Most; i++)
        {
            Vector3? now = i < at.Count ? at[i] : null;
            if (now == shown[i]) continue;
            engine.Graphics.UpdateLight(new(lights[i].Light, new LightRequest(lights[i].Id, false, 0, Of(shown[i] = now))));
        }
    }

    private static LightDescriptor Of(Vector3? at) =>
        new(LightKind.Point, Warm, at is null ? 0 : 6, at is not null, at ?? default, Vector3.Zero, true, 9, 2, 0, 0, LightShadowIntent.Disabled);

    public void Dispose() { foreach (var (_, light) in lights) light.Dispose(); }
}
