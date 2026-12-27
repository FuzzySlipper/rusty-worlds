using System.Numerics;
using Crossroads.Causeway;
using Crossroads.Tests.Wagon;
using Crossroads.Wagon;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Causeway;

/// <summary>
/// The downpour over the causeway, as docs/weather.md tells it. What has to agree is who goes in and when, the marks, the sacks, and the way the scout takes.
/// </summary>
public sealed class DownpourTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static readonly Vector3 AtTheFork = new(-33, 0, 8), AtTheDepot = new(1, 0, 8), AtTheStore = new(56, 0, -30.5f);

    private static double At(int hour, int minute, double second = 0) => CausewayMap.At(hour, minute, second);

    /// <summary>Everything that happens within these times is watched from step to step. Between them nobody is near, and the time passes in one go or in pieces.</summary>
    private static readonly (double From, double To, Vector3 Where)[] Watched =
    [
        (At(9, 14, 50), At(9, 15, 5), AtTheDepot), (At(9, 29, 35), At(9, 30, 10), AtTheFork), (At(9, 33), At(9, 33, 30), AtTheDepot), (At(9, 35, 50), At(9, 36, 15), AtTheDepot),
        (At(9, 54, 50), At(9, 55, 10), AtTheDepot), (At(9, 59, 33), At(10, 0, 5), AtTheFork), (At(10, 29, 33), At(10, 30, 20), AtTheFork),
    ];

    private static void Through(WagonPlay play, bool near, double until)
    {
        foreach ((double from, double to, Vector3 where) in Watched)
        {
            if (from >= until) break;
            play.PlayTo(from);
            if (near) play.Go(where);
            play.PlayTo(to);
            play.Go(WagonPlay.Far);
        }
        play.PlayTo(until);
    }

    private static string[] Of(string[] morning) => [.. morning.Where(line => line.Contains(" goes in ") || line.Contains(" comes out ") || line.Contains(" pours ") || line.Contains(" dry again ") || line.Contains(" takes ") || line.Contains(" reads ") || line.Contains(" put out ") || line.Contains(" counts "))
        .Select(line => string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries)))];

    [Fact]
    public void The_storm_washes_the_first_carts_marks_away_and_the_scout_goes_after_the_wrong_one()
    {
        string[]? morning = null;
        foreach (bool near in (bool[])[false, true])
            morning = WagonPlay.OnTheCauseway(play =>
            {
                Through(play, near, At(10, 31));
                Downpour rain = play.Game.Rain!;
                Assert.Equal((At(10, 30), DownpourMap.Right, 1), (Math.Round(rain.Scouted!.At / 5) * 5, rain.Scouted.Way, rain.Scouted.Marks));
                Assert.Equal((5ul, 9ul), (play.Game.Fight!.Now.Burned, play.Game.Fight.Now.Counted));
                Assert.Equal([DownpourMap.Right], rain.Marks.Select(one => one.Trace.What));
            }, storm: Storm.Comes, @as: morning, cuts: near ? 1 : 2);
        foreach (string line in morning!) output.WriteLine(line);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pushed_away_it_leaves_the_road_dry_and_both_tracks_on_it(bool near)
    {
        string[] morning = WagonPlay.OnTheCauseway(play =>
        {
            play.PlayTo(At(9, 20));
            string said = Said(play);
            play.Game.Rain!.Push();
            play.PlayTo(At(9, 20, 30));
            // What the factor said was right when it was said, and stays what they said.
            Assert.Equal(said, Said(play));
            Through(play, near, At(10, 31));
            Assert.Equal((DownpourMap.Left, 2), (play.Game.Rain!.Scouted!.Way, play.Game.Rain.Scouted.Marks));
            Assert.Equal(0, play.Game.Rain.AtTheDepot.Air.Wet);
        }, storm: Storm.Comes, cuts: 1);
        Assert.DoesNotContain(Of(morning), line => line.Contains("goes in") || line.Contains("pours"));
    }

    private static string Said(WagonPlay play) => DownpourWords.Foretold(play.Game.Rain!.Knowledge.Of(Downpour.Factor.Name, play.Now).MaxBy(one => one.Fresh)!);

    [Fact]
    public void The_factor_says_when_it_will_be_here()
    {
        WagonPlay.OnTheCauseway(play =>
        {
            play.PlayTo(At(9, 16));
            Assert.Equal("Rain will be here soon after half past nine. It will be over shortly before ten.", Said(play));
            play.Game.Rain!.Push();
            play.PlayTo(At(9, 46));
            Assert.Equal("It stays dry this morning.", Said(play));
        }, storm: Storm.Comes, cuts: 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Earlier_it_puts_the_fire_out_after_two_sacks(bool near)
    {
        string[] morning = WagonPlay.OnTheCauseway(play =>
        {
            play.PlayTo(At(9, 22, 55));
            if (near) play.Go(AtTheStore);
            play.PlayTo(At(9, 25, 5));
            Assert.Equal((2ul, 12ul, 12ul), (play.Game.Fight!.Now.Burned, play.Game.InTheStore, play.Game.Fight.Now.Counted));
            Assert.Equal(At(9, 23, 30), play.When("put out"));
            play.Go(WagonPlay.Far);
            play.PlayTo(At(10, 31));
            Assert.Equal((DownpourMap.Right, 1), (play.Game.Rain!.Scouted!.Way, play.Game.Rain.Scouted.Marks));
        }, storm: Storm.Early, cuts: 1);
        foreach (string line in Of(morning)) output.WriteLine(line);
    }

    [Fact]
    public void By_the_table_it_rains_all_day_and_everybody_goes_by_that_in_the_same_way()
    {
        string[] morning = WagonPlay.OnTheCauseway(play =>
        {
            play.PlayTo(At(9, 16));
            Assert.Equal("It will rain all day.", Said(play));
            play.PlayTo(At(10, 31));
            Assert.Equal((null, 0), (play.Game.Rain!.Scouted!.Way, play.Game.Rain.Scouted.Marks));
            Assert.NotNull(play.Game.Rain.CantPush);
        }, storm: Storm.ByTheDay, cuts: 1);
        foreach (string line in Of(morning)) output.WriteLine(line);
        Assert.Equal(3, Of(morning).Count(line => line.Contains("goes in")));
    }

    /// <summary>A developer has the weather at once: whoever minds the rain goes in, what came before it is as it was, and in fine weather nothing of the storm is left.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_weather_can_be_had_at_once_and_everybody_goes_by_it(bool byTheDay)
    {
        string[] morning = WagonPlay.OnTheCauseway(play =>
        {
            // It saves and loads on the way, so the weather is asked for anew each time.
            Downpour Rain() => play.Game.Rain!;
            play.PlayTo(At(9, 5));
            Assert.Null(Rain().HaveWeather("fine"));
            Assert.Equal(("fine", 0f, null), (Rain().Weather, Rain().Here.Air.Rain, Rain().TheStorm));
            play.PlayTo(At(9, 20));
            Assert.Equal("It stays dry this morning.", Said(play));
            Assert.Null(Rain().HaveWeather("cloudburst"));
            Assert.Equal(("cloudburst", true), (Rain().Weather, Rain().AtTheDepot.Air.Rain > Downpour.Pours));
            play.SaveAndLoad();
            play.PlayTo(At(9, 22));
            Assert.Equal("cloudburst", Rain().Weather);
            Assert.Null(Rain().HaveWeather("fine"));
            play.PlayTo(At(9, 40));
            Assert.Equal(("fine", 0f), (Rain().Weather, Rain().AtTheDepot.Air.Rain));
        }, storm: byTheDay ? Storm.ByTheDay : Storm.Comes, cuts: 1);
        foreach (string line in Of(morning)) output.WriteLine(line);
        Assert.Equal((3, 3), (Of(morning).Count(line => line.Contains("goes in")), Of(morning).Count(line => line.Contains("comes out"))));
    }

    /// <summary>The marks at the fork are as they were at the moment of the command, in the dry and in the rain, and go only by what falls after it.</summary>
    [Fact]
    public void To_have_other_weather_washes_no_marks_away_by_itself() => WagonPlay.OnTheCauseway(play =>
    {
        foreach ((double at, string kind) in new[] { (At(9, 30, 9.4), "cloudburst"), (At(9, 31, 7.7), "rain"), (At(9, 32, 3.2), "fine") })
        {
            play.PlayTo(at);
            Downpour rain = play.Game.Rain!;
            float left = Assert.Single(rain.Marks).Left;
            Assert.Null(rain.HaveWeather(kind));
            Assert.Equal((kind, left), (rain.Weather, Assert.Single(rain.Marks).Left), (one, other) => one.Item1 == other.Item1 && Math.Abs(one.Item2 - other.Item2) < 1e-6);
            play.PlayTo(at + 30);
            Assert.Equal(kind != "fine", left - Assert.Single(play.Game.Rain!.Marks).Left > .01);
        }
    }, storm: Storm.Comes, cuts: 1);

    [Fact]
    public void A_save_in_the_rain_changes_nothing() => WagonPlay.OnTheCauseway(play =>
    {
        play.PlayTo(At(9, 40));
        play.SaveAndLoad();
        Assert.True(play.Game.Rain!.AtTheDepot.Air.Rain > Downpour.Pours);
        play.Go(AtTheDepot);
        // Those who have gone in are in the shed, and the watchman isn't.
        foreach ((RustyWorlds.Actors.ActorOrigin who, _, _) in Downpour.Minds) Assert.True(play.Game.Roster.StandingOf(play.Game.Of(who)).Feet.Z > 6, who.Name);
        Assert.True(play.Game.Roster.StandingOf(play.Game.Of(Downpour.Watchman)).Feet.Z < 0);
        play.PlayTo(At(9, 40, 5));
        play.Go(WagonPlay.Far);
        play.PlayTo(At(10, 31));
        Assert.Equal(DownpourMap.Right, play.Game.Rain!.Scouted!.Way);
    }, storm: Storm.Comes, cuts: 1);

    /// <summary>What strikes near the depot, when and where, and the tree that is split, are the same with somebody there, with nobody near, over saves and in one go.</summary>
    [Fact]
    public void Lightning_strikes_the_same_whoever_is_there_and_splits_the_old_tree_once()
    {
        string[]? morning = null;
        foreach (string how in new[] { "far away", "at the depot", "at once" })
            morning = WagonPlay.OnTheCauseway(play =>
            {
                Assert.False(play.Game.Rain!.TreeIsSplit);
                if (how == "at once") Assert.Null(play.Game.PassTo(10).Not);
                else
                {
                    play.PlayTo(At(9, 36, 30));
                    if (how == "at the depot") play.Go(AtTheDepot);
                    play.PlayTo(At(9, 39));
                    play.Go(WagonPlay.Far);
                    play.PlayTo(At(10, 0));
                }
                Assert.True(play.Game.Rain!.TreeIsSplit);
                Assert.Equal("The tree is split already.", play.Game.Rain.BeforeTheTree.WhyNot);
            }, storm: Storm.Comes, @as: morning, cuts: how == "far away" ? 2 : 1);
        string[] struck = [.. morning!.Where(line => line.Contains(" lightning ") || line.Contains(" splits "))];
        foreach (string line in struck) output.WriteLine(line);
        Assert.Equal(10, struck.Length);
        Assert.StartsWith("09:37:21.9", Assert.Single(struck, line => line.Contains(" splits ")));
    }

    [Fact]
    public void The_moment_before_the_tree_is_struck_can_be_had_and_the_storm_can_be_pushed_away_from_it() => WagonPlay.OnTheCauseway(play =>
    {
        play.PlayTo(At(9, 20));
        Assert.Equal(At(9, 37, 11.9), play.Game.Rain!.BeforeTheTree.At!.Value, .1);
        play.Game.Rain.Push();
        Assert.Equal((null, "No lightning strikes it any more."), play.Game.Rain.BeforeTheTree);
        play.PlayTo(At(9, 56));
        Assert.False(play.Game.Rain.TreeIsSplit);
        Assert.DoesNotContain(play.Trace(), line => line.Contains(" splits "));
    }, storm: Storm.Comes, cuts: 0);

    /// <summary>From the ridge the store is lost in the rain, and the fork can just be made out. On a clear day nothing is.</summary>
    [Fact]
    public void Rain_hides_the_store_from_the_ridge() => WagonPlay.OnTheCauseway(play =>
    {
        float store = Vector3.Distance(CausewayMap.Ridge, WagonMap.Bin.Centre), fork = Vector3.Distance(CausewayMap.Ridge, DownpourMap.ForkAt);
        play.Go(CausewayMap.Ridge);
        Assert.Equal(float.PositiveInfinity, DownpourSkies.Hides.Sees(play.Game.Rain!.Here.Air));
        play.Go(WagonPlay.Far);
        play.PlayTo(At(9, 45));
        play.Go(CausewayMap.Ridge);
        Assert.InRange(DownpourSkies.Hides.Sees(play.Game.Rain!.Here.Air), fork, store);
    }, storm: Storm.Comes, cuts: 0);
}
