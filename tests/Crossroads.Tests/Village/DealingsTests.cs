using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Village;
using RustyWorlds.Actors;
using RustyWorlds.Time;

namespace Crossroads.Tests.Village;

/// <summary>What has a moment of its own, what waits for something to come about, and what happens once at the end: a room, an errand and a journey.</summary>
public sealed class DealingsTests
{
    private const double Hour = Hours.Hour;

    [Fact]
    public void The_rent_runs_out_in_the_night_at_its_moment_and_the_rain_comes_in_from_then() => VillagePlay.Run(homely: true, play =>
    {
        Hours hours = play.Village.Hours;
        play.Go(VillageMap.Inn);
        play.Village.Hours.HireRoom();
        Assert.Equal("A room at the inn costs a coin, and you have none. There may be work for you at the stall.", play.Village.Outcome);
        play.Village.Take(play.Village.Keeper, "coin", 2);
        play.Village.Hours.HireRoom();
        Assert.Equal("The room at the inn is yours until day 2, 02:00.", play.Village.Outcome);
        Assert.Equal(1UL, Count(play, play.Village.Player, "coin"));
        double until = hours.Dealings.RoomUntil!.Value;

        // Twenty hours on they lie down in it, and an hour of rain hasn't touched them when it is theirs no longer.
        play.Rest(20);
        Assert.Equal(Passing.Stopped, hours.Rest(6));
        Assert.Equal(until, hours.Now);
        Assert.Equal(("rent", "The room is no longer yours."), (hours.Clock.StoppedBy?.By, hours.Clock.StoppedBy?.Why));
        Assert.Equal(0, play.Amount(Needs.Wet));
        Assert.Null(hours.Dealings.RoomUntil);
        hours.GoOn(Hour);
        Assert.Equal(.5, play.Amount(Needs.Wet), 6);
    }, hour: 2);

    [Fact]
    public void A_story_passes_an_hour_inside_the_night_and_the_sleep_is_as_long_as_it_was_to_be() => VillagePlay.Run(homely: true, play =>
    {
        Hours hours = play.Village.Hours;
        play.Go(VillageMap.Inn);
        play.Village.Take(play.Village.Keeper, "coin", 1);
        hours.HireRoom();
        double lay = hours.Now;
        Assert.Equal(Passing.Over, hours.Rest(8));
        Assert.Equal(lay + 9 * Hour, hours.Now, 6);
        Assert.Equal([23 * Hour, 24 * Hour], play.Village.Happenings.Where(one => one.What == "story").Select(one => one.At));
        Assert.Contains(play.Village.Happenings, one => VillageWords.Say(one) == "You slept for 8 hours.");
        Assert.Equal(1, hours.Dealings.Nights);
    }, hour: 22);

    /// <summary>In one go, and in a thousand small pieces while the player watches the map.</summary>
    [Fact]
    public void A_journey_ends_the_same_watched_or_not_and_what_happens_at_its_end_happens_once()
    {
        List<(string Said, double At)> atOnce = [], watched = [];
        int pieces = 0;
        VillagePlay.Run(homely: true, play =>
        {
            play.Go(VillageMap.Gateway);
            Assert.Equal(Passing.Over, play.Village.Hours.SetOut());
            atOnce = Told(play);
            Assert.Equal((1, 1), (play.Village.Hours.Dealings.Journeys, play.Village.Hours.Dealings.Lessons));
        });
        VillagePlay.Run(homely: true, play =>
        {
            play.Go(VillageMap.Gateway);
            play.Village.Hours.SetOut(0);
            for (; play.Village.Hours.OnTheWay; pieces++) play.Step();
            watched = Told(play);
            Assert.Null(play.Village.Hours.Clock.Passage);
        });
        Assert.InRange(pieces, 1000, 1500);
        Assert.Equal(atOnce.Select(one => one.Said), watched.Select(one => one.Said));
        Assert.All(atOnce.Zip(watched), pair => Assert.Equal(pair.First.At, pair.Second.At, 3));
        // Four hours there, three of learning, and four back.
        Assert.Contains("The lesson in the town is over, after 3 hours.", atOnce.Select(one => one.Said));
        Assert.Contains("You are home again after 8 hours on the road.", atOnce.Select(one => one.Said));
        Assert.Equal(11 * Hour, atOnce.Single(one => one.Said.StartsWith("You are home")).At - atOnce.Single(one => one.Said.StartsWith("You set out")).At, 3);

        static List<(string, double)> Told(VillagePlay play) => [.. play.Village.Happenings.Select(one => (VillageWords.Say(one), one.At))];
    }

    /// <summary>However the time passed, the keeper is at her stall by day and in the inn at night as soon as anyone sees the village again.</summary>
    [Fact]
    public void After_a_rest_or_an_arrival_people_are_where_the_hour_puts_them() => VillagePlay.Run(homely: true, play =>
    {
        play.Step(5);
        play.Rest(4);
        Assert.Equal(VillageMap.Inn, Keeper(22));
        play.Rest(10);
        Assert.Equal(VillageMap.Stall, Keeper(8));
        play.Go(VillageMap.Gateway);
        Assert.Equal(Passing.Over, play.Village.Hours.SetOut());
        Assert.Equal(VillageMap.Stall, Keeper(19));
        play.Rest(2);
        Assert.Equal(VillageMap.Inn, Keeper(21));

        Vector3 Keeper(double hour)
        {
            Assert.Equal(hour, VillageMap.HourOf(play.Village.Hours.Now), 1);
            Vector3 feet = play.Village.Roster.StandingOf(play.Village.Keeper).Feet;
            return new[] { VillageMap.Inn, VillageMap.Stall }.MinBy(spot => Vector3.Distance(spot, feet)) is Vector3 near && Vector3.Distance(near, feet) < 1.5f ? near : feet;
        }
    }, hour: 18);

    [Fact]
    public void The_way_on_the_map_stands_still_behind_a_menu() => VillagePlay.Run(homely: true, play =>
    {
        play.Go(VillageMap.Gateway);
        play.Village.Hours.SetOut(0);
        play.Step(100);
        string stood = VillageFacts.Of(play.Village)["dealings"]!.ToJsonString();
        double at = play.Village.Hours.Now;
        play.MenuOpen = true;
        play.Step(100);
        Assert.Equal((at, stood), (play.Village.Hours.Now, VillageFacts.Of(play.Village)["dealings"]!.ToJsonString()));
        play.MenuOpen = false;
        play.Step();
        Assert.Equal(at + Hours.MapPace / 60, play.Village.Hours.Now, 2);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_keeper_asks_after_a_good_night_and_takes_what_is_brought_in_time(bool inTime) => VillagePlay.Run(homely: true, play =>
    {
        Crossroads.Village.Village village = play.Village;
        Hours hours = village.Hours;
        play.Go(VillageMap.Stall);
        play.Rest(9);
        play.Until(() => hours.Venison!.Has(KeepersVenison.Asks), 700, "the keeper asks");
        // By noon of the day after tomorrow, whenever it was asked.
        Assert.Equal(84 * Hour, hours.Venison!.Until(KeepersVenison.Noon));

        play.Go(new Vector3(-6, 0, -14));
        ActorId deer = village.Roster.Here.First(who => village.Ledger.OriginOf(who).Kind == OriginKind.Born);
        village.Harm.Hurt(deer, Blow.Everything("bow", village.Player));
        village.Search(deer);
        play.Go(VillagePlay.Street);
        Assert.Null(hours.Venison.End);
        ulong coins = Count(play, village.Player, "coin");
        if (!inTime) while (hours.Now < 84 * Hour) play.Rest(6);
        play.Walk(new Vector3(6, 0, 19), new Vector3(6, 0, 16));
        Assert.Equal(inTime ? KeepersVenison.Kept : KeepersVenison.TooLate, hours.Venison.End);
        Assert.Equal(coins + (inTime ? 5UL : 0), Count(play, village.Player, "coin"));
        Assert.Equal(inTime ? 0UL : 2, Count(play, village.Player, "venison"));
        Assert.Single(village.Happenings, one => one.What == "errand" && one.Why == (inTime ? "kept" : "too late"));
    }, hour: 22);

    [Fact]
    public void The_stall_has_apples_again_each_morning_however_the_night_went() => VillagePlay.Run(homely: true, play =>
    {
        play.Step();
        play.Village.Take(play.Village.Keeper, "apple", 3);
        play.Rest(7);
        Assert.Equal(6UL, Count(play, play.Village.Keeper, "apple"));
        Assert.Equal(30 * Hour, Assert.Single(play.Village.Happenings, one => one.What == "stock").At);
    }, hour: 23.5);

    private static ulong Count(VillagePlay play, ActorId who, string item) => play.Village.PackOf(who).Stacks.Where(stack => stack.Item == item).Aggregate(0UL, (sum, stack) => sum + stack.Quantity);
}
