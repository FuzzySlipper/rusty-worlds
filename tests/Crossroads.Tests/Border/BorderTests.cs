using System.Numerics;
using Crossroads.Border;
using RustyWorlds.Actors;

namespace Crossroads.Tests.Border;

/// <summary>The four small cases of a fight half near and half far, without any chance in them (#12806).</summary>
public sealed class BorderTests
{
    private static readonly Fighter Red = new("Red", "red", -.8f, 0, "sword", "Blue"), Blue = new("Blue", "blue", .8f, 0, "sword", "Red", .25);

    /// <summary>1. The player steps over the border and back at every step of a swing, and it makes no difference to anybody.</summary>
    [Fact]
    public void One_pair_and_the_player_comes_and_goes_at_every_step()
    {
        string[] unseen = BorderPlay.Run([Red, Blue], new(), play => play.To(4));
        Assert.Contains("0.4000 Red hits Blue", unseen);
        Assert.Contains("0.6500 Blue hits Red", unseen);
        for (int step = 0; step < 30; step++)
            foreach (int stays in (int[])[1, 7])
                BorderPlay.Run([Red, Blue], new(), play =>
                {
                    while (play.Now < 3.999)
                    {
                        play.Feet = play.Steps >= step && play.Steps < step + stays ? BorderPlay.There : BorderPlay.Away;
                        play.Step();
                    }
                }, unseen, ways: step % 3 == 0 ? Way.All : [new(true, true, true)]);
    }

    /// <summary>The player stands where one of them is near enough and the other isn't, and goes a step to and fro there. Both come, or neither.</summary>
    [Fact]
    public void The_border_does_not_run_through_a_pair()
    {
        string[] unseen = BorderPlay.Run([Red, Blue], new(), play => play.To(4));
        BorderPlay.Run([Red, Blue], new(), play =>
        {
            while (play.Now < 3.999)
            {
                play.Feet = new(play.Steps / 4 % 2 == 0 ? 12 : 13.5f, 0, 0);
                play.Step();
                if (play.Steps % 8 == 1) Assert.True(play.Fight.IsNear(play.Fight.Of("Blue")) || play.Fight.Bouts.Any(bout => bout.Stroke?.Blade is not null));
            }
        }, unseen);
    }

    /// <summary>The same while the player walks up to them, so that the ground may be there before they are, or not.</summary>
    [Fact]
    public void The_player_walks_up_and_slow_ground_decides_nothing() =>
        BorderPlay.Run([Red, Blue], new() { Counts = (_, _) => false }, play =>
        {
            while (play.Now < 3.999)
            {
                play.Feet = new Vector3(0, 0, MathF.Max(3, 40 - 14 * (float)play.Now));
                play.Step();
            }
        });

    /// <summary>The same while hours pass, in one go, in pieces, and with the player beside them or not.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_pair_and_hours_pass(bool near)
    {
        Fighter[] two = [Red, Blue];
        string[] whole = Rests(double.PositiveInfinity, null);
        Rests(.37, whole);
        Rests(1.1, whole);

        string[] Rests(double pieces, string[]? @as) => BorderPlay.Run(two, new() { Counts = (_, at) => at == "Red" }, play =>
        {
            if (near) play.Feet = BorderPlay.There;
            play.To(.3);
            play.Rest(1.9, pieces);
            play.To(6);
        }, @as);
    }

    /// <summary>2. Red and Blue fight, and Green's thrust at Red is under way as they come near. There is room for two.</summary>
    [Fact]
    public void A_third_whose_thrust_is_under_way_as_two_come_near()
    {
        Fighter green = new("Green", "blue", -.8f, 2.2f, "thrust", "Red");
        for (int step = 0; step < 36; step++)
        {
            double came = double.NaN;
            string[] all = BorderPlay.Run([Red with { Attack = "maul" }, Blue, green], new() { Room = 2 }, play =>
            {
                came = double.NaN;
                while (play.Now < 2.4)
                {
                    if (play.Steps == step) play.Feet = new(0, 0, -3);
                    play.Step();
                    if (play.Steps > step && double.IsNaN(came) && play.Fight.IsNear(play.Fight.Of("Red"))) came = play.Now;
                    Assert.True(play.Fight.Roster.Here.Count <= 3, "There is room for two.");
                }
            }, ways: step % 3 == 0 ? Way.All : [new(), new(true, true, true)]);
            Assert.True(came - step * BorderPlay.Seconds <= 1, $"Begun at step {step}, they came after {came - step * BorderPlay.Seconds} s.\n{string.Join('\n', all)}");
        }
    }

    /// <summary>
    /// The same three, with room for two. The player walks round them, so that now the pair is nearest and now the third, also while a
    /// blade of the pair is on its way and they can't leave. Then the third has to wait, however near he is.
    /// </summary>
    [Fact]
    public void Whoever_comes_nearest_waits_while_those_who_are_near_cannot_leave()
    {
        Fighter[] three = [Red, Blue, new("Green", "blue", -.8f, 2.2f, "thrust", "Red")];
        for (int step = 9; step < 40; step++)
            BorderPlay.Run(three, new() { Room = 2 }, play =>
            {
                while (play.Now < 2.2)
                {
                    play.Feet = play.Steps < 9 ? BorderPlay.Away : play.Steps < step ? new(0, 0, -3) : BorderPlay.There;
                    play.Step();
                }
            }, ways: step % 5 == 1 ? Way.All : [new(), new(true, true, true)]);
    }

    /// <summary>3. A blow has missed far away, and the player comes while the blade would still be on its way. It gets no second chance.</summary>
    [Fact]
    public void A_blow_that_has_missed_far_away_stays_a_miss()
    {
        // The rule lets Red miss. The blade would meet Blue.
        string[] all = BorderPlay.Run([Red, Blue with { Attack = null }], new() { Counts = (_, _) => false }, play =>
        {
            play.To(.42);
            play.Feet = BorderPlay.There;
            play.Step();
            play.SaveAndLoad();
            Assert.False(play.Fight.IsNear(play.Fight.Of("Blue")));
            play.To(.6);
            Assert.True(play.Fight.IsNear(play.Fight.Of("Blue")));
            play.To(1.5);
        });
        Assert.Equal(["0.0000 Red begins Blue", "0.4000 Red falls Blue", "0.5500 Red misses", "0.9500 Red begins Blue", "1.3500 Red falls Blue", "1.3500 Red hits Blue"], all);
    }

    /// <summary>3. A maul has met one of two. It is saved then, and the second steps in: he is met too, and the first isn't met again.</summary>
    [Fact]
    public void A_maul_that_has_met_one_meets_the_other_after_loading()
    {
        Fighter maul = new("Red", "red", 0, 0, "maul", "Blue"), blue = new("Blue", "blue", 0, 1.6f), grey = new("Grey", "blue", 5, 1.4f);
        string[] all = BorderPlay.Run([maul, blue, grey], new(), play =>
        {
            play.Feet = new(0, 0, -3);
            play.To(.64);
            play.SaveAndLoad();
            play.Fight.Walk("Grey", .9f, 1.4f);
            play.Step();
            play.SaveAndLoad();
            play.To(1.3);
        });
        Assert.Equal(1, all.Count(one => one.EndsWith("Red hits Blue", StringComparison.Ordinal)));
        Assert.Equal(1, all.Count(one => one.EndsWith("Red hits Grey", StringComparison.Ordinal)));
    }

    /// <summary>4. A shot from far away whose shooter is killed while it is in the air. Somebody near the player steps into its way, or nobody does.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_shot_outlives_its_shooter_and_meets_whoever_steps_into_its_way(bool steps)
    {
        Fighter gunner = new("Gunner", "red", -40, 0, "gun", "Blue"), blue = new("Blue", "blue", 20, 0), grey = new("Grey", "blue", 0, 2);
        string[] all = BorderPlay.Run([gunner, blue, grey], new(), play =>
        {
            play.Feet = BorderPlay.There;
            play.To(1);
            Assert.False(play.Fight.IsNear(play.Fight.Of("Gunner")));
            play.Fight.Harm.Hurt(play.Fight.Of("Gunner"), RustyWorlds.Actors.Blow.Everything("a fall"));
            play.To(1.5);
            if (steps) play.Fight.Walk("Grey", 0, 0);
            play.To(5);
        });
        Assert.Equal(1, all.Count(one => one.Contains(steps ? "Gunner hits Grey" : "Gunner hits Blue")));
        Assert.Equal(1, all.Count(one => one.Contains("hits")));
    }

    /// <summary>It takes the ball two seconds to where Grey steps into its way. Until then it meets Grey, and after that it has gone past.</summary>
    [Fact]
    public void Whoever_steps_into_the_way_of_a_shot_too_late_is_not_met()
    {
        Fighter gunner = new("Gunner", "red", -40, 0, "gun", "Blue"), blue = new("Blue", "blue", 20, 0), grey = new("Grey", "blue", 0, 2);
        for (double at = 2.2; at < 2.8; at += BorderPlay.Seconds)
        {
            string[] all = BorderPlay.Run([gunner, blue, grey], new(), play =>
            {
                play.Feet = BorderPlay.There;
                play.To(at);
                play.Fight.Walk("Grey", 0, 0);
                play.To(3.6);
            }, ways: [new(), new(true, true, true)]);
            Assert.Contains(all, one => one.EndsWith(at < 2.48 ? "Gunner hits Grey" : at > 2.52 ? "Gunner hits Blue" : "", StringComparison.Ordinal));
            Assert.Equal(1, all.Count(one => one.Contains("hits")));
        }
    }

    /// <summary>The hours are over while a ball fired in them is in the air. Grey stands where it has gone past already, and it goes on from where it is.</summary>
    [Fact]
    public void A_shot_goes_on_from_where_it_is_when_hours_are_over()
    {
        Fighter gunner = new("Gunner", "red", -40, 0, "gun", "Blue"), blue = new("Blue", "blue", 20, 0), grey = new("Grey", "blue", 0, 0);
        foreach ((double hours, string who) in new[] { (5.2, "Grey"), (6.8, "Blue") })
            foreach (double pieces in new[] { double.PositiveInfinity, .7 })
            {
                string[] all = BorderPlay.Run([gunner with { Begins = 4 }, blue, grey], new(), play =>
                {
                    play.Feet = BorderPlay.There;
                    play.Step();
                    play.Rest(hours, pieces);
                    Assert.Single(play.Fight.Balls);
                    play.To(7.6);
                });
                Assert.Equal([who], all.Where(one => one.Contains("Gunner hits")).Select(one => one[^4..]));
            }
    }

    // No rule is ever asked about the player.
    private static readonly BorderRules NeverYou = new() { Counts = (_, at) => at != "you" ? true : throw new InvalidOperationException("A rule was asked about the player.") };

    /// <summary>
    /// Somebody's blow at the player is under way, and at every step of it they ride away. He stays near until it is over and then goes
    /// far. It falls at its moment, and hits them only if they are there while the blade is on its way, which is from 0.5 to 0.65 seconds.
    /// </summary>
    [Fact]
    public void A_blow_at_the_player_falls_at_its_moment_and_misses_whoever_has_ridden_away()
    {
        Vector3 before = new(0, 0, 1.5f);
        for (int step = 4; step < 24; step++)
            foreach (int gone in (int[])[100, 5])
            {
                bool there = false;
                string[] all = BorderPlay.Run([Red with { X = 0, Against = "you", Begins = .1 }], NeverYou, play =>
                {
                    while (play.Now < .85)
                    {
                        play.Feet = play.Steps >= step && play.Steps < step + gone ? BorderPlay.Away : before;
                        play.Step();
                        bool over = play.Fight.Bouts[0].Stroke is null;
                        there |= play.Feet == before && play.Fight.Bouts[0].Stroke?.Blade is not null;
                        if (play.Steps > step) Assert.True(play.Fight.IsNear(play.Fight.Of("Red")) == (!over || play.Feet == before), $"Gone at {step} for {gone}, at {play.Now}.");
                    }
                });
                if (step <= 14 && step + gone > 21) Assert.False(there);
                if (step > 16 || step + gone <= 14) Assert.True(there);
                Assert.Equal(there ? 1 : 0, all.Count(one => one.EndsWith("Red hits you", StringComparison.Ordinal)));
                Assert.Contains("0.5000 Red falls you", all);
            }
    }

    /// <summary>The same with a shot, from beside the player and from far away. It goes where they stood when he aimed, and whoever has ridden away isn't there.</summary>
    [Theory]
    [InlineData(-8, true)]
    [InlineData(-8, false)]
    [InlineData(-40, true)]
    [InlineData(-40, false)]
    public void A_shot_at_the_player_goes_where_they_stood(float x, bool rides)
    {
        string[] all = BorderPlay.Run([new("Gunner", "red", x, 0, "gun", "you", .1)], NeverYou, play =>
        {
            play.Feet = new(0, 0, 0);
            play.To(.3);
            if (rides) play.Feet = BorderPlay.Away;
            Assert.Equal(x == -8, play.Fight.IsNear(play.Fight.Of("Gunner")));
            play.To(.55);
            Assert.Equal(x == -8, play.Fight.IsNear(play.Fight.Of("Gunner")));
            play.To(3);
            Assert.Equal(x == -8 && !rides, play.Fight.IsNear(play.Fight.Of("Gunner")));
        });
        Assert.EndsWith(rides ? "Gunner goes wide" : "Gunner hits you", all[^1]);
    }

    /// <summary>Red strikes at the player and Blue at Red, when the player rides away. Blue is bound to Red and stays as long as he does.</summary>
    [Fact]
    public void Whoever_strikes_at_the_players_opponent_stays_with_him()
    {
        for (int step = 2; step < 40; step++)
            BorderPlay.Run([Red with { Against = "you", Attack = "maul" }, Blue], NeverYou, play =>
            {
                while (play.Now < 3)
                {
                    play.Feet = play.Steps >= step ? BorderPlay.Away : new(-.8f, 0, 1.5f);
                    play.Step();
                }
            }, ways: step % 3 == 0 ? Way.All : [new(), new(true, true, true)]);
    }

    /// <summary>Hours pass beside somebody who goes for the player. What is under way at them ends before that, nothing begins at them meanwhile, and no rule is asked.</summary>
    [Fact]
    public void While_hours_pass_nobody_strikes_at_the_player()
    {
        string[] all = BorderPlay.Run([Red with { Against = "you", Begins = .1 }, new("Gunner", "red", -40, 0, "gun", "you", .1)], NeverYou, play =>
        {
            play.Feet = new(-.8f, 0, 1.5f);
            play.To(.2);
            play.Rest(20, 3.3);
            play.Step();
        });
        Assert.Equal(2, all.Count(one => one.Contains("begins you") && double.Parse(one[..6], System.Globalization.CultureInfo.InvariantCulture) < 3));
        Assert.Equal(2, all.Count(one => one.Contains("hits you")));
    }

    /// <summary>Two blows at one moment both fall, near and far.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Two_can_kill_each_other(bool near)
    {
        string[] all = BorderPlay.Run([Red with { Attack = "maul" }, Blue with { Attack = "maul", Begins = 0 }], new(), play =>
        {
            if (near) play.Feet = BorderPlay.There;
            play.To(4);
        });
        Assert.Contains("2.0000 Red dies", all);
        Assert.Contains("2.0000 Blue dies", all);
    }

    /// <summary>In an unseen far fight with a save before the lethal hit, a protected fighter goes down while an unprotected one dies (#13158).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Protected_fighter_in_an_unseen_far_fight_goes_down_across_a_save_and_others_die(bool safe)
    {
        BorderPlay.OnAField((engine, session) =>
        {
            BorderPlay play = new(engine, session, [Red with { Attack = "maul" }, Blue with { Attack = null }], new(), new());
            ActorId red = play.Fight.Of("Red"), blue = play.Fight.Of("Blue");
            if (safe) play.Fight.Ledger.Protect(blue, true);

            // Both fighters stay away; hit 1 lands at 0.6 s (6 of 10 health), before the lethal hit at 2.0 s.
            play.To(1.0);
            Assert.False(play.Fight.IsNear(red));
            Assert.False(play.Fight.IsNear(blue));
            Assert.Equal(Fate.Alive, play.Fight.Ledger.FateOf(blue));

            // Save and reload mid-fight before the lethal hit lands.
            play.SaveAndLoad();
            play.To(2.5);
            Assert.False(play.Fight.IsNear(red));
            Assert.False(play.Fight.IsNear(blue));
            Assert.Equal(safe ? Fate.Down : Fate.Dead, play.Fight.Ledger.FateOf(blue));

            // Reload again afterwards, heal, and confirm only KillOnPurpose kills the protected fighter.
            play.SaveAndLoad();
            Assert.Equal(safe ? Fate.Down : Fate.Dead, play.Fight.Ledger.FateOf(blue));
            Assert.Equal(safe ? Fate.Alive : Fate.Dead, play.Fight.Harm.Heal(blue, 5, "salve").Is);
            Assert.Equal(safe, play.Fight.Harm.KillOnPurpose(blue, "the story").Died);
            Assert.Equal((Fate.Dead, Fate.Dead), (play.Fight.Ledger.FateOf(blue), play.Fight.Harm.Heal(blue, 5, "salve").Is));
        });
    }
}
