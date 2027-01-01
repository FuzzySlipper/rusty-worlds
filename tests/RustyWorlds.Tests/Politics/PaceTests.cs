
using RustyWorlds.Politics;

namespace RustyWorlds.Tests.Politics;

/// <summary>Ten years on the generic valley table, played once for every pace check here.</summary>
public sealed class TenValleyYears
{
    public TenValleyYears()
    {
        Board = Board.Create(TestBoards.ValleyTable(), TestBoards.ValleyCards());
        Turns = [.. Enumerable.Range(0, TurnTrace.TurnsIn(10)).Select(_ => BoardTurn.Play(Board))];
    }

    public Board Board { get; }

    public IReadOnlyList<TurnTrace> Turns { get; }

    /// <summary>How many weeks pass, on average, between <paramref name="seat"/>'s card plays.</summary>
    public double WeeksPerPlay(string seat) =>
        (double)Turns.Count / Turns.Sum(turn => turn.Moves.Count(move => move.Seat == seat && move.Card != Gathering.Id));
}

public sealed class PaceTests(TenValleyYears run) : IClassFixture<TenValleyYears>
{
    [Fact]
    public void Across_the_table_seats_play_cards_regularly_every_year()
    {
        Assert.All(run.Board.Seats, seat => Assert.InRange(run.WeeksPerPlay(seat.Id), 1.0, 6.0));
    }

    [Fact]
    public void Slow_moves_arrive_and_secret_moves_are_played()
    {
        ArrivalTrace[] arrivals = [.. run.Turns.SelectMany(turn => turn.Arrivals)];

        Assert.NotEmpty(arrivals);
        Assert.Contains(arrivals, arrival => arrival.Outcome == MoveOutcome.Resolved);
        Assert.Contains(run.Turns.SelectMany(turn => turn.Moves), move => move.Visibility == Visibility.Secret);
    }

    [Fact]
    public void Regions_experience_supply_pressure_and_seats_make_trade_agreements()
    {
        BoardChange[] supply = [.. run.Turns.SelectMany(turn => turn.Upkeep).Where(change => change.Field == "supply")];
        BoardChange[] deals = [.. run.Turns.SelectMany(turn => turn.Upkeep.Concat(turn.Arrivals.SelectMany(arrival => arrival.Changes))
            .Concat(turn.Moves.SelectMany(move => move.Changes))).Where(change => change.Field.StartsWith("deal:", StringComparison.Ordinal))];

        Assert.NotEmpty(supply);
        Assert.Contains(deals, change => change.From == "none" && !change.To.StartsWith("refused", StringComparison.Ordinal));
    }

    [Fact]
    public void Neighbouring_crowns_go_to_war_and_make_peace()
    {
        BoardChange[] wars = [.. run.Turns.SelectMany(turn => turn.Wars.Concat(turn.Arrivals.SelectMany(arrival => arrival.Changes))
            .Concat(turn.Moves.SelectMany(move => move.Changes))).Where(change => change.Field.StartsWith("war:", StringComparison.Ordinal))];

        Assert.Contains(wars, change => change.From == "none");
        Assert.Contains(wars, change => change.From != "none");
    }

    [Fact]
    public void No_capital_changes_hands()
    {
        Assert.All(run.Board.Seats.Where(seat => seat.Kind == SeatKind.Crown), seat => Assert.Equal(seat.Id, run.Board.Region(seat.Home!).Allegiance));
    }
}
