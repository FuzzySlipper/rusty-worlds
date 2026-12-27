using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Heightfields;
using RustyWorlds.Land;
using RustyWorlds.Walking;

namespace Crossroads.Island;

/// <summary>
/// An island in the scene: the ground and the water that the Engine draws, and the ground it makes solid, all from one
/// <see cref="IslandLand"/>. Rivers and lakes are drawn with the ground, and so is the sea when it has no waves (<see cref="IslandSea"/>).
/// The ground that is drawn and the solid one follow the player and load on the Engine's workers. Near the player they have the same cells, so
/// that one stands on what one sees.
/// </summary>
internal sealed class IslandGround : IDisposable
{
    private const uint TileCells = 32;

    /// <summary>How wide the cells of the ground are about the player, how far off it is solid, and how far it has to be solid before the world goes on, in metres.</summary>
    internal const float Cell = 1, SolidTo = 96, SolidFor = 48;

    /// <summary>
    /// The ground is drawn in cells of 1 m near the player, of 4 m further off, and of <see cref="FarCell"/> as far as one sees. Those are too
    /// wide for a river's bed. There a picture shows where it runs (<see cref="IslandRivers"/>).
    /// </summary>
    private static readonly HeightfieldRing[] Rings = [new(Cell, 64), new(4, 400), new(FarCell, SeesTo)];
    internal const float FarCell = 32;
    private const float SeesTo = 6000;

    private const int TilesAtOnce = 12;

    /// <summary>
    /// How many tiles are worked out at a time, or 0 for as many as the Engine takes, which is two for each processor. A page in the browser counts as one
    /// processor, and two in every update would have the thousands of an island take the better part of a minute there.
    /// </summary>
    internal static int Ahead(int onAPage) => OperatingSystem.IsBrowser() ? onAPage : 0;

    private readonly IEngineContext engine;
    private readonly IslandCoast coast;
    private readonly RenderResource ripples, foam, rivers;
    private readonly Material earth, farEarth, water;
    private readonly Heightfield drawn;
    private readonly IslandLand.Tiles tiles;
    private readonly HeightfieldCollider solid;
    private readonly HeightfieldStreamer draws;
    private readonly HeightfieldColliderStreamer sets;

    /// <param name="rivers">What <see cref="IslandRivers.Picture"/> has made of the land.</param>
    internal IslandGround(IEngineContext engine, SpatialSession session, IslandLand land, IslandCoast coast, byte[] rivers)
    {
        (this.engine, this.coast, Land) = (engine, coast, land);
        Color white = new(1, 1, 1, 1);
        MaterialRequest plain = new(white, default, 1, white, Vector3.Zero, 0, false);
        earth = engine.Graphics.CreateMaterial(plain);
        this.rivers = Picture("rivers.png", rivers, TextureWrap.Clamp, TextureColorSpace.Srgb);
        farEarth = engine.Graphics.CreateMaterial(plain with { Texture = new(this.rivers), TextureScale = new((float)(1 / IslandRecipe.Size)), TextureOffset = new(.5f) });
        (ripples, foam) = (Picture("ripples.png"), Picture("foam.png"));
        // The bed shows through the shallows and is lost in deep water. Ripples from a picture blur with distance, as made ones don't.
        water = engine.Graphics.CreateMaterial(new MaterialRequest(new Color(1, 1, 1, .12f), default, .08f, white, Vector3.Zero, 0, true, MaterialAlphaMode.Blend, 0) with
        {
            NormalMap = new(ripples), NormalScale = .5f,
            Water = new MaterialWater(ShallowColor: Color.FromSrgb(.40f, .60f, .55f), DeepColor: Color.FromSrgb(.07f, .23f, .28f), DepthScale: 7, ShorelineWidth: .06f, FoamThreshold: .62f,
                FoamScroll: new(.02f, .015f), NormalScrollA: new(.035f, .02f), NormalScrollB: new(-.02f, .03f), WaveScale: 4, new(foam), new(ripples),
                AbsorptionColor: new Color(.42f, .74f, .68f, 1), AbsorptionDistance: 3, Refraction: .35f),
        });
        drawn = engine.Heightfield.Create(new HeightfieldCreateRequest(TileCells, Rings, new HeightfieldMaterial[] { new(0, earth), new(1, farEarth) }, RenderLayer.Scene, Vector3.Zero, 1,
            HeightfieldFocus.At(land.Start.X, land.Start.Z)) { Water = water });
        solid = engine.Spatial.CreateHeightfieldCollider(new(session, TileCells, Cell, SolidTo, default));
        tiles = land.Drawn(coast);
        draws = new HeightfieldStreamer(engine.Heightfield, drawn, tiles, TilesAtOnce, Ahead(TilesAtOnce));
        sets = new HeightfieldColliderStreamer(engine.Spatial, solid, land.Solid, TilesAtOnce, Ahead(TilesAtOnce));
    }

    /// <summary>One of the pictures that <c>water-pictures.py</c> makes, which are in the program itself.</summary>
    private RenderResource Picture(string name)
    {
        using Stream from = typeof(IslandGround).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"There is no picture {name}.");
        byte[] bytes = new byte[from.Length];
        from.ReadExactly(bytes);
        return Picture(name, bytes, TextureWrap.Repeat, TextureColorSpace.Linear);
    }

    private RenderResource Picture(string name, byte[] bytes, TextureWrap wrap, TextureColorSpace space)
    {
        using ContentReference picture = engine.Content.AdmitReference(new(name, bytes, ReadOnlyMemory<ContentSourceFile>.Empty));
        return engine.Graphics.OpenResourceFromContent(new(picture, TextureFilter.Linear, wrap, space)).Handle;
    }

    internal IslandLand Land { get; }

    /// <summary>The sea with its waves, or null while it lies still.</summary>
    internal IslandSea? Sea { get; private set; }

    /// <summary>Has the sea move, or lie still and be drawn with the ground.</summary>
    internal void HaveWaves(bool waves)
    {
        if (waves == Sea is not null) return;
        Sea?.Dispose();
        Sea = waves ? new IslandSea(engine, Land, coast) : null;
        tiles.WithSea = !waves;
        double all = Land.Grid.Radius + 2 * SeesTo;
        engine.Heightfield.Invalidate(new(drawn, -all, -all, all, all));
    }

    /// <summary>
    /// Has the ground load that the player will come to, and draws the ground about whoever looks. What is asked for here is there in one
    /// of the next updates.
    /// </summary>
    /// <param name="feet">Where the player stands. There the ground is solid.</param>
    /// <param name="eyes">From where it is seen: over the player, or where the view flies about without them. Null where nobody sees it, and then nothing is drawn.</param>
    internal void Follow(Vector3 feet, Vector3? eyes)
    {
        engine.Spatial.SetHeightfieldColliderFocuses(new(solid, new HeightfieldColliderFocus[] { new(feet.X, feet.Z) }));
        sets.Update();
        if (eyes is not Vector3 from) return;
        engine.Heightfield.SetFocus(new(drawn, HeightfieldFocus.At(from.X, from.Z)));
        draws.Update();
    }

    /// <summary>Whether the ground about a point is solid as far as anybody there walks and sees.</summary>
    internal bool Carries(Vector3 feet) => engine.Spatial.ReadHeightfieldCollider(new(solid, feet.X, feet.Z, SolidFor)).Ready;

    /// <summary>What of the ground is drawn, and whether that is all of it, as far as one sees.</summary>
    internal HeightfieldReadout Drawn => engine.Heightfield.Read(drawn);
    internal bool IsDrawn => Drawn is { PendingTiles: 0, ResidentTiles: > 0 };

    /// <summary>For a test: in which of its rings the ground is drawn under a point, 0 for the finest, or null where none is.</summary>
    internal uint? RingUnder(Vector3 eyes) => engine.Heightfield.Pick(new(drawn, eyes with { Y = 5000 }, -Vector3.UnitY, 0)) is { Hit: true, Ring: var ring } ? ring : null;

    public void Dispose()
    {
        Sea?.Dispose();
        draws.Dispose();
        sets.Dispose();
        drawn.Dispose();
        solid.Dispose();
        water.Dispose();
        earth.Dispose();
        farEarth.Dispose();
        ripples.Dispose();
        foam.Dispose();
        rivers.Dispose();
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
