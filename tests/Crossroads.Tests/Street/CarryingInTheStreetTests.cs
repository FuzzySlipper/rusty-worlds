using System.Numerics;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Street;

/// <summary>
/// Crossroads proof for #13173 in daytime <c>street</c>: lifting an owned crate from a stack, refusing a heavy crate,
/// carrying through the narrow inn doorway, setting it down on another object, removing the support, lifting again,
/// throwing at a wall, saving/reloading across held/airborne/settled phases, and playing through keys, controller, radial and words.
/// </summary>
public sealed class CarryingInTheStreetTests
{
    private const float Step = 1f / 60f;

    [Fact]
    public void Owned_crate_stack_doorway_support_removal_wall_throw_heavy_refusal_and_saves() => Play(stage =>
    {
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        Carrying carrying = street.Carrying!;

        // Verify heavy crate is refused by the street's mass/strength rule.
        stage.Player.Place(new(-1.28f, .02f, 7.6f), 0);
        stage.Player.LookAt(StreetMap.HeavyCrate.Centre);
        stage.Look();
        Advance(stage, 3);
        Refusal? heavyRefused = stage.Ask(new("lift", Crossroads.Street.Street.HeavyCrateId));
        Assert.NotNull(heavyRefused);
        Assert.Equal("It is too heavy to lift.", heavyRefused.Why);

        // Verify crate-2 is owned by the inn and holds 2 apples.
        Assert.Equal(StreetOwners.Inn, street.Whose.Of(Crossroads.Street.Street.CrateUpperId));
        Assert.True(street.Contents.TryGet(Crossroads.Street.Street.CrateUpperId, out HoldsThings? crateHolds));
        Assert.Equal(2ul, crateHolds.Lots.Single().Count);

        // Lift owned crate-2 from the stack.
        stage.Player.Place(new(-2.2f, .02f, 7.6f), 0);
        stage.Player.LookAt(StreetMap.CrateUpper.Centre);
        stage.Look();
        Advance(stage, 3);
        Assert.Null(stage.Ask(new("lift", Crossroads.Street.Street.CrateUpperId)));
        Assert.Equal(Crossroads.Street.Street.CrateUpperId, street.CarriedByPlayer);
        Assert.Equal(RustyWorlds.Actors.Hands.Both, carrying.OccupiedHands(street.Player));
        Advance(stage, 20);

        // Open the inn door first, then carry crate-2 through the narrow inn doorway and turn inside.
        street.Opening("inn-door").Open();
        Advance(stage, 60);
        for (int i = 0; i < 90; i++)
        {
            float x = float.Lerp(-2.2f, -6.8f, (i + 1) / 90f);
            stage.Player.Place(new(x, .02f, 6.65f), -90f, onFloor: true);
            stage.Look();
            stage.Step(default, Step);
        }
        Assert.Equal(Crossroads.Street.Street.CrateUpperId, street.CarriedByPlayer);
        Assert.True(carrying.TryGetPose(Crossroads.Street.Street.CrateUpperId, out CarryPose insideInn));
        Assert.True(insideInn.Centre.X < -6.0f, $"Crate did not pass through inn doorway: {insideInn.Centre}");

        // Save and reload while HELD: one crate, still held with same contents and owner.
        stage.Reload();
        street = ((StreetScene)stage.Scene).Street;
        carrying = street.Carrying!;
        Assert.Equal(Crossroads.Street.Street.CrateUpperId, street.CarriedByPlayer);
        Assert.Equal(StreetOwners.Inn, street.Whose.Of(Crossroads.Street.Street.CrateUpperId));
        Assert.True(street.Contents.TryGet(Crossroads.Street.Street.CrateUpperId, out HoldsThings? heldHolds));
        Assert.Equal(2ul, heldHolds.Lots.Single().Count);

        // Walk back out through the open inn doorway to crate-1 and set crate-2 down ON TOP of crate-1.
        street.Opening("inn-door").Open();
        Advance(stage, 60);
        for (int i = 0; i < 90; i++)
        {
            float x = float.Lerp(-6.8f, -2.2f, (i + 1) / 90f);
            stage.Player.Place(new(x, .02f, 6.65f), 90f, onFloor: true);
            stage.Look();
            stage.Step(default, Step);
        }
        for (int i = 0; i < 30; i++)
        {
            float z = float.Lerp(6.65f, 7.6f, (i + 1) / 30f);
            stage.Player.Place(new(-2.2f, .02f, z), 0, onFloor: true);
            stage.Look();
            stage.Step(default, Step);
        }
        stage.Player.LookAt(new(-2.2f, 0.50f, 6.40f));
        stage.Look();
        Advance(stage, 25);
        Assert.Null(stage.Ask(new("place")));
        Assert.Null(street.CarriedByPlayer);
        Advance(stage, 75);

        Assert.True(carrying.TryGetPose(Crossroads.Street.Street.CrateUpperId, out CarryPose stackedAgain));
        Assert.Equal(CarryPhase.Settled, stackedAgain.Phase);
        Assert.Equal(Crossroads.Street.Street.CrateLowerId, stackedAgain.SupportId);
        Assert.InRange(stackedAgain.Foot.Y, 0.44f, 0.56f);

        // Remove support (lift crate-1 out from underneath): crate-2 falls and settles onto the cobbles.
        stage.Player.LookAt(StreetMap.CrateLower.Centre);
        stage.Look();
        Assert.Null(stage.Ask(new("lift", Crossroads.Street.Street.CrateLowerId)));
        for (int i = 0; i < 45; i++)
        {
            float x = float.Lerp(-2.2f, 0.5f, (i + 1) / 45f);
            stage.Player.Place(new(x, .02f, 7.6f), 90f, onFloor: true);
            stage.Look();
            stage.Step(default, Step);
        }
        Advance(stage, 100);
        Assert.True(carrying.TryGetPose(Crossroads.Street.Street.CrateUpperId, out CarryPose onCobbles));
        Assert.Equal(CarryPhase.Settled, onCobbles.Phase);
        Assert.InRange(onCobbles.Foot.Y, -0.05f, 0.06f);

        // Put crate-1 down, lift crate-2 again, walk up the street to the north wall, throw it, save while AIRBORNE, then settle and save SETTLED.
        stage.Player.LookAt(new(1.8f, 0, 7.6f));
        stage.Look();
        Assert.Null(stage.Ask(new("place")));
        Advance(stage, 10);

        stage.Player.Place(new(onCobbles.Centre.X, .02f, onCobbles.Centre.Z + 1.2f), 0, onFloor: true);
        stage.Player.LookAt(onCobbles.Centre);
        stage.Look();
        Advance(stage, 3);
        Assert.Null(stage.Ask(new("lift", Crossroads.Street.Street.CrateUpperId)));
        Advance(stage, 15);

        // Walk cleanly up the open street centre (x = 0) to Z = -2.8 facing the north town wall (Z = -6) and throw.
        for (int i = 0; i < 45; i++)
        {
            float x = float.Lerp(onCobbles.Centre.X, 0f, (i + 1) / 45f);
            stage.Player.Place(new(x, .02f, onCobbles.Centre.Z + 1.2f), 0, onFloor: true);
            stage.Look();
            stage.Step(default, Step);
        }
        for (int i = 0; i < 150; i++)
        {
            float z = float.Lerp(onCobbles.Centre.Z + 1.2f, -2.8f, (i + 1) / 150f);
            stage.Player.Place(new(0f, .02f, z), 0, onFloor: true);
            stage.Look();
            stage.Step(default, Step);
        }
        stage.Player.LookAt(new(0f, 1.3f, -6.0f));
        stage.Look();
        Advance(stage, 25);
        Assert.Null(stage.Ask(new("throw")));
        Assert.Null(street.CarriedByPlayer);
        // Only one release/throw allowed.
        Assert.NotNull(stage.Ask(new("release")));
        Assert.NotNull(stage.Ask(new("throw")));

        Advance(stage, 4);
        Assert.True(carrying.TryGetPose(Crossroads.Street.Street.CrateUpperId, out CarryPose airborne));
        Assert.Equal(CarryPhase.Airborne, airborne.Phase);

        // Save and reload while AIRBORNE.
        stage.Reload();
        street = ((StreetScene)stage.Scene).Street;
        carrying = street.Carrying!;
        Assert.True(carrying.TryGetPose(Crossroads.Street.Street.CrateUpperId, out CarryPose resumedAir));
        Assert.Equal(CarryPhase.Airborne, resumedAir.Phase);

        // Let it strike the wall and settle.
        Advance(stage, 180);
        Assert.True(carrying.TryGetPose(Crossroads.Street.Street.CrateUpperId, out CarryPose settled));
        Assert.Equal(CarryPhase.Settled, settled.Phase);
        Assert.True(settled.Centre.Z > StreetMap.WallZ, $"Thrown crate passed through wall: {settled.Centre}");
        Assert.InRange(settled.Foot.Y, -0.05f, 0.08f);
        Assert.NotEmpty(street.CarryImpacts);

        // Save and reload while SETTLED: no duplicated impact, same owner and contents.
        stage.Reload();
        street = ((StreetScene)stage.Scene).Street;
        carrying = street.Carrying!;
        Advance(stage, 60);
        Assert.Empty(street.CarryImpacts);
        Assert.Equal(StreetOwners.Inn, street.Whose.Of(Crossroads.Street.Street.CrateUpperId));
        Assert.True(street.Contents.TryGet(Crossroads.Street.Street.CrateUpperId, out HoldsThings? finalHolds));
        Assert.Equal(2ul, finalHolds.Lots.Single().Count);
    });

    [Fact]
    public void Real_keys_controller_and_radial_lift_put_down_release_and_throw() => InTheWindow((product, window) =>
    {
        Stage stage = product.Stage;
        stage.Play.Waits = false;
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        window.Update(20);

        // Stand before crate-2 and tap E to lift.
        stage.Player.Place(new(-2.2f, .02f, 7.6f), 0, onFloor: true);
        stage.Player.LookAt(StreetMap.CrateUpper.Centre);
        window.Update(3);
        window.Tap(KeyboardControl.KeyE);
        window.Update(20);
        Assert.Equal(Crossroads.Street.Street.CrateUpperId, street.CarriedByPlayer);

        // Tap E while carrying to put down where you look (within arm's reach so we can lift it again).
        stage.Player.LookAt(new(-1.0f, 0, 7.3f));
        window.Update(3);
        window.Tap(KeyboardControl.KeyE);
        window.Update(40);
        Assert.Null(street.CarriedByPlayer);

        // Lift with controller Button2 and release gently through the Q radial ("More" -> "Let go").
        Assert.True(street.Carrying!.TryGetPose(Crossroads.Street.Street.CrateUpperId, out CarryPose pose));
        stage.Player.LookAt(pose.Centre);
        window.Update(3);
        window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button2, Edge = InputEdge.Pressed });
        window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button2, Edge = InputEdge.Released });
        window.Update(15);
        Assert.Equal(Crossroads.Street.Street.CrateUpperId, street.CarriedByPlayer);

        // Open Q radial and check "Let go" is offered under More while carrying, and releases cleanly.
        window.Tap(KeyboardControl.KeyQ);
        window.Update(1);
        Assert.True(stage.Quick!.Commands.IsOpen);
        int moreIdx = stage.Quick.Commands.Shown().ToList().FindIndex(line => line?.Words == "More");
        Assert.True(moreIdx >= 0);
        Assert.Null(stage.Quick.Commands.StartConfirm(moreIdx));
        int letGoIdx = stage.Quick.Commands.Shown().ToList().FindIndex(line => line?.Words == "Let go");
        Assert.True(letGoIdx >= 0, "Expected 'Let go' on the Q radial under More while carrying.");
        Assert.Null(stage.Quick.Commands.StartConfirm(letGoIdx));
        window.Update(20);
        Assert.Null(street.CarriedByPlayer);

        // Re-lift with controller Button2 and throw with Right Mouse Button.
        Assert.True(street.Carrying.TryGetPose(Crossroads.Street.Street.CrateUpperId, out CarryPose afterRelease));
        stage.Player.LookAt(afterRelease.Centre);
        window.Update(3);
        window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button2, Edge = InputEdge.Pressed });
        window.Send(new ProductInputEvent { Kind = InputEventKind.ControllerButton, ControllerButton = ControllerButton.Button2, Edge = InputEdge.Released });
        window.Update(15);
        Assert.Equal(Crossroads.Street.Street.CrateUpperId, street.CarriedByPlayer);

        stage.Player.LookAt(new(-2.2f, 2.0f, 1f));
        window.Update(15);
        window.Send(new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Secondary, Edge = InputEdge.Pressed });
        window.Send(new ProductInputEvent { Kind = InputEventKind.PointerButton, PointerButton = PointerButton.Secondary, Edge = InputEdge.Released });
        window.Update(2);
        Assert.Null(street.CarriedByPlayer);
        Assert.True(street.Carrying.TryGetPose(Crossroads.Street.Street.CrateUpperId, out CarryPose thrown));
        Assert.Equal(CarryPhase.Airborne, thrown.Phase);
    });

    private static void Advance(Stage stage, int steps)
    {
        for (int i = 0; i < steps; i++) stage.Step(default, Step);
    }

    [Fact]
    public void Lifting_upper_crate_leaves_lower_crate_settled_and_silent_for_ten_seconds_and_fall_thuds_once() => Play(stage =>
    {
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        Carrying carrying = street.Carrying!;
        Assert.True(carrying.TryGetPose(Crossroads.Street.Street.CrateLowerId, out CarryPose lowerBefore));

        // Stand in front of the stack looking down at the upper crate (the exact angle a player uses), lift it, and wait 10 full seconds.
        stage.Player.Place(new(-2.2f, .02f, 7.6f), 0, onFloor: true);
        stage.Player.LookAt(StreetMap.CrateUpper.Centre);
        stage.Look();
        Advance(stage, 3);
        long beforeLift = street.Happened;
        Assert.Null(stage.Ask(new("lift", Crossroads.Street.Street.CrateUpperId)));
        Assert.Equal(Crossroads.Street.Street.CrateUpperId, street.CarriedByPlayer);
        Assert.Contains("In your hands: a crate.", stage.Notice);
        Assert.DoesNotContain("crate-2", stage.Notice);
        List<Happening> liftEvents = [];
        street.HappenedSince(beforeLift, liftEvents);
        Assert.Contains(liftEvents, h => StreetWords.Say(h) == "You lift the crate.");

        long happenedAfterLift = street.Happened;
        Advance(stage, 600); // 10 full seconds at 60 Hz while standing still holding the upper crate.

        Assert.Empty(street.CarryImpacts);
        List<Happening> duringWait = [];
        street.HappenedSince(happenedAfterLift, duringWait);
        Assert.DoesNotContain(duringWait, h => h.What == "thud");
        Assert.True(carrying.TryGetPose(Crossroads.Street.Street.CrateLowerId, out CarryPose lowerAfter));
        Assert.Equal(CarryPhase.Settled, lowerAfter.Phase);
        Assert.True(Vector3.Distance(lowerBefore.Centre, lowerAfter.Centre) < 0.02f,
            $"Lower crate was disturbed while holding upper crate: {lowerBefore.Centre} -> {lowerAfter.Centre}");

        // Walk clear and release from chest height: the fall produces ONE landing thud using natural wording ("A crate lands with a thud.").
        stage.Player.Place(new(0.5f, .02f, 6.0f), 0, onFloor: true);
        stage.Player.LookAt(new(0.5f, 1.4f, 4.0f));
        stage.Look();
        Advance(stage, 15);
        long beforeDrop = street.Happened;
        Assert.Null(stage.Ask(new("release")));
        Advance(stage, 240); // 4 seconds to fall and come fully to rest.
        List<Happening> dropEvents = [];
        street.HappenedSince(beforeDrop, dropEvents);
        Happening thud = Assert.Single(dropEvents, h => h.What == "thud");
        Assert.Equal("A crate lands with a thud.", StreetWords.Say(thud));
        Assert.True(carrying.TryGetPose(Crossroads.Street.Street.CrateUpperId, out CarryPose upperSettled));
        Assert.Equal(CarryPhase.Settled, upperSettled.Phase);
    });

    [Fact]
    public void Throwing_crate_toward_wall_and_neighbor_crates_in_street_emits_exactly_one_thud() => Play(stage =>
    {
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        Carrying carrying = street.Carrying!;

        // Lift upper crate by the inn, hold for 7 seconds (420 frames), then throw into the inn wall / adjacent crates.
        stage.Player.Place(new(-2.2f, .02f, 7.6f), 0, onFloor: true);
        stage.Player.LookAt(StreetMap.CrateUpper.Centre);
        stage.Look();
        Advance(stage, 3);
        Assert.Null(stage.Ask(new("lift", Crossroads.Street.Street.CrateUpperId)));
        Advance(stage, 420);
        Assert.Empty(street.CarryImpacts);

        // Throw directly toward crate-1 + inn wall (ricochets off crate/wall/floor).
        stage.Player.LookAt(new(-2.2f, 0.35f, 6.2f));
        stage.Look();
        long beforeThrow1 = street.Happened;
        Assert.Null(stage.Ask(new("throw")));
        Advance(stage, 240);

        List<Happening> events1 = [];
        street.HappenedSince(beforeThrow1, events1);
        Happening thud1 = Assert.Single(events1, h => h.What == "thud");
        Assert.Equal("player", thud1.By);
        Assert.Equal("A crate lands with a thud.", StreetWords.Say(thud1));

        // Lift crate-2 again, face the solid west inn wall cleanly, and throw into the wall -> still exactly ONE player thud.
        Assert.True(carrying.TryGetPose(Crossroads.Street.Street.CrateUpperId, out CarryPose pose));
        stage.Player.Place(new(pose.Centre.X, .02f, pose.Centre.Z + 1.1f), 0, onFloor: true);
        stage.Player.LookAt(pose.Centre);
        stage.Look();
        Advance(stage, 3);
        Assert.Null(stage.Ask(new("lift", Crossroads.Street.Street.CrateUpperId)));
        stage.Player.Place(new(-4.0f, .02f, 5.0f), -90f, onFloor: true);
        stage.Player.LookAt(new(-5.6f, 1.3f, 5.0f));
        stage.Look();
        Advance(stage, 15);
        long beforeThrow2 = street.Happened;
        Assert.Null(stage.Ask(new("throw")));
        Advance(stage, 240);

        List<Happening> events2 = [];
        street.HappenedSince(beforeThrow2, events2);
        Happening thud2 = Assert.Single(events2, h => h.What == "thud");
        Assert.Equal("player", thud2.By);
    });

    private static void Play(Action<Stage> play) => Loaded.Play("street", play);

    private static void InTheWindow(Action<CrossroadsProduct, Window> play) => Loaded.InTheWindow("street", play);
}
