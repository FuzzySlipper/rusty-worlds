using Rusty.Engine.Entities;

namespace RustyWorlds.Containers;

/// <summary>
/// What is known of single items besides their kind, such as how worn a sword is, or that a lantern burns. A single item stays the
/// same wherever it goes, so nothing has to be carried along. This only hears where it went.
/// </summary>
public interface IFollowsItems
{
    /// <summary>Changes when what is known of any item does, so that a price or a line in a pack is worked out anew.</summary>
    ulong Revision { get; }

    /// <summary>
    /// An item has left a container for another, or for nowhere when it is used up or what held it isn't here any more. It is told
    /// after that has happened, and can't refuse.
    /// </summary>
    void Left(EntityId item, Container from, Container? to);
}
