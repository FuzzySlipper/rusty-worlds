using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using Asked = RustyWorlds.Playing.Asked;

namespace RustyWorlds.Tests.Handling;

/// <summary>The one key, and the same uses by their words.</summary>
public sealed class UseKeyTests
{
    private const float Seconds = 1f / 60;
    private readonly Cottage game = new();
    private static readonly Vector3 Chest = new(0, .5f, -1);

    [Fact]
    public void With_one_use_it_acts_as_the_key_goes_down()
    {
        game.Add("chest", new(0, 0, -1), new Lid());
        game.At(Chest);
        Assert.Null(Down());
        Assert.Equal(["player open chest: Done"], game.Told);
        // Held on, it does nothing more, and to let go does nothing either.
        Assert.Null(Down(60));
        Assert.Null(Up());
        Assert.Single(game.Told);
        Assert.Null(game.Key.Showing);
    }

    [Fact]
    public void With_several_it_acts_as_the_key_comes_up_and_held_it_shows_them_all()
    {
        game.Add("chest", new(0, 0, -1), new Lid(), new Tells(Tells.One("kick"), Tells.One("lift")));
        game.At(Chest);
        Assert.Null(Down(5));
        Assert.Empty(game.Told);
        Assert.Null(Up());
        Assert.Equal(["player open chest: Done"], game.Told);

        game.At(Chest);
        Down(30);
        Assert.Equal("chest", game.Key.Showing);
        Assert.Equal(["Shut", "kick", "lift"], game.Key.Shown.Select(use => use.Words));
        Up();
        Assert.Equal("chest", game.Key.Showing);
        game.Key.Move(-1);
        Assert.Equal(2, game.Key.Chosen);
        game.Key.Move(2);
        Assert.Null(Down());
        Assert.Equal("player kick chest: Done", game.Told[^1]);
        Assert.Null(game.Key.Showing);
        Up();
        Assert.Equal(2, game.Told.Count);
        Assert.All(game.Asks, asked => Assert.Equal("chest", asked.Id));
    }

    /// <summary>Somewhere to type opens while the key is down, and it comes up without the game's knowing.</summary>
    [Fact]
    public void A_key_that_was_let_go_of_does_nothing()
    {
        game.Add("chest", new(0, 0, -1), new Lid(), new Tells(Tells.One("kick")));
        game.At(Chest);
        Assert.Null(Down(5));
        game.Key.LetGo();
        Assert.Null(Up());
        Assert.Empty(game.Told);
        Down(30);
        game.Key.LetGo();
        Assert.Equal("chest", game.Key.Showing);
        Assert.Null(Down());
        Assert.Equal(["player open chest: Done"], game.Told);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void What_somebody_would_mind_is_never_done_by_a_tap(int uses)
    {
        game.Add("chest", new(0, 0, -1), new Lid { ToOpen = new(Lid.Opens, "Steal") { Minded = true } });
        if (uses == 2) game.Of("chest").Give(new Tells(Tells.One("kick")));
        game.At(Chest);
        Down(3);
        Assert.Null(Up());
        Assert.Empty(game.Told);
        Assert.Equal("chest", game.Key.Showing);
        // A tap inside the list refuses with HoldForIt and leaves the item untouched.
        Assert.Null(Down(2));
        Assert.Equal(game.Key.HoldForIt, Up()?.Why);
        Assert.Empty(game.Told);
        Assert.Equal("chest", game.Key.Showing);
        // Holding for HoldFor executes it.
        Assert.Null(Down(25));
        Assert.Equal(["player open chest: Done"], game.Told);
        Assert.True(game.All[0].Minded);
    }

    [Fact]
    public void Holding_a_minded_line_in_the_list_cancels_when_selection_moves_or_the_list_changes()
    {
        game.Add("chest", new(0, 0, -1), new Lid { ToOpen = new(Lid.Opens, "Steal") { Minded = true } }, new Tells(Tells.One("kick") with { Minded = true }));
        game.At(Chest);
        Down(30);
        Up();
        Assert.Equal("chest", game.Key.Showing);
        // Start holding line 0, then move to line 1 before HoldFor elapses: hold is spoiled and executes neither.
        Assert.Null(Down(10));
        game.Key.Move(1);
        Assert.Null(Down(30));
        Assert.Null(Up());
        Assert.Empty(game.Told);
        Assert.Equal(("chest", 1), (game.Key.Showing, game.Key.Chosen));
        // Moving away and releasing on the same step also cancels silently without executing or emitting HoldForIt.
        Assert.Null(Down(5));
        game.Key.Move(-1);
        Assert.Null(Up());
        Assert.Empty(game.Told);
        Assert.Equal(("chest", 0), (game.Key.Showing, game.Key.Chosen));
        // A fresh hold on line 1 executes line 1.
        game.Key.Move(1);
        Assert.Null(Down(25));
        Assert.Equal(["player kick chest: Done"], game.Told);
    }

    /// <summary>A drifting boat, or a moving view: they get what the words said when the key went down.</summary>
    [Fact]
    public void What_the_words_said_is_done_though_the_view_has_moved_on()
    {
        game.Add("chest", new(0, 0, -1), new Lid(), new Tells(Tells.One("kick")));
        game.Add("barrel", new(1, 0, 0), new Lid(), new Tells(Tells.One("kick")));
        game.At(Chest);
        Down(3);
        Assert.Equal("barrel", game.At(new(1, .5f, 0)));
        Assert.Null(Up());
        Assert.Equal(["player open chest: Done"], game.Told);
    }

    [Theory]
    [InlineData("changed")]
    [InlineData("gone")]
    [InlineData("another")]
    public void When_it_has_changed_since_nothing_is_done_and_they_are_told(string how)
    {
        foreach (bool held in new[] { false, true })
        {
            Cottage game = new();
            game.Add("chest", new(0, 0, -1), new Lid(), new Tells(Tells.One("kick")));
            game.At(Chest);
            for (int i = 0; i < (held ? 30 : 3); i++) game.Key.Update(true, Seconds);
            if (held) game.Key.Update(false, Seconds);
            Assert.Equal(held ? "chest" : null, game.Key.Showing);
            if (how == "changed") game.Of("chest").Get<Lid>().Restore("open");
            else game.Things.Leave("chest");
            game.Restore([]);
            if (how == "another") game.Add("chest", new(0, 0, -1), new Lid(), new Tells(Tells.One("kick")));
            Refusal? refusal = game.Key.Update(held, Seconds);
            Assert.Empty(game.Told);
            Assert.Equal(RefusalKind.Changed, refusal!.Kind);
            // The list closed with the thing it was about.
            if (held && how != "changed") Assert.Null(game.Key.Showing);
            else if (held) Assert.Equal(["Shut", "kick"], game.Key.Shown.Select(use => use.Words));
        }
    }

    /// <summary>Dagger #11405: a choice belongs to this visit. #11784: a refusal leaves the list and what was chosen.</summary>
    [Fact]
    public void The_list_closes_when_they_walk_away_and_stays_when_a_choice_is_refused()
    {
        game.Add("chest", new(0, 0, -1), new Lid { Stuck = true }, new Tells(Tells.One("kick") with { WhyNot = "Your foot hurts." }));
        game.At(Chest);
        Down(30);
        Up();
        Assert.Equal("Your foot hurts.", game.Key.Choose(1)!.Why);
        Assert.Equal(("chest", 1), (game.Key.Showing, game.Key.Chosen));
        game.Walk(game.Player, new(0, 0, 4));
        Up();
        Assert.Null(game.Key.Showing);
        Assert.Empty(game.Key.Shown);
        game.Walk(game.Player, default);
        Up();
        Assert.Null(game.Key.Showing);
        Assert.Empty(game.Told);
    }

    [Fact]
    public void Where_there_is_nothing_it_says_so()
    {
        Assert.Equal("There is nothing here to use.", Down()!.Why);
        Up();
        game.Add("stone", new(0, 0, -1));
        game.At(Chest);
        Assert.Equal("There is nothing you can do with it.", Down()!.Why);
        Up();
        game.Add("chest", new(1, 0, -2.4f), new Lid());
        Assert.Equal("chest", game.At(new(1, .5f, -2.4f)));
        Assert.Equal(RefusalKind.TooFar, Down()!.Kind);
        Assert.Empty(game.Told);
    }

    /// <summary>A word asks for the same as the key, through the same list of actions.</summary>
    [Fact]
    public void Each_use_is_an_action_from_when_the_thing_is_seen()
    {
        Assert.Equal(["pack", "use", "deal"], game.Actions.All.Select(action => action.Name));
        game.Add("chest", new(0, 0, -1), new Lid(), new Latch(), new Tells(Tells.One("kick")));
        game.Of(game.Player).Give(new Pick());
        game.Sight.Look(game.Gaze, 0);
        Assert.Equal(["pack", "use", "deal", "open", "shut", "kick", "pick"], game.Actions.All.Select(action => action.Name));
        Assert.Equal(["use", "deal", "open", "shut", "kick", "pick"], game.Actions.For(game.Sight.InView[0]).Select(action => action.Name));

        // Picking comes first and somebody would mind it, so that neither a tap nor the word for one does it.
        Assert.Equal(["use", "pack", "open", "shut", "kick", "pick"], game.Typed.Names);
        Assert.Null(game.Ask(new("use", "chest")));
        Assert.Equal("chest: pick, which somebody would mind, open, kick.", game.Typed.Came);
        Assert.Equal("chest", game.Key.Showing);
        Assert.Null(game.Ask(Asked.Read("open the chest")!.Value));
        Assert.Null(game.Key.Showing);
        Assert.Null(game.Typed.Came);
        Assert.Null(game.Ask(new("kick")));
        Assert.Null(game.Ask(Asked.Read("deal with the chest")!.Value));
        Assert.Equal("chest: pick, which somebody would mind, shut, kick.", game.Typed.Came);
        Assert.Null(game.Ask(new("pick", "chest")));
        game.Step(21);
        Assert.Null(game.Ask(new("use", "chest")));
        Assert.Equal(["open", "kick", "pick", "pick", "shut"], game.All.Select(used => used.Verb.Name));
        Assert.Equal(["use", "deal", "open", "kick"], game.Actions.For(game.Sight.InView[0]).Where(action => game.Actions.WouldRefuse(new(action.Name, "chest")) is null).Select(action => action.Name));
    }

    [Fact]
    public void A_word_without_a_name_means_the_nearest_within_reach()
    {
        game.Add("chest", new(0, 0, -1.4f), new Lid());
        game.Add("barrel", new(1, 0, 0), new Lid());
        game.Add("crate", new(0, 0, 5), new Lid());
        Assert.Null(game.Ask(new("open")));
        Assert.True(game.Of("barrel").Get<Lid>().Open);
        game.Walk(game.Player, new(0, 0, -30));
        Assert.Equal(RefusalKind.TooFar, game.Ask(new("open"))!.Kind);
        Assert.Equal(RefusalKind.TooFar, game.Ask(new("open", "crate"))!.Kind);
        Assert.Equal(RefusalKind.TooFar, game.Ask(new("use", "crate"))!.Kind);
        Assert.Single(game.Told);
    }

    /// <summary>The key works at a corner of a thing which the player's sight, asking for more of it, doesn't count as seen.</summary>
    [Fact]
    public void The_key_needs_no_look_about()
    {
        game.Add("chest", new(0, 0, -2), new Lid());
        game.Village.Walls.Add((new(-.15f, 0, -1), new(1, 3, -.9f)));
        game.Village.Walls.Add((new(-3, 0, -1), new(-.25f, 3, -.9f)));
        Assert.Equal("chest", game.At(new(-.38f, .7f, -1.72f)));
        Assert.Null(Down());
        Assert.Equal(["player open chest: Done"], game.Told);
        Assert.False(game.Sight.Sees("chest"));
    }

    [Fact]
    public void A_bare_word_means_the_nearest_thing_it_can_be_done_to()
    {
        game.Add("chest", new(0, 0, -1), new Lid());
        game.Add("crate", new(1, 0, -1.2f), new Lid());
        foreach (string opened in (string[])["chest", "crate"])
        {
            Assert.Null(game.Ask(new("open")));
            Assert.Equal($"player open {opened}: Done", game.Told[^1]);
        }
        // With both open it is refused for the nearer one, and says why.
        Assert.Equal((RefusalKind.AgainstTheRules, "You can't do that with it as it is now."), (game.Ask(new("open"))!.Kind, game.Ask(new("open"))!.Why));
        Assert.Equal(2, game.Told.Count);
    }

    /// <summary>A word that means something else already would ask for that, so the thing goes without and there is a warning.</summary>
    [Fact]
    public void A_verb_that_is_another_word_already_is_warned_of()
    {
        game.Actions.Add(new("jump", "", _ => { }));
        game.Add("fence", new(0, 0, -1), new Tells(Tells.One("jump"), Tells.One("help"), Tells.One("climb over"), Tells.One("climb")));
        game.Sight.Look(game.Gaze, 0);
        Assert.Equal(["pack", "use", "deal", "jump", "climb"], game.Actions.All.Select(action => action.Name));
        Assert.Equal(3, game.Warned.Count);
        game.At(Chest);
        Assert.Equal(["climb"], game.Pointing.Offered.Select(use => use.Words));
    }

    /// <summary>Neither the key, the list nor a typed word may do another action that only has the same name.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_use_named_like_another_action_never_does_that_instead(bool seen)
    {
        int jumped = 0;
        game.Actions.Add(new("jump", "", _ => jumped++));
        game.Add("fence", new(0, 0, -1), new Tells(Tells.One("jump"), Tells.One("use"), Tells.One("climb")));
        game.Add("post", new(0, 0, 1), new Tells(Tells.One("jump")));
        if (seen) game.Sight.Look(game.Gaze, 0);
        game.At(Chest);
        Assert.Null(Down());
        Up();
        Assert.Equal(["player climb fence: Done"], game.Told);
        Assert.Null(game.Ask(new("deal", "fence")));
        Assert.Equal(["climb fence"], game.Typed.Offered!.Select(one => one.Line));
        Down();
        Up();
        Assert.Null(game.Ask(new("use", "fence")));
        Assert.All(game.Told, told => Assert.Equal("player climb fence: Done", told));
        Assert.Equal(3, game.Told.Count);

        game.At(new(0, .5f, 1));
        Assert.Equal("There is nothing you can do with it.", Down()!.Why);
        Up();
        Assert.Equal((0, 3), (jumped, game.Told.Count));
        // Others don't ask by name, and can still do it.
        Assert.Null(game.Uses.Begin(game.Put("keeper", new(0, 0, 2)), "post", "jump"));
        Assert.Equal("keeper jump post: Done", game.Told[^1]);
    }

    /// <summary>The owner comes in while the key is down, so that the same use in the same words is a theft now.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_somebody_has_come_to_mind_is_never_done_unasked(bool held)
    {
        bool minded = false;
        game.Arranged = (_, uses) => uses[0] = uses[0] with { Minded = minded };
        game.Add("loaf", new(0, 0, -1), new Tells(Tells.One("take"), Tells.One("smell")));
        game.At(Chest);
        Down(held ? 30 : 3);
        if (held) Up();
        minded = true;
        Refusal? refusal = held ? Down() : Up();
        Assert.Equal((RefusalKind.Changed, "It isn't as it was. Somebody would mind that now."), (refusal!.Kind, refusal.Why));
        Assert.Empty(game.Told);
        Up();
        // They see it now, and must hold to take it.
        game.At(Chest);
        if (!held) { Down(3); Up(); }
        Assert.Equal(("loaf", true), (game.Key.Showing, game.Key.Shown[0].Minded));
        Assert.Null(Down(2));
        Assert.Equal(game.Key.HoldForIt, Up()?.Why);
        Assert.Empty(game.Told);
        Assert.Null(Down(25));
        Assert.Equal(["player take loaf: Done"], game.Told);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_somebody_comes_to_mind_halfway_is_left_undone_unless_they_knew(bool knew)
    {
        bool minded = knew;
        game.Arranged = (_, uses) => uses[0] = uses[0] with { Minded = minded };
        game.Add("loaf", new(0, 0, -1), new Tells(Tells.One("take") with { Takes = 1 }));
        Assert.Null(game.Uses.Begin(game.Player, "loaf", "take"));
        game.Step(10);
        minded = true;
        game.Step(20);
        Assert.Equal(["player take loaf: Began", knew ? "player take loaf: Done" : "player take loaf: BrokeOff, It isn't as it was. Somebody would mind that now."], game.Told);
    }

    /// <summary>They look at the lever while the bag's list is open, and somebody takes the bag, or it is too far now, just as the key goes down.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_press_for_a_list_that_has_just_closed_does_nothing_else(bool far)
    {
        game.Add("bag", new(0, 0, -1), new Tells(Tells.One("take")));
        game.Add("lever", new(1.2f, 0, 0), new Tells(Tells.One("pull")));
        game.At(Chest);
        Assert.Null(game.Key.Show("bag"));
        Assert.Equal("lever", game.At(new(1.2f, .5f, 0)));
        Up();
        Assert.Equal("bag", game.Key.Showing);
        if (far) game.Things.Move("bag", Cottage.Spot(new(0, 0, -9), 0));
        else game.Things.Remove("bag");
        Refusal? refusal = Down();
        Assert.Equal((RefusalKind.Changed, far ? "You are too far away from it now." : "It isn't there any more."), (refusal!.Kind, refusal.Why));
        // Held on it does nothing either, and only a new press is for the lever.
        Assert.Null(Down(60));
        Assert.Null(Up());
        Assert.Empty(game.Told);
        Assert.Null(Down());
        Assert.Equal(["player pull lever: Done"], game.Told);
    }

    [Fact]
    public void Whoever_is_down_gets_no_list_and_what_there_is_nothing_to_do_with_says_why()
    {
        game.Add("stone", new(0, 0, -1));
        game.Nothing = _ => "It is a stone.";
        game.Sight.Look(game.Gaze, 0);
        game.At(Chest);
        Assert.Equal("It is a stone.", Down()!.Why);
        Up();
        Assert.Equal("It is a stone.", game.Uses.WouldRefuse(game.Player, "stone")!.Why);
        game.Add("chest", new(1, 0, -1), new Lid(), new Tells(Tells.One("kick")));
        game.At(new(1, .5f, -1));
        game.Village.Harm.Hurt(game.Player, Blow.Everything("a fall"));
        Assert.Equal("You can't while you are down.", Down(30)!.Why);
        Assert.Null(game.Key.Showing);
    }

    private Refusal? Down(int steps = 1) => Hold(true, steps);
    private Refusal? Up() => Hold(false, 1);

    private Refusal? Hold(bool down, int steps)
    {
        Refusal? said = null;
        for (int i = 0; i < steps; i++) said = game.Key.Update(down, Seconds) ?? said;
        return said;
    }
}
