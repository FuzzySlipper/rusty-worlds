using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Developing;
using RustyWorlds.Playing;
using RustyWorlds.Time;

namespace RustyWorlds.Handling;

public enum UsedHow
{
    /// <summary>It takes time, and they have begun.</summary>
    Began,

    Done,

    /// <summary>It came to nothing, and everything is as it was.</summary>
    Failed,

    /// <summary>They were hit, walked off or let go before it was done, or the thing went away.</summary>
    BrokeOff,

    /// <summary>Something came first, such as a warning they read. The use itself wasn't done.</summary>
    Waits,
}

/// <summary>Somebody has used something. It is told once, and quests, creatures that listen, witnesses and whoever plays in words all hear of it from there.</summary>
/// <param name="Who">Who did it.</param>
/// <param name="Thing">To what or whom, by <see cref="Thing.Id"/>.</param>
/// <param name="Verb">What they did.</param>
/// <param name="How">What came of it.</param>
public readonly record struct Used(ActorId Who, string Thing, Verb Verb, UsedHow How)
{
    /// <summary>Why it came to nothing, or the words of what came first.</summary>
    public string? Why { get; init; }

    /// <summary>Where it was heard from, and how far off with nothing in between, in metres.</summary>
    public Vector3 Where { get; init; }
    public float Carries { get; init; }

    /// <summary>Whether somebody would mind.</summary>
    public bool Minded { get; init; }

    /// <summary>Who had the say about it, if that was anybody else (<see cref="Use.Whose"/>).</summary>
    public Owner Whose { get; init; }

    /// <summary>Who noticed, of what somebody would mind. It is settled before the deed, so a door doesn't take them away from whoever saw it.</summary>
    public IReadOnlyList<ActorId> Noticed { get => field ?? []; init; }

    /// <summary>Which of what a container holds it was about, if it was about any.</summary>
    public Portion? What { get; init; }

    /// <summary>What changed hands by it. Null when nothing did.</summary>
    public Handover? Hands { get; init; }

    /// <summary>Whether it took time and so was told of already when it <see cref="UsedHow.Began"/>.</summary>
    public bool Begun { get; init; }
}

/// <summary>What a game decides about using things.</summary>
public interface IUseRules
{
    /// <summary>How far someone reaches, in metres from the outside of their body.</summary>
    float Reach(ActorId who, Actor actor) => 1.5f;

    /// <summary>Why someone isn't able to do such a thing at all, or null when they are: a wolf has no hands.</summary>
    string? Unable(in Asking asking, in Use use) => null;

    /// <summary>
    /// Whether someone is at something that only the game knows of, such as a blow that was asked for and begins with the next
    /// step. They can begin no use then, and are refused as whoever is too early (<see cref="RefusalKind.NotReady"/>).
    /// </summary>
    bool IsBusy(ActorId who) => false;

    /// <summary>Why there is nothing for someone to do with this now, in a sentence that may say what to do instead, or null for a plain no.</summary>
    string? WhyNothing(in Asking asking) => null;

    /// <summary>
    /// Changes what someone is offered: the order of it, whether somebody would mind, or the words, such as whose a thing is.
    /// It is asked as often as the parts are, so it makes nothing new either.
    /// </summary>
    void Arrange(in Asking asking, List<Use> uses) { }

    /// <summary>
    /// Something of the game's own that comes before a use, in words for whoever asked: a quest that takes it over. The use
    /// then waits to be asked for again. Null when nothing does.
    /// </summary>
    string? Before(in Asking asking, in Use use) => null;

    /// <summary>
    /// Fills a list with whoever notices somebody at something that is minded, as things stand before it is done. The game asks
    /// its one way of noticing: whoever is awake and near, and doesn't look at a shut door.
    /// </summary>
    void Notice(in Asking asking, in Use use, List<ActorId> by) { }

    /// <summary>
    /// Called after <see cref="Notice"/> establishes who saw a minded use and before the use takes effect. Return a reason to
    /// prevent the act from happening (for example a shopkeeper stopping a hand at the counter, leaving <see cref="Used.How"/>
    /// as <see cref="UsedHow.Failed"/> with nothing changed), or null to let it proceed while witnessed.
    /// </summary>
    string? StopMinded(in Asking asking, in Use use, ReadOnlySpan<ActorId> noticed) => null;

    /// <summary>What comes first when two things are about equally in sight. The higher number does.</summary>
    float Order(in Usable thing) => 0;

    /// <summary>Somebody has used something.</summary>
    void Told(in Used used);

    /// <summary>A part went wrong and is left out from now on.</summary>
    void Warn(string what);
}

/// <summary>What the player was told they would use: which thing, which of its uses, and in what words.</summary>
/// <param name="Thing">The thing, by <see cref="Thing.Id"/>.</param>
/// <param name="Made">Which making of it. One made again under the same name is another.</param>
/// <param name="Verb">Which use.</param>
/// <param name="Words">The words of it.</param>
/// <param name="Minded">Whether they were told that somebody would mind.</param>
public readonly record struct Named(string Thing, EntityId Made, Verb Verb, string Words, bool Minded)
{
    /// <summary>Which of what a container holds, if it is about any.</summary>
    public Portion? What { get; init; }
}

/// <summary>A use that takes time and that somebody is at now.</summary>
/// <param name="Who">Who is at it.</param>
/// <param name="Named">What they do.</param>
/// <param name="Into">How long they have been at it, in seconds.</param>
/// <param name="Takes">How long it takes.</param>
public readonly record struct Underway(ActorId Who, Named Named, float Into, float Takes)
{
    internal uint Hurts { get; init; }
    internal Use Use { get; init; }
    internal Vector3 Where { get; init; }
}

/// <summary>Whether someone can lay a hand on a thing from where they are.</summary>
public enum InHand
{
    Yes,
    TooFar,

    /// <summary>It can be used from one side alone, and they stand on another.</summary>
    WrongSide,

    /// <summary>A wall or a shut door is between them.</summary>
    InTheWay,
}

/// <summary>
/// The one way to use anything, for the player as for a shopkeeper or a wolf: the same checks, cost and timing, and one
/// place that tells of it. It never does anything but what was asked for. If that has gone or changed, nothing happens and
/// whoever asked is told why.
/// <para>It is the same wherever it is asked for, in play, behind a screen or in a pause: the same beginning, the same time, and the
/// same things break it off. Whether that time passes is for <see cref="PlayTime"/> to say.</para>
/// </summary>
/// <param name="ledger">Who is alive.</param>
/// <param name="roster">Where they are.</param>
/// <param name="barriers">What a hand doesn't get past.</param>
/// <param name="rules">What the game decides.</param>
/// <param name="about">Where usable things and people are found: the game's <see cref="Things"/> and its <see cref="People"/>.</param>
public sealed class Uses(Ledger ledger, Roster roster, Barriers barriers, IUseRules rules, params IUsables[] about)
{
    private static readonly Part timedAs = new("using things");

    /// <summary>How high someone's eyes are, as a share of their height. Their hand is taken to start there, so what they see over they reach over.</summary>
    private const float EyesAt = .92f;

    private readonly List<Underway> underway = [];
    private readonly List<(ActorId Who, float Left)> owed = [];
    private readonly List<Use> now = [];
    private readonly HashSet<object> broken = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ActorId, Func<Verb, bool>> askable = [];
    private List<UseBridge>? bridges;

    /// <summary>
    /// Whose things are, in a game where they belong to anyone. Then the words say it, what somebody would mind is known before
    /// it is done, and what is taken is marked. The same as <see cref="Contents.Ownership"/>.
    /// </summary>
    public Ownership? Ownership { get; init; }

    /// <summary>
    /// The game's one answer to whether time passes. What takes time is refused, with the reason, while none can pass at all
    /// (<see cref="PlayTime.HeldFast"/>). Left out, the game sees to that itself.
    /// </summary>
    public PlayTime? Play { get; init; }

    /// <summary>
    /// Optional lookup returning an actor's own solid collider so <see cref="Reaches"/> and <see cref="Pointing"/>
    /// exclude only the reacher's and target person's own endpoint colliders during <see cref="Reaching.Hand"/> /
    /// <see cref="Reaching.Look"/> while still stopping on real walls, shut doors, and other solids.
    /// </summary>
    public Func<ActorId, EndpointCollider>? ColliderOf { get; init; }

    /// <summary>
    /// Optional lookup returning a usable thing's own solid collider so the thing does not occlude itself during
    /// <see cref="Reaching.Hand"/> / <see cref="Reaching.Look"/> while real walls behind or in front of it still block.
    /// </summary>
    public Func<string, EndpointCollider>? ThingColliderOf { get; init; }

    internal IUseRules Rules => rules;
    internal Barriers Barriers => barriers;

    internal void Attach(UseBridge bridge)
    {
        bridges ??= [];
        if (!bridges.Contains(bridge)) bridges.Add(bridge);
    }

    internal EndpointCollider ColliderFor(ActorId who) => ColliderOf?.Invoke(who) ?? default;

    internal EndpointCollider ColliderFor(in Usable thing) =>
        thing.Person is ActorId person ? ColliderFor(person) : ThingColliderOf?.Invoke(thing.Id) ?? default;

    /// <summary>One thing or person here as it is now. False when it isn't here or nobody has found it.</summary>
    public bool TryGet(string id, out Usable usable)
    {
        foreach (IUsables those in about) if (those.TryGet(id, out usable)) return true;
        usable = default;
        return false;
    }

    /// <summary>Fills a list with everything near a point that someone could use, but for themselves.</summary>
    public void Near(ActorId who, Vector3 at, float reach, List<Usable> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        foreach (IUsables those in about) those.Near(who, at, reach, into);
    }

    /// <summary>Someone asks for their uses by name, and so can't be offered one whose name asks for something else.</summary>
    internal void Offer(ActorId who, Func<Verb, bool> only) => askable[who] = only;

    /// <summary>
    /// Fills a list with what someone can do with a thing as both are now, the first use first. Where they stand isn't asked:
    /// <see cref="Reaches"/>. What takes time says so in <see cref="Use.WhyNot"/> while none can pass at all.
    /// </summary>
    /// <param name="who">Who.</param>
    /// <param name="thing">The thing or person. For what somebody can do with something in their own pack it is they themselves.</param>
    /// <param name="into">What is filled.</param>
    /// <param name="what">Which of what a container holds, or null for the thing as a whole. With one there are only the uses that take an amount (<see cref="Verb.Portions"/>).</param>
    public void Of(ActorId who, in Usable thing, List<Use> into, Portion? what = null)
    {
        Fill(who, thing, into, what);
        for (int i = 0; i < into.Count; i++) if (into[i].WhyNot is null && NoTime(into[i]) is Refusal no) into[i] = into[i] with { WhyNot = no.Why };
    }

    private void Fill(ActorId who, in Usable thing, List<Use> into, Portion? what)
    {
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        if (!roster.TryGet(who, out Actor? by)) return;
        Asking asking = new(who, by, thing) { From = roster.StandingOf(who).Feet, What = what };
        // Nobody talks to themselves. What they can do with their own things they bring.
        if (!asking.OfTheirOwn && thing.Actor.TryGet(out Parts? its))
        {
            bool dead = thing.Person is ActorId person && ledger.FateOf(person) is Fate.Dead or Fate.Removed;
            foreach (IOffersUses part in its.Offers)
                if (!dead || part.ForTheDead) Ask(part, asking, into, static (part, in asking, into) => part.Offer(asking, into));
        }
        if (by.TryGet(out Parts? own))
            foreach (IBringsUses part in own.Brings) Ask(part, asking, into, static (part, in asking, into) => part.Bring(asking, into));
        // Nobody shuts four apples: with an amount there is only what is done to an amount.
        if (what is not null) into.RemoveAll(static use => !use.Verb.Portions);
        // A verb is one use of a thing. The first part that has it counts.
        for (int i = 1; i < into.Count; i++)
            for (int before = 0; before < i; before++)
                if (into[before].Verb.Name == into[i].Verb.Name)
                {
                    into.RemoveAt(i--);
                    break;
                }
        Ownership?.Arrange(asking, into);
        if (into.Count > 0) rules.Arrange(asking, into);
        if (askable.TryGetValue(who, out Func<Verb, bool>? can))
            for (int i = into.Count - 1; i >= 0; i--) if (!can(into[i].Verb)) into.RemoveAt(i);
    }

    /// <summary>Asks one part. One that goes wrong is left out from then on, and the game goes on.</summary>
    private void Ask<T>(T part, in Asking asking, List<Use> into, Offering<T> ask) where T : class, IUsePart
    {
        if (broken.Contains(part)) return;
        int count = into.Count;
        try
        {
            ask(part, asking, into);
        }
        catch (Exception wrong)
        {
            Break(part, asking.Of.Id, wrong);
            into.RemoveAll(static use => use.By is null);
            return;
        }
        if (into.Count == count) return;
        for (int i = 0; i < into.Count; i++) if (into[i].By is null) into[i] = into[i] with { By = part };
    }

    private delegate void Offering<T>(T part, in Asking asking, List<Use> into);

    private void Break(object part, string thing, Exception wrong)
    {
        if (broken.Add(part)) rules.Warn($"{part.GetType().Name} of '{thing}' is left out: {wrong.Message}");
    }

    /// <summary>Whether someone can lay a hand on it from where they stand.</summary>
    public InHand Reaches(ActorId who, in Usable thing)
    {
        if (!roster.TryGet(who, out Actor? by)) return InHand.TooFar;
        Standing own = roster.StandingOf(who);
        Vector3 eyes = Eyes(own);
        if (thing.Person == who) return InHand.Yes;
        return !thing.Placed.Faces(eyes) ? InHand.WrongSide
            : thing.Placed.From(own.Feet, own.Body) > ReachOf(who, by, thing) ? InHand.TooFar
            : thing.Placed.OpenTo(barriers, Reaching.Hand, eyes, ColliderFor(who), ColliderFor(thing)) ? InHand.Yes : InHand.InTheWay;
    }

    /// <summary>How far a thing is from the outside of someone's body, in metres.</summary>
    internal float Off(ActorId who, in Usable thing) => roster.PresenceOf(who) == Presence.Away ? float.PositiveInfinity : thing.Placed.From(roster.StandingOf(who).Feet, roster.StandingOf(who).Body);

    /// <summary>Whether it is near enough, whatever is in between, or no more than this much further off.</summary>
    internal bool IsNear(ActorId who, in Usable thing, float further = 0) => roster.TryGet(who, out Actor? by) && Off(who, thing) <= ReachOf(who, by, thing) + further;

    /// <summary>Fills a list with everything that someone may be near enough to, and some that is a little further off.</summary>
    internal void Near(ActorId who, List<Usable> into)
    {
        into.Clear();
        if (!roster.TryGet(who, out Actor? by) || roster.PresenceOf(who) == Presence.Away) return;
        Standing own = roster.StandingOf(who);
        Near(who, own.Feet + Vector3.UnitY * (own.Body.Height / 2), own.Body.Height / 2 + own.Body.Radius + rules.Reach(who, by), into);
    }

    private float ReachOf(ActorId who, Actor by, in Usable thing) => thing.Placed.Shape.Reach ?? rules.Reach(who, by);

    internal Actor? Asks(ActorId who) => roster.TryGet(who, out Actor? actor) ? actor : null;
    internal Asking? AskingOf(ActorId who, in Usable thing) => roster.TryGet(who, out Actor? by) ? new Asking(who, by, thing) { From = roster.StandingOf(who).Feet } : null;

    /// <summary>
    /// With what leave somebody would do this with a thing, whether or not they can now: may I come in, sit here, sleep here?
    /// It is the same answer that the words and the deed go by. <see cref="Leave.Free"/> too of what is their own.
    /// </summary>
    public Leave May(ActorId who, in Usable thing, Verb verb) =>
        Ownership is Ownership ownership && AskingOf(who, thing) is Asking asking ? ownership.May(asking, verb) : Leave.Free;

    /// <summary>What somebody goes by here, or null in a game where nobody can be used.</summary>
    internal string? IdOf(ActorId who)
    {
        foreach (IUsables those in about) if (those is People people) return people.IdOf(who);
        return null;
    }

    internal Parts? PartsOf(ActorId who) => roster.TryGet(who, out Actor? actor) && actor.TryGet(out Parts? parts) ? parts : null;

    /// <summary>Why someone couldn't do this now, or null when they could. It asks for nothing and changes nothing.</summary>
    /// <param name="who">Who.</param>
    /// <param name="thing">The thing or person, by <see cref="Thing.Id"/>.</param>
    /// <param name="verb">What they would do, or null for its first use.</param>
    /// <param name="what">Which of what a container holds, or null for the thing as a whole.</param>
    public Refusal? WouldRefuse(ActorId who, string thing, string? verb = null, Portion? what = null) => Check(who, thing, verb, null, what, out _, out Use use) ?? NoTime(use);

    /// <summary>The same for what someone was told they would do.</summary>
    public Refusal? WouldRefuse(ActorId who, in Named named) => Check(who, named.Thing, named.Verb.Name, named, named.What, out _, out Use use) ?? NoTime(use);

    /// <summary>Has someone use a thing, if they can. It is done at once, or begun if it takes time. Otherwise why not, and nothing has changed.</summary>
    /// <inheritdoc cref="WouldRefuse(ActorId, string, string, Portion?)"/>
    public Refusal? Begin(ActorId who, string thing, string? verb = null, Portion? what = null) => Begin(who, thing, verb, null, what);

    /// <summary>The same for what someone was told they would do, and nothing else: when the thing or its words have changed since, or somebody would mind it now, nothing happens.</summary>
    public Refusal? Begin(ActorId who, in Named named) => Begin(who, named.Thing, named.Verb.Name, named, named.What);

    /// <summary>Whether what someone was told still stands. Null when it does.</summary>
    public Refusal? Changed(ActorId who, in Named named)
    {
        if (!TryGet(named.Thing, out Usable thing) || thing.Actor.Entity != named.Made) return Gone;
        Of(who, thing, now, named.What);
        foreach (Use use in now) if (use.Verb.Name == named.Verb.Name) return Differs(named, use);
        return Differs(named, null);
    }

    private Refusal? Begin(ActorId who, string thing, string? verb, Named? named, Portion? what)
    {
        Refusal? refusal = Check(who, thing, verb, named, what, out Asking asking, out Use use) ?? NoTime(use);
        if (refusal is not null)
        {
            Tell(who, new News(NewsKind.Refused, Why: refusal.Why) { Thing = thing });
            return refusal;
        }
        Vector3 where = HeardFrom(asking);
        if (Before(asking, use) is string first)
        {
            Tell(asking, use, UsedHow.Waits, first, where, []);
            return null;
        }
        if (use.Takes <= 0) return Do(asking, use, where);
        if (!asking.By.TryGet(out Doing? doing)) asking.By.Add(doing = new Doing());
        underway.Add(new Underway(who, new Named(thing, asking.Of.Actor.Entity, use.Verb, use.Words, use.Minded) { What = what }, 0, use.Takes) { Hurts = doing.Hurts, Use = use, Where = where });
        Tell(asking, use, UsedHow.Began, null, where, Notice(asking, use));
        return null;
    }

    private string? Before(in Asking asking, in Use use)
    {
        if (asking.Of.Actor.TryGet(out Parts? parts))
            foreach (IComesFirst part in parts.First)
                if (part.Before(asking, use.Verb) is string first) return first;
        return rules.Before(asking, use);
    }

    private Refusal? Do(in Asking asking, in Use use, Vector3 where, bool begun = false)
    {
        string? failed;
        Handover hands = new();
        ActorId[] noticed = Notice(asking, use);
        if (use.Minded && rules.StopMinded(asking, use, noticed) is string stopped)
        {
            Tell(asking, use, UsedHow.Failed, stopped, where, noticed, null, begun);
            return new Refusal(RefusalKind.AgainstTheRules, stopped);
        }
        try
        {
            failed = use.By!.Do(asking with { Hands = hands }, use.Verb);
        }
        catch (Exception wrong)
        {
            Break(use.By!, asking.Of.Id, wrong);
            failed = "Nothing comes of it.";
        }
        if (failed is null) Owe(asking.Who, use.Keeps);
        Tell(asking, use, failed is null ? UsedHow.Done : UsedHow.Failed, failed, where, noticed, failed is null && hands.Any ? hands : null, begun);
        return failed is null ? null : new Refusal(RefusalKind.AgainstTheRules, failed);
    }

    private ActorId[] Notice(in Asking asking, in Use use)
    {
        if (!use.Minded) return [];
        List<ActorId> noticed = [];
        rules.Notice(asking, use, noticed);
        return [.. noticed];
    }

    private ActorId[] NoticeUnderway(in Underway at)
    {
        if (!at.Use.Minded) return [];
        if (!roster.TryGet(at.Who, out Actor? by) || !TryGet(at.Named.Thing, out Usable thing)) return [];
        Asking asking = new(at.Who, by, thing) { From = roster.StandingOf(at.Who).Feet, What = at.Named.What };
        return Notice(asking, at.Use);
    }

    /// <summary>One step of every use that takes time, and of all that still keeps anyone. Whoever is hit, walks off or strikes out while they are at it has done nothing.</summary>
    public void Step(float seconds)
    {
        using Timing timing = timedAs.Time();
        for (int i = owed.Count - 1; i >= 0; i--)
        {
            (ActorId who, float left) = owed[i];
            if ((left -= seconds) < seconds * .001f || !roster.TryGet(who, out _) || !IsUp(who)) owed.RemoveAt(i);
            else owed[i] = (who, left);
        }
        for (int i = underway.Count - 1; i >= 0; i--)
        {
            // What came of one may have ended others.
            if (i >= underway.Count) continue;
            Underway at = underway[i];
            string? ended = Ended(at);
            if (ended is null)
            {
                at = at with { Into = at.Into + seconds };
                underway[i] = at;
                // A second is sixty steps of a sixtieth, whatever the last digit says.
                if (at.Into < at.Takes - seconds * .001f) continue;
            }
            underway.RemoveAt(i);
            if (ended is null)
            {
                ended = Check(at.Who, at.Named.Thing, at.Named.Verb.Name, at.Named, at.Named.What, out Asking asking, out Use use)?.Why;
                if (ended is null)
                {
                    Do(asking, use, at.Where, begun: true);
                    continue;
                }
            }
            Tell(at.Who, at.Named.Thing, at.Use, UsedHow.BrokeOff, ended, at.Where, at.Named.What, NoticeUnderway(at));
        }
    }

    /// <summary>The scene's origin has moved, and where each use under way is heard from lies this much further on.</summary>
    public void MoveOrigin(Vector3 by)
    {
        for (int i = 0; i < underway.Count; i++) underway[i] = underway[i] with { Where = underway[i].Where + by };
    }

    /// <summary>What someone is at now, if it takes time.</summary>
    public bool TryGetUnderway(ActorId who, out Underway at)
    {
        foreach (Underway one in underway)
            if (one.Who == who)
            {
                at = one;
                return true;
            }
        at = default;
        return false;
    }

    /// <summary>Whether someone is at a use that takes time, or one that is done still keeps them. They can begin no other then.</summary>
    public bool Busy(ActorId who) => TryGetUnderway(who, out _) || Owed(who) > 0;

    /// <summary>
    /// How long someone is still kept by what they have done, in seconds of play (<see cref="Use.Keeps"/>). It passes only while
    /// the world goes on. Whether they can walk or strike meanwhile is up to the game, which asks here and saves it.
    /// </summary>
    public float Owed(ActorId who)
    {
        foreach ((ActorId one, float left) in owed) if (one == who) return left;
        return 0;
    }

    /// <summary>
    /// Something keeps someone this much longer. It is for what the game does in a way of its own, such as making something at a
    /// bench, and for what a save had of it.
    /// </summary>
    public void Owe(ActorId who, float seconds)
    {
        if (!(seconds >= 0) || float.IsInfinity(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (seconds == 0) return;
        int at = owed.FindIndex(one => one.Who == who);
        if (at < 0) owed.Add((who, seconds));
        else owed[at] = (who, owed[at].Left + seconds);
    }

    /// <summary>Why nothing that takes time can be begun, whoever asks and wherever: no time would pass for it. Null when it can.</summary>
    private Refusal? NoTime(in Use use) => (use.Takes > 0 || use.Keeps > 0) && Play?.HeldFast is string by ? new(RefusalKind.QuestionWaiting, $"The world is held by {by}.") : null;

    /// <summary>
    /// Resumes an underway timed use restored from a save without firing a duplicate <see cref="UsedHow.Began"/>.
    /// Returns false and sets <paramref name="refusal"/> when the actor, thing, reach, or offer no longer matches.
    /// </summary>
    internal bool TryResume(
        ActorId who,
        in Usable thing,
        string verb,
        string words,
        bool minded,
        Portion? what,
        float into,
        float takes,
        Vector3 where,
        out Refusal? refusal,
        out Use resumed)
    {
        resumed = default;
        if (!(takes > 0) || !(into >= 0) || float.IsNaN(into) || float.IsNaN(takes))
        {
            refusal = new(RefusalKind.Changed, "It isn't as it was any more.");
            return false;
        }
        Named expected = new(thing.Id, thing.Actor.Entity, new Verb(verb, ""), words, minded) { What = what };
        refusal = Check(who, thing.Id, verb, expected, what, out Asking asking, out Use use);
        if (refusal is not null) return false;
        if (!asking.By.TryGet(out Doing? doing)) asking.By.Add(doing = new Doing());
        Named live = new(thing.Id, thing.Actor.Entity, use.Verb, use.Words, use.Minded) { What = what };
        underway.Add(new Underway(who, live, Math.Clamp(into, 0, takes), takes) { Hurts = doing.Hurts, Use = use, Where = where });
        resumed = use;
        return true;
    }

    /// <summary>They let go of what they are at, and have done nothing.</summary>
    public void Stop(ActorId who)
    {
        int index = underway.FindIndex(one => one.Who == who);
        if (index < 0) return;
        Underway at = underway[index];
        underway.RemoveAt(index);
        Tell(who, at.Named.Thing, at.Use, UsedHow.BrokeOff, "It was let go.", at.Where, at.Named.What, NoticeUnderway(at));
    }

    /// <summary>What has ended a use that isn't done yet.</summary>
    private string? Ended(in Underway at)
    {
        if (!roster.TryGet(at.Who, out Actor? by) || ledger.FateOf(at.Who) != Fate.Alive) return "Whoever was at it is down.";
        if (by.TryGet(out Doing? doing) && (doing.Hurts != at.Hurts || doing.IsBusy)) return doing.Hurts != at.Hurts || doing.Attack is null ? "A blow broke it off." : "It was left for an attack.";
        if (!TryGet(at.Named.Thing, out Usable thing) || thing.Actor.Entity != at.Named.Made) return Gone.Why;
        return Reaches(at.Who, thing) == InHand.Yes ? null : "It was too far away.";
    }

    private Refusal? Check(ActorId who, string id, string? verb, Named? named, Portion? what, out Asking asking, out Use use)
    {
        (asking, use) = (default, default);
        if (!TryGet(id, out Usable thing) || named is Named was && thing.Actor.Entity != was.Made) return Gone;
        if (!roster.TryGet(who, out Actor? by) || !IsUp(who)) return new(RefusalKind.AgainstTheRules, "You can't while you are down.");
        if (TryGetUnderway(who, out _) || Owed(who) > 0 || by.TryGet(out Doing? doing) && doing.IsBusy || rules.IsBusy(who)) return new(RefusalKind.NotReady, "You are still at something else.");
        asking = new Asking(who, by, thing) { From = roster.StandingOf(who).Feet, What = what };
        switch (Reaches(who, thing))
        {
            case InHand.TooFar:
                Standing own = roster.StandingOf(who);
                return new(RefusalKind.TooFar, $"It is {thing.Placed.From(own.Feet, own.Body):0.0} m away, and you have to be within {ReachOf(who, by, thing):0.0} m.");
            case InHand.WrongSide: return new(RefusalKind.AgainstTheRules, "You can't get at it from this side.");
            case InHand.InTheWay: return new(RefusalKind.AgainstTheRules, "Something stands between you and it.");
        }
        Fill(who, thing, now, what);
        int found = verb is null ? 0 : now.FindIndex(one => one.Verb.Name == verb);
        // A container says for itself why nothing goes in or out. What it says nothing of it doesn't have.
        if (found < 0 && what is { Of: not null }) return Gone;
        if (found < 0 || now.Count == 0)
            return named is Named lost ? Differs(lost, null) : now.Count == 0 ? Nothing(who, thing) : new(RefusalKind.AgainstTheRules, "You can't do that with it as it is now.") { Meant = [.. now.Select(one => one.Verb.Name)] };
        use = now[found];
        if (named is Named told && Differs(told, use) is Refusal changed) return changed;
        return (use.WhyNot ?? rules.Unable(asking, use)) is string why ? new(RefusalKind.AgainstTheRules, why) : null;
    }

    internal bool IsUp(ActorId who) => ledger.FateOf(who) == Fate.Alive;

    /// <summary>Says that there is nothing to do with a thing, and why if the game knows.</summary>
    internal Refusal Nothing(ActorId who, in Usable thing) =>
        new(RefusalKind.AgainstTheRules, (roster.TryGet(who, out Actor? by) ? rules.WhyNothing(new Asking(who, by, thing) { From = roster.StandingOf(who).Feet }) : null) ?? "There is nothing you can do with it.");

    private static Refusal Gone { get; } = new(RefusalKind.Changed, "It isn't there any more.");

    /// <summary>How a use differs now from what they were told, or null when they may go on. What somebody has come to mind they have to be asked about first.</summary>
    private static Refusal? Differs(in Named told, Use? now) =>
        now is not Use use ? new(RefusalKind.Changed, "It isn't as it was, and that can't be done any more.")
        : use.Words != told.Words ? new(RefusalKind.Changed, $"It isn't as it was. It would be \"{use.Words}\" now.")
        : use.Minded && !told.Minded ? new(RefusalKind.Changed, "It isn't as it was. Somebody would mind that now.") : null;

    /// <summary>At the near side of the thing, so that a knock isn't deadened by the door that is knocked at.</summary>
    private Vector3 HeardFrom(in Asking asking)
    {
        Vector3 eyes = Eyes(roster.StandingOf(asking.Who)), at = asking.Of.Placed.Nearest(eyes), way = eyes - at;
        return way.Length() is > .1f and float far ? at + way * (.1f / far) : eyes;
    }

    internal static Vector3 Eyes(in Standing own) => own.Feet + Vector3.UnitY * (own.Body.Height * EyesAt);

    private void Tell(in Asking asking, in Use use, UsedHow how, string? why, Vector3 where, ActorId[] noticed, Handover? hands = null, bool begun = false) =>
        Tell(asking.Who, asking.Of.Id, use, how, why, where, asking.What, noticed, hands, begun);

    private void Tell(ActorId who, string thing, in Use use, UsedHow how, string? why, Vector3 where, Portion? what, ActorId[] noticed, Handover? hands = null, bool begun = false)
    {
        Used used = new(who, thing, use.Verb, how) { Why = why, Where = where, Carries = use.Carries, Minded = use.Minded, Whose = use.Whose, Noticed = noticed, What = what, Hands = hands, Begun = begun || how == UsedHow.BrokeOff };
        rules.Told(used);
        if (bridges is not null)
            for (int i = 0; i < bridges.Count; i++) bridges[i].OnTold(used);
        Tell(who, new News(how switch { UsedHow.Began => NewsKind.Began, UsedHow.Done => NewsKind.Used, UsedHow.Waits => NewsKind.Refused, _ => NewsKind.BrokeOff }, Why: why) { Thing = thing });
    }

    /// <summary>Tells whatever mind drives them now, wherever they are.</summary>
    private void Tell(ActorId who, in News news)
    {
        if (roster.TryGet(who, out Actor? actor) && actor.TryGet(out IMind? mind)) mind.Told(news);
    }
}
