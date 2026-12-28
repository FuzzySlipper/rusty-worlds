using System.Numerics;
using RustyWorlds.Between;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;
using Asked = RustyWorlds.Playing.Asked;

namespace RustyWorlds.Tests.Playing;

public sealed class ActionsTests
{
    private readonly List<string> done = [];
    private Vector3? turned;

    [Fact]
    public void What_is_asked_for_is_done_once_after_turning_to_whom_it_is_meant_for() => Play((actions, _) =>
    {
        Assert.Null(actions.Ask(new("strike", "wolf-1")));
        Assert.Equal(["strike wolf-1"], done);
        Assert.Equal(new Vector3(0, Bed.Person.Height / 2, 4), turned);
        turned = null;
        Assert.Null(actions.Ask(new("strike")));
        Assert.Null(actions.Ask(new("rest", Much: 6)));
        Assert.Null(actions.Ask(new("take", "apple", 3)));
        Assert.Equal(["strike wolf-1", "strike", "rest 6", "take apple 3"], done);
        Assert.Null(turned);
    });

    [Theory]
    [InlineData("dance", RefusalKind.NoSuchCommand, "strike deal rest take busy")]
    [InlineData("rest wolf-1", RefusalKind.NoSuchCommand, "rest [hours]")]
    [InlineData("rest 30", RefusalKind.NoSuchCommand, "rest [hours]")]
    [InlineData("strike wolf-1 2", RefusalKind.NoSuchCommand, "strike [who or what]")]
    [InlineData("deal", RefusalKind.NoSuchCommand, "deal <who or what>")]
    [InlineData("take", RefusalKind.NoSuchCommand, "take <apple|apple-pie|coin> [pieces]")]
    [InlineData("take pear", RefusalKind.NothingByThatName, "apple apple-pie coin")]
    [InlineData("strike bear", RefusalKind.NothingByThatName, "wolf-1 wolf-2 keeper")]
    [InlineData("strike wolf-3", RefusalKind.NothingByThatName, "wolf-1 wolf-2 keeper")]
    [InlineData("strike wolf", RefusalKind.WhichOne, "wolf-1 wolf-2")]
    [InlineData("deal wolf-1", RefusalKind.AgainstTheRules, "strike wolf-1")]
    [InlineData("deal keeper", RefusalKind.TooFar, "")]
    [InlineData("busy", RefusalKind.NotReady, "")]
    public void A_refusal_says_of_which_kind_it_is_and_changes_nothing(string line, RefusalKind kind, string meant) => Play((actions, _) =>
    {
        Asked asked = Asked.Read(line)!.Value;
        Assert.Equal(line, asked.ToString());
        Refusal refusal = actions.Ask(asked)!;
        Assert.Equal((kind, meant), (refusal.Kind, string.Join(' ', refusal.Meant)));
        Assert.Equal(kind is RefusalKind.NoSuchCommand or RefusalKind.NothingByThatName or RefusalKind.WhichOne, refusal.OfTheWords);
        Assert.Equal(refusal.Why, actions.WouldRefuse(asked)!.Why);
        Assert.Empty(done);
        Assert.Null(turned);
    });

    /// <summary>wolf-3 has been seen and is behind the wall now, so nothing can be done to it that needs seeing it.</summary>
    [Fact]
    public void Of_several_the_one_in_view_is_meant_and_nearness_counts_from_where_the_player_looks() => Play((actions, sight) =>
    {
        Yard yard = (Yard)sight.Rules;
        yard.Things.RemoveAll(thing => thing.Name == "wolf-2");
        yard.Eyes = new(-4, 1.65f, 5);
        sight.Look(yard.Gaze, 2);
        Assert.Null(actions.Ask(new("strike", "wolf")));
        Assert.Null(actions.Ask(new("deal", "keeper")));
        Assert.Equal(["strike wolf-1", "deal keeper"], done);
        Assert.Equal(["strike", "deal"], actions.For(yard.Things.Find(thing => thing.Name == "keeper")).Select(action => action.Name));
    });

    /// <summary>Untold, it is the nearest that is in view, within reach and fit for it. The keeper behind the wall is nearer than the guard.</summary>
    [Fact]
    public void An_action_that_means_the_nearest_never_reaches_through_a_wall() => Play((actions, sight) =>
    {
        Yard yard = (Yard)sight.Rules;
        actions.Add(new("greet", "", asked => done.Add($"greet {asked.To}")) { On = ActsOn.WhatIsSeen, Nearest = true, Reach = 2, Fits = thing => !thing.Name.StartsWith("wolf") });
        yard.Eyes = new(-4, 1.65f, 1);
        yard.Put("wolf-1", new(-4, 0, 1.5f));
        yard.Put("keeper", new(-4, 0, -.6f));
        yard.Put("guard", new(-4, 0, 6));
        sight.Look(yard.Gaze, 2);
        Refusal refusal = actions.Ask(new("greet"))!;
        Assert.Equal((RefusalKind.TooFar, "guard"), (refusal.Kind, string.Join(' ', refusal.Meant)));
        Assert.Null(actions.AtHand(actions.Find("greet")!));

        yard.Put("guard", new(-4, 0, 3));
        yard.Put("folk-1", new(-4, 0, 3.2f));
        sight.Look(yard.Gaze, 3);
        Assert.Equal("guard", actions.AtHand(actions.Find("greet")!));
        Assert.Null(actions.Ask(new("greet")));
        Assert.Equal(["greet guard"], done);
        Assert.Null(turned);
    });

    /// <summary>The number of a house is no amount, as long as they know of that house. The number given to a wolf without a name stays one.</summary>
    [Theory]
    [InlineData("go shop 7", "shop-7", null)]
    [InlineData("go the shop 7", "shop-7", null)]
    [InlineData("go shop 8", "shop", 8.0)]
    [InlineData("go shop", "shop", null)]
    [InlineData("go wolf 1", "wolf", 1.0)]
    [InlineData("go north 7", "north", 7.0)]
    public void A_number_may_belong_to_a_name(string line, string to, double? much) => Play((actions, sight) =>
    {
        Yard yard = (Yard)sight.Rules;
        yard.Put("shop 7", new(1, 0, 4));
        yard.Put("shop 71", new(-1, 0, 4));
        sight.Look(yard.Gaze, 2);
        Assert.Equal(new Asked("go", to, much), actions.Read(line));
        if (to != "shop-7") return;
        actions.Add(new("go", "", asked => done.Add(asked.ToString())) { On = ActsOn.WhatIsKnown, Much = new("metres", 0) });
        Assert.Null(actions.Ask(actions.Read(line)!.Value));
        // What was asked for can be typed again.
        Assert.Equal(["go shop 7"], done);
        Assert.Equal("shop-7", actions.Read(done[0])!.Value.To);
    });

    /// <summary>With two in view the one that it can be done to from here is meant. With both or neither within reach nobody guesses.</summary>
    [Theory]
    [InlineData(4.5f, "wolf-1")]
    [InlineData(1, null)]
    [InlineData(20, null)]
    public void Of_several_in_view_the_only_one_within_reach_is_meant(float far, string? meant) => Play((actions, sight) =>
    {
        // Wolf-1 is four metres off, and wolf-2 nearly that and two to the side.
        Yard yard = (Yard)sight.Rules;
        yard.Put("wolf-2", new(4, 0, 4));
        sight.Look(yard.Gaze, 2);
        actions.Add(new("pet", "", asked => done.Add($"pet {asked.To}")) { On = ActsOn.WhatIsSeen, Reach = far });
        actions.Add(new("feed", "", asked => done.Add($"feed {asked.To}"))
        {
            On = ActsOn.WhatIsSeen,
            Refuses = asked => sight.Knows(asked.To!, out Sighting one) && Vector3.Distance(one.Thing.Feet, yard.Gaze.Eyes with { Y = 0 }) > far + .3f ? new(RefusalKind.TooFar, "It is too far away.") : null,
        });
        foreach (string way in (string[])["pet", "feed"])
        {
            Refusal? no = actions.Ask(new(way, "wolf"));
            Assert.Equal(meant is null ? RefusalKind.WhichOne : null, no?.Kind);
        }
        Assert.Equal(meant is null ? [] : [$"pet {meant}", $"feed {meant}"], done);
    });

    /// <summary>What can be done to all of them, such as going there, is meant for the one that they stand beside. Beside two or none, nobody guesses.</summary>
    [Theory]
    [InlineData(2, 9, "counter-1")]
    [InlineData(2, 2, null)]
    [InlineData(8, 9, null)]
    public void Of_several_in_view_the_one_they_stand_beside_is_meant(float one, float other, string? meant) => Play((actions, sight) =>
    {
        Yard yard = (Yard)sight.Rules;
        Vector3 from = yard.Gaze.Eyes with { Y = 0 };
        yard.Put("counter-1", from + new Vector3(-.5f, 0, one));
        yard.Put("counter-2", from + new Vector3(.5f, 0, other));
        sight.Look(yard.Gaze, 2);
        actions.Add(new("go", "", asked => done.Add($"go {asked.To}")) { On = ActsOn.WhatIsKnown });
        Assert.Equal(meant is null ? RefusalKind.WhichOne : null, actions.Ask(new("go", "counter"))?.Kind);
        Assert.Equal(meant is null ? [] : [$"go {meant}"], done);
    });

    /// <summary>The first word of a line is the action, so none of these could ever be typed.</summary>
    [Theory]
    [InlineData("help up")]
    [InlineData("scene.start")]
    [InlineData("look")]
    [InlineData("")]
    public void A_name_that_cannot_be_typed_is_refused(string name) => Play((actions, _) => Assert.Throws<ArgumentException>(() => actions.Add(new(name, "", _ => { }))));

    /// <summary>Many questions about one moment take one look, and those that need none take none. Asked one by one each takes its own.</summary>
    [Fact]
    public void Many_questions_can_be_answered_at_one_look() => Play((_, sight) =>
    {
        int looks = 0;
        Actions actions = new(sight, _ => { }, () => looks++);
        actions.Add(new("strike", "", _ => { }) { On = ActsOn.WhatIsSeen });
        actions.Add(new("pet", "", _ => { }) { On = ActsOn.WhatIsSeen, Nearest = true });
        actions.Add(new("jump", "", _ => { }));
        Refusal?[] All() => [actions.WouldRefuse(new("strike", "wolf-1")), actions.WouldRefuse(new("strike", "bear")), actions.WouldRefuse(new("pet")), actions.WouldRefuse(new("jump"))];
        string?[] whys = [.. All().Select(why => why?.Why)];
        Assert.Equal(3, looks);
        Assert.Equal(whys, actions.AtOneLook(All).Select(why => why?.Why));
        Assert.Equal(4, looks);
        Assert.Null(actions.AtOneLook(() => actions.AtOneLook(() => actions.WouldRefuse(new("jump")))));
        Assert.Equal(4, looks);
        Assert.Throws<InvalidOperationException>(() => actions.AtOneLook<int>(() => throw new InvalidOperationException()));
        All();
        Assert.Equal(7, looks);
    });

    [Fact]
    public void One_name_is_one_action() => Play((actions, _) =>
        Assert.Contains("rest", Assert.Throws<ArgumentException>(() => actions.Add(new("rest", "", _ => { }))).Message));

    [Theory]
    [InlineData("go inn door", "go", "inn-door", null)]
    [InlineData("  Go north 10 ", "go", "north", 10d)]
    [InlineData("take 3 apple", "take", "apple", 3d)]
    [InlineData("wait 0.5", "wait", null, .5)]
    [InlineData("turn -30", "turn", null, -30d)]
    [InlineData("go wolf-1", "go", "wolf-1", null)]
    [InlineData("deal with the keeper", "deal", "keeper", null)]
    [InlineData("go to inn door", "go", "inn-door", null)]
    public void A_line_says_what_to_do_to_whom_and_how_much(string line, string what, string? to, double? much) =>
        Assert.Equal(new Asked(what, to, much), Asked.Read(line));

    /// <summary>A name of two words is typed as one would say it, unless the second is something they know of.</summary>
    [Theory]
    [InlineData("strike hard wolf-1", "strike-hard", "wolf-1", null)]
    [InlineData("Strike Hard", "strike-hard", null, null)]
    [InlineData("strike-hard wolf-1", "strike-hard", "wolf-1", null)]
    [InlineData("strike wolf 1", "strike", "wolf", 1d)]
    [InlineData("strike keeper", "strike", "keeper", null)]
    [InlineData("rest 6", "rest", null, 6d)]
    public void An_action_of_two_words_can_be_typed_as_two(string line, string what, string? to, double? much) => Play((actions, _) =>
    {
        foreach (string name in (string[])["strike-hard", "strike-keeper"]) actions.Add(new(name, "", _ => { }) { On = ActsOn.WhatIsSeen });
        Assert.Equal(new Asked(what, to, much), actions.Read(line));
        Assert.Null(actions.Read(" "));
    });

    /// <summary>
    /// While the game is paused everything is refused with that and nothing happens, but for what the game says goes on all the
    /// same. Words that make no sense are told that first, and once the pause is over all is as before.
    /// </summary>
    [Fact]
    public void While_the_world_is_held_only_what_goes_on_then_can_be_done()
    {
        string? held = "It is paused.";
        Play((actions, _) =>
        {
            actions.Add(new("turn", "", asked => done.Add($"{asked}")) { WhileHeld = true });
            actions.Add(new("greet", "", asked => done.Add($"{asked}")) { On = ActsOn.WhatIsSeen, Nearest = true, Reach = 2 });
            foreach (string line in (string[])["strike", "strike wolf-1", "rest 6", "take apple", "busy", "greet"])
            {
                Asked asked = Asked.Read(line)!.Value;
                Assert.Equal((line, RefusalKind.QuestionWaiting, held), (line, actions.WouldRefuse(asked)?.Kind, actions.Ask(asked)?.Why));
            }
            Assert.Equal(RefusalKind.NothingByThatName, actions.Ask(new("strike", "bear"))?.Kind);
            Assert.Null(turned);
            Assert.Null(actions.Ask(new("turn")));
            held = null;
            Assert.Null(actions.Ask(new("rest", Much: 6)));
            Assert.Equal((RefusalKind.NotReady, RefusalKind.TooFar), (actions.Ask(new("busy"))?.Kind, actions.Ask(new("greet"))?.Kind));
            Assert.Equal(["turn", "rest 6"], done);
        }, () => held);
    }

    [Fact]
    public void An_empty_line_asks_for_nothing() => Assert.Null(Asked.Read("  "));

    private void Play(Action<Actions, Sight> play, Func<string?>? held = null) => Bed.Run(Yard.Walls, bed =>
    {
        Yard yard = new() { Eyes = new(0, 1.65f, 8) };
        yard.Put("wolf-1", new(0, 0, 4));
        yard.Put("wolf-2", new(2, 0, 4));
        yard.Put("wolf-3", new(3, 0, 4));
        yard.Put("keeper", new(-4, 0, 4));
        Sight sight = new(yard, new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)));
        sight.Look(yard.Gaze, 0);
        yard.Put("wolf-3", new(-6, 0, -4));
        sight.Look(yard.Gaze, 1);
        Actions actions = new(sight, point => turned = point) { Held = held };
        actions.Add(new("strike", "Strikes.", Do) { On = ActsOn.WhatIsSeen, Fits = thing => thing.Kind == ThingKind.Someone });
        actions.Add(new("deal", "Deals.", Do) { On = ActsOn.WhatIsSeen, NeedsOne = true, Reach = 1.8f, Fits = thing => thing.Name == "keeper" });
        actions.Add(new("rest", "Rests.", Do) { Much = new("hours", 1, 24) });
        actions.Add(new("take", "Takes.", Do) { On = ActsOn.AChoice, NeedsOne = true, Choices = () => ["apple", "apple-pie", "coin"], Much = new("pieces", 1, 99) });
        actions.Add(new("busy", "Never now.", Do) { Refuses = _ => new(RefusalKind.NotReady, "You are still at something else.") });
        play(actions, sight);

        void Do(Asked asked) => done.Add(asked.ToString());
    });
}
