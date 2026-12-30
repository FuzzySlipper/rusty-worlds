using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Containers;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>
/// Who is here: everyone in the places around the player, living or dead, and the only answer to where someone is. A game
/// may ask for comings and goings at any time. They happen in <see cref="Step"/>, between one step of the game and the next,
/// so nobody appears or vanishes while others are being gone through.
/// </summary>
public sealed class Roster
{
    private static readonly Part timedAs = new("coming and going"), catchingUp = new("catching up");

    /// <summary>How far making room may move someone, in metres, before they have been taken somewhere else.</summary>
    private const float MakesRoom = 1;

    private readonly EntityStore store;
    private readonly Ledger ledger;
    private readonly IRosterRules rules;
    private readonly Dictionary<ActorId, Stay> here = [], visited = [];
    private readonly Dictionary<ActorId, Coming> asked = [];
    private readonly List<Coming> comings = [];
    private readonly List<ActorId> awake = [];
    private readonly Squares squares = new();

    // Those here of whom something was asked since the last step, and those the step is now seeing to.
    private List<Stay> due = [], seenTo = [];

    // Where everyone stands whose place the scene's origin is about to move under.
    private readonly List<(Stay Stay, Spot At)> stood = [];

    // Whether someone may stand where they stood before time passed at once.
    private bool unplaced;

    /// <param name="store">The game's store, with the Engine's transform registered in it.</param>
    /// <param name="ledger">Who everyone is. One roster uses it.</param>
    /// <param name="rules">What the game decides about comings and goings.</param>
    /// <param name="now">The time by the game's clock.</param>
    public Roster(EntityStore store, Ledger ledger, IRosterRules rules, double now = 0)
    {
        if (ledger.Roster is not null) throw new ArgumentException("This ledger has a roster already.", nameof(ledger));
        (this.store, this.ledger, this.rules, Now) = (store, ledger, rules, now);
        ledger.Roster = this;
    }

    public double Now { get; private set; }

    /// <summary>What is bound to whom.</summary>
    public Ties Ties { get; } = new();

    /// <summary>Everyone who takes part in this step, in the order they came. It holds until the next <see cref="Step"/>.</summary>
    public ReadOnlySpan<ActorId> Awake => CollectionsMarshal.AsSpan(awake);

    /// <summary>Everyone here, awake, asleep or dead.</summary>
    public IReadOnlyCollection<ActorId> Here => here.Keys;

    /// <summary>Adds the name of every place that someone here stands in.</summary>
    internal void StoodIn(HashSet<string> places)
    {
        foreach (Stay stay in here.Values) places.Add(stay.Place);
    }

    public Presence PresenceOf(ActorId who) => here.TryGetValue(who, out Stay? stay) ? stay.Presence : Presence.Away;

    /// <summary>The parts of someone here, as they are now. Don't keep them past the step: look them up again.</summary>
    public bool TryGet(ActorId who, [NotNullWhen(true)] out Actor? actor)
    {
        actor = here.TryGetValue(who, out Stay? stay) ? stay.Actor : null;
        return actor is not null;
    }

    /// <summary>
    /// Where someone is. For someone here that is where their body is. Otherwise it is wherever the one they keep company
    /// with is, where whatever directs them has them, or what the ledger has. Null when they are at home and not here, which
    /// the game works out, or nowhere at all.
    /// </summary>
    public Spot? Where(ActorId who) => WhereAt(who, TimeOf(who));

    /// <param name="who">Where they are, or whomever they keep company with.</param>
    /// <param name="moment">What time it is for whoever was asked about, who may still be being caught up.</param>
    private Spot? WhereAt(ActorId who, double moment)
    {
        if (here.TryGetValue(who, out Stay? stay)) return SpotOf(stay);
        Whereabouts? written = ledger.Line(who).Where;
        return written?.Kind switch
        {
            WhereKind.Company => WhereAt(written.With!.Value, moment),
            WhereKind.Directed => rules.Directed(who, written.Why!, moment),
            WhereKind.At => written.Spot,
            _ => null,
        };
    }

    /// <summary>Someone here as those who meet them know them, in the scene's coordinates.</summary>
    public Standing StandingOf(ActorId who) => StandingOf(here[who]);

    /// <summary>Someone here as walking knows them, in the scene's coordinates.</summary>
    public Walker WalkerOf(ActorId who) => StandingOf(who).Walker;

    /// <summary>A point of a place in the scene's coordinates, and one of the scene in a place's.</summary>
    public Vector3 InScene(string place, Vector3 point) => point + rules.SceneOffset(place);

    /// <inheritdoc cref="InScene"/>
    public Vector3 InPlace(string place, Vector3 point) => point - rules.SceneOffset(place);

    /// <summary>
    /// Puts the feet of someone here where walking says, in the scene's coordinates, upright and facing along a yaw. A game that
    /// pushes bodies lets the Engine move the transform and doesn't use this.
    /// </summary>
    public void Walk(ActorId who, Vector3 feet, float yaw)
    {
        Stay stay = here[who];
        Spot spot = new(stay.Place, feet, yaw);
        store.Set(stay.Actor.Entity, EngineComponentTypes.Transform, Pose(stay, spot, Vector3.Zero));
        Mark(stay);
    }

    /// <summary>
    /// Say so when someone here has walked over into another place that lies in one scene with theirs. It is only the place
    /// that changes: they stand where they stood, awake and in the middle of whatever they do.
    /// </summary>
    public void Enter(ActorId who, string place)
    {
        Stay stay = here[who];
        if (stay.Place == place) return;
        if (!rules.Together(stay.Place, place)) throw new ArgumentException($"Nobody walks from '{stay.Place}' to '{place}'. Send them.", nameof(place));
        // Set down in an outer place and found to be in an inner one, they haven't moved, so their spot is as exact as it was.
        if (StandsExactly(stay)) stay.Exact = stay.Exact with { Place = place, Feet = stay.Exact.Feet + (rules.SceneOffset(stay.Place) - rules.SceneOffset(place)) };
        stay.Place = place;
        Mark(stay);
    }

    /// <summary>
    /// Finds everyone here whose body is within reach of a point in the scene, but for those out of sight, from the place it
    /// is asked in and any that lies in one scene with it. They stand where they stood at the last <see cref="Step"/>, or when
    /// their mind was last carried out, or when <see cref="Moved"/> was last said of them.
    /// </summary>
    public void Near(string place, Vector3 at, float reach, Nearby into) => squares.Near(place, at, reach, rules, into.Found);

    /// <summary>Say so when someone here was moved in the middle of a step by anything but their mind, and it matters at once.</summary>
    public void Moved(ActorId who)
    {
        if (here.TryGetValue(who, out Stay? stay)) Mark(stay);
    }

    /// <summary>
    /// Say so when the scene's origin has moved: after the Engine has moved every transform, and
    /// <see cref="IRosterRules.SceneOffset"/> answers for the new one. Nobody has gone anywhere. A game that has a
    /// <see cref="Places.SceneOrigin"/> leaves all of it to that.
    /// </summary>
    public void OriginMoved()
    {
        foreach (Stay stay in here.Values) Mark(stay);
    }

    /// <summary>Notes where everyone stands in the places that are about to have another offset.</summary>
    internal void NoteWhereAllStand(Func<string, bool> moves)
    {
        stood.Clear();
        foreach (Stay stay in here.Values)
            if (moves(stay.Place)) stood.Add((stay, SpotOf(stay)));
    }

    /// <summary>Has each of them stand there again, by the offsets as they are now. None of them has been set down or stopped.</summary>
    /// <param name="by">How far the scene's coordinates have moved, for what the Engine keeps of a body that it pushes.</param>
    internal void StandAgain(Vector3 by)
    {
        foreach ((Stay stay, Spot at) in stood)
        {
            EntityId body = stay.Actor.Entity;
            Transform was = store.Get(body, EngineComponentTypes.Transform);
            Put(stay, at, was with { Translation = Pose(stay, at, rules.SceneOffset(at.Place)).Translation });
            if (store.TryGet(body, out CharacterMotion motion)) store.Set(body, EngineComponentTypes.CharacterMotion, motion.Rebased(by));
        }
        stood.Clear();
    }

    /// <summary>
    /// These belong in this place, so each of them comes once, along with whoever moved there, was left there or keeps
    /// company with someone there. Anyone the ledger has elsewhere stays there. Asking again does no harm. A place joined to
    /// this one counts as part of it, because its ground came too.
    /// <para>Someone last seen away from their usual spot, but in the place they belong to, is there again only if no time has
    /// passed or they can't get up. Otherwise they have gone about their day, and are where it says.</para>
    /// </summary>
    public void Belong(string place, IEnumerable<Placing> people)
    {
        foreach (Placing placing in people)
        {
            Line line = ledger.Line(ledger.Know(placing.Who));
            line.Home = placing.Home ?? placing.At.Place;
            if (here.ContainsKey(line.Id)) continue;
            Tidy(line);
            bool later = line.WorkedOut < Now;
            // Someone left lying may have got up since, wherever that was.
            if (later && line.Fate == Fate.Down) Visit(line.Id).Dispose();
            if (line.Where is null || later && line.Fate == Fate.Alive && line.Where is { Kind: WhereKind.At, Spot: Spot last } && ledger.InHome(line, last))
                Ask(line, placing.At, usual: true);
        }
        foreach (Line line in ledger.Lines)
            if (line.Where is { Kind: WhereKind.At, Spot: Spot at } && OnGroundOf(at.Place, place)) Ask(line, at);
        foreach (Line line in ledger.Lines)
            if (line.Where is { Kind: WhereKind.Company, With: ActorId leader } && Expected(leader) is Spot by && OnGroundOf(by.Place, place)) Ask(line, by);
    }

    /// <summary>
    /// Makes someone now, near here, and gives their number at once. They come at the next step after the ground there is
    /// ready, or wait in the ledger if that is nowhere near.
    /// </summary>
    public ActorId Make(ActorOrigin origin, Spot near)
    {
        ActorId id = ledger.MakeNew(origin);
        Line line = ledger.Line(id);
        line.Where = Whereabouts.At(near);
        Ask(line, near);
        return id;
    }

    public void Leave(ActorId who)
    {
        Cancel(who);
        if (!here.TryGetValue(who, out Stay? stay)) return;
        stay.Leaves = true;
        See(stay);
    }

    /// <summary>
    /// The ground of a place is going, and with it that of every place joined to it, so everyone still there at the next step
    /// leaves. That isn't so for anyone who was sent
    /// out of it, before or after this, or who keeps company with one who was. Those who keep company with someone come again
    /// wherever that one is.
    /// </summary>
    public void LeaveAll(string place)
    {
        foreach (Coming coming in comings)
            if (!coming.Over && OnGroundOf(coming.At.Place, place)) Cancel(coming.Line.Id);
        foreach (Stay stay in here.Values)
            if (OnGroundOf(stay.Place, place))
            {
                // The wider of two that are going is the one they would have to be out of.
                if (stay.Emptied is null || !OnGroundOf(place, stay.Emptied)) stay.Emptied = place;
                See(stay);
            }
    }

    public void Sleep(ActorId who) => Rest(who, true);

    /// <summary>Has someone here take part again, once the ground beneath them is ready.</summary>
    public void Wake(ActorId who) => Rest(who, false);

    /// <summary>
    /// Says where someone is from now on: at a spot anywhere, in someone's company, directed by something, out of the story,
    /// or at home again (null). It is so in the ledger at once, and their body follows at the next step.
    /// <para>Someone here who is sent to a spot whose ground is ready goes there whole, with everything they were doing, and so
    /// do all who keep them company. While that ground loads they wait where they stand, asleep. Someone who joins company
    /// here stays where they stand, unless that one is where nobody can walk from here (<see cref="IRosterRules.Together"/>).</para>
    /// </summary>
    public void Send(ActorId who, Whereabouts? to)
    {
        Line line = ledger.Line(who);
        if (line.Over) throw new InvalidOperationException($"{who} is gone for good.");
        for (ActorId? leader = to?.With; leader is ActorId next; leader = ledger.Line(next).Where?.With)
            if (next == who) throw new ArgumentException($"{who} can't keep company with someone who keeps company with them.", nameof(to));
        Cancel(who);
        line.Where = to;
        if (here.TryGetValue(who, out Stay? stay))
        {
            stay.Said = to?.Kind != WhereKind.Company;
            stay.Leaves = to?.Kind is not (WhereKind.At or WhereKind.Company);
            See(stay);
        }
        else if (to?.Spot is Spot spot) Ask(line, spot);
    }

    /// <summary>
    /// Clears a dead body away. One of many is forgotten with it, and someone in particular stays dead.
    /// </summary>
    public void ClearBody(ActorId who)
    {
        Line line = ledger.Line(who);
        if (line.Fate != Fate.Dead) throw new InvalidOperationException($"{who} isn't dead.");
        if (!line.Over) Finish(line, Parting.Cleared);
    }

    /// <summary>Clears the oldest bodies lying in a place and in those joined to it, until no more than this many are left.</summary>
    public void ClearOldest(string place, int keep)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(keep);
        Line[] bodies = [.. ledger.Lines.Where(line => line is { Fate: Fate.Dead, Over: false } && Where(line.Id) is Spot at && OnGroundOf(at.Place, place)).OrderBy(line => line.FateSince).ThenBy(line => line.Id)];
        for (int i = 0; i < bodies.Length - keep; i++) Finish(bodies[i], Parting.Cleared);
    }

    /// <summary>
    /// Takes someone out of the world for good, protected or not, and says why. It is no death, and nothing that follows a
    /// death follows it. Someone dead already stays dead, and their body is cleared.
    /// <para>It is for deliberate, out-of-play removal (such as a story step or clearing a forgotten herd), and is never the
    /// consequence of something in play.</para>
    /// </summary>
    public void Remove(ActorId who, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Line line = ledger.Line(who);
        if (line.Over) return;
        if (line.Fate == Fate.Dead)
        {
            Finish(line, Parting.Cleared);
            return;
        }
        ledger.Become(line, Fate.Removed, TimeOf(who));
        Finish(line, Parting.Removed);
        rules.Removed(who, reason);
    }

    /// <summary>
    /// Forgets a herd, as when the place it lives in is grown anew: it is as if nobody had ever met it. Everyone born to it is
    /// taken out of the world at once, wherever they are and whatever became of them, because the same numbers are given again.
    /// The next <see cref="Ledger.KnowHerd"/> has it whole. A herd that nobody knows stays as it is.
    /// <para>Say it between steps, and not while someone of the herd is being looked at or caught up. A <see cref="Herd"/> the
    /// game held on to isn't the one in the ledger any more: ask for it again. Whatever else the game has written down by one of
    /// their numbers, such as whose a thing is, means the new one from then on.</para>
    /// </summary>
    public void ForgetHerd(string key, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Line[] members = [.. ledger.Lines.Where(line => line.Origin.Kind == OriginKind.Born && line.Origin.Name == key)];
        foreach (Line line in members)
            if (StayOf(line.Id) is { Visits: > 0 } or { CatchingUp: not null }) throw new InvalidOperationException($"{line.Id} of the herd '{key}' is being looked at or caught up. Forget the herd after that.");
        // After a load the ledger may know its members and not yet the herd they are lost to.
        ledger.KnowHerd(key, 0);
        foreach (Line line in members)
        {
            // What the game does about one may have done for another.
            if (!ledger.Knows(line.Id)) continue;
            Remove(line.Id, reason);
            if (here.TryGetValue(line.Id, out Stay? stay)) Depart(stay, line.Fate == Fate.Removed ? Parting.Removed : Parting.Cleared);
        }
        ledger.ForgetHerd(key);
    }

    /// <summary>
    /// Sets several down at once, each at a spot that somebody has found room at, wherever they are now: whole, and with
    /// everything they were doing. Whoever is away comes. It is said between two steps, and none of it can be refused.
    /// </summary>
    internal void SetDown(IReadOnlyList<(ActorId Who, Spot At)> there)
    {
        // What was bound to them is told while all of them still stand where they stood.
        foreach ((ActorId who, Spot at) in there)
            if (here.TryGetValue(who, out Stay? stay) && Elsewhere(stay, at)) Ties.Tell(who, stay.Actor, Loosening.Moved);
        foreach ((ActorId who, Spot at) in there)
        {
            Line line = ledger.Line(who);
            Cancel(line.Id);
            if (!here.TryGetValue(line.Id, out Stay? stay))
            {
                stay = Open(line);
                stay.Visits++;
                WorkOut(stay);
                if (line.Over)
                {
                    End(stay);
                    continue;
                }
            }
            line.StoodSince = null;
            if (line.Where?.Kind != WhereKind.Company) line.Where = Whereabouts.At(at);
            if (stay.Presence == Presence.Away)
            {
                ComeIn(stay, at);
                continue;
            }
            (stay.Said, stay.Leaves) = (false, false);
            Stand(stay, at);
            Crossed(stay);
        }
    }

    /// <summary>
    /// Everyone here whose spot this is so of leaves at once, and not at the next step. It is said between two steps.
    /// </summary>
    internal void LeaveNow(Func<Spot, bool> where)
    {
        foreach (Stay stay in here.Values.ToArray())
            if (!stay.Gone && where(SpotOf(stay))) Depart(stay, Parting.Left);
    }

    /// <summary>Someone in company who has nowhere to stand leaves at once, still in it. False for anyone who isn't in company, who stays.</summary>
    internal bool LeaveOut(ActorId who)
    {
        if (ledger.Line(who).Where?.Kind != WhereKind.Company) return false;
        Cancel(who);
        if (here.TryGetValue(who, out Stay? stay)) Depart(stay, Parting.Left);
        return true;
    }

    /// <summary>
    /// Has someone who keeps company, and had no room by whomever they go with, try again at the next step. False once there is no
    /// more need to: they are with them, or keep nobody company any more.
    /// </summary>
    internal bool GoAfter(ActorId who)
    {
        if (!ledger.Knows(who) || ledger.Line(who) is not { Over: false, Where: { Kind: WhereKind.Company, With: ActorId leader } } line) return false;
        if (here.TryGetValue(who, out Stay? stay))
        {
            if (!here.TryGetValue(leader, out Stay? led) || SameGround(stay.Place, led.Place)) return false;
            See(stay);
        }
        // Whomever they go with may have had no room either, and then it is that one's turn first.
        else if (Expected(leader) is Spot by) Ask(line, by);
        return true;
    }

    /// <summary>Everyone alive who keeps company with someone, and whoever keeps company with those, here or away.</summary>
    internal void CompanyOf(ActorId leader, List<ActorId> into)
    {
        int from = into.Count;
        foreach (Line line in ledger.Lines)
            if (line is { Over: false, Fate: Fate.Alive or Fate.Down } && line.Where?.With == leader) into.Add(line.Id);
        for (int i = from, to = into.Count; i < to; i++) CompanyOf(into[i], into);
    }

    /// <summary>
    /// The room someone's body takes, wherever they are. Someone away is measured as they were last kept. They aren't caught up and
    /// nothing is kept, for whatever asks may still come to nothing.
    /// </summary>
    internal BodySize SizeOf(ActorId who)
    {
        if (here.TryGetValue(who, out Stay? stay) || visited.TryGetValue(who, out stay)) return SizeOf(stay);
        stay = Open(ledger.Line(who));
        try
        {
            return SizeOf(stay);
        }
        finally
        {
            visited.Remove(who);
            Drop(stay);
        }
    }

    /// <summary>Whether being set down at a spot takes someone away from where they stand. Whoever isn't here stands nowhere.</summary>
    internal bool IsElsewhere(ActorId who, in Spot spot) => !here.TryGetValue(who, out Stay? stay) || Elsewhere(stay, spot);

    /// <summary>Whether someone is on their feet somewhere, here or away.</summary>
    internal bool IsAbout(ActorId who) => ledger.Knows(who) && ledger.Line(who) is { Over: false, Fate: Fate.Alive } && Where(who) is not null;

    /// <summary>Whether someone goes wherever somebody else does.</summary>
    internal bool KeepsCompany(ActorId who) => ledger.Line(who).Where?.Kind == WhereKind.Company;

    internal bool IsReady(in Spot spot) => rules.GroundAt(spot) == Ground.Ready;

    /// <summary>
    /// Whether someone could stand at <paramref name="at"/> right now by the same ground and room check as coming into play,
    /// without changing any state.
    /// </summary>
    internal bool HasRoom(ActorId who, in Spot at)
    {
        if (!IsReady(at) || !ledger.Knows(who)) return false;
        Line line = ledger.Line(who);
        if (line.Over) return false;
        if (line.Fate == Fate.Dead) return true;
        return rules.Room(who, at, SizeOf(who)) is Spot stand && IsReady(stand);
    }

    /// <summary>Gives someone here another body, with their feet where they were.</summary>
    public void Reshape(ActorId who, Body body)
    {
        Stay stay = here[who];
        Spot spot = SpotOf(stay);
        Give(stay.Actor, body);
        Stand(stay, spot);
    }

    /// <summary>Puts someone here out of sight, such as indoors: nobody sees them, strikes them or walks into them.</summary>
    public void Hide(ActorId who, string why)
    {
        Stay stay = here[who];
        Give(stay.Actor, new OutOfSight(why));
        Mark(stay);
    }

    public void Show(ActorId who)
    {
        Stay stay = here[who];
        if (stay.Actor.Has<OutOfSight>()) stay.Actor.Remove<OutOfSight>();
        Mark(stay);
    }

    /// <summary>
    /// Between two steps of the game: whoever was asked to go goes, and whoever was asked to come and has ground to stand on
    /// comes. The time since the last step is time that everyone awake has lived through, so the game gives it to them before
    /// this and not after: whoever comes now has been caught up to the end of it.
    /// </summary>
    public void Step(double now)
    {
        using Timing timing = timedAs.Time();
        Lived(now);
        (due, seenTo) = (seenTo, due);
        foreach (Stay stay in seenTo) stay.Due = false;
        foreach (Stay stay in seenTo)
            if (stay is { Gone: false, Line.Over: true }) Depart(stay, stay.Line.Fate == Fate.Removed ? Parting.Removed : Parting.Cleared);
        // Moves come before leavings, so that a place can be left by those who go on and emptied of the rest in one step.
        foreach (Stay stay in seenTo)
            if (stay is { Gone: false, Leaves: false }) Go(stay);
        foreach (Stay stay in seenTo)
            if (!stay.Gone && (stay.Leaves || Emptying(stay) && !stay.Crossing)) Depart(stay, Parting.Left);
        foreach (Stay stay in seenTo)
            if (!stay.Gone) Settle(stay);
        seenTo.Clear();
        for (int i = 0, count = comings.Count; i < count; i++)
            if (comings[i] is { Over: false } coming && Come(coming) && !coming.Over) Cancel(coming.Line.Id);
        comings.RemoveAll(static coming => coming.Over);
        foreach (ActorId who in awake) Mark(here[who]);
    }

    /// <summary>
    /// Say so when play has come this far in the middle of a step and something is about to happen, so that it is written down
    /// with its own time. Everyone awake has lived through it, as with <see cref="Step"/>, so the game gives them the time
    /// first. Nobody comes or goes.
    /// </summary>
    public void Lived(double now)
    {
        // Now that play goes on they are seen, whether or not the game has said so.
        if (unplaced && now > Now) Place();
        MoveTo(now);
    }

    /// <summary>
    /// Time passes at once, as when the player sleeps or travels, up to here. Everyone here is told, awake or asleep, and
    /// caught up. It may be said any number of times on the way. Nobody has moved yet: say <see cref="Place"/> before anyone
    /// is seen again.
    /// </summary>
    public void Pass(double now)
    {
        foreach (ActorId who in awake) here[who].Line.WorkedOut = Now;
        MoveTo(now);
        unplaced = true;
        foreach (Stay stay in here.Values) WorkOut(stay);
    }

    /// <summary>
    /// The time that passed at once is over, or something has stopped it. The mind of everyone here may say where they would be
    /// by now, by all the time that has passed since they were last seen about.
    /// <para>Whoever was sent somewhere meanwhile gets there at the next <see cref="Step"/>. A game whose world can wait for
    /// the player says that too, with the same time, or whoever has just woken them isn't there to be seen.</para>
    /// </summary>
    public void Place()
    {
        unplaced = false;
        foreach (Stay stay in here.Values) SetWhereBy(stay);
    }

    /// <summary>Time jumps: <see cref="Pass"/> and <see cref="Place"/> in one.</summary>
    public void Jump(double now)
    {
        Pass(now);
        Place();
    }

    /// <summary>
    /// Says how far someone has got who is being caught up, before what happens to them at that moment. Whatever becomes of them
    /// from here on is written with it: a poison that brought them down on the second day did so then, though you come back on
    /// the tenth. Whoever hurts or heals them says no time. A game that never says this has everything happen when the stretch
    /// ends.
    /// </summary>
    /// <param name="who">Whom <see cref="IRosterRules.CatchUp"/> was called for.</param>
    /// <param name="moment">By the game's clock, within the stretch, and no earlier than was said before.</param>
    public void Reach(ActorId who, double moment)
    {
        if (StayOf(who) is not { CatchingUp: { } stretch } stay) throw new InvalidOperationException($"{who} isn't being caught up.");
        if (!(moment >= (stretch.Reached ?? stretch.From) && moment <= stretch.Until))
            throw new ArgumentOutOfRangeException(nameof(moment), $"{who} is being caught up from {stretch.Reached ?? stretch.From} to {stretch.Until}, not at {moment}.");
        stay.CatchingUp = stretch with { Reached = moment };
    }

    /// <summary>What time it is for someone: how far they have got while they are being caught up, and otherwise the game's clock.</summary>
    public double TimeOf(ActorId who) => StayOf(who)?.CatchingUp is { } stretch ? stretch.Reached ?? stretch.Until : Now;

    /// <summary>Since when someone took no part who is being caught up.</summary>
    internal double CaughtUpFrom(ActorId who) => StayOf(who)?.CatchingUp?.From ?? Now;

    /// <summary>Preserves or clears an away actor's time baseline so look-ahead across visits stays anchored to now.</summary>
    internal void KeepTime(ActorId who, bool keep) => ledger.Line(who).TimeKept = keep;

    private Stay? StayOf(ActorId who) => here.GetValueOrDefault(who) ?? visited.GetValueOrDefault(who);

    /// <summary>
    /// Someone's parts for a moment, wherever they are, caught up to now. For someone away they are made without a position,
    /// so no ground has to be loaded, and what changed is kept when the visit ends.
    /// </summary>
    public Visit Visit(ActorId who)
    {
        if (!here.TryGetValue(who, out Stay? stay) && !visited.TryGetValue(who, out stay)) stay = Open(ledger.Line(who));
        stay.Visits++;
        if (stay.Presence != Presence.Awake) WorkOut(stay);
        return new Visit(this, stay);
    }

    internal void End(Stay stay)
    {
        Line line = stay.Line;
        if (--stay.Visits > 0 || !visited.Remove(line.Id)) return;
        Keep(stay);
        Unmake(stay);
        // One of many who died where nobody knows, and whom the game didn't lay down anywhere, leaves no body to find.
        if (line is { Fate: Fate.Dead, Where: null, Over: false, Origin.OneOfMany: true }) Finish(line, Parting.Cleared);
    }

    /// <summary>
    /// What became of someone has changed. The dead lie where they are and take no more part, whomever they went with and
    /// wherever they were being sent.
    /// </summary>
    internal void Became(Line line)
    {
        Stay? stay = here.GetValueOrDefault(line.Id);
        if (line.Fate == Fate.Dead)
        {
            if (stay is not null)
            {
                (stay.Said, stay.Leaves) = (false, false);
                line.Where = Whereabouts.At(SpotOf(stay));
                Uncross(stay);
                See(stay);
            }
            else if (line.Where is { Kind: WhereKind.Company or WhereKind.Directed } && Where(line.Id) is Spot spot) line.Where = Whereabouts.At(spot);
        }
        if (stay is not null) Mark(stay);
    }

    internal void KeepEveryone()
    {
        foreach (Stay stay in here.Values) Keep(stay);
    }

    private void MoveTo(double now)
    {
        if (!(now >= Now)) throw new ArgumentOutOfRangeException(nameof(now), $"Time doesn't run back from {Now} to {now}.");
        Now = now;
    }

    private void Ask(Line line, Spot at, bool usual = false)
    {
        if (line.Over || here.ContainsKey(line.Id) || asked.ContainsKey(line.Id)) return;
        Coming coming = new(line, at, usual);
        asked.Add(line.Id, coming);
        comings.Add(coming);
    }

    private void Cancel(ActorId who)
    {
        if (asked.Remove(who, out Coming? coming)) coming.Over = true;
    }

    /// <summary>Has the next step look at someone here.</summary>
    private void See(Stay stay)
    {
        if (stay.Due) return;
        stay.Due = true;
        due.Add(stay);
    }

    private void Rest(ActorId who, bool rests)
    {
        if (!here.TryGetValue(who, out Stay? stay)) return;
        stay.Rests = rests;
        See(stay);
    }

    /// <summary>Who hears that somebody is gone for good, with whatever they have on them.</summary>
    internal Histories? Histories { get; set; }

    private void Ends(ActorId who, Parting parting, Spot? last) => Histories?.Ends(new(null, who), new(parting == Parting.Cleared ? Containers.Became.ClearedAway : Containers.Became.Removed), last);

    /// <summary>Writes that someone is gone for good. Their body, if they are here, goes at the next step.</summary>
    private void Finish(Line line, Parting parting)
    {
        Spot? last = Where(line.Id);
        Cancel(line.Id);
        line.Over = true;
        TellAway(line, parting == Parting.Cleared ? Loosening.Cleared : Loosening.Removed);
        if (!here.ContainsKey(line.Id)) Ends(line.Id, parting, last);
        ledger.DropKept(line);
        line.Where = parting == Parting.Cleared ? Whereabouts.Cleared : null;
        (line.WorkedOut, line.HereUntil, line.StoodSince) = (null, null, null);
        if (here.TryGetValue(line.Id, out Stay? stay)) See(stay);
        else if (line.Origin.OneOfMany) ledger.Forget(line.Id, last);
    }

    /// <summary>Takes someone here to where they were sent, whole, or to whomever they keep company with.</summary>
    private void Go(Stay stay)
    {
        if (stay.Line.Where is { Kind: WhereKind.Company, With: ActorId leader })
        {
            if (!here.TryGetValue(leader, out Stay? led)) Crossed(stay);
            else if (led.Crossing) Cross(stay);
            // They can walk to anyone on the same ground, over any edge there is on the way.
            else if (SameGround(stay.Place, led.Place)) Crossed(stay);
            else Arrive(stay, SpotOf(led));
            return;
        }
        if (!stay.Said || stay.Line.Where?.Spot is not Spot spot) return;
        switch (rules.GroundAt(spot))
        {
            case Ground.Loading:
                Cross(stay);
                See(stay);
                break;
            case Ground.Elsewhere:
                stay.Leaves = true;
                break;
            default:
                Arrive(stay, spot);
                break;
        }
    }

    /// <summary>Has someone and their company wait where they stand, with all their parts, for the ground they were sent to.</summary>
    private void Cross(Stay stay)
    {
        if (stay.Crossing) return;
        stay.Crossing = true;
        if (stay.Presence == Presence.Awake) FallAsleep(stay);
        else stay.Rests ??= true;
        foreach (Stay other in here.Values)
            if (other.Line.Where?.With == stay.Line.Id) Cross(other);
    }

    private void Arrive(Stay stay, in Spot near)
    {
        ActorId who = stay.Line.Id;
        bool carried = Elsewhere(stay, near);
        Spot? stand = stay.Line.Fate == Fate.Dead ? near : rules.Room(who, near, SizeOf(stay));
        if (stand is Spot spot)
        {
            stay.Said = false;
            if (carried) Ties.Tell(who, stay.Actor, Loosening.Moved);
            Stand(stay, spot);
        }
        else
        {
            carried = false;
            // They stand where they stood, and the ledger says so, unless that ground is going: then they are on their way.
            if (stay.Said && !Emptying(stay)) (stay.Said, stay.Line.Where) = (false, Whereabouts.At(SpotOf(stay)));
            rules.NoRoom(who);
        }
        Crossed(stay);
        foreach (Stay other in here.Values)
            if (other.Line.Where?.With == who)
                if (carried) Arrive(other, SpotOf(stay));
                else Crossed(other);
    }

    /// <summary>
    /// Whether being set down at a spot takes someone away from where they stand, which no edge between places decides. Sent to
    /// where they stand already, they stay, though they may be moved a little to make room.
    /// </summary>
    private bool Elsewhere(Stay stay, in Spot spot) => !SameGround(stay.Place, spot.Place) || Vector3.Distance(InScene(spot.Place, spot.Feet), StandingOf(stay).Feet) > MakesRoom;

    /// <summary>Whether somebody here is on the same ground as someone else, or that one isn't here at all.</summary>
    internal bool OnOneGround(ActorId who, ActorId other) => !here.TryGetValue(other, out Stay? stay) || SameGround(here[who].Place, stay.Place);

    internal bool SameGround(string place, string other) => place == other || rules.Together(place, other);

    private bool OnGroundOf(string place, string around) => rules.OnGroundOf(place, around);

    private bool Emptying(Stay stay) => stay.Emptied is string going && OnGroundOf(stay.Place, going);

    internal bool Within(string place, string around) => rules.Within(place, around);

    /// <summary>Whoever waited for ground waits no longer, and takes part again unless they were asleep before.</summary>
    private void Crossed(Stay stay)
    {
        if (!stay.Crossing) return;
        stay.Crossing = false;
        stay.Rests ??= false;
        See(stay);
    }

    /// <summary>Someone isn't going on after all, so neither are those who waited to go with them.</summary>
    private void Uncross(Stay stay)
    {
        Crossed(stay);
        foreach (Stay other in here.Values)
            if (other.Crossing && other.Line.Where?.With == stay.Line.Id) Uncross(other);
    }

    /// <summary>Has someone here fall asleep, wake or lie still.</summary>
    private void Settle(Stay stay)
    {
        if (stay.Crossing) return;
        stay.Emptied = null;
        if (stay.Line.Fate == Fate.Dead)
        {
            stay.Rests = null;
            if (stay.Presence == Presence.Awake) PutToRest(stay);
            return;
        }
        if (stay.Rests == false && stay.Presence == Presence.Asleep)
        {
            if (rules.GroundAt(SpotOf(stay)) != Ground.Ready)
            {
                See(stay);
                return;
            }
            WorkOut(stay);
            SetWhereBy(stay);
            if (stay.Line.Fate is Fate.Dead or Fate.Removed) return;
            // Their day has taken them where nobody can stand yet: they go on asleep, and wake there.
            if (stay.Said && stay.Line.Where?.Spot is Spot to && rules.GroundAt(to) != Ground.Ready) return;
            stay.Presence = Presence.Awake;
            awake.Add(stay.Line.Id);
        }
        else if (stay.Rests == true && stay.Presence == Presence.Awake)
        {
            FallAsleep(stay);
        }
        stay.Rests = null;
    }

    /// <summary>Has someone come, or finds that they can't. False while they wait for the ground.</summary>
    private bool Come(Coming coming)
    {
        Line line = coming.Line;
        // Whoever keeps company comes wherever that one is by now, and not without them.
        if (line.Where is { Kind: WhereKind.Company, With: ActorId leader })
        {
            if (Expected(leader) is not Spot with) return true;
            coming.At = with;
        }
        switch (rules.GroundAt(coming.At))
        {
            case Ground.Loading: return false;
            case Ground.Elsewhere: return true;
        }
        Stay stay = Open(line);
        stay.Visits++;
        double elapsed = WorkOut(stay);
        // The game may have sent them on, or taken them out of the world, as it caught them up.
        if (coming.Over)
        {
            End(stay);
            return true;
        }
        // Someone who hadn't been set where their day had taken them is taken there by all of that time. If no more has passed,
        // it still goes on, as in a night that was saved halfway.
        if (elapsed > 0 && line.StoodSince is double stood) elapsed = Now - stood;
        if (coming.Usual || elapsed > 0) line.StoodSince = null;
        else if (line.StoodSince is not null) unplaced = true;
        if (!coming.Usual && WhereBy(stay, coming.At, elapsed) is Spot by)
        {
            coming.At = by;
            if (rules.GroundAt(by) is Ground there and not Ground.Ready)
            {
                // Their day has taken them where nobody can stand yet, so that is where they come, or are when nobody looks.
                line.Where = Whereabouts.At(by);
                End(stay);
                return there == Ground.Elsewhere;
            }
        }
        Spot? stand = line.Fate == Fate.Dead ? coming.At : rules.Room(line.Id, coming.At, SizeOf(stay));
        if (stand is null)
        {
            End(stay);
            if (line.Origin.Kind == OriginKind.Made && !line.Came)
            {
                Histories?.Ends(new(null, line.Id), new(Containers.Became.NeverCame));
                ledger.Forget(line.Id, null);
            }
            rules.NoRoom(line.Id);
            return true;
        }
        ComeIn(stay, stand.Value);
        return true;
    }

    /// <summary>Someone who was opened is here from now on, and stands at this spot.</summary>
    private void ComeIn(Stay stay, in Spot spot)
    {
        Line line = stay.Line;
        stay.Visits--;
        visited.Remove(line.Id);
        here.Add(line.Id, stay);
        line.Came = true;
        line.TimeKept = false;
        stay.Presence = line.Fate == Fate.Dead ? Presence.Asleep : Presence.Awake;
        Stand(stay, spot);
        if (stay.Presence == Presence.Awake) awake.Add(line.Id);
        rules.Came(line.Id, stay.Actor);
    }

    private void SetWhereBy(Stay stay)
    {
        if (stay.Line.StoodSince is not double since) return;
        stay.Line.StoodSince = null;
        Spot spot = SpotOf(stay);
        if (WhereBy(stay, spot, Now - since) is not Spot by) return;
        if (!SameGround(by.Place, stay.Place) || rules.GroundAt(by) != Ground.Ready) Send(stay.Line.Id, Whereabouts.At(by));
        else if (rules.Room(stay.Line.Id, by, SizeOf(stay)) is Spot stand)
        {
            if (Elsewhere(stay, by)) Ties.Tell(stay.Line.Id, stay.Actor, Loosening.Moved);
            Stand(stay, stand);
        }
        else rules.NoRoom(stay.Line.Id);
    }

    /// <summary>Works someone out to now, and answers how long that was.</summary>
    private double WorkOut(Stay stay)
    {
        Line line = stay.Line;
        if (line.WorkedOut is not double since || since >= Now || line.Fate is Fate.Dead or Fate.Removed) return 0;
        // Written first, so that whatever catching up does to them doesn't catch them up again.
        double from = since;
        double? until = line.HereUntil;
        (line.WorkedOut, line.HereUntil) = (Now, null);
        if (stay.Presence != Presence.Away) (until, line.StoodSince) = (Now, line.StoodSince ?? since);
        if (until > from)
        {
            CatchUp(stay, from, until.Value, isHere: true);
            from = until.Value;
        }
        if (Now > from && line.Fate is not (Fate.Dead or Fate.Removed)) CatchUp(stay, from, Now, isHere: false);
        return Now - since;
    }

    private void CatchUp(Stay stay, double from, double until, bool isHere)
    {
        using Timing timing = catchingUp.Time();
        stay.CatchingUp = (from, until, null);
        try
        {
            rules.CatchUp(stay.Line.Id, stay.Actor, new Lapse(until - from, until, isHere));
        }
        finally
        {
            stay.CatchingUp = null;
        }
    }

    /// <summary>Where someone's own day has taken them. Those who keep company with someone are where that one is.</summary>
    private Spot? WhereBy(Stay stay, in Spot last, double elapsed) =>
        elapsed > 0 && stay.Line.Fate == Fate.Alive && stay.Line.Where?.Kind != WhereKind.Company && stay.Actor.TryGet(out IMind? mind) ? mind.WhereBy(last, elapsed, Now) : null;

    private Stay Open(Line line)
    {
        if (line.Fate == Fate.Removed) throw new InvalidOperationException($"{line.Id} is gone for good.");
        return OpenAsKept(line);
    }

    /// <summary>
    /// Has whatever is still bound to someone who is away told that they are gone for good. They are read as they left, and not
    /// worked out up to now: nothing more becomes of them.
    /// </summary>
    private void TellAway(Line line, Loosening why)
    {
        if (here.ContainsKey(line.Id) || Ties.Of(line.Id).Count == 0) return;
        bool lookedAt = visited.TryGetValue(line.Id, out Stay? stay);
        stay ??= OpenAsKept(line);
        stay.Visits++;
        try
        {
            Ties.Tell(line.Id, stay.Actor, why);
        }
        finally
        {
            stay.Visits--;
            if (!lookedAt)
            {
                visited.Remove(line.Id);
                Drop(stay);
            }
        }
    }

    private Stay OpenAsKept(Line line)
    {
        Stay stay = new(line, new Actor(store, store.Create()));
        try
        {
            ledger.Make(line, stay.Actor);
        }
        catch
        {
            store.Destroy(stay.Actor.Entity);
            throw;
        }
        // Whether they are down is in the ledger, and so in a save, and nowhere else.
        if (stay.Actor.TryGet(out Doing? doing)) doing.Follows(line);
        visited.Add(line.Id, stay);
        return stay;
    }

    private void Depart(Stay stay, Parting parting)
    {
        Line line = stay.Line;
        Ties.Tell(line.Id, stay.Actor, parting switch { Parting.Cleared => Loosening.Cleared, Parting.Removed => Loosening.Removed, _ => Loosening.Left });
        rules.Going(line.Id, stay.Actor, parting);
        Keep(stay);
        Spot last = SpotOf(stay);
        stay.Gone = true;
        here.Remove(line.Id);
        awake.Remove(line.Id);
        squares.Drop(stay.Mark);
        Uncross(stay);
        Unmake(stay);
        // What the game has taken from them while they went is somewhere else by now.
        if (parting is Parting.Cleared or Parting.Removed) Ends(line.Id, parting, last);
        if (line is { Over: true, Origin.OneOfMany: true }) ledger.Forget(line.Id, last);
    }

    private void FallAsleep(Stay stay)
    {
        Ties.Tell(stay.Line.Id, stay.Actor, Loosening.Asleep);
        rules.Going(stay.Line.Id, stay.Actor, Parting.Asleep);
        PutToRest(stay);
    }

    private void PutToRest(Stay stay)
    {
        stay.Line.WorkedOut = Now;
        stay.Presence = Presence.Asleep;
        awake.Remove(stay.Line.Id);
    }

    /// <summary>Reads out what has changed about someone, and where they are if that is worth a line.</summary>
    private void Keep(Stay stay)
    {
        Line line = stay.Line;
        if (line.Over) return;
        ledger.Keep(line, stay.Actor);
        if (stay.Presence != Presence.Asleep) line.WorkedOut = Now;
        if (stay.Presence == Presence.Away) return;
        line.HereUntil = line.WorkedOut < Now ? Now : null;
        if (stay.Said || line.Where?.Kind == WhereKind.Company) return;
        Spot at = SpotOf(stay);
        line.Where = line.Marked || !ledger.InHome(line, at) ? Whereabouts.At(at) : null;
    }

    private void Unmake(Stay stay)
    {
        Tidy(stay.Line);
        Drop(stay);
    }

    private void Drop(Stay stay)
    {
        ledger.Unmake(stay.Line, stay.Actor);
        store.Destroy(stay.Actor.Entity);
    }

    /// <summary>Someone away about whom nothing is left is worked out afresh next time, in this game as after a save.</summary>
    private void Tidy(Line line)
    {
        if (!ledger.Changed(line) && !line.Over) (line.Where, line.WorkedOut, line.HereUntil, line.StoodSince) = (null, null, null, null);
    }

    private Spot? Expected(ActorId who) => asked.TryGetValue(who, out Coming? coming) ? coming.At : here.TryGetValue(who, out Stay? stay) ? SpotOf(stay) : null;

    private void Stand(Stay stay, in Spot spot)
    {
        stay.Place = spot.Place;
        Put(stay, spot, Pose(stay, spot, rules.SceneOffset(spot.Place)));
        Mark(stay);
        rules.Placed(stay.Line.Id, stay.Actor, spot);
    }

    private void Put(Stay stay, in Spot spot, in Transform transform)
    {
        store.Set(stay.Actor.Entity, EngineComponentTypes.Transform, transform);
        (stay.Exact, stay.ExactAs, stay.ExactMiddle) = (spot, transform, BodyOf(stay.Actor)?.Middle ?? 0);
    }

    private static Transform Pose(Stay stay, in Spot spot, Vector3 offset) =>
        new(spot.Feet + offset + Vector3.Transform(Vector3.UnitY * (BodyOf(stay.Actor)?.Middle ?? 0), spot.Turn), spot.Turn, Vector3.One);

    /// <summary>Writes where someone here stands for those who look about.</summary>
    private void Mark(Stay stay) => stay.Mark = squares.Put(stay.Mark, StandingOf(stay), stay.Line.Fate == Fate.Removed || stay.Actor.Has<OutOfSight>());

    private Standing StandingOf(Stay stay)
    {
        Transform transform = store.Get(stay.Actor.Entity, EngineComponentTypes.Transform);
        Body? body = BodyOf(stay.Actor);
        return new Standing(stay.Line.Id, Feet(transform, body), Facing.Yaw(Vector3.Transform(-Vector3.UnitZ, transform.Rotation)), body?.Size ?? default, stay.Line.Fate, stay.Place);
    }

    private Spot SpotOf(Stay stay)
    {
        if (StandsExactly(stay)) return stay.Exact;
        Transform transform = store.Get(stay.Actor.Entity, EngineComponentTypes.Transform);
        return new Spot(stay.Place, Feet(transform, BodyOf(stay.Actor)) - rules.SceneOffset(stay.Place), transform.Rotation);
    }

    /// <summary>Whether nothing has moved someone since they were put where they stand.</summary>
    private bool StandsExactly(Stay stay) =>
        stay.Exact.Place == stay.Place && stay.ExactAs == store.Get(stay.Actor.Entity, EngineComponentTypes.Transform) && stay.ExactMiddle == (BodyOf(stay.Actor)?.Middle ?? 0);

    private static void Give<T>(Actor actor, T part) where T : class
    {
        if (actor.Has<T>()) actor.Replace(part);
        else actor.Add(part);
    }

    private static Body? BodyOf(Actor actor) => actor.TryGet(out Body? body) ? body : null;
    private static BodySize SizeOf(Stay stay) => BodyOf(stay.Actor)?.Size ?? default;
    private static Vector3 Feet(in Transform transform, Body? body) => transform.Translation - Vector3.Transform(Vector3.UnitY * (body?.Middle ?? 0), transform.Rotation);

    /// <summary>Someone whose parts are made: here, or visited for a moment.</summary>
    internal sealed class Stay(Line line, Actor actor)
    {
        internal Line Line { get; } = line;
        internal Actor Actor { get; } = actor;
        internal Presence Presence { get; set; }
        internal string Place { get; set; } = "";
        internal int Visits { get; set; }

        /// <summary>The stretch they are being caught up with, and how far the game says they have got in it.</summary>
        internal (double From, double Until, double? Reached)? CatchingUp { get; set; }

        /// <summary>Where they are written among those who stand about, once they are here.</summary>
        internal int Mark { get; set; } = -1;

        /// <summary>
        /// The spot they were last put at, and the transform and the middle of the body that went with it. While those are so,
        /// they are exactly there: the scene's coordinates are rounded where its origin is far off, and this isn't.
        /// </summary>
        internal Spot Exact { get; set; }
        internal Transform ExactAs { get; set; }
        internal float ExactMiddle { get; set; }

        /// <summary>Whether the next step is to look at them, and whether they have left since they were asked for something.</summary>
        internal bool Due { get; set; }
        internal bool Gone { get; set; }

        /// <summary>Whether the ledger already says where they are to be, and their body hasn't followed yet.</summary>
        internal bool Said { get; set; }

        /// <summary>Whether they themselves are to leave, and the place whose ground is going, if they stand in one.</summary>
        internal bool Leaves { get; set; }
        internal string? Emptied { get; set; }

        /// <summary>Whether they are to fall asleep or to wake; null when neither was asked.</summary>
        internal bool? Rests { get; set; }

        /// <summary>Whether they wait, asleep and whole, for the ground they are going to.</summary>
        internal bool Crossing { get; set; }
    }

    private sealed class Coming(Line line, Spot at, bool usual)
    {
        internal Line Line { get; } = line;
        internal Spot At { get; set; } = at;

        /// <summary>Whether the game has said that this is where they would be now.</summary>
        internal bool Usual { get; } = usual;
        internal bool Over { get; set; }
    }
}

/// <summary>Someone's parts for a moment. Dispose of it when done, so that what changed about someone away is kept.</summary>
public readonly struct Visit : IDisposable
{
    private readonly Roster roster;
    private readonly Roster.Stay stay;

    internal Visit(Roster roster, Roster.Stay stay) => (this.roster, this.stay) = (roster, stay);

    public Actor Actor => stay.Actor;

    /// <summary>Whether they are really here, with a position, and not only looked up.</summary>
    public bool Here => stay.Presence != Presence.Away;

    public void Dispose() => roster.End(stay);
}
