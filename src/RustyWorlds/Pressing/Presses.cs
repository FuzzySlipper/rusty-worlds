using Rusty.Engine.Input;
using RustyWorlds.Playing;

namespace RustyWorlds.Pressing;

/// <summary>
/// What lies between a finger and the list of actions. It hears every press in the order in which they came, asks for what each
/// stands for, and keeps one that came a moment too early until it can be done.
/// <para>Only the last early press is kept, and only when the reason is that they can't act yet. For how long is the game's to
/// say (<see cref="KeepsFor"/>), in seconds of play, so while the world stands still it doesn't run out.</para>
/// <para>Whoever loses the keys (<see cref="Lose"/>) loses everything that was held and kept. A blow they were drawing back for
/// isn't struck then.</para>
/// </summary>
/// <param name="ask">The game's one way to ask for anything.</param>
/// <param name="wouldRefuse">Why something wouldn't be done now, or null, without asking for it: <see cref="Actions.WouldRefuse"/>.</param>
/// <example><code>
/// Presses presses = new(game.Ask, actions.WouldRefuse) { KeepsFor = (asked, why) => why.Kind == RefusalKind.NotReady ? .3 : 0 };
/// play.Takes(Presses.DrawingBack, () => presses.Drawing is not null, canAct: true);
///
/// // Every update, whether or not the world goes on: what went down and came up, in its order.
/// foreach (ActionEvent one in controls.Happened)
///     if (keys.TryGetValue(one.Action, out PlayerKey? key)) presses.Take(key, one.Edge);
/// // After every step, and with 0 in an update that had none.
/// presses.Stepped(seconds);
/// </code></example>
public sealed class Presses(Func<Asked, Refusal?> ask, Func<Asked, Refusal?> wouldRefuse)
{
    /// <summary>For <see cref="KeepsFor"/>: as long as the reason is one for which it is kept.</summary>
    public const double UntilReady = double.PositiveInfinity;

    /// <summary>What drawing back is called in the game's <see cref="Time.PlayTime"/>. Holding takes time, so a waiting world goes on meanwhile.</summary>
    public const string DrawingBack = "drawing back";

    private enum Stands { Drawing, Wanted, Begun, Ending }

    /// <summary>A key that is down, or one whose end is still to come.</summary>
    /// <param name="Key">The key.</param>
    /// <param name="Stands">How far it has come.</param>
    /// <param name="Since">How long it has been so, in seconds of play.</param>
    /// <param name="Number">Which press it was, for which of two came later.</param>
    private record struct Finger(PlayerKey Key, Stands Stands, double Since, long Number);

    /// <summary>A press that came too early.</summary>
    /// <param name="Asks">What it asks for.</param>
    /// <param name="Let">The key that was let go before this could begin, so that it is let go as soon as it has.</param>
    /// <param name="Otherwise">What is asked for when it comes to nothing, such as lowering a bow.</param>
    /// <param name="Since">How long it has been kept, in seconds of play.</param>
    /// <param name="Number">Which press it was.</param>
    /// <param name="Why">Why it couldn't be done when it was asked for last.</param>
    private record struct Early(Asked Asks, PlayerKey? Let, Asked? Otherwise, double Since, long Number, Refusal Why);

    private readonly List<Finger> down = [];
    private Early? kept;
    private string? owner;
    private long number;

    /// <summary>
    /// How long a press is kept that is refused like this, in seconds of play: 0 is not at all. Without it whatever they aren't
    /// ready for is kept until they are. A game that keeps a climb until they are at the wall has a time for that reason as well.
    /// </summary>
    public Func<Asked, Refusal, double> KeepsFor { get; init; } = static (_, why) => why.Kind == RefusalKind.NotReady ? UntilReady : 0;

    /// <summary>
    /// Told of a press that comes to nothing after all, and why: it was kept and its time is over, they pressed something else
    /// since, or they lost the keys. What is refused at once and not kept, the game knows already, since it was asked.
    /// </summary>
    public Action<Asked, Refusal>? Told { get; init; }

    /// <summary>What came to nothing last, at once or later, and why.</summary>
    public (Asked Asked, Refusal Why)? Last { get; private set; }

    /// <summary>The press that came too early and is still kept, or null.</summary>
    public Asked? Kept => kept?.Asks;

    /// <summary>The key they are drawing back with, and for how long, in seconds of play. The last, when there are several.</summary>
    public (PlayerKey Key, double Seconds)? Drawing
    {
        get
        {
            for (int i = down.Count - 1; i >= 0; i--) if (down[i].Stands == Stands.Drawing) return (down[i].Key, down[i].Since);
            return null;
        }
    }

    /// <summary>A press of something that is no key and can't be held, such as a place on the hotbar.</summary>
    public void Press(Asked asked)
    {
        number++;
        if (owner is string to) Nothing(asked, Belongs(to));
        else Do(asked, null);
    }

    /// <summary>
    /// A key went down that means nothing to whatever has the keys now. The Engine says nothing of those, since it knows only what
    /// each key means here, and so the game does. They are told whose the keys are. Null while the game has them itself.
    /// </summary>
    public Refusal? Unheard() => owner is string to ? Belongs(to) : null;

    /// <summary>What the Engine says became of the action that a key stands for, in the order in which it says so.</summary>
    public void Take(PlayerKey key, ActionEdge edge)
    {
        if (edge == ActionEdge.Pressed) Down(key);
        else if (edge == ActionEdge.Released) Up(key);
        else Drop(key);
    }

    /// <summary>A key went down.</summary>
    public void Down(PlayerKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        number++;
        if (owner is string to)
        {
            Nothing(key.Goes.Count > 0 ? key.Goes[0] : key.Comes!.Value, Belongs(to));
            return;
        }
        int at = Find(key);
        if (at >= 0)
        {
            if (down[at].Stands != Stands.Ending) return;
            // What it began has yet to end, for they let go of it. While the world is held that stays so, and nothing new begins.
            if (wouldRefuse(First(key.Goes)) is Refusal held && IsHeld(held))
            {
                Nothing(First(key.Goes), held);
                return;
            }
            // A guard that hasn't come down yet needn't. A bow comes down first, and is drawn anew.
            if (key.Lasts)
            {
                down[at] = down[at] with { Stands = Stands.Begun };
                return;
            }
            down.RemoveAt(at);
            End(key, key.Lost!.Value);
        }
        if (key.Goes.Count == 0)
        {
            down.Add(new(key, Stands.Drawing, 0, number));
            return;
        }
        Asked asked = First(key.Goes);
        if (key.Comes is null)
        {
            Do(asked, null);
            return;
        }
        // Nobody has to press it again only because it came too early. As long as it is down they want it.
        if (ask(asked) is not Refusal no) down.Add(new(key, Stands.Begun, 0, number));
        else if (KeepsFor(asked, no) > 0)
        {
            Replace(asked);
            down.Add(new(key, Stands.Wanted, 0, number));
        }
        else Last = (asked, no);
    }

    /// <summary>A key came up. Nothing comes of it when what it was pressed for belonged to somebody else, or is lost.</summary>
    public void Up(PlayerKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        int at = Find(key);
        if (at < 0 || down[at].Stands == Stands.Ending) return;
        Finger one = down[at];
        down.RemoveAt(at);
        if (one.Stands == Stands.Drawing) Do(key.Long is { } hard && one.Since >= hard.After * .9999 ? hard.Asks : key.Comes!.Value, null);
        else if (one.Stands == Stands.Begun) LetGo(key);
        // A tap that came too early is done whole: it begins as soon as it can, and ends.
        else if (kept is { } later && later.Number > one.Number) Nothing(key.Goes[0], later.Why);
        else if (wouldRefuse(key.Goes[0]) is Refusal no) kept = new(key.Goes[0], key, null, one.Since, one.Number, no);
        else if (ask(key.Goes[0]) is null) LetGo(key);
    }

    /// <summary>
    /// The key was taken from them while they held it, though they never let go: it was given to something else, or what they do now
    /// has other keys. What it began ends, and what they were drawing back for comes to nothing.
    /// </summary>
    public void Drop(PlayerKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        int at = Find(key);
        if (at < 0 || down[at].Stands == Stands.Ending) return;
        Finger one = down[at];
        down.RemoveAt(at);
        IsLost(one, new(RefusalKind.Changed, "That came to nothing, because the key was taken from you."));
    }

    /// <summary>
    /// Told after every step of the world, and with 0 in an update that had none, because what kept them may have ended without
    /// any time passing, such as ground that was loading. With nothing pressed it does nothing.
    /// </summary>
    public void Stepped(double seconds)
    {
        if (kept is { } early)
        {
            kept = null;
            early.Since += seconds;
            if (Again(early.Asks) is not Refusal no)
            {
                if (early.Let is PlayerKey let) LetGo(let);
            }
            // It was pressed before the world was held, and waits with it.
            else if (IsHeld(no)) kept = early;
            else if (KeepsFor(early.Asks, no) - early.Since > seconds * .001) kept = early with { Why = no };
            else Nothing(early.Asks, no, early.Otherwise);
        }
        for (int i = 0; i < down.Count; i++)
        {
            Finger one = down[i];
            switch (one.Stands)
            {
                case Stands.Drawing:
                    down[i] = one with { Since = one.Since + seconds };
                    break;
                case Stands.Wanted:
                    if (Again(one.Key.Goes[0]) is not Refusal no) Now(one.Key, Stands.Begun);
                    else if (IsHeld(no) || KeepsFor(one.Key.Goes[0], no) > 0) down[i] = one with { Since = one.Since + seconds };
                    else
                    {
                        down.RemoveAt(i--);
                        Nothing(one.Key.Goes[0], no);
                    }
                    break;
                case Stands.Ending:
                    Asked ends = one.Key.Lasts ? one.Key.Comes!.Value : one.Key.Lost!.Value;
                    Refusal? still = Again(ends);
                    if (still is not null && (IsHeld(still) || still.Kind == RefusalKind.NotReady)) break;
                    Now(one.Key, null);
                    i--;
                    if (still is not null) Nothing(ends, still);
                    break;
            }
        }
    }

    /// <summary>
    /// The keys belong to something else from now on: a screen, a line to type in, a script, another window. What was held ends,
    /// and what was kept or drawn back for comes to nothing. A press is answered with whose they are until
    /// <see cref="Regain"/>, if the game passes any on at all.
    /// </summary>
    /// <param name="to">What has them now, as it is said to the player: "the console".</param>
    public void Lose(string to)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(to);
        owner = to;
        if (kept is null && down.Count == 0) return;
        Refusal lost = new(RefusalKind.Changed, $"That came to nothing, because {to} took the keys.");
        if (kept is { } early)
        {
            kept = null;
            Nothing(early.Asks, lost, early.Otherwise);
        }
        Finger[] were = [.. down];
        down.RemoveAll(one => one.Stands != Stands.Ending);
        foreach (Finger one in were) IsLost(one, lost);
    }

    private void IsLost(Finger one, Refusal lost)
    {
        if (one.Stands == Stands.Drawing) Nothing(one.Key.Comes!.Value, lost);
        else if (one.Stands == Stands.Wanted) Nothing(one.Key.Goes[0], lost);
        else if (one.Stands == Stands.Begun) End(one.Key, one.Key.Lost!.Value);
    }

    /// <summary>The game has the keys back. One that is still down does nothing until it is pressed again.</summary>
    public void Regain() => owner = null;

    /// <summary>Forgets everything without a word, because another scene or a save begins.</summary>
    public void Forget()
    {
        down.Clear();
        (kept, Last) = (null, null);
    }

    /// <summary>Asks for something now, and keeps it if it came too early.</summary>
    private void Do(Asked asked, Asked? otherwise)
    {
        if (ask(asked) is not Refusal no) return;
        if (KeepsFor(asked, no) > 0)
        {
            Replace(asked);
            kept = new(asked, null, otherwise, 0, number, no);
            return;
        }
        Last = (asked, no);
        if (otherwise is Asked instead) ask(instead);
    }

    private void LetGo(PlayerKey key)
    {
        if (key.Lasts) End(key, key.Comes!.Value);
        else if (wouldRefuse(key.Comes!.Value) is Refusal no && IsHeld(no))
        {
            // Nobody shoots while the world is held. The bow comes down once it goes on.
            Nothing(key.Comes.Value, no);
            End(key, key.Lost!.Value);
        }
        else Do(key.Comes.Value, key.Lost);
    }

    /// <summary>Ends what a key began. When that can't be yet, it is asked for again until it can, or they would run on by themselves.</summary>
    private void End(PlayerKey key, Asked ends)
    {
        if (ask(ends) is not Refusal no) return;
        if (IsHeld(no) || key.Lasts && no.Kind == RefusalKind.NotReady) down.Add(new(key, Stands.Ending, 0, number));
        else Last = (ends, no);
    }

    /// <summary>A press that comes too early takes the place of the one that did before.</summary>
    private void Replace(Asked by)
    {
        if (kept is not { } before) return;
        kept = null;
        // Whoever presses the same again means the same.
        if (before.Asks != by) Nothing(before.Asks, before.Why, before.Otherwise);
    }

    private void Nothing(Asked asked, Refusal why, Asked? otherwise = null)
    {
        Last = (asked, why);
        Told?.Invoke(asked, why);
        if (otherwise is Asked instead) ask(instead);
    }

    /// <summary>Which of several is meant: the first that can be done, or else the first that would be kept.</summary>
    private Asked First(IReadOnlyList<Asked> all)
    {
        if (all.Count == 1) return all[0];
        Asked? early = null;
        foreach (Asked one in all)
        {
            if (wouldRefuse(one) is not Refusal no) return one;
            if (early is null && KeepsFor(one, no) > 0) early = one;
        }
        return early ?? all[0];
    }

    /// <summary>Asks once more for what couldn't be done before. The game is asked itself only when it can be, so that it hears no refusal at every step.</summary>
    private Refusal? Again(Asked asked) => wouldRefuse(asked) ?? ask(asked);

    /// <summary>Whether it is refused only because the world is held. What was begun or kept before that goes on afterwards.</summary>
    private static bool IsHeld(Refusal why) => why.Kind == RefusalKind.QuestionWaiting;

    /// <summary>What was asked for may have begun another scene, and then there is nothing left to say this of.</summary>
    private void Now(PlayerKey key, Stands? stands)
    {
        int at = Find(key);
        if (at < 0) return;
        if (stands is Stands now) down[at] = down[at] with { Stands = now };
        else down.RemoveAt(at);
    }

    private int Find(PlayerKey key)
    {
        for (int i = 0; i < down.Count; i++) if (down[i].Key == key) return i;
        return -1;
    }

    private static Refusal Belongs(string to) => new(RefusalKind.AgainstTheRules, $"The keys belong to {to} now.");
}
