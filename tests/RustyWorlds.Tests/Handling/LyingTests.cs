using System.Numerics;
using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Tests.Actors;

namespace RustyWorlds.Tests.Handling;

/// <summary>What lies about: put down, fallen, left behind with its place, and there again.</summary>
public sealed class LyingTests
{
    private static readonly JsonSerializerOptions Points = new() { IncludeFields = true };
    private readonly Cottage game = new();

    public LyingTests() => game.Village.Walls.Add((new(-60, -1, -60), new(60, 0, 60)));

    /// <summary>Where it is, to the centimetre: the walls of a test are met no more exactly than that.</summary>
    private Vector3 Where(string id) => Where(game, id);
    private static Vector3 Where(Cottage game, string id)
    {
        Vector3 at = game.Things.WhereIs(id)!.Value.Feet;
        return new(MathF.Round(at.X, 2) + 0f, MathF.Round(at.Y, 2) + 0f, MathF.Round(at.Z, 2) + 0f);
    }

    [Fact]
    public void What_is_put_down_falls_to_the_floor_and_lies_there()
    {
        string bag = game.Things.Put("bag", Cottage.Spot(new(0, 1, -1), 0));
        Assert.True(game.Uses.TryGet(bag, out _));
        game.Step(3);
        Assert.InRange(Where(bag).Y, .5f, .95f);
        game.Step(20);
        Assert.Equal(new Vector3(0, 0, -1), Where(bag));
        // And however fast it goes, never through what lies there already.
        string other = game.Things.Put("bag", Cottage.Spot(new(0, 40, -1), 0));
        Assert.NotEqual(bag, other);
        game.Step(120);
        Assert.Equal(.3f, Where(other).Y, .001f);
        Assert.Empty(game.Warned);
    }

    /// <summary>Dagger #10944.</summary>
    [Fact]
    public void What_rested_on_a_thing_that_goes_falls_and_what_lay_on_that_with_it()
    {
        game.Add("table", new(0, 0, -1));
        game.Add("cup", new(0, .8f, -1), Cottage.Bag, 0, new Loose());
        game.Add("spoon", new(0, 1.1f, -1), Cottage.Bag, 0, new Loose());
        game.Add("nail", new(.2f, .8f, -1), Cottage.Bag, 0);
        game.Add("bucket", new(1.2f, 0, -1), Cottage.Bag, 0, new Loose());
        game.Step(5);
        Assert.Equal((.8f, 1.1f), (Where("cup").Y, Where("spoon").Y));
        Assert.Empty(game.Changed);

        game.Things.Remove("table");
        game.Step(30);
        Assert.Equal((0, .8f, 0), (Where("cup").Y, Where("nail").Y, Where("bucket").Y));
        Assert.Equal(.3f, Where("spoon").Y, .001f);
        Assert.Equal(["cup", "spoon", "table"], game.Changed.Select(one => one.Id));
        // Whoever takes the cup lets the spoon down.
        game.Things.Remove("cup");
        game.Step(30);
        Assert.Equal(0, Where("spoon").Y);
    }

    [Fact]
    public void Ground_that_is_dug_away_takes_nothing_with_it_but_what_lies_on_it()
    {
        game.Village.Walls.Add((new(-1, 0, -2), new(1, 1, 0)));
        game.Add("bag", new(0, 1, -1), Cottage.Bag, 0, new Loose());
        game.Step(5);
        game.Village.Walls.RemoveAt(1);
        game.Step(20);
        Assert.Equal(1, Where("bag").Y);
        game.Things.Disturb(new Extent(new(-1, 0, -2), new(1, 1, 0)));
        game.Step(20);
        Assert.Equal(0, Where("bag").Y);
    }

    /// <summary>Dagger #10105.</summary>
    [Fact]
    public void Nothing_falls_before_its_floor_is_there()
    {
        game.Village.Walls.Clear();
        game.Village.Grounds[Hamlet.Gate] = Ground.Loading;
        game.Add("bag", new(0, .5f, -1), Cottage.Bag, 0, new Loose());
        string dropped = game.Things.Put("bag", Cottage.Spot(new(1, .5f, -1), 0));
        game.Step(100);
        Assert.Equal((.5f, .5f), (Where("bag").Y, Where(dropped).Y));
        Assert.False(game.Uses.TryGet(dropped, out _));

        game.Village.Walls.Add((new(-60, -1, -60), new(60, 0, 60)));
        game.Village.Grounds.Clear();
        game.Step(30);
        Assert.Equal((0, 0), (Where("bag").Y, Where(dropped).Y));
        Assert.True(game.Uses.TryGet(dropped, out _));
        Assert.Empty(game.Warned);
    }

    [Fact]
    public void A_thing_over_nothing_at_all_stays_where_it_is_with_one_warning()
    {
        game.Village.Walls.Clear();
        string bag = game.Things.Put("bag", Cottage.Spot(new(0, 1, -1), 0));
        game.Step(50);
        Assert.Equal(1, Where(bag).Y);
        Assert.Contains("nothing under it", Assert.Single(game.Warned));
    }

    /// <summary>What was put down belongs to no place's list, so it goes and comes with the ground it lies on.</summary>
    [Fact]
    public void What_was_put_down_goes_with_its_ground_and_is_there_again_with_it()
    {
        List<string> bags = [.. Enumerable.Range(0, 200).Select(i => game.Things.Put("bag", Cottage.Spot(new(i % 20, 0, i / 20), .5f)))];
        game.Step(5);
        Assert.Equal((200, bags[0]), (game.Things.Count, game.Things.Lying[0]));
        game.Village.Grounds[Hamlet.Gate] = Ground.Elsewhere;
        game.Step(5);
        Assert.Equal((0, 200), (game.Things.Count, game.Things.Lying.Count));
        // It can be taken away or moved while nobody is there.
        game.Things.Remove(bags[3]);
        Assert.True(game.Things.Move(bags[4], Cottage.Spot(new(-5, 2, 0), 0)));
        Assert.False(game.Things.Move(bags[3], Cottage.Spot(default, 0)));
        Assert.Equal(new Vector3(-5, 2, 0), Where(bags[4]));
        game.Village.Grounds.Clear();
        game.Step(5);
        Assert.Equal(199, game.Things.Count);
        game.Step(30);
        Assert.Equal(new Vector3(-5, 0, 0), Where(bags[4]));
        Assert.Equal(.5f, game.Things.WhereIs(bags[5])!.Value.Yaw, .001f);
        Assert.Empty(game.Warned);
    }

    [Fact]
    public void A_save_has_what_lies_about_where_it_lies_and_no_name_is_given_twice()
    {
        game.Add("chest", new(3, 0, 0), new Lid());
        string first = game.Things.Put("bag", Cottage.Spot(new(1, 0, -1), 0)), second = game.Things.Put("sack", Cottage.Spot(new(0, 1.5f, -1), 0));
        game.Step(3);
        float high = Where(second).Y;
        game.Things.Remove(first);
        ThingsState saved = JsonSerializer.Deserialize<ThingsState>(JsonSerializer.Serialize(game.Things.Read(), Points), Points)!;
        // What was put down and has gone leaves nothing behind in a save.
        Assert.Equal([second], saved.Changed.Select(one => one.Id));

        List<string> made = [];
        Cottage later = new() { Made = (kind, thing) => { made.Add(kind); thing.Give(new Loose()); return Cottage.Bag; } };
        later.Village.Walls.AddRange(game.Village.Walls);
        later.Things.Put("rubbish", Cottage.Spot(default, 0));
        later.Things.Restore(saved);
        Assert.Equal(0, later.Things.Count);
        later.Step();
        Assert.Equal(["rubbish", "sack"], made);
        Assert.True(later.Things.WhereIs(second)!.Value.Feet.Y < high);
        later.Step(40);
        Assert.Equal(0, Where(later, second).Y);
        Assert.DoesNotContain(later.Things.Put("bag", Cottage.Spot(default, 0)), (string[])[first, second]);
        Assert.Empty(later.Warned);
    }

    /// <summary>What it lay on may come only after it, and it doesn't fall for that.</summary>
    [Fact]
    public void What_lay_still_on_a_table_lies_there_after_a_load_whichever_comes_first()
    {
        game.Add("table", new(0, 0, -1));
        string bag = game.Things.Put("bag", Cottage.Spot(new(0, 1, -1), 0));
        game.Step(20);
        Assert.Equal(.8f, Where(bag).Y, .001f);
        Cottage later = new();
        later.Village.Walls.AddRange(game.Village.Walls);
        later.Things.Restore(game.Things.Read());
        later.Step(20);
        later.Add("table", new(0, 0, -1));
        later.Step(20);
        Assert.Equal(.8f, Where(later, bag).Y);
        later.Things.Remove("table");
        later.Step(20);
        Assert.Equal(0, Where(later, bag).Y);
    }

    /// <summary>The ground is left, and what the place has goes before what was put down on it. That is no reason to fall either.</summary>
    [Fact]
    public void What_lay_still_on_a_table_lies_there_again_after_its_place_was_left()
    {
        game.Add("table", new(0, 0, -1));
        string bag = game.Things.Put("bag", Cottage.Spot(new(0, 1, -1), 0));
        game.Step(20);
        game.Things.Leave("table");
        game.Village.Grounds[Hamlet.Gate] = Ground.Elsewhere;
        game.Step(5);
        Assert.False(Assert.Single(game.Changed).Falls);
        game.Village.Grounds.Clear();
        game.Step(20);
        game.Add("table", new(0, 0, -1));
        game.Step(20);
        Assert.Equal(.8f, Where(bag).Y, .001f);
    }

    /// <summary>
    /// What it lay on has gone for good while nobody was there, or lies elsewhere now. Then it does fall, and with it what lay
    /// on that, also when the game was saved in between.
    /// </summary>
    [Theory]
    [InlineData("table", false, false)]
    [InlineData("table", true, false)]
    [InlineData("table", true, true)]
    [InlineData("bag#1", false, false)]
    [InlineData("bag#1", false, true)]
    [InlineData("bag#1", true, false)]
    public void What_lay_on_a_thing_that_has_gone_in_the_meantime_falls_when_it_is_there_again(string gone, bool moved, bool saved)
    {
        game.Add("table", new(0, 0, -1));
        string[] bags = [.. Enumerable.Range(1, 3).Select(high =>
        {
            string bag = game.Things.Put("bag", Cottage.Spot(new(0, .3f + high * .55f, -1), 0));
            game.Step(20);
            return bag;
        })];
        Assert.Equal([.8f, 1.1f, 1.4f], bags.Select(bag => MathF.Round(Where(bag).Y, 1)));
        Assert.Equal(["table", bags[0], bags[1]], game.Changed.Select(one => one.On));
        game.Things.Leave("table");
        game.Village.Grounds[Hamlet.Gate] = Ground.Elsewhere;
        game.Step(5);
        if (moved) Assert.True(game.Things.Move(gone, Cottage.Spot(new(9, 0, 9), 0)));
        else game.Things.Remove(gone);

        Cottage later = game;
        if (saved)
        {
            later = new();
            later.Village.Walls.AddRange(game.Village.Walls);
            later.Things.Restore(JsonSerializer.Deserialize<ThingsState>(JsonSerializer.Serialize(game.Things.Read(), Points), Points)!);
        }
        later.Village.Grounds.Clear();
        later.Add("table", new(0, 0, -1));
        later.Step(40);
        float floor = gone == "table" ? 0 : .8f;
        string[] left = [.. bags.Where(bag => bag != gone)];
        Assert.Equal(left.Select((_, high) => MathF.Round(floor + high * .3f, 1)), left.Select(bag => MathF.Round(Where(later, bag).Y, 1)));
        Assert.All(left, bag => Assert.Equal(-1, Where(later, bag).Z));
        Assert.Empty(later.Warned);
    }

    /// <summary>A bag lay on another over the edge of a place, and that place begins anew without the other.</summary>
    [Fact]
    public void What_lay_on_a_thing_that_is_forgotten_falls_when_it_is_there_again()
    {
        string low = game.Things.Put("bag", Cottage.Spot(new(0, .5f, -1), 0));
        game.Step(20);
        string high = game.Things.Put("bag", new Spot(Hamlet.Mill, new(0, .8f, -1)));
        game.Step(20);
        Assert.Equal((0, .3f), (Where(low).Y, MathF.Round(Where(high).Y, 1)));
        game.Village.Grounds[Hamlet.Gate] = game.Village.Grounds[Hamlet.Mill] = Ground.Elsewhere;
        game.Step(5);
        game.Things.Forget(Hamlet.Gate);
        Assert.Equal([high], game.Things.Lying);
        game.Village.Grounds.Clear();
        game.Step(20);
        Assert.Equal(0, Where(high).Y);
    }

    /// <summary>A place has a crate a hand above its floor, and it settles there each time. What lies on it stays on it.</summary>
    [Fact]
    public void What_lay_on_a_thing_that_settles_again_lies_on_it_again()
    {
        void Crate() => game.Add("crate", new(0, .1f, -1), Cottage.Box, 0, new Loose());
        Crate();
        game.Step(20);
        string bag = game.Things.Put("bag", Cottage.Spot(new(0, 1, -1), 0));
        game.Step(20);
        Assert.Equal(.8f, Where(bag).Y, .001f);
        game.Things.Leave("crate");
        game.Village.Grounds[Hamlet.Gate] = Ground.Elsewhere;
        game.Step(5);
        game.Village.Grounds.Clear();
        Crate();
        game.Step(40);
        Assert.Equal((0, .8f), (Where("crate").Y, Where(bag).Y));
    }

    /// <summary>A thing of one place may have been taken to another. It is there, and not where its place has it.</summary>
    [Fact]
    public void A_thing_that_was_moved_to_another_place_is_there_and_not_at_home()
    {
        game.Village.Grounds[Hamlet.Mill] = Ground.Elsewhere;
        game.Add("sword", new(0, 0, -1), Cottage.Bag, 0);
        Assert.True(game.Things.Move("sword", new Spot(Hamlet.Mill, new(4, 0, 0))));
        Assert.False(game.Uses.TryGet("sword", out _));
        Assert.False(game.Add("sword", new(0, 0, -1), Cottage.Bag, 0));
        Assert.Equal(["sword"], game.Things.MovedTo(Hamlet.Mill));
        Assert.Empty(game.Things.MovedTo(Hamlet.Gate));

        game.Village.Grounds.Clear();
        Assert.True(game.Things.Add("sword", new Spot(Hamlet.Mill, default), Cottage.Bag, _ => { }));
        Assert.Equal(new Vector3(4, 0, 0), Where("sword"));
        // At home it is missed, and that is nothing to warn of.
        Assert.False(game.Add("sword", new(0, 0, -1), Cottage.Bag, 0));
        Assert.Empty(game.Warned);
        // One that nobody has seen yet can be moved as well.
        Assert.True(game.Things.Move("ring", Cottage.Spot(new(1, 0, 0), 0)));
        game.Add("ring", new(9, 0, 9), Cottage.Bag, 0);
        Assert.Equal(new Vector3(1, 0, 0), Where("ring"));
    }

    [Fact]
    public void A_kind_that_can_no_longer_be_made_is_left_out_once_and_stays_in_the_save()
    {
        game.Made = (kind, thing) => kind == "bag" ? Cottage.Bag : throw new InvalidOperationException($"nobody knows what a {kind} is");
        string relic = game.Things.Put("relic", Cottage.Spot(default, 0)), bag = game.Things.Put("bag", Cottage.Spot(default, 0));
        game.Step(50);
        Assert.Contains("nobody knows what a relic is", Assert.Single(game.Warned));
        Assert.Equal((1, new[] { bag, relic }), (game.Things.Count, game.Changed.Select(one => one.Id).ToArray()), (one, other) => one.Item1 == other.Item1 && one.Item2.SequenceEqual(other.Item2));
        Assert.False(game.Add("bag#77", default, Cottage.Bag, 0));
    }

    /// <summary>A thousand things lie still, and a step costs no more than for none.</summary>
    [Fact]
    public void What_lies_still_allocates_nothing()
    {
        for (int i = 0; i < 1000; i++) game.Things.Put("bag", Cottage.Spot(new(i % 40, 0, -i / 40), 0));
        game.Step(20);
        long least = long.MaxValue;
        for (int i = 0; i < 5; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int step = 0; step < 50; step++) game.Things.Step(Cottage.Seconds);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
    }
}
