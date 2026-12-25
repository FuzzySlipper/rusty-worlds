using System.Numerics;
using Crossroads.Parish;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Parish;

/// <summary>
/// Everything that takes the player somewhere without their walking there, with their own body and the dog's over the real Engine.
/// </summary>
public sealed class TripsTests
{
    private const float Seconds = 1f / 60;

    public static TheoryData<string, bool, bool> EveryWay()
    {
        TheoryData<string, bool, bool> ways = [];
        string[] all = ["recall", "journey", "faint", "reload", "unstick", .. ParishMap.Known.Select(one => $"visit {one.Name}")];
        foreach (string way in all)
            foreach (bool crouched in new[] { false, true })
                foreach (bool dog in new[] { false, true }) ways.Add(way, crouched, dog);
        return ways;
    }

    /// <summary>
    /// Every way in is safe: by a spell, a journey, a defeat, a saved game, a developer's command and getting unstuck, upright and
    /// crouched, alone and with company. The body is on the floor at its first step and stays where it was set down.
    /// </summary>
    [Theory]
    [MemberData(nameof(EveryWay))]
    public void However_you_get_there_you_stand_on_the_floor_and_in_nothing_solid(string way, bool crouched, bool dog) => Play((stage, scene) =>
    {
        if (!dog) scene().Roster.Send(scene().Dog, Whereabouts.At(new Spot(ParishMap.Heath, new(-5000, 0, 0))));
        Pass(stage, 30);
        if (crouched) Do(stage, "crouch");
        Pass(stage, 30);
        // A save is made and the ring is used where most can go wrong: in the ruin, by its low passage.
        if (way is "recall" or "reload")
        {
            Arrive(stage, "visit passage");
            if (way == "recall") Do(stage, "anchor");
            if (way == "recall") Arrive(stage, "visit cave");
        }
        if (way == "reload") stage.Reload();
        else Do(stage, way);
        Assert.Equal(way is not ("recall" or "journey"), scene().Loads);
        Assert.Equal(scene().Loads, stage.Notice.StartsWith("You are on your way.", StringComparison.Ordinal));
        Wait(stage);
        Safe(stage, scene(), crouched, dog);
        Assert.Equal(way switch { "recall" or "reload" => ParishMap.Ruin, "journey" or "faint" => ParishMap.Chapel, "unstick" => ParishMap.Hamlet, "visit passage" => ParishMap.Ruin, _ => way["visit ".Length..] },
            scene().Atlas.Ask(ParishMap.Called, scene().Roster.Where(scene().Player)!.Value));
    });

    /// <summary>Nobody gets through the passage upright. Someone who crouches is put in it, and anybody else at the nearer end of it.</summary>
    [Fact]
    public void In_a_low_passage_you_arrive_only_crouched_and_you_cannot_stand_up_there() => Play((stage, scene) =>
    {
        Pass(stage, 30);
        Arrive(stage, "visit passage");
        Assert.InRange(Local().X, 16.2f, 17.5f);
        Safe(stage, scene(), crouched: false, dog: true);
        Do(stage, "crouch");
        Pass(stage, 5);
        Arrive(stage, "visit passage");
        Assert.InRange(Vector3.Distance(new(13.1f, 0, 4.05f), Local()), 0, .02f);
        Assert.Equal("There is no room to stand up here.", stage.Ask(new("crouch"))?.Why);
        Spot kept = scene().Roster.Where(scene().Player)!.Value;
        stage.Reload();
        Wait(stage);
        Assert.Equal((kept, true), (scene().Roster.Where(scene().Player)!.Value, stage.Player.Crouched));
        Safe(stage, scene(), crouched: true, dog: true);

        Vector3 Local() => scene().Roster.Where(scene().Player)!.Value.Feet - ParishMap.Under.Zero.Feet;
    });

    /// <summary>
    /// They arrive as they were when room was looked for. To crouch or stand up that was asked for in the moment before lapses, as a
    /// jump does, for only the ground they left had room for it. While the way there is loading nobody can ask.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Whatever_you_asked_your_body_for_last_you_arrive_as_you_were(bool crouched) => Play((stage, scene) =>
    {
        Pass(stage, 30);
        Do(stage, "crouch");
        Pass(stage, 5);
        Arrive(stage, "visit passage");
        Do(stage, "anchor");
        Arrive(stage, "visit cave");
        if (!crouched) Do(stage, "crouch");
        Pass(stage, 5);
        scene().LoadsIn = 20;
        Do(stage, "visit passage");
        Pass(stage, 5);
        foreach (string way in new[] { "crouch", "jump", "hold forward 1" }) Assert.Equal("You are on your way.", stage.Ask(Asked.Read(way)!.Value)?.Why);
        Wait(stage);
        Safe(stage, scene(), crouched, dog: true);

        // The ring leaves them free until it takes them, so they can ask in the very update in which they arrive.
        Arrive(stage, "visit cave");
        Do(stage, "recall");
        bool was = crouched;
        for (int i = 0; scene().Trips.Crossings.UnderWay is not null; i++)
        {
            Assert.True(i < 1000, "They never arrive.");
            was = stage.Player.Crouched;
            Do(stage, "crouch");
            stage.Step(default(FpsInputFrame), Seconds);
        }
        Assert.Equal("You were taken somewhere else before that was done.", ((ITypedGame)stage).Outcome);
        Safe(stage, scene(), was, dog: true);
    });

    /// <summary>Wandering d1d65a39: whoever is stuck is set down beside what they are stuck in, and not in the middle of the world.</summary>
    [Theory]
    [InlineData(-30, 0, 6, "a gorse bush")]
    [InlineData(-38.5f, 0, 20, "a wall a metre thick, which is hollow to the Engine")]
    [InlineData(4, -.9f, 20, "the ground")]
    public void Getting_unstuck_puts_you_beside_what_you_were_stuck_in(float x, float y, float z, string what) => Play((stage, scene) =>
    {
        Pass(stage, 30);
        // The Engine won't step a body that is this deep in something, so nothing steps before they ask.
        Vector3 stuck = scene().Roster.InScene(ParishMap.Heath, new(x, y, z));
        stage.Player.Place(stuck, 0);
        scene().Roster.Walk(scene().Player, stuck, 0);
        Assert.Equal(Presence.Awake, scene().Roster.PresenceOf(scene().Player));
        Arrive(stage, "unstick");
        Vector3 at = scene().Atlas.In(ParishMap.Heath, scene().Roster.Where(scene().Player)!.Value).Feet;
        Assert.True(Vector3.Distance(at, new(x, 0, z)) < 2, $"Out of {what} to {at}");
        // The dog wasn't brought here with them, and isn't: whoever is moved a step has company that can walk it.
        Safe(stage, scene(), crouched: false, dog: null);
    });

    /// <summary>
    /// The far part of the heath is made ready while you walk about, with the wood of the near one still under your feet, and by the
    /// time you arrive the near one is gone. Another trip instead of it means that nobody hears of the first again.
    /// </summary>
    [Fact]
    public void A_far_part_is_made_ready_while_you_play_on_and_another_trip_takes_its_place() => Play((stage, scene) =>
    {
        scene().LoadsIn = 120;
        Pass(stage, 30);
        Do(stage, "journey");
        Do(stage, "hold forward 1");
        Vector3 from = OnHeath();
        Pass(stage, 90);
        Assert.InRange(Vector3.Distance(from, OnHeath()), 3, 5);
        Assert.Equal(ParishTrips.Journey, scene().Trips.Crossings.UnderWay!.Why);
        Do(stage, "recall");
        Assert.Equal((ParishTrips.Recall, null), (scene().Trips.Crossings.UnderWay!.Why, scene().Trips.Owed));
        Wait(stage);
        Assert.InRange(Vector3.Distance(ParishMap.PlayerStart, OnHeath()), 0, .02f);
        Assert.Equal((2, 4), (scene().Trips.Ended, scene().Trips.Charges));
        Pass(stage, 300);
        Assert.Equal(ParishMap.Hamlet, scene().Roster.Where(scene().Player)!.Value.Place);

        Arrive(stage, "journey");
        Assert.Equal(Ground.Elsewhere, scene().GroundAt(new Spot(ParishMap.Heath, ParishMap.PlayerStart)));
        Safe(stage, scene(), crouched: false, dog: true);
        // The chapel is walked out of, on its own ground, and the dog comes along.
        Do(stage, "go west 8");
        Pass(stage, 240);
        Assert.StartsWith("heath ", scene().Roster.Where(scene().Player)!.Value.Place);
        Assert.InRange(Vector3.Distance(scene().Roster.StandingOf(scene().Dog).Feet, stage.Player.Feet), 0, 2.5f);

        Vector3 OnHeath() => scene().Atlas.In(ParishMap.Heath, scene().Roster.Where(scene().Player)!.Value).Feet;
    });

    /// <summary>Whatever goes wrong you are where you were with the dog beside you, and what depended on having gone isn't done.</summary>
    [Fact]
    public void A_trip_that_fails_leaves_you_where_you_were_and_costs_nothing() => Play((stage, scene) =>
    {
        Pass(stage, 30);
        Arrive(stage, "visit chapel");
        Do(stage, "anchor");
        Arrive(stage, "visit hamlet");
        Pass(stage, 60);
        (Spot, Spot) stood = Stood();
        scene().Trips.Damaged = part => part == ParishMap.Far ? "The bridge is down." : null;
        Do(stage, "recall");
        Pass(stage, 60);
        Assert.Equal((stood, 5, "You stay where you are. The bridge is down."), (Stood(), scene().Trips.Charges, Last()));
        scene().Trips.Damaged = _ => null;

        // The road is open, but by the time it is you have gone in under a roof.
        scene().LoadsIn = 60;
        Do(stage, "journey");
        stage.Player.Place(scene().Roster.InScene(ParishMap.Heath, new(11.1f, 0, 21)), 0);
        Pass(stage, 90);
        Assert.Equal((ParishMap.Cottage, null, "You stay where you are. You can't set out on a journey from under a roof."), (scene().Roster.Where(scene().Player)!.Value.Place, scene().Trips.Owed, Last()));
        Assert.Equal("You can't set out on a journey from under a roof.", stage.Ask(new("journey"))?.Why);
        Do(stage, "recall");
        Wait(stage);
        Assert.Equal((ParishMap.Chapel, 4), (scene().Roster.Where(scene().Player)!.Value.Place, scene().Trips.Charges));

        (Spot, Spot) Stood() => (scene().Roster.Where(scene().Player)!.Value, scene().Roster.Where(scene().Dog)!.Value);
        string Last()
        {
            List<Happening> told = [];
            scene().HappenedSince(0, told);
            return scene().Say(told[^1]);
        }
    });

    /// <summary>
    /// A trip isn't saved. Whoever fainted, or is on a journey, is taken there from a save that was made on the way, because the parish
    /// wrote down that they have to be. The ring is only a wish, and a save made meanwhile forgets it and keeps the charge.
    /// </summary>
    [Theory]
    [InlineData("faint", ParishMap.Chapel, 5)]
    [InlineData("journey", ParishMap.Chapel, 5)]
    [InlineData("recall", ParishMap.Ruin, 5)]
    public void A_save_made_on_the_way_still_gets_you_there_if_you_have_to_be_taken(string way, string ends, int charges) => Play((stage, scene) =>
    {
        Pass(stage, 30);
        // The ring brings you to where you began, and that has to be loaded for it only from the ruin.
        if (way == "recall") Arrive(stage, "visit ruin");
        Do(stage, way);
        Pass(stage, 10);
        Spot at = scene().Roster.Where(scene().Player)!.Value;
        stage.Reload();
        Assert.Equal(way == "recall", ((ITypedGame)stage).Outcome!.Contains("lost: the ring"));
        Assert.Equal((Presence.Away, true, at), (scene().Roster.PresenceOf(scene().Player), scene().Loads, scene().Roster.Where(scene().Player)!.Value));
        Pass(stage, 200);
        Assert.Equal((ends, null, charges), (scene().Roster.Where(scene().Player)!.Value.Place, scene().Trips.Owed, scene().Trips.Charges));
        Assert.Equal(way == "journey" ? 2 : 1, scene().Trips.Ended);
        Safe(stage, scene(), crouched: false, dog: true);
    });

    /// <summary>
    /// Whoever faints on a journey doesn't make it any more. The faint is what the save knows of, though the journey was told only
    /// afterwards that another trip took its place.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_faint_calls_off_a_journey(bool saved) => Play((stage, scene) =>
    {
        Pass(stage, 30);
        // From the street, since nobody sets out from under a roof.
        Do(stage, "journey hamlet");
        Pass(stage, 10);
        Assert.Equal(new Owed(ParishTrips.Journey, ParishMap.Hamlet), scene().Trips.Owed);
        Do(stage, "faint");
        Assert.Equal((new Owed(ParishTrips.Faint, ParishMap.Chapel), ParishTrips.Faint), (scene().Trips.Owed, scene().Trips.Crossings.UnderWay!.Why));
        if (saved) stage.Reload();
        Pass(stage, 300);
        Assert.Equal((ParishMap.Chapel, null), (scene().Roster.Where(scene().Player)!.Value.Place, scene().Trips.Owed));
        Safe(stage, scene(), crouched: false, dog: true);
    });

    /// <summary>
    /// Typed, a trip is one line, and its answer is of where they are then. On the way there is no ground to walk on, and what is
    /// typed says so.
    /// </summary>
    [Fact]
    public void A_typed_trip_answers_from_where_you_are_then() => Play((stage, scene) =>
    {
        stage.Play.Waits = true;
        stage.Typist = new Typist(stage);
        Assert.Contains(Type("look").Now.Sees, one => one.Name == "pump");
        Answer there = Type("visit chapel");
        Assert.Contains(there.Now.Sees, one => one.Name == "altar");
        Assert.DoesNotContain(there.Now.Sees, one => one.Name == "pump");
        Map map = Type("map").Map!;
        Assert.Contains("altar", map.Names.Values);
        Assert.DoesNotContain("pump", map.Names.Values);
        Assert.InRange(map.Rows.Count, 5, 40);

        // The ring works while they walk, and takes them off in the middle of it.
        Do(stage, "recall");
        Assert.Equal("You were taken somewhere else before that was done.", Type("hold back 3").Came);
        Assert.Equal(ParishMap.Hamlet, scene().Roster.Where(scene().Player)!.Value.Place);
        Assert.Contains(Type("look").Now.Sees, one => one.Name == "pump");

        Type("turn 180");
        Answer again = Type("reload");
        Assert.Equal(Presence.Awake, scene().Roster.PresenceOf(scene().Player));
        Assert.Contains(again.Now.Sees, one => one.Name == "pump");
        Assert.Contains("pump", Type("map").Map!.Names.Values);
        stage.Reload();
        Assert.Equal("The ground here is still loading.", stage.Ask(new("go", "north"))?.Why);
        Wait(stage);
        Assert.Null(stage.Ask(new("go", "north", 1)));

        Answer Type(string line) => stage.Typist!.Do(line, () => stage.Step(default(FpsInputFrame), Seconds));
    });

    /// <summary>While a place can't be loaded nobody falls and no time passes, and it is tried again until it can be.</summary>
    [Fact]
    public void Without_ground_the_world_is_held_until_there_is_some() => Play((stage, scene) =>
    {
        Pass(stage, 30);
        stage.Reload();
        bool broken = true;
        scene().Trips.Damaged = _ => broken ? "The disk is slow." : null;
        double played = stage.Played;
        Pass(stage, 300);
        Assert.Equal((played, "the way there", Presence.Away), (stage.Played, stage.Play.HeldBy, scene().Roster.PresenceOf(scene().Player)));
        Assert.InRange(scene().Trips.Ended, 3, 6);
        List<Happening> told = [];
        scene().HappenedSince(0, told);
        Assert.Single(told, one => one.Why == "The disk is slow.");
        broken = false;
        Pass(stage, 120);
        Safe(stage, scene(), crouched: false, dog: true);
    });

    internal static void Safe(Stage stage, ParishScene scene, bool crouched, bool? dog)
    {
        PlayerBody player = stage.Player;
        Vector3 set = player.Feet;
        Assert.Equal((Presence.Awake, crouched, false), (scene.Roster.PresenceOf(scene.Player), player.Crouched, player.InTheAir));
        Assert.InRange(Vector3.Distance(set, scene.Roster.StandingOf(scene.Player).Feet), 0, .03f);
        Assert.Equal(player.Size, scene.Roster.StandingOf(scene.Player).Body);
        Assert.True(scene.Ground.Fits(player.Size, set), $"In something solid at {scene.Roster.Where(scene.Player)}");
        Assert.InRange(set.Y - scene.Ground.FloorUnder(set, .3f, .3f)!.Value, -.001f, .03f);
        string place = scene.Roster.Where(scene.Player)!.Value.Place;
        Vector3 origin = scene.SceneOffset(place);
        for (int i = 0; i < 30; i++)
        {
            Assert.True(stage.Step(default, Seconds));
            Assert.True(player.Grounded, $"Not on the floor at step {i}");
            Assert.InRange(Vector3.Distance(set, player.Feet), 0, .03f);
        }
        Assert.Equal(origin, scene.SceneOffset(place));
        if (dog is null) return;
        Assert.Equal(dog.Value ? Presence.Awake : Presence.Away, scene.Roster.PresenceOf(scene.Dog));
        if (!dog.Value) return;
        Standing beside = scene.Roster.StandingOf(scene.Dog);
        Assert.InRange(Vector3.Distance(beside.Feet, player.Feet), beside.Body.Radius + player.Size.Radius, 4.5f);
        Assert.True(scene.Ground.Fits(beside.Body, beside.Feet), $"The dog is in something solid at {scene.Roster.Where(scene.Dog)}");
        Assert.InRange(beside.Feet.Y - scene.Ground.FloorUnder(beside.Feet, .3f, .3f)!.Value, -.001f, .06f);
        Assert.Equal(scene.Roster.Where(scene.Player)!.Value.Place, scene.Roster.Where(scene.Dog)!.Value.Place);
    }

    /// <summary>So many updates, whether or not the world goes on in them.</summary>
    internal static void Pass(Stage stage, int updates)
    {
        for (int i = 0; i < updates; i++) stage.Step(default(FpsInputFrame), Seconds);
    }

    /// <summary>Until nobody is on their way any more, and not a step longer.</summary>
    internal static void Wait(Stage stage)
    {
        for (int i = 0; ((ParishScene)stage.Scene) is { } scene && (scene.Loads || scene.Trips.Crossings.UnderWay is not null); i++)
        {
            Assert.True(i < 1000, "They never arrive.");
            stage.Step(default(FpsInputFrame), Seconds);
        }
    }

    internal static void Do(Stage stage, string line) => Assert.True(stage.Ask(Asked.Read(line)!.Value) is null, $"{line}: {stage.Refused?.Why}");

    internal static void Arrive(Stage stage, string line)
    {
        Do(stage, line);
        Wait(stage);
    }

    internal static void Play(Action<Stage, Func<ParishScene>> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "parish");
            play(stage, () => (ParishScene)stage.Scene);
        });
    }
}
