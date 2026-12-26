namespace RustyWorlds.Noticing;

/// <summary>Something that makes a thing easier or harder to notice, and by how much: "running" 3, "night" .1.</summary>
public readonly record struct Influence(string Name, float Factor)
{
    public override string ToString() => $"{Name} × {Factor.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}";
}

/// <summary>
/// Everything that counts at one look or for one sound. They are multiplied, so their order doesn't matter and none has to know of
/// another. It is filled anew each time and makes nothing new.
/// </summary>
public sealed class Influences
{
    private readonly List<Influence> each = [];

    /// <summary>What they come to together. 0 is nothing at all.</summary>
    public float All { get; private set; } = 1;

    /// <summary>Those that change something.</summary>
    public IReadOnlyList<Influence> Each => each;

    /// <param name="name">The same words each time, because it is asked at every look.</param>
    /// <param name="factor">1 changes nothing, and isn't kept.</param>
    public void Add(string name, float factor)
    {
        if (!(factor >= 0)) throw new ArgumentOutOfRangeException(nameof(factor), factor, $"'{name}' has to be 0 or more.");
        if (factor == 1) return;
        All = All == 0 || factor == 0 ? 0 : All * factor;
        each.Add(new(name, factor));
    }

    internal void Clear()
    {
        each.Clear();
        All = 1;
    }
}

/// <summary>Why somebody noticed something, or would or wouldn't.</summary>
/// <param name="How">Which way it reached them.</param>
/// <param name="Metres">How far off it was.</param>
/// <param name="Comes">How much of it came in: for a look in each second, and for a sound at once. 1 is about enough.</param>
/// <param name="Enough">How much would have been enough for them.</param>
/// <param name="Each">What counted.</param>
public sealed record Reason(How How, float Metres, float Comes, float Enough, IReadOnlyList<Influence> Each)
{
    public override string ToString() => $"{Metres.ToString("0", System.Globalization.CultureInfo.InvariantCulture)} m{string.Concat(Each.Select(one => $", {one}"))}";
}
