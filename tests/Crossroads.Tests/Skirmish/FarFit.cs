using System.Globalization;
using Crossroads.Skirmish;
using Crossroads.Tests.Border;
using RustyWorlds.Between;
using Xunit.Abstractions;

namespace Crossroads.Tests.Skirmish;

/// <summary>
/// Finds the numbers of the rule for far away (<see cref="FarValues"/>) from battles in which everybody is a person. Run it again whenever those have changed: with
/// SKIRMISH_FIGHTS=200 it takes some minutes, and what it says at the end goes into <see cref="FarValues.Measured"/>. It fits to one half of the battles and says how well that
/// does on the other. By itself it only checks that it runs.
/// </summary>
public sealed class FarFit(ITestOutputHelper says)
{
    private static readonly (int Blue, int Red)[] kinds = [(10, 10), (10, 8), (10, 6), (10, 13)];

    [Fact]
    public void Fits_far_to_near() => BorderPlay.OnAField((engine, session) =>
    {
        Barriers barriers = new(engine.Spatial, session);
        Fought[][] near = [.. kinds.Select(kind => Play(barriers, kind, Shows.Everybody, FarValues.Measured, Fought.Step, NearCounts.Fights))];
        (double Off, FarValues Values) best = (double.PositiveInfinity, default);
        float[] hits = Grid(.53f, .68f, .03f), asides = Grid(.44f, .64f, .04f), shifts = Grid(0, 6, 1);
        if (NearCounts.Fights < 20) (hits, asides, shifts) = ([.6f], [.5f, .6f], [2]);
        int many = Math.Max(NearCounts.Fights, 2);
        List<(double Off, FarValues Values)> tried = [];
        foreach (float hit in hits)
        foreach (float aside in asides)
        foreach (float shift in shifts)
        {
            FarValues values = FarValues.Measured with { Hits = hit, Aside = aside, Shifts = shift };
            double off = 0;
            for (int i = 0; i < kinds.Length; i++) off += Off(Half(near[i], 0), Play(barriers, kinds[i], Shows.Nobody, values, FarRule.Round, Math.Min(many, 100)));
            tried.Add((off, values));
            if (off < best.Off) best = (off, values);
        }
        foreach ((double off, FarValues values) in tried.OrderBy(one => one.Off).Take(5)) says.WriteLine(string.Create(CultureInfo.InvariantCulture, $"tried: {values} is off by {Math.Sqrt(off / kinds.Length):0.000}"));
        for (int i = 0; i < kinds.Length; i++)
        {
            says.WriteLine($"{kinds[i].Blue} against {kinds[i].Red}, near: {Many.Says(Half(near[i], 1))}");
            says.WriteLine($"{kinds[i].Blue} against {kinds[i].Red}, far:  {Many.Says(Play(barriers, kinds[i], Shows.Nobody, best.Values, Fought.Step, Math.Max(NearCounts.Fights, 2), from: 10_001))}");
        }
        says.WriteLine($"the best: {best.Values}");
        Assert.True(best.Off < double.PositiveInfinity);
    });

    private static float[] Grid(float from, float to, float by) => [.. Enumerable.Range(0, (int)MathF.Round((to - from) / by) + 1).Select(i => from + i * by)];
    private static Fought[] Half(Fought[] all, int which) => all.Length < 2 ? all : [.. all.Where((_, i) => i % 2 == which)];
    private static Fought[] Play(Barriers barriers, (int Blue, int Red) kind, Shows shows, FarValues values, double step, int many, int from = 1) =>
        [.. Enumerable.Range(from, many).Select(seed => Fought.Of(barriers, Crossroads.Skirmish.Skirmish.TenAndTen(kind.Blue, kind.Red, reserves: false), new() { Seed = (ulong)seed, Shows = shows, Far = values }, step: step))];

    /// <summary>How far one lot of battles is from another: how soon the first falls and a third is down, how long it takes, and how many of the winners fall.</summary>
    private static double Off(Fought[] near, Fought[] far)
    {
        (double, double First, double Third, double Over, double Fallen, double) a = Many.Of(near), b = Many.Of(far);
        double One(double own, double other, double least = 0) => Math.Pow((other - own) / Math.Max(own, least), 2);
        return One(a.First, b.First) / 2 + One(a.Third, b.Third) + One(a.Over, b.Over) + One(a.Fallen, b.Fallen, 2);
    }
}
