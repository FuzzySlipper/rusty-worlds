using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using RustyWorlds.Playing;

namespace RustyWorlds.Tests.Playing;

public sealed class TypistTests
{
    private static readonly Vector3 South = new(0, 0, 6);

    /// <summary>A game whose ground loads as they walk has to go back to the Engine in between. The answer is the same.</summary>
    [Fact]
    public void A_line_can_be_done_a_few_steps_at_a_time()
    {
        (string? Came, double Took, string World) atOnce = default, bitByBit = default;
        YardGame.Play(South, game => atOnce = Of(game.Type("go north 5"), game));
        YardGame.Play(South, game =>
        {
            game.Typist.Begin("go north 5");
            int times = 0;
            for (; game.Typist.UnderWay; times++)
            {
                double before = game.Played;
                // In the middle of it something loads, and that takes no time in play.
                game.Loads = times == 3;
                game.Typist.Go(7, () => !game.Loads && game.Step());
                Assert.InRange(game.Played - before, 0, 7.01 * YardGame.Seconds);
                if (game.Loads) Assert.Equal((before, true), (game.Played, game.Typist.UnderWay));
            }
            Assert.InRange(times, 10, 20);
            bitByBit = Of(game.Typist.Answer(), game);
        });
        Assert.Equal(atOnce, bitByBit);

        static (string?, double, string) Of(Answer answer, YardGame game) => (answer.Came, answer.Took, game.Everything());
    }

    /// <summary>They have never seen it, so nothing is said of when they did.</summary>
    [Fact]
    public void What_is_on_a_map_is_told_of_among_what_is_out_of_view_and_can_be_gone_to() => YardGame.Play(South, game =>
    {
        game.Yard.Put("well", new(5, 0, -4), new(.5f, .5f), ThingKind.Place);
        game.Yard.Things[^1] = game.Yard.Things[^1] with { OnMap = true };
        Answer answer = game.Type("look");
        Shown well = Assert.Single(answer.Now.Knows);
        Assert.Equal(("well", true, null), (well.Name, well.OnMap, well.Ago));
        Assert.Contains("Out of view: well 11 m north-east.", AnswerWords.Of(answer));
        Assert.False(game.Type("expect well seen").Holds);
        Assert.EndsWith("You are at well.", game.Type("go well").Came);
        Assert.True(game.Type("expect well seen").Holds);
    });

    [Fact]
    public void Someone_hostile_stops_a_command_when_they_come_into_view_and_not_because_they_are_still_there() => YardGame.Play(South, game =>
    {
        game.Yard.Put("wolf-1", new(5, 0, -4));
        Assert.Empty(game.Type("wait 0.5").New);
        // It comes to where it can be seen through the doorway.
        game.Each = played => Wolf(game, new(MathF.Max(0, 5 - 4 * (float)(played - .5)), 0, -4));
        Answer first = game.Type("go north 5");
        Assert.Equal((AlertKind.Hostile, "wolf-1", true), (first.New.Single().Kind, first.New.Single().Who, first.CutShort));
        Assert.InRange(first.Took, .1, 1.4);
        Answer on = game.Type("wait 3");
        Assert.Empty(on.New);
        Assert.Equal((3, false), (on.Took, on.CutShort));
        Assert.Contains(on.Now.Sees, one => one is { Name: "wolf-1", Hostile: true });
    });

    [Theory]
    [InlineData(1, 0)]
    [InlineData(7, 1)]
    public void Only_after_a_while_out_of_view_is_someone_hostile_new_again(double hidden, int times) => YardGame.Play(South, game =>
    {
        Wolf(game, new(0, 0, -4));
        game.Type("wait 0.1");
        double from = game.Played;
        game.Each = played => Wolf(game, new(played - from < hidden ? 5 : 0, 0, -4));
        Assert.Equal(times, game.Type("wait 9").New.Count);
    });

    [Fact]
    public void Someone_who_turns_hostile_in_view_is_new() => YardGame.Play(South, game =>
    {
        game.Yard.Put("keeper", new(3, 0, 5));
        game.Type("wait 0.1");
        game.Each = _ => Wolf(game, new(3, 0, 5), "keeper");
        Assert.Equal("keeper turns against you.", game.Type("wait 2").New.Single().Said);
    });

    [Fact]
    public void Each_attack_on_the_player_stops_a_command_when_it_begins_and_again_when_it_hurts() => YardGame.Play(South, game =>
    {
        Wolf(game, new(1, 0, 5));
        game.Type("wait 0.1");
        double from = game.Played;
        // It draws back from the second second, for a third of one, and then every second again.
        game.Each = played =>
        {
            double at = (played - from) % 1;
            Wolf(game, new(1, 0, 5), attacks: played - from > 1 && at < .3);
            if (played - from > 1 && at is >= .3 and < .3 + YardGame.Seconds) game.Yard.All.Add(new Happening(0, 0, "bite") { Who = "player", By = "wolf-1", Hurts = true });
        };
        Assert.Equal([AlertKind.Attack, AlertKind.Hurt, AlertKind.Attack, AlertKind.Hurt], Enumerable.Range(0, 4).Select(_ => game.Type("wait 5").New.Single().Kind));
        Assert.InRange(game.Played - from, 2.25, 2.4);
    });

    [Fact]
    public void Someone_who_comes_within_reach_is_new_and_someone_the_player_walks_up_to_is_not() => YardGame.Play(South, game =>
    {
        game.Yard.Put("folk-1", new(0, 0, 4.5f));
        game.Yard.Put("folk-2", new(5, 0, 6));
        game.Type("wait 0.1");
        Assert.Empty(game.Type("go north 5").New);
        game.Type("go south");
        double from = game.Played;
        game.Each = played => game.Yard.Put("folk-2", new(MathF.Max(1, 5 - (float)(played - from)), 0, game.Feet.Z));
        Answer answer = game.Type("wait 9");
        Assert.Equal((AlertKind.WithinReach, "folk-2"), (answer.New.Single().Kind, answer.New.Single().Who));
        Assert.Empty(game.Type("wait 9").New);
    });

    /// <summary>A question holds the world, so the command is over. Half a minute is as long as one goes on, unless it was told how long.</summary>
    [Fact]
    public void A_question_and_half_a_minute_end_a_command() => YardGame.Play(South, game =>
    {
        double from = game.Played;
        game.Each = played => game.Asks = played - from is > 1 and < 1.05;
        Answer held = game.Type("wait 5");
        Assert.Equal((AlertKind.Held, true), (held.New.Single().Kind, held.CutShort));
        Assert.Equal("a question", held.Now.HeldBy);
        game.Asks = false;
        game.Each = _ => { };
        Answer alone = game.Type("wait");
        Assert.Equal((AlertKind.LongEnough, 30.0), (alone.New.Single().Kind, Math.Round(alone.Took, 1)));
        Answer told = game.Type("wait 45");
        Assert.Equal((0, 45.0), (told.New.Count, Math.Round(told.Took, 1)));
    });

    /// <summary>While a blow is under way there is nothing the player could do, so the answer waits until it is over.</summary>
    [Fact]
    public void What_is_new_during_a_blow_is_told_once_it_is_over() => YardGame.Play(South, game =>
    {
        game.Yard.Put("folk-1", new(0, 0, 4.8f));
        game.Type("wait 0.1");
        game.Each = _ => Wolf(game, new(4, 0, 5));
        Answer answer = game.Type("strike folk-1");
        Assert.Equal((AlertKind.Hostile, false), (answer.New.Single().Kind, answer.CutShort));
        Assert.InRange(answer.Took, .49, .52);
        Assert.Equal(0, game.Stopped);
        Assert.Null(answer.Now.Busy);
    });

    [Theory]
    [InlineData("dance", RefusalKind.NoSuchCommand)]
    [InlineData("strike bear", RefusalKind.NothingByThatName)]
    [InlineData("strike folk", RefusalKind.WhichOne)]
    [InlineData("strike folk-2", RefusalKind.TooFar)]
    [InlineData("look bear", RefusalKind.NothingByThatName)]
    [InlineData("look folk", RefusalKind.WhichOne)]
    [InlineData("map 3", RefusalKind.NoSuchCommand)]
    [InlineData("note", RefusalKind.NoSuchCommand)]
    public void A_refusal_takes_no_time_and_is_a_comment_in_the_script_at_most(string line, RefusalKind kind) => YardGame.Play(South, game =>
    {
        game.Yard.Put("folk-1", new(0, 0, 4.8f));
        game.Yard.Put("folk-2", new(4, 0, 4.8f));
        game.Type("wait 0.1");
        string stood = game.Everything();
        double played = game.Played;
        Answer answer = game.Type(line);
        Assert.Equal((kind, 0.0, played, stood), (answer.Refused!.Kind, answer.Took, game.Played, game.Everything()));
        Assert.StartsWith("Not done, and no time has passed: ", AnswerWords.Of(answer));
        Assert.All(game.Typist.Script.Skip(1), said => Assert.StartsWith("# ", said));
    });

    [Fact]
    public void The_game_writes_itself_down_with_its_notes_and_not_what_was_only_looked_at() => YardGame.Play(South, game =>
    {
        game.Yard.Put("folk-1", new(0, 0, 4.8f));
        foreach (string line in (string[])["wait 0.1", "look", "look folk-1", "map", "help", "  go   north 2", "note folk-1 stood in the way", "mark", "expect folk-1", "expect folk-1 not here", "strike bear"]) game.Type(line);
        Assert.Equal(["wait 0.1", "go   north 2", "note folk-1 stood in the way", "mark", "expect folk-1", "expect folk-1 not here", "# strike bear: You know of no 'bear' here."], game.Typist.Script);
    });

    [Fact]
    public void Marks_find_the_first_command_after_which_two_games_differ()
    {
        string[] first = [], second = [];
        YardGame.Play(South, game => first = Lines(game, 2));
        YardGame.Play(South, game => second = Lines(game, 2));
        Assert.Equal(first, second);
        Assert.Equal(3, first.Count(line => line.StartsWith("= ")));
        YardGame.Play(South, game =>
        {
            Answer[] answers = [.. first.Select(line => game.Type(line == "go west 2" ? "go west 1" : line))];
            Assert.Equal([true, false, false], answers.Where(answer => answer.Asked[0] == '=').Select(answer => answer.Holds!.Value));
        });

        static string[] Lines(YardGame game, int west)
        {
            game.Typist.Marks = true;
            foreach (string line in (string[])["go north 2", $"go west {west}", "map", "wait 1"]) game.Type(line);
            return [.. game.Typist.Script];
        }
    }

    [Theory]
    [InlineData("folk-1", true)]
    [InlineData("not folk-1", false)]
    [InlineData("folk-1 hostile", false)]
    [InlineData("wolf-1", false)]
    [InlineData("not wolf-1", true)]
    [InlineData("told bell", true)]
    [InlineData("told a crash", false)]
    [InlineData("not told a crash", true)]
    [InlineData("came as far as you meant", true)]
    [InlineData("came stuck", false)]
    [InlineData("nothing-of-the-kind", false)]
    public void What_is_expected_is_held_against_what_the_player_knows(string expected, bool so) => YardGame.Play(South, game =>
    {
        game.Yard.Put("folk-1", new(3, 0, 4.8f));
        Wolf(game, new(5, 0, -4));
        game.Yard.All.Add(new Happening(0, 0, "bell"));
        game.Type("go west 1");
        // To look about or be refused something changes nothing of what came of the last command.
        game.Type("look");
        game.Type("dance");
        Answer answer = game.Type($"expect {expected}");
        Assert.Equal((so, 0.0), (answer.Holds, answer.Took));
        Assert.StartsWith(so ? "As expected: " : "Not as expected: ", AnswerWords.Of(answer));
    });

    /// <summary>The words come from an answer that has been nothing but text on the way, so they have nothing that the data hasn't.</summary>
    [Fact]
    public void The_words_are_made_from_the_data_alone() => YardGame.Play(South, game =>
    {
        JsonSerializerOptions plain = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };
        game.Yard.Put("keeper", new(3, 0, 4.8f));
        game.Each = played => Wolf(game, new(MathF.Max(0, 5 - 4 * (float)played), 0, -4));
        foreach (string line in (string[])["wait 9", "look", "look wolf", "map", "help", "strike wolf-1", "dance", "expect wolf-1", "go north 3", "mark"])
        {
            Answer answer = game.Type(line);
            string json = AnswerWords.Json(answer);
            Assert.DoesNotContain('\n', json);
            Assert.Equal(AnswerWords.Of(answer), AnswerWords.Of(JsonSerializer.Deserialize<Answer>(json, plain)!));
        }
    });

    /// <summary>What can be typed about keys is tried in Crossroads, which has some.</summary>
    [Fact]
    public void A_game_that_shows_no_keys_has_no_command_for_them() => YardGame.Play(South, game =>
    {
        Refusal refused = game.Type("keys strike t").Refused!;
        Assert.Equal(RefusalKind.NoSuchCommand, refused.Kind);
        Assert.Contains("help", refused.Meant);
        Assert.DoesNotContain("keys", refused.Meant);
        Answer help = game.Type("help");
        Assert.DoesNotContain(help.Commands!, one => one.Form.StartsWith("keys", StringComparison.Ordinal) || one.Keys is not null);
    });

    /// <summary>Whoever is taken elsewhere in the middle of a walk has not walked there, and nobody there has come up to them.</summary>
    [Fact]
    public void A_walk_ends_when_they_are_carried_off() => YardGame.Play(South, game =>
    {
        game.Yard.Put("keeper", new(1000.8f, 0, 2.4f));
        bool gone = false;
        game.Each = played =>
        {
            if (gone || played < .5) return;
            gone = true;
            game.Carry(new(1000, 0, 0));
        };
        Answer answer = game.Type("go north 5");
        Assert.True(gone);
        Assert.Equal("You were taken somewhere else before that was done.", answer.Came);
        Assert.DoesNotContain(answer.New, one => one.Kind == AlertKind.WithinReach);
        Assert.Equal("keeper", Assert.Single(answer.Now.Sees).Name);
        Assert.EndsWith("as far as you meant to go.", game.Type("go south 1").Came);
    });

    /// <summary>A saved game is still loading when they sit down to it. There is nothing to see and no map until it stands.</summary>
    [Fact]
    public void They_see_nothing_before_there_is_ground() => YardGame.Play(South, game =>
    {
        game.Yard.Put("keeper", South + new Vector3(1, 0, -2));
        game.Loads = true;
        Answer nothing = game.Type("map");
        Assert.Null(nothing.Map);
        Assert.Empty(nothing.Now.Sees);
        game.Loads = false;
        Answer there = game.Type("map");
        Assert.Equal("keeper", Assert.Single(there.Map!.Names).Value);
        Assert.Empty(there.New);
        Assert.Single(game.Type("look").Now.Sees);
    });

    /// <summary>In a world that waits no step is made once they are there, and they see where they are all the same.</summary>
    [Fact]
    public void They_look_about_where_they_are_set_down_before_any_step() => YardGame.Play(South, game =>
    {
        Assert.Empty(game.Type("look").Now.Sees);
        game.Loads = true;
        int updates = 0;
        Answer answer = game.Typist.Do("go north 5", () =>
        {
            if (++updates < 10) return false;
            game.Loads = false;
            game.Yard.Put("well", new(1002, 0, 1), new(.5f, 1), ThingKind.Something);
            game.Carry(new(1000, 0, 0));
            return false;
        });
        Assert.Equal((10, 0d, "well"), (updates, game.Played, Assert.Single(answer.Now.Sees).Name));
        Assert.Equal("You were taken somewhere else before that was done.", answer.Came);
        Assert.Equal("well", Assert.Single(game.Type("map").Map!.Names).Value);
    });

    [Fact]
    public void Nobody_behind_the_wall_is_in_any_answer() => YardGame.Play(new(5, 0, 6), game =>
    {
        Wolf(game, new(5, 0, -4));
        foreach (string line in (string[])["wait 1", "look", "map", "help", "look wolf-1", "strike wolf-1", "go wolf-1", "expect wolf-1"])
        {
            Answer answer = game.Type(line);
            Assert.DoesNotContain("wolf", AnswerWords.Json(answer with { Asked = "", Refused = null, Came = null }));
            // Nor does a refusal say more than that they know of no such thing.
            if (answer.Refused is Refusal refused) Assert.Equal("You know of no 'wolf-1' here.", refused.Why);
        }
    });

    private static void Wolf(YardGame game, Vector3 feet, string name = "wolf-1", bool attacks = false)
    {
        game.Yard.Things.RemoveAll(thing => thing.Name == name);
        game.Yard.Things.Add(new Thing(name, ThingKind.Someone, feet, Walking.Bed.Person) { Hostile = true, Attacks = attacks });
    }
}
