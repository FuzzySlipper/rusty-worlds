using Rusty.Engine.Mechanics;

namespace RustyWorlds.Living;

/// <summary>
/// A point on a gauge that someone is told of when they reach it: hungry, freezing, exhausted. They are told once, and again
/// only after it has got better in between.
/// </summary>
public sealed class GaugeMark
{
    /// <param name="name">What the game calls it.</param>
    /// <param name="at">Where it is reached, as a share of all there can be.</param>
    /// <param name="until">Where it is over again. More than <paramref name="at"/> for a gauge that runs low, less for one that fills up.</param>
    public GaugeMark(string name, double at, double until)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (!(at is >= 0 and <= 1)) throw new ArgumentOutOfRangeException(nameof(at));
        if (!(until is >= 0 and <= 1) || until == at) throw new ArgumentOutOfRangeException(nameof(until), "It has to get better than where it was reached.");
        (Name, At, Until) = (name, at, until);
    }

    public string Name { get; }
    public double At { get; }
    public double Until { get; }

    /// <summary>Whether it is reached by running low, as hunger is, and not by filling up.</summary>
    public bool Low => At < Until;

    public override string ToString() => Name;
}

/// <summary>
/// An amount that a body has and that rises and falls with the clock, as the game describes it: food, wetness, breath, stamina,
/// tiredness. The amount itself is one of the Engine's tracks among someone's numbers, so whatever changes how much of it they
/// can have works on it too. Someone without that track doesn't have it: a ghost doesn't breathe.
/// </summary>
/// <param name="name">What the game calls it. A save knows it by this name.</param>
/// <param name="track">Where it is among their numbers.</param>
public sealed class GaugeKind(string name, TrackId track)
{
    public string Name { get; } = name ?? throw new ArgumentNullException(nameof(name));
    public TrackId Track { get; } = track;

    /// <summary>Whether all is well when it is empty, as with wetness and tiredness. Otherwise it is when it is full.</summary>
    public bool Empty { get; init; }

    /// <summary>
    /// How long nothing of it comes back after a cost, in the clock's time. Stamina comes back after a quiet moment. The game
    /// turns seconds of play into the clock's time by its pace.
    /// </summary>
    public double Quiet
    {
        get;
        init => field = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>
    /// How often the game is asked anew how fast it changes, at whole multiples of the clock's time. It is for one that goes by
    /// another amount, as a chill does by how wet someone is. Without it the game is asked whenever anything is different,
    /// and then the answer has to go by what holds for a while: what they do, the weather, what is on them, marks they have reached.
    /// </summary>
    public double? Every
    {
        get;
        init => field = value is null or > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    public IReadOnlyList<GaugeMark> Marks { get; init; } = [];

    public override string ToString() => Name;
}
