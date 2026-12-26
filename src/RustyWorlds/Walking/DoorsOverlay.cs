using System.Numerics;
using RustyWorlds.Developing;

namespace RustyWorlds.Walking;

/// <summary>
/// Every door near by: green where it stands open and red where it is shut, and beside it whether the grid lets a walker through. The two
/// ought to agree. An open door with no way through it is a wall to everyone who walks.
/// </summary>
/// <param name="doors">The game's doors.</param>
/// <param name="grid">The grid that people walk by where the player is, or null while there is none.</param>
/// <param name="reach">How far off a door is drawn, in metres.</param>
public sealed class DoorsOverlay(IDoors doors, Func<WalkGrid?> grid, float reach = 40) : IOverlay
{
    /// <summary>How far before and behind a door the way through it is asked for, in metres, and how many cells that search may visit.</summary>
    private const float Beside = 1;
    private const uint MostVisited = 256;

    // What the grid said of each door as both were then.
    private readonly Dictionary<ulong, string> ways = [];
    private (ulong Doors, WalkGrid? Grid, ulong Revision) asked;

    public string Name => "doors";
    public string Shows => "Every door, open or shut, and whether there is a way through it for walkers.";

    public void Draw(Drawing on)
    {
        WalkGrid? walked = grid();
        if (asked != (doors.Revision, walked, walked?.Revision ?? 0))
        {
            asked = (doors.Revision, walked, walked?.Revision ?? 0);
            ways.Clear();
        }
        foreach (Door door in doors.All)
        {
            Vector3 middle = (door.Min + door.Max) / 2;
            if (!on.IsNear(middle, reach)) continue;
            on.Box(door.Min, door.Max, door.Shut ? Ink.Refused : Ink.Fine, door.Turn);
            if (!ways.TryGetValue(door.Key, out string? way)) ways[door.Key] = way = Through(door, walked);
            on.Words(middle with { Y = door.Max.Y + .3f }, $"door {door.Key} {(door.Shut ? "shut" : "open")}, {way}", (way == Open) == door.Shut && way is Open or Closed ? Ink.Refused : Ink.Fine);
        }
    }

    public void Off()
    {
        ways.Clear();
        asked = default;
    }

    private const string Open = "a way through", Closed = "no way through", Above = "above the floor";

    /// <summary>Whether the grid leads from one side of a door to the other in little more than a straight line.</summary>
    private static string Through(in Door door, WalkGrid? grid)
    {
        Vector3 middle = ((door.Min + door.Max) / 2) with { Y = door.Min.Y };
        if (grid is null || !grid.Covers(middle + Vector3.UnitY * .1f)) return "off the grid";
        // Its thin side faces the rooms that it parts.
        Vector3 size = door.Max - door.Min, off = Facing.Forward(door.Turn + (size.X < size.Z ? MathF.PI / 2 : 0)) * (Beside + MathF.Min(size.X, size.Z) / 2);
        // Nobody walks through a shutter over a counter, open or shut.
        StandInSearch near = new(2, (float)grid.Config.Character.Surface.MaximumStepHeight + .05f, Beside);
        if (grid.StandIn(middle - off, near) is not Vector3 one || grid.StandIn(middle + off, near) is not Vector3 other) return grid.StandIn(middle, near with { Level = 2, Within = 3 }) is null ? Closed : Above;
        return grid.Leads(one, other, (int)(Bodies.Planar(other - one) / grid.Config.CellSize * 1.5) + 2, MostVisited) ? Open : Closed;
    }
}
