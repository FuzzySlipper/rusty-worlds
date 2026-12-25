using System.Numerics;
using RustyWorlds.Between;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Playing;

public sealed class SeenGroundTests
{
    /// <summary>
    /// The player stands south of the wall, well to the east of its doorway, and sees a slip of the ground behind it at most. What
    /// they haven't seen is blank, whatever the grid knows of it.
    /// </summary>
    [Fact]
    public void The_map_shows_walls_and_only_ground_that_was_seen() => YardGame.Play(new(4.5f, 0, 6.5f), game =>
    {
        game.Yard.Put("wolf-1", new(3.5f, 0, -4.5f));
        game.Yard.Put("keeper", new(-4.5f, 0, 6.5f));
        Assert.Equal(("a", "keeper"), Map().Names.Select(name => (name.Key, name.Value)).Single());
        Assert.Equal("a.@", $"{At(-5, 6)}{At(2, 4)}{At(4, 6)}");
        // The wall is thinner than a square, with ground right before it and behind it.
        Assert.Equal("####..###", Row(-1, -5, 4));
        Assert.Equal(".........", Row(1, -5, 4));
        Assert.Equal("   ", Row(-4, 1, 4)[..3]);

        // From the doorway they see both sides, and the wall is where it was.
        game.Yard.Put("gap", new(0, 0, 0), new(.5f, 2), ThingKind.Place);
        game.Type("wait 0.1");
        Assert.EndsWith("You are at gap.", game.Type("go gap").Came);
        Assert.EndsWith("as far as you meant to go.", game.Type("go north 2").Came);
        Assert.Equal("####..###", Row(-1, -5, 4));
        Assert.Equal("........c", Row(-5, -5, 4));
        Assert.Equal("wolf-1", Map().Names["c"]);

        Map Map() => game.Type("map").Map!;
        string Row(int z, int from, int to) => string.Concat(Enumerable.Range(from, to - from).Select(x => At(x, z)));

        // Every mark is a metre from the next, and the player's is where they are.
        char At(int x, int z)
        {
            IReadOnlyList<string> rows = Map().Rows;
            int own = rows.ToList().FindIndex(line => line.Contains('@'));
            int row = own + z - (int)MathF.Floor(game.Feet.Z), column = rows[own].IndexOf('@') + x - (int)MathF.Floor(game.Feet.X);
            return row < 0 || row >= rows.Count || column < 0 || column >= rows[row].Length ? ' ' : rows[row][column];
        }
    });

    [Fact]
    public void A_door_is_a_wall_on_the_map_until_they_see_it_open() => YardGame.Play(new(0, 0, 4), game =>
    {
        game.Doors.Set(1, shut: true);
        Assert.Contains("##########", Wall());
        game.Doors.Set(1, shut: false);
        game.Type("wait 0.1");
        Assert.Contains("####..####", Wall());

        string Wall()
        {
            IReadOnlyList<string> rows = game.Type("map").Map!.Rows;
            return rows[rows.ToList().FindIndex(line => line.Contains('@')) - 5];
        }
    });

    /// <summary>
    /// A trip has taken them to other ground, a kilometre off in the same scene. The map is of that ground alone, and not a
    /// kilometre wide for the sake of whoever they remember from where they were.
    /// </summary>
    [Fact]
    public void On_other_ground_the_map_begins_anew() => YardGame.Play(new(4.5f, 0, 6.5f), game =>
    {
        game.Yard.Put("keeper", new(-4.5f, 0, 6.5f));
        Assert.Equal("keeper", Assert.Single(game.Type("map").Map!.Names).Value);
        game.Yard.Put("well", new(1002, 0, 1), new(.5f, 1), ThingKind.Something);
        game.Carry(new(1000, 0, 0));
        Map map = game.Type("map").Map!;
        Assert.Equal("well", Assert.Single(map.Names).Value);
        Assert.InRange(map.Rows.Count, 5, 12);
        Assert.All(map.Rows, row => Assert.InRange(row.Length, 0, 12));
        Assert.Contains(map.Rows, row => row.Contains("########"));
        Assert.True(game.Sight.Knows("keeper", out _));
    });

    [Fact]
    public void What_was_seen_can_be_saved() => YardGame.Play(new(4.5f, 0, 6.5f), game =>
    {
        SeenGround before = new(game.Sight, game.Grid), after = new(game.Sight, game.Grid);
        before.Look(game.Feet);
        after.Restore(before.Squares, before.Walls);
        Assert.Equal(before.Draw(game.Feet)!.Rows, after.Draw(game.Feet)!.Rows);
    });

    /// <summary>It rises 6 m within the grid. A look straight ahead ends in it, and all of it can be walked on.</summary>
    [Fact]
    public void A_hillside_is_ground_and_no_wall() => Bed.Run([], bed =>
    {
        bed.LaySlope(top: 20);
        (Yard yard, Sight sight) = Eyes(bed, new(0, 10, 0));
        SeenGround ground = new(sight, bed.Grid(1, new(-6, 5, -6), new(6, 15, 6)));
        ground.Look(yard.Eyes - Up);
        IReadOnlyList<string> rows = ground.Draw(yard.Eyes - Up)!.Rows;
        Assert.DoesNotContain(rows, row => row.Contains('#'));
        // Uphill they see until the ground is as high as their eyes, and downhill as far as the grid reaches.
        int own = rows.ToList().FindIndex(row => row.Contains('@'));
        Assert.InRange(own, 2, 4);
        Assert.Equal(6, rows.Count - own);
    });

    /// <summary>The grid goes along with them, and nobody can say what could be walked on where it no longer is.</summary>
    [Fact]
    public void Ground_the_grid_has_left_behind_is_no_longer_on_the_map() => Bed.Run([new(new(-9, 0, 2), new(-8.8f, 3, 5))], bed =>
    {
        (Yard yard, Sight sight) = Eyes(bed, new(-8, 0, 0));
        WalkGrid grid = bed.Grid(1, new(-14, -1, -6), new(-2, 3, 6));
        SeenGround ground = new(sight, grid);
        ground.Look(yard.Eyes - Up);
        Assert.NotEmpty(ground.Walls);
        for (float x = -8; x <= 10; x += 2)
        {
            grid.Derive(new(x - 6, -1, -6), new(x + 6, 3, 6));
            yard.Eyes = new Vector3(x, 0, 0) + Up;
            sight.Look(yard.Gaze, x);
            ground.Look(yard.Eyes - Up);
        }
        Map map = ground.Draw(yard.Eyes - Up)!;
        Assert.Empty(ground.Walls);
        Assert.All(map.Rows, row => Assert.Equal(new string('.', 12), row.Replace('@', '.')));
        Assert.Equal(12, map.Rows.Count);
    });

    private static readonly Vector3 Up = new(0, 1.65f, 0);

    private static (Yard, Sight) Eyes(Bed bed, Vector3 feet)
    {
        Yard yard = new() { Eyes = feet + Up };
        Sight sight = new(yard, new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)));
        sight.Look(yard.Gaze, 0);
        return (yard, sight);
    }
}
