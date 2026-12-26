using System.Numerics;
using RustyWorlds.Maps;
using RustyWorlds.Playing;

namespace RustyWorlds.Tests.Maps;

public sealed class MapBookTests
{
    private readonly Atlas atlas = new();

    [Fact]
    public void Marks_are_put_changed_and_taken_out_and_no_number_comes_again()
    {
        MapBook book = new(atlas);
        Assert.Null(book.Add(Atlas.Field, new(1, 0, 2), "  Good   water "));
        Assert.Null(book.Add(Atlas.Cellar, new(3, -4, 0), "Rats"));
        Assert.Equal(["Good water", "Rats"], book.Marks.Select(one => one.Words));
        Assert.Null(book.Change(1, "Dry"));
        Assert.Equal("Dry", book.Marks[0].Words);
        Assert.Contains(On(book, Atlas.Field), one => one is { Id: "mark-1", Name: "Dry", Mark: 1 });
        long before = book.Revision;
        Assert.Null(book.Remove(2));
        Assert.True(book.Revision > before);
        Assert.Null(book.Add(Atlas.Field, default, "Another"));
        Assert.Equal([1, 3], book.Marks.Select(one => one.Number));
        Assert.Equal(RefusalKind.Changed, book.Remove(2)!.Kind);
        Assert.Equal(RefusalKind.Changed, book.Change(2, "x")!.Kind);
    }

    [Fact]
    public void A_mark_needs_words_that_fit_and_room()
    {
        atlas.MostMarks = 1;
        MapBook book = new(atlas);
        Assert.NotNull(book.Add(Atlas.Field, default, "  "));
        Assert.NotNull(book.Add(Atlas.Field, default, new string('x', MapBook.MostLetters + 1)));
        Assert.NotNull(book.Add("nowhere", default, "Here"));
        Assert.Empty(book.Marks);
        Assert.Null(book.Add(Atlas.Field, default, "Here"));
        Assert.Contains("no room", book.Add(Atlas.Field, default, "There")!.Why);
        Assert.NotNull(book.Change(1, ""));
        Assert.Equal("Here", book.Marks[0].Words);
    }

    [Fact]
    public void Marks_and_numbers_are_the_same_after_a_save()
    {
        MapBook book = new(atlas);
        book.Add(Atlas.Field, new(1, 0, 2), "One");
        book.Add(Atlas.Field, new(3, 0, 4), "Two");
        book.Remove(2);
        MapBook again = new(atlas, book.Save());
        Assert.Equal(book.Marks, again.Marks);
        again.Add(Atlas.Field, default, "Three");
        Assert.Equal(3, again.Marks[^1].Number);
    }

    private static List<MapPoint> On(MapBook book, string map)
    {
        List<MapPoint> all = [];
        book.All(map, all);
        return all;
    }
}
