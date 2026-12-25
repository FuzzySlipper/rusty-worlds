using System.Numerics;
using Crossroads.Parish;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Parish;

/// <summary>The parish over the real Engine, with the player's own body walking it.</summary>
public sealed class ParishTests
{
    private const float Seconds = 1f / 60;

    /// <summary>
    /// Wandering #10889: a cave is walked down into and out of again, with no wait. At every step of it the player and the dog
    /// are in the innermost place around them, neither of them jumps, and the light goes little by little. The scene's origin
    /// comes after them on the way, in the cave too, and changes none of that.
    /// </summary>
    [Fact]
    public void You_walk_down_under_the_street_and_up_again_and_the_dog_with_you() => Play((stage, scene) =>
    {
        float last = 0;
        int deepest = 0;
        HashSet<Vector3> origins = [];
        Go("cave-mouth");
        // The most it may change in one step of the game is what one stair makes. A body's foot rocks on the edge of each stair,
        // up and down, and the light goes with it.
        Action littleByLittle = () => Assert.InRange(MathF.Abs(Dark() - last), 0, .05f);
        Go("east", littleByLittle);
        Assert.Equal(1, last);
        Assert.Equal((ParishMap.Cave, ParishMap.Cave), (PlaceOf(scene.Player), PlaceOf(scene.Dog)));
        Assert.InRange(Vector3.Distance(Feet(scene.Player), Feet(scene.Dog)), 0, 2.5f);

        // Straight above them is the street.
        Assert.Equal(ParishMap.Hamlet, scene.Atlas.At(new Spot(ParishMap.Heath, Feet(scene.Player) with { Y = 0 })).Name);
        Go("cave-mouth", littleByLittle);
        Assert.Equal(0, last);
        Go("pump");
        Assert.Equal((ParishMap.Hamlet, ParishMap.Hamlet), (PlaceOf(scene.Player), PlaceOf(scene.Dog)));
        Assert.True(deepest > 100);
        Assert.InRange(origins.Count, 4, 12);
        List<Happening> told = [];
        scene.HappenedSince(0, told);
        Assert.Equal(["leave hamlet", "enter cave", "leave cave", "enter hamlet"], told.Select(one => $"{one.What} {one.With}"));

        float Dark() => scene.Atlas.Ask(ParishMap.Dark, scene.Roster.Where(scene.Player)!.Value);
        string PlaceOf(ActorId who) => scene.Roster.Where(who)!.Value.Place;
        // As the heath has it, which stays the same wherever the scene's origin is.
        Vector3 Feet(ActorId who) => scene.Atlas.In(ParishMap.Heath, scene.Roster.Where(who)!.Value).Feet;

        void Go(string to, Action? each = null)
        {
            Assert.Null(stage.Ask(new Asked("go") { To = to }));
            Vector3 dog = Feet(scene.Dog), player = Feet(scene.Player);
            for (int i = 0; i < 1200; i++)
            {
                stage.Step(default, Seconds);
                origins.Add(scene.SceneOffset(ParishMap.Heath));
                Assert.InRange(Vector3.Distance(stage.Player.Feet, scene.Roster.StandingOf(scene.Player).Feet), 0, 1e-4f);
                Assert.InRange(MathF.Abs(stage.Player.Feet.X), 0, 12.5f);
                foreach (ActorId who in new[] { scene.Player, scene.Dog })
                {
                    Assert.Equal(Presence.Awake, scene.Roster.PresenceOf(who));
                    Assert.Equal(scene.Atlas.At(new Spot(ParishMap.Heath, Feet(who))).Name, PlaceOf(who));
                }
                // A stair is a quarter of a metre, and the dog runs five and a half metres a second.
                Assert.InRange(Vector3.Distance(Feet(scene.Dog), dog), 0, .1f);
                Assert.InRange(Vector3.Distance(Feet(scene.Player), player), 0, .4f);
                (dog, player) = (Feet(scene.Dog), Feet(scene.Player));
                each?.Invoke();
                last = Dark();
                if (last == 1) deepest++;
            }
        }
    });

    /// <summary>A porch has a roof and the yard doesn't, and both are in the street.</summary>
    [Fact]
    public void The_porch_keeps_the_rain_off_though_it_is_in_the_street() => Play((stage, scene) =>
    {
        Assert.Equal((ParishMap.Hamlet, false, "the reeve", false), Here(new(11.1f, 0, 14)));
        Assert.Equal((ParishMap.Hamlet, true, "the reeve", false), Here(new(11.1f, 0, 17)));
        Assert.Equal((ParishMap.Cottage, true, "the reeve", false), Here(new(11.1f, 0, 20)));
        Assert.Equal((ParishMap.Cave, true, null, true), Here(new(20, ParishMap.CaveFloor, 11)));
        Assert.Equal(("heath -2,0", false, "the king", true), Here(new(-20, 0, 5)));

        (string, bool, string?, bool) Here(Vector3 feet)
        {
            stage.Player.Place(feet + scene.SceneOffset(ParishMap.Heath), 0);
            stage.Step(default, Seconds);
            Spot at = scene.Roster.Where(scene.Player)!.Value;
            Assert.StartsWith($"You are {(at.Place.StartsWith("heath") ? "on the heath" : $"in the {at.Place}")}. ", stage.Notice);
            return (at.Place, scene.Atlas.Ask(ParishMap.Roof, at), scene.Atlas.Ask(ParishMap.Law, at), scene.Atlas.Ask(ParishMap.Camp, at));
        }
    });

    private static void Play(Action<Stage, ParishScene> play)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "parish");
            play(stage, (ParishScene)stage.Scene);
        });
    }
}
