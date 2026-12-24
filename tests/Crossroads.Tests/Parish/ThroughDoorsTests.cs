using System.Numerics;
using Crossroads.Parish;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Parish;

/// <summary>The two doors that lead somewhere, over the real Engine, and who and what is about when the player goes through one.</summary>
public sealed class ThroughDoorsTests
{
    private const float Seconds = 1f / 60;

    public static TheoryData<string, bool, bool> EveryDoor()
    {
        TheoryData<string, bool, bool> ways = [];
        foreach (DoorSide side in new[] { ParishMap.RuinDoor, ParishMap.WayOut, ParishMap.CellarDoor, ParishMap.Ladder })
            foreach (bool crouched in new[] { false, true })
                foreach (bool dog in new[] { false, true }) ways.Add(side.Name, crouched, dog);
        return ways;
    }

    /// <summary>
    /// Every door in every way, over the shoulder too: you come out in front of its other side with your back to it, on the floor and
    /// in nothing solid, and the dog with you. The door is at hand again without a step.
    /// </summary>
    [Theory]
    [MemberData(nameof(EveryDoor))]
    public void You_come_out_with_your_back_to_the_door_on_the_floor_and_in_nothing_solid(string door, bool crouched, bool dog) => Play((stage, scene) =>
    {
        (DoorSide side, DoorSide other) = Sides(door);
        if (!dog) scene().Roster.Send(scene().Dog, Whereabouts.At(new Spot(ParishMap.Heath, new(-5000, 0, 0))));
        Pass(stage, 30);
        if (crouched) Do(stage, "crouch");
        Pass(stage, 5);
        if (side.At.Place is ParishMap.Ruin or ParishMap.Cellar) Through(stage, scene(), other, side);
        Before(stage, scene(), side, 1.2f);
        // They are looking somewhere else by the time they are through.
        Do(stage, side.Does);
        stage.Player.LookBy(70, 20);
        Wait(stage);
        TripsTests.Safe(stage, scene(), crouched, dog);

        Spot at = scene().Roster.Where(scene().Player)!.Value;
        Vector3 foot = scene().Roster.InScene(other.At.Place, other.At.Feet), way = (stage.Player.Feet - foot) with { Y = 0 };
        Assert.InRange(way.Length(), .5f, .7f);
        Assert.InRange(Vector3.Dot(Vector3.Normalize(way), Facing.Forward(stage.Player.YawDegrees * MathF.PI / 180)), .999f, 1.001f);
        Assert.Equal(scene().Atlas.At(other.At).Name, at.Place);
        Do(stage, "turn 180");
        Assert.Null(stage.Hands!.Words.WouldRefuse(other.Name, other.Does));
    });

    /// <summary>
    /// Bolted from within, the door lets nobody in, and says so before they try, also after a saved game. Whoever is inside takes the
    /// bolt off by going out.
    /// </summary>
    [Fact]
    public void A_bolted_door_says_no_and_leaves_you_where_you_were() => Play((stage, scene) =>
    {
        Pass(stage, 30);
        Through(stage, scene(), ParishMap.RuinDoor, ParishMap.WayOut);
        Do(stage, "turn 180");
        Do(stage, "bolt way-out");
        // By the ring they are out again, and the bolt is still on.
        Arrive(stage, "recall");
        foreach (bool loaded in new[] { false, true })
        {
            if (loaded) stage.Reload();
            Wait(stage);
            Before(stage, scene(), ParishMap.RuinDoor, 1.2f);
            Spot was = scene().Roster.Where(scene().Player)!.Value;
            int ended = scene().Trips.Ended;
            Assert.Equal("It is bolted from within.", stage.Hands!.Words.WouldRefuse("ruin-door")?.Why);
            Assert.Equal("It is bolted from within.", stage.Ask(new("go-in", "ruin-door"))?.Why);
            Pass(stage, 60);
            Assert.Equal((was.Place, ended, false), (scene().Roster.Where(scene().Player)!.Value.Place, scene().Trips.Ended, scene().Loads));
            Assert.InRange(Vector3.Distance(was.Feet, scene().Roster.Where(scene().Player)!.Value.Feet), 0, .01f);
        }
        Arrive(stage, "visit ruin");
        Through(stage, scene(), ParishMap.WayOut, ParishMap.RuinDoor);
        Do(stage, "turn 180");
        Assert.Null(stage.Hands!.Words.WouldRefuse("ruin-door"));
    });

    /// <summary>
    /// The wolf is after them. Two metres behind it comes in a moment later, and goes on after them there. Eight metres behind it
    /// stays on the heath, and so it does when they bolt the door in time.
    /// </summary>
    [Theory]
    [InlineData(2, false, true)]
    [InlineData(8, false, false)]
    [InlineData(4, true, false)]
    public void A_wolf_at_your_heels_comes_in_after_you_and_one_far_off_does_not(float behind, bool bolts, bool comes) => Play((stage, scene) =>
    {
        Pass(stage, 30);
        Before(stage, scene(), ParishMap.RuinDoor, .7f);
        Chase(stage, scene(), scene().Wolf, new(-37.3f + behind, 0, 13));
        Do(stage, "go-in ruin-door");
        Wait(stage);
        Assert.Equal(Presence.Awake, scene().Roster.PresenceOf(scene().Wolf));
        Assert.StartsWith("heath", scene().Roster.Where(scene().Wolf)!.Value.Place);
        // On the other side of the wall it isn't to be seen.
        Assert.DoesNotContain(Seen(scene()), one => one.Name == "wolf");
        if (bolts)
        {
            Do(stage, "turn 180");
            Do(stage, "bolt way-out");
        }
        Pass(stage, 120);
        Assert.Equal(comes, scene().Roster.Where(scene().Wolf)!.Value.Place == ParishMap.Ruin);
        List<Happening> told = [];
        scene().HappenedSince(0, told);
        Assert.Equal(comes ? ["The wolf comes in after you."] : [], told.Where(one => one.What == "follow").Select(scene().Say));
        if (!comes)
        {
            // It goes home again after that.
            Pass(stage, 600);
            Assert.InRange(Vector3.Distance(ParishFolk.Living[0].At.Feet, OnHeath(scene(), scene().Wolf)), 0, .5f);
            return;
        }
        Standing wolf = scene().Roster.StandingOf(scene().Wolf);
        Assert.True(scene().Ground.Fits(wolf.Body, wolf.Feet));
        Assert.True(scene().IsAfterYou(scene().Wolf));
        Do(stage, "hold forward 1.5");
        Pass(stage, 120);
        Assert.InRange(Vector3.Distance(scene().Roster.StandingOf(scene().Wolf).Feet, stage.Player.Feet), .5f, 2);
        // And out again with them.
        Before(stage, scene(), ParishMap.WayOut, .7f);
        Pass(stage, 60);
        Do(stage, "go-out way-out");
        Wait(stage);
        Pass(stage, 120);
        Assert.InRange(Vector3.Distance(scene().Roster.StandingOf(scene().Wolf).Feet, stage.Player.Feet), .5f, 3);
    });

    /// <summary>
    /// Only the foot of the ladder is high enough for the guard. As long as the player stands there he can't come down: he does once
    /// they step aside, and goes back to his post if they don't.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_guard_who_cannot_fit_comes_later_or_not_at_all(bool aside) => Play((stage, scene) =>
    {
        Pass(stage, 30);
        Before(stage, scene(), ParishMap.CellarDoor, .8f);
        Chase(stage, scene(), scene().Guard, new(11.8f, 0, 23.2f));
        Do(stage, "go-down cellar-door");
        Wait(stage);
        Pass(stage, 150);
        Assert.NotEqual(ParishMap.Cellar, scene().Roster.Where(scene().Guard)!.Value.Place);
        Assert.True(scene().IsAfterYou(scene().Guard));
        if (aside) Do(stage, "hold forward 0.6");
        Pass(stage, 90);
        Assert.Equal(aside, scene().Roster.Where(scene().Guard)!.Value.Place == ParishMap.Cellar);
        if (aside)
        {
            Standing guard = scene().Roster.StandingOf(scene().Guard);
            // He is too tall for the rest of the cellar, and stays where he can stand up.
            Assert.True(scene().IsAfterYou(scene().Guard));
            Assert.True(scene().Ground.Fits(guard.Body, guard.Feet));
            Assert.InRange(Vector3.Distance(guard.Feet, scene().Roster.InScene(ParishMap.Ladder.At.Place, ParishMap.Ladder.At.Feet)), 0, 1.2f);
            return;
        }
        Pass(stage, 420);
        Assert.False(scene().IsAfterYou(scene().Guard));
        Assert.InRange(Vector3.Distance(ParishFolk.Living[1].At.Feet, OnHeath(scene(), scene().Guard)), 0, .5f);
    });

    /// <summary>
    /// The arrow is on its way to the straw when the player goes through the door, and the scene's origin moves four hundred metres
    /// with them in that step. It hits at the same moment as if they had stayed.
    /// </summary>
    [Fact]
    public void An_arrow_in_the_air_hits_its_mark_though_you_went_through_a_door_meanwhile() => Play((stage, scene) =>
    {
        Pass(stage, 30);
        double[] took = new double[2];
        foreach (bool goes in new[] { false, true })
        {
            Before(stage, scene(), ParishMap.RuinDoor, .8f);
            stage.Player.LookAt(scene().Roster.InScene(ParishMap.Heath, ParishMap.Butt + new Vector3(0, .9f, 0)));
            Do(stage, "shoot");
            double began = stage.Played;
            while (scene().Arrows.Length == 0) Pass(stage, 1);
            // Until they have lowered the bow, their hands aren't free for a door.
            Pass(stage, 20);
            Vector3 before = scene().SceneOffset(ParishMap.Heath), there = scene().Arrows[0].At;
            if (goes)
            {
                stage.Player.LookBy(180, 0);
                Do(stage, "go-in ruin-door");
                Wait(stage);
                Assert.Equal(ParishMap.Ruin, scene().Roster.Where(scene().Player)!.Value.Place);
                Assert.InRange(Vector3.Distance(before, scene().SceneOffset(ParishMap.Heath)), 380, 420);
                // The world was held on the way, so it has flown no further than one step.
                Assert.InRange(Vector3.Distance(there, scene().Arrows[0].At), 0, ParishBow.Bow.Speed * Seconds * 1.01f);
            }
            for (int i = 0; scene().Arrows.Length > 0; i++)
            {
                Assert.True(i < 180, "It never lands.");
                Pass(stage, 1);
            }
            took[goes ? 1 : 0] = stage.Played - began;
        }
        Assert.Equal(took[0], took[1], 1e-6);
        List<Happening> told = [];
        scene().HappenedSince(0, told);
        Assert.Equal(["hit", "hit"], told.Where(one => one.What == "hit").Select(one => one.What));
    });

    /// <summary>
    /// In the ruin the player knows only what is there, also after a saved game, and "go pump" gets them no answer about the pump on
    /// the heath. Back outside they know it again, right where it is, though the scene's origin has moved with them both times.
    /// </summary>
    [Fact]
    public void You_know_of_what_is_on_your_own_ground_and_of_the_rest_once_you_are_back() => Play((stage, scene) =>
    {
        Pass(stage, 30);
        Look();
        string[] outside = Known();
        Assert.Contains("pump", outside);
        Through(stage, scene(), ParishMap.RuinDoor, ParishMap.WayOut);
        Look();
        Assert.Contains("way-out", Known());
        Assert.Empty(Known().Intersect(outside).Except(["dog"]));
        Assert.Equal(RefusalKind.NothingByThatName, stage.Ask(new("go", "pump"))?.Kind);
        stage.Reload();
        Wait(stage);
        Look();
        Assert.Empty(Known().Intersect(outside).Except(["dog"]));
        Through(stage, scene(), ParishMap.WayOut, ParishMap.RuinDoor);
        Look();
        Assert.Empty(outside.Except(Known()));
        Assert.True(stage.Sight.Knows("pump", out Sighting pump));
        Assert.InRange(Vector3.Distance(scene().Roster.InScene(ParishMap.Heath, ParishMap.Pump), pump.Thing.Feet), 0, .001f);

        void Look() => stage.Sight.Look(stage.Player.Gaze, stage.Played);
        string[] Known() => [.. stage.Sight.Known.Select(one => one.Thing.Name)];
    });

    private static (DoorSide Side, DoorSide Other) Sides(string door) => door switch
    {
        "ruin-door" => (ParishMap.RuinDoor, ParishMap.WayOut),
        "way-out" => (ParishMap.WayOut, ParishMap.RuinDoor),
        "cellar-door" => (ParishMap.CellarDoor, ParishMap.Ladder),
        _ => (ParishMap.Ladder, ParishMap.CellarDoor),
    };

    private static void Through(Stage stage, ParishScene scene, DoorSide side, DoorSide other)
    {
        Before(stage, scene, side, 1);
        Arrive(stage, $"{side.Does} {side.Name}");
        Assert.Equal(scene.Atlas.At(other.At).Name, scene.Roster.Where(scene.Player)!.Value.Place);
    }

    /// <summary>Puts the player this far before a door on the ground they are on, looking at it, and the dog beside them.</summary>
    private static void Before(Stage stage, ParishScene scene, DoorSide side, float far)
    {
        Vector3 out_ = Facing.Forward(side.At.Yaw), foot = scene.Roster.InScene(side.At.Place, side.At.Feet);
        stage.Player.Place(foot + out_ * far, side.At.Yaw * 180 / MathF.PI + 180, onFloor: true);
        Pass(stage, 2);
        if (scene.Roster.PresenceOf(scene.Dog) == Presence.Awake) scene.Roster.Walk(scene.Dog, stage.Player.Feet + out_ * .9f, 0);
        Pass(stage, 2);
        stage.Player.LookAt(scene.Roster.InScene(side.At.Place, side.At.Feet) + new Vector3(0, 1, 0));
        stage.Sight.Look(stage.Player.Gaze, stage.Played);
        Assert.True(stage.Sight.Knows(side.Name, out _), $"They don't see the {side.Name}.");
    }

    /// <summary>Has somebody come after the player, and stand here on the heath at this moment.</summary>
    private static void Chase(Stage stage, ParishScene scene, ActorId who, Vector3 heath)
    {
        scene.Roster.Walk(who, stage.Player.Feet + (scene.Roster.InScene(ParishMap.Heath, heath) - stage.Player.Feet) * .5f, 0);
        Pass(stage, 1);
        Assert.True(scene.IsAfterYou(who));
        scene.Roster.Walk(who, scene.Roster.InScene(ParishMap.Heath, heath), 0);
    }

    private static Vector3 OnHeath(ParishScene scene, ActorId who) => scene.Atlas.In(ParishMap.Heath, scene.Roster.Where(who)!.Value).Feet;

    private static List<Thing> Seen(ParishScene scene)
    {
        List<Thing> things = [];
        scene.About(things);
        return things;
    }

    private static void Pass(Stage stage, int updates) => TripsTests.Pass(stage, updates);
    private static void Wait(Stage stage) => TripsTests.Wait(stage);
    private static void Do(Stage stage, string line) => TripsTests.Do(stage, line);
    private static void Arrive(Stage stage, string line) => TripsTests.Arrive(stage, line);
    private static void Play(Action<Stage, Func<ParishScene>> play) => TripsTests.Play(play);
}
