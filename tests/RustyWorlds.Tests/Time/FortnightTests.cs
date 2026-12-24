using System.Diagnostics;
using System.Globalization;
using RustyWorlds.Actors;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Time;

/// <summary>What it costs to have a lot of time pass at once: with much that is due, with many people here, and by the minute.</summary>
public sealed class FortnightTests
{
    private const double Day = 24, Minute = 1 / 60d;

    /// <summary>
    /// How long it takes. By default it only sees that this runs, with little of each. To time it, on a machine that does nothing
    /// else, give RUSTY_WORLDS_TIMING the full path of a file for the figures and run this one test with -c Release.
    /// </summary>
    [Fact]
    public void The_time_a_fortnight_takes_can_be_measured()
    {
        string? file = Environment.GetEnvironmentVariable("RUSTY_WORLDS_TIMING");
        int warm = file is null ? 0 : 5, tries = file is null ? 2 : 20;
        List<string> lines = [];
        foreach ((string what, int days, int due, int people, bool rounds) in ((string, int, int, int, bool)[])
            [("a fortnight", 14, 1000, 100, false), ("a fortnight", 14, 1000, 0, false), ("a month by the minute", 30, 10, 100, true), ("a month by the minute", 30, 10, 0, true)])
            Bed.Run([], bed =>
            {
                (int d, int n, int p) = file is null ? (1, Math.Min(due, 50), Math.Min(people, 5)) : (days, due, people);
                World world = new(new Crowd(bed, bed.Engine.Spatial, p, 0), n, rounds);
                for (int i = 0; i < warm; i++) world.Pass(d * Day);
                double[] took = new double[tries];
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < tries; i++)
                {
                    long from = Stopwatch.GetTimestamp();
                    world.Pass(d * Day);
                    took[i] = Stopwatch.GetElapsedTime(from).TotalMilliseconds;
                }
                long used = (GC.GetAllocatedBytesForCurrentThread() - before) / tries;
                // It did do all of it, and each thing once.
                int all = warm + tries;
                Assert.Equal((n * all, rounds ? all * d * 24 * 60 : 0, all * d), (world.Happened, world.Rounds, world.Days));
                // Added up a minute at a time for a hundred people, it is a hundred million sums, and they round.
                double lived = p * all * d * Day;
                Assert.InRange(world.People.CaughtUp, lived * (1 - 1e-7), lived * (1 + 1e-7));
                Array.Sort(took);
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"{what}, {n} due, {p} people here: median {took[tries / 2]:0.0} ms, most {took[^1]:0.0} ms, {used / 1024d:0.0} KB of memory"));
            });
        Assert.Equal(4, lines.Count);
        if (file is not null) File.WriteAllLines(file, lines);
    }

    /// <summary>What any game has a few of, and beside it so many things that each have a moment and a line of their own, which is the dearest way to have them.</summary>
    private sealed class World : ITimeRules
    {
        private readonly Clock clock;
        private readonly double?[] due;
        private Level fed = new(1, 0), wet = new(0, 0);

        internal World(Crowd people, int many, bool rounds)
        {
            People = people;
            due = new double?[many];
            // Everyone has something to heal all the while.
            foreach (ActorId who in people.Roster.Awake.ToArray()) people.Harm.Hurt(who, new Blow(5e8, "test"));
            clock = null!;
            clock = new Clock(this,
            [
                new Turns("the light", static now => Math.Floor(now / 12) * 12 + 12),
                new Turns("the weather", static now => Math.Floor(now / 3) * 3 + 3),
                new Steady("people", stretch => People.Roster.Pass(stretch.To)),
                new Steady("food", stretch => fed = fed.Pass(stretch, -.02)),
                new Steady("wetness", stretch => wet = wet.Pass(stretch, stretch.From % 9 < 3 ? .5 : -.2)),
                new Due("a meal", () => fed.Reaches(.2, clock.Now, -.02), at => fed = fed.Set(at, 1)),
                .. Enumerable.Range(0, many).Select(i => new Due($"rent {i}", () => due[i], _ => { due[i] = null; Happened++; })),
                new Every("a roll", 1, _ => { }),
                new Every("wages", Day, _ => Days++),
                .. rounds ? (Timed[])[new Every("a round", Minute, _ => Rounds++)] : [],
                new LooksAgain("a quest", _ => false),
                new AtAStop("people", _ => People.Roster.Place()),
            ], 0);
        }

        internal Crowd People { get; }
        internal int Happened { get; private set; }
        internal int Rounds { get; private set; }
        internal int Days { get; private set; }

        internal void Pass(double hours)
        {
            // Spread over all of it, and in no order.
            for (int i = 0; i < due.Length; i++) due[i] = clock.Now + hours * ((i * 617L % 1009 + .5) / 1010);
            clock.Begin("rest", hours);
            Assert.Equal(Passing.Over, clock.Pass());
        }
    }
}
