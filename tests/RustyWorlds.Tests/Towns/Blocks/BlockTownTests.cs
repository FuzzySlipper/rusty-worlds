using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Towns;
using RustyWorlds.Towns.Blocks;
using RustyWorlds.Walking;
using static RustyWorlds.Tests.Towns.Blocks.SmallBlocks;

namespace RustyWorlds.Tests.Towns.Blocks;

/// <summary>Towns made up from blocks: how a block lies, what the game says and what comes of it.</summary>
public sealed class BlockTownTests
{
    [Fact]
    public void Sides_points_and_ways_to_look_turn_together()
    {
        foreach (Turning turning in Turning.All)
            foreach (BlockSide side in Enum.GetValues<BlockSide>())
            {
                BlockSide now = turning.Of(side);
                Assert.Equal(MiddleOf(now), turning.Of(MiddleOf(side), Long));
                Vector3 looks = Facing.Forward(turning.Of((int)side * MathF.PI / 2)), out_ = Facing.Forward((int)now * MathF.PI / 2);
                Assert.True(Vector3.Distance(looks, out_) < 1e-5, $"{side} {turning}: {looks} and not {out_}");
            }
        Assert.Equal(8, Turning.All.Select(turning => (turning.Of(BlockSide.North), turning.Of(BlockSide.East))).Distinct().Count());
    }

    [Theory]
    [InlineData(0, false, "ab/cd")]
    [InlineData(1, false, "ca/db")]
    [InlineData(2, false, "dc/ba")]
    [InlineData(0, true, "cd/ab")]
    [InlineData(1, true, "ac/bd")]
    public void The_ground_turns_with_its_block(int quarters, bool mirrored, string rows)
    {
        TurnedBlock green = Set["green", new(quarters, mirrored)];
        Assert.Equal(rows, $"{green.GroundAt(new(4, 4))}{green.GroundAt(new(12, 4))}/{green.GroundAt(new(4, 12))}{green.GroundAt(new(12, 12))}");
        Assert.Null(green.GroundAt(new(17, 4)));
        Assert.Null(Set["lane"].GroundAt(new(4, 4)));
    }

    [Fact]
    public void What_a_game_draws_with_a_block_turns_with_its_spots()
    {
        // The well is the spot of the square, so whatever stands there has to come out in the same place, whichever way that lies.
        foreach (Turning turning in Turning.All)
        {
            TownWish wish = new($"well {turning}", Set, [new(new(0, 0), 3)]) { Fixed = new Dictionary<Cell, TurnedBlock> { [new(0, 0)] = Set["square", turning] }, Middle = new(40, 10, -7), Yaw = .7f };
            BlockTown town = Made(wish);
            TownSpot well = Assert.Single(town.Spots(Building.OpenAir));
            (Vector3 at, float yaw) = town.Stands(new(0, 0), new(5, 0, 5), 2);
            Assert.Equal((Round(well.At.Feet), Round(Facing.Forward(well.At.Yaw))), (Round(at), Round(Facing.Forward(yaw))));
            Assert.Equal(at.Y + 1.5f, town.Stands(new(0, 0), new(5, 1.5f, 5)).At.Y);
            // So does the bench at it, and whoever sits there.
            (Vector3 bench, float looks) = town.Stands(new(0, 0), new(4.4f, .5f, 5), 1);
            Rest rest = well.Rest!.Value;
            Assert.Equal((Posture.Sits, Round(bench), Round(Facing.Forward(looks))), (rest.How, Round(rest.At), Round(Facing.Forward(rest.Yaw))));
        }
    }

    [Fact]
    public void Where_one_rests_in_a_house_or_at_a_gate_lies_as_that_does()
    {
        BlockTown town = Made(Wish("beds", 3, 3, new HowMany("inn", 1, 1)) with { Yaw = .7f, Middle = new(40, 10, -7), Wall = Wall });
        StandingHouse inn = town.Houses.Single(house => house.House.Kind == "inn");
        TownSpot bed = town.Spots(inn.Number).Single(spot => spot.For == Bed);
        Rest lies = bed.Rest!.Value;
        Assert.Equal((Posture.Lies, Round(inn.At(new(-3, .5f, -1))), Round(Facing.Forward(inn.Yaw + .5f))), (lies.How, Round(lies.At), Round(Facing.Forward(lies.Yaw))));
        Assert.Null(town.Spots(inn.Number).Single(spot => spot.For == Counter).Rest);
        TownSpot[] watches = [.. town.Spots(Building.OpenAir).Where(spot => spot.For == Watch)];
        Assert.NotEmpty(watches);
        foreach (TownSpot watch in watches)
        {
            // A metre further in than who stands there, half a metre up, and turned as far from them as at any other gate.
            Rest sits = watch.Rest!.Value;
            Vector3 off = sits.At - watch.At.Feet;
            Assert.Equal((Round(new Vector3(0, .5f, 0) - Facing.Forward(watch.At.Yaw)), Round(Facing.Forward(watch.At.Yaw + .3f))), (Round(off), Round(Facing.Forward(sits.Yaw))));
        }
    }

    [Fact]
    public void A_block_that_can_t_be_laid_says_what_is_wrong()
    {
        Block lane = All[0];
        Assert.Contains("two of that name", Wrong(lane, lane));
        Assert.Contains("no street ends in the middle", Wrong(lane with { Streets = [] }));
        Assert.Contains("which is no street", Wrong(lane with { South = "open" }));
        Assert.Contains("nobody gets to its street 'yard'", Wrong(lane with { Streets = [.. lane.Streets, new("yard", [new(1, 1), new(2, 2)], 1)] }));
        Assert.Contains("lie on each other", Wrong(lane with { Plots = [lane.Plots[0], lane.Plots[0] with { Name = "too", At = new(4, 9) }] }));
        Assert.Contains("leaves the block", Wrong(lane with { Plots = [lane.Plots[0] with { At = new(1, 8) }] }));
        Assert.Contains("two of its plots", Wrong(lane with { Plots = [lane.Plots[0], lane.Plots[1] with { Name = "west" }] }));
        Assert.Contains("needs as many letters", Wrong(lane with { Ground = ["ab", "c"] }));
        Assert.Contains("no way in which it may lie", Wrong(lane with { Turnings = [] }));
        // Over the water a mill may stand out of its block.
        _ = new BlockSet(Long, ["street"], [lane with { Plots = [lane.Plots[0] with { At = new(1, 8), Beyond = 3 }] }]);

        static string Wrong(params Block[] blocks) => Assert.Throws<ArgumentException>(() => new BlockSet(Long, ["street"], blocks)).Message;
    }

    [Fact]
    public void The_same_wish_is_the_same_town_and_another_name_is_another()
    {
        TownWish wish = Wish("here", 4, 4, new HowMany("inn", 1, 1));
        string first = Lies(Made(wish));
        Assert.Equal(first, Lies(Made(wish with { Blocks = new BlockSet(Long, ["street"], All.Reverse()) })));
        Assert.True(Enumerable.Range(0, 10).Select(i => Lies(Made(wish with { Name = $"there {i}" }))).Distinct().Count() > 7);
    }

    [Fact]
    public void What_is_laid_by_hand_stays_and_the_rest_goes_round_it()
    {
        TownWish wish = Wish("half", 4, 3, new HowMany("market", 1, 1), new Where("no market at the edge", "market", (town, cell, _) => cell.Column is 1 or 2));
        Dictionary<Cell, TurnedBlock> own = new() { [new(0, 1)] = Set["square"], [new(3, 2)] = Set["green"] };
        BlockTown town = Made(wish with { Fixed = own });
        Assert.Equal((Set["square"], Set["green"], 1), (town[new(0, 1)], town[new(3, 2)], wish.Cells.Count(one => town[one.Cell].Count("market") > 0)));
        // All of it by hand, and nothing is left to choose but the houses.
        Dictionary<Cell, TurnedBlock> whole = wish.Cells.ToDictionary(one => one.Cell, one => town[one.Cell]);
        Assert.Equal(Lies(town), Lies(Made(wish with { Fixed = whole })));
        // By hand it can be wrong too, and then it says so.
        whole[new(1, 1)] = Set["green"];
        Assert.False(TownMaker.TryMake(wish with { Fixed = whole }, out _, out WhyNoTown? why));
        Assert.NotNull(why.Stuck);
    }

    [Fact]
    public void No_more_is_given_up_than_has_to_be()
    {
        HowMany greens = new("green", 5), inns = new("inn", 2), shops = new("shop", 1);
        TownWish wish = Wish("poor", 3, 2, new HowMany("home", 1)) with { Rather = [new(shops), new(inns, new HowMany("inn", 0, 0)), new(greens)] };
        // Six blocks, and one of them has to be the way in. So five greens leave room for nothing else, and the greens matter most.
        BlockTown town = Made(wish);
        Assert.Contains(inns, town.GivenUp);
        Assert.DoesNotContain(greens, town.GivenUp);
        Assert.Equal((5, 0), (Count(town, "green"), Count(town, "inn")));
        Assert.Empty(Made(wish with { Cells = [.. Cells(5, 3)] }).GivenUp);
    }

    [Fact]
    public void Two_of_the_same_house_don_t_stand_next_to_each_other_if_there_is_another()
    {
        for (int i = 0; i < 40; i++)
        {
            BlockTown town = Made(Wish($"rows {i}", 4, 4) with { Apart = 9 });
            foreach (StandingHouse one in town.Houses)
            {
                string[] near = [.. town.Houses.Where(other => other.Number < one.Number && Vector3.Distance(other.Foot, one.Foot) < 9).Select(other => other.House.Name)];
                if (near.Contains(one.House.Name)) Assert.All(Houses(one.Plot).Where(house => house.Doors[0].Step.X == 0), house => Assert.True(near.Contains(house.Name) || house.Name == one.House.Name, $"{town.Name}: {one.House.Name} {one.Number}, and '{house.Name}' was free"));
            }
        }
    }

    /// <summary>A house isn't mirrored with its block, so a door beside its middle can come to look at the house next door.</summary>
    [Fact]
    public void A_house_whose_door_opens_onto_another_plot_isn_t_built_there()
    {
        Plot house = new("house", new(5, 8), 0, new(8, 4)), shed = new("shed", new(2.5f, 4), 0, new(3, 3));
        Block block = new("yard", "street", "open", "open", "open") { Plots = [house, shed], Streets = [new("street", [new(8, 0), new(8, 5)], 4)], Turnings = [default] };
        HousePlan left = new("left", "home", new(8, 4), 3) { Doors = [new("door", new(-2.5f, 0, 2.7f))] }, right = left with { Name = "right", Doors = [new("door", new(2.5f, 0, 2.7f))] };
        TownWish wish = new("yard", new BlockSet(Long, ["street"], [block]), [new(new(0, 0))]) { Arrivals = [BlockSide.North] };
        for (int i = 0; i < 10; i++) Assert.Equal("right", Made(wish with { Name = $"yard {i}", Houses = at => at.Plot.Name == "house" ? [left, right] : [] }).House(1)!.House.Name);
        Assert.Contains("opens onto another plot", Assert.Throws<InvalidOperationException>(() => Made(wish with { Houses = at => at.Plot.Name == "house" ? [left] : [] })).Message);
        Assert.Contains("larger than the plot", Assert.Throws<InvalidOperationException>(() => Made(wish with { Houses = _ => [right] })).Message);
    }

    [Fact]
    public void A_street_climbs_to_a_higher_block_and_a_ledge_holds_the_ground_beside_it()
    {
        TownWish wish = new("hill", Set, [new(new(0, 0), 11), new(new(0, 1), 10)]) { Fixed = new Dictionary<Cell, TurnedBlock> { [new(0, 0)] = Set["end", new(2)], [new(0, 1)] = Set["lane"] }, Middle = new(0, 5, 0) };
        BlockTown town = Made(wish);
        StreetSteps steps = Assert.Single(town.Steps);
        Assert.Equal((new Vector3(0, 15, 2), 4f, 2f, 1f), (Round(steps.Foot), steps.Width, steps.Run, steps.Rise));
        Assert.True(Vector3.Distance(Facing.Forward(steps.Yaw), new(0, 0, -1)) < 1e-5);
        Street low = town.Plan.Streets.Single(street => street.Name == "street 1 0,1"), high = town.Plan.Streets.Single(street => street.Name == "street 1 0,0");
        Assert.Equal([new(0, 16, 0), new(0, 15, 2), new(0, 15, 16)], low.Line.Select(Round));
        Assert.Equal(new(0, 16, 0), Round(high.Line[0]));
        // The ledge leaves the street open.
        Assert.Equal([(-8f, -2f), (2f, 8f)], town.Plan.Walls.Select(wall => (wall.Line.Min(point => Round(point).X), wall.Line.Max(point => Round(point).X))).Order());
        Assert.All(town.Plan.Walls, wall => Assert.Equal((15f, 1f), (wall.Line[0].Y, wall.Height)));
        Assert.Empty(TownFaults.Of(Ask(town)));

        // Where it would be too steep no street goes.
        Assert.False(TownMaker.TryMake(wish with { Climbs = .5f }, out _, out WhyNoTown? why));
        Assert.Contains("laid by hand", why.Says);
        BlockSet rocks = new(Long, ["street"], [.. All, new("rock", "open", "open", "open", "open")]);
        for (int i = 0; i < 10; i++)
        {
            BlockTown cliff = Made(Wish($"cliff {i}", 3, 4) with { Blocks = rocks, Cells = [.. Cells(3, 4).Select(one => one with { Height = one.Cell.Column == 2 ? 9 : 0 })] });
            Assert.All(Enumerable.Range(0, 4), row => Assert.Equal("open", cliff[new(1, row)][BlockSide.East]));
        }
    }

    /// <summary>On level ground a side street meets the main street two metres from the edge. Where the next block lies higher that is on the stairs, and it would lead nowhere.</summary>
    [Fact]
    public void No_street_goes_up_where_another_one_meets_it()
    {
        Block early = new("early", "street", "street", "street", "open") { Streets = [new("main", [new(8, 0), new(8, 16)], 2), new("side", [new(16, 8), new(14, 2), new(8, 2)], 2)] };
        Block alley = new("alley", "street", "open", "street", "open") { Streets = [early.Streets[0], new("side", [new(14, 2), new(8, 2)], 2)] };
        BlockSet blocks = new(Long, ["street"], [.. All, early, alley]);
        TownWish wish = new("stairs", blocks, [new(new(0, 0), 3), new(new(0, 1), 0)]) { Arrivals = [BlockSide.South] };
        foreach ((string low, string says) in ((string, string)[])[("early", "a street that can't be reached from where one arrives"), ("alley", "goes up where another one meets it")])
        {
            TownWish own = wish with { Fixed = new Dictionary<Cell, TurnedBlock> { [new(0, 0)] = blocks["lane"], [new(0, 1)] = blocks[low] } };
            // Two metres up it only meets the stairs halfway, and nobody could step over there either.
            foreach (float height in (float[])[3, 2])
            {
                Assert.False(TownMaker.TryMake(own with { Cells = [new(new(0, 0), height), new(new(0, 1), 0)] }, out _, out WhyNoTown? why));
                Assert.Contains(says, why.Says);
            }
            // It may lie there if it is level, if the other end climbs, or if there is room for the steps before the side street.
            Assert.Empty(ThousandTownsTests.CutOff(Made(own with { Cells = [new(new(0, 0)), new(new(0, 1))] })));
            Assert.Empty(ThousandTownsTests.CutOff(Made(own with { Cells = [new(new(0, 0)), new(new(0, 1), 3)] })));
            Assert.Empty(ThousandTownsTests.CutOff(Made(own with { Slope = .6f })));
            Assert.Empty(ThousandTownsTests.CutOff(Made(own with { Cells = [new(new(0, 0), 1), new(new(0, 1), 0)] })));
        }
        // Left to choose it lays them, and only where they are good.
        int laid = 0;
        for (int i = 0; i < 60; i++)
        {
            BlockTown town = Made(wish with { Name = $"stairs {i}", Cells = [.. Cells(3, 3).Select(one => one with { Height = one.Cell.Row % 2 * 3 })] });
            laid += town.Shape.Cells.Count(one => town[one.Cell].Block == early || town[one.Cell].Block == alley);
            Assert.Empty(ThousandTownsTests.CutOff(town));
        }
        Assert.True(laid > 40, $"{laid}");
        // Up at both ends there has to be room for both.
        TownWish valley = new("valley", blocks, [new(new(0, 0), 5), new(new(0, 1), 0), new(new(0, 2), 5)]) { Climbs = 5, Fixed = new Dictionary<Cell, TurnedBlock> { [new(0, 1)] = blocks["lane"] } };
        Assert.False(TownMaker.TryMake(valley, out _, out WhyNoTown? narrow));
        Assert.Contains("no room to get up", narrow.Says);
        Assert.Empty(ThousandTownsTests.CutOff(Made(valley with { Slope = 1.6f })));
    }

    [Fact]
    public void The_wall_goes_round_and_has_a_gate_for_each_street()
    {
        // A yard in the middle that no block fills, a step in the ground, and a house by the road.
        CellGround[] cells = [.. Cells(3, 3).Where(one => one.Cell != new Cell(1, 1)).Select(one => one with { Height = one.Cell.Row == 0 ? 1 : 0 }), new(new(1, 3), 0, true)];
        BlockTown town = Made(new TownWish("ring", Set, cells) { Wall = Wall, Houses = Houses, Fixed = new Dictionary<Cell, TurnedBlock> { [new(1, 3)] = Set["end"] }, Rules = [new WaysOut(2, 3)], Yaw = .7f, Middle = new(30, 2, 40) });
        TownWall[] walls = [.. town.Plan.Walls.Where(wall => wall.Name.StartsWith("wall", StringComparison.Ordinal))];
        Assert.Equal(["wall", "wall 2"], walls.Select(wall => wall.Name));
        Assert.All(walls, wall => Assert.Equal(wall.Line[0], wall.Line[^1]));
        // Round three blocks and the strip on either side, up and down again on the way, and round the yard within.
        Assert.Equal((4 * (3 * Long + 6), 4 * (Long - 6)), (MathF.Round(Length(walls[0])), MathF.Round(Length(walls[1]))));
        Assert.Equal([2f, 3f], walls[0].Line.Select(point => point.Y).Distinct().Order());

        WayIn[] gates = [.. town.Plan.WaysIn.Where(way => way.Width == 3)];
        int leaves = cells.Where(one => !one.Outside).Sum(one => Enum.GetValues<BlockSide>().Count(side => town[one.Cell][side] == "street" && (town.Shape[one.Cell.Beside(side)] is not CellGround next || next.Outside)));
        Assert.Equal(leaves, gates.Length);
        Assert.All(gates, gate => Assert.Contains(walls, wall => wall.Line.Zip(wall.Line.Skip(1)).Any(part =>
            MathF.Abs(Vector3.Distance(part.First, gate.At.Feet) + Vector3.Distance(gate.At.Feet, part.Second) - Vector3.Distance(part.First, part.Second)) < .01f)));
        Assert.Equal(gates.Length, town.Spots(Building.OpenAir).Count(spot => spot.For == Watch));
        Assert.Contains("south 1,2", gates.Select(gate => gate.Name));
        Assert.Empty(TownFaults.Of(Ask(town)));

        // Every point is found again, also past the strip and after the town has been turned.
        Assert.All(cells, one => Assert.Equal(one.Cell, town.CellAt(town.MiddleOf(one.Cell))));
        Assert.Equal(Long + 6, Vector3.Distance(town.MiddleOf(new(1, 3)), town.MiddleOf(new(1, 2))), .001f);
        Assert.Null(town.CellAt(new(300, 0, 0)));

        static float Length(TownWall wall) => wall.Line.Zip(wall.Line.Skip(1)).Sum(part => Vector2.Distance(new(part.First.X, part.First.Z), new(part.Second.X, part.Second.Z)));
    }

    [Fact]
    public void An_empty_plot_becomes_a_house_and_everybody_else_keeps_theirs()
    {
        Block lane = All[0], lot = lane with { Name = "lane with a lot", Plots = [lane.Plots[0], lane.Plots[1] with { Words = ["lot"] }], OnlyToSwap = true };
        BlockSet blocks = new(Long, ["street"], [.. All, lot]);
        TownWish wish = Wish("growing", 2, 3) with { Blocks = blocks, Houses = at => at.Plot.Words.Contains("lot") ? [] : Houses(at), Fixed = new Dictionary<Cell, TurnedBlock> { [new(0, 1)] = blocks["lane"] } };
        BlockTowns source = new(_ => wish);
        Town town = new RustyWorlds.Towns.Towns(source, new Nothing())["growing"];
        BlockTown first = source["growing"];
        int gone = first.Houses.Single(house => house.Plot.Cell == new Cell(0, 1) && house.Plot.Plot.Name == "east").Number;
        int[] homes = [.. first.Houses.Where(house => house.House.Kind == "home").Select(house => house.Number)];
        ActorId[] people = [.. homes.Select((_, i) => new ActorId((ulong)i + 1))];
        Assert.True(town.Share(8, people.Select((who, i) => new Seeker(who, [new(Bed, homes[i]), new(Bed)]))));

        BlockSwap swap = new(new(0, 1), "lane with a lot");
        MadeAnew said = source.Swap("growing", swap);
        Assert.Equal([gone], said.Buildings!);
        town.Say(said);
        Assert.DoesNotContain(gone, town.Buildings.Select(one => one.Number));
        Assert.Equal(homes.Where(home => home != gone), people.Where((_, i) => homes[i] != gone).Select(who => town.Of(who)!.Value.Building));
        // Saved and loaded it is the same town, and swapped back it is the one that it was.
        Assert.Equal(source["growing"].Houses, new BlockTowns(_ => wish, _ => [swap])["growing"].Houses, (one, other) => (one.Number, one.House.Name, one.Foot) == (other.Number, other.House.Name, other.Foot));
        town.Say(source.Swap("growing", new BlockSwap(new(0, 1), "lane")));
        Assert.Same(first, source["growing"]);
        Assert.Contains(gone, town.Buildings.Select(one => one.Number));
    }

    [Fact]
    public void Only_a_block_with_the_same_sides_streets_ground_and_plots_is_swapped_in()
    {
        Block lane = All[0];
        BlockSet blocks = new(Long, ["street"], [.. All, lane with { Name = "wide", Streets = [lane.Streets[0] with { Width = 5 }] }, lane with { Name = "paved", Ground = ["p"] }]);
        BlockTown town = Made(Wish("still", 1, 2) with { Blocks = blocks, Fixed = new Dictionary<Cell, TurnedBlock> { [new(0, 0)] = blocks["lane"], [new(0, 1)] = blocks["lane"] } });
        Assert.Null(town.Refuses(new(new(0, 0), "shop lane")));
        Assert.Contains("other sides", town.Refuses(new(new(0, 0), "tee")));
        Assert.Contains("other plots", town.Refuses(new(new(0, 0), "lane", new(2))));
        Assert.Contains("other streets", town.Refuses(new(new(0, 0), "wide")));
        Assert.Contains("other ground", town.Refuses(new(new(0, 0), "paved")));
        Assert.Contains("no block 'gone'", town.Refuses(new(new(0, 0), "gone")));
        Assert.Contains("no cell", town.Refuses(new(new(4, 0), "lane")));
        // Two may be drawn in squares of another size, and then every place counts where one of them changes.
        Block halves = lane with { Name = "halves", Ground = ["ab", "ab"] };
        BlockSet drawn = new(Long, ["street"], [halves, halves with { Name = "thirds", Ground = ["abb", "abb", "abb"] }, halves with { Name = "quarters", Ground = ["aabb", "aabb", "aabb", "aabb"] }]);
        BlockTown ground = Made(new TownWish("ground", drawn, [.. Cells(1, 1)]) { Fixed = new Dictionary<Cell, TurnedBlock> { [new(0, 0)] = drawn["halves"] } });
        Assert.Contains("other ground", ground.Refuses(new(new(0, 0), "thirds")));
        Assert.Null(ground.Refuses(new(new(0, 0), "quarters")));
        BlockTown thirds = Made(new TownWish("thirds", drawn, [.. Cells(1, 1)]) { Fixed = new Dictionary<Cell, TurnedBlock> { [new(0, 0)] = drawn["thirds"] } });
        Assert.Contains("other ground", thirds.Refuses(new(new(0, 0), "halves")));
        // A save can be older than the blocks. What is no good any more is left out.
        Assert.Equal([new BlockSwap(new(0, 0), "shop lane")], town.With([new(new(0, 1), "gone"), new(new(0, 0), "shop lane")]).Swaps);
        Assert.Throws<ArgumentException>(() => town.Since(Made(Wish("other", 1, 2))));
    }

    [Fact]
    public void Without_a_town_it_names_the_rule_to_blame()
    {
        HowMany inns = new("inn", 2);
        Where back = new("the inn at the back", "inn", (town, cell, _) => town.Behind(cell) == 2);
        TownWish wish = Wish("none", 1, 3, new HowMany("home", 1), inns, back);
        Assert.False(TownMaker.TryMake(wish, out _, out WhyNoTown? why));
        Assert.Equal((false, 2), (why.GaveUp, why.Without.Count));
        Assert.Equal([inns, back], why.Without);
        Assert.Contains("without 'at least 2 'inn''", why.Says);

        // Every cell has a block, and only then is it looked at whether the streets lead anywhere or a rule holds.
        TownWish across = new("across", Set, [.. Cells(1, 1)]) { LooksAhead = false, Arrivals = [BlockSide.South], Fixed = new Dictionary<Cell, TurnedBlock> { [new(0, 0)] = Set["lane", new(1)] } };
        Assert.False(TownMaker.TryMake(across, out _, out why));
        Assert.Equal((null, 0, 1), (why.Stuck, why.Without.Count, why.Closest.Count));
        Assert.EndsWith("Every cell got a block, but that would leave a street that can't be reached from where one arrives.", why.Says);
        Assert.False(TownMaker.TryMake(across with { Arrivals = [BlockSide.East], Rules = [inns] }, out _, out why));
        Assert.EndsWith("Every cell got a block, but that would break 'at least 2 'inn''.", why.Says);

        // One that isn't found in time isn't proof that there is none.
        Assert.False(TownMaker.TryMake(Wish("large", 5, 5, new HowMany("market", 1), new HowMany("shop", 3)) with { Tries = 3 }, out _, out why));
        Assert.True(why.GaveUp && why.Closest.Count > 0 && why.Stuck is not null);
        Assert.Contains("within 3 tries", why.Says);
    }

    [Fact]
    public void A_wish_that_makes_no_sense_is_refused()
    {
        TownWish wish = Wish("odd", 3, 3);
        Assert.Contains("no cells", Wrong(wish with { Cells = [] }));
        Assert.Contains("twice", Wrong(wish with { Cells = [.. wish.Cells, wish.Cells[0]] }));
        Assert.Contains("from which one arrives", Wrong(wish with { Arrivals = [] }));
        Assert.Contains("where it has no cell", Wrong(wish with { Fixed = new Dictionary<Cell, TurnedBlock> { [new(9, 9)] = Set["lane"] } }));
        Assert.Contains("isn't one of its blocks", Wrong(wish with { Fixed = new Dictionary<Cell, TurnedBlock> { [new(0, 0)] = new BlockSet(Long, ["street"], All)["lane"] } }));
        Assert.Contains("lies between those within", Wrong(wish with { Wall = Wall, Cells = [.. wish.Cells.Select(one => one with { Outside = one.Cell == new Cell(0, 1) })] }));
        Assert.Contains("its wall", Wrong(wish with { Wall = Wall with { Thick = 7 } }));

        static string Wrong(TownWish wish) => Assert.Throws<ArgumentException>(() => TownMaker.TryMake(wish, out _, out _)).Message;
    }

    private static Vector2 MiddleOf(BlockSide side) => side switch { BlockSide.North => new(8, 0), BlockSide.East => new(16, 8), BlockSide.South => new(8, 16), _ => new(0, 8) };
    private static int Count(BlockTown town, string word) => town.Shape.Cells.Sum(one => town[one.Cell].Count(word));
    private static string Lies(BlockTown town) => string.Join(' ', town.Shape.Cells.Select(one => $"{town[one.Cell]}")) + string.Join(' ', town.Houses.Select(house => house.House.Name));
    private static Vector3 Round(Vector3 at) => new(MathF.Round(at.X, 3), MathF.Round(at.Y, 3), MathF.Round(at.Z, 3));
}
