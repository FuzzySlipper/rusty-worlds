using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Places;

namespace RustyWorlds.Tests.Places.StandIns;

/// <summary>
/// Whether Rusty Dagger's places fit: a land laid out in cells of 819.2 metres, with towns that you walk into and houses, a
/// dungeon and a ship that are apart.
/// </summary>
public sealed class DaggerPlacesFitTests
{
    private const string Land = "the Bay", Town = "Daggerfall", Tavern = "Daggerfall/The Rusty Ogre", Dungeon = "Daggerfall/Castle Necromoghan", Ship = "the ship";
    private const double Cell = 819.2, Block = Cell / 8;

    /// <summary>The first cell to the east that belongs to the next region.</summary>
    private const int Border = 209;

    private static readonly Question<string> Law = new("whose law holds", "nobody");
    private static readonly Question<bool> Roof = new("a roof", false), Horses = new("whether a horse can go there", true);
    private static readonly Question<float> Dark = new("how dark it is", 0);

    private readonly Atlas atlas = new();
    private readonly Vector3 town;

    public DaggerPlacesFitTests()
    {
        Place land = atlas.Outermost(Land, squares: 1024).Varies(Law, at => Math.Floor(at.Feet.X / Cell) < Border ? "Daggerfall" : "Wayrest");
        Place streets = TownAt(land, Town, 207, 213, blocks: 8).Says(Law, "Daggerfall");
        town = streets.Lies;
        atlas.Apart(Tavern, streets, new(300, 0, 200)).Says(Roof, true).Says(Horses, false);
        atlas.Apart(Dungeon, atlas.At(new(Land, town + new Vector3(2000, 0, 100))), new(5, 0, 5)).Says(Roof, true).Says(Horses, false).Says(Dark, 1).Says(Law, "nobody");
        atlas.Apart(Ship, land, new(100, 0, 100)).Says(Law, "the captain").Says(Horses, false);
    }

    /// <summary>
    /// A cell's corner falls between whole metres, and a place begins on one. So a town is given the nearest whole metre and
    /// carries what is left over in its bounds, for less than a metre.
    /// </summary>
    private Place TownAt(Place land, string name, int x, int z, int blocks)
    {
        (double X, double Z) corner = (x * Cell, z * Cell);
        Vector3 at = new((float)Math.Round(corner.X), 0, (float)Math.Round(corner.Z));
        Vector3 rest = new((float)(corner.X - at.X), 0, (float)(corner.Z - at.Z));
        return atlas.Joined(name, land, new Bounds(rest - new Vector3(0, 200, 0), rest + new Vector3((float)(blocks * Block), 1000, (float)(blocks * Block))), at);
    }

    /// <summary>Two towns in neighbouring cells, at the far corner of the land, with an edge between them that is right to a centimetre.</summary>
    [Fact]
    public void A_town_fits_the_games_grid_wherever_it_lies()
    {
        const int x = 998, z = 498;
        Place west = TownAt(atlas[Land], "west", x, z, 8), east = TownAt(atlas[Land], "east", x + 1, z, 8);
        double border = (x + 1) * Cell;
        Assert.Equal(west, atlas.At(Seen(west, border - .01)));
        Assert.Equal(east, atlas.At(Seen(west, border + .01)));
        Assert.Equal(west, atlas.At(Seen(east, border - .01)));
        Assert.Equal(east, atlas.At(Seen(east, border + .01)));

        static Spot Seen(Place by, double x) => new(by.Name, new((float)(x - by.Lies.X), 0, 40));
    }

    /// <summary>What Patch has decided: it is the land you are really in, and not the last town.</summary>
    [Fact]
    public void In_the_wilds_the_region_you_are_in_decides_whose_law_it_is()
    {
        List<string> told = [];
        ParishGame game = new(atlas, told: [new Leaves("the map", edge => told.Add($"leaves {edge.Place}")), new Enters("the map", edge => told.Add($"enters {edge.Place}"))]);
        ActorId player = game.Put("captain", new Spot(Town, new(810, 0, 100)));
        Assert.Equal("Daggerfall", Holds());
        game.Go(player, new(20, 0, 0));
        Assert.Equal(["leaves Daggerfall", $"enters {game.PlaceOf(player)}"], told);
        Assert.Equal("Daggerfall", Holds());
        // The border is a cell further on, and nothing there but the land itself knows of it.
        game.Go(player, new((float)Cell, 0, 0));
        Assert.Equal("Wayrest", Holds());
        game.Go(player, new(-(float)Cell, 0, 0));
        Assert.Equal("Daggerfall", Holds());

        string Holds() => atlas.Ask(Law, game.Roster.Where(player)!.Value);
    }

    /// <summary>What "not outdoors" stands for today is asked for by itself, and a house, a dungeon and a deck each have their own answers.</summary>
    [Theory]
    [InlineData(Town, false, 0, true, "Daggerfall")]
    [InlineData(Tavern, true, 0, false, "Daggerfall")]
    [InlineData(Dungeon, true, 1, false, "nobody")]
    [InlineData(Ship, false, 0, false, "the captain")]
    public void Each_place_says_what_it_is_like_and_leaves_the_rest_to_what_is_around_it(string place, bool roof, float dark, bool horses, string law)
    {
        Spot at = new(place, new(3, 0, 3));
        Assert.Equal((roof, dark, horses, law), (atlas.Ask(Roof, at), atlas.Ask(Dark, at), atlas.Ask(Horses, at), atlas.Ask(Law, at)));
        // Evening comes over the land, and into whatever doesn't have a dark of its own.
        atlas[Land].Says(Dark, .5f);
        Assert.Equal(MathF.Max(dark, .5f), atlas.Ask(Dark, at));
    }

    /// <summary>A ship lies off another coast now. Whoever is aboard, or away and last seen there, needn't be told.</summary>
    [Fact]
    public void A_ship_can_lie_elsewhere_and_keeps_its_name_and_who_is_aboard()
    {
        ParishGame game = new(atlas);
        ActorId player = game.Put("captain", new Spot(Ship, Vector3.One));
        atlas.Remove(atlas[Ship]);
        atlas.Apart(Ship, atlas[Land], new((float)(300 * Cell), 0, 100));
        game.Step();
        Assert.Equal((Ship, Presence.Awake), (game.PlaceOf(player), game.Roster.PresenceOf(player)));
        Assert.Equal("Wayrest", atlas.Ask(Law, game.Roster.Where(player)!.Value));
    }
}
