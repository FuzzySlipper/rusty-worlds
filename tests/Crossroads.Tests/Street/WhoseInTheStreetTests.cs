using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Street;
using Rusty.Engine.Entities;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Walking;
using Wares = Crossroads.Containers.Goods;

namespace Crossroads.Tests.Street;

/// <summary>What docs/things.md wants to see in Crossroads of whose a thing is: "Taken and given back".</summary>
public sealed partial class StreetTests
{
    private static readonly Vector3 AtTable = new(7.6f, 0, .1f), Outside = new(4.2f, 0, .5f);

    /// <summary>A ring is taken, its owner knows it, it is sold, and they find it again. The game is saved and loaded at each step.</summary>
    [Fact]
    public void A_ring_is_taken_and_known_and_sold_and_found_again() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        StandAt(stage, AtTable, StreetMap.Ring.Centre);
        Assert.Equal("E: Steal the ring (the neighbour's) (hold for more)", Point(stage).Shown);
        // A slip of the finger takes nothing; even in the list a tap leaves it untouched, and holding takes it.
        Assert.Null(Tap(stage.Hands!));
        Assert.Equal(("ring", "nothing"), (stage.Hands!.Key.Showing, street.Carries(street.Player)));
        Assert.Equal(stage.Hands.Key.HoldForIt, Tap(stage.Hands)?.Why);
        Assert.Equal(("ring", "nothing"), (stage.Hands.Key.Showing, street.Carries(street.Player)));
        Assert.Null(Hold(stage.Hands));
        Assert.Equal(("1 ring", "You take the ring (1 ring)."), (street.Carries(street.Player), street.ForThePlayer));
        Again("ring (not yours)", "house No");

        // The neighbour hasn't seen it, and knows it when they do. They say so once.
        Meets("neighbour");
        Assert.Equal("The neighbour looks at you and says: \"That ring is not yours. Give it back.\"", street.ForThePlayer);
        Again("ring (not yours)", "house No");
        Meets("neighbour");
        Assert.Single(Told(street), said => said.Contains("not yours", StringComparison.Ordinal));

        // The keeper buys it, and has nothing to say about it.
        StandAt(stage, StreetMap.AtCounter, StreetMap.Counter + Vector3.UnitY);
        Assert.Null(stage.Ask(new("sell", "keeper")));
        Assert.Equal("You sell 1 ring to the keeper.", street.ForThePlayer);
        Assert.Equal(("5 coin", "15 coin"), (street.Carries(street.Player), street.Carries(street.Of("keeper"))));
        Again("coin 5", "");
        Assert.Contains("ring house Found", Marks(street, street.Shelf));
        // Nobody buys it off the shelf, for it isn't the shop's to sell. And whoever takes it from there has both against them.
        StandAt(stage, StreetMap.AtCounter, StreetMap.Shelf.Centre);
        Assert.Null(stage.Ask(new("search", "shelf")));
        stage.Look();
        Assert.Contains("   ring (the neighbour's)\n", stage.Hands!.Shown);
        stage.Hands.Search!.Close();

        // On their way past the counter the neighbour sees it, and takes back what is theirs. Nobody minds that.
        ActorId neighbour = street.Of("neighbour");
        street.Roster.Walk(neighbour, StreetMap.AtCounter, 0);
        Assert.Null(street.Uses.Begin(neighbour, "shelf", "take", new Portion(LotIn(street, "shelf", "ring"))));
        Assert.DoesNotContain(Told(street), said => said.Contains("The keeper sees", StringComparison.Ordinal));
        Again("coin 5", "");
        Assert.Equal("5 coin, 1 ring", street.Carries(street.Of("neighbour")));
        Assert.DoesNotContain("ring", InIt(street, "shelf"));
        Assert.Empty(street.Warned);

        void Again(string pack, string mark)
        {
            stage.Reload();
            street = Still(stage);
            Assert.Equal([pack], Pack(street));
            Assert.Equal(mark, string.Join(", ", Marks(street, Contents.PackOf(Player(street))!).Select(one => one.Replace("ring ", "", StringComparison.Ordinal)).Where(one => !one.StartsWith("coin", StringComparison.Ordinal))));
        }

        void Meets(string who)
        {
            street.Roster.Walk(street.Of(who), new(Outside.X, 0, Outside.Z + 2), 0);
            StandAt(stage, Outside, new(Outside.X, 1, Outside.Z + 2));
            Wait(stage, .1f);
        }
    });

    /// <summary>Given back to whoever it belongs to, nothing is left of it, and they say no more about it. So it is with what goes to a fence.</summary>
    [Fact]
    public void What_is_given_back_is_theirs_and_what_a_fence_buys_is_nobodys_any_more() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        ActorId neighbour = street.Of("neighbour");
        StandAt(stage, AtTable, StreetMap.Ring.Centre);
        Assert.Null(stage.Ask(new("take", "ring")));
        street.Roster.Walk(neighbour, Outside with { Z = 2.5f }, 0);
        StandAt(stage, Outside, new(Outside.X, 1, 2.5f));
        Assert.Null(stage.Ask(new("give", "neighbour")));
        Assert.Equal("You give 1 ring back to the neighbour.", street.ForThePlayer);
        Assert.Equal(("nothing", "5 coin, 1 ring"), (street.Carries(street.Player), street.Carries(neighbour)));
        Wait(stage, .2f);
        stage.Reload();
        street = Still(stage);
        Assert.Equal("5 coin, 1 ring", street.Carries(street.Of("neighbour")));
        Assert.Null(street.Ledger.NotesOf(street.Of("neighbour")));
        Assert.NotNull(stage.Ask(new("give", "neighbour")));

        // The cousin at the counter asks no questions.
        street = Fresh(stage);
        StandAt(stage, AtTable, StreetMap.Ring.Centre);
        Assert.Null(stage.Ask(new("take", "ring")));
        street.Roster.Send(street.Of("keeper"), Whereabouts.Nowhere("arrested"));
        Wait(stage, .2f);
        ActorId cousin = street.Of("cousin");
        Still(stage);
        street.Roster.Walk(cousin, StreetMap.Counter, 0);
        Assert.True(street.Contents.Change(cousin, (edit, pack) => street.Goods.Put(edit, pack, Wares.Coin, 5)));
        StandAt(stage, StreetMap.AtCounter, StreetMap.Counter + Vector3.UnitY);
        Assert.Null(stage.Ask(new("sell", "cousin")));
        stage.Reload();
        street = Still(stage);
        Assert.Contains("ring", Marks(street, street.Shelf));
        List<Lot> known = [];
        street.Whose.Claimed(street.Of("neighbour"), street.Shelf, known);
        Assert.Empty(known);
        Assert.Empty(street.Warned);
    });

    /// <summary>What is told of a sale says whose it was before it, also when that ends with it, and which stack it is now.</summary>
    [Fact]
    public void A_sale_says_whose_it_was_and_where_it_is_now() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        StandAt(stage, AtTable, StreetMap.Ring.Centre);
        Assert.Null(stage.Ask(new("take", "ring")));
        street.Roster.Send(street.Of("keeper"), Whereabouts.Nowhere("arrested"));
        Wait(stage, .2f);
        ActorId cousin = street.Of("cousin");
        Still(stage);
        street.Roster.Walk(cousin, StreetMap.Counter, 0);
        Assert.True(street.Contents.Change(cousin, (edit, pack) => street.Goods.Put(edit, pack, Wares.Coin, 5)));
        StandAt(stage, StreetMap.AtCounter, StreetMap.Counter + Vector3.UnitY);
        HoldsThings own = Contents.PackOf(Player(street))!;
        Handed sold = Deal("sell");
        Assert.Equal((StreetGoods.Ring.Id, StreetOwners.House, null, own.Container.Owner, street.Shelf.Container.Owner), (sold.Item, sold.Of, sold.With, sold.From, sold.To));
        Lot ring = LotIn(street, "shelf", "ring");
        Assert.Equal((ring.Unique, Mark.None), (sold.Unique, street.Whose.MarkOf(ring)));

        // One loaf they have stolen, and one is theirs. The one they buy goes to their own.
        Assert.Null(street.Uses.Begin(street.Player, "shelf", "take", new Portion(LotIn(street, "shelf", "bread"), 1)));
        Assert.Null(street.Uses.Begin(street.Player, "cousin", "buy"));
        Assert.Equal(["bread 1", "bread 1 (not yours)", "coin 4"], Pack(street));
        Handed bought = Deal("buy");
        Assert.Equal((StreetOwners.Shop, null), (bought.Of, bought.With));
        Lot loaf = own.Lots.Single(lot => lot.Stack == bought.Stack);
        Assert.Equal((StreetGoods.Bread.Id, 2UL, Mark.None), (loaf.Item, loaf.Count, street.Whose.MarkOf(loaf)));
        Assert.NotEqual(LotIn(street, "shelf", "bread").Stack, loaf.Stack);
        Assert.Empty(street.Warned);

        Handed Deal(string verb)
        {
            Assert.True(street.Uses.TryGet("cousin", out Usable at));
            Trades counter = at.Actor.Get<Trades>();
            Handover hands = new();
            Assert.Null(counter.Do(new Asking(street.Player, Player(street), at) { Hands = hands }, counter.Verbs.Single(one => one.Name == verb)));
            return Assert.Single(hands.Went);
        }
    });

    /// <summary>The counter and the shelf make the same deal, and both say before anybody presses anything why nothing would come of it.</summary>
    [Fact]
    public void The_counter_and_the_shelf_say_the_same() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        StandAt(stage, StreetMap.AtCounter, StreetMap.Counter + Vector3.UnitY);
        Assert.NotEmpty(street.Shelf.Lots);
        Portion loaf = new(LotIn(street, "shelf", "bread"), 1);
        Assert.Equal(("You haven't enough coins.", "You haven't enough coins."), (Why("keeper", "buy", null), Why("shelf", "buy", loaf)));
        Assert.True(street.Contents.Change(street.Player, (edit, pack) => street.Goods.Put(edit, pack, Wares.Coin, 2)));
        Assert.Equal((null, null), (Why("keeper", "buy", null), Why("shelf", "buy", loaf)));

        Assert.True(street.Contents.Change(street.Player, (edit, pack) => street.Goods.Put(edit, pack, Wares.Apple, StreetGoods.Carries)));
        Assert.Equal(("You can't carry any more.", "You can't carry any more."), (Why("keeper", "buy", null), Why("shelf", "buy", loaf)));
        string before = $"{string.Join(", ", Pack(street))}; {InIt(street, "shelf")}; {street.Carries(street.Of("keeper"))}";
        Assert.Equal("You can't carry any more.", street.Uses.Begin(street.Player, "keeper", "buy")?.Why);
        Assert.Equal(before, $"{string.Join(", ", Pack(street))}; {InIt(street, "shelf")}; {street.Carries(street.Of("keeper"))}");

        Assert.Empty(street.Warned);

        string? Why(string thing, string verb, Portion? what)
        {
            List<Use> uses = [];
            Assert.True(street.Uses.TryGet(thing, out Usable at));
            street.Uses.Of(street.Player, at, uses, what);
            return uses.Single(use => use.Verb.Name == verb).WhyNot;
        }
    });

    /// <summary>The keeper is away and pays all the same, out of the purse they have with them, and has that much less when they are seen again.</summary>
    [Fact]
    public void Somebody_who_is_not_here_can_take_part_in_a_deal() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        ActorId keeper = street.Of("keeper");
        ulong had = Coins();
        street.Roster.Send(keeper, Whereabouts.Nowhere("arrested"));
        Wait(stage, .2f);
        Assert.False(street.Roster.TryGet(keeper, out _));
        Goes fine = new(keeper, street.Player, Wares.Coin.Id, 2);
        Assert.Equal(2UL, street.Contents.Do(new Deal(fine), out _)?.Count(fine));
        Assert.Equal(had - 2, Coins());
        Assert.Null(street.Contents.Do(new Deal(new Goes(keeper, street.Player, Wares.Coin.Id, had)), out Refused? why));
        Assert.Equal((ContainerStop.SourceShort, had - 2), (why!.Value.Stop, Coins()));
        stage.Reload();
        street = ((StreetScene)stage.Scene).Street;
        Assert.Equal(had - 2, Coins());
        Assert.Empty(street.Warned);

        ulong Coins()
        {
            ulong all = 0;
            Assert.True(street.Contents.Change(street.Of("keeper"), (_, pack) => all = street.Goods.Containers.Read(pack).Stacks.Where(stack => stack.Definition == Wares.Coin.Id).Aggregate(0UL, (sum, stack) => sum + stack.Quantity)));
            return all;
        }
    });

    /// <summary>What the neighbour has lent is still the neighbour's, and nobody calls it stolen.</summary>
    [Fact]
    public void What_is_lent_is_theirs_and_is_not_stolen() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        StandAt(stage, StreetMap.AtWell, StreetMap.Key.Centre);
        Assert.Equal("E: Steal the key (the neighbour's) (hold for more)", Point(stage).Shown);
        street.Roster.Walk(street.Of("neighbour"), StreetMap.AtWell + new Vector3(1.5f, 0, 0), 0);
        Assert.Null(stage.Ask(new("ask", "neighbour")));
        Assert.Contains("Take it, and bring it back", street.ForThePlayer);
        stage.Reload();
        street = Still(stage);
        StandAt(stage, StreetMap.AtWell, StreetMap.Key.Centre);
        // Whose it is they still read, but nobody would mind, and a tap does it.
        Assert.Equal("E: Take the key (the neighbour's)", Point(stage).Shown);
        // It is lent to the player, and to nobody else who comes by.
        Assert.True(street.Uses.TryGet("key", out Usable key));
        Assert.Equal((Leave.Lent, Leave.No), (street.Uses.May(street.Player, key, street.Contents.Take.Verb), street.Uses.May(street.Of("keeper"), key, street.Contents.Take.Verb)));
        street.Roster.Walk(street.Of("neighbour"), StreetMap.AtWell + new Vector3(1.5f, 0, 0), 0);
        Assert.Null(Tap(stage.Hands!));
        Wait(stage, .2f);
        stage.Reload();
        street = Still(stage);
        Assert.Equal(["house-key house Lent"], Marks(street, Contents.PackOf(Player(street))!));
        Assert.DoesNotContain(Told(street), said => said.Contains("not yours", StringComparison.Ordinal) || said.Contains("sees you", StringComparison.Ordinal));

        street.Roster.Walk(street.Of("neighbour"), StreetMap.AtWell + new Vector3(1.5f, 0, 0), 0);
        StandAt(stage, StreetMap.AtWell, StreetMap.AtWell + new Vector3(1.5f, 1, 0));
        Assert.Null(stage.Ask(new("give", "neighbour")));
        stage.Reload();
        street = Still(stage);
        Assert.Equal(("nothing", "5 coin, 1 house-key"), (street.Carries(street.Player), street.Carries(street.Of("neighbour"))));
        Assert.Empty(street.Warned);
    });

    /// <summary>What the player puts down stays theirs, in the shop too, and in the neighbour's chest.</summary>
    [Fact]
    public void What_you_put_down_stays_yours_in_a_shop_too() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Assert.True(street.Contents.Change(street.Player, (edit, pack) => street.Goods.Put(edit, pack, Wares.Apple, 3)));
        StandAt(stage, new(-6.6f, 0, .3f), new(-6.6f, 0, -.5f));
        Assert.Null(stage.Ask(Asked.Read("drop apple 1")!.Value));
        string bag = Assert.Single(street.Things.Lying);
        Assert.Null(Do(street, "chest", "open"));
        Stand(stage, "chest");
        for (int i = 0; i < 2; i++) Assert.Null(stage.Ask(new("search", "chest")));
        Assert.Null(stage.Ask(Asked.Read("put apple 2")!.Value));
        stage.Reload();
        street = Still(stage);
        // Among the neighbour's six there are two that aren't theirs.
        Assert.Equal("apple 6, apple 2, bread 2, coin 8", InIt(street, "chest"));
        Assert.Contains("apple player ", Marks(street, In("chest")));
        Stand(stage, "chest");
        Assert.Null(stage.Ask(new("search", "chest")));
        stage.Look();
        Assert.Contains("   apple 2\n", stage.Hands!.Shown);
        stage.Hands.Search!.Close();

        // And what lies in the shop is taken back with a tap. The keeper would have to mean it.
        ActorId keeper = street.Of("keeper");
        street.Roster.Walk(keeper, new(-7.2f, 0, .3f), 0);
        Assert.True(street.Things.TryGet(bag, out Usable lies));
        Assert.True(street.Uses.May(keeper, lies, street.Contents.Take.Verb) is Leave.No);
        StandAt(stage, new(-6.6f, 0, .3f), lies.Placed.At);
        Assert.Equal("E: Take the bag (hold for more)", Point(stage).Shown);
        Assert.Null(Tap(stage.Hands!));
        Assert.Equal(["apple 1"], Pack(street));
        Assert.DoesNotContain(Told(street), said => said.Contains("sees you", StringComparison.Ordinal));
        Assert.Empty(street.Warned);

        HoldsThings In(string thing) => street.Contents.TryGet(thing, out HoldsThings? its) ? its : throw new InvalidOperationException(thing);
    });

    /// <summary>On a body things lie where somebody has put them, also after a save, whether there is a single thing among them or only piles.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_lies_on_a_body_stays_where_it_was_put(bool onlyPiles) => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        StandAt(stage, AtTraveller, StreetMap.Lies + Vector3.UnitY * .15f);
        Assert.Null(stage.Ask(new("search", "traveller")));
        if (onlyPiles) Assert.Null(stage.Ask(new("take", "ring")));
        Search search = stage.Hands!.Search!;
        Drag(0, 7, half: false);
        Drag(7, 10, half: true);
        string laid = Laid(search);
        Assert.Equal($"- | {(onlyPiles ? "-" : "ring 1")} | - | - | - | - | - | coin 7 | - | - | coin 7 | -", laid);
        for (int i = 0; i < 2; i++)
        {
            stage.Reload();
            street = Still(stage);
            StandAt(stage, AtTraveller, StreetMap.Lies + Vector3.UnitY * .15f);
            Assert.Null(stage.Ask(new("search", "traveller")));
            Assert.Equal(laid, Laid(stage.Hands!.Search!));
        }
        Assert.Empty(street.Warned);

        void Drag(int from, int to, bool half)
        {
            search.Choose(false, from);
            Assert.Null(search.PickUp(half));
            search.Choose(false, to);
            Assert.Null(search.PutDown());
        }

        static string Laid(Search search) => string.Join(" | ", search.Open.Places.Select(there => there is SearchLine line ? $"{line.Lot.Item.Value} {line.Lot.Count}" : "-"));
    });

    /// <summary>Nobody knows who the traveller was. His ring is never the player's, and nobody asks for it.</summary>
    [Fact]
    public void What_a_stranger_had_who_is_gone_stays_his_and_nobody_comes_for_it() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        StandAt(stage, AtTraveller, StreetMap.Lies + Vector3.UnitY * .15f);
        Assert.Null(stage.Ask(new("search", "traveller")));
        Assert.Null(stage.Ask(new("take", "ring")));
        stage.Reload();
        street = Still(stage);
        street.Roster.ClearBody(street.Of("traveller"));
        Wait(stage, .2f);
        stage.Reload();
        street = Still(stage);
        Assert.Contains("ring traveller Found", Marks(street, Contents.PackOf(Player(street))!));
        foreach (string who in (string[])["neighbour", "keeper"])
        {
            street.Roster.Walk(street.Of(who), Outside with { Z = 2.5f }, 0);
            StandAt(stage, Outside, new(Outside.X, 1, 2.5f));
            Wait(stage, .1f);
            Assert.NotNull(stage.Ask(new("give", who)));
        }
        Assert.DoesNotContain(Told(street), said => said.Contains("not yours", StringComparison.Ordinal));
        Assert.Equal("traveller", street.Whose.Now(street.Whose.Of(Contents.PackOf(Player(street))!.Lots[^1])).Person is ActorId his ? street.NameOf(his) : "");
        Assert.Empty(street.Warned);
    });

    /// <summary>Whoever is caught taking something has it, and was seen, at the counter as at the barrel. Behind a wall or a shut door nobody sees it.</summary>
    [Fact]
    public void Whoever_is_caught_has_it_and_was_seen() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        // The keeper stands behind the counter, with the shutter up.
        StandAt(stage, StreetMap.AtCounter, StreetMap.Shelf.Centre);
        Assert.Null(stage.Ask(new("search", "shelf")));
        Assert.Null(stage.Ask(Asked.Read("take bread 2")!.Value));
        Assert.Equal("You take 2 bread from the shelf. The keeper sees you.", street.ForThePlayer);
        Assert.Equal("2 bread", street.Carries(street.Player));
        street.Roster.Walk(street.Of("keeper"), StreetMap.AtBarrel + new Vector3(1, 0, 0), Facing.Yaw(StreetMap.Barrel.Centre - (StreetMap.AtBarrel + new Vector3(1, 0, 0))));
        Assert.Null(Do(street, "barrel", "open"));
        Stand(stage, "barrel");
        Assert.Null(stage.Ask(new("search", "barrel")));
        Assert.Null(stage.Ask(Asked.Read("take apple 2")!.Value));
        Assert.Equal("You take 2 apple from the barrel. The keeper sees you.", street.ForThePlayer);

        // In the house, the neighbour is just outside the door. Shut, it hides what happens in there, and open it doesn't.
        foreach (bool shut in (bool[])[true, false])
        {
            street = Fresh(stage);
            if (shut) street.Opening("house-door").Close();
            else street.Opening("house-door").Open();
            Wait(stage, 1);
            street.Roster.Walk(street.Of("neighbour"), new(4.6f, 0, -1.35f), Facing.Yaw(StreetMap.Ring.Centre - new Vector3(4.6f, 0, -1.35f)));
            street.Roster.Walk(street.Of("keeper"), new(9, 0, 8), 0);
            StandAt(stage, new(7.6f, 0, -.6f), StreetMap.Ring.Centre);
            Assert.Null(stage.Ask(new("take", "ring")));
            Assert.Equal(shut ? "You take the ring (1 ring)." : "You take the ring (1 ring). The neighbour sees you.", street.ForThePlayer);
        }
    });

    /// <summary>The keeper is dead: the goods are the shop's, and the cousin sells them. What he had on him goes to his family.</summary>
    [Fact]
    public void A_shopkeeper_dies_and_the_goods_stay_the_shops()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            StreetSave save;
            using (StreetScene alive = new(new Making(engine, new())))
            {
                ActorId dies = alive.Street.Of("keeper");
                save = alive.Street.Save();
                save = save with { People = save.People with { Entries = [.. save.People.Entries.Where(one => one.Id != dies), new(dies, alive.Street.Ledger.OriginOf(dies)) { Fate = Fate.Dead }] } };
            }
            using StreetScene scene = new(new Making(engine, new()), save);
            Crossroads.Street.Street street = scene.Street;
            ActorId keeper = street.Of("keeper"), cousin = street.Of("cousin");
            for (int i = 0; i < 60; i++) street.Step(Step, StreetMap.AtCounter, 0);
            Assert.Equal(cousin, street.ShopKeeper);
            Assert.Equal(StreetOwners.Shop, street.Whose.Now(street.Whose.Of("shelf")));
            Assert.True(street.Whose.IsTheirs(cousin, StreetOwners.Shop));
            Assert.True(street.Roster.TryGet(keeper, out Actor? body));
            Assert.Equal(Owner.Of(cousin), street.Whose.Now(street.Whose.Of(Contents.PackOf(body)!.Lots[0])));
            // The player buys from the one there is now, and to take it is still to steal it.
            Assert.True(street.Roster.TryGet(cousin, out Actor? theirs));
            theirs.Remove<IMind>();
            street.Roster.Walk(cousin, StreetMap.Counter, 0);
            Assert.True(street.Contents.Change(street.Player, (edit, pack) => street.Goods.Put(edit, pack, Wares.Coin, 1)));
            Assert.Null(street.Uses.Begin(street.Player, "cousin", "buy"));
            Assert.Equal(["bread 1"], Pack(street));
            Assert.Equal("3 coin", street.Carries(cousin));
            Assert.Null(street.Uses.Begin(street.Player, "shelf", "take", new Portion(LotIn(street, "shelf", "bread"), 1)));
            Assert.Equal(["bread 1", "bread 1 (not yours)"], Pack(street));
            Assert.Contains("The cousin sees you.", street.ForThePlayer);
            Assert.Empty(street.Warned);
        });
    }

    /// <summary>By themselves, on their rounds: the ring lies on the shop's shelf, and the neighbour comes to the counter for a word.</summary>
    [Fact]
    public void The_neighbour_finds_their_ring_on_the_shelf_by_themselves() => Play(stage =>
    {
        Crossroads.Street.Street street = ((StreetScene)stage.Scene).Street;
        StandAt(stage, AtTable, StreetMap.Ring.Centre);
        Assert.Null(stage.Ask(new("take", "ring")));
        for (int i = 0; i < 600 && Vector3.Distance(street.Roster.StandingOf(street.Of("keeper")).Feet, StreetMap.Counter) > .5f; i++) Wait(stage, .2f);
        StandAt(stage, StreetMap.AtCounter, StreetMap.Counter + Vector3.UnitY);
        Assert.Null(stage.Ask(new("sell", "keeper")));
        Vector3 away = new(8, 0, 9);
        for (int i = 0; i < 60 * 4 && InIt(street, "shelf").Contains("ring", StringComparison.Ordinal); i++) street.Step(.25f, away, 0);
        Assert.Equal("The neighbour takes 1 ring from the shelf.", Told(street).Last(said => said.Contains("ring", StringComparison.Ordinal)));
        Assert.Empty(street.Warned);
    });

    private static Actor Player(Crossroads.Street.Street street) => street.Roster.TryGet(street.Player, out Actor? you) ? you : throw new InvalidOperationException("There is no player.");

    private static void StandAt(Stage stage, Vector3 at, Vector3 looks)
    {
        stage.Player.Place(at with { Y = .02f }, 0);
        stage.Step(default, Step);
        stage.Player.LookAt(looks);
        stage.Sight.Look(stage.Player.Gaze, stage.Played);
    }

    /// <summary>Everything in something with whose it is and with what leave, as far as that is marked: "ring house No".</summary>
    private static List<string> Marks(Crossroads.Street.Street street, HoldsThings its) => [.. its.Lots.Select(lot => (lot, Mark: street.Whose.MarkOf(lot)))
        .Select(one => one.Mark == Mark.None ? one.lot.Item.Value : $"{one.lot.Item.Value} {(one.Mark.Of.Person is ActorId who ? street.NameOf(who) : one.Mark.Of.Group ?? "")} {one.Mark.With}")];
}
