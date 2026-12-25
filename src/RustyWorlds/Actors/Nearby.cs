using System.Collections;
using System.Numerics;
using System.Runtime.InteropServices;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>Someone here, as anyone who meets them needs to know them, in the scene's coordinates.</summary>
public readonly record struct Standing(ActorId Who, Vector3 Feet, float Yaw, BodySize Body, Fate Fate, string Place)
{
    public Walker Walker => new(Who.Value, Feet, Yaw, Body, Fate != Fate.Alive);

    /// <summary>The middle of the body, where a blow is aimed and a look falls.</summary>
    public Vector3 Middle => Feet + Vector3.UnitY * (Body.Height / 2);

    /// <summary>
    /// The point of something upright that a look is held on to: in its middle from side to side, and as high as the look passes there, between
    /// its middle and its top. From close by the middle of a body is far below the eyes of whoever looks it in the face. A look that goes
    /// lower than the middle is held on to that. By their feet, those far off would come before whoever stands near.
    /// </summary>
    /// <param name="middle">Its middle.</param>
    /// <param name="above">How far it reaches up from there.</param>
    /// <param name="eyes">Where the look comes from.</param>
    /// <param name="way">Which way it goes.</param>
    internal static Vector3 HeldOn(Vector3 middle, float above, Vector3 eyes, Vector3 way)
    {
        float far = new Vector2(middle.X - eyes.X, middle.Z - eyes.Z).Length(), ahead = MathF.Max(new Vector2(way.X, way.Z).Length(), .000001f);
        return middle with { Y = Math.Clamp(eyes.Y + way.Y * far / ahead, middle.Y, middle.Y + above) };
    }

    /// <summary>How far a point lies outside the body: nothing for one within it.</summary>
    public float From(Vector3 point)
    {
        float across = MathF.Max(0, new Vector2(point.X - Feet.X, point.Z - Feet.Z).Length() - Body.Radius);
        float above = MathF.Max(0, MathF.Max(point.Y - Feet.Y - Body.Height, Feet.Y - point.Y));
        return MathF.Sqrt(across * across + above * above);
    }
}

/// <summary>
/// Those who stand near a point, as <see cref="Roster.Near"/> last found them. Senses, blows and walking all ask that way.
/// Keep one and fill it again: it uses its own room over. Walking reads it as its crowd.
/// </summary>
public sealed class Nearby : IReadOnlyList<Walker>
{
    internal List<Standing> Found { get; } = [];

    public ReadOnlySpan<Standing> All => CollectionsMarshal.AsSpan(Found);
    public int Count => Found.Count;
    public Walker this[int index] => Found[index].Walker;
    public IEnumerator<Walker> GetEnumerator() => Found.Select(standing => standing.Walker).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// Who stands where, by squares of ground, so that a hundred who look about don't each go through a thousand who sleep. The
/// roster writes someone here again only when they may have moved.
/// </summary>
internal sealed class Squares
{
    /// <summary>The side of a square, in metres: a blow looks through a few, and a look across a field through some dozens.</summary>
    private const float Side = 8;

    private readonly Dictionary<(int X, int Z), int> first = [];
    private Mark[] marks = new Mark[64];
    private int used, free = -1;
    private float widest;

    private struct Mark
    {
        internal Standing Standing;
        internal (int X, int Z) Square;
        internal int Before, After;
        internal bool Hidden;
    }

    /// <summary>Writes where someone stands, at their own mark or, for one who has none (-1), a new one. Answers the mark.</summary>
    internal int Put(int mark, in Standing standing, bool hidden)
    {
        (int, int) square = SquareOf(standing.Feet);
        widest = MathF.Max(widest, standing.Body.Radius);
        if (mark >= 0 && marks[mark].Square == square)
        {
            (marks[mark].Standing, marks[mark].Hidden) = (standing, hidden);
            return mark;
        }
        if (mark >= 0) Unlink(mark);
        else mark = Take();
        int after = first.TryGetValue(square, out int head) ? head : -1;
        if (after >= 0) marks[after].Before = mark;
        first[square] = mark;
        marks[mark] = new Mark { Standing = standing, Hidden = hidden, Square = square, Before = -1, After = after };
        return mark;
    }

    internal void Drop(int mark)
    {
        Unlink(mark);
        marks[mark] = new Mark { After = free };
        free = mark;
    }

    internal void Near(string place, Vector3 at, float reach, IRosterRules rules, List<Standing> into)
    {
        into.Clear();
        float far = reach + widest;
        (int X, int Z) from = SquareOf(at - new Vector3(far, 0, far)), to = SquareOf(at + new Vector3(far, 0, far));
        // A look further than everyone here is spread goes through those here, not through the squares.
        if ((long)(to.X - from.X + 1) * (to.Z - from.Z + 1) > first.Count)
        {
            foreach (KeyValuePair<(int, int), int> square in first) Look(square.Value, place, at, reach, rules, into);
            return;
        }
        for (int x = from.X; x <= to.X; x++)
            for (int z = from.Z; z <= to.Z; z++)
                if (first.TryGetValue((x, z), out int mark)) Look(mark, place, at, reach, rules, into);
    }

    private void Look(int mark, string place, Vector3 at, float reach, IRosterRules rules, List<Standing> into)
    {
        for (; mark >= 0; mark = marks[mark].After)
        {
            ref Mark one = ref marks[mark];
            if (!one.Hidden && one.Standing.From(at) <= reach && (one.Standing.Place == place || rules.Together(place, one.Standing.Place))) into.Add(one.Standing);
        }
    }

    private void Unlink(int mark)
    {
        (int before, int after) = (marks[mark].Before, marks[mark].After);
        if (after >= 0) marks[after].Before = before;
        if (before >= 0) marks[before].After = after;
        else if (after >= 0) first[marks[mark].Square] = after;
        else first.Remove(marks[mark].Square);
    }

    private int Take()
    {
        if (free >= 0)
        {
            int mark = free;
            free = marks[mark].After;
            return mark;
        }
        if (used == marks.Length) Array.Resize(ref marks, used * 2);
        return used++;
    }

    private static (int X, int Z) SquareOf(Vector3 at) => ((int)MathF.Floor(at.X / Side), (int)MathF.Floor(at.Z / Side));
}
