using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.VegetationTiles;
using RustyWorlds.Land;

namespace Crossroads.Island;

/// <summary>What all islands' plants look like. It is loaded once, when the first island is drawn.</summary>
internal sealed class PlantLooks : IDisposable
{
    /// <summary>The wind goes the way of the clouds.</summary>
    private static readonly Vector2 Wind = Vector2.Normalize(new(7, 3));

    private readonly IEngineContext engine;
    private readonly Material green;
    private readonly MeshResource clump;

    internal PlantLooks(IEngineContext engine)
    {
        this.engine = engine;
        Standing = PlantLook.All(engine);
        Color white = new(1, 1, 1, 1);
        green = engine.Graphics.CreateMaterial(new MaterialRequest(white, default, 1, white, Vector3.Zero, 0, false) with { WindBend = .08f, WindFlutter = .06f });
        clump = engine.Graphics.CreateMeshResource(Clump(green));
        Grass = engine.Graphics.CreateMeshAppearance(clump);
    }

    internal void HaveWind(bool blows) => engine.CameraView.SetWind(blows ? new(Wind, .5f, .5f) : default);

    internal PlantLook[] Standing { get; }
    internal Appearance Grass { get; }

    /// <summary>
    /// A clump of blades, thin at the top, which is what the wind moves. They are lit as the ground is under them, so that the grass goes
    /// over into the ground where it ends.
    /// </summary>
    private static MeshResourceCreateRequest Clump(Material green)
    {
        const int Blades = 9;
        const float High = .36f, Wide = .032f, Apart = .24f;
        List<Vector3> places = [];
        List<Color> moves = [];
        List<uint> indices = [];
        for (int blade = 0; blade < Blades; blade++)
        {
            (float z, float x) = MathF.SinCos(blade * MathF.Tau * .382f);
            float out1 = Apart * MathF.Sqrt((blade + .5f) / Blades), tall = High * (.65f + .35f * ((blade * 4 + 1) % Blades) / (Blades - 1f));
            Vector3 foot = new(x * out1, 0, z * out1), across = new Vector3(-z, 0, x) * (Wide / 2);
            uint first = (uint)places.Count;
            places.AddRange([foot - across, foot + across, foot + new Vector3(x * .12f, tall, z * .12f)]);
            // The darker foot is in the shade of the blades beside it.
            moves.AddRange([new(.7f, .7f, .7f, 0), new(.7f, .7f, .7f, 0), new(1.12f, 1.12f, 1.12f, 1)]);
            // Each blade has two faces, for the back of a single one would be lit from below.
            indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 1]);
        }
        Vector3[] up = new Vector3[places.Count];
        Array.Fill(up, Vector3.UnitY);
        return new(places.ToArray(), up, new Vector2[places.Count], moves.ToArray(), indices.ToArray(), new MeshGroup[] { new(0, 0, (uint)indices.Count) }, new MeshMaterialBinding[] { new(0, green) });
    }

    public void Dispose()
    {
        Grass.Dispose();
        clump.Dispose();
        green.Dispose();
        foreach (PlantLook look in Standing) look.Dispose();
    }
}

/// <summary>
/// An island's plants as the Engine draws them about whoever looks: trees and shrubs as far as one sees, and grass close by. They come
/// when they come, and nobody waits for them. Which stands where is up to <see cref="IslandPlants"/>.
/// </summary>
internal sealed class IslandWoods : IDisposable
{
    /// <summary>How far off the last trees and the last grass are drawn, in metres.</summary>
    internal const float TreesTo = 5000, GrassTo = 60;

    /// <summary>Large squares for what is seen from afar, small ones for grass, whose cells are those of the ground close by.</summary>
    private const double Wood = 128, Lawn = 16;
    private const uint WoodCells = 8, LawnCells = 16;

    /// <summary>
    /// The heights in pixels, on a screen of so many lines, from which on a tree is drawn as its lighter mesh, as a picture of itself and as
    /// a small one, and the size in a shadow's picture from which on its shadow is that of a picture.
    /// </summary>
    private const float Lines = 1080, AsLighter = 420, AsPicture = 130, AsSmall = 40, ShadowOfPicture = 48;

    /// <summary>How many squares are worked out in one update on a page in the browser, each in one or two milliseconds. The player walks about meanwhile, so more of them would be felt.</summary>
    private const int TilesOnAPage = 8;

    private const uint Trees = 1_000_000, Clumps = 200_000;

    /// <summary>How many clumps of grass grow on a square metre where it is closest, and that many metres a tree is let into the ground, for its foot is on a slope.</summary>
    private const float Closest = 7, IntoTheGround = .12f;

    private readonly IEngineContext engine;
    private readonly VegetationField woods, lawns;
    private readonly VegetationStreamer plants, blades;

    internal IslandWoods(IEngineContext engine, PlantLooks looks, IslandLand land, Vector3 eyes)
    {
        this.engine = engine;
        Land = land;
        VegetationFocus about = VegetationFocus.At(eyes.X, eyes.Y, eyes.Z);
        woods = engine.Vegetation.Create(new VegetationFieldCreateRequest(default, Wood, WoodCells, about));
        foreach (PlantLook look in looks.Standing)
        {
            engine.Vegetation.SetLayer(new VegetationLayerRequest(woods, (uint)look.Of, look.Own, default(OptionalMaterial), 0, TreesTo) with
            {
                Fade = TreesTo * .1f, TintLow = new(.82f, .86f, .8f), TintHigh = new(1.12f, 1.08f, 1), MaximumInstances = Trees, CastsShadows = true,
            });
            engine.Vegetation.SetLayerDetail(new VegetationLayerDetailRequest(woods, (uint)look.Of, new[]
            {
                VegetationLod.MeshAt(look.Lighter, VegetationLod.Shown(AsLighter, Lines)),
                VegetationLod.ImpostorAt(look.Own, VegetationLod.Shown(AsPicture, Lines), VegetationCards.Standard),
                VegetationLod.ImpostorAt(look.Own, VegetationLod.Shown(AsSmall, Lines), VegetationCards.Far),
            }, 10) with
            {
                Casters = new[]
                {
                    // Any size at all, down to that of the pictures.
                    VegetationCaster.Mesh(look.Shadow, 1_000_000) with { Material = look.ShadowPaint },
                    VegetationCaster.ImpostorOf(look.Own, ShadowOfPicture, VegetationCards.Far),
                },
            });
        }
        lawns = engine.Vegetation.Create(new VegetationFieldCreateRequest(default, Lawn, LawnCells, about));
        // Each kind of country has grass in the colour of its ground.
        foreach (Biome country in Enum.GetValues<Biome>())
        {
            Color ground = IslandLand.ColorOf(country);
            Vector3 color = new(ground.R, ground.G, ground.B);
            engine.Vegetation.SetLayer(new VegetationLayerRequest(lawns, (uint)country, looks.Grass, default(OptionalMaterial), Closest, GrassTo) with
            {
                Grounds = VegetationLayerRequest.Ground(Class(country)), TintLow = color * .85f, TintHigh = color * 1.2f, ScaleMin = .7f, ScaleMax = 1.35f,
                SlopeLimitDegrees = 45, Align = .5f, Seed = (uint)land.Seed, MaximumInstances = Clumps, Fade = GrassTo * .4f,
            });
        }
        plants = new VegetationStreamer(engine.Vegetation, woods, new Standing(land), commitsPerUpdate: 24, maxInFlight: IslandGround.Ahead(TilesOnAPage));
        blades = new VegetationStreamer(engine.Vegetation, lawns, new Growing(land), maxInFlight: IslandGround.Ahead(TilesOnAPage));
    }

    internal IslandLand Land { get; }

    /// <summary>Whether everything stands there that is to be seen from here.</summary>
    internal bool IsDrawn => Done(engine.Vegetation.Read(woods)) && Done(engine.Vegetation.Read(lawns));

    /// <summary>How many trees and shrubs there are to draw now, and how many clumps of grass.</summary>
    internal (ulong Plants, ulong Clumps) Count => (engine.Vegetation.Read(woods).Instances, engine.Vegetation.Read(lawns).Instances);

    private static bool Done(in VegetationReadout read) => read is { PendingTiles: 0, Deferred: 0, Tiles: > 0 };

    /// <summary>Has the plants stand about whoever looks. Those further on come in one of the next updates.</summary>
    internal void Follow(Vector3 eyes)
    {
        VegetationFocus about = VegetationFocus.At(eyes.X, eyes.Y, eyes.Z);
        engine.Vegetation.SetFocus(new(woods, about));
        engine.Vegetation.SetFocus(new(lawns, about));
        blades.Update();
        plants.Update();
    }

    internal void Show(bool shown)
    {
        engine.Vegetation.SetVisible(new(woods, shown));
        engine.Vegetation.SetVisible(new(lawns, shown));
    }

    /// <summary>Grass grows only on ground that has the class of its country. None has the class 0.</summary>
    private static uint Class(Biome country) => (uint)country + 1;

    /// <summary>A square's points, with one more on each side, which is what the Engine wants the heights for.</summary>
    private static GroundPatch Points(VegetationTileRequest tile)
    {
        int side = (int)tile.TileCells + 3;
        return new(tile.SampleX(-1), tile.SampleZ(-1), tile.CellSize, side, side);
    }

    /// <summary>The trees and shrubs of one square.</summary>
    private sealed class Standing(IslandLand land) : IVegetationSampler
    {
        public void Sample(VegetationTileRequest tile, VegetationTileSamples samples)
        {
            GroundPatch points = Points(tile);
            double[] heights = new double[points.Count];
            land.Fill(points, heights);
            for (int at = 0; at < heights.Length; at++) samples.SetHeight(at % points.Columns - 1, at / points.Columns - 1, (float)heights[at]);
            foreach (Plant plant in land.Plants.In(tile.OriginX, tile.OriginZ, tile.TileCells * tile.CellSize))
                samples.Records.Add(new((uint)plant.Kind, new((float)(plant.Foot.X - tile.OriginX), plant.Foot.Y - IntoTheGround, (float)(plant.Foot.Z - tile.OriginZ)), plant.Yaw, plant.Scale));
        }
    }

    /// <summary>The grass of one square: of which country it is and how closely it grows. The Engine sets the clumps itself.</summary>
    private sealed class Growing(IslandLand land) : IVegetationSampler
    {
        public void Sample(VegetationTileRequest tile, VegetationTileSamples samples)
        {
            GroundPatch points = Points(tile);
            WalkedSpot[] spots = new WalkedSpot[points.Count];
            land.Fill(points, spots);
            for (int row = -1; row <= tile.TileCells + 1; row++)
                for (int column = -1; column <= tile.TileCells + 1; column++)
                {
                    ref readonly WalkedSpot at = ref spots[(row + 1) * points.Columns + column + 1];
                    samples.SetHeight(column, row, (float)at.Height);
                    if (row < 0 || column < 0 || row > tile.TileCells || column > tile.TileCells) continue;
                    (Biome country, double close) = IslandPlants.Grass(at, points.X(column + 1), points.Z(row + 1));
                    samples.SetGround(column, row, Class(country));
                    samples.SetCover(column, row, (float)close);
                }
        }
    }

    public void Dispose()
    {
        plants.Dispose();
        blades.Dispose();
        woods.Dispose();
        lawns.Dispose();
    }
}
