using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Walking;

namespace Crossroads.Walking;

/// <summary>
/// Where the pack is met: its den to the north (-Z), a door, a corridor wide enough for one abreast at a fight, and the
/// room the player starts in. Everything is given for an origin at the middle of the corridor.
/// </summary>
internal static class Hall
{
    internal const float HalfWidth = 5, HalfLength = 12, CorridorEnd = 4, CorridorHalfWidth = .8f, DoorHalfWidth = .7f, DoorHeight = 2.4f;
    private const float Height = 3.2f, Thick = .4f;

    private static readonly Color Floor = new(.34f, .30f, .25f, 1), Wall = new(.55f, .56f, .52f, 1);

    internal static readonly Box[] Boxes =
    [
        Solid(new(-HalfWidth - Thick, -.5f, -HalfLength - Thick), new(HalfWidth + Thick, 0, HalfLength + Thick), Floor),
        Solid(new(-HalfWidth - Thick, 0, -HalfLength - Thick), new(-HalfWidth, Height, HalfLength + Thick), Wall),
        Solid(new(HalfWidth, 0, -HalfLength - Thick), new(HalfWidth + Thick, Height, HalfLength + Thick), Wall),
        Solid(new(-HalfWidth, 0, -HalfLength - Thick), new(HalfWidth, Height, -HalfLength), Wall),
        Solid(new(-HalfWidth, 0, HalfLength), new(HalfWidth, Height, HalfLength + Thick), Wall),
        // The den's wall, with its doorway and the lintel over it.
        Solid(new(-HalfWidth, 0, -CorridorEnd - Thick), new(-DoorHalfWidth, Height, -CorridorEnd), Wall),
        Solid(new(DoorHalfWidth, 0, -CorridorEnd - Thick), new(HalfWidth, Height, -CorridorEnd), Wall),
        Solid(new(-DoorHalfWidth, DoorHeight, -CorridorEnd - Thick), new(DoorHalfWidth, Height, -CorridorEnd), Wall),
        // The corridor's sides, and the wall of the player's room either side of its mouth.
        Solid(new(-CorridorHalfWidth - Thick, 0, -CorridorEnd), new(-CorridorHalfWidth, Height, CorridorEnd), Wall),
        Solid(new(CorridorHalfWidth, 0, -CorridorEnd), new(CorridorHalfWidth + Thick, Height, CorridorEnd), Wall),
        Solid(new(-HalfWidth, 0, CorridorEnd - Thick), new(-CorridorHalfWidth - Thick, Height, CorridorEnd), Wall),
        Solid(new(CorridorHalfWidth + Thick, 0, CorridorEnd - Thick), new(HalfWidth, Height, CorridorEnd), Wall),
    ];

    /// <summary>The door's leaf as it fills the doorway.</summary>
    internal static readonly (Vector3 Min, Vector3 Max) Leaf = (new(-DoorHalfWidth, 0, -CorridorEnd - .25f), new(DoorHalfWidth, DoorHeight, -CorridorEnd - .15f));

    /// <summary>Where the flood stands when it has risen: across the corridor from wall to wall.</summary>
    internal static readonly (Vector3 Min, Vector3 Max) Flood = (new(-CorridorHalfWidth, 0, 1), new(CorridorHalfWidth, .5f, 3));

    private static Box Solid(Vector3 min, Vector3 max, Color color) => new((min + max) / 2, max - min, color);
}

/// <summary>The den's one door.</summary>
internal sealed class DenDoor : IDoors
{
    private readonly Door[] doors = [new(1, Hall.Leaf.Min, Hall.Leaf.Max, Shut: true)];

    public ulong Revision { get; private set; } = 1;
    public IReadOnlyList<Door> All => doors;
    internal Door Leaf => doors[0];

    internal bool Shut
    {
        get => Leaf.Shut;
        set => Change(Leaf with { Shut = value });
    }

    internal void MoveOrigin(Vector3 by) => Change(Leaf with { Min = Leaf.Min + by, Max = Leaf.Max + by });

    private void Change(Door leaf)
    {
        doors[0] = leaf;
        Revision++;
    }
}

/// <summary>Water that rises across the corridor, which no walker's route enters.</summary>
internal sealed class Flood : IGridCells
{
    private bool risen;

    public ulong Revision { get; private set; } = 1;
    internal Vector3 Min { get; private set; } = Hall.Flood.Min;
    internal Vector3 Max { get; private set; } = Hall.Flood.Max;

    internal bool Risen
    {
        get => risen;
        set
        {
            risen = value;
            Revision++;
        }
    }

    internal void MoveOrigin(Vector3 by)
    {
        (Min, Max) = (Min + by, Max + by);
        Revision++;
    }

    internal bool Covers(Vector3 feet) => risen && feet.X >= Min.X && feet.X <= Max.X && feet.Z >= Min.Z && feet.Z <= Max.Z;

    public void AddTo(GridCells cells)
    {
        if (!risen) return;
        (long x, long z) first = cells.ColumnAt(Min), last = cells.ColumnAt(Max);
        for (long z = first.z; z <= last.z; z++)
            for (long x = first.x; x <= last.x; x++)
                // Only the floor it stands on: a floor under it or a gallery over it stays dry.
                foreach (GridSupport support in cells.Column(x, z))
                    if (support.StandingY >= Min.Y - .1f && support.StandingY < Max.Y) cells.Block(support.Cell);
    }
}

/// <summary>
/// Crossroads' own way out of water, in place of the ones Worlds offers: the pack makes for its den, however near the
/// other side is.
/// </summary>
internal sealed class DenwardOut : IWayOut
{
    internal Vector3 Den { get; set; } = new(0, 0, -1);

    public Vector3 Toward(in Walker walker, Vector3 floor, Vector3 goal, ulong grid) => Den;
}
