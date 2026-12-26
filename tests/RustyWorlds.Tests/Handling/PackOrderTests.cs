using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace RustyWorlds.Tests.Handling;

/// <summary>What docs/screens.md says of the pack with places: moving round, picking up and putting down, and sorting.</summary>
public sealed class PackOrderTests
{
    private static readonly Vector3 Before = new(0, 0, -1);
    private readonly Cottage game = new();
    private readonly Larder larder;

    public PackOrderTests()
    {
        game.Village.Walls.Add((new(-30, -1, -30), new(30, 0, 30)));
        larder = game.Larder;
    }

    private Search Search => game.Search;

    /// <summary>A pack of six places in rows of three, and one in which only the weight counts.</summary>
    private Larder.Pack Six() => larder.PackFor(game.Player, 100, 6, new PackLayout(3));
    private Larder.Pack Weighs() => larder.PackFor(game.Player, 100, layout: new PackLayout(3, 6));

    /// <summary>What lies where, such as "apple 3 | - | coin 5".</summary>
    private static string Laid(SearchSide side) => string.Join(" | ", side.Places.Select(there => there is SearchLine line ? line.Lot.Unique is null ? $"{line.Name} {line.Lot.Count}" : line.Name : "-"));

    private void Chest(params (Rusty.Engine.Mechanics.ItemDefinition, ulong)[] first)
    {
        game.Add("chest", Before, larder.Chest(first));
        Assert.Null(game.Uses.Begin(game.Player, "chest", "search"));
    }

    private void At(bool own, int place) => Search.Choose(own, place);

    [Fact]
    public void Down_leads_to_the_place_beneath_and_the_side_to_the_other_side()
    {
        Six();
        Chest((Larder.Apple, 3), (Larder.Coin, 5), (Larder.Torch, 1));
        Assert.Equal((false, 0), (Search.OnOwn, Search.Chosen));
        string way = "";
        foreach ((int right, int down) in ((int, int)[])[(0, 1), (0, 1), (1, 0), (1, 0), (0, -1), (0, -1), (1, 0), (1, 0), (-1, 0), (-1, 0), (-1, 0), (-1, 0)])
        {
            Search.Go(right, down);
            way += $"{(Search.OnOwn ? "own" : "in")} {Search.Chosen}, ";
        }
        // Up from the first row leads round to the last. To the right of their pack there is nothing further.
        Assert.Equal("in 1, in 2, own 3, own 4, own 1, own 4, own 5, own 5, own 4, own 3, in 1, in 1, ", way);
    }

    [Fact]
    public void Whoever_holds_the_key_stops_at_the_ends()
    {
        Six();
        Chest((Larder.Apple, 3), (Larder.Coin, 5));
        for (int i = 0; i < 5; i++) Search.Go(0, 1, goesOn: true);
        Assert.Equal((false, 1), (Search.OnOwn, Search.Chosen));
        Search.Go(1, 0, goesOn: true);
        Assert.False(Search.OnOwn);
        Search.Go(0, 1);
        Assert.Equal(0, Search.Chosen);
        At(own: true, 1);
        for (int i = 0; i < 5; i++) Search.Go(0, 1, goesOn: true);
        Assert.Equal(4, Search.Chosen);
    }

    /// <summary>Into a free place, onto the same, in exchange with something else, and half of it.</summary>
    [Fact]
    public void What_is_picked_up_lies_where_it_is_put_down()
    {
        Larder.Pack pack = Six();
        larder.Put(pack, Larder.Apple, 5);
        larder.Put(pack, Larder.Coin, 7);
        Assert.Null(Search.ShowPack());
        Assert.Equal("apple 5 | coin 7 | - | - | - | -", Laid(Search.Mine));

        Assert.Null(Search.PickUp());
        Assert.Equal(("apple", 5ul), (Search.Carried?.Item.Value, Search.Many));
        Assert.Equal("apple 5 | coin 7 | - | - | - | -", Laid(Search.Mine));
        Search.Go(0, 1);
        Assert.Null(Search.PutDown());
        Assert.Equal((null, "- | coin 7 | - | apple 5 | - | -", 3), (Search.Carried, Laid(Search.Mine), Search.Chosen));

        // Half of five is three. The key that does what is chosen puts it down as well.
        Assert.Null(Search.PickUp(half: true));
        Assert.Equal(3ul, Search.Many);
        Search.More(-1);
        Search.Go(1, 0);
        Assert.Null(Search.Do());
        Assert.Equal("- | coin 7 | - | apple 3 | apple 2 | -", Laid(Search.Mine));

        // Two things change places, but some of a pile doesn't with anything.
        Assert.Null(Search.PickUp());
        Search.Go(0, -1);
        Assert.Null(Search.WhyNotThere(ofOwn: true, 1));
        Assert.Null(Search.PutDown());
        Assert.Equal("- | apple 2 | - | apple 3 | coin 7 | -", Laid(Search.Mine));
        At(own: true, 4);
        Search.More(-1);
        Search.PickUp();
        Assert.Equal((6ul, "Something else lies there.", (string?)null), (Search.Many, Search.WhyNotThere(ofOwn: true, 1), Search.WhyNotThere(ofOwn: true, 5)));
        At(own: true, 1);
        Assert.Equal("Something else lies there.", Search.PutDown()?.Why);
        Assert.Equal((6ul, "coin"), (Search.Many, Search.Carried?.Item.Value));

        // Going back lets go first and then closes.
        Search.Back();
        Assert.Equal((null, true), (Search.Carried, Search.IsOpen));
        Assert.Equal("- | apple 2 | - | apple 3 | coin 7 | -", Laid(Search.Mine));
        Search.Back();
        Assert.False(Search.IsOpen);

        // Piles of the same join.
        Search.ShowPack();
        At(own: true, 3);
        Search.PickUp();
        At(own: true, 1);
        Search.PutDown();
        Assert.Equal("- | apple 5 | - | - | coin 7 | -", Laid(Search.Mine));
        Assert.Empty(game.Asks);
    }

    /// <summary>Over to the other side it is the use that the key and a typed word ask for, but into the place they mean.</summary>
    [Fact]
    public void Across_it_is_taken_and_put_in_like_everything_else()
    {
        Larder.Pack pack = Six();
        larder.Put(pack, Larder.Torch, 2);
        Chest((Larder.Apple, 6), (Larder.Hammer, 1));
        Search.PickUp(half: true);
        Assert.Equal(("Something else lies there.", null), (Search.WhyNotThere(ofOwn: true, 0), Search.WhyNotThere(ofOwn: true, 4)));
        At(own: true, 4);
        Assert.Equal("Take", Search.Offered[Search.Doing].Words);
        Assert.Null(Search.Do());
        Assert.Equal((new Asked("take", "apple", 3), null, "torch 2 | - | - | - | apple 3 | -", "apple 3 | hammer"), (game.Asks[^1], Search.Carried, Laid(Search.Mine), Laid(Search.Open)));

        // Onto the same, and of what is in two piles the one that was picked up goes.
        At(own: false, 0);
        Search.PickUp();
        Search.More(-1);
        At(own: true, 4);
        Search.PutDown();
        Assert.Equal(("torch 2 | - | - | - | apple 5 | -", "apple 1 | hammer"), (Laid(Search.Mine), Laid(Search.Open)));
        larder.Put(pack, Larder.Apple, 6);
        Search.Update();
        Assert.Equal("torch 2 | apple 1 | - | - | apple 10 | -", Laid(Search.Mine));
        At(own: true, 1);
        Search.PickUp();
        At(own: false, 0);
        Assert.Null(Search.PutDown());
        Assert.Equal((new Asked("put", "apple", 1), "torch 2 | - | - | - | apple 10 | -"), (game.Asks[^1], Laid(Search.Mine)));

        // A single thing takes no slot, so it lies after them.
        At(own: false, 1);
        Search.PickUp();
        At(own: true, 1);
        Assert.Equal(("It has no place there.", "It has no place there."), (Search.WhyNotThere(ofOwn: true, 1), Search.PutDown()?.Why));
        Assert.NotNull(Search.Carried);
        Search.LetGo();
        At(own: false, 1);
        Assert.Null(Search.Do());
        Assert.Equal("torch 2 | - | - | - | apple 10 | - | hammer | - | -", Laid(Search.Mine));
    }

    [Fact]
    public void What_is_too_heavy_is_said_at_every_place_before_they_put_it_down()
    {
        Larder.Pack pack = Six();
        Chest((Larder.Anvil, 1));
        pack.Carries = 20;
        Search.PickUp();
        Assert.All(Enumerable.Range(0, 6), place => Assert.Equal("You can't carry any more.", Search.WhyNotThere(ofOwn: true, place)));
        At(own: true, 2);
        Assert.Equal("You can't carry any more.", Search.PutDown()?.Why);
        Assert.Equal((1ul, "- | - | - | - | - | -"), (Search.Many, Laid(Search.Mine)));
    }

    /// <summary>It lies where it was until it is put down, so nothing can get lost with it.</summary>
    [Fact]
    public void They_carry_it_only_as_long_as_it_is_there()
    {
        Larder.Pack pack = Six();
        larder.Put(pack, Larder.Apple, 5);
        Chest((Larder.Coin, 5));
        At(own: true, 0);
        Search.PickUp();
        At(own: false, 0);
        // Somebody else takes three of them, and then the others.
        Assert.True(game.Contents.UseUp(game.Player, new(larder.Lot(pack, "apple"), 3)));
        Search.Update();
        Assert.Equal(2ul, Search.Many);
        Assert.True(game.Contents.UseUp(game.Player, new(larder.Lot(pack, "apple"), 2)));
        Search.Update();
        Assert.Equal((null, "coin 5", 0), (Search.Carried, Laid(Search.Open), Search.Chosen));
        At(own: false, 0);
        Search.PickUp();
        Search.Close();
        Search.ShowPack();
        Assert.Null(Search.Carried);
    }

    /// <summary>A pointer says what it saw, and nothing is done to what has come there since.</summary>
    [Fact]
    public void A_click_means_the_thing_and_not_only_its_place()
    {
        Larder.Pack pack = Six();
        larder.Put(pack, Larder.Apple, 5);
        larder.Put(pack, Larder.Coin, 5);
        Search.ShowPack();
        string apple = Search.Mine.Places[0]!.Value.Lot.Key;
        Assert.Null(Search.Point(ofOwn: true, 1, Search.Mine.Places[1]!.Value.Lot.Key));
        Assert.Null(Search.Point(ofOwn: true, 2, null));
        Assert.Equal(2, Search.Chosen);
        Assert.Equal(RefusalKind.Changed, Search.Point(ofOwn: true, 1, apple)?.Kind);
        Assert.Equal(RefusalKind.Changed, Search.Point(ofOwn: true, 0, null)?.Kind);
        Assert.Equal(RefusalKind.Changed, Search.Point(ofOwn: true, 60, null)?.Kind);
        Assert.Equal(RefusalKind.Changed, Search.Point(ofOwn: false, 0, null)?.Kind);
        Assert.Equal(2, Search.Chosen);
        // A second click on the same leaves how many they mean.
        Search.Point(ofOwn: true, 0, apple);
        Search.More(-2);
        Search.Point(ofOwn: true, 0, apple);
        Assert.Equal(3ul, Search.Many);
        Search.Close();
        Assert.Equal(RefusalKind.Changed, Search.Point(ofOwn: true, 0, apple)?.Kind);
    }

    /// <summary>A slot has the same stack's name whatever lies in it, also when that is the same kind of thing and somebody else's.</summary>
    [Fact]
    public void A_click_never_means_what_has_come_into_the_same_slot()
    {
        Larder.Pack pack = Six();
        larder.Put(pack, Larder.Apple, 5);
        larder.Put(pack, Larder.Coin, 5);
        Search.ShowPack();
        string apple = Search.Mine.Places[0]!.Value.Lot.Key;
        Assert.Null(game.Contents.Arrange(Search.Mine.Places[0]!.Value.Lot, 5, 1));
        Assert.Equal(RefusalKind.Changed, Search.Point(ofOwn: true, 0, apple)?.Kind);
        Assert.Equal("coin 5 | apple 5 | - | - | - | -", Laid(Search.Mine));
        Lot now = Search.Mine.Places[0]!.Value.Lot;
        string coin = now.Key;
        larder.Marks.Set(new StackPlace(now.In, now.Stack!), new Mark(Owner.Of("shop"), Leave.No));
        Assert.Equal(RefusalKind.Changed, Search.Point(ofOwn: true, 0, coin)?.Kind);
        Assert.Null(Search.Carried);
    }

    /// <summary>What is sold goes all together or not at all, so no place lights up that would only take some of it.</summary>
    [Fact]
    public void A_place_that_takes_only_some_refuses_what_is_handed_over()
    {
        Larder.Pack pack = larder.PackFor(game.Player, 14, 6, new PackLayout(3));
        larder.Put(pack, Larder.Apple, 7);
        Verb sells = new("buy", "Buys it.") { Portions = true, HandsOver = true };
        bool sold = true;
        game.Arranged = (asking, uses) =>
        {
            if (asking.What is not Portion what || what.Of?.In == pack.Owner || !game.Contents.TryGet("chest", out HoldsThings? shelf)) return;
            for (int i = 0; sold && i < uses.Count; i++) if (uses[i].Verb.Name == "take") uses[i] = new(sells, "Buy") { WhyNot = game.Contents.WhyNot(asking, sells, shelf, pack.Its, what) };
        };
        Chest((Larder.Apple, 16));
        Assert.Equal([10ul, 6ul], Search.Inside.Select(line => line.Lot.Count));
        At(own: false, 1);
        Search.PickUp();
        At(own: true, 0);
        // Three more fit on the pile, and all six into a free place.
        Assert.Equal((6ul, "Not all of it fits there.", null), (Search.Many, Search.WhyNotThere(ofOwn: true, 0), Search.WhyNotThere(ofOwn: true, 3)));
        Assert.NotNull(Search.Offered[0].WhyNot);
        At(own: true, 3);
        Assert.Null(Search.Offered[0].WhyNot);
        Search.LetGo();
        At(own: false, 0);
        Search.PickUp();
        At(own: true, 3);
        // Seven of ten would find room by their weight, which is not all of them.
        Assert.Equal(10ul, Search.Many);
        Assert.All(Enumerable.Range(0, 6), place => Assert.NotNull(Search.WhyNotThere(ofOwn: true, place)));
        Assert.NotNull(Search.Offered[0].WhyNot);
        // What is only taken goes as far as it fits.
        sold = false;
        Search.Update();
        Assert.Equal((null, null, null), (Search.Offered[0].WhyNot, Search.WhyNotThere(ofOwn: true, 0), Search.WhyNotThere(ofOwn: true, 3)));
    }

    /// <summary>Where only the weight counts everything keeps its place, single things too, and there is another row when they are full.</summary>
    [Fact]
    public void Without_slots_places_only_keep_order()
    {
        Larder.Pack pack = Weighs();
        larder.Put(pack, Larder.Apple, 5);
        larder.Put(pack, Larder.Hammer, 1);
        larder.Put(pack, Larder.Coin, 5);
        Search.ShowPack();
        Assert.Equal("apple 5 | coin 5 | hammer | - | - | -", Laid(Search.Mine));
        At(own: true, 2);
        Search.PickUp();
        At(own: true, 5);
        Search.PutDown();
        Search.PickUp();
        At(own: true, 0);
        Search.PutDown();
        Assert.Equal("hammer | coin 5 | - | - | - | apple 5", Laid(Search.Mine));
        Search.Go(-1, 0);
        At(own: true, 1);
        Search.PickUp(half: true);
        At(own: true, 3);
        Search.PutDown();
        Assert.Equal("hammer | coin 2 | - | coin 3 | - | apple 5", Laid(Search.Mine));
        larder.Put(pack, Larder.Torch, 1);
        larder.Put(pack, Larder.Book, 1);
        Search.Update();
        Assert.Equal("hammer | coin 2 | torch 1 | coin 3 | book | apple 5 | - | - | -", Laid(Search.Mine));
        // What has gone leaves its place free, and nothing else moves up.
        game.Contents.UseUp(game.Player, new(larder.Lot(pack, "torch"), 1));
        Search.Update();
        Assert.Equal("hammer | coin 2 | - | coin 3 | book | apple 5", Laid(Search.Mine));
    }

    [Fact]
    public void Everything_lies_there_again_after_a_load()
    {
        Larder.Pack pack = Weighs();
        larder.Put(pack, Larder.Apple, 5);
        larder.Put(pack, Larder.Hammer, 1);
        larder.Put(pack, Larder.Coin, 5);
        Lot coin = pack.Its!.Lots.First(lot => lot.Item == Larder.Coin.Id);
        Assert.Null(game.Contents.Arrange(coin, 5, 5));
        Assert.Null(game.Contents.Arrange(pack.Its.Lots.First(lot => lot.Item == Larder.Hammer.Id), 1, 0));
        IReadOnlyList<int> saved = pack.Its.Layout!.Read(pack.Its);
        Cottage later = new();
        Larder.Pack other = later.Larder.PackFor(later.Player, 100, layout: new PackLayout(3, 6));
        later.Larder.Put(other, Larder.Apple, 5);
        later.Larder.Put(other, Larder.Hammer, 1);
        later.Larder.Put(other, Larder.Coin, 5);
        other.Its!.Layout!.Restore(other.Its, saved);
        Assert.Null(later.Search.ShowPack());
        Assert.Equal("hammer | - | apple 5 | - | - | coin 5", Laid(later.Search.Mine));
        // A save that makes no sense leaves nothing out.
        other.Its.Layout.Restore(other.Its, [4, 4, int.MaxValue]);
        later.Search.Update();
        Assert.Equal("coin 5 | - | hammer | - | apple 5 | -".Split(" | ").Order(), Laid(later.Search.Mine).Split(" | ").Order());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void One_press_sorts_it_and_joins_the_piles(bool slots)
    {
        Larder.Pack pack = larder.PackFor(game.Player, 200, slots ? 6 : 0, new PackLayout(3, 6) { SortsFrom = 1 });
        larder.Put(pack, Larder.Torch, 4);
        Search.ShowPack();
        larder.Put(pack, Larder.Coin, 9);
        larder.Put(pack, Larder.Apple, 10);
        larder.Put(pack, Larder.Apple, 2, by: "Mara");
        larder.Put(pack, Larder.Apple, 3);
        larder.Put(pack, Larder.Hammer, 1);
        // One of the coins lies further on.
        Assert.Null(game.Contents.Divide(larder.Lot(pack, "coin"), 1));
        Search.Update();
        At(own: true, 3);
        ulong carries = (ulong)pack.Its!.Lots.Sum(lot => (long)lot.Count);
        Assert.Null(Search.Sort());
        string[] laid = Laid(Search.Mine).Split(" | ");
        Assert.Equal(slots ? "torch 4 | apple 10 | apple 3 | apple-2 2 | coin 9 | - | hammer | - | -" : "torch 4 | apple 10 | apple 3 | apple-2 2 | coin 9 | hammer | - | - | -", string.Join(" | ", laid));
        Assert.Equal((3, carries), (Search.Chosen, (ulong)pack.Its.Lots.Sum(lot => (long)lot.Count)));
        Assert.Equal("Mara", larder.Makers.TryGet(new(pack.Owner, Search.Mine.Places[3]!.Value.Lot.Stack!), out string? by) ? by : null);
        string once = Laid(Search.Mine);
        Search.Sort();
        Assert.Equal(once, Laid(Search.Mine));
    }

    /// <summary>However it was mixed up, sorting it comes to the same, and nothing is lost by it.</summary>
    [Fact]
    public void Sorting_comes_to_the_same_from_any_order()
    {
        string? sorted = null;
        for (int seed = 0; seed < 40; seed++)
        {
            Cottage one = new();
            Larder.Pack pack = one.Larder.PackFor(one.Player, 1000, 12, new PackLayout(4));
            foreach ((Rusty.Engine.Mechanics.ItemDefinition item, ulong count, string? by) in ((Rusty.Engine.Mechanics.ItemDefinition, ulong, string?)[])[(Larder.Apple, 10, null), (Larder.Apple, 4, null), (Larder.Apple, 6, "Mara"), (Larder.Torch, 5, null), (Larder.Torch, 3, null), (Larder.Coin, 30, null)])
                one.Larder.Put(pack, item, count, by);
            Random random = new(seed);
            for (int i = 0; i < 25; i++)
            {
                Lot lot = pack.Its!.Lots[random.Next(pack.Its.Lots.Count)];
                one.Contents.Arrange(lot, (ulong)random.Next(1, (int)lot.Count + 1), random.Next(12));
            }
            Assert.Equal(58, pack.Its!.Lots.Sum(lot => (long)lot.Count));
            one.Contents.Sort(pack.Its);
            string laid = string.Join(" | ", pack.Its.Places.Select(there => there is Lot lot ? $"{lot.Item.Value} {lot.Count}" : "-"));
            Assert.Equal(sorted ??= laid, laid);
        }
        Assert.Equal("apple 10 | apple 6 | apple 4 | coin 30 | torch 5 | torch 3 | - | - | - | - | - | -", sorted);
    }

    [Fact]
    public void In_words_it_is_the_same_and_nothing_need_be_open()
    {
        Larder.Pack pack = Six();
        _ = new PackOrder(game.Actions, game.Typed, game.Contents, Search);
        larder.Put(pack, Larder.Apple, 5);
        larder.Put(pack, Larder.Coin, 7);
        Assert.Null(game.Ask(Asked.Read("move apple 4")!.Value));
        Assert.Equal("In your pack, by place: 2 coin 7, 4 apple 5.", game.Typed.Came);
        Assert.Null(game.Ask(Asked.Read("split coin 3")!.Value));
        Assert.Equal("In your pack, by place: 1 coin 3, 2 coin 4, 4 apple 5.", game.Typed.Came);
        Assert.Null(game.Ask(Asked.Read("move coin 4")!.Value));
        Assert.Null(game.Ask(Asked.Read("sort")!.Value));
        Assert.Equal(("In your pack, by place: 1 apple 5, 2 coin 7.", false), (game.Typed.Came, Search.IsOpen));
        Assert.Equal("It has no place there.", game.Ask(Asked.Read("move coin 9")!.Value)?.Why);
        Assert.Equal("There are 5 of it, and at least one has to stay.", game.Ask(Asked.Read("split apple 5")!.Value)?.Why);
        Assert.Equal("Say a whole number.", game.Ask(Asked.Read("split apple 1.5")!.Value)?.Why);
        Assert.Equal(RefusalKind.NothingByThatName, game.Ask(Asked.Read("move hammer 1")!.Value)?.Kind);
    }

    [Fact]
    public void A_list_has_its_order_and_takes_back_what_was_picked_up()
    {
        larder.PackFor(game.Player, 100);
        Chest((Larder.Apple, 5), (Larder.Coin, 5));
        Search.PickUp();
        Search.Go(0, 1);
        Assert.Null(Search.PutDown());
        Assert.Equal((null, "apple 5 | coin 5"), (Search.Carried, Laid(Search.Open)));
        Assert.Empty(game.Asks);
        // Into an empty list there is no line to stand on, and it is put in all the same.
        At(own: false, 0);
        Search.PickUp();
        Search.Go(1, 0);
        Assert.Equal((true, -1), (Search.OnOwn, Search.Chosen));
        Assert.Null(Search.PutDown());
        Assert.Equal(("coin 5", "apple 5"), (Laid(Search.Open), Laid(Search.Mine)));
        Assert.Equal("There are no places here to sort.", Search.Sort()?.Why);
    }

    /// <summary>What somebody would mind isn't done by putting it down in passing: the key has to be held for it, as everywhere, and over that very place.</summary>
    [Fact]
    public void Putting_down_what_somebody_would_mind_takes_a_long_press()
    {
        Six();
        game.Arranged = (asking, uses) =>
        {
            for (int i = 0; i < uses.Count; i++) if (uses[i].Verb.Name == "take") uses[i] = uses[i] with { Minded = true };
        };
        Chest((Larder.Apple, 6));
        Search.PickUp();
        At(own: true, 2);
        // Neither by the key that picks up and puts down, however often, nor by a tap of the one for using things.
        for (int i = 0; i < 2; i++) Assert.Equal(Search.HoldForIt, Search.PickUp()?.Why);
        Assert.Equal((Search.HoldForIt, "apple 6", 2), (Search.PutDown()?.Why, Laid(Search.Open), Search.Chosen));
        Assert.NotNull(Search.Carried);
        Assert.Null(game.Key.Update(true, 0));
        Assert.Contains("Hold the key", game.Key.Update(false, 0)?.Why);
        Assert.Equal("- | - | - | - | - | -", Laid(Search.Mine));
        // They move on with the key down.
        game.Key.Update(true, 0);
        Search.Go(0, 1);
        game.Key.Update(true, 10);
        Assert.NotNull(Search.Carried);
        game.Key.Update(false, 0);
        game.Key.Update(true, 0);
        Assert.Null(game.Key.Update(true, 10));
        Assert.Equal((null, "- | - | - | - | - | apple 6"), (Search.Carried, Laid(Search.Mine)));
    }
}
