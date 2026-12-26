using System.Numerics;
using System.Text.Json.Nodes;
using Rusty.Engine.Debugging;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Tests.Actors;

namespace RustyWorlds.Tests.Developing;

/// <summary>One answer to who somebody is, where, what they are doing and why, near or far.</summary>
public sealed class InspectorTests
{
    private readonly Hamlet game;
    private readonly Dictionary<ActorId, string> names = [];
    private readonly ActorId player, guard, captain;
    private readonly Inspector inspector;
    private readonly InspectDebugModule commands;

    private sealed class Wary(Func<ActorId> of) : IMind, IExplains
    {
        internal Vector3 To { get; set; }
        internal string? Does { get; set; }
        internal int Asked { get; private set; }

        public Wish Choose(Knowing knowing) => new(Way.To, To, Do: Does, At: Does is null ? null : of());

        public void Explain(Inspected about)
        {
            Asked++;
            about.Add(About.Why, $"{about.Name(of())} looks like trouble");
        }
    }

    private readonly Wary mind;

    public InspectorTests()
    {
        mind = new Wary(() => captain);
        game = new Hamlet { Alone = Hamlet.Mill, MindOf = trade => trade == "guard" ? mind : null };
        (player, guard, captain) = (Make("child", 0), Make("guard", 4), Make("captain", 9));
        inspector = new(game.Roster, game.Ledger, who => names[who], at => $"{at:0}h", () => player, new Explains(of => of.Add(About.Next, "their supper")), game.Minds);
        commands = new(() => inspector, () => game.Minds);
    }

    private ActorId Make(string kind, float ahead)
    {
        ActorId who = game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, new Vector3(0, 0, -ahead)));
        names[who] = kind;
        game.Roster.Step(game.Roster.Now);
        return who;
    }

    [Fact]
    public void Somebody_here_is_told_with_what_they_do_whom_they_are_after_and_why()
    {
        game.Strikes.Begin(guard, "cut", at: captain);
        game.Strikes.Step(.05f);
        string[] told = commands.Inspect("guard").Message.Split('\n');
        Assert.StartsWith("who    guard, made here, number ", told[0]);
        Assert.Equal("where  here in gate at 0.0 0.0 -4.0, facing 0°, 4.0 m from the player", told[1]);
        Assert.Contains(told, line => line.StartsWith("does   sword, 0.1 of 0.5 s, still coming"));
        Assert.Contains("why    captain looks like trouble", told);
        Assert.Contains("after  captain", told);
        Assert.Contains("is     alive", told);
        Assert.Equal("next   their supper", told[^1]);
    }

    [Fact]
    public void A_tool_gets_the_same_as_data_near_and_far()
    {
        JsonNode told = JsonNode.Parse(commands.Data("guard").Message)!;
        Assert.Equal(("guard", $"{guard.Value}", true, "gate", -4f), ((string?)told["name"], (string?)told["number"], (bool)told["here"]!, (string?)told["place"], (float)told["feet"]![2]!));
        Assert.Contains(told["lines"]!.AsArray(), line => (string?)line!["about"] == "next" && (string?)line["line"] == "their supper");
        game.Grounds[Hamlet.Mill] = Ground.Elsewhere;
        game.Roster.Send(guard, Whereabouts.At(new Spot(Hamlet.Mill, new Vector3(3, 0, 3))));
        game.Roster.Step(1);
        told = JsonNode.Parse(commands.Data("guard").Message)!;
        Assert.Equal((false, "mill", 3f, null), ((bool)told["here"]!, (string?)told["place"], (float)told["inPlace"]![0]!, told["feet"]));
        Assert.Equal(inspector.Everybody.Select(who => names[who]), JsonNode.Parse(commands.Data("all").Message)!.AsArray().Select(one => (string)one!["name"]!));
        Assert.Equal(DebugCommandStatus.InvalidArguments, commands.Data("somebody").Status);
    }

    [Fact]
    public void They_are_found_by_name_by_number_and_by_where_they_are()
    {
        Assert.Equal(guard, inspector.Find("Guard"));
        Assert.Equal(guard, inspector.Find($"{guard.Value}"));
        Assert.Equal(guard, inspector.Find("nearest"));
        Assert.Equal(guard, inspector.Find("ahead"));
        game.Roster.Walk(player, default, MathF.PI);
        Assert.Null(inspector.Find("ahead"));
        Assert.Null(inspector.Find("somebody"));
        Assert.Equal((DebugCommandStatus.InvalidArguments, "There is nobody called 'somebody' here or away. people.list names everybody."), (commands.Inspect("somebody").Status, commands.Inspect("somebody").Message));
        Assert.Equal(["child", "guard", "captain"], commands.List().Message.Split('\n').Select(line => line.Split(':')[0]));
    }

    [Fact]
    public void Somebody_away_is_told_by_what_is_written_and_is_not_brought_back_for_it()
    {
        game.Roster.LeaveAll(Hamlet.Gate);
        game.Roster.Step(500);
        game.Roster.Send(captain, Whereabouts.At(new Spot(Hamlet.Mill, new(7, 0, 8))));
        string before = Written();
        Inspected far = inspector.Of(captain);
        Assert.Null(far.Actor);
        Assert.Contains((About.Where, "away in mill at 7.0 0.0 8.0"), far.Lines);
        Assert.Contains((About.Next, "their supper"), far.Lines);
        Assert.Contains("captain: away in mill at 7.0 0.0 8.0", commands.List().Message);
        Assert.Equal(before, Written());
        Assert.Null(inspector.Find("nearest"));

        string Written() => System.Text.Json.JsonSerializer.Serialize(game.Ledger.Read());
    }

    [Fact]
    public void Whoever_is_followed_has_what_they_decide_kept_and_nobody_else_is_asked_why()
    {
        game.Minds.Step(.05f);
        Assert.Equal(0, mind.Asked);
        Assert.Equal("What guard decides is kept from now on.", commands.Follow("guard").Message);
        Assert.Contains((About.Why, "they have decided nothing since they were followed"), inspector.Of(guard).Lines);
        int asked = mind.Asked;
        for (int i = 0; i < 5; i++) game.Minds.Step(.05f);
        // It goes on wanting the same, though the point moves a little.
        mind.To = new(.2f, 0, 0);
        game.Minds.Step(.05f);
        Assert.Equal(asked + 1, mind.Asked);
        mind.To = new(5, 0, 3);
        mind.Does = "cut";
        game.Minds.Step(.05f);
        string[] why = [.. inspector.Of(guard).Lines.Where(one => one.About == About.Why).Select(one => one.Line)];
        Assert.Equal(["captain looks like trouble", "0h  go to 0.0 0.0, because captain looks like trouble", "0h  go to 5.0 3.0 and cut at captain, because captain looks like trouble"], why);
        for (int i = 0; i < 100; i++)
        {
            mind.To = new(i * 3, 0, 0);
            game.Minds.Step(.05f);
        }
        Assert.Equal(30, game.Minds.Decided.Count);
        commands.Follow("off");
        game.Minds.Step(.05f);
        Assert.Empty(game.Minds.Decided);
        Assert.Single(inspector.Of(guard).Lines, one => one.About == About.Why);
    }

    [Fact]
    public void Where_there_is_nobody_it_says_so()
    {
        InspectDebugModule empty = new(() => null, () => null);
        Assert.Equal("There is nobody here to ask about.", empty.List().Message);
        Assert.Equal("Nobody here decides anything in a way that can be followed.", new InspectDebugModule(() => inspector, () => null).Follow("guard").Message);
    }
}
