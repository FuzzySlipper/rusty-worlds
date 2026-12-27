using RustyWorlds.Actors;
using RustyWorlds.Developing;

namespace RustyWorlds.Places;

/// <summary>Someone has left a place or come into one.</summary>
/// <param name="Who">Who it is.</param>
/// <param name="Place">The place they have left, or come into.</param>
/// <param name="From">The innermost place they were in, or none for someone who wasn't here before, such as the player of a loaded game.</param>
/// <param name="To">The innermost place they are in now.</param>
public readonly record struct Edge(ActorId Who, Place Place, Place? From, Place To);

/// <summary>
/// One line in a game's list of what is told when someone leaves a place or comes into one. The game writes the list once, in
/// one place, and its order is the order in which they are told. Nobody who sends someone anywhere has to remember any of it.
/// <para>Everyone's comings and goings are told, whether they walked over (<see cref="Edges"/>) or went another way
/// (<see cref="Crossings"/>). A line that is only about the player looks at who it is.</para>
/// <para>A line that throws stops the list there, and whoever had the game step on is given what it threw.</para>
/// </summary>
public abstract class AtAnEdge
{
    private readonly Action<Edge> tells;

    private protected AtAnEdge(string name, Action<Edge> tells)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(tells);
        (Name, this.tells) = (name, tells);
    }

    /// <summary>The game's word for it, for messages and tests.</summary>
    public string Name { get; }

    internal void Tell(in Edge edge) => tells(edge);
}

/// <summary>Told of every place someone leaves, the innermost first. They are where they were going by then.</summary>
public sealed class AsTheyLeave(string name, Action<Edge> tells) : AtAnEdge(name, tells);

/// <summary>Told of every place someone comes into, the outermost first.</summary>
public sealed class AsTheyEnter(string name, Action<Edge> tells) : AtAnEdge(name, tells);

/// <summary>
/// Sees to it that the roster has everyone who walks in the innermost place they are in, and tells the game when that changes.
/// Say <see cref="Step"/> once a step, after everyone has walked. Between two edges it is only looked whether they are still
/// inside, and nobody else ever has to look.
/// </summary>
/// <param name="atlas">The game's places.</param>
/// <param name="roster">Who is here. It has the only answer to where someone is.</param>
/// <param name="told">What is told, in this order. A place that lies around both ends of the walk is neither left nor entered.</param>
public sealed class Edges(Atlas atlas, Roster roster, params IReadOnlyList<AtAnEdge> told)
{
    private static readonly Part timedAs = new("places");

    private readonly AtAnEdge[] told = [.. told];

    // Letting go of squares waits until there are twice as many as were left the last time, so that nobody who paces up and down
    // at an edge has one made again and again.
    private const int Few = 16;
    private int enough = Few;

    /// <summary>Looks where everyone awake is by now.</summary>
    public void Step()
    {
        using Timing timing = timedAs.Time();
        foreach (ActorId who in roster.Awake) Look(who);
        if (atlas.SquareCount <= enough) return;
        atlas.Tidy(roster);
        enough = Math.Max(Few, atlas.SquareCount * 2);
    }

    /// <summary>Looks where one of those here is by now, when it matters before the step is over.</summary>
    public void Look(ActorId who)
    {
        if (roster.Where(who) is not Spot spot) return;
        Place to = atlas.At(spot);
        if (to.Name == spot.Place) return;
        // Within a hair's breadth of an edge each of the two places may round them to the other side of it. They have crossed
        // when the other has them inside too, or they would go back and forth while they stand still.
        if (atlas.At(new Spot(to.Name, roster.InPlace(to.Name, roster.StandingOf(who).Feet))) != to) return;
        Place from = atlas[spot.Place];
        roster.Enter(who, to.Name);
        Tell(who, from, to);
    }

    /// <summary>Tells the list that someone who was in the one place is in the other now, or has only come if they were nowhere.</summary>
    internal void Tell(ActorId who, Place? from, Place to)
    {
        Place? both = from;
        while (both is not null && !Around(both, to)) both = both.Around;
        for (Place? left = from; left is not null && left != both; left = left.Around)
            foreach (AtAnEdge line in told)
                if (line is AsTheyLeave) line.Tell(new Edge(who, left, from, to));
        for (int depth = both is null ? 0 : both.Depth + 1; depth <= to.Depth; depth++)
        {
            Place entered = to;
            while (entered.Depth > depth) entered = entered.Around!;
            foreach (AtAnEdge line in told)
                if (line is AsTheyEnter) line.Tell(new Edge(who, entered, from, to));
        }
    }

    /// <summary>Whether a place is this one or lies in it.</summary>
    private static bool Around(Place around, Place? place)
    {
        while (place is not null && place != around) place = place.Around;
        return place is not null;
    }
}
