using System.Numerics;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Handling;

namespace RustyWorlds.Tests.Hotbars;

/// <summary>Filling the hotbar and a ring of one's own, as docs/screens.md has it.</summary>
public sealed class ArrangingTests
{
    private readonly Cottage game = new();
    private readonly Larder.Pack pack;
    private readonly PackPlaces places;
    private readonly List<string> did = [];
    private readonly Hotbar bar, own;
    private readonly Arranging arranging;

    public ArrangingTests()
    {
        game.Village.Walls.Add((new(-30, -1, -30), new(30, 0, 30)));
        pack = game.Larder.PackFor(game.Player, carries: 200, places: 6, new PackLayout(3));
        game.Of(game.Player).Give(new PackUses(game.Contents, new Meals(this)));
        game.Actions.Add(new("rest", "Rests.", asked => did.Add($"rest {asked.Much}")) { Much = new("hours", 1, 24) });
        places = new PackPlaces(game.Actions, game.Typed, game.Uses, game.Player);
        bar = new(4, asked => game.Ask(asked), game.Actions.WouldRefuse) { Pack = places, OfThePack = 2 };
        own = new(3, asked => game.Ask(asked), game.Actions.WouldRefuse);
        arranging = new(new("the hotbar", bar), new("your own commands", own)) { Search = game.Search };
        game.Add("chest", new Vector3(0, 0, -1), game.Larder.Chest((Larder.Torch, 2)));
    }

    private static readonly Asked Rest = new("rest", Much: 6), Wait = new("rest", Much: 1);
    private string Rows => string.Join(" | ", new[] { bar, own }.Select(row => string.Join(", ", Enumerable.Range(1, row.Count).Select(place => row.Pile(place) is Lot lot ? $"[{lot.Item.Value}]" : row[place] is Asked asked && !(place <= row.OfThePack && asked == new Asked("use-place", Much: place)) ? asked.ToString() : "-"))));
    private string In => game.Larder.In(pack);

    private void Go(int row, int place) => Assert.Null(arranging.Point(row, place, arranging.KeyOf(row, place)));

    private void OpenPack(int at)
    {
        Assert.Null(game.Uses.Begin(game.Player, "chest", "search"));
        SearchSide mine = game.Search.Mine;
        Assert.Null(game.Search.Point(ofOwn: true, at, mine.Places[at]?.Lot.Key));
    }

    /// <summary>From the pack: what they have chosen there is asked for by name, stays in the pack, and lies on the first empty place at once.</summary>
    [Fact]
    public void A_line_of_the_pack_goes_on_a_place_by_its_plainest_use()
    {
        game.Larder.Put(pack, Larder.Coin, 5);
        game.Larder.Put(pack, Larder.Coin, 5);
        game.Larder.Put(pack, Larder.Apple, 3);
        bar.Put(3, Rest);
        OpenPack(1);
        Assert.Null(arranging.Take());
        Assert.Equal((true, 0, 4, "eat apple"), (arranging.IsOpen, arranging.Row, arranging.Place, arranging.Carried!.Asks?.ToString()));
        Assert.Equal("", arranging.Said);
        Assert.Null(arranging.PutDown());
        // They came with it, so that is all, and the pack is still open.
        Assert.Equal((false, true, "[coin], [apple], rest 6, eat apple | -, -, -"), (arranging.IsOpen, game.Search.IsOpen, Rows));
        Assert.Equal((0, "apple 3, coin 10"), (did.Count, In));
    }

    /// <summary>On the pack's own places the pile itself goes there, and what lay there comes to where it was.</summary>
    [Fact]
    public void On_the_packs_own_places_the_pile_itself_lies()
    {
        game.Larder.Put(pack, Larder.Apple, 3);
        game.Larder.Put(pack, Larder.Torch, 1);
        game.Larder.Put(pack, Larder.Coin, 5);
        OpenPack(2);
        // There is nothing to do with a coin, so it can lie there but nothing can ask for it.
        Assert.Null(arranging.Take());
        Go(0, 1);
        Assert.Equal("There is apple. It changes places with coin.", arranging.Said);
        Go(0, 3);
        Assert.Equal("There is nothing to do with it but carry it.", arranging.PutDown()?.Why);
        Assert.NotNull(arranging.Carried);
        Go(0, 1);
        Assert.Null(arranging.PutDown());
        Assert.Equal(("coin", "apple"), (places.At(1)!.Value.Item.Value, places.At(3)!.Value.Item.Value));

        // Onto a request it takes that one's place, which is said beforehand.
        bar.Put(2, null);
        Assert.Null(places.At(2));
        bar.Put(2, Rest);
        Assert.Null(game.Search.Point(ofOwn: true, 2, places.At(3)!.Value.Key));
        Assert.Null(arranging.Take());
        Go(0, 2);
        Assert.Equal("There is rest 6. It leaves the hotbar.", arranging.Said);
        Assert.Null(arranging.PutDown());
        Assert.Equal("[coin], [apple], -, - | -, -, -", Rows);
    }

    /// <summary>Beside a hotbar that holds only requests a thing with which nothing can be done isn't even picked up.</summary>
    [Fact]
    public void A_hotbar_of_requests_only_refuses_what_has_no_use()
    {
        game.Larder.Put(pack, Larder.Coin, 5);
        Hotbar requests = new(4, asked => game.Ask(asked), game.Actions.WouldRefuse) { Pack = places };
        Arranging only = new(new ArrangedRow("the hotbar", requests)) { Search = game.Search };
        OpenPack(0);
        Assert.Equal("There is nothing to do with it but carry it.", only.Take()?.Why);
        Assert.False(only.IsOpen);
        Assert.Null(game.Search.Point(ofOwn: true, 1, null));
        Assert.Equal("There is nothing there to put on the hotbar.", only.Take()?.Why);
    }

    /// <summary>A line of a ring goes on a place, and what stood there leaves it. Letting go of it changes nothing.</summary>
    [Fact]
    public void A_request_goes_on_a_place_and_says_what_leaves_it()
    {
        bar.Put(3, Wait);
        arranging.Take(Rest);
        Go(0, 3);
        Assert.Equal("There is rest 1. It leaves the hotbar.", arranging.Said);
        arranging.Back();
        Assert.Equal((false, "-, -, rest 1, - | -, -, -"), (arranging.IsOpen, Rows));
        arranging.Take(Rest);
        Go(1, 2);
        Assert.Null(arranging.PutDown());
        Assert.Equal((false, "-, -, rest 1, - | -, rest 6, -"), (arranging.IsOpen, Rows));
        Assert.Empty(did);
    }

    /// <summary>Picked up from a place, it changes with what lies on another, on the same row or the other one, and they can go on.</summary>
    [Fact]
    public void What_lies_there_is_picked_up_put_down_and_taken_off()
    {
        game.Larder.Put(pack, Larder.Apple, 3);
        bar.Put(3, Rest);
        own.Put(1, Wait);
        arranging.Open();
        Assert.Equal("apple", arranging.Said);
        Assert.Null(arranging.PickUp());
        Go(0, 3);
        Assert.Equal("There is rest 6. It changes places with apple.", arranging.Said);
        // On a place beyond the pack's own it asks for the pile, which went to a free place that isn't on the hotbar.
        Assert.Null(arranging.PickUp());
        Assert.Equal((true, null, "rest 6, -, use-place 3, - | rest 1, -, -"), (arranging.IsOpen, arranging.Carried, Rows));
        Go(0, 1);
        Assert.Null(arranging.PickUp());
        Go(1, 1);
        Assert.Null(arranging.PutDown());
        Assert.Equal("rest 1, -, use-place 3, - | rest 6, -, -", Rows);
        Assert.Null(arranging.Empty());
        Assert.Equal("There is nothing there.", arranging.Empty()?.Why);
        Assert.Equal("There is nothing there to pick up.", arranging.PickUp()?.Why);
        Assert.Equal("rest 1, -, use-place 3, - | -, -, -", Rows);
        // One step back lets go of it, and the next closes.
        Go(0, 3);
        Assert.Null(arranging.PickUp());
        arranging.Back();
        Assert.Equal((true, null), (arranging.IsOpen, arranging.Carried));
        arranging.Back();
        Assert.False(arranging.IsOpen);
        Assert.Empty(did);
    }

    /// <summary>A pile laid on the other row stays in its place, and the other row asks for it.</summary>
    [Fact]
    public void A_pile_stays_when_the_other_row_asks_for_it()
    {
        game.Larder.Put(pack, Larder.Apple, 3);
        arranging.Open();
        Assert.Null(arranging.PickUp());
        Go(1, 2);
        Assert.Null(arranging.PutDown());
        Assert.Equal("[apple], -, -, - | -, use-place 1, -", Rows);
    }

    /// <summary>What they carry is eaten meanwhile, and nothing else is put there instead.</summary>
    [Fact]
    public void What_has_gone_is_not_put_down()
    {
        game.Larder.Put(pack, Larder.Apple, 1);
        OpenPack(0);
        Assert.Null(arranging.Take());
        Go(0, 4);
        Assert.Null(arranging.Update());
        using (ContainerEdit edit = game.Larder.Containers.Edit()) Assert.True(edit.Use(pack, Larder.Apple.Id, 1) && edit.Publish());
        Assert.Equal("It isn't there any more.", arranging.PutDown()?.Why);
        Assert.Equal((false, "-, -, -, - | -, -, -"), (arranging.IsOpen, Rows));
        // Nor does a pointer do anything to what the page no longer shows rightly.
        arranging.Open();
        Assert.Equal("It isn't there any more.", arranging.Point(0, 3, "rest 6")?.Why);
    }

    /// <summary>Along the row and over to the other, round the ends by a press and up to them while the key is held.</summary>
    [Fact]
    public void Going_along_both_rows()
    {
        arranging.Open();
        Assert.Equal([(0, 2), (0, 1), (0, 4), (0, 4), (1, 3), (0, 3), (1, 3), (1, 1)], Went((1, 0, false), (-1, 0, false), (-1, 0, false), (1, 0, true), (0, 1, false), (0, 1, false), (0, -1, false), (1, 0, false)));

        IEnumerable<(int, int)> Went(params (int Right, int Down, bool On)[] keys) => keys.Select(key =>
        {
            arranging.Go(key.Right, key.Down, key.On);
            return (arranging.Row, arranging.Place);
        });
    }

    private sealed class Meals(ArrangingTests test) : IPackUseRules
    {
        private static readonly Verb Eats = new("eat", "") { Portions = true, OneAtATime = true, Takes = Verb.AtIt };
        public IReadOnlyList<Verb> Verbs { get; } = [Eats];

        public void Offer(in Asking asking, in Lot lot, List<Use> uses)
        {
            if (lot.Item == Larder.Apple.Id) uses.Add(new(Eats, "Eat"));
        }

        public string? Do(in Asking asking, Verb verb, in Lot lot, ulong many)
        {
            test.did.Add($"{verb.Name} {lot.Item.Value}");
            return null;
        }
    }
}
