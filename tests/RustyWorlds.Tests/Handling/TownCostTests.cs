using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Handling;

/// <summary>What a step costs in a town full of doors, chests and people. Only what is near is asked, so the size of the town hardly counts.</summary>
public sealed class TownCostTests
{
    private const float Apart = 4, Seconds = 1f / 60;
    private static readonly Verb Opens = new("open", "Opens it."), Shuts = new("shut", "Shuts it.");
    private static readonly Shape Leaf = new(new Extent(new(-.7f, 0, -.05f), new(.7f, 2.5f, .05f)));

    /// <summary>
    /// How long it takes. By default it only sees that this runs, with little of each. To time it, on a machine that does nothing
    /// else, give RUSTY_WORLDS_TIMING the full path of a file for the figures and run this one test with -c Release.
    /// </summary>
    [Fact]
    public void The_time_a_town_takes_can_be_measured()
    {
        string? file = Environment.GetEnvironmentVariable("RUSTY_WORLDS_TIMING");
        List<string> lines = [];
        foreach ((int things, int people) in file is null ? [(20, 5)] : ((int, int)[])[(20, 1), (1000, 100)])
            Bed.Run([], bed =>
            {
                ClosedWays ways = new();
                Cottage game = new(new Barriers(bed.Engine.Spatial, bed.Session, new ShutDoors(ways)), ways);
                // Every second thing is a door, and the others are chests. The player stands in the middle, on the floor that there is.
                List<(string Id, Vector3 At)> doors = [];
                for (int i = 0; i < things; i++)
                {
                    Vector3 at = new((i % 40 - 20) * Apart, 0, (i / 40 - things / 80) * Apart);
                    if (i % 2 == 1) game.Add($"chest-{i}", at, new Lid());
                    else if (game.Add($"door-{i}", at, Leaf, 0, new Openable(game.Doorways, new(Opens, "Open"), new Use(Shuts, "Shut")) { Takes = .5f, WhenOpen = Leaf.Swung(new(-.7f, 0, 0), right: false) }, new ClosesWay(game.Doorways)))
                        doors.Add(($"door-{i}", at));
                }
                // The nearest doors have somebody in front of them, and the player has the nearest.
                doors.Sort(static (a, b) => a.At.LengthSquared().CompareTo(b.At.LengthSquared()));
                game.Walk(game.Player, doors[0].At + Vector3.UnitZ);
                (ActorId Who, string Door)[] at100 = [.. doors.Skip(1).Take(people).Select(door => (game.Put("keeper", door.At + Vector3.UnitZ), door.Id))];
                Assert.Equal(doors[0].Id, game.At(doors[0].At + Vector3.UnitY));
                List<Usable> near = [];
                List<Use> can = [];
                int step = 0, offered = 0, moved = 0;

                Time("nobody does anything", () => { });
                Time("everybody asks at every step what they could do", () =>
                {
                    foreach ((ActorId who, _) in at100)
                    {
                        near.Clear();
                        game.Uses.Near(who, game.Village.Roster.StandingOf(who).Feet, 1.5f, near);
                        foreach (Usable one in near)
                        {
                            can.Clear();
                            game.Uses.Of(who, one, can);
                            offered += can.Count;
                        }
                    }
                });
                Time("everybody opens or shuts their door once a second", () =>
                {
                    for (int i = step % 60; i < at100.Length; i += 60)
                        if (game.Uses.Begin(at100[i].Who, at100[i].Door) is null) moved++;
                });
                // They did do all of it while it was measured.
                Assert.True(offered >= step / 3 * at100.Length && moved >= step / 3 / 60 * at100.Length * .9f, $"{offered} offered and {moved} doors moved in {step} steps.");
                Assert.Empty(game.Warned);

                void Time(string what, Action theirs)
                {
                    int warm = file is null ? 5 : 1200, steps = file is null ? 175 : 6000;
                    for (int i = 0; i < warm; i++) Step(theirs);
                    double[] took = new double[steps];
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    for (int i = 0; i < steps; i++)
                    {
                        long from = Stopwatch.GetTimestamp();
                        Step(theirs);
                        took[i] = Stopwatch.GetElapsedTime(from).TotalMicroseconds;
                    }
                    double used = (GC.GetAllocatedBytesForCurrentThread() - before) / (double)steps;
                    Array.Sort(took);
                    lines.Add(string.Create(CultureInfo.InvariantCulture, $"a step, {doors.Count} doors, {things - doors.Count} chests, {people} people, {what}: median {took[steps / 2]:0.0} us, one in a hundred over {took[steps * 99 / 100]:0.0} us, most {took[^1]:0.0} us, {used:0} bytes of memory"));
                }

                void Step(Action theirs)
                {
                    step++;
                    theirs();
                    game.Pointing.Look(game.Gaze);
                    game.Doorways.Step(Seconds);
                    game.Things.Step(Seconds);
                    game.Uses.Step(Seconds);
                    game.Contents.Step();
                    // What the test itself writes down.
                    game.Told.Clear();
                    game.All.Clear();
                }
            });
        Assert.Equal(file is null ? 3 : 6, lines.Count);
        if (file is not null) File.WriteAllLines(file, lines);
    }
}
