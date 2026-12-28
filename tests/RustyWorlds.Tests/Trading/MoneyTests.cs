using Rusty.Engine.Mechanics;
using RustyWorlds.Handling;
using RustyWorlds.Tests.Handling;
using RustyWorlds.Trading;

namespace RustyWorlds.Tests.Trading;

public sealed class MoneyTests
{
    private static readonly ItemDefinitionId Gold = ItemDefinitionId.Parse("gold"), Silver = ItemDefinitionId.Parse("silver"), Copper = ItemDefinitionId.Parse("copper");
    private static readonly Money Coins = new(new(Copper, 1), new(Gold, 100), new(Silver, 10));

    [Theory]
    // Gold, silver and copper: what they have, what is in the till, and what goes over.
    [InlineData(23, "1 5 9", "0 0 0", "0 2 3")]
    [InlineData(23, "0 0 40", "0 0 0", "0 0 23")]
    [InlineData(23, "0 3 0", "0 0 7", "0 3 -7")]
    [InlineData(23, "1 0 0", "0 9 9", "1 -7 -7")]
    [InlineData(91, "1 0 1", "0 1 0", "1 -1 1")]
    [InlineData(100, "1 9 9", "0 0 0", "1 0 0")]
    [InlineData(0, "1 9 9", "0 0 0", "0 0 0")]
    // The till has no silver, only copper.
    [InlineData(50, "1 0 0", "0 0 50", "1 0 -50")]
    public void The_right_coins_go_over_and_the_change_comes_back(ulong price, string has, string till, string goes)
    {
        Assert.Equal(goes, string.Join(' ', Coins.Count(price, Read(has), Read(till), out Unpaid why)!));
        Assert.Equal(Unpaid.No, why);
    }

    [Theory]
    [InlineData(23, "0 2 2", "9 9 9", Unpaid.NotEnough)]
    [InlineData(23, "0 3 0", "9 9 6", Unpaid.NoChange)]
    [InlineData(23, "1 0 0", "0 0 0", Unpaid.NoChange)]
    public void Or_it_says_why_not(ulong price, string has, string till, Unpaid why)
    {
        Assert.Null(Coins.Count(price, Read(has), Read(till), out Unpaid said));
        Assert.Equal(why, said);
    }

    /// <summary>Compared with trying everything there is, in small purses with odd worths too.</summary>
    [Fact]
    public void It_finds_a_way_whenever_there_is_one()
    {
        Random dice = new(1);
        int ways = 0, none = 0;
        for (int i = 0; i < 3000; i++)
        {
            ulong small = (ulong)dice.Next(1, 3), middle = small * (ulong)dice.Next(2, 6), large = middle * (ulong)dice.Next(2, 5);
            Money money = new(new(Gold, large), new(Silver, middle), new(Copper, small));
            ulong[] has = Purse(), till = Purse();
            ulong price = (ulong)dice.Next(0, 60);
            bool can = false;
            for (long a = -(long)till[0]; a <= (long)has[0]; a++)
                for (long b = -(long)till[1]; b <= (long)has[1]; b++)
                    for (long c = -(long)till[2]; c <= (long)has[2]; c++) can |= a * (long)large + b * (long)middle + c * (long)small == (long)price;
            long[]? go = money.Count(price, has, till, out Unpaid why);
            Assert.Equal(can, go is not null);
            Assert.Equal(can, why == Unpaid.No);
            if (go is null)
            {
                none++;
                continue;
            }
            ways++;
            Assert.Equal((long)price, go[0] * (long)large + go[1] * (long)middle + go[2] * (long)small);
            for (int kind = 0; kind < 3; kind++) Assert.InRange(go[kind], -(long)till[kind], (long)has[kind]);
        }
        Assert.True(ways > 300 && none > 300, $"{ways} ways and {none} without");

        ulong[] Purse() => [(ulong)dice.Next(0, 4), (ulong)dice.Next(0, 5), (ulong)dice.Next(0, 6)];
    }

    [Fact]
    public void A_very_full_purse_takes_no_longer() =>
        Assert.Equal([0, 0, 5_000_000_000], new Money(new(Gold, 100), new(Silver, 10), new(Copper, 1)).Count(5_000_000_000, [0, 0, 9_000_000_000], [1_000_000, 1_000_000, 0], out _)!);

    /// <summary>The coins that come back make room for each other in a deal, and go with the goods or not at all.</summary>
    [Fact]
    public void Paying_is_part_of_the_deal()
    {
        Money money = new(new(Larder.Coin.Id, 1), new(Larder.Torch.Id, 10));
        Cottage game = new();
        HoldsThings purse = Chest("purse", (Larder.Torch, 2)), till = Chest("till", (Larder.Coin, 9)), shelf = Chest("shelf", (Larder.Apple, 3));
        Assert.Equal((20UL, 9UL), (money.In(purse.Lots), money.In(till.Lots)));

        Goes[] paid = money.Pay(13, "purse", purse.Lots, "till", till.Lots, out _)!;
        Assert.NotNull(game.Contents.Do(new Deal([new("shelf", "purse", Larder.Apple.Id, 3), .. paid]), out _));
        Assert.Equal((7UL, 22UL), (money.In(purse.Lots), money.In(till.Lots)));
        Assert.Null(money.Pay(8, "purse", purse.Lots, "till", till.Lots, out Unpaid why));
        Assert.Equal(Unpaid.NotEnough, why);

        HoldsThings Chest(string name, params (ItemDefinition Item, ulong Many)[] holds)
        {
            HoldsThings its = new(game.Contents) { Look = Larder.Look };
            game.Add(name, new(0, 0, -1), its);
            Assert.True(game.Contents.Change(name, (edit, into) => { foreach ((ItemDefinition item, ulong many) in holds) game.Larder.Put(edit, into, item, many); }));
            return its;
        }
    }

    [Fact]
    public void Money_of_odd_worths_is_refused()
    {
        Assert.Throws<ArgumentException>(() => new Money(new(Gold, 25), new(Silver, 10)));
        Assert.Throws<ArgumentException>(() => new Money(new(Gold, 10), new(Silver, 10)));
        Assert.Throws<ArgumentException>(() => new Money(new(Gold, 10), new(Gold, 1)));
        Assert.Throws<ArgumentException>(() => new Money(new Coin(Gold, 0)));
    }

    private static ulong[] Read(string counts) => [.. counts.Split(' ').Select(ulong.Parse)];
}
