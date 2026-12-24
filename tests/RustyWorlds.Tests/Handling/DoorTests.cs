using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Handling;

/// <summary>Doors in the wall of a house: the street is to the south (+z), where the player stands, and the room to the north.</summary>
public sealed class DoorTests
{
    private static readonly Verb Opens = new("open", "Opens it."), Shuts = new("shut", "Shuts it."), Locking = new("lock", "Locks it."), Unlocking = new("unlock", "Unlocks it."),
        Bars = new("bar", "Bars it."), Unbars = new("unbar", "Takes the bar off."), Breaking = new("break", "Breaking it."), Picks = new("pick", "Picks the lock."), Knocks = new("knock", "Knocks.");

    /// <summary>A wall across the floor at z 0 with a doorway 1.4 m wide.</summary>
    private static readonly Solid[] Wall = [new(new(-20, 0, -.2f), new(-.7f, 3, .2f)), new(new(.7f, 0, -.2f), new(20, 3, .2f))];

    private static readonly Shape Leaf = new(new Extent(new(-.7f, 0, -.05f), new(.7f, 2.5f, .05f)));
    private static readonly Vector3 Before = new(0, 0, 1), Inside = new(0, 0, -1), Room = -Vector3.UnitZ;

    private static void Play(Action<Bed, Cottage> play) => Bed.Run(Wall, bed =>
    {
        ClosedWays ways = new();
        Cottage game = new(new Barriers(bed.Engine.Spatial, bed.Session, new ShutDoors(ways)), ways);
        game.Walk(game.Player, Before);
        play(bed, game);
    });

    private static Openable Door(Cottage game, float takes = .5f, bool once = false, string? noHand = null) =>
        new(game.Doorways, new(Opens, "Open"), once ? null : new Use(Shuts, "Shut")) { Takes = takes, NoHand = noHand, WhenOpen = Leaf.Swung(new(-.7f, 0, 0), right: false) };

    private static Openable Hang(Cottage game, params object[] parts) => Hang(game, Door(game), parts);
    private static Openable Hang(Cottage game, Openable door, params object[] parts)
    {
        Assert.True(game.Add("door", default, Leaf, 0, [door, new ClosesWay(game.Doorways), .. parts]));
        return door;
    }

    private static string? Try(Cottage game, ActorId who, string verb = "open", string thing = "door") => game.Uses.Begin(who, thing, verb)?.Why;
    private static string? WhyNot(Cottage game, ActorId who, string verb = "open", string thing = "door") => game.Uses.WouldRefuse(who, thing, verb)?.Why;
    private static string Shows(Cottage game, string thing = "door")
    {
        List<Fact> facts = [];
        game.Things.Describe(thing, facts);
        return string.Join(", ", facts.Select(fact => fact.Words));
    }

    /// <summary>"Rule 4": walls, floors and shut doors stop a hand, a blow, a spell, a look and a path. Dagger #11460 and its shut-door faults.</summary>
    [Fact]
    public void Nothing_goes_through_a_shut_door_and_everything_through_an_open_one() => Play((bed, game) =>
    {
        // The ground was measured while no door hung there.
        WalkGrid grid = bed.Grid(1, new(-6, -2, -6), new(6, 4, 6), .25, new ShutDoors(game.Ways));
        Openable door = Hang(game);
        game.Add("chest", new(0, 0, -.8f), new Lid());
        ActorId thief = game.Put("keeper", new(0, 0, -2));
        foreach (bool open in new[] { false, true, false })
        {
            if (open) door.Open();
            else door.Close();
            game.Step(11);
            grid.Update();
            Assert.Equal(open ? Opened.Open : Opened.Shut, door.State);
            foreach (Reaching what in Enum.GetValues<Reaching>()) Assert.Equal(!open, game.Barriers.Stops(what, new(0, 1.2f, 1), new(0, 1.2f, -2)));
            Assert.Equal(open ? null : "Something stands between you and it.", WhyNot(game, game.Player, thing: "chest"));
            Assert.Equal(open ? NavigationPathOutcome.Reached : NavigationPathOutcome.NoPath,
                bed.Engine.Spatial.EvaluateNavigationWaypoint(new NavigationStepRequest(bed.Session, new(0, 0, 3), new(0, 0, -3), .05f, 8192, 1)).Outcome);
            // They see the thief through the doorway, and point at the chest there.
            Assert.Equal(open, !game.Barriers.Stops(Reaching.Look, game.Eyes, game.Village.Roster.StandingOf(thief).Middle));
            Assert.Equal(open ? "chest" : "door", game.At(new(0, .6f, -.8f)));
            // The door itself is used from either side, and doesn't stand in its own way.
            Assert.Null(WhyNot(game, game.Player, open ? "shut" : "open"));
        }
    });

    /// <summary>It begins to let everything by as it begins to open, and stops everything only once it is shut.</summary>
    [Fact]
    public void Words_and_deed_agree_in_every_state() => Play((_, game) =>
    {
        Openable door = Hang(game);
        List<string> seen = [];
        See();
        Assert.Null(Try(game, game.Player));
        See();
        game.Step(4);
        See();
        game.Step(10);
        See();
        Assert.Null(Try(game, game.Player, "shut"));
        game.Step(4);
        See();
        // Halfway they change their mind.
        Assert.Null(Try(game, game.Player));
        See();
        game.Step(10);
        Assert.Null(Try(game, game.Player, "shut"));
        game.Step(10);
        See();
        Assert.Equal(["shut: Open, closed", "opening: Shut, clear", "opening: Shut, clear", "open: Shut, clear", "shutting: Open, clear", "opening: Shut, clear", "shut: Open, closed"], seen);

        void See() => seen.Add($"{Shows(game)}: {game.Offers(game.Player, "door")}, {(game.Barriers.Stops(Reaching.Body, new(0, 1, 1), new(0, 1, -1)) ? "closed" : "clear")}");
    });

    /// <summary>A door that only a lever moves says so and nothing else, also on its way and while it waits for somebody. Dagger's says "Open".</summary>
    [Fact]
    public void What_no_hand_moves_says_so_however_it_stands() => Play((_, game) =>
    {
        const string why = "Only the lever moves it.";
        Openable gate = Hang(game, Door(game, noHand: why));
        Assert.Equal(why, Try(game, game.Player));
        gate.Open();
        game.Step(3);
        Assert.Equal((Opened.Opening, why), (gate.State, Try(game, game.Player, "shut")));
        game.Step(8);
        Assert.Equal((Opened.Open, why), (gate.State, Try(game, game.Player, "shut")));
        gate.Close();
        game.Step(3);
        Assert.Equal((Opened.Shutting, why), (gate.State, Try(game, game.Player)));
        game.Put("keeper", default);
        game.Step(11);
        Assert.Equal((true, why), (gate.Waits, Try(game, game.Player)));
        Assert.Equal(Opened.Shutting, gate.State);
    });

    /// <summary>Several can hold it, each is asked each time, and it opens once none of them does.</summary>
    [Fact]
    public void Several_things_can_hold_one_shut_at_once() => Play((_, game) =>
    {
        House house = new(game) { Locked = true };
        Spell spell = new();
        Bar bar = new(Room, new(Bars, "Bar it"), new(Unbars, "Take off the bar"), "It is barred.");
        Openable door = Hang(game, house.Locks.Of("door"), bar, spell);
        ActorId keeper = game.Put("keeper", Inside);
        house.Lives.Add(keeper);
        Assert.Equal("Something you can't see holds it.", Try(game, keeper));
        Assert.Null(Try(game, keeper, "bar"));
        Assert.Equal("Locked. They open at eight.", Try(game, game.Player));
        house.Locked = false;
        Assert.Equal("It is barred.", Try(game, game.Player));
        // From the street there is no bar to take off.
        Assert.Equal("Open", game.Offers(game.Player, "door"));
        Assert.Equal("Take off the bar, Open, Lock", game.Offers(keeper, "door"));
        Assert.Null(Try(game, keeper, "unbar"));
        Assert.Equal("Something you can't see holds it.", Try(game, game.Player));
        spell.Gone = true;
        Assert.Equal(Opened.Shut, door.State);
        Assert.Null(Try(game, game.Player));
        Assert.Equal(Opened.Opening, door.State);
        // It stands open whatever would hold it shut.
        house.Locked = true;
        game.Step(11);
        Assert.Null(Try(game, game.Player, "shut"));
        game.Step(11);
        Assert.Equal("Locked. They open at eight.", Try(game, game.Player));
    });

    /// <summary>Dagger #11048 and its hours and standing: what was true on the last visit, or a moment ago, doesn't count.</summary>
    [Fact]
    public void Who_may_come_in_is_asked_each_time() => Play((_, game) =>
    {
        House house = new(game);
        Openable door = Hang(game, house.Locks.Of("door"));
        game.LookAt(new(0, 1.4f, 0));
        Named told = game.Pointing.Named(0);
        Assert.Equal("Open", told.Words);
        // It is locked between the words and the key.
        house.Locked = true;
        Assert.Equal("Locked. They open at eight.", game.Uses.Begin(game.Player, told)!.Why);
        Assert.Equal(Opened.Shut, door.State);
        house.Welcome.Add(game.Player);
        Assert.Null(WhyNot(game, game.Player));
        // To be let in is not to have the key.
        Assert.Equal("Open", game.Offers(game.Player, "door"));
        house.Welcome.Clear();
        Assert.Equal("Locked. They open at eight.", WhyNot(game, game.Player));
    });

    /// <summary>Their own lock doesn't stop them, and someone else's does. When they are through it is as locked as before.</summary>
    [Fact]
    public void People_open_shut_and_lock_their_own_doors() => Play((_, game) =>
    {
        House house = new(game) { Locked = true };
        Openable door = Hang(game, house.Locks.Of("door"));
        ActorId keeper = game.Put("keeper", new(.5f, 0, 1)), wolf = game.Put("wolf", new(-.5f, 0, 1));
        Assert.Equal("Locked. They open at eight.", Try(game, keeper));
        house.Lives.Add(keeper);
        Assert.Equal("Open, Unlock", game.Offers(keeper, "door"));
        Assert.Null(Try(game, keeper));
        game.Step(11);
        Assert.Null(Try(game, keeper, "shut"));
        game.Step(11);
        Assert.Equal("Locked. They open at eight.", Try(game, game.Player));
        Assert.Null(Try(game, keeper, "unlock"));
        Assert.Equal("It takes hands.", Try(game, wolf));
        Assert.Null(Try(game, game.Player));
        Assert.Equal(Opened.Opening, door.State);
        Assert.Equal(["keeper open door: Done", "keeper shut door: Done", "keeper unlock door: Done", "player open door: Done"], game.Told);
    });

    /// <summary>
    /// A house has one lock. What was tried at the front counts at the back, a picked lock is open at both, and in the morning
    /// they come and see.
    /// </summary>
    [Fact]
    public void One_lock_serves_every_door_of_a_house() => Play((_, game) =>
    {
        House house = new(game) { Locked = true, Morning = 8 };
        KeyLock its = house.Locks.Of("door");
        Hang(game, its);
        game.Add("back", new(3, 0, 1), Leaf, 0, Door(game), house.Locks.Of("door"));
        Assert.Same(its, game.Of("back").Get<KeyLock>());
        Assert.True(its.IsWorthTrying(game.Player, Picks, 12));
        game.Of("door").Get<KeyLock>().Failed(game.Player, Picks, 12);
        KeyLock back = game.Of("back").Get<KeyLock>();
        Assert.False(back.IsWorthTrying(game.Player, Picks, 12));
        Assert.True(back.IsWorthTrying(game.Player, Picks, 13));
        Assert.True(back.IsWorthTrying(game.Player, Knocks, 1));
        // Somebody else's clumsy hand is no reason for theirs not to try.
        Assert.True(back.IsWorthTrying(game.Put("keeper", new(3, 0, 2)), Picks, 5));
        back.Turn(locked: false);
        Assert.False(its.Locked);
        Assert.Null(WhyNot(game, game.Player));
        Assert.True(its.IsWorthTrying(game.Player, Picks, 12));
        house.Now = 8;
        Assert.Equal("Locked. They open at eight.", WhyNot(game, game.Player));
        // Only the thing it began with keeps it.
        back.Failed(game.Player, Picks, 3);
        Assert.Equal(["door"], game.Things.Read().Select(state => state.Id));
    });

    /// <summary>Dagger #11413: a lock can have a very large number for a name. It is tried, picked and saved like any other.</summary>
    [Fact]
    public void A_lock_with_a_very_large_number_for_a_name_can_be_picked() => Play((_, game) =>
    {
        const string id = "18446744073709551615";
        House house = new(game) { Locked = true };
        KeyLock its = house.Locks.Of(id);
        Assert.True(game.Add(id, default, Leaf, 0, Door(game), its));
        its.Failed(game.Player, Picks, 12.5);
        IReadOnlyList<ThingState> saved = game.Things.Read();
        its.Turn(locked: false);
        Assert.Null(WhyNot(game, game.Player, thing: id));
        game.Things.Restore(saved);
        Assert.Equal("Locked. They open at eight.", WhyNot(game, game.Player, thing: id));
        Assert.False(its.IsWorthTrying(game.Player, Picks, 12.5));
        Assert.True(its.IsWorthTrying(game.Player, Picks, 12.6));
    });

    /// <summary>A door into a house that is loaded separately is two things. Its lock can be asked and turned from either side while the other isn't here.</summary>
    [Fact]
    public void A_lock_is_kept_once_while_either_side_of_the_door_is_away() => Play((_, game) =>
    {
        House house = new(game) { Locked = true };
        void Front() => Hang(game, house.Locks.Of("door"));
        void Within() => game.Add("within", new(0, 0, 2), Leaf, 0, Door(game), house.Locks.Of("door"));
        Front();
        game.Of("door").Get<KeyLock>().Failed(game.Player, Picks, 12);
        game.Things.Leave("door");
        Within();
        KeyLock its = game.Of("within").Get<KeyLock>();
        Assert.True(its.Locked);
        Assert.False(its.IsWorthTrying(game.Player, Picks, 12));
        // They unlock it from the inside, and leave.
        its.Turn(locked: false);
        IReadOnlyList<ThingState> saved = game.Things.Read();
        Assert.Equal(["door"], saved.Select(state => state.Id));
        game.Things.Leave("within");
        Front();
        Assert.False(game.Of("door").Get<KeyLock>().Locked);
        Assert.Null(WhyNot(game, game.Player));

        // Another game goes on from that save, with the inside alone here.
        Play((_, later) =>
        {
            House same = new(later) { Locked = true };
            later.Things.Restore(saved);
            later.Add("within", new(0, 0, 2), Leaf, 0, Door(later), same.Locks.Of("door"));
            Assert.False(later.Of("within").Get<KeyLock>().Locked);
            // The street is forgotten, and the lock with it, on both sides.
            later.Things.Restore([]);
            Assert.True(later.Of("within").Get<KeyLock>().Locked);
        });

        // Broken to pieces, the front leaves the back its lock.
        game.Of("door").Get<KeyLock>().Turn(locked: false);
        game.Things.Remove("door");
        Within();
        Assert.False(game.Of("within").Get<KeyLock>().Locked);

        // The same from a save, in a scene where both sides stand already as they were at first.
        game.Of("within").Get<KeyLock>().Failed(game.Player, Picks, 7);
        IReadOnlyList<ThingState> broken = game.Things.Read();
        Play((_, later) =>
        {
            House same = new(later) { Locked = true };
            Hang(later, same.Locks.Of("door"));
            later.Add("within", new(0, 0, 2), Leaf, 0, Door(later), same.Locks.Of("door"));
            KeyLock left = later.Of("within").Get<KeyLock>();
            Assert.True(left.Locked);
            later.Things.Restore(broken);
            Assert.False(later.Things.TryGet("door", out Actor? _));
            Assert.False(later.Barriers.Stops(Reaching.Body, new(0, 1, 1), new(0, 1, -1)));
            Assert.Equal((false, false), (left.Locked, left.IsWorthTrying(later.Player, Picks, 7)));
            Assert.Equivalent(broken, later.Things.Read(), strict: true);
        });
    });

    /// <summary>One damaged entry of a save leaves out its thing, with a warning, whether that thing stands here already or not. The rest goes on.</summary>
    [Fact]
    public void A_door_with_a_damaged_save_is_left_out_and_the_rest_is_there() => Play((_, game) =>
    {
        Openable lid = new(game.Doorways, new(Opens, "Open"), new Use(Shuts, "Shut"));
        Hang(game);
        game.Add("chest", new(0, 0, 3), lid);
        game.Things.Restore([State("door", "ajar"), State("chest", "open")]);
        Assert.False(game.Things.TryGet("door", out Actor? _));
        Assert.Empty(game.Ways.All);
        Assert.Equal(Opened.Open, lid.State);
        Assert.Contains("'door' is left out", Assert.Single(game.Warned));
        // Nothing of it is lost by that.
        Assert.Equal("ajar", game.Things.Read().Single(state => state.Id == "door").Parts["opens"]);

        // A lock that can't be read is as it was at first for the other side, and that is said once.
        House house = new(game) { Locked = true };
        game.Add("within", new(0, 0, 2), Leaf, 0, Door(game), house.Locks.Of("door"));
        game.Warned.Clear();
        game.Things.Restore([State("door", "unlocked", "lock")]);
        Assert.True(game.Of("within").Get<KeyLock>().Locked);
        Assert.Equal("Locked. They open at eight.", WhyNot(game, game.Player, thing: "within"));
        Assert.Contains("The lock of 'door'", Assert.Single(game.Warned));

        static ThingState State(string id, string kept, string part = "opens") => new(id, Found: false, Gone: false, new Dictionary<string, string> { [part] = kept });
    });

    /// <summary>Wandering #11260, #11289: a tower's gate opens from inside only, by whatever means, and then for good.</summary>
    [Fact]
    public void A_gate_can_open_from_one_side_only_and_then_for_good() => Play((_, game) =>
    {
        // Turned halfway round, its inside is to the south.
        Openable gate = Door(game, once: true);
        game.Add("door", default, Leaf, MathF.PI, gate, new ClosesWay(game.Doorways), new OpensFrom(-Room, "It doesn't yield from out here."));
        ActorId inside = game.Put("keeper", Inside);
        Assert.Equal("It doesn't yield from out here.", Try(game, game.Player));
        Assert.Null(Try(game, inside));
        game.Step(11);
        Assert.Equal(Opened.ForGood, gate.State);
        Assert.Equal("", game.Offers(game.Player, "door") + game.Offers(inside, "door"));
        gate.Close();
        game.Step(11);
        Assert.Equal((Opened.ForGood, "open"), (gate.State, game.Of("door").Get<Openable>().Read()!.Split(' ')[0]));
        Assert.False(game.Barriers.Stops(Reaching.Body, new(0, 1, 1), new(0, 1, -1)));
    });

    /// <summary>Little by little or by chance, as the game says, and it is loud.</summary>
    [Fact]
    public void A_door_can_be_broken_in() => Play((_, game) =>
    {
        House house = new(game) { Locked = true };
        float blow = .4f;
        Breaks breaks = new(game.Things, new(Breaking, "Break it down") { Takes = .1f, Carries = 30, Minded = true }, _ => blow);
        Bar bar = new(Room, new(Bars, "Bar it"), new(Unbars, "Take off the bar"), "It is barred.");
        Openable door = Hang(game, house.Locks.Of("door"), bar, breaks);
        bar.Restore("up");
        Assert.Equal("Open, Break it down", game.Offers(game.Player, "door"));
        Strike();
        Assert.Equal("shut, barred, damaged", Shows(game));
        blow = 0;
        Strike();
        Assert.Equal("player break door: Failed, It holds.", game.Told[^1]);
        blow = .4f;
        Strike();
        Assert.Equal(Opened.Shut, door.State);
        Strike();
        // It has given way and swings, and from here on nothing shuts it.
        Assert.Equal((Opened.Opening, ""), (door.State, game.Offers(game.Player, "door")));
        int told = game.Told.Count;
        Assert.NotNull(Try(game, game.Player, "shut"));
        Assert.DoesNotContain(game.Told.Skip(told), one => one.EndsWith("Done"));
        game.Step(11);
        Assert.Equal((Opened.ForGood, "open for good, broken"), (door.State, Shows(game)));
        Assert.Equal("", game.Offers(game.Player, "door"));
        Assert.All(game.All.Where(used => used.How == UsedHow.Done), used => Assert.Equal((30, true), (used.Carries, used.Minded)));
        // The lock of the house is as it was, for its other doors.
        Assert.True(house.Locks.Of("door").Locked);

        void Strike()
        {
            Assert.Null(Try(game, game.Player, "break"));
            game.Step(3);
        }
    });

    [Fact]
    public void Nothing_may_be_left_of_what_was_broken() => Play((_, game) =>
    {
        Breaks breaks = new(game.Things, new(Breaking, "Break it down"), _ => 1, Leaves.Nothing);
        Hang(game, breaks);
        Assert.True(breaks.Hit(1));
        Assert.False(game.Things.TryGet("door", out Actor? _));
        Assert.False(game.Barriers.Stops(Reaching.Body, new(0, 1, 1), new(0, 1, -1)));
        Assert.Empty(game.Ways.All);
        Assert.True(Assert.Single(game.Things.Read()).Gone);
    });

    /// <summary>It stops, and goes on when they have moved. Wandering #11640: whoever stands in a doorway stays there.</summary>
    [Fact]
    public void A_door_never_shuts_on_anyone() => Play((_, game) =>
    {
        Openable door = Hang(game);
        ActorId keeper = game.Put("keeper", new(.3f, 0, .2f));
        door.Open();
        game.Step(11);
        Assert.Null(Try(game, game.Player, "shut"));
        game.Step(40);
        Assert.Equal((Opened.Shutting, true, 1), (door.State, door.Waits, door.Far));
        Assert.Equal("shutting, with somebody in the way", Shows(game));
        Assert.Equal(new(.3f, 0, .2f), game.Village.Roster.StandingOf(keeper).Feet);
        Assert.False(game.Barriers.Stops(Reaching.Body, new(0, 1, 1), new(0, 1, -1)));
        game.Walk(keeper, new(.3f, 0, .36f));
        game.Step(5);
        Assert.False(door.Waits);
        // Halfway they step back into it.
        game.Walk(keeper, new(0, 0, 0));
        game.Step(20);
        Assert.Equal((Opened.Shutting, true), (door.State, door.Waits));
        game.Walk(keeper, new(0, 0, -1));
        game.Step(11);
        Assert.Equal(Opened.Shut, door.State);
    });

    [Fact]
    public void A_bag_is_pushed_aside_and_a_heavy_body_holds_the_door_open() => Play((_, game) =>
    {
        Shape sack = new(new Extent(new(-.2f, 0, -.2f), new(.2f, .35f, .2f)));
        Openable door = Hang(game);
        door.Open();
        game.Step(11);
        game.Add("bag", new(.2f, 0, -.1f), sack, 0, new Loose());
        // What hangs there and isn't loose has nothing to do with it.
        game.Add("sign", new(0, 2, 0), sack, 0, new Lid());
        door.Close();
        game.Step(11);
        Assert.Equal(Opened.Shut, door.State);
        Assert.True(game.Things.TryGet("bag", out Usable bag));
        Assert.Equal((.2f, -.27f), (bag.Placed.At.X, MathF.Round(bag.Placed.At.Z, 3)));

        door.Open();
        game.Step(11);
        ActorId ogre = game.Put("keeper", new(0, 0, .3f), "ogre");
        game.Village.Harm.Hurt(ogre, Blow.Everything("a fall"));
        Assert.Equal("Something is in the way.", Try(game, game.Player, "shut"));
        Assert.Equal(Opened.Open, door.State);
        // A lever doesn't shut it either: it swings back.
        door.Close();
        game.Step(20);
        Assert.Equal(Opened.Open, door.State);
        // Someone light is pushed aside like a bag.
        game.Of(ogre).Give(new Loose());
        Assert.Null(Try(game, game.Player, "shut"));
        game.Step(11);
        Assert.Equal(Opened.Shut, door.State);
        Assert.True(game.Village.Roster.StandingOf(ogre).Feet.Z > .9f);
    });

    /// <summary>What closes a way and doesn't open: a seal that somebody has grown there. Dagger f6b0b2f7c, Wandering #10961, #11097.</summary>
    [Fact]
    public void A_seal_closes_its_doorway_once_nobody_is_in_it_and_opens_it_when_it_goes() => Play((_, game) =>
    {
        ActorId keeper = game.Put("keeper", default);
        Assert.True(game.Add("seal", default, Leaf, 0, new ClosesWay(game.Doorways)));
        game.Step(5);
        Assert.False(game.Barriers.Stops(Reaching.Look, new(0, 1, 1), new(0, 1, -1)));
        game.Walk(keeper, Inside);
        game.Step();
        Assert.All(Enum.GetValues<Reaching>(), what => Assert.True(game.Barriers.Stops(what, new(0, 1, 1), new(0, 1, -1))));
        Assert.Equal(Inside, game.Village.Roster.StandingOf(keeper).Feet);
        game.Things.Leave("seal");
        Assert.False(game.Barriers.Stops(Reaching.Look, new(0, 1, 1), new(0, 1, -1)));
    });

    /// <summary>Dagger #9917: a door in a wall that stands askew closes its own doorway, and not the ground or the wall beside it.</summary>
    [Theory]
    [InlineData(.25)]
    [InlineData(.5)]
    public void A_door_that_stands_askew_closes_its_own_doorway_alone(double cell) => Bed.Run([], bed =>
    {
        foreach (float turn in new[] { MathF.PI / 6, MathF.PI / 4, 2.2f })
        {
            bed.Lay(new Solid(new(-20, -1, -20), new(20, 0, 20)));
            bed.Stand(Quaternion.CreateFromAxisAngle(Vector3.UnitY, -turn), Wall);
            ClosedWays ways = new();
            Cottage game = new(new Barriers(bed.Engine.Spatial, bed.Session, new ShutDoors(ways)), ways);
            (float sin, float cos) = MathF.SinCos(turn);
            game.Walk(game.Player, Out(Before));
            WalkGrid grid = bed.Grid(1, new(-6, -2, -6), new(6, 4, 6), cell, new ShutDoors(ways));
            Vector3 there = Out(new(0, 0, 3)), beyond = Out(new(0, 0, -3));
            Assert.Equal(NavigationPathOutcome.Reached, Route(there, beyond));
            Openable door = Door(game);
            Assert.True(game.Add("door", default, Leaf, turn, door, new ClosesWay(game.Doorways)));
            grid.Update();
            Assert.NotEqual(NavigationPathOutcome.Reached, Route(there, beyond));
            for (float x = -.65f; x < .7f; x += .05f) Assert.True(game.Barriers.Stops(Reaching.Look, Out(new(x, 1, 1)), Out(new(x, 1, -1))), $"A look goes by at {x}, turned by {turn}.");
            // No box of it reaches further along the wall or out of it than a piece of the leaf does.
            Assert.All(ways.All, box => Assert.All(new[] { box.Min, box.Max, box.Min with { X = box.Max.X }, box.Min with { Z = box.Max.Z } }, corner =>
            {
                Vector3 at = Back(corner);
                Assert.True(MathF.Abs(at.X) < .85f && MathF.Abs(at.Z) < .2f, $"It reaches out to {at}, turned by {turn}.");
            }));
            // It hides itself from nobody, by hand or by eye.
            Assert.Null(WhyNot(game, game.Player));
            Assert.Equal("door", game.At(Out(new(.4f, 1.2f, 0))));
            door.Open();
            game.Step(11);
            grid.Update();
            Assert.Equal(NavigationPathOutcome.Reached, Route(there, beyond));

            // A quarter turn takes -Z to +X.
            Vector3 Out(Vector3 point) => new(point.X * cos - point.Z * sin, point.Y, point.X * sin + point.Z * cos);
            Vector3 Back(Vector3 point) => new(point.X * cos + point.Z * sin, point.Y, point.Z * cos - point.X * sin);
            NavigationPathOutcome Route(Vector3 from, Vector3 to) => bed.Engine.Spatial.EvaluateNavigationWaypoint(new NavigationStepRequest(bed.Session, from, to, .05f, 8192, 1)).Outcome;
        }
    });

    /// <summary>A save has a door as it stood, also one that was moving, and nothing of one that is as it was when its place began.</summary>
    [Fact]
    public void A_door_goes_on_from_a_save_as_it_stood() => Play((_, game) =>
    {
        Openable door = Hang(game);
        Assert.Empty(game.Things.Read());
        Check("shut", 0);
        door.Open();
        game.Step(3);
        Check("opening", 1);
        game.Step(8);
        Check("open", 1);
        door.Close();
        game.Step(3);
        Check("shutting", 1);
        game.Step(8);
        Assert.Empty(game.Things.Read());
        door.Open(forGood: true);
        game.Step(3);
        Check("opening for good", 1);
        game.Step(8);
        Check("open for good", 1);

        void Check(string state, int kept)
        {
            IReadOnlyList<ThingState> saved = game.Things.Read();
            Assert.Equal(kept, saved.Count);
            if (kept > 0) Assert.StartsWith(state, saved[0].Parts["opens"]);
            Play((_, later) =>
            {
                later.Things.Restore(saved);
                Openable same = Hang(later);
                Assert.Equal((door.State, door.Far, door.Read()), (same.State, same.Far, same.Read()));
                Assert.Equal(!door.Shut, !later.Barriers.Stops(Reaching.Body, new(0, 1, 1), new(0, 1, -1)));
                later.Step(11);
                Assert.True(same.State is not (Opened.Opening or Opened.Shutting));
                // A save that is taken up where the door hangs already changes it at once.
                Openable other = Door(later);
                later.Add("other", new(4, 0, 0), Leaf, 0, other, new ClosesWay(later.Doorways));
                later.Things.Restore([.. saved.Select(one => one with { Id = "other" })]);
                Assert.Equal((door.State, door.Far), (other.State, other.Far));
            });
        }
    });

    /// <summary>One that stands open when its place begins is saved once it is shut, and a lid is no way.</summary>
    [Fact]
    public void What_begins_open_is_kept_once_it_is_shut() => Play((_, game) =>
    {
        Openable lid = new(game.Doorways, new(Opens, "Open"), new Use(Shuts, "Shut")) { Begins = true };
        game.Add("chest", new(0, 0, .5f), lid);
        Assert.Equal((Opened.Open, 1), (lid.State, lid.Far));
        Assert.Empty(game.Things.Read());
        Assert.Empty(game.Ways.All);
        Assert.Null(Try(game, game.Player, "shut", "chest"));
        Assert.Equal(Opened.Shut, lid.State);
        IReadOnlyList<ThingState> saved = game.Things.Read();
        game.Things.Leave("chest");
        Openable again = new(game.Doorways, new(Opens, "Open"), new Use(Shuts, "Shut")) { Begins = true };
        game.Add("chest", new(0, 0, .5f), again);
        Assert.Equal(Opened.Shut, again.State);
        Assert.Equal("shut", Assert.Single(saved).Parts["opens"]);
    });

    /// <summary>The order in which it is given its parts makes no difference, also from a save.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_door_that_begins_open_lets_everything_through_at_once(bool closesFirst) => Play((_, game) =>
    {
        Openable door = Begin();
        Assert.Equal((Opened.Open, 1f, false), (door.State, door.Far, Stops()));
        Assert.Null(Try(game, game.Player, "shut"));
        game.Step(11);
        Assert.Equal((Opened.Shut, true), (door.State, Stops()));
        game.Things.Leave("door");
        door = Begin();
        Assert.Equal((Opened.Shut, true), (door.State, Stops()));

        Openable Begin()
        {
            Openable its = new(game.Doorways, new(Opens, "Open"), new Use(Shuts, "Shut")) { Takes = .5f, Begins = true, WhenOpen = Leaf.Swung(new(-.7f, 0, 0), right: false) };
            ClosesWay way = new(game.Doorways);
            Assert.True(game.Add("door", default, Leaf, 0, closesFirst ? [way, its] : [its, way]));
            return its;
        }

        bool Stops()
        {
            bool body = game.Barriers.Stops(Reaching.Body, new(0, 1, 1), new(0, 1, -1));
            Assert.Equal(body, game.Barriers.Stops(Reaching.Look, new(0, 1, 1), new(0, 1, -1)));
            return body;
        }
    });

    /// <summary>The world's origin moves, and every door with it.</summary>
    [Fact]
    public void A_shut_door_moves_with_the_origin() => Play((_, game) =>
    {
        Openable door = Hang(game);
        ulong revision = game.Ways.Revision;
        game.Things.MoveOrigin(new(100, 0, 0));
        Assert.NotEqual(revision, game.Ways.Revision);
        Assert.True(door.Shut);
        Assert.Equal(99.3f, Assert.Single(game.Ways.All).Min.X, .001f);
        Assert.True(game.Barriers.Stops(Reaching.Look, new(100, 1, 1), new(100, 1, -1)));
        Assert.False(game.Barriers.Stops(Reaching.Look, new(0, 1, 1), new(0, 1, -1)));
    });

    /// <summary>It is asked at every step while somebody points at it, with everything that holds it and whatever lies in its way.</summary>
    [Fact]
    public void Pointing_at_a_door_allocates_nothing() => Play((_, game) =>
    {
        House house = new(game) { Locked = true };
        Openable door = Hang(game, house.Locks.Of("door"), new Bar(Room, new(Bars, "Bar it"), new(Unbars, "Take off the bar"), "It is barred."), new Breaks(game.Things, new(Breaking, "Break it down"), _ => 0));
        house.Locks.Of("door").Failed(game.Player, Picks, 3);
        game.Add("bag", new(.4f, 0, 0), new Shape(new Extent(new(-.1f, 0, -.1f), new(.1f, .2f, .1f))), 0, new Loose(TooHeavy: true));
        ActorId keeper = game.Put("keeper", Inside);
        Assert.Equal("door", game.At(new(0, 1.4f, 0)));
        Assert.Equal(0, Each());
        door.Open();
        game.Step(11);
        game.Walk(keeper, Inside);
        Assert.Equal("door", game.At(new(-.7f, 1.4f, -.5f)));
        Assert.Equal("Something is in the way.", game.Pointing.Offered[0].WhyNot);
        Assert.Equal(0, Each());
        // And while it waits for somebody.
        game.Things.Remove("bag");
        game.Walk(keeper, default);
        door.Close();
        game.Step(2);
        Assert.True(door.Waits);
        Assert.Equal(0, Each());

        long Each()
        {
            for (int i = 0; i < 3; i++) Ask();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) Ask();
            return GC.GetAllocatedBytesForCurrentThread() - bytes;
        }

        void Ask()
        {
            game.Pointing.Look(game.Gaze);
            game.Step();
        }
    });

    /// <summary>What this game decides about a house's lock.</summary>
    private sealed class House : ILockRules
    {
        internal House(Cottage game) => Locks = new Locks(game.Things, () => Now, this) { Turns = (new(Locking, "Lock"), new(Unlocking, "Unlock")) };

        internal Locks Locks { get; }
        internal double Now { get; set; }
        internal bool Locked { get; set; }
        internal double Morning { get; init; } = double.PositiveInfinity;
        internal HashSet<ActorId> Lives { get; } = [];
        internal HashSet<ActorId> Welcome { get; } = [];

        public bool IsLocked(KeyLock its) => Locked;
        public bool HasKey(in Asking asking, KeyLock its) => Lives.Contains(asking.Who);
        public bool LetsIn(in Asking asking, KeyLock its) => Welcome.Contains(asking.Who);
        public double Until(KeyLock its, bool locked) => Morning;
        public string Says(in Asking asking, KeyLock its) => "Locked. They open at eight.";
    }
}
