using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// Ramps and stairs that a body walks up and down by itself, and whether the grid leads the same ways. Each rises toward -z from a
/// level floor and ends on another.
/// </summary>
public sealed class SlopeTests
{
    /// <summary>A stair is of steps so high and so deep: small ones, as in a cellar, ordinary ones less deep than the body is wide, and some higher than the Engine's own drop. A ramp is as steep as it is high.</summary>
    [Theory]
    [InlineData(.4f, .25f, .25f, .5f)]
    [InlineData(.4f, .5f, .25f, .5f)]
    [InlineData(.4f, .8f, .2f, .4f)]
    [InlineData(.4f, .25f, .18f, .28f)]
    [InlineData(.4f, .5f, .2f, .3f)]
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
    /// up, so the grid leads there too.
    /// </summary>
    [Fact]
    public void Over_a_groove_and_up_a_ramp_the_grid_leads_where_a_body_walks() => Bed.Run([], bed =>
    {
        Lay(bed, [(9, 0), (.4f, 0), (-.4f, -.8f)], [(-.6f, 0), (-3.6f, 3), (-12, 3)]);
        CharacterControllerConfig body = Steps(bed, .75f, .25f);
        Vector3 below = new(.1f, 0, 6), above = new(.1f, 3, -10);
        Assert.Equal((true, true), (Walks(bed, body, below, above), Walks(bed, body, above, below)));
        Grid(bed, body, .25f, below, above);
        Assert.Equal((NavigationPathOutcome.Reached, NavigationPathOutcome.Reached), (Route(bed, below, above), Route(bed, above, below)));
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

    /// <summary>
    /// The Engine has nobody stand on a cell from much below its floor, so on a steep ramp the lower part of each cell is off the
    /// grid. The way leads across it all the same, and nobody turns back there for the ground behind them.
    /// </summary>
    [Theory]
    [InlineData(.5, false)]
    [InlineData(.8, false)]
    [InlineData(1, false)]
    [InlineData(.5, true)]
    [InlineData(.8, true)]
    [InlineData(1, true)]
    public void Nobody_with_a_footing_turns_back_on_a_ramp_as_steep_as_a_body_walks(double cell, bool pushed) => Bed.Run([], bed =>
    {
        float steepest = MathF.Tan((float)bed.Body.Surface.MaximumSlopeRadians) * .98f, size = (float)cell;
        foreach (float rise in new[] { .1f, .2f, .3f, .5f, .8f, 1, steepest })
        {
            // A round body touches a slope beside its middle, and so stands a little over the ground there.
            float over = Bed.Person.Radius * (MathF.Sqrt(1 + rise * rise) - 1);
            bed.LaySlope(rise * 40);
            WalkGrid grid = new(bed.Engine.Spatial, bed.Session, bed.Engine.Spatial.DefaultCollisionNavigationConfig() with
            {
                GridId = 1, CellSize = cell, Character = bed.Body, DiagonalNeighbors = true,
                // Over 45 degrees the next cell is more than one level up.
                VerticalSearchCells = 2,
            });
            grid.Derive(new(-10, -2, -10), new(10, 42, 10));
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
            foreach (bool up in new[] { true, false })
                foreach (float aside in new[] { 0, 5.5f })
                {
                    Vector3 low = At(Middle(-2.87f), Middle(6)), high = At(Middle(-2.87f + aside), Middle(-6)), goal = up ? high : low;
                    Wayfinder ways = new(ground, new WalkRules { Footing = new Footing(ground, [grid], new(6, 1), 0, 0) });
                    Figure figure = new(1, up ? low : high, Bed.Person);
                    ulong step = 0;
                    // One pushed climbs the steepest at a third of its speed.
                    for (; step < 1500 && Figures.Planar(figure.Feet - goal) > .2f; step++)
                    {
                        WalkStep next = ways.Step(figure.Walker, new WalkRequest(goal, Bed.Speed / 60, 1f / 60, [1], 8192, step + 1));
                        if (pushed) figure.Push(bed, next, 1f / 60);
                        else figure.Place(next with { Feet = At(next.Feet.X, next.Feet.Z) });
                    }
                    Assert.True(step < 1500, $"With a rise of {rise:0.00}, going {(up ? "up" : "down")} and {aside} m aside, it is at {figure.Feet} and not at {goal}.");
                }

            float Middle(float at) => (MathF.Floor(at / size) + .5f) * size;
            Vector3 At(float x, float z) => new(x, (20 - z) * rise + over, z);
        }
    });

    /// <summary>
    /// One that backs off asks for the very next step. Where the lower part of each cell is off the grid it stops at the first such place, and
    /// with a footing it goes to and fro there. A grid for slopes has it back all the way down, and up.
    /// </summary>
    [Theory]
    [InlineData(.5)]
    [InlineData(.8)]
    [InlineData(1)]
    public void One_that_backs_off_down_a_ramp_goes_on_where_the_grid_is_for_slopes(double cell) => Bed.Run([], bed =>
    {
        const float stride = 2.5f / 60;
        float steepest = MathF.Tan((float)bed.Body.Surface.MaximumSlopeRadians) * .98f;
        foreach (float rise in new[] { .2f, .5625f, .8f, steepest })
        {
            float over = Bed.Person.Radius * (MathF.Sqrt(1 + rise * rise) - 1);
            bed.LaySlope(rise * 40);
            // Over 45 degrees the next cell is more than one level up.
            CollisionNavigationConfig config = bed.Engine.Spatial.DefaultCollisionNavigationConfig() with { GridId = 1, CellSize = cell, Character = bed.Body, DiagonalNeighbors = true, VerticalSearchCells = 2 };
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
            Assert.Equal(rise < .5f, Backs(config, down: true) is null);
            Assert.Null(Backs(WalkGrid.ForSlopes(config), down: true));
            Assert.Null(Backs(WalkGrid.ForSlopes(config), down: false));

            // Where it stood still or turned back, if it did.
            Vector3? Backs(CollisionNavigationConfig settings, bool down)
            {
                WalkGrid grid = new(bed.Engine.Spatial, bed.Session, settings);
                grid.Derive(new(-10, -2, -10), new(10, 42, 10));
                Wayfinder ways = new(ground, new WalkRules { Footing = new Footing(ground, [grid], new(6, 1), 0, 0) });
                float way = down ? 1 : -1;
                Figure figure = new(1, At(-6 * way), Bed.Person);
                for (ulong step = 1; figure.Feet.Z * way < 6; step++)
                {
                    float before = figure.Feet.Z;
                    WalkStep next = ways.Step(figure.Walker, new WalkRequest(At(before + 1.5f * way), stride, 1f / 60, [1], 8192, step) { ToSpot = true, Straight = At(before + stride * way) });
                    figure.Place(next with { Feet = At(next.Feet.Z) });
                    if ((figure.Feet.Z - before) * way <= .0005f) return figure.Feet;
                }
                return null;
            }

            Vector3 At(float z) => new(.1f, (20 - z) * rise + over, z);
        }
    });

    [Fact]
    public void A_grid_for_slopes_keeps_what_a_game_asks_for_beyond_that() => Bed.Run([], bed =>
    {
        CollisionNavigationConfig config = bed.Engine.Spatial.DefaultCollisionNavigationConfig() with { CellSize = .8, SnapAbove = 1.2 };
        Assert.Equal(config with { SnapBelow = .4 * Math.Sqrt(2) * Math.Tan(config.Character.Surface.MaximumSlopeRadians) }, WalkGrid.ForSlopes(config));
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
