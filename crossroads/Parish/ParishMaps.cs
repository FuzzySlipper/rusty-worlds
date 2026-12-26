using System.Numerics;
using Crossroads.Scenes;
using RustyWorlds.Actors;
using RustyWorlds.Maps;

namespace Crossroads.Parish;

/// <summary>
/// The maps of the parish. That of the land is drawn from the boxes it is built of, and has the places on it that everybody here knows. The cave,
/// the ruin and the cellar have maps that draw themselves, and the player has one of them once they have been there. The cave lies under the
/// street, on the same ground, and is a map of its own all the same.
/// </summary>
/// <param name="where">Where the player is, or null while they are on their way.</param>
/// <param name="toHeath">A spot by the heath's own numbers.</param>
/// <param name="yaw">Which way they face.</param>
/// <param name="been">Of which places they have a map already, from a saved game.</param>
internal sealed class ParishMaps(Func<Spot?> where, Func<Spot, Vector3> toHeath, Func<float> yaw, IEnumerable<string> been) : IMapRules
{
    internal const string Land = "parish";

    private static readonly MapSheet land = new(Land, "The parish", new(ParishMap.West, ParishMap.North), new(ParishMap.East, ParishMap.South))
    {
        Shapes = [.. Drawn(ParishMap.Home, Vector3.Zero), .. Drawn(ParishMap.Far, ParishMap.Far.Zero.Feet)],
    };

    /// <summary>
    /// How each draws itself. In a small cellar the squares are small, and where it is nearly dark one doesn't see far. In the cave there is
    /// only one floor, however deep the stairs go.
    /// </summary>
    private static readonly MapSheet[] below =
    [
        new(ParishMap.Cellar, "The cellar", default, default) { Seen = new() { Fine = .25f, Far = 6 } },
        new(ParishMap.Cave, "The cave", default, default) { Seen = new() { Far = 12, Storey = 20 } },
        new(ParishMap.Ruin, "The ruin", default, default) { Seen = new() { Far = 12 } },
    ];

    private static readonly MapPoint[] onLand =
    [
        new("cottage", "The cottage", "home", ParishMap.Door) { First = true, ShowsFrom = 5000 },
        new("pump", "The pump", "place", ParishMap.Pump) { ShowsFrom = 60 },
        new("cave-mouth", "The cave", "way", ParishMap.Mouth),
        new(ParishMap.RuinDoor.Name, "The ruin", "way", ParishMap.RuinDoor.At.Feet),
        new(ParishMap.Chapel, "The chapel", "place", ParishMap.Far.Zero.Feet + new Vector3(2.15f, .5f, 0)) { ShowsFrom = 5000 },
    ];

    private readonly List<MapSheet> maps = [land, .. below.Where(sheet => been.Contains(sheet.Id))];

    public IReadOnlyList<MapSheet> Maps => maps;

    public MapPlace Here
    {
        get
        {
            if (where() is not Spot at) return new(null, default, 0);
            foreach (MapSheet sheet in below)
            {
                if (at.Place != sheet.Id) continue;
                if (!maps.Contains(sheet)) maps.Add(sheet);
                return new(sheet.Id, sheet.Id == ParishMap.Cave ? toHeath(at) : at.Feet, yaw());
            }
            return new(Land, toHeath(at), yaw());
        }
    }

    public string WhyNone => "You are on your way, and see your map again when you are there.";

    public void PointTo(string map, List<MapPoint> into)
    {
        switch (map)
        {
            case Land: into.AddRange(onLand); break;
            case ParishMap.Cave: into.Add(caveMouth); break;
            case ParishMap.Ruin: into.Add(wayOut); break;
            case ParishMap.Cellar: into.Add(ladder); break;
        }
    }

    private static readonly MapPoint caveMouth = new("cave-mouth", "The way up", "way", ParishMap.Mouth) { First = true },
        wayOut = new(ParishMap.WayOut.Name, "The way out", "way", ParishMap.WayOut.At.Feet) { First = true },
        ladder = new(ParishMap.Ladder.Name, "The ladder", "way", ParishMap.Ladder.At.Feet) { First = true };

    /// <summary>A piece of ground from above: the ground itself, and over that what stands on it. What is under it and what is over one's head aren't on it.</summary>
    private static IEnumerable<MapShape> Drawn(Part part, Vector3 zero)
    {
        foreach (bool stands in (bool[])[false, true])
            foreach (Box box in part.Boxes)
            {
                Vector3 from = box.Centre - box.Size / 2 + zero, to = box.Centre + box.Size / 2 + zero;
                if (to.Y < 0 || from.Y > 1.5f || to.Y > .1f != stands) continue;
                yield return new(stands ? to.Y < 1.2f ? "low" : "wall" : box.Color == ParishMap.Meadow ? "meadow" : "heath", [new(from.X, from.Z), new(to.X, from.Z), new(to.X, to.Z), new(from.X, to.Z)]);
            }
    }
}
