using System.Numerics;
using RustyWorlds.Maps;

namespace RustyWorlds.Tests.Maps;

public sealed class MapViewTests
{
    private readonly Atlas atlas = new();
    private readonly MapBook book;
    private readonly MapView map;

    public MapViewTests() => map = new(book = new(atlas));

    [Fact]
    public void It_opens_where_they_are()
    {
        atlas.Here = new(Atlas.Field, new(30, 0, -40), 0);
        Assert.Null(map.Open());
        Assert.Equal((new Vector2(30, -40), new Vector2(30, -40), Atlas.Field), (map.Centre, map.Cross, map.Sheet.Id));
        map.Point(new Vector2(0, 0));
        map.Zoom(-2);
        float across = map.Across;
        map.Close();
        atlas.Here = new(Atlas.Field, new(10, 0, 10), 0);
        map.Open();
        Assert.Equal((new Vector2(10, 10), across), (map.Centre, map.Across));
    }

    [Fact]
    public void Where_there_is_none_it_says_so_and_stays_shut()
    {
        atlas.Here = new(null, default, 0);
        Assert.Equal("You have no map of this place.", map.Open()!.Why);
        Assert.False(map.IsOpen);
    }

    [Fact]
    public void Another_map_can_be_looked_at_and_shows_all_there_is()
    {
        map.Open();
        Assert.Null(map.Other(1));
        Assert.Equal(Atlas.Cellar, map.Sheet.Id);
        Assert.Equal("stairs", Assert.Single(map.Shown).Id);
        Assert.Null(map.Other(1));
        Assert.Equal(Atlas.Field, map.Sheet.Id);
        atlas.Maps = [atlas.Maps[0]];
        Assert.Equal("You have no other map.", map.Other(1)!.Why);
    }

    [Fact]
    public void Keys_move_it_a_little_at_a_tap_and_on_while_they_are_held()
    {
        map.Open();
        map.Press(1, 0, true);
        float tap = map.Centre.X;
        Assert.InRange(tap, .1f, map.Across / 10);
        for (int i = 0; i < 60; i++) map.Step(1f / 60);
        float held = map.Centre.X;
        Assert.InRange(held, map.Across / 2, map.Across);
        Assert.Equal(map.Centre, map.Cross);
        map.Press(1, 0, false);
        for (int i = 0; i < 60; i++) map.Step(1f / 60);
        Assert.Equal(held, map.Centre.X);
    }

    [Fact]
    public void The_stick_moves_it_and_stops_when_it_is_let_go()
    {
        map.Open();
        map.Push(new(0, 1));
        for (int i = 0; i < 30; i++) map.Step(1f / 60);
        float up = map.Centre.Y;
        Assert.True(up < -1);
        map.Push(default);
        map.Step(1);
        Assert.Equal(up, map.Centre.Y);
    }

    /// <summary>A fix that must not be lost: a map can't be pulled so far that nothing is left of it.</summary>
    [Fact]
    public void It_stops_at_its_edge()
    {
        map.Open();
        map.Push(new(1, 0));
        for (int i = 0; i < 6000; i++) map.Step(1f / 60);
        Assert.Equal(100, map.Centre.X);
        map.Drag(null);
        map.Drag(new Vector2(1e6f, 1e6f));
        Assert.Equal(new Vector2(100, 100), map.Centre);
        map.Drag(null);
        map.Drag(new Vector2(float.NaN, 0));
        Assert.Equal(new Vector2(100, 100), map.Centre);
    }

    [Fact]
    public void Zooming_leaves_what_the_pointer_is_on_where_it_is()
    {
        map.Open();
        Vector2 about = new(12, -9);
        Vector2 share = (about - map.Centre) / map.Across;
        float before = map.Across;
        map.Zoom(2, about);
        Assert.True(map.Across < before);
        Assert.Equal(share.X, (about.X - map.Centre.X) / map.Across, .001f);
        Assert.Equal(share.Y, (about.Y - map.Centre.Y) / map.Across, .001f);
        for (int i = 0; i < 50; i++) map.Zoom(1);
        Assert.Equal(6, map.Across);
        for (int i = 0; i < 50; i++) map.Zoom(-1);
        Assert.InRange(map.Across, 200, 2000);
    }

    /// <summary>A fix that must not be lost: Back ends the drag, and only the next one closes the map.</summary>
    [Fact]
    public void Back_ends_what_they_are_in_the_middle_of_first()
    {
        map.Open();
        Vector2 was = map.Centre;
        map.Drag(null);
        map.Back();
        Assert.True(map is { IsOpen: true, IsDragged: false });
        // The page may still tell of the end of the drag that it had to give up.
        map.Drag(new Vector2(50, 50));
        Assert.Equal(was, map.Centre);
        map.Mark();
        map.Back();
        Assert.True(map is { IsOpen: true, IsWriting: false });
        Assert.Empty(book.Marks);
        map.Back();
        Assert.False(map.IsOpen);
    }

    [Fact]
    public void A_click_means_what_lies_there_and_leaves_the_map_where_it_is()
    {
        map.Open();
        Vector2 was = map.Centre;
        map.Point(new Vector2(20.5f, .5f));
        Assert.Equal(("well", was), (map.Chosen?.Id, map.Centre));
        Assert.Equal("The well, 20 m, east", map.Said);
        map.Point(new Vector2(-20, 0));
        Assert.Null(map.Chosen);
        Assert.Null(map.Point("mill"));
        Assert.Equal((new Vector2(0, -50), "mill"), (map.Centre, map.Chosen?.Id));
        Assert.NotNull(map.Point("gone"));
    }

    [Fact]
    public void A_mark_is_put_at_the_cross_worded_anew_and_taken_out()
    {
        map.Open();
        map.Point(new Vector2(-10, 5));
        Assert.Null(map.Mark());
        Assert.True(map.IsWriting);
        Assert.Null(map.Mark("Good water"));
        Assert.Equal(("Good water", new Vector3(-10, 0, 5), 1), (book.Marks[0].Words, book.Marks[0].At, map.Chosen?.Mark));
        // On one of their own it is changed. With no typing, by the words that stand ready.
        map.Mark();
        Assert.Equal(1, map.Writes);
        map.Press(1, 0, true);
        Assert.Equal("Way on", map.Ready);
        map.Word(-2);
        Assert.Equal("Shut", map.Ready);
        Assert.Null(map.Mark());
        Assert.Equal("Shut", Assert.Single(book.Marks).Words);
        // It is asked before it goes.
        Assert.Null(map.TakeOut());
        Assert.Equal("Take out 'Shut'?", map.Said);
        map.Back();
        Assert.True(map is { IsOpen: true, Asks: null });
        map.TakeOut();
        Assert.Single(book.Marks);
        Assert.Null(map.TakeOut());
        Assert.Empty(book.Marks);
        Assert.Contains("no mark", map.TakeOut()!.Why);
        map.Point("mill");
        Assert.Equal("The mill isn't a mark of yours.", map.TakeOut()!.Why);
    }

    [Fact]
    public void What_is_refused_can_be_written_again()
    {
        map.Open();
        map.Mark();
        Assert.NotNull(map.Mark(new string('x', 500)));
        Assert.True(map.IsWriting);
        Assert.Null(map.Mark("Here"));
        Assert.False(map.IsWriting);
    }

    [Fact]
    public void What_was_asked_about_may_be_gone_by_now()
    {
        map.Open();
        book.Add(Atlas.Field, default, "Here");
        map.Look();
        Assert.Null(map.TakeOut());
        Assert.Equal(1, map.Asks);
        book.Remove(1);
        map.Look();
        Assert.Null(map.Asks);
        Assert.DoesNotContain(map.Shown, one => one.Mark is not null);
    }
}
