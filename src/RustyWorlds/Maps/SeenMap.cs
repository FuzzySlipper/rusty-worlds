using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace RustyWorlds.Maps;

/// <summary>How a map draws itself: how finely, how much of it is kept, and how much looking goes into it. All of it is the game's to set.</summary>
public sealed record SeenRules
{
    /// <summary>The side of a square of the map, in metres. What is thinner than this can still be seen, and takes a whole square.</summary>
    public float Fine { get; init; } = .5f;

    /// <summary>How far they make out the ground, in metres. A game with darkness says less.</summary>
    public float Far { get; init; } = 20;

    /// <summary>
    /// How high a storey is, in metres. Passages that cross over each other are kept apart when they are more than this from floor to floor.
    /// </summary>
    public float Storey { get; init; } = 3;

    /// <summary>How many looks go out at each step. This is all it costs, and nothing goes by how long anything takes.</summary>
    public int Looks { get; init; } = 12;

    /// <summary>
    /// After so many looks from one spot in one direction there is nothing more to be found there, and it costs nothing until they move,
    /// turn or a door does.
    /// </summary>
    public int Enough { get; init; } = 1200;

    /// <summary>How far to each side and up and down of where they face they see, in degrees.</summary>
    public float ToTheSide { get; init; } = 50;
    public float UpAndDown { get; init; } = 40;

    /// <summary>
    /// How many tiles of <see cref="SeenMap.Side"/> squares by as many are kept. When there are more, the one that was drawn on longest ago is
    /// forgotten.
    /// </summary>
    public int MostTiles { get; init; } = 1024;
}

/// <summary>A piece of the map: which it is, counted from the map's zero to the east, by storeys and to the south.</summary>
public readonly record struct TileAt(int X, int Storey, int Z);

/// <summary>A piece of the map as it is drawn, a mark for each square, row by row from the north-west, for a save and for the page.</summary>
public readonly record struct SeenTile(TileAt At, string Squares);

/// <summary>
/// A map that draws itself from what the player has really looked at. Looks go out from their eyes within what they have before them. Where one ends on
/// something level there is floor, and where it ends on something upright there is a wall. It doesn't know how the place was made, so it is the
/// same for a house, a cellar and a cave, and it needs no grid to walk by.
/// <para>Everything is in the map's own coordinates, which stay put when the scene's origin moves.</para>
/// </summary>
public sealed class SeenMap
{
    /// <summary>How many squares a tile has on each side.</summary>
    public const int Side = 16;

    /// <summary>The marks of a square: floor, a wall, something one looks over, and what they haven't seen.</summary>
    public const char Open = SeenGround.Open, Solid = SeenGround.Solid, Low = '+', Unseen = SeenGround.Unseen;

    /// <summary>What faces up at least this much is floor, also when it is steep, and as much down is a ceiling, which is on no map.</summary>
    private const float Level = .6f;

    /// <summary>Another spot is one this far from the last, in metres, and another direction one turned this far, in radians.</summary>
    private const float Moves = .25f, Turns = .1f;

    /// <summary>What is this near to the height of their eyes, in metres, stands in the way of a level look. What ends lower they look over.</summary>
    private const float Beside = .5f;

    /// <summary>What begins this far over their eyes is over their head too, such as a beam.</summary>
    private const float Over = .2f;

    private sealed class Tile(TileAt at)
    {
        internal readonly TileAt At = at;
        internal readonly char[] Squares = NewSquares();
        internal long Revision;
        // Its place in the order in which they were drawn on last.
        internal LinkedListNode<Tile>? Node;

        private static char[] NewSquares()
        {
            char[] squares = new char[Side * Side];
            Array.Fill(squares, Unseen);
            return squares;
        }
    }

    private readonly SeenRules rules;
    private readonly Dictionary<TileAt, Tile> tiles = [];
    // The one drawn on longest ago comes first.
    private readonly LinkedList<Tile> order = new();
    private (Vector3 Eyes, Vector3 Forward, ulong Doors)? from;
    private int looks;

    /// <param name="rules">How finely, how much, and how far.</param>
    /// <param name="was">What had been seen before a save, the oldest first, or null.</param>
    public SeenMap(SeenRules rules, IReadOnlyList<SeenTile>? was = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (!(rules.Fine > 0) || !(rules.Far > 0) || !(rules.Storey > 0) || rules.Looks < 0 || rules.MostTiles < 1) throw new ArgumentException("A map that draws itself needs a size for its squares, a distance, a height for its storeys and room for a tile.", nameof(rules));
        this.rules = rules;
        foreach (SeenTile one in was ?? [])
        {
            if (one.Squares.Length != Side * Side) throw new ArgumentException($"A tile has {Side * Side} squares and not {one.Squares.Length}.", nameof(was));
            one.Squares.CopyTo(Drawn(one.At).Squares);
        }
    }

    public SeenRules Rules => rules;

    /// <summary>Goes up whenever a square changes, so that a save and a page know whether there is anything new.</summary>
    public long Revision { get; private set; }

    public int Tiles => tiles.Count;

    /// <summary>How many lines have gone out so far, for whoever wants to know what it costs.</summary>
    public long Looked { get; private set; }

    /// <summary>
    /// Looks at what is before the player and remembers it. Given at every step while they are on this map.
    /// </summary>
    /// <param name="barriers">What a look ends at, in the scene.</param>
    /// <param name="eyes">Where they look from, and which way, in the scene.</param>
    /// <param name="feet">Where they stand, in the scene.</param>
    /// <param name="zero">Where the map's coordinates begin in the scene.</param>
    public void Look(Barriers barriers, in Gaze eyes, Vector3 feet, Vector3 zero)
    {
        ArgumentNullException.ThrowIfNull(barriers);
        Vector3 forward = Vector3.Normalize(eyes.Forward), at = eyes.Eyes - zero;
        if (from is not { } last || Vector3.DistanceSquared(last.Eyes, at) > Moves * Moves || Vector3.Dot(last.Forward, forward) < MathF.Cos(Turns) || last.Doors != barriers.Revision)
            (from, looks) = ((at, forward, barriers.Revision), 0);
        if (looks >= rules.Enough) return;
        const float radians = MathF.PI / 180;
        float yaw = Facing.Yaw(forward), pitch = MathF.Asin(Math.Clamp(forward.Y, -1, 1));
        // What is about as high as they stand is on their own storey, so that a step or a slope doesn't lie between two.
        int floor = StoreyOf(feet.Y - zero.Y);
        // They know that there is floor where they stand, without looking down.
        if (looks == 0) Draw(feet - zero, floor, Open);
        for (int left = rules.Looks; left > 0 && looks < rules.Enough; left--)
        {
            // The next of a row that fills what they have before them evenly from the start, and is the same each time.
            float across = Fraction(.5 + looks * .7548776662466927) * 2 - 1;
            (float sin, float cos) = MathF.SinCos(Pitch(Fraction(.5 + looks * .5698402909980532), looks % 8 == 7, pitch, eyes.Eyes.Y - feet.Y));
            looks++;
            Looked++;
            Vector3 way = Facing.Forward(yaw + across * rules.ToTheSide * radians) * cos + Vector3.UnitY * sin;
            float far = barriers.Clear(Reaching.Look, eyes.Eyes, eyes.Eyes + way * rules.Far, out SpatialHit met);
            OpenUp(barriers, at, zero, way, far, floor, ref left);
            if (!met.Present || met.StartSolid) continue;
            Vector3 facing = met.Normal, end = at + way * far;
            int storey = end.Y > feet.Y - zero.Y - 1 && end.Y < feet.Y - zero.Y + rules.Storey ? floor : StoreyOf(end.Y);
            if (facing.Y > Level) Draw(end, storey, Open);
            // A little way into the wall, so that the square is the wall's own and not the one that people walk in before it. What is over
            // their heads is a ceiling, or stands over a doorway.
            else if (facing.Y > -Level && end.Y < at.Y + Over) Upright(barriers, at, zero, end, facing, storey, ref left);
        }
    }

    /// <summary>
    /// How far up or down a look goes. Most of them go to the floor, had it no end, and as many to that far off as to that near by. So they find
    /// the floor or the wall before it, and few are lost on the ceiling. The others see what rises before them.
    /// </summary>
    private float Pitch(float part, bool rises, float pitch, float height)
    {
        float reach = rules.UpAndDown * MathF.PI / 180, lowest = MathF.Max(pitch - reach, -1.55f), highest = MathF.Min(pitch + reach, 1.55f);
        float nearest = lowest < 0 && height > 0 ? height / MathF.Tan(-lowest) : float.PositiveInfinity;
        // Nothing below what they have before them is ever looked at. Where the floor is too far off for them, there is nothing to aim at.
        if (rises || nearest >= rules.Far) return float.Lerp(rises && highest > 0 ? MathF.Max(lowest, 0) : lowest, highest, part);
        return -MathF.Atan(height / float.Lerp(nearest, highest < 0 ? MathF.Min(rules.Far, height / MathF.Tan(-highest)) : rules.Far, part));
    }

    /// <summary>What they know of a square, by a point in it.</summary>
    public char At(Vector3 point)
    {
        (TileAt tile, int square) = SquareOf(point, StoreyOf(point.Y));
        return tiles.TryGetValue(tile, out Tile? there) ? there.Squares[square] : Unseen;
    }

    /// <summary>The storey a height is on.</summary>
    public int StoreyOf(float height) => (int)MathF.Floor((height + .1f) / rules.Storey);

    /// <summary>Everything seen so far, for a save, in the order in which it was drawn on last.</summary>
    public IReadOnlyList<SeenTile> Read() => [.. order.Select(tile => new SeenTile(tile.At, new string(tile.Squares)))];

    /// <summary>Adds the tiles that have changed since a revision, the oldest change first, and says up to which revision that goes.</summary>
    /// <param name="since">What whoever asks has already, or 0 for nothing.</param>
    /// <param name="most">How many at most. The others come the next time.</param>
    /// <param name="into">What they are added to.</param>
    public long Since(long since, int most, List<SeenTile> into)
    {
        if (since >= Revision) return Revision;
        // Whoever draws on a tile puts it last, so they stand in the order of their revisions.
        LinkedListNode<Tile>? node = order.Last;
        while (node?.Previous is LinkedListNode<Tile> before && before.Value.Revision > since) node = before;
        long upTo = since;
        for (; node is not null && most > 0; node = node.Next)
        {
            if (node.Value.Revision <= since) continue;
            into.Add(new(node.Value.At, new string(node.Value.Squares)));
            upTo = node.Value.Revision;
            most--;
        }
        return node is null ? Revision : upTo;
    }

    /// <summary>Where the ground they have seen begins and ends, X to the east and Y to the south, or null when there is none.</summary>
    public (Vector2 Least, Vector2 Most)? Bounds
    {
        get
        {
            if (tiles.Count == 0) return null;
            Vector2 least = new(float.PositiveInfinity), most = new(float.NegativeInfinity);
            foreach (TileAt at in tiles.Keys)
            {
                least = Vector2.Min(least, new Vector2(at.X, at.Z) * Side * rules.Fine);
                most = Vector2.Max(most, new Vector2(at.X + 1, at.Z + 1) * Side * rules.Fine);
            }
            return (least, most);
        }
    }

    /// <summary>What stands upright is a wall, unless a level look goes over it. Where they met it low, one more look says which.</summary>
    private void Upright(Barriers barriers, Vector3 at, Vector3 zero, Vector3 end, Vector3 facing, int storey, ref int left)
    {
        Vector3 inside = end - facing * (rules.Fine / 2);
        (TileAt tile, int square) = SquareOf(inside, storey);
        if (tiles.TryGetValue(tile, out Tile? there) && there.Squares[square] == Solid) return;
        bool stops = end.Y > at.Y - Beside;
        if (!stops)
        {
            // A step has only so many looks. A later one comes here again.
            if (left <= 1) return;
            left--;
            Looked++;
            // On to a little behind its face, level but for a hand's breadth, so that it doesn't go along under a beam.
            Vector3 level = new(end.X - at.X, 0, end.Z - at.Z);
            stops = barriers.Stops(Reaching.Look, at + zero - Vector3.UnitY * .1f, at + zero - Vector3.UnitY * .1f + level + Vector3.Normalize(level) * MathF.Min(.1f, rules.Fine / 2));
        }
        Draw(inside, storey, stops ? Solid : Low);
    }

    /// <summary>
    /// Where a level look got through, a wall may be gone, as where a door stood that is open now. It may also be a thin one that doesn't
    /// fill its square, and so a short line across the square both ways says which. Each of those counts as a look.
    /// </summary>
    private void OpenUp(Barriers barriers, Vector3 at, Vector3 zero, Vector3 way, float far, int floor, ref int left)
    {
        (TileAt, int) last = default;
        for (float along = rules.Fine / 2; along < far - rules.Fine && MathF.Abs(way.Y) * along < Beside; along += rules.Fine / 2)
        {
            Vector3 point = at + way * along;
            (TileAt tile, int square) = SquareOf(point, floor);
            if ((tile, square) == last || !tiles.TryGetValue(tile, out Tile? there) || there.Squares[square] != Solid) continue;
            if (left <= 2) return;
            left -= 2;
            Looked += 2;
            last = (tile, square);
            Vector3 middle = new Vector3((MathF.Floor(point.X / rules.Fine) + .5f) * rules.Fine, at.Y, (MathF.Floor(point.Z / rules.Fine) + .5f) * rules.Fine) + zero;
            Vector3 east = Vector3.UnitX * (rules.Fine / 2), south = Vector3.UnitZ * (rules.Fine / 2);
            if (!barriers.Stops(Reaching.Look, middle - east, middle + east) && !barriers.Stops(Reaching.Look, middle - south, middle + south)) Set(there, square, Open);
        }
    }

    private void Draw(Vector3 point, int storey, char mark)
    {
        (TileAt at, int square) = SquareOf(point, storey);
        tiles.TryGetValue(at, out Tile? there);
        // A square with a wall in it is a wall, also when there is floor before that.
        if (Rank(mark) > Rank(there?.Squares[square] ?? Unseen)) Set(there ?? Drawn(at), square, mark);

        static int Rank(char of) => of switch { Solid => 3, Low => 2, Open => 1, _ => 0 };
    }

    private void Set(Tile tile, int square, char mark)
    {
        tile.Squares[square] = mark;
        Touch(tile);
    }

    private void Touch(Tile tile)
    {
        tile.Revision = ++Revision;
        order.Remove(tile.Node!);
        order.AddLast(tile.Node!);
    }

    private Tile Drawn(TileAt at)
    {
        if (tiles.TryGetValue(at, out Tile? there)) return there;
        if (tiles.Count >= rules.MostTiles)
        {
            Tile oldest = order.First!.Value;
            order.RemoveFirst();
            tiles.Remove(oldest.At);
        }
        Tile tile = new(at);
        tile.Node = order.AddLast(tile);
        tile.Revision = ++Revision;
        tiles.Add(at, tile);
        return tile;
    }

    private (TileAt, int) SquareOf(Vector3 point, int storey)
    {
        int x = (int)MathF.Floor(point.X / rules.Fine), z = (int)MathF.Floor(point.Z / rules.Fine);
        int tileX = (int)MathF.Floor((float)x / Side), tileZ = (int)MathF.Floor((float)z / Side);
        return (new(tileX, storey, tileZ), (z - tileZ * Side) * Side + (x - tileX * Side));
    }

    private static float Fraction(double number) => (float)(number - Math.Floor(number));
}
