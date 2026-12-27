using Rusty.Engine;

namespace RustyWorlds.Actors;

/// <summary>
/// The last blows and shots of everyone, with the reason for each that didn't land, for whoever works on the game. <see cref="Strikes"/> writes
/// its own, where it decides them. A game that decides blows itself adds them with <see cref="Add"/>. While it is off nothing is asked, kept or made.
/// </summary>
/// <param name="nameOf">What somebody is called.</param>
public sealed class StrikeLog(Func<ActorId, string>? nameOf = null)
{
    /// <summary>So many are kept.</summary>
    public const int Most = 40;

    private readonly List<LoggedStrike> last = [];
    private long count;

    /// <summary>Whether anybody wants it now. Ask that before working out anything only for the log.</summary>
    public bool IsOn { get; private set; }

    /// <summary>The last ones, the oldest first.</summary>
    public IReadOnlyList<LoggedStrike> Last => last;

    /// <summary>What a solid thing is called that a blow met, or null to say no more than that it is a wall or a door.</summary>
    public Func<SpatialHit, string?>? NameOfSolid { get; init; }

    /// <summary>How long the world has gone on since it was switched on, in seconds.</summary>
    public double Now { get; private set; }

    /// <summary>So much time has passed in the fight. <see cref="Strikes"/> says it itself, and so does a game that decides blows itself.</summary>
    public void Step(float seconds)
    {
        if (IsOn) Now += seconds;
    }

    /// <summary>Switches it on or off. Off, it forgets what it had.</summary>
    public void Switch(bool on)
    {
        if (IsOn == on) return;
        (IsOn, Now, count) = (on, 0, 0);
        last.Clear();
    }

    /// <summary>Adds one that is over. The log gives it its number and its moment. Off, it does nothing.</summary>
    public void Add(LoggedStrike one)
    {
        ArgumentNullException.ThrowIfNull(one);
        if (!IsOn) return;
        if (last.Count == Most) last.RemoveAt(0);
        last.Add(one with { Number = ++count, When = Now });
    }

    /// <summary>For whoever is looked for beyond what a blow reaches.</summary>
    internal Nearby Near { get; } = new();

    internal string NameOf(ActorId who) => nameOf?.Invoke(who) ?? who.ToString();
    internal string NameOf(in SpatialHit met) => NameOfSolid?.Invoke(met) ?? (met.Kind == SpatialHitKind.Entity ? $"door {met.Entity}" : "a wall");
}
