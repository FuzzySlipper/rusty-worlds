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
        player.ReadInput([Key(KeyboardControl.Space)], Step);
        float highest = 0;
        for (int i = 0; i < 60; i++)
        {
            player.Step(default, Step);
            highest = MathF.Max(highest, player.Feet.Y);
        }
        Assert.InRange(highest, .5f, 1.5f);
        Assert.True(player.Grounded);
    });

    private static void InTheRoom(Action<PlayerBody> test)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using RoomScene room = new(engine);
            using PlayerBody player = new(engine, room.Session, Tuning);
            player.Place(RoomScene.SpawnFeet, 0);
            test(player);
        });
    }

    private static void Walk(PlayerBody player, float forward, float seconds)
    {
        FpsInputFrame frame = new(new Vector2(0, forward), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
        for (int i = 0; i < (int)MathF.Round(seconds / Step); i++) player.Step(frame, Step);
    }

    private static ProductInputEvent Key(KeyboardControl key) => new() { Kind = InputEventKind.Key, Keyboard = key, Edge = InputEdge.Pressed };
}
