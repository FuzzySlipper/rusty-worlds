using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Tests.Places.StandIns;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Places;

/// <summary>What places cost. What a game loads for them isn't in it: a floor here is one box.</summary>
public sealed class PlacesTimeTests
{
    private const string Land = "land";
    private const int People = 200, Houses = 1000, Crates = 10_000, Side = 256;

    /// <summary>
    /// How long each part takes. By default it only sees that this runs. To time it, on a machine that does nothing else, give
    /// RUSTY_WORLDS_TIMING the full path of a file for the figures and run this one test with -c Release.
    /// </summary>
    [Fact]
    public void The_time_places_take_can_be_measured()
    {
        string? file = Environment.GetEnvironmentVariable("RUSTY_WORLDS_TIMING");
        int tries = file is null ? 2 : 400, few = file is null ? 1 : 20;
        List<string> lines = [];
        Everyone(lines, tries);
        Ground(lines, few);
        Bed.Run([], bed => Trips(bed, lines, few));
        foreach (int doors in (int[])[20, 1000]) Bed.Run([new(new(-40, -1, -40), new(40, 0, 40))], bed => Ways(bed, lines, tries, doors));
        Assert.Equal(11, lines.Count);
        if (file is not null) File.WriteAllLines(file, lines);
    }

    /// <summary>A land in squares with a thousand houses in it, each dark and with a roof.</summary>
    private static Atlas Places()
    {
        Atlas atlas = new();
        Place land = atlas.Outermost(Land, Side).Says(Parish.Law, "the king").Says(Parish.Camp, true);
        for (int i = 0; i < Houses; i++)
            atlas.Joined($"house {i}", land, new Bounds(new(0, -1, 0), new(10, 5, 10)), new(i % 40 * 50, 0, i / 40 * 50)).Says(Parish.Roof, true).Varies(Parish.Dark, (_, outside) => MathF.Max(outside, .8f));
        return atlas;
    }

    private static void Everyone(List<string> lines, int tries)
    {
        Atlas atlas = Places();
        ParishGame game = new(atlas);
        ActorId[] all = [.. Enumerable.Range(0, People).Select(i => game.Put("guard", atlas.Innermost(new Spot(Land, new(i % 40 * 50 + 9.95f, 0, i / 40 * 50 + 5)))))];
        int roofs = 0;
        Time(lines, $"{People} people ask after a roof, the dark, the law and camping, among {Houses} houses", tries, () =>
        {
            foreach (ActorId who in all)
            {
                Spot at = game.Roster.Where(who)!.Value;
                if (atlas.Ask(Parish.Roof, at) && atlas.Ask(Parish.Dark, at) > .5f && atlas.Ask(Parish.Law, at) is not null && atlas.Ask(Parish.Camp, at)) roofs++;
            }
        });
        Assert.Equal(People * (tries + 1), roofs);
        float way = .1f;
        Time(lines, $"{People} people walk over a doorstep in one step", tries, () =>
        {
            foreach (ActorId who in all) game.Roster.Walk(who, game.Roster.StandingOf(who).Feet + new Vector3(way, 0, 0), 0);
            game.Edges.Step();
            way = -way;
        });
        Assert.All(all, who => Assert.Equal(tries % 2 != 0, game.PlaceOf(who).StartsWith("house", StringComparison.Ordinal)));
    }

    private static void Ground(List<string> lines, int tries)
    {
        Atlas atlas = Places();
        Dictionary<string, Spot> has = Enumerable.Range(0, Crates).ToDictionary(i => $"crate {i}", i => new Spot(Land, new(i % 100 * 2, 0, i / 100 * 2)));
        using Furnished game = new(atlas, has);
        Spot middle = new(Land, new(100, 0, 100));
        Stretch? ground = null;
        void Leave() => ground!.LetGo(game.Game.Roster, game.Things);
        Time(lines, $"ground comes with {Crates} things, each of which the game makes", tries, () => ground = game.Load(middle, 300), after: Leave);
        Time(lines, $"ground goes with {Crates} things, of which every tenth has been changed", tries, Leave, before: () =>
        {
            ground = game.Load(middle, 300);
            for (int i = 0; i < Crates; i += 10) if (!game.Lid($"crate {i}").Open) game.Lid($"crate {i}").Do(default, Handling.Lid.Opens);
        });
        string[] places = [.. game.Things.Remembered];
        Assert.True(places.Length > 1);
        ThingsState saved = game.Things.Read();
        Time(lines, $"every place there is forgotten, with {Crates / 10} changes in {places.Length} of them", tries, () =>
        {
            foreach (string place in places) game.Things.Forget(place);
        }, before: () => game.Things.Restore(saved));
        Assert.Empty(game.Things.Remembered);
    }

    private static void Trips(Bed bed, List<string> lines, int tries)
    {
        Atlas atlas = Places();
        using TripGame game = Errand.On(bed, atlas);
        Vector3 off = new(350 * Side, 0, 0), stands = new(325, 0, 330);
        Spot[] ends = [atlas.Innermost(new Spot(Land, stands)), atlas.Innermost(new Spot(Land, stands + off))];
        ulong floor = 10;
        int next = 1;
        Errand.Begin(bed, game, ends[0]);
        for (int i = 0; i < 4; i++) game.Hire("guard", new(1, 0, i - 1.5f));
        for (int i = 0; i < 2 * People; i++)
            game.Roster.Make(ActorOrigin.Made("child"), atlas.Innermost(new Spot(Land, new Vector3(312 + i % 20, 0, 334 + i % People / 20) + off * (i / People))));
        Crowd();
        Time(lines, $"the step in which the player arrives with four others 90 km off, and {People} people stay behind", tries, () => game.Update(), before: () =>
        {
            Assert.Null(game.Crossings.Ask(game.To(ends[next])));
            game.Update(2);
            Errand.Build(bed, game, floor++, ends[next], floor: 0);
            next = 1 - next;
        }, after: Crowd);
        Assert.Equal(tries + 1, game.Told.Count(line => line == "a spell: Arrived"));

        Spot here = ends[1 - next];
        float aside = 20;
        Time(lines, $"the scene's origin moves with {People + 5} people", tries, () =>
        {
            using OriginMove move = game.Origin.Prepare(here with { Feet = here.Feet + new Vector3(aside, 0, 0) });
            move.Commit();
            aside = 20 - aside;
        });

        // Those of this end are there again, and nobody but them and the player's company.
        void Crowd()
        {
            game.Roster.Belong(ends[1 - next].Place, []);
            game.Update(2);
            Assert.Equal(People + 5, game.Roster.Here.Count(who => game.Roster.PresenceOf(who) == Presence.Awake));
        }
    }

    /// <summary>Twenty doors stand on the ground the ways are for. The rest of a town's stand beyond it, half of them shut.</summary>
    private static void Ways(Bed bed, List<string> lines, int tries, int many)
    {
        Door[] all = [.. Enumerable.Range(0, many).Select(i => (Id: (ulong)i + 1, At: new Vector3(i % 5 * 15 - 31, 0, i / 5 * 15 - 25 + (i < 20 ? 0 : 15)), Shut: i >= 20 && i % 2 == 0))
            .Select(door => new Door(door.Id, door.At, door.At + new Vector3(1.2f, 2, .1f), door.Shut))];
        TestDoors doors = new(all);
        WalkGrid grid = bed.Grid(1, new(-39, -1, -39), new(39, 4, 39), .5, new ShutDoors(doors));
        Time(lines, $"the ways through 78 by 78 m with 20 of {many} doors are looked at, and nothing has changed", tries, () => Assert.False(grid.Update()));
        bool shut = false;
        Time(lines, "the same, and a door has been opened or shut", tries, () => Assert.True(grid.Update()), before: () => doors.Set(7, shut = !shut));
        Assert.Equal(doors.All.Count(door => door.Shut), grid.Solids);
    }

    /// <summary>Does it once first, so that nothing is new, and then times it so many times.</summary>
    private static void Time(List<string> lines, string what, int tries, Action does, Action? before = null, Action? after = null)
    {
        double[] took = new double[tries];
        for (int i = -1; i < tries; i++)
        {
            before?.Invoke();
            long from = Stopwatch.GetTimestamp();
            does();
            if (i >= 0) took[i] = Stopwatch.GetElapsedTime(from).TotalMilliseconds;
            after?.Invoke();
        }
        Array.Sort(took);
        lines.Add(string.Create(CultureInfo.InvariantCulture, $"{what}: median {took[tries / 2]:0.000} ms, 95th {took[tries * 95 / 100]:0.000} ms, most {took[^1]:0.000} ms"));
    }
}
