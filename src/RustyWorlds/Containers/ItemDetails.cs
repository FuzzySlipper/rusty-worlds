using System.Diagnostics.CodeAnalysis;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;

namespace RustyWorlds.Containers;

/// <summary>One stack in one container.</summary>
public readonly record struct StackPlace(EntityId Owner, InventoryStackId Stack);

/// <summary>
/// What a game knows about a stack beyond its kind and quantity, such as its condition, so that it travels with the
/// items. Unique items need none of this: they stay the same entity wherever they go.
/// </summary>
public interface IItemDetails
{
    /// <summary>Whether two stacks of one kind may become one. Nothing has changed yet when this is asked.</summary>
    bool CanJoin(StackPlace moving, StackPlace onto);

    /// <summary>
    /// Follows an edit whose items are about to change place. Everything has been checked, and the items change right
    /// after this returns. If it throws they don't, so it throws before changing anything. It doesn't touch the store.
    /// </summary>
    /// <param name="made">Each new stack, with the stack its details come from as that stack was before the edit.</param>
    /// <param name="gone">Stacks that are used up. One of them may also be where the details of a new stack come from.</param>
    void Carry(IReadOnlyList<(StackPlace From, StackPlace To)> made, IReadOnlyCollection<StackPlace> gone);
}

/// <summary>
/// Details of one type, kept for the stacks that have any. Stacks join when their details are equal, or neither has any.
/// </summary>
/// <remarks>
/// A <see cref="ContainerEdit"/> keeps this in step with what it moves and uses up. When a game changes stacks through the
/// Engine directly, it sets or forgets their details itself.
/// </remarks>
public class ItemDetails<T> : IItemDetails where T : notnull
{
    private readonly Dictionary<StackPlace, T> details = [];

    public bool TryGet(StackPlace stack, [MaybeNullWhen(false)] out T value) => details.TryGetValue(stack, out value);

    public void Set(StackPlace stack, T value) => details[stack] = value;

    public void Forget(StackPlace stack) => details.Remove(stack);

    public virtual bool CanJoin(StackPlace moving, StackPlace onto) =>
        details.TryGetValue(moving, out T? left)
            ? details.TryGetValue(onto, out T? right) && EqualityComparer<T>.Default.Equals(left, right)
            : !details.ContainsKey(onto);

    public void Carry(IReadOnlyList<(StackPlace From, StackPlace To)> made, IReadOnlyCollection<StackPlace> gone)
    {
        // Read them all first: two containers can swap stacks of the same id.
        (StackPlace Place, bool Known, T? Value)[] arriving =
            [.. made.Select(stack => (stack.To, details.TryGetValue(stack.From, out T? value), value))];
        foreach (StackPlace stack in gone) details.Remove(stack);
        foreach ((StackPlace place, bool known, T? value) in arriving)
        {
            if (known) details[place] = value!;
            else details.Remove(place);
        }
    }
}
