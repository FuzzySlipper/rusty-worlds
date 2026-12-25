using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Between;
using RustyWorlds.Flying;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Flying;

/// <summary>A view leaves the player, flies about where one looks and comes back, and can set them down under it.</summary>
public sealed class FlyingViewTests
{
    private const float Update = 1f / 60;
    private static readonly Vector3 Eyes = new(3, 11.6f, -2);

    [Fact]
    public void It_lifts_off_from_the_players_eyes_and_the_player_is_as_they_were_when_it_comes_back()
    {
        Land land = new();
        FlyingView view = new(land);
        view.Fly(new FpsInput(), Moves(0, 1), Update);
        Assert.Equal((false, Vector3.Zero), (view.IsUp, view.Eyes));
        view.Lift();
        Assert.Equal((true, Eyes, land.Player.Look), (view.IsUp, view.Eyes, view.Look));
        view.Fly(new FpsInput(), Moves(0, 1), Update);
        Vector3 there = view.Eyes;
        Assert.NotEqual(Eyes, there);
        // It is up already, and doesn't jump back to them.
        view.Lift();
        Assert.Equal(there, view.Eyes);
        view.Return();
        view.Lift();
        Assert.Equal(Eyes, view.Eyes);
    }

    /// <summary>Ahead is where one looks, up and down too, and aside is on the level.</summary>
    [Theory]
    [InlineData(0, 0, 0, 1, 0, 0, -1)]
    [InlineData(90, 0, 0, 1, 1, 0, 0)]
    [InlineData(90, 0, 1, 0, 0, 0, 1)]
    [InlineData(0, 30, 0, 1, 0, .5f, -.8660254f)]
    [InlineData(180, -60, 0, -1, 0, .8660254f, -.5f)]
    [InlineData(0, -60, -1, 0, -1, 0, 0)]
    public void It_flies_where_one_looks(float yaw, float pitch, float aside, float ahead, float x, float y, float z)
    {
        FlyingView view = new(new Land { Floor = null });
        view.GoOver(0, 0, 500, new LookState(float.DegreesToRadians(yaw), float.DegreesToRadians(pitch)));
        view.Choose(60);
        Vector3 from = view.Eyes;
        for (int i = 0; i < 60; i++) view.Fly(new FpsInput(), Moves(aside, ahead), Update);
        Assert.Equal(0, Vector3.Distance(from + 60 * new Vector3(x, y, z), view.Eyes), .01f);
    }

    [Fact]
    public void Level_it_keeps_its_height_wherever_one_looks_and_rises_only_with_the_ground()
    {
        Land land = new();
        FlyingView view = new(land) { Level = true };
        view.GoOver(0, 0, 200, new LookState(float.DegreesToRadians(90), float.DegreesToRadians(-60)));
        view.Choose(100);
        for (int i = 0; i < 60; i++) view.Fly(new FpsInput(), Moves(0, 1), Update);
        Assert.Equal(0, Vector3.Distance(new(100, 210, 0), view.Eyes), .01f);
        view.Fly(new FpsInput(), default(FpsInputFrame) with { JumpHeld = true }, .1f);
        Assert.Equal(220, view.Eyes.Y, .01f);
        land.Floor = 300;
        view.Fly(new FpsInput(), Moves(0, 1), Update);
        Assert.Equal(300.4f, view.Eyes.Y, .01f);
        land.Floor = 10;
        view.Fly(new FpsInput(), Moves(0, 1), Update);
        Assert.Equal(300.4f, view.Eyes.Y, .01f);
    }

    [Fact]
    public void With_the_keys_for_jumping_and_crouching_it_goes_straight_up_and_down()
    {
        FlyingView view = new(new Land());
        view.Lift();
        view.Choose(12);
        view.Fly(new FpsInput(), default(FpsInputFrame) with { JumpHeld = true }, .1f);
        Assert.Equal(0, Vector3.Distance(Eyes + 1.2f * Vector3.UnitY, view.Eyes), .001f);
        view.Fly(new FpsInput(), default(FpsInputFrame) with { CrouchHeld = true }, .1f);
        Assert.Equal(0, Vector3.Distance(Eyes, view.Eyes), .001f);
    }

    [Fact]
    public void The_speeds_go_from_a_walk_to_some_hundred_metres_a_second_and_stop_at_both_ends()
    {
        FlyingView view = new(new Land { Floor = null });
        view.Faster(-1);
        Assert.Equal(4, view.Speed);
        List<float> speeds = [view.Speed];
        for (float before = 0; before != view.Speed; speeds.Add(view.Speed))
        {
            before = view.Speed;
            view.Faster(1);
        }
        Assert.Equal(500, speeds[^1]);
        Assert.Equal(speeds.Order(), speeds);
        view.Choose(65);
        Assert.Equal(60, view.Speed);
        view.Choose(1);
        Assert.Equal(4, view.Speed);
        view.Choose(9999);
        Assert.Equal(500, view.Speed);
        // It is as fast as before when it lifts off again.
        view.Lift();
        view.Return();
        view.Lift();
        Assert.Equal(500, view.Speed);
    }

    [Fact]
    public void Two_keys_are_no_faster_than_one_and_half_a_stick_is_half_as_fast()
    {
        Assert.Equal(1, Far(Moves(1, 1)), .001f);
        Assert.Equal(1, Far(Moves(0, 1) with { JumpHeld = true }), .001f);
        Assert.Equal(.5f, Far(Moves(0, .5f)), .001f);
        Assert.Equal(0, Far(Moves(0, 0)));

        // In parts of a second's flight.
        static float Far(FpsInputFrame frame)
        {
            FlyingView view = new(new Land { Floor = null });
            view.Lift();
            view.Fly(new FpsInput(), frame, .1f);
            return Vector3.Distance(Eyes, view.Eyes) / (view.Speed * .1f);
        }
    }

    [Fact]
    public void An_update_that_took_long_throws_it_no_further_than_a_short_one()
    {
        FlyingView view = new(new Land { Floor = null });
        view.Lift();
        view.Choose(500);
        view.Fly(new FpsInput(), Moves(0, 1), 3);
        Assert.Equal(50, Vector3.Distance(Eyes, view.Eyes), .01f);
    }

    [Fact]
    public void It_stays_above_the_ground_and_goes_along_it()
    {
        Land land = new();
        FlyingView view = new(land);
        view.GoOver(0, 0, 2, new LookState(0, float.DegreesToRadians(-45)));
        Assert.Equal((new Vector3(0, 12, 0), 2f), (view.Eyes, view.Above));
        for (int i = 0; i < 60; i++) view.Fly(new FpsInput(), Moves(0, 1), Update);
        Assert.Equal(10.4f, view.Eyes.Y, .0001f);
        Assert.InRange(view.Eyes.Z, -3, -2.7f);
        // Nobody is put into the ground either.
        view.GoOver(5, 5, 0, default);
        Assert.Equal(10.4f, view.Eyes.Y, .0001f);
        land.Floor = null;
        Assert.Null(view.Above);
    }

    [Fact]
    public void Why_the_player_cant_be_set_down_is_told_until_it_flies_on()
    {
        Land land = new() { Says = "It is too steep." };
        FlyingView view = new(land);
        Assert.False(view.SetDown());
        Assert.Empty(land.Asked);
        view.Lift();
        Assert.False(view.SetDown());
        Assert.Equal((true, "It is too steep."), (view.IsUp, view.WhyNot));
        view.Fly(new FpsInput(), default, Update);
        Assert.NotNull(view.WhyNot);
        view.Fly(new FpsInput(), Moves(0, 1), Update);
        Assert.Null(view.WhyNot);
        land.Says = null;
        Assert.True(view.SetDown());
        Assert.Equal([Eyes, view.Eyes], land.Asked);
        // The player stands there only once the game says so.
        Assert.True(view.IsUp);
    }

    [Fact]
    public void It_stays_over_the_same_ground_when_the_game_moves_its_origin()
    {
        FlyingView view = new(new Land());
        view.Lift();
        view.MoveOrigin(new(-1000, 0, 200));
        Assert.Equal(Eyes + new Vector3(-1000, 0, 200), view.Eyes);
    }

    [Fact]
    public void One_is_set_down_on_what_lies_under_the_point_where_there_is_room_and_it_isnt_steep() => Bed.Run([Table, Roof], bed =>
    {
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        Assert.Equal((new Vector3(0, 0, 0), LandingStop.None), Under(0, 30, 0));
        Assert.Equal((new Vector3(4, .8f, 0), LandingStop.None), Under(4, 30, 0));
        // From above it is a roof to stand on, and from below it there is no room.
        Assert.Equal((new Vector3(0, 1.6f, 6), LandingStop.None), Under(0, 30, 6));
        Assert.Equal((new Vector3(0, 0, 6), LandingStop.NoRoom), Under(0, 1, 6));
        // Half in the table.
        Assert.Equal(LandingStop.NoRoom, Under(2.9f, 30, 0).Stop);
        Assert.Equal(LandingStop.NoGround, Under(40, 30, 0).Stop);
        Assert.Equal(LandingStop.NoGround, Under(0, 101, 0).Stop);
        bed.LaySlope(30);
        Assert.Equal(LandingStop.None, Under(0, 60, 0).Stop);
        bed.LaySlope(60);
        Assert.Equal(LandingStop.TooSteep, Under(0, 60, 0).Stop);

        (Vector3 Feet, LandingStop Stop) Under(float x, float y, float z)
        {
            Landing under = Landing.Under(ground, Bed.Person, new(x, y, z), within: 100, steepest: float.DegreesToRadians(45));
            return (under.Feet with { Y = MathF.Round(under.Feet.Y, 3) }, under.Stop);
        }
    });

    private static readonly Solid Table = new(new(3, 0, -1), new(5, .8f, 1)), Roof = new(new(-2, 1.4f, 4), new(2, 1.6f, 8));

    private static FpsInputFrame Moves(float aside, float ahead) => default(FpsInputFrame) with { Movement = new(aside, ahead) };

    /// <summary>Level ground, and a player on it.</summary>
    private sealed class Land : IFlownOver
    {
        internal float? Floor { get; set; } = 10;
        internal string? Says { get; set; }
        internal List<Vector3> Asked { get; } = [];
        public (Vector3 Eyes, LookState Look) Player => (FlyingViewTests.Eyes, new(.3f, -.1f));
        public float? GroundUnder(Vector3 eyes) => Floor;
        public string? SetDown(Vector3 eyes, LookState look)
        {
            Asked.Add(eyes);
            return Says;
        }
    }
}
