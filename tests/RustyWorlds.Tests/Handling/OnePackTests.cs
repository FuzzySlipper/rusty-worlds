using System.Numerics;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace RustyWorlds.Tests.Handling;

/// <summary>
/// The pack is one: every place takes a pile and a single thing alike, whatever lies in it (Patch, on the pack in the street: "the bottom 4
/// rows and the rest as two different inventory"). And whatever is opened beside it has places too.
/// </summary>
public sealed class OnePackTests
{
    private static readonly Vector3 Before = new(0, 0, -1);
    private readonly Cottage game = new();
    private readonly Larder larder;

    public OnePackTests()
    {
        game.Village.Walls.Add((new(-30, -1, -30), new(30, 0, 30)));
        larder = game.Larder;
    }

    private Search Search => game.Search;
    private static string Laid(IEnumerable<Lot?> places) => string.Join(" | ", places.Select(there => there is Lot lot ? lot.Unique is null ? $"{lot.Item.Value} {lot.Count}" : lot.Item.Value : "-"));
    private static string Laid(SearchSide side) => Laid(side.Places.Select(there => there?.Lot));

    private void Open(string thing, HoldsThings holds)
    {
        game.Add(thing, Before, holds);
        Assert.Null(game.Uses.Begin(game.Player, thing, "search"));
    }

    private void Drag(bool own, int from, bool toOwn, int to, bool half = false)
    {
        Search.Choose(own, from);
        Assert.Null(Search.PickUp(half));
        Assert.Null(Search.WhyNotThere(toOwn, to));
        Search.Choose(toOwn, to);
        Assert.Null(Search.PutDown());
    }

    /// <summary>From every place to every other: a pile and a single thing go there, and change places with whatever lies there.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Everything_goes_from_every_place_to_every_other(bool slots)
    {
        Larder.Pack pack = larder.PackFor(game.Player, 1000, slots ? 9 : 0, new PackLayout(3, 9) { SortsFrom = 3 });
        larder.Put(pack, Larder.Hammer, 1);
        larder.Put(pack, Larder.Apple, 5);
        larder.Put(pack, Larder.Book, 1);
        larder.Put(pack, Larder.Coin, 3);
        Search.ShowPack();
        for (int from = 0; from < 9; from++)
            for (int to = 0; to < 9; to++)
            {
                string?[] was = [.. Search.Mine.Places.Take(9).Select(there => there?.Name)];
                if (from == to || was[from] is null) continue;
                Drag(own: true, from, toOwn: true, to);
                string?[] now = [.. Search.Mine.Places.Take(9).Select(there => there?.Name)];
                (was[from], was[to]) = (was[to], was[from]);
                Assert.Equal(was, now);
            }
        Assert.Equal(["apple", "book", "coin", "hammer"], Search.Mine.Places.OfType<SearchLine>().Select(line => line.Name).Order());
        Assert.Equal(9, Search.Mine.Places.Count);
    }

    [Fact]
    public void Half_a_pile_goes_to_any_place_but_onto_something_else()
    {
        Larder.Pack pack = larder.PackFor(game.Player, 1000, 6, new PackLayout(3));
        larder.Put(pack, Larder.Apple, 8);
        larder.Put(pack, Larder.Hammer, 1);
        Search.ShowPack();
        Assert.Equal("apple 8 | hammer | - | - | - | -", Laid(Search.Mine));
        Drag(true, 0, true, 5, half: true);
        Drag(true, 5, true, 2, half: true);
        Assert.Equal("apple 4 | hammer | apple 2 | - | - | apple 2", Laid(Search.Mine));
        Search.Choose(true, 0);
        Search.PickUp(half: true);
        Assert.Equal("Something else lies there.", Search.WhyNotThere(ofOwn: true, 1));
        Search.LetGo();
        // One more goes onto a pile wherever that lies, and what is new fills the piles there are before it takes a place.
        Drag(true, 5, true, 0);
        larder.Put(pack, Larder.Apple, 6);
        Search.Update();
        Assert.Equal("apple 10 | hammer | apple 4 | - | - | -", Laid(Search.Mine));
        larder.Put(pack, Larder.Book, 1);
        larder.Put(pack, Larder.Coin, 1);
        larder.Put(pack, Larder.Apple, 7);
        Search.Update();
        Assert.Equal("apple 10 | hammer | apple 10 | coin 1 | apple 1 | book", Laid(Search.Mine));
    }

    /// <summary>In a pack with slots a single thing takes one, so that it is full when it looks full, and nothing goes where the thing lies.</summary>
    [Fact]
    public void When_the_places_are_full_nothing_more_fits()
    {
        Larder.Pack pack = larder.PackFor(game.Player, 1000, 4, new PackLayout(2));
        larder.Put(pack, Larder.Hammer, 1);
        larder.Put(pack, Larder.Book, 1);
        larder.Put(pack, Larder.Apple, 9);
        Open("chest", larder.Placed((Larder.Coin, 5), (Larder.Torch, 2), (Larder.Apple, 3), (Larder.Drug, 1)));
        Assert.Null(game.Ask(new("take", "coin")));
        Assert.Equal("hammer | book | apple 9 | coin 5", Laid([.. pack.Its!.Places.OrderBy(there => there!.Value.Item.Value switch { "hammer" => 0, "book" => 1, "apple" => 2, _ => 3 })]));
        Assert.Equal("You have no room for it.", game.Ask(new("take", "torch"))?.Why);
        Assert.Equal("You have no room for it.", game.Ask(new("take", "drug"))?.Why);
        // One apple still goes onto its pile.
        Assert.Null(game.Ask(new("take", "apple")));
        Assert.Equal(10ul, larder.Lot(pack, "apple").Count);
        Assert.Contains("apple 2", Laid(Search.Open));
        Assert.Equal(4, pack.Its.Places.Count);
        // As much as fits of everything, and once the book is away, one thing more.
        Search.Choose(true, pack.Its.Places.ToList().FindIndex(there => there?.Item == Larder.Book.Id));
        Assert.Null(Search.Do());
        Assert.Null(game.Ask(new("take", "all")));
        Assert.DoesNotContain(null, pack.Its.Places);
        Assert.Equal(4, pack.Its.Lots.Count);
    }

    /// <summary>What the game puts there past the slots is shown all the same, and gets a place as soon as there is one.</summary>
    [Fact]
    public void What_is_too_much_waits_behind_the_places()
    {
        Larder.Pack pack = larder.PackFor(game.Player, 1000, 3, new PackLayout(3));
        larder.Put(pack, Larder.Apple, 9);
        larder.Put(pack, Larder.Coin, 9);
        larder.Put(pack, Larder.Hammer, 1);
        larder.Put(pack, Larder.Book, 1);
        Search.ShowPack();
        Assert.Equal("apple 9 | coin 9 | hammer | book", Laid(Search.Mine));
        Search.Choose(true, 0);
        Search.PickUp();
        Assert.Equal("It has no place there.", Search.WhyNotThere(ofOwn: true, 3));
        Search.LetGo();
        Search.Choose(true, 3);
        Search.PickUp();
        // Apples can't wait there in its stead, and another single thing can't either.
        Assert.Equal("Something else lies there.", Search.WhyNotThere(ofOwn: true, 0));
        Search.LetGo();
        Search.Sort();
        Assert.Equal(["apple", "book", "coin", "hammer"], Search.Mine.Places.Select(there => there!.Value.Name).Order());
        Assert.True(game.Contents.UseUp(game.Player, new(larder.Lot(pack, "coin"))));
        Search.Update();
        Assert.DoesNotContain(null, Search.Mine.Places);
        Assert.Equal(3, Search.Mine.Places.Count);
    }

    /// <summary>However it is mixed up, every thing lies in one place, none is lost, and sorting comes to the same.</summary>
    [Fact]
    public void Whatever_is_done_nothing_is_lost_and_nothing_lies_on_another()
    {
        string? sorted = null;
        for (int seed = 0; seed < 60; seed++)
        {
            Cottage one = new();
            Larder.Pack pack = one.Larder.PackFor(one.Player, 1000, 12, new PackLayout(4) { SortsFrom = seed % 2 * 4 });
            foreach ((ItemDefinition item, ulong count) in ((ItemDefinition, ulong)[])[(Larder.Apple, 10), (Larder.Hammer, 1), (Larder.Torch, 5), (Larder.Book, 1), (Larder.Coin, 30), (Larder.Drug, 1)])
                one.Larder.Put(pack, item, count);
            Random random = new(seed);
            for (int i = 0; i < 40; i++)
            {
                HoldsThings its = pack.Its!;
                Lot lot = its.Lots[random.Next(its.Lots.Count)];
                ulong many = (ulong)random.Next(1, (int)lot.Count + 1);
                int place = random.Next(12);
                Lot? there = its.Places[place];
                string? why = one.Contents.Arrange(lot, many, place);
                // Only some of a pile doesn't go onto something else.
                if (why is not null) Assert.True(many < lot.Count && there is Lot other && other.Item != lot.Item, $"{seed}: {why}");
                Assert.Equal(12, its.Places.Count);
                Assert.Equal(its.Lots.Count, its.Places.Count(there => there is not null));
                Assert.Equal(48, its.Lots.Sum(one => (long)one.Count));
                if (why is null && many == lot.Count) Assert.Equal(lot.Item, its.Places[place]!.Value.Item);
            }
            one.Contents.Sort(pack.Its!);
            Assert.Equal(48, pack.Its!.Lots.Sum(one => (long)one.Count));
            if (seed % 2 == 0) Assert.Equal(sorted ??= Laid(pack.Its.Places), Laid(pack.Its.Places));
        }
        Assert.Equal("apple 10 | book | coin 30 | drug | hammer | torch 5 | - | - | - | - | - | -", sorted);
    }

    /// <summary>A chest has places when the game says nothing: from it and to it, onto a pile, half of one, and within it.</summary>
    [Fact]
    public void What_is_opened_beside_the_pack_has_places_too()
    {
        larder.PackFor(game.Player, 1000, 6, new PackLayout(3));
        Open("chest", larder.Placed((Larder.Apple, 6), (Larder.Coin, 5), (Larder.Hammer, 1)));
        Assert.Equal(("apple 6 | coin 5 | hammer | - | - | - | - | - | - | - | - | -", 4), (Laid(Search.Open), Search.Open.Columns));
        Drag(own: false, 0, toOwn: true, 4, half: true);
        Drag(own: false, 2, toOwn: true, 0);
        Assert.Equal(("- | coin 5", "hammer | - | - | - | apple 3 | -"), (string.Join(" | ", Laid(Search.Open).Split(" | ").Skip(2).Take(1).Append("coin 5")), Laid(Search.Mine)));
        Drag(own: true, 0, toOwn: false, 9);
        Drag(own: true, 4, toOwn: false, 0);
        Drag(own: false, 1, toOwn: false, 6);
        Assert.Equal(("apple 6 | - | - | - | - | - | coin 5 | - | - | hammer | - | -", "- | - | - | - | - | -"), (Laid(Search.Open), Laid(Search.Mine)));
        Assert.Null(Search.Sort());
        Assert.Equal("apple 6 | coin 5 | hammer | - | - | - | - | - | - | - | - | -", Laid(Search.Open));
    }

    /// <summary>With something in the hand the key for the other side goes to where it can be put.</summary>
    [Fact]
    public void Whoever_carries_something_over_comes_to_a_place_that_takes_it()
    {
        Larder.Pack pack = larder.PackFor(game.Player, 1000, 6, new PackLayout(3));
        larder.Put(pack, Larder.Hammer, 1);
        larder.Put(pack, Larder.Coin, 3);
        Open("chest", larder.Placed((Larder.Apple, 6), (Larder.Coin, 5)));
        Assert.Null(Search.PickUp());
        Search.Turn();
        Assert.Equal((true, 2), (Search.OnOwn, Search.Chosen));
        Assert.Null(Search.PutDown());
        Search.Choose(false, 1);
        Assert.Null(Search.PickUp());
        Search.Turn();
        Assert.Equal((true, 0), (Search.OnOwn, Search.Chosen));
        Assert.Null(Search.PutDown());
        Assert.Equal("coin 8 | hammer | apple 6 | - | - | -", Laid(Search.Mine));
    }

    /// <summary>Whoever takes one thing after the other with the key goes on to the next, and everything is still one press away.</summary>
    [Fact]
    public void Taking_goes_on_with_the_next_and_everything_is_offered_in_a_free_place()
    {
        larder.PackFor(game.Player, 1000, 6, new PackLayout(3));
        Open("chest", larder.Placed((Larder.Apple, 6), (Larder.Coin, 5), (Larder.Hammer, 1)));
        Drag(own: false, 0, toOwn: false, 5);
        Search.Close();
        Assert.Null(game.Uses.Begin(game.Player, "chest", "search"));
        Assert.Equal((false, 1), (Search.OnOwn, Search.Chosen));
        Assert.Null(Search.Do());
        Assert.Equal((false, 2), (Search.OnOwn, Search.Chosen));
        Search.Choose(false, 0);
        Assert.Equal(["Take everything"], Search.Offered.Select(use => use.Words));
        Assert.True(Search.MeansAll);
        Assert.Null(Search.Do());
        Assert.Equal("coin 5 | hammer | apple 6", string.Join(" | ", Laid(Search.Mine).Split(" | ").Where(there => there != "-").OrderBy(there => there switch { "coin 5" => 0, "hammer" => 1, _ => 2 })));
        // In a free place of their own nothing is offered, or a tap would put everything in.
        Search.Choose(true, 5);
        Assert.Empty(Search.Offered);
    }

    /// <summary>Where things lie in a chest is saved with it, also when a quest changes it in the meantime, and a filled one that nobody opened says nothing.</summary>
    [Fact]
    public void Where_things_lie_in_a_chest_is_saved()
    {
        larder.PackFor(game.Player, 1000, 6, new PackLayout(3));
        Open("chest", larder.Placed((Larder.Apple, 6), (Larder.Coin, 5), (Larder.Hammer, 1)));
        Assert.True(game.Contents.TryGet("chest", out HoldsThings? chest));
        string plain = chest.Read()!;
        Assert.DoesNotContain("@", plain);
        Drag(own: false, 0, toOwn: false, 7);
        Drag(own: false, 2, toOwn: false, 0);
        string kept = chest.Read()!, laid = Laid(chest.Places);
        Assert.Contains("@", kept);
        chest.Restore(kept);
        Assert.Equal(laid, Laid(chest.Places));
        Assert.Equal(kept, chest.Read());
        chest.Restore(plain);
        Assert.Equal("apple 6 | coin 5 | hammer | - | - | - | - | - | - | - | - | -", Laid(chest.Places));
        // Somebody looks through everything there is, a quest puts something in and takes something out while nobody is there, and the rest lies as before.
        chest.Restore(kept);
        Assert.Contains(game.Contents.Find(_ => true), one => one.Thing == "chest");
        Assert.Equal(laid, Laid(chest.Places));
        game.Things.Leave("chest");
        Assert.True(game.Contents.Change("chest", (edit, its) =>
        {
            Assert.True(edit.Use(its, Larder.Coin.Id, 5));
            larder.Put(edit, its, Larder.Torch, 2);
            larder.Put(edit, its, Larder.Book, 1);
        }));
        game.Add("chest", Before, larder.Placed());
        Assert.True(game.Contents.TryGet("chest", out chest));
        Assert.Equal("hammer | torch 2 | book | - | - | - | - | apple 6 | - | - | - | -", Laid(chest.Places));
    }

    /// <summary>A quest takes the last thing out of a chest while nobody is there, or all but one, wherever somebody had put them. It stays empty, and is opened like any other.</summary>
    [Fact]
    public void A_chest_that_was_put_in_order_can_be_emptied_while_nobody_is_there()
    {
        larder.PackFor(game.Player, 1000, 6, new PackLayout(3));
        Open("chest", larder.Placed((Larder.Apple, 6), (Larder.Hammer, 1)));
        Drag(own: false, 0, toOwn: false, 7);
        Drag(own: false, 1, toOwn: false, 3);
        foreach ((string left, Action<ContainerEdit, Container> takes) in ((string, Action<ContainerEdit, Container>)[])
            [("- | - | - | hammer | - | - | - | - | - | - | - | -", (edit, its) => Assert.True(edit.Use(its, Larder.Apple.Id, 6))), ("- | - | - | - | - | - | - | - | - | - | - | -", (edit, its) => edit.Empty(its))])
        {
            game.Things.Leave("chest");
            Assert.True(game.Contents.Change("chest", takes));
            game.Add("chest", Before, larder.Placed((Larder.Apple, 6), (Larder.Hammer, 1)));
            Assert.True(game.Contents.TryGet("chest", out HoldsThings? chest));
            Assert.Null(game.Uses.Begin(game.Player, "chest", "search"));
            Assert.Equal(left, Laid(chest.Places));
        }
    }

    /// <summary>A game can still have a list, and what only gives things away has no more rows than it needs.</summary>
    [Fact]
    public void A_game_can_have_it_as_a_list_or_smaller()
    {
        Open("chest", larder.Chest((Larder.Apple, 6)));
        Assert.Equal((false, 1), (Search.Open.HasPlaces, Search.Open.Places.Count));
        Open("shelf", new HoldsThings(game.Contents) { Look = Larder.Look, TakesIn = false, Fills = filling => larder.Put(filling, (Larder.Apple, 6), (Larder.Coin, 1)) });
        Assert.Equal((true, 4), (Search.Open.HasPlaces, Search.Open.Places.Count));
    }
}
