using System.Numerics;

namespace RustyWorlds.Towns.Blocks;

/// <summary>A cell that gets a block, and the ground it lies on. The land says this.</summary>
/// <param name="Cell">Which one.</param>
/// <param name="Height">How high the block lies. Each is level.</param>
/// <param name="Outside">Whether it lies outside the wall, for a town that has one. It has to lie past the wall on some side, and not in a corner that the wall leaves out.</param>
public readonly record struct CellGround(Cell Cell, float Height = 0, bool Outside = false);

/// <summary>A rule that the game would rather keep, and gives up before it has no town at all.</summary>
/// <param name="Rule">The rule.</param>
/// <param name="Otherwise">What counts in its place once it is given up, such as no mill at all in place of exactly one.</param>
public sealed record RatherRule(TownRule Rule, TownRule? Otherwise = null);

/// <summary>A wall round the town, on a strip of its own round the blocks. Wherever a street leads out it has a gate.</summary>
/// <param name="Name">The game's word for it.</param>
/// <param name="Strip">How wide the strip is, in metres. The wall stands in the middle of it, and what is left on either side one can walk along.</param>
/// <param name="Thick">How thick the wall is. If people are to walk along the top it is as wide as they need.</param>
/// <param name="Height">How high it is.</param>
/// <param name="GateWidth">How wide a gate is.</param>
/// <param name="GateHeight">How high a gate is.</param>
public sealed record WallPlan(string Name, float Strip, float Thick, float Height, float GateWidth, float GateHeight = float.PositiveInfinity)
{
    /// <summary>What there is to do at each gate, also on top of the wall beside it: from the middle of the gate's foot to the right as one looks out, up, and out.</summary>
    public IReadOnlyList<LocalSpot> Spots { get; init; } = [];
}

/// <summary>What a game wants of a town that is to be made up from blocks (<see cref="TownMaker"/>).</summary>
/// <param name="Name">The town's name. All the choices follow from it.</param>
/// <param name="Blocks">The blocks to choose from.</param>
/// <param name="Cells">Which cells get a block, and how high each lies. They need be no rectangle.</param>
public sealed record TownWish(string Name, BlockSet Blocks, IReadOnlyList<CellGround> Cells)
{
    /// <summary>The sides from which one may arrive, in the order in which they are tried. On that side a street has to lead in, and every street of the town is reached from there.</summary>
    public IReadOnlyList<BlockSide> Arrivals { get; init; } = [BlockSide.South];

    /// <summary>What has to be kept.</summary>
    public IReadOnlyList<TownRule> Rules { get; init; } = [];

    /// <summary>What the game would rather keep, with what it gives up first at the front. No more is given up than has to be: before the second one goes, the first is tried again without it, and so on.</summary>
    public IReadOnlyList<RatherRule> Rather { get; init; } = [];

    /// <summary>What the game lays itself. The rest is made up round it. Rules on where something may lie don't count for these, and the others do. No street of theirs may be too steep either.</summary>
    public IReadOnlyDictionary<Cell, TurnedBlock> Fixed { get; init; } = new Dictionary<Cell, TurnedBlock>();

    /// <summary>Which houses suit a plot, in an order that stays the same, or none for a plot that stays empty. Without this no plot gets a house.</summary>
    public Func<PlotAt, IReadOnlyList<HousePlan>>? Houses { get; init; }

    /// <summary>How far apart two of the same house stand from middle to middle, if there is anything else to choose, in metres.</summary>
    public float Apart { get; init; } = 20;

    /// <summary>The wall, or none.</summary>
    public WallPlan? Wall { get; init; }

    /// <summary>The most by which a street may climb from one block to the next, in metres. Where two blocks differ by more, no street goes between them.</summary>
    public float Climbs { get; init; } = 3;

    /// <summary>How far a street goes for each metre that it climbs. The steps lie in the lower block, where its street has to go straight that far.</summary>
    public float Slope { get; init; } = 2;

    /// <summary>The dice, and the order in which the cells get their blocks.</summary>
    public TownDraws? Draws { get; init; }

    /// <summary>How many blocks are tried before a search is given up. There is one for each side from which one may arrive, and again for each rule that is given up.</summary>
    public int Tries { get; init; } = 200_000;

    /// <summary>
    /// Whether the search looks ahead and turns back as soon as something can't come out any more, and begins again in another order when it gets nowhere. Mostly it finds the same town, only much sooner.
    /// Where the search is long it can be another one, or one where there was none. So a game that wants exactly the towns it had before turns this off.
    /// </summary>
    public bool LooksAhead { get; init; } = true;

    /// <summary>Where the middle of the blocks lies, and which way the town's north looks from there, in radians. The heights of the cells are over this.</summary>
    public Vector3 Middle { get; init; }
    public float Yaw { get; init; }

    /// <summary>What a house is called. Without this it is <see cref="HousePlan.Name"/>.</summary>
    public Func<PlotAt, HousePlan, string>? HouseName { get; init; }

    /// <summary>What a street of a block is called in the town. No two may have the same name. Without this it is its name in the block with the cell.</summary>
    public Func<Cell, BlockStreet, string>? StreetName { get; init; }

    /// <summary>What a way in is called, by the cell it leads into and the side. No two may have the same name. Without this it is the side with the cell.</summary>
    public Func<Cell, BlockSide, string>? WayName { get; init; }
}
