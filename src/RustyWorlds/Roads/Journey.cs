using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Roads;

/// <summary>What keeps a journey from going on.</summary>
public enum Halt
{
    /// <summary>A gate it may not pass. It waits there until the game says <see cref="Journeys.TryAgain"/>.</summary>
    Gate,

    /// <summary>Something that stands in its way: seen from close by, or left there when nobody was near any more.</summary>
    InTheWay,

    /// <summary>It was pushed off its road, and there is no way back from there.</summary>
    NoWayBack,
}

/// <summary>What holds a journey up.</summary>
/// <param name="Kind">In which way it does.</param>
/// <param name="By">The game's word for it: the gate, a tree, somebody's name.</param>
/// <param name="Stays">Whether the game has said that it is in the way also while nobody is near.</param>
public sealed record Held(Halt Kind, string By, bool Stays = false);

/// <summary>
/// Everything a save has of a journey. Where its people are is in the ledger, and what they carry along is wherever the game keeps
/// it. All of that is saved in one part, at one moment.
/// </summary>
/// <param name="Name">The game's word for it.</param>
/// <param name="Road">The name of its road.</param>
/// <param name="Metres">How far along its way it was when anything but time last changed that.</param>
/// <param name="Since">When it went on from there, or will.</param>
/// <param name="Speed">Metres for each unit of the game's time.</param>
/// <param name="Passed">How many gates it has passed.</param>
/// <param name="People">Who travels, in the order in which they would take the reins. The first holds them.</param>
public sealed record JourneyState(string Name, string Road, double Metres, double Since, double Speed, int Passed, IReadOnlyList<ActorId> People)
{
    public Held? Held { get; init; }

    /// <summary>If it was pushed off its road, the points of its way back from there. Only the first when there is no way.</summary>
    public IReadOnlyList<Vector3>? Back { get; init; }

    /// <summary>If it was pushed off, how far along its road it comes back to it.</summary>
    public double Rejoins { get; init; }
}

/// <summary>
/// Someone on the way along a road, such as a wagon with its people, whether or not anybody watches. How far it has come is worked
/// out from the time. Whatever else changes that goes through <see cref="Journeys"/>.
/// <para>How far it is along its way is in metres of its road. After a push its way begins with the way back, which lies before the
/// point where it rejoins the road: someone who has ten metres to go back to the fiftieth metre is at the fortieth.</para>
/// </summary>
public sealed class Journey
{
    /// <summary>
    /// Moments are rounded to a thousandth. Otherwise it would depend on how a sum is done whether a gate that shuts at the moment
    /// somebody comes to it shuts in time.
    /// </summary>
    private const int Digits = 3;

    private readonly Action renamed;
    private readonly List<ActorId> people;
    private double metres, since;

    // Where it was pushed to, and the way back from there if there is one.
    private Vector3? pushedTo;
    private Road? back;
    private double rejoins;

    internal Journey(JourneyState saved, Road road, Action renamed)
    {
        (Name, Road, this.renamed, people) = (saved.Name, road, renamed, [.. saved.People]);
        (metres, since, Speed, Passed, Held) = (saved.Metres, saved.Since, saved.Speed, saved.Passed, saved.Held);
        if (saved.Back is [Vector3 first, ..])
        {
            (pushedTo, rejoins) = (first, saved.Rejoins);
            if (saved.Back.Count > 1) back = new Road(road.Name, road.Place, saved.Back);
        }
        NameNext();
    }

    /// <summary>The game's word for it.</summary>
    public string Name { get; }
    public Road Road { get; }

    /// <summary>Who travels, in the order in which they would take the reins. The first holds them.</summary>
    public IReadOnlyList<ActorId> People => people;

    /// <summary>Metres for each unit of the game's time.</summary>
    public double Speed { get; private set; }

    /// <summary>How many gates it has passed.</summary>
    public int Passed { get; private set; }

    /// <summary>What holds it up, or null while it goes on or somebody takes the reins.</summary>
    public Held? Held { get; private set; }

    /// <summary>When it comes to its next stop, a gate or the end of its road. Null while nothing but time won't take it there.</summary>
    public double? Next { get; private set; }

    /// <summary>
    /// Whether it is here, as a body on real ground with whoever holds the reins, and not only on its road. When it is over, whether
    /// it was.
    /// </summary>
    public bool InPlay { get; internal set; }

    /// <summary>
    /// How far along its way its body is, while it is in play: where the journey has it when the step is over. It is a step behind
    /// that at most, after a gate that was passed in the middle of one.
    /// </summary>
    public double Body { get; internal set; }

    internal bool Over { get; set; }

    /// <summary>When to try again for whoever found no room, in seconds of play.</summary>
    internal double Again { get; set; }

    internal double NextStop => Passed < Road.Gates.Count ? Road.Gates[Passed].Metres : Road.Length;

    /// <summary>How far along its way it is at a moment. Nothing is known of how it was before anything but time last changed it.</summary>
    public double At(double moment) => Held is not null ? metres : Along(moment, since);

    /// <summary>Where it is when it has come this far along its way, turned the way it goes.</summary>
    public Spot SpotAt(double along)
    {
        if (pushedTo is not Vector3 beside || along >= rejoins) return Road.At(along);
        return back is not null ? back.At(along - rejoins + back.Length) : Road.At(rejoins) with { Feet = beside };
    }

    /// <summary>How far it can go from here before its way bends.</summary>
    internal double StraightTo(double along)
    {
        if (back is not null && along < rejoins)
        {
            double off = rejoins - back.Length, end = back.LegEnds(along - off) + off;
            if (end > along) return end;
        }
        return Road.LegEnds(along);
    }

    /// <summary>How far it would be at a moment if it went on from where it is, but not past its next stop.</summary>
    internal double Along(double moment, double from) => Math.Min(metres + Speed * Math.Max(0, moment - from), Math.Max(metres, NextStop));

    /// <summary>From this moment on it is here, held up by this or by nothing. If somebody is still taking the reins, that takes as long as it does.</summary>
    internal void Stand(double along, double now, Held? held)
    {
        (metres, since, Held) = (along, Math.Max(now, since), held);
        if (along >= rejoins) (pushedTo, back, rejoins) = (null, null, 0);
        NameNext();
    }

    /// <summary>It stopped here when whoever drove it was lost, and goes on once the next one has the reins.</summary>
    internal void ChangeHands(double along, double goesOn)
    {
        (metres, since) = (along, goesOn);
        NameNext();
    }

    internal void Pass()
    {
        Passed++;
        NameNext();
    }

    internal void Drive(double speed, double now)
    {
        if (speed == Speed) return;
        (metres, since) = (At(now), Math.Max(now, since));
        Speed = speed;
        NameNext();
    }

    /// <summary>It stands beside its road now.</summary>
    /// <param name="feet">Where.</param>
    /// <param name="now">Since when.</param>
    /// <param name="wayBack">Asks the game for the points between there and its road, none if it leads straight, or null if there is no way.</param>
    internal void Push(Vector3 feet, double now, Func<Vector3, Vector3, IReadOnlyList<Vector3>?> wayBack)
    {
        const double onIt = .001;
        double joins = Road.Nearest(feet, Math.Max(At(now), rejoins), Passed == 0 ? 0 : Road.Gates[Passed - 1].Metres, NextStop);
        Vector3 on = Road.At(joins).Feet;
        double far = Road.Flat(feet, on);
        (pushedTo, back, rejoins) = (null, null, 0);
        if (far <= onIt)
        {
            Stand(joins, now, null);
            return;
        }
        (pushedTo, rejoins) = (feet, joins);
        if (wayBack(feet, on) is IReadOnlyList<Vector3> between) back = new Road(Road.Name, Road.Place, [feet, .. between, on]);
        Stand(joins - (back?.Length ?? far), now, back is null ? new Held(Halt.NoWayBack, "no way back") : null);
    }

    internal void Lose(ActorId who) => people.Remove(who);

    internal void PutFirst(ActorId who)
    {
        if (!people.Remove(who)) throw new InvalidOperationException($"{who} doesn't travel with '{Name}', so they can't take the reins.");
        people.Insert(0, who);
    }

    internal JourneyState Read() => new(Name, Road.Name, metres, since, Speed, Passed, [.. people])
    {
        Held = Held, Back = back?.Points ?? (pushedTo is Vector3 beside ? [beside] : null), Rejoins = rejoins,
    };

    private void NameNext()
    {
        Next = Held is null && Speed > 0 ? Math.Max(since, Math.Round(since + (NextStop - metres) / Speed, Digits)) : null;
        renamed();
    }
}
