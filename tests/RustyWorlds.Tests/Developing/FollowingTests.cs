using System.Numerics;
using System.Text.Json.Nodes;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Flying;
using RustyWorlds.Tests.Actors;

namespace RustyWorlds.Tests.Developing;

/// <summary>A developer follows somebody: the view is behind them, and whatever they decide otherwise is told as it comes.</summary>
public sealed class FollowingTests
{
    private const float Step = .05f;
    private readonly Dictionary<ActorId, string> names = [];
    private readonly Wants mind = new();
    private readonly Hamlet game;
    private readonly ActorId player, guard, captain;
    private readonly FlyingView view = new(new Land());
    private readonly List<string> shown = [];
    private readonly Overlays overlays;
    private readonly Following following;
    private readonly FollowDebugModule commands;

    /// <summary>A mind that wants what it is told to, and says why.</summary>
    private sealed class Wants : IMind, IExplains
    {
        internal Wish Wish { get; set; }
        internal string? Because { get; set; }
        public Wish Choose(Knowing knowing) => Wish;
        public void Explain(Inspected about)
        {
            if (Because is not null) about.Add(About.Why, Because);
        }
    }

    private sealed class Land : IFlownOver
    {
        public (Vector3 Eyes, LookState Look) Player => default;
        public float? GroundUnder(Vector3 eyes) => null;
        public string? SetDown(Vector3 eyes, LookState look) => null;
    }

    public FollowingTests()
    {
        game = new Hamlet { Alone = Hamlet.Mill, MindOf = trade => trade == "guard" ? mind : null };
        (player, guard, captain) = (Make("child", 0), Make("guard", 4), Make("captain", 9));
        Inspector inspector = new(game.Roster, game.Ledger, who => names[who], at => $"{at:0}h", () => player);
        overlays = new(_ => { }, of => shown.Add($"{of.Name} {of.Shown}"));
        overlays.Are(new Overlay("ways", "The ways.", _ => { }));
        following = new(view, () => new FollowedPeople(inspector, game.Minds), overlays);
        commands = new(following);
    }

    private ActorId Make(string kind, float ahead)
    {
        ActorId who = game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, new Vector3(0, 0, -ahead)));
        names[who] = kind;
        game.Roster.Step(game.Roster.Now);
        return who;
    }

    private void Go(int steps = 1)
    {
        for (int i = 0; i < steps; i++)
        {
            game.Minds.Step(Step);
            following.Look(Step, Step);
        }
    }

    private void Decide(Wish wish, string? why = null)
    {
        (mind.Wish, mind.Because) = (wish, why);
        Go();
    }

    [Fact]
    public void It_is_behind_whoever_is_named_and_the_player_looks_again_once_they_let_go()
    {
        Assert.Equal("Nobody is followed.", commands.Read().Message);
        Assert.StartsWith("You follow guard.", commands.Behind("guard").Message);
        Assert.Equal(("guard", true), (following.Name, view.Stays));
        Vector3 feet = game.Roster.StandingOf(guard).Feet;
        Assert.InRange(Vector3.Distance(feet, view.Eyes), 4, 6);
        Assert.Equal(["ways"], overlays.On);
        game.Roster.Walk(guard, feet + new Vector3(3, 0, 0), 0);
        Go(60);
        Assert.InRange(view.Eyes.X, 2.9f, 3.1f);
        // Another one takes their place, and the ways stay drawn.
        Assert.StartsWith("You follow captain.", commands.Behind("captain").Message);
        Assert.Equal(["ways"], overlays.On);
        Assert.Equal("Nobody is followed.", commands.LetGo().Message);
        Assert.Equal((false, false, null), (view.IsUp, following.IsOn, game.Minds.Followed));
        Assert.Empty(overlays.On);
    }

    [Fact]
    public void Ways_that_were_drawn_before_stay_drawn_and_the_key_that_brings_the_view_back_ends_it_too()
    {
        overlays.Switch("ways", true);
        commands.Behind("ahead");
        Assert.Equal("guard", following.Name);
        view.Return();
        Go();
        Assert.False(following.IsOn);
        Assert.Equal(["ways"], overlays.On);
    }

    [Fact]
    public void Each_decision_is_told_with_why_and_what_it_was_before()
    {
        commands.Behind("guard");
        Decide(new(Way.To, new(5, 0, 3)), "it is their post");
        Go(5);
        Decide(new(Way.After, At: captain), "captain is within 16 m");
        Decide(default);
        Assert.Equal(
        [
            "0h  go to 5.0 3.0, because it is their post",
            "0h  go after captain, because captain is within 16 m (before: go to 5.0 3.0)",
            "0h  stay (before: go after captain)",
        ], following.Told);
        Assert.Equal($"You follow guard.\n{string.Join('\n', following.Told)}", following.Says);
        JsonNode told = JsonNode.Parse(commands.Data().Message)!;
        Assert.Equal(("guard", true, 3, "stay", "go after captain"), ((string?)told["name"], (bool)told["tellsDecisions"]!, told["lines"]!.AsArray().Count, (string?)told["lines"]![2]!["does"], (string?)told["lines"]![2]!["before"]));
    }

    [Fact]
    public void Somebody_who_swings_between_two_things_has_one_line_with_a_count()
    {
        commands.Behind("guard");
        Decide(default);
        for (int i = 0; i < 20; i++) Decide(i % 2 == 0 ? new(Way.After, At: captain) : new(Way.To, new(5 + i * .01f, 0, 3)), i % 2 == 0 ? "they see them" : "it is safer");
        Assert.Equal(["0h  stay", "0h  go after captain, because they see them (before: stay)", "0h  to and fro 19 times: now go to 5.2 3.0, because it is safer, and before go after captain, because they see them"], following.Told);
        // The next thing is another line again.
        Decide(default);
        Assert.Equal("0h  stay (before: go to 5.2 3.0)", following.Told[^1]);
        Assert.Equal(4, following.Told.Count);
    }

    [Fact]
    public void A_place_that_moves_with_every_decision_stays_one_line()
    {
        commands.Behind("guard");
        for (int i = 0; i < 30; i++) Decide(new(Way.To, new(i * 1.1f, 0, 30)));
        Assert.Equal(["0h  go to 31.9 30.0, a place that has moved 29 times"], following.Told);
        Decide(new(Way.To, new(0, 0, 30)));
        Assert.Equal("0h  go to 0.0 30.0 (before: go to 31.9 30.0)", following.Told[^1]);
    }

    [Fact]
    public void No_more_than_the_last_twelve_are_kept_and_four_are_on_the_screen()
    {
        commands.Behind("guard");
        for (int i = 0; i < 30; i++) Decide(new(Way.To, new(i * i, 0, 30)));
        Assert.Equal(12, following.Told.Count);
        Assert.Equal(following.Told.TakeLast(4), following.Says.Split('\n')[1..]);
        Assert.Equal(13, commands.Read().Message.Split('\n').Length);
    }

    [Fact]
    public void Whoever_stands_though_they_want_to_get_somewhere_is_told_with_for_how_long()
    {
        commands.Behind("guard");
        Decide(new(Way.To, new(50, 0, 0)));
        Go(30);
        Assert.Null(following.StandsStill);
        Go(30);
        Assert.Equal(3, following.StandsStill!.Value, .1);
        Assert.Contains("\nStands still for 3 s now, though they want to go to 50.0 0.0.\n", following.Says);
        // A world that is held has nobody stand any longer.
        for (int i = 0; i < 100; i++) following.Look(0, Step);
        Assert.Equal(3, following.StandsStill!.Value, .1);
        game.Roster.Walk(guard, new(1, 0, -4), 0);
        Go();
        Assert.Null(following.StandsStill);
        Assert.Equal("0h  guard stood still for 3 s, though they wanted to go to 50.0 0.0", following.Told[^1]);
        // Nobody who is there, or at something else, or with nothing to do stands still for no reason.
        int told = following.Told.Count;
        Decide(new(Way.To, new(1.2f, 0, -4)));
        Go(100);
        Decide(new(Way.To, new(50, 0, 0), Do: "cut"));
        Go(100);
        Decide(default);
        Go(100);
        Assert.Null(following.StandsStill);
        Assert.DoesNotContain(following.Told.Skip(told), line => line.Contains("stood still"));
    }

    [Fact]
    public void What_they_stood_there_for_is_told_and_not_what_they_have_decided_since()
    {
        commands.Behind("guard");
        Decide(new(Way.To, new(50, 0, 0)));
        Go(60);
        // They give it up.
        Decide(default);
        Go();
        Assert.Contains("stay", following.Told[^2]);
        Assert.Equal("0h  guard stood still for 3 s, though they wanted to go to 50.0 0.0", following.Told[^1]);
        // They go off to another place, which takes them a moment.
        Decide(new(Way.To, new(50, 0, 0)));
        Go(60);
        Decide(new(Way.To, new(-50, 0, 0)));
        Go(2);
        Assert.Contains("though they want to go to -50.0 0.0.", following.Says);
        game.Roster.Walk(guard, new(-1, 0, -4), 0);
        Go();
        Assert.Equal("0h  guard stood still for 3 s, though they wanted to get somewhere, and longest to go to 50.0 0.0", following.Told[^1]);
        // Nothing of it is left for the next time.
        Go(60);
        Decide(default);
        Go();
        Assert.Equal("0h  guard stood still for 3 s, though they wanted to go to -50.0 0.0", following.Told[^1]);
    }

    [Fact]
    public void What_becomes_of_them_is_told_and_the_view_stays_where_it_was()
    {
        commands.Behind("guard");
        Go(10);
        game.Roster.Hide(guard, "indoors");
        Go();
        Assert.StartsWith("You follow guard, who is out of sight: indoors.", following.Says);
        game.Roster.Show(guard);
        Go();
        Assert.Equal(["0h  guard is out of sight: indoors", "0h  guard is up and about again"], following.Told.TakeLast(2));
        Vector3 eyes = view.Eyes;
        // To a place that isn't loaded.
        game.Grounds[Hamlet.Mill] = Ground.Elsewhere;
        game.Roster.Send(guard, Whereabouts.At(new Spot(Hamlet.Mill, new Vector3(3, 0, 3))));
        game.Roster.Step(1);
        Go(20);
        Assert.Equal((eyes, "1h  guard is away, in mill"), (view.Eyes, following.Told[^1]));
        Assert.Equal("guard is away, in mill, so there is nothing to see.", commands.Behind("guard").Message);
        // Whoever can't be followed leaves the one who is.
        Assert.True(following.IsOn);
        commands.Behind("captain");
        game.Harm.KillOnPurpose(captain, "test");
        Go();
        Assert.Contains("who is dead", following.Says);
        game.Roster.Remove(captain, "buried");
        game.Roster.Step(2);
        Go(5);
        Assert.Contains("who is gone", following.Says);
        Assert.True(view.Stays);
    }

    [Fact]
    public void Without_minds_the_view_follows_all_the_same_and_says_what_it_cant_tell()
    {
        Inspector inspector = new(game.Roster, game.Ledger, who => names[who], at => $"{at:0}h", () => player);
        Following mute = new(view, () => new FollowedPeople(inspector, null));
        Assert.Null(mute.Follow("guard"));
        Assert.Equal("You follow guard.\nWhat they decide isn't told.", mute.Says);
        mute.LetGo();
        // Nor does it go quiet without a word when another one's decisions are asked for.
        commands.Behind("guard");
        Assert.True((bool)following.Data()["tellsDecisions"]!);
        game.Minds.Follow(captain);
        Go();
        Assert.Contains("What they decide isn't told.", following.Says);
        commands.LetGo();
        Assert.Equal(captain, game.Minds.Followed);
        Assert.Equal("There is nobody here to follow.", new Following(view, () => null).Follow("guard"));
    }

    [Fact]
    public void Nobody_is_followed_who_isnt_there()
    {
        Assert.Equal((DebugCommandStatus.InvalidArguments, "There is nobody called 'somebody' here."), (commands.Behind("somebody").Status, commands.Behind("somebody").Message));
        game.Roster.Walk(player, default, MathF.PI);
        Assert.Equal("There is nobody ahead of you.", commands.Behind("ahead").Message);
        Assert.False(view.IsUp);
        Assert.Equal("Nobody is followed.", commands.Turn(90).Message);
        Assert.False((bool)JsonNode.Parse(commands.Data().Message)!["follows"]!);
        commands.Behind("guard");
        Assert.Equal("The view stays 12 m off.", commands.Far(12).Message);
        Assert.Equal(DebugCommandStatus.InvalidArguments, commands.Far(-1).Status);
        Assert.Equal(DebugCommandStatus.InvalidArguments, commands.Far(double.NaN).Status);
    }

    [Fact]
    public void Its_page_has_everybody_and_whoever_is_followed_and_all_that_was_told()
    {
        DeveloperPage page = EveryGamesPages.Follow(following);
        MenuDebugModule menu = new(() => [page]);
        Assert.Equal(["captain", "guard"], Rows().Select(row => (string?)row["text"]));
        Assert.DoesNotContain(Lines(), line => (string?)line["kind"] == "slider");
        commands.Behind("guard");
        Decide(new(Way.After, At: captain));
        Assert.Equal([false, true], Rows().Select(row => (bool)row["isNow"]!));
        Assert.Contains(Lines(), line => (string?)line["kind"] == "says" && ((string)line["text"]!).Contains("go after captain"));
        Assert.Contains(Lines(), line => (string?)line["kind"] == "slider");

        JsonNode[] Lines() => [.. JsonNode.Parse(menu.Data("follow").Message)!["lines"]!.AsArray()!];
        IEnumerable<JsonNode> Rows() => Lines().Where(line => (string?)line["kind"] == "row");
    }

    [Fact]
    public void While_nobody_is_followed_it_costs_no_memory()
    {
        commands.Behind("guard");
        Go(3);
        commands.LetGo();
        Go(3);
        Assert.Equal(0, Memory.Least(20, () => following.Look(Step, Step)));
    }
}
