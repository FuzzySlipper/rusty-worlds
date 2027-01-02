using System.Numerics;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Street;
using Crossroads.Tests.Scenes;
using Crossroads.Village;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Commands;
using RustyWorlds.Handling;
using RustyWorlds.Moving;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Playing;

/// <summary>
/// Crossroads proof tests for #13167: unified radial (Q and hold-E with the left stick) tested first as the hardest
/// focus transition in both directions, independent per-stick latches, pack/journal/talk focus with held triggers,
/// 20 Hz vs 144 Hz split batches in a waiting world, fine aim without assistance, target behind a shut door with zero
/// pull, and a short controller-only path through the street.
/// </summary>
public sealed class StickFocusTests
{
    [Fact]
    public void Radial_Q_and_hold_E_with_left_stick_prevent_ghost_selection_and_walk_while_right_stick_turns_at_once() => InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        CommandRing ring = stage.Quick!.Commands;
        stage.Play.Waits = false;
        window.Update(6);

        // --- Part 1: Command radial (Q / Button10) opened while walking forward with the left stick ---
        window.Send(Axis(ControllerAxis.Axis1, -1f));
        window.Update(10);
        Assert.Null(stage.Opened);

        // Press & hold radial button while left stick is still pushed forward:
        // must NOT select top slice 0 (Your pack) before stick comes to rest or redirects!
        window.Send(Button(ControllerButton.Button10, InputEdge.Pressed));
        window.Update(5);
        Assert.True(ring.IsOpen);
        Assert.Null(ring.Pointed);

        // Small jitter on forward stick while radial is open: still must NOT pick top slice, and right stick must NOT turn camera.
        float yawInRing = stage.Player.YawDegrees;
        window.Send(Axis(ControllerAxis.Axis0, 0.02f), Axis(ControllerAxis.Axis1, -0.97f), Axis(ControllerAxis.Axis2, 0.9f));
        window.Update(6);
        Assert.Null(ring.Pointed);
        Assert.Equal(yawInRing, stage.Player.YawDegrees, 4);

        // Release right stick to rest; release left stick to rest, then push South (down -> Pause, slot 4) and release Q while still pushing!
        window.Send(Axis(ControllerAxis.Axis2, 0f), Axis(ControllerAxis.Axis0, 0f), Axis(ControllerAxis.Axis1, 0f));
        window.Update(2);
        window.Send(Axis(ControllerAxis.Axis1, 0.9f)); // South -> Pause (slot 4)
        window.Update(2);
        Assert.Equal(4, ring.Pointed);

        // Release Q while left stick is STILL pushed South: radial runs Pause and closes.
        window.Send(Button(ControllerButton.Button10, InputEdge.Released));
        window.Update(2);
        Assert.False(ring.IsOpen);
        Assert.True(stage.Paused);
        Assert.Null(stage.Ask(new("pause"))); // Unpause so player could walk if left stick weren't latched!
        window.Update(2);

        // Way OUT: left stick is STILL pushed South (even jittering and springing back through an intermediate
        // post-deadzone sample ~0.20 in a waiting world) -> ZERO ghost walk and ZERO waiting-world wake,
        // while the free right stick turns IMMEDIATELY!
        stage.Play.Waits = true;
        window.Update(2);
        double playedBeforeRelease = stage.Played;
        Vector3 stood = stage.Player.Feet;
        float yawBeforeRightStick = stage.Player.YawDegrees;
        window.Send(Axis(ControllerAxis.Axis1, 0.94f), Axis(ControllerAxis.Axis2, 0.8f));
        window.Update(6);
        // Intermediate spring-back sample (~0.20 post-deadzone, below 0.35 RestThreshold) must STILL stay suppressed!
        window.Send(Axis(ControllerAxis.Axis1, 0.36f), Axis(ControllerAxis.Axis2, 0.8f));
        window.Update(4);
        Assert.Equal(playedBeforeRelease, stage.Played, 6);
        Assert.True(Vector3.Distance(stood, stage.Player.Feet) < 0.02f, $"Ghost walk after closing radial: {stood} -> {stage.Player.Feet}");
        Assert.True(stage.Player.YawDegrees > yawBeforeRightStick + 5f, $"Right stick should turn immediately while left stick is latched: {yawBeforeRightStick} -> {stage.Player.YawDegrees}");
        stage.Play.Waits = false;

        // Release sticks to rest, confirm normal walking resumes.
        window.Send(Axis(ControllerAxis.Axis1, 0f), Axis(ControllerAxis.Axis2, 0f));
        window.Update(2);
        window.Send(Axis(ControllerAxis.Axis1, -1f));
        window.Update(15);
        Assert.True(Vector3.Distance(stood, stage.Player.Feet) > 0.3f);
        window.Send(Axis(ControllerAxis.Axis1, 0f));
        window.Update(2);

        // --- Part 2: Hold-E (Button2) thing radial opened while pushing left stick ---
        stage.Player.Place(StreetMap.AtBarrel with { Y = .02f }, 0f, onFloor: true);
        stage.Player.LookAt(StreetMap.Barrel.Centre);
        window.Update(4);

        // Hold Button2 while left stick is pushed forward -> hold-E radial opens on Barrel on its default slot (2, Open),
        // latched so the pushed forward stick does NOT jump to North (slot 0) or mark the ring steered!
        window.Send(Axis(ControllerAxis.Axis1, -0.95f), Button(ControllerButton.Button2, InputEdge.Pressed));
        window.Update(30);
        Assert.True(ring.IsOpen);
        Assert.Equal("Barrel", ring.Title);
        Assert.True(stage.Stick.MoveStickLatched);
        Assert.NotEqual(0, ring.Pointed);

        // Small jitter while still pushed forward stays latched and never jumps to slot 0.
        window.Send(Axis(ControllerAxis.Axis0, 0.03f), Axis(ControllerAxis.Axis1, -0.92f));
        window.Update(4);
        Assert.True(stage.Stick.MoveStickLatched);
        Assert.NotEqual(0, ring.Pointed);

        // Come back to rest, push East to Open (slot 2) to steer deliberately, release Button2 while stick still pushed.
        window.Send(Axis(ControllerAxis.Axis0, 0f), Axis(ControllerAxis.Axis1, 0f));
        window.Update(2);
        Assert.False(stage.Stick.MoveStickLatched);
        window.Send(Axis(ControllerAxis.Axis0, 0.95f)); // East -> Open (slot 2)
        window.Update(2);
        Assert.Equal(2, ring.Pointed);
        window.Send(Button(ControllerButton.Button2, InputEdge.Released));
        window.Update(2);
        Assert.False(ring.IsOpen);
        // Opening the barrel transitions directly from the radial to the barrel's Search screen:
        // screen-to-screen focus change re-latches the still-pushed East stick so it never flips columns to the pack!
        Assert.True(stage.Hands!.IsLooking);
        Assert.True(stage.Stick.MoveStickLatched);
        window.Send(Axis(ControllerAxis.Axis0, 0.92f));
        window.Update(6);
        Assert.False(stage.Hands.Search!.OnOwn);

        // Close the barrel screen while the left stick is STILL pushed East -> returns to World latched, ZERO ghost strafe!
        Assert.True(stage.Back());
        window.Update(2);
        Assert.Null(stage.Opened);
        Assert.True(stage.Stick.MoveStickLatched);
        Vector3 afterBarrel = stage.Player.Feet;
        window.Send(Axis(ControllerAxis.Axis0, 0.92f));
        window.Update(8);
        Assert.True(Vector3.Distance(afterBarrel, stage.Player.Feet) < 0.02f, $"Ghost strafe after hold-E radial: {afterBarrel} -> {stage.Player.Feet}");
        window.Send(Axis(ControllerAxis.Axis0, 0f));
    });

    [Fact]
    public void Open_pack_while_moving_turning_and_holding_trigger_release_there_and_close_with_no_ghost_turn_shot_or_use() => InTheWindow("raid", (product, window) =>
    {
        Stage stage = product.Stage;
        stage.Play.Waits = false;
        window.Update(4);

        long happenedBefore = stage.Scene.Happened;
        // Move forward, turn right, and hold attack trigger (Button7 draws back a sword swing).
        window.Send(
            Axis(ControllerAxis.Axis1, -1f),
            Axis(ControllerAxis.Axis2, 0.7f),
            Button(ControllerButton.Button7, InputEdge.Pressed));
        window.Update(12);
        Assert.NotNull(stage.Presses.Drawing);

        // Open Pack while moving, turning and holding trigger.
        Assert.Null(stage.Ask(new("pack")));
        window.Update(2);
        Assert.True(stage.Hands!.Search!.IsOpen);
        Assert.Null(stage.Presses.Drawing);

        float yawInPack = stage.Player.YawDegrees;
        Vector3 feetInPack = stage.Player.Feet;

        // Keep pushing right stick inside Pack -> ZERO turn; release trigger and sticks inside Pack.
        window.Update(10);
        Assert.Equal(yawInPack, stage.Player.YawDegrees, 4);

        window.Send(
            Button(ControllerButton.Button7, InputEdge.Released),
            Axis(ControllerAxis.Axis1, 0f),
            Axis(ControllerAxis.Axis2, 0f));
        window.Update(4);

        // Close Pack -> ZERO ghost turn, ZERO ghost sword strike/shot, ZERO ghost use!
        Assert.True(stage.Back());
        window.Update(12);
        Assert.Equal(yawInPack, stage.Player.YawDegrees, 4);
        Assert.True(Vector3.Distance(feetInPack, stage.Player.Feet) < 0.1f);
        List<Happening> news = [];
        stage.Scene.HappenedSince(happenedBefore, news);
        Assert.DoesNotContain(news, h => h.By == "player" && h.What is "hit" or "miss" or "done");

        // Entering the flying view (ExternalView) while an early strike is buffered during recovery discards the
        // buffered strike so it cannot fire during flight or after returning to play!
        long happenedBeforeStrikes = stage.Scene.Happened;
        window.Send(Button(ControllerButton.Button7, InputEdge.Pressed));
        window.Send(Button(ControllerButton.Button7, InputEdge.Released));
        window.Update(4);
        window.Send(Button(ControllerButton.Button7, InputEdge.Pressed));
        window.Send(Button(ControllerButton.Button7, InputEdge.Released));
        Assert.NotNull(stage.Presses.Kept); // Buffered early second strike exists!

        // Press Tab to lift into ExternalView (flying view): buffered second strike MUST be dropped immediately.
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.Tab, Edge = InputEdge.Pressed });
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.Tab, Edge = InputEdge.Released });
        window.Update(2);
        Assert.True(stage.View.IsUp);
        Assert.Null(stage.Presses.Kept);
        window.Update(60); // Wait past recovery during flight -> only the first strike resolves; buffered second strike must NOT fire!
        news.Clear();
        stage.Scene.HappenedSince(happenedBeforeStrikes, news);
        Assert.Equal(1, news.Count(h => h.By == "player" && h.What is "hit" or "miss"));

        // Return to play: still no ghost second strike!
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.Tab, Edge = InputEdge.Pressed });
        window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.Tab, Edge = InputEdge.Released });
        window.Update(30);
        Assert.False(stage.View.IsUp);
        news.Clear();
        stage.Scene.HappenedSince(happenedBeforeStrikes, news);
        Assert.Equal(1, news.Count(h => h.By == "player" && h.What is "hit" or "miss"));
    });

    [Fact]
    public void Journal_and_talk_opened_mid_walk_suppress_world_look_and_do_not_step_list_on_old_stick() => InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        stage.Play.Waits = false;
        window.Update(4);

        // Walk forward with left stick and open Journal.
        window.Send(Axis(ControllerAxis.Axis1, -1f));
        window.Update(8);
        Assert.Null(stage.Ask(new(Notebook.OpenAction)));
        window.Update(2);
        Assert.True(stage.Notebook!.IsOpen);
        float yawInJournal = stage.Player.YawDegrees;
        string? lineBefore = stage.Notebook.View.Line?.Id;

        // Keep left stick pushed forward and push right stick -> journal selection does not jump and world camera does not turn.
        window.Send(Axis(ControllerAxis.Axis1, -0.96f), Axis(ControllerAxis.Axis2, 0.9f));
        window.Update(10);
        Assert.Equal(yawInJournal, stage.Player.YawDegrees, 4);
        Assert.Equal(lineBefore, stage.Notebook.View.Line?.Id);

        Assert.True(stage.Back());
        window.Send(Axis(ControllerAxis.Axis1, 0f), Axis(ControllerAxis.Axis2, 0f));
        window.Update(2);
    });

    [Fact]
    public void Twenty_vs_144Hz_split_batches_in_waiting_world_and_fine_aim_with_help_on_vs_off()
    {
        // 1. Equivalent turn across 20 Hz, 144 Hz and split batches in a waiting world, costing ZERO world time;
        //    pushing the left stick DOES advance the waiting world.
        float TurnAt(double fps, bool split)
        {
            float turned = 0f;
            using EngineTestHost host = Loaded.Host();
            host.Call(engine =>
            {
                using CrossroadsProduct product = new(engine);
                Window window = new(engine, product, atOnce: 1) { Seconds = 1d / fps };
                product.Start();
                product.Stage.Start("hands");
                product.Stage.Play.Waits = true;
                window.Update(4);
                double playedBefore = product.Stage.Played;
                float yawBefore = product.Stage.Player.YawDegrees;
                int frames = (int)Math.Round(fps);
                for (int i = 0; i < frames; i++)
                {
                    if (split)
                    {
                        // Split an update with a harmless non-action event so CrossroadsProduct.Keys runs multiple slices.
                        window.Send(i == 0 ? Axis(ControllerAxis.Axis2, 0.6f) : new ProductInputEvent { Kind = InputEventKind.Wheel, Y = 0 });
                    }
                    else if (i == 0)
                    {
                        window.Send(Axis(ControllerAxis.Axis2, 0.6f));
                    }
                    else
                    {
                        window.Update(1);
                    }
                }
                Assert.Equal(playedBefore, product.Stage.Played, 6); // Stick looking costs ZERO world time!
                turned = product.Stage.Player.YawDegrees - yawBefore;

                // Pushing the left stick wakes the waiting world and advances play time.
                window.Send(Axis(ControllerAxis.Axis2, 0f), Axis(ControllerAxis.Axis1, -1f));
                window.Update((int)Math.Max(2, Math.Round(fps / 6)));
                Assert.True(product.Stage.Played > playedBefore, "Pushing left stick should advance a waiting world.");
            });
            return turned;
        }

        float turn20 = TurnAt(20, split: false);
        float turn144 = TurnAt(144, split: false);
        float turnSplit = TurnAt(20, split: true);
        Assert.True(turn20 > 15f, $"Expected meaningful turn at 20 Hz, got {turn20}");
        Assert.Equal(turn20, turn144, 1.5f);
        Assert.Equal(turn20, turnSplit, 1.5f);

        // 2. Precise aim near lever with help ON vs OFF, plus fine aim slowing stick without touching mouse.
        InTheWindow("street", (product, window) =>
        {
            Stage stage = product.Stage;
            Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
            Assert.True(street.Uses.TryGet("lever", out Usable lever));
            Vector3 target = lever.Placed.Bounds.Middle;
            stage.Player.Place(new(1.6f, 0f, -4.7f), 0f, onFloor: true);

            float MeasureStickTurn(bool helpOn, bool fineAim)
            {
                product.ViewDebug.SetStickHelp(helpOn ? "on" : "off");
                product.ViewDebug.SetFineAim(fineAim ? "on" : "off");
                window.Send(Axis(ControllerAxis.Axis2, 0.35f));
                window.Send(Axis(ControllerAxis.Axis2, 0f));
                stage.Player.LookAt(target);
                stage.Player.LookBy(-4, 0);
                float before = stage.Player.YawDegrees;
                window.Send(Axis(ControllerAxis.Axis2, 0.35f));
                window.Update(4);
                float delta = stage.Player.YawDegrees - before;
                window.Send(Axis(ControllerAxis.Axis2, 0f));
                return delta;
            }

            float noHelp = MeasureStickTurn(helpOn: false, fineAim: false);
            float withHelp = MeasureStickTurn(helpOn: true, fineAim: false);
            float fineNoHelp = MeasureStickTurn(helpOn: false, fineAim: true);

            Assert.True(withHelp < noHelp * 0.9f, $"Expected aim help slowdown near lever: {withHelp} vs {noHelp}");
            Assert.Equal(noHelp * 0.45f, fineNoHelp, 0.25f);

            // Mouse delta is unaffected by stick fine-aim slowdown.
            product.ViewDebug.SetFineAim("off");
            stage.Player.LookAt(target);
            float mBefore1 = stage.Player.YawDegrees;
            window.Send(new ProductInputEvent { Kind = InputEventKind.PointerDelta, X = 80f });
            float mNormal = stage.Player.YawDegrees - mBefore1;

            product.ViewDebug.SetFineAim("on");
            stage.Player.LookAt(target);
            float mBefore2 = stage.Player.YawDegrees;
            window.Send(new ProductInputEvent { Kind = InputEventKind.PointerDelta, X = 80f });
            float mDuringFine = stage.Player.YawDegrees - mBefore2;
            Assert.Equal(mNormal, mDuringFine, 0.01f);
        });
    }

    [Fact]
    public void Target_behind_shut_door_has_zero_pull_and_short_controller_only_path_in_street() => InTheWindow("street", (product, window) =>
    {
        Stage stage = product.Stage;
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        stage.Play.Waits = false;
        window.Update(4);

        // 1. Target directly in the doorway sightline of the real Openable inn-door (x = -5.65, z in [6.0, 7.3]):
        //    player stands at StreetMap.Rooms[2].Out (-4.8, 0.02, 6.65) facing west through the doorway at keeper
        //    at StreetMap.Rooms[2].In (-6.5, 0, 6.65) — within hand reach (1.7 m) and clear of the doorway sweep.
        ActorId keeper = street.Of("keeper");
        Vector3 keeperSpot = new(-6.5f, 0f, 6.65f);
        street.Roster.Walk(keeper, keeperSpot, 0f);
        stage.Help = PointingFor.Stick with { Things = PointingHelp.None };
        stage.Player.Place(new(-4.8f, .02f, 6.65f), 0f, onFloor: true);
        Vector3 keeperMid = street.Roster.StandingOf(keeper).Middle;
        Assert.True(street.Opening("inn-door").Shut);
        window.Update(4);

        void HoldKeeperAndStep(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                street.Roster.Walk(keeper, keeperSpot, 0f);
                window.Update(1);
            }
        }

        float MeasureDoorwayTurn(bool helpOn, out string? pointedAt)
        {
            product.ViewDebug.SetStickHelp(helpOn ? "on" : "off");
            // Keep keeper at the exact doorway sightline spot so their shop duty doesn't walk into the doorway.
            street.Roster.Walk(keeper, keeperSpot, 0f);
            stage.Player.LookAt(keeperMid);
            window.Send(Axis(ControllerAxis.Axis2, 0f));
            window.Update(1);
            pointedAt = stage.Hands!.Pointing.At?.Id;
            stage.Player.LookBy(-3, 0);
            window.Update(1);
            float before = stage.Player.YawDegrees;
            window.Send(Axis(ControllerAxis.Axis2, 0.4f));
            window.Update(4);
            float delta = stage.Player.YawDegrees - before;
            window.Send(Axis(ControllerAxis.Axis2, 0f));
            return delta;
        }

        // Door SHUT: keeper is occluded behind the closed inn-door -> ZERO pull.
        float shutOff = MeasureDoorwayTurn(helpOn: false, out _);
        float shutOn = MeasureDoorwayTurn(helpOn: true, out string? atShut);
        Assert.NotEqual("keeper", atShut);
        Assert.Equal(shutOff, shutOn, 0.02f);

        // Open the SAME door from the SAME player pose: keeper is now visible through the open doorway -> real pull!
        street.Opening("inn-door").Open();
        HoldKeeperAndStep(60);
        Assert.False(street.Opening("inn-door").Shut);
        float openOff = MeasureDoorwayTurn(helpOn: false, out _);
        float openOn = MeasureDoorwayTurn(helpOn: true, out string? atOpen);
        Assert.Equal("keeper", atOpen);
        Assert.True(openOn < openOff * 0.90f, $"Expected stick slowdown on keeper through open inn-door: {openOn} vs {openOff}");

        // Shut the SAME door again from the SAME pose: pull disappears back to exact zero.
        street.Opening("inn-door").Close();
        HoldKeeperAndStep(60);
        Assert.True(street.Opening("inn-door").Shut);
        float reshutOff = MeasureDoorwayTurn(helpOn: false, out _);
        float reshutOn = MeasureDoorwayTurn(helpOn: true, out string? atReshut);
        Assert.NotEqual("keeper", atReshut);
        Assert.Equal(reshutOff, reshutOn, 0.02f);

        // 2. Short controller-only path in the street (zero keyboard, mouse, or Player.LookAt calls during play):
        //    initial spawn setup once, then pure controller sticks & buttons through pickup, carry, turn and put-down!
        stage.Help = PointingFor.Stick;
        product.ViewDebug.SetStickHelp("on");
        stage.Player.Place(new(-2.2f, .02f, 8.0f), 0f, onFloor: true);
        window.Update(4);

        // Approach crate-2 with left stick, then pitch down with right stick (+Axis3 pitches down) until pointing at crate-2 (no LookAt!).
        window.Send(Axis(ControllerAxis.Axis1, -0.7f));
        window.Update(12);
        window.Send(Axis(ControllerAxis.Axis1, 0f), Axis(ControllerAxis.Axis3, 0.85f));
        for (int i = 0; i < 60 && stage.Hands!.Pointing.At?.Id != Crossroads.Street.Street.CrateUpperId; i++)
            window.Update(1);
        window.Send(Axis(ControllerAxis.Axis3, 0f));
        window.Update(2);
        Assert.True(stage.Controls.OnController);
        Assert.Equal(Crossroads.Street.Street.CrateUpperId, stage.Hands!.Pointing.At?.Id);

        // Tap Button2 (Use) to lift crate-2.
        window.Send(Button(ControllerButton.Button2, InputEdge.Pressed));
        window.Update(2);
        window.Send(Button(ControllerButton.Button2, InputEdge.Released));
        window.Update(6);
        Assert.Equal(Crossroads.Street.Street.CrateUpperId, street.CarriedByPlayer);

        // Carry sideways with left stick and turn right with right stick (no LookAt!), then tap Button2 to set crate-2 down.
        window.Send(Axis(ControllerAxis.Axis0, 0.8f), Axis(ControllerAxis.Axis2, 0.45f));
        window.Update(22);
        window.Send(Axis(ControllerAxis.Axis0, 0f), Axis(ControllerAxis.Axis2, 0f));
        window.Update(4);
        window.Send(Button(ControllerButton.Button2, InputEdge.Pressed));
        window.Update(2);
        window.Send(Button(ControllerButton.Button2, InputEdge.Released));
        window.Update(10);
        Assert.Null(street.CarriedByPlayer);
    });

    private static ProductInputEvent Axis(ControllerAxis axis, float value) =>
        new() { Kind = InputEventKind.ControllerAxis, ControllerAxis = axis, X = value };

    private static ProductInputEvent Button(ControllerButton button, InputEdge edge) =>
        new() { Kind = InputEventKind.ControllerButton, ControllerButton = button, Edge = edge };

    private static void InTheWindow(string scene, Action<CrossroadsProduct, Window> play)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using CrossroadsProduct product = new(engine);
            Window window = new(engine, product, atOnce: 1);
            product.Start();
            product.Stage.Start(scene);
            window.Send();
            play(product, window);
        });
    }
}
