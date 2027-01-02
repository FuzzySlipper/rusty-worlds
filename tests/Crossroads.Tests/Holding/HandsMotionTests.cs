using System.Numerics;
using Crossroads.Holding;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Holding;
using RustyWorlds.Moving;
using RustyWorlds.Playing;
using ActorHands = RustyWorlds.Actors.Hands;

namespace Crossroads.Tests.Holding;

/// <summary>
/// Crossroads proof for #13171 and #13172 in scene <c>hands</c> (the one scene opting into the live feel sliders while
/// every other scene stays off / unchanged): walking corridor, sprinting, solid obstruction wall-stop, 3-step landing ledge,
/// two-handed staff &amp; support-hand rifle, aim/crouch/swing calming, 20 Hz vs 60 Hz equal-distance parity, held world and
/// camera cut, sway/blow feel OFF vs ON vs hidden for identical gaze/hits/contacts/world time, solid vs loose vs air vs
/// flesh vs guard vs ward vs hurt outcomes, per-hand independence, opt-in hitstop via PlayTime, reload non-replay, and
/// other scenes staying at zero motion.
/// </summary>
public sealed class HandsMotionTests
{
    private const float Tick60 = 1f / 60f;

    [Fact]
    public void Walk_sprint_wall_stop_crouch_aim_and_step_landing_work_in_hands_with_two_handed_staff() =>
        Loaded.Play("hands", stage =>
        {
            HoldingScene scene = (HoldingScene)stage.Scene;
            HoldingGame game = scene.Game;

            // Default in hands starts small (gentle) with hitstop at 0.
            Assert.Equal(MotionAmounts.Gentle, game.Motion.Amounts);
            Assert.Equal(0f, game.Motion.Amounts.HitstopScale);

            // Equip two-handed staff so weapon + both hands move together.
            Assert.Null(stage.Ask(new("equip", HoldingGame.Staff)));
            for (int i = 0; i < 40; i++) stage.Step(default, Tick60);
            Assert.Equal(HoldingGame.Staff, game.Hands.ReadyOf(ActorHands.Right));

            // 1. Walk along the east straight corridor (x = 3.2, z = 4.5 facing -Z).
            stage.Player.Place(new(3.2f, 0f, 4.5f), 0f, onFloor: true);
            game.CutMotion();
            float walkEyePeak = 0f, walkHandPeak = 0f;
            FpsInputFrame forward = new FpsInputFrame { Movement = new Vector2(0f, 1f) };
            for (int i = 0; i < 45; i++)
            {
                stage.Step(forward, Tick60);
                scene.Publish();
                walkEyePeak = MathF.Max(walkEyePeak, game.Motion.ViewOffset.LocalPosition.Length());
                walkHandPeak = MathF.Max(walkHandPeak, game.Motion.RightHand.Position.Length());
            }
            Assert.True(game.Motion.GaitDistance > 2.0f);
            Assert.True(walkEyePeak > 0.002f, $"Expected gentle eye bob while walking, got {walkEyePeak}");
            Assert.True(walkHandPeak > 0.002f, $"Expected gentle hand sway while walking, got {walkHandPeak}");

            // 2. Sprint along the corridor: larger motion than walking.
            stage.Player.Sprint(true);
            float sprintHandPeak = 0f;
            for (int i = 0; i < 35; i++)
            {
                stage.Step(forward, Tick60);
                scene.Publish();
                sprintHandPeak = MathF.Max(sprintHandPeak, game.Motion.RightHand.Position.Length());
            }
            Assert.True(sprintHandPeak > walkHandPeak * 1.15f, $"Expected sprint sway ({sprintHandPeak}) > walk ({walkHandPeak})");
            stage.Player.Sprint(false);

            // 3. Push straight into the north solid obstruction pillar: blocked -> ZERO gait distance added!
            stage.Player.Place(new(3.4f, 0f, -4.75f), 0f, onFloor: true);
            game.CutMotion();
            for (int i = 0; i < 20; i++) stage.Step(forward, Tick60); // reach wall contact
            float gaitAtWall = game.Motion.GaitDistance;
            for (int i = 0; i < 30; i++) stage.Step(forward, Tick60);
            Assert.Equal(gaitAtWall, game.Motion.GaitDistance, 0.02f);

            // 4. Aim steady & crouch calm hand sway without altering authoritative Gaze.
            stage.Player.Place(new(3.2f, 0f, 4.5f), 0f, onFloor: true);
            game.CutMotion();
            game.Aiming = true;
            stage.Player.Crouch(true);
            float calmedHandPeak = 0f;
            for (int i = 0; i < 45; i++)
            {
                stage.Step(forward, Tick60);
                calmedHandPeak = MathF.Max(calmedHandPeak, game.Motion.RightHand.Position.Length());
            }
            Assert.True(calmedHandPeak < walkHandPeak * 0.45f, $"Expected aimed+crouched sway ({calmedHandPeak}) << walk ({walkHandPeak})");
            game.Aiming = false;
            stage.Player.Crouch(false);
            for (int i = 0; i < 10; i++) stage.Step(default, Tick60);

            // 5. Walk off the 0.84 m east landing platform onto the floor: single shared landing dip!
            stage.Player.Place(new(5.4f, 0.84f, -0.65f), 0f, onFloor: true);
            game.CutMotion();
            long landingsBefore = game.Motion.LandingCount;
            float eyeDip = 0f, handDip = 0f;
            for (int i = 0; i < 45; i++)
            {
                stage.Step(i < 12 ? forward : default, Tick60);
                scene.Publish();
                eyeDip = MathF.Min(eyeDip, game.Motion.ViewOffset.LocalPosition.Y);
                handDip = MathF.Min(handDip, game.Motion.RightHand.Position.Y);
            }
            Assert.Equal(landingsBefore + 1, game.Motion.LandingCount);
            Assert.True(eyeDip < -0.002f, $"Expected eye dip on landing from platform, got {eyeDip}");
            Assert.True(handDip < -0.002f, $"Expected hand dip on landing from platform, got {handDip}");
        });

    [Fact]
    public void Equal_distance_across_update_rates_held_world_and_camera_cut_stay_aligned() =>
        Loaded.Play("hands", stage =>
        {
            HoldingScene scene = (HoldingScene)stage.Scene;
            HoldingGame game = scene.Game;
            game.Motion.Amounts = new MotionAmounts { EyeBob = 1f, HandSway = 1f, LandingDip = 1f };

            (float Distance, ViewOffset View, HandOffset Right) WalkAt(int hz)
            {
                stage.Player.Place(new(3.2f, 0f, 4.5f), 0f, onFloor: true);
                game.CutMotion();
                float startDist = game.Motion.GaitDistance;
                float dt = 1f / hz;
                FpsInputFrame fwd = new FpsInputFrame { Movement = new Vector2(0f, 1f) };
                int steps = (int)MathF.Round(0.75f * hz);
                for (int i = 0; i < steps; i++)
                    stage.Step(fwd, dt);
                return (game.Motion.GaitDistance - startDist, game.Motion.ViewOffset, game.Motion.RightHand);
            }

            var at20 = WalkAt(20);
            var at60 = WalkAt(60);
            Assert.Equal(at60.Distance, at20.Distance, 0.15f);
            Assert.Equal(at60.View.LocalPosition.X, at20.View.LocalPosition.X, 0.006f);
            Assert.Equal(at60.Right.Position.X, at20.Right.Position.X, 0.008f);

            // Held world (zero-step redraws) keeps visual offsets completely still and replays nothing.
            ViewOffset heldView = game.Motion.ViewOffset;
            HandOffset heldHand = game.Motion.RightHand;
            long cuesBefore = game.Motion.CueCount;
            for (int i = 0; i < 6; i++)
            {
                game.Step(0f, stage.Player.Feet);
                scene.Publish();
            }
            Assert.Equal(heldView, game.Motion.ViewOffset);
            Assert.Equal(heldHand, game.Motion.RightHand);
            Assert.Equal(cuesBefore, game.Motion.CueCount);

            // Camera cut via FlyingView lift and return clears motion cleanly without phase jump.
            stage.View.Lift();
            stage.Read([], 0f);
            stage.View.Return();
            stage.Read([], 0f);
            Assert.Equal(ViewOffset.None, game.Motion.ViewOffset);
            Assert.Equal(HandOffset.None, game.Motion.RightHand);
        });

    [Fact]
    public void Motion_off_vs_on_vs_hidden_preserve_exact_gaze_hits_contacts_and_world_time_and_cover_all_blow_outcomes()
    {
        (Gaze Gaze, int Hits, float LastContact, int Sounded, double Now, int Contacts) RunSequence(MotionAmounts amounts, bool hideView)
        {
            (Gaze Gaze, int Hits, float LastContact, int Sounded, double Now, int Contacts) res = default;
            Loaded.Play("hands", stage =>
            {
                HoldingScene scene = (HoldingScene)stage.Scene;
                HoldingGame game = scene.Game;
                game.Motion.Amounts = amounts;
                game.HideView = hideView;

                // 1. Blade hit on near post (HitFlesh, Right hand).
                stage.Player.LookAt(HoldingGame.TargetStart + Vector3.UnitY * 1.2f);
                Assert.Null(game.BeginStrike());
                for (int i = 0; i < 36; i++) { stage.Step(default, Tick60); scene.Publish(); }

                // 2. Heavy staff hit on near post (HitFlesh, Both hands).
                Assert.Null(stage.Ask(new("equip", HoldingGame.Staff)));
                for (int i = 0; i < 45; i++) { stage.Step(default, Tick60); scene.Publish(); }
                Assert.Null(game.BeginStrike());
                for (int i = 0; i < 48; i++) { stage.Step(default, Tick60); scene.Publish(); }

                // 3. Rifle shot on 5 m far post (Fired, Both hands) + Left bolt (Fired, Left hand).
                Assert.Null(stage.Ask(new("equip", HoldingGame.Rifle)));
                for (int i = 0; i < 45; i++) { stage.Step(default, Tick60); scene.Publish(); }
                stage.Player.LookAt(HoldingGame.FarTargetStart + Vector3.UnitY * 1.2f);
                Assert.Null(game.BeginStrike());
                for (int i = 0; i < 40; i++) { stage.Step(default, Tick60); scene.Publish(); }
                Assert.Null(game.BeginBolt());
                for (int i = 0; i < 45; i++) { stage.Step(default, Tick60); scene.Publish(); }

                res = (stage.Player.Gaze, game.TotalHits, game.LastContactAt, game.Sounded, game.Now, game.Contacts.Count);
            });
            return res;
        }

        var off = RunSequence(MotionAmounts.None, hideView: false);
        var on = RunSequence(MotionAmounts.Gentle, hideView: false);
        var hidden = RunSequence(MotionAmounts.Gentle, hideView: true);

        Assert.Equal(4, off.Hits);
        Assert.Equal(off, on);
        Assert.Equal(off, hidden);

        // Now verify distinct outcomes (air, loose crate, solid wall, guard block, ward absorb, hurt), per-hand independence,
        // opt-in hitstop via PlayTime, and non-replay after save/reload.
        Loaded.Play("hands", stage =>
        {
            HoldingScene scene = (HoldingScene)stage.Scene;
            HoldingGame game = scene.Game;
            game.Motion.Amounts = new MotionAmounts { ViewBlow = 1f, HandBlow = 1f, HitstopScale = 0f };

            // Air miss (facing open space east).
            stage.Player.Place(new(0f, 0f, 4.0f), 90f, onFloor: true);
            stage.Look();
            Assert.Null(game.BeginStrike());
            for (int i = 0; i < 45; i++) stage.Step(default, Tick60);
            Assert.Equal(BlowOutcome.SwingAir, game.Motion.LastCue?.Outcome);
            Assert.Equal(1d, stage.Play.Speed);

            // Loose crate hit vs solid wall hit (stand west of the crate so near post at (-0.85, 0, 0.95) is out of reach).
            stage.Player.Place(new(-4.2f, 0f, 1.55f), 0f, onFloor: true);
            stage.Player.LookAt(HoldingGame.LooseCrateCentre);
            stage.Look();
            Assert.Null(game.BeginStrike());
            float loosePeak = 0f;
            for (int i = 0; i < 45; i++)
            {
                stage.Step(default, Tick60);
                loosePeak = MathF.Max(loosePeak, game.Motion.RightHand.Position.Length());
            }
            Assert.Equal(BlowOutcome.HitLoose, game.Motion.LastCue?.Outcome);

            stage.Player.Place(new(3.4f, 0f, -4.3f), 0f, onFloor: true);
            stage.Player.LookAt(HoldingGame.ObstructionCentre);
            stage.Look();
            Assert.Null(game.BeginStrike());
            float solidPeak = 0f;
            for (int i = 0; i < 45; i++)
            {
                stage.Step(default, Tick60);
                solidPeak = MathF.Max(solidPeak, game.Motion.RightHand.Position.Length());
            }
            Assert.Equal(BlowOutcome.HitSolid, game.Motion.LastCue?.Outcome);
            Assert.True(solidPeak > loosePeak, $"Expected solid wall jolt ({solidPeak}) > loose crate ({loosePeak})");

            // Independent left-hand bolt moves ONLY left hand (right hand stays still).
            for (int i = 0; i < 40; i++) stage.Step(default, Tick60); // settle springs
            Assert.Equal(HandOffset.None, game.Motion.RightHand);
            Assert.Null(game.BeginBolt());
            float rightDuringBolt = 0f, leftDuringBolt = 0f;
            for (int i = 0; i < 30; i++)
            {
                stage.Step(default, Tick60);
                rightDuringBolt = MathF.Max(rightDuringBolt, game.Motion.RightHand.Position.Length());
                leftDuringBolt = MathF.Max(leftDuringBolt, game.Motion.LeftHand.Position.Length());
            }
            Assert.Equal(BlowOutcome.Fired, game.Motion.LastCue?.Outcome);
            Assert.Equal(ActorHands.Left, game.Motion.LastCue?.Hand);
            Assert.Equal(0f, rightDuringBolt, 4);
            Assert.True(leftDuringBolt > 0.005f, $"Expected left-hand jolt on bolt, got {leftDuringBolt}");

            // Sparring dummy: right-hand guard -> Blocked (Right); left-hand ward -> Blocked (Left); unblocked -> Hurt (Both).
            stage.Player.Place(HoldingGame.PlayerStart, 0f, onFloor: true);
            stage.Player.LookAt(HoldingGame.TargetStart + Vector3.UnitY * 1.2f);
            Assert.Null(stage.Ask(new("dummy")));
            game.SetGuard(true);
            for (int i = 0; i < 160 && game.Motion.LastCue?.Outcome != BlowOutcome.Blocked; i++)
                stage.Step(default, Tick60);
            Assert.Equal(BlowOutcome.Blocked, game.Motion.LastCue?.Outcome);
            Assert.Equal(ActorHands.Right, game.Motion.LastCue?.Hand);

            game.SetGuard(false);
            Assert.Null(game.ToggleWard());
            for (int i = 0; i < 280 && !(game.Motion.LastCue?.Outcome == BlowOutcome.Blocked && game.Motion.LastCue?.Hand == ActorHands.Left); i++)
                stage.Step(default, Tick60);
            Assert.Equal(BlowOutcome.Blocked, game.Motion.LastCue?.Outcome);
            Assert.Equal(ActorHands.Left, game.Motion.LastCue?.Hand);

            Assert.Null(game.ToggleWard());
            for (int i = 0; i < 280 && game.Motion.LastCue?.Outcome != BlowOutcome.Hurt; i++)
                stage.Step(default, Tick60);
            Assert.Equal(BlowOutcome.Hurt, game.Motion.LastCue?.Outcome);
            Assert.Equal(ActorHands.Both, game.Motion.LastCue?.Hand);
            Assert.True(game.Motion.LastCue?.LocalDirection.Z > 0.5f);
            Assert.Null(stage.Ask(new("dummy")));

            // Opt-in hitstop via PlayTime.Changes slows world speed briefly on heavy staff hit and returns to 1.0 cleanly.
            game.Motion.Amounts = game.Motion.Amounts with { HitstopScale = 1f };
            Assert.Null(stage.Ask(new("equip", HoldingGame.Staff)));
            for (int i = 0; i < 45; i++) stage.Step(default, Tick60);
            stage.Player.LookAt(HoldingGame.TargetStart + Vector3.UnitY * 1.2f);
            Assert.Null(game.BeginStrike());
            bool sawSlow = false;
            for (int i = 0; i < 45; i++)
            {
                stage.Step(default, Tick60);
                if (stage.Play.Speed < 0.99d) sawSlow = true;
            }
            Assert.True(sawSlow, "Expected opt-in hitstop to slow PlayTime.Speed briefly on heavy staff hit.");
            Assert.Equal(1d, stage.Play.Speed);

            // Save & reload never replays the last blow.
            Assert.Null(stage.Ask(new("save")));
            Assert.Null(stage.Ask(new("reload")));
            HoldingGame reloaded = ((HoldingScene)stage.Scene).Game;
            Assert.Equal(0, reloaded.Motion.CueCount);
            Assert.Equal(ViewOffset.None, reloaded.Motion.ViewOffset);
            Assert.Equal(HandOffset.None, reloaded.Motion.RightHand);
        });
    }

    [Fact]
    public void Other_scenes_including_ring_and_street_stay_at_zero_motion_and_feel_debug_controls_work()
    {
        foreach (string other in (string[])["ring", "street", "water"])
        {
            Loaded.Play(other, stage =>
            {
                FpsInputFrame fwd = new FpsInputFrame { Movement = new Vector2(0f, 1f) };
                for (int i = 0; i < 20; i++)
                {
                    stage.Step(fwd, Tick60);
                    Assert.Equal(ViewOffset.None, stage.Scene.ViewOffset);
                }
            });
        }

        // Verify Developer -> "Hands & view feel" page and feel.* commands work end-to-end.
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using CrossroadsProduct product = new(engine);
            Window window = new(engine, product, atOnce: 1);
            product.Start();
            window.Start("hands");
            HoldingScene scene = (HoldingScene)product.Stage.Scene;
            Assert.Contains(scene.Pages, p => p.Name == "feel" && p.Title == "Hands & view feel");
            Assert.Equal(DebugCommandStatus.Success, product.FeelDebug.Preset("off").Status);
            Assert.Equal(MotionAmounts.None, scene.Game.Motion.Amounts);
            Assert.Equal(DebugCommandStatus.Success, product.FeelDebug.SetAmount("eye", "0.4").Status);
            Assert.Equal(0.4f, scene.Game.Motion.Amounts.EyeBob, 3);
            Assert.Equal(DebugCommandStatus.Success, product.FeelDebug.Preset("gentle").Status);
            Assert.Equal(MotionAmounts.Gentle, scene.Game.Motion.Amounts);
        });
    }

    [Fact]
    public void Crosshair_holds_mid_stride_and_mid_blow_jolt_camera_motion_zero_zeroes_view_only_and_waiting_world_freezes_phase()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using CrossroadsProduct product = new(engine);
            Window window = new(engine, product, atOnce: 1);
            product.Start();
            window.Start("hands");
            Stage stage = product.Stage;
            HoldingScene scene = (HoldingScene)stage.Scene;
            HoldingGame game = scene.Game;
            stage.Play.Waits = false;
            game.Motion.Amounts = new MotionAmounts
            {
                EyeBob = 1f,
                HandSway = 1f,
                LandingDip = 1f,
                IdleBreath = 1f,
                ViewBlow = 1f,
                HandBlow = 1f,
            };

            // 1. Mid-stride crosshair rule: walk straight toward far-post (5 m) with max eye bob and fire rifle mid-stride.
            Assert.Null(stage.Ask(new("equip", HoldingGame.Rifle)));
            window.Update(45);
            stage.Player.Place(new(0.85f, 0f, 3.6f), 0f, onFloor: true);
            stage.Player.LookAt(HoldingGame.FarTargetStart + Vector3.UnitY * 1.2f);
            window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyW, Edge = InputEdge.Pressed });
            window.Update(14);
            Assert.True(game.Motion.ViewOffset.LocalPosition.Length() > 0.005f, "Expected active mid-stride eye bob");
            stage.Player.LookAt(HoldingGame.FarTargetStart + Vector3.UnitY * 1.2f);
            int hitsBeforeStrideShot = game.TotalHits;
            Assert.Null(game.BeginStrike());
            window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyW, Edge = InputEdge.Released });
            window.Update(35);
            Assert.Equal(hitsBeforeStrideShot + 1, game.TotalHits);

            // 2. Mid-heavy-jolt crosshair rule: reload rifle, inject heavy incoming view jolt (roll + shift), then fire rifle right at peak jolt.
            Assert.Null(stage.Ask(new("prime")));
            window.Update(120);
            stage.Player.Place(HoldingGame.PlayerStart, 0f, onFloor: true);
            stage.Player.LookAt(HoldingGame.FarTargetStart + Vector3.UnitY * 1.2f);
            Gaze steadyGaze = stage.Player.Gaze;
            game.Motion.Trigger(new BlowCue(BlowOutcome.Hurt, ActorHands.None, new(1f, 0f, 0f), Weight: 1.5f));
            window.Update(2);
            Assert.NotEqual(ViewOffset.None, game.Motion.ViewOffset);
            Assert.True(MathF.Abs(game.Motion.ViewOffset.RollDegrees) > 0.2f);
            Assert.Equal(steadyGaze, stage.Player.Gaze);
            int hitsBeforeJoltShot = game.TotalHits;
            Assert.Null(game.BeginStrike());
            window.Update(35);
            Assert.Equal(hitsBeforeJoltShot + 1, game.TotalHits);

            // 3. Engine CameraMotion == 0 zeroes ALL drawn view motion (eye bob, landing dip, view blow jolt) while hands stay active.
            engine.PlayerOptions.Change(new PlayerOptionChangeRequest("cameraMotion", "0"));
            window.Update(2);
            Assert.Equal(0f, stage.Player.Input.CameraMotion, 4);

            game.Motion.Trigger(new BlowCue(BlowOutcome.Hurt, ActorHands.Both, new(1f, 0f, 0f), Weight: 1.5f));
            window.Update(2);
            Assert.NotEqual(ViewOffset.None, game.Motion.ViewOffset);
            Assert.True(game.Motion.RightHand.Position.Length() > 0.005f);
            CameraPose drawnAtZero = stage.Player.View.DrawnPose(stage.Player.Gaze, game.Motion.ViewOffset, stage.Player.Input.CameraMotion, clearance: default, worldHeld: false, out double rollAtZero);
            Assert.Equal(stage.Player.Gaze.Eyes, drawnAtZero.Position);
            Assert.Equal(stage.Player.YawDegrees, drawnAtZero.YawDegrees);
            Assert.Equal(stage.Player.PitchDegrees, drawnAtZero.PitchDegrees);
            Assert.Equal(0d, rollAtZero);
            engine.PlayerOptions.Change(new PlayerOptionChangeRequest("cameraMotion", "100"));
            window.Update(2);

            // 4. Climbing the 3-step east stairs stays grounded (zero landing dips); stepping off the 0.84 m ledge lands once.
            stage.Player.Place(new(5.45f, 0f, 4.2f), 0f, onFloor: true);
            game.CutMotion();
            long landingsBeforeStairs = game.Motion.LandingCount;
            window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyW, Edge = InputEdge.Pressed });
            window.Update(45);
            window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyW, Edge = InputEdge.Released });
            window.Update(5);
            Assert.True(stage.Player.Feet.Y > 0.75f, $"Expected player atop 0.84 m stairs, got y={stage.Player.Feet.Y}");
            Assert.Equal(landingsBeforeStairs, game.Motion.LandingCount);

            // 5. Waiting/held world (Play.Waits = true, Rate == 0): walking wakes it, stopping returns Rate to 0,
            //    and pausing mid-stride freezes non-zero gait sway at exact phase while host-time look still responds.
            stage.Player.Place(new(3.2f, 0f, 4.5f), 0f, onFloor: true);
            game.CutMotion();
            stage.Play.Waits = true;
            window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyW, Edge = InputEdge.Pressed });
            window.Update(16);
            Assert.True(game.Motion.ViewOffset.LocalPosition.Length() > 0.005f, "Expected mid-stride eye bob before pause");
            Assert.True(game.Motion.RightHand.Position.Length() > 0.005f, "Expected mid-stride hand sway before pause");
            window.Tap(KeyboardControl.KeyP);
            window.Update(2);
            Assert.Equal(0d, window.Rate);

            float frozenGait = game.Motion.GaitDistance;
            ViewOffset frozenView = game.Motion.ViewOffset;
            HandOffset frozenRight = game.Motion.RightHand;
            float yawBeforeWait = stage.Player.YawDegrees;
            for (int i = 0; i < 12; i++)
                window.Send(new ProductInputEvent { Kind = InputEventKind.PointerDelta, X = 12f });
            Assert.NotEqual(yawBeforeWait, stage.Player.YawDegrees);
            Assert.Equal(frozenGait, game.Motion.GaitDistance);
            Assert.Equal(frozenView, game.Motion.ViewOffset);
            Assert.Equal(frozenRight, game.Motion.RightHand);

            // Unpausing and walking resumes smoothly from the exact frozen phase without resetting or jumping.
            window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyW, Edge = InputEdge.Released });
            window.Tap(KeyboardControl.KeyP);
            window.Update(1);
            window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyW, Edge = InputEdge.Pressed });
            window.Update(2);
            float resumedGait = game.Motion.GaitDistance;
            window.Send(new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyW, Edge = InputEdge.Released });
            for (int i = 0; i < 30 && window.Rate > 0d; i++) window.Update(1);
            Assert.Equal(0d, window.Rate);
            Assert.InRange(resumedGait - frozenGait, 0.01f, 0.35f);
        });
    }

    [Fact]
    public void Reload_during_recovery_emits_no_second_cue_while_unresolved_windup_resolves_once_and_turning_cannot_redirect_swing_feedback() =>
        Loaded.Play("hands", stage =>
        {
            HoldingGame Game() => ((HoldingScene)stage.Scene).Game;

            // 1. Save during RECOVERY after hitting the solid north pillar -> reload -> stepping through remaining recovery
            //    emits zero cues, zero flashes and zero hitstop (R13171-1).
            Game().Motion.Amounts = new MotionAmounts { ViewBlow = 1f, HandBlow = 1f, HitstopScale = 1f };
            stage.Player.Place(new(3.4f, 0f, -4.3f), 0f, onFloor: true);
            stage.Player.LookAt(HoldingGame.ObstructionCentre);
            stage.Look();
            Assert.Null(Game().BeginStrike());
            // Advance ~0.40 s: past blade wind-up (0.25 s) + strike (0.05 s) into Recovery (0.30..0.65 s).
            for (int i = 0; i < 24; i++) stage.Step(default, Tick60);
            Assert.Equal(BlowOutcome.HitSolid, Game().Motion.LastCue?.Outcome);
            Assert.Equal(RustyWorlds.Actors.DoingIs.Recovery, Game().PlayerDoing.Of(ActorHands.Right).Is);

            Assert.Null(stage.Ask(new("save")));
            Assert.Null(stage.Ask(new("reload")));
            Game().Motion.Amounts = new MotionAmounts { ViewBlow = 1f, HandBlow = 1f, HitstopScale = 1f };
            Assert.Equal(RustyWorlds.Actors.DoingIs.Recovery, Game().PlayerDoing.Of(ActorHands.Right).Is);
            for (int i = 0; i < 30; i++)
            {
                stage.Step(default, Tick60);
                Assert.Equal(1d, stage.Play.Speed);
            }
            Assert.Equal(0, Game().Motion.CueCount);
            Assert.Empty(Game().Flashes);
            Assert.Equal(ViewOffset.None, Game().Motion.ViewOffset);
            Assert.Equal(HandOffset.None, Game().Motion.RightHand);

            // 2. Save during RECOVERY after hitting the near post (HitFlesh) -> reload -> stepping through recovery emits
            //    zero cues (no spurious SwingAir) and zero flashes.
            stage.Player.Place(HoldingGame.PlayerStart, 0f, onFloor: true);
            stage.Player.LookAt(HoldingGame.TargetStart + Vector3.UnitY * 1.2f);
            stage.Look();
            Assert.Null(Game().BeginStrike());
            for (int i = 0; i < 24; i++) stage.Step(default, Tick60);
            Assert.Equal(BlowOutcome.HitFlesh, Game().Motion.LastCue?.Outcome);
            Assert.Equal(RustyWorlds.Actors.DoingIs.Recovery, Game().PlayerDoing.Of(ActorHands.Right).Is);

            Assert.Null(stage.Ask(new("save")));
            Assert.Null(stage.Ask(new("reload")));
            Game().Motion.Amounts = new MotionAmounts { ViewBlow = 1f, HandBlow = 1f, HitstopScale = 1f };
            for (int i = 0; i < 30; i++)
            {
                stage.Step(default, Tick60);
                Assert.Equal(1d, stage.Play.Speed);
            }
            Assert.Equal(0, Game().Motion.CueCount);
            Assert.Empty(Game().Flashes);

            // 3. Save during unresolved WIND-UP (before contact) -> reload -> turning away does not redirect it, and it
            //    resolves exactly once at contact along the pre-save direction.
            stage.Player.Place(new(3.4f, 0f, -4.3f), 0f, onFloor: true);
            stage.Player.LookAt(HoldingGame.ObstructionCentre);
            stage.Look();
            Assert.Null(Game().BeginStrike());
            for (int i = 0; i < 7; i++) stage.Step(default, Tick60); // ~0.12 s, still in Warning
            Assert.Equal(RustyWorlds.Actors.DoingIs.Warning, Game().PlayerDoing.Of(ActorHands.Right).Is);
            Assert.Null(stage.Ask(new("save")));
            Assert.Null(stage.Ask(new("reload")));
            Game().Motion.Amounts = new MotionAmounts { ViewBlow = 1f, HandBlow = 1f, HitstopScale = 1f };
            // Turn away toward open space south after reload: saved swing direction still strikes the north pillar once!
            stage.Player.LookAt(new(3.4f, 1.4f, 4.0f));
            stage.Look();
            for (int i = 0; i < 40; i++) stage.Step(default, Tick60);
            Assert.Equal(1, Game().Motion.CueCount);
            Assert.Equal(BlowOutcome.HitSolid, Game().Motion.LastCue?.Outcome);

            // 4. Turning DURING a swing cannot redirect wall/crate feedback independently of Strikes.Begin (R13171-2):
            // 4a. Begin facing open lane south within reach of the north pillar, then turn toward the pillar mid-windup -> SwingAir, no hitstop.
            stage.Player.Place(new(3.4f, 0f, -4.3f), 180f, onFloor: true);
            stage.Player.LookAt(new(3.4f, 1.4f, 4.0f));
            stage.Look();
            long cuesBefore = Game().Motion.CueCount;
            Assert.Null(Game().BeginStrike());
            stage.Step(default, Tick60);
            stage.Player.LookAt(HoldingGame.ObstructionCentre);
            stage.Look();
            for (int i = 0; i < 45; i++)
            {
                stage.Step(default, Tick60);
                Assert.Equal(1d, stage.Play.Speed);
            }
            Assert.Equal(cuesBefore + 1, Game().Motion.CueCount);
            Assert.Equal(BlowOutcome.SwingAir, Game().Motion.LastCue?.Outcome);

            // 4b. Inverse: begin facing the north pillar, then turn away toward open space mid-windup -> HitSolid at contact timing (~0.25 s)!
            stage.Player.LookAt(HoldingGame.ObstructionCentre);
            stage.Look();
            cuesBefore = Game().Motion.CueCount;
            Assert.Null(Game().BeginStrike());
            stage.Step(default, Tick60);
            stage.Player.LookAt(new(3.4f, 1.4f, 4.0f));
            stage.Look();
            // Advance to exact contact window (16 frames * 1/60s = 0.267s, inside Blade WindUp 0.25s + Lasts 0.05s = Strike).
            for (int i = 0; i < 16; i++) stage.Step(default, Tick60);
            Assert.Equal(cuesBefore + 1, Game().Motion.CueCount);
            Assert.Equal(BlowOutcome.HitSolid, Game().Motion.LastCue?.Outcome);
            // Stepping through recovery emits no second cue.
            for (int i = 0; i < 30; i++) stage.Step(default, Tick60);
            Assert.Equal(cuesBefore + 1, Game().Motion.CueCount);

            // 4c. Same for loose crate: begin facing crate, turn away mid-windup -> HitLoose right at contact timing.
            stage.Player.Place(new(-4.2f, 0f, 1.55f), 0f, onFloor: true);
            stage.Player.LookAt(HoldingGame.LooseCrateCentre);
            stage.Look();
            cuesBefore = Game().Motion.CueCount;
            Assert.Null(Game().BeginStrike());
            stage.Step(default, Tick60);
            stage.Player.LookAt(new(-4.2f, 1.4f, -4.0f));
            stage.Look();
            for (int i = 0; i < 16; i++) stage.Step(default, Tick60);
            Assert.Equal(cuesBefore + 1, Game().Motion.CueCount);
            Assert.Equal(BlowOutcome.HitLoose, Game().Motion.LastCue?.Outcome);
            for (int i = 0; i < 30; i++) stage.Step(default, Tick60);
            Assert.Equal(cuesBefore + 1, Game().Motion.CueCount);
        });

    [Fact]
    public void A_blow_you_dont_stop_pushes_you_back_and_hands_and_eyes_lag_behind() => Loaded.Play("hands", stage =>
    {
        HoldingGame game = ((HoldingScene)stage.Scene).Game;
        game.Motion.Amounts = new MotionAmounts { ViewBlow = 1f, HandBlow = 1f };

        // The post pushes whoever doesn't guard, away from itself, and that is no walking.
        stage.Player.LookAt(HoldingGame.TargetStart + Vector3.UnitY * 1.2f);
        Vector3 stood = stage.Player.Feet, away = Vector3.Normalize(stood - HoldingGame.TargetStart);
        long steps = stage.Player.OnFoot.TotalSteps;
        Assert.Null(stage.Ask(new("dummy")));
        for (int i = 0; i < 160 && game.Motion.LastCue?.Outcome != BlowOutcome.Hurt; i++) stage.Step(default, Tick60);
        Assert.Equal(BlowOutcome.Hurt, game.Motion.LastCue?.Outcome);
        Assert.Null(stage.Ask(new("dummy")));
        for (int i = 0; i < 60; i++) stage.Step(default, Tick60);
        Assert.InRange(Vector3.Dot(stage.Player.Feet - stood, away), .3f, .4f);
        Assert.Equal(steps, stage.Player.OnFoot.TotalSteps);

        // A push alone, with no blow in it. They look north and are driven east, so hands and eyes stay behind to the left.
        (float Hand, float Eyes) Pushed(bool hidden)
        {
            stage.Player.Place(HoldingGame.PlayerStart, 0f, onFloor: true);
            stage.Look();
            game.CutMotion();
            game.HideView = hidden;
            long cues = game.Motion.CueCount;
            game.PlayerDoing.Takes(HitDoes.Jolt, new(.35f, 0f, 0f), new ReelValues());
            (float hand, float eyes) = (0f, 0f);
            for (int i = 0; i < 20; i++)
            {
                stage.Step(default, Tick60);
                if (MathF.Abs(game.Motion.RightHand.Position.X) > MathF.Abs(hand)) hand = game.Motion.RightHand.Position.X;
                if (MathF.Abs(game.Motion.ViewOffset.LocalPosition.X) > MathF.Abs(eyes)) eyes = game.Motion.ViewOffset.LocalPosition.X;
            }
            Assert.InRange(stage.Player.Feet.X - HoldingGame.PlayerStart.X, .3f, .36f);
            Assert.Equal(cues, game.Motion.CueCount);
            return (hand, eyes);
        }

        (float hand, float eyes) = Pushed(hidden: false);
        Assert.True(hand < -.005f, $"The hands should lag to the left, and went {hand}.");
        Assert.True(eyes < -.001f, $"The eyes should lag to the left, and went {eyes}.");
        // Hidden hands don't move, and the eyes do all the same.
        Assert.Equal((0f, eyes), Pushed(hidden: true));
    });
}
