using System.Numerics;
using System.Text.Json;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Handling;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Places;

/// <summary>What a place remembers of its things while nobody is there, and what becomes of that when the game has it forgotten.</summary>
public sealed class RememberedTests : IDisposable
{
    private const double Week = 7 * 24 * 3600;
    private static readonly Spot Shelf = new(Parish.Cellar, new(1, 1, 2)), Street = new(Parish.Village, new(30, 0, 5));
    private readonly Yard yard = new();

    public void Dispose() => yard.Dispose();

    /// <summary>A door opened, a hammer taken, a sack put on the crate and straw half burnt: a week later, and from a save, it is as it was left.</summary>
    [Fact]
    public void A_place_is_as_it_was_left_after_a_week_and_a_saved_game()
    {
        Stretch cellar = yard.Come(Parish.Cellar);
        yard.Lid("chest").Do(default, Lid.Opens);
        yard.Things.Remove("hammer");
        string sack = yard.Things.Put("sack", Shelf);
        yard.Straw.Lit = true;
        yard.Step(20);
        float burnt = yard.Straw.Burnt;
        Assert.InRange(burnt, .4f, .6f);
        cellar.LetGo(yard.Game.Roster, yard.Things);
        Assert.Equal(0, yard.Things.Count);
        yard.Wait(Week);
        string text = yard.Save();

        using Yard later = new(text);
        foreach (Yard one in new[] { yard, later })
        {
            one.Come(Parish.Cellar);
            Assert.Equal((true, false), (one.Lid("chest").Open, one.Things.TryGet("hammer", out Actor? _)));
            Assert.Equal((Parish.Cellar, .5f), (one.Things.WhereIs(sack)!.Value.Place, MathF.Round(one.Things.WhereIs(sack)!.Value.Feet.Y, 2)));
            // The fire waited, and what it had burnt stays burnt. Now it burns on.
            Assert.Equal((burnt, true), (one.Straw.Burnt, one.Straw.Lit));
            one.Step(5);
            Assert.True(one.Straw.Burnt > burnt);
            Assert.Empty(one.Warned);
        }
    }

    [Fact]
    public void A_place_that_is_forgotten_begins_anew_and_a_hammer_taken_from_it_is_another_than_the_one_there_now()
    {
        Stretch cellar = yard.Come(Parish.Cellar);
        yard.Lid("chest").Do(default, Lid.Opens);
        yard.Things.Remove("hammer");
        string sack = yard.Things.Put("sack", Shelf);
        yard.Straw.Lit = true;
        yard.Step(20);
        cellar.LetGo(yard.Game.Roster, yard.Things);
        yard.Things.Forget(Parish.Cellar);
        Assert.Empty(yard.Things.Read().Changed);
        Assert.Empty(yard.Things.Lying);

        yard.Come(Parish.Cellar);
        Assert.Equal((false, 0f, false), (yard.Lid("chest").Open, yard.Straw.Burnt, yard.Things.TryGet(sack, out Actor? _)));
        string carried = yard.Things.Put("hammer", Shelf);
        yard.Step(20);
        Assert.True(yard.Things.TryGet("hammer", out Actor? own) && yard.Things.TryGet(carried, out Actor? put) && own != put);
        Assert.NotEqual("hammer", carried);
        Assert.Empty(yard.Warned);
    }

    /// <summary>What is still here can't begin anew, and nothing of it is forgotten by half.</summary>
    [Fact]
    public void A_place_cant_be_forgotten_while_anything_there_is_here()
    {
        Stretch cellar = yard.Come(Parish.Cellar);
        yard.Things.Remove("hammer");
        Assert.Throws<InvalidOperationException>(() => yard.Things.Forget(Parish.Cellar));
        Assert.Equal(["hammer"], yard.Things.Read().Changed.Select(one => one.Id));
        cellar.LetGo(yard.Game.Roster, yard.Things);
        yard.Things.Forget(Parish.Cellar);
        Assert.Empty(yard.Things.Read().Changed);
        // One that nobody has ever been to has nothing to forget.
        yard.Things.Forget(Parish.Cave);
    }

    /// <summary>The cellar's hammer lies in the street, and the street's barrel in the cellar. There is one of each, whatever is forgotten.</summary>
    [Fact]
    public void A_thing_that_lies_in_another_place_is_still_that_one()
    {
        Stretch land = yard.Come(Parish.Land), cellar = yard.Come(Parish.Cellar);
        Assert.True(yard.Things.Move("hammer", Street));
        Assert.True(yard.Things.Move("barrel", new Spot(Parish.Cellar, new(3, 0, 1))));
        yard.Step(3);
        cellar.LetGo(yard.Game.Roster, yard.Things);
        Assert.True(yard.Things.TryGet("hammer", out Actor? _));
        yard.Things.Forget(Parish.Cellar);
        Assert.Equal((Parish.Village, Parish.Cellar), (yard.Things.WhereIs("hammer")!.Value.Place, yard.Things.WhereIs("barrel")!.Value.Place));
        Assert.Equal([("barrel", Parish.Village), ("hammer", Parish.Cellar)], yard.Things.Read().Changed.Select(one => (one.Id, one.BeganIn!)));

        cellar = yard.Come(Parish.Cellar);
        Assert.Equal(Parish.Village, yard.Things.WhereIs("hammer")!.Value.Place);
        Assert.True(yard.Things.TryGet("barrel", out Actor? _));
        land.LetGo(yard.Game.Roster, yard.Things);
        Assert.Equal((false, true), (yard.Things.TryGet("hammer", out Actor? _), yard.Things.TryGet("barrel", out Actor? _)));
        yard.Things.Forget(Parish.Village);
        // Nor when nobody is at either place.
        cellar.LetGo(yard.Game.Roster, yard.Things);
        yard.Things.Forget(Parish.Cellar);
        yard.Things.Forget(Parish.Village);
        Assert.Equal(["barrel", "hammer"], yard.Things.Read().Changed.Select(one => one.Id));
        yard.Come(Parish.Land);
        yard.Come(Parish.Cellar);
        Assert.Equal((Parish.Village, Parish.Cellar), (yard.Things.WhereIs("hammer")!.Value.Place, yard.Things.WhereIs("barrel")!.Value.Place));
        Assert.Equal(8, yard.Things.Count);
        Assert.Empty(yard.Warned);
    }

    /// <summary>
    /// Three squares of the open land, three hundred kilometres out. In each a tree is felled and a sack put down, all by the land's
    /// own coordinates, as a game without a word for squares would. One square is forgotten, and the others are as they were left.
    /// </summary>
    [Fact]
    public void A_square_of_the_wilds_is_remembered_and_forgotten_by_itself()
    {
        Spot[] trees = [.. Enumerable.Range(0, 3).Select(i => new Spot(Parish.Land, new(300_032 + i * Parish.Side, 0, -240_032)))];
        string[] squares = [.. trees.Select(at => yard.Atlas.At(at).Name)];
        Assert.Equal(3, squares.Distinct().Count());
        Stretch wilds = Come();
        foreach (int i in new[] { 0, 1, 2 }) yard.Things.Remove($"tree {i}");
        string[] sacks = [.. trees.Select(at => yard.Things.Put("sack", at with { Feet = at.Feet + new Vector3(2.25f, 0, .5f) }))];
        yard.Step(2);
        wilds.LetGo(yard.Game.Roster, yard.Things);
        yard.Atlas.Tidy(yard.Game.Roster);
        Assert.Equal(0, yard.Atlas.SquareCount);
        Assert.Equal(squares.Order(), yard.Things.Remembered.Order());

        yard.Things.Forget(squares[1]);
        Assert.Equal(new[] { squares[0], squares[2] }.Order(), yard.Things.Remembered.Order());
        // What is remembered makes no square anew, and forgetting one that is gone doesn't either.
        Assert.Equal(0, yard.Atlas.SquareCount);
        Come();
        Assert.Equal([false, true, false], Enumerable.Range(0, 3).Select(i => yard.Things.TryGet($"tree {i}", out Actor? _)));
        Assert.Equal([true, false, true], sacks.Select(sack => yard.Things.TryGet(sack, out Actor? _)));
        // It lies where it was put, to the last digit, though a number of the land's own would be right to three centimetres there.
        Assert.Equal((squares[2], 2.25f), (yard.Things.WhereIs(sacks[2])!.Value.Place, yard.Things.WhereIs(sacks[2])!.Value.Feet.X));

        Stretch Come()
        {
            Stretch wilds = yard.Load(trees[1], 100);
            for (int i = 0; i < trees.Length; i++) yard.Things.Add($"tree {i}", trees[i], Cottage.Box, thing => thing.Give(new Called(Sort: "tree")));
            yard.Things.ComeAll();
            return wilds;
        }
    }

    /// <summary>
    /// A thing belongs to the place it is in, however it got there: set down in the house by the street's own coordinates, moved, or
    /// fallen from the street into the cave below it.
    /// </summary>
    [Fact]
    public void A_thing_that_crosses_an_edge_belongs_to_the_place_it_ends_up_in()
    {
        yard.Come(Parish.Land);
        string sack = yard.Things.Put("sack", new Spot(Parish.Village, new(12, 0, 12)));
        Assert.Equal(new Spot(Parish.House, new(2, 0, 2)), yard.Things.WhereIs(sack));
        Assert.True(yard.Things.Move(sack, new Spot(Parish.House, new(20, 0, 2))));
        Assert.Equal(new Spot(Parish.Village, new(30, 0, 12)), yard.Things.WhereIs(sack));
        yard.Dig();
        Assert.True(yard.Things.Move("barrel", new Spot(Parish.Village, new(20, 0, 20))));
        yard.Step(60);
        Assert.Equal((Parish.Cave, Yard.CaveFloor), (yard.Things.WhereIs("barrel")!.Value.Place, MathF.Round(yard.Things.WhereIs("barrel")!.Value.Feet.Y, 2)));
        Assert.Equal(Parish.Village, yard.Things.Read().Changed.Single(one => one.Id == "barrel").BeganIn);
    }

    /// <summary>A door that shuts pushes what lies in it to one side, and that may be out of the house.</summary>
    [Fact]
    public void What_a_door_pushes_over_the_threshold_is_outside()
    {
        yard.Come(Parish.Land);
        // It lies a hand's breadth within the house's west wall, and there is more room on the other side of the door.
        yard.Things.Add("house-door", new Spot(Parish.House, new(.1f, 0, 2)), new Shape(new Extent(new(-.05f, 0, -.6f), new(.05f, 2, .6f))),
            thing => thing.Give(new Openable(yard.Doorways, new(new("open", "Opens it."), "Open"), new(new("close", "Shuts it."), "Shut")) { Begins = true }).Give(new ClosesWay(yard.Doorways)));
        string sack = yard.Things.Put("sack", new Spot(Parish.House, new(.02f, 0, 2)));
        yard.Step(5);
        Assert.Equal(Parish.House, yard.Things.WhereIs(sack)!.Value.Place);
        Assert.True(yard.Things.TryGet("house-door", out Actor? door));
        door.Get<Openable>().Close();
        yard.Step(40);
        Assert.True(door.Get<Openable>().Shut);
        Assert.Equal(Parish.Village, yard.Things.WhereIs(sack)!.Value.Place);
        Assert.InRange(yard.Things.WhereIs(sack)!.Value.Feet.X, 9.5f, 10);
    }

    /// <summary>A thing sent where nothing is loaded leaves at once. A ground that isn't loaded lies nowhere, and nobody asks where.</summary>
    [Fact]
    public void A_thing_can_be_sent_to_a_place_that_isnt_loaded()
    {
        yard.Come(Parish.Land);
        Assert.True(yard.Things.Move("barrel", new Spot(Parish.Cellar, new(3, 0, 1))));
        Assert.False(yard.Things.TryGet("barrel", out Actor? _));
        Assert.Equal(["barrel"], yard.Things.MovedTo(Parish.Cellar));
        string sack = yard.Things.Put("sack", Shelf);
        Assert.False(yard.Things.TryGet(sack, out Actor? _));
        yard.Come(Parish.Cellar);
        Assert.True(yard.Things.TryGet("barrel", out Actor? _) && yard.Things.TryGet(sack, out Actor? _));
        Assert.Empty(yard.Warned);
    }

    /// <summary>What was moved from the house into the street is on the same ground, so the house still brings it. From the cellar it isn't.</summary>
    [Fact]
    public void A_ground_is_told_of_what_was_brought_to_any_place_on_it_from_elsewhere()
    {
        Stretch land = yard.Come(Parish.Land), cellar = yard.Come(Parish.Cellar);
        Spot wilds = new(Parish.Land, new(330, 0, 330));
        yard.Things.Move("stool", Street);
        yard.Things.Move("barrel", wilds);
        yard.Things.Move("hammer", new Spot(Parish.House, new(3, 0, 3)));
        land.LetGo(yard.Game.Roster, yard.Things);
        Assert.Equal(["hammer"], yard.Things.MovedTo(Parish.Land));
        Assert.Equal(["hammer"], yard.Things.MovedTo(Parish.House));
        Assert.Equal(["hammer"], yard.Things.MovedTo(Parish.Village));
        // A square is a ground of its own to whoever loads the land one by one.
        Assert.Equal(["barrel"], yard.Things.MovedTo(yard.Atlas.At(wilds).Name));
        Assert.Empty(yard.Things.MovedTo(Parish.Cellar));
        cellar.LetGo(yard.Game.Roster, yard.Things);
    }

    /// <summary>Of a pile that somebody has made, all of it is there as soon as its ground is, before anyone is set down among it.</summary>
    [Fact]
    public void Everything_that_was_put_down_is_there_as_soon_as_its_ground_is()
    {
        Stretch cellar = yard.Come(Parish.Cellar);
        for (int i = 0; i < 300; i++) yard.Things.Put("sack", new Spot(Parish.Cellar, new(1 + i % 20 * .1f, 0, 1 + i / 20 * .1f)));
        cellar.LetGo(yard.Game.Roster, yard.Things);
        Assert.Equal((0, 300), (yard.Things.Count, yard.Things.Lying.Count));
        cellar = yard.Load(new(Parish.Cellar, default), 50, ready: false);
        yard.Things.ComeAll();
        Assert.Equal(0, yard.Things.Count);
        cellar.Ready = true;
        yard.Things.ComeAll();
        Assert.Equal(300, yard.Things.Count);
        cellar.LetGo(yard.Game.Roster, yard.Things);
        yard.Things.Forget(Parish.Cellar);
        Assert.Empty(yard.Things.Lying);
    }

    /// <summary>A stretch that goes leaves what stands on another that is loaded, and the open land goes with all that is joined to it.</summary>
    [Fact]
    public void Things_go_with_the_ground_they_stand_on_and_with_no_other()
    {
        Stretch land = yard.Come(Parish.Land), window = yard.Load(new(Parish.Village, new(20, 0, 20)), 100);
        yard.Come(Parish.Cellar);
        string far = yard.Things.Put("sack", new Spot(Parish.Land, new(500, 0, 0)));
        int all = yard.Things.Count;
        land.LetGo(yard.Game.Roster, yard.Things);
        Assert.Equal((all - 1, false), (yard.Things.Count, yard.Things.TryGet(far, out Actor? _)));
        yard.Things.LeaveAll(Parish.House);
        Assert.Equal((false, true), (yard.Things.TryGet("stool", out Actor? _), yard.Things.TryGet("barrel", out Actor? _)));
        yard.Things.LeaveAll(Parish.Land);
        Assert.Equal((false, true), (yard.Things.TryGet("barrel", out Actor? _), yard.Things.TryGet("chest", out Actor? _)));
        window.Dispose();
    }

    /// <summary>The ground has gone without anybody saying so, and the origin moves before the next step.</summary>
    [Fact]
    public void The_origin_can_move_in_the_very_step_in_which_a_ground_goes()
    {
        yard.Come(Parish.Land);
        Stretch cellar = yard.Load(new(Parish.Cellar, default), 50);
        string sack = yard.Things.Put("sack", Shelf);
        cellar.Dispose();
        yard.MoveOrigin(new Spot(Parish.Village, new(35, 0, 5)));
        Assert.False(yard.Things.TryGet(sack, out Actor? _));
        Assert.True(yard.Things.TryGet("barrel", out Usable barrel));
        Assert.Equal(new Vector3(-5, 0, 0), barrel.Placed.At);
        Assert.Equal(Parish.Cellar, yard.Things.WhereIs(sack)!.Value.Place);
    }

    /// <summary>A bolt is the cellar's. While you stand in the house, before the other side of its door, the cellar is forgotten.</summary>
    [Fact]
    public void A_lock_is_forgotten_with_the_place_it_began_in_and_with_no_other()
    {
        Stretch land = yard.Come(Parish.Land), cellar = yard.Come(Parish.Cellar);
        KeyLock bolt = yard.Locks.Of("hatch");
        Assert.True(yard.Things.TryGet("hatch", out Actor? _) && yard.Things.TryGet("trapdoor", out Actor? _));
        bolt.Turn(true);
        land.LetGo(yard.Game.Roster, yard.Things);
        yard.Things.Forget(Parish.House);
        Assert.True(bolt.Locked);
        yard.Come(Parish.Land);
        Assert.True(bolt.Locked);
        cellar.LetGo(yard.Game.Roster, yard.Things);
        Assert.True(bolt.Locked);
        yard.Things.Forget(Parish.Cellar);
        Assert.False(bolt.Locked);
    }

    /// <summary>Whoever plays by typing hears of what is on the ground they are on, and the game does nothing for that.</summary>
    [Fact]
    public void What_is_about_is_what_lies_on_the_same_ground()
    {
        yard.Come(Parish.Land);
        yard.Come(Parish.Cellar);
        List<Thing> about = [];
        yard.Things.About(about, Parish.House);
        Assert.Equal([("barrel", Parish.Village), ("stool", Parish.House), ("trapdoor", Parish.House)], about.Select(one => (one.Id, one.Place!)).Order());
        about.Clear();
        yard.Things.About(about, Parish.Cellar);
        Assert.Equal(["chest", "crate", "hammer", "hatch", "straw"], about.Select(one => one.Id).Order());
        about.Clear();
        yard.Things.About(about);
        Assert.Equal(8, about.Count);
        Assert.Equal(0, Memory.Least(5, () =>
        {
            about.Clear();
            yard.Things.About(about, Parish.House);
        }));
    }

    /// <summary>
    /// A game with the parish's places in it. The house has a stool and one side of a door, the street a barrel, and the cellar the
    /// rest. It puts them there when their ground comes and says nothing else of them.
    /// </summary>
    private sealed class Yard : ILockRules, IDisposable
    {
        internal const float CaveFloor = -8, Below = -50;
        private static readonly Shape Board = new(new Extent(new(-.5f, 0, -.05f), new(.5f, 2, .05f)));
        private static readonly JsonSerializerOptions Points = new() { IncludeFields = true };
        private readonly SpatialSession session = TestOrigins.Session();
        private readonly Grounds grounds;
        private double now;

        internal Yard(string? saved = null)
        {
            Atlas = new Parish().Atlas;
            grounds = new Grounds(Atlas, new TestOrigins());
            Game = new Hamlet { Atlas = Atlas, Loaded = grounds };
            // Off the land and over the cave, and the cellar's own floor far beneath.
            Game.Walls.AddRange([(new(-1000, -4, -1000), new(1000, 0, 1000)), (new(-100, CaveFloor - 1, -100), new(100, CaveFloor, 100)), (new(-20, Below - 1, -20), new(20, Below, 20))]);
            WalkGround floor = new(Game.Barriers);
            Things = new Things(Game.Store, Game, Warned.Add)
            {
                Floor = floor,
                Makes = (kind, thing) =>
                {
                    thing.Give(new Loose()).Give(new Called(Sort: kind));
                    return Cottage.Bag;
                },
            };
            Doorways = new Doorways(new ClosedWays(), Things, new People(Game.Roster, new BodySize(.9f, .3f), who => $"{who}"), Game.Barriers, Parish.Land);
            Locks = new Locks(Things, () => now, this);
            if (saved is not null) Things.Restore(JsonSerializer.Deserialize<ThingsState>(saved, Points)!);
        }

        internal Atlas Atlas { get; }
        internal Hamlet Game { get; }
        internal Things Things { get; }
        internal Doorways Doorways { get; }
        internal Locks Locks { get; }
        internal List<string> Warned { get; } = [];
        internal Straw Straw => Of("straw").Get<Straw>();
        internal Lid Lid(string thing) => Of(thing).Get<Lid>();
        private Actor Of(string thing) => Things.TryGet(thing, out Actor? its) ? its : throw new InvalidOperationException($"'{thing}' isn't here.");

        internal string Save() => JsonSerializer.Serialize(Things.Read(), Points);
        internal void Wait(double seconds) => now += seconds;

        /// <summary>The street over the cave is dug away.</summary>
        internal void Dig() => Game.Walls.RemoveAt(0);

        internal Stretch Load(Spot about, float reach, bool ready = true)
        {
            Place ground = Atlas.At(about).Ground;
            Stretch stretch = grounds.Load(ground, session, ground.Name == Parish.Land ? null : new(0, Below, 0));
            stretch.Around(about, reach);
            // As the game does, close by where things are.
            if (grounds.SceneOffset(ground.Name).LengthSquared() < 1 && about.Feet.Length() > 1000) MoveOrigin(about);
            stretch.Ready = ready;
            return stretch;
        }

        internal void MoveOrigin(Spot to) => new SceneOrigin(grounds, session, Game.Roster, new AlsoMoves("things", _ => Things.OriginMoved())).Follow(to, 1);

        /// <summary>The ground comes, with what it has, what was brought there and what was put down there.</summary>
        internal Stretch Come(string ground)
        {
            Stretch stretch = Load(new(ground, default), 800);
            foreach (string thing in ground == Parish.Land ? ["stool", "barrel", "trapdoor"] : (string[])["chest", "crate", "hammer", "straw", "hatch"]) Add(thing);
            foreach (string thing in Things.MovedTo(ground)) Add(thing);
            Things.ComeAll();
            return stretch;
        }

        private void Add(string thing) => Things.Add(thing, thing switch
        {
            "stool" => new(Parish.House, new(6, 0, 1)), "barrel" => new(Parish.Village, new(30, 0, 5)), "trapdoor" => new(Parish.House, new(2, 0, 2)),
            "chest" => new(Parish.Cellar, new(3, 0, 3)), "crate" => new(Parish.Cellar, new(1, 0, 2)), "hammer" => new(Parish.Cellar, new(2, 0, 3)), "straw" => new(Parish.Cellar, new(4, 0, 1)), _ => new(Parish.Cellar, default),
        }, thing switch { "trapdoor" or "hatch" => Board, "crate" => new Shape(new Extent(new(-.4f, 0, -.4f), new(.4f, .5f, .4f))), "hammer" or "stool" => Cottage.Bag, _ => Cottage.Box }, its =>
        {
            switch (thing)
            {
                case "chest": its.Give(new Lid()); break;
                case "straw": its.Give(new Straw()); break;
                case "hammer" or "stool" or "barrel": its.Give(new Loose()); break;
                case "hatch" or "trapdoor": its.Give(Locks.Of("hatch")); break;
            }
        });

        internal void Step(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                Doorways.Step(Cottage.Seconds);
                Things.Step(Cottage.Seconds);
                // What isn't here isn't stepped, and so it waits.
                if (Things.TryGet("straw", out Actor? its)) its.Get<Straw>().Step(Cottage.Seconds);
            }
        }

        public bool IsLocked(KeyLock its) => false;
        public bool HasKey(in Asking asking, KeyLock its) => false;
        public void Dispose() => session.Dispose();
    }

    /// <summary>Straw that burns down in two seconds once it is lit.</summary>
    private sealed class Straw : IKeeps
    {
        internal bool Lit { get; set; }
        internal float Burnt { get; private set; }
        internal void Step(float seconds) => Burnt = Lit ? MathF.Min(1, Burnt + seconds / 2) : Burnt;

        public string Part => "burnt";
        public string? Read() => Lit || Burnt > 0 ? JsonSerializer.Serialize((Lit, Burnt), Points) : null;
        public void Restore(string kept) => (Lit, Burnt) = JsonSerializer.Deserialize<(bool, float)>(kept, Points);
        private static JsonSerializerOptions Points { get; } = new() { IncludeFields = true };
    }
}
