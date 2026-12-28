using System.Numerics;

namespace RustyWorlds.Towns.Blocks;

/// <summary>A side of a block or of a town, as it is laid before the town is turned: north is -Z and east is +X.</summary>
public enum BlockSide { North, East, South, West }

/// <summary>Where a block lies in a town: columns go east, and rows go south.</summary>
public readonly record struct Cell(int Column, int Row)
{
    /// <summary>The one beside it on that side.</summary>
    public Cell Beside(BlockSide side) => side switch
    {
        BlockSide.North => new(Column, Row - 1),
        BlockSide.East => new(Column + 1, Row),
        BlockSide.South => new(Column, Row + 1),
        _ => new(Column - 1, Row),
    };

    public override string ToString() => $"{Column},{Row}";
}

/// <summary>Which way a block is laid. First it is mirrored, so that north and south change places, and then it is turned.</summary>
/// <param name="Quarters">How many quarter turns, clockwise from above.</param>
/// <param name="Mirrored">Whether it is mirrored.</param>
public readonly record struct Turning(int Quarters, bool Mirrored = false)
{
    /// <summary>All eight ways in which a square can lie.</summary>
    public static IReadOnlyList<Turning> All { get; } = [new(0), new(1), new(2), new(3), new(0, true), new(1, true), new(2, true), new(3, true)];

    public int Quarters { get; init; } = (Quarters % 4 + 4) % 4;

    /// <summary>Where a side comes to lie.</summary>
    public BlockSide Of(BlockSide side) => (BlockSide)(((Mirrored && side is (BlockSide.North or BlockSide.South) ? 2 - (int)side : (int)side) + Quarters) % 4);

    /// <summary>Where a point of a block comes to lie.</summary>
    /// <param name="at">East and south from the north-west corner, in metres.</param>
    /// <param name="side">How long a block's side is.</param>
    public Vector2 Of(Vector2 at, float side)
    {
        if (Mirrored) at.Y = side - at.Y;
        for (int i = 0; i < Quarters; i++) at = new(side - at.Y, at.X);
        return at;
    }

    /// <summary>Which way somebody looks who looked along this yaw.</summary>
    public float Of(float yaw) => MathF.IEEERemainder((Mirrored ? MathF.PI - yaw : yaw) + Quarters * (MathF.PI / 2), MathF.Tau);

    public override string ToString() => $"{Quarters * 90}°{(Mirrored ? " mirrored" : "")}";
}

/// <summary>A place for a house in a block.</summary>
/// <param name="Name">The game's word for it, which no other plot of the block has. A block that is swapped for this one has a plot of the same name in the same place.</param>
/// <param name="At">Its middle, east and south from the block's north-west corner, in metres.</param>
/// <param name="Yaw">Which way the front of the house looks, in radians.</param>
/// <param name="Size">How wide it is along the front, and how deep, in metres.</param>
public sealed record Plot(string Name, Vector2 At, float Yaw, Vector2 Size)
{
    /// <summary>The game's words for what belongs here. Its rules count them, and it chooses the house by them.</summary>
    public IReadOnlyList<string> Words { get; init; } = [];

    /// <summary>How far it may reach out of the block, in metres, such as for a mill that stands over the water. What lies there is the game's to know.</summary>
    public float Beyond { get; init; }

    /// <summary>The corners in order, each pushed outwards by so much.</summary>
    internal Vector2[] Corners(float beyond = 0)
    {
        (float sin, float cos) = MathF.SinCos(Yaw);
        Vector2 right = new Vector2(cos, sin) * (Size.X / 2 + beyond), ahead = new Vector2(sin, -cos) * (Size.Y / 2 + beyond);
        return [At - right + ahead, At + right + ahead, At + right - ahead, At - right - ahead];
    }

    /// <summary>Whether a point lies on it, or less than this far beside it.</summary>
    internal bool Holds(Vector2 point, float beyond = 0)
    {
        (float sin, float cos) = MathF.SinCos(Yaw);
        Vector2 off = point - At;
        return MathF.Abs(off.X * cos + off.Y * sin) < Size.X / 2 + beyond && MathF.Abs(off.X * sin - off.Y * cos) < Size.Y / 2 + beyond;
    }
}

/// <summary>A stretch of street in a block. Where it leaves the block it ends in the middle of that side.</summary>
/// <param name="Name">The game's word for it, which no other street of the block has.</param>
/// <param name="Line">The points along its middle, east and south from the block's north-west corner.</param>
/// <param name="Width">How wide it is, in metres.</param>
public sealed record BlockStreet(string Name, IReadOnlyList<Vector2> Line, float Width);

/// <summary>A spot in something that is laid somewhere later: in a block, in a house or at a gate.</summary>
/// <param name="Name">The game's word for it, which no other spot there has.</param>
/// <param name="For">What it is good for, and for whom.</param>
/// <param name="At">
/// Where it is, in metres. In a block that is east, up and south from its north-west corner. In a house or at a gate it is to the right as one looks out of the front, up, and out, from the middle of
/// its foot.
/// </param>
/// <param name="Yaw">Which way one looks there, in radians: 0 is north in a block, and out of the front in a house.</param>
/// <param name="Cover">What there is overhead.</param>
public sealed record LocalSpot(string Name, GoodFor For, Vector3 At, float Yaw = 0, Cover Cover = Cover.None)
{
    /// <summary>Where one sits or lies who has come here, in the same coordinates, or null where one stands.</summary>
    public Rest? Rest { get; init; }
}

/// <summary>
/// A square piece of town that somebody drew by hand: a stretch of street, a yard, a few plots for houses. A town is made of them (<see cref="TownMaker"/>).
/// </summary>
/// <param name="Name">The game's word for it, which no other block has.</param>
/// <param name="North">What its north side is, in the game's word: a street, open ground, water. Two blocks lie beside each other where their sides are the same, unless the game says otherwise.</param>
/// <param name="East">What its east side is.</param>
/// <param name="South">What its south side is.</param>
/// <param name="West">What its west side is.</param>
public sealed record Block(string Name, string North, string East, string South, string West)
{
    /// <summary>The game's words for the whole block, such as what it is in a town. Its rules count them together with those of the plots.</summary>
    public IReadOnlyList<string> Words { get; init; } = [];

    public IReadOnlyList<Plot> Plots { get; init; } = [];
    public IReadOnlyList<BlockStreet> Streets { get; init; } = [];

    /// <summary>What there is to do in the open: a bench, a well.</summary>
    public IReadOnlyList<LocalSpot> Spots { get; init; } = [];

    /// <summary>
    /// What the ground is laid with, in letters of the game's own: as many rows as each has letters, from north to south. Worlds only turns it along (<see cref="BlockTown.GroundAt"/>). It may be left out.
    /// </summary>
    public IReadOnlyList<string> Ground { get; init; } = [];

    /// <summary>The ways in which it may lie. That is all eight, unless something in it only works in some.</summary>
    public IReadOnlyList<Turning> Turnings { get; init; } = Turning.All;

    /// <summary>Whether it is only there to be swapped in later (<see cref="BlockTown.With"/>), and never laid when a town is made.</summary>
    public bool OnlyToSwap { get; init; }

    internal string At(BlockSide side) => side switch { BlockSide.North => North, BlockSide.East => East, BlockSide.South => South, _ => West };
}
