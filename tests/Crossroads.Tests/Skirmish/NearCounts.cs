using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Crossroads.Battles;
using Crossroads.Skirmish;
using Crossroads.Tests.Border;
using RustyWorlds.Between;
using Xunit.Abstractions;

namespace Crossroads.Tests.Skirmish;

/// <summary>
/// How long a fight takes in which everybody is a person, and who wins it. It says what comes of it, and checks only that every fight ends. By itself it plays a few. For
/// numbers to go by, set SKIRMISH_FIGHTS to a hundred or more.
/// </summary>
public sealed class NearCounts(ITestOutputHelper says)
{
    private static readonly int fights = int.Parse(Environment.GetEnvironmentVariable("SKIRMISH_FIGHTS") ?? "2", CultureInfo.InvariantCulture);

    [Theory]
    [InlineData(10, 10)]
    [InlineData(10, 10, 1)]
    [InlineData(10, 8)]
    [InlineData(10, 6)]
    [InlineData(1, 1)]
    public void How_long_it_takes_near(int blue, int red, float gives = .3f) => BorderPlay.OnAField((engine, session) =>
    {
        const float step = 1f / 60;
        Barriers barriers = new(engine.Spatial, session);
        List<double> first = [], third = [], over = [], left = [];
        (int wins, int began, int hit, int guarded, int unended) = (0, 0, 0, 0, 0);
        double[] perMinute = new double[4];
        Stopwatch watch = Stopwatch.StartNew();
        long steps = 0;
        for (uint seed = 1; seed <= fights; seed++)
        {
            Company[] both = [new(new CompanyState("blue", "blue", "foot", blue)), new(new CompanyState("red", "red", "foot", red))];
            NearFight fight = new(barriers, both, seed) { GivesGround = gives };
            for (int i = 1; i <= Math.Max(blue, red); i++)
                foreach (Company one in seed % 2 == 0 ? both : [.. both.Reverse()])
                    if (i <= one.Full) fight.Comes(one, i, new((i - (one.Full + 1) / 2f) * 1.6f, 0, one == both[0] ? 8 : -8), one == both[0] ? 0 : MathF.PI);
            double now = 0, met = 0;
            while (both.All(one => one.Strength > 0) && now < 600)
            {
                fight.Step(now += step, step);
                steps++;
                if (met == 0 && fight.Counts.Began > 0) met = now;
            }
            if (both.All(one => one.Strength > 0)) unended++;
            // From when the first of them strikes.
            double[] falls = [.. both.SelectMany(one => one.Fallen).Select(one => one.At - met).Order()];
            first.Add(falls[0]);
            third.Add(both.Where(one => one.Fallen.Count * 3 >= one.Full).Min(one => one.Fallen[(one.Full + 2) / 3 - 1].At - met));
            over.Add(now - met);
            left.Add(both.Max(one => one.Strength));
            for (int i = 0; i < perMinute.Length; i++) perMinute[i] += falls.Count(at => at >= i * 15 && at < (i + 1) * 15) / (double)fights;
            if (both[0].Strength > 0) wins++;
            (began, hit, guarded) = (began + fight.Counts.Began, hit + fight.Counts.Hit, guarded + fight.Counts.Guarded);
        }
        Assert.Equal(0, unended);
        double seconds = watch.Elapsed.TotalSeconds;
        says.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{blue} against {red}, gives ground {gives}: blue wins {100d * wins / fights:0} in 100, first down {Of(first)}, a third of one side {Of(third)}, over {Of(over)}, left standing {left.Average():0.0}, unended {unended}"));
        says.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  fallen by quarter minutes: {string.Join(", ", perMinute.Select(one => one.ToString("0.0", CultureInfo.InvariantCulture)))}; {began / (double)fights:0} blows, of 100 hit {100d * hit / began:0} and are guarded {100d * guarded / began:0}; {seconds * 1e6 / steps:0} us a step"));
    });

    private static string Of(List<double> all)
    {
        all.Sort();
        return string.Create(CultureInfo.InvariantCulture, $"{all[all.Count / 2]:0} s ({all[all.Count / 10]:0} to {all[all.Count * 9 / 10]:0})");
    }
}
