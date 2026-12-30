using System.Diagnostics;
using System.Globalization;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Tests.Walking;

namespace RustyWorlds.Tests.Actors;

/// <summary>
/// What a step of many actors costs. Nothing here may use new memory but the Engine's own answers, which come in new arrays:
/// they are asked for again by themselves and set beside it.
/// </summary>
public sealed class CrowdTests
{
    private const float Seconds = 1f / 60;
    private const int Awake = 100, Asleep = 1000;

    /// <summary>Bytes an actor a step that count as none, as for walking: .NET's own count is out by a little.</summary>
    private const double None = 4;

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_hundred_awake_among_a_thousand_asleep_step_without_new_memory(bool pressure, bool chooses) => Bed.Run([], bed =>
    {
        PressureValues? values = pressure ? new() { Pause = 2, AtOnce = 2, Knows = 5, UnknownLast = true, FirstMisses = true } : null;
        bed.Grid(1, new(-19, -2, -19), new(19, 4, 19));
        Asked asked = Asked.Of(bed.Engine.Spatial);
        // Two alike, one that notes what it asks the Engine and one that asks it directly.
        Crowd recorded = new(bed, asked.Service, Awake, Asleep, values, chooses), direct = new(bed, bed.Engine.Spatial, Awake, Asleep, values, chooses);
        for (int i = 0; i < 150; i++)
        {
            recorded.Step(Seconds);
            direct.Step(Seconds);
        }
        Assert.Equal(recorded.WhereAwake(), direct.WhereAwake());
        Assert.Equal((Awake, Awake + Asleep), (direct.Roster.Awake.Length, direct.Roster.Here.Count));

        (int blows, int arrows, int moved) = (direct.Blows, direct.Arrows, direct.Moved);
        const int steps = 40;
        long all = 0, engines = 0;
        for (int i = 0; i < steps; i++)
        {
            asked.Clear();
            recorded.Step(Seconds);
            long before = GC.GetAllocatedBytesForCurrentThread();
            direct.Step(Seconds);
            long after = GC.GetAllocatedBytesForCurrentThread();
            for (int each = 0; each < asked.Steps.Count; each++) bed.Engine.Spatial.EvaluateNavigationStep(asked.Steps[each]);
            for (int each = 0; each < asked.Rays.Count; each++) bed.Engine.Spatial.CastRay(asked.Rays[each]);
            for (int each = 0; each < asked.Grids.Count; each++) bed.Engine.Spatial.ReadNavigationGrids(asked.Grids[each]);
            (all, engines) = (all + after - before, engines + GC.GetAllocatedBytesForCurrentThread() - after);
        }
        Assert.Equal(recorded.WhereAwake(), direct.WhereAwake());
        // They did do all of it while it was measured.
        Assert.True(direct.Blows - blows > 20 && direct.Arrows - arrows > 5 && direct.Moved - moved > steps, $"{direct.Blows - blows} blows, {direct.Arrows - arrows} arrows, {direct.Moved - moved} steps.");
        if (pressure) Assert.Contains(direct.Roster.Awake.ToArray(), who => direct.Strikes.PressureOn(who) is { Threats.Count: > 1 });
        double worlds = (all - engines) / (double)(Awake * steps);
        Assert.True(worlds < None, $"Worlds allocated {worlds:0.0} bytes an actor a step, beside the Engine's {engines / (Awake * steps)}.");
    });

    /// <summary>
    /// How long a step takes. By default it only sees that this runs. To time it, on a machine that does nothing else, give
    /// RUSTY_WORLDS_TIMING the full path of a file for the figures and run this one test with -c Release.
    /// </summary>
    [Fact]
    public void The_time_of_a_step_can_be_measured()
    {
        string? file = Environment.GetEnvironmentVariable("RUSTY_WORLDS_TIMING");
        int warm = file is null ? 5 : 600, steps = file is null ? 5 : 1200;
        List<string> lines = [];
        foreach ((int awake, int asleep, bool chooses) in ((int, int, bool)[])[(Awake, 0, false), (Awake, 0, true), (Awake, Asleep, false), (0, Asleep, false)])
            Bed.Run([], bed =>
            {
                bed.Grid(1, new(-19, -2, -19), new(19, 4, 19));
                Crowd crowd = new(bed, bed.Engine.Spatial, awake, asleep, chooses: chooses);
                for (int i = 0; i < warm; i++) crowd.Step(Seconds);
                double[] took = new double[steps];
                for (int i = 0; i < steps; i++)
                {
                    long from = Stopwatch.GetTimestamp();
                    crowd.Step(Seconds);
                    took[i] = Stopwatch.GetElapsedTime(from).TotalMilliseconds;
                }
                Array.Sort(took);
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"{awake} awake{(chooses ? " who choose from a list" : "")}, {asleep} asleep: median {took[steps / 2]:0.000} ms, 95th {took[steps * 95 / 100]:0.000} ms, most {took[^1]:0.000} ms"));
            });
        Assert.Equal(4, lines.Count);
        if (file is not null) File.WriteAllLines(file, lines);
    }
}
