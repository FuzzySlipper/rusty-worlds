using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Handling;

/// <summary>A torch that burns for five hours and leaves a stub, and a lantern that burns for ten and takes oil for four.</summary>
public sealed class LightsTests
{
    private const string Ground = "bag 1";
    private readonly Cottage game = new(counts: true);
    private readonly Larder.Pack pack;

    public LightsTests() => pack = game.Larder.PackFor(game.Player, carries: 60);

    private Lights Lights => game.Larder.Lights;

    [Fact]
    public void A_light_burns_only_while_it_is_lit_and_putting_it_out_saves_what_is_left()
    {
        Lot lantern = Has(Larder.Lantern);
        PassTo(20);
        Assert.Equal((10, false, null), (Lights.Left(lantern), Lights.Shines(lantern.Unique!.Value), Lights.NextAt));
        Assert.True(Lights.Light(lantern));
        Assert.False(Lights.Light(lantern));
        PassTo(23);
        Assert.Equal((7, true, 30.0), (Lights.Left(lantern), Lights.Shines(lantern.Unique.Value), Lights.NextAt));
        Assert.True(Lights.PutOut(lantern.Unique.Value));
        Assert.False(Lights.PutOut(lantern.Unique.Value));
        PassTo(50);
        Assert.Equal((7, null), (Lights.Left(lantern), Lights.NextAt));
        Assert.True(Lights.Light(lantern));
        Assert.Equal(57, Lights.NextAt);
    }

    [Fact]
    public void A_torch_is_gone_in_the_end_and_a_lantern_goes_dark_until_there_is_oil_in_it()
    {
        Lot torch = Has(Larder.Brand), lantern = Has(Larder.Lantern);
        Lights.Light(torch);
        Lights.Light(lantern);
        PassTo(12);
        Assert.Equal("stub 1, lantern", game.Larder.In(pack));
        Assert.Equal([(5, true, "brand"), (10, false, "lantern")], game.Larder.BurntDown.Select(one => (one.At, one.IsGone, one.Of.Kind.Value)));
        Assert.Equal([torch.Unique!.Value], game.Larder.Destroyed);
        Assert.Null(Lights.Read(torch.Unique.Value));
        Assert.Equal((0, false, true), (Lights.Left(lantern), Lights.Shines(lantern.Unique!.Value), Lights.IsLit(lantern.Unique.Value)));

        // It is still held up, and shines again at once.
        Assert.Equal((2ul, false), (Lights.Fits(lantern, Larder.Oil.Id), Lights.Pour(lantern, Larder.Oil.Id, 3)));
        Assert.True(Lights.Pour(lantern, Larder.Oil.Id));
        Assert.Equal((4, true, 16.0), (Lights.Left(lantern), Lights.Shines(lantern.Unique.Value), Lights.NextAt));
        // What was put away dry doesn't.
        PassTo(16);
        Lights.PutOut(lantern.Unique.Value);
        Assert.False(Lights.Light(lantern));
        Assert.True(Lights.Pour(lantern, Larder.Oil.Id));
        Assert.False(Lights.Shines(lantern.Unique.Value));
        Assert.Equal(("brand", 1ul, 1ul), game.Larder.Tally.All.Where(one => one.Item == Larder.Brand.Id).Select(one => (one.Item.Value, one.Came, one.Went)).Single());
    }

    [Fact]
    public void Oil_goes_to_the_lit_lantern_first_and_then_to_the_emptiest()
    {
        Lot full = Has(Larder.Lantern), emptier = Has(Larder.Lantern), lit = Has(Larder.Lantern);
        Lights.Light(emptier);
        PassTo(6);
        Lights.PutOut(emptier.Unique!.Value);
        Assert.Equal(emptier, Lights.ToFill(pack.Its!, Larder.Oil.Id));
        Lights.Light(lit);
        // It is nearly full, and what doesn't fit isn't spilt.
        PassTo(7);
        Assert.Equal(emptier, Lights.ToFill(pack.Its!, Larder.Oil.Id));
        PassTo(10);
        Assert.Equal(lit, Lights.ToFill(pack.Its!, Larder.Oil.Id));
        Assert.Null(Lights.ToFill(pack.Its!, Larder.Coin.Id));
        Assert.Equal(0ul, Lights.Fits(full, Larder.Oil.Id));
    }

    [Fact]
    public void Something_else_can_put_it_out_for_a_while_without_touching_its_oil()
    {
        Lot lantern = Has(Larder.Lantern);
        Lights.Light(lantern);
        PassTo(2);
        Lights.Darken(lantern, 5);
        // Twice at once isn't twice as long.
        Lights.Darken(lantern, 3);
        PassTo(4);
        Assert.Equal((8, false, true, 15.0), (Lights.Left(lantern), Lights.Shines(lantern.Unique!.Value), Lights.IsLit(lantern.Unique.Value), Lights.NextAt));
        PassTo(7);
        Assert.True(Lights.Shines(lantern.Unique.Value));
        PassTo(8);
        Assert.Equal(7, Lights.Left(lantern));

        // Whoever puts it out and lights it again doesn't get round it.
        Lights.Darken(lantern, 4);
        Lights.PutOut(lantern.Unique.Value);
        PassTo(9);
        Lights.Light(lantern);
        Assert.Equal((7, false, 19.0), (Lights.Left(lantern), Lights.Shines(lantern.Unique.Value), Lights.NextAt));
        PassTo(12);
        Assert.True(Lights.Shines(lantern.Unique.Value));
    }

    [Fact]
    public void What_leaves_the_pack_goes_out_and_what_is_set_down_burns_on_where_it_stands()
    {
        game.Larder.Stands.Add(Ground);
        game.Add(Ground, default, game.Larder.Bag());
        game.Add("chest", default, game.Larder.Chest());
        Lot torch = Has(Larder.Brand), lantern = Has(Larder.Lantern);
        Lights.Light(torch);
        Lights.Light(lantern);
        PassTo(1);
        Goes(lantern, "chest");
        Assert.Equal((false, 9), (Lights.IsLit(lantern.Unique!.Value), Lights.Left(lantern)));
        Goes(torch, Ground);
        Assert.True(Lights.Shines(torch.Unique!.Value));
        List<Shining> shine = [];
        Lights.Add(shine);
        Assert.Equal([(torch.Unique.Value, Ground)], shine.Select(one => (one.Item, one.In!.Thing!)));
        PassTo(5);
        Assert.Equal("stub 1", game.Larder.In(Ground));
    }

    /// <summary>Watched step by step, slept through at once, saved in the middle, and in a place that isn't here in between.</summary>
    [Theory]
    [InlineData("watched")]
    [InlineData("slept through")]
    [InlineData("saved")]
    [InlineData("far away")]
    public void It_comes_out_the_same(string how)
    {
        game.Larder.Stands.Add(Ground);
        game.Add(Ground, default, game.Larder.Post());
        Assert.True(game.Contents.TryGet(Ground, out HoldsThings? its));
        foreach (ItemDefinition item in new[] { Larder.Brand, Larder.Lantern, Larder.Lantern }) game.Larder.PutNew(its.Container, item);
        foreach (Lot lot in its.Lots) Lights.Light(lot);
        Lights.Darken(its.Lots[2], 3.7);
        PassTo(1.3);
        if (how == "watched") for (double at = 1.4; at < 12; at += .1) PassTo(at);
        else if (how == "saved")
            for (double at = 2; at < 12; at += 1.7)
            {
                PassTo(at);
                string written = game.Larder.Write(its.Container);
                game.Things.Leave(Ground);
                game.Add(Ground, default, game.Larder.Post());
                Assert.True(game.Contents.TryGet(Ground, out its));
                Assert.Equal(written, game.Larder.Write(its.Container));
            }
        else if (how == "far away")
        {
            game.Things.Leave(Ground);
            Assert.Null(Lights.NextAt);
            PassTo(12);
            game.Add(Ground, default, game.Larder.Post());
            // Nobody has looked into it, and it is known all the same that it burns.
            Assert.NotNull(Lights.NextAt);
        }
        PassTo(12);
        Assert.True(game.Contents.TryGet(Ground, out its));
        Assert.Equal("stub 1, lantern, lantern", game.Larder.In(Ground));
        Assert.Equal([0, 1.7], its.Lots.Where(lot => lot.Unique is not null).Select(lot => Math.Round(Lights.Left(lot), 9)));
        Assert.Equal((1ul, 1ul), game.Larder.Tally.All.Where(one => one.Item == Larder.Brand.Id).Select(one => (one.Came, one.Went)).Single());
    }

    [Fact]
    public void Nothing_new_is_made_while_they_burn()
    {
        for (int i = 0; i < 50; i++) Lights.Light(Has(Larder.Lantern, i));
        List<Shining> shine = new(100);
        Assert.Equal(0, Memory.Least(5, () =>
        {
            shine.Clear();
            Lights.Add(shine);
            _ = Lights.NextAt;
        }));
        Assert.True(shine.Count > 20);
    }

    private Lot Has(ItemDefinition item, int nth = -1)
    {
        pack.Carries = 1000;
        game.Larder.PutNew(pack, item);
        Lot[] all = [.. pack.Its!.Lots.Where(lot => lot.Item == item.Id)];
        return nth < 0 ? all[^1] : all[nth];
    }

    private void Goes(Lot lot, string to) => Assert.NotNull(game.Contents.Do(new Deal(new Goes(game.Player, to, new Portion(lot, 1))), out _));

    /// <summary>As the clock does it: one thing after the other, each at its moment.</summary>
    private void PassTo(double now)
    {
        while (Lights.NextAt is double at && at <= now)
        {
            if (at > game.Village.Roster.Now) game.Village.Roster.Step(at);
            Lights.SettleAt(at, game.Contents);
        }
        if (now > game.Village.Roster.Now) game.Village.Roster.Step(now);
    }
}
