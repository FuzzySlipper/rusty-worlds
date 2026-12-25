using System.Numerics;
using System.Text.Json;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Walking;
using Asked = RustyWorlds.Playing.Asked;

namespace RustyWorlds.Tests.Handling;

/// <summary>What docs/things.md says of whose a thing is.</summary>
public sealed class WhoseTests
{
    private static readonly Vector3 Before = new(0, 0, -1);
    private static readonly Owner Smiths = Owner.Of("smiths"), Shop = Owner.Of("shop"), Town = Owner.Of("town");
    private readonly Folk folk = new();
    private readonly Cottage game;
    private readonly Larder larder;
    private readonly Larder.Pack pack;
    private readonly ActorId mara;

    public WhoseTests()
    {
        game = Made(folk);
        larder = game.Larder;
        pack = larder.PackFor(game.Player, 100);
        mara = game.Put("keeper", new(4, 0, 0), "Mara");
        folk.Members[mara] = "smiths";
        folk.Said[Owner.Of(mara)] = "Mara's";
    }

    /// <summary>A cottage where what stands to the north is the smiths', and the rest nobody's.</summary>
    private static Cottage Made(Folk folk)
    {
        Cottage game = new(owners: folk);
        game.Village.Walls.Add((new(-30, -1, -30), new(30, 0, 30)));
        game.Made = (kind, thing) =>
        {
            thing.Give(game.Larder.Bag()).Give(new Loose()).Give(new Called(Sort: kind));
            return Cottage.Bag;
        };
        return game;
    }

    private Ownership Whose => game.Ownership!;
    private HoldsThings PackOf(ActorId who) => Contents.PackOf(game.Of(who))!;
    private HoldsThings In(string thing) => game.Contents.TryGet(thing, out HoldsThings? its) ? its : throw new InvalidOperationException(thing);
    private Refusal? Do(string verb, string thing, Lot? lot = null, ulong? many = null) => Do(game.Player, verb, thing, lot, many);
    private Refusal? Do(ActorId who, string verb, string thing, Lot? lot = null, ulong? many = null) => game.Uses.Begin(who, thing, verb, lot is Lot some ? new Portion(some, many ?? some.Count) : null);
    private Lot Line(HoldsThings its, string item, int which = 0) => its.Lines.Where(lot => lot.Item.Value == item).ElementAt(which);

    /// <summary>What can be done with some of what a thing holds, with a star for what somebody would mind.</summary>
    private string Words(string thing, Lot? lot = null, ulong? many = null, ActorId? who = null)
    {
        List<Use> uses = [];
        Assert.True(game.Uses.TryGet(thing, out Usable usable));
        game.Uses.Of(who ?? game.Player, usable, uses, lot is Lot some ? new Portion(some, many ?? some.Count) : null);
        return string.Join(", ", uses.Select(use => $"{use.Words}{(use.Minded ? "*" : "")}"));
    }

    /// <summary>Everything somebody has or a thing holds, stack by stack, with how it is marked: "apple 3 smiths No".</summary>
    private string Marked(HoldsThings its) => string.Join(", ", its.Lots.Select(lot => $"{lot.Item.Value} {lot.Count}{(Whose.MarkOf(lot) is { Of.IsNobody: false } mark ? $" {Named(mark.Of)}{(mark.With is Leave with ? $" {with}" : "")}" : "")}"));
    private string Named(Owner owner) => owner.Person is ActorId who ? game.Names[who] : owner.ToString();

    /// <summary>
    /// Two apples on one line, one their own and one lent, and one of them has to stay for a quest. Two can't be eaten, and then
    /// nothing comes of it either. One can, and it is the one that may go.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void What_has_to_stay_is_not_eaten_and_does_nobody_any_good(int stays)
    {
        PackUsesTests.Remedies remedies = new(game);
        game.Of(game.Player).Give(new PackUses(game.Contents, remedies));
        game.Village.Harm.Hurt(game.Player, new Blow(8, "a fall"));
        larder.Put(pack, Larder.Apple, 1);
        larder.Put(pack, Larder.Apple, 1, mark: new(Smiths, Leave.Lent));
        Lot[] lots = [.. PackOf(game.Player).Lots];
        pack.Stays = lots[stays].Stack;
        Assert.Equal(2ul, Line(PackOf(game.Player), "apple").Count);
        Assert.Equal("It has to stay where it is.", game.Ask(new("eat", "apple", 2))?.Why);
        Assert.Equal((2d, 0f, 0), (game.Village.LifeOf(game.Player), game.Uses.Owed(game.Player), remedies.Did.Count));
        Assert.Null(game.Ask(new("eat", "apple")));
        Assert.Equal((3d, lots[stays].Stack), (game.Village.LifeOf(game.Player), PackOf(game.Player).Lots.Single().Stack));
        Assert.Empty(game.Warned);
    }

    // Whose it is.

    [Fact]
    public void What_isnt_said_is_taken_from_what_is_around_it()
    {
        game.Add("table", Before);
        game.Add("cup", new(3, 0, 5), new Belongs(Whose, like: "table"));
        game.Add("stone", new(0, 0, 5));
        game.Add("barrel", new(2, 0, 5), new Belongs(Whose, Shop));
        Assert.Equal((Smiths, Smiths, Owner.Nobody, Shop), (Whose.Of("table"), Whose.Of("cup"), Whose.Of("stone"), Whose.Of("barrel")));
        // It goes by the place it began in, and not by the one it has been carried to.
        game.Things.Move("stone", Cottage.Spot(new(1, 0, -4), 0));
        Assert.Equal(Owner.Nobody, Whose.Of("stone"));
        // Once the table has gone, the cup is whoever's the place is that it stands in.
        game.Things.Remove("table");
        Assert.Equal(Owner.Nobody, Whose.Of("cup"));
        Assert.Equal(Owner.Nobody, Whose.Of("there is no such thing"));
    }

    [Fact]
    public void Things_that_go_by_each_other_end_somewhere()
    {
        game.Add("one", Before, new Belongs(Whose, like: "other"));
        game.Add("other", Before, new Belongs(Whose, like: "one"));
        Assert.Equal(Smiths, Whose.Of("one"));
    }

    [Fact]
    public void A_thing_changes_hands_and_only_that_is_saved()
    {
        void Furnish(Cottage game)
        {
            game.Add("bench", Before, new Belongs(game.Ownership!, Smiths));
            game.Add("barrel", new(2, 0, 5), new Belongs(game.Ownership!, Shop));
        }
        Furnish(game);
        game.Of("bench").Get<Belongs>().Becomes(Owner.Of(mara));
        Assert.Equal("bench", Assert.Single(game.Changed).Id);
        Cottage later = Loaded(Furnish);
        Assert.Equal((Owner.Of(mara), Shop), (later.Ownership!.Of("bench"), later.Ownership.Of("barrel")));
    }

    // What the words say.

    [Fact]
    public void They_are_told_before_they_touch_it()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 3)), new Lid());
        Assert.Equal("Look inside (the smiths')*, Open (the smiths')*", Words("chest"));
        Assert.Equal("Take (the smiths')*", Words("chest", larder.Lot("chest", "apple")));
        // Whoever is of the house isn't told whose it is, and nobody minds.
        larder.PackFor(mara);
        Assert.Equal("Look inside, Open", Words("chest", who: mara));
        Assert.Equal("Take", Words("chest", larder.Lot("chest", "apple"), who: mara));
        game.Add("own", new(0, 0, 1), larder.Chest(), new Belongs(Whose, Owner.Of(game.Player)));
        Assert.Equal("Look inside", Words("own"));
    }

    [Fact]
    public void Its_owner_is_asked_and_may_say_yes()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 3)));
        folk.Asked = (_, verb, _) => verb.Name == "search" ? Leave.Lent : Leave.No;
        Assert.Equal("Look inside (the smiths')", Words("chest"));
        folk.Asked = (_, verb, _) => verb.Name == "search" ? Leave.Free : Leave.No;
        Assert.Equal("Look inside", Words("chest"));
        // Of water from the well what they take is theirs.
        folk.Asked = (_, _, _) => Leave.Free;
        Assert.Equal("Take", Words("chest", larder.Lot("chest", "apple")));
        Assert.Null(Do("take", "chest", larder.Lot("chest", "apple"), 2));
        Assert.Equal("apple 2", Marked(PackOf(game.Player)));
    }

    /// <summary>A bag that somebody dropped says whose the things in it are. One that nobody has opened isn't opened for that.</summary>
    [Fact]
    public void A_bag_and_a_single_thing_are_whosever_what_is_in_them_is()
    {
        game.Add("bag", new(0, 0, 1), larder.Bag());
        larder.Put(In("bag").Container, Larder.Apple, 1);
        larder.Put(In("bag").Container, Larder.Coin, 4, mark: new(Shop));
        Assert.Equal("Look inside (the shop's)*, Take it (the shop's)*", Words("bag"));
        // Whoever asks beforehand is told the same: the shop minds, and it is no matter that the ground is nobody's.
        Assert.True(game.Uses.TryGet("bag", out Usable bag));
        Assert.Equal(Leave.No, game.Uses.May(game.Player, bag, Larder.Whole.Verb));
        game.Add("hammer", Before, new HoldsThings(game.Contents) { Whole = Larder.Whole, GoesWhenEmpty = true, Fills = filling => larder.Put(filling, (Larder.Hammer, 1)) });
        Assert.Equal("Take it (the smiths')*", Words("hammer"));
        HoldsThings sack = new(game.Contents) { Look = Larder.Look, GoesWhenEmpty = true, Fills = filling => larder.Put(filling, (Larder.Apple, 1)) };
        game.Add("sack", new(.5f, 0, -1), sack);
        Assert.Equal("Look inside (the smiths')*", Words("sack"));
        Assert.Null(sack.Filled);
    }

    // Taking and putting back.

    [Fact]
    public void What_is_taken_stays_its_owners_and_it_is_known_how_they_came_by_it()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 9), (Larder.Hammer, 1)));
        Assert.Null(Do("take", "chest", larder.Lot("chest", "apple"), 2));
        folk.Asked = (_, _, _) => Leave.Lent;
        Assert.Null(Do("take", "chest", larder.Lot("chest", "hammer")));
        folk.Asked = (_, _, _) => Leave.InTrust;
        Assert.Null(Do("take", "chest", larder.Lot("chest", "apple"), 1));
        Assert.Equal("apple 2 smiths No, apple 1 smiths InTrust, hammer 1 smiths Lent", Marked(PackOf(game.Player)));
        // Back where they were they are like the rest again.
        foreach (Lot lot in PackOf(game.Player).Lines.ToArray()) Assert.Null(Do("put", "chest", lot));
        Assert.Equal(("", "apple 9, hammer 1"), (Marked(PackOf(game.Player)), Marked(In("chest"))));
    }

    [Fact]
    public void What_was_done_says_whose_it_was_and_with_what_leave()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 9), (Larder.Coin, 5)));
        Assert.Null(Do("take", "chest", larder.Lot("chest", "apple"), 2));
        Used used = game.All[^1];
        Assert.Equal((true, Smiths, Smiths, Leave.No), (used.Minded, used.Whose, used.Hands!.Went[0].Of, used.Hands.Went[0].With));
        // Nobody can tell their coins from others once they are in a purse. They were taken all the same.
        Assert.Null(Do("take", "chest", larder.Lot("chest", "coin"), 3));
        Assert.Equal((Smiths, Leave.No), (game.All[^1].Hands!.Went[0].Of, game.All[^1].Hands!.Went[0].With));
        Assert.Equal("apple 2 smiths No, coin 3", Marked(PackOf(game.Player)));
        // Their own needs no leave.
        Assert.Null(Do("drop", "player", Line(PackOf(game.Player), "coin")));
        Assert.Null(Do("take", game.All[^1].Hands!.PutDown!, larder.Lot(game.All[^1].Hands!.PutDown!, "coin")));
        Assert.Equal((false, Owner.Nobody, null), (game.All[^1].Minded, game.All[^1].Whose, game.All[^1].Hands!.Went[0].With));
    }

    [Fact]
    public void What_they_put_down_stays_theirs_in_a_shop_too_and_so_does_what_somebody_carried()
    {
        game.Add("shelf", Before, larder.Chest((Larder.Apple, 4)), new Belongs(Whose, Shop));
        larder.Put(pack, Larder.Apple, 3);
        Assert.Null(Do("put", "shelf", Line(PackOf(game.Player), "apple"), 2));
        Assert.Equal("apple 4, apple 2 player", Marked(In("shelf")));
        // To take their own back takes no leave, and the shop's does.
        Lot[] lots = [.. In("shelf").Lots];
        Assert.Equal(("Take (the shop's)*", "Take"), (Words("shelf", lots[0]), Words("shelf", lots[1])));
        Assert.Null(Do("take", "shelf", lots[1]));
        Assert.Equal("apple 3", Marked(PackOf(game.Player)));

        larder.Put(larder.PackFor(mara), Larder.Hammer, 1);
        Assert.Null(Drop(mara, "hammer"));
        Assert.Equal("hammer 1 Mara", Marked(In(game.All[^1].Hands!.PutDown!)));
    }

    private Refusal? Drop(ActorId who, string item) => game.Uses.Begin(who, game.People.IdOf(who), "drop", new Portion(Line(PackOf(who), item)));

    /// <summary>Whoever hides what they stole and comes back for it hasn't stolen it twice.</summary>
    [Fact]
    public void What_was_taken_once_isnt_taken_from_anybody_again()
    {
        game.Add("chest", Before, larder.Chest((Larder.Hammer, 1)));
        Assert.Null(Do("take", "chest", larder.Lot("chest", "hammer")));
        Assert.Null(Drop(game.Player, "hammer"));
        string bag = game.All[^1].Hands!.PutDown!;
        Assert.Equal("Take (the smiths')", Words(bag, larder.Lot(bag, "hammer")));
        Assert.Null(Do("take", bag, larder.Lot(bag, "hammer")));
        Assert.Equal((false, "hammer 1 smiths No"), (game.All[^1].Minded, Marked(PackOf(game.Player))));
        // Out of the shop it is a theft again, whoever's it was.
        game.Add("shelf", new(0, 0, 1), larder.Chest(), new Belongs(Whose, Shop));
        Assert.Null(Do("put", "shelf", Line(PackOf(game.Player), "hammer")));
        Assert.Equal("Take (the smiths')*", Words("shelf", larder.Lot("shelf", "hammer")));
    }

    /// <summary>What Mara has lent to one is lent to nobody else who finds it where they put it down, also after a load.</summary>
    [Fact]
    public void What_is_lent_to_one_isnt_lent_to_whoever_finds_it()
    {
        ActorId other = game.Put("keeper", new(.5f, 0, 0), "other");
        larder.PackFor(other);
        larder.Put(larder.PackFor(mara), Larder.Hammer, 1);
        Assert.NotNull(game.Contents.Give(PackOf(mara), PackOf(game.Player), new(Line(PackOf(mara), "hammer")), Leave.Lent));
        Assert.Null(Drop(game.Player, "hammer"));
        string bag = game.All[^1].Hands!.PutDown!;
        Is(game, Whose);
        Cottage later = Loaded(later => later.Put("keeper", new(.5f, 0, 0), "other"));
        later.Step();
        Is(later, later.Ownership!);

        // Whoever takes it all the same is seen, and has stolen it. From then on it isn't lent to the first one any more.
        game.LooksOn = (_, _, by) => by.Add(mara);
        Assert.Null(game.Uses.Begin(other, bag, "take", new Portion(larder.Lot(bag, "hammer"))));
        Assert.Equal((true, 1, Leave.No), (game.All[^1].Minded, game.All[^1].Noticed.Count, game.All[^1].Hands!.Went[0].With));
        Assert.Equal("hammer 1 Mara No", Marked(PackOf(other)));
        Assert.Null(Drop(other, "hammer"));
        bag = game.All[^1].Hands!.PutDown!;
        Assert.Equal(("Take (Mara's)*", "Take (Mara's)"), (Words(bag, larder.Lot(bag, "hammer")), Words(bag, larder.Lot(bag, "hammer"), who: other)));

        void Is(Cottage game, Ownership whose)
        {
            Assert.True(game.Contents.TryGet(bag, out HoldsThings? its));
            Assert.Equal(new Mark(Owner.Of(mara), Leave.Lent, game.Player), whose.MarkOf(its.Lots[0]));
            Assert.True(game.Uses.TryGet(bag, out Usable lies));
            Assert.Equal((Leave.Lent, Leave.No), (game.Uses.May(game.Player, lies, Larder.Whole.Verb), game.Uses.May(other, lies, Larder.Whole.Verb)));
            foreach ((ActorId who, bool minded) in ((ActorId, bool)[])[(game.Player, false), (other, true)])
            {
                List<Use> uses = [];
                game.Uses.Of(who, lies, uses);
                Assert.Equal([minded, minded], uses.Select(use => use.Minded));
            }
        }
    }

    /// <summary>In one bag each finds what they had themselves, and takes it with the leave they had it with.</summary>
    [Fact]
    public void What_two_have_put_down_in_one_bag_each_takes_back_as_they_had_it()
    {
        ActorId other = game.Put("keeper", new(.5f, 0, 0), "other");
        larder.Put(pack, Larder.Apple, 2, mark: new(Smiths, Leave.Lent));
        larder.Put(larder.PackFor(other), Larder.Apple, 3, mark: new(Smiths, Leave.Lent));
        game.Add("bag", new(0, 0, 1), larder.Bag());
        Assert.Null(Do("put", "bag", Line(PackOf(game.Player), "apple")));
        Assert.Null(game.Uses.Begin(other, "bag", "put", new Portion(Line(PackOf(other), "apple"))));
        Lot[] lots = [.. In("bag").Lots];
        Assert.Equal([2UL, 3UL], lots.Select(lot => lot.Count));
        Assert.Equal(("Take (the smiths')", "Take (the smiths')*"), (Words("bag", lots[0]), Words("bag", lots[1])));
        Assert.Equal(("Take (the smiths')*", "Take (the smiths')"), (Words("bag", lots[0], who: other), Words("bag", lots[1], who: other)));
        Assert.Null(Do("take", "bag", lots[0]));
        Assert.Null(Do("take", "bag", lots[1]));
        Assert.Equal("apple 2 smiths Lent, apple 3 smiths No", Marked(PackOf(game.Player)));
    }

    /// <summary>What the dead had lent to them, or had stolen, they leave to nobody. It is still its owner's, who is asked.</summary>
    [Fact]
    public void What_the_dead_had_of_somebody_elses_is_no_ones_for_the_taking()
    {
        ActorId bandit = game.Put("keeper", new(0, 0, -1), "bandit");
        larder.Put(larder.PackFor(bandit), Larder.Apple, 2);
        larder.Put(PackOf(bandit).Container, Larder.Hammer, 1, mark: new(Owner.Of(mara), Leave.No));
        folk.Ownerless.Add(bandit);
        game.Village.Harm.Hurt(bandit, new Blow(99, "fall"));
        string body = game.People.IdOf(bandit)!;
        Assert.Equal(("Take", "Take (Mara's)*"), (Words(body, Line(PackOf(bandit), "apple")), Words(body, Line(PackOf(bandit), "hammer"))));
        // A game may well say that they have found it.
        folk.Asked = (asking, _, _) => asking.Of.Person == bandit ? Leave.Found : Leave.No;
        Assert.Null(Do("take", body, Line(PackOf(bandit), "hammer")));
        Assert.Equal("hammer 1 Mara Found", Marked(PackOf(game.Player)));
    }

    /// <summary>A shop has bought in good faith what wasn't the seller's. To take it from there takes the shop's leave too, and it stays its owner's.</summary>
    [Fact]
    public void Whoever_has_somebody_elses_thing_minds_too()
    {
        ActorId stranger = game.Put("keeper", new(-5, 0, 0), "stranger"), bandit = game.Put("keeper", new(-6, 0, 0), "bandit");
        folk.Said[Owner.Of(stranger)] = "the stranger's";
        folk.Asked = (_, _, owner) => owner == Shop ? Leave.No : Leave.Found;
        game.Add("shelf", Before, larder.Chest(), new Belongs(Whose, Shop));
        larder.Put(In("shelf").Container, Larder.Hammer, 1, mark: new(Owner.Of(stranger), Leave.Found));
        larder.Put(In("shelf").Container, Larder.Apple, 1, mark: new(Owner.Of(bandit), Leave.Found));
        Assert.Equal("Take (the shop's)*", Words("shelf", larder.Lot("shelf", "hammer")));
        Assert.Null(Do("take", "shelf", larder.Lot("shelf", "hammer")));
        Assert.Equal("hammer 1 stranger No", Marked(PackOf(game.Player)));
        // Nobody has a claim to what the bandit had, so it is the shop's alone.
        folk.Ownerless.Add(bandit);
        game.Village.Harm.Hurt(bandit, new Blow(99, "fall"));
        Assert.Null(Do("take", "shelf", larder.Lot("shelf", "apple")));
        Assert.Equal("apple 1 shop No, hammer 1 stranger No", Marked(PackOf(game.Player)));
        // Whoever it belongs to takes it back from there, and the shop isn't asked.
        Assert.Null(Do("put", "shelf", Line(PackOf(game.Player), "hammer")));
        larder.PackFor(stranger);
        Assert.Equal("Take", Words("shelf", larder.Lot("shelf", "hammer"), who: stranger));
        // And where the shop lets them, its owner's word holds.
        folk.Asked = (_, _, owner) => owner == Shop ? Leave.Free : Leave.Lent;
        Assert.Equal("Take (the stranger's)", Words("shelf", larder.Lot("shelf", "hammer")));
    }

    // The pack.

    [Fact]
    public void Things_of_one_kind_are_one_line_and_their_own_go_first()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 5)));
        game.Add("own", new(0, 0, 1), larder.Chest(), new Belongs(Whose, Owner.Of(game.Player)));
        Assert.Null(Do("take", "chest", larder.Lot("chest", "apple"), 3));
        larder.Put(pack, Larder.Apple, 4);
        HoldsThings its = PackOf(game.Player);
        Lot line = Assert.Single(its.Lines);
        Assert.Equal((7UL, 3UL, 2), (line.Count, Whose.NotTheirs(game.Player, line), its.Lots.Count));
        // As long as it is only their own that go, nobody else has a part in it.
        Assert.Equal(("Put in", "Put in (the smiths')"), (Words("own", line, 4), Words("own", line, 5)));
        Assert.Null(Do("put", "own", line, 5));
        Assert.Equal(("apple 2 smiths No", "apple 1 smiths No, apple 4"), (Marked(its), Marked(In("own"))));
        // What they mean is still the line it was, and there is less of it.
        Assert.Equal("There are only 2 left.", Do("put", "own", line)!.Why);
    }

    [Fact]
    public void Into_its_owners_chest_goes_first_what_belongs_there()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 5)));
        Assert.Null(Do("take", "chest", larder.Lot("chest", "apple"), 3));
        larder.Put(pack, Larder.Apple, 4);
        Assert.Null(Do("put", "chest", Line(PackOf(game.Player), "apple"), 4));
        Assert.Equal(("apple 3", "apple 5, apple 1 player"), (Marked(PackOf(game.Player)), Marked(In("chest"))));
    }

    [Fact]
    public void What_is_used_up_is_their_own_as_long_as_there_is_any()
    {
        larder.Put(pack, Larder.Apple, 3, mark: new(Smiths, Leave.Lent));
        larder.Put(pack, Larder.Apple, 4);
        Lot line = Line(PackOf(game.Player), "apple");
        Assert.True(game.Contents.Change(game.Player, (edit, _) => game.Contents.UseUp(edit, new(line, 2))));
        Assert.True(game.Contents.Change(game.Player, (edit, its) => edit.Use(its, Larder.Apple.Id, 1)));
        Assert.Equal("apple 3 smiths Lent, apple 1", Marked(PackOf(game.Player)));
        line = Line(PackOf(game.Player), "apple");
        Assert.False(game.Contents.Change(game.Player, (edit, _) => game.Contents.UseUp(edit, new(line, 5))));
        Assert.True(game.Contents.Change(game.Player, (edit, _) => game.Contents.UseUp(edit, new(line, 2))));
        Assert.Equal("apple 2 smiths Lent", Marked(PackOf(game.Player)));
    }

    /// <summary>What they carry of somebody else's needs a slot of its own, and the words know that before.</summary>
    [Fact]
    public void Whether_there_is_room_depends_on_whose_it_is()
    {
        folk.Asked = (_, _, _) => Leave.No;
        game.Add("chest", Before, larder.Chest((Larder.Apple, 5)));
        pack.Only = 1;
        larder.Put(pack, Larder.Apple, 1);
        Assert.Equal("You have no room for it.", Do("take", "chest", larder.Lot("chest", "apple"), 2)!.Why);
        folk.Asked = (_, _, _) => Leave.Free;
        Assert.Null(Do("take", "chest", larder.Lot("chest", "apple"), 2));
        Assert.Equal("apple 3", Marked(PackOf(game.Player)));
    }

    // Changing hands.

    [Fact]
    public void A_gift_is_theirs_and_nobody_can_give_away_what_isnt_theirs()
    {
        HoldsThings own = PackOf(game.Player), hers = Of(larder.PackFor(mara), mara);
        larder.Put(own.Container, Larder.Apple, 5);
        larder.Put(own.Container, Larder.Hammer, 1, mark: new(Shop, Leave.No));
        Handover given = game.Contents.Give(own, hers, new(Line(own, "apple"), 2))!;
        Assert.Equal((2UL, Owner.Of(game.Player), null), (given.Went[0].Count, given.Went[0].Of, given.Went[0].With));
        Assert.Equal(("apple 3, hammer 1 shop No", "apple 2"), (Marked(own), Marked(hers)));
        // She had it in good faith, and it is the shop's still.
        Assert.NotNull(game.Contents.Give(own, hers, new(Line(own, "hammer"))));
        Assert.Equal("apple 2, hammer 1 shop Found", Marked(hers));
        // All of it goes or none.
        Assert.Null(game.Contents.Give(own, hers, new(Line(own, "apple"), 4)));
        Assert.Equal("apple 3", Marked(own));
    }

    [Fact]
    public void What_is_lent_is_known_as_that_and_is_like_the_rest_once_it_is_back()
    {
        HoldsThings own = PackOf(game.Player), hers = Of(larder.PackFor(mara), mara);
        larder.Put(hers.Container, Larder.Hammer, 1);
        Assert.NotNull(game.Contents.Give(hers, own, new(Line(hers, "hammer")), Leave.Lent));
        Assert.Equal("hammer 1 Mara Lent", Marked(own));
        Assert.NotNull(game.Contents.Give(own, hers, new(Line(own, "hammer"))));
        Assert.Equal(("", "hammer 1"), (Marked(own), Marked(hers)));
    }

    [Fact]
    public void A_fence_and_a_court_end_a_claim_and_time_never_does()
    {
        ActorId fence = game.Put("keeper", new(-4, 0, 0), "fence");
        HoldsThings own = PackOf(game.Player), his = Of(larder.PackFor(fence), fence);
        larder.Put(own.Container, Larder.Hammer, 1, mark: new(Smiths, Leave.No));
        larder.Put(own.Container, Larder.Apple, 3, mark: new(Smiths, Leave.No));
        game.Village.Roster.Step(1e9);
        Assert.Equal("apple 3 smiths No, hammer 1 smiths No", Marked(own));
        Assert.NotNull(game.Contents.Give(own, his, new(Line(own, "hammer")), ends: true));
        Assert.Equal("hammer 1", Marked(his));
        Assert.True(game.Contents.Becomes(Line(own, "apple"), Mark.None));
        Assert.Equal("apple 3", Marked(own));
        // And it is said of what is there, and of nothing that has gone.
        Lot gone = Line(his, "hammer");
        Assert.NotNull(game.Contents.Give(his, own, new(gone)));
        Assert.False(game.Contents.Becomes(gone, new(Smiths)));
    }

    // When somebody is gone.

    [Fact]
    public void The_claim_passes_to_the_household_and_from_there_to_the_town()
    {
        larder.Put(pack, Larder.Hammer, 1, mark: new(Owner.Of(mara), Leave.No));
        Lot ring = Line(PackOf(game.Player), "hammer");
        Assert.Equal((Owner.Of(mara), "Mara's"), (Whose.Now(Whose.Of(ring)), Whose.Says(game.Player, ring)));
        ActorId son = game.Put("keeper", new(5, 0, 0), "son");
        folk.Members[son] = "smiths";
        List<Lot> found = [];
        Whose.Claimed(son, PackOf(game.Player), found);
        Assert.Empty(found);
        game.Village.Harm.Hurt(mara, new Blow(99, "fall"));
        Assert.Equal((Smiths, "the smiths'"), (Whose.Now(Whose.Of(ring)), Whose.Says(game.Player, ring)));
        Whose.Claimed(son, PackOf(game.Player), found);
        Assert.Single(found);
        folk.Left.Add("smiths");
        Assert.Equal(Town, Whose.Now(Whose.Of(ring)));
    }

    /// <summary>Somebody passed by, was robbed and is forgotten. What they had is still not the player's.</summary>
    [Fact]
    public void What_a_stranger_had_who_is_gone_stays_somebody_elses()
    {
        ActorId stranger = game.Put("keeper", new(0, 0, -2), "stranger");
        larder.Put(larder.PackFor(stranger), Larder.Hammer, 1);
        Assert.NotNull(game.Contents.Give(PackOf(stranger), PackOf(game.Player), new(Line(PackOf(stranger), "hammer")), Leave.No));
        game.Village.Roster.Remove(stranger, "went on");
        game.Village.Roster.Step(game.Village.Roster.Now + 1);
        Assert.False(game.Village.Ledger.Knows(stranger));
        Lot ring = Line(PackOf(game.Player), "hammer");
        Assert.Equal((Owner.Of(stranger), 1UL), (Whose.Now(Whose.Of(ring)), Whose.NotTheirs(game.Player, ring)));
        Assert.Equal(Whose.MarkOf(ring), Whose.ReadMark(Whose.Write(Whose.MarkOf(ring))));
    }

    /// <summary>A wolf has no heirs, and what a bandit had is whoever's who beat them.</summary>
    [Fact]
    public void The_dead_whom_nobody_comes_after_leave_it_to_anybody()
    {
        ActorId bandit = game.Put("keeper", new(0, 0, -1), "bandit");
        larder.Put(larder.PackFor(bandit), Larder.Apple, 2);
        folk.Ownerless.Add(bandit);
        game.Village.Harm.Hurt(bandit, new Blow(99, "fall"));
        string body = game.People.IdOf(bandit)!;
        Assert.Equal("Take", Words(body, PackOf(bandit).Lots[0]));
        Assert.Null(Do("take", body, PackOf(bandit).Lots[0]));
        Assert.Equal("apple 2", Marked(PackOf(game.Player)));
    }

    [Fact]
    public void A_shops_goods_are_the_shops_whoever_keeps_it()
    {
        game.Add("shelf", Before, larder.Chest((Larder.Apple, 4)), new Belongs(Whose, Shop));
        ActorId keeper = game.Put("keeper", new(0, 0, -2), "keeper"), cousin = game.Put("keeper", new(.5f, 0, -2), "cousin");
        folk.Members[keeper] = folk.Members[cousin] = "shop";
        larder.Put(larder.PackFor(keeper), Larder.Hammer, 1);
        game.Village.Harm.Hurt(keeper, new Blow(99, "fall"));
        larder.PackFor(cousin);
        // The cousin sells what is the shop's, and it is the player's from then on.
        Assert.NotNull(game.Contents.Give(In("shelf"), PackOf(game.Player), new(In("shelf").Lots[0], 1)));
        Assert.Equal(("apple 3", "apple 1"), (Marked(In("shelf")), Marked(PackOf(game.Player))));
        Assert.Equal(Shop, Whose.Now(Whose.Of("shelf")));
        // What the keeper wore is no goods.
        Assert.Equal("Take (the shop's)*", Words(game.People.IdOf(keeper)!, PackOf(keeper).Lots[0]));
        Assert.Equal(Owner.Of(keeper), Whose.Of(PackOf(keeper).Lots[0]));
    }

    // Who asks, and who sees.

    [Fact]
    public void Whoever_sees_it_is_settled_before_it_is_done()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 9)), new Tells(new Use(new("kick", "Kicks it."), "kick") { Takes = .2f }));
        List<string> asked = [];
        game.LooksOn = (asking, use, by) =>
        {
            asked.Add($"{use.Verb.Name} {larder.In(pack)}");
            by.Add(mara);
        };
        Assert.Null(Do("take", "chest", larder.Lot("chest", "apple"), 2));
        Assert.Equal([mara], game.All[^1].Noticed);
        Assert.Equal(["take "], asked);
        Assert.Null(Do("kick", "chest"));
        Assert.Equal((UsedHow.Began, 1), (game.All[^1].How, game.All[^1].Noticed.Count));
        game.Step(5);
        Assert.Equal((UsedHow.Done, 1, 3), (game.All[^1].How, game.All[^1].Noticed.Count, asked.Count));
        // Nobody is asked about what nobody minds.
        folk.Asked = (_, _, _) => Leave.Free;
        Assert.Null(Do("take", "chest", larder.Lot("chest", "apple"), 1));
        Assert.Equal((0, 3), (game.All[^1].Noticed.Count, asked.Count));
        Assert.Empty(default(Used).Noticed);
    }

    [Fact]
    public void Everybody_can_ask_what_is_theirs_and_what_they_may()
    {
        game.Add("bed", Before, new Belongs(Whose, Owner.Of(mara)));
        game.Add("tools", new(1, 0, -1), new Belongs(Whose, Smiths));
        game.Add("well", new(0, 0, 5));
        game.Add("bench", new(2, 0, 5), new Belongs(Whose, Town));
        Assert.Equal(["bed", "tools"], Whose.TheirsOf(mara));
        Assert.Empty(Whose.TheirsOf(game.Player));
        Verb sleeps = new("sleep", "Sleeps in it.");
        folk.Asked = (asking, verb, owner) => owner == Town ? Leave.Free : asking.Who == game.Player && folk.Paid ? Leave.Lent : Leave.No;
        Assert.Equal((Leave.Free, Leave.InTrust, Leave.No), (May(mara, "bed"), May(mara, "tools"), May(game.Player, "bed")));
        Assert.Equal((Leave.Free, Leave.Free), (May(game.Player, "well"), May(game.Player, "bench")));
        folk.Paid = true;
        Assert.Equal(Leave.Lent, May(game.Player, "bed"));

        Leave May(ActorId who, string thing)
        {
            Assert.True(game.Uses.TryGet(thing, out Usable usable));
            return game.Uses.May(who, usable, sleeps);
        }
    }

    // Nothing by a slip of the finger.

    [Fact]
    public void In_an_open_chest_what_somebody_would_mind_takes_a_held_key()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 5), (Larder.Coin, 4), (Larder.Hammer, 1)));
        Open("chest");
        Assert.Equal(["Take (the smiths')*", "Take everything (the smiths')*"], game.Search.Offered.Select(use => $"{use.Words}{(use.Minded ? "*" : "")}"));
        Assert.Null(game.Key.Update(true, .02f));
        Assert.Equal("Somebody would mind that. Hold the key if you mean it.", game.Key.Update(false, .02f)!.Why);
        Assert.Equal("", larder.In(pack));
        Assert.Null(game.Key.Update(true, .02f));
        Assert.Null(game.Key.Update(true, .2f));
        Assert.Equal("", larder.In(pack));
        Assert.Null(game.Key.Update(true, .2f));
        Assert.Equal("apple 5", larder.In(pack));
        // Held on it doesn't go on to the next.
        Assert.Null(game.Key.Update(true, 5));
        Assert.Null(game.Key.Update(false, .02f));
        Assert.Equal("apple 5", larder.In(pack));
        // Whoever goes on to another line with the key down hasn't meant that one.
        game.Search.Choose(ofOwn: false, 0);
        Assert.Null(game.Key.Update(true, .02f));
        game.Search.Another();
        Assert.Null(game.Key.Update(true, 5));
        Assert.Null(game.Key.Update(false, .02f));
        Assert.Equal("apple 5", larder.In(pack));
        // Their own goes at once.
        game.Search.Choose(ofOwn: true, 0);
        Assert.Null(game.Key.Update(true, .02f));
        Assert.Equal("", larder.In(pack));
    }

    private void Open(string thing)
    {
        folk.Asked = (_, verb, _) => verb.Name == "search" ? Leave.Free : Leave.No;
        Assert.Null(Do("search", thing));
        game.Search.Update();
        Assert.Equal(thing, game.Search.Showing);
    }

    [Fact]
    public void Whoever_types_reads_whose_everything_is()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 5)));
        larder.Put(pack, Larder.Apple, 2);
        folk.Asked = (_, verb, _) => verb.Name == "search" ? Leave.Free : Leave.No;
        game.LookAt(new(0, .5f, -1));
        game.Sight.Look(game.Gaze, 0);
        Assert.Null(game.Ask(new Asked("search", "chest")));
        Assert.Equal("chest: apple 5 (the smiths').", game.Typed.Came);
        Assert.Contains(game.Typed.Offered!, line => line.Line == "take apple" && line.Says == "Take (the smiths')");
        Assert.Null(Do("take", "chest", larder.Lot("chest", "apple"), 3));
        Assert.Null(game.Ask(new Asked("pack")));
        Assert.Equal("You carry: apple 5 (3 not yours).", game.Typed.Came);
    }

    [Fact]
    public void What_is_somebodys_never_comes_by_itself()
    {
        game.Gathers = new Gathers(game.Uses, game.Player, (_, _) => { });
        game.Add("coins", new(0, 0, -1), Coins(), new ComesByItself("take"));
        game.Add("found", new(0, 0, 1), Coins(), new ComesByItself("take"));
        game.Gathers.Step();
        Assert.Equal(("coin 3", "nothing here"), (larder.In("coins"), larder.In("found")));

        HoldsThings Coins() => new(game.Contents) { Whole = Larder.Whole, GoesWhenEmpty = true, Fills = filling => larder.Put(filling, (Larder.Coin, 3)) };
    }

    // Saving, and what it costs.

    [Fact]
    public void Everything_that_is_marked_is_the_same_after_a_load()
    {
        void Furnish(Cottage game) => game.Add("chest", Before, game.Larder.Chest((Larder.Apple, 5), (Larder.Hammer, 1)));
        Furnish(game);
        larder.Put(pack, Larder.Apple, 2);
        Assert.Null(Do("take", "chest", larder.Lot("chest", "hammer")));
        Assert.Null(Do("put", "chest", Line(PackOf(game.Player), "apple"), 1));
        larder.Put(In("chest").Container, Larder.Coin, 4, mark: new(Owner.Of(mara), Leave.Found));
        string written = larder.Write(pack), chest = Marked(In("chest"));
        Assert.Equal("apple 5, apple 1 player, coin 4 Mara Found", chest);

        Cottage later = Loaded(Furnish);
        Assert.Equal(chest, string.Join(", ", later.Contents.TryGet("chest", out HoldsThings? its) ? its.Lots.Select(lot => $"{lot.Item.Value} {lot.Count}{Say(later.Ownership!.MarkOf(lot))}") : []));
        EntityId pouch = later.Village.Store.Create();
        Larder.Pack read = new(pouch, later.Larder) { Carries = 100 };
        later.Larder.Read(read, written);
        Assert.Equal(written, later.Larder.Write(read));

        string Say(Mark mark) => mark.Of.IsNobody ? "" : $" {Named(mark.Of)}{(mark.With is Leave with ? $" {with}" : "")}";
    }

    [Theory]
    [InlineData("the shop, by the gate; \"Mara's\"")]
    [InlineData("@seeded/1/2/3")]
    public void Whatever_a_group_is_called_it_is_read_as_it_was_written(string name)
    {
        string written = Whose.Write(new Mark(Owner.Of(name), Leave.InTrust));
        Assert.DoesNotContain(written, letter => letter is ',' or ';');
        Assert.Equal(new Mark(Owner.Of(name), Leave.InTrust), Whose.ReadMark(written));
        Assert.Equal((Mark.None, ""), (Whose.ReadMark(""), Whose.Write(Mark.None)));
        Mark put = new(Owner.Of(name), Leave.Lent, game.Player), left = new(Owner.Of(name));
        Assert.Equal((put, left), (Whose.ReadMark(Whose.Write(put)), Whose.ReadMark(Whose.Write(left))));
    }

    /// <summary>Somebody whom nothing has happened to is in no save, and is known again by where they come from.</summary>
    [Fact]
    public void Somebody_the_world_puts_somewhere_is_known_again_by_that()
    {
        ActorId smith = game.Village.Ledger.Know(ActorOrigin.Seeded("the hamlet, east", "smith 1"));
        Mark mark = new(Owner.Of(smith), Leave.No);
        string written = Whose.Write(mark);
        Cottage later = Made(folk);
        Assert.False(later.Village.Ledger.Knows(smith));
        Assert.Equal(mark, later.Ownership!.ReadMark(written));
        Assert.True(later.Village.Ledger.Knows(smith));
    }

    /// <summary>On the real Engine, as the step of a game does it.</summary>
    [Fact]
    public void Pointing_at_what_is_somebodys_allocates_nothing() => Bed.Run([new(new(-6, 0, -5), new(6, 3, -4.8f))], bed =>
    {
        Cottage real = new(new Barriers(bed.Engine.Spatial, bed.Session), owners: folk);
        real.Add("chest", Before, real.Larder.Chest((Larder.Apple, 9)), new Lid());
        Assert.Equal("chest", real.At(new(0, .5f, -1)));
        Assert.Equal("Look inside (the smiths')", real.Pointing.Offered[0].Words);
        Assert.Equal(0, Memory.Least(5, () => { for (int step = 0; step < 50; step++) real.Pointing.Look(real.Gaze); }));
    });

    [Fact]
    public void Asking_about_what_is_somebodys_allocates_nothing()
    {
        game.Add("chest", Before, larder.Chest((Larder.Apple, 9), (Larder.Coin, 7)), new Lid());
        Assert.Null(Do("take", "chest", larder.Lot("chest", "apple"), 3));
        larder.Put(pack, Larder.Apple, 4);
        folk.Asked = (_, verb, _) => verb.Name == "open" ? Leave.Lent : Leave.No;
        List<Use> uses = new(8);
        List<Lot> found = new(8);
        Assert.True(game.Uses.TryGet("chest", out Usable chest));
        Portion some = new(larder.Lot("chest", "apple"), 2), own = new(Line(PackOf(game.Player), "apple"), 6);
        Assert.Equal(0, Memory.Least(5, () =>
        {
            for (int step = 0; step < 50; step++)
            {
                game.Uses.Of(game.Player, chest, uses);
                game.Uses.Of(game.Player, chest, uses, some);
                game.Uses.Of(game.Player, chest, uses, own);
                game.Uses.Of(game.Player, chest, uses, Portion.Everything);
                Whose.Claimed(mara, PackOf(game.Player), found);
            }
        }));
        Assert.Single(found);
    }

    private static HoldsThings Of(Larder.Pack pack, ActorId who) => pack.Whose == who ? pack.Its! : throw new InvalidOperationException();

    private Cottage Loaded(Action<Cottage> furnish)
    {
        JsonSerializerOptions fields = new() { IncludeFields = true };
        ThingsState saved = JsonSerializer.Deserialize<ThingsState>(JsonSerializer.Serialize(game.Things.Read(), fields), fields)!;
        Cottage later = Made(folk);
        later.Things.Restore(saved);
        later.Put("keeper", new(4, 0, 0), "Mara");
        furnish(later);
        return later;
    }

    /// <summary>Who has what in the hamlet: the smiths the north of it, and nobody the rest.</summary>
    private sealed class Folk : IOwnerRules
    {
        internal Dictionary<ActorId, string> Members { get; } = [];
        internal Dictionary<Owner, string> Said { get; } = new() { [Smiths] = "the smiths'", [Shop] = "the shop's", [Town] = "the town's" };
        internal HashSet<string> Left { get; } = [];
        internal HashSet<ActorId> Ownerless { get; } = [];
        internal bool Paid { get; set; }
        internal Func<Asking, Verb, Owner, Leave> Asked { get; set; } = (_, _, _) => Leave.No;

        public Owner Around(string thing, in Spot began) => began.Feet.Z < 0 ? Smiths : Owner.Nobody;
        public Leave May(in Asking asking, Verb verb, in Owner owner) => Asked(asking, verb, owner);
        public bool IsOf(ActorId who, string group) => Members.TryGetValue(who, out string? its) && its == group;
        public bool IsGone(string group) => Left.Contains(group);
        public Owner? After(in Owner gone) => gone.Person is ActorId who ? Ownerless.Contains(who) ? Owner.Nobody : Members.TryGetValue(who, out string? its) ? Owner.Of(its) : null : gone == Smiths ? Town : null;
        public string Says(in Owner owner) => Said.TryGetValue(owner, out string? says) ? says : "somebody's";
        public bool AreAllAlike(ItemDefinitionId item) => item == Larder.Coin.Id;
    }
}
