using System.Globalization;
using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Playing;

/// <summary>A piece of ground the player has seen, a metre on a side, by its place in the grid of them: X counts east and Z south.</summary>
public readonly record struct SeenSquare(int X, int Z);

/// <summary>A wall the player has seen between a square and the next one to the north, or to the west.</summary>
public readonly record struct SeenWall(SeenSquare Of, bool ToNorth)
{
    internal SeenSquare Beyond => ToNorth ? Of with { Z = Of.Z - 1 } : Of with { X = Of.X - 1 };
}

/// <summary>The map as it is drawn: a mark for each square, north above, and what the letters stand for.</summary>
/// <param name="Rows">One line for each metre from north to south, and one mark for each metre from west to east.</param>
/// <param name="Names">Each letter, and the name of what it stands for.</param>
public sealed record Map(IReadOnlyList<string> Rows, IReadOnlyDictionary<string, string> Names);

/// <summary>
/// The ground a player has seen so far, for a map drawn from above. What can be walked on there is read off the grid they walk
/// by, so the map shows a wall where a walker would meet one. Of land too wide for one grid it has what the grid about them covers,
/// and forgets the rest: nobody can say any more what could be walked on there.
/// </summary>
/// <param name="sight">Where they look from, and what stands in the way.</param>
/// <param name="grid">The grid they walk by.</param>
public sealed class SeenGround(Sight sight, WalkGrid grid)
{
    /// <summary>How far they see ground at most, in how many directions, and how far they have to have moved to see anything new.</summary>
    private const float Far = 40, Moved = .5f;

    /// <summary>How much higher or lower the next square may lie, so that a hillside is ground to walk on and a wall isn't, in metres.</summary>
    private const float Climbs = 1.2f;

    /// <summary>What faces up at least this much is ground, even when it is steep: half a right angle, and a little more.</summary>
    private const float Slopes = .6f;
    private const int Ways = 180;

    /// <summary>The marks on the map: the player, ground one can walk on, what one can't, and what they haven't seen.</summary>
    public const char You = '@', Open = '.', Solid = '#', Unseen = ' ';

    internal WalkGrid Grid => grid;

    private readonly HashSet<SeenSquare> seen = [];
    private readonly HashSet<SeenWall> walls = [];
    private Vector3? lookedFrom;
    private (Vector3 Min, Vector3 Max) covered;
    private ulong doors;

    /// <summary>Everything seen so far, for a save.</summary>
    public IReadOnlyCollection<SeenSquare> Squares => seen;
    public IReadOnlyCollection<SeenWall> Walls => walls;

    public void Restore(IEnumerable<SeenSquare> squares, IEnumerable<SeenWall> between)
    {
        seen.Clear();
        seen.UnionWith(squares);
        walls.Clear();
        walls.UnionWith(between);
        lookedFrom = null;
    }

    /// <summary>The scene's origin has moved by so many whole metres, and the ground they have seen with it.</summary>
    public void MoveOrigin(Vector3 by)
    {
        if (by != Vector3.Round(by)) throw new ArgumentException($"A map of squares a metre on a side can't move by {by}.", nameof(by));
        (int x, int z) = ((int)by.X, (int)by.Z);
        SeenSquare[] squares = [.. seen];
        SeenWall[] between = [.. walls];
        seen.Clear();
        walls.Clear();
        foreach (SeenSquare square in squares) seen.Add(Moved(square));
        foreach (SeenWall wall in between) walls.Add(wall with { Of = Moved(wall.Of) });
        lookedFrom += by;

        SeenSquare Moved(SeenSquare square) => new(square.X + x, square.Z + z);
    }

    /// <summary>Remembers the ground about them. It looks again only once they have moved or a door has.</summary>
    /// <param name="feet">Where the player stands.</param>
    public void Look(Vector3 feet)
    {
        if (lookedFrom is Vector3 before && Vector3.DistanceSquared(before, sight.Eyes) < Moved * Moved && doors == sight.Ground.Revision) return;
        (lookedFrom, doors) = (sight.Eyes, sight.Ground.Revision);
        if (grid.Usable && covered != (grid.Min, grid.Max))
        {
            covered = (grid.Min, grid.Max);
            seen.RemoveWhere(square => !Covered(square));
            walls.RemoveWhere(wall => !Covered(wall.Of) && !Covered(wall.Beyond));
        }
        float far = MathF.Min(Far, sight.Rules.Farthest);
        Barriers barriers = sight.Ground.Barriers;
        for (int i = 0; i < Ways; i++)
        {
            (float sin, float cos) = MathF.SinCos(i * MathF.Tau / Ways);
            Vector3 way = new(sin, 0, cos);
            // What stops their feet is a wall on the map, also when they can look through it and see the ground behind.
            float clear = barriers.Clear(Reaching.Look, sight.Eyes, sight.Eyes + way * far), solid = barriers.Clear(Reaching.Body, sight.Eyes, sight.Eyes + way * far, out SpatialHit met);
            Vector3 facing = met.StartSolid ? default : met.Normal;
            SeenSquare last = SquareOf(sight.Eyes);
            for (float along = 0; along < clear; along += .5f)
            {
                SeenSquare square = SquareOf(sight.Eyes + way * along);
                if (square == last) continue;
                if (grid.Covers(Middle(square, feet.Y))) seen.Add(square);
                // They see through where a wall was, if it was a door and is open now.
                if (Between(last, square) is SeenWall gone && walls.Contains(gone) && !Stands(gone)) walls.Remove(gone);
                last = square;
            }
            // A look straight ahead ends in a hillside too, which is ground and no wall.
            if (solid > clear + .01f || facing.X == 0 && facing.Z == 0 || facing.Y > Slopes) continue;
            bool north = MathF.Abs(facing.Z) > MathF.Abs(facing.X);
            // A little way into what they see, and from there the nearest line between two squares.
            Vector3 at = sight.Eyes + way * solid, inside = at - facing * .2f;
            SeenWall wall = north ? new(SquareOf(at with { Z = MathF.Round(inside.Z) + .5f }), true) : new(SquareOf(at with { X = MathF.Round(inside.X) + .5f }), false);
            if (!walls.Contains(wall) && (Covered(wall.Of) || Covered(wall.Beyond)) && Stands(wall)) walls.Add(wall);
        }
    }

    /// <summary>
    /// Draws what they have seen, with the player and everything they know of on it. Whatever lies too far off to be seen from this
    /// ground is on other ground, and on no map of this. Null when there is nothing yet.
    /// </summary>
    /// <param name="feet">Where the player stands.</param>
    public Map? Draw(Vector3 feet)
    {
        SeenSquare own = SquareOf(feet);
        List<(SeenSquare At, string Name)> known = [.. sight.Known.Where(one => !sight.Missing(one) && Near(one.Thing.Feet)).Select(one => (SquareOf(one.Thing.Feet), one.Thing.Name))];
        SeenSquare[] solid = [.. walls.Select(wall => Standing(wall.Of, feet.Y) ? wall.Beyond : wall.Of)], all = [.. seen, .. solid, own, .. known.Select(one => one.At)];
        int west = all.Min(one => one.X), east = all.Max(one => one.X), north = all.Min(one => one.Z), south = all.Max(one => one.Z);
        char[][] rows = [.. Enumerable.Range(0, south - north + 1).Select(_ => Enumerable.Repeat(Unseen, east - west + 1).ToArray())];
        HashSet<SeenSquare> joined = Joined(own, feet.Y);
        foreach (SeenSquare square in seen) rows[square.Z - north][square.X - west] = joined.Contains(square) || Standing(square, feet.Y) ? Open : Solid;
        // A wall thinner than a square takes the one behind it, or one couldn't see it on the map.
        foreach (SeenSquare square in solid) rows[square.Z - north][square.X - west] = Solid;
        Dictionary<string, string> names = [];
        foreach ((SeenSquare at, string name) in known)
        {
            string letter = Letter(names.Count);
            names[letter] = name;
            rows[at.Z - north][at.X - west] = letter[0];
        }
        rows[own.Z - north][own.X - west] = You;
        return new Map([.. rows.Select(row => new string(row).TrimEnd())], names);
    }

    /// <summary>
    /// Draws a bounded player-blind local ASCII window around the player (at most <c>(2*radius+1)</c> metres on a side),
    /// showing strictly explored ground, seen walls, and known things inside the window.
    /// </summary>
    /// <param name="feet">Where the player stands.</param>
    /// <param name="radius">Half-width in metres around the player (default 10 for a 21x21 m window).</param>
    public Map? DrawWindow(Vector3 feet, int radius = 10)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(radius, 1);
        SeenSquare own = SquareOf(feet);
        int minX = own.X - radius, maxX = own.X + radius, minZ = own.Z - radius, maxZ = own.Z + radius;
        bool InWindow(SeenSquare sq) => sq.X >= minX && sq.X <= maxX && sq.Z >= minZ && sq.Z <= maxZ;

        List<(SeenSquare At, string Name)> known =
        [
            .. sight.Known
                .Where(one => !sight.Missing(one) && Near(one.Thing.Feet))
                .Select(one => (At: SquareOf(one.Thing.Feet), one.Thing.Name))
                .Where(one => InWindow(one.At)),
        ];
        SeenSquare[] visibleSeen = [.. seen.Where(InWindow)];
        SeenSquare[] solid = [.. walls.Select(wall => Standing(wall.Of, feet.Y) ? wall.Beyond : wall.Of).Where(InWindow)];
        SeenSquare[] all = [.. visibleSeen, .. solid, own, .. known.Select(one => one.At)];

        int west = all.Min(one => one.X), east = all.Max(one => one.X);
        int north = all.Min(one => one.Z), south = all.Max(one => one.Z);
        char[][] rows = [.. Enumerable.Range(0, south - north + 1).Select(_ => Enumerable.Repeat(Unseen, east - west + 1).ToArray())];
        HashSet<SeenSquare> joined = Joined(own, feet.Y);
        foreach (SeenSquare square in visibleSeen) rows[square.Z - north][square.X - west] = joined.Contains(square) || Standing(square, feet.Y) ? Open : Solid;
        foreach (SeenSquare square in solid) rows[square.Z - north][square.X - west] = Solid;

        Dictionary<string, string> names = [];
        foreach ((SeenSquare at, string name) in known)
        {
            string letter = Letter(names.Count);
            names[letter] = name;
            rows[at.Z - north][at.X - west] = letter[0];
        }
        rows[own.Z - north][own.X - west] = You;
        return new Map([.. rows.Select(row => new string(row).TrimEnd())], names);
    }

    /// <summary>
    /// Computes strictly player-blind unexplored frontier bearings purely from <see cref="Squares"/> and <see cref="Walls"/>:
    /// open reachable explored squares that border an unseen square with no seen wall between them.
    /// Never peeks at unseen world geometry or hidden areas.
    /// </summary>
    /// <param name="feet">Where the player stands.</param>
    /// <param name="maxHints">Maximum number of compass-grouped frontier hints to return, nearest first.</param>
    public IReadOnlyList<FrontierHint> Frontiers(Vector3 feet, int maxHints = 6)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxHints, 1);
        if (seen.Count == 0) return [];
        SeenSquare own = SquareOf(feet);
        HashSet<SeenSquare> joined = Joined(own, feet.Y);
        HashSet<SeenSquare> solidSet = [.. walls.Select(wall => Standing(wall.Of, feet.Y) ? wall.Beyond : wall.Of)];
        Dictionary<string, float> nearestByWind = new(StringComparer.Ordinal);

        foreach (SeenSquare square in joined)
        {
            if (solidSet.Contains(square)) continue;
            foreach ((int dx, int dz) in ((int, int)[])[(1, 0), (-1, 0), (0, 1), (0, -1)])
            {
                SeenSquare neighbor = new(square.X + dx, square.Z + dz);
                if (seen.Contains(neighbor) || solidSet.Contains(neighbor)) continue;
                if (Between(square, neighbor) is SeenWall edge && walls.Contains(edge)) continue;
                Vector3 delta = Middle(neighbor, feet.Y) - feet;
                float dist = new Vector2(delta.X, delta.Z).Length();
                string wind = Bearing.WindOf(Facing.Yaw(delta));
                if (!nearestByWind.TryGetValue(wind, out float best) || dist < best) nearestByWind[wind] = dist;
            }
        }

        if (nearestByWind.Count == 0) return [];
        return
        [
            .. nearestByWind
                .OrderBy(pair => pair.Value)
                .ThenBy(pair => IndexOfWind(pair.Key))
                .Take(maxHints)
                .Select(pair =>
                {
                    double far = Math.Round(pair.Value, 1);
                    return new FrontierHint(pair.Key, far, string.Create(CultureInfo.InvariantCulture, $"{far:0.#} m {pair.Key}"));
                }),
        ];

        static int IndexOfWind(string wind)
        {
            for (int i = 0; i < Bearing.Winds.Count; i++) if (Bearing.Winds[i] == wind) return i;
            return Bearing.Winds.Count;
        }
    }

    private bool Covered(SeenSquare square) => grid.Covers(Middle(square, (grid.Min.Y + grid.Max.Y) / 2));

    /// <summary>The squares they have seen that the ground leads to from where they stand, uphill and down.</summary>
    private HashSet<SeenSquare> Joined(SeenSquare own, float height)
    {
        HashSet<SeenSquare> joined = [own];
        Queue<(SeenSquare At, float Height)> open = new([(own, height)]);
        while (open.TryDequeue(out (SeenSquare At, float Height) from))
            foreach ((int x, int z) in ((int, int)[])[(1, 0), (-1, 0), (0, 1), (0, -1)])
            {
                SeenSquare next = new(from.At.X + x, from.At.Z + z);
                if (!seen.Contains(next) || joined.Contains(next) || Floor(next, from.Height, Climbs) is not float floor) continue;
                joined.Add(next);
                open.Enqueue((next, floor));
            }
        return joined;
    }

    /// <summary>Whether a point could be seen from this ground.</summary>
    private bool Near(Vector3 point) => !grid.Usable || point.X > grid.Min.X - Far && point.X < grid.Max.X + Far && point.Z > grid.Min.Z - Far && point.Z < grid.Max.Z + Far;

    /// <summary>Whether something stands between the middles of the two squares, as high as the player's eyes.</summary>
    private bool Stands(SeenWall wall) => sight.Ground.Barriers.Stops(Reaching.Body, Middle(wall.Of, sight.Eyes.Y), Middle(wall.Beyond, sight.Eyes.Y));

    /// <summary>What two squares that lie side by side have between them.</summary>
    private static SeenWall? Between(SeenSquare one, SeenSquare other) =>
        one.X == other.X && Math.Abs(one.Z - other.Z) == 1 ? new(one.Z > other.Z ? one : other, true) : one.Z == other.Z && Math.Abs(one.X - other.X) == 1 ? new(one.X > other.X ? one : other, false) : null;

    private static string Letter(int number) => ((char)(number < 26 ? 'a' + number : number < 52 ? 'A' + number - 26 : '?')).ToString();
    private static SeenSquare SquareOf(Vector3 point) => new((int)MathF.Floor(point.X), (int)MathF.Floor(point.Z));

    private static Vector3 Middle(SeenSquare square, float height) => new(square.X + .5f, height, square.Z + .5f);

    /// <summary>Whether there is anywhere in a square to stand, on a floor about this high. A way through may be narrower than a square.</summary>
    private bool Standing(SeenSquare square, float height) => Floor(square, height, 2) is not null;

    /// <summary>The floor in a square nearest to a height and no further from it than this, where somebody can stand on it.</summary>
    private float? Floor(SeenSquare square, float height, float within)
    {
        float? nearest = null;
        float least = within;
        float cell = (float)grid.Config.CellSize;
        for (float z = MathF.Min(cell, 1) / 2; z < 1; z += cell)
            for (float x = MathF.Min(cell, 1) / 2; x < 1; x += cell)
            {
                (long column, long row) = grid.ColumnAt(new Vector3(square.X + x, height, square.Z + z));
                foreach (GridSupport support in grid.Column(column, row))
                    if (MathF.Abs(support.StandingY - height) is var off && off < least && !grid.Blocks(support.Cell)) (nearest, least) = (support.StandingY, off);
            }
        return nearest;
    }
}
