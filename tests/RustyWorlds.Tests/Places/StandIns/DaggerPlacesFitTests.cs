using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Places.StandIns;

/// <summary>
/// Whether Rusty Dagger's places fit: a land laid out in cells of 819.2 metres, with towns that you walk into and houses, a
/// dungeon and a ship that are apart.
/// </summary>
public sealed class DaggerPlacesFitTests
{
    private const string Land = "the Bay", Town = "Daggerfall", Tavern = "Daggerfall/The Rusty Ogre", Dungeon = "Daggerfall/Castle Necromoghan", Ship = "the ship", Crypt = "Daggerfall/a crypt";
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
        atlas.Apart(Crypt, atlas.At(new(Land, town + new Vector3(0, 0, 3000))), default).Says(Roof, true).Says(Horses, false).Says(Dark, 1);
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
        ParishGame game = new(atlas, told: [new AsTheyLeave("the map", edge => told.Add($"leaves {edge.Place}")), new AsTheyEnter("the map", edge => told.Add($"enters {edge.Place}"))]);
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

    /// <summary>
    /// e0ecc4172 and #11258: a spell takes you nearly seven hundred kilometres. The other town is loaded beside this one, those still
    /// here are further off than the Engine has anyone, and neither of the two rounds a spot or stops you.
    /// </summary>
    [Fact]
    public void A_spell_across_the_map_isnt_stopped_by_the_town_that_is_still_loaded() => Bed.Run([], bed =>
    {
        const string temple = "Wayrest";
        Place away = TownAt(atlas[Land], temple, 998, 498, blocks: 8);
        Grounds grounds = new(atlas, bed.Engine.WorldOrigin);
        ParishGame game = new(atlas, grounds);
        SceneOrigin origin = new(grounds, bed.Session, game.Roster);
        Stretch here = Load(new Spot(Town, new(300, 0, 200)));
        here.Ready = true;
        ActorId player = game.Put("captain", new Spot(Town, new(300.4f, 0, 200.7f)));
        Assert.True(origin.Follow(game.Roster.Where(player)!.Value, 1024));
        ActorId guard = game.Put("guard", new Spot(Town, new(310.3f, 0, 214.1f)));
        Spot stood = game.Roster.Where(guard)!.Value;

        Spot altar = new(temple, new(411.13f, 2.5f, 77.77f));
        using Stretch there = Load(altar);
        game.Roster.Send(player, Whereabouts.At(altar));
        game.Step();
        Assert.Equal(Town, game.PlaceOf(player));
        there.Ready = true;
        game.Step();
        using (OriginMove move = origin.Prepare(altar)) move.Commit();
        Assert.Equal((altar, stood), (game.Roster.Where(player)!.Value, game.Roster.Where(guard)!.Value));
        // What is shown and struck is where the altar is, and not where a number that counts from the land's far corner puts it.
        Assert.InRange(Vector3.Distance(game.Roster.StandingOf(player).Feet, new(411.13f - 411, .5f, 77.77f - 77)), 0, 1e-4f);
        Assert.InRange(Vector3.Distance(away.Lies, atlas[Town].Lies), 600_000, 700_000);

        // Then the old town goes, and whoever was there is written down where they stood.
        game.Roster.LeaveAll(Town);
        game.Step();
        here.Dispose();
        Assert.Equal((Presence.Away, stood), (game.Roster.PresenceOf(guard), game.Roster.Where(guard)!.Value));
        Assert.Equal(Presence.Awake, game.Roster.PresenceOf(player));

        Stretch Load(Spot around)
        {
            Stretch stretch = grounds.Load(atlas[Land], bed.Session);
            stretch.Around(around, 500);
            return stretch;
        }
    });

    /// <summary>
    /// Arrested in the tavern you stand before the court in the street, and with your days served you are let go at the town's edge.
    /// Whoever dies of a vampire's bite rises in a crypt. These are the ways in which Dagger takes a player somewhere unasked: after a
    /// defeat it offers a saved game. A trip isn't saved, but the game's own word that it is still to come is, and so it does come
    /// when that save is loaded. A spell that was under way comes to nothing.
    /// </summary>
    [Theory]
    [InlineData("before the court", Tavern, Town)]
    [InlineData("released", Town, Town)]
    [InlineData("risen", Town, Crypt)]
    public void Whoever_is_arrested_released_or_risen_gets_there_from_a_save_made_on_the_way(string why, string from, string to)
    {
        Spot there = new(from, new(2.2f, 0, 3.1f)), door = new(to, new(341.3f, .4f, 207.7f), .8f);
        (LedgerState<Kept, string> Ledger, double Now, Owed? Owed) saved = default;
        Bed.Run([], bed =>
        {
            using TripGame game = Errand.On(bed, atlas);
            Errand errand = new(game);
            Errand.Begin(bed, game, there);
            game.Crossings.Ask(game.To(new Spot(Ship, default)));
            errand.Update(3);
            Assert.False(game.Crossings.HoldsWorld);
            errand.Owed = new(why, door, HoldsWorld: true);
            double now = game.Roster.Now;
            errand.Update(30);
            Assert.Equal((true, now, "a spell: Replaced"), (game.Crossings.HoldsWorld, game.Roster.Now, game.Told[^1]));
            Assert.Equal(there, game.Roster.Where(game.Player)!.Value);
            saved = (game.Game.Game.Ledger.Read(), game.Roster.Now, errand.Owed);
        });
        Bed.Run([], bed =>
        {
            using TripGame game = Errand.On(bed, atlas, saved.Ledger, saved.Now);
            Errand errand = new(game, saved.Owed);
            errand.Update(30);
            Assert.Equal((Presence.Away, true, there), (game.Roster.PresenceOf(game.Player), game.Crossings.HoldsWorld, game.Roster.Where(game.Player)!.Value));
            Errand.Build(bed, game, 10, door, floor: 0);
            errand.Update();
            Spot at = game.Roster.Where(game.Player)!.Value;
            Assert.Equal(door with { Feet = door.Feet with { Y = at.Feet.Y } }, at);
            Assert.InRange(at.Feet.Y, -1e-6f, 1e-6f);
            errand.Update(30);
            Assert.Equal((null, false, Presence.Awake), (errand.Owed, game.Crossings.HoldsWorld, game.Roster.PresenceOf(game.Player)));
            Assert.Single(game.Makings);
            List<string> into = [];
            for (Place? place = atlas[to]; place is not null; place = place.Around) into.Insert(0, $"{game.Player} enters {place.Name}");
            Assert.Equal(["the origin moves", .. into, "the old ground goes", $"{why}: Arrived"], game.Told);
        });
    }

    /// <summary>
    /// #12599: you travel by the map and are arrested before you have been in any house there. The court is the one of the town you are
    /// in, for nothing remembers the town you came from. From inside the tavern it is the same one.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Whoever_is_arrested_after_a_journey_comes_before_the_court_of_the_town_they_are_in(bool inside) => Bed.Run([], bed =>
    {
        const string left = "Wayrest";
        Question<string> court = new("which town's court it is", "none");
        TownAt(atlas[Land], left, 998, 498, blocks: 8).Says(court, left);
        atlas[Town].Says(court, Town);
        using TripGame game = Errand.On(bed, atlas);
        Errand errand = new(game);
        Errand.Begin(bed, game, new(left, new(220.3f, 0, 180.6f)));
        Assert.Equal(left, atlas.Ask(court, game.Roster.Where(game.Player)!.Value));

        Go("a journey", new(Town, new(410.2f, 0, 96.4f)), 10);
        if (inside) Go("a door", new(Tavern, new(5.2f, 0, 3.9f)), 11);
        string held = atlas.Ask(court, game.Roster.Where(game.Player)!.Value);
        Assert.Equal(Town, held);
        Go("before the court", new(held, new(341.3f, 0, 207.7f)), 12);
        Assert.Equal(Town, game.Game.PlaceOf(game.Player));

        void Go(string why, Spot to, ulong floor)
        {
            errand.Owed = new(why, to, HoldsWorld: true);
            errand.Update();
            Errand.Build(bed, game, floor, to, floor: 0);
            errand.Update();
            Assert.Equal((null, $"{why}: Arrived", to.Place), (errand.Owed, game.Told[^1], game.Game.PlaceOf(game.Player)));
        }
    });

    /// <summary>
    /// #9910, and guards after a thief: the one at your heels comes into the tavern a moment later, and the one down the street and
    /// the child beside you don't. You save in there. Today the game remembers how you went in and turns that round, and here nothing
    /// is remembered: you come out with your back to the door, and the guard after you.
    /// </summary>
    [Fact]
    public void Guards_come_after_a_thief_into_the_tavern_and_out_again()
    {
        Spot street = new(Town, new(300.4f, 0, 200.7f), .6f), room = new(Tavern, new(5.2f, 0, 3.9f), MathF.PI / 2);
        (LedgerState<Kept, string> Ledger, double Now) saved = default;
        ActorId near = default;
        Bed.Run([], bed =>
        {
            using TripGame game = Thieving(bed, null, 0);
            Doorway tavern = new(game, street, room);
            Errand.Begin(bed, game, Beside(street, .7f, 0));
            near = game.Game.Put("guard", Beside(street, 2, 1));
            ActorId far = game.Game.Put("guard", Beside(street, 14, 2)), child = game.Game.Put("child", Beside(street, 1.5f, -1));
            Assert.Null(tavern.Go(goesIn: true));
            game.Update(5);
            Errand.Build(bed, game, 10, room, floor: 0);
            game.Update();
            tavern.Before(isIn: true);
            Assert.All([near, far, child], who => Assert.Equal((Presence.Away, Town), (game.Roster.PresenceOf(who), game.Game.PlaceOf(who))));
            game.Update((int)(2 / ParishGame.Seconds));
            Assert.Equal((Presence.Awake, Tavern), (game.Roster.PresenceOf(near), game.Game.PlaceOf(near)));
            Assert.InRange(Vector3.Distance(game.Roster.Where(near)!.Value.Feet, game.Roster.Where(game.Player)!.Value.Feet), .6f, 1.5f);
            Assert.All([far, child], who => Assert.Equal((Presence.Away, Town), (game.Roster.PresenceOf(who), game.Game.PlaceOf(who))));
            saved = (game.Game.Game.Ledger.Read(), game.Roster.Now);
        });
        Bed.Run([], bed =>
        {
            using TripGame game = Thieving(bed, saved.Ledger, saved.Now);
            Doorway tavern = new(game, street, room);
            Errand errand = new(game);
            errand.Update();
            Errand.Build(bed, game, 10, room, floor: 0);
            errand.Update(2);
            game.Roster.Belong(Tavern, []);
            errand.Update(2);
            Assert.Equal((Presence.Awake, Presence.Awake), (game.Roster.PresenceOf(game.Player), game.Roster.PresenceOf(near)));
            Assert.Null(tavern.Go(goesIn: false));
            errand.Update();
            Errand.Build(bed, game, 11, street, floor: 0);
            errand.Update();
            tavern.Before(isIn: false);
            errand.Update((int)(2 / ParishGame.Seconds));
            Assert.Equal((Presence.Awake, Town), (game.Roster.PresenceOf(near), game.Game.PlaceOf(near)));
        });

        TripGame Thieving(Bed bed, LedgerState<Kept, string>? ledger, double now)
        {
            TripGame game = Errand.On(bed, atlas, ledger, now);
            game.Behind = (who, far) => game.Game.Game.Ledger.OriginOf(who).Name.StartsWith("guard", StringComparison.Ordinal) && far < 8 ? far / 3 : null;
            return game;
        }

        // In front of a door by so many metres, and so many to one side.
        static Spot Beside(Spot door, float ahead, float aside) => door with { Feet = door.Feet + Facing.Forward(door.Yaw) * ahead + Facing.Forward(door.Yaw - MathF.PI / 2) * aside };
    }

    /// <summary>
    /// The return spell goes to where you once stood, facing as you did, with whoever keeps you company. A mark on a deck is on the
    /// deck wherever the ship lies by then.
    /// </summary>
    [Fact]
    public void A_spell_brings_you_back_to_the_mark_wherever_the_ship_lies() => Bed.Run([], bed =>
    {
        Spot mark = new(Ship, new(3.37f, .02f, 4.9f), 2.1f), street = new(Town, new(300.4f, 0, 200.7f), -.4f);
        using TripGame game = Errand.On(bed, atlas);
        Errand errand = new(game);
        Errand.Begin(bed, game, mark);
        ActorId hireling = game.Hire("guard", new(1, 0, 0));
        Go(street, 10);
        Assert.Equal(street, game.Roster.Where(game.Player)!.Value);
        atlas.Remove(atlas[Ship]);
        atlas.Apart(Ship, atlas[Land], new((float)(300 * Cell), 0, 100));
        Go(mark, 11);
        Assert.Equal(mark, game.Roster.Where(game.Player)!.Value);
        Assert.Equal((Ship, Presence.Awake), (game.Game.PlaceOf(hireling), game.Roster.PresenceOf(hireling)));
        Assert.InRange(Vector3.Distance(game.Roster.Where(hireling)!.Value.Feet, mark.Feet), .6f, 1);
        Assert.Equal(["a spell: Arrived", "a spell: Arrived"], game.Told.Where(line => line.StartsWith("a spell")));

        void Go(Spot to, ulong floor)
        {
            Assert.Null(game.Crossings.Ask(game.To(to)));
            errand.Update(5);
            Errand.Build(bed, game, floor, to, floor: 0);
            errand.Update(5);
        }
    });

    /// <summary>
    /// A dungeon has its chests by the block they are in. You open one, empty another and leave a sack, and it is so when you come
    /// back, also from a saved game. Today it stays so for good. Should the game ever want to fill a dungeon again, it can, and the
    /// open land beside it is left alone by that. The land has a memory of its own, where today the last town keeps it.
    /// </summary>
    [Fact]
    public void A_dungeon_remembers_until_the_game_fills_it_again_and_the_open_land_has_a_memory_of_its_own()
    {
        Spot wilds = new(Land, town + new Vector3(2000, 0, 60));
        Dictionary<string, Spot> has = new() { ["N0000004/17"] = new(Dungeon, new(12, 0, 7)), ["N0000004/18"] = new(Dungeon, new(14, 0, 7)), ["B0000002/3"] = new(Dungeon, new(60, -8, 7)), ["a wayside shrine"] = wilds };
        ThingsState saved;
        string sack;
        using (Furnished game = new(atlas, has))
        {
            Stretch land = game.Load(wilds, 500), dungeon = game.Load(new(Dungeon, default), 200);
            game.Lid("a wayside shrine").Do(default, Handling.Lid.Opens);
            game.Lid("N0000004/17").Do(default, Handling.Lid.Opens);
            game.Things.Remove("N0000004/18");
            sack = game.Things.Put("sack", new Spot(Dungeon, new(13, 0, 9)));
            land.LetGo(game.Game.Roster, game.Things);
            dungeon.LetGo(game.Game.Roster, game.Things);
            saved = game.Things.Read();
        }
        using Furnished later = new(atlas, has, saved);
        string open = atlas.At(wilds).Name;
        Assert.Equal(new[] { Dungeon, open }.Order(), later.Things.Remembered.Order());
        Stretch below = later.Load(new(Dungeon, default), 200);
        Assert.Equal((true, false, false, true), (later.Lid("N0000004/17").Open, later.IsHere("N0000004/18"), later.Lid("B0000002/3").Open, later.IsHere(sack)));
        below.LetGo(later.Game.Roster, later.Things);

        later.Things.Forget(Dungeon);
        later.Load(new(Dungeon, default), 200);
        Assert.Equal((false, true, false), (later.Lid("N0000004/17").Open, later.IsHere("N0000004/18"), later.IsHere(sack)));
        later.Load(wilds, 500);
        Assert.True(later.Lid("a wayside shrine").Open);
    }

    /// <summary>What you leave on deck is on deck, whatever coast the ship lies off when you come aboard again.</summary>
    [Fact]
    public void What_lies_on_deck_sails_with_the_ship()
    {
        using Furnished game = new(atlas, new Dictionary<string, Spot> { ["the captain's chest"] = new(Ship, new(2, 0, 9)) });
        Stretch deck = game.Load(new(Ship, default), 50);
        Spot lies = new(Ship, new(3.37f, .02f, 4.9f), 2.1f);
        string sack = game.Things.Put("sack", lies);
        game.Lid("the captain's chest").Do(default, Handling.Lid.Opens);
        deck.LetGo(game.Game.Roster, game.Things);
        atlas.Remove(atlas[Ship]);
        atlas.Apart(Ship, atlas[Land], new((float)(300 * Cell), 0, 100));
        game.Load(new(Ship, default), 50);
        Assert.Equal((true, lies, true), (game.IsHere(sack), game.Things.WhereIs(sack)!.Value, game.Lid("the captain's chest").Open));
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
