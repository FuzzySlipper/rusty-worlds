using System.Numerics;
using System.Text.Json;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Lasting;
using RustyWorlds.Places;
using RustyWorlds.Tests.Actors;

namespace RustyWorlds.Tests.Handling;

/// <summary>What has become of what somebody cares about, whichever way it goes.</summary>
public sealed class HistoriesTests
{
    private const string It = "the smith's";
    private static readonly JsonSerializerOptions Points = new() { IncludeFields = true };
    private Cottage game = Open();

    private Larder Larder => game.Larder;
    private Histories Histories => Larder.Histories;
    private History Its => Histories.Of(It)!;
    private string Lines => Written(Its);
    private static string Written(History its) => string.Join("; ", its.Lines.Select(line => $"{line.What}{(line.In is null ? "" : $" [{line.InName}]")}{(line.ByName is null ? "" : $" by {line.ByName}")}"));

    private static Cottage Open(IReadOnlyList<History>? histories = null)
    {
        Cottage game = new(histories: histories);
        game.Village.Walls.Add((new(-60, -1, -60), new(60, 0, 60)));
        game.Made = (_, thing) =>
        {
            thing.Give(game.Larder.Bag()).Give(new Loose());
            return Cottage.Bag;
        };
        return game;
    }

    private HoldsThings In(string thing) => game.Contents.TryGet(thing, out HoldsThings? its) ? its : throw new InvalidOperationException($"'{thing}' isn't here.");
    private void LookInside() => Assert.Null(game.Uses.Begin(game.Player, "chest", "search"));

    /// <summary>Everybody leaves the place, and later somebody comes back.</summary>
    private void ComeBack()
    {
        game.Things.Leave("chest");
        AddChest();
    }

    private void AddChest() => game.Add("chest", new(0, 0, -1), Larder.Chest());

    /// <summary>One that is followed, in a chest: a single thing, or one piece out of a heap.</summary>
    private void Follow(bool single, Holds holds)
    {
        AddChest();
        Larder.Put(In("chest").Container, single ? Larder.Hammer : Larder.Apple, single ? 1ul : 3);
        LookInside();
        Assert.True(game.Contents.Follow(It, Larder.Lot("chest", single ? "hammer" : "apple"), new("forged")));
        if (holds == Holds.Away) game.Things.Leave("chest");
        if (holds == Holds.Loaded) Load();
    }

    public enum Holds { Here, Away, Loaded }

    /// <summary>The game is saved and begun again from that, with nothing kept but texts.</summary>
    private void Load()
    {
        List<History> histories = Again(Histories.Read());
        IReadOnlyList<ThingState> things = game.Changed;
        game = Open(histories);
        game.Restore([.. things]);
        AddChest();
        game.Contents.Step();
    }

    private static List<History> Again(IReadOnlyList<History> histories) => JsonSerializer.Deserialize<List<History>>(JsonSerializer.Serialize(histories, Points), Points)!;

    /// <summary>Everything that takes what is in a thing out of the world, and the word for it.</summary>
    private static readonly Dictionary<string, (string End, Action<HistoriesTests> Do)> Ends = new()
    {
        ["dealt to nobody"] = (Became.UsedUp, test => test.Deal(null)),
        ["dealt to nobody with a word"] = ("sold", test => test.Deal(new("sold", test.game.Player))),
        ["changed by the game"] = (Became.UsedUp, test => Assert.True(test.game.Contents.Change("chest", (edit, chest) => edit.Empty(chest)))),
        ["changed by the game with a word"] = ("eaten by mice", test => Assert.True(test.game.Contents.Change("chest", (edit, chest) => edit.Empty(chest), new("eaten by mice")))),
        ["the thing removed"] = (Became.ClearedAway, test => test.game.Things.Remove("chest")),
        ["the thing removed with a word"] = ("sunk", test => test.game.Things.Remove("chest", new("sunk", null, "in the river"))),
        ["the thing broken to pieces"] = (Became.BrokenToPieces, test => test.Break()),
        ["the place forgotten"] = (Became.GoneWithItsPlace, test => test.Forget()),
    };

    public static TheoryData<string, bool, Holds> EveryEnd()
    {
        TheoryData<string, bool, Holds> all = [];
        foreach (string way in Ends.Keys) foreach (bool single in new[] { true, false }) foreach (Holds holds in Enum.GetValues<Holds>()) all.Add(way, single, holds);
        return all;
    }

    private void Deal(Cause? cause) => Assert.NotNull(game.Contents.Do(new Deal(new Goes("chest", Party.Nobody, Portion.Everything)) { Cause = cause }, out _));

    private void Break()
    {
        if (!game.Things.TryGet("chest", out Rusty.Engine.Entities.Actor? _)) AddChest();
        Breaks breaks = new(game.Things, new(new("break", ""), "Break"), _ => 1, Leaves.Nothing);
        IStands stands = breaks;
        Assert.True(game.Uses.TryGet("chest", out Usable chest));
        stands.Stood(chest);
        Assert.True(breaks.Hit(1, game.Player));
    }

    private void Forget()
    {
        if (game.Things.TryGet("chest", out Rusty.Engine.Entities.Actor? _)) game.Things.Leave("chest");
        game.Things.Forget(Hamlet.Gate);
    }

    [Theory, MemberData(nameof(EveryEnd))]
    public void Whatever_goes_has_an_end_with_a_name(string way, bool single, Holds holds)
    {
        Follow(single, holds);
        Assert.Null(Histories.WhatIsWrongAfter(It, () => Ends[way].Do(this), Ends[way].End));
        Assert.Equal(("forged [chest]", "chest", Hamlet.Gate, 2), (Lines.Split(';')[0], Its.Last.InName, Its.Last.WhereName, Its.Ever));
        Assert.Empty(game.Warned);
        // It is over for good, also after a save, and the name is never given again.
        Assert.Equal(Written(Its), Written(new Histories(Larder, Again(Histories.Read())).Of(It)!));
        game.Add("another", new(2, 0, -1), Larder.Chest((Larder.Hammer, 1)));
        Assert.Equal(1ul, In("another").Lots[0].Count);
        Assert.False(game.Contents.Follow(It, Larder.Lot("another", "hammer")));
    }

    /// <summary>What somebody does to it and what is only written down of it: none of that is its end.</summary>
    [Theory, InlineData(true), InlineData(false)]
    public void It_is_followed_from_hand_to_hand_and_through_sleep_and_a_save(bool single)
    {
        string kind = single ? "hammer" : "apple";
        Follow(single, Holds.Loaded);
        Larder.Pack pack = Larder.PackFor(game.Player);
        ActorId keeper = game.Put("keeper", new(0, 0, -2));
        Larder.Pack keepers = Larder.PackFor(keeper);
        // Nobody else's apples join it, and it joins none.
        Larder.Put(pack, Larder.Apple, 2);
        Lot named = In("chest").Lots.First(lot => Larder.NameOf(lot) == It);
        Assert.Null(game.Uses.Begin(game.Player, "chest", "take", new Portion(named, 1)));
        named = pack.Its!.Lots.First(lot => Larder.NameOf(lot) == It);
        Assert.Equal((kind, 1ul), (named.Item.Value, named.Count));
        Assert.NotNull(game.Contents.Give(pack.Its, keepers.Its!, new Portion(named, 1)));
        named = Assert.Single(keepers.Its!.Lots);
        Assert.NotNull(game.Contents.Do(new Deal(new Goes(keeper, "chest", new Portion(named, 1))), out _));
        ComeBack();
        LookInside();
        Load();
        Histories.Look();
        Assert.Equal("forged [chest]; taken [player] by player; given [keeper] by player; went [chest]", Lines);
        Assert.Empty(game.Warned);
    }

    [Theory, InlineData(true), InlineData(false)]
    public void Put_down_it_lies_where_one_can_find_it_and_who_did_it_is_known(bool single)
    {
        Larder.Pack pack = Larder.PackFor(game.Player);
        Larder.Put(pack, single ? Larder.Hammer : Larder.Apple, single ? 1ul : 2);
        Assert.True(game.Contents.Follow(It, pack.Its!.Lots[0]));
        Lot named = pack.Its.Lots.First(lot => Larder.NameOf(lot) == It);
        Assert.Null(game.Uses.Begin(game.Player, "player", "drop", new Portion(named, 1)));
        Assert.StartsWith("followed [player]; put down [", Lines);
        Assert.EndsWith("by player", Lines);
        Assert.NotNull(Its.Last.Where);
        string bag = Its.Last.In!.Value.Thing!;
        Assert.Null(Histories.WhatIsWrongAfter(It, () => game.Things.Remove(bag, new("taken away")), "taken away"));
    }

    [Fact]
    public void Whoever_eats_it_is_named()
    {
        Larder.Pack pack = Larder.PackFor(game.Player);
        Larder.Put(pack, Larder.Apple, 3);
        Assert.True(game.Contents.Follow(It, pack.Its!.Lots[0]));
        Lot named = pack.Its.Lots.First(lot => Larder.NameOf(lot) == It);
        Assert.Null(Histories.WhatIsWrongAfter(It, () => Assert.True(game.Contents.UseUp(game.Player, new Portion(named, 1))), Became.UsedUp));
        Assert.Equal("followed [player]; used up by player", Lines);
        Assert.Equal("apple 2", Larder.In(pack));
    }

    public static TheoryData<string, string, bool> EveryEndOfSomebody() => new()
    {
        { "body cleared", Became.ClearedAway, true }, { "body cleared", Became.ClearedAway, false }, { "too many bodies", Became.ClearedAway, true },
        { "removed", Became.Removed, true }, { "removed", Became.Removed, false }, { "dead and removed", Became.ClearedAway, true },
    };

    /// <summary>What somebody had on them goes with them, whether they are here or away.</summary>
    [Theory, MemberData(nameof(EveryEndOfSomebody))]
    public void It_goes_with_whoever_had_it(string way, string end, bool here)
    {
        ActorId keeper = game.Put("keeper", new(0, 0, -2), "the keeper");
        Larder.Pack pack = Larder.PackFor(keeper);
        Larder.Put(pack, Larder.Hammer, 1);
        Assert.True(game.Contents.Follow(It, pack.Its!.Lots[0]));
        Roster roster = game.Village.Roster;
        if (way != "removed") game.Village.Harm.Hurt(keeper, Blow.Everything("arrow"));
        if (!here) roster.Leave(keeper);
        Assert.Null(Histories.WhatIsWrongAfter(It, () =>
        {
            if (way == "body cleared") roster.ClearBody(keeper);
            else if (way == "too many bodies") roster.ClearOldest(Hamlet.Gate, 0);
            else roster.Remove(keeper, "the story");
            roster.Step(1);
        }, end));
        Assert.Equal($"followed [the keeper]; {end}", Lines);
        Assert.Equal((Hamlet.Gate, new Vector3(0, 0, -2)), (Its.Last.Where!.Value.Place, Its.Last.Where!.Value.Feet));
        Assert.Empty(game.Warned);
    }

    /// <summary>One of many is forgotten as if nobody had ever met it, and one who is made may find no room. What they had is told of all the same.</summary>
    [Theory, InlineData("the herd forgotten", Became.Removed), InlineData("no room", Became.NeverCame), InlineData("died where nobody was", Became.ClearedAway)]
    public void It_ends_with_somebody_who_leaves_no_trace(string way, string end)
    {
        Roster roster = game.Village.Roster;
        ActorId who;
        if (way == "no room")
        {
            game.Village.HasRoom = _ => false;
            who = roster.Make(ActorOrigin.Made("keeper"), new Spot(Hamlet.Gate, new(0, 0, -2)));
        }
        else
        {
            who = game.Village.Ledger.Know(game.Village.Ledger.KnowHerd("bat", 1).Members.First());
            if (way == "the herd forgotten")
            {
                roster.Belong(Hamlet.Gate, [new(game.Village.Ledger.OriginOf(who), new Spot(Hamlet.Gate, new(0, 0, -2)))]);
                roster.Step(0);
            }
        }
        using (Visit visit = roster.Visit(who))
        {
            Container pack = new(visit.Actor.Entity);
            Larder.Containers.Restore(pack, new([], []));
            visit.Actor.Give(new HoldsThings(game.Contents, pack, who) { IsList = true });
            Larder.Put(pack, Larder.Hammer, 1);
            Assert.True(game.Contents.Follow(It, visit.Actor.Get<HoldsThings>().Lots[0]));
            if (way == "died where nobody was") game.Village.Harm.Hurt(who, Blow.Everything("arrow"));
        }
        if (way == "the herd forgotten") roster.ForgetHerd("bat", "the cave was grown anew");
        roster.Step(1);
        Assert.Equal((end, true), (Its.Last.What, Its.IsOver));
        Assert.Empty(game.Warned);
    }

    [Fact]
    public void One_out_of_a_heap_that_is_lit_stays_the_same_one_and_one_that_wears_out_says_so()
    {
        Larder.Pack pack = Larder.PackFor(game.Player);
        Larder.Put(pack, Larder.Torch, 3);
        Assert.True(game.Contents.Follow(It, pack.Its!.Lots[0]));
        Wearing wearing = new(game.Contents, new WearingTests.Body { Larder = Larder }) { Wear = Larder.Wear, Lights = Larder.Lights };
        Assert.Null(wearing.Light(pack.Its.Lots.First(lot => Larder.NameOf(lot) == It)));
        Assert.Equal("followed [player]; made into something else [player] by player", Lines);
        Lot lit = pack.Its.Lots.First(lot => Larder.NameOf(lot) == It);
        Assert.Equal("brand", lit.Item.Value);
        Assert.NotNull(Larder.In(pack));

        Larder.Put(pack, Larder.Sword, 1);
        Assert.True(game.Contents.Follow("the captain's sword", Larder.Lot(pack, "sword")));
        Assert.Null(wearing.PutOn(Larder.Lot(pack, "sword")));
        Assert.Equal(Wore.Broke, wearing.Use(Larder.Lot(pack, "sword"), 10));
        Assert.Equal((Became.WornOut, false), (Histories.Of("the captain's sword")!.Last.What, Histories.Of("the captain's sword")!.IsOver));
    }

    [Fact]
    public void What_can_not_be_loaded_says_so_and_is_over_only_when_nothing_is_kept_of_it()
    {
        Larder.Pack pack = Larder.PackFor(game.Player);
        Larder.Put(pack, Larder.Hammer, 1);
        Assert.True(game.Contents.Follow(It, pack.Its!.Lots[0]));
        Assert.Null(game.Uses.Begin(game.Player, "player", "drop", new Portion(pack.Its.Lots[0], 1)));
        string bag = Its.Last.In!.Value.Thing!;
        (List<History> histories, ThingState[] things) = (Again(Histories.Read()), [.. game.Changed]);

        // It lies there and can't be made just now: it is kept for another time.
        game = Open(histories);
        Func<string, Rusty.Engine.Entities.Actor, Shape> makes = game.Made;
        game.Made = (_, _) => throw new InvalidOperationException("no such shape");
        game.Restore(things);
        game.Step();
        Assert.Equal((Became.NotLoaded, false, bag), (Its.Last.What, Its.IsOver, Its.Last.In!.Value.Thing));
        (histories, things) = (Again(Histories.Read()), [.. game.Changed]);
        game = Open(histories);
        game.Restore(things);
        game.Step();
        Assert.Equal(It, Larder.NameOf(In(bag).Lots[0]));
        Assert.Empty(game.Warned);

        // And of one that lies nowhere nothing is kept.
        game = Open(histories);
        game.Restore([.. things.Select(thing => thing with { At = null })]);
        game.Step();
        Assert.Equal((Became.NotLoaded, true), (Its.Last.What, Its.IsOver));
    }

    [Fact]
    public void A_light_that_burns_down_is_burnt()
    {
        game.Add("post", default, Larder.Post());
        Larder.Stands.Add("post");
        Larder.PutNew(In("post").Container, Larder.Brand);
        Assert.True(game.Contents.Follow(It, In("post").Lots[0]));
        Assert.True(Larder.Lights.Light(In("post").Lots[0]));
        Assert.Null(Histories.WhatIsWrongAfter(It, () =>
        {
            game.Village.Roster.Step(20);
            Larder.Lights.SettleAt(20, game.Contents);
        }, Became.Burnt));
    }

    [Fact]
    public void What_is_put_in_place_of_everything_is_thrown_out()
    {
        bool again = false;
        game.Add("chest", new(0, 0, -1), new HoldsThings(game.Contents)
        {
            Look = Larder.Look, IsList = true, FillsAgain = _ => again,
            Fills = filling =>
            {
                filling.Edit.Empty(filling.Container);
                Larder.Put(filling, (Larder.Hammer, 1));
                foreach (UniqueInventoryItem item in filling.Edit.Inventory.View(filling.Container.Owner).UniqueItems.ToArray()) filling.Edit.Follow(filling.Container, item.Entity, It, new("delivered"));
            },
        });
        LookInside();
        Assert.Equal("delivered [chest]", Lines);
        again = true;
        game.Village.Roster.Step(5);
        Assert.Null(Histories.WhatIsWrongAfter(It, () => LookInside(), Became.ThrownOut));
        // The new one goes without: that name was given.
        Assert.Null(Larder.NameOf(In("chest").Lots[0]));
    }

    [Fact]
    public void Two_that_change_places_keep_their_names_and_nothing_is_written()
    {
        AddChest();
        Container chest = In("chest").Container;
        InventoryStackId left = InventoryStackId.Parse("left"), right = InventoryStackId.Parse("right");
        using (ContainerEdit edit = Larder.Containers.Edit())
        {
            foreach (InventoryStackId place in new[] { left, right }) edit.Inventory.Grant(chest.Owner, Larder.Apple, place, 1);
            Assert.True(edit.Follow(chest, left, It) && edit.Follow(chest, right, "the other"));
            Assert.True(edit.Publish());
        }
        using (ContainerEdit edit = Larder.Containers.Edit())
        {
            edit.Rearrange(chest, left, right, 1);
            Assert.True(edit.Publish());
        }
        Assert.Equal((It, "the other"), (Histories.NameOf(new StackPlace(chest.Owner, right)), Histories.NameOf(new StackPlace(chest.Owner, left))));
        Assert.Equal((1, 1), (Its.Ever, Histories.Of("the other")!.Ever));
        Histories.Look();
        Assert.Empty(game.Warned);
    }

    /// <summary>A cart that takes as much as it can, and a trader who sells as much as anybody wants.</summary>
    [Theory, InlineData(true), InlineData(false)]
    public void What_goes_as_far_as_it_fits_is_told_like_the_rest(bool single)
    {
        Follow(single, Holds.Here);
        Assert.Null(Histories.WhatIsWrongAfter(It, () => game.Contents.Do(new Deal(new Goes("chest", Party.Nobody, Portion.Everything) { AsFarAsItFits = true, Cause = new("sold") }), out _), "sold"));
    }

    /// <summary>Defeat recovery stripping either moves a followed item into a captor's container or ends it with the supplied cause.</summary>
    [Theory, InlineData(true, true), InlineData(true, false), InlineData(false, true), InlineData(false, false)]
    public void What_is_stripped_on_defeat_is_told_like_the_rest(bool single, bool takenIntoPack)
    {
        Follow(single, Holds.Here);
        Container? to = takenIntoPack ? Larder.PackFor(game.Player) : null;
        string? ends = takenIntoPack ? null : "confiscated";
        Assert.Null(Histories.WhatIsWrongAfter(It, () =>
        {
            StripResult stripped = DefeatRecovery.Strip(Larder.Containers, In("chest").Container, to, cause: new("confiscated"));
            Assert.True(stripped.Published);
        }, ends));
        Assert.Equal("confiscated", Its.Last.What);
        Assert.Equal(!takenIntoPack, Its.IsOver);
    }

    [Fact]
    public void A_refused_deal_and_one_that_was_only_tried_write_nothing()
    {
        Follow(true, Holds.Here);
        Larder.PackFor(game.Player, carries: 1);
        Deal heavy = new(new Goes("chest", game.Player, Portion.Everything));
        Assert.Null(game.Contents.Do(heavy, out _));
        using (ContainerEdit edit = Larder.Containers.Edit(new("dreamt"))) edit.Empty(In("chest").Container);
        Assert.Equal("forged [chest]", Lines);
    }

    /// <summary>The net under all of it: a game that forgets to write the name, and one that goes around the edits.</summary>
    [Theory, InlineData("forgets the name"), InlineData("uses the Engine's own edit"), InlineData("forgets the name before a save")]
    public void What_is_missing_without_a_word_is_a_fault_and_is_said_with_where_it_was(string how)
    {
        Follow(true, Holds.Here);
        if (how == "uses the Engine's own edit")
        {
            using InventoryEdit edit = Larder.Store.Prepare();
            edit.DestroyUnique(In("chest").Lots[0].Unique!.Value);
            edit.Publish();
            Histories.Read();
        }
        else
        {
            Larder.Forgets = true;
            if (how.EndsWith("save")) Load();
            else ComeBack();
            LookInside();
            Histories.Look();
        }
        Assert.Equal((Became.Lost, true, "chest", Hamlet.Gate), (Its.Last.What, Its.IsOver, Its.Last.InName, Its.Last.WhereName));
        Assert.Contains(It, Assert.Single(game.Warned));
        Histories.Look();
        Assert.Single(game.Warned);
    }

    /// <summary>Whoever only looks at what lies there from the beginning changes nothing, though it is followed from that look on.</summary>
    [Theory, InlineData("nothing"), InlineData("waits for it"), InlineData("opens it")]
    public void What_is_followed_from_the_beginning_is_in_a_save_once_somebody_touches_it(string whoever)
    {
        Placed(game);
        _ = In("chest").Container;
        Assert.Equal("lay there [chest]", Lines);
        if (whoever == "waits for it") Histories.Await(It);
        if (whoever == "opens it") LookInside();
        bool saved = whoever != "nothing";
        Assert.Equal((saved ? 1 : 0, saved ? 1 : 0), (Histories.Read().Count, game.Changed.Count));

        // They go away and come back.
        double before = Its.Last.At;
        game.Things.Leave("chest");
        Assert.Equal(saved, Histories.Of(It) is not null);
        game.Village.Roster.Step(5);
        Placed(game);
        Named();

        // And the same through a save.
        List<History> histories = Again(Histories.Read());
        IReadOnlyList<ThingState> things = game.Changed;
        game = Open(histories);
        game.Restore([.. things]);
        Placed(game);
        game.Contents.Step();
        Named();
        Assert.Null(Histories.WhatIsWrongAfter(It, () => Deal(new("sold")), "sold"));
        Assert.Empty(game.Warned);

        void Named()
        {
            _ = In("chest").Container;
            Assert.Equal((It, "lay there [chest]"), (Larder.NameOf(In("chest").Lots[0]), Lines));
            if (saved) Assert.Equal(before, Its.Last.At);
        }

        void Placed(Cottage game) => game.Add("chest", new(0, 0, -1), new HoldsThings(game.Contents)
        {
            Look = Larder.Look, IsList = true,
            Fills = filling =>
            {
                Larder.Put(filling, (Larder.Hammer, 1));
                filling.Edit.Follow(filling.Container, filling.Edit.Inventory.View(filling.Container.Owner).UniqueItems[0].Entity, It, new("lay there"));
            },
        });
    }

    /// <summary>What was put into a chest that nobody has opened is in the save, whoever looks at it afterwards, and what comes to it by that look isn't.</summary>
    [Theory, InlineData(false), InlineData(true)]
    public void What_was_in_an_unopened_chest_before_a_look_keeps_its_history(bool throwsOut)
    {
        Placed();
        Assert.True(game.Contents.Change("chest", (edit, chest) =>
        {
            Larder.Put(new Filling(edit, chest, 0, null), (Larder.Ring, 1));
            Assert.True(edit.Follow(chest, edit.Inventory.View(chest.Owner).UniqueItems[0].Entity, It, new("hidden")));
        }));
        Again();
        string[] names = throwsOut ? ["another", It] : [It];

        // One look, and they go away and come back, and once more through a save.
        _ = In("chest").Container;
        Assert.Equal((2, throwsOut), (Histories.All.Count, Its.IsOver));
        Assert.Equal(names, Histories.Read().Select(one => one.Name));
        game.Things.Leave("chest");
        Assert.Equal(names, Histories.All.Select(one => one.Name).Order());
        Placed();
        _ = In("chest").Container;
        Again();
        _ = In("chest").Container;
        Assert.Equal(throwsOut ? "hidden [chest]; thrown out" : "hidden [chest]", Lines);
        Assert.Equal(throwsOut ? ["another"] : ["another", It], In("chest").Lots.Select(lot => Larder.NameOf(lot)).Order());
        Assert.Empty(game.Warned);

        void Again()
        {
            (List<History> histories, IReadOnlyList<ThingState> things) = (HistoriesTests.Again(Histories.Read()), game.Changed);
            game = Open(histories);
            game.Restore([.. things]);
            Placed();
            game.Contents.Step();
        }

        void Placed() => game.Add("chest", new(0, 0, -1), new HoldsThings(game.Contents)
        {
            Look = Larder.Look, IsList = true,
            Fills = filling =>
            {
                if (throwsOut) filling.Edit.Empty(filling.Container);
                Larder.Put(filling, (Larder.Hammer, 1));
                EntityId hammer = filling.Edit.Inventory.View(filling.Container.Owner).UniqueItems.First(item => item.Definition == Larder.Hammer.Id).Entity;
                filling.Edit.Follow(filling.Container, hammer, "another", new("lay there"));
            },
        });
    }

    [Fact]
    public void The_first_line_and_the_last_are_kept_with_how_many_are_missing()
    {
        Follow(true, Holds.Here);
        game.Add("other", new(2, 0, -1), Larder.Chest());
        for (int i = 0; i < 30; i++) Assert.NotNull(game.Contents.Do(new Deal(new Goes(i % 2 == 0 ? "chest" : "other", i % 2 == 0 ? "other" : "chest", Portion.Everything)) { Cause = new($"{i}") }, out _));
        Assert.Equal((20, 11, 31, "forged", "11", "29"), (Its.Lines.Count, Its.Missing, Its.Ever, Its.Lines[0].What, Its.Lines[1].What, Its.Last.What));
        Histories.Await(It);
        Deal(new("sold"));
        Assert.Equal((20, 12), (Its.Lines.Count, Its.Missing));
        Histories.LetGo(It);
        Assert.Equal((6, 26, "forged", "26", "sold"), (Its.Lines.Count, Its.Missing, Its.Lines[0].What, Its.Lines[1].What, Its.Last.What));
        // A game that has heard enough of it forgets it by its name.
        Histories.Forget(It);
        Assert.Null(Histories.Of(It));
    }

    [Fact]
    public void An_older_save_brings_back_what_was_known_then()
    {
        Follow(true, Holds.Here);
        (List<History> then, IReadOnlyList<ThingState> things) = (Again(Histories.Read()), game.Changed);
        Deal(new("sold"));
        Histories.Restore(then);
        game.Restore([.. things]);
        game.Contents.Step();
        Assert.Equal("forged [chest]", Lines);
        LookInside();
        Assert.Equal(It, Larder.NameOf(In("chest").Lots[0]));
        Assert.Null(Histories.WhatIsWrongAfter(It, () => Deal(new("sold")), "sold"));
        Assert.Empty(game.Warned);
    }

    public static TheoryData<bool, bool, Holds> StashHazards()
    {
        TheoryData<bool, bool, Holds> all = [];
        foreach (bool obliterate in new[] { false, true })
            foreach (bool single in new[] { true, false })
                foreach (Holds holds in Enum.GetValues<Holds>())
                    all.Add(obliterate, single, holds);
        return all;
    }

    [Theory, MemberData(nameof(StashHazards))]
    public void A_followed_item_in_a_site_stash_ends_cleanly_when_destroyed_by_a_hazard(bool obliterate, bool single, Holds holds)
    {
        Follow(single, holds);
        StashSiteRules siteRules = new();
        Sites sites = new(siteRules, []);
        Site house = sites.Add(new SitePlan("house", new PartPlan("room")));
        StashRules stashRules = new(obliterate);
        Stashes stashes = new(sites, game.Contents, stashRules);
        stashes.Bind("chest", house.Part("room"), Owner.Of(game.Player), "chest");

        Assert.Null(Histories.WhatIsWrongAfter(It, () =>
        {
            game.Village.Roster.Step(15);
            sites.Set(house.Part("room"), Left.Gone, 15);
            stashes.PartChanged(house.Part("room"), Left.Whole, 15, "fire");
        }, Became.Burnt));
        Assert.Equal((Became.Burnt, true, "chest", 15d, "house fire"), (Its.Last.What, Its.IsOver, Its.Last.InName, Its.Last.At, Its.Last.Because));
        Assert.Empty(game.Warned);
    }

    private sealed class StashSiteRules : ISiteRules
    {
        public bool Is(SitePart part, string asked) => false;
        public void Changed(SitePart part, Left was, double moment) { }
        public void Answers(SitePart part, string asked, bool now, double moment) { }
    }

    private sealed class StashRules(bool obliterate) : IStashRules
    {
        public StashExposure OnPartChanged(Stash stash, SitePart part, Left was, double moment, string? hazard) =>
            part.Left != Left.Gone ? StashExposure.None
                : obliterate ? StashExposure.Obliterate(new Cause(Became.Burnt, Because: "house fire"), "fire")
                : StashExposure.Damage(new Cause(Became.Burnt, Because: "house fire"), "fire");
    }
}
