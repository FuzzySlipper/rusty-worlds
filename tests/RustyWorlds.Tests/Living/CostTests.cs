using System.Diagnostics;
using System.Globalization;
using RustyWorlds.Actors;
using RustyWorlds.Living;
using static RustyWorlds.Tests.Living.Ward;

namespace RustyWorlds.Tests.Living;

/// <summary>What bodies cost: an ordinary step with a hundred people, and a month that passes at once.</summary>
public sealed class CostTests
{
    private static readonly EffectKind
        Poison = new("poison") { Every = 1, Takes = static (effect, _) => effect.Strength },
        Rash = new("rash") { Every = 7, Takes = static (_, _) => .01 },
        Blessing = new("blessing") { Changes = [new(Strength, 2)] };

    // So little that nobody goes down in two years. And so much that everyone does before five months are over, and then about
    // once a week, because they get up with five points and don't mend while they are poisoned.
    private const double Weak = .00005, Strong = .0005;

    private static readonly GaugeKind[] Gauges =
        [.. ((string[])["food", "warmth", "breath", "stamina", "rest"]).Select(static name => new GaugeKind(name, Rusty.Engine.Mechanics.TrackId.Parse(name)) { Marks = [new($"low {name}", .1, .5)] })];

    /// <summary>
    /// How long it takes. By default it only sees that this runs, with little of each. To time it, on a machine that does nothing
    /// else, give RUSTY_WORLDS_TIMING the full path of a file for the figures and run this one test with -c Release.
    /// </summary>
    [Fact]
    public void The_time_bodies_take_can_be_measured()
    {
        string? file = Environment.GetEnvironmentVariable("RUSTY_WORLDS_TIMING");
        List<string> lines = [];
        foreach ((string what, int effects, bool gauges) in ((string, int, bool)[])[("nothing on them", 0, false), ("three effects each", 3, false), ("three effects and five gauges each", 3, true)])
        {
            int people = file is null ? 5 : 100, warm = file is null ? 0 : 6000, steps = file is null ? 60 : 12000;
            Ward ward = Full(people, people, effects, gauges);
            // A step is a sixtieth of a second, in which a second of the game's time goes by.
            for (int i = 0; i < warm; i++) ward.Clock.Step(1.0 / 60);
            double[] took = new double[steps];
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < steps; i++)
            {
                long from = Stopwatch.GetTimestamp();
                ward.Clock.Step(1.0 / 60);
                took[i] = Stopwatch.GetElapsedTime(from).TotalMicroseconds;
            }
            double used = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)steps;
            Array.Sort(took);
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"a step, {people} people, {what}: median {took[steps / 2]:0.0} us, one in a hundred over {took[steps * 99 / 100]:0.0} us, {used:0} bytes of memory"));
        }
        foreach ((int here, int carry, double strength) in ((int, int, double)[])[(1, 1, Weak), (100, 1, Weak), (100, 100, Weak), (100, 100, Strong)])
        {
            (int p, int c, double days) = file is null ? (Math.Min(here, 5), Math.Min(carry, 5), 1) : (here, carry, 30);
            int warm = file is null ? 0 : 5, tries = file is null ? 2 : 20;
            Ward ward = Full(p, c, effects: 1, gauges: false, strength);
            for (int i = 0; i < warm; i++) ward.Sleep(days * Day);
            int told = ward.Told.Count;
            double[] took = new double[tries];
            for (int i = 0; i < tries; i++)
            {
                long from = Stopwatch.GetTimestamp();
                ward.Sleep(days * Day);
                took[i] = Stopwatch.GetElapsedTime(from).TotalMilliseconds;
            }
            // It did do all of it, every minute, and for everyone who carries it. Whoever is down has nothing left to lose.
            double all = (warm + tries) * days * Day * strength;
            Assert.Equal(c, ward.Lost.Count);
            if (strength == Weak) Assert.Equal(all, ward.Lost["guard 0 by poison"], all * 1e-6);
            double falls = ward.Told.Skip(told).Count(static one => one.Contains(" Down: ", StringComparison.Ordinal)) / (double)(c * tries);
            if (file is not null) Assert.InRange(falls, strength == Strong ? 3 : 0, strength == Strong ? 6 : 0);
            Array.Sort(took);
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"a month with a poison by the minute in {c} of {p} people{(strength == Strong ? $", who go down {falls:0.0} times each" : "")}: median {took[tries / 2]:0.0} ms, most {took[^1]:0.0} ms"));
        }
        Assert.Equal(7, lines.Count);
        if (file is not null) File.WriteAllLines(file, lines);

        static Ward Full(int people, int carry, int effects, bool gauges, double strength = Weak)
        {
            Ward ward = new([Poison, Rash, Blessing]) { Has = gauges ? Gauges : [], RateBy = static (_, _, gauge, _) => gauge == Gauges[0] ? -.0001 : .0001 };
            string[] names = [.. Enumerable.Range(0, people).Select(static i => $"guard {i}")];
            ward.Admit(names);
            foreach ((string name, int number) in names.Take(carry).Select(static (name, i) => (name, i)))
            {
                // Each of them a little stronger than the one before, so that no two go down at one moment.
                if (effects > 0) ward.Give(name, Poison, strength * (1 + number * .003));
                if (effects > 1) ward.Give(name, Rash);
                if (effects > 2) ward.Give(name, Blessing, lasts: 1000 * Day);
            }
            return ward;
        }
    }
}
