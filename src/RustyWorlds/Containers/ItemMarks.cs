using System.Runtime.InteropServices;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;

namespace RustyWorlds.Containers;

/// <summary>
/// Whom something belongs to: somebody, or a household, a shop or a town, which the game names. Or nobody, as nearly
/// everything in the wilds.
/// </summary>
public readonly record struct Owner
{
    private Owner(ActorId? person, string? group) => (Person, Group) = (person, group);

    /// <summary>Who it is, for somebody.</summary>
    public ActorId? Person { get; }

    /// <summary>Which one it is, for a household, a shop or a town, in the game's own word.</summary>
    public string? Group { get; }

    public static Owner Nobody => default;
    public static Owner Of(ActorId who) => new(who, null);

    public static Owner Of(string group)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(group);
        return new(null, group);
    }

    public bool IsNobody => Person is null && Group is null;
    public override string ToString() => Person?.ToString() ?? Group ?? "nobody";
}

/// <summary>With what leave somebody has a thing that isn't theirs, or does something with it.</summary>
public enum Leave
{
    /// <summary>With none. Somebody minds, and what is taken like that is stolen.</summary>
    No,

    /// <summary>They found it, or had it in good faith from somebody whose it wasn't. It isn't stolen by them, and still not theirs.</summary>
    Found,

    /// <summary>It is lent to them, or they may use it: a hammer, or a chest that anyone may look into.</summary>
    Lent,

    /// <summary>They keep it for its owner: for a quest, or as somebody of the house or the shop whose it is.</summary>
    InTrust,

    /// <summary>It is free to them, as water from the town's well is. What they take is theirs from then on.</summary>
    Free,
}

/// <summary>
/// What is known of a stack or a single item that isn't simply whoever's the pack, the chest or the house is that it is in.
/// Whatever has no mark is, so only the exceptions take any room.
/// </summary>
/// <param name="Of">Whose it is, wherever it goes.</param>
/// <param name="With">With what leave whoever took it from there has it, or had it when they put it here. Null when nobody took it: its owner left it here.</param>
/// <param name="By">Who had it with that leave and put it here. Whoever else finds it here doesn't have that leave. Null in somebody's own pack, where it is whoever's the pack is.</param>
public readonly record struct Mark(Owner Of, Leave? With = null, ActorId? By = null)
{
    /// <summary>No mark: it is whoever's the place is that it is in.</summary>
    public static Mark None => default;

    public bool IsStolen => With == Leave.No;
}

/// <summary>
/// The marks of everything in one store that has any. They go where the items go (<see cref="ContainerEdit"/>), and stacks with
/// different marks never become one. When a game changes items through the Engine directly, it sets or forgets their marks itself.
/// </summary>
public sealed class ItemMarks
{
    private readonly Dictionary<StackPlace, Mark> stacks = [];
    private readonly Dictionary<EntityId, Mark> items = [];

    /// <summary>Changes with every mark.</summary>
    internal ulong Revision { get; private set; }

    public Mark Of(StackPlace stack) => stacks.GetValueOrDefault(stack);

    /// <summary>The same for a unique item.</summary>
    public Mark Of(EntityId item) => items.GetValueOrDefault(item);

    /// <summary>Marks a stack, or takes its mark away with <see cref="Mark.None"/>.</summary>
    public void Set(StackPlace stack, Mark mark) => Set(stacks, stack, mark);

    /// <inheritdoc cref="Set(StackPlace, Mark)"/>
    public void Set(EntityId item, Mark mark) => Set(items, item, mark);

    private void Set<T>(Dictionary<T, Mark> marks, T of, Mark mark) where T : notnull
    {
        // What belongs to nobody is whoever's the place is, whatever else is said of it.
        if (mark.Of.IsNobody ? marks.Remove(of) : Differs(ref CollectionsMarshal.GetValueRefOrAddDefault(marks, of, out _), mark)) Revision++;

        static bool Differs(ref Mark was, in Mark now)
        {
            if (was == now) return false;
            was = now;
            return true;
        }
    }
}
