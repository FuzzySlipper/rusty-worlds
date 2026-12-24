using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Places;

/// <summary>
/// Somewhere to be, by the game's name for it, with one place around it. An <see cref="Atlas"/> makes it. It is known by its
/// name everywhere else (<see cref="Spot.Place"/>), so keep the name and not this.
/// </summary>
public sealed class Place
{
    private readonly Dictionary<object, object> answers = [];

    internal Place(string name, Place? around, bool joined, Vector3 at, Bounds? bounds, int comesFirst, int squares, ulong number)
    {
        (Name, Around, Joined, At, Bounds, ComesFirst, Squares, Number) = (name, around, joined, at, bounds, comesFirst, squares, number);
        Ground = joined ? around!.Ground : this;
        Lies = joined ? around!.Lies + at : Vector3.Zero;
        Depth = around is null ? 0 : around.Depth + 1;
    }

    public string Name { get; }

    /// <summary>The place it lies in, or null for the outermost.</summary>
    public Place? Around { get; }

    /// <summary>Whether it is part of the ground of the place around it, so that you walk in. Otherwise it is apart, with a space of its own.</summary>
    public bool Joined { get; }

    /// <summary>
    /// Where it lies in the place around it. For a joined place this is where its own coordinates begin, and for one apart it is
    /// the spot that the place around it answers for.
    /// </summary>
    public Vector3 At { get; }

    /// <summary>The place whose ground this is part of: itself, unless it is joined to another.</summary>
    public Place Ground { get; }

    /// <summary>Where its coordinates begin in those of its ground. It is always at whole metres, so that nothing is rounded.</summary>
    public Vector3 Lies { get; }

    public override string ToString() => Name;

    /// <summary>What it is like, whatever the place around it says. "None" is an answer too: a null, where the question has one.</summary>
    public Place Says<T>(Question<T> question, T answer) => Say(question, new Answer<T> { Always = answer });

    /// <summary>The same, by the spot, which is given in this place's own coordinates.</summary>
    public Place Varies<T>(Question<T> question, Func<Spot, T> there) => Say(question, new Answer<T> { There = there });

    /// <summary>
    /// The same, by the spot and by what the place around it answers there, for what changes little by little: in the mouth of a
    /// cave it is as light as outside, and further down it is dark.
    /// </summary>
    public Place Varies<T>(Question<T> question, Func<Spot, T, T> there) => Say(question, new Answer<T> { Shading = there });

    /// <summary>Leaves a question to the place around it again.</summary>
    public Place SaysNothingOf<T>(Question<T> question)
    {
        answers.Remove(question);
        return this;
    }

    internal Bounds? Bounds { get; }
    internal int ComesFirst { get; }

    /// <summary>In which order it was made.</summary>
    internal ulong Number { get; }

    /// <summary>The side of the squares it is divided into where nothing else lies, in metres, or 0.</summary>
    internal int Squares { get; }

    /// <summary>For one of those squares, which one.</summary>
    internal (int X, int Z)? Square { get; init; }

    /// <summary>For one of those squares, how many stretches of loaded ground it is part of.</summary>
    internal int Loaded { get; set; }

    /// <summary>How many places lie around it.</summary>
    internal int Depth { get; }

    /// <summary>What lies in it, on its ground and apart.</summary>
    internal Inside Inside { get; } = new();

    /// <summary>Whether there is nothing to it but its name.</summary>
    internal bool Plain => answers.Count == 0 && Inside.Count == 0;

    internal Answer<T>? AnswerTo<T>(Question<T> question) => answers.TryGetValue(question, out object? answer) ? (Answer<T>)answer : null;

    /// <summary>A spot of this place as the place around it has it.</summary>
    internal Spot Outward(in Spot at) => new(Around!.Name, Joined ? at.Feet + At : At, at.Turn);

    private Place Say<T>(Question<T> question, Answer<T> answer)
    {
        ArgumentNullException.ThrowIfNull(question);
        answers[question] = answer;
        return this;
    }
}

/// <summary>
/// The places that lie in one other, by squares of ground, so that a walker in a land of a thousand towns is held against the
/// one or two nearby.
/// </summary>
internal sealed class Inside
{
    /// <summary>The side of a square in metres, and across how many of them a place is still written into each.</summary>
    private const int Side = 64;
    private const int Most = 256;

    private readonly Dictionary<(int, int), Place[]> near = [];
    private Place[] wide = [];
    private int others;

    /// <summary>How many lie in it, joined or apart, and its own squares that have been made.</summary>
    internal int Count => others + Squares.Count;

    internal Dictionary<(int X, int Z), Place> Squares { get; } = [];

    internal void Add(Place place)
    {
        others++;
        Write(place, static (list, one) => [.. list, one]);
    }

    internal void Remove(Place place)
    {
        others--;
        Write(place, static (list, one) => [.. list.Where(other => other != one)]);
    }

    /// <summary>The joined place that holds this spot, if any does. Of several it is the one that comes first, and of equals the one made first.</summary>
    /// <param name="around">The place whose inside this is.</param>
    /// <param name="from">Where the coordinates begin in which the spot is given, on the same ground.</param>
    /// <param name="feet">The spot.</param>
    internal Place? Holding(Place around, Vector3 from, Vector3 feet)
    {
        Place? first = null;
        Look(wide, from, feet, ref first);
        if (near.TryGetValue(SquareOf(feet, from - around.Lies, Side), out Place[]? close)) Look(close, from, feet, ref first);
        return first;
    }

    /// <summary>The square a point is in, given from a corner at whole metres. The two are put together in more digits than either has, or a point far out would be rounded over the edge.</summary>
    internal static (int X, int Z) SquareOf(Vector3 at, Vector3 corner, int side) => ((int)Math.Floor(((double)at.X + corner.X) / side), (int)Math.Floor(((double)at.Z + corner.Z) / side));

    private static void Look(Place[] places, Vector3 from, Vector3 feet, ref Place? first)
    {
        foreach (Place place in places)
            // From the one to the other directly: both begin at whole metres, so a spot far out isn't rounded on the way.
            if ((first is null || place.ComesFirst > first.ComesFirst || place.ComesFirst == first.ComesFirst && place.Number < first.Number) && place.Bounds!.Holds(feet + (from - place.Lies))) first = place;
    }

    private void Write(Place place, Func<Place[], Place, Place[]> change)
    {
        if (place.Bounds is not Bounds bounds) return;
        // A metre more all round, because whether the bounds hold a spot is reckoned in their own coordinates, and rounded there.
        (int X, int Z) from = SquareOf(bounds.Min - Vector3.One, place.At, Side), to = SquareOf(bounds.Max + Vector3.One, place.At, Side);
        if ((long)(to.X - from.X + 1) * (to.Z - from.Z + 1) > Most)
        {
            wide = change(wide, place);
            return;
        }
        for (int x = from.X; x <= to.X; x++)
            for (int z = from.Z; z <= to.Z; z++)
            {
                Place[] left = change(near.GetValueOrDefault((x, z), []), place);
                if (left.Length > 0) near[(x, z)] = left;
                else near.Remove((x, z));
            }
    }
}
