using System.Text.Json;
using Crossroads.Containers;
using Crossroads.Saving;
using RustyWorlds.Containers;

namespace Crossroads.Tests.Containers;

/// <summary>The containers scene's pack, nearly full chest and corpse, as the scene starts them.</summary>
public sealed class HoldingsTests
{
    private Holdings holdings = new(Saved.Start);

    [Theory]
    [InlineData(WhenFull.RefuseAll, 0)]
    [InlineData(WhenFull.MoveWhatFits, 2)]
    public void Part_of_a_stack_into_a_nearly_full_chest_keeps_the_total(WhenFull rule, ulong moved)
    {
        ContainerMove move = holdings.Move(holdings.Pack, holdings.Chest, Goods.Apple, 5, rule);

        Assert.Equal((moved, ContainerStop.Slots), (move.Moved, move.Stop));
        Assert.Equal((9 - moved, 4 + moved), (Count(holdings.Save().Pack, "apple"), Count(holdings.Save().Chest, "apple")));
        AssertNothingLost();
    }

    [Fact]
    public void The_total_is_the_same_after_a_save_and_so_is_everything_else()
    {
        holdings.Stow(holdings.Chest);
        holdings.Take(holdings.Corpse);
        Saved before = holdings.Save();

        string file = JsonSerializer.Serialize(before, AsJson.Plain);
        holdings = new Holdings(JsonSerializer.Deserialize<Saved>(file, AsJson.Plain)!);

        Assert.Equal(file, JsonSerializer.Serialize(holdings.Save(), AsJson.Plain));
        AssertNothingLost();
        // And it is still a chest with no space for an apple.
        holdings.Stow(holdings.Chest);
        Assert.Equal(file, JsonSerializer.Serialize(holdings.Save(), AsJson.Plain));
        Assert.Equal("Nothing more goes in: there is no space.", holdings.Outcome);
    }

    [Fact]
    public void The_chest_refuses_what_does_not_all_fit_and_nothing_changes()
    {
        ulong revision = holdings.Revision;
        holdings.Move(holdings.Pack, holdings.Chest, Goods.Apple, 3, WhenFull.RefuseAll);
        Assert.Equal(revision, holdings.Revision);
        AssertHeld(Saved.Start);
    }

    /// <summary>To ask why not changes nothing, and it says so exactly when nothing would change hands. Part of what was asked is something.</summary>
    [Fact]
    public void It_says_beforehand_when_nothing_would_change_hands()
    {
        int refused = 0, went = 0;
        foreach (Container with in (Container[])[holdings.Chest, holdings.Chest, holdings.Chest, holdings.Corpse, holdings.Corpse, holdings.Chest, holdings.Corpse])
            foreach (bool take in (bool[])[false, true, false])
            {
                (ulong revision, string outcome, string held) = (holdings.Revision, holdings.Outcome, JsonSerializer.Serialize(holdings.Save(), AsJson.Plain));
                string? why = take ? holdings.WhyNotTake(with) : holdings.WhyNotStow(with);
                Assert.Equal((revision, outcome, held), (holdings.Revision, holdings.Outcome, JsonSerializer.Serialize(holdings.Save(), AsJson.Plain)));
                if (take) holdings.Take(with);
                else holdings.Stow(with);
                Assert.Equal(why is not null, held == JsonSerializer.Serialize(holdings.Save(), AsJson.Plain));
                if (why is not null) Assert.Equal(why, holdings.Outcome);
                _ = why is null ? went++ : refused++;
            }
        Assert.True(refused >= 4 && went >= 4, $"{refused} refused and {went} went.");
        AssertNothingLost();
    }

    [Fact]
    public void The_corpse_gives_what_the_pack_can_carry_and_keeps_the_rest()
    {
        holdings.Take(holdings.Corpse);

        Assert.Equal("Moved 9 of 11 things. The rest is too heavy.", holdings.Outcome);
        Assert.Equal([new("d", "torch", 1, 60)], holdings.Save().Corpse.Stacks);
        Assert.Equal([new(100, "lantern", 40)], holdings.Save().Corpse.Items);
        AssertNothingLost();
    }

    [Fact]
    public void A_stack_from_the_chest_is_paid_for_or_stays()
    {
        holdings.Take(holdings.Chest);
        Assert.Equal((13UL, 1UL), (Count(holdings.Save().Pack, "apple"), Count(holdings.Save().Pack, "coin")));
        Saved paid = holdings.Save();

        // The torch would fit, but one coin is left and it costs two.
        ContainerMove move = holdings.Move(holdings.Chest, holdings.Pack, Goods.Torch, 1, WhenFull.RefuseAll, price: 2);

        Assert.Equal(1UL, move.Moved);
        Assert.Equal("That costs 2 coins, and you haven't got them.", holdings.Outcome);
        AssertHeld(paid);
    }

    [Fact]
    public void Torches_and_the_lantern_keep_what_they_have_left_to_burn()
    {
        holdings.Move(holdings.Pack, holdings.Corpse, Goods.Torch, 1, WhenFull.RefuseAll);
        Assert.Equal([new("a", "apple", 3), new("b", "coin", 4), new("c", "torch", 2, 25), new("d", "torch", 2, 60)], holdings.Save().Corpse.Stacks);

        holdings.Stow(holdings.Corpse);
        Assert.Equal("Moved 1 of 2 things. The rest is too heavy.", holdings.Outcome);

        holdings = new Holdings(Saved.Start with { Pack = new SavedContainer([], []) });
        holdings.Take(holdings.Corpse);

        Assert.Equal([new("slot.1", "apple", 3), new("slot.2", "coin", 4), new("slot.3", "torch", 1, 25), new("slot.4", "torch", 2, 60)], holdings.Save().Pack.Stacks);
        Assert.Equal([new(100, "lantern", 40)], holdings.Save().Pack.Items);
    }

    private void AssertHeld(Saved expected) => Assert.Equal(JsonSerializer.Serialize(expected, AsJson.Plain), JsonSerializer.Serialize(holdings.Save(), AsJson.Plain));

    /// <summary>Every kind of item is somewhere, as many as the scene started with, less nothing.</summary>
    private void AssertNothingLost()
    {
        foreach (string item in new[] { "apple", "coin", "torch", "lantern" }) Assert.Equal(Total(Saved.Start, item), Total(holdings.Save(), item));
    }

    private static ulong Total(Saved held, string item) => Count(held.Pack, item) + Count(held.Chest, item) + Count(held.Corpse, item);

    private static ulong Count(SavedContainer held, string item) =>
        held.Stacks.Where(stack => stack.Item == item).Aggregate((ulong)held.Items.Count(one => one.Item == item), (total, stack) => total + stack.Quantity);
}
