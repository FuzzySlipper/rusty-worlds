using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using Xunit;

namespace RustyWorlds.Tests.Places;

public sealed class AtlasTests
{
    [Fact]
    public void There_is_one_answer_to_where_a_spot_is_and_it_is_the_innermost_place()
    {
        Parish parish = new();
        Assert.Equal(Parish.Village, parish.At(Parish.Village, 5, 0, 5).Name);
        Assert.Equal(Parish.House, parish.At(Parish.Village, 12, 0, 12).Name);
        // The same spot as the house has it, and as a square of the land beside them has it.
        Assert.Equal(Parish.House, parish.At(Parish.House, 2, 0, 2).Name);
        Assert.Equal(Parish.House, parish.At("land 1,0", 12 - 64, 0, 12).Name);
        Assert.Equal("land -1,0", parish.At(Parish.Village, -1, 0, 60).Name);
        // Whoever is in a place apart is in it, whatever the numbers say.
        Assert.Equal(Parish.Cellar, parish.At(Parish.Cellar, 5000, 0, 5).Name);
    }

    [Fact]
    public void In_the_cave_you_are_in_the_cave_and_in_the_street_above_it_you_are_in_the_village()
    {
        Parish parish = new();
        Assert.Equal(Parish.Cave, parish.At(Parish.Village, 5, -8, 20).Name);
        Assert.Equal(Parish.Village, parish.At(Parish.Village, 5, 0, 20).Name);
        // Between the two is rock, and that belongs to the land.
        Assert.Equal("land 0,0", parish.At(Parish.Village, 5, -3, 20).Name);
    }

    [Fact]
    public void Where_two_overlap_the_game_says_which_comes_first_and_of_equals_it_is_the_one_made_first()
    {
        Atlas atlas = new();
        Place land = atlas.Outermost("land");
        Bounds bounds = new(Vector3.Zero, new(10, 10, 10)), wide = new(Vector3.Zero, new(9000, 10, 9000));
        atlas.Joined("fair", land, wide);
        atlas.Joined("ring", land, bounds);
        Assert.Equal("fair", atlas.At(new Spot("land", Vector3.One)).Name);
        atlas.Joined("tent", land, bounds, comesFirst: 1);
        Assert.Equal("tent", atlas.At(new Spot("land", Vector3.One)).Name);
        atlas.Remove(atlas["tent"]);
        Assert.Equal("fair", atlas.At(new Spot("land", Vector3.One)).Name);
        Assert.Null(atlas.Find("tent"));
    }

    /// <summary>How they are looked up quickly changes nothing about the answer.</summary>
    [Fact]
    public void Among_a_thousand_places_the_answer_is_the_one_that_looking_through_them_all_would_give()
    {
        Random random = new(5);
        Atlas atlas = new();
        Place land = atlas.Outermost("land");
        List<(Place Place, Vector3 At, Vector3 Size, int First)> all = [];
        for (int i = 0; i < 1000; i++)
        {
            Vector3 at = new(random.Next(-2000, 2000), random.Next(-20, 20), random.Next(-2000, 2000)), size = new(random.Next(1, i % 50 == 0 ? 3000 : 90), 30, random.Next(1, 90));
            int first = random.Next(3);
            all.Add((atlas.Joined($"place {i}", land, new Bounds(Vector3.Zero, size), at, first), at, size, first));
        }
        int inside = 0;
        for (int i = 0; i < 2000; i++)
        {
            Vector3 point = new(random.NextSingle() * 4000 - 2000, random.NextSingle() * 60 - 20, random.NextSingle() * 4000 - 2000);
            Place expected = all.Where(one => Vector3.Clamp(point, one.At, one.At + one.Size) == point).OrderByDescending(one => one.First).Select(one => one.Place).FirstOrDefault(land);
            Assert.Same(expected, atlas.At(new Spot("land", point)));
            if (expected != land) inside++;
        }
        Assert.InRange(inside, 100, 1900);
    }

    [Fact]
    public void A_spot_far_out_stays_exact_and_so_do_the_edges_there()
    {
        Vector3 far = new(300_032, 0, -200_000);
        Parish parish = new(village: far);
        // One metre into the house, to the millimetre, as a square of the land has it. It is one that the village lies in.
        Spot door = new(Parish.House, new(1.001f, 0, .001f)), outside = parish.Atlas.In("land 4688,-3125", door);
        Assert.Equal(far + new Vector3(10, 0, 10) - new Vector3(4688 * 64f, 0, -3125 * 64f) + door.Feet, outside.Feet);
        Assert.Equal(Parish.House, parish.Atlas.At(outside).Name);
        Assert.Equal(Parish.Village, parish.Atlas.At(outside with { Feet = outside.Feet - new Vector3(0, 0, .002f) }).Name);
        Assert.InRange(Vector3.Distance(door.Feet, parish.Atlas.In(Parish.House, outside).Feet), 0, .0001f);
    }

    /// <summary>A square ends where the next begins and not a finger's breadth before, however far out: reckoned from the middle of the land, 300 km is right only to three centimetres.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(4688)]
    [InlineData(-4689)]
    [InlineData(100_000)]
    public void A_square_far_out_ends_exactly_at_its_edge(int square)
    {
        Atlas atlas = new Parish(village: new(-5000, 0, -5000)).Atlas;
        float last = MathF.BitDecrement(Parish.Side);
        Assert.All(new[] { 0, .001f, 63.999f, last }, at => Assert.Equal((Square(0), Square(0)), At(at)));
        Assert.All(new[] { Parish.Side, 64.001f }, at => Assert.Equal((Square(1), Square(1)), At(at)));
        Assert.All(new[] { -.001f, -last }, at => Assert.Equal((Square(-1), Square(-1)), At(at)));

        int Square(int further) => square + further;
        (int, int) At(float at)
        {
            string[] name = atlas.At(new Spot($"land {square},{square}", new(at, 0, at))).Name.Split(' ', ',');
            return (int.Parse(name[1]), int.Parse(name[2]));
        }
    }

    /// <summary>What is remembered of a square goes by its name, so it is asked about when nobody is near and it isn't there.</summary>
    [Fact]
    public void Asking_about_a_square_that_is_not_there_makes_none()
    {
        Atlas atlas = new Parish().Atlas;
        atlas[Parish.Land].Varies(Parish.Dark, at => at.Feet.X / 1000);
        Spot far = new("land 100,3", new(8, 0, 1));
        Ask();
        long before = GC.GetAllocatedBytesForCurrentThread();
        (float dark, string? law, bool roof, Vector3 feet) = Ask();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal((6.408f, "the king", false, new Vector3(6408, 0, 193)), (dark, law, roof, feet));
        Assert.Equal(new Vector3(6400, 0, 192), atlas.Lies("land 100,3"));
        Assert.Equal(0, atlas.SquareCount);

        (float, string?, bool, Vector3) Ask() => (atlas.Ask(Parish.Dark, far), atlas.Ask(Parish.Law, far), atlas.Ask(Parish.Roof, far), atlas.In(Parish.Land, far).Feet);
    }

    [Fact]
    public void Places_that_lie_in_one_another_say_so_and_those_on_one_ground_do_too()
    {
        Atlas atlas = new Parish().Atlas;
        Assert.True(atlas.Within(Parish.Cellar, Parish.Village) && atlas.Within(Parish.House, Parish.Land) && atlas.Within("land 7,-7", Parish.Land) && atlas.Within(Parish.Cave, Parish.Cave));
        Assert.False(atlas.Within(Parish.Cave, Parish.Village) || atlas.Within(Parish.Village, Parish.House) || atlas.Within(Parish.Village, "land 0,0"));
        Assert.True(atlas.Together(Parish.House, "land 7,-7") && atlas.Together(Parish.Cave, Parish.Village));
        Assert.False(atlas.Together(Parish.Cellar, Parish.House));
        // One the ledger still names, though the game hasn't made it: it lies nowhere, and nothing is made by asking.
        Assert.True(atlas.Within("ruin", "ruin") && atlas.Together("ruin", "ruin"));
        Assert.False(atlas.Within("ruin", Parish.Land) || atlas.Together("ruin", Parish.Village));
        Assert.Equal(0, atlas.SquareCount);
        Assert.Throws<KeyNotFoundException>(() => atlas["ruin"]);
        Assert.Throws<ArgumentException>(() => atlas.In(Parish.Cellar, new Spot(Parish.House, default)));
    }

    [Fact]
    public void Squares_are_made_when_somebody_comes_and_go_when_nobody_is_there_and_nothing_is_said_of_them()
    {
        Parish parish = new();
        ParishGame game = new(parish);
        ActorId walker = game.Put("guard", new Spot("land 2,2", new(1, 0, 1)));
        parish.Atlas["land 9,9"].Says(Parish.Law, "bandits");
        Place tent = parish.Atlas.Joined("tent", parish.Atlas["land 5,5"], new Bounds(Vector3.Zero, Vector3.One));
        for (int i = 0; i < 1000; i++)
        {
            game.Go(walker, Vector3.UnitX * 10);
            Assert.InRange(parish.Atlas.SquareCount, 3, 17);
        }
        Assert.Equal("land 158,2", game.PlaceOf(walker));
        // Theirs, the two that are more than a name, and no other.
        parish.Atlas.Tidy(game.Roster);
        Assert.Equal(3, parish.Atlas.SquareCount);
        Assert.Equal("bandits", parish.Atlas.Ask(Parish.Law, new Spot("land 9,9", default)));
        Assert.Equal("the king", parish.Atlas.Ask(Parish.Law, new Spot("land 3,2", default)));
        Assert.Equal(new Vector3(3 * 64, 0, 2 * 64), parish.Atlas["land 3,2"].Lies);

        Assert.Throws<InvalidOperationException>(() => parish.Atlas.Remove(parish.Atlas["land 5,5"]));
        Place moor = parish.Atlas.Outermost("moor", 64), corner = parish.Atlas["moor 0,0"];
        Assert.Throws<InvalidOperationException>(() => parish.Atlas.Remove(moor));
        parish.Atlas.Remove(corner);
        parish.Atlas.Remove(moor);
        Assert.Null(parish.Atlas.Find("moor 0,0"));
        parish.Atlas.Remove(tent);
        parish.Atlas.Tidy(game.Roster);
        Assert.Equal(2, parish.Atlas.SquareCount);
    }

    /// <summary>Two stretches of one land are loaded, and one of them moves along with the player.</summary>
    [Fact]
    public void The_squares_of_loaded_ground_are_there_as_long_as_it_is()
    {
        ParishGame game = new(new Parish());
        Atlas atlas = new Parish().Atlas;
        Grounds grounds = new(atlas, new TestOrigins());
        using SpatialSession session = TestOrigins.Session();
        Stretch near = grounds.Load(atlas[Parish.Land], session), far = grounds.Load(atlas[Parish.Land], session);
        near.Around(new Spot(Parish.Land, new(32, 0, 32)), 64);
        Assert.Equal(9, Left());
        far.Around(new Spot("land 2,0", new(32, 0, 32)), 64);
        Assert.Equal(15, Left());
        // Each stretch still has the three they shared, and the other's own have gone.
        near.Around(new Spot("land 900,0", new(32, 0, 32)), 0);
        Assert.Equal(10, Left());
        Assert.Throws<InvalidOperationException>(() => atlas.Remove(atlas["land 1,0"]));
        far.Dispose();
        far.Dispose();
        Assert.Equal(1, Left());
        near.Around(new Spot("land 900,0", new(1, 0, 32)), 2);
        Assert.Equal(2, Left());
        near.Dispose();
        Assert.Equal(0, Left());
        Assert.Throws<ArgumentException>(() => grounds.Load(atlas[Parish.Village], session));
        Assert.Throws<ObjectDisposedException>(() => near.Around(new Spot(Parish.Land, default), 5));
        using Stretch next = grounds.Load(atlas[Parish.Land], session);
        Assert.Throws<ArgumentException>(() => next.Around(new Spot(Parish.Cellar, default), 5));

        int Left()
        {
            atlas.Tidy(game.Roster);
            return atlas.SquareCount;
        }
    }

    [Fact]
    public void Two_places_cannot_have_one_name_nor_stand_between_whole_metres()
    {
        Atlas atlas = new Parish().Atlas;
        Bounds bounds = new(Vector3.Zero, Vector3.One);
        Assert.Throws<ArgumentException>(() => atlas.Outermost(Parish.House));
        Assert.Throws<ArgumentException>(() => atlas.Joined("land 3,4", atlas[Parish.Land], bounds));
        Assert.Throws<ArgumentException>(() => atlas.Joined("shed", atlas[Parish.Land], bounds, new(.5f, 0, 0)));
        Assert.Throws<ArgumentException>(() => atlas.Joined("shed", new Atlas().Outermost("elsewhere"), bounds));
    }
}
