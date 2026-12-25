using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Village;
using RustyWorlds.Actors;
using RustyWorlds.Playing;
using RustyWorlds.Time;

namespace Crossroads.Tests.Village;

/// <summary>
/// Nights in the village and on the moor, from ten in the evening. It rains from one until four, and at three a wolf finds
/// whoever sleeps on the moor.
/// </summary>
public sealed class NightTests
{
    private const double Hour = Hours.Hour;
    private static readonly Vector3 Camp = new(-13, 0, -30), Awning = VillageMap.Stall;

    [Fact]
    public void A_wolf_breaks_the_night_at_three_and_the_rest_of_it_follows() => VillagePlay.Run(homely: true, play =>
    {
        Hours hours = play.Village.Hours;
        play.Go(Camp);
        double lay = hours.Now;
        Assert.Equal(Passing.Stopped, hours.Rest(8));
        Assert.Equal(27 * Hour, hours.Now, 6);
        JsonObject facts = VillageFacts.Of(play.Village);
        Assert.Equal("day 2, 03:00", (string?)facts["time"]);
        Assert.Equal("wolf", (string?)facts["rest"]!["stoppedBy"]);
        Assert.Equal("A wolf is at your camp.", (string?)facts["rest"]!["why"]);
        Assert.Equal((lay + 8 * Hour - 27 * Hour) / Hour, (double)facts["rest"]!["hoursLeft"]!, 3);
        // What was due before has happened, and nothing later has.
        Assert.Contains(play.Village.Happenings, one => one is { What: "weather", Why: "rain", At: 25 * Hour });
        Assert.DoesNotContain(play.Village.Happenings, one => one is { What: "weather", Why: "dry" });

        // It is there at once, without a step, because a world that waits for the player takes none.
        Assert.InRange(Vector3.Distance(play.Village.Roster.StandingOf(play.Village.Of("wolf-1")).Feet, Camp), 1, 10);
        Assert.Equal("Your sleep is broken off, with 3 hours left: wolf-1 is at your camp.", play.Village.Outcome);

        // There is no sleeping with it about, nor setting out, so it has to be dealt with first.
        Assert.Equal(Passing.Held, hours.GoOn());
        Assert.Equal("You can't rest with an enemy so near.", play.Village.Outcome);
        Assert.Equal(Passing.Held, hours.SetOut());
        Assert.Equal("You can't set out with an enemy so near.", play.Village.Outcome);
        play.Village.Harm.Hurt(play.Village.Of("wolf-1"), Blow.Everything("sword", play.Village.Player));
        play.Step(60);
        double awake = hours.Now - 27 * Hour;

        // Soaked by then, they wake once more from the cold, and sleep all the hours that were left.
        Assert.Equal(Passing.Stopped, hours.GoOn());
        Assert.Equal("cold", hours.Clock.StoppedBy?.By);
        Assert.Equal(Passing.Over, hours.GoOn());
        Assert.Equal(lay + 8 * Hour + awake, hours.Now, 6);
        Assert.Equal("You slept for 8 hours.", play.Village.Outcome);
        Assert.Null(VillageFacts.Of(play.Village)["rest"]);
    }, hour: 22);

    /// <summary>However long the fight takes, morning comes when it comes.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void Whoever_sleeps_until_morning_wakes_in_the_morning(int hoursUp) => VillagePlay.Run(homely: true, play =>
    {
        Hours hours = play.Village.Hours;
        play.Go(Camp);
        Assert.Equal(Passing.Stopped, hours.SleepUntilMorning());
        // The other would come for the herd beside the camp.
        foreach (string wolf in (string[])["wolf-1", "wolf-2"]) play.Village.Harm.Hurt(play.Village.Of(wolf), Blow.Everything("sword", play.Village.Player));
        play.Step(hoursUp * 60 * 60);
        Passing came = hours.GoOn();
        while (came == Passing.Stopped) came = hours.GoOn();
        Assert.Equal(Passing.Over, came);
        Assert.Equal(31 * Hour, hours.Now, 6);
    }, hour: 22);

    [Fact]
    public void The_same_storm_soaks_whoever_sleeps_in_the_open_and_not_whoever_has_a_roof() => VillagePlay.Run(homely: true, open =>
    {
        open.Step();
        Assert.Equal(Passing.Stopped, open.Village.Hours.Rest(8));
        Assert.Equal(("cold", true), (open.Village.Hours.Clock.StoppedBy?.By, open.Village.Hours.Cold));
        Assert.InRange(VillageMap.HourOf(open.Village.Hours.Now), 3, 4);
        VillagePlay.Run(homely: true, roofed =>
        {
            roofed.Go(Awning);
            Assert.Equal(Passing.Over, roofed.Village.Hours.Rest(8));
            Assert.Equal((0.0, 0.0, false), (roofed.Village.Hours.Wet.At(roofed.Village.Hours.Now), roofed.Village.Hours.Chill, roofed.Village.Hours.Cold));
            // It rained all the same: the ground is wet, though the rain has come and gone.
            Assert.InRange(roofed.Village.Hours.Ground.At(roofed.Village.Hours.Now), .7, .9);
        }, hour: 22);
    }, hour: 22);

    /// <summary>A bite festers for four hours and takes four points, and from then on the wound heals, twice as fast for being asleep.</summary>
    [Fact]
    public void A_poison_ends_in_the_night_and_healing_starts_from_that_moment() => VillagePlay.Run(homely: true, play =>
    {
        play.Go(Awning);
        play.Village.Harm.Hurt(play.Village.Player, new Blow(60, "teeth", play.Village.Of("wolf-1")));
        double bitten = play.Village.Hours.Now;
        Assert.Equal(Passing.Over, play.Village.Hours.Rest(8));
        Assert.Contains(play.Village.Happenings, one => one.What == "poison" && Math.Abs(one.At - bitten - 4 * Hour) < 1e-6 && Math.Abs(one.Much!.Value - .04) < 1e-9);
        Assert.Equal(.64 - 2 * 4 / 48.0, play.Missing(play.Village.Player), 9);
    }, hour: 22);

    [Fact]
    public void Someone_down_can_be_told_when_they_will_be_up_and_is_up_then() => VillagePlay.Run(homely: true, play =>
    {
        play.Step();
        play.Village.Harm.Hurt(play.Village.Player, Blow.Everything("a fall"));
        play.Village.Harm.Hurt(play.Village.Guard, new Blow(1000, "a fall"));
        play.Village.Harm.Hurt(play.Village.Of("folk-1"), new Blow(1000, "a fall"));
        play.Village.Harm.Heal(play.Village.Of("folk-1"), 10, "a drink");
        double at = play.Village.Hours.Now;
        Assert.Equal((12.0, 7.2), (Math.Round(play.Village.HoursDown(play.Village.Player)!.Value, 6), Math.Round(play.Village.HoursDown(play.Village.Of("folk-1"))!.Value, 6)));
        // The one key: whoever is down lies there until they can get up.
        Assert.Equal(Passing.Over, play.Village.Hours.Rest());
        Assert.Equal(at + 12 * Hour, play.Village.Hours.Now, 3);
        Happening[] up = [.. play.Village.Happenings.Where(one => one.What == "up")];
        Assert.Equal(["folk-1", "guard", "player"], up.Select(one => one.Who).Order());
        Assert.Equal(at + 7.2 * Hour, up[0].At, 3);
        Assert.Equal(Fate.Alive, play.Village.Ledger.FateOf(play.Village.Player));
    });

    /// <summary>Bitten, starving and beaten at once: it takes longer, but it ends.</summary>
    [Fact]
    public void Whoever_lies_there_starving_gets_up_in_the_end() => VillagePlay.Run(homely: true, play =>
    {
        play.Step();
        VillageSave save = play.Village.Save();
        play.Load(save with { People = save.People with { Hours = save.People.Hours with { Fed = new Level(.01, play.Village.Hours.Now) } } });
        play.Village.Harm.Hurt(play.Village.Player, Blow.Everything("teeth", play.Village.Of("wolf-1")));
        Assert.Null(play.Village.HoursDown(play.Village.Player));
        double at = play.Village.Hours.Now;
        Assert.Equal(Passing.Over, play.Village.Hours.Rest());
        Assert.True(play.Village.Hours.Hungry);
        Assert.Equal(Fate.Alive, play.Village.Ledger.FateOf(play.Village.Player));
        // Four hours of poison, and then a quarter of the health at a quarter of the pace.
        Assert.Equal(4 + 48, (play.Village.Hours.Now - at) / Hour, 6);
    });

    [Fact]
    public void What_became_of_a_shot_is_told_with_its_time() => VillagePlay.Run(homely: true, play =>
    {
        play.Step(5);
        ActorId keeper = play.Village.Keeper;
        long before = play.Village.Happenings.LastOrDefault()?.Number ?? 0;
        play.ShootAt(keeper, high: .4f);
        play.Step(120);
        play.ShootAt(keeper, high: .8f);
        play.Step(120);
        play.Village.Controls.Hold(Vector3.Zero, Vector3.Normalize(new Vector3(0, 1, .2f)));
        play.Village.Controls.Press("shoot");
        play.Step(180);
        Happening[] shots = [.. play.Village.Happenings.Where(one => one.Number > before && one.What is "hit" or "miss" && one.By == "player")];
        Assert.Equal(["Your arrow meets nobody, and is stopped by the counter.", "You hit keeper with bow for 30%.", "Your arrow flies on and meets nobody."], shots.Select(VillageWords.Say));
        Assert.Equal([("arrow", "the counter"), ("bow", null), ("arrow", "too far")], shots.Select(one => (one.With, one.Why)));
        Assert.True(shots[0].At < shots[1].At && shots[1].At < shots[2].At);
        // The numbers go on after a save.
        play.SaveAndLoad();
        play.Village.Tell("poison");
        Assert.Equal(shots[2].Number, play.Village.Happenings[^2].Number);
        Assert.Equal(shots[2].Number + 1, play.Village.Happenings[^1].Number);
    });

    /// <summary>
    /// Everything the village has on its clock, in steps in which nothing is due. .NET's own count can be out by a block that
    /// nobody used, so the least of a few tries is what counts.
    /// </summary>
    [Fact]
    public void Time_passes_in_play_without_new_memory() => VillagePlay.Run(homely: true, play =>
    {
        play.Step(60);
        Clock clock = play.Village.Hours.Clock;
        for (int i = 0; i < 200; i++) clock.Step(VillagePlay.Seconds);
        long least = Enumerable.Range(0, 5).Min(_ =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 500; i++) clock.Step(VillagePlay.Seconds);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });
        Assert.Equal(0, least);
    }, hour: 9.1);

    [Fact]
    public void Nothing_moves_while_a_menu_is_open() => VillagePlay.Run(homely: true, play =>
    {
        play.Step(5);
        play.ShootAt(play.Village.Keeper, high: .8f);
        play.Step(30);
        string before = VillageFacts.Of(play.Village).ToJsonString();
        double played = play.Village.Hours.Clock.Played;
        play.MenuOpen = true;
        play.Step(600);
        Assert.Equal(Passing.Held, play.Village.Hours.Rest(8));
        Assert.Null(play.Village.Hours.Clock.Passage);
        play.MenuOpen = false;
        Assert.Equal(played, play.Village.Hours.Clock.Played);
        Assert.Equal(Remove(before), Remove(VillageFacts.Of(play.Village).ToJsonString()));

        // But for what was said of lying down.
        static string Remove(string facts)
        {
            JsonObject all = JsonNode.Parse(facts)!.AsObject();
            foreach (string key in (string[])["said", "happened", "rest"]) all.Remove(key);
            return all.ToJsonString();
        }
    });

    [Fact]
    public void A_broken_rest_is_given_up_by_going_away_from_it() => VillagePlay.Run(homely: true, play =>
    {
        play.Go(Camp);
        Assert.Equal(Passing.Stopped, play.Village.Hours.Rest(8));
        play.Go(Camp + new Vector3(3, 0, 3));
        Assert.NotNull(play.Village.Hours.Clock.Passage);
        play.Go(Camp + new Vector3(0, 0, 14));
        Assert.Null(play.Village.Hours.Clock.Passage);
        Assert.Contains(play.Village.Happenings, one => VillageWords.Say(one) == "You slept for 5 of 8 hours.");
    }, hour: 22);
}
