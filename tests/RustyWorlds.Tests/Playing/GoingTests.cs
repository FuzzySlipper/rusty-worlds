using System.Numerics;
using RustyWorlds.Between;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Playing;

public sealed class GoingTests
{
    private static readonly BodySize Post = new(.2f, 1.2f);

    /// <summary>The post is seen through the doorway, and the straight way to it leads into the wall once the player has gone aside.</summary>
    [Fact]
    public void It_walks_round_what_stands_between_to_something_seen_before() => YardGame.Play(new(0, 0, 5), game =>
    {
        game.Yard.Put("post", new(0, 0, -5), Post, ThingKind.Something);
        game.Type("go east");
        Assert.Equal(GoingState.There, game.Going.State);
        Assert.InRange(game.Feet.X, 6.5f, 8);
        Assert.False(game.Sight.Sees("post"));
        Answer answer = game.Type("go post");
        Assert.Equal((GoingState.There, "post"), (game.Going.State, game.Going.To));
        Assert.StartsWith("You walk ", answer.Came);
        Assert.EndsWith("You are beside post.", answer.Came);
        Assert.InRange(Vector3.Distance(game.Feet, new(0, 0, -5)), .5f, 1.2f);
        // Through the doorway, and not much further than that way is long. A low wall stands in it.
        float straight = Vector2.Distance(new(7.5f, 5), Vector2.Zero) + 5;
        Assert.InRange(game.Going.Walked, straight - 2.5f, straight + 3);
    });

    /// <summary>By the grid's cells the way would be a metre longer, and end facing another way.</summary>
    [Fact]
    public void Where_nothing_is_in_between_it_goes_straight() => YardGame.Play(new(-6, 0, 2), game =>
    {
        game.Yard.Put("post", new(4, 0, 6), Post, ThingKind.Something);
        game.Type("go post");
        Assert.Equal(GoingState.There, game.Going.State);
        float line = Vector2.Distance(new(-6, 2), new(4, 6)) - .2f;
        Assert.InRange(game.Going.Walked, line - 1.2f, line);
        Assert.Equal(Facing.Yaw(new(10, 0, 4)), game.Yaw, .05f);
    });

    /// <summary>
    /// The middle of the straight way passes a thin trunk, and a body as wide as theirs doesn't. They would come up against it, step
    /// back, and come up against it again.
    /// </summary>
    [Theory]
    [InlineData(2.4f, 2.4f, -.75f, 2.42f)]
    [InlineData(2.1f, 2.1f, -.75f, 1.78f)]
    [InlineData(2.1f, 4.1f, -1, 3.37f)]
    [InlineData(2.25f, 4.25f, -1, 2.93f)]
    public void A_thin_trunk_that_is_only_half_in_the_way_is_walked_round(float from, float to, float x, float z)
    {
        const float wide = .3f;
        YardGame.Play([new(new(x, 0, z), new(x + wide, 3, z + wide))], new(-6, 0, from), game =>
        {
            game.Yard.Put("post", new(4, 0, to), Post, ThingKind.Something);
            float nearest = float.PositiveInfinity;
            game.Each = _ => nearest = MathF.Min(nearest, Vector2.Distance(Flat(game.Feet), Vector2.Clamp(Flat(game.Feet), new(x, z), new(x + wide, z + wide))));
            game.Type("go post");
            Assert.Equal(GoingState.There, game.Going.State);
            Assert.InRange(nearest, .29f, 1.5f);
            Assert.InRange(game.Going.Walked, 8.5f, 10.8f);
        });

        static Vector2 Flat(Vector3 at) => new(at.X, at.Z);
    }

    /// <summary>
    /// A body that collides rides up over the edge of a step while its middle is still in the cell below, higher than the grid has
    /// anybody stand there. From every side, up to the top of three steps and down again, wherever the edges lie in their cells.
    /// </summary>
    [Theory]
    [InlineData(.15f, 1.5f)]
    [InlineData(.25f, 1.5f)]
    [InlineData(.35f, 1.5f)]
    [InlineData(.25f, .6f)]
    public void It_goes_up_and_down_low_steps(float high, float deep)
    {
        List<string> stuck = [];
        for (float off = 0; off < .5f; off += .1f)
        {
            Vector3 middle = new(off, 0, off / 2);
            Solid[] tiers = [.. Enumerable.Range(0, 3).Select(tier => new Solid(middle - new Vector3(1 + deep * (2 - tier), 0, 1 + deep * (2 - tier)), middle + new Vector3(1 + deep * (2 - tier), high * (tier + 1), 1 + deep * (2 - tier))))];
            Bed.Run(tiers, bed =>
            {
                WalkGrid grid = bed.Grid(1, new(-9, -1, -9), new(9, 4, 9));
                Sight sight = new(new Yard(), new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)));
                for (int side = 0; side < 12; side++)
                {
                    Vector3 from = Vector3.Transform(new(0, 0, 7), Quaternion.CreateFromAxisAngle(Vector3.UnitY, side * MathF.Tau / 12)), top = middle with { Y = high * 3 };
                    Going going = new(sight, grid, Bed.Person);
                    Figure walker = new(1, from, Bed.Person);
                    foreach (Vector3 to in new[] { top, from })
                    {
                        going.Begin(to, walker.Feet);
                        for (int i = 0; going.UnderWay; i++)
                        {
                            Assert.True(i < 1200);
                            Vector3 way = going.Step(walker.Feet, Bed.Speed, 1f / 60);
                            walker.Push(bed, new(WalkKind.Walk, walker.Feet + way * Bed.Speed / 60, 0, default, null), 1f / 60);
                        }
                        if (going.State != GoingState.There || MathF.Abs(walker.Feet.Y - to.Y) > .05f) stuck.Add($"off {off:0.0}, side {side}, to {(to == top ? "the top" : "the floor")}: {going.State} at {walker.Feet}");
                    }
                }
            });
        }
        Assert.True(stuck.Count == 0, $"{stuck.Count} of 120: {string.Join("; ", stuck.Take(6))}");
    }

    /// <summary>A lamp hangs on its own, stands on a post, or lies on something so wide that one could walk on it, such as a wagon.</summary>
    [Theory]
    [InlineData(1.3f, 0)]
    [InlineData(2.2f, 0)]
    [InlineData(2.7f, 0)]
    [InlineData(.9f, .4f)]
    [InlineData(2.2f, .4f)]
    [InlineData(2.7f, .4f)]
    [InlineData(.9f, 1.5f)]
    [InlineData(1.3f, 1.5f)]
    [InlineData(2.2f, 1.5f)]
    public void It_goes_beside_what_is_higher_than_the_floor(float high, float half) => YardGame.Play(Under(high, half), new(-6, 0, 5), game =>
    {
        game.Yard.Put("lamp", new(4, high, 5), new(.15f, .3f), ThingKind.Something);
        Assert.EndsWith("You are beside lamp.", game.Type("go lamp").Came);
        Assert.InRange(Vector3.Distance(game.Feet, new(4, 0, 5)), MathF.Max(half, .2f), .15f + Bed.Person.Radius + 1.5f);
    });

    /// <summary>Too high to reach, on the floor above, and behind a fence as high as the lamp.</summary>
    [Theory]
    [InlineData("high")]
    [InlineData("above")]
    [InlineData("fenced off")]
    public void It_isnt_beside_what_it_cant_reach_up_to(string where) => YardGame.Play(where switch
    {
        "high" => Under(3.4f, .4f),
        "above" => [.. Yard.Walls, new(new(1, 2.3f, .3f), new(8, 2.5f, 8))],
        _ => [new(new(-20, 0, 5.4f), new(20, 1.9f, 5.5f)), new(new(3.6f, 0, 5.6f), new(4.4f, 1.3f, 6.4f))],
    }, new(-6, 0, 5), game =>
    {
        game.Yard.Put("lamp", where switch { "high" => new(4, 3.4f, 5), "above" => new(4, 2.5f, 5), _ => new(4, 1.3f, 6) }, new(.15f, .3f), ThingKind.Something);
        game.Going.Begin(game.Yard.Things[0].Feet, game.Feet);
        for (int i = 0; game.Going.UnderWay; i++)
        {
            Assert.True(i < 3000);
            game.Step();
        }
        Assert.Equal(GoingState.NoWay, game.Going.State);
        Assert.Equal(0, game.Feet.Y);
    });

    /// <summary>
    /// They stand almost under it from the start. Near across the floor isn't beside it: not when it is too high, nor when it lies on the
    /// roof over them. A place on the roof isn't where they are either.
    /// </summary>
    [Theory]
    [InlineData(2.2f, false, ThingKind.Something, GoingState.There)]
    [InlineData(3.4f, false, ThingKind.Something, GoingState.NoWay)]
    [InlineData(2.5f, true, ThingKind.Something, GoingState.NoWay)]
    [InlineData(2.2f, false, ThingKind.Place, GoingState.There)]
    [InlineData(3.4f, false, ThingKind.Place, GoingState.NoWay)]
    [InlineData(2.5f, true, ThingKind.Place, GoingState.NoWay)]
    public void Under_it_is_beside_it_only_within_reach(float high, bool roof, ThingKind kind, GoingState ends) =>
        YardGame.Play(roof ? [.. Yard.Walls, new(new(1, 2.3f, .3f), new(8, 2.5f, 8))] : Yard.Walls, new(kind == ThingKind.Place ? 3.8f : 3.5f, 0, 5), game =>
        {
            Thing lamp = new("lamp", kind, new(4, high, 5), new(.15f, .3f)) { OnMap = kind == ThingKind.Place };
            game.Yard.Things.Add(lamp);
            // What lies on the roof isn't seen from below, but somebody may still walk to that point.
            if (roof && kind == ThingKind.Something) game.Going.Begin(lamp.Feet, game.Feet);
            else game.Type("go lamp");
            for (int i = 0; game.Going.UnderWay; i++)
            {
                Assert.True(i < 3000);
                game.Step();
            }
            Assert.Equal((ends, 0f), (game.Going.State, game.Feet.Y));
        });

    private static Solid[] Under(float high, float half) => half == 0 ? Yard.Walls : [.. Yard.Walls, new(new(4 - half, 0, 5 - half), new(4 + half, high, 5 + half))];

    [Fact]
    public void It_keeps_after_someone_for_as_long_as_they_are_seen() => YardGame.Play(new(0, 0, 6), game =>
    {
        game.Yard.Put("deer", new(-5, 0, 4));
        game.Each = played => game.Yard.Put("deer", new(MathF.Min(5, -5 + 2 * (float)played), 0, 4));
        game.Type("go deer");
        Assert.Equal(GoingState.There, game.Going.State);
        // A step off, so that they see who it is and not only the coat.
        Assert.InRange(Vector3.Distance(game.Feet, game.Yard.Things[0].Feet), 1.2f, 1.6f);
    });

    /// <summary>
    /// The well that is the nearest to them is another one half way there. This walk still ends at the one it set out for, and the
    /// next one goes to the other.
    /// </summary>
    [Fact]
    public void What_they_know_from_a_map_stays_where_it_was_when_they_set_out() => YardGame.Play(new(-6, 0, 6), game =>
    {
        Vector3 first = new(3, 0, 6), second = new(-1, 0, 2);
        Put(first);
        game.Each = _ => Put(game.Feet.X > -2 ? second : first);
        Assert.EndsWith("You are at well.", game.Type("go well").Came);
        Assert.InRange(Vector3.Distance(game.Feet, first), 0, .4f);
        Assert.EndsWith("You are at well.", game.Type("go well").Came);
        Assert.InRange(Vector3.Distance(game.Feet, second), 0, .4f);

        void Put(Vector3 at)
        {
            game.Yard.Things.Clear();
            game.Yard.Things.Add(new Thing("well", ThingKind.Place, at, Post) { OnMap = true });
        }
    });

    /// <summary>The deer is seen through the doorway and has gone in somewhere by the time they get there.</summary>
    [Fact]
    public void Whoever_has_gone_is_looked_for_where_they_were_last_seen() => YardGame.Play(new(0, 0, 6), game =>
    {
        game.Yard.Put("deer", new(0, 0, -5));
        game.Each = _ => game.Yard.Things.Clear();
        Answer answer = game.Type("go deer");
        Assert.Equal(GoingState.Gone, game.Going.State);
        Assert.EndsWith("deer isn't here any more.", answer.Came);
        Assert.InRange(Vector3.Distance(game.Feet, new(0, 0, -5)), .5f, 1);
    });

    /// <summary>A fence from side to side that can be looked over but not climbed.</summary>
    [Fact]
    public void Where_walking_knows_no_way_it_says_so() => YardGame.Play([new(new(-20, 0, -.2f), new(20, 1, .2f))], new(0, 0, 5), game =>
    {
        game.Yard.Put("post", new(0, 0, -5), Post, ThingKind.Something);
        Answer answer = game.Type("go post");
        Assert.Equal(GoingState.NoWay, game.Going.State);
        Assert.Contains("There is no way on that walking knows", answer.Came);
        Assert.True(game.Feet.Z > .4f, $"{game.Feet}");
    });

    [Fact]
    public void Getting_nowhere_for_a_second_is_being_stuck() => YardGame.Play(new(0, 0, 6), game =>
    {
        game.Yard.Put("post", new(0, 0, -5), Post, ThingKind.Something);
        game.Each = played => game.Caught = played > 1;
        Answer answer = game.Type("go post");
        Assert.Equal(GoingState.Stuck, game.Going.State);
        Assert.Contains("You are stuck", answer.Came);
        Assert.InRange(answer.Took, 1.95, 2.15);
        // It is asked for again, and nothing of the last walk is held against the new one.
        game.Each = _ => game.Caught = false;
        Assert.EndsWith("You are beside post.", game.Type("go post").Came);
    });

    [Theory]
    [InlineData("go north", 5.5, false)]
    [InlineData("go north 2", 2, true)]
    [InlineData("go west", 5.5, false)]
    [InlineData("go west 30", 5.5, false)]
    public void A_wind_leads_as_far_as_one_sees_that_way(string line, double metres, bool asMeant) => YardGame.Play(
        [new(new(-6, 0, -6), new(6, 3, -5.8f)), new(new(-6, 0, -6), new(-5.8f, 3, 6))], new(0, 0, 0), game =>
    {
        Answer answer = game.Type(line);
        Assert.Equal(GoingState.There, game.Going.State);
        Assert.InRange(game.Going.Walked, metres - .3, metres + .1);
        Assert.EndsWith(asMeant ? "That is as far as you meant to go." : "You see no way further in that direction.", answer.Came);
    });

    /// <summary>The yard's floor goes on to the north, and its grid ends 8 m from the middle. A wall right behind that is an end all the same.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Where_the_grid_ends_only_a_wall_is_no_way(bool wall) => YardGame.Play(wall ? [new(new(-6, 0, -8.4f), new(6, 3, -8.1f))] : [], new(0, 0, 0), game =>
    {
        Answer answer = game.Type("go north 30");
        Assert.Equal((GoingState.There, wall ? Onward.NoWay : Onward.Unknown), (game.Going.State, game.Going.Onward));
        Assert.InRange(game.Going.Walked, 7, 8);
        Assert.EndsWith(wall ? "You see no way further in that direction." : "What lies further on in that direction isn't known from here.", answer.Came);
    });

    /// <summary>
    /// The same wherever the grid ends, for the length of a look isn't the same to the last digit everywhere: at 16 m it comes out
    /// shorter than what was asked for.
    /// </summary>
    [Theory]
    [InlineData(-12)]
    [InlineData(-14.5f)]
    [InlineData(-16)]
    [InlineData(-17.5f)]
    public void Open_floor_beyond_the_grid_is_never_taken_for_a_wall(float edge) => Bed.Run([], bed =>
    {
        WalkGrid grid = bed.Grid(1, new(-8, -1, edge), new(8, 3, 0));
        Vector3 feet = new(0, 0, -8);
        Going going = new(new Sight(new Yard(), new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session))), grid, Bed.Person);
        Assert.True(going.Begin(Bearing.Toward("north"), 30, feet + Vector3.UnitY * 1.65f, feet));
        for (int step = 0; step < 60 * 60 && going.UnderWay; step++) feet += going.Step(feet, 3, 1f / 60) * 3 / 60;
        Assert.Equal((GoingState.There, Onward.Unknown), (going.State, going.Onward));
        Assert.InRange(feet.Z, edge - .3f, edge + .7f);
    });

    /// <summary>
    /// A grid that covers 6 m about the player and moves along with them, as on wide land. They see its end from where they begin, and
    /// it isn't the end of the way. A walk of its own length ends there, one before a wall ends at the wall, and the origin may move meanwhile.
    /// </summary>
    [Theory]
    [InlineData(30, 30, Onward.Open)]
    [InlineData(100, 34.5, Onward.NoWay)]
    [InlineData(4, 4, Onward.Open)]
    public void Toward_a_wind_it_goes_on_beyond_what_was_seen_at_first(float asked, double walked, Onward beyond) => Bed.Run([new(new(-20, 0, -18), new(20, 3, -17.7f))], bed =>
    {
        GridReach reach = new(Across: 6, Below: 1, Above: 2, Slack: 2, MoveDistance: 1);
        Vector3 feet = new(0, 0, 17.5f), start = feet, off = default, way = Bearing.Toward("north");
        WalkGrid grid = bed.Grid(1, default, new(1, 1, 1));
        grid.Derive(reach, feet);
        Going going = new(new Sight(new Yard(), new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session))), grid, Bed.Person);
        Assert.True(going.Begin(way, asked, feet + Vector3.UnitY * 1.65f, feet));
        Assert.InRange(going.Left, MathF.Min(asked, 5) - .1f, 6.5f);
        const float speed = 3, seconds = 1f / 60;
        for (int step = 0; step < 60 * 60 && going.UnderWay; step++)
        {
            if (step == 200)
            {
                off = new(40, 0, -30);
                bed.MoveOrigin(off);
                grid.MoveOrigin(off);
                going.MoveOrigin(off);
                feet += off;
            }
            if (grid.Left(reach, feet)) grid.Derive(reach, feet);
            feet += going.Step(feet, speed, seconds) * speed * seconds;
        }
        Assert.Equal((GoingState.There, beyond), (going.State, going.Onward));
        Assert.InRange(Vector3.Dot(feet - off - start, way), walked - .6, walked + .3);
    });

    /// <summary>Whoever goes up a hill has it before their eyes some way off, and sees further as they climb.</summary>
    [Fact]
    public void Toward_a_wind_it_goes_on_up_a_hill() => Bed.Run([], bed =>
    {
        bed.LaySlope();
        WalkGrid grid = bed.Grid(1, new(-19, -1, -19), new(19, 6, 19));
        Vector3 feet = new(0, .2f, 18), way = Bearing.Toward("north");
        Going going = new(new Sight(new Yard(), new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session))), grid, Bed.Person);
        Assert.True(going.Begin(way, 30, feet + Vector3.UnitY * 1.65f, feet));
        Assert.InRange(going.Left, 14, 17);
        for (int step = 0; step < 60 * 60 && going.UnderWay; step++)
        {
            feet += going.Step(feet, 3, 1f / 60) * 3 / 60;
            feet.Y = (20 - feet.Z) / 10;
        }
        Assert.Equal((GoingState.There, Onward.Open), (going.State, going.Onward));
        Assert.InRange(feet.Z, -12.3, -11.7);
    });

    /// <summary>
    /// A long wall with its way round at the east end, and a grid that covers 6 m about the player. By the grid alone nobody knows
    /// of that way. By the far one they get to it, and the grid leads them round the box that stands on it.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Beyond_the_grid_it_goes_by_the_far_way(bool known) => Bed.Run([new(new(-20, 0, -.2f), new(12, 3, .2f)), new(new(2, 0, 7), new(4, 3, 9))], bed =>
    {
        GridReach reach = new(Across: 6, Below: 1, Above: 2, Slack: 2, MoveDistance: 1);
        Vector3 feet = new(-8, 0, 8), goal = new(-8, 0, -8);
        Yard yard = new();
        WalkGrid grid = bed.Grid(1, default, new(1, 1, 1));
        grid.Derive(reach, feet);
        Roads roads = new([feet, new(15, 0, 8), new(15, 0, -8), goal]);
        Going going = new(new Sight(yard, new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session))), grid, Bed.Person) { Far = known ? roads : null };
        going.Begin(goal, feet);
        const float speed = 3, seconds = 1f / 60;
        float east = feet.X;
        for (int step = 0; step < 60 * 60 && going.UnderWay; step++)
        {
            if (grid.Left(reach, feet)) grid.Derive(reach, feet);
            Vector3 before = feet;
            feet += going.Step(feet, speed, seconds) * speed * seconds;
            Assert.False(before.X < 12 && before.Z > .2f != feet.Z > .2f, $"It went through the wall at {feet}.");
            Assert.False(feet is { X: > 2 and < 4, Z: > 7 and < 9 }, $"It went through the box at {feet}.");
            east = MathF.Max(east, feet.X);
        }
        if (!known)
        {
            Assert.Equal(GoingState.NoWay, going.State);
            return;
        }
        Assert.Equal(GoingState.There, going.State);
        Assert.InRange(Vector3.Distance(feet, goal), 0, .3f);
        Assert.InRange(east, 12.3f, 16);
        // It is asked for the next point every now and then, and not at every step.
        Assert.InRange(roads.Asked, 8, 60);
    });

    /// <summary>The next point 5 m further along a road of straight pieces.</summary>
    private sealed class Roads(Vector3[] road) : IFarWay
    {
        internal int Asked { get; private set; }

        public Vector3? Toward(Vector3 feet, Vector3 goal)
        {
            Asked++;
            (float Off, int Leg, float Along) nearest = (float.PositiveInfinity, 0, 0);
            for (int leg = 0; leg + 1 < road.Length; leg++)
            {
                Vector3 piece = road[leg + 1] - road[leg];
                float along = Math.Clamp(Vector3.Dot(feet - road[leg], piece) / piece.LengthSquared(), 0, 1) * piece.Length();
                float off = Vector3.Distance(feet, road[leg] + Vector3.Normalize(piece) * along);
                if (off < nearest.Off) nearest = (off, leg, along);
            }
            (int at, float left) = (nearest.Leg, nearest.Along + 5);
            for (; at + 1 < road.Length - 1 && left > Vector3.Distance(road[at], road[at + 1]); at++) left -= Vector3.Distance(road[at], road[at + 1]);
            return road[at] + Vector3.Normalize(road[at + 1] - road[at]) * MathF.Min(left, Vector3.Distance(road[at], road[at + 1]));
        }
    }
}
