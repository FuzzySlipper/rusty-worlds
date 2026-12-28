using System.Numerics;
using System.Text.Json;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Actors;

namespace RustyWorlds.Tests.Handling;

/// <summary>What docs/things.md says of searching and taking.</summary>
public sealed class SearchingTests
{
    private static readonly Vector3 Before = new(0, 0, -1);
    private readonly Cottage game = new();
    private readonly Larder larder;
    private readonly Larder.Pack pack;

    public SearchingTests()
    {
        game.Village.Walls.Add((new(-30, -1, -30), new(30, 0, 30)));
        larder = game.Larder;
        pack = larder.PackFor(game.Player);
        game.Made = (kind, thing) =>
        {
            thing.Give(larder.Bag()).Give(new Loose()).Give(new Called(Sort: kind));
            return Cottage.Bag;
        };
    }

    private Refusal? Do(string verb, string thing, Lot? lot = null, ulong? many = null) => Do(game.Player, verb, thing, lot, many);
    private Refusal? Do(ActorId who, string verb, string thing, Lot? lot = null, ulong? many = null) => game.Uses.Begin(who, thing, verb, lot is Lot some ? new Portion(some, many ?? some.Count) : null);
    private Handover Hands => game.All[^1].Hands!;

    /// <summary>What was made in a cottage that is there again after a save.</summary>
    private Cottage Loaded(Action<Cottage> furnish)
    {
        ThingsState saved = JsonSerializer.Deserialize<ThingsState>(JsonSerializer.Serialize(game.Things.Read(), new JsonSerializerOptions { IncludeFields = true }), new JsonSerializerOptions { IncludeFields = true })!;
        Cottage later = new();
        later.Village.Walls.AddRange(game.Village.Walls);
        later.Things.Restore(saved);
        later.Larder.PackFor(later.Player);
        furnish(later);
        return later;
    }

    /// <summary>Whoever looks for an apple, finds none and takes one of it takes nothing, and not all there is.</summary>
    [Fact]
    public void One_of_nothing_is_not_everything()
    {
        Assert.Throws<ArgumentException>(() => new Portion(null, 1));
        Assert.Equal((null, 0ul), (Portion.Everything.Of, Portion.Everything.Many));
    }

    [Fact]
    public void Opening_shows_what_is_there_and_moves_nothing()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 3), (Larder.Coin, 5)));
        Assert.Null(Do("search", "chest"));
        Assert.Equal(("apple 3, coin 5", ""), (larder.In("chest"), larder.In(pack)));
        Assert.Equal(["player search chest: Done"], game.Told);
        Assert.Null(game.All[0].Hands);
    }

    /// <summary>Whatever chance has put there, it is the same the next time, and after a load.</summary>
    [Fact]
    public void What_is_inside_is_decided_once_when_somebody_opens_it()
    {
        int rolls = 0;
        void Furnish(Cottage game) => game.Add("chest", Before, new HoldsThings(game.Contents) { Look = Larder.Look, Fills = filling => game.Larder.Put(filling, (Larder.Coin, (ulong)(10 + ++rolls))) });
        Furnish(game);
        game.At(new(0, .5f, -1));
        game.Step(20);
        Assert.Equal((0, 0), (rolls, game.Changed.Count));
        Assert.Null(Do("search", "chest"));
        Assert.Null(Do("search", "chest"));
        Assert.Equal((1, "coin 11"), (rolls, larder.In("chest")));
        game.Things.Leave("chest");
        Furnish(game);
        Assert.Equal("coin 11", larder.In("chest"));
        Cottage later = Loaded(Furnish);
        Assert.Null(later.Uses.Begin(later.Player, "chest", "search"));
        Assert.Equal((1, "coin 11"), (rolls, later.Larder.In("chest")));
        Assert.Empty(game.Warned.Concat(later.Warned));
    }

    [Fact]
    public void It_fills_up_again_only_when_the_game_says_so()
    {
        List<double?> filled = [];
        game.Add("shelf", Before, new HoldsThings(game.Contents)
        {
            Look = Larder.Look, FillsAgain = last => game.Village.Roster.Now - last >= 100,
            Fills = filling =>
            {
                filled.Add(filling.Before);
                filling.Edit.Empty(filling.Container);
                larder.Put(filling, (Larder.Apple, 4));
            },
        });
        Assert.Null(Do("take", "shelf", larder.Lot("shelf", "apple"), 3));
        game.Village.Roster.Step(60);
        Assert.Null(Do("search", "shelf"));
        Assert.Equal("apple 1", larder.In("shelf"));
        game.Village.Roster.Step(130);
        // Nobody opens it, so it stays as it was seen last.
        Assert.Equal("apple 1", larder.In("shelf"));
        Assert.Null(Do("search", "shelf"));
        Assert.Equal("apple 4", larder.In("shelf"));
        Assert.Equal([null, 0], filled);
    }

    /// <summary>Dagger #10845: whatever can be inside is there at the first opening, single things and those the game knows more of too.</summary>
    [Fact]
    public void Opening_something_for_the_first_time_works_for_everything_that_can_be_inside()
    {
        void Furnish(Cottage game) => game.Add("chest", Before, new HoldsThings(game.Contents)
        {
            Look = Larder.Look, Fills = filling =>
            {
                game.Larder.Put(filling, (Larder.Hammer, 1), (Larder.Hammer, 1), (Larder.Apple, 2));
                game.Larder.Put(filling.Edit, filling.Container, Larder.Apple, 3, by: "Mara");
            },
        });
        Furnish(game);
        Assert.Null(Do("search", "chest"));
        Assert.Equal("apple 2, apple 3 by Mara, hammer, hammer", larder.In("chest"));
        Assert.Null(Do("take", "chest", larder.Lot("chest", "hammer")));
        Assert.Equal("hammer", larder.In(pack));
        Cottage later = Loaded(Furnish);
        Assert.Equal("apple 2, apple 3 by Mara, hammer", later.Larder.In("chest"));
        // What isn't here isn't in the store, and its single things have been let go.
        game.Things.Leave("chest");
        Assert.Equal([pack.Owner], larder.Store.InventoryOwners);
        Assert.Single(larder.Destroyed);
        Assert.Empty(game.Warned);
    }

    [Fact]
    public void What_can_t_be_put_in_is_warned_of_once_and_the_chest_still_opens()
    {
        game.Add("chest", Before, new HoldsThings(game.Contents) { Look = Larder.Look, LookEmpty = Larder.Empty, Fills = _ => throw new InvalidOperationException("nobody knows what a gizmo is") });
        Assert.Null(Do("search", "chest"));
        Assert.Null(Do("search", "chest"));
        Assert.Equal("Look inside (empty)", game.Offers(game.Player, "chest"));
        Assert.Contains("nobody knows what a gizmo is", Assert.Single(game.Warned));
    }

    /// <summary>One of the two cases that Dagger's change to these containers showed.</summary>
    [Fact]
    public void Part_of_a_stack_is_taken_and_the_rest_is_there_after_a_load()
    {
        void Furnish(Cottage game)
        {
            // Two of a kind, with one name for whoever looks at them.
            foreach (string id in new[] { "chest-by-the-door", "chest-by-the-bed" }) game.Add(id, id == "chest-by-the-bed" ? Before : new(1, 0, 0), game.Larder.Chest((Larder.Apple, 9)), new Called("chest"));
        }
        Furnish(game);
        Assert.Null(Do("take", "chest-by-the-bed", larder.Lot("chest-by-the-bed", "apple"), 4));
        Assert.Equal(("apple 5", "apple 4"), (larder.In("chest-by-the-bed"), larder.In(pack)));
        Assert.Equal(new Handed(Larder.Apple.Id, 4, larder.Lot("chest-by-the-bed", "apple").In, pack.Owner) { Stack = larder.Lot(pack, "apple").Stack }, Assert.Single(Hands.Went));
        Cottage later = Loaded(Furnish);
        Assert.Equal(("apple 9", "apple 5"), (later.Larder.In("chest-by-the-door"), later.Larder.In("chest-by-the-bed")));
    }

    /// <summary>And the other one.</summary>
    [Fact]
    public void What_the_game_knows_of_a_stack_keeps_it_apart_from_others_of_its_kind()
    {
        game.Add("chest", Before, larder.Chest());
        Container chest = game.Contents.TryGet("chest", out HoldsThings? its) ? its.Container : null!;
        larder.Put(chest, Larder.Apple, 4, by: "Mara");
        larder.Put(pack, Larder.Apple, 2);
        Assert.Null(Do("take", "chest", larder.Lot("chest", "apple", "Mara"), 3));
        Assert.Equal(("apple 1 by Mara", "apple 2, apple 3 by Mara"), (larder.In(chest), larder.In(pack)));
        Assert.Null(Do("take", "chest", larder.Lot("chest", "apple", "Mara")));
        Assert.Equal("apple 2, apple 4 by Mara", larder.In(pack));
        // And also when it goes by way of the floor.
        Assert.Null(Do("drop", "player", larder.Lot(pack, "apple", "Mara"), 1));
        string bag = Hands.PutDown!;
        Assert.Equal(("apple 1 by Mara", "apple 2, apple 3 by Mara"), (larder.In(bag), larder.In(pack)));
        Assert.Null(Do("take", bag));
        Assert.Equal("apple 2, apple 4 by Mara", larder.In(pack));
    }

    [Fact]
    public void What_doesn_t_fit_stays_where_it_is_and_the_words_say_so_beforehand()
    {
        pack.Carries = 5;
        game.Add("bag", Before, larder.Bag((Larder.Apple, 9), (Larder.Coin, 7)));
        Assert.Null(Do("take", "bag"));
        Assert.Equal(("apple 4", "apple 5, coin 7"), (larder.In("bag"), larder.In(pack)));
        Assert.Equal((4UL, "You can't carry any more."), (Hands.Stayed, Hands.WhyStayed));

        // Now nothing more goes in, and the words and the deed agree on that.
        Portion rest = new(larder.Lot("bag", "apple"));
        Assert.Equal("You can't carry any more.", WhyNot("bag"));
        Assert.Equal("You can't carry any more.", WhyNot("bag", rest));
        Assert.Equal("You can't carry any more.", Do("take", "bag")!.Why);
        Assert.Equal("You can't carry any more.", Do("take", "bag", rest.Of)!.Why);
        Assert.Equal("apple 4", larder.In("bag"));
        // A strong back is asked about each time, though nothing has moved.
        pack.Carries = 8;
        Assert.Null(WhyNot("bag"));
        Assert.Null(Do("take", "bag"));
        Assert.Equal(("apple 1", "apple 8, coin 7"), (larder.In("bag"), larder.In(pack)));
    }

    /// <summary>What somebody only pointed at is as it was after a save, and is filled again when they come back. Where goods are counted it would be counted twice, so there it stays filled.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_was_only_looked_at_is_counted_once(bool counts)
    {
        Cottage first = new(counts: counts), later = new(counts: counts);
        Furnish(first);
        Assert.True(first.Contents.TryGet("basket", out HoldsThings? its));
        Assert.Single(its.Lots);
        Assert.Equal(counts, first.Changed.Count == 1);
        later.Larder.Tally.Restore(first.Larder.Tally.State);
        Furnish(later);
        later.Things.Restore(new(0, first.Changed));
        Assert.True(later.Contents.TryGet("basket", out its));
        Assert.Equal(3UL, Assert.Single(its.Lots).Count);
        Assert.Equal(counts ? [3UL] : [], later.Larder.Tally.All.Select(one => one.Came));

        void Furnish(Cottage game) => game.Add("basket", Before, new HoldsThings(game.Contents) { Whole = Larder.Whole, GoesWhenEmpty = true, TakesIn = false, Fills = filling => game.Larder.Put(filling, (Larder.Apple, 3)) });
    }

    /// <summary>A hammer on a bench is a thing with one item in it. It isn't looked into, and pointing at it decides nothing.</summary>
    [Fact]
    public void A_single_thing_is_taken_as_it_is()
    {
        game.Add("hammer", Before, new HoldsThings(game.Contents) { Whole = Larder.Whole, GoesWhenEmpty = true, TakesIn = false, Fills = filling => larder.Put(filling, (Larder.Hammer, 1)) });
        pack.Carries = 3;
        Assert.Equal("hammer", game.At(new(0, .5f, -1)));
        Assert.Equal(("Take it", "You can't carry any more."), (game.Pointing.Offered.Single().Words, game.Pointing.Offered.Single().WhyNot));
        game.Step(5);
        Assert.Empty(game.Changed);
        Assert.True(game.Uses.TryGet("hammer", out _));
        pack.Carries = 4;
        Assert.Null(Do("take", "hammer"));
        Assert.Equal("hammer", larder.In(pack));
        Assert.False(game.Uses.TryGet("hammer", out _));
        Assert.True(Assert.Single(game.Changed).Gone);
    }

    /// <summary>Dagger 134abbdb3.</summary>
    [Theory]
    [InlineData("take one by one")]
    [InlineData("take whole")]
    [InlineData("the game takes it")]
    [InlineData("the game takes it from the store itself")]
    [InlineData("it was empty to begin with")]
    public void However_the_last_thing_leaves_a_bag_the_empty_bag_goes(string way)
    {
        bool empty = way == "it was empty to begin with";
        game.Add("bag", Before, new HoldsThings(game.Contents) { Look = Larder.Look, Whole = Larder.Whole, GoesWhenEmpty = true, Fills = filling => { if (!empty) larder.Put(filling, (Larder.Apple, 2), (Larder.Hammer, 1)); } });
        game.Add("chest", new(1, 0, 0), larder.Chest((Larder.Apple, 1)));
        game.Step(3);
        Assert.True(game.Uses.TryGet("bag", out _));
        Assert.Null(Do("search", "bag"));
        switch (way)
        {
            case "take one by one":
                Assert.Null(Do("take", "bag", larder.Lot("bag", "hammer")));
                game.Step();
                Assert.True(game.Uses.TryGet("bag", out _));
                Assert.Null(Do("take", "bag", larder.Lot("bag", "apple")));
                break;
            case "take whole": Assert.Null(Do("take", "bag")); break;
            case "the game takes it": Assert.True(game.Contents.Change("bag", (edit, bag) => edit.Empty(bag))); break;
            case "the game takes it from the store itself":
                foreach (Lot lot in new[] { larder.Lot("bag", "hammer"), larder.Lot("bag", "apple") })
                    if (lot.Unique is EntityId item) larder.Store.DestroyUnique(item);
                    else larder.Store.Consume(lot.In, lot.Stack!, lot.Count);
                break;
        }
        game.Step();
        Assert.False(game.Uses.TryGet("bag", out _));
        // A chest that is as empty stays, and says so.
        Assert.Null(Do("take", "chest", larder.Lot("chest", "apple")));
        game.Step();
        Assert.Equal("Look inside (empty)", game.Offers(game.Player, "chest"));
    }

    /// <summary>Dagger #11350 and #10119.</summary>
    [Fact]
    public void Somebody_dead_is_searched_where_they_lie_and_not_talked_to()
    {
        ActorId keeper = game.Put("keeper", Before);
        game.Of(keeper).Give(new Tells(Tells.One("talk", "Talk")));
        larder.Put(larder.PackFor(keeper), Larder.Coin, 7);
        Assert.Equal("Talk", game.Offers(game.Player, "keeper"));
        Assert.NotNull(Do("search", "keeper"));
        Assert.Equal("They wouldn't let you.", Do("take", "keeper", larder.Lot(Contents.PackOf(game.Of(keeper))!, "coin"))!.Why);

        game.Village.Harm.Hurt(keeper, Blow.Everything("a fall"));
        Assert.Equal("Search", game.Offers(game.Player, "keeper"));
        Assert.Equal(RefusalKind.AgainstTheRules, Do("talk", "keeper")!.Kind);
        // They were carried off a little, and are searched there and nowhere else.
        game.Walk(keeper, new(1.3f, 0, 0));
        Assert.Null(game.At(new(0, .9f, -1)));
        Assert.Equal("keeper", game.At(new(1.3f, .15f, 0)));
        Assert.Null(Do("search", "keeper"));
        Assert.Null(Do("take", "keeper", larder.Lot(Contents.PackOf(game.Of(keeper))!, "coin"), 3));
        Assert.Equal("coin 3", larder.In(pack));
        game.Walk(keeper, new(4, 0, 0));
        Assert.Equal(RefusalKind.TooFar, Do("take", "keeper", larder.Lot(Contents.PackOf(game.Of(keeper))!, "coin"))!.Kind);
    }

    /// <summary>Dagger #11350: they may look where they like, but a wall is a wall.</summary>
    [Fact]
    public void Taking_asks_whether_they_are_near_and_not_where_they_look()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 3)));
        game.LookAt(new(0, 1, 9));
        Assert.Null(Do("take", "chest", larder.Lot("chest", "apple"), 1));
        game.Village.Walls.Add((new(-3, 0, -.6f), new(3, 3, -.5f)));
        Assert.Equal("Something stands between you and it.", Do("take", "chest", larder.Lot("chest", "apple"), 1)!.Why);
        game.Village.Walls.RemoveAt(1);
        game.Walk(game.Player, new(0, 0, 3));
        Assert.Equal(RefusalKind.TooFar, Do("take", "chest", larder.Lot("chest", "apple"), 1)!.Kind);
        Assert.Equal("apple 1", larder.In(pack));
    }

    [Fact]
    public void Nothing_goes_through_a_shut_lid()
    {
        Openable lid = new(game.Doorways, new(new("open", ""), "Open"), new Use(new("shut", ""), "Shut"));
        game.Add("chest", Before, larder.Chest((Larder.Apple, 3)), lid);
        Lot apples = larder.Lot("chest", "apple");
        Assert.Equal("Open", game.Offers(game.Player, "chest"));
        Assert.Equal("It is shut.", Do("take", "chest", apples)!.Why);
        Assert.Null(Do("open", "chest"));
        Assert.Equal("Look inside, Shut", game.Offers(game.Player, "chest"));
        Assert.Null(Do("take", "chest", apples));
    }

    /// <summary>Whoever was quicker has it, and nobody gets the next best thing instead.</summary>
    [Fact]
    public void What_has_gone_since_the_words_were_said_isn_t_made_up_for()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 5), (Larder.Hammer, 1)));
        ActorId keeper = game.Put("keeper", new(0, 0, -2));
        larder.PackFor(keeper);
        Assert.Null(Do("search", "chest"));
        Lot apples = larder.Lot("chest", "apple"), hammer = larder.Lot("chest", "hammer");
        Assert.Null(Do(keeper, "take", "chest", hammer));
        Assert.Null(Do(keeper, "take", "chest", apples, 3));
        Assert.Equal("It isn't there any more.", Do("take", "chest", hammer)!.Why);
        Assert.Equal("There are only 2 left.", Do("take", "chest", apples)!.Why);
        Assert.Equal("", larder.In(pack));
        Assert.Null(Do("take", "chest", apples, 1));
        Assert.Equal("There is only one left.", Do("take", "chest", apples, 2)!.Why);

        Assert.Equal("chest", game.At(new(0, .5f, -1)));
        Named words = game.Pointing.Named(0);
        Assert.Null(Do(keeper, "take", "chest", apples, 1));
        Assert.Equal("It isn't as it was. It would be \"Look inside (empty)\" now.", game.Uses.Begin(game.Player, words)!.Why);

        // Somebody dead who is carried away between the words and the key.
        game.Village.Harm.Hurt(keeper, Blow.Everything("a fall"));
        game.Walk(keeper, new(1, 0, 0));
        Assert.Equal("keeper", game.At(new(1, .15f, 0)));
        words = game.Pointing.Named(0);
        game.Village.Roster.ClearBody(keeper);
        game.Village.Roster.Step(1);
        Assert.Equal("It isn't there any more.", game.Uses.Begin(game.Player, words)!.Why);
    }

    [Fact]
    public void Things_go_in_as_they_come_out()
    {
        game.Add("chest", Before, larder.Chest());
        game.Add("shelf", new(1, 0, 0), new HoldsThings(game.Contents) { Look = Larder.Look, TakesIn = false });
        larder.Put(pack, Larder.Apple, 6);
        larder.Put(pack, Larder.Hammer, 1);
        Assert.Null(Do("put", "chest", larder.Lot(pack, "apple"), 2));
        Assert.Equal(("apple 2", "apple 4, hammer"), (larder.In("chest"), larder.In(pack)));
        Assert.NotNull(Do("put", "shelf", larder.Lot(pack, "apple"), 2));
        Assert.Equal((Larder.Apple.Id, 2UL, pack.Owner), (Hands_(1).Item, Hands_(1).Count, Hands_(1).From));
        Assert.Null(game.Uses.Begin(game.Player, "chest", "put", Portion.Everything));
        Assert.Equal(("apple 6, hammer", ""), (larder.In("chest"), larder.In(pack)));
        Assert.Null(game.Uses.Begin(game.Player, "chest", "take", Portion.Everything));
        Assert.Equal(("", "apple 6, hammer"), (larder.In("chest"), larder.In(pack)));

        Handed Hands_(int back) => game.All.Last(used => used.Hands is not null).Hands!.Went[^back];
    }

    [Fact]
    public void What_is_put_down_lies_there_and_what_lies_there_can_be_taken_again()
    {
        pack.Carries = 100;
        larder.Put(pack, Larder.Apple, 6);
        larder.Put(pack, Larder.Anvil, 1);
        Assert.Equal("Put down", string.Join(", ", Own("apple").Select(use => use.Words)));
        Assert.Empty(Own("anvil"));
        Assert.Null(Do("drop", "player", larder.Lot(pack, "apple"), 2));
        string bag = Hands.PutDown!;
        game.Step(20);
        Assert.Equal("apple 2", larder.In(bag));
        Vector3 lies = game.Things.WhereIs(bag)!.Value.Feet;
        Assert.True(lies.Z is < -.5f and > -1.5f && MathF.Abs(lies.Y) < .01f, $"{lies}");
        // More of it joins what lies there, and what is taken up and put down again is another thing.
        Assert.Null(Do("drop", "player", larder.Lot(pack, "apple"), 3));
        Assert.Equal((bag, "apple 5"), (Hands.PutDown, larder.In(bag)));
        Assert.Null(Do("take", bag));
        Assert.Null(Do("drop", "player", larder.Lot(pack, "apple"), 1));
        Assert.NotEqual(bag, Hands.PutDown);
        // It is there after a load too, with nobody to make it again but the game that knows its kind.
        ThingsState saved = game.Things.Read();
        Cottage later = new();
        later.Village.Walls.AddRange(game.Village.Walls);
        later.Made = (kind, thing) =>
        {
            thing.Give(later.Larder.Bag()).Give(new Loose());
            return Cottage.Bag;
        };
        later.Things.Restore(saved);
        later.Step();
        Assert.Equal("apple 1", later.Larder.In(Hands.PutDown!));

        List<Use> Own(string item)
        {
            List<Use> uses = [];
            Assert.True(game.Uses.TryGet("player", out Usable self));
            game.Uses.Of(game.Player, self, uses, new Portion(larder.Lot(pack, item)));
            return uses;
        }
    }

    /// <summary>With a wall before them it lies at their feet, and not behind the wall.</summary>
    [Fact]
    public void Nothing_is_put_down_through_a_wall()
    {
        game.Village.Walls.Add((new(-3, 0, -.6f), new(3, 3, -.5f)));
        larder.Put(pack, Larder.Apple, 1);
        Assert.Null(Do("drop", "player", larder.Lot(pack, "apple")));
        Assert.True(game.Things.WhereIs(Hands.PutDown!)!.Value.Feet.Z > -.5f);
        Assert.Null(Do("take", Hands.PutDown!));
    }

    /// <summary>Nor does it go to what lies behind the wall already, however near that is.</summary>
    [Fact]
    public void Nothing_joins_what_lies_behind_a_wall()
    {
        larder.Put(pack, Larder.Apple, 3);
        game.Village.Walls.Add((new(-3, 0, -.3f), new(3, 3, -.25f)));
        string behind = game.Things.Put("bag", Cottage.Spot(new(0, 0, -.48f), 0));
        Assert.True(game.Contents.Change(behind, (edit, its) => larder.Put(edit, its, Larder.Coin, 1)));
        game.Step(5);
        Assert.Null(Do("drop", "player", larder.Lot(pack, "apple"), 1));
        string own = Hands.PutDown!;
        Assert.Equal(("coin 1", "apple 1"), (larder.In(behind), larder.In(own)));
        // What lies on this side is still joined.
        Assert.Null(Do("drop", "player", larder.Lot(pack, "apple"), 1));
        Assert.Equal((own, "apple 2"), (Hands.PutDown, larder.In(own)));
        // And without the wall the nearer of them would do as well as the other.
        game.Village.Walls.RemoveAt(game.Village.Walls.Count - 1);
        Assert.Null(Do("take", own));
        Assert.Null(Do("drop", "player", larder.Lot(pack, "apple")));
        Assert.Equal((behind, "apple 3, coin 1"), (Hands.PutDown, larder.In(behind)));
    }

    /// <summary>Dagger #10830.</summary>
    [Fact]
    public void What_a_quest_needs_leaves_the_pack_in_no_way()
    {
        game.Add("chest", Before, larder.Chest());
        larder.Put(pack, Larder.Hammer, 1);
        larder.Put(pack, Larder.Coin, 3);
        larder.Needed.Add("hammer");
        Lot hammer = larder.Lot(pack, "hammer");
        Assert.Equal("It has to stay where it is.", Do("put", "chest", hammer)!.Why);
        Assert.Equal("It has to stay where it is.", Do("drop", "player", hammer)!.Why);
        Assert.Empty(game.Things.Lying);
        Assert.False(game.Contents.Change(game.Player, (edit, its) => edit.Empty(its)));
        Assert.Null(game.Uses.Begin(game.Player, "chest", "put", Portion.Everything));
        Assert.Equal(("coin 3", "hammer", "It has to stay where it is."), (larder.In("chest"), larder.In(pack), Hands.WhyStayed));
        // Once the quest is done it is a hammer like any other.
        Assert.Equal("It has to stay where it is.", Do("put", "chest", hammer)!.Why);
        larder.Needed.Clear();
        Assert.Null(Do("put", "chest", hammer));
        Assert.Equal("coin 3, hammer", larder.In("chest"));
    }

    /// <summary>A quest puts something down for them, or takes it back, wherever that is.</summary>
    [Fact]
    public void What_is_held_is_found_and_changed_wherever_it_is()
    {
        void Furnish(Cottage game)
        {
            game.Add("chest", Before, game.Larder.Chest((Larder.Coin, 5)));
            game.Add("barrel", new(1, 0, 0), game.Larder.Chest((Larder.Coin, 2)));
        }
        Furnish(game);
        Assert.Null(Do("search", "barrel"));
        // A chest that nobody has opened, in a place that isn't there, and a bag that nobody has put down yet.
        game.Things.Leave("chest");
        game.Things.Leave("barrel");
        game.Village.Grounds[Hamlet.Mill] = Ground.Elsewhere;
        string bag = game.Things.Put("bag", new Spot(Hamlet.Mill, new(3, 0, 0)));
        Assert.True(game.Contents.Change("chest", (edit, chest) => larder.Put(edit, chest, Larder.Hammer, 1)));
        Assert.True(game.Contents.Change(bag, (edit, its) => larder.Put(edit, its, Larder.Apple, 4, by: "Mara")));
        Assert.True(game.Contents.Change(game.Player, (edit, its) => larder.Put(edit, its, Larder.Apple, 1)));
        Assert.Equal([pack.Owner], larder.Store.InventoryOwners);
        Assert.False(game.Contents.Change(bag, (edit, its) => edit.Use(its, Larder.Coin.Id, 1)));
        Assert.False(game.Contents.Change("bag#99", (_, _) => { }));

        Assert.Equal([new Holder("chest", null)], game.Contents.Find(Has("hammer")));
        Assert.Equal([new Holder(bag, null), new Holder(null, game.Player)], game.Contents.Find(Has("apple")));
        Assert.Equal([new Holder("barrel", null)], game.Contents.Find(Has("coin")));

        // What nobody had opened yet still gets what belongs in it.
        Cottage later = Loaded(Furnish);
        Assert.Null(later.Uses.Begin(later.Player, "chest", "search"));
        Assert.Equal(("coin 5, hammer", "coin 2"), (later.Larder.In("chest"), later.Larder.In("barrel")));
        // Emptied where nobody is, the bag is gone.
        Assert.True(game.Contents.Change(bag, (edit, its) => edit.Empty(its)));
        Assert.Empty(game.Things.Lying);

        Func<Container, bool> Has(string item) => container => larder.In(container).Contains(item, StringComparison.Ordinal);
    }

    [Fact]
    public void Everyone_takes_things_the_same_way_who_has_hands_and_something_to_carry_them_in()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 5)));
        ActorId keeper = game.Put("keeper", new(0, 0, -2)), wolf = game.Put("wolf", new(1, 0, -1));
        Lot apples = larder.Lot("chest", "apple");
        Assert.Equal("You have nothing to carry it in.", Do(keeper, "take", "chest", apples)!.Why);
        Larder.Pack bag = larder.PackFor(keeper);
        larder.PackFor(wolf);
        Assert.Null(Do(keeper, "take", "chest", apples, 2));
        Assert.Equal("It takes hands.", Do(wolf, "take", "chest", apples, 1)!.Why);
        Assert.Equal("apple 2", larder.In(bag));
        Assert.Equal("keeper take chest: Done", game.Told[^1]);
    }

    /// <summary>Whatever takes time to take is lost when it is broken off, and nothing has moved.</summary>
    [Fact]
    public void Taking_that_takes_time_moves_nothing_until_it_is_done()
    {
        game.Arranged = (asking, uses) => { for (int i = 0; i < uses.Count; i++) if (asking.What is not null) uses[i] = uses[i] with { Takes = .5f }; };
        game.Add("chest", Before, larder.Chest((Larder.Apple, 5)));
        Lot apples = larder.Lot("chest", "apple");
        Assert.Null(Do("take", "chest", apples, 2));
        game.Step(5);
        game.Uses.Stop(game.Player);
        Assert.Equal(("", UsedHow.BrokeOff, 2UL), (larder.In(pack), game.All[^1].How, game.All[^1].What!.Value.Many));
        Assert.Null(Do("take", "chest", apples, 2));
        game.Step(11);
        Assert.Equal("apple 2", larder.In(pack));
        // And when there are fewer in the meantime, it comes to nothing.
        Assert.Null(Do("take", "chest", apples, 3));
        game.Contents.Change("chest", (edit, its) => edit.Use(its, Larder.Apple.Id, 1));
        game.Step(11);
        Assert.Equal(("apple 2", "There are only 2 left."), (larder.In(pack), game.All[^1].Why));
    }

    [Fact]
    public void Asking_what_can_be_done_with_what_holds_things_allocates_nothing()
    {
        game.Add("bag", Before, larder.Bag((Larder.Apple, 9), (Larder.Coin, 7)));
        for (int i = 0; i < 100; i++) game.Add($"bag-{i}", new(3 + i % 10, 0, i / 10), larder.Bag((Larder.Apple, 1)));
        Assert.Equal("bag", game.At(new(0, .5f, -1)));
        List<Use> uses = new(8);
        Assert.True(game.Uses.TryGet("bag", out Usable bag));
        Portion some = new(larder.Lot("bag", "apple"), 2);
        Assert.Equal(0, Memory.Least(5, () =>
        {
            for (int step = 0; step < 50; step++)
            {
                game.Uses.Of(game.Player, bag, uses);
                game.Uses.Of(game.Player, bag, uses, some);
                game.Contents.Step();
            }
        }));
    }

    private string? WhyNot(string thing, Portion? what = null)
    {
        List<Use> uses = [];
        Assert.True(game.Uses.TryGet(thing, out Usable usable));
        game.Uses.Of(game.Player, usable, uses, what);
        return uses.Single(use => use.Verb.Name == "take").WhyNot;
    }
}
