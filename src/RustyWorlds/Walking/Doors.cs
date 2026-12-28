using System.Numerics;
using Rusty.Engine;

namespace RustyWorlds.Walking;

/// <summary>
/// One door: its key, the box it fills when shut, in the session's coordinates, whether it is shut now, and how far that box
/// is turned about the vertical through its middle, in radians (<see cref="Facing"/>).
/// </summary>
public readonly record struct Door(ulong Key, Vector3 Min, Vector3 Max, bool Shut, float Turn = 0f)
{
    /// <summary>Two turns that differ by less than this are the same, in radians.</summary>
    private const float Straight = .001f;

    /// <summary>How long a piece is of a door that stands askew, in metres.</summary>
    private const float Piece = .15f;

    /// <summary>
    /// The upright boxes this door fills, for what knows no others, as a ray that asks after colliders. One that stands askew
    /// is cut into short pieces, or the box round it would stand far out of it on either side.
    /// </summary>
    public IEnumerable<(Vector3 Min, Vector3 Max)> Upright()
    {
        if (MathF.Abs(MathF.IEEERemainder(Turn, MathF.PI)) < Straight)
        {
            yield return (Min, Max);
            yield break;
        }
        Vector3 middle = (Min + Max) / 2f, half = (Max - Min) / 2f;
        bool askew = MathF.Abs(MathF.IEEERemainder(Turn, MathF.PI / 2f)) >= Straight, alongX = half.X >= half.Z;
        int pieces = askew ? Math.Max(1, (int)MathF.Ceiling(2f * MathF.Max(half.X, half.Z) / Piece)) : 1;
        half /= alongX ? new Vector3(pieces, 1f, 1f) : new Vector3(1f, 1f, pieces);
        (float sin, float cos) = MathF.SinCos(Turn);
        Vector3 along = alongX ? new(half.X * cos, 0f, half.X * sin) : new(-half.Z * sin, 0f, half.Z * cos);
        Vector3 reach = new(MathF.Abs(half.X * cos) + MathF.Abs(half.Z * sin), half.Y, MathF.Abs(half.X * sin) + MathF.Abs(half.Z * cos));
        for (int i = 0; i < pieces; i++)
        {
            Vector3 its = middle + along * (2 * i + 1 - pieces);
            yield return (its - reach, its + reach);
        }
    }
}

/// <summary>A game's doors, as walking reads them.</summary>
public interface IDoors
{
    /// <summary>Changes whenever a door does: opened, shut, added, taken away or moved with the world's origin.</summary>
    ulong Revision { get; }

    IReadOnlyList<Door> All { get; }
}

/// <summary>
/// The shut doors among a game's doors. A shut door is not in the collision a grid is derived from, so a grid derived while
/// it stands open is right when it shuts: while it is shut, the Engine closes on the grid what a wall of its shape would
/// (<see cref="GridCells.Solid"/>), and it blocks a clear line. A cell beside it or under it that a body fits in off its
/// middle stays open, so a body may be sent nearer the leaf than it fits: <see cref="WalkGround.ClearOfDoors"/> says how
/// near it does.
/// </summary>
public sealed class ShutDoors(IDoors doors) : IGridCells
{
    /// <summary>How far beside a line a box still counts as near it, in metres, so that rounding never leaves out one it touches.</summary>
    private const float Beside = .01f;

    // Each grid's cells as last handed in, which say what these doors close there.
    private readonly Dictionary<ulong, GridCells> closed = [];
    private SpatialEntityCollider[] shut = [], near = [];
    private SpatialBox[] leaves = [];
    private ulong? shutAt, leavesAt;

    public ulong Revision => doors.Revision;

    /// <summary>The shut doors as upright colliders, for a sight, a clear line or a body that they block. One that stands askew is several with its key.</summary>
    public ReadOnlyMemory<SpatialEntityCollider> Colliders
    {
        get
        {
            if (shutAt == doors.Revision) return shut;
            List<SpatialEntityCollider> now = [];
            foreach (Door door in doors.All)
                if (door.Shut)
                    foreach ((Vector3 min, Vector3 max) in door.Upright()) now.Add(new SpatialEntityCollider(door.Key, min, max, 0, 0, true, true, false));
            (shut, near, shutAt) = ([.. now], new SpatialEntityCollider[now.Count], doors.Revision);
            return shut;
        }
    }

    /// <summary>The shut doors as whole boxes, however askew they stand, for what knows such boxes: the Engine's light, and the way a sound takes.</summary>
    internal ReadOnlyMemory<SpatialBox> Leaves
    {
        get
        {
            if (leavesAt == doors.Revision) return leaves;
            List<SpatialBox> now = [];
            // A door of several boxes has one key, and each of its boxes needs a number that is its own, and stays so while others open and shut. The first
            // has the door's. The others are numbered on from one that is worked out from the key, past every number that is taken.
            HashSet<ulong> taken = [.. doors.All.Select(door => door.Key)], begun = [];
            Dictionary<ulong, ulong> last = [];
            foreach (Door door in doors.All)
            {
                ulong id = door.Key;
                if (!begun.Add(id))
                {
                    if (!last.TryGetValue(door.Key, out id)) id = unchecked(door.Key * 0x9E3779B97F4A7C15);
                    while (!taken.Add(id)) id = unchecked(id + 1);
                    last[door.Key] = id;
                }
                // The Engine turns the other way.
                if (door.Shut) now.Add(new SpatialBox(id, door.Min, door.Max, -door.Turn));
            }
            (leaves, leavesAt) = ([.. now], doors.Revision);
            return leaves;
        }
    }

    /// <summary>
    /// The boxes of <see cref="Colliders"/> that reach into the box round two points, so that the Engine, which goes through
    /// all it is given, isn't given a whole town's doors for one line. Good until the next call.
    /// </summary>
    internal ReadOnlyMemory<SpatialEntityCollider> Near(Vector3 one, Vector3 other)
    {
        Vector3 low = Vector3.Min(one, other) - new Vector3(Beside), high = Vector3.Max(one, other) + new Vector3(Beside);
        int count = 0;
        foreach (ref readonly SpatialEntityCollider leaf in Colliders.Span)
            if (leaf.Min.X <= high.X && leaf.Max.X >= low.X && leaf.Min.Z <= high.Z && leaf.Max.Z >= low.Z && leaf.Min.Y <= high.Y && leaf.Max.Y >= low.Y)
                near[count++] = leaf;
        return near.AsMemory(0, count);
    }

    public void AddTo(GridCells cells)
    {
        closed[cells.GridId] = cells;
        foreach (Door door in doors.All)
            if (door.Shut) cells.Solid(door.Min, door.Max, door.Turn);
    }

    /// <summary>Whether they are a part of a grid.</summary>
    internal bool Close(ulong grid) => closed.ContainsKey(grid);

    /// <summary>
    /// Open ground straight out from the nearest shut door to a point whose cell only these doors close, on the point's side
    /// of it. None when anything else closes the cell or one on the way.
    /// </summary>
    internal Vector3? OpenBeside(ulong grid, BodySize body, Vector3 point)
    {
        if (!closed.TryGetValue(grid, out GridCells? cells)) return null;
        Vector3 off = default;
        float nearest = float.MaxValue;
        foreach (ref readonly SpatialEntityCollider leaf in Colliders.Span)
        {
            if (point.Y >= leaf.Max.Y || point.Y + body.Height <= leaf.Min.Y) continue;
            Vector3 from = (point - Vector3.Clamp(point, leaf.Min, leaf.Max)) with { Y = 0f };
            if (from.LengthSquared() < nearest) (off, nearest) = (from, from.LengthSquared());
        }
        return nearest is > 0f and < float.MaxValue ? cells.Past(point, off / MathF.Sqrt(nearest)) : null;
    }
}
