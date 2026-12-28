using System.Numerics;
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

    /// <summary>By two grids over one ground, because the Engine has a cost for everybody or for nobody (rusty-engine #13088).</summary>
    [Fact]
    public void Two_who_walk_by_different_grids_still_make_way_for_each_other() => Bed.Run([new(new(-1.3f, 0, -6), new(-1, 3, 6)), new(new(1, 0, -6), new(1.3f, 3, 6))], bed =>
    {
        foreach (bool both in (bool[])[true, false])
        {
            Street street = new(bed, "ann", "bob") { Knows = name => both || name == "ann" };
            street.Put("ann", new(0, 0, 5));
            street.Put("bob", new(0, 0, -5));
            street.Walk(12, static name => name == "ann" ? new(0, 0, -5) : new(0, 0, 5));
            Assert.True(street.Closest > -.03f, $"{-street.Closest:0.00} m into each other, on {(both ? "one grid" : "two grids")}.");
            Assert.True(street.FeetOf("ann").Z < -4.5f && street.FeetOf("bob").Z > 4.5f, $"{street.FeetOf("ann")} {street.FeetOf("bob")}, on {(both ? "one grid" : "two grids")}.");
        }
    });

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

    /// <summary>People of the ward who walk in the Engine's crowd, and two grids of the same ground: one with the zones and one without.</summary>
    private sealed class Street
    {
        private static readonly ulong[] Knowing = [1, 2], Unknowing = [2];
        private readonly WalkGrid plain;
        private readonly WalkCrowd crowd;
        private readonly Wayfinder ways;
        private ulong step;

        internal Street(Bed bed, params string[] names)
        {
            Names = names;
            Ward = new Ward([Burns], zones: [Oil, Trench, Fire]) { MendsBy = static (_, _) => 0 };
            Ward.Admit(names);
            Ward.AvoidsIt = (zone, name) => Knows(name) && zone.By != Ward.Of(name) && !(Ward.Zones.HeldSince(Ward.Of(name)) is double since && Ward.Clock.Now - since > Patience(name));
            Known = bed.Grid(1, new(-12, -2, -12), new(12, 4, 12), .5, Bed.Person, true, new ZoneCells(Ward.Zones, Ward.Roster));
            plain = bed.Grid(2, new(-12, -2, -12), new(12, 4, 12), .5, Bed.Person, true);
            crowd = new WalkCrowd(bed.Engine.Crowd, bed.Session, new About(this), new WalkCrowdTuning(Narrows: .6f, Acceleration: 6));
            ways = new Wayfinder(new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session)), new WalkRules { Crowd = crowd, MayStep = Ward.Zones.MayStep });
            (Within, Went) = (names.ToDictionary(static name => name, static _ => 0), names.ToDictionary(static name => name, static _ => 0f));
        }

        internal string[] Names { get; }
        internal Ward Ward { get; }
        internal WalkGrid Known { get; }
        internal Func<string, bool> Knows { get; init; } = static _ => true;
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
            plain.Update();
            foreach (string name in Names)
            {
                if (to(name) is not Vector3 goal) continue;
                Walker walker = Ward.Roster.WalkerOf(Ward.Of(name));
                WalkStep next = ways.Step(walker, new(goal, Speed * Seconds, Seconds, Knows(name) ? Knowing : Unknowing, 65536, step));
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
