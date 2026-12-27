using System.Numerics;
using System.Xml.Linq;
using RustyWorlds.Actors;
using RustyWorlds.Towns;
using static RustyWorlds.Tests.Towns.Shire;
using AllTowns = RustyWorlds.Towns.Towns;

namespace RustyWorlds.Tests.Towns;

/// <summary>A town seen from above: what is wrong with it, and the picture of it. The town here is a square with a wall round it, two houses, a lane and a gate.</summary>
public sealed class TownDrawingTests
{
    private const string Place = "square";
    private static readonly GoodFor Sits = new("sit");

    private readonly Shire shire = new();
    private readonly List<Building> buildings = [new(0, "The green", "green", [new(Sits, 1)]), new(1, "Left", "house", [new(Bed, 1)]), new(2, "Right", "shop", [new(Counter, 1)])];
    private readonly List<Site> sites = [House(1, 6, 8), House(2, 24, 8)];
    private readonly List<Street> streets = [new("lane", [new(15, 0, 30), new(15, 0, 4)], 3)];
    private readonly List<WayIn> ways = [new("gate", new Spot(Place, new(15, 0, 30)), 3)];
    private readonly List<TownWall> walls = [new("wall", [new(0, 0, 0), new(30, 0, 0), new(30, 0, 30), new(0, 0, 30), new(0, 0, 0)], .6f, 3)];
    private readonly Dictionary<int, List<TownSpot>> spots = new()
    {
        [0] = [new("bench", Sits, At(15, 20))], [1] = [new("bed", Bed, At(6, 8))], [2] = [new("counter", Counter, At(24, 8))],
    };

    private static Spot At(float x, float z, float yaw = 0) => new(Place, new(x, 0, z), yaw);

    /// <summary>A house of eight by six metres, with its door to the south.</summary>
    private static Site House(int number, float x, float z) =>
        new(number, [new(x - 4, z - 3), new(x + 4, z - 3), new(x + 4, z + 3), new(x - 4, z + 3)], 0, 4, [new("door", At(x, z + 3.7f, MathF.PI))]);

    private Town Make()
    {
        shire.Lists[Place] = buildings;
        shire.Plans[Place] = new TownPlan(sites, streets, ways) { Walls = walls };
        foreach ((int building, List<TownSpot> its) in spots) shire.SpotsOf[(Place, building)] = its;
        return shire.Make()[Place];
    }

    private (TownFaultKind, int?)[] Wrong() => [.. TownFaults.Of(Make()).Select(one => (one.Kind, one.Building))];

    [Fact]
    public void Nothing_is_wrong_with_a_town_as_it_should_be() => Assert.Empty(Wrong());

    [Fact]
    public void A_door_onto_a_wall_is_found_and_so_is_whoever_can_t_get_in_for_it()
    {
        sites[0] = sites[0] with { Doors = [new("door", At(6, 0, 0))] };
        Assert.Equal([(TownFaultKind.DoorOntoNothing, 1), (TownFaultKind.SpotCutOff, 1)], Wrong());
    }

    [Fact]
    public void A_door_into_the_house_next_door_opens_onto_nothing()
    {
        sites[0] = sites[0] with { Doors = [.. sites[0].Doors, new("side", At(10.7f, 8, MathF.PI / 2))] };
        Assert.Empty(Wrong());
        sites[1] = House(2, 14.5f, 8);
        streets.Clear();
        spots[2] = [new("counter", Counter, At(14.5f, 8))];
        Assert.Equal([(TownFaultKind.DoorOntoNothing, 1)], Wrong());
    }

    [Fact]
    public void A_yard_with_no_gate_cuts_off_its_door_and_its_bench()
    {
        walls.Add(new("yard", [new(1, 0, 14), new(12, 0, 14), new(12, 0, 1)], .3f, 2));
        walls.Add(new("yard behind", [new(12, 0, 1), new(1, 0, 1), new(1, 0, 14)], .3f, 2));
        spots[1].Add(new("bench", Bench, At(3, 13)));
        Assert.Equal([(TownFaultKind.DoorCutOff, 1), (TownFaultKind.SpotCutOff, 1), (TownFaultKind.SpotCutOff, 1)], Wrong());
        ways.Add(new("yard gate", At(8, 14), 1.2f, Open: false));
        // It is shut, and that is nothing wrong.
        Assert.Empty(Wrong());
        // A gap that is too narrow for a body lets nobody in.
        ways[^1] = ways[^1] with { Width = .5f };
        Assert.Contains((TownFaultKind.DoorCutOff, 1), Wrong());
    }

    [Fact]
    public void A_spot_in_a_wall_or_in_somebody_else_s_house_is_wrong_and_one_on_the_wall_is_not()
    {
        spots[0] = [new("bench", Sits, At(24, 8)), new("sentry", Sits, new(Place, new(20, 3, 0))), new("stuck", Sits, At(20, 0))];
        Assert.Equal([(TownFaultKind.SpotInWall, 0), (TownFaultKind.SpotInWall, 0)], Wrong());
    }

    [Fact]
    public void Fewer_spots_than_it_says_a_house_without_a_door_and_a_street_that_ends_in_a_house_are_found()
    {
        buildings[1] = buildings[1] with { Rooms = [new(Bed, 3)] };
        sites[1] = sites[1] with { Doors = [] };
        streets.Add(new("alley", [new(15, 0, 20), new(24, 0, 8)], 2));
        Assert.Equal([(TownFaultKind.StreetCutOff, null), (TownFaultKind.TooFewSpots, 1), (TownFaultKind.NoDoor, 2)], Wrong());
    }

    [Fact]
    public void What_was_found_on_the_ground_counts_too()
    {
        shire.Bad.Add("bench");
        Town town = Make();
        Assert.Empty(TownFaults.Of(town));
        for (int i = 0; i < 9; i++) shire.LastMade!.Step();
        Assert.Equal([TownFaultKind.SpotInWall], TownFaults.Of(town).Select(one => one.Kind));
    }

    /// <summary>A town without walls or ways in is open on all sides, and one whose plan isn't in has nothing wrong yet.</summary>
    [Fact]
    public void A_camp_is_open_on_all_sides_and_what_isn_t_laid_out_yet_is_not_judged()
    {
        (walls, ways, streets).Clear();
        Assert.Empty(Wrong());
        shire.Planned = false;
        Town town = Make();
        Assert.Empty(TownFaults.Of(town));
        Assert.Contains("laid out yet", new TownDrawing().Of(town));
    }

    [Fact]
    public void The_picture_has_everything_in_it_and_what_is_wrong()
    {
        buildings[1] = buildings[1] with { Name = "Smith & <Sons>" };
        sites[1] = sites[1] with { Doors = [new("door", At(24, 0))] };
        Town town = Make();
        town.Say(new WayInChange("gate") { Open = false });
        XElement picture = XElement.Parse(new TownDrawing { NameOf = _ => "Testing" }.Of(town, new TownMark("you", new(15, 0, 25))));
        XNamespace svg = picture.Name.Namespace;
        string[] says = [.. picture.Descendants().Where(one => !one.HasElements && one.Value.Length > 0).Select(one => one.Value)];
        Assert.All((string[])["Testing, 2 buildings", "Smith & <Sons>", "Right", "lane", "wall", "gate, shut, 3 m wide", "you", "house", "shop", "Right: the door 'door' opens onto a wall"], one => Assert.Contains(one, says));
        Assert.Equal(2, picture.Descendants(svg + "polygon").Count());
        // The same town is the same picture, however often it is asked for.
        Assert.Equal(new TownDrawing().Of(town), new TownDrawing().Of(town));
    }

    /// <summary>A bench behind the house belongs to it and stands out in the open. One in a room of its own coordinates doesn't stand in the town at all.</summary>
    [Fact]
    public void Everything_that_is_drawn_lies_within_the_picture()
    {
        spots[1].Add(new("bench", Bench, At(60, -40)));
        spots[2].Add(new("cellar", Counter, new Spot("cellar", new(900, 0, 900))));
        sites[1] = sites[1] with { Doors = [new("far door", At(24, 75))] };
        shire.Bad.Add("cellar");
        Town town = Make();
        // Once somebody has asked for the spots, they are looked at.
        _ = TownFaults.Of(town);
        for (int i = 0; i < 9; i++) shire.LastMade!.Step();
        Assert.Contains(TownFaults.Of(town), fault => fault.Says.Contains("'cellar'", StringComparison.Ordinal));
        XElement picture = XElement.Parse(new TownDrawing().Of(town));
        XNamespace svg = picture.Name.Namespace;
        XElement drawn = picture.Element(svg + "svg")!;
        double[] box = [.. drawn.Attribute("viewBox")!.Value.Split(' ').Select(Number)];
        XElement[] rings = [.. drawn.Elements(svg + "circle")];
        Assert.All(rings, ring =>
        {
            Assert.InRange(Number(ring.Attribute("cx")!.Value), box[0], box[0] + box[2]);
            Assert.InRange(Number(ring.Attribute("cy")!.Value), box[1], box[1] + box[3]);
        });
        // The bench and the door made it larger, and the cellar didn't.
        Assert.True(box[0] + box[2] is > 60 and < 100 && box[1] < -40 && box[1] + box[3] is > 75 and < 120, string.Join(' ', box));

        static double Number(string text) => double.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public void Many_towns_stand_side_by_side_to_one_scale()
    {
        AllTowns towns = Make() is null ? null! : shire.LastMade!;
        shire.Lists["small"] = [new(1, "Hut", "house", [new(Bed, 1)])];
        shire.Plans["small"] = new TownPlan([new Site(1, [new(0, 0), new(4, 0), new(4, 4), new(0, 4)], 0, 3, [new("door", new Spot("small", new(2, 0, 4.7f)))])], [], []);
        shire.SpotsOf[("small", 1)] = [new("bed", Bed, new Spot("small", new(2, 0, 2)))];
        XElement sheet = XElement.Parse(new TownDrawing { Wide = 300 }.Sheet([towns[Place], towns["small"], towns[Place]]));
        XElement[] each = [.. sheet.Elements(sheet.Name.Namespace + "svg")];
        Assert.Equal(3, each.Length);
        double Of(XElement one, string what) => double.Parse(one.Attribute(what)!.Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal((300, true), (Of(each[0], "width"), Of(each[1], "width") < 120));
        Assert.Equal((Of(each[0], "x"), true), (Of(each[2], "x"), Of(each[2], "y") > Of(each[0], "y")));
    }
}

file static class Clearing
{
    internal static void Clear(this (List<TownWall>, List<WayIn>, List<Street>) all)
    {
        all.Item1.Clear();
        all.Item2.Clear();
        all.Item3.Clear();
    }
}
