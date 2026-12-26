using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// Ramps and stairs that a body walks up and down by itself, and whether the grid leads the same ways. Each rises toward -z from a
/// level floor and ends on another.
/// </summary>
public sealed class SlopeTests
{
    /// <summary>A stair is of steps so high and so deep: small ones, as in a cellar, and some higher than the Engine's own drop. A ramp is as steep as it is high.</summary>
    [Theory]
    [InlineData(.4f, .25f, .25f, .5f)]
    [InlineData(.4f, .5f, .25f, .5f)]
    [InlineData(.4f, .8f, .2f, .4f)]
    [InlineData(.75f, .5f, .45f, .8f)]
    [InlineData(.75f, .8f, .45f, .8f)]
    [InlineData(.4f, .25f, 0, 1)]
    [InlineData(.4f, .5f, 0, 1)]
    [InlineData(.75f, .8f, 0, 1)]
    public void What_a_body_walks_up_and_down_the_grid_leads_up_and_down(float step, float cell, float rise, float tread) => Bed.Run([], bed =>
    {
        const float high = 3.6f;
        if (rise == 0) Lay(bed, (9, 0), (0, 0), (-high, high), (-12, high));
        else bed.Lay([new(new(-6, -1, -12), new(6, 0, 9)), .. Enumerable.Range(0, (int)MathF.Round(high / rise)).Select(i => new Solid(new(-6, 0, -12), new(6, (i + 1) * rise, -i * tread)))]);
        CharacterControllerConfig body = Steps(bed, step, .3f);
        Vector3 below = new(.1f, 0, 6), above = new(.1f, high, -10);
        Assert.Equal((true, true), (Walks(bed, body, below, above), Walks(bed, body, above, below)));
        Grid(bed, body, cell, below, above);
        Assert.Equal((NavigationPathOutcome.Reached, NavigationPathOutcome.Reached), (Route(bed, below, above), Route(bed, above, below)));
    });

    /// <summary>
    /// The floor falls away before the ramp, and the ramp begins again as high as the floor, a hand's breadth on. A body walks over that and
    /// up. The grid leads only down, which is a fault of the Engine's (rusty-engine #12794). When this fails because the way up is
    /// Reached, the fault is mended: expect that then.
    /// </summary>
    [Fact]
    public void Over_a_groove_and_up_a_ramp_a_body_walks_and_the_grid_does_not_lead() => Bed.Run([], bed =>
    {
        Lay(bed, [(9, 0), (.4f, 0), (-.4f, -.8f)], [(-.6f, 0), (-3.6f, 3), (-12, 3)]);
        CharacterControllerConfig body = Steps(bed, .75f, .25f);
        Vector3 below = new(.1f, 0, 6), above = new(.1f, 3, -10);
        Assert.Equal((true, true), (Walks(bed, body, below, above), Walks(bed, body, above, below)));
        Grid(bed, body, .25f, below, above);
        Assert.Equal((NavigationPathOutcome.NoPath, NavigationPathOutcome.Reached), (Route(bed, below, above), Route(bed, above, below)));
    });

    /// <summary>The Engine's own drop is 0.4 m and stays so, whatever the body steps up.</summary>
    [Fact]
    public void A_grid_whose_walkers_could_not_come_down_what_they_climb_is_refused() => Bed.Run([], bed =>
    {
        CollisionNavigationConfig config = bed.Engine.Spatial.DefaultCollisionNavigationConfig() with { GridId = 7 };
        _ = new WalkGrid(bed.Engine.Spatial, bed.Session, config);
        ArgumentException refused = Assert.Throws<ArgumentException>(() => new WalkGrid(bed.Engine.Spatial, bed.Session, config with { Character = Steps(bed, .75f, .3f) }));
        Assert.Contains("grid 7 step up 0.75 m and drop only 0.4 m", refused.Message, StringComparison.Ordinal);
        // The same number, though the drop is a double and the step a float, and that one is a little more.
        Assert.True(.6 < .6f);
        _ = new WalkGrid(bed.Engine.Spatial, bed.Session, config with { Character = Steps(bed, .6f, .3f), MaximumDrop = .6 });
    });

    private static CharacterControllerConfig Steps(Bed bed, float step, float radius) =>
        bed.Body with { Shape = bed.Body.Shape with { Radius = radius }, Surface = bed.Body.Surface with { MaximumStepHeight = step } };

    private static void Grid(Bed bed, CharacterControllerConfig body, float cell, Vector3 below, Vector3 above)
    {
        // Low cells need more than one level looked through for a step.
        uint levels = (uint)MathF.Ceiling(body.Surface.MaximumStepHeight / cell);
        WalkGrid grid = new(bed.Engine.Spatial, bed.Session, bed.Engine.Spatial.DefaultCollisionNavigationConfig() with
        {
            GridId = 1, CellSize = cell, Character = body, MaximumDrop = body.Surface.MaximumStepHeight, VerticalSearchCells = levels,
        });
        grid.Derive(new(-4, -2, above.Z - 1), new(4, above.Y + 2, below.Z + 1));
    }

    private static NavigationPathOutcome Route(Bed bed, Vector3 from, Vector3 to) =>
        bed.Engine.Spatial.EvaluateNavigationStep(new NavigationStepRequest(bed.Session, from, to, 1, 8192, 1)).Outcome;

    /// <summary>Whether a body that is pushed straight on gets there.</summary>
    private static bool Walks(Bed bed, CharacterControllerConfig body, Vector3 from, Vector3 to)
    {
        Figure figure = new(1, from, Bed.Person);
        for (int i = 0; i < 300 && Figures.Planar(to - figure.Feet) > .2f; i++) figure.Push(bed, new WalkStep { Feet = to, Kind = WalkKind.Walk }, 1f / 30, body: body);
        return Figures.Planar(to - figure.Feet) <= .2f && MathF.Abs(to.Y - figure.Feet.Y) < .1f;
    }

    /// <summary>Lays strips of ground 12 m wide, each along such a line of z and height.</summary>
    private static void Lay(Bed bed, params (float Z, float Y)[][] strips)
    {
        List<Vector3> vertices = [];
        List<Triangle> triangles = [];
        foreach ((float Z, float Y)[] strip in strips)
            for (int i = 0; i < strip.Length; i++)
            {
                uint first = (uint)vertices.Count;
                vertices.AddRange([new(-6, strip[i].Y, strip[i].Z), new(6, strip[i].Y, strip[i].Z)]);
                if (i > 0) triangles.AddRange([new(first - 2, first - 1, first + 1), new(first - 2, first + 1, first)]);
            }
        bed.Lay([.. vertices], [.. triangles]);
    }
    private static void Lay(Bed bed, params (float Z, float Y)[] strip) => Lay(bed, [strip]);
}
