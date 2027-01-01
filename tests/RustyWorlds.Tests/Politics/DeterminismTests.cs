using System.Security.Cryptography;
using System.Text;

using RustyWorlds.Politics;

namespace RustyWorlds.Tests.Politics;

public sealed class DeterminismTests
{
    [Fact]
    public void The_same_seed_plays_the_same_game_and_another_seed_another()
    {
        string first = Trace(seed: null, years: 3);
        string again = Trace(seed: null, years: 3);
        string other = Trace(seed: 1, years: 3);

        Assert.Equal(first, again);
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(first)), SHA256.HashData(Encoding.UTF8.GetBytes(again)));
        Assert.NotEqual(first, other);
    }

    [Fact]
    public void A_year_is_fifty_two_weekly_turns_rounded_up_and_turns_carry_their_date()
    {
        Assert.Equal(52, TurnTrace.TurnsIn(1));
        Assert.Equal(515, TurnTrace.TurnsIn(10));
        TurnTrace turn = new(53, [], [], null, [], [], [], []);
        Assert.Equal(2, turn.Year);
        Assert.Equal(5, turn.Day);
        Assert.Equal(2, TurnTrace.YearOf(53));
        Assert.Equal(5, TurnTrace.DayOf(53));
    }

    private static string Trace(ulong? seed, int years)
    {
        Board board = Board.Create(TestBoards.ValleyTable(), TestBoards.ValleyCards(), seed);
        using StringWriter writer = new();
        for (int turn = 0; turn < TurnTrace.TurnsIn(years); turn++) BoardTraceWriter.WriteJsonLine(writer, BoardTurn.Play(board));
        return writer.ToString();
    }
}
