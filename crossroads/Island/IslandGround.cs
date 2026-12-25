using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Heightfields;
using RustyWorlds.Land;
using RustyWorlds.Walking;

namespace Crossroads.Island;

/// <summary>
/// An island in the scene: the ground and the water that the Engine draws, and the ground it makes solid, all from one
/// <see cref="IslandLand"/>. Both follow the player and load on the Engine's workers. Near the player they have the same cells, so
/// that one stands on what one sees.
/// </summary>
internal sealed class IslandGround : IDisposable
{
    private const uint TileCells = 32;

    /// <summary>How wide the cells of the ground are about the player, how far off it is solid, and how far it has to be solid before the world goes on, in metres.</summary>
    internal const float Cell = 1, SolidTo = 96, SolidFor = 48;

    /// <summary>The ground is drawn in cells of 1 m near the player, of 4 m further off, and of 32 m as far as one sees.</summary>
    private static readonly HeightfieldRing[] Rings = [new(Cell, 64), new(4, 400), new(32, 6000)];

    private const int TilesAtOnce = 12;

    private readonly IEngineContext engine;
    private readonly Material earth, water;
    private readonly Heightfield drawn;
    private readonly HeightfieldCollider solid;
    private readonly HeightfieldStreamer draws;
    private readonly HeightfieldColliderStreamer sets;

    internal IslandGround(IEngineContext engine, SpatialSession session, IslandLand land)
    {
        this.engine = engine;
        Land = land;
        Color white = new(1, 1, 1, 1);
        earth = engine.Graphics.CreateMaterial(new MaterialRequest(white, default, 1, white, Vector3.Zero, 0, false));
        water = engine.Graphics.CreateMaterial(new MaterialRequest(new Color(1, 1, 1, .4f), default, .08f, white, Vector3.Zero, 0, true, MaterialAlphaMode.Blend, 0) with
        {
            Water = new MaterialWater(ShallowColor: Color.FromSrgb(.42f, .68f, .66f), DeepColor: Color.FromSrgb(.07f, .25f, .38f), DepthScale: 2.2f, ShorelineWidth: .15f, FoamThreshold: .6f,
                FoamScroll: new(.03f, .02f), NormalScrollA: new(.04f, .03f), NormalScrollB: new(-.02f, .035f), WaveScale: 3, default, default),
        });
        drawn = engine.Heightfield.Create(new HeightfieldCreateRequest(TileCells, Rings, new HeightfieldMaterial[] { new(0, earth) }, RenderLayer.Scene, Vector3.Zero, 1,
            HeightfieldFocus.At(land.Start.X, land.Start.Z)) { Water = water });
        solid = engine.Spatial.CreateHeightfieldCollider(new(session, TileCells, Cell, SolidTo, default));
        draws = new HeightfieldStreamer(engine.Heightfield, drawn, land.Drawn, TilesAtOnce);
        sets = new HeightfieldColliderStreamer(engine.Spatial, solid, land.Solid, TilesAtOnce);
    }

    internal IslandLand Land { get; }

    /// <summary>
    /// Has the ground load that the player will come to, and draws the ground about whoever looks. What is asked for here is there in one
    /// of the next updates.
    /// </summary>
    /// <param name="feet">Where the player stands. There the ground is solid.</param>
    /// <param name="eyes">From where it is seen: over the player, or where the view flies about without them.</param>
    internal void Follow(Vector3 feet, Vector3 eyes)
    {
        engine.Heightfield.SetFocus(new(drawn, HeightfieldFocus.At(eyes.X, eyes.Z)));
        engine.Spatial.SetHeightfieldColliderFocuses(new(solid, new HeightfieldColliderFocus[] { new(feet.X, feet.Z) }));
        sets.Update();
        draws.Update();
    }

    /// <summary>Whether the ground about a point is solid as far as anybody there walks and sees.</summary>
    internal bool Carries(Vector3 feet) => engine.Spatial.ReadHeightfieldCollider(new(solid, feet.X, feet.Z, SolidFor)).Ready;

    /// <summary>Whether all of the ground is drawn, as far as one sees.</summary>
    internal bool IsDrawn => engine.Heightfield.Read(drawn) is { PendingTiles: 0, ResidentTiles: > 0 };

    /// <summary>For a test: in which of its rings the ground is drawn under a point, 0 for the finest, or null where none is.</summary>
    internal uint? RingUnder(Vector3 eyes) => engine.Heightfield.Pick(new(drawn, eyes with { Y = 5000 }, -Vector3.UnitY, 0)) is { Hit: true, Ring: var ring } ? ring : null;

    public void Dispose()
    {
        draws.Dispose();
        sets.Dispose();
        drawn.Dispose();
        solid.Dispose();
        water.Dispose();
        earth.Dispose();
    }
}

/// <summary>
/// Nobody walks where they would have to swim. The land knows how high its lakes stand by its own squares, so each is closed with one
/// box from the bottom up to as far under the surface as one can wade, and the sea with one more.
/// </summary>
internal sealed class DeepWater : IGridCells
{
    private const float Bottom = -1000;

    /// <summary>The island whose water it is.</summary>
    internal IslandLand? Land { get; set; }

    public ulong Revision => Land is null ? 0 : Land.Seed + 1;

    public void AddTo(GridCells cells)
    {
        if (Land is null) return;
        Vector3 low = cells.Middle(cells.First.X, cells.First.Z), high = cells.Middle(cells.End.X, cells.End.Z);
        cells.Closed(low with { Y = Bottom }, high with { Y = IslandLand.Sea - IslandLand.Wades });
        LandGrid grid = Land.Grid;
        for (double z = Square(low.Z); z < high.Z; z += grid.Spacing)
            for (double x = Square(low.X); x < high.X; x += grid.Spacing)
                if (Land.Map.At(x + grid.Spacing / 2, z + grid.Spacing / 2).LakeSurface is var level && !double.IsNegativeInfinity(level))
                    cells.Closed(new((float)x, Bottom, (float)z), new((float)(x + grid.Spacing), (float)level - IslandLand.Wades, (float)(z + grid.Spacing)));

        // Where the land's square that has a point in it begins.
        double Square(double at) => Math.Floor((at + grid.Radius) / grid.Spacing) * grid.Spacing - grid.Radius;
    }
}
