using Rusty.Engine.Mechanics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>
/// The one key for everything: a tap does the first use of what the player points at, and holding it shows them all. The
/// same goes for a controller's button and a screen's.
/// <para>With a single use it happens as the key goes down, so that a drifting boat doesn't slip away. With several it
/// happens as the key comes up, because they may be about to hold it. What somebody would mind is never done by a tap: that
/// shows the list. They get what the words said when the key went down, or nothing.</para>
/// <para>In what they have open the key does what is chosen there as it goes down, and what somebody would mind only once it
/// has been held.</para>
/// </summary>
/// <param name="uses">Everything that can be used.</param>
/// <param name="pointing">What the player points at.</param>
/// <param name="who">The player.</param>
/// <param name="ask">The game's one way to ask for anything, which has the uses among its actions (<see cref="UseActions"/>).</param>
public sealed class UseKey(Uses uses, Pointing pointing, ActorId who, Func<Asked, Refusal?> ask)
{
    private readonly List<Use> shown = [];
    internal Pointing Pointing => pointing;
    private EntityId made;
    private Named? waiting;
    private bool down, minded;
    // What they are holding the key for in what they have open (a pack/chest or the use list).
    private (Lot? Lot, int? Onto, EquipmentSlotId? Worn, Asked Asked, Use Use)? holding;
    private (string Thing, EntityId Made, int Line, Verb Verb, string Words)? listHolding;
    private float held;

    /// <summary>How long the key is held until the list shows, in seconds on the player's own clock.</summary>
    public float HoldFor { get; init; } = .35f;

    /// <summary>What a tap in an open chest is answered with when somebody would mind it.</summary>
    public string HoldForIt { get; init; } = "Somebody would mind that. Hold the key if you mean it.";

    /// <summary>What the player has open, in a game where things hold things. As long as it is, the key does what is chosen there.</summary>
    public Search? Search { get; init; }

    /// <summary>Why a use of a thing would already be refused right now (such as a pause holding the world), so a tap reports that reason instead of asking to hold.</summary>
    public Func<string, string, Refusal?>? WouldRefuse { get; set; }

    /// <summary>The thing whose uses are shown now, by <see cref="Thing.Id"/>, or null when no list is.</summary>
    public string? Showing { get; private set; }

    /// <summary>What the list has, and which line of it the key would do.</summary>
    public IReadOnlyList<Use> Shown => shown;
    public int Chosen { get; private set; }

    /// <summary>
    /// Told at every update whether the key is down, also while the world stands still. Answers why nothing came of it, or
    /// null when there is nothing to say.
    /// </summary>
    /// <param name="isDown">Whether the key or the button is down now.</param>
    /// <param name="seconds">How long since the last update, on the player's own clock.</param>
    public Refusal? Update(bool isDown, float seconds)
    {
        bool pressed = isDown && !down, released = !isDown && down;
        down = isDown;
        // A choice is about this thing, on this visit: whoever walks away has closed it.
        if (Showing is string about && Lost(about) is string why)
        {
            Close();
            // The key went down for that list, and not for whatever they point at behind it.
            if (pressed) return new(RefusalKind.Changed, why);
        }
        if (Showing is null && Search is { IsOpen: true } open)
        {
            waiting = null;
            listHolding = null;
            return InOpen(open, pressed, released, seconds);
        }
        holding = null;
        if (Showing is string openThing)
        {
            waiting = null;
            return InList(openThing, pressed, released, seconds);
        }
        listHolding = null;
        if (pressed)
        {
            waiting = null;
            return Press();
        }
        if (waiting is not Named meant) return null;
        if (released)
        {
            waiting = null;
            // What somebody would mind isn't done by a tap. If it could be done, the tap shows the list, as "use" does.
            return minded ? uses.Changed(who, meant) ?? ask(new Asked("use") { Id = meant.Thing }) : Do(meant);
        }
        if ((held += seconds) < HoldFor) return null;
        waiting = null;
        return Show(meant.Thing);
    }

    /// <summary>
    /// Forgets that the key was down, because the keys belong to something else for a while, such as a line to type in. What
    /// they were about to do isn't done then. A list stays.
    /// </summary>
    public void LetGo() => (down, waiting, holding, listHolding) = (false, null, null, null);

    private Refusal? InList(string about, bool pressed, bool released, float seconds)
    {
        if (pressed)
        {
            listHolding = null;
            if (Chosen < 0 || Chosen >= shown.Count) return Choose(Chosen);
            Use line = shown[Chosen];
            if (!line.Minded || line.WhyNot is not null || WouldRefuse?.Invoke(about, line.Verb.Name) is not null) return Choose(Chosen);
            Named named = new(about, made, line.Verb, line.Words, line.Minded);
            if (uses.Changed(who, named) is Refusal changed)
            {
                if (changed.Kind == RefusalKind.Changed) Show(about);
                return changed;
            }
            (listHolding, held) = ((about, made, Chosen, line.Verb, line.Words), 0);
            return null;
        }
        if (listHolding is not { } heldLine) return null;
        if (released)
        {
            listHolding = null;
            return new Refusal(RefusalKind.AgainstTheRules, HoldForIt);
        }
        // Selection moved or the item/list changed while holding: cancel so a hold only applies to the exact choice it began on.
        if (about != heldLine.Thing || made != heldLine.Made || Chosen != heldLine.Line || heldLine.Line >= shown.Count
            || shown[heldLine.Line].Verb != heldLine.Verb || shown[heldLine.Line].Words != heldLine.Words || !shown[heldLine.Line].Minded)
        {
            listHolding = null;
            return null;
        }
        if ((held += seconds) >= HoldFor)
        {
            listHolding = null;
            return Choose(heldLine.Line);
        }
        return null;
    }

    private Refusal? InOpen(Search open, bool pressed, bool released, float seconds)
    {
        if (pressed)
        {
            holding = null;
            if (open.Meant is not { Use: { Minded: true, WhyNot: null } } meant) return open.Do();
            (holding, held) = (meant, 0);
            return null;
        }
        if (holding is not { } about) return null;
        if (released)
        {
            holding = null;
            return new(RefusalKind.AgainstTheRules, HoldForIt);
        }
        // They have gone on to something else with the key down, or it isn't as it was.
        if (open.Meant is not { } now || now.Asked != about.Asked || now.Onto != about.Onto || now.Worn != about.Worn || now.Use.Words != about.Use.Words || (now.Lot, about.Lot) is (Lot one, Lot other) && !one.Is(other)) holding = null;
        else if ((held += seconds) >= HoldFor)
        {
            holding = null;
            return open.Do();
        }
        return null;
    }

    private Refusal? Press()
    {
        if (pointing.At is not Usable at) return new(RefusalKind.NothingByThatName, "There is nothing here to use.");
        if (pointing.Offered.Count == 0) return uses.Nothing(who, at);
        Named first = pointing.Named(0);
        minded = pointing.Offered[0].Minded;
        if (pointing.Offered.Count == 1 && !minded && Search?.HasTakeOptions(at.Id) != true) return Do(first);
        (waiting, held) = (first, 0);
        return null;
    }

    /// <summary>Shows everything that can be done with a thing, as holding the key does. Why not, when there is nothing.</summary>
    public Refusal? Show(string thing)
    {
        Close();
        if (!uses.TryGet(thing, out Usable usable)) return new(RefusalKind.Changed, "It isn't there any more.");
        if (!uses.IsUp(who)) return new(RefusalKind.AgainstTheRules, "You can't while you are down.");
        uses.Of(who, usable, shown);
        if (shown.Count == 0) return uses.Nothing(who, usable);
        (Showing, made) = (thing, usable.Actor.Entity);
        return null;
    }

    /// <summary>Re-reads what can currently be done with <see cref="Showing"/> (closing if it is gone or offers nothing).</summary>
    internal void Refresh()
    {
        if (Showing is not string thing) return;
        if (!uses.TryGet(thing, out Usable usable) || usable.Actor.Entity != made || !uses.IsUp(who))
        {
            Close();
            return;
        }
        uses.Of(who, usable, shown);
        if (shown.Count == 0) Close();
        else if (Chosen >= shown.Count) Chosen = 0;
    }

    /// <summary>Goes up or down the list, and round at its ends.</summary>
    public void Move(int by)
    {
        if (shown.Count == 0) return;
        int next = ((Chosen + by) % shown.Count + shown.Count) % shown.Count;
        if (next != Chosen) listHolding = null;
        Chosen = next;
    }

    /// <summary>
    /// Does one line of the list and closes it. When that can't be done the list stays, so that they can choose another, and
    /// when the thing has changed it shows how it is now.
    /// </summary>
    public Refusal? Choose(int line)
    {
        if (Showing is not string thing || line < 0 || line >= shown.Count) return new(RefusalKind.NoSuchCommand, "There is no such line.");
        Chosen = line;
        if (Do(new Named(thing, made, shown[line].Verb, shown[line].Words, shown[line].Minded)) is not Refusal refusal)
        {
            Close();
            return null;
        }
        if (refusal.Kind == RefusalKind.Changed) Show(thing);
        return refusal;
    }

    public void Close()
    {
        shown.Clear();
        (Showing, Chosen, listHolding) = (null, 0, null);
    }

    private Refusal? Do(in Named named) => uses.Changed(who, named) ?? ask(new Asked(named.Verb.Name) { Id = named.Thing });

    /// <summary>Why the list can't go on being about a thing, or null when it can.</summary>
    private string? Lost(string thing) =>
        !uses.TryGet(thing, out Usable usable) || usable.Actor.Entity != made ? "It isn't there any more." : uses.Off(who, usable) <= pointing.Tuning.Far ? null : "You are too far away from it now.";
}
