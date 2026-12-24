using System.Numerics;
using Rusty.Engine;

namespace RustyWorlds.Walking;

/// <summary>
/// One door: its key, the box it fills when shut, in the session's coordinates, and whether it is shut now. One that stands
/// askew is several upright boxes side by side with the same key.
/// </summary>
public readonly record struct Door(ulong Key, Vector3 Min, Vector3 Max, bool Shut);

/// <summary>A game's doors, as walking reads them.</summary>
public interface IDoors
{
    /// <summary>Changes whenever a door does: opened, shut, added, taken away or moved with the world's origin.</summary>
    ulong Revision { get; }

    IReadOnlyList<Door> All { get; }
}

/// <summary>
/// The shut doors among a game's doors. A shut door is not in the collision a grid is derived from, so a grid derived
/// while it stands open is right when it shuts: while it is shut its leaf closes the cells a wall in its place would, and
/// every cell under it, and it blocks a clear line. A cell beside it that a body fits in off its middle stays open, so a
/// body may be sent nearer the leaf than it fits: <see cref="WalkGround.ClearOfDoors"/> says how near it does.
/// <para>A cell under the leaf is closed even where a wall so thin would leave it open. The Engine doesn't let a route
/// cross a wall inside a cell, but it knows nothing of the leaf, so one through that cell would go through the door. The
/// larger the cells, the more there are of these: none at 0.25 m, a few under every leaf at 0.8 m. Making the leaf
/// collision would leave them open, but costs milliseconds in every step a door moves, and little is lost: whoever stands
/// in such a cell is still reached, and a passage along a shut door stays open.</para>
/// </summary>
public sealed class ShutDoors(IDoors doors) : IGridCells
{
    /// <summary>How far either side of a door's middle its cells are sought, so one on the edge between two cells shuts both, in metres.</summary>
    private const float PlaneSlack = .02f;

    /// <summary>How far a door must reach into a cell along its width to lie over it, in metres.</summary>
    private const float Jamb = .1f;

    /// <summary>How far off the middle of a cell the Engine tries to stand a body that doesn't fit there, as a share of the cell.</summary>
    private const float OffMiddle = 3f / 8f;

    /// <summary>How far under a door's foot its floor may lie, in metres. Floors of other storeys stay open.</summary>
    private const float FootSlack = .5f;

    // Each grid's cells as last handed in, which say what these doors close there.
    private readonly Dictionary<ulong, GridCells> closed = [];
    private SpatialEntityCollider[] shut = [];
    private ulong? shutAt;

    public ulong Revision => doors.Revision;

    /// <summary>The shut doors as colliders, for a sight or a clear line that they block.</summary>
    public ReadOnlyMemory<SpatialEntityCollider> Colliders
    {
        get
        {
            if (shutAt == doors.Revision) return shut;
            List<SpatialEntityCollider> now = [];
            foreach (Door door in doors.All)
                if (door.Shut) now.Add(new SpatialEntityCollider(door.Key, door.Min, door.Max, 0, 0, true, true, false));
            (shut, shutAt) = ([.. now], doors.Revision);
            return shut;
        }
    }

    public void AddTo(GridCells cells)
    {
        closed[cells.GridId] = cells;
        Vector3 room = new(cells.Radius, 0f, cells.Radius);
        foreach (Door door in doors.All)
        {
            if (!door.Shut) continue;
            Vector3 size = door.Max - door.Min;
            // A shut door is a slab: its thin side faces the rooms it parts, its width runs along the wall.
            bool thinAlongX = size.X <= size.Z;
            float middle = thinAlongX ? (door.Min.X + door.Max.X) * .5f : (door.Min.Z + door.Max.Z) * .5f;
            float from = (thinAlongX ? door.Min.Z : door.Min.X) + Jamb, to = (thinAlongX ? door.Max.Z : door.Max.X) - Jamb;
            // A piece of a door that stands askew may be narrower than its jambs. It is over the cell of its middle.
            if (from > to) from = to = (from + to) / 2;
            (long X, long Z) underFirst = cells.ColumnAt(thinAlongX ? new(middle - PlaneSlack, 0f, from) : new(from, 0f, middle - PlaneSlack)),
                underLast = cells.ColumnAt(thinAlongX ? new(middle + PlaneSlack, 0f, to) : new(to, 0f, middle + PlaneSlack)),
                first = cells.ColumnAt(door.Min - room), last = cells.ColumnAt(door.Max + room);
            for (long z = first.Z; z <= last.Z; z++)
                for (long x = first.X; x <= last.X; x++)
                {
                    bool under = x >= underFirst.X && x <= underLast.X && z >= underFirst.Z && z <= underLast.Z;
                    if (!under && Fits(cells, x, z, door)) continue;
                    foreach (GridSupport support in cells.Column(x, z))
                        if (support.StandingY >= door.Min.Y - FootSlack && support.StandingY < door.Max.Y) cells.Block(support.Cell);
                }
        }
    }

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

    /// <summary>
    /// Whether the grid's body fits in a column beside a door as the Engine would fit it beside a wall: at its middle, or
    /// off it along one way with room to cross the whole column along the other.
    /// </summary>
    private static bool Fits(GridCells cells, long x, long z, in Door door)
    {
        Vector3 middle = cells.Middle(x, z);
        float half = cells.Size / 2f, off = cells.Size * OffMiddle, radius = cells.Radius;
        float outX = MathF.Max(door.Min.X - middle.X, middle.X - door.Max.X), outZ = MathF.Max(door.Min.Z - middle.Z, middle.Z - door.Max.Z);
        return Clear(outX, outZ) || Clear(outX - half, outZ + off) || Clear(outX + off, outZ - half);

        bool Clear(float x, float z)
        {
            (x, z) = (MathF.Max(0f, x), MathF.Max(0f, z));
            return x * x + z * z >= radius * radius;
        }
    }
}
