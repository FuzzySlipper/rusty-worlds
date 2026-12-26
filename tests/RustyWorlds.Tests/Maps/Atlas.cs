using System.Numerics;
using RustyWorlds.Maps;

namespace RustyWorlds.Tests.Maps;

/// <summary>A game with a map of a field and another of the cellar beneath it, which draws itself.</summary>
internal sealed class Atlas : IMapRules
{
    internal const string Field = "field", Cellar = "cellar";

    internal List<MapPoint> OnField { get; } =
    [
        new("home", "Home", "home", new(0, 0, 100)) { First = true, ShowsFrom = 5000 },
        new("mill", "The mill", "place", new(0, 0, -50)),
        new("well", "The well", "place", new(20, 0, 0)),
        new("tower", "The tower", "place", new(-900, 0, 0)),
    ];

    internal List<MapPoint> InCellar { get; } = [new("stairs", "The stairs", "way", new(3, -4, 0))];

    public MapPlace Here { get; set; } = new(Field, default, 0);
    public int MostMarks { get; set; } = 200;
    public float AtIt { get; set; } = 3;

    public IReadOnlyList<MapSheet> Maps { get; set; } =
    [
        new(Field, "The field", new(-100, -100), new(100, 100)) { Shapes = [new("meadow", [new(-100, -100), new(100, -100), new(100, 100), new(-100, 100)])] },
        new(Cellar, "The cellar", default, default) { Seen = new() },
    ];

    public void PointTo(string map, List<MapPoint> into) => into.AddRange(map == Field ? OnField : InCellar);
}
