using Rusty.Engine;

namespace RustyWorlds.Presentation;

/// <summary>
/// The part of a page's facts that stays the same while the player goes from place to place. It has a number, is sent until the page says that
/// it has that number, and then only the number is sent. A page that lacks it asks for it.
/// <para>Whoever writes it clears <see cref="Now"/>, writes the part into that, and then asks <see cref="IsToBeSent"/>.</para>
/// </summary>
internal sealed class KeptPart
{
    // As it was written the last time.
    private StructuredValueNode[] nodes = [];
    private uint[] edges = [];
    private byte[] utf8 = [];
    private (int Nodes, int Edges, int Utf8) length;
    // What the page has.
    private int? has;

    /// <summary>The part by itself, as it is now.</summary>
    internal UiValueBuilder Now { get; } = new();

    internal int Revision { get; private set; }

    /// <summary>Whether it has to be written into the projection too. It has a new number when it isn't what it was.</summary>
    internal bool IsToBeSent()
    {
        if (Revision == 0 || !Now.Nodes.SequenceEqual(nodes.AsSpan(0, length.Nodes)) || !Now.Edges.SequenceEqual(edges.AsSpan(0, length.Edges)) || !Now.Utf8.SequenceEqual(utf8.AsSpan(0, length.Utf8)))
        {
            length = (Keep(Now.Nodes, ref nodes), Keep(Now.Edges, ref edges), Keep(Now.Utf8, ref utf8));
            Revision++;
        }
        return has != Revision;
    }

    /// <summary>The page says that it has a number, or with null that it has none.</summary>
    internal void Has(int? revision) => has = revision;

    private static int Keep<T>(ReadOnlySpan<T> from, ref T[] to)
    {
        if (from.Length > to.Length) to = new T[Math.Max(from.Length, to.Length * 2)];
        from.CopyTo(to);
        return from.Length;
    }
}
