namespace RustyWorlds.Actors;

/// <summary>
/// Someone's number: theirs for life, in every place and every save, and never anyone else's. Whatever refers to an actor
/// keeps this and looks them up, so nothing breaks when their parts are replaced.
/// </summary>
public readonly record struct ActorId(ulong Value) : IComparable<ActorId>
{
    /// <summary>Nobody has this number. It is for harm that is nobody's, where a number has to stand.</summary>
    public static ActorId Nobody => default;

    public int CompareTo(ActorId other) => Value.CompareTo(other.Value);
    public override string ToString() => $"actor {Value}";
}

public enum OriginKind
{
    /// <summary>The world's seed puts them in a place, so they can always be worked out again.</summary>
    Seeded,

    /// <summary>Someone in particular, whom the game knows by name.</summary>
    Named,

    /// <summary>Made on the spot. Only the ledger remembers them.</summary>
    Made,

    /// <summary>One of a herd, by the number it was born with (<see cref="Herd"/>).</summary>
    Born,
}

/// <summary>How someone came to be: all a game needs to work them out as they were before anything changed.</summary>
/// <param name="Kind">Which way it was.</param>
/// <param name="Name">The slot the seed fills, the name, what was made, or the herd. It is the game's own word.</param>
/// <param name="Place">The place whose seed they belong to, or where they were made.</param>
/// <param name="Seed">For someone made on the spot, what their looks and numbers were drawn from. For one of a herd, its number in the herd, which no other ever gets.</param>
public sealed record ActorOrigin(OriginKind Kind, string Name, string? Place = null, ulong Seed = 0)
{
    public string Name { get; } = string.IsNullOrWhiteSpace(Name) ? throw new ArgumentException("An origin needs a name.", nameof(Name)) : Name;
    public string? Place { get; } = Kind == OriginKind.Seeded && string.IsNullOrWhiteSpace(Place)
        ? throw new ArgumentException("Someone the seed puts in a place needs that place.", nameof(Place)) : Place;

    public static ActorOrigin Seeded(string place, string slot) => new(OriginKind.Seeded, slot, place);
    public static ActorOrigin Named(string name) => new(OriginKind.Named, name);
    public static ActorOrigin Made(string what, string? place = null, ulong seed = 0) => new(OriginKind.Made, what, place, seed);
    public static ActorOrigin Born(string herd, ulong number) => new(OriginKind.Born, herd, Seed: number);

    /// <summary>Whether they are one of many, so that they are forgotten once they are gone.</summary>
    internal bool OneOfMany => Kind is OriginKind.Made or OriginKind.Born;

    /// <summary>
    /// The number of anyone not made on the spot, worked out from the origin alone. It lies above every number given to someone
    /// made on the spot, and fits a signed 64-bit whole number.
    /// </summary>
    internal ActorId Number()
    {
        ulong hash = 14695981039346656037;
        hash = Add(Add((hash ^ (ulong)Kind) * 1099511628211, Place ?? ""), Name);
        if (Kind == OriginKind.Born) hash = (hash ^ Seed) * 1099511628211;
        hash = (hash ^ hash >> 30) * 0xbf58476d1ce4e5b9;
        hash = (hash ^ hash >> 27) * 0x94d049bb133111eb;
        return new ActorId((hash ^ hash >> 31) >> 2 | 1UL << 62);

        static ulong Add(ulong hash, string text)
        {
            foreach (char letter in text) hash = (hash ^ letter) * 1099511628211;
            return (hash ^ 0xffff) * 1099511628211;
        }
    }
}
