using System.Numerics;
using Crossroads.Towns;
using RustyWorlds.Land;
using RustyWorlds.Towns.Blocks;
using RustyWorlds.Walking;

namespace Crossroads.Island;

/// <summary>
/// The ground of an island's walled village: a slope beside the trail that is laid level in squares, each at a height of its own, and a road that goes there from the trail. The land says how high each square lies.
/// What village is made up on them is another matter (<see cref="Stands"/>), and that can change while the island stays as it is.
/// </summary>
internal sealed class IslandWalls
{
    /// <summary>How far the wall stays off the trail, and over how many metres the ground comes back to the land.</summary>
    private const float OffTheTrail = 26, Skirt = 12;

    /// <summary>How far the ground of each square goes on beyond it, which is as far as the strip of the wall, and how much lower than the village's own floor it lies, so that it never comes up through that.</summary>
    private const float Beyond = WalledGround.Strip + .4f, Under = .15f;

    /// <summary>How much the ground should rise from the lowest square to the highest, how much it may rise, and by how much two squares side by side may differ at most, in metres.</summary>
    private const float Best = 6.5f, Least = 3, Most = 10, Between = 2;

    private const string Name = "walled village", RoadName = "walled village road";
    private static readonly RoadRules Rules = new() { Steepest = .14, HalfWidth = 1.5, Skirt = 4, Clearance = 1 };

    private IslandWalls(WalledGround ground, LevelRoad road, LaidTown first) => (Ground, Road, this.first) = (ground, road, first);

    internal WalledGround Ground { get; }
    internal LevelRoad Road { get; }

    /// <summary>The way from its middle to where the road comes in.</summary>
    internal float FromRoad => LaidTown.Turned(Ground.Yaw, 180);

    /// <summary>Whether the ground there is the village's.</summary>
    internal static bool Is(in WalkedSpot at) => at.Place?.Name == Name;

    private readonly LaidTown first;

    /// <summary>The village with this number as it stands here, or null where there is none.</summary>
    internal LaidTown? Stands(int number) => number == 1 ? first : WalledVillage.Lay(Ground, number, out _);

    /// <summary>Levels ground for a village and lays the road to it, or leaves the island alone and returns null where neither is to be had.</summary>
    /// <param name="land">The island as it is without one.</param>
    /// <param name="ground">The ground that gets it, with the trail and the other village on it already.</param>
    /// <param name="trail">The trail.</param>
    /// <param name="village">The other village, if there is one.</param>
    internal static IslandWalls? Lay(IslandLand land, WalkedGround ground, IslandTrail trail, IslandVillage? village)
    {
        const int every = 2, about = 2;
        Vector2[] points = trail.Points;
        List<(float Off, Vector2 From, WalledGround Site)> sites = [];
        for (int i = about; i < points.Length - about; i += every)
            foreach (int side in (int[])[-1, 1])
            {
                Vector2 along = Vector2.Normalize(points[i + about] - points[i - about]), away = new Vector2(-along.Y, along.X) * side;
                if (On(points[i], away) is var (off, site)) sites.Add((off, points[i], site));
            }
        foreach ((_, Vector2 from, WalledGround site) in sites.OrderBy(one => one.Off).Take(8))
        {
            if (WalledVillage.Lay(site, 1, out _) is not LaidTown town) continue;
            LevelPlace[] places = [.. Places(site)];
            foreach (LevelPlace place in places) ground.Add(place);
            Vector3 gate = town.WaysIn[0].At.Feet;
            LevelRoad road = ground.Plan(RoadName, [(from.X, from.Y), (gate.X, gate.Z)], Rules);
            if (road.Crossings.Count == 0 && road.Steepest < Rules.Steepest + 1e-6 && Math.Max(road.MostCut, road.MostFilled) < 3)
            {
                ground.Add(road);
                return new(site, road, town);
            }
            foreach (LevelPlace place in places) ground.Remove(place);
        }
        return null;

        // A site that looks at this point of the trail, with how far its slope is from the best one.
        (float, WalledGround)? On(Vector2 from, Vector2 away)
        {
            Vector2 at = from + away * (WalledGround.Front + OffTheTrail);
            if (village is not null && Vector2.Distance(at, new(village.Middle.X, village.Middle.Z)) < 160) return null;
            if (Vector2.Distance(at, new((float)trail.Shelter.X, (float)trail.Shelter.Z)) < 90 || Vector2.Distance(at, new((float)trail.Beginning.X, (float)trail.Beginning.Z)) < 90) return null;
            WalledGround bare = new(new(at.X, 0, at.Y), Facing.Yaw(new(away.X, 0, away.Y)), []);
            // The trail may bend round it, but not through it.
            foreach (Vector2 point in points)
            {
                Vector2 off = point - at;
                if (MathF.Abs(Vector2.Dot(off, away)) < WalledGround.Front + Skirt && MathF.Abs(Vector2.Dot(off, new(-away.Y, away.X))) < WalledGround.Aside + Skirt) return null;
            }
            // Dry all over, also round it, and without a river.
            for (float x = -WalledGround.Aside - Skirt; x <= WalledGround.Aside + Skirt; x += 13)
                for (float z = -WalledGround.Front - Skirt; z <= WalledGround.Front + Skirt; z += 12.5f)
                {
                    Vector3 spot = bare.At(new(x, z));
                    if (land.Depth(spot.X, spot.Z) > -1) return null;
                }
            Dictionary<Cell, float> heights = WalledGround.Squares.ToDictionary(cell => cell, cell => bare.At(WalledGround.Off(cell)) is var spot ? (float)land.Height(spot.X, spot.Z) : 0);
            float least = heights.Values.Min(), most = heights.Values.Max(), rise = most - least;
            if (rise is < Least or > Most || heights.Any(one => heights.TryGetValue(one.Key.Beside(BlockSide.East), out float east) && MathF.Abs(east - one.Value) > Between || heights.TryGetValue(one.Key.Beside(BlockSide.South), out float south) && MathF.Abs(south - one.Value) > Between)) return null;
            float middle = MathF.Round((least + most) / 2, 1);
            return (MathF.Abs(rise - Best), bare with
            {
                Middle = new(at.X, middle, at.Y), Cells = [.. WalledGround.Squares.Select(cell => new CellGround(cell, MathF.Round((heights[cell] - middle) / WalledGround.Step) * WalledGround.Step))],
            });
        }
    }

    /// <summary>
    /// What the land lays level: each square with the strip beside it. They lie on each other there, and the lower one holds. So the land never stands higher than the village's own floor, which covers it.
    /// </summary>
    private static IEnumerable<LevelPlace> Places(WalledGround site) => site.Cells.OrderByDescending(one => one.Height).Select(one =>
    {
        Vector3 at = site.At(WalledGround.Off(one.Cell), one.Height);
        return LevelPlace.Rectangle(Name, at.X, at.Z, TownBlocks.Side + 2 * Beyond, TownBlocks.Side + 2 * Beyond, site.Yaw, at.Y - Under, Skirt);
    });
}
