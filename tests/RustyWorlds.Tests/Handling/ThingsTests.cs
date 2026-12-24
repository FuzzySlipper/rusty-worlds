using System.Numerics;
using System.Text.Json;
using Rusty.Engine.Entities;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Handling;

public sealed class ThingsTests
{
    private readonly Cottage game = new();

    [Fact]
    public void Only_what_is_near_is_asked_however_much_there_is()
    {
        List<Lid> lids = [];
        for (int i = 0; i < 1000; i++)
        {
            Lid lid = new();
            lids.Add(lid);
            game.Add($"chest-{i}", new(i % 40 * 3, 0, -2 - i / 40 * 3), lid);
        }
        Assert.Equal(1000, game.Things.Count);
        Assert.Equal("chest-0", game.At(new(0, .5f, -2)));
        Assert.Equal(1, lids.Count(lid => lid.Asked > 0));

        List<Usable> near = [];
        game.Things.Near(new(30, 0, -29), 3, near);
        Assert.Equal(["chest-330", "chest-369", "chest-370", "chest-371", "chest-410"], near.Select(one => one.Id).Order());
    }

    /// <summary>A long counter lies in several squares of ground, and is still one thing.</summary>
    [Fact]
    public void A_big_thing_is_found_once_from_every_end()
    {
        game.Things.Add("counter", Cottage.Spot(new(8, 0, 8), 0), new Shape(new Extent(new(-10, 0, -.4f), new(10, 1, .4f))), _ => { });
        List<Usable> near = [];
        foreach (Vector3 at in new Vector3[] { new(-2, 0, 8), new(8, 0, 9), new(18, 0, 7), new(8, 0, 8) })
        {
            near.Clear();
            game.Things.Near(at, 9, near);
            Assert.Equal("counter", Assert.Single(near).Id);
        }
        near.Clear();
        game.Things.Near(new(8, 0, 10), 1, near);
        Assert.Empty(near);
    }

    /// <summary>Dagger #11612.</summary>
    [Fact]
    public void A_broken_thing_is_left_out_with_one_warning_and_the_rest_is_there()
    {
        game.Add("chest", new(0, 0, -1), new Lid());
        Assert.False(game.Add("nowhere", new(float.NaN, 0, 0), Cottage.Box, 0));
        Assert.False(game.Add("inside-out", default, new Shape(new Extent(Vector3.One, Vector3.Zero)), 0));
        Assert.False(game.Add("nothing", default, new Shape(), 0));
        Assert.False(game.Add("chest", default, Cottage.Box, 0));
        Assert.False(game.Things.Add("half", Cottage.Spot(default, 0), Cottage.Box, _ => throw new InvalidOperationException("it has no lid")));
        Assert.Equal(5, game.Warned.Count);
        Assert.Contains("'half' is left out: it has no lid", game.Warned[4]);
        for (int i = 0; i < 5; i++) Assert.Equal("chest", game.At(new(0, .5f, -1)));
        Assert.Equal((1, 5), (game.Things.Count, game.Warned.Count));
        Assert.False(game.Things.Move("chest", Cottage.Spot(new(float.PositiveInfinity, 0, 0), 0)));
        Assert.Equal("chest", game.At(new(0, .5f, -1)));
    }

    [Fact]
    public void What_is_hidden_has_no_name_no_words_and_no_use_until_it_is_found()
    {
        game.Add("lever", new(0, 0, -1), new Lid(), new Hidden(), new Called(Sort: "lever"));
        Assert.Null(game.At(new(0, .5f, -1)));
        game.Sight.Look(game.Gaze, 0);
        Assert.Empty(game.Sight.Known);
        Assert.DoesNotContain(game.Actions.All, action => action.Name == "open");
        // To ask for it by its own name tells no more than to ask for something that isn't there.
        Assert.Equal(game.Uses.Begin(game.Player, "dragon", "open")!.Why, game.Uses.Begin(game.Player, "lever", "open")!.Why);
        Assert.Equal(RefusalKind.NoSuchCommand, game.Ask(new("open", "lever"))!.Kind);

        Assert.True(game.Things.Find("lever"));
        Assert.False(game.Things.Find("lever"));
        Assert.Equal("lever", game.At(new(0, .5f, -1)));
        Assert.Null(game.Ask(new("open", "lever")));
        Assert.Equal(["player open lever: Done"], game.Told);
    }

    /// <summary>Which way a lever stands, what is found and what is gone are saved, and only what isn't as it was.</summary>
    [Fact]
    public void What_has_changed_is_kept_when_a_place_is_left_and_in_a_save()
    {
        Furnish(game);
        Assert.Empty(game.Things.Read().Changed);
        Assert.Null(game.Uses.Begin(game.Player, "chest"));
        Assert.Null(game.Uses.Begin(game.Player, "lever"));
        game.Things.Find("door");
        game.Things.Remove("bag");
        ThingsState state = game.Things.Read();
        Assert.Equal(["bag", "chest", "door", "lever"], state.Changed.Select(one => one.Id));

        foreach (string id in new[] { "chest", "barrel", "lever", "door" }) game.Things.Leave(id);
        Assert.Equal(0, game.Things.Count);
        Assert.Equal(JsonSerializer.Serialize(state), JsonSerializer.Serialize(game.Things.Read()));
        Furnish(game);
        Check(game);

        // A save, before and after the things are there again.
        ThingsState saved = JsonSerializer.Deserialize<ThingsState>(JsonSerializer.Serialize(state))!;
        Cottage later = new(), other = new();
        later.Things.Restore(saved);
        Furnish(later);
        Check(later);
        Furnish(other);
        other.Things.Restore(saved);
        Check(other);
        Assert.Equal(JsonSerializer.Serialize(state), JsonSerializer.Serialize(other.Things.Read()));

        // Put back as it was, it is no longer worth a line.
        Assert.Null(later.Uses.Begin(later.Player, "chest"));
        Assert.Equal(["bag", "door", "lever"], later.Things.Read().Changed.Select(one => one.Id));
        Assert.Empty(later.Warned);

        static void Furnish(Cottage game)
        {
            game.Add("chest", new(0, 0, -1), new Lid());
            game.Add("barrel", new(1, 0, -1), new Lid());
            game.Add("lever", new(-1, 0, 0), new Switch(Tells.One("pull"), Tells.One("push"), _ => { }));
            game.Add("door", new(0, 0, 1), new Hidden(), new Lid());
            game.Add("bag", new(1, 0, 0), new Lid());
        }

        static void Check(Cottage game)
        {
            Assert.Equal((true, false, true), (game.Of("chest").Get<Lid>().Open, game.Of("barrel").Get<Lid>().Open, game.Of("lever").Get<Switch>().On));
            Assert.True(game.Uses.TryGet("door", out _));
            Assert.False(game.Uses.TryGet("bag", out _));
        }
    }

    [Fact]
    public void A_lever_does_what_it_is_for_and_can_be_put_back_by_anybody()
    {
        List<bool> gate = [];
        game.Add("lever", new(0, 0, -1), new Switch(Tells.One("pull", "Pull the lever"), Tells.One("push", "Push it back"), gate.Add));
        game.Add("tap", new(1, 0, -1), new Switch(Tells.One("turn"), null, _ => { }));
        game.Add("winch", new(-1, 0, -1), new Switch(Tells.One("wind"), Tells.One("unwind"), _ => { }) { Holds = on => on ? "The chain is caught." : null });
        Assert.Equal("Pull the lever", game.Offers(game.Player, "lever"));
        Assert.Null(game.Uses.Begin(game.Player, "lever"));
        Assert.Equal("Push it back", game.Offers(game.Player, "lever"));
        Assert.Null(game.Uses.Begin(game.Put("keeper", new(0, 0, -2)), "lever", "push"));
        Assert.Equal([true, false], gate);
        Assert.Null(game.Uses.Begin(game.Player, "tap"));
        Assert.Equal("", game.Offers(game.Player, "tap"));
        Assert.Null(game.Uses.Begin(game.Player, "winch"));
        Assert.Equal("The chain is caught.", game.Uses.Begin(game.Player, "winch")?.Why);
    }

    [Fact]
    public void A_thing_goes_where_it_is_put_and_along_with_the_worlds_origin()
    {
        game.Add("bag", new(0, 0, -1), new Lid());
        Assert.True(game.Things.Move("bag", Cottage.Spot(new(30, 0, -1), 0)));
        Assert.Null(game.At(new(0, .5f, -1)));
        game.MoveOrigin(new(-30, 0, 0));
        Assert.Equal("bag", game.At(new(0, .5f, -1)));
        // Where it is counts from its place, whatever the scene counts from.
        Assert.Equal(new Vector3(30, 0, -1), Assert.Single(game.Things.Read().Changed).At!.Value.Feet);
        Assert.True(game.Things.Move("bag", Cottage.Spot(new(0, 0, -1), 0)));
        Assert.Empty(game.Things.Read().Changed);
    }

    /// <summary>A quarter turn takes what looked north to look east, as it does for anyone who walks.</summary>
    [Fact]
    public void A_turned_thing_is_where_its_boxes_are()
    {
        Shape bench = new(new Extent(new(-1, 0, -.2f), new(1, .5f, .2f))) { Facing = -Vector3.UnitZ };
        Placed placed = new(new(5, 0, 5), MathF.PI / 2, bench);
        (Vector3 min, Vector3 max) = (placed.Bounds.Min, placed.Bounds.Max);
        Assert.True(Vector3.Distance(min, new(4.8f, 0, 4)) < .001f && Vector3.Distance(max, new(5.2f, .5f, 6)) < .001f, $"{min} to {max}");
        Assert.True(placed.Faces(new(7, 1, 5)));
        Assert.False(placed.Faces(new(3, 1, 5)));
        Assert.Equal(4.8f, placed.Meets(new(0, .3f, 5.9f), Vector3.UnitX, 10)!.Value, .001f);
        Assert.Null(placed.Meets(new(0, .3f, 6.1f), Vector3.UnitX, 10));
        Assert.Null(placed.Meets(new(0, .3f, 5.9f), Vector3.UnitX, 4));
        Assert.Equal(.5f, placed.From(new(6, 0, 5), new BodySize(.3f, 1.8f)), .001f);
        Vector3 beside = placed.NearestTo(new(0, .3f, 7), Vector3.UnitX, 10);
        Assert.True(MathF.Abs(beside.Z - 6) < .001f && MathF.Abs(beside.Y - .3f) < .001f && beside.X is > 4.79f and < 5.21f, $"{beside}");
    }

    [Fact]
    public void Things_have_their_names_and_what_shows_of_them_in_words()
    {
        game.Add("7", new(0, 0, -1), new Lid(), new Called(Sort: "barrel"));
        game.Add("8", new(1, 0, -1), new Lid(), new Called("strongbox"));
        game.Sight.Look(game.Gaze, 0);
        Assert.Equal(["barrel-1", "strongbox"], game.Sight.Known.Select(one => one.Thing.Name));
        List<Fact> facts = [];
        game.Things.Describe("7", facts);
        Assert.Equal([new Fact("lid", "shut", "shut")], facts);
        // What they remember is for a save, and where its boxes are isn't theirs to know.
        JsonSerializerOptions points = new() { IncludeFields = true };
        SightState seen = JsonSerializer.Deserialize<SightState>(JsonSerializer.Serialize(game.Sight.Read(), points), points)!;
        Assert.Equal(game.Sight.Read().Known, seen.Known);
    }
}
