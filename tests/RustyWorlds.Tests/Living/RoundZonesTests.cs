using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Living;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;
using static RustyWorlds.Tests.Living.Ward;

namespace RustyWorlds.Tests.Living;

/// <summary>People on the real Engine's ground who go round a zone, wait before it, go through it, or get out of it.</summary>
public sealed class RoundZonesTests
{
    private const float Seconds = 1f / 60, Speed = 2;
    private static readonly EffectKind Burns = new("burns") { Every = 60, AtOnce = true, Takes = static (_, _) => 1 };
    private static readonly ZoneKind Oil = new("oil", Burns, ZoneShape.Round(2.2f, 1.5f)), Trench = new("trench", Burns, ZoneShape.Box(new(3, .8f), 1.5f)),
        Fire = new("fire", Burns, ZoneShape.Box(new(1.9f, 3), 1.5f));

    // A lane four metres wide and twelve long, north to south. Beside it one can go round, unless that is shut.
    private static readonly Solid[] Lane = [new(new(-5, 0, -6), new(-2, 3, 6)), new(new(2, 0, -6), new(5, 3, 6))];
    private static readonly Solid[] Only = [new(new(-12, 0, -6), new(-2, 3, 6)), new(new(2, 0, -6), new(12, 3, 6))];
    private static readonly Vector3 South = new(0, 0, 9), North = new(0, 0, -9);

    [Fact]
    public void Whoever_knows_of_it_goes_round_and_whoever_does_not_goes_through() => Bed.Run(Lane, bed =>
    {
        foreach (ZoneKind kind in (ZoneKind[])[Oil, Trench])
        {
            Street street = new(bed, "knows", "comes") { Knows = static name => name == "knows" };
            street.Put("knows", South);
            // From the other end, so that the one who goes round doesn't press the other along with them.
            street.Put("comes", North);
            Zone oil = street.Ward.Zones.Lay(kind, Place, default);
            street.Walk(20, name => name == "knows" ? North : South);
            Assert.True(street.Within["knows"] == 0 && street.Within["comes"] > 40, $"{kind}: {street}");
            Assert.True(street.FeetOf("knows").Z < -8.5f && street.FeetOf("comes").Z > 8.5f, $"{kind}: {street}");
            street.Ward.Zones.End(oil);
        }
    });

    /// <summary>In a gap where two only just get by each other. Whoever leaves something out still minds the others.</summary>
    [Fact]
    public void Two_who_leave_out_different_zones_still_make_way_for_each_other() => Bed.Run([new(new(-1.3f, 0, -6), new(-1, 3, 6)), new(new(1, 0, -6), new(1.3f, 3, 6))], bed =>
    {
        foreach (bool zones in (bool[])[true, false])
        {
            Street street = new(bed, "ann", "bob");
            // Each has a ward of their own across the whole gap, which does nothing to them.
            if (zones) foreach (string name in street.Names) street.Ward.Zones.Lay(Trench, Place, new(0, 0, name == "ann" ? 2 : -2), by: street.Ward.Of(name));
            street.Knows = _ => !zones;
            street.Put("ann", new(0, 0, 5));
            street.Put("bob", new(0, 0, -5));
            street.Walk(12, static name => name == "ann" ? new(0, 0, -5) : new(0, 0, 5));
            Assert.True(street.Closest > -.03f, $"{-street.Closest:0.00} m into each other, {(zones ? "with" : "without")} zones.");
            Assert.True(street.FeetOf("ann").Z < -4.5f && street.FeetOf("bob").Z > 4.5f, $"{street.FeetOf("ann")} {street.FeetOf("bob")}, {(zones ? "with" : "without")} zones.");
        }
    });

    /// <summary>A mage lays a ward across the lane, and walks through it with a friend whom it spares. The other two go round.</summary>
    [Fact]
    public void Whom_a_ward_spares_goes_through_it_and_the_others_go_round() => Bed.Run(Lane, bed =>
    {
        Street street = new(bed, "mage", "friend", "ann", "bob");
        street.Ward.Spared = (_, name) => name == "friend";
        for (int i = 0; i < 4; i++) street.Put(street.Names[i], South + new Vector3(i - 1.5f, 0, 0));
        street.Ward.Zones.Lay(Trench, Place, default, by: street.Ward.Of("mage"));
        street.Walk(20, name => North with { X = Array.IndexOf(street.Names, name) - 1.5f });
        Assert.All(street.Names, name => Assert.True(street.FeetOf(name).Z < -8.5f, $"{street}"));
        Assert.All((string[])["mage", "friend"], name => Assert.True(street.Within[name] > 20, $"{street}"));
        Assert.All((string[])["ann", "bob"], name => Assert.Equal(0, street.Within[name]));
    });

    /// <summary>She is on her way straight at it when she sees it, and turns off. He sees it once he stands in it, gets out by the nearest way and doesn't go back in.</summary>
    [Fact]
    public void Whoever_learns_of_it_on_the_way_goes_round_from_there_and_out_if_they_are_in_it() => Bed.Run(Lane, bed =>
    {
        HashSet<string> know = [];
        Street street = new(bed, "ann", "bob") { Knows = know.Contains };
        street.Put("ann", South);
        street.Put("bob", South + new Vector3(1, 0, -4));
        street.Ward.Zones.Lay(Oil, Place, default);
        Vector3? wayOut = null;
        int since = 0;
        for (int i = 0; i < 30 * 60; i++)
        {
            if (street.FeetOf("ann").Z < 4.5f) know.Add("ann");
            if (!know.Contains("bob") && street.Within["bob"] == 10)
            {
                know.Add("bob");
                wayOut = street.WayOut("bob");
                since = i;
            }
            bool isIn = street.Ward.Zones.Shunned(street.Ward.Of("bob"), street.FeetOf("bob")) is not null;
            if (!isIn && wayOut is Vector3 at && Vector3.Distance(street.FeetOf("bob"), at) < .3f) wayOut = null;
            // It is a metre at the most, at two metres a second.
            if (know.Contains("bob")) Assert.True(!isIn || i - since < 60, $"Still in it after {i - since} steps: {street}");
            street.Step(name => name == "bob" && wayOut is Vector3 to ? to : North with { X = name == "ann" ? 0 : 1 });
        }
        Assert.All(street.Names, name => Assert.True(street.FeetOf(name).Z < -8.5f, $"{street}"));
        Assert.True(street.Within["ann"] == 0 && street.Within["bob"] is > 10 and < 70, $"{street}");
    });

    /// <summary>She knows of the first fire and not of the second, which lies on her way behind it. She goes round the one, and into the other.</summary>
    [Fact]
    public void Whoever_knows_of_one_fire_does_not_go_round_another_they_never_saw() => Bed.Run([], bed =>
    {
        Street street = new(bed, "ann", "bob");
        street.Put("ann", South);
        street.Put("bob", South + new Vector3(6, 0, 0));
        Zone first = street.Ward.Zones.Lay(Oil, Place, new(0, 0, 4)), second = street.Ward.Zones.Lay(Trench, Place, new(0, 0, -5)), other = street.Ward.Zones.Lay(Trench, Place, new(6, 0, -5));
        // He knows of all three, and she of the first alone.
        street.Ward.AvoidsIt = (zone, name) => name == "bob" || zone == first;
        int inFirst = 0, inSecond = 0;
        for (int i = 0; i < 15 * 60; i++)
        {
            street.Step(static name => North with { X = name == "ann" ? 0 : 6 });
            if (first.Holds(street.FeetOf("ann"))) inFirst++;
            if (second.Holds(street.FeetOf("ann"))) inSecond++;
        }
        Assert.True(inFirst == 0 && inSecond > 20 && street.Within["bob"] == 0, $"{inFirst} and {inSecond} steps in them. {street}");
        Assert.All(street.Names, name => Assert.True(street.FeetOf(name).Z < -8.5f, $"{street}"));
    });

    /// <summary>The Engine's crowd hears a few steps later that a fire is out. Whoever never knew of it must not shy away from it for those steps.</summary>
    [Fact]
    public void Whoever_never_knew_of_it_walks_on_evenly_as_it_begins_and_as_it_ends() => Bed.Run(Lane, bed =>
    {
        Street street = new(bed, "ned") { Knows = static _ => false };
        street.Put("ned", South);
        Zone? fire = null;
        for (int i = 0; i < 6 * 60; i++)
        {
            if (i == 60) fire = street.Ward.Zones.Lay(Oil, Place, default);
            if (i == 150) street.Ward.Zones.End(fire!);
            Vector3 before = street.FeetOf("ned");
            street.Step(static _ => North);
            Vector3 went = street.FeetOf("ned") - before;
            if (i > 30) Assert.True(went.Length() > Speed * Seconds * .97f && MathF.Abs(went.X) < .002f, $"At step {i} they went {went}.");
        }
    });

    /// <summary>They know of it and go through all the same: by the shortest way across it, and not the way that is shortest without it.</summary>
    [Fact]
    public void Whoever_dares_to_go_through_still_takes_the_shortest_way_through_it() => Bed.Run(Only, bed =>
    {
        foreach (bool ignores in (bool[])[false, true])
        {
            Street street = new(bed, "ann") { Knows = static _ => false };
            street.Ward.IgnoresIt = (_, _) => ignores;
            // It lies askew. In the west of the lane it is thin, and in the middle and the east it is a metre and a half and more.
            street.Ward.Burns = static feet => MathF.Abs(feet.Z) < .4f + .5f * MathF.Max(0, feet.X + 1.5f);
            street.Put("ann", South);
            street.Ward.Zones.Lay(Fire, Place, default);
            float at = 0;
            for (int i = 0; i < 12 * 60; i++)
            {
                street.Step(static _ => North);
                if (MathF.Abs(street.FeetOf("ann").Z) < .1f) at = street.FeetOf("ann").X;
            }
            Assert.True(street.FeetOf("ann").Z < -8.5f, $"{street}");
            if (ignores) Assert.InRange(at, -.3f, .3f);
            else Assert.True(at < -.9f, $"Through it at {at:0.0}.");
        }
    });

    /// <summary>Seven fires, and a hundred people of whom no two know of the same ones. They set off twenty at a time. Each gets where they go, and nobody walks into one they know of.</summary>
    [Fact]
    public void A_hundred_people_who_each_know_of_others_all_get_there() => Bed.Run([], bed =>
    {
        ZoneKind strip = new("strip", Burns, ZoneShape.Box(new(1, .3f), 1.5f));
        string[] names = [.. Enumerable.Range(0, 100).Select(static i => $"p{i}")];
        Street street = new(bed, [strip], names);
        Zone[] fires = [.. Enumerable.Range(0, 7).Select(i => street.Ward.Zones.Lay(strip, Place, new(-9 + i * 3, 0, i % 2 == 0 ? 0 : -1.5f)))];
        street.Ward.AvoidsIt = (zone, name) => (int.Parse(name[1..]) >> Array.IndexOf(fires, zone) & 1) != 0;
        for (int i = 0; i < 100; i++) street.Put($"p{i}", Spot(i, 6));
        Dictionary<string, int> known = names.ToDictionary(static name => name, static _ => 0);
        for (int i = 0; i < 40 * 60 && names.Any(name => street.FeetOf(name).Z > -4.5f); i++)
        {
            street.Step(name => int.Parse(name[1..]) is int p && i >= p / 20 * 4 * 60 ? Spot(p, -10) : null);
            foreach (string name in names) if (street.Ward.Zones.Shunned(street.Ward.Of(name), street.FeetOf(name)) is not null) known[name]++;
        }
        Assert.All(known, static one => Assert.True(one.Value == 0, $"{one.Key} was in one they know of for {one.Value} steps."));
        Assert.All(names, name => Assert.True(street.FeetOf(name).Z < -4.5f, $"{name} is at {street.FeetOf(name)}."));
        Assert.True(names.Count(name => street.Within[name] > 0) > 20);

        static Vector3 Spot(int i, float z) => new(-9.5f + i % 20, 0, z + i / 20);
    });

    /// <summary>A ward right across the only way, and six on either side who press to get past each other. They have waited long, and still it is no door.</summary>
    [Fact]
    public void Nobody_is_pressed_into_what_keeps_them_out_however_long_they_wait() => Bed.Run(Only, bed =>
    {
        Street street = new(bed, [Wall], [.. Enumerable.Range(0, 12).Select(static i => $"p{i}")]) { Patience = static _ => 1 };
        street.Ward.KeepsOutOf = static (_, _) => true;
        for (int i = 0; i < 12; i++) street.Put($"p{i}", new(i / 2 % 3 - 1, 0, (i % 2 == 0 ? 1 : -1) * (3 + i / 6)));
        street.Ward.Zones.Lay(Wall, Place, default);
        street.Walk(20, name => int.Parse(name[1..]) is int i ? new(i / 2 % 3 - 1, 0, (i % 2 == 0 ? -1 : 1) * 8) : default);
        Assert.All(street.Within, static one => Assert.Equal(0, one.Value));
        Assert.All(street.Names, name => Assert.Equal(int.Parse(name[1..]) % 2 == 0, street.FeetOf(name).Z > 0));
        // They did press: some stand right before it.
        Assert.Contains(street.Names, name => MathF.Abs(street.FeetOf(name).Z) < 1);
    });

    /// <summary>In a press the crowd moves people by less than a tenth of a millimetre a step, which counts as standing. That doesn't carry them over the edge either.</summary>
    [Fact]
    public void Whoever_is_pressed_along_hardly_at_all_does_not_creep_over_the_edge() => Bed.Run(Only, bed =>
    {
        Street street = new(bed, [Oil], ["ann"], new Creeps(bed.Engine.Crowd));
        street.Put("ann", new(0, 0, 2.2f));
        for (int i = 0; i < 10; i++) street.Step(static _ => North);
        float before = street.FeetOf("ann").Z;
        street.Step(static _ => North);
        float stands = street.FeetOf("ann").Z, edge = stands - .0003f;
        Assert.InRange(before - stands, .00001f, .0001f);
        street.Ward.Zones.Lay(Oil, Place, new(0, 0, edge - 2.2f));
        street.Walk(2, static _ => North);
        Assert.Equal(0, street.Within["ann"]);
        Assert.InRange(street.FeetOf("ann").Z, edge, edge + .0002f);
    });

    /// <summary>The way round is far longer than the grid's price for going through. For a danger that is a reason to wait and dare, and for a ward it would be to stand there for good.</summary>
    [Fact]
    public void What_keeps_somebody_out_can_be_dearer_than_any_way_round() => Bed.Run([new(new(-12, 0, -.5f), new(-2, 3, .5f)), new(new(2, 0, -.5f), new(10, 3, .5f))], bed =>
    {
        foreach (bool dear in (bool[])[false, true])
        {
            ZoneKind ward = dear ? new("ward", Burns, ZoneShape.Box(new(2, .3f), 2)) { Costs = 10_000 } : new("ward", Burns, ZoneShape.Box(new(2, .3f), 2)) { Costs = 2 };
            Street street = new(bed, [ward], ["ann"]);
            street.Ward.KeepsOutOf = static (_, _) => true;
            street.Put("ann", new(-1, 0, 4));
            street.Ward.Zones.Lay(ward, Place, default);
            street.Walk(20, static _ => new(-1, 0, -4));
            Assert.Equal((dear, 0), (street.FeetOf("ann").Z < -3.5f, street.Within["ann"]));
        }
    });

    /// <summary>
    /// She stands in gas that fills the lane from wall to wall, near its northern end. What lies there, and what in the south, says where she goes, and never does she go into what keeps
    /// her out. The gas goes from 3 to -3, and she is at -2.
    /// </summary>
    [Theory]
    [InlineData("nothing", "nothing", "north")]
    [InlineData("ward", "nothing", "south")]
    [InlineData("fire", "nothing", "south")]
    [InlineData("fire", "ward", "north through it")]
    [InlineData("ward", "fire", "south through it")]
    [InlineData("fire", "fire", "north through it")]
    [InlineData("ward", "ward", "stays")]
    public void Whoever_is_in_a_danger_gets_out_by_the_best_way_there_is(string north, string south, string goes) => Bed.Run(Only, bed =>
    {
        Street street = new(bed, [Gas, Wall, Strip], ["ann"]);
        street.Ward.KeepsOutOf = static (zone, _) => zone.Kind == Wall;
        street.Put("ann", new(0, 0, -2));
        Zone gas = street.Ward.Zones.Lay(Gas, Place, default);
        Zone?[] ends = [Beyond(north, -3.4f), Beyond(south, 3.4f)];
        int[] steps = [0, 0];
        for (int i = 0; i < 8 * 60; i++)
        {
            street.Step(name => street.Ward.Zones.WayOut(street.Ward.Of(name), street.Known, new(16, 1, 8)));
            for (int end = 0; end < 2; end++) if (ends[end]?.Holds(street.FeetOf("ann")) == true) steps[end]++;
        }
        Vector3 feet = street.FeetOf("ann");
        string went = $"She is at {feet:0.00} and was {steps[0]} steps in the north and {steps[1]} in the south.";
        if (goes == "stays")
        {
            // As far from the middle of it as she can be, and she keeps to it.
            Assert.True(gas.Holds(feet) && feet.Z < -2.2f, went);
            street.Walk(2, name => street.Ward.Zones.WayOut(street.Ward.Of(name), street.Known, new(16, 1, 8)));
            Assert.True(Vector3.Distance(feet, street.FeetOf("ann")) < .1f, went);
        }
        else Assert.True(!gas.Holds(feet) && ends.All(end => end?.Holds(feet) != true) && (feet.Z < 0) == goes.StartsWith("north", StringComparison.Ordinal), went);
        Assert.True((steps[0] > 0, steps[1] > 0) == (goes == "north through it", goes == "south through it"), went);

        Zone? Beyond(string what, float z) => what == "nothing" ? null : street.Ward.Zones.Lay(what == "ward" ? Wall : Strip, Place, new(0, 0, z));
    });

    /// <summary>Two stand between gas and a ward, and three come from behind through the gas, who don't know of it. The two are pressed against the ward, and not over its edge.</summary>
    [Fact]
    public void Whoever_flees_to_the_edge_of_a_ward_is_not_pushed_over_it() => Bed.Run(Only, bed =>
    {
        string[] pushing = ["cal", "dan", "eve"];
        Street street = new(bed, [Gas, Wall], ["ann", "bob", .. pushing]) { Knows = name => !pushing.Contains(name) };
        street.Ward.KeepsOutOf = static (zone, _) => zone.Kind == Wall;
        street.Put("ann", new(-.5f, 0, -1.5f));
        street.Put("bob", new(.5f, 0, -1.5f));
        for (int i = 0; i < 3; i++) street.Put(pushing[i], new(i - 1, 0, 1));
        street.Ward.Zones.Lay(Gas, Place, default);
        Zone[] wards = [street.Ward.Zones.Lay(Wall, Place, new(0, 0, -3.4f)), street.Ward.Zones.Lay(Wall, Place, new(0, 0, 3.4f))];
        for (int i = 0; i < 10 * 60; i++)
        {
            street.Step(name => pushing.Contains(name) ? North : street.Ward.Zones.WayOut(street.Ward.Of(name), street.Known, new(16, 1, 8)));
            foreach (string name in street.Names) Assert.DoesNotContain(wards, ward => ward.Holds(street.FeetOf(name)));
        }
        Assert.All((string[])["ann", "bob"], name => Assert.True(street.FeetOf(name).Z < -1.5f, $"{street}"));
    });

    /// <summary>A shove is a step like any other. Whoever has been shown a way out through nothing else isn't shoved from the gas into a fire, and whoever has none but through the fire may go in.</summary>
    [Fact]
    public void From_one_danger_into_another_only_whoever_has_no_other_way() => Bed.Run(Only, bed =>
    {
        Street street = new(bed, [Gas, Wall, Strip], ["ann"]);
        street.Ward.KeepsOutOf = static (zone, _) => zone.Kind == Wall;
        street.Put("ann", new(0, 0, -2.8f));
        street.Ward.Zones.Lay(Gas, Place, default);
        street.Ward.Zones.Lay(Strip, Place, new(0, 0, -3.4f));
        street.Step(static _ => null);
        ActorId ann = street.Ward.Of("ann");
        Assert.True(May(-3.3f));
        Assert.True(street.Ward.Zones.WayOut(ann, street.Known, new(16, 1, 8))!.Value.Z > 3);
        Assert.False(May(-3.3f));
        Assert.True(May(-2.5f));

        // Something comes to lie across the other way too. Of the two she takes the fire.
        street.Ward.Zones.Lay(Wall, Place, new(0, 0, 3.4f));
        street.Step(static _ => null);
        Assert.True(street.Ward.Zones.WayOut(ann, street.Known, new(16, 1, 8))!.Value.Z < -4);
        Assert.True(May(-3.3f));
        street.Put("ann", new(0, 0, 2.8f));
        Assert.False(May(3.2f));

        bool May(float z) => street.Ward.Zones.MayStep(street.Ward.Roster.WalkerOf(ann), new(0, 0, z));
    });

    /// <summary>The fire beyond the gas was there all along, but she notices it only on her way there. No grid changes for that.</summary>
    [Fact]
    public void Whoever_notices_a_fire_before_them_on_the_way_out_turns_round() => Bed.Run(Only, bed =>
    {
        Street street = new(bed, [Gas, Strip], ["ann"]);
        bool notices = false;
        street.Ward.AvoidsIt = (zone, _) => zone.Kind == Gas || notices;
        street.Put("ann", new(0, 0, -2.6f));
        Zone gas = street.Ward.Zones.Lay(Gas, Place, default), fire = street.Ward.Zones.Lay(Strip, Place, new(0, 0, -3.4f));
        Assert.True(Out() < -3);
        for (int i = 0; i < 5; i++) street.Step(_ => new Vector3(0, 0, Out()));
        ulong grid = street.Known.Revision;
        notices = true;
        Assert.True(Out() > 3);
        for (int i = 0; i < 10 * 60 && gas.Holds(street.FeetOf("ann")); i++)
        {
            street.Step(_ => new Vector3(0, 0, Out()));
            Assert.False(fire.Holds(street.FeetOf("ann")));
        }
        Assert.True(street.FeetOf("ann").Z > 2, street.ToString());
        Assert.Equal(grid, street.Known.Revision);

        float Out() => street.Ward.Zones.WayOut(street.Ward.Of("ann"), street.Known, new(16, 1, 8))?.Z ?? 9;
    });

    /// <summary>A blow throws her over a fire in the middle of the gas. The way out that she had lies behind it now.</summary>
    [Fact]
    public void Whoever_is_thrown_over_a_fire_finds_the_way_out_on_that_side() => Bed.Run(Only, bed =>
    {
        Street street = new(bed, [Gas, Strip], ["ann"]);
        street.Put("ann", new(0, 0, -1.5f));
        Zone gas = street.Ward.Zones.Lay(Gas, Place, default), fire = street.Ward.Zones.Lay(Strip, Place, default);
        street.Step(static _ => null);
        Assert.True(Out() < -3);
        street.Put("ann", new(0, 0, 1.5f));
        for (int i = 0; i < 10 * 60 && gas.Holds(street.FeetOf("ann")); i++)
        {
            street.Step(_ => new Vector3(0, 0, Out()));
            Assert.False(fire.Holds(street.FeetOf("ann")));
        }
        Assert.True(street.FeetOf("ann").Z > 2, street.ToString());

        float Out() => street.Ward.Zones.WayOut(street.Ward.Of("ann"), street.Known, new(16, 1, 8))?.Z ?? 9;
    });

    /// <summary>What everybody is asked at each step takes no new memory: a hundred people, twenty of them in gas between two wards, and five zones.</summary>
    [Fact]
    public void Asking_for_a_hundred_people_at_every_step_takes_no_new_memory() => Memory.None(() =>
    {
        long used = 0;
        Bed.Run(Only, bed =>
        {
            string[] names = [.. Enumerable.Range(0, 100).Select(static i => $"p{i}")];
            Street street = new(bed, [Gas, Wall, Strip], names);
            street.Ward.KeepsOutOf = static (zone, _) => zone.Kind == Wall;
            street.Ward.AvoidsIt = static (_, name) => name[^1] != '7';
            for (int i = 0; i < 100; i++) street.Put(names[i], i < 20 ? new(i % 5 * .8f - 1.6f, 0, i / 5 - 1.5f) : new(i % 20 - 9.5f, 0, 7 + i / 20 * .7f));
            street.Ward.Zones.Lay(Gas, Place, default);
            foreach ((ZoneKind kind, float z) in ((ZoneKind, float)[])[(Wall, -3.4f), (Wall, 3.4f), (Strip, -7), (Strip, -9)]) street.Ward.Zones.Lay(kind, Place, new(0, 0, z));
            for (int i = 0; i < 5; i++) street.Step(static _ => null);
            Walker[] walkers = [.. names.Select(name => street.Ward.Roster.WalkerOf(street.Ward.Of(name)))];
            Ask(200);
            long before = GC.GetAllocatedBytesForCurrentThread();
            int inside = Ask(200);
            used = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(18 * 200, inside);

            int Ask(int steps)
            {
                int inside = 0;
                for (int step = 0; step < steps; step++)
                {
                    foreach (Walker walker in walkers)
                    {
                        if (street.Ward.Zones.WayOut(new(walker.Id), street.Known, new(16, 1, 8)) is not null) inside++;
                        street.Ward.Zones.LeavesOut(walker);
                        street.Ward.Zones.MayStep(walker, walker.Feet + new Vector3(0, 0, .05f));
                    }
                    street.Ward.Zones.Step();
                }
                return inside;
            }
        });
        return used;
    });

    [Fact]
    public void Whoever_is_within_as_a_ward_is_laid_may_leave_and_not_come_back() => Bed.Run(Lane, bed =>
    {
        Street street = new(bed, [Wall], ["ann"]);
        street.Ward.KeepsOutOf = static (_, _) => true;
        street.Put("ann", default);
        street.Ward.Zones.Lay(Wall, Place, default);
        Assert.Null(street.Ward.Zones.WayOut(street.Ward.Of("ann"), street.Known, new(16, 1, 8)));
        street.Walk(3, static _ => South);
        Assert.True(street.FeetOf("ann").Z > 3, $"{street}");
        int left = street.Within["ann"];
        street.Walk(6, static _ => default(Vector3));
        Assert.Equal(left, street.Within["ann"]);
    });

    private static readonly ZoneKind Gas = new("gas", Burns, ZoneShape.Box(new(2.5f, 3), 2)), Wall = new("ward", Burns, ZoneShape.Box(new(2.5f, .5f), 2)) { Costs = 10_000 };
    private static readonly ZoneKind Strip = new("strip of fire", Burns, ZoneShape.Box(new(2.5f, .5f), 2));

    /// <summary>A game's own fire lies over the whole lane and burns on one side of it. They go by on the other, and when it has moved across, on the first.</summary>
    [Fact]
    public void They_go_round_where_a_games_own_fire_burns_and_not_round_all_it_could_reach() => Bed.Run(Only, bed =>
    {
        float side = -1;
        Street street = new(bed, "ann");
        // Hot from one wall to a little past the middle, where the shortest way is.
        street.Ward.Burns = feet => feet.X * side > -.4f && MathF.Abs(feet.Z) < 1;
        Zone fire = street.Ward.Zones.Lay(Fire, Place, default);
        street.Put("ann", South);
        float at = 0;
        void Go(Vector3 to)
        {
            for (int i = 0; i < 20 * 60; i++)
            {
                street.Step(_ => to);
                Vector3 feet = street.FeetOf("ann");
                Assert.False(MathF.Abs(feet.Z) < 1 && street.Ward.Burns(feet), $"In the fire at {feet}.");
                if (MathF.Abs(feet.Z) < .1f) at = feet.X;
            }
            Assert.True(Vector3.Distance(street.FeetOf("ann"), to) < 1, $"{street}");
        }
        Go(North);
        Assert.True(at > .4f, $"By at {at:0.0}.");
        side = 1;
        street.Ward.Zones.Changed(fire);
        Go(South);
        Assert.True(at < -.4f, $"By at {at:0.0}.");
    });

    [Fact]
    public void Without_a_way_round_they_wait_at_its_edge_until_the_game_says_they_go_through() => Bed.Run(Only, bed =>
    {
        Street street = new(bed, "ann", "bob", "cid") { Patience = name => name == "cid" ? 1e9 : 10 };
        for (int i = 0; i < 3; i++) street.Put(street.Names[i], South + new Vector3(i - 1, 0, 0));
        street.Ward.Zones.Lay(Trench, Place, default);
        street.Walk(8, name => North with { X = Array.IndexOf(street.Names, name) - 1 });
        Assert.All(street.Names, name => Assert.Equal(0, street.Within[name]));
        // Whoever stands behind another at its edge is held up by them, and not by it.
        Assert.True(street.Names.Any(name => street.Ward.Zones.HeldSince(street.Ward.Of(name)) is not null), $"{street}");
        Dictionary<string, float> before = new(street.Went);
        street.Walk(3, name => North with { X = Array.IndexOf(street.Names, name) - 1 });
        // They stand there, and don't tread about.
        Assert.All(street.Names, name => Assert.True(street.Went[name] - before[name] < 1f, $"{name} went {street.Went[name] - before[name]:0.0} m in three seconds of waiting."));
        street.Walk(40, name => North with { X = Array.IndexOf(street.Names, name) - 1 });
        Assert.All((string[])["ann", "bob"], name => Assert.True(street.FeetOf(name).Z < -8, $"{street}"));
        Assert.True(street.Within["cid"] == 0 && street.FeetOf("cid").Z > .8f, $"{street}");
    });

    [Fact]
    public void When_it_is_over_whoever_waited_goes_on() => Bed.Run(Only, bed =>
    {
        Street street = new(bed, "ann") { Patience = static _ => 1e9 };
        street.Put("ann", South);
        // A second of play is a second on this clock.
        street.Ward.Zones.Lay(Oil, Place, default, lasts: 10);
        street.Walk(9.5f, static _ => North);
        Assert.True(street.Within["ann"] == 0 && street.FeetOf("ann").Z > 0, $"{street}");
        street.Walk(9, static _ => North);
        Assert.True(street.FeetOf("ann").Z < -8, $"{street.FeetOf("ann")}");
        Assert.Null(street.Ward.Zones.HeldSince(street.Ward.Of("ann")));
    });

    [Fact]
    public void Whoever_is_in_it_when_it_begins_gets_out_and_does_not_go_back_in() => Bed.Run(Lane, bed =>
    {
        Street street = new(bed, "ann", "bob");
        street.Put("ann", new(0, 0, .5f));
        street.Put("bob", new(.7f, 0, -.5f));
        street.Ward.Zones.Lay(Oil, Place, default);
        street.Step(static _ => null);
        Dictionary<string, Vector3> outside = street.Names.ToDictionary(static name => name, name => street.WayOut(name)!.Value);
        street.Walk(3, name => outside[name]);
        Assert.All(street.Names, name => Assert.Null(street.Ward.Zones.Shunned(street.Ward.Of(name), street.FeetOf(name))));
        Assert.True(street.Within.Values.All(static steps => steps is > 0 and < 75), $"{street}, by {string.Join(" and ", outside.Values)}");
        Dictionary<string, int> stood = new(street.Within);
        street.Walk(20, static _ => North);
        Assert.Equal(stood, street.Within);
    });

    [Fact]
    public void Twelve_from_both_sides_get_past_and_nobody_is_pushed_into_it() => Bed.Run(Lane, bed =>
    {
        Street street = new(bed, [.. Enumerable.Range(0, 12).Select(static i => $"p{i}")]);
        for (int i = 0; i < 12; i++) street.Put($"p{i}", new(i / 2 % 3 - 1, 0, (i % 2 == 0 ? 1 : -1) * (7.5f + i / 6)));
        street.Ward.Zones.Lay(Oil, Place, default);
        street.Walk(40, name => int.Parse(name[1..]) is int i ? new(i / 2 % 3 - 1, 0, (i % 2 == 0 ? -1 : 1) * (7.5f + i / 6)) : default);
        Assert.All(street.Names, name => Assert.Equal(0, street.Within[name]));
        Assert.All(Enumerable.Range(0, 12), i => Assert.True((i % 2 == 0 ? -1 : 1) * street.FeetOf($"p{i}").Z > 6.5f, $"p{i} is at {street.FeetOf($"p{i}")}"));
    });

    [Fact]
    public void One_that_moves_changes_the_grid_only_now_and_then_and_one_that_goes_with_somebody_never() => Bed.Run([], bed =>
    {
        Street street = new(bed, "mage", "ann");
        Zone cloud = street.Ward.Zones.Lay(Oil, Place, new(-8, 0, 0));
        street.Step(static _ => null);
        ulong before = street.Known.Revision;
        // Four metres at a walk.
        for (int i = 1; i <= 180; i++)
        {
            street.Ward.Zones.Move(cloud, new(-8 + 4 * i / 180f, 0, 0));
            street.Step(static _ => null);
        }
        Assert.InRange(street.Known.Revision - before, 14ul, 17ul);
        before = street.Known.Revision;
        street.Put("mage", new(5, 0, 5));
        street.Put("ann", new(5, 0, 0));
        street.Ward.Zones.LayWith(street.Ward.Of("mage"), Oil, by: street.Ward.Of("mage"));
        street.Walk(4, static name => name == "mage" ? new(5, 0, -4) : new(5, 0, 0));
        Assert.Equal(before, street.Known.Revision);
    });

    /// <summary>The Engine's crowd, but it says that everybody went on by a twentieth of a millimetre.</summary>
    private sealed class Creeps(ICrowdService real) : ICrowdService
    {
        private static readonly Vector3 Bit = new(0, 0, -.00005f);
        private readonly Dictionary<ulong, Vector3> at = [];
        public Crowd Create(CrowdCreateRequest request) => real.Create(request);
        public void SetBodies(CrowdBodiesRequest request) => real.SetBodies(request);
        public void SetGoals(CrowdGoalsRequest request) => real.SetGoals(request);
        public void Place(CrowdPlacesRequest request)
        {
            foreach (CrowdPlace place in request.Places.Span) at[place.Id] = place.Position;
            real.Place(request);
        }
        public void SetFocus(CrowdFocusRequest request) => real.SetFocus(request);
        public void SetDangers(CrowdDangersRequest request) => real.SetDangers(request);
        public void SetPoints(CrowdPointsRequest request) => real.SetPoints(request);
        public void SetIgnoredAreas(CrowdIgnoredAreasRequest request) => real.SetIgnoredAreas(request);
        public void Step(CrowdStepRequest request) => real.Step(request);
        public ReadOnlyMemory<CrowdWalker> ReadWalkers(Crowd crowd) => Creep(real.ReadWalkers(crowd));
        public ReadOnlyMemory<CrowdWalker> ReadWalkers(Crowd crowd, Memory<CrowdWalker> walkers) => Creep(real.ReadWalkers(crowd, walkers));
        public CrowdReadout Read(Crowd crowd) => real.Read(crowd);

        private CrowdWalker[] Creep(ReadOnlyMemory<CrowdWalker> read)
        {
            CrowdWalker[] all = read.ToArray();
            foreach (ref CrowdWalker one in all.AsSpan())
            {
                at[one.Id] = at.GetValueOrDefault(one.Id, one.Position) + Bit;
                one = one with { Position = at[one.Id], Velocity = Bit / Seconds };
            }
            return all;
        }
    }

    /// <summary>People of the ward who walk in the Engine's crowd, on one grid that has the zones.</summary>
    private sealed class Street
    {
        private static readonly ulong[] Grids = [1];
        private readonly WalkCrowd crowd;
        private readonly Wayfinder ways;
        private ulong step;

        internal Street(Bed bed, params string[] names) : this(bed, [Oil, Trench, Fire], names) { }

        internal Street(Bed bed, ZoneKind[] kinds, string[] names, ICrowdService? moves = null)
        {
            Names = names;
            Ward = new Ward([Burns], zones: kinds) { MendsBy = static (_, _) => 0 };
            Ward.Admit(names);
            Ward.AvoidsIt = (zone, name) => Knows(name) && zone.By != Ward.Of(name) && !(Ward.Zones.HeldSince(Ward.Of(name)) is double since && Ward.Clock.Now - since > Patience(name));
            Known = bed.Grid(1, new(-12, -2, -12), new(12, 4, 12), .5, Bed.Person, true, new ZoneCells(Ward.Zones, Ward.Roster));
            crowd = new WalkCrowd(moves ?? bed.Engine.Crowd, bed.Session, new About(this), new WalkCrowdTuning(Narrows: .6f, Acceleration: 6));
            ways = new Wayfinder(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { Crowd = crowd, MayStep = Ward.Zones.MayStep, LeavesOut = Ward.Zones.LeavesOut });
            (Within, Went) = (names.ToDictionary(static name => name, static _ => 0), names.ToDictionary(static name => name, static _ => 0f));
        }

        internal string[] Names { get; }
        internal Ward Ward { get; }
        internal WalkGrid Known { get; }
        internal Func<string, bool> Knows { get; set; } = static _ => true;
        internal Func<string, double> Patience { get; init; } = static _ => 1e9;

        /// <summary>How many steps each has been in a zone, how far they went, and how near two bodies came.</summary>
        internal Dictionary<string, int> Within { get; }
        internal Dictionary<string, float> Went { get; }
        internal float Closest { get; private set; } = float.MaxValue;

        internal Vector3 FeetOf(string name) => Ward.Roster.StandingOf(Ward.Of(name)).Feet;
        public override string ToString() => string.Join(", ", Names.Select(name => $"{name} {FeetOf(name):0.00} in it {Within[name]}, went {Went[name]:0.0}, held since {Ward.Zones.HeldSince(Ward.Of(name)):0.0}"));
        internal void Put(string name, Vector3 at) => Ward.Roster.Walk(Ward.Of(name), at, 0);

        /// <summary>The nearest ground where no zone is that they keep out of.</summary>
        internal Vector3? WayOut(string name) => Known.StandIn(FeetOf(name), new StandInSearch(10, 1, 4), at => Ward.Zones.Shunned(Ward.Of(name), at, .5f) is null);

        internal void Walk(float seconds, Func<string, Vector3?> to)
        {
            for (int i = 0; i < seconds * 60; i++) Step(to);
        }

        internal void Step(Func<string, Vector3?> to)
        {
            step++;
            Known.Update();
            foreach (string name in Names)
            {
                if (to(name) is not Vector3 goal) continue;
                Walker walker = Ward.Roster.WalkerOf(Ward.Of(name));
                WalkStep next = ways.Step(walker, new(goal, Speed * Seconds, Seconds, Grids, 65536, step));
                Went[name] += Figures.Planar(next.Feet - walker.Feet);
                Ward.Roster.Walk(Ward.Of(name), next.Feet, next.Yaw);
            }
            crowd.Step(Seconds);
            Ward.Play(Seconds, Seconds);
            foreach (string name in Names)
            {
                foreach (Zone zone in Ward.Zones.All) if (zone.Holds(FeetOf(name))) Within[name]++;
                foreach (string other in Names)
                    if (other != name) Closest = MathF.Min(Closest, Figures.Planar(FeetOf(name) - FeetOf(other)) - 2 * Bed.Person.Radius);
            }
        }

        private sealed class About(Street street) : IReadOnlyList<Walker>
        {
            public Walker this[int index] => street.Ward.Roster.WalkerOf(street.Ward.Of(street.Names[index]));
            public int Count => street.Names.Length;
            public IEnumerator<Walker> GetEnumerator() => Enumerable.Range(0, Count).Select(i => this[i]).GetEnumerator();
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }
}
