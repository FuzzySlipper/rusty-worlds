using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Walking;
using Rusty.Engine.Testing;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Walking;

/// <summary>
/// The pack in the walking scene, over the real Engine: every case with the creatures put where walking says and pushed
/// there as bodies. At every step of every case no part of anyone may be in a wall, or in the den's door or across it while
/// it is shut.
/// </summary>
public sealed class WalkingSceneTests
{
    private const float Seconds = 1f / 60;
    private static readonly Vector3 InTheRoom = new(0, 0, 9), InTheCorridor = new(0, 0, 1);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_pack_waits_at_the_shut_door_and_comes_through_when_it_opens(bool pushed) => Play(pushed, watch =>
    {
        watch.Run(300, InTheRoom);
        WaitsAtTheDoor(watch);
        Assert.Equal(0, watch.Scene.Strikes);
        watch.Scene.WorkDoor();
        watch.Run(480, InTheRoom);
        Assert.All(watch.Scene.Pack, creature => Assert.True(creature.Feet.Z > Hall.CorridorEnd, watch.Where));
        Assert.True(watch.Scene.Strikes > 0);
        // The flyer came with them, under the lintel and back up to its height.
        Assert.Equal(1.2f, watch.Scene.Pack.Single(creature => creature.Flies is not null).Feet.Y, .1);
    });

    [Fact]
    public void The_door_does_not_shut_on_the_player() => Play(pushed: false, watch =>
    {
        watch.Scene.WorkDoor();
        watch.Run(1, new(0, 0, Hall.Leaf.Max.Z + .2f));
        watch.Scene.WorkDoor();
        Assert.False(watch.Scene.DoorShut);
        watch.Run(1, InTheRoom);
        watch.Scene.WorkDoor();
        Assert.True(watch.Scene.DoorShut);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_flood_stays_closed_when_the_door_opens_and_the_door_stays_shut_when_the_flood_drains(bool pushed) => Play(pushed, watch =>
    {
        watch.Scene.WorkFlood();
        watch.Scene.WorkDoor();
        watch.Run(420, InTheRoom);
        // Through the door, and up to the water but not into it.
        Assert.All(watch.Scene.Pack, creature => Assert.True(creature.Feet.Z < Hall.Flood.Min.Z + .1f, watch.Where));
        Assert.True(watch.Scene.Pack.Max(creature => creature.Feet.Z) > -1, watch.Where);

        watch.Start();
        watch.Scene.WorkFlood();
        watch.Run(120, InTheRoom);
        watch.Scene.WorkFlood();
        watch.Run(180, InTheRoom);
        WaitsAtTheDoor(watch);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_grid_derived_again_while_the_door_stands_open_still_blocks_once_it_shuts(bool pushed) => Play(pushed, watch =>
    {
        watch.Scene.WorkDoor();
        watch.Scene.Rebuild();
        watch.Scene.WorkDoor();
        Assert.True(watch.Scene.DoorShut);
        watch.Run(300, InTheRoom);
        WaitsAtTheDoor(watch);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void In_the_corridor_one_strikes_and_the_rest_wait_their_turn_behind_it(bool pushed) => Play(pushed, watch =>
    {
        watch.Scene.WorkDoor();
        watch.Run(480, InTheCorridor);
        Assert.All(watch.Scene.Pack, creature => Assert.True(creature.Feet.Z < InTheCorridor.Z, $"One got past the player: {watch.Where}"));
        Assert.True(watch.Scene.Strikes > 0);
        for (int step = 0; step < 120; step++)
        {
            watch.Run(1, InTheCorridor);
            Assert.True(watch.Scene.Pack.Count(creature => Vector3.Distance(creature.Feet with { Y = 0 }, InTheCorridor) <= 1.5f) == 1, watch.Where);
        }
        Assert.True(watch.Scene.Pack.Count(creature => creature.Memory.State == PursuitState.Wait) >= 4, watch.Where);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Those_the_flood_rises_around_get_out_by_the_scenes_own_rule_and_come_on_once_it_drains(bool pushed) => Play(pushed, watch =>
    {
        watch.Scene.WorkDoor();
        int caught = 0;
        for (int step = 0; step < 400 && caught < 2; step++)
        {
            watch.Run(1, InTheRoom);
            caught = watch.Scene.Pack.Count(InFlood);
        }
        Assert.True(caught >= 2, watch.Where);
        ulong[] wading = [.. watch.Scene.Pack.Where(InFlood).Select(creature => creature.Id)];
        watch.Scene.WorkFlood();
        watch.Run(1, InTheRoom);
        Assert.Contains(watch.Scene.Pack, creature => creature.Walking == WalkKind.WayOut);
        watch.Run(150, InTheRoom);
        // Toward the den, though the far side was as near to some.
        Assert.All(watch.Scene.Pack.Where(creature => wading.Contains(creature.Id)), creature => Assert.True(creature.Feet.Z < Hall.Flood.Min.Z + .1f, watch.Where));
        watch.Scene.WorkFlood();
        watch.Run(480, InTheRoom);
        Assert.All(watch.Scene.Pack, creature => Assert.True(creature.Feet.Z > Hall.CorridorEnd, watch.Where));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_door_shut_between_them_keeps_those_through_on_one_side_and_the_rest_on_the_other(bool pushed) => Play(pushed, watch =>
    {
        // Shut again the first step it can be, before one that set out from the back of the den has come up. Those through
        // have the den behind the leaf, which is where the scene's rule sends one whose cell has closed.
        watch.Scene.Pack[0].Feet = new(2, 0, -Hall.HalfLength + 1);
        watch.Scene.WorkDoor();
        for (int step = 0; step < 400 && !watch.Scene.DoorShut; step++)
        {
            watch.Run(1, InTheRoom);
            if (watch.Scene.Pack.Any(creature => creature.Feet.Z > Hall.Leaf.Max.Z)) watch.Scene.WorkDoor();
        }
        Assert.True(watch.Scene.DoorShut);
        int through = watch.Scene.Pack.Count(creature => creature.Feet.Z > Hall.Leaf.Max.Z);
        Assert.InRange(through, 1, 5);
        watch.Run(300, InTheRoom);
        Assert.Equal(through, watch.Scene.Pack.Count(creature => creature.Feet.Z > Hall.CorridorEnd));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_pack_does_the_same_when_the_worlds_origin_moves_on_the_way(bool pushed)
    {
        // Two scenes alike, but that one's origin moves while its pack waits at the door, and again in the corridor.
        Play(pushed, still => Play(pushed, moved =>
        {
            foreach (Watch watch in new[] { still, moved })
            {
                watch.Run(200, InTheRoom);
                if (watch == moved) watch.MoveOrigin(new(64, 0, -128));
                watch.Run(100, InTheRoom);
                watch.Scene.WorkDoor();
                watch.Run(150, InTheRoom);
                if (watch == moved) watch.MoveOrigin(new(-512, 32, 256));
                watch.Run(400, InTheRoom);
            }
            Assert.All(still.Scene.Pack, creature => Assert.True(creature.Feet.Z > Hall.CorridorEnd, still.Where));
            Assert.All(moved.Scene.Pack, creature => Assert.True(creature.Feet.Z - moved.Origin.Z > Hall.CorridorEnd, moved.Where));
            Assert.InRange(moved.Scene.Strikes, still.Scene.Strikes - 3, still.Scene.Strikes + 3);
        }));
    }

    /// <summary>The whole pack is in its den, come up to the door, with no route on: it isn't only that a body stops at the leaf.</summary>
    private static void WaitsAtTheDoor(Watch watch) => Assert.All(watch.Scene.Pack, creature =>
    {
        Assert.InRange(creature.Feet.Z, -8, Hall.Leaf.Min.Z);
        Assert.True(creature.Memory.State == PursuitState.Blocked, watch.Where);
    });

    private static bool InFlood(Creature creature) => creature.Feet.Z > Hall.Flood.Min.Z + .2f && creature.Feet.Z < Hall.Flood.Max.Z - .2f;

    private static void Play(bool pushed, Action<Watch> test)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Watch watch = new(() => new WalkingScene(new Making(engine, new()), pushed));
            test(watch);
        });
    }

    /// <summary>Runs the scene, and looks at every step for someone standing in a wall, or in the shut door or across it.</summary>
    private sealed class Watch : IDisposable
    {
        private readonly Func<WalkingScene> make;

        internal Watch(Func<WalkingScene> make)
        {
            this.make = make;
            Scene = make();
        }

        internal WalkingScene Scene { get; private set; }
        internal Vector3 Origin { get; private set; }
        internal string Where => string.Join("  ", Scene.Pack.Select(creature =>
            $"{creature.Id} {creature.Memory.State}/{creature.Walking} ({creature.Feet.X - Origin.X:0.00},{creature.Feet.Y - Origin.Y:0.00},{creature.Feet.Z - Origin.Z:0.00})"));

        internal void Start()
        {
            Scene.Dispose();
            (Scene, Origin) = (make(), Vector3.Zero);
        }

        internal void MoveOrigin(Vector3 by)
        {
            Scene.MoveOrigin(by);
            Origin += by;
        }

        internal void Run(int steps, Vector3 player)
        {
            for (int step = 0; step < steps; step++)
            {
                float[] before = [.. Scene.Pack.Select(creature => creature.Feet.Z - Origin.Z)];
                Scene.Step(Seconds, player + Origin);
                for (int i = 0; i < before.Length; i++)
                {
                    Vector3 at = Scene.Pack[i].Feet - Origin;
                    Assert.True(Open(at), $"{Scene.Pack[i].Id} stands in a wall at {at}: {Where}");
                    float into = Hall.Boxes.Max(box => InBox(at, Scene.Pack[i].Body, box));
                    Assert.True(into <= .001f, $"{Scene.Pack[i].Id} reaches {into * 100:0.0} cm into a wall at {at}: {Where}");
                    float leaf = (Hall.Leaf.Min.Z + Hall.Leaf.Max.Z) / 2;
                    if (!Scene.DoorShut) continue;
                    Assert.True(before[i] < leaf == at.Z < leaf, $"{Scene.Pack[i].Id} went through the shut door: {Where}");
                    Vector3 off = (at - Vector3.Clamp(at, Hall.Leaf.Min, Hall.Leaf.Max)) with { Y = 0 };
                    Assert.True(off.Length() >= Scene.Pack[i].Body.Radius - .005f, $"{Scene.Pack[i].Id} stands in the shut door: {Where}");
                }
            }
        }

        /// <summary>Whether a point is in one of the rooms, the doorway or the corridor, on or over the floor.</summary>
        private static bool Open(Vector3 at) => at.Y > -.1f && at.Y < 3 && MathF.Abs(at.Z) < Hall.HalfLength && MathF.Abs(at.X) < (
            at.Z < -Hall.CorridorEnd - .4f || at.Z > Hall.CorridorEnd ? Hall.HalfWidth : at.Z < -Hall.CorridorEnd ? Hall.DoorHalfWidth : Hall.CorridorHalfWidth);

        /// <summary>How far a body reaches into a box beside it, in metres; into none it stands on or that hangs over it.</summary>
        private static float InBox(Vector3 at, BodySize body, Box box)
        {
            Vector3 low = box.Centre - box.Size / 2, high = box.Centre + box.Size / 2;
            if (at.Y >= high.Y - .1f || at.Y + body.Height <= low.Y) return 0;
            return body.Radius - ((at - Vector3.Clamp(at, low, high)) with { Y = 0 }).Length();
        }

        public void Dispose() => Scene.Dispose();
    }
}
