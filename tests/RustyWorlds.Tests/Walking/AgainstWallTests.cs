using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// Someone right against a wall is no safer there. The Engine leaves out the cell they stand in when a body fits nowhere
/// it tries in it, and names no point near them, so what brings attackers is the ground a <see cref="Footing"/> finds
/// beside them.
/// </summary>
public sealed class AgainstWallTests
{
    private const float Seconds = 1f / 60, Stride = Bed.Speed * Seconds, Thick = .1f;
    // As far as the walking scene's pack does. The ground found is the middle of a cell, which on cells of 0.8 m can be
    // 1.2 m from someone in a corner.
    private const float Reach = 1.5f;
    private static readonly Vector3 Min = new(-8, -2, -8), Max = new(8, 4, 8);

    [Theory]
    [InlineData(.25, false)]
    [InlineData(.5, false)]
    [InlineData(.8, false)]
    [InlineData(.25, true)]
    [InlineData(.8, true)]
    public void Someone_right_against_a_wall_or_in_a_corner_is_struck(double cell, bool pushed)
    {
        int offGrid = 0;
        foreach ((float degrees, bool corner) in new[] { (0f, false), (0f, true), (20f, false), (45f, true), (70f, true) })
            for (float face = 0; face < cell - .001; face += (float)cell / 6)
                Bed.Run([], bed =>
                {
                    Wall wall = new(degrees, face);
                    wall.Raise(bed, corner);
                    WalkGrid grid = bed.Grid(1, Min, Max, cell);
                    foreach (float back in new[] { .31f, .37f })
                    {
                        Vector3 target = wall.At(corner ? back : .1f, back);
                        Figure figure = new(1, wall.At(1, 3), Bed.Person);
                        (int struck, NavigationPathOutcome goal) = Chase(bed, grid, figure, target, pushed);
                        if (goal == NavigationPathOutcome.GoalNotWalkable) offGrid++;
                        Assert.True(struck > 30, $"{back} from a wall at {degrees} degrees, its face at {face}, they were struck {struck} times by one at {figure.Feet}.");
                    }
                });
        Assert.True(offGrid > 0, "Nobody stood where the grid has no cell, so this has shown nothing.");
    }

    [Theory]
    [InlineData(.25)]
    [InlineData(.5)]
    [InlineData(.8)]
    public void Someone_right_against_the_far_side_of_a_wall_draws_an_attacker_up_to_it_and_no_further(double cell)
    {
        for (float face = 0; face < cell - .001; face += (float)cell / 6)
            Bed.Run([], bed =>
            {
                Wall wall = new(0, face);
                wall.Raise(bed, corner: false);
                WalkGrid grid = bed.Grid(1, Min, Max, cell);
                Figure figure = new(1, wall.At(1, -3), Bed.Person);
                Assert.Equal(0, Chase(bed, grid, figure, wall.At(.1f, .31f), pushed: false).Struck);
                float room = face - Thick - figure.Feet.Z - Bed.Person.Radius;
                Assert.True(room > -.001f && room < cell, $"With the wall's face at {face} it stopped {room} m from the far side.");
            });
    }

    /// <summary>Four seconds after someone who stands still: how often it struck, and what the Engine says of where they stand.</summary>
    private static (int Struck, NavigationPathOutcome Goal) Chase(Bed bed, WalkGrid grid, Figure figure, Vector3 target, bool pushed)
    {
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session));
        Pursuit pursuit = new(new Wayfinder(ground, new WalkRules { Footing = new Footing(ground, [grid], new(6, 1), within: 0, againAfter: 0), Backoff = new(8, 64) }));
        PursuitMemory memory = default;
        int struck = 0;
        for (ulong step = 1; step <= 240; step++)
        {
            bool inSight = !ground.Barriers.Stops(Reaching.Look, figure.Feet + Vector3.UnitY, target + Vector3.UnitY);
            PursuitStep next = pursuit.Step(figure.Walker, ref memory, new Quarry(100, target, .3f, Noticed: true, inSight, Figures.Planar(figure.Feet - target)),
                new PursuitOrder(PursuitMove.Chase, Reach), new Gait(Stride, Seconds, [1], 4096, step));
            if (next.StrikeDue) struck++;
            if (pushed) figure.Push(bed, next.Walk, Seconds);
            else figure.Place(next.Walk);
        }
        return (struck, ground.Ask(1, grid.Middle(0, 6, 0), target, 1, 4096).Outcome);
    }

    /// <summary>A thin wall across the floor, turned about its middle, its face so far off it.</summary>
    private readonly record struct Wall(float Degrees, float Face)
    {
        private Quaternion Turn => Quaternion.CreateFromAxisAngle(Vector3.UnitY, Degrees * MathF.PI / 180);

        /// <summary>A point on the floor so far along the wall and out from its face; in a corner, out from the other wall's too.</summary>
        internal Vector3 At(float along, float outward) => Vector3.Transform(new Vector3(Face + along, 0, Face + outward), Turn);

        internal void Raise(Bed bed, bool corner)
        {
            // The walls of a corner end, so one who makes for the ground behind them gets there.
            List<Solid> parts = corner
                ? [new(new(Face - Thick, 0, Face - Thick), new(Face + 3, 3, Face)), new(new(Face - Thick, 0, Face), new(Face, 3, Face + 3))]
                : [new(new(-12, 0, Face - Thick), new(12, 3, Face))];
            bed.Stand(Turn, [.. parts]);
        }
    }
}
