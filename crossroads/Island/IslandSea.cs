using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Options;

namespace Crossroads.Island;

/// <summary>
/// The sea about an island as the Engine makes it: its waves come from the wind and from far off, die out in the shallows and break on the
/// beach. It has the ground from the <see cref="IslandCoast"/>, stands at the height that <see cref="IslandLand.Sea"/> says, and leaves the
/// rivers and lakes to the ground they are drawn with.
/// </summary>
internal sealed class IslandSea : IDisposable
{
    /// <summary>
    /// Whether the sea has waves. They take a graphics card that computes them, and time on it. Without them the sea is drawn as the lakes
    /// are, and lies still.
    /// </summary>
    internal static readonly ToggleOption Waves = new("seaWaves", "Waves on the sea", start: true)
    {
        Tab = "video",
        Description = "The sea about an island moves and breaks on the beach. Without waves it lies still and costs less.",
    };

    /// <summary>The way the wind blows, which is that of the clouds (<see cref="Scenes.DaySky"/>), in metres a second.</summary>
    private static readonly Vector2 Wind = new(5.5f, 2.4f);

    private readonly IEngineContext engine;
    private readonly Ocean ocean;
    private readonly Vector3[] at = new Vector3[1];
    // The time of the steps that were played, on the sea's own clock, and what that clock said last.
    private double played, clock = double.NaN;

    internal IslandSea(IEngineContext engine, IslandLand land, IslandCoast coast)
    {
        this.engine = engine;
        IOceanService oceans = engine.Ocean;
        float radius = (float)land.Grid.Radius;
        ocean = oceans.Create(new OceanCreateRequest(land.Seed, IslandLand.SeaDepth, oceans.PresetConditions(OceanPreset.OpenSwell) with
        {
            Wind = Wind, Fetch = 40_000, SwellHeight = .9f, SwellPeriod = 8, SwellDirection = Vector2.Normalize(Wind),
        }, new Vector3(0, IslandLand.Sea, 0)));
        oceans.SetCoast(new OceanCoastRequest(ocean, new Vector2(-radius, -radius), IslandCoast.Spacing, (uint)coast.Side, (uint)coast.Side, coast.Bed, ReadOnlyMemory<float>.Empty, coast.Share));
        Show();
    }

    /// <summary>The Engine shows one sea, which is the last it was told of.</summary>
    internal void Show() => engine.Ocean.Show(ocean, engine.Ocean.PresetLook(OceanWater.Temperate));

    /// <summary>
    /// The sea at a point, in the step that comes. The Engine's clock stands still within an update, and altogether where nobody draws the
    /// sea, as when the game is played in words. The steps go on all the same, so they are counted from what it said last.
    /// </summary>
    internal OceanSample At(Vector3 point)
    {
        double now = engine.Ocean.Read(ocean).Time;
        if (now != clock) (clock, played) = (now, now);
        at[0] = point;
        return engine.Ocean.Sample(new OceanSampleRequest(ocean, at, (float)(played - now))).Span[0];
    }

    /// <summary>One more step was played.</summary>
    internal void Passed(float seconds) => played += seconds;

    public void Dispose() => ocean.Dispose();
}
