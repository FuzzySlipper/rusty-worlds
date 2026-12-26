using System.Numerics;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace RustyWorlds.Maps;

/// <summary>Something as the compass has it.</summary>
/// <param name="Landmark">What it is.</param>
/// <param name="Far">How far off across the ground, in metres.</param>
/// <param name="Bearing">Which way it lies by the compass, in radians: 0 is north and a quarter turn is east.</param>
/// <param name="Says">The whole of it for whoever can't see the band: "chapel, 3.0 km, south-east".</param>
/// <param name="IsAhead">Whether it is in the half of the world before them, which the band shows.</param>
/// <param name="IsNamed">Whether its name stands on the band.</param>
public readonly record struct CompassMark(Landmark Landmark, double Far, float Bearing, string Says, bool IsAhead, bool IsNamed);

/// <summary>
/// The compass: which way the player faces, and what there is to point to on the map they are on, the most important and the nearest
/// first. The marks of another map aren't on it, above all not those above while they are under the ground.
/// <para>While nothing but the direction changes it uses no new memory.</para>
/// </summary>
public sealed class Compass(MapBook book)
{
    /// <summary>Half of what the band shows, in radians.</summary>
    public const float Half = MathF.PI / 2;

    private readonly List<Landmark> all = [];
    private CompassMark[] marks = [], before = [];
    private int count;

    /// <summary>How many have their name on the band at most.</summary>
    public int Names { get; init; } = 3;

    /// <summary>How near the middle of the band a name can stand, and how far apart two of them, in radians.</summary>
    public float NamesWithin { get; init; } = MathF.PI / 3;
    public float NamesApart { get; init; } = MathF.PI / 9;

    /// <summary>What is nearer than this they are at, and it is no longer pointed to, in metres.</summary>
    public float AtIt { get; init; } = 3;

    /// <summary>Which way they face, in radians.</summary>
    public float Yaw { get; private set; }

    /// <summary>What it points to, those before the player and those behind.</summary>
    public ReadOnlySpan<CompassMark> Marks => marks.AsSpan(0, count);

    /// <summary>Works out where everything lies now. Given before it is shown.</summary>
    public void Look()
    {
        MapPlace here = book.Rules.Here;
        Yaw = here.Yaw;
        (marks, before) = (before, marks);
        int had = count;
        count = 0;
        all.Clear();
        if (here.Map is string map) book.All(map, all);
        if (marks.Length < all.Count) marks = new CompassMark[Math.Max(all.Count, marks.Length * 2)];
        foreach (Landmark one in all)
        {
            Vector3 way = one.At - here.Feet;
            double far = new Vector2(way.X, way.Z).Length();
            if (far < AtIt || far > one.ShowsFrom) continue;
            float bearing = Facing.Yaw(way);
            CompassMark mark = new(one, far, bearing, Says(one, far, bearing, before.AsSpan(0, Math.Min(had, before.Length))), MathF.Abs(Off(bearing, Yaw)) <= Half, false);
            int at = count++;
            for (; at > 0 && Before(mark, marks[at - 1]); at--) marks[at] = marks[at - 1];
            marks[at] = mark;
        }
        int named = 0;
        for (int i = 0; i < count && named < Names; i++)
        {
            float off = Off(marks[i].Bearing, Yaw);
            bool room = MathF.Abs(off) <= NamesWithin;
            for (int other = 0; room && other < i; other++) room = !marks[other].IsNamed || MathF.Abs(Off(marks[other].Bearing, marks[i].Bearing)) >= NamesApart;
            if (!room) continue;
            marks[i] = marks[i] with { IsNamed = true };
            named++;
        }
    }

    /// <summary>How far one direction is from another, to the right or, below 0, to the left, in radians and by the shorter way.</summary>
    public static float Off(float bearing, float yaw) => MathF.IEEERemainder(bearing - yaw, MathF.Tau);

    private static bool Before(in CompassMark one, in CompassMark other) => one.Landmark.First != other.Landmark.First ? one.Landmark.First : one.Far < other.Far;

    /// <summary>The words of the last time, as long as they are still so.</summary>
    private static string Says(in Landmark one, double far, float bearing, ReadOnlySpan<CompassMark> before)
    {
        string wind = Bearing.WindOf(bearing);
        foreach (ref readonly CompassMark was in before)
            if (was.Landmark.Id == one.Id && was.Landmark.Name == one.Name && Distance.Step(was.Far) == Distance.Step(far) && Bearing.WindOf(was.Bearing) == wind) return was.Says;
        return $"{one.Name}, {Distance.Say(far)}, {wind}";
    }
}
