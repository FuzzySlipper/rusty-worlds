using System.Numerics;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace RustyWorlds.Tests.Handling;

/// <summary>What docs/actions.md says of using what is in your pack.</summary>
public sealed class PackUsesTests
{
    private const float Bite = 1.5f;
    private readonly Cottage game = new();
    private readonly Larder.Pack pack;
    private readonly Remedies remedies;

    public PackUsesTests()
    {
        game.Village.Walls.Add((new(-30, -1, -30), new(30, 0, 30)));
        pack = game.Larder.PackFor(game.Player, carries: 40);
        remedies = new(game);
        game.Of(game.Player).Give(new PackUses(game.Contents, remedies));
        game.Made = (kind, thing) =>
        {
            thing.Give(game.Larder.Bag()).Give(new Loose()).Give(new Called(Sort: kind));
            return Cottage.Bag;
        };
        Hurt(8);
    }

    private double Life => game.Village.LifeOf(game.Player);
    private string In => game.Larder.In(pack);
    private void Hurt(double much) => game.Village.Harm.Hurt(game.Player, new Blow(much, "a fall"));
    private void Has(params (ItemDefinition Item, ulong Count)[] things)
    {
        foreach ((ItemDefinition item, ulong count) in things) game.Larder.Put(pack, item, count);
    }

    private Refusal? Ask(string line) => game.Ask(Asked.Read(line)!.Value);

    /// <summary>Has time pass, and says how long it was until they could use something again.</summary>
    private float UntilReady()
    {
        int steps = 0;
        for (; game.Uses.Busy(game.Player); steps++) game.Step();
        return steps * Cottage.Seconds;
    }

    /// <summary>Wandering #8603: a bandage at full health, and a torch that finds no place to stand, are kept. Neither costs any time.</summary>
    [Fact]
    public void What_does_nothing_is_not_used_up()
    {
        Has((Larder.Apple, 3), (Larder.Torch, 2));
        game.Village.Harm.Heal(game.Player, 100, "rest");
        Assert.Equal((RefusalKind.AgainstTheRules, "You aren't hurt."), (Ask("eat apple")!.Kind, Ask("eat apple")!.Why));
        Assert.Null(Ask("light torch"));
        Assert.Equal((UsedHow.Failed, "It finds no place to stand.", null), (game.All[^1].How, game.All[^1].Why, game.All[^1].Hands));
        Assert.Equal(("apple 3, torch 2", 0f), (In, game.Uses.Owed(game.Player)));
        remedies.Room = true;
        Assert.Null(Ask("light torch"));
        Assert.Equal(("apple 3, torch 1", UsedHow.Done), (In, game.All[^1].How));
        Assert.Empty(game.Warned);
    }

    /// <summary>
    /// Dagger #10809: a drug is one thing like no other, and taking it works. Whoever waits for that, such as a quest, hears of it
    /// afterwards, though there is none left by then.
    /// </summary>
    [Theory]
    [InlineData("swallow drug", "drug")]
    [InlineData("eat apple", "apple")]
    public void The_last_one_works_and_is_told_of_once_it_is_gone(string line, string item)
    {
        Has((item == "drug" ? Larder.Drug : Larder.Apple, 1));
        List<string> heard = [];
        game.Heard = used => heard.Add($"{used.How} {used.What!.Value.Of!.Value.Item.Value} {used.Hands!.Went.Single().Count}, left: {In}");
        Assert.Null(Ask(line));
        Assert.Equal([$"Done {item} 1, left: "], heard);
        Assert.Equal([$"{(item == "drug" ? "swallow" : "eat")} {item} 1"], remedies.Did);
        // What is like no other is somebody, and the game is told to let go of it.
        Assert.Equal(item == "drug" ? 1 : 0, game.Larder.Destroyed.Count);
        UntilReady();
        Assert.Equal(RefusalKind.NothingByThatName, Ask(line)!.Kind);
        Assert.Empty(game.Warned);
    }

    /// <summary>A book is read and stays, and nothing has changed hands.</summary>
    [Fact]
    public void What_is_not_used_up_stays()
    {
        Has((Larder.Book, 1));
        for (int i = 0; i < 2; i++) Assert.Null(Ask("read book"));
        Assert.Equal(("book", null), (In, game.All[^1].Hands));
        Assert.Equal(["read book 1", "read book 1"], remedies.Did);
    }

    /// <summary>What a quest needs can't be eaten, and the words say so before.</summary>
    [Fact]
    public void What_has_to_stay_in_the_pack_is_not_used_up()
    {
        Has((Larder.Apple, 2), (Larder.Drug, 1));
        game.Larder.Needed.UnionWith(["apple", "drug"]);
        foreach (string line in (string[])["eat apple", "swallow drug"]) Assert.Equal("It has to stay where it is.", Ask(line)?.Why);
        Assert.Equal(("apple 2, drug", 0), (In, remedies.Did.Count));
    }

    /// <summary>What comes of it may take the thing itself, as a quest does that wanted it. Then it isn't taken once more.</summary>
    [Theory]
    [InlineData(1, 1, "coin 3")]
    [InlineData(2, 1, "apple 1, coin 3")]
    [InlineData(5, 3, "apple 2, coin 3")]
    public void It_is_no_matter_who_takes_it_away(ulong has, ulong eats, string left)
    {
        Has((Larder.Apple, has), (Larder.Coin, 3));
        remedies.Then = () => Assert.True(game.Contents.Change(game.Player, (edit, its) => edit.Use(its, Larder.Apple.Id, 1)));
        Assert.Null(Ask($"eat apple {eats}"));
        Assert.Equal((left, UsedHow.Done, eats), (In, game.All[^1].How, game.All[^1].Hands!.Went.Single().Count));
        Assert.Empty(game.Warned);
    }

    /// <summary>"Eat bread" eats one, by its name and by the key. Putting it down means all there is, as before.</summary>
    [Fact]
    public void What_is_used_up_goes_one_at_a_time_unless_they_say_how_many()
    {
        Has((Larder.Apple, 9));
        Assert.Null(Ask("eat apple"));
        Assert.Equal("apple 8", In);
        UntilReady();
        Assert.Null(Ask("eat apple 2"));
        Assert.Equal("apple 6", In);
        UntilReady();
        Assert.Equal("There are only 6 left.", Ask("eat apple 7")?.Why);

        Assert.Null(Ask("pack"));
        Search search = game.Search;
        Assert.Contains("eat apple", game.Typed.Offered!.Select(offer => offer.Line));
        Choose("Eat");
        Assert.Equal((1ul, new Asked("eat", "apple", 1)), (search.Many, Pressed()));
        Assert.Equal("apple 5", In);
        UntilReady();
        // Up to all of them, which is not one again.
        Choose("Eat");
        search.More(1);
        Assert.Equal(2ul, search.Many);
        search.More(9);
        Assert.Equal(5ul, search.Many);
        search.More(-3);
        Assert.Equal(new Asked("eat", "apple", 2), Pressed());
        Assert.Equal("apple 3", In);
        UntilReady();
        Choose("Put down");
        Assert.Equal((3ul, new Asked("drop", "apple", 3)), (search.Many, Pressed()));
        Assert.Equal("", In);

        void Choose(string words)
        {
            search.Update();
            for (int i = 0; i < 9 && search.Offered[search.Doing].Words != words; i++) search.Another();
            Assert.Equal(words, search.Offered[search.Doing].Words);
        }

        Asked Pressed()
        {
            Assert.Null(search.Do());
            return game.Asks[^1];
        }
    }

    /// <summary>In play each has its time before the next. A blow doesn't end it, for it is done already.</summary>
    [Fact]
    public void What_they_have_done_keeps_them_for_as_long_as_the_game_says()
    {
        game.Add("chest", new(0, 0, -1), new Lid());
        Has((Larder.Apple, 5));
        Assert.Null(Ask("eat apple"));
        Assert.Equal((3d, "apple 4"), (Life, In));
        foreach (string line in (string[])["eat apple", "open chest", "drop apple"]) Assert.Equal(RefusalKind.NotReady, Ask(line)!.Kind);
        game.Step(5);
        Hurt(1);
        Assert.Equal(Bite - 5 * Cottage.Seconds, game.Uses.Owed(game.Player), .001f);
        Assert.Equal(Bite - 5 * Cottage.Seconds, UntilReady(), .001f);
        Assert.Null(Ask("open chest"));
        // Three at once take as long as three.
        Assert.Null(Ask("eat apple 3"));
        Assert.Equal(3 * Bite, UntilReady(), .001f);
        // The game may say that it takes no time at all.
        remedies.Bite = 0;
        for (int i = 0; i < 2; i++) game.Larder.Put(pack, Larder.Apple, 1);
        Hurt(4);
        for (int i = 0; i < 3; i++) Assert.Null(Ask("eat apple"));
        Assert.Equal(("", 0f), (In, game.Uses.Owed(game.Player)));
    }

    /// <summary>A blow that was asked for begins only with the next step, and the game alone knows of it until then.</summary>
    [Fact]
    public void Whoever_the_game_says_is_at_something_can_use_nothing_yet()
    {
        game.Add("chest", new(0, 0, -1), new Lid());
        Has((Larder.Apple, 2));
        game.AtSomething = who => who == game.Player;
        foreach (string line in (string[])["eat apple", "open chest", "drop apple"]) Assert.Equal((line, RefusalKind.NotReady), (line, Ask(line)?.Kind));
        // While the world is held that is still the reason.
        game.Held = true;
        Assert.Equal((RefusalKind.NotReady, "apple 2"), (Ask("eat apple")!.Kind, In));
        (game.Held, game.AtSomething) = (false, _ => false);
        Assert.Null(Ask("eat apple"));
    }

    [Fact]
    public void In_a_game_where_nothing_is_put_down_nobody_is_offered_it()
    {
        Cottage other = new(drops: false);
        other.Village.Walls.Add((new(-30, -1, -30), new(30, 0, 30)));
        Larder.Pack carries = other.Larder.PackFor(other.Player, carries: 40);
        other.Of(other.Player).Give(new PackUses(other.Contents, new Remedies(other)));
        other.Larder.Put(carries, Larder.Apple, 2);
        other.Village.Harm.Hurt(other.Player, new Blow(8, "a fall"));
        Assert.Null(other.Search.ShowPack());
        Assert.Equal(["eat"], other.Search.Offered.Select(use => use.Verb.Name));
        Assert.Equal(RefusalKind.NoSuchCommand, other.Ask(new("drop", "apple"))!.Kind);
        Assert.Null(other.Ask(new("eat", "apple")));
        Assert.Equal("apple 1", other.Larder.In(carries));
        Assert.Empty(other.Warned);
    }

    /// <summary>
    /// While no time can pass at all, nothing is begun that takes any, and they are told why. Putting something down takes none. It
    /// is never done at once instead, for then the same apple would be another one behind a screen.
    /// </summary>
    [Fact]
    public void Nothing_that_takes_time_is_begun_while_none_can_pass()
    {
        Has((Larder.Apple, 5), (Larder.Torch, 1), (Larder.Book, 1));
        (remedies.Room, remedies.Lights) = (true, 1);
        game.Held = true;
        foreach (string line in (string[])["eat apple", "eat apple 3", "light torch"])
            Assert.Equal((line, RefusalKind.QuestionWaiting, "The world is held by a screen."), (line, Ask(line)?.Kind, Ask(line)?.Why));
        // Whoever reads the list sees it before they press.
        List<Use> uses = [];
        Assert.True(game.Uses.TryGet("player", out Usable self));
        foreach ((string item, string verb, string? why) in ((string, string, string?)[])[("apple", "eat", "The world is held by a screen."), ("apple", "drop", null), ("book", "read", null)])
        {
            game.Uses.Of(game.Player, self, uses, new Portion(game.Larder.Lot(pack, item), 1));
            Assert.Equal((verb, why), (verb, uses.Single(use => use.Verb.Name == verb).WhyNot));
        }
        Assert.Equal((2d, "apple 5, torch 1, book", 0f, false), (Life, In, game.Uses.Owed(game.Player), game.Uses.Busy(game.Player)));
        Assert.Null(Ask("read book"));
        Assert.Null(Ask("drop apple 2"));
        remedies.Bite = 0;
        Assert.Null(Ask("eat apple"));
        remedies.Bite = Bite;
        game.Held = false;
        Assert.Null(Ask("eat apple"));
        Assert.Equal((4d, "apple 1, torch 1, book", Bite), (Life, In, game.Uses.Owed(game.Player)));
        Assert.Empty(game.Warned);
    }

    /// <summary>In a world that waits, what they eat lets its time pass, and then it waits again.</summary>
    [Fact]
    public void In_a_waiting_world_eating_lets_its_time_pass()
    {
        Has((Larder.Apple, 2));
        game.Play.Waits = true;
        Assert.False(game.Play.Goes);
        Assert.Null(Ask("eat apple"));
        Assert.Equal((true, Verb.AtIt), (game.Play.Goes, game.Play.BusyWith));
        Assert.Equal(RefusalKind.NotReady, Ask("eat apple")!.Kind);
        Assert.Equal(Bite, UntilReady(), .001f);
        Assert.False(game.Play.Goes);
    }

    /// <summary>What takes time before it is done, such as a bandage, is broken off by a blow.</summary>
    [Fact]
    public void What_takes_time_beforehand_is_broken_off_by_a_blow()
    {
        Has((Larder.Torch, 3));
        remedies.Room = true;
        remedies.Lights = 1;
        Assert.Null(Ask("light torch"));
        Assert.Equal(("torch 3", UsedHow.Began), (In, game.All[^1].How));
        game.Step(3);
        Hurt(1);
        game.Step();
        Assert.Equal(("torch 3", UsedHow.BrokeOff, false), (In, game.All[^1].How, game.Uses.Busy(game.Player)));
        Assert.Null(Ask("light torch"));
        game.Step(20);
        Assert.Equal(("torch 2", UsedHow.Done, true), (In, game.All[^1].How, game.All[^1].Begun));
    }

    /// <summary>What is still owed goes into the game's save, and whoever goes down owes nothing any more.</summary>
    [Fact]
    public void What_is_owed_can_be_kept_and_ends_with_whoever_owes_it()
    {
        ActorId keeper = game.Put("keeper", new(0, 0, -2));
        game.Uses.Owe(game.Player, 1);
        game.Uses.Owe(game.Player, .5f);
        game.Uses.Owe(keeper, 9);
        Assert.Equal((1.5f, 9f), (game.Uses.Owed(game.Player), game.Uses.Owed(keeper)));
        game.Village.Harm.Hurt(keeper, Blow.Everything("a fall"));
        game.Step();
        Assert.Equal((1.45f, 0f), (MathF.Round(game.Uses.Owed(game.Player), 3), game.Uses.Owed(keeper)));
        Assert.Throws<ArgumentOutOfRangeException>(() => game.Uses.Owe(game.Player, -1));
    }

    [Fact]
    public void Asking_what_can_be_done_with_what_they_carry_allocates_nothing()
    {
        Has((Larder.Apple, 5), (Larder.Torch, 2));
        List<Use> uses = new(8);
        Assert.True(game.Uses.TryGet("player", out Usable self));
        Portion some = new(game.Larder.Lot(pack, "apple"), 2);
        game.Uses.Owe(game.Player, 100);
        Assert.Equal(0, Memory.Least(5, () =>
        {
            for (int step = 0; step < 50; step++)
            {
                game.Uses.Of(game.Player, self, uses, some);
                game.Step();
            }
        }));
        Assert.Contains(uses, use => use.Verb.Name == "eat");
    }

    /// <summary>What the player can do with their things: apples heal, a torch wants a place, a drug is a single thing, and a book is only read.</summary>
    internal sealed class Remedies(Cottage game) : IPackUseRules
    {
        private static readonly Verb Eats = Of("eat"), Lighting = Of("light"), Swallows = Of("swallow"), Reads = Of("read");
        private static Verb Of(string name) => new(name, "") { Portions = true, OneAtATime = true, Takes = Verb.AtIt };

        internal List<string> Did { get; } = [];
        internal bool Room { get; set; }
        internal float Bite { get; set; } = PackUsesTests.Bite;
        internal float Lights { get; set; }
        internal Action? Then { get; set; }

        public IReadOnlyList<Verb> Verbs { get; } = [Eats, Lighting, Swallows, Reads];

        public void Offer(in Asking asking, in Lot lot, List<Use> uses)
        {
            if (lot.Item == Larder.Apple.Id) uses.Add(new(Eats, "Eat") { Keeps = Bite, WhyNot = game.Village.LifeOf(asking.Who) < 10 ? null : "You aren't hurt." });
            else if (lot.Item == Larder.Torch.Id) uses.Add(new(Lighting, "Light") { Takes = Lights });
            else if (lot.Item == Larder.Drug.Id) uses.Add(new(Swallows, "Swallow") { Keeps = .5f });
            else if (lot.Item == Larder.Book.Id) uses.Add(new(Reads, "Read"));
        }

        public string? Do(in Asking asking, Verb verb, in Lot lot, ulong many)
        {
            if (verb == Lighting && !Room) return "It finds no place to stand.";
            if (verb == Eats) game.Village.Harm.Heal(asking.Who, many, "an apple");
            Did.Add($"{verb.Name} {lot.Item.Value} {many}");
            Then?.Invoke();
            return null;
        }

        public bool UsesUp(Verb verb, in Lot lot) => verb != Reads;
    }
}
