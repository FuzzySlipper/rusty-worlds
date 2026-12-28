using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace RustyWorlds.Tests.Handling;

/// <summary>What people wear and hold: they have a body, two hands and two fingers for it, and a pack with four places.</summary>
public sealed class WearingTests
{
    private readonly Cottage game = new(counts: true);
    private readonly Body rules = new();
    private readonly Wearing wearing;
    private readonly Larder.Pack pack;

    public WearingTests()
    {
        wearing = new Wearing(game.Contents, rules) { Wear = game.Larder.Wear, Lights = game.Larder.Lights };
        rules.Larder = game.Larder;
        pack = game.Larder.PackFor(game.Player, carries: 40, places: 4, new PackLayout(4), apart: true);
    }

    internal sealed class Body : IWearRules
    {
        internal static readonly EquipmentSlotId Trunk = EquipmentSlotId.Parse("body"), Right = EquipmentSlotId.Parse("right-hand"), Left = EquipmentSlotId.Parse("left-hand"), Finger = EquipmentSlotId.Parse("finger-1"), Other = EquipmentSlotId.Parse("finger-2");
        private static readonly EquipmentSlotDefinition[] places = [Of(Trunk, "clothes"), Of(Right, "weapon"), Of(Left, "light"), Of(Finger, "ring"), Of(Other, "ring")];
        internal Larder? Larder { get; set; }
        internal string? TooSmall { get; set; }
        internal string? Stuck { get; set; }

        private static EquipmentSlotDefinition Of(EquipmentSlotId id, string takes) => new(id, [ItemClassificationId.Parse(takes)]);
        public IReadOnlyList<EquipmentSlotDefinition> PlacesOf(ActorId who) => places;
        public string? WhyNot(ActorId who, in Lot lot) => TooSmall == lot.Item.Value ? "It is much too small for you." : null;
        public string? WhyNotOff(ActorId who, in Lot lot) => Stuck == lot.Item.Value ? "It doesn't come off." : null;
        public ItemState Make(ItemDefinitionId item) => Larder!.New(Larder.Brand);
    }

    [Fact]
    public void A_thing_goes_in_its_place_and_what_was_there_into_the_pack()
    {
        Has(Larder.Coat, Larder.Cloak, Larder.Sword);
        Assert.Null(On("coat"));
        Assert.Null(On("sword"));
        Assert.Equal("body coat, right-hand sword", Wears());
        Assert.Null(On("cloak"));
        Assert.Equal("body cloak, right-hand sword", Wears());
        Assert.Equal("You are wearing it already.", On("cloak")!.Value.Said);

        Assert.Null(wearing.TakeOff(Lot("sword")));
        Assert.Equal("body cloak", Wears());
        Assert.Equal("You aren't wearing it.", wearing.TakeOff(Lot("sword"))!.Value.Said);
        // It was in the pack all the time.
        Assert.Equal("coat, cloak, sword", game.Larder.In(pack));
    }

    [Fact]
    public void What_is_worn_takes_no_place_and_without_room_for_the_other_nothing_changes()
    {
        Has(Larder.Coat, Larder.Pike, Larder.Sword, Larder.Lantern);
        Assert.Null(On("sword"));
        Assert.Null(On("lantern"));
        Assert.Equal(["coat", "pike", null, null, "sword", "lantern"], pack.Its!.Places.Select(place => place?.Item.Value));
        Has(Larder.Coat, Larder.Coat);
        // The pike takes both hands. One of the two that come off gets its place, and the other has none.
        string before = Everything();
        Assert.Equal((ContainerStop.Slots, game.Player), (On("pike")!.Value.Stop, On("pike")!.Value.At!.Value.Person));
        Assert.Equal(ContainerStop.Slots, wearing.TakeOff(Lot("sword"))!.Value.Stop);
        Assert.Equal(before, Everything());

        Assert.Null(On("coat"));
        Assert.Null(On("pike"));
        Assert.Equal("body coat, left-hand pike, right-hand pike", Wears());
        Assert.Equal(6, pack.Its.Lots.Count);
    }

    [Fact]
    public void The_game_says_who_wears_what_and_what_does_not_come_off()
    {
        Has(Larder.Coat, Larder.Cloak, Larder.Book);
        Assert.Equal("That can't be worn.", On("book")!.Value.Said);
        rules.TooSmall = "coat";
        Assert.Equal("It is much too small for you.", On("coat")!.Value.Said);
        rules.TooSmall = null;
        Assert.Null(On("coat"));
        rules.Stuck = "coat";
        Assert.Equal(("It doesn't come off.", "It doesn't come off."), (wearing.TakeOff(Lot("coat"))!.Value.Said, On("cloak")!.Value.Said));
        Assert.Equal("body coat", Wears());
    }

    [Fact]
    public void Nobody_wears_two_of_what_there_is_only_one_of()
    {
        Has(Larder.Ring, Larder.Ring);
        Lot[] rings = [.. pack.Its!.Lots];
        Assert.Null(wearing.PutOn(rings[0]));
        // It may go on the finger it is meant for, and the other comes off all the same.
        Assert.Null(wearing.PutOn(rings[1], Body.Other));
        Assert.Equal(["finger-2"], wearing.Of(pack.Its).Select(one => one.Place.Value));
        Assert.True(wearing.IsWorn(rings[1]));
        Assert.Null(wearing.PutOn(rings[0], Body.Other));
        Assert.Equal((true, false), (wearing.IsWorn(rings[0]), wearing.IsWorn(rings[1])));
    }

    [Fact]
    public void All_that_is_worn_makes_one_sum_with_its_parts()
    {
        Has(Larder.Coat, Larder.Pike, Larder.Cloak);
        Assert.Equal(0, wearing.Sum(pack.Its!, Protects).Total);
        On("coat");
        On("pike");
        WornSum sum = wearing.Sum(pack.Its!, Protects);
        // The pike is in two hands and still only one pike. The cloak is in the pack and does nothing.
        Assert.Equal((5.5m, "coat 3, pike 2.5"), (sum.Total, string.Join(", ", sum.Parts.Select(part => FormattableString.Invariant($"{part.Lot.Item.Value} {part.Amount}")))));
        Assert.Equal(sum.Total, wearing.Total(pack.Its!, Protects));
        Func<Lot, decimal> protects = Protects;
        HoldsThings its = pack.Its!;
        Assert.Equal((0, 0, 0), (Memory.Least(5, () => _ = its.Container), Memory.Least(5, () => _ = wearing.Of(its)), Memory.Least(5, () => _ = wearing.Total(its, protects))));

        static decimal Protects(Lot lot) => lot.Item.Value switch { "coat" => 3, "pike" => 2.5m, "cloak" => 1, _ => 0 };
    }

    [Fact]
    public void What_breaks_comes_off_once_even_into_a_full_pack_and_is_still_the_same_thing_after_loading_and_mending()
    {
        Has(Larder.Sword, Larder.Coat, Larder.Coat, Larder.Coat);
        On("sword");
        Has(Larder.Coat);
        Lot sword = Lot("sword");
        Assert.Equal((Wore.Worn, .1), (wearing.Use(sword, 9), Math.Round(game.Larder.Wear.Good(sword.Unique!.Value, sword.Item), 6)));
        Assert.Equal((Wore.Nothing, Wore.Broke, Wore.WasBroken), (wearing.Use(sword, 0), wearing.Use(sword, 5), wearing.Use(sword, 5)));
        Assert.Equal((false, 10ul), (wearing.IsWorn(sword), game.Larder.Wear.Used(sword.Unique.Value)));
        Assert.Equal("sword", pack.Its!.Places[^1]!.Value.Item.Value);
        Assert.Equal("It is broken.", On("sword")!.Value.Said);

        Larder.Pack again = Loaded();
        Lot same = game.Larder.Lot(again, "sword");
        Assert.True(game.Larder.Wear.IsBroken(same.Unique!.Value, same.Item));
        Assert.Equal((5, "It is broken."), (again.Its!.Lots.Count, wearing.PutOn(same)!.Value.Said));
        game.Larder.Wear.Mend(same.Unique.Value);
        Assert.Null(wearing.PutOn(same));
        Assert.True(wearing.IsWorn(same));
        Assert.Equal((1ul, 0ul), Counted("sword"));
    }

    [Fact]
    public void Pack_and_worn_things_are_saved_together()
    {
        Has(Larder.Coat, Larder.Coat, Larder.Pike);
        wearing.PutOn(pack.Its!.Lots[1]);
        On("pike");
        wearing.Use(pack.Its.Lots[1], 1);
        string before = Everything();
        Larder.Pack again = Loaded();
        Assert.Equal(before, game.Larder.Write(again));
        Assert.Equal((false, true, true), (wearing.IsWorn(again.Its!.Lots[0]), wearing.IsWorn(again.Its.Lots[1]), wearing.IsWorn(again.Its.Lots[2])));
        Assert.Equal((2ul, 0ul), Counted("coat"));
    }

    [Fact]
    public void Everybody_wears_in_the_same_way_and_it_can_be_taken_off_their_body()
    {
        ActorId guard = game.Put("keeper", default, "Mara");
        Larder.Pack hers = game.Larder.PackFor(guard, apart: true);
        game.Larder.PutNew(hers, Larder.Coat);
        Lot coat = game.Larder.Lot(hers, "coat");
        Assert.Null(wearing.PutOn(coat));
        Assert.Equal(3, wearing.Total(hers.Its!, _ => 3));

        Assert.NotNull(game.Contents.Do(new Deal(new Goes(guard, game.Player, new Portion(coat, 1))), out _));
        Assert.Empty(wearing.Of(hers.Its!));
        Assert.Equal("coat", game.Larder.In(pack));
        Assert.Equal(("", (1ul, 0ul)), (Wears(), Counted("coat")));
        // It is no longer hers in any way, and goes on like any other.
        Assert.Null(On("coat"));

        // In a game that doesn't say so it has to be taken off first.
        Larder.Pack chest = game.Larder.PackFor(guard = game.Put("keeper", default, "Ada"));
        game.Larder.Put(chest, Larder.Coat, 1);
        Assert.Null(wearing.PutOn(coat = game.Larder.Lot(chest, "coat")));
        Assert.Equal(ContainerStop.Equipped, game.Contents.WhyNot(new Deal(new Goes(guard, game.Player, new Portion(coat, 1))))!.Value.Stop);
    }

    [Fact]
    public void Selling_the_coat_off_ones_back_makes_no_room_and_a_refused_deal_leaves_it_on()
    {
        Has(Larder.Coat);
        On("coat");
        Deal deal = new(new Goes(game.Player, Party.Nobody, new Portion(Lot("coat"), 1)), new Goes(game.Player, Party.Nobody, Larder.Coin.Id, 1));
        Assert.NotNull(game.Contents.WhyNot(deal));
        Assert.Null(game.Contents.Do(deal, out _));
        Assert.Equal("body coat", Wears());
        Assert.NotNull(game.Contents.Do(new Deal(new Goes(game.Player, Party.Nobody, new Portion(Lot("coat"), 1))), out _));
        Assert.Equal(("", (1ul, 1ul)), (Wears(), Counted("coat")));
    }

    [Fact]
    public void What_is_worn_has_no_place_to_be_moved_to_and_sorting_leaves_it_where_it_is()
    {
        Has(Larder.Sword, Larder.Coat, Larder.Book);
        On("coat");
        Assert.Equal("You are wearing it.", game.Contents.Arrange(Lot("coat"), 1, 3));
        game.Contents.Sort(pack.Its!);
        Assert.Equal(["book", "sword", null, null, "coat"], pack.Its!.Places.Select(place => place?.Item.Value));
        Assert.Null(wearing.TakeOff(Lot("coat")));
        Assert.Equal(["book", "sword", "coat", null], pack.Its.Places.Select(place => place?.Item.Value));
    }

    [Fact]
    public void One_of_a_pile_is_lit_into_the_hand_even_when_the_pack_is_full()
    {
        Has(Larder.Coat, Larder.Coat, Larder.Coat);
        game.Larder.Put(pack, Larder.Torch, 3);
        Assert.Null(wearing.Light(Lot("torch")));
        Assert.Equal(("left-hand brand", "torch 2, coat, coat, coat, brand"), (Wears(), game.Larder.In(pack)));
        Assert.True(game.Larder.Lights.Shines(Lot("brand").Unique!.Value));
        Assert.Equal("It is lit already.", wearing.Light(Lot("brand"))!.Value.Said);
        Assert.Equal(((3ul, 1ul), (1ul, 0ul)), (Counted("torch"), Counted("brand")));

        // There is no room for the one in the hand, and the new one isn't there either.
        string before = Everything();
        Assert.Equal(ContainerStop.Slots, wearing.Light(Lot("torch"))!.Value.Stop);
        Assert.Equal(before, Everything());
    }

    [Fact]
    public void What_is_put_away_or_breaks_goes_out()
    {
        Has(Larder.Lantern, Larder.Lantern);
        Lot one = pack.Its!.Lots[0], other = pack.Its.Lots[1];
        Assert.Null(wearing.Light(one));
        Assert.Null(wearing.Light(other));
        Assert.Equal((false, true), (Lit(one), Lit(other)));
        Assert.Null(wearing.TakeOff(other));
        Assert.False(Lit(other));
        Assert.Null(wearing.Light(other));
        Assert.Equal(Wore.Broke, wearing.Use(other, 3));
        Assert.Equal((false, "It is broken."), (Lit(other), wearing.Light(other)!.Value.Said));

        bool Lit(Lot lot) => game.Larder.Lights.IsLit(lot.Unique!.Value);
    }

    /// <summary>A torch in the hand is gone once it has burnt down, whether what is worn has places of its own or lies in the pack's, and whether or not anybody is told.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void A_torch_that_has_burnt_down_is_gone_from_the_hand(bool apart, bool told)
    {
        Cottage game = new(counts: true, told: told);
        Lights lights = game.Larder.Lights;
        Wearing wearing = new(game.Contents, new Body { Larder = game.Larder }) { Lights = lights };
        Larder.Pack hers = game.Larder.PackFor(game.Player, carries: 40, places: 4, new PackLayout(4), apart: apart);
        game.Larder.PutNew(hers, Larder.Torch);
        Assert.Null(wearing.Light(game.Larder.Lot(hers, "torch")));
        Assert.Single(wearing.Of(hers.Its!));
        double ends = lights.NextAt!.Value;
        game.Village.Roster.Step(ends);
        lights.SettleAt(ends, game.Contents);
        Assert.Equal("stub 1", game.Larder.In(hers));
        Assert.Empty(wearing.Of(hers.Its!));
        Assert.Null(lights.NextAt);
        Assert.Single(game.Larder.Destroyed);
        Assert.Equal((1ul, 1ul), game.Larder.Tally.All.Where(one => one.Item == Larder.Brand.Id).Select(one => (one.Came, one.Went)).Single());
        Assert.Equal(told ? 1 : 0, game.Larder.BurntDown.Count(one => one.IsGone));
    }

    private void Has(params ItemDefinition[] items) { foreach (ItemDefinition item in items) game.Larder.PutNew(pack, item); }
    private Lot Lot(string item) => game.Larder.Lot(pack, item);
    private Refused? On(string item) => wearing.PutOn(Lot(item));
    private string Wears() => string.Join(", ", wearing.Of(pack.Its!).Select(one => $"{one.Place.Value} {one.Lot.Item.Value}"));
    private string Everything() => game.Larder.Write(pack);
    private (ulong, ulong) Counted(string item) => game.Larder.Tally.All.Where(one => one.Item.Value == item).Select(one => (one.Came, one.Went)).Single();

    /// <summary>The same pack out of a save, with somebody else in its place.</summary>
    private Larder.Pack Loaded()
    {
        string written = Everything();
        game.Larder.Containers.Retire(pack);
        return game.Larder.PackFor(game.Put("player", default), carries: 40, places: 4, new PackLayout(4), written, apart: true);
    }
}
