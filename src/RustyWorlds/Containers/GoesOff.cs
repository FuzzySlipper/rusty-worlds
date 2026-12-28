using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;

namespace RustyWorlds.Containers;

/// <summary>
/// Up to which day each stack of food is good. It is kept with the stack, wherever that goes and wherever it lies, so nothing has to
/// happen when the day has passed: from then on it has gone off. What that means is the game's to say.
/// <para>It is a whole day. By the hour, no two pieces of meat would ever lie together. Those of different days are stacks of their own,
/// and still one line in somebody's pack as long as both are good, or neither is.</para>
/// </summary>
/// <remarks>A game that knows more of its stacks keeps the day in a record of its own (<see cref="ItemDetails{T}"/>), and says there what lies on one line.</remarks>
/// <param name="today">Which day it is, by the game's own clock.</param>
/// <param name="keeps">For how many days a kind is good after the one on which it is new, or null for what never goes off.</param>
public class GoesOff(Func<long> today, Func<ItemDefinitionId, int?> keeps) : ItemDetails<long>
{
    /// <summary>What to give new ones along, so that they are fresh today (<see cref="Handling.Goes.Given"/>, <see cref="ContainerEdit.Add"/>). Null for what never goes off.</summary>
    public object? Fresh(ItemDefinitionId item) => keeps(item) is int days ? today() + days : null;

    /// <summary>The last day on which a stack is good, or null for one that never goes off.</summary>
    public long? GoodUntil(StackPlace stack) => TryGet(stack, out long last) ? last : null;

    /// <summary>Whether a stack has gone off.</summary>
    public bool IsOff(StackPlace stack) => TryGet(stack, out long last) && last < today();

    /// <summary>The stacks of a container with the oldest first, and what never goes off last, for a game's own <see cref="Container.EmptyOrder"/>. Otherwise they stay in their order.</summary>
    public IEnumerable<InventoryStack> OldestFirst(EntityId owner, IEnumerable<InventoryStack> stacks) =>
        stacks.OrderBy(stack => GoodUntil(new(owner, stack.Id)) ?? long.MaxValue);

    /// <summary>Nothing says when something goes off but the day, and from then on it lies on another line.</summary>
    public override long Turns => today();

    public override bool IsOneLine(StackPlace one, StackPlace other) => (GoodUntil(one) is null) == (GoodUntil(other) is null) && IsOff(one) == IsOff(other);
}
