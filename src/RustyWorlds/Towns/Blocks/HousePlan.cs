using System.Numerics;

namespace RustyWorlds.Towns.Blocks;

/// <summary>A door of a house.</summary>
/// <param name="Name">The game's word for it, which no other door of the house has.</param>
/// <param name="Step">Its doorstep, in metres from the middle of the house's foot: to the right as one looks out of the front, up, and out.</param>
/// <param name="Yaw">Which way one looks who comes out of it, in radians: 0 is out of the front.</param>
public readonly record struct HouseDoor(string Name, Vector3 Step, float Yaw = 0);

/// <summary>A house that a game can build, on any plot that has room for it.</summary>
/// <param name="Name">The game's word for it. Two of the same don't stand near each other if there is anything else to choose.</param>
/// <param name="Kind">What it is, in the game's word (<see cref="Building.Kind"/>).</param>
/// <param name="Size">How wide it is along the front, and how deep, in metres.</param>
/// <param name="Height">How high it is.</param>
public sealed record HousePlan(string Name, string Kind, Vector2 Size, float Height)
{
    private readonly IReadOnlyList<HouseDoor>? doors;
    private readonly IReadOnlyList<RoomFor>? rooms;

    /// <summary>Its doors. Without any said it has one in the middle of the front. An empty plot has none.</summary>
    public IReadOnlyList<HouseDoor> Doors { get => doors ?? [new("door", new(0, 0, Size.Y / 2 + .7f))]; init => doors = value; }

    /// <summary>What one can do in it, the best spot for each thing first.</summary>
    public IReadOnlyList<LocalSpot> Spots { get; init; } = [];

    /// <summary>What it is good for, and for how many, as is known from afar. Without this said it is what the spots come to.</summary>
    public IReadOnlyList<RoomFor> Rooms { get => rooms ?? RoomsOf(Spots.Select(spot => spot.For)); init => rooms = value; }

    /// <summary>The corners of its foot, in its own coordinates.</summary>
    internal Vector3[] Corners() => [new(-Size.X / 2, 0, Size.Y / 2), new(Size.X / 2, 0, Size.Y / 2), new(Size.X / 2, 0, -Size.Y / 2), new(-Size.X / 2, 0, -Size.Y / 2)];

    internal static IReadOnlyList<RoomFor> RoomsOf(IEnumerable<GoodFor> spots) => [.. spots.GroupBy(one => one).Select(same => new RoomFor(same.Key, same.Count()))];
}

/// <summary>A plot in a town that is being made up, for the game to say which houses suit it.</summary>
/// <param name="Town">The town.</param>
/// <param name="Cell">The cell its block lies in.</param>
/// <param name="Block">The block.</param>
/// <param name="Plot">The plot, as the block lies.</param>
public readonly record struct PlotAt(TownShape Town, Cell Cell, TurnedBlock Block, Plot Plot);
