using System.Numerics;
using Crossroads.Parish;
using Crossroads.Player;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Tests;

/// <summary>
/// Crossroads proofs for recovering a live player when the ground changes around them (#13168),
/// using <see cref="PlayerBody"/> and the public <see cref="BodyRecovery"/> API over the real Engine.
/// </summary>
public sealed class PlayerRecoveryTests
{
    private const float Step = 1f / 60f;
    private const string Room = "room";
    private static readonly PlayerTuning Tuning = new();

    [Fact]
    public void Block_at_feet_then_blocked_remembered_spot_recovers_safely() => InTheRoom((engine, room, player) =>
    {
        // Walk a little from spawn so LastSound is recorded in place coordinates.
        SetRoom(engine, room.Session, [(new(-6f, -1f, -6f), new(6f, 0f, 6f))]);
        player.Place(new(0f, 0f, 1.8f), 0f, onFloor: true);
        StepWalk(player, room.Ground, forward: 1f, steps: 20);
        Spot remembered = player.Recovery.LastSound!.Value;

        // Place an engulfing block right at the player's current feet: Engine refuses penetration and PlayerBody recovers.
        Vector3 stuckFeet = player.Feet;
        SetRoom(engine, room.Session,
        [
            (new(-6f, -1f, -6f), new(6f, 0f, 6f)),
            Engulfing(stuckFeet, height: 2f),
        ]);
        player.Step(default, Step, ground: room.Ground, place: Room, groundRevision: 1);
        Assert.NotNull(player.LastRecovery);
        Assert.Equal(RecoveryOutcome.Recovered, player.LastRecovery!.Value.Outcome);
        Assert.True(player.LastRecovery.Value.Moved);
        Assert.True(Vector3.Distance(stuckFeet, player.Feet) > .3f);
        // Next step is accepted cleanly by the Engine.
        player.Step(default, Step, ground: room.Ground, place: Room, groundRevision: 1);
        Assert.Null(player.LastRecovery);
        Assert.True(player.Grounded);

        // Now block BOTH the player's current feet AND their remembered point: recovers nearby or above.
        Vector3 stuckAgain = player.Feet;
        SetRoom(engine, room.Session,
        [
            (new(-6f, -1f, -6f), new(6f, 0f, 6f)),
            Engulfing(stuckAgain, height: 2f),
            (new(remembered.Feet.X - .4f, 0f, remembered.Feet.Z - .4f), new(remembered.Feet.X + .4f, 2f, remembered.Feet.Z + .4f)),
        ]);
        player.Step(default, Step, ground: room.Ground, place: Room, groundRevision: 2);
        Assert.NotNull(player.LastRecovery);
        Assert.Equal(RecoveryOutcome.Recovered, player.LastRecovery!.Value.Outcome);
        Assert.True(Vector3.Distance(remembered.Feet, player.Feet) > .4f);
        player.Step(default, Step, ground: room.Ground, place: Room, groundRevision: 2);
        Assert.Null(player.LastRecovery);
    });

    [Fact]
    public void Shut_door_crouched_space_hole_and_origin_move_keep_player_on_safe_permitted_side() => InTheRoom((engine, room, player) =>
    {
        // 1. Shut door obstacle at z = 0; player engulfed on south (+Z) side stays on +Z side.
        CharacterObstacle[] door =
        [
            new CharacterObstacle(42, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One),
                new(-3f, 0f, -.05f), new(3f, 2.5f, .05f), true, Vector3.Zero, Vector3.Zero),
        ];
        SetRoom(engine, room.Session,
        [
            (new(-6f, -1f, -6f), new(6f, 0f, 6f)),
            (new(-3f, 0f, -4f), new(-.5f, 3f, 4f)),
            (new(.5f, 0f, -4f), new(3f, 3f, 4f)),
        ]);
        player.Place(new(0f, 0f, .4f), 0f, onFloor: true);
        StepWalk(player, room.Ground, forward: 0f, steps: 2, obstacles: door);
        SetRoom(engine, room.Session,
        [
            (new(-6f, -1f, -6f), new(6f, 0f, 6f)),
            (new(-3f, 0f, -4f), new(-.5f, 3f, 4f)),
            (new(.5f, 0f, -4f), new(3f, 3f, 4f)),
            Engulfing(new(0f, 0f, .4f), height: 2.2f),
        ]);
        player.Step(default, Step, obstacles: door, ground: room.Ground, place: Room, groundRevision: 1);
        Assert.Equal(RecoveryOutcome.Recovered, player.LastRecovery!.Value.Outcome);
        Assert.True(player.Feet.Z > .5f, $"Player crossed shut door to {player.Feet}");

        // 2. Crouched-only space (ceiling at 1.35 m): recovers using crouched height and stays crouched.
        SetRoom(engine, room.Session,
        [
            (new(-6f, -1f, -6f), new(6f, 0f, 6f)),
            (new(-6f, 1.35f, -6f), new(6f, 3f, 6f)),
        ]);
        player.Place(new(0f, 0f, 0f), 0f, onFloor: true, crouched: true);
        StepWalk(player, room.Ground, forward: 0f, steps: 3);
        Assert.True(player.Crouched);
        SetRoom(engine, room.Session,
        [
            (new(-6f, -1f, -6f), new(6f, 0f, 6f)),
            (new(-6f, 1.35f, -6f), new(6f, 3f, 6f)),
            Engulfing(Vector3.Zero, height: 1.35f),
        ]);
        player.Step(default, Step, ground: room.Ground, place: Room, groundRevision: 2);
        Assert.Equal(RecoveryOutcome.Recovered, player.LastRecovery!.Value.Outcome);
        Assert.True(player.Crouched);
        Assert.Equal(Tuning.CrouchedHeight, player.Size.Height);

        // 3. Hole beneath removed support on -X side: recovers only onto supported +X floor.
        SetRoom(engine, room.Session, [(new(-6f, -1f, -6f), new(6f, 0f, 6f))]);
        player.Place(new(-.8f, 0f, 0f), 0f, onFloor: true, crouched: false);
        StepWalk(player, room.Ground, forward: 0f, steps: 2); // remembers (-0.8, 0, 0)
        player.Place(new(0f, 0f, 0f), 0f, onFloor: true, crouched: false);
        player.Recovery.NoteHealthy(new Spot(Room, new(-.8f, 0f, 0f), 0f), player.Size, CharacterStance.Standing, grounded: true);
        SetRoom(engine, room.Session,
        [
            (new(.45f, -1f, -6f), new(6f, 0f, 6f)),
            Engulfing(Vector3.Zero, height: 2f),
        ]);
        player.Step(default, Step, ground: room.Ground, place: Room, groundRevision: 3);
        Assert.Equal(RecoveryOutcome.Recovered, player.LastRecovery!.Value.Outcome);
        Assert.True(player.Feet.X >= .45f, $"Recovered over hole at {player.Feet}");

        // 4. Origin move keeps place-coordinate remembered point accurate.
        SetRoom(engine, room.Session, [(new(-6f, -1f, -6f), new(6f, 0f, 6f))]);
        player.Place(new(0f, 0f, 0f), 0f, onFloor: true);
        player.Recovery.NoteHealthy(new Spot(Room, new(0f, 0f, .625f), 0f), player.Size, CharacterStance.Standing, grounded: true);

        Vector3 shift = new(120f, 0f, -80f);
        SetRoom(engine, room.Session,
        [
            (new Vector3(-6f, -1f, -6f) + shift, new Vector3(6f, 0f, 6f) + shift),
            Engulfing(shift, height: 2f),
        ]);
        player.MoveOrigin(shift);
        player.Step(default, Step, ground: room.Ground, place: Room, groundRevision: 4);
        Assert.Equal(RecoveryOutcome.Recovered, player.LastRecovery!.Value.Outcome);
        Assert.Equal(RecoverySource.Remembered, player.LastRecovery.Value.Report.Source);
        Assert.InRange(Vector3.Distance(shift + new Vector3(0f, 0f, .625f), player.Feet), 0f, .05f);
    });

    [Fact]
    public void No_candidate_holds_stable_recovers_when_room_opens_and_respects_save_pending_colliders_and_wall_blocks() => InTheRoom((engine, room, player) =>
    {
        // 1. Normal blocked step into a solid wall must NEVER invoke recovery or teleport.
        StepWalk(player, room.Ground, forward: 1f, steps: 220);
        Assert.Null(player.LastRecovery);
        Assert.True(player.LastStep.Blocked);
        Assert.InRange(player.Feet.Z, -RoomScene.HalfSize + Tuning.Radius - .05f, -RoomScene.HalfSize + Tuning.Radius + .1f);

        // 2. Completely surrounded: stable HeldNoCandidate answer, reported once; recovers when room exists again.
        List<(Vector3, Vector3)> filled = [(new(-6f, -1f, -6f), new(6f, 0f, 6f))];
        for (float x = -2f; x <= 2.01f; x += .45f)
            for (float z = -2f; z <= 2.01f; z += .45f)
                filled.Add((new(x - .2f, 0f, z - .2f), new(x + .2f, 5f, z + .2f)));
        SetRoom(engine, room.Session, [.. filled]);
        player.Place(Vector3.Zero, 0f, onFloor: true);

        // While colliders are pending, never move the player.
        player.Step(default, Step, ground: room.Ground, place: Room, collidersPending: true, groundRevision: 10);
        Assert.Equal(RecoveryOutcome.WaitingForColliders, player.LastRecovery!.Value.Outcome);
        Assert.Equal(Vector3.Zero, player.Feet with { Y = 0f });

        // Once colliders are ready, no candidate -> stable HeldNoCandidate with FirstNotice = true once.
        player.Step(default, Step, ground: room.Ground, place: Room, collidersPending: false, groundRevision: 10);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, player.LastRecovery!.Value.Outcome);
        Assert.True(player.LastRecovery.Value.FirstNotice);
        Vector3 heldAt = player.Feet;

        // Second step on unchanged ground stays put and does not repeat FirstNotice.
        player.Step(default, Step, ground: room.Ground, place: Room, collidersPending: false, groundRevision: 10);
        Assert.Equal(RecoveryOutcome.HeldNoCandidate, player.LastRecovery!.Value.Outcome);
        Assert.False(player.LastRecovery.Value.FirstNotice);
        Assert.False(player.LastRecovery.Value.Searched);
        Assert.Equal(heldAt, player.Feet);

        // Save and restore into a fresh PlayerBody while held, then clear surrounding blocks: recovers cleanly.
        RecoveryState saved = player.ReadRecovery();
        using FpsInput reloadedInput = new(engine, PlayerBody.Reads(Tuning, []));
        using PlayerBody reloaded = new(engine, room.Session, Tuning, reloadedInput);
        reloaded.Place(heldAt, 0f, onFloor: true);
        reloaded.RestoreRecovery(saved);
        Assert.True(reloaded.Recovery.Held);

        SetRoom(engine, room.Session,
        [
            (new(-6f, -1f, -6f), new(6f, 0f, 6f)),
            Engulfing(Vector3.Zero, height: 2f),
        ]);
        reloaded.Step(default, Step, ground: room.Ground, place: Room, collidersPending: false, groundRevision: 11);
        Assert.Equal(RecoveryOutcome.Recovered, reloaded.LastRecovery!.Value.Outcome);
        Assert.False(reloaded.Recovery.Held);
        reloaded.Step(default, Step, ground: room.Ground, place: Room, collidersPending: false, groundRevision: 11);
        Assert.Null(reloaded.LastRecovery);
    });

    [Fact]
    public void Parish_wide_ground_closing_by_cottage_wall_frees_player_on_approach_side_by_typing_and_keys()
    {
        // 1. By typing: walk up to the cottage's north wall (z = 18.0..18.3, open cottage floor behind it at z > 18.3),
        // close 2 m (and 0.5 / 1 / 4 m) of ground over the player, and confirm recovery always returns to the street side
        // they walked from — never inside the cottage behind the wall.
        Loaded.Play("parish", stage =>
        {
            stage.Play.Waits = false;
            ParishScene parish = (ParishScene)stage.Scene;
            float HeathZ() => parish.Atlas.In(ParishMap.Heath, parish.Roster.Where(parish.Player)!.Value).Feet.Z;
            Vector3 SceneOf(Vector3 heath) => parish.Roster.InScene(ParishMap.Heath, heath);

            stage.Player.Place(SceneOf(new(13.5f, 0f, 12.5f)), 180f, onFloor: true);
            stage.Scene.Step(Step, stage.Player.Feet);
            FpsInputFrame forward = new(new Vector2(0f, 1f), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);

            foreach (string width in (string[])["0.5", "1", "2", "4"])
            {
                // Walk up to the cottage wall from the street side so the approach trail lies on the street side.
                for (int i = 0; i < 120 && HeathZ() < 17.4f; i++)
                {
                    stage.Player.Step(forward, Step, stage.Scene.Obstacles, ground: stage.Scene.Ground, place: stage.Scene.Place,
                        groundRevision: stage.Scene.GroundRevision,
                        toScene: s => stage.Scene.RecoveryScene(s) ?? s.Feet,
                        toSpot: v => stage.Scene.RecoverySpot(v, MathF.PI) ?? new Spot(stage.Scene.Place, v, MathF.PI));
                    stage.Scene.Step(Step, stage.Player.Feet);
                }
                Assert.InRange(HeathZ(), 17.2f, 17.9f);

                Assert.Null(stage.Ask(Asked.Read($"close-ground {width}")!.Value));
                stage.Step(Step);

                if (width != "0.5")
                {
                    Assert.NotNull(stage.Player.LastRecovery);
                    Assert.Equal(RecoveryOutcome.Recovered, stage.Player.LastRecovery!.Value.Outcome);
                }
                Assert.True(HeathZ() < 17.5f, $"width={width} crossed or stayed at cottage wall: heathZ={HeathZ():0.00}");
                // Follow-up step is accepted cleanly by the Engine.
                stage.Step(Step);
                Assert.Null(stage.Player.LastRecovery);
                Assert.True(stage.Player.Grounded);

                Assert.Null(stage.Ask(Asked.Read("close-ground clear")!.Value));
                stage.Step(Step);
            }
        });

        // 2. With real keys + developer page command: walk up to the cottage wall holding KeyW, run the developer
        // page's `close-ground 2` via console, and confirm recovery puts the player back on the street side they came from.
        Loaded.InTheWindow("parish", (product, window) =>
        {
            window.Tap(KeyboardControl.KeyT);
            ParishScene parish = (ParishScene)product.Stage.Scene;
            float HeathZ() => parish.Atlas.In(ParishMap.Heath, parish.Roster.Where(parish.Player)!.Value).Feet.Z;
            Vector3 SceneOf(Vector3 heath) => parish.Roster.InScene(ParishMap.Heath, heath);

            product.Stage.Player.Place(SceneOf(new(13.5f, 0f, 13.5f)), 180f, onFloor: true);
            window.Update(1);
            window.Send(Window.Edge(KeyboardControl.KeyW, InputEdge.Pressed));
            for (int i = 0; i < 65 && HeathZ() < 17.4f; i++)
                window.Update(1);
            window.Send(Window.Edge(KeyboardControl.KeyW, InputEdge.Released));
            Assert.InRange(HeathZ(), 17.2f, 17.9f);

            Assert.True(product.Console.Do("close-ground 2").Done);
            window.Update(1);

            Assert.NotNull(product.Stage.Player.LastRecovery);
            Assert.Equal(RecoveryOutcome.Recovered, product.Stage.Player.LastRecovery!.Value.Outcome);
            Assert.Equal(RecoverySource.Remembered, product.Stage.Player.LastRecovery.Value.Report.Source);
            Assert.True(HeathZ() < 16.0f, $"Escaped on wrong side of cottage wall: heathZ={HeathZ():0.00}");

            window.Update(1);
            Assert.Null(product.Stage.Player.LastRecovery);
            Assert.True(product.Stage.Player.Grounded);
        });
    }

    [Fact]
    public void Parish_connected_places_keep_remembered_spot_across_hamlet_and_cottage() => Loaded.Play("parish", stage =>
    {
        stage.Play.Waits = false;
        ParishScene parish = (ParishScene)stage.Scene;
        float HeathZ() => parish.Atlas.In(ParishMap.Heath, parish.Roster.Where(parish.Player)!.Value).Feet.Z;
        Vector3 SceneOf(Vector3 heath) => parish.Roster.InScene(ParishMap.Heath, heath);

        // Start in the hamlet street outside the cottage doorway (x = 11.1, z = 18) and walk through into the cottage.
        stage.Player.Place(SceneOf(new(11.1f, 0f, 15.5f)), 180f, onFloor: true);
        stage.Step(Step);
        Assert.Equal(ParishMap.Hamlet, parish.PlayersPlace);

        FpsInputFrame forward = new(new Vector2(0f, 1f), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
        for (int i = 0; i < 80 && HeathZ() < 18.8f; i++)
        {
            stage.Player.Step(forward, Step, stage.Scene.Obstacles, ground: stage.Scene.Ground, place: stage.Scene.Place,
                groundRevision: stage.Scene.GroundRevision,
                toScene: s => stage.Scene.RecoveryScene(s) ?? s.Feet,
                toSpot: v => stage.Scene.RecoverySpot(v, MathF.PI) ?? new Spot(stage.Scene.Place, v, MathF.PI));
            stage.Scene.Step(Step, stage.Player.Feet);
        }
        Assert.Equal(ParishMap.Cottage, parish.PlayersPlace);

        // Close 2 m of ground over the player inside the cottage doorway so the clear trail lies back in connected "hamlet".
        Assert.Null(stage.Ask(Asked.Read("close-ground 2")!.Value));
        stage.Step(Step);

        Assert.NotNull(stage.Player.LastRecovery);
        Assert.Equal(RecoveryOutcome.Recovered, stage.Player.LastRecovery!.Value.Outcome);
        Assert.Equal(RecoverySource.Remembered, stage.Player.LastRecovery.Value.Report.Source);
        Assert.Equal(ParishMap.Hamlet, stage.Player.LastRecovery.Value.Spot!.Value.Place);
        Assert.True(HeathZ() < 18.0f, $"Expected recovery back into hamlet (< 18.0), got heathZ={HeathZ():0.00}");

        stage.Step(Step);
        Assert.Null(stage.Player.LastRecovery);
        Assert.Equal(ParishMap.Hamlet, parish.PlayersPlace);
    });

    private static (Vector3 Min, Vector3 Max) Engulfing(Vector3 feet, float height) =>
        (new(feet.X - .2f, feet.Y, feet.Z - .2f), new(feet.X + .2f, feet.Y + height, feet.Z + .2f));

    private static void SetRoom(IEngineContext engine, SpatialSession session, (Vector3 Min, Vector3 Max)[] boxes)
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

    private static void StepWalk(PlayerBody player, WalkGround ground, float forward, int steps, ReadOnlyMemory<CharacterObstacle> obstacles = default)
    {
        FpsInputFrame frame = new(new Vector2(0f, forward), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
        for (int i = 0; i < steps; i++) player.Step(frame, Step, obstacles: obstacles, ground: ground, place: Room);
    }

    private static void InTheRoom(Action<IEngineContext, RoomScene, PlayerBody> test)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using RoomScene room = new(new Making(engine, new()));
            using FpsInput input = new(engine, PlayerBody.Reads(Tuning, []));
            using PlayerBody player = new(engine, room.Session, Tuning, input);
            player.Place(RoomScene.SpawnFeet, 0);
            test(engine, room, player);
        });
    }
}
