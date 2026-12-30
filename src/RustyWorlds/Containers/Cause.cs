using RustyWorlds.Actors;

namespace RustyWorlds.Containers;

/// <summary>What is said of a change, for the history of whatever is followed (<see cref="Histories"/>). Of anything else nobody asks.</summary>
/// <param name="What">In one word of the game's, such as "sold", or one of <see cref="Became"/>.</param>
/// <param name="By">Who did it, if anybody did.</param>
/// <param name="Because">What else there is to say of it, in the game's own words.</param>
public readonly record struct Cause(string What, ActorId? By = null, string? Because = null);

/// <summary>
/// The words Worlds itself has for what becomes of something. A game may say any other in their place, and may have ends of its
/// own: sunk in the river, sold out of the world.
/// </summary>
public static class Became
{
    /// <summary>It is followed from here on.</summary>
    public const string Followed = "followed";

    public const string Taken = "taken", Stolen = "stolen", PutIn = "put in", PutDown = "put down", Given = "given";

    /// <summary>It is somewhere else, and nobody has said how.</summary>
    public const string Went = "went";

    /// <summary>It is something else from here on, and followed as that.</summary>
    public const string MadeInto = "made into something else";

    /// <summary>It is broken, and still there.</summary>
    public const string WornOut = "worn out";

    /// <summary>What it is in couldn't be loaded. It is an end only when nothing is kept of that either.</summary>
    public const string NotLoaded = "couldn't be loaded";

    // Ends.

    public const string UsedUp = "used up", Burnt = "burnt", ThrownOut = "thrown out";

    /// <summary>What it was in is broken to pieces, and it with that.</summary>
    public const string BrokenToPieces = "broken to pieces";

    /// <summary>What it was in was taken away, or whoever had it on them.</summary>
    public const string ClearedAway = "cleared away";

    /// <summary>The place it lay in has begun anew.</summary>
    public const string GoneWithItsPlace = "gone with its place";

    /// <summary>Whoever had it was taken out of the world, or was made and never came.</summary>
    public const string Removed = "taken out of the world", NeverCame = "never came";

    /// <summary>It should be there and isn't. That is a fault of the program.</summary>
    public const string Lost = "lost, and nothing said how";
}
