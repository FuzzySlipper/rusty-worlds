using System.Numerics;
using RustyWorlds.Maps;

namespace RustyWorlds.Tests.Maps;

public sealed class CompassTests
{
    private const float Quarter = MathF.PI / 2;

    private readonly Atlas atlas = new();
    private readonly MapBook book;
    private readonly Compass compass;

    public CompassTests() => (book, compass) = (new(atlas), new Compass(new(atlas)));

    private string[] Seen(Compass by)
    {
        by.Look();
        return [.. by.Marks.ToArray().Select(one => one.Point.Id)];
    }

    [Fact]
    public void What_comes_first_is_first_then_the_nearest_and_what_is_too_far_isnt_there() => Assert.Equal(["home", "well", "mill"], Seen(compass));

    [Fact]
    public void It_says_how_far_and_toward_which_wind()
    {
        compass.Look();
        Assert.Equal(["Home, 100 m, south", "The well, 20 m, east", "The mill, 50 m, north"], compass.Marks.ToArray().Select(one => one.Says));
        // Only what is before them is on the band.
        Assert.Equal([false, true, true], compass.Marks.ToArray().Select(one => one.IsAhead));
        atlas.Here = atlas.Here with { Yaw = MathF.PI };
        compass.Look();
        Assert.Equal([true, true, false], compass.Marks.ToArray().Select(one => one.IsAhead));
    }

    /// <summary>A fix that must not be lost: under the ground nothing from above is pointed to, and the other way round.</summary>
    [Fact]
    public void Under_the_ground_there_are_no_marks_from_above()
    {
        Compass both = new(book);
        Assert.Null(book.Add(Atlas.Field, new(5, 0, 5), "Mushrooms"));
        Assert.Contains("mark-1", Seen(both));
        atlas.Here = new(Atlas.Cellar, new(0, -4, 0), 0);
        Assert.Equal(["stairs"], Seen(both));
        atlas.Here = new(null, default, 0);
        Assert.Empty(Seen(both));
        atlas.Here = new(Atlas.Field, default, 0);
        Assert.DoesNotContain("stairs", Seen(both));
    }

    [Fact]
    public void Two_names_never_stand_on_each_other_and_none_at_the_edge()
    {
        atlas.OnField.Clear();
        atlas.OnField.AddRange([Toward("a", 0, 10), Toward("b", .1f, 20), Toward("c", .8f, 30), Toward("d", 1.3f, 40), Toward("e", -.5f, 50), Toward("f", -1, 60)]);
        compass.Look();
        // b is nearly where a is, d is at the edge, and three are enough.
        Assert.Equal(["a", "c", "e"], compass.Marks.ToArray().Where(one => one.IsNamed).Select(one => one.Point.Id));

        static MapPoint Toward(string name, float bearing, float far) => new(name, name, "place", new(MathF.Sin(bearing) * far, 0, -MathF.Cos(bearing) * far));
    }

    [Fact]
    public void Where_they_stand_isnt_pointed_to()
    {
        atlas.Here = atlas.Here with { Feet = new(19, 0, 0) };
        Assert.DoesNotContain("well", Seen(compass));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(Quarter, 0, Quarter)]
    [InlineData(-3, 3, .2832f)]
    public void It_goes_round_by_the_shorter_way(float bearing, float yaw, float off) => Assert.Equal(off, Compass.Off(bearing, yaw), .001f);

    /// <summary>A fix that must not be lost: turning the head makes no work for the memory.</summary>
    [Fact]
    public void Turning_the_head_uses_no_new_memory() => Memory.None(() =>
    {
        Atlas freshAtlas = new();
        MapBook freshBook = new(freshAtlas);
        Assert.Null(freshBook.Add(Atlas.Field, new(5, 0, 5), "Mushrooms"));
        Compass it = new(freshBook);
        for (int i = 0; i < 4; i++) Turn(i);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 600; i++) Turn(i);
        return GC.GetAllocatedBytesForCurrentThread() - before;

        void Turn(int i)
        {
            freshAtlas.Here = freshAtlas.Here with { Yaw = i * .01f };
            it.Look();
        }
    });
}
