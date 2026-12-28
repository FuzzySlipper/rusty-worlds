using System.Diagnostics.CodeAnalysis;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;

namespace RustyWorlds.Containers;

/// <summary>One stack in one container.</summary>
public readonly record struct StackPlace(EntityId Owner, InventoryStackId Stack);

/// <summary>
/// Where the details of a stack come from during an edit. New items that nothing was given with have neither.
/// </summary>
/// <param name="Stack">The stack they belong to, as it was before the edit, or null for new items.</param>
/// <param name="Given">What the game gave with new items in <see cref="ContainerEdit.Add"/>.</param>
public readonly record struct DetailsSource(StackPlace? Stack, object? Given)
{
    public static implicit operator DetailsSource(StackPlace stack) => new(stack, null);
}

/// <summary>
/// What a game knows about a stack beyond its kind and quantity, such as its condition, so that it travels with the
/// items. Unique items need none of this: they stay the same entity wherever they go.
/// </summary>
public interface IItemDetails
{
    /// <summary>Whether two stacks of one kind may become one. Nothing has changed yet when this is asked.</summary>
    bool CanJoin(DetailsSource moving, DetailsSource onto);

    /// <summary>
    /// Whether two stacks of one kind are shown on one line of somebody's pack, though they may not be able to join. Left out, only
    /// those are that could be one stack.
    /// </summary>
    bool IsOneLine(StackPlace one, StackPlace other) => CanJoin(one, other);

    /// <summary>Goes up when what lies on one line may have changed though nothing has moved, as when a day has passed.</summary>
    long Turns => 0;

    /// <summary>
    /// Follows an edit whose items are about to change place. Everything has been checked, and the items change right
    /// after this returns. If it throws they don't, so it throws before changing anything. It doesn't touch the store.
    /// </summary>
    /// <param name="made">Each new stack, with where its details come from.</param>
    /// <param name="gone">Stacks that are used up. One of them may also be where the details of a new stack come from.</param>
    void Carry(IReadOnlyList<(DetailsSource From, StackPlace To)> made, IReadOnlyCollection<StackPlace> gone);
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

    /// <summary>The details from one source during an edit, for a game that decides for itself which stacks join.</summary>
    /// <exception cref="InvalidCastException">What was given with new items isn't a <typeparamref name="T"/>.</exception>
    protected bool TryGetFrom(DetailsSource source, [MaybeNullWhen(false)] out T value)
    {
        if (source.Stack is StackPlace stack) return details.TryGetValue(stack, out value);
        value = source.Given is null ? default : (T)source.Given;
        return source.Given is not null;
    }

    public virtual bool CanJoin(DetailsSource moving, DetailsSource onto) =>
        TryGetFrom(moving, out T? left)
            ? TryGetFrom(onto, out T? right) && EqualityComparer<T>.Default.Equals(left, right)
            : !TryGetFrom(onto, out _);

    public virtual bool IsOneLine(StackPlace one, StackPlace other) => CanJoin(one, other);

    public virtual long Turns => 0;

    public void Carry(IReadOnlyList<(DetailsSource From, StackPlace To)> made, IReadOnlyCollection<StackPlace> gone)
    {
        // Read them all first: two containers can swap stacks of the same id.
        (StackPlace Place, bool Known, T? Value)[] arriving =
            [.. made.Select(stack => (stack.To, TryGetFrom(stack.From, out T? value), value))];
        foreach (StackPlace stack in gone) details.Remove(stack);
        foreach ((StackPlace place, bool known, T? value) in arriving)
        {
            if (known) details[place] = value!;
            else details.Remove(place);
        }
    }
}
