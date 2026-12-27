using System.Numerics;
using Rusty.Engine;

namespace RustyWorlds.Weather;

/// <summary>
/// A kind of weather: what the game calls it, and what the Engine makes of a front of it. A game derives from it for whatever its weather brings
/// besides: what it costs to march in it, its sounds, its words.
/// </summary>
public record WeatherKind(string Name, WeatherBrings Brings)
{
    /// <summary>
    /// How often lightning strikes in an hour, on each hundred square kilometres that a front of it covers with all its strength (<see cref="Lightning"/>).
    /// None, unless the game says so. In a strong thunderstorm it is a few hundred. More than 600 by the day needs <see cref="Lightning.MostByDay"/>.
    /// </summary>
    public double StrikesAnHour { get; init => field = value >= 0 && double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value)); }
}

/// <summary>Where the middle of a front is, in metres, and how strong it is there, from 0 to 1.</summary>
public readonly record struct FrontPoint(double X, double Z, double Strength);

/// <summary>From when until when a front is over a place, and how much of it covers that at most, from 0 to 1.</summary>
public readonly record struct Stay(Front Front, double From, double Until, double Most);

/// <summary>
/// One front: a disc of weather whose whole way is laid down when it is born, so where it will be follows from the same rule as where it is. It counts
/// in hours, as the Engine does, and in metres on the ground (x, z).
/// </summary>
public sealed class Front
{
    /// <summary>Into how many pieces a way with bends or a soft beginning is cut for the Engine, which goes straight from point to point.</summary>
    private const int Pieces = 256;

    // Between two of these its middle goes straight on and at one pace.
    private readonly double[] knots;
    private readonly FrontPoint[] points;
    private readonly Push[] pushes = [];

    // How strong it is from hour to hour, if pushes have taken it over other ground than its points go over.
    private (double At, double Strength)[]? held;

    /// <param name="id">What it is called by, the same whenever it is worked out again.</param>
    /// <param name="kind">What it brings.</param>
    /// <param name="born">The hour of its first point.</param>
    /// <param name="step">How many hours there are from one point to the next.</param>
    /// <param name="points">Where it goes. At least two.</param>
    /// <param name="radius">How far it reaches, in metres.</param>
    /// <param name="core">The share of that in which it is whole. From there it fades to its edge.</param>
    public Front(string id, WeatherKind kind, double born, double step, IReadOnlyList<FrontPoint> points, double radius, double core = .6)
        : this(id, kind, born, step, [.. points], radius, core, []) { }

    private Front(string id, WeatherKind kind, double born, double step, FrontPoint[] points, double radius, double core, Push[] pushes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(kind);
        if (points.Length < 2) throw new ArgumentException($"'{id}' needs two points at least.", nameof(points));
        if (!(step > 0)) throw new ArgumentOutOfRangeException(nameof(step));
        if (!(radius > 0)) throw new ArgumentOutOfRangeException(nameof(radius));
        if (!(core >= 0 && core < 1)) throw new ArgumentOutOfRangeException(nameof(core));
        (Id, Kind, Born, Step, this.points, Radius, Core, this.pushes) = (id, kind, born, step, points, radius, core, pushes);
        Ends = born + step * (points.Length - 1);
        double[] at = new double[points.Length];
        for (int i = 0; i < at.Length; i++) at[i] = born + i * step;
        knots = pushes.Length == 0 ? at
            : [.. at.Concat(pushes.SelectMany(push => (double[])[push.From, push.Until ?? push.From])).Where(edge => edge >= Born && edge <= Ends).Distinct().Order()];
    }

    public string Id { get; }
    public WeatherKind Kind { get; }
    public double Born { get; }

    /// <summary>The hour at which it is gone.</summary>
    public double Ends { get; private init; }

    /// <summary>The hour at which it would be gone if nobody had ended it. It grows and fades by that one, so up to its end it is as it would have been.</summary>
    internal double EndsByItself { get => own ?? Ends; private init => own = value; }
    private readonly double? own;
    public double Radius { get; }
    public double Core { get; }

    /// <summary>The share of its life over which it grows to its full strength, and the share over which it fades at the end.</summary>
    public double Grows { get; init; }
    public double Fades { get; init; }

    /// <summary>For how many hours it lives, if that is less than its points reach.</summary>
    public double Lasts { get => Ends - Born; init => Ends = Math.Min(Born + value, Ends); }

    /// <summary>How well it lasts over the ground at a place, from 0 to 1, for a front that depends on that. Whoever pushes it off its way changes that too.</summary>
    internal Func<double, double, double>? Holds { get; init; }

    /// <summary>The climate it is the weather of, for one that lies still over all of a climate instead of passing over.</summary>
    internal string? Climate { get; init; }

    private double Step { get; }

    /// <summary>What has been done to it.</summary>
    internal IReadOnlyList<Push> Pushes => pushes;

    public bool IsAlive(double hours) => hours >= Born && hours < Ends;

    /// <summary>Where its middle is. Before it is born that is where it will be, and afterwards where it was last.</summary>
    public (double X, double Z) Middle(double hours)
    {
        (int leg, double part) = Along(hours);
        double x = Between(points[leg].X, points[leg + 1].X, part), z = Between(points[leg].Z, points[leg + 1].Z, part);
        foreach (Push push in pushes)
        {
            double pushed = push.Lasted(Math.Min(hours, Ends));
            x += push.MetresAnHour.X * pushed;
            z += push.MetresAnHour.Y * pushed;
        }
        return (x, z);
    }

    /// <summary>Which way it goes and how fast, in metres an hour.</summary>
    public Vector2 Goes(double hours)
    {
        (int leg, _) = Along(hours);
        Vector2 goes = new((float)((points[leg + 1].X - points[leg].X) / Step), (float)((points[leg + 1].Z - points[leg].Z) / Step));
        foreach (Push push in pushes) if (hours >= push.From && !(hours >= push.Until)) goes += push.MetresAnHour;
        return goes;
    }

    /// <summary>How strong it is at its middle, from 0 to 1.</summary>
    public double Strength(double hours)
    {
        if (!IsAlive(hours)) return 0;
        (int leg, double part) = Along(hours);
        double strength = held is null ? Between(points[leg].Strength, points[leg + 1].Strength, part) : Held(held, hours), age = (hours - Born) / (EndsByItself - Born);
        if (Grows > 0 || Fades > 0) strength *= Math.Min(Grows > 0 ? Smooth(age / Grows) : 1, Fades > 0 ? Smooth((1 - age) / Fades) : 1);
        foreach (Push push in pushes) strength *= Math.Max(0, 1 + push.StrengthAnHour * push.Lasted(hours));
        return Math.Min(1, strength);
    }

    /// <summary>
    /// How much of it covers a place, from 0 to 1: all of its strength in the middle, and less and less towards its edge. The Engine has the same rule
    /// inside, and a test holds the two together.
    /// </summary>
    public double Covers(double x, double z, double hours)
    {
        double strength = Strength(hours);
        if (strength <= 0) return 0;
        (double midX, double midZ) = Middle(hours);
        double far = Math.Sqrt((x - midX) * (x - midX) + (z - midZ) * (z - midZ)) / Radius;
        return strength * Smooth((1 - far) / (1 - Core));
    }

    /// <summary>Whether it touches a place, or what lies within so many metres of it, at any time between two hours.</summary>
    public bool Touches(double x, double z, double about, double from, double to)
    {
        (from, to) = (Math.Max(from, Born), Math.Min(to, Ends));
        if (from > to) return false;
        int first = Array.BinarySearch(knots, from);
        for (int i = Math.Clamp(first < 0 ? ~first - 1 : first, 0, knots.Length - 2); i + 1 < knots.Length && knots[i] <= to; i++)
        {
            double a = Math.Max(from, knots[i]), b = Math.Min(to, knots[i + 1]);
            (double ax, double az) = Middle(a);
            (double bx, double bz) = Middle(b);
            double wayX = bx - ax, wayZ = bz - az, long2 = wayX * wayX + wayZ * wayZ;
            double part = long2 > 0 ? Math.Clamp(((x - ax) * wayX + (z - az) * wayZ) / long2, 0, 1) : 0;
            double offX = ax + wayX * part - x, offZ = az + wayZ * part - z;
            if (offX * offX + offZ * offZ <= (Radius + about) * (Radius + about)) return true;
        }
        return false;
    }

    /// <summary>When at least so much of it covers a place, one time after another. Once is the rule, but its way may bend back, or the land weaken it for a while.</summary>
    public IEnumerable<Stay> Over(double x, double z, double least)
    {
        if (!(least > 0)) throw new ArgumentOutOfRangeException(nameof(least));
        // On each straight piece it can only come once and go once, and only while its middle is near enough. That much is looked at closely.
        const int looks = 24;
        double? since = null;
        double most = 0, last = Born;
        for (int i = 0; i + 1 < knots.Length && knots[i] < Ends; i++)
        {
            if (Near(knots[i], Math.Min(knots[i + 1], Ends), x, z) is not (double a, double b)) continue;
            for (int look = 0; look <= looks; look++)
            {
                double at = a + (b - a) * look / looks, covers = Covers(x, z, at);
                if (covers >= least != since is not null)
                {
                    double edge = Edge(x, z, least, last, at);
                    if (since is double began)
                    {
                        yield return new(this, began, edge, most);
                        (since, most) = (null, 0);
                    }
                    else since = edge;
                }
                if (since is not null) most = Math.Max(most, covers);
                last = at;
            }
        }
        if (since is double still) yield return new(this, still, Ends, most);
    }

    // Between two hours, at one of which so much of it covers the place and at the other not.
    private double Edge(double x, double z, double least, double from, double to)
    {
        bool before = Covers(x, z, from) >= least;
        if (from >= to || before == Covers(x, z, to) >= least) return to;
        for (int i = 0; i < 40; i++)
        {
            double half = (from + to) / 2;
            if (Covers(x, z, half) >= least == before) from = half;
            else to = half;
        }
        return to;
    }

    // The part of a straight piece on which its middle is no further off than it reaches.
    private (double, double)? Near(double from, double to, double x, double z)
    {
        (double ax, double az) = Middle(from);
        (double bx, double bz) = Middle(to);
        double goX = bx - ax, goZ = bz - az, offX = ax - x, offZ = az - z;
        double a = goX * goX + goZ * goZ, b = 2 * (offX * goX + offZ * goZ), c = offX * offX + offZ * offZ - Radius * Radius;
        if (a == 0) return c <= 0 ? (from, to) : null;
        double root = b * b - 4 * a * c;
        if (root < 0) return null;
        root = Math.Sqrt(root);
        double first = Math.Max(0, (-b - root) / (2 * a)), second = Math.Min(1, (-b + root) / (2 * a));
        return first <= second ? (from + (to - from) * first, from + (to - from) * second) : null;
    }

    /// <summary>The same front with this done to it. All that was before each moment stays as it was.</summary>
    internal Front With(IEnumerable<Push> done)
    {
        Push[] all = [.. done];
        Front made = Made(all, null);
        if (Holds is null || all.Length == 0) return made;
        // Pushed off its way it goes over other ground, and lasts there as that has it. One change after another: each knows only of those before it, and
        // begins with what the front had come to by then.
        (double At, double Strength)[] so = [.. points.Select((point, i) => (Born + i * Step, point.Strength))];
        double last = so[^1].At;
        foreach (double at in Changes(all).Where(at => at < last))
        {
            Front then = Made(Until(all, at), null);
            List<(double, double)> next = [.. so.Where(one => one.At <= at)];
            if (next.Count > 0) next.Add((at, Held(so, at)));
            for (int i = 0; i < points.Length; i++)
            {
                double on = Born + i * Step;
                if (on <= at) continue;
                (double x, double z) = then.Middle(on);
                next.Add((on, Holds(x, z)));
            }
            so = [.. next];
        }
        return Made(all, so);
    }

    /// <summary>
    /// Whether somebody who asked between the moment it came over a place and an hour was told that it would stay so long. It doesn't go by what is done to
    /// the front after that hour, so what has counted once has counted.
    /// </summary>
    internal bool WasToStay(double x, double z, double covers, double came, double hours, double lasts)
    {
        foreach (double at in Changes(pushes).Where(at => at > came && at <= hours).Prepend(came))
        {
            Push[] known = Until(pushes, at);
            Front then = known.SequenceEqual(pushes) ? this : With(known);
            // The moment it came is found by halving, and may be a hair off.
            foreach (Stay stay in then.Over(x, z, covers))
                if (stay.From <= at + 1e-6 && stay.Until >= at && stay.Until - stay.From >= lasts) return true;
        }
        return false;
    }

    /// <summary>When something about these begins or ends, in order.</summary>
    private static IEnumerable<double> Changes(Push[] all) => all.SelectMany(push => push.Until is double until ? (double[])[push.From, until] : [push.From]).Distinct().Order();

    /// <summary>What was known of these at an hour: those that had begun, and of their ends only what had been.</summary>
    private static Push[] Until(Push[] all, double at) => [.. all.Where(push => push.From <= at).Select(push => push.Until > at ? push with { Until = null } : push)];

    private static double Held((double At, double Strength)[] so, double hours)
    {
        int next = 1;
        while (next < so.Length - 1 && so[next].At < hours) next++;
        (double from, double a) = so[next - 1];
        (double to, double b) = so[next];
        return to > from ? Between(a, b, Math.Clamp((hours - from) / (to - from), 0, 1)) : b;
    }

    private Front Made(Push[] done, (double At, double Strength)[]? so) =>
        new(Id, Kind, Born, Step, points, Radius, Core, done) { Grows = Grows, Fades = Fades, EndsByItself = EndsByItself, Ends = done.Where(push => push.Ends).Select(push => push.From).Append(EndsByItself).Min(), Holds = Holds, Climate = Climate, held = so };

    /// <summary>
    /// The same as the Engine takes it: one track, and more if it has been pushed. The Engine goes straight from point to point, and all points of a track
    /// are as far apart. So where something was done to it one track ends and another begins, and what the Engine had before that it still has.
    /// </summary>
    internal List<WeatherTrack> Tracks()
    {
        List<WeatherTrack> tracks = [];
        if (Ends <= Born) return tracks;
        (double begins, double step, WeatherPoint[] way) = Front.Until(pushes, Born) is { Length: > 0 } known ? With(known).Way(Born) : With([]).Way(Born);
        foreach (double at in Changes(pushes).Where(at => at > Born && at < Ends))
        {
            Until(at);
            (begins, step, way) = With(Front.Until(pushes, at)).Way(at);
        }
        if (Ends < EndsByItself) Until(Ends);
        else Add(begins, step, way);
        return tracks;

        // What it had been going to do, as far as that hour.
        void Until(double at)
        {
            double along = (at - begins) / step;
            int whole = Math.Min((int)along, way.Length - 2);
            double part = Math.Min(along - whole, 1);
            if (whole > 0) Add(begins, step, way[..(whole + 1)]);
            if (part > 1e-9)
            {
                WeatherPoint a = way[whole], b = way[whole + 1];
                Add(begins + whole * step, part * step, [a, new(Between(a.X, b.X, part), Between(a.Z, b.Z, part), (float)Between(a.Strength, b.Strength, part))]);
            }
        }

        // One that ends where another begins mustn't be there with it at that moment.
        void Add(double from, double every, WeatherPoint[] points) => tracks.Add(new(Kind.Brings, (float)Radius, (float)Core, from, every * (1 - 1e-10), points));
    }

    /// <summary>Its points for the Engine from an hour to its end, and how far apart they are.</summary>
    private (double Begins, double Step, WeatherPoint[] Way) Way(double from)
    {
        bool straight = Grows == 0 && Fades == 0 && pushes.Length == 0 && Ends == Born + Step * (points.Length - 1);
        int pieces = straight ? points.Length - 1 : Math.Max(1, (int)Math.Ceiling((Ends - from) / Lasts * Math.Max(Pieces, points.Length - 1)));
        WeatherPoint[] way = new WeatherPoint[pieces + 1];
        double step = (Ends - from) / pieces;
        for (int i = 0; i <= pieces; i++)
        {
            // At its very end it isn't there any more. The Engine has it there until then.
            double at = from + i * step * (1 - 1e-10);
            (double x, double z) = Middle(at);
            way[i] = new(x, z, (float)Strength(at));
        }
        return (from, step, way);
    }

    private (int Leg, double Part) Along(double hours)
    {
        double at = Math.Clamp((hours - Born) / Step, 0, points.Length - 1);
        int leg = Math.Min((int)at, points.Length - 2);
        return (leg, at - leg);
    }

    private static double Between(double a, double b, double part) => a + (b - a) * part;

    private static double Smooth(double v)
    {
        v = Math.Clamp(v, 0, 1);
        return v * v * (3 - 2 * v);
    }

    public override string ToString() => $"{Kind.Name} ({Id})";
}
