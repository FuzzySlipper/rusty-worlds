using System.Numerics;
using System.Text;
using System.Text.Json;
using Crossroads.Saving;
using Crossroads.Scenes;
using Crossroads.Street;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;
using Wares = Crossroads.Containers.Goods;

namespace Crossroads.Tests.Street;

/// <summary>What docs/screens.md wants to see in Crossroads of the pack with two sides.</summary>
public sealed partial class StreetTests
{
    /// <summary>Four of the shop's goods for four coins, a ring back, nothing for nothing, and nothing at all while nobody is there to be paid.</summary>
    [Fact]
    public void On_the_shelf_many_are_bought_at_once_and_the_places_are_kept() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Assert.True(street.Contents.Change(street.Player, (edit, pack) => { edit.Empty(pack); street.Goods.Put(edit, pack, Wares.Coin, 3); street.Goods.Put(edit, pack, StreetGoods.Ring, 1); }));
        ActorId keeper = street.Of("keeper");
        street.Roster.Walk(keeper, StreetMap.Counter, 0);
        StandAt(stage, StreetMap.AtCounter, StreetMap.Shelf.Centre);
        Assert.Null(stage.Ask(new("search", "shelf")));
        Search search = stage.Hands!.Search!;
        Assert.Equal("shelf", search.Showing);
        string item = search.Inside.First(line => line.Lot.Unique is null).Name;
        ulong had = Many(street.Shelf, item), till = Many(Contents.PackOf(Person("keeper"))!, "coin");

        // Buying comes before taking, and costs as many coins as there are goods.
        search.Choose(false, search.Inside.ToList().FindIndex(line => line.Name == item));
        search.More(1 - (int)search.Many);
        Assert.Equal(("buy", "Buy (1 coin)"), (search.Offered[0].Verb.Name, search.Says(0)));
        search.More(3);
        Assert.Equal(("Buy 4 (4 coins)", "You haven't enough coins."), (search.Says(0), search.Offered[0].WhyNot));
        // The whole pile says what it weighs and is worth, however many of it they mean.
        Assert.Contains($"weighs {had}, costs {had}", stage.Scene.About(search.Open.Places[search.Chosen]!.Value.Lot));
        search.More(-2);
        Assert.Contains($"weighs {had}, costs {had}", stage.Scene.About(search.Open.Places[search.Chosen]!.Value.Lot));
        // With room for one more, two are too many for a sale, and no place lights up for them.
        Assert.True(street.Contents.Change(street.Player, (edit, pack) => street.Goods.Put(edit, pack, StreetGoods.Bread, StreetGoods.Carries - 1)));
        search.Update();
        Assert.NotNull(search.Offered[0].WhyNot);
        Assert.Null(search.PickUp());
        Assert.All(Enumerable.Range(0, search.Mine.Places.Count), place => Assert.NotNull(search.WhyNotThere(ofOwn: true, place)));
        search.More(-1);
        Assert.Contains(Enumerable.Range(0, search.Mine.Places.Count), place => search.WhyNotThere(ofOwn: true, place) is null);
        search.LetGo();
        Assert.True(street.Contents.Change(street.Player, (edit, pack) => { edit.Empty(pack); street.Goods.Put(edit, pack, Wares.Coin, 3); street.Goods.Put(edit, pack, StreetGoods.Ring, 1); }));
        search.Update();
        search.Choose(false, search.Inside.ToList().FindIndex(line => line.Name == item));
        search.More(2 - (int)search.Many);
        Assert.Null(search.Do(0));
        Assert.Equal((had - 2, till + 2, 1ul, 2ul), (Many(street.Shelf, item), Many(Contents.PackOf(Person("keeper"))!, "coin"), Mine("coin"), Mine(item)));

        // The ring the same way, dragged over to the shelf.
        search.Choose(true, search.Mine.Places.ToList().FindIndex(there => there?.Name == "ring"));
        Assert.Equal("worth 5", stage.Scene.About(search.Mine.Places[search.Chosen]!.Value.Lot));
        Assert.Null(search.PickUp());
        search.Turn();
        Assert.Null(search.PutDown());
        Assert.Equal((0ul, 6ul), (Mine("ring"), Mine("coin")));

        // Where it lies is in the save.
        search.Close();
        Assert.Null(stage.Ask(new("move", "coin", 7)));
        stage.Reload();
        street = Still(stage);
        Assert.Null(stage.Ask(new("pack")));
        Assert.Equal("coin", stage.Hands!.Search!.Mine.Places[6]?.Name);
        stage.Hands.Search.Close();

        // Without the keeper it can only be taken, which is stealing.
        street.Roster.Walk(street.Of("keeper"), StreetMap.AtBed, 0);
        StandAt(stage, StreetMap.AtCounter, StreetMap.Shelf.Centre);
        Assert.Null(stage.Ask(new("search", "shelf")));
        Assert.DoesNotContain(stage.Hands.Search.Offered, use => use.Verb.Name == "buy");
        Assert.True(stage.Hands.Search.Offered[0].Minded);
        Assert.Empty(street.Warned);

        Actor Person(string name) => street.Roster.TryGet(street.Of(name), out Actor? actor) ? actor : throw new InvalidOperationException(name);
        ulong Mine(string name) => Many(Contents.PackOf(Person("player"))!, name);
        static ulong Many(HoldsThings its, string name) => its.Lots.Where(lot => lot.Item.Value == name).Aggregate(0ul, (sum, lot) => sum + lot.Count);
    });

    /// <summary>What is asked for on the page comes among the keys in its order, and the page is told what came of it.</summary>
    [Fact]
    public void A_drag_on_the_page_moves_it_and_the_keys_go_on() => InTheWindow((product, window) =>
    {
        Crossroads.Street.Street street = Fresh(product.Stage);
        Assert.True(street.Contents.Change(street.Player, (edit, pack) => { edit.Empty(pack); street.Goods.Put(edit, pack, StreetGoods.Bread, 2); street.Goods.Put(edit, pack, Wares.Coin, 3); }));
        Search search = product.Stage.Hands!.Search!;
        Assert.Null(product.Stage.Ask(new("pack")));
        window.Update(1);
        string bread = search.Mine.Places[0]!.Value.Lot.Key;
        window.Send(Page(new { act = "pick", own = true, place = 0, key = bread }), Page(new { act = "put", own = true, place = StreetGoods.InARow + 2, key = (string?)null, carries = bread }), Key(KeyboardControl.ArrowUp, InputEdge.Pressed), Key(KeyboardControl.ArrowUp, InputEdge.Released));
        window.Update(1);
        Assert.Equal((null, "bread", 2), (search.Mine.Places[0], search.Mine.Places[StreetGoods.InARow + 2]?.Name, search.Chosen));
        window.Send(Page(new { act = "close" }));
        window.Update(1);
        Assert.False(search.IsOpen);
    });

    /// <summary>What the page asks for when somebody clicks on it.</summary>
    private static ProductInputEvent Page(object data) => new()
    {
        Kind = InputEventKind.DirectProductPayload, ValueKind = InputValueKind.ProductPayload, Intent = Encoding.UTF8.GetBytes(PackPage.Intent.Name),
        PayloadContract = Encoding.UTF8.GetBytes(PackPage.Intent.PayloadContract), PayloadData = JsonSerializer.SerializeToUtf8Bytes(data, AsJson.Plain),
    };
}
