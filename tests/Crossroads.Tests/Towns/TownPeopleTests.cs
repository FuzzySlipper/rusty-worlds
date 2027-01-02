using System.Numerics;
using Crossroads.Towns;
using RustyWorlds.Actors;
using RustyWorlds.Towns;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Towns;

/// <summary>Twelve people live their day in whichever town they are given, and find a place when something in it isn't as it was.</summary>
public sealed class TownPeopleTests
{
    private static readonly double[] hours = [9, 12.2, 14, 18, 23, 7];

    [Fact]
    public void Nothing_is_wrong_with_the_old_village_and_everybody_has_a_place_of_their_own_at_every_hour() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        Everybody(game, hours);
        foreach (Building building in game.Town.Buildings) Assert.All(game.Town.LookUpClose(building.Number)!, spot => Assert.NotNull(spot.At));
        Assert.Equal([], TownFaults.Of(game.Town).Select(fault => fault.Says));
    });

    /// <summary>The same people with the same code, in a town that is laid out quite differently and has beds for four of them.</summary>
    [Fact]
    public void They_live_in_a_lonely_farm_as_well() => TownPlay.Play(Farm.Lay(new(8, 0, -5), 1.1f), game =>
    {
        Everybody(game, hours);
        Assert.Equal([], TownFaults.Of(game.Town).Select(fault => fault.Says));
        game.Life.PassTo(23);
        Assert.Equal(4, game.Life.People.Count(who => game.Town.Of(who)!.Value.For == Good.Bed));
        // They move on, and nothing of the farm is left.
        game.Life.MoveInto(OldVillage.Lay(default));
        game.Life.BeNear(true, deferred: false);
        game.Step(1);
        Everybody(game, 23);
        Assert.Equal(12, game.Life.People.Count(who => game.Town.Of(who)!.Value.For == Good.Bed));
    });

    private static void Everybody(TownPlay game, params double[] hours)
    {
        foreach (double hour in hours)
        {
            game.Life.PassTo(hour);
            game.Step(1);
            Assert.Equal([], game.NotThere());
            Assert.Equal(12, game.Life.People.Select(who => game.Town.Of(who)).Distinct().Count());
        }
    }

    [Fact]
    public void At_noon_they_walk_to_where_they_rest_and_after_that_back_to_work() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        foreach (double hour in (double[])[12, 13])
        {
            game.Life.PassTo(hour - .01);
            game.Step(1);
            Spot[] before = [.. game.Life.People.Select(who => game.Town.SpotOf(who)!.Value)];
            // Nobody jumps: they go on foot, a step at a time.
            Dictionary<ActorId, Vector3> stood = game.Life.People.ToDictionary(who => who, who => game.Of(who).Feet);
            for (int i = 0; i < 80 / TownPlay.Seconds; i++)
            {
                game.Step();
                foreach (ActorId who in game.Life.People)
                {
                    Vector3 feet = game.Of(who).Feet;
                    Assert.InRange(Vector3.Distance(feet, stood[who]), 0, .25f);
                    stood[who] = feet;
                }
            }
            Assert.Equal([], game.NotThere());
            Assert.NotEqual(before, game.Life.People.Select(who => game.Town.SpotOf(who)!.Value));
        }
    });

    [Fact]
    public void Whose_house_burns_at_night_goes_to_a_bed_at_the_inn_and_sleeps_at_home_again_once_it_stands() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        game.Life.PassTo(23);
        game.Step(1);
        ActorId[] family = [.. game.Life.People.Where(who => game.Town.Of(who)!.Value.Building == 5)];
        Assert.Equal(2, family.Length);
        game.Life.Burn(5, true);
        Assert.All(family, who => Assert.Equal((1, Good.GuestBed), game.Town.Of(who) is Seat seat ? (seat.Building, seat.For) : default));
        game.Step(75);
        Assert.Equal([], game.NotThere());
        Assert.All(family, who => Assert.Contains("no home any more", game.Life.Answer(who)));
        // By day they work and rest like the others.
        Everybody(game, 9, 12.2, 18);
        game.Life.Burn(5, false);
        Everybody(game, 23);
        Assert.All(family, who => Assert.Equal((5, Good.Bed), game.Town.Of(who) is Seat seat ? (seat.Building, seat.For) : default));
    });

    [Fact]
    public void Shut_gates_keep_everybody_out_until_there_is_a_gap_in_the_wall() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        Assert.True(IsOpen());
        game.Life.Shut(true);
        game.Step();
        Assert.False(IsOpen());
        Assert.Equal([], TownFaults.Of(game.Town).Select(fault => fault.Says));
        Everybody(game, 12.2);
        Assert.True(game.Life.Open(new(-40, 0, -10)));
        game.Step();
        Assert.True(IsOpen());
        Assert.True(game.Life.Open(null));
        game.Step();
        Assert.False(IsOpen());
        game.Life.Shut(false);
        game.Step();
        Assert.True(IsOpen());

        bool IsOpen() => game.Life.Grid!.Joined(new(2.1f, 0, 44.1f), new(.1f, 0, 20.1f), 1 << 18);
    });

    /// <summary>A house stands again, a gate shuts and a wall is mended round somebody who is on their way.</summary>
    [Fact]
    public void Whoever_stands_where_something_comes_up_gets_out_of_it_and_goes_on() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        foreach (Vector3 at in InHouse(game.Life.Laid!.House(5)))
        {
            game.Life.Burn(5, true);
            Within(at, () => game.Life.Burn(5, false));
        }
        Within(game.Life.Laid.WaysIn[0].At.Feet, () => game.Life.Shut(true));
        game.Life.Shut(false);
        Assert.True(game.Life.Open(new(-40, 0, -10)));
        Within(game.Town.Plan!.WaysIn.Single(way => way.Name == LaidTown.Gap).At.Feet, () => game.Life.Open(null));

        void Within(Vector3 at, Action comesUp)
        {
            game.Step(1);
            ActorId who = game.Life.People[0];
            game.Life.Roster.Walk(who, at, 0);
            Assert.True(HasRoom());
            comesUp();
            Assert.False(HasRoom());
            game.Step();
            Assert.True(HasRoom());
            Assert.InRange(Vector3.Distance(at, game.Of(who).Feet), 0, 2);
            game.Step(80);
            Assert.Equal([], game.NotThere());

            bool HasRoom() => game.Ground.Fits(new(.3f, 1.75f), game.Of(who).Feet + new Vector3(0, .02f, 0));
        }
    });

    /// <summary>Where a house that stands again would be round somebody: on what is left of its back wall, and where a piece of its furniture was.</summary>
    internal static Vector3[] InHouse(LaidHouse house)
    {
        HouseKind kind = HouseKind.Of(house.Kind);
        Part piece = kind.Parts.First(part => part.Middle.Y - part.Size.Y / 2 < HouseKind.Floor + .05f && part.Size.Y > .3f);
        return [house.At(new(0, HouseKind.RuinHigh, HouseKind.Thick / 2 - kind.Deep / 2)), house.At(piece.Middle with { Y = HouseKind.Floor })];
    }

    /// <summary>The village of another island has the same name. What was done to the first one stays there, and only there.</summary>
    [Fact]
    public void Another_village_of_the_same_name_is_as_it_was_laid_out() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        game.Life.PassTo(23);
        game.Life.Burn(5, true);
        game.Life.Shut(true);
        Assert.True(game.Life.Open(new(-40, 0, -10)));
        game.Step(1);

        // They move away and back again, and it is the same village.
        Move(Farm.Lay(default));
        Move(OldVillage.Lay(default));
        Assert.Equal((true, true, true), (game.Life.IsBurnt(5), game.Life.IsShut, game.Life.IsOpened));

        LaidTown other = OldVillage.Lay(new(6, 0, 3), 1.3f);
        Move(other);
        Assert.Equal((false, false, false), (game.Life.IsBurnt(5), game.Life.IsShut, game.Life.IsOpened));
        Assert.Equal(other.WaysIn, game.Town.Plan!.WaysIn);
        Assert.Equal(12, game.Life.People.Count(who => game.Town.Of(who)!.Value.For == Good.Bed));
        Everybody(game, 9, 23);
        Assert.Equal([], TownFaults.Of(game.Town).Select(fault => fault.Says));

        // An opening that is made here is in the wall that stands here.
        Assert.True(game.Life.Open(new(-40, 0, -10)));
        Vector3 gap = game.Town.Plan!.WaysIn.Single(way => way.Name == LaidTown.Gap).At.Feet;
        Assert.Contains(other.Walls.SelectMany(wall => wall.Line.Zip(wall.Line.Skip(1))), part =>
            Vector3.Distance(part.First, gap) + Vector3.Distance(gap, part.Second) < Vector3.Distance(part.First, part.Second) + .01f);

        void Move(LaidTown town)
        {
            game.Life.MoveInto(town);
            game.Life.BeNear(true, deferred: false);
            game.Step(1);
        }
    });

    [Fact]
    public void They_look_at_the_player_only_while_they_are_talked_to() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        ActorId who = game.Life.People[7];
        game.Step(1);
        (Vector3 feet, float yaw) = (game.Of(who).Feet, game.Of(who).Yaw);
        game.Player = feet + Facing.Forward(yaw + MathF.PI / 2) * 1.2f;
        game.Step(5);
        Assert.Equal(yaw, game.Of(who).Yaw);
        Assert.Null(game.Life.Uses.Begin(game.Life.Player, game.Life.NameOf(who), "talk"));
        game.Step(.5);
        Assert.InRange(Vector3.Dot(Facing.Forward(game.Of(who).Yaw), Vector3.Normalize(game.Player - feet)), .999f, 1.001f);
        Assert.Equal($"{game.Life.NameOf(who)} is at work, at the guardhouse until 12:00.", game.Life.Happened.Last[^1].Why);
        Assert.Equal(game.Life.Happened.Last[^1].Why, game.Life.Heard);
        // They go away, and whoever they spoke to turns back to what they were at.
        game.Player = feet + new Vector3(20, 0, 0);
        game.Step(4);
        Assert.Equal((feet, yaw), (game.Of(who).Feet, game.Of(who).Yaw));
        Assert.Null(game.Life.Heard);
    });

    [Fact]
    public void A_step_in_which_nothing_changes_makes_nothing_new() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        game.Step(3);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) game.Step();
        Assert.InRange((GC.GetAllocatedBytesForCurrentThread() - before) / 200, 0, 64);
    });

    [Fact]
    public void Actors_placed_after_a_time_jump_never_land_atop_small_props() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        // Jump across every part of the day and confirm no villager lands on a bean bed, straw pile, chopping block, stool, bench, bed, or crate.
        foreach (double hour in (double[])[7, 9, 10, 12.2, 14, 18, 23])
        {
            game.Life.PassTo(hour);
            game.Step(.5);
            foreach (ActorId who in game.Life.People)
            {
                Vector3 feet = game.Of(who).Feet;
                Assert.True(game.Life.IsClearOfSmallProps(feet), $"{game.Life.NameOf(who)} landed on a small prop at {feet} after jumping to {hour:0.#}.");
            }
        }

        // Explicitly request placement directly atop small props (bean bed, chopping block, barn straw, lying crate) via Room:
        // every one must snap onto clear walkable floor, never atop the prop.
        game.Life.PassTo(10);
        game.Step(.5);
        ActorId someone = game.Life.People[0];
        LaidTown town = game.Life.Laid!;
        LaidHouse barn = town.Houses.Single(h => h.Kind == "barn");
        Spot crateSpot = game.Life.Lies("beans -20", 0)!.Value;
        Vector3[] propTops =
        [
            new(29f, .25f, -3f),                    // bean bed (0.25 m tall)
            new(-20f, .25f, 24f),                   // bean bed (0.25 m tall)
            barn.At(new(0f, .30f, -.5f)),           // barn straw pile (0.30 m tall)
            crateSpot.Feet with { Y = .30f },       // lying crate (0.30 m tall)
        ];
        foreach (Vector3 propTop in propTops)
        {
            Assert.False(game.Life.IsClearOfSmallProps(propTop), $"Expected {propTop} to be detected as a small prop.");
            Spot? placed = game.Life.Room(someone, new Spot(town.Name, propTop, 0), TownLife.Person);
            Assert.NotNull(placed);
            Assert.True(game.Life.IsClearOfSmallProps(placed!.Value.Feet), $"Room placed actor onto small prop at {placed.Value.Feet} from {propTop}.");
            Assert.True(placed.Value.Feet.Y <= town.Middle.Y + HouseKind.Floor + .05f, $"Expected actor on floor, got Y={placed.Value.Feet.Y:F3} from {propTop}.");
        }
    });
}
