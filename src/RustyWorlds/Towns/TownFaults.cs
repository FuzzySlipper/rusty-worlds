using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Towns;

/// <summary>What can be wrong with a town.</summary>
public enum TownFaultKind
{
    /// <summary>A door opens onto a wall, or into another house.</summary>
    DoorOntoNothing,

    /// <summary>Nobody gets from the ways in to this door.</summary>
    DoorCutOff,

    /// <summary>A building is good for something and has no door.</summary>
    NoDoor,

    /// <summary>A spot lies in a wall or in a house that isn't its own, or there is no room to stand.</summary>
    SpotInWall,

    /// <summary>Nobody gets from the ways in to this spot.</summary>
    SpotCutOff,

    /// <summary>There are fewer spots for something than the town says from afar.</summary>
    TooFewSpots,

    /// <summary>A house or a wall stands in a street, or nobody gets there.</summary>
    StreetCutOff,
}

/// <summary>Something that is wrong with a town.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Building">Which building it is about, or null for a street.</param>
/// <param name="At">Where, in the town's own coordinates.</param>
/// <param name="Says">The same in words.</param>
public sealed record TownFault(TownFaultKind Kind, int? Building, Vector3 At, string Says);

/// <summary>
/// Looks for what is wrong with a town, without walking there and without any ground: a door that opens onto nothing, a spot nobody can reach. It goes by what the town says of itself, so it does so for any
/// town of any game.
/// <para>It looks from above. Houses and walls are in the way, and nothing else is, so it doesn't see a barrel before a door or a cliff in the lane. A way in counts as open whether or not it is shut now. What
/// lies on top of a house or a wall is left out.</para>
/// </summary>
public static class TownFaults
{
    /// <summary>How far beside a doorstep or a spot one may still walk, in metres.</summary>
    private const float Beside = .6f;

    /// <summary>Everything that is wrong, or nothing as long as the plan isn't in.</summary>
    /// <param name="town">The town, as it is now.</param>
    /// <param name="needs">How far to either side somebody on foot needs room, in metres.</param>
    public static IReadOnlyList<TownFault> Of(Town town, float needs = .3f)
    {
        ArgumentNullException.ThrowIfNull(town);
        if (town.Plan is not TownPlan plan) return [];
        List<TownFault> all = [];
        Dictionary<int, IReadOnlyList<SeenSpot>> spots = [];
        foreach (Building building in town.Buildings)
            if (town.LookUpClose(building.Number) is IReadOnlyList<SeenSpot> its) spots.Add(building.Number, its);
        FromAbove map = new(plan, [.. spots.Values.SelectMany(its => its).Where(IsHere).Select(spot => Flat(Feet(spot)))], needs);

        foreach (Street street in plan.Streets)
            if (map.WhereCutOff(street) is Vector3 at) all.Add(new(TownFaultKind.StreetCutOff, null, at, $"nobody gets along '{street.Name}' here"));
        foreach (Building building in town.Buildings)
        {
            Site? site = plan.SiteOf(building.Number);
            bool enters = false;
            foreach (TownDoor door in site?.Doors ?? [])
            {
                Vector3 step = door.Step.Feet;
                if (map.InSolid(Flat(step))) Add(TownFaultKind.DoorOntoNothing, step, $"the door '{door.Name}' opens onto a wall");
                else if (!map.Reaches(Flat(step), Beside)) Add(TownFaultKind.DoorCutOff, step, $"nobody gets to the door '{door.Name}'");
                else enters = true;
            }
            if (site is { Doors.Count: 0 } && building.Rooms.Any(room => room.Many > 0)) Add(TownFaultKind.NoDoor, site.Middle, "it has no door");
            if (!spots.TryGetValue(building.Number, out IReadOnlyList<SeenSpot>? named)) continue;
            foreach (SeenSpot spot in named)
            {
                Vector3 feet = Feet(spot);
                if (spot is { Checked: true, At: null }) Add(TownFaultKind.SpotInWall, IsHere(spot) ? feet : site?.Middle ?? default, $"there is no room at '{spot.Named.Name}'");
                else if (!IsHere(spot) || plan.IsOnTop(feet)) continue;
                else if (site is not null && FromAbove.Within(Flat(feet), site.Outline))
                {
                    if (site.Doors.Count > 0 && !enters) Add(TownFaultKind.SpotCutOff, feet, $"nobody gets to '{spot.Named.Name}', for no door can be reached");
                }
                else if (map.InSolid(Flat(feet))) Add(TownFaultKind.SpotInWall, feet, $"'{spot.Named.Name}' lies in a wall");
                else if (!map.Reaches(Flat(feet), Beside)) Add(TownFaultKind.SpotCutOff, feet, $"nobody gets to '{spot.Named.Name}'");
            }
            foreach (RoomFor room in town.SaidOf(building.Number)!.Rooms)
                if (named.Count(spot => spot.Named.For == room.For) is int many && many < room.Many)
                    Add(TownFaultKind.TooFewSpots, site?.Middle ?? default, $"it says {room.Many} for '{room.For}' and has {many}");

            void Add(TownFaultKind kind, Vector3 at, string says) => all.Add(new(kind, building.Number, at, $"{building.Name}: {says}"));
        }
        return all;

        // What is inside a house that is a place of its own has coordinates of its own.
        bool IsHere(SeenSpot spot) => (spot.At ?? spot.Named.At).Place == town.Name;
        static Vector3 Feet(SeenSpot spot) => (spot.At ?? spot.Named.At).Feet;
    }

    /// <summary>Whether a point lies up on a house or a wall.</summary>
    private static bool IsOnTop(this TownPlan plan, Vector3 at)
    {
        const float nearly = .5f;
        foreach (Site site in plan.Sites)
            if (at.Y > site.Floor + site.Height - nearly && FromAbove.Within(Flat(at), site.Outline)) return true;
        foreach (TownWall wall in plan.Walls)
            for (int i = 1; i < wall.Line.Count; i++)
                if (at.Y > wall.Line[i].Y + wall.Height - nearly && FromAbove.Off(Flat(at), Flat(wall.Line[i - 1]), Flat(wall.Line[i])) <= wall.Thick / 2) return true;
        return false;
    }

    private static Vector2 Flat(Vector3 point) => new(point.X, point.Z);

    /// <summary>A town in small squares, and which of them one gets to from outside.</summary>
    private sealed class FromAbove
    {
        /// <summary>How wide a square is in metres, unless the town is so large that there would be too many of them, and how far they go beyond the town.</summary>
        private const float Square = .25f, Around = 3;
        private const int MostAcross = 4000;

        private readonly Vector2 least;
        private readonly float wide;
        private readonly int across, down;

        // Whether something solid lies in a square, whether there is room for somebody, and whether they get there.
        private readonly bool[] solid, tight, reached;

        internal FromAbove(TownPlan plan, IReadOnlyList<Vector2> spots, float needs)
        {
            Vector2[] all =
            [
                .. plan.Sites.SelectMany(site => site.Outline), .. plan.Sites.SelectMany(site => site.Doors).Select(door => Flat(door.Step.Feet)),
                .. plan.Walls.SelectMany(wall => wall.Line).Select(Flat), .. plan.Streets.SelectMany(street => street.Line).Select(Flat), .. plan.WaysIn.Select(way => Flat(way.At.Feet)), .. spots,
            ];
            Vector2 most = all.Length == 0 ? default : all.Aggregate(Vector2.Max) + new Vector2(Around);
            least = all.Length == 0 ? default : all.Aggregate(Vector2.Min) - new Vector2(Around);
            wide = MathF.Max(Square, MathF.Max(most.X - least.X, most.Y - least.Y) / MostAcross);
            (across, down) = ((int)((most.X - least.X) / wide) + 1, (int)((most.Y - least.Y) / wide) + 1);
            (solid, tight, reached) = (new bool[across * down], new bool[across * down], new bool[across * down]);
            foreach (TownWall wall in plan.Walls)
                for (int i = 1; i < wall.Line.Count; i++)
                {
                    (Vector2 from, Vector2 to) = (Flat(wall.Line[i - 1]), Flat(wall.Line[i]));
                    Mark(from, to, wall.Thick / 2, needs, at => Off(at, from, to) - wall.Thick / 2);
                }
            foreach (WayIn way in plan.WaysIn) Open(way, needs, plan.Walls);
            // A house beside a gate is still in the way.
            foreach (Site site in plan.Sites)
                Mark(site.Outline.Aggregate(Vector2.Min), site.Outline.Aggregate(Vector2.Max), 0, needs, at => Within(at, site.Outline) ? 0 : OffEdge(at, site.Outline));
            Flood(plan.WaysIn.Count > 0 ? plan.WaysIn.Select(way => Flat(way.At.Feet)) : Edge());
        }

        internal bool InSolid(Vector2 at) => solid[Number(at)];

        /// <summary>Whether somebody gets to within so much of a point, on its own side of every wall.</summary>
        internal bool Reaches(Vector2 at, float within)
        {
            if (reached[Number(at)]) return true;
            for (float z = -within; z <= within; z += wide)
                for (float x = -within; x <= within; x += wide)
                    if (x * x + z * z <= within * within && reached[Number(at + new Vector2(x, z))] && IsOpen(at, at + new Vector2(x, z))) return true;
            return false;
        }

        /// <summary>The first point of a street that is in something solid or that nobody gets to, or null when all of it is as it should be.</summary>
        internal Vector3? WhereCutOff(Street street)
        {
            for (int i = 1; i < street.Line.Count; i++)
            {
                (Vector3 from, Vector3 to) = (street.Line[i - 1], street.Line[i]);
                int steps = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(Flat(from), Flat(to))));
                for (int step = 0; step <= steps; step++)
                {
                    Vector3 at = Vector3.Lerp(from, to, step / (float)steps);
                    if (InSolid(Flat(at)) || !Reaches(Flat(at), MathF.Max(Beside, street.Width / 2))) return at;
                }
            }
            return null;
        }

        private bool IsOpen(Vector2 from, Vector2 to)
        {
            int steps = Math.Max(1, (int)(Vector2.Distance(from, to) / wide * 2));
            for (int step = 0; step <= steps; step++)
                if (InSolid(Vector2.Lerp(from, to, step / (float)steps))) return false;
            return true;
        }

        private void Mark(Vector2 one, Vector2 other, float thick, float needs, Func<Vector2, float> off)
        {
            (Vector2 from, Vector2 to) = (Vector2.Min(one, other) - new Vector2(thick + needs), Vector2.Max(one, other) + new Vector2(thick + needs));
            ForEach(from, to, (at, number) =>
            {
                float far = off(at);
                if (far <= 0) solid[number] = true;
                if (far < needs) tight[number] = true;
            });
        }

        /// <summary>A way in leads through the walls. It is as wide as it is, less the room that somebody needs to either side.</summary>
        private void Open(WayIn way, float needs, IReadOnlyList<TownWall> walls)
        {
            Vector2 middle = Flat(way.At.Feet), into = new(MathF.Sin(way.At.Yaw), -MathF.Cos(way.At.Yaw)), aside = new(-into.Y, into.X);
            float deep = 0;
            foreach (TownWall wall in walls)
                for (int i = 1; i < wall.Line.Count; i++)
                    if (Off(middle, Flat(wall.Line[i - 1]), Flat(wall.Line[i])) < wall.Thick / 2 + needs) deep = MathF.Max(deep, wall.Thick + needs * 2);
            Vector2 reach = new(MathF.Max(deep, way.Width / 2) + wide);
            ForEach(middle - reach, middle + reach, (at, number) =>
            {
                float beside = MathF.Abs(Vector2.Dot(at - middle, aside));
                if (MathF.Abs(Vector2.Dot(at - middle, into)) > deep || beside > way.Width / 2) return;
                solid[number] = false;
                if (beside <= MathF.Max(way.Width / 2 - needs, wide / 2)) tight[number] = tight[number] && way.Width < needs * 2;
            });
        }

        private void ForEach(Vector2 from, Vector2 to, Action<Vector2, int> does)
        {
            (int west, int north, int east, int south) = (Column(from.X), Row(from.Y), Column(to.X), Row(to.Y));
            for (int row = north; row <= south; row++)
                for (int column = west; column <= east; column++) does(least + new Vector2(column + .5f, row + .5f) * wide, row * across + column);
        }

        private IEnumerable<Vector2> Edge()
        {
            for (int column = 0; column < across; column++)
            {
                yield return least + new Vector2(column + .5f, .5f) * wide;
                yield return least + new Vector2(column + .5f, down - .5f) * wide;
            }
            for (int row = 0; row < down; row++)
            {
                yield return least + new Vector2(.5f, row + .5f) * wide;
                yield return least + new Vector2(across - .5f, row + .5f) * wide;
            }
        }

        private void Flood(IEnumerable<Vector2> from)
        {
            Stack<int> open = [];
            foreach (Vector2 at in from) Go(Number(at));
            while (open.TryPop(out int here))
            {
                (int row, int column) = Math.DivRem(here, across);
                if (column > 0) Go(here - 1);
                if (column < across - 1) Go(here + 1);
                if (row > 0) Go(here - across);
                if (row < down - 1) Go(here + across);
            }

            void Go(int number)
            {
                if (tight[number] || reached[number]) return;
                reached[number] = true;
                open.Push(number);
            }
        }

        private int Number(Vector2 at) => Row(at.Y) * across + Column(at.X);
        private int Column(float x) => Math.Clamp((int)((x - least.X) / wide), 0, across - 1);
        private int Row(float z) => Math.Clamp((int)((z - least.Y) / wide), 0, down - 1);

        internal static bool Within(Vector2 at, IReadOnlyList<Vector2> outline)
        {
            bool within = false;
            for (int i = 0, last = outline.Count - 1; i < outline.Count; last = i++)
            {
                (Vector2 one, Vector2 other) = (outline[i], outline[last]);
                if (one.Y > at.Y != other.Y > at.Y && at.X < (other.X - one.X) * (at.Y - one.Y) / (other.Y - one.Y) + one.X) within = !within;
            }
            return within;
        }

        /// <summary>How far a point is from a line between two others.</summary>
        internal static float Off(Vector2 at, Vector2 from, Vector2 to)
        {
            Vector2 way = to - from;
            float length = way.LengthSquared();
            return Vector2.Distance(at, length == 0 ? from : from + way * Math.Clamp(Vector2.Dot(at - from, way) / length, 0, 1));
        }

        private static float OffEdge(Vector2 at, IReadOnlyList<Vector2> outline)
        {
            float least = float.PositiveInfinity;
            for (int i = 0, last = outline.Count - 1; i < outline.Count; last = i++) least = MathF.Min(least, Off(at, outline[last], outline[i]));
            // On the edge itself there is no room either, and it is no part of the inside.
            return MathF.Max(least, float.Epsilon);
        }
    }
}
