using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Input;
using Rusty.Engine.Interaction;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Moving;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Handling;

namespace RustyWorlds.Tests.Moving;

public sealed class StickControlTests
{
    private const float Step60 = 1f / 60f;
    private const float Degree = MathF.PI / 180f;

    [Fact]
    public void Default_tuning_leaves_assistance_off_and_matches_engine_numbers_across_rest_small_diagonal_and_full_stick() => WithEngine(engine =>
    {
        using FpsInput input = new(engine, FpsInputConfig.Standard, []);
        StickControl stick = new();
        Assert.False(stick.Tuning.AssistEnabled);
        Assert.Equal(1f, stick.Tuning.MoveCurveExponent);
        Assert.Equal(1f, stick.Tuning.FineAimTurnScale);
        Assert.Equal(1f, stick.Tuning.FineLookScale);

        // 1. Resting stick: zero movement, zero look, assist off.
        stick.BeginUpdate(Step60);
        StickFrame rest = stick.Consume(input, [], consumeInterval: true);
        Assert.Equal(Vector2.Zero, rest.WorldMovement);
        Assert.Equal(Vector2.Zero, rest.StickLookRadians);
        Assert.False(rest.AssistAllowed);

        // 2. Small deflection: proportional slow walk and gentle turn.
        stick.BeginUpdate(Step60);
        StickFrame small = stick.Consume(input,
        [
            Axis(ControllerAxis.Axis1, -0.35f),
            Axis(ControllerAxis.Axis2, 0.35f),
        ], consumeInterval: true);
        Assert.InRange(small.WorldMovement.Y, 0.1f, 0.45f);
        Assert.True(small.StickLookRadians.X > 0f);
        Assert.False(small.AssistAllowed);

        // 3. Diagonal movement: unit-circle bounded (<= 1.0) and matches Engine Raw.Movement.
        stick.BeginUpdate(Step60);
        StickFrame diag = stick.Consume(input,
        [
            Axis(ControllerAxis.Axis0, 1f),
            Axis(ControllerAxis.Axis1, -1f),
            Axis(ControllerAxis.Axis2, 0f),
        ], consumeInterval: true);
        Assert.InRange(diag.WorldMovement.Length(), 0.99f, 1.001f);
        Assert.Equal(diag.Raw.Movement, diag.WorldMovement);

        // 4. Full stick turn matches Engine ControllerLookRadians to the last digit.
        stick.BeginUpdate(Step60);
        StickFrame full = stick.Consume(input, [Axis(ControllerAxis.Axis2, 1f)], consumeInterval: true);
        Assert.Equal(full.Raw.ControllerLookRadians, full.StickLookRadians);
        Assert.True(full.StickLookRadians.X > small.StickLookRadians.X * 2f);
    });

    [Fact]
    public void Fine_aim_slows_stick_without_assistance_and_never_touches_mouse_even_in_same_update() => WithEngine(engine =>
    {
        using FpsInput input = new(engine, FpsInputConfig.Standard, []);
        StickControl fineStick = new(new StickTuning
        {
            MoveCurveExponent = 1.6f,
            FineAimTurnScale = 0.45f,
            FineAimMoveScale = 0.7f,
            FineLookScale = 0.5f,
            AssistEnabled = false,
        });
        FirstPersonView normalView = new();
        FirstPersonView fineView = new();
        FirstPersonView mouseOnlyView = new();

        ProductInputEvent[] combined =
        [
            Axis(ControllerAxis.Axis1, -0.5f),
            Axis(ControllerAxis.Axis2, 1f),
            new() { Kind = InputEventKind.PointerDelta, X = 120f, Y = -40f },
        ];

        // Baseline: raw Engine mouse-only turn.
        using FpsInput mouseInput = new(engine, FpsInputConfig.Standard, []);
        FpsInputFrame mouseRaw = mouseInput.Consume([new() { Kind = InputEventKind.PointerDelta, X = 120f, Y = -40f }], Step60);
        mouseOnlyView.ApplyLook(mouseInput, in mouseRaw, Step60);

        // Baseline: normal stick + mouse in the same update.
        using FpsInput normalInput = new(engine, FpsInputConfig.Standard, []);
        StickControl normalStick = new();
        normalStick.BeginUpdate(Step60);
        StickFrame nf = normalStick.Consume(normalInput, combined, consumeInterval: true, fineAim: false);
        normalView.ApplyLook(normalInput, in nf, Step60);

        // Fine aim: stick slows to 45% (no assistance required), mouse stays 100%, both count in the same update!
        fineStick.BeginUpdate(Step60);
        StickFrame ff = fineStick.Consume(input, combined, consumeInterval: true, fineAim: true);
        fineView.ApplyLook(input, in ff, Step60);

        Assert.False(ff.AssistAllowed);
        Assert.Equal(nf.PointerDelta, ff.PointerDelta);
        Assert.Equal(nf.StickLookRadians.X * 0.45f, ff.StickLookRadians.X, 4);
        Assert.True(ff.WorldMovement.Length() < nf.WorldMovement.Length());

        float normalStickYaw = normalView.YawDegrees - mouseOnlyView.YawDegrees;
        float fineStickYaw = fineView.YawDegrees - mouseOnlyView.YawDegrees;
        Assert.True(normalStickYaw > 0.5f);
        Assert.Equal(normalStickYaw * 0.45f, fineStickYaw, 0.08f);
        // Pitch came purely from mouse delta -> identical in normal, fine-aim and mouse-only views.
        Assert.Equal(mouseOnlyView.PitchDegrees, fineView.PitchDegrees, 0.01f);
    });

    [Fact]
    public void Interval_consumed_once_across_split_batches_and_equivalent_turn_at_20Hz_144Hz_and_held_world() => WithEngine(engine =>
    {
        float Run(int updates, bool splitBatches, bool worldHeld)
        {
            using FpsInput input = new(engine, FpsInputConfig.Standard, []);
            StickControl stick = new(new StickTuning { FineLookScale = 0.6f, AssistEnabled = true });
            FirstPersonView view = new();
            float dt = 1f / updates;
            for (int i = 0; i < updates; i++)
            {
                stick.BeginUpdate(dt);
                if (splitBatches)
                {
                    // Split into three slices; even if a second slice asks to consume the interval, it gets 0!
                    ReadOnlySpan<ProductInputEvent> firstSlice = i == 0 ? [Axis(ControllerAxis.Axis2, 0.65f)] : [];
                    StickFrame s1 = stick.Consume(input, firstSlice, consumeInterval: false, worldHeld: worldHeld);
                    Assert.Equal(0f, s1.IntervalConsumed);
                    view.ApplyLook(input, in s1, s1.IntervalConsumed);

                    StickFrame s2 = stick.Consume(input, [], consumeInterval: true, worldHeld: worldHeld);
                    Assert.Equal(dt, s2.IntervalConsumed, 6);
                    if (worldHeld) Assert.False(s2.AssistAllowed);
                    view.ApplyLook(input, in s2, s2.IntervalConsumed);

                    StickFrame s3 = stick.Consume(input, [], consumeInterval: true, worldHeld: worldHeld);
                    Assert.Equal(0f, s3.IntervalConsumed);
                    Assert.Equal(Vector2.Zero, s3.StickLookRadians);
                    view.ApplyLook(input, in s3, s3.IntervalConsumed);
                }
                else
                {
                    ReadOnlySpan<ProductInputEvent> ev = i == 0 ? [Axis(ControllerAxis.Axis2, 0.65f)] : [];
                    StickFrame f = stick.Consume(input, ev, consumeInterval: true, worldHeld: worldHeld);
                    if (worldHeld) Assert.False(f.AssistAllowed);
                    view.ApplyLook(input, in f, f.IntervalConsumed);
                }
            }
            return view.YawDegrees;
        }

        float at20 = Run(20, splitBatches: false, worldHeld: false);
        float at144 = Run(144, splitBatches: false, worldHeld: false);
        float split20 = Run(20, splitBatches: true, worldHeld: false);
        float held144 = Run(144, splitBatches: true, worldHeld: true);

        Assert.True(at20 > 15f, $"Expected meaningful turn at 20 Hz, got {at20}");
        Assert.Equal(at20, at144, 0.25f);
        Assert.Equal(at20, split20, 0.05f);
        Assert.Equal(at20, held144, 0.25f);
    });

    [Fact]
    public void Focus_changes_both_ways_independent_per_stick_latches_worn_stick_near_rest_and_trigger_release() => WithEngine(engine =>
    {
        // Set dead zone to 20% so a worn stick leaning at 16% reads 0 after Engine dead zone.
        engine.PlayerOptions.Change(new PlayerOptionChangeRequest("stickDeadZone", "20"));
        using FpsInput input = new(engine, FpsInputConfig.Standard, []);
        StickControl stick = new();

        // Trigger/drawing attack wired to Presses.
        List<Asked> asked = [];
        Presses presses = new(a => { asked.Add(a); return null; }, _ => null);
        PlayerKey attack = PlayerKey.LetGo(new Asked("strike"), new Asked("heavy"), after: 0.4);

        // 1. Walk forward with left stick and start drawing an attack on the trigger.
        presses.Down(attack);
        presses.Stepped(0.2);
        Assert.NotNull(presses.Drawing);

        stick.BeginUpdate(Step60);
        StickFrame walking = stick.Consume(input, [Axis(ControllerAxis.Axis1, -1f)], consumeInterval: true);
        Assert.True(walking.WorldMovement.Y > 0.9f);

        // 2. Way IN (World -> Screen): opening radial/pack drops drawing trigger and latches left stick so it does NOT pick top slice.
        stick.SetFocus(ControlFocus.Screen, input, presses, "your pack");
        Assert.Null(presses.Drawing);
        presses.Up(attack); // Releasing trigger inside screen must not fire!
        Assert.Empty(asked);

        // Still pushing forward (or jittering) -> ScreenStick is suppressed, WorldMovement and look are suppressed.
        stick.BeginUpdate(Step60);
        StickFrame heldInScreen = stick.Consume(input, [Axis(ControllerAxis.Axis0, 0.03f), Axis(ControllerAxis.Axis1, -0.96f), Axis(ControllerAxis.Axis2, 0.8f)], consumeInterval: true);
        Assert.Equal(Vector2.Zero, heldInScreen.ScreenStick);
        Assert.Equal(Vector2.Zero, heldInScreen.WorldMovement);
        Assert.Equal(Vector2.Zero, heldInScreen.StickLookRadians);
        Assert.True(heldInScreen.MoveLatched);

        // 3. Worn stick returning to a steady lean (0.14, 0.08 -> mag 0.16 < 0.20 deadzone) unlocks the screen latch cleanly!
        stick.BeginUpdate(Step60);
        StickFrame wornRest = stick.Consume(input, [Axis(ControllerAxis.Axis0, 0.14f), Axis(ControllerAxis.Axis1, -0.08f), Axis(ControllerAxis.Axis2, 0f)], consumeInterval: true);
        Assert.False(wornRest.MoveLatched);
        Assert.Equal(Vector2.Zero, wornRest.ScreenStick);

        // Push East on radial -> ScreenStick now passes through!
        stick.BeginUpdate(Step60);
        StickFrame pointEast = stick.Consume(input, [Axis(ControllerAxis.Axis0, 1f), Axis(ControllerAxis.Axis1, 0f)], consumeInterval: true);
        Assert.True(pointEast.ScreenStick.X > 0.9f);

        // 4. Way OUT (Screen -> World): return while LEFT stick is still pushed East and RIGHT stick is at rest.
        //    Left stick latches (no ghost strafe even with jitter); RIGHT stick turns the view IMMEDIATELY!
        stick.SetFocus(ControlFocus.World, input, presses);
        Assert.True(stick.MoveStickLatched);
        Assert.False(stick.LookStickLatched);

        stick.BeginUpdate(Step60);
        StickFrame returnFrame = stick.Consume(input, [Axis(ControllerAxis.Axis0, 0.97f), Axis(ControllerAxis.Axis2, 0.7f)], consumeInterval: true);
        Assert.Equal(Vector2.Zero, returnFrame.WorldMovement); // No ghost strafe!
        Assert.True(returnFrame.StickLookRadians.X > 0f);      // Right stick turns AT ONCE!
        Assert.True(returnFrame.MoveLatched);
        Assert.False(returnFrame.LookLatched);

        // Left stick returns to worn resting lean (0.15 inside 0.20 deadzone) -> unlocks cleanly!
        stick.BeginUpdate(Step60);
        StickFrame leftReleased = stick.Consume(input, [Axis(ControllerAxis.Axis0, 0.15f), Axis(ControllerAxis.Axis2, 0f)], consumeInterval: true);
        Assert.False(leftReleased.MoveLatched);

        stick.BeginUpdate(Step60);
        StickFrame walkAgain = stick.Consume(input, [Axis(ControllerAxis.Axis0, 0.9f)], consumeInterval: true);
        Assert.True(walkAgain.WorldMovement.X > 0.7f);
        Assert.Empty(asked); // Zero ghost strike across the whole focus round-trip!
    });

    [Fact]
    public void Target_behind_shut_door_has_zero_pull_and_steady_state_allocates_zero_bytes()
    {
        // Real Cottage test fixture with an actual Openable + ClosesWay door in Doorways between player and keeper.
        Cottage game = new();
        AimAssistConfig slows = new(10 * Degree, 0.4f, 20 * Degree, 0, 0);
        game.Pointing.Tuning = new PointingTuning { Things = PointingHelp.None, People = new() { Beside = 9 * Degree, Slip = 14 * Degree, View = slows } };
        ViewHelp help = new(game.Pointing);

        // Place keeper directly behind a shut doorway at z = -0.8 (keeper at z = -1.45, clear of doorway and within 1.5 m reach).
        ActorId keeper = game.Put("keeper", new(0f, 0f, -1.45f));
        game.Village.Roster.TryGet(keeper, out Actor? keeperActor);
        keeperActor!.Give(new Lid());
        Shape doorShape = new(new Extent(new(-1f, 0f, -0.08f), new(1f, 2.2f, 0.08f)));
        Openable door = new(game.Doorways, new(new("open", "Open"), "Open"), new(new("shut", "Shut"), "Shut")) { WhenOpen = doorShape.Moved(new(2.2f, 0f, 0f)) };
        game.Add("door", new(0f, 0f, -0.8f), doorShape, 0, door, new ClosesWay(game.Doorways));
        Assert.True(door.Shut);

        Vector3 keeperMid = game.Village.Roster.StandingOf(keeper).Middle;
        Vector3 toKeeper = keeperMid - game.Eyes;
        (float sin, float cos) = MathF.SinCos(-3f * Degree);
        game.LookAt(game.Eyes + new Vector3(toKeeper.X * cos - toKeeper.Z * sin, toKeeper.Y, toKeeper.X * sin + toKeeper.Z * cos));
        Vector2 rawTurn = new(1f * Degree, 0f);

        // 1. Door shut: Pointing cannot see keeper through the shut door -> ZERO pull / slowdown.
        game.Pointing.Look(game.Gaze);
        Assert.NotEqual("keeper", game.Pointing.At?.Id);
        Assert.Equal(rawTurn, help.Turn(game.Gaze, rawTurn, Step60, active: true));
        Assert.Equal(Vector2.Zero, help.Turn(game.Gaze, Vector2.Zero, Step60, active: true));

        // 2. Open the same door from the same pose: keeper is visible through the doorway -> ViewHelp pulls & slows.
        door.Open();
        game.Doorways.Step(1f);
        Assert.False(door.Shut);
        game.Pointing.Look(game.Gaze);
        Assert.Equal("keeper", game.Pointing.At?.Id);
        Vector2 openDoor = help.Turn(game.Gaze, rawTurn, Step60, active: true);
        Assert.True(openDoor.X < rawTurn.X * 0.95f, $"Expected stick slowdown with open door, got {openDoor.X / Degree} vs {rawTurn.X / Degree}");
        Assert.True(help.Turn(game.Gaze, Vector2.Zero, Step60, active: true).X > 0f);

        // 3. Shut the same door again from the same pose: pull returns to exact zero.
        door.Close();
        game.Doorways.Step(1f);
        Assert.True(door.Shut);
        game.Pointing.Look(game.Gaze);
        Assert.NotEqual("keeper", game.Pointing.At?.Id);
        Assert.Equal(rawTurn, help.Turn(game.Gaze, rawTurn, Step60, active: true));

        // Zero heap allocations in steady-state StickControl + FirstPersonView loop.
        Memory.None(() =>
        {
            long allocated = 0;
            WithEngine(engine =>
            {
                using FpsInput input = new(engine, FpsInputConfig.Standard, []);
                StickControl stick = new(new StickTuning { FineAimTurnScale = 0.5f, FineLookScale = 0.6f, MoveCurveExponent = 1.4f });
                FirstPersonView view = new();
                ProductInputEvent[] frameEvents = [Axis(ControllerAxis.Axis1, -0.5f), Axis(ControllerAxis.Axis2, 0.4f)];
                for (int i = 0; i < 20; i++)
                {
                    stick.BeginUpdate(Step60);
                    StickFrame sf = stick.Consume(input, frameEvents, consumeInterval: true, fineAim: true);
                    view.ApplyLook(input, in sf, sf.IntervalConsumed);
                }
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 1000; i++)
                {
                    stick.BeginUpdate(Step60);
                    StickFrame sf = stick.Consume(input, frameEvents, consumeInterval: true, fineAim: true);
                    view.ApplyLook(input, in sf, sf.IntervalConsumed);
                }
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            });
            return allocated;
        });
    }

    [Fact]
    public void Screen_to_screen_transition_relatches_held_stick_for_the_new_screen() => WithEngine(engine =>
    {
        using FpsInput input = new(engine, FpsInputConfig.Standard, []);
        StickControl stick = new();

        // Enter the radial cleanly from rest, then push East to pick "Your pack".
        stick.SetFocus(ControlFocus.Screen, input, ownerName: "the command ring");
        stick.BeginUpdate(Step60);
        StickFrame picked = stick.Consume(input, [Axis(ControllerAxis.Axis0, 0.95f)], consumeInterval: true);
        Assert.False(picked.MoveLatched);
        Assert.True(picked.ScreenStick.X > 0.8f);

        // Radial closes and "Your pack" opens while the left stick is still pushed East -> MUST re-latch!
        stick.SetFocus(ControlFocus.Screen, input, ownerName: "what you look into");
        stick.BeginUpdate(Step60);
        StickFrame firstPackFrame = stick.Consume(input, [Axis(ControllerAxis.Axis0, 0.93f)], consumeInterval: true);
        Assert.True(firstPackFrame.MoveLatched);
        Assert.Equal(Vector2.Zero, firstPackFrame.ScreenStick);

        // Returning near rest releases the screen latch.
        stick.BeginUpdate(Step60);
        StickFrame rested = stick.Consume(input, [Axis(ControllerAxis.Axis0, 0f)], consumeInterval: true);
        Assert.False(rested.MoveLatched);
    });

    [Fact]
    public void Spring_back_release_small_held_stick_and_zero_RestThreshold_never_leak_into_world_while_free_stick_works() => WithEngine(engine =>
    {
        using FpsInput input = new(engine, FpsInputConfig.Standard, []);
        StickControl stick = new();

        // 1. Close a screen while left stick is full (1.0) and right stick is centered (0):
        //    spring-back samples (0.6 -> ~0.2 post-deadzone -> ~0.05 -> 0.0) must emit ZERO WorldMovement
        //    while the free right stick turns IMMEDIATELY!
        stick.SetFocus(ControlFocus.Screen, input, ownerName: "the command ring");
        stick.BeginUpdate(Step60);
        stick.Consume(input, [Axis(ControllerAxis.Axis1, -1f), Axis(ControllerAxis.Axis2, 0f)], consumeInterval: true);
        stick.SetFocus(ControlFocus.World, input);
        Assert.True(stick.MoveStickLatched);
        Assert.False(stick.LookStickLatched);

        // Intermediate returning samples (raw -0.36 with 0.20 deadzone -> ~0.20 post-deadzone, raw -0.24 -> ~0.05):
        foreach (float rawAxis in (float[])[-0.7f, -0.36f, -0.24f])
        {
            stick.BeginUpdate(Step60);
            StickFrame f = stick.Consume(input, [Axis(ControllerAxis.Axis1, rawAxis), Axis(ControllerAxis.Axis2, 0.7f)], consumeInterval: true);
            Assert.True(f.Raw.Movement.Length() > 0.01f, $"Expected non-zero raw post-deadzone sample for {rawAxis}");
            Assert.Equal(Vector2.Zero, f.WorldMovement);
            Assert.True(f.StickLookRadians.X > 0f, "Free right stick must turn immediately during left stick release.");
            Assert.True(f.MoveLatched);
        }

        // Reach Engine rest (0): latch clears cleanly and fresh gentle input then works.
        stick.BeginUpdate(Step60);
        StickFrame atRest = stick.Consume(input, [Axis(ControllerAxis.Axis1, 0f), Axis(ControllerAxis.Axis2, 0f)], consumeInterval: true);
        Assert.False(atRest.MoveLatched);
        stick.BeginUpdate(Step60);
        StickFrame freshWalk = stick.Consume(input, [Axis(ControllerAxis.Axis1, -0.36f)], consumeInterval: true);
        Assert.True(freshWalk.WorldMovement.Y > 0.1f);

        // 2. Right stick spring-back after closing screen also leaks ZERO turn while free left stick walks immediately.
        stick.SetFocus(ControlFocus.Screen, input, ownerName: "the command ring");
        stick.BeginUpdate(Step60);
        stick.Consume(input, [Axis(ControllerAxis.Axis1, 0f), Axis(ControllerAxis.Axis2, 0.95f)], consumeInterval: true);
        stick.SetFocus(ControlFocus.World, input);
        Assert.False(stick.MoveStickLatched);
        Assert.True(stick.LookStickLatched);

        stick.BeginUpdate(Step60);
        StickFrame lookSpringBack = stick.Consume(input, [Axis(ControllerAxis.Axis1, -0.8f), Axis(ControllerAxis.Axis2, 0.36f)], consumeInterval: true);
        Assert.Equal(Vector2.Zero, lookSpringBack.StickLookRadians);
        Assert.True(lookSpringBack.WorldMovement.Y > 0.5f);
        Assert.True(lookSpringBack.LookLatched);

        // Clear look stick to rest.
        stick.BeginUpdate(Step60);
        stick.Consume(input, [Axis(ControllerAxis.Axis1, 0f), Axis(ControllerAxis.Axis2, 0f)], consumeInterval: true);
        Assert.False(stick.LookStickLatched);

        // 3. Small held deflection below RestThreshold (0.20 < 0.35) when closing screen STILL latches until rest or fresh push >= 0.35.
        stick.SetFocus(ControlFocus.Screen, input, ownerName: "the pack");
        stick.BeginUpdate(Step60);
        StickFrame smallInScreen = stick.Consume(input, [Axis(ControllerAxis.Axis1, -0.36f)], consumeInterval: true);
        Assert.InRange(smallInScreen.Raw.Movement.Length(), 0.1f, 0.32f);
        stick.SetFocus(ControlFocus.World, input);
        Assert.True(stick.MoveStickLatched);
        stick.BeginUpdate(Step60);
        StickFrame stillSmall = stick.Consume(input, [Axis(ControllerAxis.Axis1, -0.36f)], consumeInterval: true);
        Assert.Equal(Vector2.Zero, stillSmall.WorldMovement);

        // Fresh intentional push past RestThreshold (after entering Returning) unlocks intentionally.
        stick.BeginUpdate(Step60);
        StickFrame intentional = stick.Consume(input, [Axis(ControllerAxis.Axis1, -0.85f)], consumeInterval: true);
        Assert.False(intentional.MoveLatched);
        Assert.True(intentional.WorldMovement.Y > 0.6f);

        // 4. RestThreshold == 0f: centered stick never latches forever; held stick unlocks at Engine rest (0).
        StickControl zeroThreshold = new(new StickTuning { RestThreshold = 0f });
        zeroThreshold.SetFocus(ControlFocus.Screen, input, ownerName: "the pack");
        zeroThreshold.BeginUpdate(Step60);
        zeroThreshold.Consume(input, [Axis(ControllerAxis.Axis1, 0f)], consumeInterval: true);
        zeroThreshold.SetFocus(ControlFocus.World, input);
        Assert.False(zeroThreshold.MoveStickLatched);

        zeroThreshold.SetFocus(ControlFocus.Screen, input, ownerName: "the pack");
        zeroThreshold.BeginUpdate(Step60);
        zeroThreshold.Consume(input, [Axis(ControllerAxis.Axis1, -0.8f)], consumeInterval: true);
        zeroThreshold.SetFocus(ControlFocus.World, input);
        Assert.True(zeroThreshold.MoveStickLatched);
        zeroThreshold.BeginUpdate(Step60);
        Assert.Equal(Vector2.Zero, zeroThreshold.Consume(input, [Axis(ControllerAxis.Axis1, -0.36f)], consumeInterval: true).WorldMovement);
        zeroThreshold.BeginUpdate(Step60);
        Assert.False(zeroThreshold.Consume(input, [Axis(ControllerAxis.Axis1, 0f)], consumeInterval: true).MoveLatched);
    });

    private static ProductInputEvent Axis(ControllerAxis axis, float value) =>
        new() { Kind = InputEventKind.ControllerAxis, ControllerAxis = axis, X = value };

    private static void WithEngine(Action<IEngineContext> run)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(run);
    }
}
