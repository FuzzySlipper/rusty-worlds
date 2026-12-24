using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// Shut doors and a body wider than the capsule it walks in. Where there is room, all of it keeps clear of a leaf. It goes
/// by a door in the side of any passage it can walk along, as far off as the passage lets it, and stops only where all of
/// it is clear, a little way on if need be.
/// </summary>
public sealed class WideBodyTests
{
    private const float Seconds = 1f / 60, Stride = Bed.Speed * Seconds, HalfWidth = .7f, Thick = .1f, Walks = .3f;
    // The Engine rounds a route's points to a millimetre.
    private const float Touching = .002f;

    // A big cat, a bear and an ogre, say.
    private static readonly float[] Radii = [.59f, .99f, 1.34f];

    private static BodySize Wide(float radius) => new(radius, 1.8f) { WalksIn = Walks };

    /// <summary>A passage along z with a door in its east side, the middle of it so far off the grid's cell lines.</summary>
    private sealed record Passage(Bed Bed, WalkGrid Grid, WalkGround Ground, TestDoors Doors, Door Leaf, Solid[] Walls, float Middle, float Width)
    {
        internal void Set(bool shut)
        {
            Doors.Set(Leaf.Key, shut);
            Grid.Update();
        }

        internal float Most(float radius) => MathF.Min(radius, Width - Walks);

        internal static void Run(double cell, float width, float middle, bool shut, Action<Passage> test, float end = -16)
        {
            float west = middle - width / 2, east = middle + width / 2;
            Solid[] walls = [new(new(west - .3f, 0, -16), new(west, 3, 16)), new(new(east, 0, -16), new(east + .3f, 3, .13f - HalfWidth)), new(new(east, 0, .13f + HalfWidth), new(east + .3f, 3, 16)), new(new(west, 0, end - .3f), new(east, 3, end))];
            Bed.Run(walls, bed =>
            {
                Door leaf = new(7, new(east, 0, .13f - HalfWidth), new(east + Thick, 2.5f, .13f + HalfWidth), shut);
                TestDoors door = new(leaf);
                ShutDoors doors = new(door);
                // Nothing beyond the walls is on the grid, so no route goes round them.
                WalkGrid grid = bed.Grid(1, new(west - .3f, -2, -15), new(east + .3f, 4, 15), cell, doors);
                test(new(bed, grid, new(new Barriers(bed.Engine.Spatial, bed.Session, doors)), door, leaf, walls, middle, width));
            });
        }
    }

    [Theory]
    [InlineData(.25, false)]
    [InlineData(.5, false)]
    [InlineData(.8, false)]
    [InlineData(.5, true)]
    public void A_wide_body_goes_by_a_shut_door_in_the_side_of_any_passage_it_walks_along(double cell, bool pushed)
    {
        foreach (float width in new[] { 1.2f, 1.6f, 2.4f })
            foreach (float middle in new[] { 0, (float)cell / 3 })
            {
                Dictionary<(float Radius, int Way), int> open = [];
                foreach (bool shut in new[] { false, true })
                    Passage.Run(cell, width, middle, shut, passage =>
                    {
                        foreach (float radius in Radii)
                            foreach (int way in new[] { 1, -1 })
                            {
                                Wayfinder ways = new(passage.Ground, new WalkRules());
                                Figure figure = new(1, new(middle, 0, 5 * way), Wide(radius));
                                int step = 1;
                                for (; step <= 400 && figure.Feet.Z * way > -4.5f; step++)
                                {
                                    WalkStep next = ways.Step(figure.Walker, To(new(middle, 0, -5 * way), (ulong)step));
                                    if (!pushed) figure.Place(next);
                                    else figure.Push(passage.Bed, next, Seconds, shut ? new[] { new CharacterObstacle(7, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), passage.Leaf.Min, passage.Leaf.Max, true, Vector3.Zero, Vector3.Zero) } : default);
                                    if (!shut) continue;
                                    float room = Room(figure.Feet, passage.Leaf);
                                    // A pushed body turns with a little delay. Where the cells along the wall opposite are closed, one goes by a little nearer the leaf.
                                    float least = passage.Most(radius) == radius ? radius - (pushed ? .1f : Touching) : passage.Most(radius) - .13f;
                                    Assert.True(room >= least, $"A body of {radius} in a passage of {width} on cells of {cell} came {room:0.000} m from the leaf at {figure.Feet}.");
                                    AssertOffWalls(figure, passage);
                                }
                                if (!shut) open[(radius, way)] = step;
                                else Assert.True(step <= open[(radius, way)] * 1.12f, $"A body of {radius} in a passage of {width} on cells of {cell} took {step} steps, not {open[(radius, way)]}, and stands at {figure.Feet}.");
                            }
                    });
            }
    }

    [Theory]
    [InlineData(.25)]
    [InlineData(.8)]
    public void A_file_of_wide_bodies_goes_by_a_shut_door_in_the_side_of_a_narrow_passage(double cell)
    {
        foreach (float width in new[] { 1.2f, 1.6f })
            foreach (float radius in new[] { .99f, 1.34f })
                Passage.Run(cell, width, 0, shut: true, passage =>
                {
                    float apart = 2 * radius + .15f;
                    Figures file = new([.. Enumerable.Range(0, 3).Select(i => new Figure((ulong)i + 1, new(0, 0, 3 + i * apart), Wide(radius)))]);
                    Wayfinder ways = new(passage.Ground, new WalkRules { KeepApart = new BodiesApart(file, new()) });
                    for (ulong step = 1; step <= 500; step++)
                        foreach (Figure figure in file.All)
                        {
                            figure.Place(ways.Step(figure.Walker, To(new(0, 0, -12 + ((float)figure.Id - 1) * apart), step)));
                            Assert.True(Room(figure.Feet, passage.Leaf) >= passage.Most(radius) - .13f, $"{figure.Id} stands at {figure.Feet}.");
                            AssertOffWalls(figure, passage);
                        }
                    Assert.True(file.All.All(figure => figure.Feet.Z < -HalfWidth), $"Bodies of {radius} in a passage of {width}: {file.Where()}");
                });
    }

    /// <summary>A door in the wall of a room with a pillar in it: a body that is once clear of the leaf stays clear, wherever it goes.</summary>
    [Theory]
    [InlineData(.25)]
    [InlineData(.5)]
    [InlineData(.8)]
    public void Where_there_is_room_all_of_a_wide_body_goes_round_a_shut_door(double cell) => Bed.Run(
        [new(new(-6, 0, -.2f), new(-HalfWidth, 3, .2f)), new(new(HalfWidth, 0, -.2f), new(6, 3, .2f)), new(new(2.2f, 0, 2.6f), new(2.8f, 3, 3.2f)),
            new(new(-6, 0, 6), new(6, 3, 6.2f)), new(new(-6.2f, 0, -.2f), new(-6, 3, 6.2f)), new(new(6, 0, -.2f), new(6.2f, 3, 6.2f))], bed =>
    {
        Door leaf = new(7, new(-HalfWidth, 0, .05f), new(HalfWidth, 2.5f, .15f), true);
        ShutDoors doors = new(new TestDoors(leaf));
        bed.Grid(1, new(-6, -2, -2), new(6, 4, 8), cell, doors);
        Wayfinder ways = new(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session, doors)), new WalkRules());
        Random random = new(7);
        for (int i = 0; i < 60; i++)
        {
            Vector3 goal = Place();
            Figure figure = new(1, Place(), Wide(Radii[i % 3]));
            string walk = $"A body of {figure.Body.Radius} from {figure.Feet} to {goal}";
            bool clear = false;
            WalkStep next = default;
            for (ulong step = 1; step <= 400 && (step == 1 || next.Kind != WalkKind.Stay); step++)
            {
                figure.Place(next = ways.Step(figure.Walker, To(goal, step)));
                float room = Room(figure.Feet, leaf) - figure.Body.Radius;
                Assert.True(!clear || room >= -Touching, $"{walk} stands {-room:0.000} m into the door at {figure.Feet}.");
                clear |= room >= 0;
            }
            Assert.True(clear && next.Kind == WalkKind.Stay && Figures.Planar(figure.Feet - goal) <= figure.Body.Radius, $"{walk} stands at {figure.Feet}.");
        }

        Vector3 Place()
        {
            // The pillar closes the ground about it.
            while (true)
                if (new Vector3(random.NextSingle() * 10 - 5, 0, .8f + random.NextSingle() * 4.5f) is var place && Figures.Planar(place - new Vector3(2.5f, 0, 2.9f)) > 1.2f) return place;
        }
    });

    [Theory]
    [InlineData(.25, false)]
    [InlineData(.5, false)]
    [InlineData(.8, false)]
    [InlineData(.5, true)]
    public void A_wide_body_sent_beside_a_shut_door_stops_where_all_of_it_is_clear(double cell, bool keepsRoute)
    {
        foreach (float width in new[] { 1.2f, 1.6f, 2.4f })
            Passage.Run(cell, width, (float)cell / 3, shut: true, passage =>
            {
                foreach (float radius in Radii)
                    for (float z = -2.2f; z < 2.3f; z += .37f)
                        foreach (float side in new[] { 0, width / 2 - Walks - .02f })
                        {
                            Vector3 goal = new(passage.Middle + side, 0, z);
                            Wayfinder ways = new(passage.Ground, new WalkRules());
                            Figure figure = new(1, new(passage.Middle, 0, 4), Wide(radius));
                            WalkRoute? route = keepsRoute ? new(passage.Grid, drift: 1) : null;
                            WalkStep next = default;
                            for (ulong step = 1; step <= 200; step++) figure.Place(next = ways.Step(figure.Walker, To(goal, step) with { Route = route }));
                            string walk = $"A body of {radius} sent to {goal} in a passage of {width} stands at {figure.Feet}";
                            Assert.True(next.Kind == WalkKind.Stay && next.Joined, walk);
                            Assert.True(Room(figure.Feet, passage.Leaf) >= radius - Touching, walk);
                            Assert.True(Figures.Planar(figure.Feet - goal) <= HalfWidth + radius + .5f, walk);
                        }
            });
    }

    /// <summary>Planned by the game, or kept while the goal moves a little or the door shuts, a route ends where a new search would.</summary>
    [Theory]
    [InlineData(.25)]
    [InlineData(.5)]
    [InlineData(.8)]
    public void A_wide_body_on_a_route_it_was_given_or_keeps_stops_where_all_of_it_is_clear(double cell)
    {
        int moved = 0;
        foreach (float width in new[] { 1.2f, 1.4f, 1.5f, 1.6f, 2.4f })
            foreach (string turn in new[] { "planned", "goal moves", "door shuts", "door opens" })
                Passage.Run(cell, width, cell == .25 ? 0 : (float)cell / 3, shut: turn != "door shuts", passage =>
                {
                    foreach (float radius in Radii)
                        foreach (float from in new[] { .14f, 1.1f, 4 })
                        {
                            passage.Set(shut: turn != "door shuts");
                            Vector3 goal = new(passage.Middle, 0, .13f), first = goal;
                            if (turn == "goal moves")
                            {
                                // By the wall opposite, with no room straight out from the leaf: from where all of it is
                                // only just clear to a little nearer the leaf, in the same cell.
                                float side = width - Walks - .02f, edge = passage.Leaf.Max.Z + MathF.Sqrt(MathF.Max(0, radius * radius - side * side));
                                goal = new(passage.Leaf.Min.X - side, 0, MathF.Floor(edge / (float)cell) * (float)cell + .01f);
                                first = goal with { Z = edge + .01f };
                                if (side > radius || !passage.Ground.Holds(1, goal) || passage.Grid.ColumnAt(goal) != passage.Grid.ColumnAt(first) || Room(goal, passage.Leaf) > radius - .03f) continue;
                                moved++;
                            }
                            Wayfinder ways = new(passage.Ground, new WalkRules());
                            Figure figure = new(1, new(passage.Middle, 0, from), Wide(radius));
                            WalkRoute route = new(passage.Grid, drift: 1);
                            if (turn == "planned") Assert.Equal(NavigationPathOutcome.Reached, route.Plan(passage.Bed.Engine.Spatial, figure.Feet, goal, 4096));
                            WalkStep next = default;
                            void Go(Vector3 to, ulong first)
                            {
                                for (ulong step = first; step < first + 200; step++) figure.Place(next = ways.Step(figure.Walker, To(to, step) with { Route = route }));
                            }
                            if (turn != "planned") Go(first, 1);
                            if (turn.StartsWith("door")) passage.Set(shut: turn == "door shuts");
                            Go(goal, 201);
                            string walk = $"{turn}: a body of {radius} from {from} in a passage of {width} on cells of {cell} stands at {figure.Feet}";
                            Assert.True(next.Kind == WalkKind.Stay && next.Joined, walk);
                            if (turn == "door opens") Assert.True(Figures.Planar(figure.Feet - goal) <= Touching, walk);
                            else Assert.True(Room(figure.Feet, passage.Leaf) >= radius - Touching, walk);
                        }
                });
        Assert.True(moved > 0, "In no passage did a goal move up to the leaf within its cell.");
    }

    [Theory]
    [InlineData(.25)]
    [InlineData(.8)]
    public void On_a_slope_a_wide_body_goes_by_a_shut_door_and_stops_beside_it_with_its_feet_on_the_floor(double cell) => Bed.Run([], bed =>
    {
        bed.LaySlope();
        bed.Add(9, Vector3.Zero, new(new(-.9f, 0, -16), new(-.6f, 7, 16)), new(new(.6f, 0, -16), new(.9f, 7, -HalfWidth)), new(new(.6f, 0, HalfWidth), new(.9f, 7, 16)));
        Door leaf = new(7, new(.6f, 1.93f, -HalfWidth), new(.6f + Thick, 4.5f, HalfWidth), true);
        ShutDoors doors = new(new TestDoors(leaf));
        bed.Grid(1, new(-.9f, -2, -15), new(.9f, 8, 15), cell, doors);
        WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session, doors));
        foreach (float radius in Radii)
            foreach (int way in new[] { 1, -1 })
                foreach (float goal in new[] { -5, -.3f, .3f })
                {
                    Wayfinder ways = new(ground, new WalkRules());
                    Figure figure = new(1, OnFloor(5 * way), Wide(radius));
                    WalkStep next = default;
                    for (ulong step = 1; step <= 400; step++)
                    {
                        figure.Place(next = ways.Step(figure.Walker, To(OnFloor(goal * way), step)));
                        Assert.True(MathF.Abs(figure.Feet.Y - OnFloor(figure.Feet.Z).Y) < .05f, $"A body of {radius} stands {figure.Feet.Y - OnFloor(figure.Feet.Z).Y:0.000} m over the floor at {figure.Feet}.");
                    }
                    Assert.True(next.Kind == WalkKind.Stay && Room(figure.Feet, leaf) >= radius - Touching && (goal != -5 || MathF.Abs(figure.Feet.Z + 5 * way) < Touching), $"A body of {radius} sent to {goal * way} stands at {figure.Feet}.");
                }

        static Vector3 OnFloor(float z) => new(0, (20 - z) / 10, z);
    });

    /// <summary>With no way to its goal it waits at the nearest place to it, here beside the door.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_wide_body_with_no_way_on_waits_where_all_of_it_is_clear(bool keepsRoute, bool shutsLater)
    {
        foreach (float radius in Radii)
            Passage.Run(.25, 1.6f, 0, shut: !shutsLater, end: -1f, test: passage =>
            {
                Wayfinder ways = new(passage.Ground, new WalkRules { Backoff = new(8, 64) });
                Figure figure = new(1, new(0, 0, 5), Wide(radius));
                WalkRoute? route = keepsRoute ? new(passage.Grid, drift: 1) : null;
                WalkStep next = default;
                for (ulong step = 1; step <= 500; step++)
                {
                    // Once while it is on its way there, and for good when it has long arrived.
                    if (shutsLater && step is 60 or 90 or 300) passage.Set(shut: step != 90);
                    figure.Place(next = ways.Step(figure.Walker, To(new(0, 0, -5), step) with { Route = route }));
                }
                Assert.Equal(WalkKind.Stay, next.Kind);
                Assert.False(next.Joined);
                Assert.True(Room(figure.Feet, passage.Leaf) >= radius - Touching && figure.Feet.Z < 3, $"A body of {radius} waits at {figure.Feet}, {next.Route}.");
            });
    }

    /// <summary>One with nothing to do may have been on its way past the door, or had it shut on it.</summary>
    [Theory]
    [InlineData(.25)]
    [InlineData(.8)]
    public void A_wide_body_left_idle_beside_a_shut_door_steps_clear_of_it_and_stays_there(double cell)
    {
        foreach (float width in new[] { 1.2f, 2.4f })
            Passage.Run(cell, width, 0, shut: true, passage =>
            {
                foreach (float radius in Radii)
                    for (float z = -1.7f; z < 2; z += .4f)
                    {
                        Pursuit pursuit = new(new Wayfinder(passage.Ground, new WalkRules()));
                        PursuitMemory memory = default;
                        Figure figure = new(1, new(0, 0, z), Wide(radius));
                        PursuitStep next = default;
                        for (ulong step = 1; step <= 120; step++)
                        {
                            next = pursuit.Step(figure.Walker, ref memory, null, new PursuitOrder(PursuitMove.Hold, 1), new Gait(Stride, Seconds, [1], 4096, step));
                            figure.Place(next.Walk);
                        }
                        Assert.Equal((PursuitState.Idle, WalkKind.Stay), (next.State, next.Walk.Kind));
                        Assert.True(Room(figure.Feet, passage.Leaf) >= radius - Touching, $"A body of {radius} left at {z} in a passage of {width} stands at {figure.Feet}.");
                    }
            });
    }

    /// <summary>It never steps out of its reach for a door, nor into its target: with no other place it strikes from where it is.</summary>
    [Theory]
    [InlineData(.25)]
    [InlineData(.8)]
    public void A_wide_body_strikes_from_where_all_of_it_is_clear_of_a_shut_door_if_it_can(double cell)
    {
        int beside = 0;
        foreach (float width in new[] { 1.2f, 1.6f })
            foreach (float radius in Radii)
                Passage.Run(cell, width, 0, shut: true, passage =>
                {
                    for (float z = -4.5f; z < 2; z += .5f)
                    {
                        Vector3 target = new(0, 0, z);
                        float reach = radius + .8f;
                        Pursuit pursuit = new(new Wayfinder(passage.Ground, new WalkRules()));
                        PursuitMemory memory = default;
                        Figure figure = new(1, new(0, 0, 5.5f), Wide(radius));
                        PursuitStep next = default;
                        bool struck = false;
                        for (ulong step = 1; step <= 300; step++)
                        {
                            float distance = Figures.Planar(figure.Feet - target);
                            next = pursuit.Step(figure.Walker, ref memory, new Quarry(100, target, .3f, Noticed: true, InSight: true, distance), new PursuitOrder(PursuitMove.Chase, reach), new Gait(Stride, Seconds, [1], 4096, step));
                            figure.Place(next.Walk);
                            Assert.True(next.StrikeDue || !struck, $"A body of {radius} no longer reaches {target} from {figure.Feet}.");
                            struck |= next.StrikeDue;
                        }
                        Assert.True(struck && next.Walk.Kind == WalkKind.Stay && Figures.Planar(figure.Feet - target) >= radius + .3f, $"A body of {radius} after {target} stands at {figure.Feet}.");
                        if (Room(figure.Feet, passage.Leaf) >= radius - Touching) continue;
                        // Then the passage is too narrow for it, and every clear place is out of reach or in its target, or within the 10 cm it looks by.
                        beside++;
                        Assert.True(passage.Most(radius) < radius);
                        for (float other = -5; other < 5; other += .05f)
                        {
                            Vector3 place = new(figure.Feet.X, 0, other);
                            float far = Figures.Planar(place - target);
                            Assert.False(Room(place, passage.Leaf) >= radius && far >= radius + .4f && far <= reach - .1f - Stride && MathF.Sign(other - z) == MathF.Sign(figure.Feet.Z - z),
                                $"A body of {radius} strikes {target} from {figure.Feet}, though it could from {place}.");
                        }
                    }
                });
        Assert.True(beside > 0);
    }

    /// <summary>A door that stands askew is several boxes. A point in one of them is in its leaf, and none of the others pushes it along the door.</summary>
    [Fact]
    public void A_point_in_the_leaf_of_a_door_that_stands_askew_stays_where_it_is_and_one_beside_it_is_held_off() => Bed.Run([], bed =>
    {
        foreach (float turn in new[] { 15f, 30f, 45f, 70f })
        {
            (float sin, float cos) = MathF.SinCos(turn * MathF.PI / 180);
            Vector3 along = new(cos, 0, sin), across = new(-sin, 0, cos);
            const int count = 10;
            float half = HalfWidth / count;
            Vector3 size = new(half * cos + Thick / 2 * sin, 0, half * sin + Thick / 2 * cos);
            Door[] leaf = [.. Enumerable.Range(0, count).Select(i => along * (half * (2 * i + 1) - HalfWidth)).Select(middle => new Door(7, middle - size, middle + size + new Vector3(0, 2.5f, 0), true))];
            WalkGround ground = new(new Barriers(bed.Engine.Spatial, bed.Session, new ShutDoors(new TestDoors(leaf))));
            foreach (BodySize body in new[] { Bed.Person, new BodySize(1.34f, 1.8f) })
                for (float at = -.65f; at < .7f; at += .05f)
                    foreach (float off in new[] { 0, .04f, -.04f, .2f, -.2f, .5f, -.5f })
                    {
                        Vector3 point = along * at + across * off, clear = ground.ClearOfDoors(body, point);
                        if (leaf.Any(door => Room(point, door) == 0)) Assert.Equal(point, clear);
                        else
                        {
                            Assert.True(leaf.Min(door => Room(clear, door)) >= MathF.Min(body.Radius, leaf.Min(door => Room(point, door))) - .001f, $"At {turn} degrees {point} was moved into the door, to {clear}.");
                            Assert.True(leaf.Min(door => Room(clear, door)) >= body.Radius - .01f, $"At {turn} degrees {point} was moved to {clear}, {leaf.Min(door => Room(clear, door)):0.000} m from the door.");
                            Assert.True(Vector3.Dot(clear, across) * off > 0, $"At {turn} degrees {point} was moved through the door to {clear}.");
                        }
                    }
        }
    });

    private static WalkRequest To(Vector3 goal, ulong step) => new(goal, Stride, Seconds, [1], 4096, step);

    private static float Room(Vector3 feet, Door leaf) => Figures.Planar(feet - Vector3.Clamp(feet, leaf.Min, leaf.Max));

    private static void AssertOffWalls(Figure figure, Passage passage)
    {
        float room = passage.Walls.Min(wall => Figures.Planar(figure.Feet - Vector3.Clamp(figure.Feet, wall.Min, wall.Max))) - Walks;
        Assert.True(room >= -.005f, $"{figure.Id} stands {-room:0.000} m in a wall at {figure.Feet}.");
    }
}
