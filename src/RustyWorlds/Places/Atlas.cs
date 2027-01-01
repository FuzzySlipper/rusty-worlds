using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Places;

/// <summary>
/// Every place the game has made, and how they lie in one another. It answers which of them a spot is in, how two of them lie
/// to each other and what it is like there. Who is where stays with the <see cref="Roster"/>.
/// <para>A game's <see cref="IRosterRules"/> hands on <see cref="Together"/>, <see cref="Within"/> and <see cref="Innermost"/>, so
/// that walking over an edge from one joined place to another is no departure for anyone, and whatever lies about belongs to the
/// place it lies in.</para>
/// <para>Nothing of it is saved. The game makes its places again, and a spot names the one it is in.</para>
/// </summary>
public sealed class Atlas
{
    private readonly Dictionary<string, Place> places = [];
    private readonly Dictionary<string, Place>.AlternateLookup<ReadOnlySpan<char>> byLetters;
    private readonly Dictionary<object, object> lookers = [];
    private readonly HashSet<string> stoodIn = [];
    private readonly List<Place> squares = [];
    private ulong made;

    public Atlas() => byLetters = places.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>A place that lies in no other, such as a land.</summary>
    /// <param name="name">The game's name for it. No other place has it.</param>
    /// <param name="squares">
    /// The side of the squares it is divided into, in whole metres, or 0 for none. Each of them is a joined place with a name and
    /// coordinates of its own, wherever no other place lies, so that a spot stays exact however far out it is, and so that the
    /// land is remembered and forgotten a square at a time. They are made where ground is loaded (<see cref="Stretch.Around"/>) or
    /// else when somebody comes there, and go again (<see cref="Tidy"/>).
    /// </param>
    public Place Outermost(string name, int squares = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(squares);
        return Add(new Place(name, null, false, Vector3.Zero, null, 0, squares, ++made));
    }

    /// <summary>A place that is part of the ground of the one around it: you walk in, and nothing loads.</summary>
    /// <param name="name">The game's name for it. No other place has it.</param>
    /// <param name="around">The place it lies in. Only what is inside that one too counts as inside this.</param>
    /// <param name="bounds">The room it takes up, in its own coordinates.</param>
    /// <param name="at">
    /// Where its own coordinates begin in those of the place around it, in whole metres. By default they are the same, which is
    /// simplest for whatever lies close by.
    /// </param>
    /// <param name="comesFirst">Which place you are in where two in the same one overlap: the one with the higher number.</param>
    public Place Joined(string name, Place around, Bounds bounds, Vector3 at = default, int comesFirst = 0)
    {
        ArgumentNullException.ThrowIfNull(bounds);
        if (at != Vector3.Round(at)) throw new ArgumentException($"'{name}' has to lie at whole metres and not at {at}, or whatever stands in it is rounded.", nameof(at));
        return Add(new Place(name, Known(around), true, at, bounds, comesFirst, 0, ++made));
    }

    /// <summary>A place with a space of its own, such as one behind a door. It may be bigger than it looks from outside.</summary>
    /// <param name="name">The game's name for it. No other place has it.</param>
    /// <param name="around">The place it lies in.</param>
    /// <param name="at">Where it lies there: the spot by which the place around it answers, for what differs from spot to spot.</param>
    public Place Apart(string name, Place around, Vector3 at) => Add(new Place(name, Known(around), false, at, null, 0, 0, ++made));

    /// <summary>
    /// Takes a place out again, such as a tent that was struck. No other place lies in it any more, nobody is there, and what was
    /// left there has been moved or forgotten (<see cref="Handling.Things.Forget"/>). If it is put somewhere else at once under the
    /// same name, as a ship is, all of that goes with it.
    /// </summary>
    public void Remove(Place place)
    {
        if (Known(place).Inside.Count > 0) throw new InvalidOperationException($"Other places still lie in '{place}'.");
        if (place.Loaded > 0) throw new InvalidOperationException($"The ground of '{place}' is still loaded.");
        squares.Remove(place);
        Drop(place);
    }

    /// <summary>The place of this name.</summary>
    public Place this[string name] => Find(name) ?? throw new KeyNotFoundException($"There is no place '{name}'.");

    /// <summary>The place of this name, or null when the game hasn't made it.</summary>
    public Place? Find(string name) => places.TryGetValue(name, out Place? place) ? place : SquareNamed(name, out Place? land, out (int, int) square) ? Square(land, square) : null;

    /// <summary>
    /// The one answer to which place a spot is in: the innermost, of all those on the ground of the place it names. Someone here
    /// is asked for with <see cref="Roster.Where"/>, which knows it already.
    /// <para>It makes nothing new, but for a square of a land where nobody has been and whose ground isn't loaded
    /// (<see cref="Stretch.Around"/>).</para>
    /// </summary>
    public Place At(in Spot spot)
    {
        Place now = GroundOf(spot.Place, out Vector3 lies);
        while (true)
        {
            Place? further = now.Inside.Holding(now, lies, spot.Feet);
            if (further is null && now.Squares > 0) further = Square(now, Inside.SquareOf(spot.Feet, lies - now.Lies, now.Squares));
            if (further is null) return now;
            now = further;
        }
    }

    /// <summary>The same spot as another place on the same ground has it, so that one place's points can be held against another's.</summary>
    public Spot In(string place, in Spot spot)
    {
        if (GroundOf(spot.Place, out Vector3 from) != GroundOf(place, out Vector3 to)) throw new ArgumentException($"'{spot.Place}' and '{place}' don't share any ground.", nameof(place));
        return new Spot(place, spot.Feet + (from - to), spot.Turn);
    }

    /// <summary>The same spot by the place it is really in (<see cref="At"/>), whose coordinates are as exact far out as they are at home: <see cref="IRosterRules.Innermost"/>.</summary>
    public Spot Innermost(in Spot spot) => In(At(spot).Name, spot);

    /// <summary>Where a place's coordinates begin in those of its ground: <see cref="Place.Lies"/>, also for a square that isn't there now.</summary>
    public Vector3 Lies(string place)
    {
        GroundOf(place, out Vector3 lies);
        return lies;
    }

    /// <summary>
    /// Whether two places are on the same ground, so that you can walk from one to the other: <see cref="IRosterRules.Together"/>.
    /// A place the game hasn't made is only together with itself.
    /// </summary>
    public bool Together(string place, string other) => place == other || NearestMade(place)?.Ground is Place ground && ground == NearestMade(other)?.Ground;

    /// <summary>
    /// Whether a place is this one or lies somewhere in it, joined or apart: <see cref="IRosterRules.Within"/>.
    /// </summary>
    public bool Within(string place, string around)
    {
        if (place == around) return true;
        for (Place? one = NearestMade(place); one is not null; one = one.Around)
            if (one.Name == around) return true;
        return false;
    }

    /// <summary>Has this be asked of the spot itself before any place answers.</summary>
    public void SpotFirst<T>(Question<T> question, LooksThere<T> looks)
    {
        ArgumentNullException.ThrowIfNull(looks);
        lookers[question] = looks;
    }

    /// <summary>
    /// What it is like at a spot. The spot itself answers first, if it can tell, then the place it is in, and then each place
    /// around that one. It makes nothing new, so it may be asked many times a step.
    /// </summary>
    public T Ask<T>(Question<T> question, in Spot at)
    {
        if (lookers.TryGetValue(question, out object? looks) && ((LooksThere<T>)looks)(at, out T answer)) return answer;
        if (places.TryGetValue(at.Place, out Place? place)) return AnswerOf(place, question, at);
        // A square that isn't there has nothing to say, so the land it lies in answers.
        Place land = GroundOf(at.Place, out Vector3 lies);
        return AnswerOf(land, question, new Spot(land.Name, at.Feet + lies, at.Turn));
    }

    /// <summary>
    /// Lets go of the squares that nobody here stands in, whose ground isn't loaded and that the game has said nothing about.
    /// Whoever is away in one, and what is remembered of it, goes by its name, and it is made again when somebody comes.
    /// <see cref="Edges"/> does this when there are many more than there were.
    /// </summary>
    public void Tidy(Roster roster)
    {
        stoodIn.Clear();
        roster.StoodIn(stoodIn);
        for (int i = squares.Count - 1; i >= 0; i--)
            if (squares[i] is { Plain: true, Loaded: 0 } gone && !stoodIn.Contains(gone.Name))
            {
                squares.RemoveAt(i);
                Drop(gone);
            }
    }

    /// <summary>How many squares there are now.</summary>
    public int SquareCount => squares.Count;

    private static T AnswerOf<T>(Place? place, Question<T> question, Spot at)
    {
        while (place is not null)
        {
            if (place.AnswerTo(question) is Answer<T> answer)
                return answer.Shading is { } shading ? shading(at, place.Around is null ? question.Otherwise : AnswerOf(place.Around, question, place.Outward(at)))
                    : answer.There is { } there ? there(at) : answer.Always;
            if (place.Around is not null) at = place.Outward(at);
            place = place.Around;
        }
        return question.Otherwise;
    }

    private Place Add(Place place)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(place.Name, "name");
        if (Find(place.Name) is not null) throw new ArgumentException($"There is a place '{place}' already.", nameof(place));
        places.Add(place.Name, place);
        place.Around?.Inside.Add(place);
        return place;
    }

    private void Drop(Place place)
    {
        places.Remove(place.Name);
        if (place.Square is (int, int) square) place.Around!.Inside.Squares.Remove(square);
        else place.Around?.Inside.Remove(place);
    }

    internal Place Known(Place place) => places.GetValueOrDefault(place.Name) == place ? place : throw new ArgumentException($"'{place}' isn't one of these places, or no longer.", nameof(place));

    internal Place Square(Place land, (int X, int Z) square)
    {
        if (land.Inside.Squares.TryGetValue(square, out Place? place)) return place;
        place = new Place(string.Create(CultureInfo.InvariantCulture, $"{land.Name} {square.X},{square.Z}"), land, true, CornerOf(land, square), null, 0, 0, ++made) { Square = square };
        land.Inside.Squares.Add(square, place);
        places.Add(place.Name, place);
        squares.Add(place);
        return place;
    }

    private static Vector3 CornerOf(Place land, (int X, int Z) square) => new((float)square.X * land.Squares, 0, (float)square.Z * land.Squares);

    /// <summary>The ground a place is part of, and where the place lies on it, also for a square that isn't there. It makes none.</summary>
    internal Place GroundOf(string name, out Vector3 lies)
    {
        if (places.TryGetValue(name, out Place? place))
        {
            lies = place.Lies;
            return place.Ground;
        }
        if (!SquareNamed(name, out Place? land, out (int, int) square)) throw new KeyNotFoundException($"There is no place '{name}'.");
        lies = CornerOf(land, square);
        return land;
    }

    /// <summary>The place of this name, or for a square that hasn't been made the land it lies in, so that asking makes nothing.</summary>
    internal Place? TryFind(string name) => NearestMade(name);

    /// <summary>
    /// Like <see cref="Innermost"/>, but never creates new land squares so steady-state location queries allocate nothing.
    /// </summary>
    internal Spot TrySnap(in Spot spot)
    {
        if (NearestMade(spot.Place) is null) return spot;
        Place now = GroundOf(spot.Place, out Vector3 lies);
        while (true)
        {
            Place? further = now.Inside.Holding(now, lies, spot.Feet);
            if (further is null && now.Squares > 0)
                now.Inside.Squares.TryGetValue(Inside.SquareOf(spot.Feet, lies - now.Lies, now.Squares), out further);
            if (further is null) break;
            now = further;
        }
        return now.Name == spot.Place ? spot : new Spot(now.Name, spot.Feet + (lies - now.Lies), spot.Turn);
    }

    /// <summary>The place of this name, or for a square that hasn't been made the land it lies in, so that asking makes nothing.</summary>
    private Place? NearestMade(string name) => places.TryGetValue(name, out Place? place) ? place : SquareNamed(name, out Place? land, out _) ? land : null;

    private bool SquareNamed(ReadOnlySpan<char> name, [NotNullWhen(true)] out Place? land, out (int X, int Z) square)
    {
        (land, square) = (null, default);
        int space = name.LastIndexOf(' '), comma = name.LastIndexOf(',');
        return space > 0 && comma > space && Whole(name[(space + 1)..comma], out square.X) && Whole(name[(comma + 1)..], out square.Z)
            && byLetters.TryGetValue(name[..space], out land) && land.Squares > 0;

        static bool Whole(ReadOnlySpan<char> letters, out int number) => int.TryParse(letters, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
    }
}
