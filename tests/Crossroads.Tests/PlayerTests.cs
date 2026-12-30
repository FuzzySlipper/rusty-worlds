using System.Numerics;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Moving;
using RustyWorlds.Walking;

namespace Crossroads.Tests;

public sealed class PlayerTests
{
    private const float Step = 1f / 60;
    private static readonly PlayerTuning Tuning = new();

    [Fact]
    public void Walking_forward_crosses_the_floor_and_stops_at_the_wall() => InTheRoom(player =>
    {
        Walk(player, forward: 1, seconds: 1);
        Assert.True(player.Grounded);
        Assert.InRange(player.Feet.Z, RoomScene.SpawnFeet.Z - Tuning.Speed - .1f, RoomScene.SpawnFeet.Z - Tuning.Speed / 2);

        Walk(player, forward: 1, seconds: 4);
        Assert.InRange(player.Feet.Z, -RoomScene.HalfSize + Tuning.Radius - .05f, -RoomScene.HalfSize + Tuning.Radius + .1f);
        Assert.InRange(player.Feet.Y, -.05f, .05f);
    });

    [Fact]
    public void Turning_right_makes_forward_lead_east() => InTheRoom(player =>
    {
        player.LookBy(90, 0);
        Walk(player, forward: 1, seconds: 1);
        Assert.True(player.Feet.X > Tuning.Speed / 2, $"feet at {player.Feet}");
        Assert.Equal(RoomScene.SpawnFeet.Z, player.Feet.Z, .05f);
    });

    [Fact]
    public void A_jump_leaves_the_floor_and_lands_on_it() => InTheRoom(player =>
    {
        Walk(player, forward: 0, seconds: .5f);
        player.Jump();
        float highest = 0;
        for (int i = 0; i < 60; i++)
        {
            player.Step(default, Step);
            highest = MathF.Max(highest, player.Feet.Y);
        }
        Assert.InRange(highest, .5f, 1.5f);
        Assert.True(player.Grounded);
    });

    /// <summary>
    /// Crouching lowers the head and leaves the feet where they are. Set down somewhere else they are crouched still, and stand
    /// there as they are: nobody falls, and nobody is pushed out of the floor (Dagger #10868).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Feet_stay_on_the_floor_whether_crouched_or_not(bool crouched) => InTheRoom(player =>
    {
        Walk(player, forward: 0, seconds: .5f);
        Vector3 feet = player.Feet, eyes = player.Eyes;
        player.Crouch(true);
        Walk(player, forward: 0, seconds: .5f);
        Assert.True(player.Crouched && player.Grounded);
        Assert.InRange(Vector3.Distance(feet, player.Feet), 0, .01f);
        Assert.Equal(Tuning.Height - Tuning.CrouchedHeight, eyes.Y - player.Eyes.Y, .01f);
        player.Crouch(crouched);
        Walk(player, forward: 0, seconds: .5f);
        Assert.Equal(crouched, player.Crouched);
        Assert.InRange(Vector3.Distance(feet, player.Feet), 0, .01f);

        player.Place(new(2, 0, 2), 0, onFloor: true);
        Assert.False(player.InTheAir);
        for (int i = 0; i < 30; i++)
        {
            Walk(player, forward: 0, seconds: Step);
            Assert.Equal((crouched, true), (player.Crouched, player.Grounded));
            Assert.InRange(Vector3.Distance(new(2, 0, 2), player.Feet), 0, .02f);
        }
    });

    /// <summary>
    /// Between two faces too steep to stand on they hang still, over the ground. That isn't in the air, or they were refused the jump that brings
    /// them out, and no time would stand still and nothing be saved while they hang there.
    /// </summary>
    [Fact]
    public void Stuck_between_steep_faces_they_can_jump_out() => InTheRoom((engine, room, player) =>
    {
        const float bottom = 20, bank = 1.3f, wall = 4;
        float run = 1 / MathF.Tan(65 * MathF.PI / 180);
        Vector2[] line = [new(-wall * run, wall), new(0, 0), new(bank * run, bank), new(12, bank)];
        Vector3[] corners = [.. line.SelectMany(at => new Vector3[] { new(at.X, bottom + at.Y, 5), new(at.X, bottom + at.Y, -5) })];
        Triangle[] faces = [.. Enumerable.Range(0, line.Length - 1).SelectMany(i => new Triangle[] { new((uint)i * 2, (uint)i * 2 + 2, (uint)i * 2 + 3), new((uint)i * 2, (uint)i * 2 + 3, (uint)i * 2 + 1) })];
        engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(room.Session, new[] { new StaticMeshAsset(1, 0, (uint)corners.Length, 0, (uint)faces.Length) },
            corners, faces, new[] { new StaticMeshInstance(2, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));

        player.Place(new(0, bottom + 2.5f, 0), 90);
        Assert.True(player.InTheAir);
        Walk(player, forward: 0, seconds: 2);
        Assert.Equal((false, false), (player.Grounded, player.InTheAir));
        Assert.InRange(player.Feet.Y, bottom + .1f, bottom + bank);

        player.Jump();
        Assert.True(player.InTheAir);
        Walk(player, forward: 1, seconds: 1);
        Assert.True(player.Grounded, $"feet at {player.Feet}");
        Assert.Equal(bottom + bank, player.Feet.Y, .05f);
    });

    /// <summary>
    /// Walking and crouching through a low opening, releasing crouch underneath, saving and returning, then emerging into room
    /// to stand: feet stay on the floor, size and eyes match the Engine's resolved stance, waiting for room keeps AboutTo false,
    /// and the stand happens on the exact step headroom clears.
    /// </summary>
    [Fact]
    public void Crouching_through_a_low_opening_survives_save_and_stands_when_clear()
    {
        PlayerTuning lowTuning = Tuning with { CrouchedSpeed = 2.4f, SprintSpeed = 7f };
        InTheRoom(lowTuning, (engine, room, player) =>
        {
            ReplaceBoxes(engine, room.Session,
            [
                (new(-10f, -1f, -10f), new(10f, 0f, 10f)),
                // Low opening 1.35 m high from z = -1 to z = -3.5.
                (new(-3f, 1.35f, -3.5f), new(3f, 3f, -1f)),
            ]);
            player.Place(new(0f, 0f, 1f), 0f, onFloor: true);

            // Crouch (held) and walk under the low opening.
            player.Crouch(true, fromHold: true);
            Walk(player, forward: 1f, seconds: 1.5f);
            Assert.True(player.Crouched);
            Assert.InRange(player.Feet.Z, -3.3f, -1.2f);
            Assert.Equal(new BodySize(lowTuning.Radius, lowTuning.CrouchedHeight), player.Size);
            Assert.Equal(lowTuning.CrouchedHeight - lowTuning.EyeBelowTop, player.Eyes.Y - player.Feet.Y, .01f);

            // Release crouch while underneath: Engine blocks standing, speed stays crouched, AboutTo clears.
            player.Crouch(false, fromHold: true);
            Walk(player, forward: 0f, seconds: Step);
            Assert.True(player.Crouched);
            Assert.True(player.LastStep.StandBlocked);
            Assert.True(player.StandWaits);
            Assert.False(player.AboutTo);

            // Save stance state + pose while underneath and return in a fresh PlayerBody.
            OnFootState saved = player.ReadOnFoot();
            Vector3 savedFeet = player.Feet;
            float savedYaw = player.YawDegrees;
            Assert.Equal(new OnFootState(CharacterStance.Crouched, StandWaits: true), saved);

            using FpsInput reloadedInput = new(engine, PlayerBody.Reads(lowTuning, []));
            using PlayerBody reloaded = new(engine, room.Session, lowTuning, reloadedInput);
            reloaded.Place(savedFeet, savedYaw, onFloor: true, crouched: saved.Stance == CharacterStance.Crouched);
            reloaded.RestoreOnFoot(saved);
            Assert.True(reloaded.Crouched);
            Assert.True(reloaded.StandWaits);
            Assert.False(reloaded.AboutTo);

            // Walk out into open room and inspect the exact transition step.
            int transitions = 0;
            FpsInputFrame forward = new(new Vector2(0f, 1f), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
            for (int i = 0; i < 180; i++)
            {
                Vector3 feetBefore = reloaded.Feet;
                reloaded.Step(forward, Step);
                if (reloaded.LastStep.StanceChanged)
                {
                    transitions++;
                    Assert.False(reloaded.Crouched);
                    Assert.False(reloaded.StandWaits);
                    Assert.Equal(new BodySize(lowTuning.Radius, lowTuning.Height), reloaded.Size);
                    Assert.Equal(lowTuning.Height - lowTuning.EyeBelowTop, reloaded.Eyes.Y - reloaded.Feet.Y, .01f);
                    Assert.InRange(reloaded.Feet.Y - feetBefore.Y, -.02f, .02f);
                }
            }
            Assert.Equal(1, transitions);
            Assert.False(reloaded.Crouched);
            Assert.False(reloaded.StandWaits);
        });
    }

    /// <summary>Holding forward into a solid wall earns no steps and no deliberate travel, with or without sprint.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(7.5f)]
    public void Pushing_against_a_solid_wall_earns_no_steps(float? sprintSpeed)
    {
        PlayerTuning tuning = Tuning with { SprintSpeed = sprintSpeed };
        InTheRoom(tuning, (_, _, player) =>
        {
            // Walk up to the north wall and settle against it.
            Walk(player, forward: 1f, seconds: 3.5f);
            long stepsAtWall = player.OnFoot.TotalSteps;
            Assert.True(stepsAtWall > 0);

            if (sprintSpeed is not null) player.Sprint(true);
            FpsInputFrame forward = new(new Vector2(0f, 1f), false, false, false, sprintSpeed is not null, false, false, Vector2.Zero, Vector2.Zero);
            for (int i = 0; i < 90; i++)
            {
                player.Step(forward, Step);
                Assert.Equal(0f, player.LastStep.Travelled);
                Assert.Equal(0, player.LastStep.StepsEarned);
                Assert.True(player.LastStep.Blocked);
                Assert.False(player.LastStep.Sprinting);
            }
            Assert.Equal(stepsAtWall, player.OnFoot.TotalSteps);
        });
    }

    /// <summary>A sideways shove or knockback moves the body without counting as walking steps or feeding the shove into the next step.</summary>
    [Fact]
    public void Sideways_shove_and_knockback_do_not_count_as_walking_steps() => InTheRoom(player =>
    {
        Walk(player, forward: 0f, seconds: .3f);
        long beforeSteps = player.OnFoot.TotalSteps;

        // One-step shove (Doing.Goes() style): moves once, zero deliberate travel, no residual velocity next step.
        float x0 = player.Feet.X;
        player.Step(default, Step, shove: new(.08f, 0f, 0f));
        Assert.True(player.Feet.X - x0 > .05f);
        Assert.True(player.LastStep.Shoved > .05f);
        Assert.Equal(0f, player.LastStep.Travelled);
        Assert.Equal(0, player.LastStep.StepsEarned);
        float x1 = player.Feet.X;

        player.Step(default, Step);
        Assert.Equal(x1, player.Feet.X, .001f);

        // Real knockback impulse: preserved across steps, earns zero steps.
        player.Step(default, Step, impulse: new(4f, 0f, 0f));
        Assert.Equal(0f, player.LastStep.Travelled);
        float x2 = player.Feet.X;
        player.Step(default, Step);
        Assert.True(player.Feet.X > x2 + .03f);
        Assert.Equal(0f, player.LastStep.Travelled);
        Assert.Equal(beforeSteps, player.OnFoot.TotalSteps);
    });

    /// <summary>Changing surface grip on a slope changes stopping distance, and disabling sprint ignores sprint requests.</summary>
    [Fact]
    public void Changing_grip_on_a_slope_and_disabling_sprint_follow_the_game_rules()
    {
        float MeasureSlopeSlide(SurfaceGrip grip, float? sprintSpeed)
        {
            float slide = 0f;
            PlayerTuning tuning = Tuning with { SprintSpeed = sprintSpeed };
            InTheRoom(tuning, (engine, room, player) =>
            {
                const float slope = .25f;
                Vector3[] vertices =
                [
                    new(-8f, 0f, 8f), new(8f, 0f, 8f), new(8f, 0f, 0f), new(-8f, 0f, 0f),
                    new(8f, 20f * slope, -20f), new(-8f, 20f * slope, -20f),
                ];
                Triangle[] triangles = [new(0, 1, 2), new(0, 2, 3), new(3, 2, 4), new(3, 4, 5)];
                engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(room.Session,
                    new[] { new StaticMeshAsset(1, 0, (uint)vertices.Length, 0, (uint)triangles.Length) },
                    vertices, triangles,
                    new[] { new StaticMeshInstance(1, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));
                player.Place(new(0f, .25f * slope + .05f, -1f), 0f, onFloor: true);
                player.Sprint(true);
                FpsInputFrame forward = new(new Vector2(0f, 1f), false, false, false, true, false, false, Vector2.Zero, Vector2.Zero);
                for (int i = 0; i < 60; i++) player.Step(forward, Step, grip: grip);
                if (sprintSpeed is null)
                {
                    Assert.False(player.LastStep.Sprinting);
                    Assert.InRange(player.LastStep.Speed, 1f, tuning.Speed + .2f);
                    if (grip == SurfaceGrip.Normal) Assert.InRange(player.LastStep.Speed, tuning.Speed - .3f, tuning.Speed + .2f);
                }
                else
                {
                    Assert.True(player.LastStep.Sprinting);
                    Assert.True(player.LastStep.Speed > tuning.Speed + 1f);
                }
                Vector3 release = player.Feet;
                for (int i = 0; i < 90; i++) player.Step(default, Step, grip: grip);
                slide = Vector2.Distance(new(release.X, release.Z), new(player.Feet.X, player.Feet.Z));
            });
            return slide;
        }

        float dryDisabled = MeasureSlopeSlide(SurfaceGrip.Normal, sprintSpeed: null);
        float iceDisabled = MeasureSlopeSlide(new SurfaceGrip { Acceleration = .15f, Braking = .06f, Friction = .12f, Kind = "ice" }, sprintSpeed: null);
        float drySprint = MeasureSlopeSlide(SurfaceGrip.Normal, sprintSpeed: 7.5f);
        Assert.True(iceDisabled > dryDisabled * 2.5f, $"Expected ice slide ({iceDisabled:F3}) >> dry slide ({dryDisabled:F3}).");
        Assert.True(drySprint >= dryDisabled, $"Expected sprint slide ({drySprint:F3}) >= walk slide ({dryDisabled:F3}).");
    }

    /// <summary>An update delivered in split input pieces produces the exact same PlayerBody state as a single combined update.</summary>
    [Fact]
    public void Split_input_update_matches_a_single_update()
    {
        ProductInputEvent[] events =
        [
            new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyW, Edge = InputEdge.Pressed },
            new ProductInputEvent { Kind = InputEventKind.PointerDelta, X = 18f, Y = -6f },
            new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyC, Edge = InputEdge.Pressed },
            new ProductInputEvent { Kind = InputEventKind.Key, Keyboard = KeyboardControl.KeyD, Edge = InputEdge.Pressed },
        ];

        string Run(bool split)
        {
            string state = "";
            InTheRoom(Tuning with { CrouchedSpeed = 2.5f }, (_, _, player) =>
            {
                Walk(player, forward: 0f, seconds: .2f);
                FpsInputFrame frame = default;
                if (!split)
                {
                    frame = player.ReadInput(events, Step);
                    player.ToggleCrouch();
                }
                else
                {
                    for (int i = 0; i < events.Length; i++)
                    {
                        float hostDt = i == events.Length - 1 ? Step : 0f;
                        frame = player.ReadInput(events.AsSpan(i, 1), hostDt);
                        if (events[i].Kind == InputEventKind.Key && events[i].Keyboard == KeyboardControl.KeyC) player.ToggleCrouch();
                    }
                }
                for (int i = 0; i < 30; i++) player.Step(frame, Step);
                state = $"{player.Everything}|{player.LastStep.Travelled:R}|{player.LastStep.StepsEarned}|{player.OnFoot.TotalSteps}";
            });
            return state;
        }

        Assert.Equal(Run(split: false), Run(split: true));
    }

    /// <summary>Swimming steps OnFoot aside with zero steps earned and resumes cleanly on land without leftover stride.</summary>
    [Fact]
    public void Swimming_steps_aside_and_resumes_on_land_cleanly() => InTheRoom(Tuning with { SprintSpeed = 7f }, (_, _, player) =>
    {
        player.ToggleSprint();
        Walk(player, forward: 1f, seconds: .12f);
        Assert.True(player.OnFoot.StrideProgress > 0f);
        long landSteps = player.OnFoot.TotalSteps;

        CharacterMovementRequest swim = new(CharacterMovementMode.Swimming, 0f, 3.5f, 8f, 2f,
            new(-10f, -2f, -10f), new(10f, 3f, 10f), 1f, 1.5f, 0f, default);
        FpsInputFrame forward = new(new Vector2(0f, 1f), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
        for (int i = 0; i < 20; i++)
        {
            player.Step(forward, Step, water: (swim, new(.5f, 0f, 0f)));
            Assert.True(player.Swims);
            Assert.True(player.LastStep.SteppedAside);
            Assert.Equal(0, player.LastStep.StepsEarned);
            Assert.Equal(0f, player.OnFoot.StrideProgress);
        }
        Assert.False(player.OnFoot.SprintSwitched);
        Assert.Equal(landSteps, player.OnFoot.TotalSteps);

        player.Step(forward, Step);
        Assert.False(player.Swims);
        Assert.False(player.LastStep.SteppedAside);
        Assert.Equal(0, player.LastStep.StepsEarned);
    });

    private static void ReplaceBoxes(IEngineContext engine, SpatialSession session, (Vector3 Min, Vector3 Max)[] boxes)
    {
        List<Vector3> vertices = [];
        List<Triangle> triangles = [];
        int[][] faces = [[0, 2, 1], [0, 3, 2], [4, 5, 6], [4, 6, 7], [0, 1, 5], [0, 5, 4], [3, 7, 6], [3, 6, 2], [0, 4, 7], [0, 7, 3], [1, 2, 6], [1, 6, 5]];
        foreach ((Vector3 min, Vector3 max) in boxes)
        {
            uint b = (uint)vertices.Count;
            vertices.AddRange([
                new(min.X, min.Y, min.Z), new(max.X, min.Y, min.Z), new(max.X, max.Y, min.Z), new(min.X, max.Y, min.Z),
                new(min.X, min.Y, max.Z), new(max.X, min.Y, max.Z), new(max.X, max.Y, max.Z), new(min.X, max.Y, max.Z),
            ]);
            foreach (int[] f in faces) triangles.Add(new(b + (uint)f[0], b + (uint)f[1], b + (uint)f[2]));
        }
        engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(session,
            new[] { new StaticMeshAsset(1, 0, (uint)vertices.Count, 0, (uint)triangles.Count) },
            vertices.ToArray(), triangles.ToArray(),
            new[] { new StaticMeshInstance(1, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));
    }

    private static void InTheRoom(Action<PlayerBody> test) => InTheRoom(Tuning, (_, _, player) => test(player));

    private static void InTheRoom(Action<IEngineContext, RoomScene, PlayerBody> test) => InTheRoom(Tuning, test);

    private static void InTheRoom(PlayerTuning tuning, Action<IEngineContext, RoomScene, PlayerBody> test)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using RoomScene room = new(new Making(engine, new()));
            using FpsInput input = new(engine, PlayerBody.Reads(tuning, []));
            using PlayerBody player = new(engine, room.Session, tuning, input);
            player.Place(RoomScene.SpawnFeet, 0);
            test(engine, room, player);
        });
    }

    private static void Walk(PlayerBody player, float forward, float seconds)
    {
        FpsInputFrame frame = new(new Vector2(0, forward), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
        for (int i = 0; i < (int)MathF.Round(seconds / Step); i++) player.Step(frame, Step);
    }
}
