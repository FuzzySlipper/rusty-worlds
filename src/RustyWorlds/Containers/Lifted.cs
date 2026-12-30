using Rusty.Engine.Mechanics;

namespace RustyWorlds.Containers;

/// <summary>What was taken out of a container in an edit and isn't anywhere yet: so many of a stack, or a single item.</summary>
/// <param name="Stack">The stack as it was, for so many of one.</param>
/// <param name="One">The single item, or null for so many of a stack.</param>
/// <param name="Quantity">How many.</param>
/// <param name="Details">Where its details come from.</param>
/// <param name="Name">What it is followed as, or null (<see cref="Histories"/>).</param>
/// <param name="Mark">How it was marked.</param>
internal readonly record struct Lifted(InventoryStack Stack, ItemState? One, ulong Quantity, DetailsSource Details, Mark Mark, string? Name = null);

/// <summary>What a container can be asked during an edit.</summary>
internal enum Question { Takes, StackLimit, Limit, LetsGoStack, LetsGoOne }

/// <summary>
/// One question that a container has answered. A game may answer differently a moment later though nothing has moved: what somebody
/// carries depends on their strength, and what they part with on a quest.
/// </summary>
internal readonly record struct Answered(Container Of)
{
    internal Question Asked { get; init; }
    internal ItemDefinition? Item { get; init; }
    internal CapacityMetricId? Measure { get; init; }
    internal InventoryStack Stack { get; init; }
    internal UniqueInventoryItem One { get; init; }
    internal ulong? Answer { get; init; }

    /// <summary>Whether the answer would be the same now.</summary>
    internal bool Holds
    {
        get
        {
            ulong? now = Asked switch
            {
                Question.Takes => Of.Takes(Item!) ? 1ul : 0,
                Question.StackLimit => Of.StackLimit(Item!),
                Question.Limit => Of.Limit(Measure!),
                Question.LetsGoStack => Of.LetsGo(Stack) ? 1ul : 0,
                _ => Of.LetsGo(One) ? 1ul : 0,
            };
            return now == Answer;
        }
    }
}
