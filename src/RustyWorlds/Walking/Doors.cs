using System.Numerics;
using Rusty.Engine;

namespace RustyWorlds.Walking;

/// <summary>One door: its key, the box it fills when shut, in the session's coordinates, and whether it is shut now.</summary>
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
/// while it stands open is right when it shuts: its cells are refused while it is shut, and it blocks a clear line. Only
/// the cells under it are, so a body may be sent nearer its leaf than it fits: <see cref="WalkGround.ClearOfDoors"/> says
/// how near it does.
/// </summary>
public sealed class ShutDoors(IDoors doors) : IGridCells
{
    /// <summary>How far either side of a door's middle its cells are sought, so one on the edge between two cells shuts both, in metres.</summary>
    private const float PlaneSlack = .02f;

    /// <summary>How far apart the points sought along a door's width are, and how far in from its jambs the first lies, in metres.</summary>
    private const float SampleSpacing = .2f, Jamb = .1f;

    /// <summary>How far under a door's foot its floor may lie, in metres. Floors of other storeys stay open.</summary>
    private const float FootSlack = .5f;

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
        foreach (Door door in doors.All)
        {
            if (!door.Shut) continue;
            Vector3 size = door.Max - door.Min;
            // A shut door is a slab: its thin side faces the rooms it parts, its width runs along the wall.
            bool thinAlongX = size.X <= size.Z;
            float middle = thinAlongX ? (door.Min.X + door.Max.X) * .5f : (door.Min.Z + door.Max.Z) * .5f;
            float from = (thinAlongX ? door.Min.Z : door.Min.X) + Jamb, to = (thinAlongX ? door.Max.Z : door.Max.X) - Jamb;
            for (float along = from; along <= to + 1e-4f; along += SampleSpacing)
                for (int side = -1; side <= 1; side += 2)
                {
                    float across = middle + side * PlaneSlack;
                    (long x, long z) = cells.ColumnAt(thinAlongX ? new(across, 0f, along) : new(along, 0f, across));
                    foreach (GridSupport support in cells.Column(x, z))
                        if (support.StandingY >= door.Min.Y - FootSlack && support.StandingY < door.Max.Y) cells.Block(support.Cell);
                }
        }
    }
}
