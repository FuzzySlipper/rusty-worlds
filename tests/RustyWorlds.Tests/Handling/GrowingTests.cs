using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace RustyWorlds.Tests.Handling;

/// <summary>A bush with six apples on it, of which another one grows every twenty hours.</summary>
public sealed class GrowingTests
{
    private const string Bush = "bush 1";
    private const double Each = 20;

    private readonly Cottage game = new(counts: true);
    private readonly Growing growing;
    private readonly Larder.Pack pack;
    private Crop? crop = new(Larder.Apple.Id, 6, Each);

    public GrowingTests()
    {
        growing = new Growing(game.Contents, what => what.StartsWith("bush", StringComparison.Ordinal) ? crop : null);
        pack = game.Larder.PackFor(game.Player);
    }

    [Fact]
    public void What_is_picked_grows_back_one_by_one_and_is_forgotten_then()
    {
        Assert.Equal((6ul, null), (growing.On(Bush), growing.NextAt(Bush)));
        Assert.Empty(growing.Read());

        PassTo(5);
        Assert.Equal(6ul, Pick());
        Assert.Equal((0ul, 5 + Each), (growing.On(Bush), growing.NextAt(Bush)));
        Assert.Equal(ContainerStop.SourceShort, growing.WhyNot(Bush, game.Player)!.Value.Stop);
        Assert.Null(growing.Pick(Bush, game.Player, out Refused? why));
        Assert.Equal(ContainerStop.SourceShort, why!.Value.Stop);
        Assert.Equal([new Picked(Bush, 0, 5)], growing.Read());

        PassTo(5 + Each - .1);
        Assert.Equal(0ul, growing.On(Bush));
        PassTo(5 + 3 * Each);
        Assert.Equal((3ul, 5 + 4 * Each), (growing.On(Bush), growing.NextAt(Bush)));
        PassTo(5 + 6 * Each);
        Assert.Equal((6ul, null), (growing.On(Bush), growing.NextAt(Bush)));
        Assert.Empty(growing.Read());
    }

    [Fact]
    public void Whoever_picks_a_few_does_not_hold_up_the_others()
    {
        Assert.Equal(2ul, Pick(2));
        PassTo(15);
        Assert.Equal(1ul, Pick(1));
        // The first grows when it would have anyway, twenty hours after two of them were picked.
        Assert.Equal((3ul, 20.0), (growing.On(Bush), growing.NextAt(Bush)));
        PassTo(30);
        Assert.Equal(1ul, Pick(1));
        Assert.Equal((3ul, 40.0), (growing.On(Bush), growing.NextAt(Bush)));
        PassTo(100);
        Assert.Equal(6ul, growing.On(Bush));
    }

    [Fact]
    public void It_is_the_same_whether_anybody_looks_and_after_loading()
    {
        Growing other = new(game.Contents, _ => crop);
        Pick(5);
        Assert.NotNull(other.Pick(Bush, game.Player, out _, 5));
        for (double at = 1; at < 130; at += 7.3)
        {
            PassTo(at);
            _ = growing.On(Bush);
            IReadOnlyList<Picked> had = growing.Read();
            growing.Restore(had);
            Assert.Equal(had, growing.Read());
            Assert.Equal((other.On(Bush), other.NextAt(Bush)), (growing.On(Bush), growing.NextAt(Bush)));
        }
        Assert.Empty(other.Read());
    }

    [Fact]
    public void As_many_are_picked_as_fit_and_the_rest_goes_on_growing_there()
    {
        game.Larder.Put(pack, Larder.Apple, 16);
        Assert.Equal(4ul, Pick());
        Assert.Equal(2ul, growing.On(Bush));
        Assert.Equal(ContainerStop.Limit, growing.WhyNot(Bush, game.Player)!.Value.Stop);
        Assert.Null(growing.Pick(Bush, game.Player, out Refused? why));
        Assert.Equal((ContainerStop.Limit, 2ul), (why!.Value.Stop, growing.On(Bush)));
    }

    [Fact]
    public void What_is_picked_is_new_in_the_world_and_counted_once()
    {
        Pick();
        Assert.Equal([new Counted(0, Larder.Apple.Id, 6, 0)], game.Larder.Tally.All);
        Growing given = new(game.Contents, _ => crop) { Given = item => $"the bush, {item.Value}" };
        Assert.NotNull(given.Pick("bush 2", game.Player, out _, 2));
        Assert.Equal("apple 6, apple 2 by the bush, apple", game.Larder.In(pack));
    }

    [Fact]
    public void In_winter_nothing_grows_and_in_spring_there_is_what_grew_since()
    {
        Pick(4);
        crop = null;
        Assert.Equal((0ul, null), (growing.On(Bush), growing.NextAt(Bush)));
        Assert.Null(growing.Pick(Bush, game.Player, out _));
        Assert.Equal([new Picked(Bush, 2, 0)], growing.Read());
        PassTo(Each);
        crop = new(Larder.Apple.Id, 6, Each);
        Assert.Equal(3ul, growing.On(Bush));
        // A smaller crop is whole when it has what there is of it.
        crop = new(Larder.Apple.Id, 3, Each);
        Assert.Equal((3ul, null), (growing.On(Bush), growing.NextAt(Bush)));
    }

    [Fact]
    public void Of_a_thousand_only_those_are_kept_that_have_not_grown_back()
    {
        for (int i = 0; i < 1000; i++)
        {
            growing.Pick($"bush {i}", game.Player, out _, 1);
            using ContainerEdit edit = game.Larder.Containers.Edit();
            edit.Use(pack, Larder.Apple.Id, 1);
            Assert.True(edit.Publish());
            PassTo(i * 10);
        }
        Assert.InRange(growing.Read().Count, 1, 3);
    }

    private ulong Pick(ulong most = ulong.MaxValue) => growing.Pick(Bush, game.Player, out _, most) is Handover done ? done.Went.Aggregate(0ul, (sum, one) => sum + one.Count) : 0;
    private void PassTo(double hour) => game.Village.Roster.Step(hour);
}
