using System.Numerics;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Playing;

public sealed class GoingTests
{
    private static readonly BodySize Post = new(.2f, 1.2f);

    /// <summary>The post is seen through the doorway, and the straight way to it leads into the wall once the player has gone aside.</summary>
    [Fact]
    public void It_walks_round_what_stands_between_to_something_seen_before() => YardGame.Play(new(0, 0, 5), game =>
    {
        game.Yard.Put("post", new(0, 0, -5), Post, ThingKind.Something);
        game.Type("go east");
        Assert.Equal(GoingState.There, game.Going.State);
        Assert.InRange(game.Feet.X, 6.5f, 8);
        Assert.False(game.Sight.Sees("post"));
        Answer answer = game.Type("go post");
        Assert.Equal((GoingState.There, "post"), (game.Going.State, game.Going.To));
        Assert.StartsWith("You walk ", answer.Came);
        Assert.EndsWith("You are beside post.", answer.Came);
        Assert.InRange(Vector3.Distance(game.Feet, new(0, 0, -5)), .5f, 1.2f);
        // Through the doorway, and not much further than that way is long. A low wall stands in it.
        float straight = Vector2.Distance(new(7.5f, 5), Vector2.Zero) + 5;
        Assert.InRange(game.Going.Walked, straight - 2.5f, straight + 3);
    });

    /// <summary>By the grid's cells the way would be a metre longer, and end facing another way.</summary>
    [Fact]
    public void Where_nothing_is_in_between_it_goes_straight() => YardGame.Play(new(-6, 0, 2), game =>
    {
        game.Yard.Put("post", new(4, 0, 6), Post, ThingKind.Something);
        game.Type("go post");
        Assert.Equal(GoingState.There, game.Going.State);
        float line = Vector2.Distance(new(-6, 2), new(4, 6)) - .2f;
        Assert.InRange(game.Going.Walked, line - 1.2f, line);
        Assert.Equal(Facing.Yaw(new(10, 0, 4)), game.Yaw, .05f);
    });

    [Fact]
    public void It_keeps_after_someone_for_as_long_as_they_are_seen() => YardGame.Play(new(0, 0, 6), game =>
    {
        game.Yard.Put("deer", new(-5, 0, 4));
        game.Each = played => game.Yard.Put("deer", new(MathF.Min(5, -5 + 2 * (float)played), 0, 4));
        game.Type("go deer");
        Assert.Equal(GoingState.There, game.Going.State);
        // A step off, so that they see who it is and not only the coat.
        Assert.InRange(Vector3.Distance(game.Feet, game.Yard.Things[0].Feet), 1.2f, 1.6f);
    });

    /// <summary>The deer is seen through the doorway and has gone in somewhere by the time they get there.</summary>
    [Fact]
    public void Whoever_has_gone_is_looked_for_where_they_were_last_seen() => YardGame.Play(new(0, 0, 6), game =>
    {
        game.Yard.Put("deer", new(0, 0, -5));
        game.Each = _ => game.Yard.Things.Clear();
        Answer answer = game.Type("go deer");
        Assert.Equal(GoingState.Gone, game.Going.State);
        Assert.EndsWith("deer isn't here any more.", answer.Came);
        Assert.InRange(Vector3.Distance(game.Feet, new(0, 0, -5)), .5f, 1);
    });

    /// <summary>A fence from side to side that can be looked over but not climbed.</summary>
    [Fact]
    public void Where_walking_knows_no_way_it_says_so() => YardGame.Play([new(new(-20, 0, -.2f), new(20, 1, .2f))], new(0, 0, 5), game =>
    {
        game.Yard.Put("post", new(0, 0, -5), Post, ThingKind.Something);
        Answer answer = game.Type("go post");
        Assert.Equal(GoingState.NoWay, game.Going.State);
        Assert.Contains("There is no way on that walking knows", answer.Came);
        Assert.True(game.Feet.Z > .4f, $"{game.Feet}");
    });

    [Fact]
    public void Getting_nowhere_for_a_second_is_being_stuck() => YardGame.Play(new(0, 0, 6), game =>
    {
        game.Yard.Put("post", new(0, 0, -5), Post, ThingKind.Something);
        game.Each = played => game.Caught = played > 1;
        Answer answer = game.Type("go post");
        Assert.Equal(GoingState.Stuck, game.Going.State);
        Assert.Contains("You are stuck", answer.Came);
        Assert.InRange(answer.Took, 1.95, 2.15);
        // It is asked for again, and nothing of the last walk is held against the new one.
        game.Each = _ => game.Caught = false;
        Assert.EndsWith("You are beside post.", game.Type("go post").Came);
    });

    [Theory]
    [InlineData("go north", 5.5, false)]
    [InlineData("go north 2", 2, true)]
    [InlineData("go west", 5.5, false)]
    [InlineData("go west 30", 5.5, false)]
    public void A_wind_leads_as_far_as_one_sees_that_way(string line, double metres, bool asMeant) => YardGame.Play(
        [new(new(-6, 0, -6), new(6, 3, -5.8f)), new(new(-6, 0, -6), new(-5.8f, 3, 6))], new(0, 0, 0), game =>
    {
        Answer answer = game.Type(line);
        Assert.Equal(GoingState.There, game.Going.State);
        Assert.InRange(game.Going.Walked, metres - .3, metres + .1);
        Assert.EndsWith(asMeant ? "That is as far as you meant to go." : "You see no way further in that direction.", answer.Came);
    });
}
