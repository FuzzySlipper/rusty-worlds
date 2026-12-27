using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Flying;

namespace RustyWorlds.Tests.Flying;

/// <summary>A view stays by somebody, goes where they go, and is turned round them.</summary>
public sealed class StayingByTests
{
    private const float Update = 1f / 60;
    private static readonly Vector3 Them = new(10, 1.5f, 20);

    [Fact]
    public void It_begins_behind_them_and_looks_where_they_look()
    {
        FlyingView view = new(new Land());
        view.StayBy(Them, 0);
        Assert.Equal((true, true), (view.IsUp, view.Stays));
        Assert.Equal(5, Vector3.Distance(Them, view.Eyes), .001f);
        // They look along -Z, so it is on their other side, and a little above.
        Assert.True(view.Eyes.Z > Them.Z + 4 && view.Eyes.Y > Them.Y + 1);
        Assert.Equal(Them.X, view.Eyes.X, .001f);
        Assert.Equal(1, Vector3.Dot(view.Forward, Vector3.Normalize(Them - view.Eyes)), .0001f);
        view.Return();
        Assert.Equal((false, false), (view.IsUp, view.Stays));
    }

    [Fact]
    public void It_goes_where_they_go_and_turns_as_they_turn_without_a_jerk()
    {
        FlyingView view = new(new Land());
        view.StayBy(Them, 3);
        Vector3 at = Them, eyes = view.Eyes;
        // From 3 to -3 radians is a short way, across the half turn.
        for (int i = 0; i < 240; i++)
        {
            at += new Vector3(1.4f, 0, 0) * Update;
            view.GoWith(at, -3, Update);
            Assert.InRange(Vector3.Distance(eyes, view.Eyes), 0, .08f);
            eyes = view.Eyes;
        }
        Assert.InRange(Vector3.Distance(at, view.Eyes), 4.8f, 5.3f);
        Assert.Equal(0, MathF.IEEERemainder(view.Look.YawRadians + 3, MathF.Tau), .01f);
        // Whoever is somewhere else at once has it there at once.
        view.GoWith(at + new Vector3(100, 0, 0), -3, Update);
        Assert.Equal(5, Vector3.Distance(at + new Vector3(100, 0, 0), view.Eyes), .001f);
    }

    [Fact]
    public void The_mouse_turns_it_round_them_and_the_wheel_and_the_keys_go_nearer_and_further_off()
    {
        FlyingView view = new(new Land());
        view.StayBy(Them, 0);
        view.Turn(MathF.PI / 2);
        Assert.Equal(5, Vector3.Distance(Them, view.Eyes), .001f);
        Assert.True(view.Eyes.X < Them.X - 4);
        // It stays turned so far as they turn.
        for (int i = 0; i < 600; i++) view.GoWith(Them, 1, Update);
        Assert.Equal(1 + MathF.PI / 2, view.Look.YawRadians, .001f);
        view.Fly(new FpsInput(), default(FpsInputFrame) with { ControllerLookRadians = new(.2f, 0) }, Update);
        Assert.NotEqual(1 + MathF.PI / 2, view.Look.YawRadians, .1f);
        Assert.Equal(5, Vector3.Distance(Them, view.Eyes), .001f);
        float speed = view.Speed;
        view.Faster(1);
        Assert.Equal((4, speed), (view.Far, view.Speed));
        Assert.Equal(4, Vector3.Distance(Them, view.Eyes), .001f);
        view.Fly(new FpsInput(), default(FpsInputFrame) with { Movement = new(0, -1) }, .1f);
        Assert.InRange(view.Far, 4.5f, 4.8f);
        view.Far = 1000;
        Assert.Equal(40, view.Far);
        view.Far = 0;
        Assert.Equal(1.5f, view.Far);
        // Another one is looked at from as far.
        view.StayBy(Them * 2, 0);
        Assert.Equal(1.5f, Vector3.Distance(Them * 2, view.Eyes), .001f);
    }

    [Fact]
    public void A_wall_has_it_come_nearer_and_it_stays_above_the_ground()
    {
        Land land = new();
        FlyingView view = new(land);
        view.StayBy(Them, 0);
        land.Free = 2;
        view.GoWith(Them, 0, Update);
        Assert.Equal(1.8f, Vector3.Distance(Them, view.Eyes), .001f);
        land.Free = 100;
        view.GoWith(Them, 0, Update);
        // It goes out again bit by bit, or it would jump at every post it passes.
        Assert.InRange(Vector3.Distance(Them, view.Eyes), 1.81f, 3);
        for (int i = 0; i < 120; i++) view.GoWith(Them, 0, Update);
        Assert.Equal(5, Vector3.Distance(Them, view.Eyes), .01f);
        land.Floor = 6;
        view.GoWith(Them, 0, Update);
        Assert.Equal(6.4f, view.Eyes.Y, .001f);
    }

    [Fact]
    public void Whoever_flies_elsewhere_stays_by_nobody_and_the_origin_can_move()
    {
        FlyingView view = new(new Land());
        view.StayBy(Them, 0);
        Vector3 eyes = view.Eyes, by = new(-1000, 0, 200);
        view.MoveOrigin(by);
        view.GoWith(Them + by, 0, Update);
        Assert.Equal(0, Vector3.Distance(eyes + by, view.Eyes), .001f);
        view.GoOver(0, 0, 10, default);
        Assert.Equal((true, false), (view.IsUp, view.Stays));
        eyes = view.Eyes;
        view.GoWith(Them, 0, Update);
        view.Turn(1);
        Assert.Equal(eyes, view.Eyes);
    }

    private sealed class Land : IFlownOver
    {
        internal float Floor { get; set; }
        internal float Free { get; set; } = 100;
        public (Vector3 Eyes, LookState Look) Player => default;
        public float? GroundUnder(Vector3 eyes) => Floor;
        public float Clear(Vector3 from, Vector3 to) => MathF.Min(Free, Vector3.Distance(from, to));
        public string? SetDown(Vector3 eyes, LookState look) => null;
    }
}
