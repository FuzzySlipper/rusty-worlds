using System.Numerics;
using RustyWorlds.Land;

namespace Crossroads.Island;

/// <summary>What stands on an island besides grass. The numbers are those of the layers it is drawn in.</summary>
internal enum PlantKind : byte { Oak = 1, Pine, Birch, Shrub }

/// <summary>One plant: where its foot is, which way it is turned, in radians, and how large it is beside others of its kind.</summary>
/// <param name="Spot">Which one it is. No other on the island has the same number.</param>
internal readonly record struct Plant(PlantKind Kind, Vector3 Foot, float Yaw, float Scale, ulong Spot)
{
    /// <summary>What it is called, in one word.</summary>
    internal string Name => Kind switch { PlantKind.Oak => "oak", PlantKind.Pine => "pine", PlantKind.Birch => "birch", _ => "shrub" };

    /// <summary>How thick its trunk is from the middle outward, in metres. Nobody walks through that. One pushes through a shrub.</summary>
    internal float Trunk => Scale * Kind switch { PlantKind.Oak => .5f, PlantKind.Pine => .42f, PlantKind.Birch => .3f, _ => 0 };
}

/// <summary>
/// What grows where on an island: woods with clearings where it is damp enough, single trees and small groves on grassland, shrubs in
/// dry country and low ones on the tundra, and grass between them. Nothing grows on ice, on bare rock, on the beach, in water or on a
/// slope that is too steep to hold it. It depends on nothing but the island's number and the place, so whoever draws the plants, walks
/// between them or tells of them asks here, and on several threads at once.
/// </summary>
internal sealed class IslandPlants(IslandLand land)
{
    /// <summary>How far apart trees and shrubs stand where they stand close, in metres. Each has a square of its own and stands somewhere in its middle.</summary>
    private const double TreesApart = 6.5, ShrubsApart = 4.5, InItsSquare = .7;

    /// <summary>Clearings and groves are about this large, in metres.</summary>
    private const double Clearing = 150;

    /// <summary>Along a border the one kind of country goes over into the other: a plant's own climate is up to so much warmer or damper than the land's.</summary>
    private const double Blurred = .02;

    /// <summary>No tree stands closer than the first to where one begins, so that the view from there stays open. From the second on they stand as anywhere.</summary>
    private const double OpenTo = 25, OpenOut = 70;

    /// <summary>How far above water and beach the first plants grow, in metres, and on how much bare rock and how steep a slope the last.</summary>
    private const double Dry = .4, OffTheSand = .8, MostRock = .5, Steepest = .75;

    /// <summary>Grass grows on a trail's banks up to where this much of the ground is the trail's, and there the trodden earth begins.</summary>
    private const double Trodden = .5;

    private const ulong TreeSalt = 0xB5297A4D3F84D5B5UL, ShrubSalt = 0x8CB92BA72F3D8DD7UL, GrassSalt = 0xAEF17502108EF2D9UL, ClearingSalt = 0xC6BC279692B5C323UL;

    /// <summary>How one kind of country is grown over.</summary>
    /// <param name="Trees">Of so many of their squares a tree stands in one, in a wood.</param>
    /// <param name="From">Woods grow where the clearings' noise is above this, which goes from -1 to 1: at -1 everywhere, at 0 on half the land.</param>
    /// <param name="Alone">The same as the first outside the woods.</param>
    /// <param name="Pines">So many of the trees are pines, and so many of the others birches. The rest are oaks.</param>
    /// <param name="Shrubs">Of so many of their squares a shrub stands in one, whether in a wood or not.</param>
    /// <param name="Tall">How large everything grows.</param>
    /// <param name="Grass">How closely grass grows, from 0 to 1.</param>
    internal readonly record struct Growth(double Trees, double From, double Alone, double Pines, double Birches, double Shrubs, float Tall, double Grass);

    internal static Growth In(Biome country) => country switch
    {
        Biome.Rainforest => new(.95, -.75, .3, 0, .08, .4, 1.25f, .7),
        Biome.TemperateForest => new(.8, -.25, .03, .15, .35, .16, 1, .8),
        Biome.BorealForest => new(.85, -.3, .04, .85, .8, .1, .9f, .5),
        Biome.Grassland => new(.6, .5, .008, .05, .3, .02, .95f, 1),
        Biome.ColdSteppe => new(.3, .62, .004, .9, .8, .05, .7f, .7),
        Biome.Shrubland => new(.25, .55, .012, .1, 0, .34, .6f, .5),
        Biome.Tundra => new(0, 1, 0, 0, 0, .2, .4f, .35),
        _ => default,
    };

    /// <summary>All plants with their feet in a square, given by its corner and how wide it is.</summary>
    internal List<Plant> In(double x, double z, double wide)
    {
        List<Plant> plants = [];
        Grow(plants, x, z, wide, TreesApart, TreeSalt, shrubs: false);
        Grow(plants, x, z, wide, ShrubsApart, ShrubSalt, shrubs: true);
        return plants;
    }

    /// <summary>Only the trees.</summary>
    internal List<Plant> Trees(double x, double z, double wide)
    {
        List<Plant> trees = [];
        Grow(trees, x, z, wide, TreesApart, TreeSalt, shrubs: false);
        return trees;
    }

    /// <summary>Whether a tree stands where somebody so wide would.</summary>
    internal bool InTheWay(Vector3 spot, float wide)
    {
        const float thickest = 1;
        double within = thickest + wide;
        foreach (Plant tree in Trees(spot.X - within, spot.Z - within, within * 2))
            if (Vector2.Distance(new(tree.Foot.X, tree.Foot.Z), new(spot.X, spot.Z)) < tree.Trunk + wide) return true;
        return false;
    }

    /// <summary>On what country's ground grass grows at a spot, and how closely, from 0 to 1.</summary>
    internal (Biome Country, double Close) Grass(double x, double z) => Grass(land.At(x, z), x, z);

    /// <param name="at">The ground at that spot, with its slope.</param>
    internal static (Biome Country, double Close) Grass(in WalkedSpot at, double x, double z)
    {
        Ground ground = at.Land;
        long column = (long)Math.Floor(x), row = (long)Math.Floor(z);
        double close = At(ground.Temperature, ground.Moisture, GrassSalt, column, row).Grass * Earth(ground);
        return (Biomes.Of(ground.Temperature, ground.Moisture, 0, new()), close > 0 && Holds(at, Trodden) && at.Slope <= Steepest ? close : 0);
    }

    /// <summary>How high a wood stands at a spot, in metres, or 0 where there is none that hides what lies behind it.</summary>
    internal double Hides(double x, double z)
    {
        const double thick = .08, crowns = 14;
        Ground ground = land.Map.At(x, z);
        Growth growth = In(Biomes.Of(ground.Temperature, ground.Moisture, 0, new()));
        return growth.Trees > thick && Woods(growth, x, z) * Earth(ground) > thick ? crowns * growth.Tall : 0;
    }

    private void Grow(List<Plant> plants, double x, double z, double wide, double apart, ulong salt, bool shrubs)
    {
        ulong seed = land.Seed ^ salt;
        for (long row = (long)Math.Floor(z / apart); row * apart < z + wide; row++)
            for (long column = (long)Math.Floor(x / apart); column * apart < x + wide; column++)
            {
                double atX = (column + .5 + InItsSquare * (LandNoise.Unit(seed + 1, column, row) - .5)) * apart;
                double atZ = (row + .5 + InItsSquare * (LandNoise.Unit(seed + 2, column, row) - .5)) * apart;
                if (atX < x || atX >= x + wide || atZ < z || atZ >= z + wide) continue;
                Ground ground = land.Map.At(atX, atZ);
                Growth growth = At(ground.Temperature, ground.Moisture, seed, column, row);
                double drawn = LandNoise.Unit(seed + 3, column, row);
                // Most squares are empty, and that is known before anything is asked that takes longer.
                if (drawn >= (shrubs ? growth.Shrubs : Math.Max(growth.Trees, growth.Alone))) continue;
                if (drawn >= (shrubs ? growth.Shrubs : Woods(growth, atX, atZ) * Open(atX, atZ)) * Earth(ground) || !Holds(atX, atZ, out double height)) continue;
                double kind = LandNoise.Unit(seed + 4, column, row);
                plants.Add(new(
                    shrubs ? PlantKind.Shrub : kind < growth.Pines ? PlantKind.Pine : (kind - growth.Pines) / (1 - growth.Pines) < growth.Birches ? PlantKind.Birch : PlantKind.Oak,
                    new((float)atX, (float)height, (float)atZ),
                    (float)(LandNoise.Unit(seed + 5, column, row) * Math.Tau),
                    growth.Tall * (float)(.72 + .5 * LandNoise.Unit(seed + 6, column, row)),
                    Number(column, row) * 2 + (shrubs ? 1u : 0)));
            }

        // No island is a million squares wide.
        static ulong Number(long column, long row) => (ulong)(row + (1 << 20) << 21 | column + (1 << 20));
    }

    /// <summary>Of how many squares a tree stands in one. A wood thins out towards its clearings.</summary>
    private double Woods(in Growth growth, double x, double z)
    {
        double noise = LandNoise.Fbm(land.Seed ^ ClearingSalt, x / Clearing, z / Clearing, octaves: 3, persistence: .5);
        return growth.Alone + (growth.Trees - growth.Alone) * LandNoise.Ease(growth.From - .08, growth.From + .12, noise);
    }

    /// <summary>How much of what would grow at a spot finds earth enough, from 0 to 1.</summary>
    private static double Earth(in Ground ground) => 1 - LandNoise.Ease(MostRock / 2, MostRock, ground.Rock);

    private double Open(double x, double z) => LandNoise.Ease(OpenTo, OpenOut, Math.Sqrt((x - land.Start.X) * (x - land.Start.X) + (z - land.Start.Z) * (z - land.Start.Z)));

    /// <summary>
    /// How a square is grown over in such a climate, with the border to the next country blurred. What doesn't grow in a country at all
    /// doesn't stray into it either, so ice and desert stay bare up to their borders, and no tree stands on the tundra.
    /// </summary>
    internal static Growth At(double temperature, double moisture, ulong seed, long column, long row)
    {
        Growth own = In(Biomes.Of(temperature, moisture, 0, new()));
        Growth here = In(Biomes.Of(temperature + Blurred * (2 * LandNoise.Unit(seed + 7, column, row) - 1), moisture + Blurred * (2 * LandNoise.Unit(seed + 8, column, row) - 1), 0, new()));
        return here with
        {
            Trees = own.Trees > 0 ? here.Trees : 0, Alone = own.Alone > 0 ? here.Alone : 0,
            Shrubs = own.Shrubs > 0 ? here.Shrubs : 0, Grass = own.Grass > 0 ? here.Grass : 0,
        };
    }

    /// <summary>Whether a spot is dry, off the beach, and no more than so much of it the trail's.</summary>
    private static bool Holds(in WalkedSpot at, double trodden) =>
        IslandLand.LevelOf(at.Land) - at.Height <= -Dry && at.Height >= IslandLand.SandTo + OffTheSand && Math.Max(at.RoadShare, at.PlaceShare) <= trodden;

    /// <summary>Whether a tree or a shrub can stand at a spot, which has to be flat enough too. They keep off the trail's banks as well.</summary>
    private bool Holds(double x, double z, out double height)
    {
        WalkedSpot at = land.Flat(x, z);
        height = at.Height;
        if (!Holds(at, trodden: 0)) return false;
        // A quarter of a million plants stand on an island. How the ground falls where each has its foot is all they need, and that is four more heights rather than nine.
        double east = land.Height(x + .5, z) - land.Height(x - .5, z), south = land.Height(x, z + .5) - land.Height(x, z - .5);
        return east * east + south * south <= Steepest * Steepest;
    }
}
