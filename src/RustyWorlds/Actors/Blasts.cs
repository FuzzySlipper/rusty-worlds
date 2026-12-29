using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Between;
using RustyWorlds.Developing;

namespace RustyWorlds.Actors;

/// <summary>
/// Everything that goes off, and everything that burns until it does. The game says where, how far, how hard and whose. This says whom it meets, how much of it reaches each
/// of them past the walls as they stood, and which way they are pushed. From there it goes the same nine steps as a blow. <see cref="Strikes.Step"/> moves all of it on.
/// </summary>
public sealed class Blasts
{
    /// <summary>What burns goes on in steps of its own, so that it lands in the same spot however long the game's are.</summary>
    internal const float Tick = 1 / 120f;

    /// <summary>How far off what it lies against a blast looks out from, in metres, and how far short of a thing's own skin a look ends.</summary>
    private const float Out = .15f, Short = .02f;

    /// <summary>How far past a wall that lets some of it through a look goes on, and how many it goes through at most.</summary>
    private const float PastFace = .005f;
    private const int MostThrough = 8;

    /// <summary>What hits a floor more slowly than this rolls on and doesn't bounce, in metres a second. How level a floor is, and how near to it something lies on it.</summary>
    private const float Rolls = .6f, Level = .6f, OnIt = .01f;

    /// <summary>How fast something turns at most as it flies, in radians a second.</summary>
    private const float Spins = 16;

    /// <summary>How far ahead of whoever throws something it leaves their hand, in metres, and how high they hold it, as a share of their height.</summary>
    private const float Ahead = .4f, HeldAt = .7f;

    /// <summary>Every so many of its steps it is asked who is near something that burns.</summary>
    private const int Asks = 12;

    private static readonly Part timedAs = new("blasts");

    private readonly Strikes strikes;
    private readonly IBlastRules rules;
    private readonly List<Lit> lit = [];
    private readonly Queue<Burst> due = new();
    private readonly List<BurstMet> met = [];
    private readonly List<Breakable> things = [];
    private readonly Nearby near = new(), warned = new();
    // Who has been told of a fuse. A set is used again for a later one, so that telling many takes no new memory.
    private readonly Stack<HashSet<ActorId>> spare = new();
    private readonly List<(IMind Mind, News News)> hear = [];
    private float owed;
    private uint numbers, ticks;
    // Which of what burns the step has come to, and how many of them it goes through. What is set off meanwhile comes after those.
    private int turn, until;
    private bool goes;

    /// <param name="strikes">What it hits by, and what moves it on. It has one of these at most.</param>
    /// <param name="rules">What the game decides.</param>
    public Blasts(Strikes strikes, IBlastRules rules)
    {
        ArgumentNullException.ThrowIfNull(strikes);
        ArgumentNullException.ThrowIfNull(rules);
        (this.strikes, this.rules) = (strikes, rules);
        strikes.Has(this);
    }

    private Roster Roster => strikes.Roster;

    /// <summary>Everything that burns and hasn't gone off yet.</summary>
    public ReadOnlySpan<Lit> Lit => CollectionsMarshal.AsSpan(lit);

    /// <summary>The last one that went off, and whom and what it reached, for whoever works on the game. How many there have been.</summary>
    public Burst? Last { get; private set; }
    public ReadOnlySpan<BurstMet> LastMet => CollectionsMarshal.AsSpan(met);
    public int Count { get; private set; }

    /// <summary>Where in the scene the last one was when it went off.</summary>
    internal Vector3 LastMiddle { get; private set; }

    /// <summary>
    /// It goes off, at once. If another is just doing so, this one follows when that is over.
    /// </summary>
    public void GoesOff(in Burst blast)
    {
        ArgumentNullException.ThrowIfNull(blast.Of);
        due.Enqueue(blast);
        if (goes) return;
        goes = true;
        try
        {
            while (due.TryDequeue(out Burst next)) Goes(next);
        }
        finally
        {
            goes = false;
            due.Clear();
        }
    }

    /// <summary>Something begins to burn where it lies, as a barrel does near a fire. One thing burns once: if it does already, the answer is no.</summary>
    public bool Lights(in Lit one)
    {
        ArgumentNullException.ThrowIfNull(one.Of);
        if (one.Thing is Breakable thing && Burning(thing, one.Place) >= 0) return false;
        lit.Add(one with { Number = ++numbers, Told = null });
        return true;
    }

    /// <summary>Somebody lights one in their hand. It burns from now on, and goes off there if they keep it too long. No, if they have one in it already, or aren't here.</summary>
    public bool Lights(ActorId who, Charge of)
    {
        ArgumentNullException.ThrowIfNull(of);
        if (InHandOf(who) >= 0 || Roster.PresenceOf(who) == Presence.Away || strikes.Ledger.FateOf(who) != Fate.Alive) return false;
        Standing own = Roster.StandingOf(who);
        return Lights(new Lit(of, own.Place, Roster.InPlace(own.Place, Hand(own, of, Walking.Facing.Forward(own.Yaw), HeldAt)), who) { Holder = who });
    }

    /// <summary>What a save keeps of all that burns.</summary>
    public LitState[] Save() => [.. lit.Select(static one => new LitState(one.Of.Name, one.Place, one.At, one.Going, one.Turn, one.Fuse, one.By, one.Holder, one.Thing, one.Deed))];

    /// <summary>
    /// Has burn what a save has, and nothing else. Returns the names of any saved charges that <paramref name="named"/> no longer knows,
    /// which are dropped. A <see cref="LitState.By"/> whom the ledger has forgotten or who isn't here yet is kept.
    /// </summary>
    /// <param name="saved">What <see cref="Save"/> gave.</param>
    /// <param name="named">What the game calls so, or null when that name isn't known any more.</param>
    public IReadOnlyList<string> Restore(IEnumerable<LitState> saved, Func<string, Charge?> named)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(named);
        while (lit.Count > 0) PutsOut(lit.Count - 1);
        owed = 0;
        List<string>? dropped = null;
        foreach (LitState one in saved)
        {
            if (named(one.Of) is not Charge charge)
            {
                (dropped ??= []).Add(one.Of);
                continue;
            }
            lit.Add(new Lit(charge, one.Place, one.At, one.By) { Number = ++numbers, Going = one.Going, Turn = one.Turn, Fuse = one.Fuse, Holder = one.Holder, Thing = one.Thing, Deed = one.Deed });
        }
        return dropped ?? (IReadOnlyList<string>)[];
    }

    /// <summary>It leaves their hand: the one that they have lit already, with what is left of its fuse, or a new one.</summary>
    internal void Thrown(ActorId who, in Standing own, Attack attack, Vector3 aim)
    {
        Charge of = attack.Throws!;
        int held = InHandOf(who);
        Vector3 across = Vector3.Cross(aim, Vector3.UnitY), up = across.LengthSquared() < .0001f ? default : Vector3.Cross(Vector3.Normalize(across), aim);
        Lit one = (held >= 0 ? lit[held] : new Lit(of, own.Place, default, who) { Number = ++numbers }) with
        {
            Place = own.Place, At = Roster.InPlace(own.Place, Hand(own, of, aim, attack.Starts)), Going = aim * attack.Speed + up * attack.Lift, Holder = null, Deed = attack.Deed,
        };
        if (held >= 0) lit[held] = one;
        else lit.Add(one);
    }

    /// <summary>It burns no longer. The step may be going through them just now, and goes on with the one that it had come to.</summary>
    private void PutsOut(int which)
    {
        if (lit[which].Told is { } told)
        {
            told.Clear();
            spare.Push(told);
        }
        lit.RemoveAt(which);
        if (which < turn) turn--;
        if (which < until) until--;
    }

    private int Burning(in Breakable thing, string place)
    {
        for (int i = 0; i < lit.Count; i++) if (lit[i].Thing?.Key == thing.Key && lit[i].Place == place) return i;
        return -1;
    }

    private int InHandOf(ActorId who) => lit.FindIndex(one => one.Holder == who);

    /// <summary>Where something is that they hold out. It is never behind a wall that they stand close to.</summary>
    private Vector3 Hand(in Standing own, Charge of, Vector3 way, float high)
    {
        Vector3 from = own.Feet + Vector3.UnitY * (own.Body.Height * high);
        return from + way * MathF.Max(0, MathF.Min(Ahead, strikes.Barriers.Clear(of.With.As, from, from + way * (Ahead + of.Radius)) - of.Radius));
    }

    internal void Step(float seconds)
    {
        if (lit.Count == 0)
        {
            owed = 0;
            return;
        }
        using Timing timing = timedAs.Time();
        // Sixtieths don't add up to a whole number of steps to the last digit.
        for (owed += seconds; owed > Tick * .99f; owed -= Tick)
        {
            bool asks = ++ticks % Asks == 0;
            // What is set off in this step burns from the next one on.
            for ((turn, until) = (0, lit.Count); turn < until;)
            {
                Lit one = Moves(lit[turn]);
                if (one.Fuse > Tick / 2)
                {
                    lit[turn++] = asks ? Warns(one) : one;
                    // Whoever hears of it may do something about it at once.
                    if (asks) foreach ((IMind mind, News news) in hear) mind.Told(news);
                    continue;
                }
                PutsOut(turn);
                GoesOff(new Burst(one.Of, one.Place, one.At, one.By) { Thing = one.Thing, Deed = one.Deed });
            }
        }
    }

    // How it flies.

    private Lit Moves(Lit one)
    {
        one = one with { Fuse = one.Fuse - Tick };
        if (one.Thing is not null) return one;
        if (one.Holder is ActorId holder)
        {
            if (Roster.PresenceOf(holder) != Presence.Away && Roster.StandingOf(holder) is { Fate: Fate.Alive } own)
                return one with { Place = own.Place, At = Roster.InPlace(own.Place, Hand(own, one.Of, Walking.Facing.Forward(own.Yaw), HeldAt)) };
            one = one with { Holder = null };
        }
        // What it would fall on nobody knows yet, so it stays where it is.
        if (!Roster.IsReady(new Spot(one.Place, one.At))) return one;
        Charge of = one.Of;
        Vector3 at = Roster.InScene(one.Place, one.At), going = one.Going - Vector3.UnitY * (of.Falls * Tick);
        if (Touches(of, ref at, going, out Vector3 floor))
        {
            if (Vector3.Dot(going, floor) < -Rolls) going = Bounced(of, going, floor);
            else
            {
                going -= floor * Vector3.Dot(going, floor);
                float fast = going.Length();
                going = fast <= of.Slows * Tick ? default : going * (1 - of.Slows * Tick / fast);
            }
        }
        float far = going.Length() * Tick;
        if (far <= 0) return one with { Going = default, At = Roster.InPlace(one.Place, at) };
        Vector3 way = going / (far / Tick), to = at + way * (far + of.Radius);
        Vector3? off = null;
        float free = strikes.Barriers.Clear(of.With.As, at, to, out SpatialHit wall);
        if (wall.Present) off = wall.Normal.LengthSquared() > .5f ? Vector3.Normalize(wall.Normal) : -way;
        if (rules.Bumps(one, at, to) is Bump bump && bump.After < free) (free, off) = (bump.After, bump.Normal);
        if (off is Vector3 normal)
        {
            // Its skin touches before its middle is there, and the sooner the more it comes at a slant.
            float straight = MathF.Max(.0001f, -Vector3.Dot(way, normal)), touches = free - of.Radius / straight;
            if (touches <= far)
            {
                far = MathF.Max(0, touches);
                going = Bounced(of, going, normal);
            }
        }
        return one with { Going = going, At = Roster.InPlace(one.Place, at + way * far), Turn = Turned(one, going) };
    }

    private static Vector3 Bounced(Charge of, Vector3 going, Vector3 normal)
    {
        float into = Vector3.Dot(going, normal);
        return into >= 0 ? going : (going - normal * into) * of.Slides - normal * (into * of.Bounces);
    }

    /// <summary>
    /// Whether its skin touches a floor below it, as it does while it lies or rolls there. Then it is set down on that. A line ahead alone wouldn't find a floor that it comes
    /// down to at a slant before its middle is almost there.
    /// </summary>
    private bool Touches(Charge of, ref Vector3 at, Vector3 going, out Vector3 floor)
    {
        floor = Vector3.UnitY;
        strikes.Barriers.Clear(of.With.As, at, at - Vector3.UnitY * ((of.Radius + OnIt) / Level), out SpatialHit met);
        if (!met.Present || met.StartSolid || met.Normal.Y < Level) return false;
        floor = Vector3.Normalize(met.Normal);
        float high = Vector3.Dot(at - met.Point, floor);
        if (high > of.Radius + OnIt || Vector3.Dot(going, floor) > OnIt) return false;
        at += floor * (of.Radius - high);
        return true;
    }

    private static Quaternion Turned(in Lit one, Vector3 going)
    {
        Vector3 axis = new(going.Z, 0, -going.X);
        float across = axis.Length();
        return across < .01f ? one.Turn : Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis / across, MathF.Min(Spins, across / one.Of.Radius) * Tick) * one.Turn);
    }

    /// <summary>Who is to hear of it: everybody whom it would reach, once each, and not whoever holds it. What they make of it is up to their minds.</summary>
    private Lit Warns(in Lit one)
    {
        Burst blast = new(one.Of, one.Place, one.At, one.By) { Thing = one.Thing, Deed = one.Deed };
        Vector3 at = Roster.InScene(one.Place, one.At);
        HashSet<ActorId>? told = one.Told;
        hear.Clear();
        Roster.Near(one.Place, at, one.Of.With.Reach, warned);
        foreach (Standing standing in warned.All)
        {
            if (standing.Fate != Fate.Alive || standing.Who == one.Holder || told?.Contains(standing.Who) == true || Roster.PresenceOf(standing.Who) != Presence.Awake) continue;
            if (!Roster.TryGet(standing.Who, out Actor? actor) || !actor.TryGet(out IMind? mind) || Reaches(blast, at, standing) is not { Share: > 0 }) continue;
            told ??= spare.TryPop(out HashSet<ActorId>? used) ? used : [];
            told.Add(standing.Who);
            hear.Add((mind, new News(NewsKind.AboutToGoOff, one.By) { Where = Roster.InPlace(standing.Place, at) }));
        }
        return one with { Told = told };
    }

    // How it goes off.

    private void Goes(Burst blast)
    {
        using Timing timing = timedAs.Time();
        // Something else had set it off, and it goes off sooner than that. It does so once, and it is still the doing of whoever began.
        if (blast.Thing is Breakable own && Burning(own, blast.Place) is >= 0 and int burning)
        {
            blast = blast with { By = lit[burning].By, Deed = lit[burning].Deed != 0 ? lit[burning].Deed : blast.Deed };
            PutsOut(burning);
        }
        Attack with = blast.Of.With;
        Vector3 at = Roster.InScene(blast.Place, blast.At);
        met.Clear();
        things.Clear();
        // First how much reaches whom, by the walls as they stand and before anybody has moved or died of it.
        Roster.Near(blast.Place, at, with.Reach, near);
        foreach (Standing standing in near.All)
            if (standing.Fate is not (Fate.Dead or Fate.Removed)) met.Add(rules.Spares(blast, standing.Who) ? new(standing.Who, null, 0, standing.From(at)) { Spared = true } : Reaches(blast, at, standing));
        strikes.Breakables(blast.Place, at, with.Reach, things);
        foreach (Breakable thing in things)
            if (thing.Key != blast.Thing?.Key && Vector3.Distance(at, Vector3.Clamp(at, thing.Min, thing.Max)) is float away && away <= with.Reach) met.Add(Reaches(blast, at, thing, away));
        for (int i = 0; i < met.Count; i++)
        {
            BurstMet one = met[i];
            if (one is not { Who: ActorId who, Share: > 0 }) continue;
            // Those before them may have had the game take them out of here.
            if (Roster.PresenceOf(who) == Presence.Away || strikes.Ledger.FateOf(who) is Fate.Dead or Fate.Removed) continue;
            Blow? blow = rules.BlowOf(blast, who, one.Share, out string? why);
            double lost = strikes.Lands(blast.By, with with { Deed = blast.Deed, Force = one.Share, Heavy = with.Heavy && one.Share >= blast.Of.StaggersFrom }, who, blow, one.Way, one.Away, ref why);
            met[i] = one with { Lost = lost, Why = why };
        }
        foreach (BurstMet one in CollectionsMarshal.AsSpan(met))
        {
            if (one is not { Thing: Breakable thing, Share: > 0 } || rules.Reached(blast, thing, one.Share) is not SetsOff next) continue;
            Vector3 zero = Roster.InScene(blast.Place, default);
            Breakable there = thing with { Min = thing.Min - zero, Max = thing.Max - zero };
            Lights(new Lit(next.Of, blast.Place, (there.Min + there.Max) / 2, blast.By) { Fuse = MathF.Max(Tick, next.After), Thing = there, Deed = blast.Deed });
        }
        (Last, LastMiddle) = (blast, at);
        Count++;
        rules.WentOff(blast, LastMet);
    }

    private BurstMet Reaches(in Burst blast, Vector3 at, in Standing one)
    {
        float away = one.From(at), left = Left(blast.Of, away), tall = one.Body.Height, end = MathF.Min(.1f, tall / 4);
        if (left <= 0) return new(one.Who, null, 0, away);
        BurstLook head = Looks(blast, at, one.Feet + Vector3.UnitY * (tall - end)), chest = Looks(blast, at, one.Middle), feet = Looks(blast, at, one.Feet + Vector3.UnitY * end);
        Vector3 way = (one.Feet - at) with { Y = 0 };
        return new(one.Who, null, left * (head.Gets + chest.Gets + feet.Gets) / 3, away)
        {
            Head = head, Chest = chest, Feet = feet, Way = way.LengthSquared() < .0001f ? default : Vector3.Normalize(way),
        };
    }

    /// <summary>A thing hides itself, so it is looked at on the side that is nearest, and it has all that the best of the three looks gets.</summary>
    private BurstMet Reaches(in Burst blast, Vector3 at, in Breakable thing, float away)
    {
        float left = Left(blast.Of, away), end = MathF.Min(.1f, (thing.Max.Y - thing.Min.Y) / 4);
        if (left <= 0) return new(null, thing, 0, away);
        BurstLook top = On(blast, thing, thing.Max.Y - end), middle = On(blast, thing, (thing.Min.Y + thing.Max.Y) / 2), foot = On(blast, thing, thing.Min.Y + end);
        Vector3 way = ((thing.Min + thing.Max) / 2 - at) with { Y = 0 };
        return new(null, thing, left * MathF.Max(top.Gets, MathF.Max(middle.Gets, foot.Gets)), away)
        {
            Head = top, Chest = middle, Feet = foot, Way = way.LengthSquared() < .0001f ? default : Vector3.Normalize(way),
        };

        BurstLook On(in Burst blast, in Breakable thing, float high)
        {
            Vector3 to = Vector3.Clamp(at with { Y = high }, thing.Min, thing.Max), back = at - to;
            // From above it is the lid that one looks at.
            if (back is { X: 0, Z: 0 }) (to.Y, back) = (at.Y > thing.Max.Y ? thing.Max.Y : at.Y < thing.Min.Y ? thing.Min.Y : high, Vector3.UnitY * (at.Y - high));
            return Looks(blast, at, back.LengthSquared() < .0001f ? to : to + Vector3.Normalize(back) * MathF.Min(Short, back.Length()));
        }
    }

    private static float Left(Charge of, float away) => away > of.With.Reach ? 0 : of.Even ? 1 : 1 - away / of.With.Reach;

    /// <summary>One look from the blast to a point, and how much of it gets there.</summary>
    private BurstLook Looks(in Burst blast, Vector3 at, Vector3 to)
    {
        Reaching what = blast.Of.With.As;
        Vector3 from = at;
        if (blast.Thing is Breakable own)
        {
            Vector3 zero = Roster.InScene(blast.Place, default);
            from = Leaves(at, to, own.Min + zero, own.Max + zero);
        }
        else
        {
            Vector3 off = blast.Off.LengthSquared() > .0001f ? Vector3.Normalize(blast.Off) : Vector3.UnitY;
            // A shot ends on the very face of a wall. And not into whatever is close on the other side.
            from += off * Short;
            from += off * MathF.Max(0, MathF.Min(Out - Short, strikes.Barriers.Clear(what, from, from + off * Out) - Short));
        }
        Vector3 way = to - from;
        float far = way.Length(), gone = 0, force = 1;
        if (far < Short) return new(from, to, 1);
        way /= far;
        for (int walls = 0; ; walls++)
        {
            gone += strikes.Barriers.Clear(what, from + way * gone, to, out SpatialHit wall);
            if (!wall.Present) return new(from, to, force);
            if (walls == MostThrough || rules.Through(blast, wall, way, force) is not GoesOn on) return new(from, from + way * gone, 0);
            if (!(on.Out > 0 && float.IsFinite(on.Out) && on.Force > 0 && float.IsFinite(on.Force)))
                throw new InvalidOperationException($"IBlastRules.Through had \"{blast.Of.Name}\" come out after {on.Out} metres with {on.Force} of its force. Both have to be more than nothing, and finite. Answer null where nothing gets through.");
            force = MathF.Min(force, on.Force);
            gone += on.Out + PastFace;
            if (gone >= far) return new(from, to, force);
        }
    }

    /// <summary>Where a line from inside a box comes out of it, or where it ends if that is still inside.</summary>
    private static Vector3 Leaves(Vector3 from, Vector3 to, Vector3 min, Vector3 max)
    {
        if (Vector3.Clamp(from, min, max) != from) return from;
        Vector3 way = to - from;
        float leaves = 1;
        for (int axis = 0; axis < 3; axis++)
            if (MathF.Abs(way[axis]) > .000001f) leaves = MathF.Min(leaves, ((way[axis] > 0 ? max : min)[axis] - from[axis]) / way[axis]);
        float far = way.Length();
        return far < .000001f ? from : from + way * MathF.Min(1, leaves + PastFace / far);
    }
}
