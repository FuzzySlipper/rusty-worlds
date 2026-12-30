namespace RustyWorlds.Lasting;

/// <summary>A kind of thing that can go on with a part: burning, being mended, a shot that is on its way to it.</summary>
/// <param name="name">The game's word for it.</param>
/// <param name="happens">
/// Its moment has come. Here the game changes the part (<see cref="Sites.Set"/>), begins something else, or has this go on later (<see cref="Ongoing.GoesOn"/>). If it does
/// not say that, this is over.
/// </param>
public sealed class OngoingKind(string name, Action<Ongoing, double> happens)
{
    internal const string Seen = "seen near you";

    public string Name { get; } = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("It needs a name.", nameof(name)) : name;

    /// <summary>
    /// Whether near the player something finer decides about it (<see cref="INearSites"/>), and the list only while the site is far away. What goes the same way near and far,
    /// such as a shot or the work of masons, leaves this out and stays on the list.
    /// </summary>
    public bool FinerNear { get; init; }

    /// <summary>
    /// Whether it meets whatever stands there by then, as a shot does. Otherwise it belongs to the part it was begun on, and is over when that is gone or made anew.
    /// </summary>
    public bool MeetsWhatIsThere { get; init; }

    internal void Happen(Ongoing one, double moment) => happens(one, moment);
}

/// <summary>Something that goes on with one part.</summary>
public sealed class Ongoing
{
    internal Ongoing(OngoingKind kind, SitePart part, int order, OngoingState state)
    {
        (Kind, Part, Order, Number, Make, Since, Next, Much, Times) = (kind, part, order, state.Number, state.Make, state.Since, state.Next, state.Much, state.Times);
    }

    public OngoingKind Kind { get; }
    public SitePart Part { get; }
    public string What => Kind.Name;

    /// <summary>Its own number, which nothing else ever has. Whatever is thrown for it can go by this and by <see cref="Times"/>.</summary>
    public long Number { get; }

    /// <summary>Which make of the part it was begun on (<see cref="SitePart.Make"/>).</summary>
    public int Make { get; }
    public double Since { get; }

    /// <summary>When it goes on.</summary>
    public double Next { get; private set; }

    /// <summary>The game's own number for how far it has come.</summary>
    public double Much { get; private set; }

    /// <summary>How often it has gone on.</summary>
    public int Times { get; private set; }

    internal int Order { get; }
    internal bool Over { get; set; }

    /// <summary>It goes on at a later moment, and has come this far.</summary>
    public void GoesOn(double at, double much)
    {
        if (Over) throw new InvalidOperationException($"'{What}' at {Part} is over.");
        if (!(at > Next)) throw new ArgumentOutOfRangeException(nameof(at), at, $"'{What}' at {Part} went on at {Next}. The next moment has to be a later one.");
        (Next, Much) = (at, much);
        Times++;
        Part.Site.Of.Reckon();
    }

    internal OngoingState Read() => new(Number, What, Part.Name, Make, Since, Next, Much, Times);
    public override string ToString() => $"{What} at {Part}";
}

/// <summary>What a save has of something that goes on.</summary>
public sealed record OngoingState(long Number, string What, string Part, int Make, double Since, double Next, double Much = 0, int Times = 0);

/// <summary>What a save has of a part that isn't as it was built.</summary>
public sealed record PartState(string Name, Left Left, int Make);

/// <summary>What a save has of a site. It doesn't say whether the site was near: after loading it is far, until it comes.</summary>
public sealed record SiteState(string Name, IReadOnlyList<PartState> Parts, IReadOnlyList<OngoingState> Ongoing);

/// <summary>Everything a save has of all sites.</summary>
/// <param name="Numbers">How many numbers have been given out.</param>
/// <param name="All">Each site.</param>
public sealed record SitesState(long Numbers, IReadOnlyList<SiteState> All);
