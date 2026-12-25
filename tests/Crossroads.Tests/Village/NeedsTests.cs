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
