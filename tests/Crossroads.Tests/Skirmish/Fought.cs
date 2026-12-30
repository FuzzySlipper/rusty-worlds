using System.Globalization;
using System.Numerics;
using Crossroads.Battles;
using Crossroads.Skirmish;
using RustyWorlds.Between;

namespace Crossroads.Tests.Skirmish;

/// <summary>What came of one battle, counted from the first blow or hit.</summary>
/// <param name="Third">When the first company had lost a third.</param>
/// <param name="Ahead">When one side had lost one, two and three more than the other, and how many had fallen then of the one who lost fewer and of the other.</param>
internal sealed record Fought(string Winner, double First, double Third, double Over, int Blue, int Red, double[] Falls, (double At, int Fewer, int More)?[] Ahead)
{
    /// <summary>With hearts: how many of blue and red had run when it was over, who are in the two counts before too, and how many had come back by then.</summary>
    internal int BlueRan { get; init; }
    internal int RedRan { get; init; }
    internal int Back { get; init; }

    /// <summary>Of the side that lost: how many lay there when the first of them ran, when that was, and how long it was from there to the last who ran. Null if nobody ran.</summary>
    internal (int Lay, double At, double Took)? Rout { get; init; }

    internal const double Step = 1d / 60, Longest = 900;

    /// <summary>Plays one battle to its end, with the player where the walk has them.</summary>
    internal static Fought Of(Barriers barriers, IReadOnlyList<CompanyState> companies, SkirmishRules rules, Func<double, Vector3>? walk = null, Action<Crossroads.Skirmish.Skirmish>? each = null, double step = Step)
    {
        Vector3 away = new(0, 0, 400);
        Crossroads.Skirmish.Skirmish battle = new(barriers, companies, rules, walk?.Invoke(0) ?? away);
        while (battle.Winner is null && battle.Clock.Now < Longest)
        {
            battle.Step(step, walk?.Invoke(battle.Clock.Now) ?? away);
            each?.Invoke(battle);
        }
        return Of(battle);
    }

    internal static Fought Of(Crossroads.Skirmish.Skirmish battle)
    {
        (double At, string Side)[] all = [.. battle.Companies.SelectMany(one => one.Fallen.Select(fallen => (fallen.At, one.Side))).OrderBy(one => one.At)];
        int[] lost = new int[2];
        (double, int, int)?[] ahead = new (double, int, int)?[3];
        foreach ((double at, string side) in all)
        {
            lost[side == "blue" ? 0 : 1]++;
            int apart = Math.Abs(lost[0] - lost[1]);
            if (apart is >= 1 and <= 3) ahead[apart - 1] ??= (at, lost.Min(), lost.Max());
        }
        double Third(Company one) => one.Fallen.Count * 3 >= one.Full ? one.Fallen.Select(fallen => fallen.At).Order().ElementAt((one.Full + 2) / 3 - 1) : double.PositiveInfinity;
        return new(battle.Winner ?? "unended", all.Length > 0 ? all[0].At : 0, battle.Companies.Min(Third), battle.Clock.Now, lost[0], lost[1], [.. all.Select(one => one.At)], ahead)
        {
            BlueRan = Ran("blue"), RedRan = Ran("red"), Back = battle.Lost.Back, Rout = RoutOf(battle),
        };
        int Ran(string side) => battle.Companies.Where(one => one.Side == side).Sum(one => one.Fallen.Count(fallen => fallen.How == Gone.Ran));
    }

    private static (int, double, double)? RoutOf(Crossroads.Skirmish.Skirmish battle)
    {
        Fallen[] all = [.. battle.Companies.Where(one => one.Side != battle.Winner).SelectMany(one => one.Fallen).OrderBy(one => one.At)], ran = [.. all.Where(one => one.How == Gone.Ran)];
        return ran.Length == 0 || battle.Winner is null ? null : (all.Count(one => one.How != Gone.Ran && one.At <= ran[0].At), ran[0].At, ran[^1].At - ran[0].At);
    }
}

/// <summary>Many battles of one kind in a line of numbers.</summary>
internal static class Many
{
    internal static (double Wins, double First, double Third, double Over, double Fallen, double More) Of(IReadOnlyCollection<Fought> all) =>
        (all.Average(one => one.Winner == "blue" ? 1d : 0), all.Average(one => one.First), all.Average(one => one.Third), all.Average(one => one.Over), all.Average(one => (double)Math.Min(one.Blue, one.Red)), all.Average(one => (double)Math.Max(one.Blue, one.Red)));

    internal static string Says(IReadOnlyCollection<Fought> all)
    {
        (double wins, double first, double third, double over, double fewer, double more) = Of(all);
        return string.Create(CultureInfo.InvariantCulture, $"blue wins {100 * wins:0} in 100, first down {first:0.0} s, a third of a company {third:0.0} s, over {over:0.0} s ({Of(all, .1)} to {Of(all, .9)}), fallen {fewer:0.0} and {more:0.0}, unended {all.Count(one => one.Winner == "unended")}");
    }

    /// <summary>With hearts: who lay and who had run on either side, for those battles that one side won.</summary>
    internal static string Hearts(IReadOnlyCollection<Fought> all)
    {
        Fought[] won = [.. all.Where(one => one.Winner is "blue" or "red")];
        if (won.Length == 0) return "nobody won";
        double Mean(Func<Fought, int> blue, Func<Fought, int> red, bool winner) => won.Average(one => (double)((one.Winner == "blue") == winner ? blue(one) : red(one)));
        (int Lay, double At, double Took)[] routs = [.. won.Where(one => one.Rout is not null).Select(one => one.Rout!.Value)];
        string rout = routs.Length == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $"the first runs after {routs.Average(one => one.At):0.0} s with {routs.Average(one => one.Lay):0.0} down and the last {routs.Average(one => one.Took):0.0} s later; ");
        return string.Create(CultureInfo.InvariantCulture, $"{rout}of the losers {Mean(one => one.Blue - one.BlueRan, one => one.Red - one.RedRan, false):0.0} lay and {Mean(one => one.BlueRan, one => one.RedRan, false):0.0} had run, of the winners {Mean(one => one.Blue - one.BlueRan, one => one.Red - one.RedRan, true):0.0} and {Mean(one => one.BlueRan, one => one.RedRan, true):0.0}, {won.Average(one => one.Back):0.0} came back");
    }

    private static string Of(IReadOnlyCollection<Fought> all, double share) => all.Select(one => one.Over).Order().ElementAt((int)(share * (all.Count - 1))).ToString("0", CultureInfo.InvariantCulture);
}
