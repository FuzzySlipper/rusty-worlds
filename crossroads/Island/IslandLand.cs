using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Heightfields;
using RustyWorlds.Land;
using RustyWorlds.Walking;

namespace Crossroads.Island;

/// <summary>
/// One island, and the only place that says how its ground lies, what colour it has and how high the water stands. The ground that is
/// drawn, the ground one stands on and every word about it ask here. It is made once from its seed and never changes, so several
/// threads may ask at once.
/// </summary>
internal sealed class IslandLand
{
    /// <summary>How high the sea stands, and how deep a person can wade, in metres.</summary>
    internal const float Sea = 2, Wades = 1.2f;

    /// <summary>The sand reaches this far up from the sea, and thins out over so much more.</summary>
    private const double SandTo = 3.4, SandThins = 1.6;

    /// <summary>The small bumps between the land's points: over how many metres, and how high at most.</summary>
    private const double Hummock = 26, HummockHeight = 1.3, Lump = 8, LumpHeight = .35;

    private const ulong HummockSalt = 0xA24BAED4963EE407UL, LumpSalt = 0x9FB21C651E98DF25UL, ShadeSalt = 0xD6E8FEB86659FD93UL;

    private readonly double[] red, green, blue;

    private IslandLand(ulong seed)
    {
        Seed = seed;
        Map = IslandRecipe.Make(seed);
        LandFields fields = Map.Fields;
        (red, green, blue) = (new double[Grid.Count], new double[Grid.Count], new double[Grid.Count]);
        for (int i = 0; i < Grid.Count; i++)
        {
            Color color = ColorOf(Biomes.Of(fields.Temperature[i], fields.Moisture[i], 0, new()));
            (red[i], green[i], blue[i]) = (color.R, color.G, color.B);
        }
        Ways = new IslandWays(this);
        Places = new IslandPlaces(this);
        (Start, StartYaw) = Places.Outlook();
    }

    /// <summary>The island with this number, always the same.</summary>
    internal static IslandLand Make(ulong seed) => new(seed);

    internal ulong Seed { get; }
    internal LandMap Map { get; }
    internal LandGrid Grid => Map.Fields.Grid;
    internal IslandWays Ways { get; }
    internal IslandPlaces Places { get; }

    /// <summary>Where one begins: dry, level, and with a view. The way one looks is in radians.</summary>
    internal Vector3 Start { get; }
    internal float StartYaw { get; }

    /// <summary>How high the ground is, under water too.</summary>
    internal double Height(double x, double z) => Raised(Map.At(x, z), x, z);

    /// <summary>The point of the ground there.</summary>
    internal Vector3 On(double x, double z) => new((float)x, (float)Height(x, z), (float)z);

    /// <summary>How deep the water is there, or how far the ground stands above it, as a negative number.</summary>
    internal double Depth(double x, double z)
    {
        Ground land = Map.At(x, z);
        return LevelOf(land) - Raised(land, x, z);
    }

    /// <summary>How high the water stands there: a river's or a lake's, where the point is in one's bed, and otherwise the sea's.</summary>
    internal double Level(double x, double z) => LevelOf(Map.At(x, z));

    /// <summary>What kind of country it is there, in words that go after "you are".</summary>
    internal string Country(double x, double z)
    {
        Ground land = Map.At(x, z);
        double height = Raised(land, x, z);
        if (LevelOf(land) > height) return land.InLake ? "in a lake" : land.InRiver ? "in a river" : "in the sea";
        if (height < SandTo && !land.InRiver) return "on the beach";
        return Biomes.Of(land.Temperature, land.Moisture, land.Rock, new()) switch
        {
            Biome.IceField => "on ice",
            Biome.Tundra => "on the tundra",
            Biome.BorealForest => "in cold woodland",
            Biome.ColdSteppe => "on cold steppe",
            Biome.TemperateForest => "in woodland",
            Biome.Grassland => "on grassland",
            Biome.Shrubland => "in scrubland",
            Biome.Desert => "in dry sandy country",
            Biome.Rainforest => "in wet hot country",
            _ => "on bare rock",
        };
    }

    /// <summary>The bumps are a game's own. The land says how rough a place may be, and beside a river that is not at all.</summary>
    private double Raised(in Ground land, double x, double z)
    {
        double rough = land.Uneven * LandNoise.Ease(Sea, Sea + 5, land.Elevation);
        return rough <= 0 ? land.Elevation : land.Elevation + rough
            * (HummockHeight * LandNoise.Gradient(Seed ^ HummockSalt, x / Hummock, z / Hummock) + LumpHeight * LandNoise.Gradient(Seed ^ LumpSalt, x / Lump, z / Lump));
    }

    private static double LevelOf(in Ground land) => Math.Max(Sea, Math.Max(land.RiverSurface, land.LakeSurface));

    /// <summary>What the Engine asks of a tile of ground. Heights alone are enough for the ground one stands on.</summary>
    internal IHeightfieldSampler Drawn => new Tiles(this, heightsOnly: false);
    internal IHeightfieldSampler Solid => new Tiles(this, heightsOnly: true);

    private sealed class Tiles(IslandLand land, bool heightsOnly) : IHeightfieldSampler
    {
        public void Sample(HeightfieldTileRequest tile, HeightfieldTileSamples samples)
        {
            int cells = (int)tile.TileCells, side = cells + 3;
            float[] levels = heightsOnly ? [] : new float[side * side];
            for (int j = -1; j <= cells + 1; j++)
                for (int i = -1; i <= cells + 1; i++)
                {
                    double x = tile.OriginX + i * tile.CellSize, z = tile.OriginZ + j * tile.CellSize;
                    Ground at = land.Map.At(x, z);
                    float height = (float)land.Raised(at, x, z);
                    samples.SetHeight(i, j, height);
                    if (heightsOnly) continue;
                    double level = LevelOf(at);
                    levels[(j + 1) * side + i + 1] = level > height ? (float)level : float.NaN;
                    if (i >= 0 && j >= 0 && i <= cells && j <= cells) samples.SetColor(i, j, land.ColorAt(at, height, level, x, z));
                }
            if (heightsOnly) return;
            // Each water's level goes on for one point over its bank, so that the ground and not the grid says where it ends.
            for (int j = -1; j <= cells + 1; j++)
                for (int i = -1; i <= cells + 1; i++)
                {
                    float level = levels[(j + 1) * side + i + 1];
                    if (float.IsNaN(level))
                        for (int b = Math.Max(-1, j - 1); b <= Math.Min(cells + 1, j + 1); b++)
                            for (int a = Math.Max(-1, i - 1); a <= Math.Min(cells + 1, i + 1); a++)
                                if (levels[(b + 1) * side + a + 1] is var beside && (float.IsNaN(level) || beside > level)) level = beside;
                    if (!float.IsNaN(level)) samples.SetWaterHeight(i, j, level);
                }
        }
    }

    private Color ColorAt(in Ground land, double height, double level, double x, double z)
    {
        (double r, double g, double b) color = (Map.Between(red, x, z), Map.Between(green, x, z), Map.Between(blue, x, z));
        color = Mix(color, Bare, land.Rock);
        if (level <= Sea) color = Mix(color, Sand, 1 - LandNoise.Ease(SandTo, SandTo + SandThins, height));
        // A river's bed and a lake's are pebbles and mud, up to a little above the water.
        else color = Mix(color, Bed, 1 - LandNoise.Ease(level, level + .5, height));
        // Whatever is or was just under water is dark.
        double wet = 1 - LandNoise.Ease(level + .05, level + .35, height);
        double shade = (1 - .35 * wet) * (1 + .4 * LandNoise.Gradient(Seed ^ ShadeSalt, x / 41, z / 41) + .28 * LandNoise.Gradient(Seed ^ ShadeSalt, x / 3.7, z / 3.7));
        return new(Part(color.r), Part(color.g), Part(color.b), 1);

        float Part(double value) => (float)Math.Clamp(value * shade, 0, 1);
    }

    private static (double, double, double) Mix((double R, double G, double B) one, Color other, double share) =>
        (one.R + (other.R - one.R) * share, one.G + (other.G - one.G) * share, one.B + (other.B - one.B) * share);

    private static readonly Color Sand = Color.FromSrgb(.83f, .76f, .58f), Bare = Color.FromSrgb(.52f, .49f, .45f), Bed = Color.FromSrgb(.47f, .43f, .34f);

    private static Color ColorOf(Biome kind) => kind switch
    {
        Biome.IceField => Color.FromSrgb(.90f, .93f, .96f),
        Biome.Tundra => Color.FromSrgb(.58f, .58f, .46f),
        Biome.BorealForest => Color.FromSrgb(.36f, .47f, .34f),
        Biome.ColdSteppe => Color.FromSrgb(.60f, .60f, .42f),
        Biome.TemperateForest => Color.FromSrgb(.38f, .53f, .27f),
        Biome.Grassland => Color.FromSrgb(.49f, .60f, .29f),
        Biome.Shrubland => Color.FromSrgb(.62f, .59f, .36f),
        Biome.Desert => Color.FromSrgb(.80f, .69f, .47f),
        Biome.Rainforest => Color.FromSrgb(.30f, .50f, .24f),
        _ => Bare,
    };
}
