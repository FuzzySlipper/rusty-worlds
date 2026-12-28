using RustyWorlds.Handling;

namespace RustyWorlds.Tests.Handling;

/// <summary>What there may be in a chest, by a list of chances.</summary>
public sealed class ChancesTests
{
    private static readonly Chance Coins = new(Larder.Coin.Id, .5, 3, 8), Torches = new(Larder.Torch.Id, .1);

    [Fact]
    public void What_is_in_a_chest_goes_by_its_name_alone()
    {
        Chances chest = new(Coins, Torches);
        // Written down, so that it is the same on another machine and in the next version too.
        Assert.Equal(["coin 6", "", "", "", "coin 4", "", "", ""], Enumerable.Range(0, 8).Select(number => Say(chest, $"chest {number}")));
        Assert.Equal(Say(chest, "chest 0", 4), Say(new(Coins, Torches), "chest 0", 4));
        Assert.True(Enumerable.Range(0, 20).Select(day => Say(chest, "chest 0", day)).Distinct().Count() > 3);
    }

    [Fact]
    public void In_many_chests_there_is_as_much_as_the_list_says()
    {
        ulong[] coins = [.. Many(new(Coins, Torches), Larder.Coin.Id)], torches = [.. Many(new(Coins, Torches), Larder.Torch.Id)];
        Assert.InRange(coins.Length, 4800, 5200);
        Assert.InRange(torches.Length, 900, 1100);
        Assert.All(coins.GroupBy(many => many), number => Assert.InRange(number.Count(), 700, 960));
        Assert.Equal([3ul, 4, 5, 6, 7, 8], coins.Distinct().Order().ToArray());
        Assert.All(torches, many => Assert.Equal(1ul, many));
    }

    [Fact]
    public void Another_line_changes_nothing_about_the_others()
    {
        Chances before = new(Coins), after = new(Torches, new(Larder.Apple.Id, .7), Coins);
        Assert.Equal(Many(before, Larder.Coin.Id), Many(after, Larder.Coin.Id));
    }

    [Fact]
    public void A_kind_that_stands_there_twice_is_drawn_twice()
    {
        Chances twice = new(Coins, Coins);
        Assert.Contains(Enumerable.Range(0, 100), number => twice.Of($"chest {number}") is [var one, var other] && one != other);
        Assert.Contains(Enumerable.Range(0, 100), number => twice.Of($"chest {number}").Count == 1);
    }

    [Fact]
    public void Always_and_never_are_meant_so()
    {
        Chances chest = new(new(Larder.Apple.Id), new(Larder.Coin.Id, 0), new(Larder.Torch.Id, 1, 1, ulong.MaxValue));
        Assert.All(Enumerable.Range(0, 1000), number => Assert.Equal([Larder.Apple.Id, Larder.Torch.Id], chest.Of($"chest {number}").Select(one => one.Item)));
    }

    [Theory]
    [InlineData(1.5, 1, 1)]
    [InlineData(-.1, 1, 1)]
    [InlineData(double.NaN, 1, 1)]
    [InlineData(1, 0, 1)]
    [InlineData(1, 3, 2)]
    public void A_list_that_makes_no_sense_is_refused(double often, ulong least, ulong most) => Assert.Throws<ArgumentException>(() => new Chances(new Chance(Larder.Apple.Id, often, least, most)));

    private static IEnumerable<ulong> Many(Chances chest, Rusty.Engine.Mechanics.ItemDefinitionId item) =>
        Enumerable.Range(0, 10000).SelectMany(number => chest.Of($"chest {number}")).Where(one => one.Item == item).Select(one => one.Many);

    private static string Say(Chances chest, string name, long turn = 0) => string.Join(", ", chest.Of(name, turn).Select(one => $"{one.Item.Value} {one.Many}"));
}
