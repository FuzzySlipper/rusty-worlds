using System.Numerics;
using Crossroads.Towns;
using RustyWorlds.Actors;
using RustyWorlds.Towns;
using RustyWorlds.Towns.Blocks;
using RustyWorlds.Walking;

namespace Crossroads.Tests.Towns;

/// <summary>The village that is made up by rules, on a slope. The same twelve people live in it, by the same code as in the old one (<see cref="TownPeopleTests"/>).</summary>
public sealed class WalledVillageTests
{
    /// <summary>Ground that rises by six metres from the gate to the far corner.</summary>
    internal static WalledGround Slope(float yaw = 0) => new(new(0, 5, 0), yaw, [.. WalledGround.Squares.Select(cell => new CellGround(cell, MathF.Round(((3 - cell.Row) * 1.4f + cell.Column * .45f - 3) / WalledGround.Step) * WalledGround.Step))]);

    [Fact]
    public void Each_number_is_another_village_and_nothing_is_wrong_with_any()
    {
        HashSet<string> all = [];
        for (int number = 1; number <= 40; number++)
        {
            LaidTown? town = WalledVillage.Lay(Slope(), number, out WhyNoTown? why);
            Assert.True(town is not null, why?.Says);
            Assert.Equal(["the road gate", "the far gate"], town.WaysIn.Select(way => way.Name));
            Assert.InRange(town.Buildings.Sum(house => house.RoomFor(Good.Bed)), 16, 120);
            all.Add(string.Join(' ', town.Houses.Select(house => $"{house.Kind} {house.Foot}")));
            LaidTowns towns = new();
            towns.Add(town);
            Assert.Equal([], TownFaults.Of(new RustyWorlds.Towns.Towns(towns, new Nothing())[town.Name]).Select(fault => fault.Says));
        }
        Assert.Equal(40, all.Count);
    }

    [Fact]
    public void Twelve_people_have_a_place_of_their_own_in_it_at_every_hour() => TownPlay.Play(WalledVillage.Lay(Slope(.6f), 1, out _)!, game =>
    {
        foreach (double hour in (double[])[9, 12.2, 14, 18, 23, 7])
        {
            game.Life.PassTo(hour);
            game.Step(1);
            Assert.Equal([], game.NotThere());
            Assert.Equal(12, game.Life.People.Select(who => game.Town.Of(who)).Distinct().Count());
        }
        string[] none = [.. game.Town.Buildings.SelectMany(building => game.Town.LookUpClose(building.Number)!.Where(spot => spot.At is null).Select(spot => $"{building.Name}, {building.Kind}: {spot.Named.Name} at {spot.Named.At.Feet}"))];
        Assert.True(none.Length == 0, string.Join('\n', none));
    });

    [Fact]
    public void It_burns_shuts_and_is_breached_as_the_old_one_is() => TownPlay.Play(WalledVillage.Lay(Slope(), 2, out _)!, game =>
    {
        game.Life.PassTo(23);
        game.Step(1);
        ActorId who = game.Life.People.First(who => game.Town.Of(who)!.Value.For == Good.Bed);
        int home = game.Town.Of(who)!.Value.Building;
        game.Life.Burn(home, true);
        Assert.NotEqual(home, game.Town.Of(who)!.Value.Building);
        game.Life.Burn(home, false);
        Assert.Equal(home, game.Town.Of(who)!.Value.Building);

        Spot gate = game.Town.Plan!.WaysIn[0].At;
        // On the strip before the wall, beside the gate, and in the street behind it.
        Vector3 ahead = Facing.Forward(gate.Yaw), outside = gate.Feet - ahead * 2.4f, within = gate.Feet + ahead * 6;
        Assert.True(IsOpen());
        game.Life.Shut(true);
        game.Step();
        Assert.False(IsOpen());
        Assert.Equal([], TownFaults.Of(game.Town).Select(fault => fault.Says));
        // Wherever there is a hole in the wall, one gets into the streets from there.
        for (int i = 0; i < 12; i++)
        {
            Assert.True(game.Life.Open(game.Life.Laid!.Middle + Facing.Forward(i * MathF.Tau / 12) * 50));
            game.Step();
            WayIn gap = game.Town.Plan.WaysIn.Single(way => way.Name == LaidTown.Gap);
            Assert.True(Joined(gap.At.Feet - Facing.Forward(gap.At.Yaw) * .8f, within), $"Nobody gets in at {gap.At}.");
        }
        Assert.True(game.Life.Open(null));
        game.Life.Shut(false);
        game.Step();
        Assert.True(IsOpen());

        bool IsOpen() => Joined(outside + ahead * 1.6f, within);
        bool Joined(Vector3 from, Vector3 to) => game.Life.Grid!.StandIn(from, new(1, .5f)) is Vector3 start && game.Life.Grid.StandIn(to, new(1, .5f)) is Vector3 end && game.Life.Grid.Joined(start, end, 1 << 18);
    });

    private sealed class Nothing : ITownRules;
}
