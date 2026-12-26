using System.Numerics;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;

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

    private static void InTheRoom(Action<PlayerBody> test) => InTheRoom((_, _, player) => test(player));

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

    private static void Walk(PlayerBody player, float forward, float seconds)
    {
        FpsInputFrame frame = new(new Vector2(0, forward), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
        for (int i = 0; i < (int)MathF.Round(seconds / Step); i++) player.Step(frame, Step);
    }
}
