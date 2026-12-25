using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Places.StandIns;

/// <summary>
/// Whether Rusty Wandering's places fit: one land, walked for hundreds of kilometres, with a town, a cave and a tower that are
/// part of its ground, and an older ruin with a space of its own.
/// </summary>
public sealed class WanderingPlacesFitTests
{
    private const string Land = "the land", Town = "Harrow", Cave = "cave 17", Vault = "cave 17: the vault", Tower = "tower 4", Ruin = "ruin 9";
    private const int Square = 256;

    private static readonly Question<bool> Roof = new("a roof", false), Camp = new("whether you may camp", true);
    private static readonly Question<float> Dark = new("how dark it is", 0);

    /// <summary>Three hundred kilometres out, where a number that counts from the middle of the land is right to three centimetres.</summary>
    private static readonly Vector3 Far = new(300_000, 0, -240_000);

    private readonly Atlas atlas = new();

    public WanderingPlacesFitTests()
    {
        Place land = atlas.Outermost(Land, Square);
        // A town's outline is round, and a cave's is whichever cells of its box are hollow.
        atlas.Joined(Town, land, new Bounds(new(-90, -4, -90), new(90, 40, 90), point => point.X * point.X + point.Z * point.Z <= 90 * 90), Far).Says(Camp, false);
        Place cave = atlas.Joined(Cave, land, new Bounds(new(0, 0, 0), new(80, 30, 40), Hollow), Far + new Vector3(120, -28, 0)).Says(Roof, true).Varies(Dark, (at, outside) => float.Lerp(outside, 1, Math.Clamp((26 - at.Feet.Y) / 10, 0, 1)));
        atlas.Joined(Vault, cave, new Bounds(new(60, 0, 10), new(80, 8, 30))).Says(Camp, false);
        atlas.Joined(Tower, land, new Bounds(new(0, 0, 0), new(12, 30, 12)), Far + new Vector3(0, 0, 200)).Says(Roof, true);
        atlas.Apart(Ruin, atlas.At(new(Land, Far + new Vector3(500, 0, 0))), new(10, 0, 10)).Says(Roof, true).Says(Dark, .9f).Says(Camp, false);
    }

    /// <summary>A passage that falls a metre in two, three metres high, and the hall at its end.</summary>
    private static bool Hollow(Vector3 point) => point.X < 56 ? point.Y >= 28 - point.X / 2 - .1f && point.Y <= 31 - point.X / 2 && point.Z is > 18 and < 22 : point.Y < 8;

    /// <summary>#10889: into the cave, down, into its vault and out again, on foot, and exact to the last digit at every step.</summary>
    [Fact]
    public void A_cave_three_hundred_kilometres_out_is_walked_into_with_no_wait_and_nothing_rounded()
    {
        List<string> told = [];
        ParishGame game = new(atlas, told: [new AsTheyLeave("the page", edge => told.Add($"-{edge.Place}")), new AsTheyEnter("the page", edge => told.Add($"+{edge.Place}"))]);
        string outside = atlas.At(atlas.In(Land, new(Cave, new(-1, 28, 20)))).Name;
        ActorId player = game.Put("captain", atlas.In(outside, new(Cave, new(-1, 28, 20))));
        float last = 0;
        for (int i = 0; i < 280; i++) Walk(i < 4 ? 0 : i < 228 ? -.125f : 0, forward: true);
        Assert.Equal((Vault, 1f, false), (game.PlaceOf(player), last, atlas.Ask(Camp, game.Roster.Where(player)!.Value)));
        for (int i = 279; i >= 0; i--) Walk(i < 4 ? 0 : i < 228 ? .125f : 0, forward: false);
        Assert.Equal((outside, atlas.In(outside, new(Cave, new(-1, 28, 20))).Feet), (game.PlaceOf(player), game.Roster.Where(player)!.Value.Feet));
        Assert.Equal([$"-{outside}", $"+{Cave}", $"+{Vault}", $"-{Vault}", $"-{Cave}", $"+{outside}"], told);

        void Walk(float up, bool forward)
        {
            game.Go(player, new(forward ? .25f : -.25f, up, 0));
            Assert.Equal(Presence.Awake, game.Roster.PresenceOf(player));
            float dark = atlas.Ask(Dark, game.Roster.Where(player)!.Value);
            Assert.InRange(MathF.Abs(dark - last), 0, .02f);
            last = dark;
        }
    }

    /// <summary>Its code asks sixty times whether you are in "a separate space". What it wants to know has an answer of its own each time.</summary>
    [Fact]
    public void What_a_separate_space_stood_for_is_asked_for_by_itself()
    {
        Spot street = new(Town, new(5, 0, 5)), ruin = new(Ruin, new(5, 0, 5)), hall = new(Cave, new(60, 1, 5)), tower = new(Tower, new(6, 0, 6));
        Assert.Equal([false, true, true, true], new[] { street, ruin, hall, tower }.Select(at => atlas.Ask(Roof, at)));
        Assert.Equal([0, .9f, 1, 0], new[] { street, ruin, hall, tower }.Select(at => atlas.Ask(Dark, at)));
        // Whether the land's own creatures can come at you, and whether its map has you on it.
        Assert.Equal([true, false, true, true], new[] { street, ruin, hall, tower }.Select(at => atlas.Together(at.Place, Land)));
        Assert.All(new[] { street, ruin, hall, tower }, at => Assert.True(atlas.Within(at.Place, Land)));
    }

    /// <summary>
    /// #11489: three hundred and eighty kilometres on foot in the story, and in the game the far town is loaded while you walk
    /// on where you are. Its ground stays from then until you are there, and the old one goes.
    /// </summary>
    [Fact]
    public void A_far_journey_ends_where_it_was_meant_to() => Bed.Run([], bed =>
    {
        Grounds grounds = new(atlas, bed.Engine.WorldOrigin);
        ParishGame game = new(atlas, grounds);
        SceneOrigin origin = new(grounds, bed.Session, game.Roster);
        Stretch home = grounds.Load(atlas[Land], bed.Session), town = grounds.Load(atlas[Land], bed.Session);
        home.Around(new Spot(Land, default), 400);
        home.Ready = true;
        ActorId player = game.Put("captain", new Spot($"{Land} 0,0", new(9, 0, 9)));
        Spot gate = new(Town, new(12.34f, 0, -56.78f));
        town.Around(gate, 400);
        game.Roster.Send(player, Whereabouts.At(gate));
        for (int i = 0; i < 100; i++)
        {
            // Wherever the player walks meanwhile, the window over the land goes with them, and the far one stays.
            game.Step();
            home.Around(new Spot(Land, new(i * 10, 0, 0)), 400);
            Assert.Equal(Ground.Loading, grounds.GroundAt(gate));
        }
        town.Ready = true;
        game.Step();
        using (OriginMove move = origin.Prepare(gate)) move.Commit();
        int both = atlas.SquareCount;
        home.Dispose();
        atlas.Tidy(game.Roster);
        Assert.InRange(atlas.SquareCount, 9, both - 9);
        Assert.Equal((Presence.Awake, gate), (game.Roster.PresenceOf(player), game.Roster.Where(player)!.Value));
        Assert.InRange(game.Roster.StandingOf(player).Feet.Length(), 0, 1.5f);
        Assert.Equal([Ground.Elsewhere, Ground.Ready], new Spot[] { new(Land, default), gate }.Select(at => grounds.GroundAt(at)));
        town.Dispose();
    });

    /// <summary>
    /// Sent to a spot of the cave, they stand in its vault, and the first step finds that out while the origin is still at home and
    /// numbers there are right to three centimetres. Nobody has moved, so the spot is as exact as it was given.
    /// </summary>
    [Theory]
    [InlineData(Cave, 65.13f, 2, 14.77f, Vault, 0, 0, 0)]
    [InlineData(Tower, 3.33f, 1.27f, 4.41f, "the loft", -2, -1, -3)]
    public void Someone_found_to_be_in_an_inner_place_stands_as_exactly_as_before(string sent, float x, float y, float z, string found, float byX, float byY, float byZ) => Bed.Run([], bed =>
    {
        atlas.Joined("the loft", atlas[Tower], new Bounds(new(0, 0, 0), new(8, 5, 8)), new(2, 1, 3));
        Grounds grounds = new(atlas, bed.Engine.WorldOrigin);
        ParishGame game = new(atlas, grounds);
        SceneOrigin origin = new(grounds, bed.Session, game.Roster);
        Spot at = new(sent, new(x, y, z), .7f);
        using Stretch far = grounds.Load(atlas[Land], bed.Session);
        far.Around(at, 400);
        far.Ready = true;
        ActorId player = game.Put("captain", at);
        Assert.Equal(at, game.Roster.Where(player)!.Value);
        Spot inner = at with { Place = found, Feet = at.Feet + new Vector3(byX, byY, byZ) };
        game.Step();
        Assert.Equal(inner, game.Roster.Where(player)!.Value);
        using (OriginMove move = origin.Prepare(at)) move.Commit();
        Assert.Equal(inner, game.Roster.Where(player)!.Value);
        Assert.InRange(Vector3.Distance(game.Roster.StandingOf(player).Feet, new(x - MathF.Floor(x), y - MathF.Floor(y), z - MathF.Floor(z))), 0, 1e-4f);
        // Once they walk, they are where they have walked to.
        game.Go(player, new(.25f, 0, 0));
        Assert.InRange(Vector3.Distance(inner.Feet + new Vector3(.25f, 0, 0), game.Roster.Where(player)!.Value.Feet), 0, 1e-4f);
    });

    /// <summary>
    /// Beaten in the vault you wake where your story began, and nothing happens until you do. A journey is played on through while the far town is made
    /// ready. Either is saved on the way there, as no more than the game's own word that it is still to come, and comes when that
    /// save is loaded: the one at once, and the other from where the player was.
    /// </summary>
    [Theory]
    [InlineData("beaten", Vault, true)]
    [InlineData("a journey", Ruin, false)]
    public void Whoever_is_beaten_or_on_a_journey_gets_there_from_a_save_made_on_the_way(string why, string from, bool holds)
    {
        const string port = "Seafold";
        // Its street climbs, and it is further off than any float knows to a centimetre.
        atlas.Joined(port, atlas[Land], new Bounds(new(-60, -4, -60), new(60, 40, 60)), -Far);
        Spot there = new(from, new(65.13f, 0, 14.77f)), street = new(port, new(12.34f, 1.5f, 5.67f), 1.2f);
        (LedgerState<Kept, string> Ledger, double Now, Owed? Owed, Spot At) saved = default;
        Bed.Run([], bed =>
        {
            using TripGame game = Errand.On(bed, atlas);
            Errand errand = new(game, new(why, street, holds));
            Errand.Begin(bed, game, there);
            double now = game.Roster.Now;
            for (int i = 0; i < 60; i++)
            {
                if (!game.Crossings.HoldsWorld) game.Game.Go(game.Player, new(.05f, 0, 0));
                errand.Update();
            }
            Assert.Equal(holds, game.Crossings.HoldsWorld);
            Assert.InRange(game.Roster.Now - now, holds ? 0 : .9, holds ? .05 : 1.1);
            saved = (game.Game.Game.Ledger.Read(), game.Roster.Now, errand.Owed, game.Roster.Where(game.Player)!.Value);
            Assert.InRange(saved.At.Feet.X - there.Feet.X, holds ? 0 : 2.9f, holds ? .11f : 3.1f);
        });
        Bed.Run([], bed =>
        {
            using TripGame game = Errand.On(bed, atlas, saved.Ledger, saved.Now);
            Errand errand = new(game, saved.Owed);
            errand.Update(5);
            Assert.Equal((Presence.Away, true, saved.At), (game.Roster.PresenceOf(game.Player), game.Crossings.HoldsWorld, game.Roster.Where(game.Player)!.Value));
            if (!holds)
            {
                Errand.Build(bed, game, 10, saved.At, floor: 0);
                errand.Update(5);
                Assert.Equal((saved.At, false, why), (game.Roster.Where(game.Player)!.Value, game.Crossings.HoldsWorld, game.Crossings.UnderWay!.Why));
            }
            Errand.Build(bed, game, 11, street, floor: 1.27f);
            errand.Update(30);
            Assert.Equal((null, Presence.Awake), (errand.Owed, game.Roster.PresenceOf(game.Player)));
            Spot at = game.Roster.Where(game.Player)!.Value;
            Assert.Equal((port, street.Feet.X, street.Feet.Z, street.Turn), (at.Place, at.Feet.X, at.Feet.Z, at.Turn));
            // Found from afar the floor was right to three centimetres. By the time they stand on it, it is exact.
            Assert.InRange(at.Feet.Y, 1.2699f, 1.2701f);
            Assert.Equal($"{why}: Arrived", game.Told[^1]);
        });
    }

    /// <summary>
    /// #10130: down in a ruin that has a session of its own, the land is hidden and nothing of it is let go. What is to be seen
    /// is whatever lies on the same ground as you, and what is loaded is another question.
    /// </summary>
    [Fact]
    public void The_land_you_left_is_hidden_and_not_unloaded_while_you_are_in_a_ruin() => Bed.Run([], bed =>
    {
        using SpatialSession below = bed.Engine.Spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes));
        Grounds grounds = new(atlas, bed.Engine.WorldOrigin);
        ParishGame game = new(atlas, grounds);
        using Stretch land = grounds.Load(atlas[Land], bed.Session), ruin = grounds.Load(atlas[Ruin], below);
        Spot door = atlas.In(atlas.At(new(Land, Far + new Vector3(500, 0, 0))).Name, new(Land, Far + new Vector3(500, 0, 0)));
        land.Around(door, 400);
        land.Ready = ruin.Ready = true;
        new SceneOrigin(grounds, bed.Session, game.Roster).Follow(door, 1000);
        ActorId player = game.Put("captain", door), deer = game.Put("child", door with { Feet = door.Feet + new Vector3(4, 0, 4) });
        Assert.True(game.Roster.TryGet(deer, out Actor? before));
        Assert.Equal((true, false), (Shown(Land), Shown(Ruin)));

        game.Roster.Send(player, Whereabouts.At(new Spot(Ruin, new(1, 0, 1))));
        game.Step(60);
        Assert.Equal((false, true), (Shown(Land), Shown(Ruin)));
        Assert.Equal((Ground.Ready, Ground.Ready), (grounds.GroundAt(door), grounds.GroundAt(new Spot(Ruin, default))));

        game.Roster.Send(player, Whereabouts.At(door));
        game.Step();
        Assert.Equal((true, false), (Shown(Land), Shown(Ruin)));
        Assert.True(game.Roster.TryGet(deer, out Actor? after));
        Assert.Same(before, after);

        bool Shown(string ground) => atlas.Together(ground, game.PlaceOf(player));
    });

    /// <summary>
    /// The door of an older ruin, three hundred kilometres out. A wolf comes in after you and a deer doesn't. You come out where the
    /// ruin's entrance is, right to a millimetre, though nobody wrote down where that was. And a door that has fallen shut meanwhile
    /// lets nobody out, also after a saved game.
    /// </summary>
    [Fact]
    public void A_ruins_door_leads_in_and_out_again_and_a_wolf_comes_after_you()
    {
        Spot outside = new(Land, Far + new Vector3(500, 0, 0), 2.3f), inside = new(Ruin, new(12.3f, 0, 7.1f), -1.1f), before = outside with { Feet = outside.Feet + Facing.Forward(outside.Yaw) };
        (LedgerState<Kept, string> Ledger, double Now, ThingsState Things) saved = default;
        ActorId wolf = default;
        Bed.Run([], bed =>
        {
            using TripGame game = Hunted(bed, null, 0);
            Doorway door = new(game, outside, inside);
            Errand.Begin(bed, game, game.Innermost(before));
            wolf = game.Game.Put("guard", game.Innermost(before with { Feet = before.Feet + new Vector3(2, 0, 0) }));
            ActorId deer = game.Game.Put("child", game.Innermost(before with { Feet = before.Feet + new Vector3(0, 0, 2) }));
            Assert.Null(door.Go(goesIn: true));
            game.Update(5);
            Errand.Build(bed, game, 10, inside, floor: 0);
            game.Update();
            door.Before(isIn: true);
            game.Update((int)(2 / ParishGame.Seconds));
            Assert.Equal((Ruin, Presence.Awake, Presence.Away), (game.Game.PlaceOf(wolf), game.Roster.PresenceOf(wolf), game.Roster.PresenceOf(deer)));
            door.Lock.Turn(true);
            saved = (game.Game.Game.Ledger.Read(), game.Roster.Now, door.Things.Read());
        });
        Bed.Run([], bed =>
        {
            using TripGame game = Hunted(bed, saved.Ledger, saved.Now);
            Doorway door = new(game, outside, inside, saved.Things);
            Errand errand = new(game);
            errand.Update();
            Errand.Build(bed, game, 10, inside, floor: 0);
            errand.Update(2);
            Assert.Equal("It is locked.", door.Go(goesIn: false));
            Assert.Equal((Ruin, false, 1), (game.Game.PlaceOf(game.Player), game.Crossings.HoldsWorld, game.Makings.Count));
            door.Lock.Turn(false);
            Assert.Null(door.Go(goesIn: false));
            errand.Update();
            Errand.Build(bed, game, 11, game.Innermost(outside), floor: 0);
            errand.Update();
            door.Before(isIn: false);
        });

        TripGame Hunted(Bed bed, LedgerState<Kept, string>? ledger, double now)
        {
            TripGame game = Errand.On(bed, atlas, ledger, now);
            game.Behind = (who, far) => game.Game.Game.Ledger.OriginOf(who).Name.StartsWith("guard", StringComparison.Ordinal) && far < 8 ? far / 3 : null;
            return game;
        }
    }

    /// <summary>
    /// The land is loaded for four hundred metres about the player. They open a crate, burn a stump and put a sack down, three
    /// hundred kilometres out, and walk three kilometres on and back. All is as they left it, and meanwhile nothing of it was here.
    /// </summary>
    [Fact]
    public void What_you_do_on_the_way_through_the_land_is_so_when_you_come_back_that_way()
    {
        const float reach = 400;
        Dictionary<string, Spot> has = Enumerable.Range(0, 60).ToDictionary(i => $"crate {i}", i => new Spot(Land, Far + new Vector3(i * 60, 0, -300)));
        using Furnished game = new(atlas, has);
        Stretch window = game.Load(At(0), reach);
        game.Lid("crate 1").Do(default, Handling.Lid.Opens);
        game.Things.Remove("crate 2");
        Spot sack = atlas.Innermost(At(70) with { Feet = At(70).Feet + new Vector3(.25f, 0, 0) });
        string put = game.Things.Put("sack", sack);
        int most = 0;
        for (int x = 0; x <= 3000; x += 20) Walk(x);
        Assert.False(game.IsHere("crate 1") || game.IsHere(put));
        Assert.True(game.IsHere("crate 50"));
        // The squares go with the window, and what they remember stays.
        atlas.Tidy(game.Game.Roster);
        Assert.InRange(atlas.SquareCount, 1, 25);
        for (int x = 3000; x >= 0; x -= 20) Walk(x);
        Assert.InRange(most, 10, 16);
        Assert.Equal((true, false, false), (game.Lid("crate 1").Open, game.IsHere("crate 2"), game.Lid("crate 3").Open));
        Assert.Equal((true, sack), (game.IsHere(put), game.Things.WhereIs(put)!.Value));
        window.LetGo(game.Game.Roster, game.Things);
        Assert.Equal((0, 3), (game.Things.Count, game.Things.Read().Changed.Count));

        Spot At(float x) => new(Land, Far + new Vector3(x, 0, -300));
        void Walk(float x)
        {
            game.Follow(window, At(x), reach);
            most = Math.Max(most, game.Things.Count);
        }
    }

    /// <summary>
    /// #10384: down in a ruin the land is still loaded, and yet its fire waits. It asks whether you are on its ground, and not whether
    /// its ground is there. What the worker had finished as you went in isn't lost, and once you are out the fire burns on from there.
    /// </summary>
    [Fact]
    public void A_fire_waits_while_you_are_in_a_ruin_though_its_land_is_still_loaded() => Bed.Run([], bed =>
    {
        using SpatialSession below = bed.Engine.Spatial.CreateSession(new SpatialSessionConfig(1, 16, VoxelSurfaceMode.GreedyCubes));
        Grounds grounds = new(atlas, bed.Engine.WorldOrigin);
        ParishGame game = new(atlas, grounds);
        using Stretch land = grounds.Load(atlas[Land], bed.Session), ruin = grounds.Load(atlas[Ruin], below);
        Spot door = atlas.In(atlas.At(new(Land, Far + new Vector3(500, 0, 0))).Name, new(Land, Far + new Vector3(500, 0, 0)));
        land.Around(door, 400);
        land.Ready = ruin.Ready = true;
        new SceneOrigin(grounds, bed.Session, game.Roster).Follow(door, 1000);
        ActorId player = game.Put("captain", door);
        Dictionary<string, HashSet<Vector3>> burnt = [];
        Fire fire = land.Belongings.Keep(new Fire(grounds, i => door with { Feet = door.Feet + new Vector3(i, 0, 6) }, burnt, atlas));
        Update(15);
        // The last run isn't handed over yet.
        Assert.Equal(14, All());

        game.Roster.Send(player, Whereabouts.At(new Spot(Ruin, new(1, 0, 1))));
        for (int i = 0; i < 600; i++)
        {
            Update(1);
            Assert.Equal((Ruin, Ground.Ready, 14), (game.PlaceOf(player), grounds.GroundAt(door), All()));
        }

        game.Roster.Send(player, Whereabouts.At(door));
        Update(1);
        Assert.Equal(15, All());
        Update(4);
        Assert.Equal(19, All());

        void Update(int times)
        {
            for (int i = 0; i < times; i++)
            {
                game.Step();
                fire.Update(game.PlaceOf(player));
            }
        }

        int All() => burnt.Values.Sum(cells => cells.Count);
    });

    /// <summary>
    /// #10384: grass burns on a worker that hands its cells over a step later. The land goes while it is still at it. It waits for
    /// that, and nothing that was burnt is green again. A week later the fire burns on from where it was. It has crossed from one
    /// square to the next by then, and when the first one is forgotten, only that one is green.
    /// </summary>
    [Fact]
    public void A_fire_waits_while_its_land_is_gone_and_what_it_had_burnt_stays_burnt()
    {
        using Furnished game = new(atlas, new Dictionary<string, Spot>());
        Dictionary<string, HashSet<Vector3>> burnt = [];
        // Ten metres before the edge of a square.
        Spot lit = new(Land, new(MathF.Floor(Far.X / Square) * Square + Square - 10, 0, Far.Z - 300));
        (string first, string second) = (atlas.At(lit).Name, atlas.At(Cell(10)).Name);
        Assert.NotEqual(first, second);

        Stretch land = game.Load(lit, 400);
        Fire fire = land.Belongings.Keep(new Fire(game.Grounds, Cell, burnt, atlas));
        for (int i = 0; i < 15; i++) fire.Step();
        // The last run isn't handed over yet.
        Assert.Equal(14, All());
        land.LetGo(game.Game.Roster, game.Things);
        Assert.Equal((15, 10, 5), (All(), burnt[first].Count, burnt[second].Count));

        // For a week nobody steps it.
        land = game.Load(lit, 400);
        fire = land.Belongings.Keep(new Fire(game.Grounds, Cell, burnt, atlas));
        for (int i = 0; i < 4; i++) fire.Step();
        land.LetGo(game.Game.Roster, game.Things);
        Assert.Equal((19, 10, 9), (All(), burnt[first].Count, burnt[second].Count));

        Forget(first);
        Assert.Equal((9, false), (All(), burnt.ContainsKey(first)));
        // It is the same grass on the second square, by its own coordinates.
        Assert.Equal(Enumerable.Range(0, 9).Select(i => i + .0f), burnt[second].Select(cell => cell.X).Order());

        Spot Cell(int i) => lit with { Feet = lit.Feet + new Vector3(i, 0, 0) };
        int All() => burnt.Values.Sum(cells => cells.Count);
        // All that a game does when a place begins anew stands in one list.
        void Forget(string place)
        {
            game.Things.Forget(place);
            burnt.Remove(place);
        }
    }

    /// <summary>Grass that burns a cell further at each run of its worker, which begins at one step and is handed over at the next.</summary>
    private sealed class Fire(Grounds grounds, Func<int, Spot> cell, Dictionary<string, HashSet<Vector3>> burnt, Atlas atlas) : IDisposable
    {
        private Task<int>? run;

        /// <summary>An update of the game with the player in this place. On any other ground than the fire's nothing burns, and what is finished is kept.</summary>
        internal void Update(string player)
        {
            if (atlas.Together(Land, player)) Step();
        }

        internal void Step()
        {
            Take();
            int next = burnt.Values.Sum(cells => cells.Count);
            run = Task.Run(() => next);
        }

        private void Take()
        {
            if (run is null) return;
            Spot at = atlas.Innermost(cell(run.GetAwaiter().GetResult()));
            // Its ground is still there, so whatever is drawn there can be told.
            Assert.True(float.IsFinite(grounds.InScene(at).X));
            if (!burnt.TryGetValue(at.Place, out HashSet<Vector3>? cells)) burnt.Add(at.Place, cells = []);
            cells.Add(at.Feet);
            run = null;
        }

        public void Dispose() => Take();
    }

    /// <summary>The ground between the tower's storeys and beside the town is the land's, a square at a time.</summary>
    [Fact]
    public void The_open_land_is_a_place_too_and_its_name_says_where()
    {
        Assert.Equal(Town, At(Far + new Vector3(63, 0, 63)));
        // In the corner of the town's box, and out of its round.
        Assert.Equal($"{Land} 1172,-938", At(Far + new Vector3(64, 0, 64)));
        Assert.Equal(Tower, At(Far + new Vector3(6, 12, 206)));
        // Over the passage of the cave.
        Assert.Equal($"{Land} 1172,-938", At(Far + new Vector3(140, 0, 20)));

        string At(Vector3 feet) => atlas.At(new Spot(Land, feet)).Name;
    }
}
