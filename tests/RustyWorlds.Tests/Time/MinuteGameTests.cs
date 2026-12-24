using RustyWorlds.Time;
using static RustyWorlds.Tests.Time.MinuteGame;

namespace RustyWorlds.Tests.Time;

/// <summary>Rests by the minute, a month in prison and a quest that acts by itself, as Rusty Dagger has them.</summary>
public sealed class MinuteGameTests
{
    /// <summary>In one go, by the hour, by the minute, and at random with saves on the way.</summary>
    private static readonly (string How, Func<Random, double> Piece, bool Saves)[] Cuts =
        [("one go", _ => double.PositiveInfinity, false), ("the hour", _ => Hour, false), ("the minute", _ => Minute, false), ("random", dice => dice.NextDouble() * 5 * Hour, true), ("small and random", dice => dice.NextDouble() * 300, true)];

    [Fact]
    public void A_rest_is_the_same_by_the_minute_and_heals_for_each_whole_hour_of_it() => EachWay(() => new(2.5 * Hour, new()) { Foes = { 5 * Hour + 7 * Minute } }, (game, pass) =>
    {
        // Two minutes across the hour are no hour of rest.
        game.Clock.Begin("rest", 2 * Minute);
        game = pass(game, Passing.Over);
        Assert.Equal(0, game.State.HoursHealed);
        // A foe breaks the next one off. What was rested before counts towards the hour that is finished afterwards.
        game.Clock.Begin("rest", 8 * Hour);
        game = pass(game, Passing.Stopped);
        Assert.Equal((5 * Hour + 7 * Minute, 2), (game.Clock.Now, game.State.HoursHealed));
        Assert.Equal(8 - (5 - 2.5) - 5 / 60d, game.Clock.Passage!.Left!.Value / Hour, 9);
        game = pass(game, Passing.Over);
        Assert.Equal((8, 20 + 8 * 3), (game.State.HoursHealed, game.State.Health));
        Assert.Equal((int)(game.Clock.Now / Minute) - 150, game.State.Rounds);
        return game;
    });

    /// <summary>Nobody says how long it takes. It is over in the very minute, also when a foe broke it off on the way.</summary>
    [Fact]
    public void A_rest_until_you_are_whole_again_ends_when_you_are() => EachWay(() => new(20.25 * Hour, new()) { Foes = { 25 * Hour } }, (game, pass) =>
    {
        game.Clock.Begin("rest");
        game = pass(game, Passing.Stopped);
        Assert.Equal((25 * Hour, null), (game.Clock.Now, game.Clock.Passage!.Left));
        game = pass(game, Passing.Over);
        Assert.Equal((30.25 * Hour, Whole), (game.Clock.Now, game.State.Health));
        return game;
    });

    [Fact]
    public void A_paid_room_ends_a_rest_at_its_moment() => EachWay(() => new(22 * Hour, new() { RoomUntil = 27.25 * Hour }), (game, pass) =>
    {
        game.Clock.Begin("rest", 9 * Hour);
        game = pass(game, Passing.Stopped);
        Assert.Equal((27.25 * Hour, "room", 5), (game.Clock.Now, game.Clock.StoppedBy?.By, game.State.HoursHealed));
        return game;
    });

    /// <summary>The rent, the quest and the hireling are each told of on their day, in that order. Nothing but death lets you out.</summary>
    [Fact]
    public void A_month_in_prison_goes_day_by_day() => EachWay(() => Prisoner(ill: false), (game, pass) =>
    {
        game.Clock.Begin("prison", 30 * Day);
        game = pass(game, Passing.Over);
        Assert.Equal(
        [
            "day 7, 0: news: the band has come 140 miles and lost 3",
            "day 9, 12: the room is no longer yours",
            "day 12, 0: the quest's time is up",
            "day 14, 0: news: the band has come 280 miles and lost 5",
            "day 21, 0: news: the band has come 420 miles and lost 7",
            "day 21, 0: your hireling has had enough",
            "day 28, 0: news: the band has come 560 miles and lost 10",
            "day 30, 9: prison is over",
        ], game.Told);
        Assert.Equal(43_200, game.State.Rounds);
        Assert.Equal(0, game.State.HoursHealed);
        return game;
    });

    [Fact]
    public void An_illness_kills_on_its_ninth_day_and_not_on_the_thirtieth() => EachWay(() => Prisoner(ill: true), (game, pass) =>
    {
        game.Clock.Begin("prison", 30 * Day);
        game = pass(game, Passing.Stopped);
        Assert.Equal((9 * Day + 9 * Hour, "death", 0), (game.Clock.Now, game.Clock.StoppedBy?.By, game.State.Health));
        Assert.DoesNotContain(game.Told, told => told.Contains("room"));
        game.Clock.Passage!.GiveUp();
        return game;
    });

    /// <summary>Dagger #11055, #11178.</summary>
    [Fact]
    public void Whoever_is_far_away_goes_day_by_day_and_the_news_tells_where_they_were_on_its_day() => EachWay(() => new(12 * Hour, new()), (game, pass) =>
    {
        game.Clock.Begin("rest", 15 * Day);
        game = pass(game, Passing.Over);
        Assert.Equal(["day 7, 0: news: the band has come 140 miles and lost 3", "day 14, 0: news: the band has come 280 miles and lost 5"], game.Told.Where(told => told.Contains("news")));
        Assert.Equal((300, Enumerable.Range(1, 15).Count(day => Dangerous(day * Day))), (game.State.BandAt, game.State.BandLost));
        return game;
    });

    /// <summary>Dagger 3b8ce86cb: the training passes once, and the deadline that falls in it, or on its very end, waits its turn without being lost.</summary>
    [Theory]
    [InlineData(double.NaN, QuestStage.Done)]
    [InlineData(11, QuestStage.Failed)]
    [InlineData(13, QuestStage.Failed)]
    [InlineData(14, QuestStage.Done)]
    public void A_quest_that_trains_its_hero_passes_the_time_of_it_once(double until, QuestStage ends) => EachWay(() => new(10 * Hour, new() { QuestUntil = double.IsNaN(until) ? null : until * Hour }), (game, pass) =>
    {
        game.Clock.Look();
        Assert.Null(game.Clock.Passage);
        // They arrive in the hall, and the game says so.
        game.State = game.State with { InTheHall = true };
        game.Clock.Look();
        game.Clock.Look();
        game = pass(game, Passing.Over);
        Assert.Equal((13 * Hour, 1, ends, 180), (game.Clock.Now, game.State.Skill, game.State.Quest, game.State.Rounds));
        Assert.Single(game.Told, told => told.Contains("training begins"));
        return game;
    });

    /// <summary>The same in the middle of a rest: the deadline makes the quest act, and the rest is as long as it was to be.</summary>
    [Fact]
    public void Training_that_begins_during_a_rest_is_added_to_it() => EachWay(() => new(10 * Hour, new() { InTheHall = true, RoomUntil = 12 * Hour }), (game, pass) =>
    {
        game.Clock.Begin("rest", 6 * Hour);
        // The room running out is what makes it look again, and that stops the rest too.
        game = pass(game, Passing.Stopped);
        Assert.Equal(12 * Hour, game.Clock.Now);
        game = pass(game, Passing.Over);
        Assert.Equal((19 * Hour, 6, 1), (game.Clock.Now, game.State.HoursHealed, game.State.Skill));
        return game;
    });

    /// <summary>Dagger #9910: holidays are on the third, the fifth and the eighth.</summary>
    [Theory]
    [InlineData(6, "holiday 8")]
    [InlineData(5, null)]
    public void A_journey_over_three_holidays_tells_only_of_the_one_it_ends_on(int days, string? told) => EachWay(() => new(2.5 * Day, new()), (game, pass) =>
    {
        game.Clock.Begin("journey", days * Day);
        game = pass(game, Passing.Over);
        Assert.Equal(told, game.Told.SingleOrDefault(one => one.Contains("holiday"))?.Split(": ")[1]);
        return game;
    });

    /// <summary>Dagger #10866.</summary>
    [Fact]
    public void The_gates_are_open_in_the_morning_after_a_night() => EachWay(() => new(22 * Hour, new()), (game, pass) =>
    {
        game.Clock.Begin("rest", 9 * Hour);
        game = pass(game, Passing.Over);
        Assert.True(game.State.GatesOpen);
        return game;
    });

    private static MinuteGame Prisoner(bool ill) => new(9 * Hour, new() { RoomUntil = 9.5 * Day, QuestUntil = 12 * Day, DiesAt = ill ? 9 * Day + 9 * Hour : null }) { Foes = { 3 * Day } };

    /// <summary>Plays it through with time cut in each of the ways, and holds every end against that of one go.</summary>
    private static void EachWay(Func<MinuteGame> begin, Func<MinuteGame, Func<MinuteGame, Passing, MinuteGame>, MinuteGame> play)
    {
        string? whole = null;
        foreach ((string how, Func<Random, double> piece, bool saves) in Cuts)
        {
            Random dice = new(7);
            string world = play(begin(), (game, expected) =>
            {
                (MinuteGame after, Passing came) = Pass(game, () => piece(dice), () => saves && dice.Next(10) == 0);
                Assert.Equal(expected, came);
                return after;
            }).World();
            whole ??= world;
            Assert.True(whole == world, $"By {how} it should be\n{whole}\nand it is\n{world}");
        }
    }
}
