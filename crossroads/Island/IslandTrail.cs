using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Land;

namespace Crossroads.Island;

/// <summary>
/// The trail of an island: from where one begins to a shelter on the far side of a river, with a bridge over that. The trail is cut and filled into
/// the slope, and the shelter stands on ground that was made level for it. The land has both from here (<see cref="WalkedGround"/>), and what
/// is built on them are boxes.
/// </summary>
internal sealed class IslandTrail
{
    /// <summary>How far the shelter is from where one begins, in metres as the crow flies, and at best.</summary>
    private const double Nearest = 180, Farthest = 1100, Best = 380;

    /// <summary>How large its level ground is, that where one begins, and how rough the land may be before it is made level, in metres.</summary>
    private const double Site = 12, SiteSkirt = 12, Clearing = 4, ClearingSkirt = 8, Rough = 2.5;

    /// <summary>What a bridge may be like: the longest, and the least there has to be between its deck and the water.</summary>
    private const double LongestBridge = 24, LeastRoom = .5;

    /// <summary>How far off its level the land of a trail may lie before it is a bank or a cutting that nobody would dig.</summary>
    private const double MostDug = 2.5;

    /// <summary>What a step over a river costs a trail, in metres of detour. So it goes over one bridge and not over three.</summary>
    private const float Over = 250;

    private static readonly RoadRules Rules = new() { Steepest = .12, HalfWidth = 1.5, Skirt = 3, Clearance = 1 };

    /// <summary>
    /// A deck goes so far on over each bank, lies so much higher than it, and is so thick, in metres. The trail may climb from the bank on, and the ground
    /// is drawn in cells of a metre, so it would come up through planks that lie level with it.
    /// </summary>
    private const double OnTheBank = .3, Raised = .1, Thick = .25;

    private static readonly Color Planks = Color.FromSrgb(.50f, .37f, .24f), Beams = Color.FromSrgb(.36f, .26f, .17f), Thatch = Color.FromSrgb(.62f, .53f, .33f);

    private IslandTrail(LevelPlace clearing, LevelPlace site, LevelRoad road) =>
        (Beginning, Shelter, Road, Points) = (clearing, site, road, [.. road.Line.Select(point => new Vector2((float)point.X, (float)point.Z))]);

    internal LevelPlace Beginning { get; }
    internal LevelPlace Shelter { get; }
    internal LevelRoad Road { get; }

    /// <summary>Where the trail ends, before the shelter.</summary>
    internal Vector3 Door => new((float)Shelter.X, (float)Shelter.Height, (float)Shelter.Z);

    /// <summary>The trail as somebody walks it, from above.</summary>
    internal Vector2[] Points { get; }

    /// <summary>Levels an island's ground for a trail, or leaves it alone and returns null where none is to be had: not every island has a river that is near enough.</summary>
    /// <param name="land">The island as it is without one.</param>
    /// <param name="ground">The ground that gets it.</param>
    internal static IslandTrail? Lay(IslandLand land, WalkedGround ground)
    {
        LandGrid grid = land.Grid;
        TrailSettings rules = new() { DoubleAt = .1, Steepest = .3 };
        TrailGround country = Country(land);
        LevelPlace beginning = Level(ground, LevelPlace.Round("beginning", land.Start.X, land.Start.Z, Clearing, 0, ClearingSkirt));
        List<(double Far, int Node)> sites = [];
        for (int node = 0; node < grid.Count; node++)
        {
            double far = Math.Sqrt(Math.Pow(grid.X(node) - beginning.X, 2) + Math.Pow(grid.Z(node) - beginning.Z, 2));
            if (far is >= Nearest and <= Farthest && !country.Closed[node] && country.Crossing[node] == TrailCrossing.None && land.Ways.OnMain(node) && IsLevel(node)) sites.Add((Math.Abs(far - Best), node));
        }
        // Those behind no river are most of them, and that is known as soon as the way is found.
        foreach ((_, int node) in sites.OrderBy(site => site.Far).ThenBy(site => site.Node))
        {
            TrailRouter router = new(country, rules);
            if (router.Link(new("beginning", beginning.X, beginning.Z), new("shelter", grid.X(node), grid.Z(node))) is not { Bridges: 1 } route) continue;
            LevelPlace shelter = Level(ground, LevelPlace.Round("shelter", grid.X(node), grid.Z(node), Site, 0, SiteSkirt));
            ground.Add(beginning);
            ground.Add(shelter);
            TrailPaths paths = new(router.Network, land.Seed, new() { Strays = 6 });
            LevelRoad road = ground.Plan("trail", LevelPlace.Join(beginning, paths.Along(route.Nodes), shelter), Rules);
            if (IsGood(road))
            {
                ground.Add(road);
                return new(beginning, shelter, road);
            }
            ground.Remove(beginning);
            ground.Remove(shelter);
        }
        return null;

        bool IsLevel(int node)
        {
            (double least, double most) = (double.PositiveInfinity, double.NegativeInfinity);
            for (int way = 0; way < 8; way++)
            {
                (double sin, double cos) = Math.SinCos(way * Math.PI / 4);
                (double x, double z) = (grid.X(node) + sin * (Site + SiteSkirt), grid.Z(node) + cos * (Site + SiteSkirt));
                if (land.Depth(x, z) > -1) return false;
                double height = land.Height(x, z);
                (least, most) = (Math.Min(least, height), Math.Max(most, height));
            }
            return most - least < Rough;
        }
    }

    private static bool IsGood(LevelRoad road) => road.MostFilled < MostDug && road.MostCut < MostDug && road.Steepest < Rules.Steepest + 1e-6
        && road.Crossings is [{ Ford: false, Water: WaterKind.River, Length: < LongestBridge, Clearance: > LeastRoom }];

    private static LevelPlace Level(WalkedGround ground, LevelPlace place) => place with { Height = ground.NaturalHeight(place) };

    /// <summary>The land's own points as trails are laid on them: closed in the sea, in a lake and close to either, and dear in a river.</summary>
    internal static TrailGround Country(IslandLand land)
    {
        const float dry = 1.5f;
        LandGrid grid = land.Grid;
        float[] height = land.Map.Fields.Elevation;
        TrailGround country = new(grid, height);
        for (int node = 0; node < grid.Count; node++) country.Closed[node] |= height[node] < IslandLand.Sea + dry;
        foreach (Lake lake in land.Map.Lakes)
            foreach (int node in lake.Nodes)
            {
                country.Closed[node] = true;
                for (int way = 0; way < 8; way++)
                    if (grid.Neighbour(node, way) is >= 0 and int beside) country.Closed[beside] = true;
            }
        foreach (RiverPoint[] reach in land.Map.Rivers.Reaches)
            foreach (RiverPoint point in reach)
            {
                int node = grid.Nearest(point.X, point.Z);
                (country.Crossing[node], country.CrossingCost[node]) = (TrailCrossing.Bridge, Over);
            }
        return country;
    }

    /// <summary>How high one walks on a bridge there, or null where there is none.</summary>
    internal double? Deck(double x, double z)
    {
        foreach (RoadCrossing over in Road.Crossings)
        {
            (double alongX, double alongZ) = ((over.To.X - over.From.X) / Flat(over), (over.To.Z - over.From.Z) / Flat(over));
            double along = (x - over.From.X) * alongX + (z - over.From.Z) * alongZ, off = (z - over.From.Z) * alongX - (x - over.From.X) * alongZ;
            if (along >= -OnTheBank && along <= Flat(over) + OnTheBank && Math.Abs(off) <= Rules.HalfWidth)
                return Raised + over.From.Height + (over.To.Height - over.From.Height) * Math.Clamp(along / Flat(over), 0, 1);
        }
        return null;
    }

    private static double Flat(RoadCrossing over) => Math.Sqrt(Math.Pow(over.To.X - over.From.X, 2) + Math.Pow(over.To.Z - over.From.Z, 2));

    /// <summary>The chest in the shelter, on the planks beside the bench.</summary>
    internal Box Chest => new(new((float)Shelter.X + 1.6f, (float)Shelter.Height + .34f, (float)Shelter.Z - 5.2f), new(.5f, .48f, .8f), Color.FromSrgb(.43f, .28f, .15f));

    /// <summary>The bridge and the shelter.</summary>
    internal Box[] Built()
    {
        List<Box> built = [];
        foreach (RoadCrossing over in Road.Crossings)
        {
            Vector3 from = new((float)over.From.X, (float)over.From.Height, (float)over.From.Z), to = new((float)over.To.X, (float)over.To.Height, (float)over.To.Z);
            Vector3 middle = (from + to) / 2 + Vector3.UnitY * (float)Raised, along = Vector3.Normalize(to - from), aside = Vector3.Normalize(new(-along.Z, 0, along.X));
            float wide = (float)Rules.HalfWidth * 2, length = Vector3.Distance(from, to) + 2 * (float)OnTheBank, yaw = MathF.Atan2(-along.Z, along.X);
            built.Add(new(middle - Vector3.UnitY * (float)Thick / 2, new(length, (float)Thick, wide), Planks) { Turned = yaw });
            foreach (float side in (float[])[-1, 1])
            {
                Vector3 edge = aside * side * (wide / 2 - .06f);
                built.Add(new(middle + edge + Vector3.UnitY * .95f, new(length, .1f, .1f), Beams) { Turned = yaw });
                built.Add(new(middle + edge + Vector3.UnitY * .5f, new(length, .07f, .07f), Beams) { Turned = yaw });
                int posts = Math.Max(2, (int)MathF.Ceiling(length / 2.2f) + 1);
                for (int post = 0; post < posts; post++)
                    built.Add(new(middle + edge + along * (length - .14f) * ((float)post / (posts - 1) - .5f) + Vector3.UnitY * .4f, new(.12f, 1.2f, .12f), Beams) { Turned = yaw });
            }
        }
        // It stands beside the middle, where the trail ends.
        Vector3 foot = new((float)Shelter.X, (float)Shelter.Height, (float)Shelter.Z - 5);
        built.Add(new(foot + new Vector3(0, .02f, 0), new(5, .16f, 4), Planks));
        foreach (float x in (float[])[-2.3f, 2.3f])
            foreach (float z in (float[])[-1.8f, 1.8f]) built.Add(new(foot + new Vector3(x, 1.2f, z), new(.2f, 2.4f, .2f), Beams));
        built.Add(new(foot + new Vector3(0, 1.1f, -1.85f), new(4.6f, 2, .08f), Planks));
        built.Add(new(foot + new Vector3(0, .5f, -1.4f), new(4, .1f, .5f), Beams));
        built.Add(Chest);
        for (int step = 0; step < 4; step++) built.Add(new(foot + new Vector3(0, 2.5f + step * .22f, 0), new(5.8f, .22f, 4.8f - step * 1.2f), Thatch));
        return [.. built];
    }
}
