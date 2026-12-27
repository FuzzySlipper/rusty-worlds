using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Towns;
using Rusty.Engine;
using RustyWorlds.Land;
using RustyWorlds.Walking;

namespace Crossroads.Island;

/// <summary>
/// The ground of an island's village: a wide level place not far beyond the shelter, and a road that goes on from there. Which village stands on it is another matter (<see cref="Stands"/>), and that can
/// change while the island stays as it is.
/// </summary>
internal sealed class IslandVillage
{
    /// <summary>How large its level ground is, and over how many metres that comes back to the land.</summary>
    private const double Site = OldVillage.Radius + 3, Skirt = 22;

    /// <summary>How far it is from the shelter, in metres as the crow flies, and at best.</summary>
    private const double Nearest = Site + Skirt + 14, Farthest = 700, Best = 110;

    /// <summary>How much the land may rise and fall where it is laid, and how far it keeps off the trail, in metres.</summary>
    private const double Rough = 6, OffTheTrail = Site + 8;

    /// <summary>So many sites are tried at most. Where none of them can be reached there is no village.</summary>
    private const int Tries = 12;

    private const string Name = "village", RoadName = "village road";
    private static readonly RoadRules Rules = new() { Steepest = .14, HalfWidth = 1.5, Skirt = 4, Clearance = 1 };

    private IslandVillage(LevelPlace place, LevelRoad road)
    {
        (Place, Road) = (place, road);
        Middle = new((float)place.X, (float)place.Height, (float)place.Z);
        Vector2 middle = new(Middle.X, Middle.Z);
        // Where the road comes over the edge of the level ground, there the gate stands.
        Vector2 comes = road.Line.Select(point => new Vector2((float)point.X, (float)point.Z)).Where(point => Vector2.Distance(point, middle) > OldVillage.Radius - 4).Last() - middle;
        FromRoad = Facing.Yaw(new(comes.X, 0, comes.Y));
    }

    internal LevelPlace Place { get; }
    internal LevelRoad Road { get; }

    /// <summary>The middle of its ground, and the way from there to where the road comes in.</summary>
    internal Vector3 Middle { get; }
    internal float FromRoad { get; }

    /// <summary>Whether the ground there is the village's.</summary>
    internal static bool Is(in WalkedSpot at) => at.Place?.Name == Name;

    /// <summary>The villages there are to choose from, each as it stands here with its way in where the road comes.</summary>
    internal static readonly IReadOnlyList<string> Kinds = [OldVillage.Name, Farm.Name];
    internal LaidTown Stands(string name) => name == Farm.Name ? Farm.Lay(Middle, FromRoad) : OldVillage.Lay(Middle, FromRoad - OldVillage.GateFrom);

    /// <summary>
    /// What carries the villagers while the island's own ground isn't loaded there: a floor a finger's breadth under that, which nobody sees.
    /// </summary>
    internal Box[] Floor()
    {
        const int strips = 24;
        const float thick = .5f, under = .02f;
        float wide = (float)Site * 2 / strips;
        return [.. Enumerable.Range(0, strips).Select(i =>
        {
            float at = ((i + .5f) / strips * 2 - 1) * (float)Site;
            return new Box(Middle + new Vector3(at, -thick / 2 - under, 0), new(wide, thick, 2 * MathF.Sqrt(MathF.Max(1, (float)(Site * Site) - at * at))), default) { IsHidden = true };
        })];
    }

    /// <summary>Levels ground for a village and lays the road to it, or leaves the island alone and returns null where neither is to be had.</summary>
    /// <param name="land">The island as it is without one.</param>
    /// <param name="ground">The ground that gets it, with the trail on it already.</param>
    /// <param name="trail">The trail, from whose shelter the road goes on.</param>
    internal static IslandVillage? Lay(IslandLand land, WalkedGround ground, IslandTrail trail)
    {
        LandGrid grid = land.Grid;
        TrailGround country = IslandTrail.Country(land);
        List<(double Far, int Node)> sites = [];
        for (int node = 0; node < grid.Count; node++)
        {
            double far = Math.Sqrt(Math.Pow(grid.X(node) - trail.Shelter.X, 2) + Math.Pow(grid.Z(node) - trail.Shelter.Z, 2));
            if (far is >= Nearest and <= Farthest && !country.Closed[node]) sites.Add((Math.Abs(far - Best), node));
        }
        int tries = 0;
        foreach ((_, int node) in sites.OrderBy(site => site.Far).ThenBy(site => site.Node))
        {
            (double x, double z) = (grid.X(node), grid.Z(node));
            if (!IsLevel(x, z) || trail.Points.Any(point => Vector2.Distance(point, new((float)x, (float)z)) < OffTheTrail)) continue;
            if (tries++ == Tries) break;
            LevelPlace place = LevelPlace.Round(Name, x, z, Site, 0, Skirt);
            place = place with { Height = ground.NaturalHeight(place) };
            TrailRouter router = new(country, new TrailSettings() { DoubleAt = .1, Steepest = .3 });
            if (router.Link(new("shelter", trail.Shelter.X, trail.Shelter.Z), new(Name, x, z)) is not { Bridges: 0 } route) continue;
            ground.Add(place);
            LevelRoad road = ground.Plan(RoadName, LevelPlace.Join(trail.Shelter, new TrailPaths(router.Network, land.Seed, new() { Strays = 3 }).Along(route.Nodes), place), Rules);
            if (road.Crossings.Count == 0 && road.Steepest < Rules.Steepest + 1e-6 && Math.Max(road.MostCut, road.MostFilled) < 3)
            {
                ground.Add(road);
                return new(place, road);
            }
            ground.Remove(place);
        }
        return null;

        // Dry all over, without a river, and not so uneven that it would lie between high banks.
        bool IsLevel(double x, double z)
        {
            (double least, double most) = (double.PositiveInfinity, double.NegativeInfinity);
            foreach (double off in (double[])[0, .35, .7, 1])
                for (int way = 0; way < 16; way++)
                {
                    (double sin, double cos) = Math.SinCos(way * Math.PI / 8);
                    (double height, double level) = land.Stands(x + sin * off * (Site + Skirt), z + cos * off * (Site + Skirt));
                    if (level - height > -1) return false;
                    if (off < 1) (least, most) = (Math.Min(least, height), Math.Max(most, height));
                    if (most - least > Rough) return false;
                }
            return true;
        }
    }

    /// <summary>
    /// How much of a point is trodden: streets and the green, and nothing of the grass between the houses. They are the old village's, whatever stands there now, because the ground is painted with the island.
    /// </summary>
    internal double Trodden(double x, double z)
    {
        Vector2 at = new((float)x, (float)z);
        double most = 0;
        foreach ((Vector2 from, Vector2 to, float half) in streets ??= Streets())
        {
            Vector2 along = to - from;
            float share = Math.Clamp(Vector2.Dot(at - from, along) / along.LengthSquared(), 0, 1);
            most = Math.Max(most, 1 - Math.Clamp((Vector2.Distance(at, from + along * share) - half) / 1.2, 0, 1));
        }
        return most;
    }

    private (Vector2, Vector2, float)[]? streets;
    private (Vector2, Vector2, float)[] Streets() =>
        [.. Stands(OldVillage.Name).Streets.SelectMany(street => Enumerable.Range(1, street.Line.Count - 1).Select(i => (new Vector2(street.Line[i - 1].X, street.Line[i - 1].Z), new Vector2(street.Line[i].X, street.Line[i].Z), street.Width / 2)))];
}
