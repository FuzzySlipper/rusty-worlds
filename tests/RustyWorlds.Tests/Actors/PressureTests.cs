using System.Numerics;
using RustyWorlds.Actors;
using Xunit;

namespace RustyWorlds.Tests.Actors;

/// <summary>Whose turn it is to hurt somebody (docs/fighting.md), without a game around it.</summary>
public sealed class PressureTests
{
    private static readonly PressureValues Loose = new() { Pause = 2, AtOnce = 2, Knows = 5, UnknownLast = true, FirstMisses = true };
    private readonly Pressure pressure = new(Loose);

    private Threat Known()
    {
        Threat one = pressure.Adds();
        one.Noticed();
        return one;
    }

    /// <summary>The more a hit took, the longer the pause. A small one never shortens it.</summary>
    [Fact]
    public void The_pause_goes_by_what_the_hit_took()
    {
        pressure.Hurt(.3f);
        Assert.Equal(6, pressure.Left);
        pressure.Hurt(.1f);
        Assert.Equal(6, pressure.Left);
        pressure.Step(5);
        pressure.Hurt(.1f);
        Assert.Equal(2, pressure.Left);
        pressure.Step(3);
        Assert.Equal(0, pressure.Left);
    }

    [Theory]
    [InlineData(new float[0], true)]
    [InlineData(new[] { .5f }, true)]
    [InlineData(new[] { .8f }, false)]
    [InlineData(new[] { 1.2f }, false)]
    [InlineData(new[] { .2f, .5f }, false)]
    public void Only_so_many_blows_are_under_way_and_no_two_hit_together(float[] others, bool may)
    {
        Threat who = Known();
        Coming[] coming = [.. others.Select(hits => new Coming(Known(), hits, IsShot: false))];
        Assert.Equal(may, pressure.HasTurn(who, 1, 0, 2, coming));
        Assert.Equal(!may, who.WantsTurn);
    }

    /// <summary>A shot isn't one of the blows at once, but it keeps its distance in time from them.</summary>
    [Fact]
    public void A_shot_takes_nobodys_turn()
    {
        Threat who = Known(), archer = Known();
        Assert.True(pressure.HasTurn(who, 1, 0, 2, [new(archer, .3f, true), new(archer, .5f, true), new(archer, 2, true)]));
        Assert.False(pressure.HasTurn(who, 1, 0, 2, [new(archer, .9f, true)]));
    }

    /// <summary>Where they look decides who comes first, and never that nobody comes.</summary>
    [Fact]
    public void Whoever_is_not_known_about_goes_last_but_goes()
    {
        Threat known = Known(), unknown = pressure.Adds();
        Assert.False(pressure.Knows(unknown));
        Assert.True(pressure.HasTurn(unknown, 1, 0, 2, []));
        Coming[] near = [new(unknown, 1, false)];
        Assert.False(pressure.HasTurn(known, 1, 0, 2, near));
        Assert.False(pressure.HasTurn(unknown, 1, 1.9f, 2, []));
        Assert.True(pressure.HasTurn(unknown, 1, 2, 2, []));
        known.LetsGo();
        Assert.True(pressure.HasTurn(unknown, 1, 0, 2, []));
        Assert.False(pressure.HasTurn(known, 1, 0, 2, near));
        pressure.Values = Loose with { UnknownLast = false };
        Assert.True(pressure.HasTurn(unknown, 1, 0, 2, []));
    }

    /// <summary>They are known about for a while after they were last seen or heard.</summary>
    [Fact]
    public void What_is_known_fades()
    {
        Threat one = Known();
        pressure.Step(4.9f);
        Assert.True(pressure.Knows(one));
        pressure.Step(.2f);
        Assert.False(pressure.Knows(one));
        one.Shoots();
        Assert.True(pressure.Knows(one));
    }

    [Fact]
    public void Why_a_shot_is_spared()
    {
        Threat archer = Known(), other = Known();
        Assert.Equal(Spared.First, Why());
        archer.Shoots();
        Assert.Equal(Spared.No, Why());
        Assert.Equal(Spared.AnotherShot, Why(new Coming(other, 9, true)));
        Assert.Equal(Spared.ABlow, Why(new Coming(other, .8f, false)));
        Assert.Equal(Spared.No, Why(new Coming(other, .5f, false)));
        pressure.Hurt(.1f);
        Assert.Equal(Spared.JustHit, Why());

        Spared Why(params Coming[] coming) => pressure.Settles(archer, 1, 20, false, coming).Why;
    }

    /// <summary>From near nobody misses on purpose. A first shot may hit after they have aimed for twice as long, and any other once nothing speaks against it.</summary>
    [Fact]
    public void From_near_they_go_on_aiming()
    {
        Threat archer = Known();
        Assert.Equal(new(Spared.First, true), pressure.Settles(archer, 1, 4.9f, false, []));
        Assert.Equal(new(Spared.No, false), pressure.Settles(archer, 1, 4.9f, true, []));
        Assert.Equal(new(Spared.First, false), pressure.Settles(archer, 1, 5, true, []));
        pressure.Hurt(.1f);
        Assert.Equal(new(Spared.JustHit, true), pressure.Settles(archer, 1, 4.9f, true, []));
    }

    /// <summary>A shot that isn't meant to hit goes past on the side that they are going away from, and never through them.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(.2f, 0)]
    [InlineData(3, -1)]
    [InlineData(-3, 1)]
    public void A_spared_shot_goes_wide_of_them(float going, float side)
    {
        Vector3 way = -Vector3.UnitZ, feet = new(1, 0, -20);
        Assert.Equal(side, WideShot.Side(way, new(going, 0, 0)));
        float to = side == 0 ? 1 : side;
        Vector3 ear = WideShot.PastTheEar(feet, way, to, .3f, 1.5f), ground = WideShot.IntoTheGround(feet, way, to);
        Assert.Equal((to * .65f, 1.5f, 0), (ear.X - 1, ear.Y, ear.Z + 20), (one, other) => MathF.Abs(one.Item1 - other.Item1) < 1e-5f && one.Item2 == other.Item2 && one.Item3 == other.Item3);
        Assert.Equal((0, -18.7f), (ground.Y, ground.Z));
    }

    /// <summary>Up and down don't count, and neither does a wider view.</summary>
    [Theory]
    [InlineData(44, 0, true)]
    [InlineData(46, 0, false)]
    [InlineData(-44, 30, true)]
    [InlineData(180, 0, false)]
    public void In_the_picture_is_45_degrees_to_either_side(float degrees, float high, bool seen)
    {
        (float sin, float cos) = MathF.SinCos(degrees * MathF.PI / 180);
        Assert.Equal(!seen, Pressure.Unseen(new(3, 0, 3), -Vector3.UnitZ, new(3 + sin * 9, high, 3 - cos * 9)));
    }

    /// <summary>Loading brings no mercy and takes none away.</summary>
    [Fact]
    public void A_save_keeps_the_pause_and_what_is_known()
    {
        Threat archer = Known();
        archer.Shoots();
        pressure.Hurt(.2f);
        pressure.Step(1.5f);
        Pressure loaded = new(Loose) { Left = pressure.Left };
        Threat again = loaded.Adds();
        again.State = archer.State;
        Assert.Equal((2.5f, 1.5f, true, false), (loaded.Left, again.SinceKnown, again.HasShot, again.WantsTurn));
    }

    /// <summary>Whoever waits for their turn goes on waiting, for as long as they have already. Otherwise somebody else would come first after loading, and whoever nobody knows about would let the others go first all over again.</summary>
    [Fact]
    public void A_save_keeps_who_waits_for_their_turn_and_for_how_long()
    {
        Threat waits = Known();
        Assert.False(pressure.HasTurn(waits, .8f, 0, 2, [new Coming(Known(), .8f, false)]));
        pressure.Step(.75f);
        Pressure loaded = new(Loose);
        Threat again = loaded.Adds();
        again.State = waits.State;
        Assert.Equal((true, .75f, .75f), (again.WantsTurn, again.Waited, again.State.SinceAsked));
        loaded.Step(.25f);
        Assert.Equal(1f, again.Waited);
    }

    /// <summary>Whoever has gone counts for nobody any more, and their first shot is one again when they come back.</summary>
    [Fact]
    public void Whoever_is_dropped_keeps_nobody_waiting()
    {
        Threat known = Known(), unknown = pressure.Adds();
        Assert.False(pressure.HasTurn(known, 1, 0, 2, [new(unknown, 1, false)]));
        Assert.False(pressure.HasTurn(unknown, 1, 0, 2, []));
        pressure.Drops(known);
        Assert.True(pressure.HasTurn(unknown, 1, 0, 2, []));
        Assert.Single(pressure.Threats);
    }
}
