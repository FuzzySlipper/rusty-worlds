using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace RustyWorlds.Roads;

/// <summary>Something on a road that the game is asked about before anyone passes it.</summary>
/// <param name="Name">The game's word for it.</param>
/// <param name="Metres">How far along the road it stands.</param>
public readonly record struct Gate(string Name, double Metres);

/// <summary>Which way someone goes along a road.</summary>
public enum RoadDirection
{
    /// <summary>From 0 toward <see cref="Road.Length"/>.</summary>
    Forward,

    /// <summary>From <see cref="Road.Length"/> toward 0.</summary>
    Backward,
}

/// <summary>
/// A line of points in one place, from where it begins to where it ends. Each point has a height of its own, so where someone is on
/// it can be told where no ground is loaded.
/// <para>Its length is measured flat, as on a map. The real floor is rarely as high as the line says, and that mustn't change when
/// anyone arrives.</para>
/// </summary>
public sealed class Road
{
    // The points, how far along each of them lies, and which way whoever goes along each leg is turned (forward and back).
    private readonly Vector3[] points;
    private readonly double[] metres;
    private readonly Quaternion[] turns, backTurns;

    /// <param name="name">The game's word for it, by which a saved journey finds its road again.</param>
    /// <param name="place">The place whose coordinates the points are in.</param>
    /// <param name="line">The points in order. One that lies right above or below the one before it adds nothing and is left out.</param>
    /// <param name="gates">What stands on it, in any order.</param>
    public Road(string name, string place, IEnumerable<Vector3> line, params IEnumerable<Gate> gates)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(place);
        (Name, Place) = (name, place);
        List<Vector3> kept = [];
        List<double> along = [];
        foreach (Vector3 point in line)
        {
            double leg = kept.Count == 0 ? 0 : Flat(kept[^1], point);
            if (!double.IsFinite(leg) || !float.IsFinite(point.Y)) throw new ArgumentException($"'{name}' has a point at {point}.", nameof(line));
            if (kept.Count > 0 && leg == 0) continue;
            along.Add(kept.Count == 0 ? 0 : along[^1] + leg);
            kept.Add(point);
        }
        if (kept.Count < 2) throw new ArgumentException($"'{name}' leads nowhere. A road needs two points that lie apart.", nameof(line));
        (points, metres) = ([.. kept], [.. along]);
        turns = [.. kept.Zip(kept.Skip(1), static (from, to) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, -Facing.Yaw(to - from)))];
        backTurns = [.. kept.Zip(kept.Skip(1), static (from, to) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, -Facing.Yaw(from - to)))];
        Gates = [.. gates.OrderBy(gate => gate.Metres)];
        foreach (Gate gate in Gates)
            if (!(gate.Metres >= 0 && gate.Metres <= Length)) throw new ArgumentException($"'{gate.Name}' can't stand {gate.Metres} metres along '{name}', which is {Length} long.", nameof(gates));
    }

    public string Name { get; }
    public string Place { get; }
    public double Length => metres[^1];
    public IReadOnlyList<Vector3> Points => points;
    internal ReadOnlySpan<Vector3> VertexPoints => points;
    internal ReadOnlySpan<double> VertexMetres => metres;

    /// <summary>What stands on it, in the order in which whoever goes along it comes to them.</summary>
    public IReadOnlyList<Gate> Gates { get; }

    /// <summary>
    /// Where someone is who has come this far going forward, turned the way they are going and as high as the line is there.
    /// At a bend they are still turned the way they came.
    /// </summary>
    public Spot At(double along) => At(along, RoadDirection.Forward);

    /// <summary>
    /// Where someone is who stands this far along the road going in <paramref name="direction"/>, turned the way they are going
    /// and as high as the line is there. At a bend they are still turned the way they came.
    /// </summary>
    public Spot At(double along, RoadDirection direction)
    {
        if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        along = Math.Clamp(along, 0, Length);
        int leg = direction == RoadDirection.Forward ? LegTo(along) : LegFrom(along);
        Quaternion turn = direction == RoadDirection.Forward ? turns[leg] : backTurns[leg];
        return new Spot(Place, Vector3.Lerp(points[leg], points[leg + 1], (float)((along - metres[leg]) / (metres[leg + 1] - metres[leg]))), turn);
    }

    /// <summary>
    /// How many gates lie on the 0-side of someone starting at <paramref name="along"/> going in <paramref name="direction"/>.
    /// A gate standing right at <paramref name="along"/> lies ahead of them in that direction.
    /// </summary>
    public int PassedAt(double along, RoadDirection direction = RoadDirection.Forward)
    {
        if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        along = Math.Clamp(along, 0, Length);
        int count = 0;
        foreach (Gate gate in Gates)
            if (direction == RoadDirection.Forward ? gate.Metres < along : gate.Metres <= along) count++;
        return count;
    }

    /// <summary>
    /// How far along the point of the road is that somebody comes to who was on it, stands beside it now and looks for it in both
    /// directions for as long as it gets nearer. It needn't be the nearest of all: whoever is pushed across a bend, or beneath a
    /// bridge of the same road, still belongs to the stretch they were on.
    /// </summary>
    /// <param name="feet">Where they stand, in the coordinates of its place. Their height doesn't count.</param>
    /// <param name="from">How far they had come.</param>
    /// <param name="least">They don't look further back than this, such as beyond the last gate they have passed.</param>
    /// <param name="most">They don't look further on than this, such as beyond the next gate.</param>
    public double Nearest(Vector3 feet, double from, double least = 0, double most = double.PositiveInfinity)
    {
        (least, most) = (Math.Clamp(least, 0, Length), Math.Clamp(most, 0, Length));
        from = Math.Clamp(from, least, most);
        double ahead = from, behind = from;
        for (int leg = LegTo(from); leg < turns.Length && ahead < most; leg++)
        {
            double end = Math.Min(metres[leg + 1], most), next = Math.Clamp(Beside(leg, feet), ahead, end);
            // At a bend the leg before may be no nearer, though the one after it is.
            if (next == ahead && ahead < end) break;
            ahead = next;
            if (ahead < end) break;
        }
        for (int leg = LegTo(from); leg >= 0 && behind > least; leg--)
        {
            double begin = Math.Max(metres[leg], least), next = Math.Clamp(Beside(leg, feet), begin, behind);
            if (next == behind && behind > begin) break;
            behind = next;
            if (behind > begin) break;
        }
        return Flat(At(behind).Feet, feet) < Flat(At(ahead).Feet, feet) ? behind : ahead;
    }

    /// <summary>How far apart two points are on a map.</summary>
    internal static double Flat(Vector3 one, Vector3 other)
    {
        double x = (double)other.X - one.X, z = (double)other.Z - one.Z;
        return Math.Sqrt(x * x + z * z);
    }

    /// <summary>How far along the leg ends on which somebody goes on who has come this far.</summary>
    internal double LegEnds(double along)
    {
        // How far somebody has come beside the road is worked out from two lengths, and a bend mustn't be met twice for the last digit.
        const double same = 1e-6;
        int leg = LegTo(along);
        while (leg + 1 < turns.Length && metres[leg + 1] <= along + same) leg++;
        return metres[leg + 1];
    }

    /// <summary>The leg that leads up to a point this far along going forward, or the first.</summary>
    private int LegTo(double along)
    {
        int found = Array.BinarySearch(metres, along);
        return Math.Clamp((found < 0 ? ~found : found) - 1, 0, turns.Length - 1);
    }

    /// <summary>The leg that leads up to a point this far along going backward, or the last.</summary>
    private int LegFrom(double along)
    {
        int found = Array.BinarySearch(metres, along);
        return Math.Clamp(found < 0 ? ~found - 1 : found, 0, turns.Length - 1);
    }

    /// <summary>How far along the road a point is that lies beside this leg, or beyond one of its ends.</summary>
    private double Beside(int leg, Vector3 feet)
    {
        Vector3 from = points[leg], to = points[leg + 1];
        double x = (double)to.X - from.X, z = (double)to.Z - from.Z;
        return metres[leg] + (((double)feet.X - from.X) * x + ((double)feet.Z - from.Z) * z) / (metres[leg + 1] - metres[leg]);
    }
}
