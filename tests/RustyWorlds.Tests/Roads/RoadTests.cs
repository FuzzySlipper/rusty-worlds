using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Roads;

namespace RustyWorlds.Tests.Roads;

/// <summary>Where someone is on a road who has come so far, and how far someone has come who stands beside it.</summary>
public sealed class RoadTests
{
    /// <summary>28 metres east, 28 north and 28 east, two metres up on the way, with a gate at the second bend.</summary>
    internal static Road Bent { get; } = new("bent", "heath", [new(0, 0, 0), new(28, 0, 0), new(28, 2, -28), new(56, 2, -28)], new Gate("gate", 56));

    [Theory]
    [InlineData(0, 0, 0, 0, 90)]
    [InlineData(14, 14, 0, 0, 90)]
    [InlineData(28, 28, 0, 0, 90)]
    [InlineData(42, 28, 1, -14, 0)]
    [InlineData(56, 28, 2, -28, 0)]
    [InlineData(70, 42, 2, -28, 90)]
    [InlineData(84, 56, 2, -28, 90)]
    [InlineData(100, 56, 2, -28, 90)]
    public void Someone_who_has_come_so_far_is_there_and_turned_the_way_they_go(double metres, float x, float y, float z, float degrees)
    {
        Spot at = Bent.At(metres);
        Assert.Equal(("heath", new Vector3(x, y, z)), (at.Place, at.Feet));
        Assert.Equal(degrees, float.RadiansToDegrees(at.Yaw), .01f);
    }

    [Fact]
    public void Its_length_is_measured_flat() => Assert.Equal(84, Bent.Length);

    [Theory]
    // Pushed off the second leg to within six metres of the third, but that is behind the gate.
    [InlineData(50, 38, -22, 50)]
    // Pushed back round the first bend, and forward round it.
    [InlineData(30, 26, 0, 26)]
    [InlineData(26, 28, -3, 31)]
    // Inside the bend both legs are as near.
    [InlineData(27, 27, -1, 27)]
    // Pushed beyond the gate, and before the beginning.
    [InlineData(54, 40, -28, 56)]
    [InlineData(3, -5, 1, 0)]
    public void Someone_pushed_off_belongs_to_the_stretch_they_were_on(double had, float x, float z, double metres) =>
        Assert.Equal(metres, Bent.Nearest(new Vector3(x, 0, z), had, most: 56), 6);

    [Fact]
    public void Someone_beyond_the_gate_is_not_led_back_through_it() => Assert.Equal(56, Bent.Nearest(new Vector3(28, 0, -20), 58, least: 56));

    [Fact]
    public void Someone_beneath_a_bridge_of_their_own_road_is_not_up_on_it()
    {
        // Over the bridge going east, round, and back beneath it going north.
        Road looped = new("loop", "heath", [new(0, 5, 0), new(40, 5, 0), new(40, 0, 20), new(20, 0, 20), new(20, 0, -20)]);
        double beneath = 40 + 20 + 20 + 20;
        Assert.Equal((new Vector3(20, 5, 0), new Vector3(20, 0, 0)), (looped.At(20).Feet, looped.At(beneath).Feet));
        Assert.Equal((20, beneath), (looped.Nearest(new(20, 5, .5f), 19), looped.Nearest(new(20.5f, 0, 0), beneath - 1)));
    }

    [Fact]
    public void A_road_that_leads_nowhere_and_a_gate_beyond_its_end_are_refused()
    {
        Assert.Throws<ArgumentException>(() => new Road("up", "heath", [new(1, 0, 1), new(1, 9, 1)]));
        Assert.Throws<ArgumentException>(() => new Road("short", "heath", [new(0, 0, 0), new(5, 0, 0)], new Gate("gate", 6)));
        Assert.Throws<ArgumentException>(() => new Road("lost", "heath", [new(0, 0, 0), new(float.NaN, 0, 0)]));
    }

    [Theory]
    [InlineData(84, 56, 2, -28, -90)]
    [InlineData(70, 42, 2, -28, -90)]
    [InlineData(56, 28, 2, -28, -90)]
    [InlineData(42, 28, 1, -14, -180)]
    [InlineData(28, 28, 0, 0, -180)]
    [InlineData(14, 14, 0, 0, -90)]
    [InlineData(0, 0, 0, 0, -90)]
    public void Going_backward_matches_a_reversed_road_at_every_point_and_bend(double metres, float x, float y, float z, float degrees)
    {
        Road reversed = new("reversed", "heath", Bent.Points.Reverse());
        Spot back = Bent.At(metres, RoadDirection.Backward);
        Spot mirrored = reversed.At(Bent.Length - metres);
        Assert.Equal(("heath", new Vector3(x, y, z)), (back.Place, back.Feet));
        Assert.Equal(mirrored.Feet, back.Feet);
        Assert.Equal(degrees, MathF.Round(float.RadiansToDegrees(back.Yaw), 2), .01f);
        Assert.Equal(MathF.Round(float.RadiansToDegrees(mirrored.Yaw), 2), MathF.Round(float.RadiansToDegrees(back.Yaw), 2), .01f);
    }

    [Theory]
    [InlineData(0, RoadDirection.Forward, 0)]
    [InlineData(30, RoadDirection.Forward, 0)]
    [InlineData(56, RoadDirection.Forward, 0)]
    [InlineData(60, RoadDirection.Forward, 1)]
    [InlineData(84, RoadDirection.Backward, 1)]
    [InlineData(60, RoadDirection.Backward, 1)]
    [InlineData(56, RoadDirection.Backward, 1)]
    [InlineData(30, RoadDirection.Backward, 0)]
    [InlineData(0, RoadDirection.Backward, 0)]
    public void PassedAt_places_a_gate_at_the_start_ahead_in_either_direction(double metres, RoadDirection direction, int expected) =>
        Assert.Equal(expected, Bent.PassedAt(metres, direction));
}
