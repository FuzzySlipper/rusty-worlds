using Rusty.Engine;

namespace RustyWorlds.Presentation;

/// <summary>
/// The part of a page's facts that stays the same while the player goes from place to place, such as names and pictures. It has a number, is
/// sent until the page says that it has that number, and then only the number is sent. A page that lacks it asks for it, with
/// <c>keepPart</c> of <c>ui/worlds-kept.ts</c>. <see cref="PackPage"/> and <see cref="HotbarPage"/> do that by themselves, and this is for
/// a page that a game makes itself.
/// <para>Whoever writes it clears <see cref="Now"/>, writes the part into that, and then asks <see cref="IsToBeSent"/>. The number goes out
/// every time. The page's "have" and "want" come as an input that the game declares, and go to <see cref="Has"/>.</para>
/// </summary>
public sealed class KeptPart
{
    // As it was written the last time.
    private StructuredValueNode[] nodes = [];
    private uint[] edges = [];
    private byte[] utf8 = [];
    private (int Nodes, int Edges, int Utf8) length;
    // What the page has.
    private int? has;

    /// <summary>The part by itself, as it is now.</summary>
    public UiValueBuilder Now { get; } = new();

    /// <summary>Which edition of it this is, counted from 1. Before the first it is 0.</summary>
    public int Revision { get; private set; }

    /// <summary>Whether it has to be written into the projection too. It has a new number when it isn't what it was.</summary>
    public bool IsToBeSent()
    {
        if (Revision == 0 || !Now.Nodes.SequenceEqual(nodes.AsSpan(0, length.Nodes)) || !Now.Edges.SequenceEqual(edges.AsSpan(0, length.Edges)) || !Now.Utf8.SequenceEqual(utf8.AsSpan(0, length.Utf8)))
        {
            length = (Keep(Now.Nodes, ref nodes), Keep(Now.Edges, ref edges), Keep(Now.Utf8, ref utf8));
            Revision++;
        }
        return has != Revision;
    }

    /// <summary>The page says that it has a number, or with null that it has none.</summary>
    public void Has(int? revision) => has = revision;

    private static int Keep<T>(ReadOnlySpan<T> from, ref T[] to)
    {
        if (from.Length > to.Length) to = new T[Math.Max(from.Length, to.Length * 2)];
        from.CopyTo(to);
        return from.Length;
    }
}
