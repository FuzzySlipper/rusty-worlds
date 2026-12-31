using System.Globalization;
using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Roads;

namespace RustyWorlds.Tests.Roads;

/// <summary>
/// A made country: hills, patches of mud, a river with a bridge wherever a road goes over it, and towns with roads between them. All of it comes from a seed, so
/// it is the same each time.
/// </summary>
internal sealed class Country : IOpenGround
{
    private const float RiverHalf = 14;
    private readonly double size;
    private readonly List<(Vector2 At, float Radius)> mud = [];
    private readonly List<FieldCrossing> crossings = [];
    private readonly float phase;
    private (Vector2 Min, Vector2 Max)? flooded;

    /// <param name="seed">What it is made from.</param>
    /// <param name="size">How wide it is, in metres.</param>
    /// <param name="cell">How wide a cell of its grid is.</param>
    /// <param name="towns">How many towns there are.</param>
    /// <param name="roads">How many roads there are, at least enough to join all the towns.</param>
    internal Country(int seed, double size, double cell, int towns, int roads)
    {
        Random random = new(seed);
        (this.size, CellSize, phase) = (size, cell, random.NextSingle() * 6);
        for (int i = 0; i < towns; i++) mud.Add((new(In(random), In(random)), (float)size * (.03f + .04f * random.NextSingle())));
        List<Vector2> at = [];
        double apart = size / Math.Sqrt(towns) * .6;
        while (at.Count < towns)
        {
            Vector2 one = new(In(random), In(random));
            if (Wet(one.X, one.Y, 60) || at.Exists(other => Vector2.Distance(one, other) < apart)) { apart *= .98; continue; }
            at.Add(one);
        }

        List<(int A, int B)> links = [];
        int[] group = [.. Enumerable.Range(0, towns)];
        var pairs = (from a in Enumerable.Range(0, towns) from b in Enumerable.Range(a + 1, towns - a - 1) orderby Vector2.Distance(at[a], at[b]) select (a, b)).ToList();
        List<Road> made = [];
        foreach (bool more in (bool[])[false, true])
            foreach ((int a, int b) in pairs)
            {
                if (made.Count >= roads && more || links.Contains((a, b)) || (group[a] == group[b]) != more) continue;
                // A second way between two towns only where the first is much longer.
                if (more && links.Count(link => link.A == a || link.B == a || link.A == b || link.B == b) > 6) continue;
                if (Build(at[a], at[b], $"road {a}-{b}", random) is not Road road) continue;
                made.Add(road);
                links.Add((a, b));
                (int from, int to) = (group[b], group[a]);
                for (int i = 0; i < towns; i++) if (group[i] == from) group[i] = to;
            }
        List<RoadJunction> junctions = [];
        List<RoadPlace> places = [];
        for (int i = 0; i < towns; i++)
        {
            OnRoad[] meet = [.. links.Select((link, n) => (link, n)).Where(it => it.link.A == i || it.link.B == i).Select(it => new OnRoad(made[it.n], it.link.A == i ? 0 : made[it.n].Length))];
            if (meet.Length == 0) continue;
            places.Add(new RoadPlace(Town(i), meet[0]));
            if (meet.Length > 1) junctions.Add(new RoadJunction($"square {i}", meet));
        }
        (Towns, Roads) = (at, new RoadNetwork(made, junctions, places));
    }

    internal static string Town(int i) => string.Create(CultureInfo.InvariantCulture, $"town {i}");

    internal IReadOnlyList<Vector2> Towns { get; }
    internal RoadNetwork Roads { get; }

    public string Place => "country";
    public Vector2 Min => Vector2.Zero;
    public Vector2 Max => new((float)size);
    public double CellSize { get; }
    public double LocalCheckStep => 4;
    public ulong Revision { get; private set; }
    public IReadOnlyList<FieldCrossing> Crossings => crossings;

    public int SurfacesAt(double x, double z, Span<GroundSurface> buffer)
    {
        if (Wet((float)x, (float)z, 0) || flooded is (Vector2 min, Vector2 max) && x > min.X && x < max.X && z > min.Y && z < max.Y)
        {
            buffer[0] = new GroundSurface(0, High((float)x, (float)z) - 2, "water", Passable: false, WhyNot: "deep water");
            return 1;
        }
        bool deep = false;
        foreach ((Vector2 at, float radius) in mud) deep |= Vector2.DistanceSquared(at, new((float)x, (float)z)) < radius * radius;
        buffer[0] = new GroundSurface(0, High((float)x, (float)z), deep ? "mud" : "field", Passable: true, CostFactor: deep ? 2 : 1);
        return 1;
    }

    /// <summary>Puts a piece of land under water, and says so.</summary>
    internal void Flood(Vector2 min, Vector2 max)
    {
        flooded = (min, max);
        Revision++;
    }

    /// <summary>A dry spot somewhere.</summary>
    internal TravelPoint Somewhere(Random random)
    {
        while (true)
        {
            Vector2 at = new(In(random), In(random));
            if (!Wet(at.X, at.Y, 20)) return TravelPoint.Field(new Spot(Place, new(at.X, High(at.X, at.Y), at.Y), Quaternion.Identity));
        }
    }

    /// <summary>The dry spot at a point, or the next one east of it.</summary>
    internal TravelPoint Near(double x, double z)
    {
        while (Wet((float)x, (float)z, 20)) x += 5;
        return TravelPoint.Field(new Spot(Place, new((float)x, High((float)x, (float)z), (float)z), Quaternion.Identity));
    }

    private float In(Random random) => (float)(size * (.05 + .9 * random.NextDouble()));

    private float High(float x, float z) => 20 * MathF.Sin(x / 700 + phase) + 14 * MathF.Cos(z / 480 - phase) + 3 * MathF.Sin((x + z) / 130);

    private bool Wet(float x, float z, float beside) => MathF.Abs(x - (float)size * (.5f + .08f * MathF.Sin(z / (float)size * 9 + phase))) < RiverHalf + beside;

    /// <summary>A road that winds a little, with a bridge over the river, or null where it would run along in it.</summary>
    private Road? Build(Vector2 from, Vector2 to, string name, Random random)
    {
        float length = Vector2.Distance(from, to), bend = (random.NextSingle() - .5f) * .3f * length;
        Vector2 along = (to - from) / length, aside = new(-along.Y, along.X);
        int parts = (int)(length / 8);
        List<Vector3> points = [];
        List<(int From, int To)> wet = [];
        for (int i = 0; i <= parts; i++)
        {
            float part = i / (float)parts;
            Vector2 at = from + along * (length * part) + aside * (bend * MathF.Sin(part * MathF.PI) + .1f * bend * MathF.Sin(part * MathF.PI * 6));
            points.Add(new(at.X, High(at.X, at.Y), at.Y));
            if (!Wet(at.X, at.Y, 2)) continue;
            if (wet.Count > 0 && wet[^1].To == i - 1) wet[^1] = (wet[^1].From, i);
            else wet.Add((i, i));
        }
        if (wet.Exists(static it => it.To - it.From > 12)) return null;
        List<FieldCrossing> bridges = [];
        foreach ((int first, int last) in wet)
            bridges.Add(new FieldCrossing($"bridge {crossings.Count + bridges.Count}", points[first - 1], points[last + 1], width: 4, kind: "bridge"));
        crossings.AddRange(bridges);
        return new Road(name, Place, points);
    }
}

/// <summary>
/// Somebody on foot, who gets on faster on a road than across a field, slower in mud, and much slower in the rain.
/// </summary>
internal sealed class OnFoot : IFieldRoutePolicy
{
    private const double OnRoads = 1.4, OnFields = 1;

    /// <summary>The roads and crossings they know to be shut. Whoever changes them says so with <see cref="Knows"/>.</summary>
    internal HashSet<string> Shut { get; } = [];
    internal ulong Knows { get; set; }

    internal bool OnRoadsOnly { get; set; }

    /// <summary>When the rain stops.</summary>
    internal double DryFrom { get; init; }

    public string ModeKey => "foot";
    public ulong PolicyRevision => Knows;

    public bool MayUseField(out string? whyNot) => OnRoadsOnly ? No("everything beside the roads", out whyNot) : Yes(out whyNot);
    public bool MayUse(RouteLeg leg, out string? whyNot) => Shut.Contains(leg.Road.Name) ? No(leg.Road.Name, out whyNot) : Yes(out whyNot);
    public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot) => Shut.Contains(gate.Name) ? No(gate.Name, out whyNot) : Yes(out whyNot);
    public bool KnownMayCross(FieldCrossing crossing, double moment, out string? whyNot) => Shut.Contains(crossing.Name) ? No(crossing.Name, out whyNot) : Yes(out whyNot);
    public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment) => Pace(OnRoads, moment, null);
    public TravelCondition ExpectedFieldConditionAt(in GroundPoint point, double along, double moment, double? nextBoundaryMetres) =>
        Pace(point.Kind == "mud" ? OnFields / 2 : OnFields, moment, nextBoundaryMetres);

    private TravelCondition Pace(double dry, double moment, double? next) =>
        moment < DryFrom ? new(dry * .3, until: DryFrom, untilMetres: next) : new(dry, untilMetres: next);

    private static bool Yes(out string? whyNot) => (whyNot = null) is null;

    private static bool No(string what, out string? whyNot)
    {
        whyNot = $"{what} is shut";
        return false;
    }
}
