using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>Something that happened, and with which of them.</summary>
internal readonly record struct Told(string What, int Foe);

/// <summary>
/// You and up to three enemies, and the blows and shots between you. An enemy's blow counts along a strip that reaches further than the weapon at its
/// climax, and yours goes by the line from your eyes. Either side can guard. All of it is in docs/fighting.md, and this is there to try it: it knows no
/// armour, and <see cref="Save"/> keeps a fight that is under way over a save.
/// </summary>
/// <param name="values">The numbers, which can change at any moment.</param>
/// <param name="barriers">What stands in the way of a blow and of a body, or null for open ground.</param>
/// <param name="dice">What the dice begin with.</param>
internal sealed class RingFight(RingValues values, Barriers? barriers, uint dice = 1)
{
    /// <summary>The room you take.</summary>
    internal static readonly BodySize Body = new(.3f, 1.8f);

    /// <summary>The longest piece of a step that is worked out at once, in seconds. In a strike it is shorter, as Worlds has it.</summary>
    private const float Piece = 1f / 120;

    /// <summary>So many shots that have come to rest are shown at most.</summary>
    private const int Lying = 12;

    /// <summary>Where those get away who have lost heart: the middle of the wall that you look at first.</summary>
    internal static readonly Vector3 Gate = new(0, 0, -9.5f);

    /// <summary>How long after the last of them is down or gone a new fight begins, in seconds.</summary>
    private const float BeginsAgain = 4;

    private readonly List<Fighter> foes = [];
    private float over;
    private bool hadHearts;
    private int blows;

    /// <summary>How long the fight has gone on, in seconds.</summary>
    internal double Clock { get; private set; }

    internal RingValues Values => values;
    internal Barriers? Barriers => barriers;
    internal List<Fighter> Foes => foes;

    /// <summary>What the game has to say about guards.</summary>
    internal GuardRules Rules { get; init; } = GuardRules.Usual;

    /// <summary>
    /// The road from a hit to a wound, for whoever is struck here but you. The ring knows no armour and no health, so all it has to say is how many hits somebody
    /// bears. The push, the flinch and the stagger are Worlds'.
    /// </summary>
    internal HitSteps<Exchange> Steps => steps ??= new() { Harm = (ref Impact<Exchange> hit) => FoeOf(hit.Of.At).Bears(ref hit) };
    private HitSteps<Exchange>? steps;

    /// <summary>The spells, from when somebody first casts here. They need walls to end at, so on open ground without any there are none.</summary>
    internal Casting? Casting => casting ??= barriers is null ? null : new(this, barriers);
    private Casting? casting;

    /// <summary>Whether you are at a spell or hold one ready.</summary>
    internal bool CastsNow => casting is { Busy: true };

    /// <summary>Which hands your current spell or ready spell occupies.</summary>
    internal Hands YourSpellHands => casting?.Yours.BusyHands ?? Hands.None;

    /// <summary>Which hands your current blow, guard, or parry opening occupies.</summary>
    internal Hands YourWeaponHands => Yours.IsOpen ? Hands.Both : Yours.Strikes || Yours.Height > 0 ? Yours.WeaponHands : Hands.None;

    /// <summary>The spells, once anybody has cast one here.</summary>
    internal Casting? Spells => casting;

    internal bool YourSpellFlies => casting is { YoursFlies: true };

    /// <summary>You drop a spell that hasn't left your hand, or let go of what you keep up, in the given hands.</summary>
    internal void PutsYourSpellAway(Hands? hand = null)
    {
        if (casting?.PutsAway(hand) is false) casting.EndsIt(hand);
    }

    private Fighter FoeOf(int number) => Among(number) ?? throw new InvalidOperationException($"There is no enemy {number}.");

    private Fighter? Among(int number)
    {
        foreach (Fighter foe in foes) if (foe.Number == number) return foe;
        return null;
    }

    /// <summary>A hit at one of them. A heavy one has twice the force.</summary>
    /// <param name="of">Who strikes whom, and with what.</param>
    /// <param name="way">Which way the weapon goes, in the ring's own directions.</param>
    /// <param name="heavy">Whether it is a heavy one.</param>
    private Impact<Exchange> HitOf(in Exchange of, Vector3 way, bool heavy) => new() { Of = of, Way = way, Heavy = heavy, Harm = heavy ? 2 : 1, Push = values.Yours.Push * (heavy ? 2 : 1) };

    /// <summary>Who may hurt you next, and whom you know about.</summary>
    internal Pressure Pressure
    {
        get
        {
            pressure ??= new(values.Pressure);
            // A slider may have moved since.
            pressure.Values = values.Pressure;
            return pressure;
        }
    }

    private Pressure? pressure;
    private readonly List<Coming> coming = [];

    /// <summary>Everything that flies, and what lately came to rest.</summary>
    internal IReadOnlyList<Shot> Shots => shots;
    private readonly List<Shot> shots = [];

    /// <summary>Every blow and shot with why it missed, while a developer wants that.</summary>
    internal StrikeLog Log { get; } = new();

    /// <summary>The one kind of blow that they strike, or null for all they can.</summary>
    internal Blow? Only { get; init; }

    /// <summary>The blow that the look from above shows: the last that came to its end, or the one under way before any has.</summary>
    internal Seen? Last { get; private set; }

    // You.
    internal Vector3 You { get; private set; }

    /// <summary>Which way you look across the floor, and how fast you have been going lately.</summary>
    internal Vector3 Looks { get; private set; } = -Vector3.UnitZ;
    internal Vector3 Going { get; private set; }
    internal Vector3 YourMiddle => You + Vector3.UnitY * (Body.Height / 2);

    /// <summary>What you are at: your blow, your guard and your breath.</summary>
    internal YourSide Yours => yours ??= new YourSide(this, dice + 104729);
    private YourSide? yours;

    /// <summary>What came of your last blow, in a sentence.</summary>
    internal string? YourCame { get; private set; }

    internal int Struck { get; private set; }
    internal int Missed { get; private set; }
    internal int Stopped { get; private set; }
    internal int YouStruck { get; private set; }

    /// <summary>How many of your blows he has stopped with his guard.</summary>
    internal int YouWereStopped { get; private set; }

    /// <summary>Which way his last blow threw you, as you see it: to the right, up and ahead.</summary>
    internal Vector3 YouThrown { get; private set; }

    /// <summary>What happened in the last step, for the sounds and whoever plays in words.</summary>
    internal List<Told> Happened { get; } = [];

    /// <summary>Which blows a guard stopped in the last step, yours or an enemy's. A game can answer to them as it likes.</summary>
    internal List<Stopped> Stops { get; } = [];

    internal void Begin(Vector3 his, Vector3 yours)
    {
        You = yours;
        // Nothing that flew or was held ready is there any more.
        casting = null;
        foreach (Fighter foe in foes) Pressure.Drops(foe.Threat);
        foes.Clear();
        foes.Add(new Fighter(this, 1, behind: false, dice));
        foes[0].Stand(his, Facing.Yaw(yours - his));
        Looks = Vector3.Normalize((his - yours) with { Y = 0 });
        Joins();
    }

    /// <summary>Has a second one and a third come or go, as the values say.</summary>
    private void Joins()
    {
        // Whoever becomes a mage, or stops being one, begins anew where he stands, since what he is at goes by another clock then.
        for (int i = 0; i < foes.Count; i++)
        {
            if (!foes[i].IsAnother) continue;
            Pressure.Drops(foes[i].Threat);
            foes[i] = foes[i].Anew();
        }
        for (int number = 2; number <= 3; number++)
        {
            string place = values.PlaceOf(number);
            if (place == joined[number - 2]) continue;
            joined[number - 2] = place;
            if (Among(number) is { } gone)
            {
                Pressure.Drops(gone.Threat);
                foes.Remove(gone);
            }
            if (place == RingValues.Alone) continue;
            FoeValues his = values.FoeOf(number);
            bool behind = place == RingValues.Behind;
            Vector3 right = new(-Looks.Z, 0, Looks.X), at = behind ? You - Looks * his.Threatens : foes[0].Feet + right * (number == 2 ? 2 : -2);
            // The two behind you don't stand in one spot, and whoever shoots stands as far off as he likes to.
            if (behind && number == 3) at += right * 1.5f;
            if (!behind && (his.Kind.Shoots || his.Kind.Casts)) at = You + Vector3.Normalize(at - You) * his.Threatens;
            Vector3 way = at - You;
            float far = way.Length();
            // Not in a wall.
            if (far > .01f) at = You + way / far * MathF.Max(1, MathF.Min(far, Clear(YourMiddle, way / far, far + 1) - 1));
            Fighter another = new(this, number, behind, dice + 7919 * (uint)(number - 1));
            another.Stand(at, Facing.Yaw(You - at));
            foes.Add(another);
            foes.Sort((one, other) => one.Number - other.Number);
        }
    }

    private readonly string[] joined = [RingValues.Alone, RingValues.Alone];

    /// <summary>Begins your own blow. A hard one comes from above, and the light ones from either side in turn.</summary>
    internal bool Strike(bool hard)
    {
        if (!Yours.Strike(hard)) return false;
        foreach (Fighter foe in foes) foe.SeesYourBlow();
        return true;
    }

    /// <summary>One step of the world. You are where your feet are at its end, and went there evenly.</summary>
    /// <param name="seconds">How long it is.</param>
    /// <param name="feet">Where your feet are now.</param>
    /// <param name="eyes">Your eyes.</param>
    /// <param name="way">Which way they look.</param>
    internal void Step(float seconds, Vector3 feet, Vector3 eyes, Vector3 way)
    {
        Happened.Clear();
        Stops.Clear();
        Joins();
        Again(seconds);
        Vector3 before = You, flat = way with { Y = 0 };
        if (flat.LengthSquared() > 1e-6f) Looks = Vector3.Normalize(flat);
        Vector3 speed = seconds > 0 ? (feet - before) with { Y = 0 } / seconds : default;
        // What you do for a tenth of a second is where you are going, and not each single step.
        Going = Vector3.Lerp(Going, speed, Math.Clamp(seconds / .1f, 0, 1));
        float left = seconds, done = 0;
        while (left > 1e-6f)
        {
            float most = Piece;
            foreach (Fighter foe in foes) most = MathF.Min(most, MathF.Min(foe.Until, foe.Asks));
            most = MathF.Min(most, Yours.Until);
            float piece = Math.Clamp(most, 1e-6f, left);
            left -= piece;
            done += piece;
            Pieces++;
            You = Vector3.Lerp(before, feet, done / seconds);
            Clock += piece;
            Log.Step(piece);
            Pressure.Step(piece);
            Yours.Step(piece, eyes + You - feet, way);
            if (casting is not null || foes.Exists(static foe => foe.Kind.HasSpells)) Casting?.Step(piece, way);
            foreach (Fighter foe in foes) foe.Step(piece);
            foreach (Shot shot in shots) shot.Step(piece);
        }
        You = feet;
        LooksAt(way);
        shots.RemoveAll(shot => shot.Rested > Shot.Stays);
        if (shots.Count > Lying) shots.RemoveAt(0);
    }

    // What an enemy asks, and tells.

    /// <summary>Whether nothing solid stands between two spots.</summary>
    internal bool Free(Vector3 from, Vector3 to) => Free(from, to, out _);

    /// <param name="met">What does, if something does.</param>
    /// <inheritdoc cref="Free(Vector3, Vector3)"/>
    internal bool Free(Vector3 from, Vector3 to, out SpatialHit met)
    {
        met = default;
        barriers?.Clear(Reaching.Blow, from, to, out met);
        return !met.Present;
    }

    /// <summary>How far a body can go that way before something solid is in it, in metres.</summary>
    internal float Clear(Vector3 from, Vector3 way, float far) => barriers?.Clear(Reaching.Body, from, from + way * far) ?? far;

    /// <summary>How far away the solid thing is that a shot meets within that far, in metres, or infinitely far if it meets none.</summary>
    internal float Meets(Vector3 from, Vector3 way, float far)
    {
        if (barriers is null) return float.PositiveInfinity;
        float clear = barriers.Clear(Reaching.Blow, from, from + way * far, out SpatialHit met);
        return met.Present ? clear : float.PositiveInfinity;
    }

    /// <summary>What those who come have heard of you.</summary>
    internal Hearsay Hearsay { get; } = new();

    /// <summary>In how many pieces all steps have been taken so far.</summary>
    internal long Pieces { get; private set; }

    /// <summary>One of them has gone down, run or yielded. The others may see it.</summary>
    internal void IsLost(Fighter foe)
    {
        foreach (Fighter other in foes) other.SeesLost(foe);
    }

    /// <summary>
    /// Where they have hearts nobody gets up again, so a fight has an end. A while after it all of them are there anew, by the gate or across from it, wherever you aren't. Nobody of the last
    /// fight is among them.
    /// </summary>
    private void Again(float seconds)
    {
        bool has = values.Courage;
        over = has && !foes.Exists(static foe => foe.IsInIt) ? over + seconds : 0;
        if (has == hadHearts && over < BeginsAgain) return;
        bool isNew = has == hadHearts;
        (hadHearts, over) = (has, 0);
        Vector3 comes = Vector3.Distance(You, Gate) > 6 ? Gate + Vector3.UnitZ : -Gate - Vector3.UnitZ;
        for (int i = 0; i < foes.Count; i++)
        {
            Pressure.Drops(foes[i].Threat);
            foes[i] = foes[i].Anew();
            if (!isNew) continue;
            Vector3 at = comes + Vector3.UnitX * (i == 0 ? 0 : i == 1 ? 2 : -2);
            foes[i].Stand(at, Facing.Yaw(You - at));
        }
        if (isNew) Happened.Add(new("a new fight", 1));
    }

    /// <summary>Whether he stands where you don't see him.</summary>
    internal bool Unseen(Fighter foe) => Unseen(foe, Looks);
    internal bool Unseen(Fighter foe, Vector3 way) => Pressure.Unseen(You, way, foe.Feet);

    /// <summary>Whether you know about him.</summary>
    internal bool Knows(Fighter foe) => Pressure.Knows(foe.Threat);

    /// <summary>Whoever is in the picture, with nothing in between, you know about. Up and down don't count. It takes no time, so it goes for a world that waits as well.</summary>
    internal void LooksAt(Vector3 way)
    {
        way = way with { Y = 0 };
        // Straight up or down one still faces as before.
        way = way.LengthSquared() < 1e-6f ? Looks : Vector3.Normalize(way);
        foreach (Fighter foe in foes) if (!Unseen(foe, way) && Free(YourMiddle, foe.Middle)) foe.Threat.Noticed();
    }

    /// <summary>Everything that would hit you as things stand: the shots in the air first, and then whatever each of them is at.</summary>
    internal ReadOnlySpan<Coming> Coming()
    {
        coming.Clear();
        foreach (Shot shot in shots) if (shot.HurtsIn is float comes) coming.Add(new(shot.By?.Threat, comes, IsShot: true));
        casting?.Adds(coming);
        foreach (Fighter foe in foes) if (foe.HurtsIn is float his) coming.Add(new(foe.Threat, his, foe.Kind.Shoots));
        return CollectionsMarshal.AsSpan(coming);
    }

    /// <summary>Which other of them stands in the way of his shot, or null.</summary>
    internal Fighter? InLine(Fighter foe)
    {
        foreach (Fighter other in foes) if (other != foe && other.Stands && Lines.Near(foe.Middle, YourMiddle, other.Feet, other.Kind.Body, out _) < other.Kind.Body.Radius + .2f) return other;
        return null;
    }

    /// <summary>All of them but one, for the look from above.</summary>
    internal Other[] Around(Fighter but) => foes.Count == 1 ? [] : [.. foes.Where(foe => foe != but).Select(foe => new Other(new(foe.Feet.X, foe.Feet.Z), Knows(foe), foe.UnderWay is not null))];

    // Shots.

    /// <summary>His shot leaves.</summary>
    internal void Looses(Fighter foe, Seen seen, Vector3 from, Vector3 way)
    {
        shots.Add(new(this, foe, seen, from, way, seen.Foe.Flies));
        Tell(foe.Kind.Holds == Held.Gun ? "fires" : "looses", foe);
        // You hear it, and know from where.
        foe.Threat.Shoots();
    }

    /// <summary>A shot has come to its end: in you, in another of them, or in something solid.</summary>
    internal void Lands(Shot shot, bool you, Fighter? another)
    {
        Settles(shot, you, another);
        if (Log.IsOn) Log.Add(RingLog.Of(shot, You, another));
    }

    private void Settles(Shot shot, bool you, Fighter? another)
    {
        (Seen seen, Fighter? by) = (shot.Seen, shot.By);
        Held holds = seen.Foe.Kind.Holds;
        seen.Ended = Clock - seen.Started;
        Last = seen;
        if (another is not null)
        {
            seen.Came = Came.AnotherOne;
            Strays(seen.By, holds, another, shot.Way);
        }
        else if (you)
        {
            // A guard doesn't stop a shot, unless the game says so.
            Guarded guarded = Yours.Covers(You - shot.Way, out float off);
            Exchange of = new() { By = seen.By, With = holds, Blow = Blow.Shot, Hard = false, At = 0, Holds = Yours.Holding };
            GuardedBlow blow = default;
            guarded = guarded == Guarded.Stopped ? Yours.Meets(Guarded.Through, off, 0, ref of, out blow) : Guarded.Down;
            (seen.Guard, seen.GuardOff, seen.Took, seen.Why) = (guarded, off, blow.Stops, of.Why);
            if (guarded is Guarded.Stopped or Guarded.Broke)
            {
                seen.Stopped = new(seen.By, 0, Blow.Shot, false, blow.Tired, blow.Up, blow.Costs, blow.Breaks, 0);
                seen.Came = guarded == Guarded.Broke ? Came.Broke : Came.Stopped;
                Stops.Add(seen.Stopped.Value);
                Stopped++;
                Tell(guarded == Guarded.Broke ? "broke" : "stopped", by, seen.By);
                return;
            }
            seen.Came = Came.Shot;
            Hurts(by, seen.By, shot.Way);
            return;
        }
        else seen.Came = seen.Shot!.Spared is null && Vector3.Dot(You - shot.At, shot.Way) > Body.Radius ? Came.WallBetween : Came.Missed;
        Missed++;
        Tell("missed", by, seen.By);
    }

    /// <summary>A shot meets one of them who only stood in its way.</summary>
    internal void Strays(Fighter by, Fighter met, Vector3 way) => Strays(by.Number, by.Kind.Holds, met, way);

    internal void Strays(int by, Held holds, Fighter met, Vector3 way)
    {
        Impact<Exchange> hit = HitOf(new() { By = by, With = holds, Blow = Blow.Shot, Hard = false, At = met.Number, Holds = met.Kind.Holds }, way, heavy: false);
        met.Struck(ref hit);
    }

    internal Seen Begins(Blow blow, FoeValues his, Fighter foe)
    {
        Seen seen = new(++blows, blow, his, foe.Number, values.Write()) { Started = Clock };
        // You may have had your guard up long before he began.
        if (Yours.Holds && Yours.AskedAt is double asked) seen.Asked = asked - Clock;
        if (Yours.CountsSince is double since) seen.Counted = since - Clock;
        if (Last is null) Last = seen;
        return seen;
    }

    internal void Tell(string what, Fighter foe) => Tell(what, foe, foe.Number);

    private void Tell(string what, Fighter? foe, int number)
    {
        // One whom you hear you know about from then on.
        if (what == "draws back behind") foe?.Threat.Noticed();
        Happened.Add(new(what, number));
    }

    internal void Hit(Fighter foe, Blow blow)
    {
        Last = foe.Last;
        Hurts(foe, foe.Number, Striker.Turned(Swing.WayOf(blow), foe.Yaw));
        casting?.YouAreStruck(heavy: blow == Blow.Above);
    }

    private void Hurts(Fighter? foe, int number, Vector3 thrown)
    {
        Struck++;
        foe?.Threat.Noticed();
        Pressure.Hurt(Last!.Foe.Takes);
        Vector3 right = new(-Looks.Z, 0, Looks.X);
        YouThrown = new(Vector3.Dot(thrown, right), thrown.Y, Vector3.Dot(thrown, Looks));
        Tell("hit", foe, number);
    }

    // Spells. No guard stops one, and there is no blow to look at from above.

    /// <summary>A mage's spell has met you.</summary>
    /// <param name="mage">Whose it was.</param>
    /// <param name="takes">What share of your health it takes.</param>
    /// <param name="thrown">Which way it throws you.</param>
    internal void SpellHits(Fighter mage, float takes, Vector3 thrown)
    {
        Struck++;
        mage.Threat.Noticed();
        Pressure.Hurt(takes);
        Vector3 right = new(-Looks.Z, 0, Looks.X);
        YouThrown = new(Vector3.Dot(thrown, right), thrown.Y, Vector3.Dot(thrown, Looks));
        Tell("his spell hits", mage);
    }

    internal void SpellMisses(Fighter mage)
    {
        Missed++;
        Tell("his spell misses", mage);
    }

    /// <summary>A spell has met one of them, yours or a mage's who had it in for you.</summary>
    internal void SpellMeets(Fighter? mage, Fighter met, Vector3 thrown, bool heavy)
    {
        if (!met.Stands) return;
        Impact<Exchange> hit = HitOf(new() { By = mage?.Number ?? 0, With = Held.Magic, Blow = Blow.Shot, Hard = heavy, At = met.Number, Holds = met.Kind.Holds }, thrown, heavy);
        if (!Steps.May(ref hit)) return;
        string does = met.Struck(ref hit);
        if (mage is not null) return;
        YouStruck++;
        YourCame = $"Your spell hits {(foes.Count == 1 ? "him" : met.Number switch { 1 => "the first", 2 => "the second", _ => "the third" })}. He {does}.";
        Tell("your spell hits", met);
    }

    /// <summary>His shield has stopped your spell, or another's that was meant for you.</summary>
    internal void ShieldStops(Fighter met)
    {
        YourCame = "His shield stops the spell.";
        Tell("his shield stops it", met);
    }

    /// <summary>Your guard has stopped his blow.</summary>
    internal void Stop(Fighter foe, bool broke)
    {
        Last = foe.Last;
        Stops.Add(Last!.Stopped!.Value);
        Stopped++;
        Tell(broke ? "broke" : "stopped", foe);
    }

    // What becomes of your guard is written down with his blow, and for a second after it, to say how late one came.

    /// <summary>Something about your guard, with the moment at which it was.</summary>
    internal void Notes(string what)
    {
        foreach (Fighter foe in foes) if (Lately(foe) is Seen seen) seen.Keys.Add((Clock - seen.Started, what));
    }

    /// <summary>You asked for your guard.</summary>
    internal void Asked()
    {
        foreach (Fighter foe in foes) if (Lately(foe) is { } seen && (seen.Asked is null || Clock - seen.Started <= seen.Over)) seen.Asked = Clock - seen.Started;
        Notes("asked");
    }

    /// <summary>Your guard has begun to count, or counts no more.</summary>
    internal void Turned(bool counts)
    {
        foreach (Fighter foe in foes)
        {
            // After the blow only one that comes too late is of interest.
            if (Lately(foe) is not { } seen || seen.Came != Came.UnderWay && (!counts || seen.GuardIsUp)) continue;
            double at = Clock - seen.Started;
            if (counts) (seen.Counted, seen.Down) = (at, null);
            else seen.Down = at;
        }
        Notes(counts ? "counts" : "counts-no-more");
    }

    private Seen? Lately(Fighter foe) => foe.Last is { } seen && (seen.Came == Came.UnderWay || Clock - seen.Started - seen.Over < 1) ? seen : null;

    internal void Miss(Fighter foe)
    {
        Last = foe.Last;
        Missed++;
        Tell("missed", foe);
    }

    // Your own blow.

    /// <summary>Your blow is at its hit point.</summary>
    internal void YourBlowFalls(Vector3 eyes, Vector3 way)
    {
        List<(Fighter Foe, string By)> met = Reached(eyes, way, Log.IsOn, out Passed? nearest);
        if (met.Count == 0)
        {
            if (Log.IsOn) Logs([], null, false);
            YourCame = "Your blow met nobody.";
            Happened.Add(new("you miss", 0));
            return;
        }
        Vector3 goes = Swing.WayOf(Yours.Blow);
        if (Yours.Blow == Blow.Above) goes = Vector3.Normalize(goes + Vector3.UnitZ * values.Yours.Leans);
        List<string> came = [];
        List<Hit>? struck = Log.IsOn ? [] : null;
        (Fighter Foe, bool Broke)? stopped = null;
        foreach ((Fighter foe, string by) in met)
        {
            string whom = foes.Count == 1 ? "him" : foe.Number switch { 1 => "the first", 2 => "the second", _ => "the third" };
            Exchange of = new() { By = 0, With = Yours.Holding, Blow = Yours.Blow, Hard = Yours.Hard, At = foe.Number, Holds = foe.Kind.Holds };
            Vector3 thrown = Striker.Turned(goes, Facing.Yaw(way));
            Impact<Exchange> hit = HitOf(of, thrown, Yours.Hard);
            // Whether it may hurt him at all comes first, and then his guard.
            if (!Steps.May(ref hit)) continue;
            Guarded guarded = foe.Guards(ref of, out GuardedBlow at);
            if (of.OpensFor > 0) Yours.TurnedAside(of.OpensFor);
            if (guarded is Guarded.Stopped or Guarded.Broke)
            {
                YouWereStopped++;
                came.Add(guarded == Guarded.Broke ? $"You broke the guard of {whom}. He staggers." : $"You struck at {whom}, and his guard stopped it{Stops[^1].Says}.{(of.OpensFor > 0 ? " Your weapon was turned aside, and you are open." : "")}");
                Tell(guarded == Guarded.Broke ? "you break his guard" : "he stops it", foe);
                stopped = (foe, guarded == Guarded.Broke);
                continue;
            }
            YouStruck++;
            // One that his guard took some of is no heavy one any more.
            if (at.Stops > 0) (hit.Stops, hit.Heavy, hit.Harm, hit.Push) = (at.Stops, false, 1, values.Yours.Push);
            came.Add($"You hit {whom} {by}{(guarded == Guarded.Aside ? ", past his guard" : "")}. He {foe.Struck(ref hit)}.{(at.Stops > 0 ? $" His guard took {at.Stops * 100:0} percent of it." : "")}{(of.Why is string why ? $" He had his {why}." : "")}");
            if (foe.Last is { Came: Came.BrokenOff } broken) Last = broken;
            Tell("you hit", foe);
            struck?.Add(new(RingScene.NameOf(foe.Number), 0));
        }
        YourCame = string.Join(' ', came);
        if (struck is not null) Logs(struck, stopped?.Foe, stopped?.Broke == true);

        void Logs(IReadOnlyList<Hit> struck, Fighter? guarded, bool broke) =>
            Log.Add(RingLog.Yours(Words.Of(Yours.Blow).Says.ToLowerInvariant(), eyes, eyes + way * values.Yours.Reach, struck, guarded, broke, nearest));
    }

    /// <summary>You guard instead of striking.</summary>
    internal void YourBlowBreaksOff()
    {
        Notes("broke-off");
        if (Log.IsOn) Log.Add(RingLog.YoursBrokenOff(Words.Of(Yours.Blow).Says.ToLowerInvariant(), YourMiddle, Looks));
    }

    /// <summary>Whom a blow of yours would strike now, and by what: the one under the crosshair, and with a blow that has a width whoever stands beside them, from the middle outwards.</summary>
    internal List<(Fighter Foe, string By)> Reached(Vector3 eyes, Vector3 way) => Reached(eyes, way, false, out _);

    /// <param name="misses">Whether to look for the nearest of those it would miss.</param>
    /// <param name="nearest">That one, or null.</param>
    /// <inheritdoc cref="Reached(Vector3, Vector3)"/>
    private List<(Fighter Foe, string By)> Reached(Vector3 eyes, Vector3 way, bool misses, out Passed? nearest)
    {
        nearest = null;
        YourValues blow = values.Yours;
        Vector3 end = eyes + way * blow.Reach;
        List<(Fighter Foe, int By, float Far)> found = [];
        foreach (Fighter foe in foes)
        {
            if (!foe.Stands) continue;
            // Your blow goes past somebody who has yielded, unless you aim at him.
            float beside = Lines.Near(eyes, end, foe.Feet + Vector3.UnitY * foe.Rise, foe.Body, out Vector3 on) - foe.Body.Radius;
            int by = beside <= 0 ? 0 : blow.Thick > 0 && beside <= blow.Thick / 2 ? 1 : blow.Width > 0 && beside <= blow.Width / 2 ? 2 : 3;
            if (by > 0 && foe.HasYielded) continue;
            // Under the crosshair the nearer one is in front of the other. Beside it, it is the one nearer to the middle.
            SpatialHit wall = default;
            if (by < 3 && Free(eyes, on, out wall)) found.Add((foe, by, by == 0 ? Vector3.Distance(eyes, on) : beside));
            // One behind a wall is nearer than any whom it passes.
            else if (misses && (nearest is not { } other || wall.Present && !other.Wall.Present || !other.Wall.Present && beside < other.By)) nearest = new(foe, beside, Vector3.Distance(on, end) < .001f, wall);
        }
        found.Sort((one, other) => one.By != other.By ? one.By - other.By : one.Far.CompareTo(other.Far));
        if (blow.Width <= 0 && found.Count > 1) found.RemoveRange(1, found.Count - 1);
        return [.. found.Select(one => (one.Foe, one.By switch { 0 => "under the crosshair", 1 => "just beside the crosshair", _ => "with the width of the blow" }))];
    }

    /// <summary>Everything there is to the fight, to the last digit.</summary>
    internal string Everything => $"{string.Join(' ', foes.Select(foe => foe.Everything))} {string.Join(' ', shots.Select(shot => shot.Everything))} {Pressure.Left:R} {blows} {Yours.Everything} {Struck} {Missed} {Stopped} {YouStruck} {YouWereStopped}{(casting is null ? "" : $" {casting.Everything}")}";

    internal RingSave Save() => new(
        values.Write().ToJsonString(), Clock, blows, You, Looks, Going,
        Struck, Missed, Stopped, YouStruck, YouWereStopped, YourCame,
        Pressure.Left, Yours.Save(),
        [.. foes.Select(static foe => foe.Save())],
        [.. shots.Select(static shot => shot.Save())],
        casting?.Save(),
        [.. joined], over, hadHearts, Hearsay.Save(Clock));

    internal void Restore(RingSave saved, bool dropsKeptUp = false)
    {
        if (System.Text.Json.Nodes.JsonNode.Parse(saved.ValuesJson) is System.Text.Json.Nodes.JsonObject node) values.Take(node);
        (Clock, blows, You, Looks, Going, Struck, Missed, Stopped, YouStruck, YouWereStopped, YourCame) =
            (saved.Clock, saved.Blows, saved.You, saved.Looks, saved.Going, saved.Struck, saved.Missed, saved.Stopped, saved.YouStruck, saved.YouWereStopped, saved.YourCame);
        for (int i = 0; i < joined.Length && i < saved.Joined.Length; i++) joined[i] = saved.Joined[i];
        (over, hadHearts) = (saved.Over, saved.HadHearts);
        Hearsay.Restore(saved.Hearsay, Clock);
        foreach (Fighter foe in foes) Pressure.Drops(foe.Threat);
        foes.Clear();
        shots.Clear();
        Pressure.Left = saved.PressureLeft;
        Yours.Restore(saved.Yours);
        foreach (FighterSave one in saved.Foes)
        {
            Fighter foe = new(this, one.Number, one.Behind, one.Dice, one.Kind);
            foe.Restore(one);
            foes.Add(foe);
        }
        foreach (RingShotSave one in saved.Shots) shots.Add(Shot.Restore(this, Among(one.By), one));
        casting = saved.Casting is CastingSave cast && barriers is not null ? new Casting(this, barriers, cast, dropsKeptUp) : null;
    }
}

/// <summary>What a save keeps of a fight in the ring.</summary>
internal sealed record RingSave(
    string ValuesJson,
    double Clock,
    int Blows,
    Vector3 You,
    Vector3 Looks,
    Vector3 Going,
    int Struck,
    int Missed,
    int Stopped,
    int YouStruck,
    int YouWereStopped,
    string? YourCame,
    float PressureLeft,
    YourSideSave Yours,
    IReadOnlyList<FighterSave> Foes,
    IReadOnlyList<RingShotSave> Shots,
    CastingSave? Casting,
    string[] Joined,
    float Over = 0,
    bool HadHearts = false,
    HearsaySave? Hearsay = null);
