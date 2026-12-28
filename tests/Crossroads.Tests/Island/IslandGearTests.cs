using Crossroads.Containers;
using Crossroads.Island;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Trade;
using Rusty.Engine.Mechanics;
using Rusty.Engine.Testing;
using RustyWorlds.Handling;

namespace Crossroads.Tests.Island;

/// <summary>What docs/screens.md wants to see in Crossroads of the places for what is worn: a coat, a sword and a torch beside the pack, on an island and in its village.</summary>
public sealed class IslandGearTests
{
    [Fact]
    public void Coat_sword_and_torch_go_to_their_places_and_back()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "island");
        host.Call(_ =>
        {
            stage.Play.Waits = true;
            VillageTrade trade = ((IslandScene)stage.Scene).Life.Trade;
            foreach (ItemDefinition item in (ItemDefinition[])[TradeGoods.Coat, TradeGoods.Sword]) Assert.NotNull(trade.Contents.Do(new Deal(new Goes(trade.Player, ((IWearRules)trade.Gear).Make(item.Id))), out Refused? _));
            Assert.NotNull(trade.Contents.Do(new Deal(new Goes(Party.Nobody, trade.Player, Goods.Torch.Id, 2)), out Refused? _));
            Assert.Null(stage.Ask(new("pack")));
            Search search = stage.Hands!.Search!;
            Assert.Equal(["Body", "Right hand", "Left hand"], search.Mine.Worn.Select(one => one.Place.Name));
            Assert.Equal(["No pockets", "Nothing to strike with", "No light"], stage.Scene.Wears);

            Put("coat", 0);
            Put("sword", 1);
            Put("torch", 2);
            Assert.Equal(["coat", "sword", "used-torch"], search.Mine.Worn.Select(one => one.Line?.Lot.Item.Value));
            Assert.Equal((1ul, false), (search.Mine.Lines.First(line => line.Lot.Item == Goods.Torch.Id).Lot.Count, search.Mine.Places.Any(line => line?.Lot.Item == TradeGoods.Coat.Id)));
            Assert.StartsWith("Pockets for", stage.Scene.Wears[0]);
            Assert.StartsWith("Light for", stage.Scene.Wears[2]);
            Assert.Contains("Right hand: sword", stage.Hands.Shown);

            // Taken off it lies where they put it, and the light is out.
            int free = search.Mine.Places.ToList().FindLastIndex(line => line is null);
            search.ChooseWorn(2);
            Assert.Null(search.PickUp());
            search.Choose(ofOwn: true, free);
            Assert.Null(search.PutDown());
            Assert.Equal(("used-torch", "No light"), (search.Mine.Places[free]?.Lot.Item.Value, stage.Scene.Wears[2]));

            void Put(string item, int worn)
            {
                search.Choose(ofOwn: true, search.Mine.Places.ToList().FindIndex(line => line?.Lot.Item.Value == item));
                Assert.Null(search.PickUp());
                Assert.NotNull(search.WhyNotThere((worn + 1) % 3));
                search.ChooseWorn(worn);
                Assert.Null(search.PutDown());
                Assert.Null(search.Carried);
            }
            stage.Dispose();
        });
    }
}
