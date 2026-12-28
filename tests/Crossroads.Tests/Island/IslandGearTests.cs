using Crossroads.Containers;
using Crossroads.Island;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Trade;
using Rusty.Engine;
using Rusty.Engine.Input;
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

    /// <summary>One key goes through the kinds of things, on a controller too, and the pack has another key to be put away with.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_kind_of_things_after_the_other_is_looked_for_with_a_key(bool pad) => Loaded.InTheWindow("island", (product, window) =>
    {
        Stage stage = product.Stage;
        VillageTrade trade = ((IslandScene)stage.Scene).Life.Trade;
        Assert.NotNull(trade.Contents.Do(new Deal(new Goes(Party.Nobody, trade.Player, Goods.Torch.Id, 2)), out Refused? _));
        Search search = stage.Hands!.Search!;
        Press(KeyboardControl.KeyI, ControllerButton.Button8);
        Assert.Equal((true, -1), (search.IsOpen, search.Filter));
        Assert.DoesNotContain("What you look for", stage.Hands.Shown);
        foreach (string kind in (string[])["Food", "To wear and hold", "Lights", "Money"])
        {
            Press(KeyboardControl.KeyV, ControllerButton.Button8);
            Assert.Equal(kind, search.Filters[search.Filter].Name);
            Assert.Contains($"What you look for: {kind.ToLowerInvariant()}.", stage.Hands.Shown);
            foreach (SearchLine line in search.Mine.Lines)
                Assert.Equal(line.Lot.Item == Goods.Torch.Id ? kind is "Food" or "Money" : TradeGoods.Money.Is(line.Lot.Item) ? kind != "Money" : true, search.Fades(line.Lot));
        }
        Press(KeyboardControl.KeyV, ControllerButton.Button8);
        Assert.Equal(-1, search.Filter);
        Press(KeyboardControl.KeyV, ControllerButton.Button8);
        Press(KeyboardControl.KeyI, ControllerButton.Button1);
        Assert.False(search.IsOpen);
        // It is off when they open it again.
        Press(KeyboardControl.KeyI, ControllerButton.Button8);
        Assert.Equal((true, -1), (search.IsOpen, search.Filter));

        // The bar has the numbers that the words have, and only the pack has one.
        (double has, double most) = stage.Scene.Load(own: true)!.Value;
        Assert.Contains($"weighs {has} of {most}", trade.HowFull);
        Assert.Null(stage.Scene.Load(own: false));

        // A page of the developer menu has the pack become a tab, and the page is told.
        Assert.False(stage.Scene.PackInMenu);
        Assert.True(new TownDebugModule(() => stage).Menu(on: true).Status == Rusty.Engine.Debugging.DebugCommandStatus.Success);
        Assert.True(stage.Scene.PackInMenu);
        window.Update(1);
        Assert.Contains("packInMenu", product.Sent);

        void Press(KeyboardControl key, ControllerButton button) => window.Send(Window.Edge(pad ? button : key, InputEdge.Pressed), Window.Edge(pad ? button : key, InputEdge.Released));
    });
}
