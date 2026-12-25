using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Village;
using RustyWorlds.Actors;
using RustyWorlds.Living;
using RustyWorlds.Time;

namespace Crossroads.Tests.Village;

/// <summary>What the hours do to the player's body, however they pass.</summary>
public sealed class NeedsTests
{
    /// <summary>From an hour before the rain, for three hours and a half: on the map in one game, and on foot in the other.</summary>
    [Fact]
    public void The_same_march_in_the_rain_leaves_them_as_wet_chilled_and_hungry_on_the_map_as_on_foot()
    {
        double rain = Sky.NextChange(22 * Hours.Hour), hour = rain / Hours.Hour - 1, until = rain + 2.5 * Hours.Hour;
        Assert.True(Sky.Raining(rain));
        double[] map = [], foot = [];
        VillagePlay.Run(homely: true, play =>
        {
            play.Go(VillageMap.Gateway);
            play.Village.Hours.SetOut(0);
            while (play.Village.Hours.Now < until) play.Village.Hours.Pass(Math.Min(Hours.MapPace / 60, until - play.Village.Hours.Now));
            Assert.Equal(Hours.Journey, play.Village.Hours.Clock.Passage?.Doing);
            map = Body(play);
        }, hour: hour);
        VillagePlay.Run(homely: true, play =>
        {
            play.Go(VillageMap.Gateway);
            while (play.Village.Hours.Now < until - .5) play.Step();
            foot = Body(play);
        }, hour: hour);
        for (int i = 0; i < map.Length; i++) Assert.Equal(map[i], foot[i], 1e-3);
        Assert.True(map[0] > .5 && map[1] > .1 && map[2] < .9, string.Join(' ', map));

        static double[] Body(VillagePlay play) => [play.Amount(Needs.Wet), play.Amount(Needs.Chill), play.Amount(Needs.Food)];
    }

    /// <summary>
    /// The guard and a raider go on striking the same sword at the same pace. The raider has no stamina and never stops. The guard
    /// is out of breath after five, strikes again once half of it is back, and with every cost at nothing never stops either.
    /// </summary>
    [Fact]
    public void The_guard_stops_for_breath_in_a_fight_and_a_raider_beside_them_does_not()
    {
        (int guards, int raiders, List<string> told) = Fight(1);
        Assert.InRange(guards, 6, raiders - 5);
        Assert.Equal(["guard out", "guard back"], told[..2]);
        (guards, raiders, told) = Fight(0);
        Assert.Equal(raiders, guards);
        Assert.Empty(told);

        static (int, int, List<string>) Fight(double toil)
        {
            (int Guard, int Raider) struck = default;
            List<string> told = [];
            VillagePlay.Run(homely: true, play =>
            {
                Crossroads.Village.Village village = play.Village;
                village.Raid(1);
                play.Step();
                ActorId raider = village.Roster.Here.Single(village.IsRaider);
                // Neither is hurt by it: they only swing.
                for (int step = 0; step < 15 * 60; step++)
                {
                    if (Swings(village.Guard)) struck.Guard++;
                    if (Swings(raider)) struck.Raider++;
                    play.Step();
                    foreach (ActorId who in (ActorId[])[village.Guard, raider])
                        using (Visit visit = village.Roster.Visit(who)) village.Harm.Heal(who, 1000, "the test");
                }
                List<RustyWorlds.Playing.Happening> all = [];
                village.HappenedSince(0, all);
                told.AddRange(all.Where(static one => one.What == "winded").Select(static one => $"{one.Who} {one.Why}"));

                bool Swings(ActorId who)
                {
                    using Visit visit = village.Roster.Visit(who);
                    if (visit.Actor.TryGet(out Doing? doing) && doing.Attack is not null) return false;
                    village.Strikes.Begin(who, "strike");
                    return visit.Actor.Get<Doing>().Attack is not null;
                }
            }, toil: toil);
            return (struck.Guard, struck.Raider, told);
        }
    }

    /// <summary>A kilometre tires them the same on foot and on the map, and a rest takes away by its hours, however many rests they are cut into.</summary>
    [Fact]
    public void Every_kilometre_tires_the_same_and_three_short_rests_are_worth_a_long_one()
    {
        VillagePlay.Run(homely: true, play =>
        {
            Vector3 there = VillagePlay.Street, back = there + Vector3.UnitZ * 3;
            play.Go(there);
            for (int i = 0; i < 10; i++) play.Walk(back, there);
            Assert.Equal(.06 / Needs.Far, play.Amount(Needs.Tiredness), 1e-6);
            // Set down somewhere else, nobody has walked there.
            play.Go(VillageMap.Gateway);
            Assert.Equal(.06 / Needs.Far, play.Amount(Needs.Tiredness), 1e-6);

            Hours hours = play.Village.Hours;
            hours.SetOut(0);
            while (hours.Dealings.Road!.Value.At(hours.Now) < 10) hours.Pass(Hours.Hour / 4);
            double gone = hours.Dealings.Road!.Value.At(hours.Now);
            Assert.Equal((.06 + gone) / Needs.Far, play.Amount(Needs.Tiredness), 1e-6);
        });
        Assert.Equal(Rested(6), Rested(2, 2, 2), 1e-9);
        Assert.Equal(.7, Rested(2.4), 1e-9);

        static double Rested(params double[] hours)
        {
            double left = 0;
            VillagePlay.Run(homely: true, play =>
            {
                play.Go(VillageMap.Beds);
                play.Village.Bodies.Change(play.Village.Player, Needs.Tiredness, .9);
                Assert.True(play.Village.Is(play.Village.Player, Needs.Weary));
                foreach (double each in hours)
                {
                    play.Rest(each);
                    play.Step(30);
                }
                left = play.Amount(Needs.Tiredness);
            });
            return left;
        }
    }

    /// <summary>With every cost at nothing two days on the road and in a fight leave them as they were.</summary>
    [Fact]
    public void With_every_cost_at_nothing_nobody_hungers_freezes_tires_or_loses_their_breath() => VillagePlay.Run(homely: true, play =>
    {
        Crossroads.Village.Village village = play.Village;
        play.Step();
        for (int i = 0; i < 20; i++)
        {
            Assert.True(village.Strikes.Begin(village.Player, "strike-hard"));
            play.Step(90);
        }
        play.Rest(48);
        play.Walk(VillagePlay.Street, VillagePlay.Street + Vector3.UnitZ * 3);
        Assert.Equal((1.0, 1.0, 0.0, 0.0), (play.Amount(Needs.Food), play.Amount(Needs.Stamina), play.Amount(Needs.Tiredness), play.Amount(Needs.Chill)));
        List<RustyWorlds.Playing.Happening> all = [];
        village.HappenedSince(0, all);
        Assert.DoesNotContain(all, static one => one.What is "cold" or "hunger" or "winded" or "tired" or "meal");
    }, toil: 0);

    [Fact]
    public void Everything_on_somebody_is_in_one_list() => VillagePlay.Run(homely: true, play =>
    {
        play.Step();
        play.Village.Harm.Hurt(play.Village.Player, new Blow(2, "teeth", play.Village.Of("wolf-1")));
        play.Village.Smear(play.Village.Player);
        play.Village.Bodies.Change(play.Village.Player, Needs.Wet, .5);
        play.Village.Harm.Hurt(play.Village.Guard, new Blow(2, "teeth", play.Village.Of("wolf-1")));
        List<Sign> own = [], guards = [];
        play.Village.Bodies.List(play.Village.Player, own);
        play.Village.Bodies.List(play.Village.Guard, guards);
        // It dries from half to a fifth in the open, a quarter in an hour.
        Assert.Equal([("venom", 1, 4), ("smeared", 1, 24), ("wet", .5, 1.2)], own.Select(static sign => (sign.Name, sign.Strength, Math.Round(sign.Left!.Value / Hours.Hour, 6))));
        Assert.Equal("venom", Assert.Single(guards).Name);
        Assert.Contains("\"on\":[{\"name\":\"venom\"", new JsonArray(VillageFacts.Of(play.Village)).ToJsonString());
    });
}
