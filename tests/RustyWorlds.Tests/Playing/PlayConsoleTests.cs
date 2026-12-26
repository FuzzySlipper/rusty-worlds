using System.Numerics;
using RustyWorlds.Playing;

namespace RustyWorlds.Tests.Playing;

/// <summary>The console in a window, over a game that is stepped as a window steps it.</summary>
public sealed class PlayConsoleTests
{
    private static readonly Vector3 South = new(0, 0, 6);
    private static readonly ScriptHeading Heading = new("A yard in words", "Worlds 1", "ab12");

    [Fact]
    public void Opening_and_closing_it_moves_nothing_and_gives_back_what_the_player_chose() => Play((game, console) =>
    {
        foreach (bool waits in (bool[])[false, true])
        {
            game.Time.Waits = waits;
            string stood = game.Everything();
            double played = game.Played;
            console.Open();
            Assert.True(console.TakesKeys);
            Assert.False(game.Time.Goes);
            console.Go(10, game.Step);
            Assert.Equal((stood, played), (game.Everything(), game.Played));
            console.Close();
            Assert.Equal((stood, played, waits), (game.Everything(), game.Played, game.Time.Waits));
        }
    });

    /// <summary>A fault is kept for whoever opens the console later, and neither opens it nor ends what goes on.</summary>
    [Fact]
    public void A_fault_is_written_down_and_changes_nothing() => Play((game, console) =>
    {
        console.Warn("The picture never came.");
        Assert.False(console.IsOpen);
        console.Open();
        long line = console.Type("wait 0.5");
        console.Go(5, game.Step);
        console.Warn("Nor did the next.");
        Go(game, console);
        Assert.Null(console.LastAnswer!.Value.Answer.Refused);
        Assert.Equal(line, console.LastAnswer.Value.To);
        Assert.Equal([(EntryKind.Told, "The picture never came."), (EntryKind.Told, "Nor did the next.")],
            console.Since(0).Entries.Where(one => one.Wrong == true).Select(one => (one.Kind, one.Says)));
    });

    /// <summary>A blow the player had begun with a key hangs there as long as the console is open, and goes on with what they type next.</summary>
    [Fact]
    public void Opened_in_the_middle_of_a_blow_it_leaves_the_blow_where_it_is() => Play((game, console) =>
    {
        game.Time.Waits = false;
        console.Go(2, game.Step);
        game.Ask(new("strike", "folk-1"));
        console.Go(5, game.Step);
        Assert.Equal("your blow", game.Time.BusyWith);
        console.Open();
        string stood = game.Everything();
        console.Go(60, game.Step);
        Assert.Equal(stood, game.Everything());
        console.Type("wait 0.1");
        Go(game, console);
        Assert.Null(console.LastAnswer!.Value.Answer.Refused);
        Assert.Null(game.Time.BusyWith);
        Assert.NotEqual(stood, game.Everything());
    }, new(0, 0, 4.8f));

    [Fact]
    public void Closed_it_leaves_the_games_loop_as_it_is_and_looks_at_nothing() => Play((game, console) =>
    {
        game.Time.Waits = false;
        console.Go(10, game.Step);
        Assert.Equal(10, Math.Round(game.Played * 60));
        Assert.Null(((ITypedGame)game).Typist);
        console.Open();
        Assert.NotNull(((ITypedGame)game).Typist);
        console.Close();
        Assert.Null(((ITypedGame)game).Typist);
        console.Go(10, game.Step);
        Assert.Equal(20, Math.Round(game.Played * 60));
    });

    [Fact]
    public void Closed_it_costs_nothing() => Play((_, console) =>
    {
        int went = 0;
        Func<bool> step = () => ++went > 0;
        console.Go(100, step);
        Assert.Equal(0, Memory.Least(5, () =>
        {
            for (int i = 0; i < 100; i++) console.Go(100, step);
        }));
        Assert.Equal(50100, went);
    });

    [Fact]
    public void A_typed_line_is_answered_once_it_is_over_and_then_the_world_stands_again() => Play((game, console) =>
    {
        long number = console.Type("go north 2");
        Assert.Equal("go north 2", console.Since(0).Doing);
        Assert.Null(console.LastAnswer);
        Go(game, console);
        ConsoleEntry answer = Assert.Single(console.Since(number).Entries, entry => entry.Kind == EntryKind.Answer);
        Assert.Equal(number, answer.To);
        Assert.StartsWith("You walk 1.8 m. That is as far as you meant to go.", answer.Says);
        double played = game.Played;
        console.Go(60, game.Step);
        Assert.Equal(played, game.Played);
        Assert.Null(console.Since(0).HeldBy);
    });

    /// <summary>What was typed first ends where the second line came, and the script plays the same again.</summary>
    [Fact]
    public void Another_line_ends_what_goes_on_and_the_script_ends_it_there_too()
    {
        string[] script = [];
        string end = "";
        Play((game, console) =>
        {
            console.Type("go north 3");
            console.Go(37, game.Step);
            // To look or ask for help stops nobody.
            console.Type("look");
            console.Type("help go");
            Assert.True(game.Going.UnderWay);
            console.Type("go east 1");
            Go(game, console);
            console.Type("strike folk-1");
            console.Go(3, game.Step);
            // A blow runs to its end first.
            console.Type("wait 0.5");
            Assert.StartsWith("strike", console.Since(0).Doing);
            Go(game, console);
            (script, end) = ([.. console.Script], game.Everything());
        }, new(1.2f, 0, 4.2f));
        Assert.Equal([Heading.Line, "! by hand 0", "within 0.617 go north 3", "go east 1", "strike folk-1", "wait 0.5"], script);
        YardGame.Play(South, game =>
        {
            game.Yard.Put("folk-1", new(1.2f, 0, 4.2f));
            foreach (string line in script) game.Type(line);
            Assert.Equal(end, game.Everything());
        });
    }

    /// <summary>Whoever typed them waits for an answer to each: to those that hadn't begun at once, and to the blow when it is over.</summary>
    [Theory, InlineData("stop"), InlineData("an empty line"), InlineData("close")]
    public void Stopping_answers_what_had_not_begun_and_lets_a_blow_have_its_own_answer(string how) => Play((game, console) =>
    {
        Vector3 stood = game.Feet;
        console.Type("wait 0.1");
        Go(game, console);
        long blow = console.Type("strike folk-1");
        console.Go(3, game.Step);
        Assert.NotNull(console.Since(0).Busy);
        long[] after = [console.Type("go north 3"), console.Type("wait 0.5")];
        Assert.Empty(Answers());
        if (how == "stop") console.Stop();
        else if (how == "close") console.Close();
        else console.Type("");
        Assert.Equal(after.Select(number => (long?)number), Answers().Where(answer => answer.To != blow).Select(answer => answer.To));
        Assert.All(Answers().Where(answer => answer.To != blow), answer => Assert.Equal(("Not done, and no time has passed: It was stopped before it began.", true), (answer.Says, answer.Wrong)));
        if (how != "close")
        {
            Assert.DoesNotContain(Answers(), answer => answer.To == blow);
            Go(game, console);
        }
        Assert.Single(Answers(), answer => answer.To == blow);
        Assert.Equal(3, Answers().Length);
        Assert.Equal(stood, game.Feet);
        Assert.DoesNotContain(console.Script, line => line is "go north 3" or "wait 0.5");

        ConsoleEntry[] Answers() => [.. console.Since(blow).Entries.Where(entry => entry.Kind == EntryKind.Answer)];
    }, new(0, 0, 4.8f));

    [Fact]
    public void What_happens_is_told_when_it_does_and_not_only_at_the_end() => Play((game, console) =>
    {
        long number = console.Type("wait 2");
        console.Go(30, game.Step);
        game.Yard.All.Add(new Happening(0, 0, "bell") { Who = "folk-1" });
        console.Go(1, game.Step);
        ConsoleState now = console.Since(number);
        Assert.Equal(EntryKind.Told, Assert.Single(now.Entries).Kind);
        Assert.Equal("wait 2", now.Doing);
        Go(game, console);
        // It is in the whole answer as well, for whoever reads only that.
        Assert.Contains(console.LastAnswer!.Value.Answer.Happened, told => told.What == "bell");
        Assert.DoesNotContain(console.Since(now.Last).Entries, entry => entry.Kind == EntryKind.Told);
    }, new(0, 0, 4));

    /// <summary>Whoever plays the script later can tell whether it came out the same, and what was done by hand before it was closed is in it.</summary>
    [Fact]
    public void Closing_it_ends_the_script_with_a_mark_of_the_world() => Play((game, console) =>
    {
        console.Type("wait 0.1");
        Go(game, console);
        console.Close();
        Assert.StartsWith("= ", console.Script[^1]);
        int lines = console.Script.Count;
        console.Open();
        console.Close();
        Assert.Equal(lines, console.Script.Count);
        console.Type("wait 0.2");
        Go(game, console);
        console.AtTheLine = false;
        game.Ask(new("strike", "folk-1"));
        console.Go(60, game.Step);
        console.Close();
        Assert.Equal(["wait 0.2", "! by hand 0.5"], console.Script.Skip(lines).SkipLast(1));
        Assert.StartsWith("= ", console.Script[^1]);
    }, new(0, 0, 4.8f));

    /// <summary>Nobody can look back later at what went on while nobody read, not even at what was in plain view.</summary>
    [Fact]
    public void What_happened_while_it_was_closed_is_not_told() => Play((game, console) =>
    {
        game.Time.Waits = false;
        console.Type("look");
        console.Close();
        game.Yard.All.Add(new Happening(0, 0, "bell") { Who = "folk-1" });
        console.Go(5, game.Step);
        long last = console.Since(0).Last;
        console.Open();
        console.Type("wait 0.1");
        Go(game, console);
        Assert.DoesNotContain(console.Since(last).Entries, entry => entry.Kind == EntryKind.Told);
        Assert.Empty(console.LastAnswer!.Value.Answer.Happened);
    }, new(0, 0, 4));

    [Fact]
    public void Whoever_goes_back_into_the_game_has_the_keys_and_the_script_says_they_played_by_hand() => Play((game, console) =>
    {
        console.Type("wait 0.5");
        Go(game, console);
        console.AtTheLine = false;
        Assert.False(console.TakesKeys);
        // The world only waits now, and goes on for what they do.
        game.Ask(new("strike", "folk-1"));
        console.Go(60, game.Step);
        console.AtTheLine = true;
        console.Type("note he stands there");
        Assert.Equal(["wait 0.5", "! by hand 0.5", "note he stands there"], console.Script.Skip(2));
        // Nothing was done by hand since, so nothing is said of it.
        console.Type("mark");
        Assert.Equal("mark", console.Script[^1]);
        Assert.Equal("note he stands there", console.Script[^2]);
        // A key pressed while a typed line goes on is said too.
        console.Type("wait 1");
        console.Go(5, game.Step);
        console.Touched();
        Go(game, console);
        Assert.Equal(["wait 1", "! by hand 1"], console.Script.Skip(console.Script.Count - 2));
    }, new(0, 0, 4.8f));

    [Fact]
    public void A_developers_command_is_in_the_script_and_whoever_plays_it_is_told()
    {
        string[] script = [];
        Play((game, console) =>
        {
            console.Type("wait 0.1");
            Go(game, console);
            console.Developer("yard.give sword");
            // It only read something, so nothing else is said.
            console.Type("wait 0.2");
            Go(game, console);
            script = [.. console.Script];
            Assert.Contains(console.Since(0).Entries, entry => entry is { Kind: EntryKind.Developer, Says: "yard.give sword" });
            // Given while something goes on, it ends nothing, and the line before it can still be cut short.
            console.Type("go north 2");
            console.Go(12, game.Step);
            console.Developer("yard.see");
            Assert.Equal("go north 2", console.Since(0).Doing);
            console.Type("note enough");
            Assert.Equal(["within 0.2 go north 2", "! developer yard.see", "note enough"], console.Script.Skip(5));
        });
        Assert.Equal(["wait 0.1", "! developer yard.give sword", "wait 0.2"], script.Skip(2));
        ScriptRun run = new(script, Heading);
        YardGame.Play(South, game =>
        {
            while (run.Next() is string line) run.Came(game.Type(line));
            Assert.All(run.Remarks, remark => Assert.False(remark.Wrong));
            Assert.Contains(run.Remarks, remark => remark.Said.StartsWith("line 4: This is no longer a player's game: a developer's command was given here, 'yard.give sword'."));
        });
    }

    /// <summary>From a menu a developer's command opens nothing. The script says all the same that it was given, also when the console is opened only later.</summary>
    [Fact]
    public void A_developers_command_leaves_the_console_shut() => Play((game, console) =>
    {
        console.Developer("yard.give sword");
        Assert.False(console.IsOpen);
        string[] shut = [.. console.Script];
        Assert.Equal(["! developer yard.give sword"], shut.Where(line => line[0] != '#'));
        console.Open();
        Assert.Equal(shut, console.Script);
        console.Type("wait 0.1");
        Go(game, console);
        console.Close();
        console.Developer("yard.see");
        Assert.False(console.IsOpen);
        Assert.Equal(["! developer yard.give sword", "! by hand 0", "wait 0.1", "! developer yard.see"], console.Script.Where(line => line[0] is not ('#' or '=')));
        Assert.Equal(["yard.give sword", "yard.see"], console.Since(0).Entries.Where(entry => entry.Kind == EntryKind.Developer).Select(entry => entry.Says));
    });

    /// <summary>A line can be done as a key does it: at once, with the console shut, and with the same answers.</summary>
    [Fact]
    public void A_line_is_done_as_a_key_would_do_it() => Play((game, console) =>
    {
        game.Time.Waits = false;
        console.Go(2, game.Step);
        Assert.True(console.Do("strike folk-1").Done);
        Assert.Equal((false, "your blow"), (console.IsOpen, game.Time.BusyWith));
        (bool done, string says) = console.Do("dance");
        Assert.Equal((false, game.Ask(new("dance"))!.Why), (done, says));
        Assert.False(console.Do(" ").Done);
    }, new(0, 0, 4.8f));

    /// <summary>Whatever is typed, whole or half, what is offered names nobody the player hasn't noticed, and not that there are more.</summary>
    [Fact]
    public void What_is_offered_gives_away_nobody_the_player_has_not_seen() => Play((game, console) =>
    {
        game.Yard.Put("wolf-1", new(5, 0, -4));
        game.Yard.Put("wolf-9", new(6, 0, -4));
        console.Type("wait 0.1");
        Go(game, console);
        Nobody("wolf");
        // One comes to where it can be seen through the doorway, and goes again. The other is still nobody's business.
        game.Yard.Put("wolf-1", new(0, 0, -4));
        console.Type("wait 0.1");
        Go(game, console);
        Assert.Contains(console.Offers("go w"), offer => offer.Line == "go wolf-1");
        Nobody("wolf-9");
        game.Yard.Put("wolf-1", new(5, 0, -4));
        console.Type("wait 0.1");
        Go(game, console);
        Nobody("wolf-9");
        Offer gone = Assert.Single(console.Offers("strike wo"));
        Assert.Equal(("strike wolf-1", "You don't see wolf-1 now."), (gone.Line, gone.Refused));
        Assert.StartsWith("last seen", gone.Says);

        void Nobody(string name)
        {
            foreach (string whole in (string[])["", "go wolf-9", "strike wolf-9", "look wolf-9", "wolf-9", "within 3 strike wolf-9", "expect wolf-9", "help wolf-9", "dance", "wait 3"])
                for (int length = 0; length <= whole.Length; length++)
                    Assert.All(console.Offers(whole[..length]), offer => Assert.False($"{(length > 0 ? offer.Line.Replace(whole[..length], "") : offer.Line)} {offer.Says} {offer.Refused}".Contains(name), $"'{whole[..length]}' offers {offer}"));
        }
    }, new(0, 0, 4.8f));

    [Theory]
    [InlineData("", "strike folk-1", null)]
    [InlineData("str", "strike folk-1", null)]
    [InlineData("strike f", "strike folk-1", null)]
    [InlineData("strike at the f", "strike folk-1", null)]
    [InlineData("strike folk-2", "strike folk-2", "folk-2 is 3.3 m away, and to strike you have to be within 1.5 m.")]
    [InlineData("folk-1", "strike folk-1", null)]
    [InlineData("go nor", "go north-east", null)]
    [InlineData("go north 1", "go north 1", null)]
    [InlineData("wai", "wait ", null)]
    [InlineData("look fo", "look folk-2", null)]
    [InlineData("help st", "help strike", null)]
    [InlineData("ma", "mark ", null)]
    [InlineData("within 2 strike f", "within 2 strike folk-1", null)]
    public void Whole_lines_are_offered_and_say_why_they_would_be_refused(string typed, string line, string? refused) => Play((game, console) =>
    {
        game.Yard.Put("folk-2", new(3.6f, 0, 6));
        console.Type("wait 0.1");
        Go(game, console);
        string stood = game.Everything();
        Offer offer = Assert.Single(console.Offers(typed), offer => offer.Line == line);
        Assert.Equal(refused, offer.Refused);
        Assert.NotEmpty(offer.Says);
        Assert.Equal(stood, game.Everything());
        Assert.InRange(console.Offers(typed).Count, 1, 12);
    }, new(0, 0, 4.8f));

    /// <summary>One letter is enough for the whole line that can be done here, and the command itself is still there for whoever means something else.</summary>
    [Fact]
    public void What_can_be_done_now_is_offered_before_the_commands() => Play((game, console) =>
    {
        game.Yard.Put("folk-2", new(3.6f, 0, 6));
        console.Type("wait 0.1");
        Go(game, console);
        string[] offered = [.. console.Offers("s").Select(offer => offer.Line)];
        Assert.Equal(["strike folk-1", "strike "], offered[..2]);
        // Whom it can't be done to is there too, but last.
        Assert.Equal("strike folk-2", offered[^1]);
        Assert.Equal(offered.Distinct(), offered);
    }, new(0, 0, 4.8f));

    /// <summary>What was typed waits with the world, and comes out the same as if nothing had loaded.</summary>
    [Fact]
    public void While_ground_loads_no_time_passes_and_the_line_goes_on_afterwards()
    {
        Assert.Equal(After(loads: false), After(loads: true));

        static (string, double) After(bool loads)
        {
            (string, double) end = default;
            Play((game, console) =>
            {
                console.Type("go north 2");
                console.Go(20, game.Step);
                game.Loads = loads;
                double played = game.Played;
                if (loads)
                {
                    for (int i = 0; i < 50; i++) console.Go(3, game.Step);
                    Assert.Equal((played, "go north 2", true), (game.Played, console.Since(0).Doing, console.Since(0).Loads));
                }
                game.Loads = false;
                Go(game, console);
                Assert.Equal(EntryKind.Answer, console.Since(0).Entries[^1].Kind);
                end = (game.Everything(), game.Played);
            });
            return end;
        }
    }

    [Fact]
    public void A_question_the_game_asks_ends_the_line_and_says_so() => Play((game, console) =>
    {
        console.Type("go north 2");
        console.Go(20, game.Step);
        game.Asks = true;
        Go(game, console);
        Assert.Contains("The world is held by a question.", console.Since(0).Entries[^1].Says);
        Assert.Equal("a question", console.Since(0).HeldBy);
        game.Asks = false;
        console.Go(20, game.Step);
        Assert.False(game.Going.UnderWay);
    });

    /// <summary>It goes fast to the command before the last mark and then slowly, rests at each mark, and comes out the same at any pace.</summary>
    [Fact]
    public void A_script_goes_fast_to_the_moment_that_matters_and_rests_at_each_mark()
    {
        string[] script = ["wait 1", "mark", "# a word", "", "wait 1", "go east 1", "note it slid", "mark there", "wait 0.5", "expect folk-1"];
        string quick = "";
        YardGame.Play(South, game =>
        {
            game.Yard.Put("folk-1", new(0, 0, 4.8f));
            foreach (string line in script) game.Type(line);
            quick = game.Everything();
        });
        Play((game, console) =>
        {
            console.Play(script, new ScriptPace { Fast = 30, Then = .25, RestsAtMarks = true });
            Dictionary<int, double> speeds = [];
            List<int> marks = [];
            for (int i = 0; i < 2000 && console.Since(0).Script is { } now; i++)
            {
                if (now.Mark is int mark)
                {
                    // The world stands for the picture, for as long as it takes.
                    double played = game.Played;
                    console.Go(5, game.Step);
                    Assert.Equal((played, $"Mark {mark} is here."), (game.Played, console.Since(0).Script!.Rests));
                    marks.Add(mark);
                    console.GoOn();
                }
                console.Go(1, game.Step);
                if (console.Since(0).Script is { Line: > 0 } on && console.Since(0).Doing is not null)
                {
                    speeds[on.Line] = on.Speed;
                    Assert.Equal(on.Speed < 1 ? on.Speed : 1, game.Time.Speed);
                }
            }
            Assert.Equal([1, 2], marks);
            Assert.Equal(new() { [1] = 30, [5] = 30, [6] = .25, [9] = .25 }, speeds);
            Assert.Equal(quick, game.Everything());
            Assert.Equal("The script is over, and everything was as it says.", console.Since(0).Entries[^1].Says);
            Assert.Equal(1, game.Time.Speed);
        }, new(0, 0, 4.8f));
    }

    [Theory]
    [InlineData("start", .5, .5)]
    [InlineData("end", 9, 9)]
    [InlineData("3", 9, .5)]
    [InlineData("mark 1", .5, .5)]
    public void The_moment_that_matters_can_be_said(string until, double first, double last) => Play((game, console) =>
    {
        console.Play(["wait 1", "mark", "wait 1"], new ScriptPace { Fast = 9, Until = until, Then = .5 });
        console.Go(1, game.Step);
        Assert.Equal(first, console.Since(0).Script!.Speed);
        while (console.Since(0).Script!.Line < 3) console.Go(1, game.Step);
        Assert.Equal(last, console.Since(0).Script!.Speed);
    });

    [Fact]
    public void A_script_rests_at_what_is_not_as_it_says_and_can_go_on() => Play((game, console) =>
    {
        console.Play(["wait 0.1", "expect folk-7", "strike bear", "wait 0.1"], new ScriptPace());
        Go(game, console);
        Assert.Equal((2, 1), (console.Since(0).Script!.Line, console.Since(0).Script!.Wrong));
        Assert.Contains(console.Since(0).Entries, entry => entry is { Kind: EntryKind.Script, Wrong: true } && entry.Says.StartsWith("line 2: expect folk-7"));
        console.GoOn();
        Go(game, console);
        Assert.Equal(3, console.Since(0).Script!.Line);
        console.GoOn();
        Go(game, console);
        Assert.Null(console.Since(0).Script);
        Assert.Equal("The script is over. 2 things weren't as it says.", console.Since(0).Entries[^1].Says);
    });

    /// <summary>Whoever types, stops it, gives a developer's command or closes the console ends the script, and is told where.</summary>
    [Fact]
    public void Whoever_does_anything_themselves_ends_the_script() => Play((game, console) =>
    {
        foreach ((Action act, string why) in ((Action, string)[])[(() => console.Type("wait 0.1"), "you typed something yourself"), (() => console.Type(""), "you stopped it"), (() => console.Developer("yard.see"), "a developer's command was given"), (console.Close, "you stopped it")])
        {
            console.Play(["wait 0.2", "wait 5", "wait 5"], new ScriptPace { Until = "start" });
            for (int i = 0; i < 30; i++) console.Go(1, game.Step);
            Assert.True(console.TakesKeys);
            // To look is not to take over.
            console.Type("look");
            Assert.NotNull(console.Since(0).Script);
            act();
            Assert.Null(console.Since(0).Script);
            Assert.Contains(console.Since(0).Entries, entry => entry.Kind == EntryKind.Script && entry.Says.Contains($"The script ends at line 2, because {why}."));
            Go(game, console);
        }
    });

    [Theory]
    [InlineData(0, 1, null)]
    [InlineData(61, 1, null)]
    [InlineData(5, 2, null)]
    [InlineData(5, 0, null)]
    [InlineData(5, 1, "mark 3")]
    [InlineData(5, 1, "soon")]
    public void A_pace_that_makes_no_sense_is_refused_and_changes_nothing(int fast, double then, string? until) => Play((game, console) =>
    {
        Assert.ThrowsAny<ArgumentException>(() => console.Play(["wait 1", "mark"], new ScriptPace { Fast = fast, Then = then, Until = until }));
        Assert.False(console.IsOpen);
    });

    [Fact]
    public void Its_commands_answer_with_data() => Play((game, console) =>
    {
        ConsoleDebugModule module = new(console);
        Assert.Contains("\"open\":true", module.Open().Message);
        Assert.Equal("{\"number\":1}", module.Type("wait 0.1").Message);
        Assert.False(module.Answer(1, asData: false).Succeeded);
        Go(game, console);
        Assert.StartsWith("(0.1 s went by.)", module.Answer(1, asData: false).Message);
        Assert.StartsWith("{\"asked\":\"wait 0.1\"", module.Answer(1, asData: true).Message);
        Assert.Contains("\"kind\":\"answer\"", module.Since(1).Message);
        Assert.Contains("\"line\":\"strike folk-1\"", module.Offers("str").Message);
        Assert.False(module.Play("wait 1", 5, "mark 9", 1, false).Succeeded);
        Assert.Contains("\"script\":{", module.Play("wait 1\nmark", 5, "", 1, true).Message);
        Assert.DoesNotContain("\"script\":{", module.Stop().Message);
        Assert.StartsWith(Heading.Line, module.Script().Message);
        Assert.Contains("\"atTheLine\":false", module.AtTheLine(false).Message);
        Assert.Contains("\"open\":false", module.Close().Message);
    }, new(0, 0, 4.8f));

    /// <summary>Updates, one step each, until nothing goes on any more or a script rests.</summary>
    private static void Go(YardGame game, PlayConsole console)
    {
        for (int i = 0; i < 3000; i++)
        {
            console.Go(1, game.Step);
            ConsoleState now = console.Since(long.MaxValue);
            if (now.Doing is null && (now.Script is null || now.Script.Rests is not null)) return;
        }
        Assert.Fail("It never ended.");
    }

    private static void Play(Action<YardGame, PlayConsole> play, Vector3? folk = null) => YardGame.Play(South, game =>
    {
        if (folk is Vector3 at) game.Yard.Put("folk-1", at);
        play(game, new PlayConsole(game, Heading));
    });
}
