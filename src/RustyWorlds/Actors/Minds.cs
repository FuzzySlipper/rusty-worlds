using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Developing;

namespace RustyWorlds.Actors;

/// <summary>
/// What drives someone. It is shown what they can know, answers with what they want, and is told what came of it; it never
/// moves or strikes by itself. The player's controls are one. It is a part, added as <c>actor.Add&lt;IMind&gt;(mind)</c>, and
/// may be replaced at any time: the next step asks the new one.
/// </summary>
public interface IMind
{
    Wish Choose(Knowing knowing);

    /// <summary>What came of a wish, or what was done to them. Someone away can be told too.</summary>
    void Told(in News news) { }

    /// <summary>Where they would be by now, after time they took no part in. Null when they'd be where they were.</summary>
    Spot? WhereBy(in Spot last, double elapsed, double now) => null;
}

/// <summary>What someone can know this step. The same object is used for everyone in turn, so a mind copies what it wants to remember.</summary>
public sealed class Knowing
{
    public ActorId Self { get; internal set; }
    public Spot Here { get; internal set; }
    public double Now { get; internal set; }

    /// <summary>The time this step lasts, in the seconds actions are timed in.</summary>
    public float Seconds { get; internal set; }

    /// <summary>The others they are aware of, as the game's senses have it.</summary>
    public IReadOnlyList<Seen> Others => Aware;

    internal List<Seen> Aware { get; } = [];
}

/// <summary>Another actor that someone is aware of.</summary>
/// <remarks>
/// <see cref="Feet"/> counts from where the place of the one who looks begins, for this step alone. Someone who walks over a
/// joined edge, and a land of squares is full of them, is in another place, and there the same numbers mean another
/// point. So a mind that remembers where it saw someone keeps a <see cref="Spot"/>, which names the place:
/// <c>new Spot(knowing.Here.Place, seen.Feet)</c>. Before it goes there it has that spot in the coordinates of the place it is in
/// by then, with <see cref="Places.Atlas.In"/>, and it goes there only while the two places are on the same ground.
/// </remarks>
/// <param name="Who">The other's number.</param>
/// <param name="Feet">Where they seem to be, in the coordinates of the place the one who looks is in now. To remember it, keep a <see cref="Spot"/>.</param>
/// <param name="Clear">Whether nothing stands between the two. Someone only heard is known without it.</param>
/// <param name="Feeling">How the one who looks feels about them.</param>
/// <param name="Fate">Whether they are up, down or dead.</param>
public readonly record struct Seen(ActorId Who, Vector3 Feet, bool Clear, Attitude Feeling, Fate Fate);

public enum Way
{
    Stay,

    /// <summary>Find a way to a point.</summary>
    To,

    /// <summary>Straight along a direction, as held keys ask.</summary>
    Along,

    /// <summary>Close in on whomever the wish is meant for, until what they do reaches.</summary>
    After,

    /// <summary>Get away from a point.</summary>
    From,
}

/// <summary>What someone wants to do next: where to go, which way to look, and what to do.</summary>
/// <param name="Way">Whether to go anywhere, and how.</param>
/// <param name="Toward">A point in their place for <see cref="Way.To"/> and <see cref="Way.From"/>, or a direction for <see cref="Way.Along"/>.</param>
/// <param name="Pace">How much of their speed to use, from 0 to 1.</param>
/// <param name="Look">Which way to face and aim, or null to face the way they go.</param>
/// <param name="Do">The game's name for an action, such as a swing or a shot, or null for none.</param>
/// <param name="At">Whom it is meant for, or whom they go after, if anyone in particular.</param>
/// <param name="With">Which thing it is meant for, by its identity: the door they open, or the body they search.</param>
public readonly record struct Wish(Way Way = Way.Stay, Vector3 Toward = default, float Pace = 1, Vector3? Look = null, string? Do = null, ActorId? At = null, string? With = null);

/// <summary>
/// What a mind is told. Of an attack that has begun it hears that it landed or missed. <see cref="Lost"/> is said of a shot that left the ground that is
/// ready, where nobody knows what it would have met. <see cref="AboutToGoOff"/> is said once to everybody whom something that burns would reach (<see cref="Blasts"/>).
/// </summary>
public enum NewsKind { Hurt, WentDown, GotUp, Died, Began, Refused, Landed, Missed, Used, BrokeOff, Lost, AboutToGoOff, Ready, PutAway, Ended }

/// <summary>Something a mind is told.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Who">Who did it to them, or whom they did it to.</param>
/// <param name="Amount">How much health it cost.</param>
/// <param name="Why">Why a wish was refused, a cast broken, put away or no longer kept up, or why it went nowhere, in the game's words.</param>
public readonly record struct News(NewsKind Kind, ActorId? Who = null, double Amount = 0, string? Why = null)
{
    /// <summary>Which thing they used or meant to, by its identity.</summary>
    public string? Thing { get; init; }

    /// <summary>Where it is, of something that is about to go off, in the coordinates of the place that whoever is told is in.</summary>
    public Vector3? Where { get; init; }
}

/// <summary>What the game does for its minds.</summary>
public interface IMindRules
{
    /// <summary>
    /// Adds everyone this one is aware of. The roster finds and answers in the scene's coordinates (<see cref="Roster.Near"/>,
    /// <see cref="Roster.StandingOf(ActorId)"/>), and a mind is told in those of the place that the one who looks is in, whichever
    /// place the other is in:
    /// <code>
    /// Standing own = roster.StandingOf(who);
    /// roster.Near(own.Place, own.Middle, 20, near);
    /// foreach (Standing met in near.All)
    ///     if (met.Who != who) others.Add(new Seen(met.Who, roster.InPlace(own.Place, met.Feet), clear, feeling, met.Fate));
    /// </code>
    /// In a game with a single place, or before the origin has ever moved, the two are the same and a mistake doesn't show.
    /// </summary>
    void Sense(ActorId who, Actor actor, List<Seen> others);

    /// <summary>Carries out a wish. Whoever drives, it comes here and has the same checks, cost and timing.</summary>
    void Carry(ActorId who, Actor actor, in Wish wish, float seconds);
}

/// <summary>Something that somebody whom a developer follows has decided.</summary>
/// <param name="At">When, by the game's clock.</param>
/// <param name="Wish">What they wanted from then on.</param>
/// <param name="Why">Why, if their mind says so.</param>
public readonly record struct Decision(double At, Wish Wish, string? Why);

/// <summary>Asks everyone awake, alive and minded what they want, once a step, and has it carried out.</summary>
public sealed class Minds(Ledger ledger, Roster roster, IMindRules rules) : IExplains
{
    private static readonly Part timedAs = new("deciding"), sensing = new("sensing"), choosing = new("choosing"), acting = new("acting");

    /// <summary>How many decisions are kept of whoever is followed, and how far a point has to move to count as another, in metres.</summary>
    private const int Kept = 30;
    private const float Another = 1;

    private readonly Knowing knowing = new();
    private readonly List<Decision> decided = [];
    private Func<ActorId, string> named = static who => $"{who.Value}";
    private Action<Decision>? tells;

    /// <summary>Whom a developer follows, if anyone.</summary>
    public ActorId? Followed { get; private set; }

    /// <summary>What they have decided since, as long as it isn't too much. The latest is the last.</summary>
    public IReadOnlyList<Decision> Decided => decided;

    /// <summary>What they wanted at the last step, whether or not it was anything new. Null until they have been asked.</summary>
    internal Wish? Wants { get; private set; }

    /// <summary>Keeps what somebody decides from now on, or nobody's. It costs nothing while nobody is followed.</summary>
    /// <param name="who">Whom to follow, or null for nobody.</param>
    /// <param name="name">What anybody is called, for the reasons their mind gives.</param>
    /// <param name="tells">Told of each decision as it is made, until somebody else is followed or nobody. It may change nothing in the game.</param>
    public void Follow(ActorId? who, Func<ActorId, string>? name = null, Action<Decision>? tells = null)
    {
        (Followed, named, this.tells, Wants) = (who, name ?? (static other => $"{other.Value}"), tells, null);
        decided.Clear();
    }

    /// <summary>What they have decided, for whoever is followed.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        if (of.Who != Followed) return;
        foreach (Decision one in decided) of.Add(About.Why, $"{of.Time(one.At)}  {Say(one.Wish, of.Name)}{(one.Why is null ? "" : $", because {one.Why}")}");
        if (decided.Count == 0) of.Add(About.Why, "they have decided nothing since they were followed");
    }

    private void Note(ActorId who, Actor actor, IMind mind, in Wish wish)
    {
        Wants = wish;
        if (decided.Count > 0 && Same(decided[^1].Wish, wish)) return;
        Inspected of = new(who, actor, roster.Now, named, at => $"{at}");
        (mind as IExplains)?.Explain(of);
        if (decided.Count == Kept) decided.RemoveAt(0);
        decided.Add(new(roster.Now, wish, of.Lines.FirstOrDefault(one => one.About == About.Why).Line));
        tells?.Invoke(decided[^1]);
    }

    /// <summary>Whoever goes after somebody or away from them has decided nothing new because that one moves.</summary>
    private static bool Same(in Wish one, in Wish other) => (one.Way, one.Do, one.At, one.With) == (other.Way, other.Do, other.At, other.With)
        && (one.Way != Way.To || Vector3.Distance(one.Toward, other.Toward) < Another);

    /// <summary>A wish in words, with the place they go to or without.</summary>
    internal static string Say(in Wish wish, Func<ActorId, string> name, bool where = true)
    {
        string? way = wish.Way switch
        {
            Way.To => where ? $"go to {wish.Toward.X:0.0} {wish.Toward.Z:0.0}" : "go somewhere",
            Way.Along => "go straight on",
            Way.After => wish.At is ActorId after ? $"go after {name(after)}" : "go after somebody",
            Way.From => "get away",
            _ => null,
        };
        string? does = wish.Do is null ? null : $"{wish.Do}{(wish.With is null ? "" : $" {wish.With}")}{(wish.At is ActorId at && wish.Way != Way.After ? $" at {name(at)}" : "")}";
        return way is null && does is null ? "stay" : string.Join(" and ", new[] { way, does }.Where(part => part is not null));
    }

    public void Step(float seconds)
    {
        using Timing timing = timedAs.Time();
        foreach (ActorId who in roster.Awake)
        {
            // Parts are looked up as they are now: a mind or a body may have been replaced since the last step.
            if (ledger.FateOf(who) != Fate.Alive || !roster.TryGet(who, out Actor? actor) || !actor.TryGet(out IMind? mind)) continue;
            (knowing.Self, knowing.Here, knowing.Now, knowing.Seconds) = (who, roster.Where(who)!.Value, roster.Now, seconds);
            knowing.Aware.Clear();
            using (sensing.Time()) rules.Sense(who, actor, knowing.Aware);
            Wish wish;
            using (choosing.Time()) wish = mind.Choose(knowing);
            if (who == Followed) Note(who, actor, mind, wish);
            using (acting.Time()) rules.Carry(who, actor, wish, seconds);
            // Those after them see where they are now.
            roster.Moved(who);
        }
    }
}
