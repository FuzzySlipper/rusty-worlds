using System.Diagnostics;
using System.Text.Json.Nodes;
using Crossroads.Towns;
using RustyWorlds.Actors;
using RustyWorlds.Telling;
using Xunit.Abstractions;

namespace Crossroads.Tests.Towns;

/// <summary>Three hundred people on the farms about the old village, who are only a number until one of them comes in.</summary>
public sealed class TownFolkTests(ITestOutputHelper output)
{
    /// <summary>A shot, and three days after it, once in one go, once hour by hour and once with a save at each hour.</summary>
    [Fact]
    public void What_is_said_on_the_farms_and_who_comes_is_the_same_in_one_go_in_pieces_and_over_a_save()
    {
        string[][] all = [.. new[] { (72.0, false), (1.0, false), (1.0, true) }.Select(how => Run(how.Item1, how.Item2))];
        foreach (string line in all[0]) output.WriteLine(line);
        for (int other = 1; other < all.Length; other++)
            for (int i = 0; i < Math.Max(all[0].Length, all[other].Length); i++)
                Assert.True(all[0].ElementAtOrDefault(i) == all[other].ElementAtOrDefault(i), $"way {other}, line {i}: {all[0].ElementAtOrDefault(i)}, and here {all[other].ElementAtOrDefault(i)}");
        Assert.Contains(all[0], line => line.Contains("have heard of it", StringComparison.Ordinal));

        static string[] Run(double piece, bool saves)
        {
            string[] lines = [];
            TownPlay.Play(OldVillage.Lay(default), game =>
            {
                Fires(game);
                for (double t = 0; t < 72 - 1e-6; t += piece)
                {
                    Pass(game, piece);
                    if (saves) game.Reload();
                }
                lines = [.. game.Life.Folk.Tells(), .. game.Life.Feelings.Tells(), .. game.Life.Talk.Went(), .. game.Life.Folk.Visitors.Select(one => $"{one}")];
            });
            return lines;
        }
    }

    /// <summary>Somebody has kin on the farms. They hear of it by name, mind it, and come to see how they are.</summary>
    [Fact]
    public void Whose_kin_was_shot_comes_to_see_how_they_are_and_holds_it_against_you() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownLife life = game.Life;
        string hit = life.NameOf(Fires(game).Hit!.Value);
        Visitor? kin = null;
        for (int hours = 0; hours < 72 && kin is null; hours++)
        {
            Pass(game, 1);
            kin = life.Folk.Visitors.FirstOrDefault(one => one.For is not null);
        }
        Assert.Equal(hit, kin?.For);
        string name = TownFolk.NameOf(kin!.Number);
        ActorId who = life.Folk.Find(name)!.Value;
        Assert.Equal(Attitude.Hostile, life.Ledger.Holds(who, life.Player));
        life.BeNear(true, deferred: false);
        game.Player = new(0, 0, 9);
        game.Step(1);
        game.Player = game.Of(who).Feet + System.Numerics.Vector3.UnitX * .8f;
        game.Step();
        Assert.Null(life.Uses.Begin(life.Player, name, "talk"));
        output.WriteLine(life.Heard);
        Assert.Contains($"You shot {hit}. I have nothing to say to you.", life.Heard);
        Assert.Contains($"has come from the farms to see how {hit} is", life.Answer(who));
        foreach (string line in life.Folk.Tells()) output.WriteLine(line);
        // As long as they are there they are somebody.
        Assert.Contains(life.Folk.Rumours.People, one => one.Who == name);
    });

    /// <summary>Within a week and a half more than twenty of them have been somebody. Those who saw nothing of their own are a number again.</summary>
    [Fact]
    public void One_after_another_comes_out_of_the_number_and_goes_back_into_it() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownLife life = game.Life;
        Begins(game);
        HashSet<string> came = [];
        for (int hours = 0; hours < 10 * 24; hours++)
        {
            Pass(game, 1);
            foreach (Visitor one in life.Folk.Visitors) came.Add(TownFolk.NameOf(one.Number));
        }
        output.WriteLine(string.Join(", ", came));
        Assert.True(came.Count >= 20, $"{came.Count} have come.");
        Assert.True(life.Folk.Rumours.People.Count <= 1);
        // Nothing is left of whoever has come and gone.
        Pass(game, 24 - life.Hour + 2);
        Assert.Empty(life.Folk.Visitors);
        Assert.Equal(12, life.People.Count);
        string saved = game.Written();
        Assert.All(came, name => Assert.DoesNotContain(name, saved));
        // Nor does it matter for whoever lives there.
        long began = Stopwatch.GetTimestamp();
        life.Answers.Shoot(life.Player);
        Pass(game, 48);
        output.WriteLine($"a shot and two days after it: {Stopwatch.GetElapsedTime(began).TotalMilliseconds:0.0} ms. A save then: {game.Written().Length / 1024} KB.");
        began = Stopwatch.GetTimestamp();
        string[] tells = [.. life.Folk.Tells()];
        output.WriteLine($"counting who has heard: {Stopwatch.GetElapsedTime(began).TotalMicroseconds:0} µs");
        foreach (string line in tells) output.WriteLine(line);
        Assert.InRange(life.Folk.Rumours.People.Count, 1, 20);
    });

    /// <summary>With the player beside the well they come in by the road, stand about, and walk out again.</summary>
    [Fact]
    public void Near_the_player_they_walk_in_and_out() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        TownLife life = game.Life;
        life.Folk.Comes = true;
        life.PassTo(7.95);
        game.Player = new(3, 0, 9);
        game.Step(20);
        Visitor one = Assert.Single(life.Folk.Visitors);
        ActorId who = life.Folk.Find(TownFolk.NameOf(one.Number))!.Value;
        Assert.InRange(System.Numerics.Vector3.Distance(game.Of(who).Feet, life.WayOut.Feet), 0, 30);
        for (int i = 0; i < 600 && !life.IsAtPlace(who); i++) game.Step(.25);
        Assert.True(life.IsAtPlace(who), "They never come to the well.");
        output.WriteLine(life.Answer(who));
        // Somebody shoots them. They lie there, and stay for it.
        life.Answers.Shoot(null, who);
        game.Reload();
        game.Step(1);
        life = game.Life;
        Assert.Contains(life.People, its => its == who);
        Assert.False(life.Answers.IsUp(who));
        // Somebody has helped them up by noon. They have gone home, tell it there, and don't forget it.
        life.Folk.Comes = true;
        life.PassTo(12.2);
        Assert.DoesNotContain(life.People, its => its == who);
        Assert.Contains(life.Folk.Rumours.People, its => its.Who == TownFolk.NameOf(one.Number));
        Assert.Contains(life.Folk.Tells(), line => line.Contains($"from {TownFolk.NameOf(one.Number)}, since 12:00", StringComparison.Ordinal));
        life.PassTo(16.9);
        game.Step(1);
        Visitor there = life.Folk.Visitors.Last(its => !its.Leaves);
        for (int i = 0; i < 400 && !life.Folk.Visitors.Any(its => its.Number == there.Number && its.Leaves); i++) game.Step(1);
        Assert.Contains(life.Folk.Visitors, its => its.Number == there.Number && its.Leaves);
        // They walk home. A step costs no more memory for that than it did before they came, which is none.
        long least = long.MaxValue;
        for (int i = 0; i < 20; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            life.Folk.Step();
            _ = life.Folk.Rumours.NextAt;
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, least);
        for (int i = 0; i < 600 && life.Folk.Visitors.Any(its => its.Number == there.Number); i++) game.Step(.25);
        Assert.DoesNotContain(life.Folk.Visitors, its => its.Number == there.Number);
        Assert.Equal(Presence.Away, life.Roster.PresenceOf(life.Folk.Find(TownFolk.NameOf(there.Number))!.Value));
    });

    [Fact]
    public void A_save_from_before_anybody_came_goes_on() => TownPlay.Play(OldVillage.Lay(default), game =>
    {
        Begins(game);
        Pass(game, 3);
        game.Reload(text =>
        {
            JsonObject all = JsonNode.Parse(text)!.AsObject();
            Assert.True(all["Life"]!.AsObject().Remove("Folk"));
            return all.ToJsonString();
        });
        Assert.Empty(game.Life.Folk.Visitors);
        Pass(game, 24);
        Assert.Single(game.Life.Folk.Visitors);
    });

    private static void Begins(TownPlay game)
    {
        game.Life.PassTo(10);
        game.Life.BeNear(false, deferred: false);
        game.Life.Folk.Comes = true;
    }

    /// <summary>You fire at ten with everybody about, and are gone a moment later.</summary>
    private static Crossroads.Towns.Shot Fires(TownPlay game)
    {
        TownLife life = game.Life;
        life.Folk.Comes = true;
        life.PassTo(10);
        game.Player = new(0, 0, 9);
        game.Step(1);
        Crossroads.Towns.Shot shot = life.Answers.Shoot(life.Player);
        game.Step(3);
        life.BeNear(false, deferred: false);
        return shot;
    }

    private static void Pass(TownPlay game, double hours)
    {
        game.Life.Folk.Comes = true;
        game.Life.Clock.Begin("waits", hours);
        game.Life.Clock.Pass();
    }
}
