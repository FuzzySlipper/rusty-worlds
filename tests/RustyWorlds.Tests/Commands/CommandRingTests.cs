using System.Numerics;
using RustyWorlds.Commands;
using RustyWorlds.Hotbars;
using RustyWorlds.Playing;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Commands;

/// <summary>The ring of commands: what opens it, what points on it, and what comes of a choice.</summary>
public sealed class CommandRingTests
{
    private readonly List<string> did = [];
    private readonly Dictionary<string, Refusal> refused = [];
    private readonly CommandRing ring;
    private readonly Hotbar own;

    public CommandRingTests()
    {
        own = new(8, Do, WouldRefuse);
        Ring more = new("More", new RingLine("wait", new("wait", "step")), new RingLine("save", new("save")));
        // Up, right, down and left. Down there is nothing.
        Ring first = new("Commands", new RingLine("your pack", new("pack")), new RingLine("rest six hours", new("rest", Much: 6)), null, RingLine.To(more));
        ring = new(first, Do, WouldRefuse);

        void Do(Asked asked) => did.Add($"{asked}{(ring!.IsOpen ? " while it is open" : "")}");
        Refusal? WouldRefuse(Asked asked) => refused.GetValueOrDefault(asked.Do);
    }

    private static readonly Vector2 Up = new(0, 1), Right = new(1, 0), Down = new(0, -1), Left = new(-1, 0);

    [Fact]
    public void A_tap_opens_it_and_it_stays()
    {
        ring.Press();
        Assert.Null(ring.LetGo());
        Assert.Equal((true, null, "Commands", false), (ring.IsOpen, ring.Pointed, ring.Title, ring.HasBack));
        Assert.Equal("You point at nothing.", ring.Choose()?.Why);
        ring.Push(default);
        ring.Push(Right);
        ring.Push(default);
        // The stick has come back, and they still point there.
        Assert.Equal("rest six hours", ring.Line?.Words);
        Assert.Null(ring.Choose());
        // It is closed by the time that anything is asked for, so nothing passes in between.
        Assert.Equal((false, "rest 6"), (ring.IsOpen, did.Single()));
    }

    [Fact]
    public void Held_pointed_and_let_go_chooses()
    {
        ring.Press();
        ring.Push(default);
        ring.Push(Up);
        Assert.Null(ring.LetGo());
        Assert.Equal((false, "pack"), (ring.IsOpen, did.Single()));
        // The second press closes it, whatever they point at.
        ring.Press();
        ring.LetGo();
        ring.Point(Right);
        ring.Press();
        Assert.Null(ring.LetGo());
        Assert.Equal((false, 1), (ring.IsOpen, did.Count));
    }

    /// <summary>Whoever walks while they press it chooses nothing by that.</summary>
    [Fact]
    public void A_stick_that_was_pushed_already_points_nowhere()
    {
        ring.Push(Right);
        ring.Press();
        for (int i = 0; i < 5; i++) ring.Push(Right);
        ring.Push(Up);
        Assert.Null(ring.Pointed);
        ring.LetGo();
        Assert.Equal((true, 0), (ring.IsOpen, did.Count));
        ring.Push(Right * .3f);
        ring.Push(Up * .5f);
        Assert.Null(ring.Pointed);
        ring.Push(Up * .7f);
        Assert.Equal(0, ring.Pointed);
        // Along the rim it goes from one to the next without coming back.
        ring.Push(Right);
        Assert.Equal(1, ring.Pointed);
        ring.Push(Up * .5f);
        Assert.Equal(1, ring.Pointed);
    }

    /// <summary>Each line has an equal share of the round, with its own direction in the middle of it.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(44, 0)]
    [InlineData(46, 1)]
    [InlineData(134, 1)]
    [InlineData(180, 2)]
    [InlineData(-46, 3)]
    [InlineData(-44, 0)]
    public void Every_direction_has_its_line(float degrees, int line)
    {
        ring.Open();
        (float sin, float cos) = MathF.SinCos(degrees * MathF.PI / 180);
        ring.Point(new Vector2(sin, cos) * .1f);
        Assert.Equal(line, ring.Pointed);
    }

    [Fact]
    public void With_keys_it_goes_round_past_what_is_empty()
    {
        ring.Open();
        int?[] went = [.. ((int[])[1, 1, 1, 1, -1, -1]).Select(by => { ring.Go(by); return ring.Pointed; })];
        Assert.Equal([0, 1, 3, 0, 3, 1], went);
        ring.Point(Down);
        Assert.Equal("There is nothing there.", ring.Choose()?.Why);
        Assert.True(ring.IsOpen);
        ring.Close();
        ring.Open();
        ring.Go(-1);
        Assert.Equal(3, ring.Pointed);
    }

    [Fact]
    public void A_line_leads_to_another_ring_and_back()
    {
        ring.Press();
        ring.Point(Left);
        Assert.Null(ring.LetGo());
        Assert.Equal((true, "More", true, null), (ring.IsOpen, ring.Title, ring.HasBack, ring.Pointed));
        ring.Back();
        Assert.Equal((true, "Commands", false), (ring.IsOpen, ring.Title, ring.HasBack));
        ring.Point(Left);
        ring.Choose();
        ring.Go(1);
        ring.Go(1);
        ring.Choose();
        Assert.Equal((false, "save"), (ring.IsOpen, did.Single()));
        // It opens with the first again, and the last step back closes it.
        ring.Open();
        Assert.Equal("Commands", ring.Title);
        ring.Back();
        Assert.False(ring.IsOpen);
    }

    /// <summary>A line that can't be done stays where it is and says why, chosen in either way. What is only too early is a press like any other.</summary>
    [Fact]
    public void What_can_not_be_done_leaves_it_open_and_says_why()
    {
        refused["rest"] = new(RefusalKind.AgainstTheRules, "You aren't tired.");
        ring.Press();
        Assert.Equal([null, "You aren't tired.", null, null], ring.Shown().Select(line => line?.WhyNot));
        Assert.Equal(["your pack", "rest six hours", null, "More"], ring.Shown().Select(line => line?.Words));
        ring.Point(Right);
        Assert.Equal("You aren't tired.", ring.LetGo()?.Why);
        Assert.Equal("You aren't tired.", ring.Choose()?.Why);
        Assert.Equal((true, 1, 0), (ring.IsOpen, ring.Pointed, did.Count));
        refused["rest"] = new(RefusalKind.NotReady, "You are still at your last blow.");
        Assert.Null(ring.Choose());
        Assert.Equal((false, "rest 6"), (ring.IsOpen, did.Single()));
    }

    /// <summary>A line to type in takes the keys: nobody has let go of anything, and nothing is chosen.</summary>
    [Fact]
    public void Losing_the_keys_chooses_nothing()
    {
        ring.Press();
        ring.Point(Up);
        ring.Lose();
        Assert.Null(ring.LetGo());
        Assert.Equal((false, 0), (ring.IsOpen, did.Count));
        ring.Press();
        ring.LetGo();
        ring.Lose();
        Assert.True(ring.IsOpen);
    }

    /// <summary>Their own ring has a direction for each place, filled or not, and is as it is now.</summary>
    [Fact]
    public void A_ring_of_their_own_is_filled_like_the_hotbar()
    {
        CommandRing with = new(new Ring("Commands", RingLine.To(Ring.Of("your own", own, static asked => $"does {asked}"))), asked => did.Add(asked.ToString()), _ => null);
        with.Open();
        with.Go(1);
        Assert.Equal(("There is nothing on it yet.", "There is nothing on it yet."), (with.Choose()?.Why, with.Shown()[0]?.WhyNot));
        own.Put(3, new("rest", Much: 6));
        Assert.Null(with.Choose());
        Assert.Equal((8, "does rest 6"), (with.Shown().Count, with.Shown()[2]?.Words));
        with.Point(Right);
        Assert.Null(with.Choose());
        Assert.Equal("rest 6", did.Single());
    }

    /// <summary>A page says what it showed. When something else stands there by now, nothing is pointed at.</summary>
    [Fact]
    public void A_page_points_at_what_it_showed()
    {
        ring.Open();
        Assert.True(ring.Point(1, "rest six hours"));
        Assert.False(ring.Point(0, "rest six hours"));
        Assert.False(ring.Point(9, null));
        Assert.True(ring.Point(2, null));
        Assert.Equal(2, ring.Pointed);
    }

    /// <summary>A game may have the ring hold the world. What its lines say is what comes once it has closed, and then it isn't held.</summary>
    [Fact]
    public void Its_own_line_in_the_time_does_not_dim_its_lines()
    {
        PlayTime play = new();
        CommandRing? holds = null;
        holds = new(new Ring("Commands", new RingLine("your pack", new("pack"))), _ => did.Add(play.HeldBy ?? "goes on"), _ => play.Without("the ring", () => play.HeldBy) is string why ? new(RefusalKind.QuestionWaiting, why) : null);
        play.Screen("the ring", () => holds.IsOpen, Behind.Held);
        bool loading = false;
        play.Holds("the ground is loading", () => loading);
        holds.Open();
        Assert.Equal(("the ring", null), (play.HeldBy, holds.Shown()[0]?.WhyNot));
        loading = true;
        Assert.Equal("the ground is loading", holds.Shown()[0]?.WhyNot);
        loading = false;
        holds.Go(1);
        holds.Choose();
        Assert.Equal("goes on", did.Single());
    }
}
