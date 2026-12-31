using System.Diagnostics;
using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Roads;
using Xunit.Abstractions;

namespace RustyWorlds.Tests.Roads;

/// <summary>
/// Ways over fields and roads together in countries with many roads: few searches over the ground, and ways as good as if every pair of places had been tried.
/// </summary>
public sealed class ManyRoadsTests(ITestOutputHelper says)
{
    /// <summary>What the search allows itself: field legs for the best way, for the best by road, the one straight across, and a way round a crossing or two.</summary>
    private const int Most = 24 + 8 + 1 + 4;

    [Fact]
    public void A_country_with_many_roads_takes_a_handful_of_searches_a_question()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            Country land = new(1, 8192, 64, towns: 14, roads: 24);
            Assert.Equal((24, 128.0), (land.Roads.Roads.Count, land.Max.X / land.CellSize));
            OnFoot walker = new();
            (ISpatialService spatial, Counting count) = Counting.Around(engine.Spatial);
            using FieldNetwork field = new(spatial, land, land.Roads);
            while (!field.PrepareStep(walker, 0)) Assert.False(field.IsPrepared(walker));
            Assert.True(field.IsPrepared(walker));
            Assert.Equal(0, count.Searches);

            Random random = new(1);
            int early = 0;
            for (int i = 0; i < 12; i++)
            {
                (TravelPoint from, TravelPoint to) = (land.Somewhere(random), land.Somewhere(random));
                int before = count.Searches;
                long at = Stopwatch.GetTimestamp();
                RouteChoices found = field.Routes(from, to, 0, walker);
                says.WriteLine($"{Stopwatch.GetElapsedTime(at).TotalMilliseconds:0} ms, {count.Searches - before} searches{(found.StoppedEarly ? ", stopped early" : "")}: {string.Join(" / ", found.Options.Select(static way => $"{way.Duration:0}"))} s");
                Assert.True(found.HasRoute, found.WhyNot);
                Assert.InRange(count.Searches - before, 1, Most);
                if (found.StoppedEarly) early++;
            }
            // Some of them are close calls between many joins. Those say that they stopped.
            Assert.InRange(early, 1, 8);

            // A pointer that moves on from place to place asks about little that is new.
            TravelPoint home = land.Somewhere(random);
            int first = count.Searches;
            for (int i = 0; i < 40; i++)
            {
                long at = Stopwatch.GetTimestamp();
                Assert.True(field.Routes(home, land.Near(1700 + 80 * i, 2500 + 50 * i), 0, walker).HasRoute);
                says.WriteLine($"pointer {i}: {Stopwatch.GetElapsedTime(at).TotalMilliseconds:0} ms");
            }
            says.WriteLine($"{(count.Searches - first) / 40.0:0.0} searches a place under the pointer");
            Assert.InRange(count.Searches - first, 40, 40 * 12);
        });
    }

    [Theory]
    [InlineData(3, 0)]
    [InlineData(11, 0)]
    [InlineData(14, 0)]
    [InlineData(5, 300)] // Rain that stops on the way: the pace at the start says too little.
    [InlineData(8, 500)]
    public void The_way_is_as_short_as_with_every_pair_of_places_tried(int seed, double dryFrom)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            Country land = new(seed, 1024, 32, towns: 5, roads: 7);
            OnFoot walker = new() { DryFrom = dryFrom };
            using FieldNetwork field = new(engine.Spatial, land, land.Roads), legs = new(engine.Spatial, land);
            EveryPair every = new(land, legs, walker);
            Random random = new(seed);
            for (int i = 0; i < 6; i++)
            {
                (TravelPoint from, TravelPoint to) = (land.Somewhere(random), land.Somewhere(random));
                RouteChoices found = field.Routes(from, to, 0, walker);
                double least = every.Best(from, to);
                says.WriteLine($"{found.Best!.Duration:0.0} s, with every pair {least:0.0} s{(found.StoppedEarly ? ", stopped early" : "")}");
                Assert.InRange(found.Best!.Duration, 0, least * 1.03);
            }
        });
    }

    [Fact]
    public void The_way_straight_across_and_the_one_by_road_are_among_the_offers()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            Country land = new(3, 1024, 32, towns: 5, roads: 7);
            OnFoot walker = new();
            using FieldNetwork field = new(engine.Spatial, land, land.Roads);
            Random random = new(3);
            for (int i = 0; i < 12; i++)
            {
                (TravelPoint from, TravelPoint to) = (land.Somewhere(random), land.Somewhere(random));
                RouteChoices found = field.Routes(from, to, 0, walker, maxRoutes: 3);
                Assert.InRange(found.Options.Count, 2, 3);
                Assert.Equal(found.Options.OrderBy(static way => way.Score), found.Options);
                Assert.Contains(found.Options, static way => way.Legs.Count == 1 && FieldRoad.IsFieldRoad(way.Legs[0].Leg.Road));
                Assert.Contains(found.Options, static way => way.Legs.Any(static leg => !FieldRoad.IsFieldRoad(leg.Leg.Road))
                    && way.Legs.Skip(1).SkipLast(1).All(static leg => !FieldRoad.IsFieldRoad(leg.Leg.Road)));
            }

            // From town to town there is a way that never leaves the roads.
            RouteChoices towns = field.Routes(TravelPoint.Place(Country.Town(0)), TravelPoint.Place(Country.Town(3)), 0, walker, maxRoutes: 3);
            Assert.Contains(towns.Options, static way => way.Legs.All(static leg => !FieldRoad.IsFieldRoad(leg.Leg.Road)));
            Assert.Contains(towns.Options, static way => way.Legs.Count == 1 && FieldRoad.IsFieldRoad(way.Legs[0].Leg.Road));
            Assert.Single(field.Routes(TravelPoint.Place(Country.Town(0)), TravelPoint.Place(Country.Town(3)), 0, walker, maxRoutes: 1).Options);
        });
    }

    [Fact]
    public void A_shut_road_and_a_flood_count_at_once()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            Country land = new(3, 1024, 32, towns: 5, roads: 7);
            OnFoot walker = new();
            using FieldNetwork field = new(engine.Spatial, land, land.Roads);
            (TravelPoint from, TravelPoint to) = (TravelPoint.Place(Country.Town(0)), TravelPoint.Place(Country.Town(3)));
            RoutePreview open = field.BestRoute(from, to, 0, walker)!;
            Road used = open.Legs.Where(static leg => !FieldRoad.IsFieldRoad(leg.Leg.Road)).MaxBy(static leg => leg.Distance)!.Leg.Road;

            walker.Shut.Add(used.Name);
            RoutePreview round = field.BestRoute(from, to, 0, walker)!;
            Assert.DoesNotContain(round.Legs, leg => leg.Leg.Road == used);
            Assert.True(round.Duration > open.Duration);
            walker.Shut.Clear();
            Assert.Equal(open.Duration, field.BestRoute(from, to, 0, walker)!.Duration);

            // Water over a field that the way straight across goes through.
            RoutePreview Straight() => field.Routes(from, to, 0, walker).Options.First(static way => way.Legs.Count == 1 && FieldRoad.IsFieldRoad(way.Legs[0].Leg.Road));
            RoutePreview dry = Straight();
            Vector3 middle = dry.Legs[0].Leg.Road.At(dry.Distance / 2).Feet;
            land.Flood(new(middle.X - 60, middle.Z - 60), new(middle.X + 60, middle.Z + 60));
            Road wet = Straight().Legs[0].Leg.Road;
            Assert.True(wet.Length > dry.Distance);
            for (double at = 0; at <= wet.Length; at += 2)
            {
                Vector3 feet = wet.At(at).Feet;
                Assert.False(Math.Abs(feet.X - middle.X) < 59 && Math.Abs(feet.Z - middle.Z) < 59);
            }
        });
    }

    [Fact]
    public void A_question_asked_in_steps_gets_the_same_answer_and_begins_again_when_the_land_changes()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            Country land = new(3, 1024, 32, towns: 5, roads: 7);
            OnFoot walker = new();
            (ISpatialService spatial, Counting count) = Counting.Around(engine.Spatial);
            using FieldNetwork field = new(spatial, land, land.Roads), other = new(engine.Spatial, land, land.Roads);
            field.Prepare(walker, 0);
            (TravelPoint from, TravelPoint to) = (TravelPoint.Place(Country.Town(0)), TravelPoint.Place(Country.Town(3)));

            FieldQuestion question = field.Ask(from, to, 0, walker);
            int steps = 0;
            for (bool done = false; !done; steps++)
            {
                Assert.Null(question.Answer);
                int before = count.Searches;
                done = question.Step();
                Assert.InRange(count.Searches - before, 0, 2);
            }
            Assert.True(steps > 3);
            Assert.True(question.Step());
            Assert.Equal(Told(other.Routes(from, to, 0, walker)), Told(question.Answer!));

            question = field.Ask(from, to, 0, walker);
            question.Step();
            land.Flood(new(300, 300), new(500, 500));
            while (!question.Step(searches: 4)) { }
            using FieldNetwork fresh = new(engine.Spatial, land, land.Roads);
            Assert.Equal(Told(fresh.Routes(from, to, 0, walker)), Told(question.Answer!));
        });
    }

    [Fact]
    public void Work_done_before_a_flood_or_a_change_of_rules_is_not_finished_afterwards()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            Country land = new(3, 1024, 32, towns: 5, roads: 7);
            OnFoot walker = new();
            using FieldNetwork field = new(engine.Spatial, land, land.Roads);
            field.Prepare(walker, 0);
            (TravelPoint from, TravelPoint to) = (TravelPoint.Place(Country.Town(0)), TravelPoint.Place(Country.Town(3)));
            Vector3 middle = (land.Roads.PlaceNamed(Country.Town(0)).At().Feet + land.Roads.PlaceNamed(Country.Town(3)).At().Feet) / 2;
            bool asked = true;
            for (int steps = 1; asked; steps++)
            {
                FieldQuestion question = field.Ask(from, to, 0, walker);
                for (int i = 0; i < steps && asked; i++) asked = !question.Step();
                if (!asked) break;
                // Another question, or whoever lays the ground, takes in the flood before this one goes on.
                float wide = 40 + 5 * steps;
                land.Flood(new(middle.X - wide, middle.Z - wide), new(middle.X + wide, middle.Z + wide));
                field.Prepare(walker, 0);
                while (!question.Step()) { }
                using FieldNetwork fresh = new(engine.Spatial, land, land.Roads);
                Assert.Equal(Told(fresh.Routes(from, to, 0, walker)), Told(question.Answer!));
                Assert.True(steps < 200);
            }

            // Whoever may not leave the roads any more isn't sent over the fields.
            FieldQuestion last = field.Ask(from, to, 0, walker);
            last.Step(searches: 2);
            Assert.Null(last.Answer);
            walker.OnRoadsOnly = true;
            while (!last.Step()) { }
            Assert.All(last.Answer!.Options, static way => Assert.DoesNotContain(way.Legs, static leg => FieldRoad.IsFieldRoad(leg.Leg.Road)));
        });
    }

    [Fact]
    public void A_goal_on_a_bridge_over_water_is_reached_by_road()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            Flat land = new(wet: static at => at.X is > 60 and < 100);
            Road bridge = new("the bridge", land.Place, [new(10, 0, 40), new(150, 0, 40)]);
            using FieldNetwork field = new(engine.Spatial, land, new RoadNetwork([bridge]));
            OnFoot walker = new();
            TravelPoint bank = At(land, 20, 60), middle = TravelPoint.Road(new OnRoad(bridge, 70));
            foreach ((TravelPoint from, TravelPoint to) in ((TravelPoint, TravelPoint)[])[(bank, middle), (middle, bank)])
            {
                RoutePreview? way = field.BestRoute(from, to, 0, walker);
                Assert.NotNull(way);
                Assert.Contains(way.Legs, leg => leg.Leg.Road == bridge);
                Assert.Contains(way.Legs, static leg => FieldRoad.IsFieldRoad(leg.Leg.Road));
            }
        });
    }

    [Theory]
    [InlineData(100, "the free road")]
    [InlineData(0, "the toll road")]
    public void What_one_pays_to_set_out_on_a_road_counts_when_the_search_chooses(double toll, string expected)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            Flat land = new(wet: static _ => false);
            Road dear = new("the toll road", land.Place, [new(30, 0, 38), new(130, 0, 38)]), free = new("the free road", land.Place, [new(30, 0, 42), new(130, 0, 42)]);
            using FieldNetwork field = new(engine.Spatial, land, new RoadNetwork([dear, free]));
            RouteChoices found = field.Routes(At(land, 30, 40), At(land, 130, 40), 0, new Tolls(toll));
            Assert.Contains(found.Best!.Legs, leg => leg.Leg.Road.Name == expected);
            Assert.InRange(found.Best!.Score, 0, toll > 0 ? 56 : 31);
        });
    }

    private static TravelPoint At(IOpenGround land, float x, float z) => TravelPoint.Field(new Spot(land.Place, new(x, 0, z), Quaternion.Identity));

    private static string Told(RouteChoices choices) => string.Join("\n", choices.Options.Select(static way => way.Describe()));

    /// <summary>Flat land with water in it.</summary>
    private sealed class Flat(Func<Vector2, bool> wet) : IOpenGround
    {
        public string Place => "flat land";
        public Vector2 Min => Vector2.Zero;
        public Vector2 Max => new(160, 80);
        public double CellSize => 8;

        public int SurfacesAt(double x, double z, Span<GroundSurface> buffer)
        {
            bool water = wet(new((float)x, (float)z));
            buffer[0] = new GroundSurface(0, water ? -2 : 0, water ? "water" : "field", Passable: !water);
            return 1;
        }
    }

    /// <summary>A quick road that costs something each time one sets out on it, and a slower one that is free.</summary>
    private sealed class Tolls(double toll) : IFieldRoutePolicy
    {
        public bool MayUseField(out string? whyNot) => (whyNot = null) is null;
        public bool MayUse(RouteLeg leg, out string? whyNot) => (whyNot = null) is null;
        public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot) => (whyNot = null) is null;
        public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment) => new(road.Name == "the toll road" ? 4 : 2);
        public TravelCondition ExpectedFieldConditionAt(in GroundPoint point, double along, double moment, double? nextBoundaryMetres) => new(1, untilMetres: nextBoundaryMetres);
        public IReadOnlyList<TravelCost>? ExpectedEntryCosts(RouteLeg leg, double moment) => leg.Road.Name == "the toll road" ? [new("coin", toll)] : null;
        public double Score(double duration, double distance, IReadOnlyList<TravelCost> costs) => duration + costs.Sum(static cost => cost.Amount);
    }

    /// <summary>
    /// The slow way to find the best way: a field leg from the start to every place along the roads, from each of those to the goal, between the ends and the middles
    /// of all the roads, and straight across, all put together as one network of roads.
    /// </summary>
    private sealed class EveryPair
    {
        private readonly Country land;
        private readonly FieldNetwork fields;
        private readonly OnFoot walker;
        private readonly List<OnRoad> places = [];
        private readonly List<(Road Leg, OnRoad From, OnRoad To)> cuts = [];
        private int made;

        internal EveryPair(Country land, FieldNetwork fields, OnFoot walker)
        {
            (this.land, this.fields, this.walker) = (land, fields, walker);
            List<OnRoad> few = [];
            foreach (Road road in land.Roads.Roads)
            {
                for (double at = 0; at < road.Length; at += 32) places.Add(new OnRoad(road, at));
                places.Add(new OnRoad(road, road.Length));
                few.AddRange([new OnRoad(road, 0), new OnRoad(road, Math.Floor(road.Length / 64) * 32), new OnRoad(road, road.Length)]);
            }
            foreach (OnRoad from in few)
                foreach (OnRoad to in few)
                    if (from.Road != to.Road && Leg(from.At().Feet, to.At().Feet) is Road leg) cuts.Add((leg, from, to));
        }

        internal double Best(TravelPoint from, TravelPoint to)
        {
            Dictionary<OnRoad, List<OnRoad>> meet = [];
            foreach (RoadJunction square in land.Roads.Junctions)
            {
                List<OnRoad> links = [.. square.Links];
                foreach (OnRoad link in square.Links) meet[link] = links;
            }
            List<Road> roads = [.. land.Roads.Roads];
            List<OnRoad> start = [], goal = [];
            void Put(Road? leg, OnRoad? off, OnRoad? on)
            {
                if (leg is null) return;
                roads.Add(leg);
                (off is OnRoad at ? At(at) : start).Add(new OnRoad(leg, 0));
                (on is OnRoad there ? At(there) : goal).Add(new OnRoad(leg, leg.Length));
            }
            List<OnRoad> At(OnRoad place) => meet.TryGetValue(place, out List<OnRoad>? links) ? links : meet[place] = [place];

            Put(Leg(from.Spot.Feet, to.Spot.Feet), null, null);
            foreach (OnRoad place in places)
            {
                Put(Leg(from.Spot.Feet, place.At().Feet), null, place);
                Put(Leg(place.At().Feet, to.Spot.Feet), place, null);
            }
            foreach ((Road leg, OnRoad off, OnRoad on) in cuts) Put(leg, off, on);
            int name = 0;
            RoadNetwork all = new(roads, meet.Values.Distinct().Append(start).Append(goal).Where(static links => links.Count > 1).Select(links => new RoadJunction($"meeting {name++}", links)));
            return all.BestRoute(start[0], goal[0], 0, new Rules(land, walker))!.Duration;
        }

        private Road? Leg(Vector3 from, Vector3 to)
        {
            if (Vector3.Distance(from, to) < .5f) return null;
            TravelPoint At(Vector3 feet) => TravelPoint.Field(new Spot(land.Place, feet, Quaternion.Identity));
            Road? found = fields.BestRoute(At(from), At(to), 0, walker)?.Legs[0].Leg.Road;
            return found is null ? null : new Road($"{FieldRoad.Prefix}{made++}", found.Place, found.Points, found.Gates);
        }

        private sealed class Rules(Country land, OnFoot walker) : IRoutePolicy
        {
            public bool MayUse(RouteLeg leg, out string? whyNot)
            {
                whyNot = null;
                return !FieldRoad.IsFieldRoad(leg.Road) || leg.Direction == RoadDirection.Forward;
            }

            public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot) => (whyNot = null) is null;

            public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment) => FieldRoad.IsFieldRoad(road)
                ? FieldRoad.ConditionAt(land, road, direction, along, moment, .75, (point, at, when, next) => walker.ExpectedFieldConditionAt(point, at, when, next))
                : walker.ExpectedConditionAt(road, direction, along, moment);
        }
    }
}
