using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace RustyWorlds.Tests.Handling;

/// <summary>What the player has open, by the keys and by typing.</summary>
public sealed class OpenThingsTests
{
    private static readonly Vector3 Before = new(0, 0, -1);
    private readonly Cottage game = new();
    private readonly Larder larder;
    private readonly Larder.Pack pack;
    private Search Search => game.Search;

    public OpenThingsTests()
    {
        game.Village.Walls.Add((new(-30, -1, -30), new(30, 0, 30)));
        larder = game.Larder;
        pack = larder.PackFor(game.Player);
        game.Made = (kind, thing) =>
        {
            thing.Give(larder.Bag()).Give(new Loose()).Give(new Called(Sort: kind));
            return Cottage.Bag;
        };
        larder.Put(pack, Larder.Coin, 2);
    }

    private Refusal? Type(string line) => game.Ask(Asked.Read(line)!.Value);
    private string Inside => string.Join(", ", Search.Inside.Select(line => $"{line.Name} {line.Lot.Count}"));
    private string Own => string.Join(", ", Search.Own.Select(line => $"{line.Name} {line.Lot.Count}"));

    [Fact]
    public void Looking_into_something_opens_it_whoever_asks_and_nobody_else_opens_it_for_them()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 3), (Larder.Hammer, 1)));
        ActorId keeper = game.Put("keeper", new(0, 0, -2));
        Assert.Null(game.Uses.Begin(keeper, "chest", "search"));
        Assert.False(Search.IsOpen);
        game.At(new(0, .5f, -1));
        Assert.Null(game.Key.Update(true, .02f));
        Assert.Equal(("chest", "apple 3, hammer 1", "coin 2"), (Search.Showing, Inside, Own));
        Search.Close();
        Assert.Null(Type("search chest"));
        Assert.Equal("chest: apple 3, hammer.", game.Typed.Came);
        Assert.Equal(["take apple", "take hammer", "put coin", "drop coin"], game.Typed.Offered!.Select(offer => offer.Line));
    }

    /// <summary>With one press the lid goes up and what is there shows.</summary>
    [Fact]
    public void A_chest_shows_what_is_in_it_as_its_lid_rises()
    {
        Openable lid = new(game.Doorways, new(new("open", ""), "Open"), new Use(new("shut", ""), "Shut")) { Takes = .3f };
        game.Add("chest", Before, larder.Chest((Larder.Apple, 3)), lid);
        game.At(new(0, .5f, -1));
        Assert.Null(Type("open chest"));
        Assert.Equal((Opened.Opening, "chest"), (lid.State, Search.Showing));
        game.Step(10);
        Assert.Null(Search.Update());
        Assert.True(Search.IsOpen);
        // The lid can be shut, but not three apples of it.
        Assert.Equal(["Take"], Search.Offered.Select(use => use.Words));
        Assert.DoesNotContain(game.Typed.Offered!, offer => offer.Line.StartsWith("shut", StringComparison.Ordinal));
        Assert.NotNull(game.Uses.WouldRefuse(game.Player, "chest", "shut", new Portion(larder.Lot("chest", "apple"))));
        Assert.Null(game.Uses.WouldRefuse(game.Player, "chest", "shut"));
        // Somebody lets it fall shut.
        lid.Close();
        game.Step(10);
        Assert.Equal("It is shut.", Search.Update()!.Why);
        Assert.False(Search.IsOpen);
        Assert.Null(Type("open chest"));
        Assert.Null(Type("shut chest"));
        game.Step(10);
        Assert.NotNull(Search.Update());
    }

    /// <summary>Dagger #11350.</summary>
    [Fact]
    public void It_stays_open_while_they_turn_and_closes_when_they_leave_it()
    {
        ActorId keeper = game.Put("keeper", Before);
        larder.Put(larder.PackFor(keeper), Larder.Coin, 7);
        game.Village.Harm.Hurt(keeper, Blow.Everything("a fall"));
        Assert.Null(Type("search keeper"));
        game.LookAt(new(9, 1, 3));
        Assert.Null(Search.Update());
        game.Walk(game.Player, new(0, 0, 2.2f));
        Assert.Null(Search.Update());
        Assert.Equal((true, "coin 7"), (Search.IsOpen, Inside));
        // Too far for a hand, though they still see what is there. How many they meant stays.
        Search.More(-3);
        Assert.Equal(RefusalKind.TooFar, Search.Do()!.Kind);
        Assert.Equal(4UL, Search.Many);
        game.Walk(game.Player, new(0, 0, .5f));
        Assert.Null(Search.Do());
        Assert.Equal(("coin 3", "coin 6"), (Inside, Own));
        game.Walk(game.Player, new(0, 0, 6));
        Assert.Equal("You are too far away from it now.", Search.Update()!.Why);
        Assert.False(Search.IsOpen);
    }

    /// <summary>Wandering #11784.</summary>
    [Fact]
    public void A_refusal_leaves_the_line_and_the_amount_as_they_were_chosen()
    {
        pack.Carries = 0;
        game.Add("chest", Before, larder.Chest((Larder.Apple, 9), (Larder.Hammer, 1)));
        Assert.Null(Type("search chest"));
        Assert.Equal(9UL, Search.Many);
        Search.More(-5);
        Search.More(-20);
        Search.More(2);
        Assert.Equal((3UL, "You can't carry any more."), (Search.Many, Search.Offered[0].WhyNot));
        Assert.Equal("You can't carry any more.", Search.Do()!.Why);
        Assert.Equal((3UL, 0, "apple 9, hammer 1"), (Search.Many, Search.Chosen, Inside));
        pack.Carries = 20;
        Assert.Null(Search.Update());
        Assert.Null(Search.Offered[0].WhyNot);
        Assert.Null(Search.Do());
        Assert.Equal(("apple 6, hammer 1", 6UL), (Inside, Search.Many));
        // Somebody takes some in the meantime, and they can't mean more than there are.
        Search.More(-1);
        Assert.True(game.Contents.Change("chest", (edit, its) => edit.Use(its, Larder.Apple.Id, 4)));
        Assert.Null(Search.Update());
        Assert.Equal(2UL, Search.Many);
    }

    [Fact]
    public void They_go_through_both_sides_and_do_what_there_is_to_do_with_each_line()
    {
        larder.Put(pack, Larder.Apple, 4);
        game.Add("chest", Before, larder.Chest((Larder.Apple, 3), (Larder.Hammer, 1)));
        Assert.Null(Type("search chest"));
        Search.Move(-1);
        Assert.Equal((false, 1), (Search.OnOwn, Search.Chosen));
        Assert.Null(Search.Do());
        Assert.Equal((0, "apple 4, coin 2, hammer 1"), (Search.Chosen, Own));
        Search.Turn();
        Assert.Equal((true, "Put in, Put down, Put everything in"), (Search.OnOwn, string.Join(", ", Search.Offered.Select(use => use.Words))));
        // The same name is on both sides, and theirs is meant.
        Search.More(-3);
        Assert.Null(Search.Do());
        Assert.Equal("apple 4", Inside);
        Search.Choose(ofOwn: true, 1);
        Search.Another();
        Assert.Equal("Put down", Search.Offered[Search.Doing].Words);
        Assert.Null(Search.Do());
        Assert.Equal("apple 3, hammer 1", Own);
        Assert.Single(game.Things.Lying);
        // On the next line it is the plain thing again that the key does.
        Assert.Equal((1, 0), (Search.Chosen, Search.Doing));
        Assert.False(Search.MeansAll);
        Search.Another(-1);
        Assert.True(Search.MeansAll);
        Assert.Null(Search.Do());
        Assert.Equal(("apple 7, hammer 1", ""), (Inside, Own));
        Search.Turn();
        Search.Another(-1);
        Assert.Null(Search.Do());
        Assert.Equal(("", "apple 7, hammer 1", true), (Inside, Own, Search.IsOpen));
        // Once too often, the key doesn't put it all back.
        Assert.NotNull(Search.Do());
        Assert.Equal("", Inside);
        // All of it was asked for the one way there is.
        Assert.Equal(["take hammer 1", "put apple 1", "drop coin 2", "put all", "take all"], game.Asks.Skip(1).Select(asked => $"{asked}"));
    }

    /// <summary>The key does what they were shown. When that has another name now, or somebody has come to mind it, they are told, and it shows how it is now.</summary>
    [Theory]
    [InlineData("take", "Steal", false, "It isn't as it was. It would be \"Steal\" now.")]
    [InlineData("take", null, true, "It isn't as it was. Somebody would mind that now.")]
    [InlineData("put", "Give up", false, "It isn't as it was. It would be \"Give up\" now.")]
    public void The_key_does_nothing_that_has_changed_since_it_was_shown(string verb, string? words, bool minded, string why)
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 3)));
        Assert.Null(Type("search chest"));
        if (verb == "put") Search.Turn();
        game.Arranged = (_, uses) =>
        {
            for (int i = 0; i < uses.Count; i++) if (uses[i].Verb.Name == verb) uses[i] = uses[i] with { Words = words ?? uses[i].Words, Minded = minded };
        };
        int asked = game.Asks.Count;
        Refusal? refused = Search.Do();
        Assert.Equal((RefusalKind.Changed, why), (refused!.Kind, refused.Why));
        Assert.Equal(("apple 3", "coin 2", asked), (Inside, Own, game.Asks.Count));
        // Now they are shown what it is, and may still mean it.
        Assert.Equal((words ?? "Take", minded), (Search.Offered[0].Words, Search.Offered[0].Minded));
        Assert.Null(Search.Do());
        Assert.Equal(verb == "take" ? ("", "apple 3, coin 2") : ("apple 3, coin 2", ""), (Inside, Own));
    }

    /// <summary>The words said apples, and somebody was quicker. They don't get the hammer for it.</summary>
    [Fact]
    public void When_somebody_else_takes_the_chosen_line_the_key_does_not_take_the_next()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 9), (Larder.Coin, 4), (Larder.Hammer, 1)));
        Assert.Null(Type("search chest"));
        ActorId keeper = game.Put("keeper", new(0, 0, -2));
        larder.PackFor(keeper);
        // Between what was shown and the press.
        Assert.Null(game.Uses.Begin(keeper, "chest", "take", new Portion(larder.Lot("chest", "apple"), 4)));
        Assert.Equal("There are only 5 left.", Search.Do()!.Why);
        Assert.Null(game.Uses.Begin(keeper, "chest", "take", new Portion(larder.Lot("chest", "apple"))));
        Assert.Equal("It isn't there any more.", Search.Do()!.Why);
        Assert.Equal(("coin 4, hammer 1", "coin 2", 0), (Inside, Own, Search.Chosen));
        // And a while before it, so that the next line stands there already.
        Search.Move(1);
        Assert.Null(game.Uses.Begin(keeper, "chest", "take", new Portion(larder.Lot("chest", "coin"))));
        Assert.Null(Search.Update());
        Assert.Equal(("hammer 1", 0), (Inside, Search.Chosen));
        Assert.Null(game.Uses.Begin(keeper, "chest", "take", new Portion(larder.Lot("chest", "hammer"))));
        Assert.True(game.Contents.Change("chest", (edit, its) => larder.Put(edit, its, Larder.Apple, 1)));
        Assert.Null(Search.Update());
        Assert.Equal((-1, 0), (Search.Chosen, Search.Offered.Count));
        Assert.Equal("It isn't there any more.", Search.Do()!.Why);
        Assert.Null(Search.Do());
        Assert.Equal("apple 1, coin 2", Own);
    }

    /// <summary>One key for everything: it opens the bag, takes what is in it, and doesn't go on to what lies behind until it is pressed again.</summary>
    [Fact]
    public void The_key_does_what_is_chosen_as_long_as_something_is_open()
    {
        game.Add("bag", Before, new HoldsThings(game.Contents) { Look = Larder.Look, GoesWhenEmpty = true, Fills = filling => larder.Put(filling, (Larder.Apple, 3)) });
        game.Add("lever", new(0, 0, -1.2f), new Tells(Tells.One("pull")));
        Assert.Equal("bag", game.At(new(0, .5f, -1)));
        Assert.Null(game.Key.Update(true, .02f));
        Assert.True(Search.IsOpen);
        for (int i = 0; i < 30; i++) Assert.Null(game.Key.Update(true, .02f));
        Assert.Equal("coin 2", larder.In(pack));
        Assert.Null(game.Key.Update(false, .02f));
        Assert.Null(game.Key.Update(true, .02f));
        Assert.Equal(("apple 3, coin 2", false), (larder.In(pack), Search.IsOpen));
        game.Step();
        Assert.Equal("lever", game.At(new(0, .5f, -1.2f)));
        for (int i = 0; i < 30; i++) Assert.Null(game.Key.Update(true, .02f));
        Assert.DoesNotContain(game.Told, told => told.Contains("pull"));
        Assert.Null(game.Key.Update(false, .02f));
        Assert.Null(game.Key.Update(true, .02f));
        Assert.Equal("player pull lever: Done", game.Told[^1]);
    }

    [Fact]
    public void A_bag_closes_with_its_last_thing_and_says_nothing_of_it()
    {
        game.Add("bag", Before, larder.Bag((Larder.Apple, 3)));
        Assert.Null(Type("search bag"));
        Assert.Null(Search.Do());
        Assert.False(Search.IsOpen);
        Assert.Null(Search.Update());
        // When somebody else has it, that is told.
        game.Add("sack", Before, larder.Bag((Larder.Apple, 3)));
        Assert.Null(Type("search sack"));
        game.Things.Remove("sack");
        Assert.Equal("It isn't there any more.", Search.Update()!.Why);
        Assert.Null(Search.Update());
    }

    [Fact]
    public void What_is_in_a_chest_and_in_a_pack_is_taken_and_put_by_name_and_number()
    {
        larder.Put(pack, Larder.Apple, 1);
        game.Add("chest", Before, larder.Chest((Larder.Apple, 5)));
        // Before anybody has opened it, nobody can name what is in it.
        Assert.Equal(RefusalKind.NothingByThatName, Type("take hammer")!.Kind);
        Assert.Null(Type("search chest"));
        Assert.Null(Type("take apple 3"));
        Assert.Equal(("apple 2", "apple 4, coin 2"), (Inside, Own));
        Assert.Equal("There are only 2 left.", Type("take apple 3")!.Why);
        Assert.Equal("Say a whole number of them.", Type("take apple 1.5")!.Why);
        Assert.Null(Type("put apple 1"));
        Assert.Null(Type("put coin"));
        Assert.Equal(("apple 3, coin 2", "apple 3"), (Inside, Own));
        // Whoever says how many of everything means something, but not everything.
        Assert.Equal("Say how many of one thing, or \"take all\" without a number.", Type("take all 1")!.Why);
        Assert.Equal("Say how many of one thing, or \"put all\" without a number.", Type("put all 1")!.Why);
        Assert.Equal(("apple 3, coin 2", "apple 3"), (Inside, Own));
        Assert.Null(Type("take all"));
        Assert.Equal(("", "apple 6, coin 2"), (Inside, Own));
        Assert.Equal(RefusalKind.NothingByThatName, Type("take apple")!.Kind);
        Search.Close();

        // Their own pack needs no chest.
        Assert.Null(Type("pack"));
        Assert.Equal("You carry: apple 6, coin 2.", game.Typed.Came);
        Search.Close();
        Assert.Null(Type("drop apple 2"));
        Assert.Equal("apple 4, coin 2", larder.In(pack));
        Assert.Equal(["apple", "coin"], Type("drop")!.Meant);
        game.Step(20);
        Assert.Null(Type("take bag"));
        Assert.Equal("apple 6, coin 2", larder.In(pack));
        game.Add("sack", new(1, 0, 0), larder.Bag((Larder.Apple, 3)));
        Assert.Equal("You can't say how many of that.", Type("take sack 2")!.Why);
    }

    /// <summary>Else the same line, said twice, would take something else the second time.</summary>
    [Fact]
    public void Two_lots_of_one_name_keep_theirs_until_it_is_closed()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 2)));
        Assert.True(game.Contents.TryGet("chest", out HoldsThings? its));
        larder.Put(its.Container, Larder.Apple, 3, by: "Mara");
        Assert.Null(Type("search chest"));
        Assert.Equal("apple 2, apple-2 3", Inside);
        Assert.Null(Type("take apple"));
        Assert.Equal("apple-2 3", Inside);
        Assert.NotNull(Type("take apple"));
        Assert.Equal("apple 3 by Mara", larder.In(its.Container));
        Search.Close();
        Assert.Null(Type("search chest"));
        Assert.Equal("apple 3", Inside);
    }

    [Fact]
    public void What_a_quest_needs_shows_why_it_can_t_be_put_away()
    {
        larder.Needed.Add("coin");
        game.Add("chest", Before, larder.Chest());
        Assert.Null(Type("search chest"));
        Assert.Equal((false, -1), (Search.OnOwn, Search.Chosen));
        Search.Turn();
        Assert.Equal(["It has to stay where it is.", "It has to stay where it is."], Search.Offered.Select(use => use.WhyNot));
        Assert.Equal("It has to stay where it is.", Type("drop coin")!.Why);
        Assert.Equal("coin 2", Own);
    }
}
