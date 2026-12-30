using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Crossroads.Skirmish;
using Crossroads.Tests.Border;
using RustyWorlds.Between;
using Xunit.Abstractions;

namespace Crossroads.Tests.Skirmish;

/// <summary>
/// How battles come out in which everybody is a person, or nobody. It says what comes of it, and checks only that every battle ends. By itself it plays a few. For numbers to go
/// by, set SKIRMISH_FIGHTS to a hundred or more.
/// </summary>
public sealed class NearCounts(ITestOutputHelper says)
{
    /// <summary>Only the ways that have one of these in their name (SKIRMISH_WAY, with | between them), or all.</summary>
    private static readonly string only = Environment.GetEnvironmentVariable("SKIRMISH_WAY") ?? "";

    internal static readonly int Fights = int.Parse(Environment.GetEnvironmentVariable("SKIRMISH_FIGHTS") ?? "2", CultureInfo.InvariantCulture);

    /// <summary>
    /// The ways to have the same battle: everybody a person, everybody a number, you come and go every ten seconds, or the border runs between two who fight. You only watch.
    /// The last three have you strike down the three of red who have borne least, twelve seconds in: near and staying, near and leaving, and everybody a person.
    /// </summary>
    private static readonly string[] ways = ["everybody", "nobody", "in and out", "at the edge"], struck = ["struck, everybody", "struck and stays", "struck and leaves"];

    [Theory]
    [InlineData(10, 10, false)]
    [InlineData(10, 8, false)]
    [InlineData(10, 6, false)]
    [InlineData(10, 10, true)]
    [InlineData(10, 13, false)]
    public void Near_and_far(int blue, int red, bool reserves) => Counts(blue, red, reserves, hearts: false);

    /// <summary>The same, and they can lose heart: a mob at 0, soldiers in the middle, and old soldiers at 1.</summary>
    [Theory]
    [InlineData(10, 10, false, .5f)]
    [InlineData(10, 8, false, .5f)]
    [InlineData(10, 6, false, .5f)]
    [InlineData(10, 10, true, .5f)]
    [InlineData(10, 13, false, .5f)]
    [InlineData(10, 10, false, 0)]
    [InlineData(10, 10, true, 0)]
    [InlineData(10, 13, false, 0)]
    [InlineData(10, 10, false, 1)]
    [InlineData(10, 10, true, 1)]
    [InlineData(10, 13, false, 1)]
    public void With_hearts(int blue, int red, bool reserves, float steady) => Counts(blue, red, reserves, hearts: true, steady);

    private void Counts(int blue, int red, bool reserves, bool hearts, float steady = .5f) => BorderPlay.OnAField((engine, session) =>
    {
        Barriers barriers = new(engine.Spatial, session);
        foreach (string way in red > blue || Fights < 20 && !reserves && red == blue ? [.. ways, .. struck] : ways)
        {
            if (only.Length > 0 && !only.Split('|').Any(way.Contains)) continue;
            Stopwatch watch = Stopwatch.StartNew();
            Fought[] all = [.. Enumerable.Range(1, Fights).Select(seed => Play(barriers, way, (ulong)seed, blue, red, reserves, hearts, steady))];
            double steps = all.Sum(one => one.Over) / Fought.Step;
            says.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{blue} against {red}{(reserves ? " with reserves" : "")}{(hearts ? $" with hearts at {steady}" : "")}, {way}: {Many.Says(all)};{(hearts ? $" {Many.Hearts(all)};" : "")} {watch.Elapsed.TotalMilliseconds * 1000 / steps:0} us a step"));
            for (int i = 0; i < 3 && !hearts && way is ("everybody" or "nobody"); i++)
            {
                (double At, int Fewer, int More)[] broken = [.. all.Where(one => one.Ahead[i] is not null).Select(one => one.Ahead[i]!.Value)];
                if (broken.Length > 0) says.WriteLine(string.Create(CultureInfo.InvariantCulture, $"   {blue} against {red}{(reserves ? " with reserves" : "")}, {way}, broken off at {i + 1} more: after {broken.Average(one => one.At):0.0} s, fallen {broken.Average(one => one.Fewer):0.0} and {broken.Average(one => one.More):0.0}, in {broken.Length} of {all.Length}"));
            }
            // Now and then the last two strike each other down at once, and then nobody is left.
            Assert.DoesNotContain(all, one => one.Winner == "unended");
        }
    });

    private static Fought Play(Barriers barriers, string way, ulong seed, int blue, int red, bool reserves, bool hearts, float steady)
    {
        const double strikes = 12;
        bool done = !way.StartsWith("struck", StringComparison.Ordinal);
        Shows shows = way.EndsWith("everybody", StringComparison.Ordinal) ? Shows.Everybody : way == "nobody" ? Shows.Nobody : Shows.Near;
        return Fought.Of(barriers, Crossroads.Skirmish.Skirmish.TenAndTen(blue, red, reserves), new() { Seed = seed, Shows = shows, SeesYou = false, Hearts = hearts, Soldiers = SoldiersHeart.Of(steady) },
            now => SkirmishTests.Walk(way == "struck and leaves" && now >= strikes ? "away" : way.StartsWith("struck", StringComparison.Ordinal) ? "there" : way, now), battle =>
            {
                if (done || battle.Clock.Now < strikes) return;
                done = true;
                foreach (NearState one in battle.Save().Near.Where(one => one.One >= 0 && battle.All[one.One].Of.Side == "red").OrderByDescending(one => one.Health).ThenBy(one => one.One).Take(3).ToArray()) battle.People.StrikeDown(battle.All[one.One]);
            });
    }
}
