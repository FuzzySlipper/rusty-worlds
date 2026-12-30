using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>What kept a blow from somebody. The first is the nearest to landing, and of several moments or people the nearest counts.</summary>
internal enum Kept { ByTheRules, Between, Beside, Spared, TooFar, OutOfSight, Gone }

/// <summary>Somebody whom a blow didn't land on.</summary>
/// <param name="Is">What kept it from them.</param>
/// <param name="Who">Who they are.</param>
/// <param name="Stood">Where they stood, in the striker's place.</param>
/// <param name="Body">How much room they take.</param>
/// <param name="By">By how much it missed them, in metres, or for a swing past them in radians.</param>
/// <param name="Off">How far they were from the middle of a swing, in radians.</param>
/// <param name="Side">On which side of it they were.</param>
internal readonly record struct KeptFrom(Kept Is, ActorId Who, Vector3 Stood, BodySize Body, float By, float Off, string? Side);

/// <summary>What is noted of one blow or shot while it is under way. It is only made while the log is on.</summary>
internal sealed class Nearly(ActorId? whom)
{
    private Vector3 from, to;

    /// <summary>Whom it is meant for, if anyone in particular, and how much room they take.</summary>
    internal ActorId? Whom => whom;
    internal BodySize Body { get; set; }

    /// <summary>Where they stood when it began, and whether it would have met them there.</summary>
    internal Vector3? First { get; set; }
    internal bool WouldHaveMet { get; set; }

    /// <summary>Whether it is a blow with a <see cref="Lunge"/>. That is asked at many moments, and the one at which it came nearest counts, whether it was too far or beside then.</summary>
    internal bool Comes { get; init; }

    /// <summary>Where it began and where it went to, at the moment at which it came nearest.</summary>
    internal Vector3 From { get; private set; }
    internal Vector3 To { get; private set; }

    /// <summary>What kept it from whoever it came nearest to.</summary>
    internal KeptFrom? Best { get; private set; }

    /// <summary>What was in between, and where.</summary>
    internal (string What, Vector3 At)? Wall { get; set; }

    /// <summary>What the game said when it was a miss after all.</summary>
    internal string? Why { get; private set; }

    /// <summary>Whom it has struck.</summary>
    internal List<ActorId> Met { get; } = [];
    internal List<Hit> Struck { get; } = [];

    /// <summary>What a shot has gone through.</summary>
    internal List<string> Through { get; } = [];

    /// <summary>The place whose coordinates all of it is in: the striker's.</summary>
    internal string Place { get; private set; } = "";

    /// <summary>It goes from here to there now.</summary>
    internal void Goes(string place, Vector3 from, Vector3 to)
    {
        (Place, this.from, this.to) = (place, from, to);
        if (Best is null) (From, To) = (from, to);
    }

    /// <summary>Where a shot has come to its end.</summary>
    internal void Ends(Vector3 at) => To = to = at;

    /// <summary>Notes it, if it is about the one it is meant for, and nearer to landing than what was noted before. Answers whether it was.</summary>
    internal bool Notes(in KeptFrom one)
    {
        if (whom is ActorId meant && meant != one.Who || Best is KeptFrom best && (Rank(best.Is) < Rank(one.Is) || Rank(best.Is) == Rank(one.Is) && best.By <= one.By)) return false;
        (Best, From, To) = (one, from, to);
        return true;
    }

    private Kept Rank(Kept one) => !Comes ? one : one switch { Kept.Spared => Kept.Beside, Kept.Beside or Kept.TooFar => Kept.TooFar, _ => one };

    /// <summary>Something solid stopped it, and nobody whom it came near matters.</summary>
    internal void IsStopped((string What, Vector3 At) by) => (Best, Wall, From, To) = (null, by, from, to);

    /// <summary>It has come to somebody without hurting them, or to nobody, as something cast may.</summary>
    internal void Reaches(ActorId? who, string named)
    {
        if ((who ?? whom) is ActorId one) Met.Add(one);
        Struck.Add(new(named, 0));
    }

    internal void Refused(in KeptFrom one, string? why)
    {
        if (Notes(one)) Why = why;
    }
}

// Why a blow didn't land is noted for the log where that is decided. None of this runs while the log is off, and it changes nothing.
public sealed partial class Strikes
{
    /// <summary>How far beyond its reach a blow that is meant for nobody still finds the nearest, in metres.</summary>
    private const float Further = 3;

    /// <summary>How near a shot that is meant for nobody has to pass somebody to be about them and not about the wall behind, in metres.</summary>
    private const float Close = 1;

    /// <summary>What a <see cref="Breakable"/> is called there.</summary>
    private const string Thing = "something that breaks";

    /// <summary>Every attack that is noted and hasn't fallen yet, to find those that never will.</summary>
    private readonly List<(ActorId Who, Doing Doing, Doing.HandLane Lane, Attack Attack, Nearly Nearly)> underWay = [];

    /// <summary>Where the last blows are kept with why they missed, while a developer wants that. Null in a game that has no such thing.</summary>
    public StrikeLog? Log { get; init; }

    private Nearly? Note(in Standing own, Doing doing, Doing.HandLane lane)
    {
        if (Log is not { IsOn: true }) return lane.Nearly = null;
        if (lane.Nearly is not null) return lane.Nearly;
        Attack attack = lane.Making!;
        Nearly nearly = new(lane.At) { Comes = attack.Lunge is not null };
        Vector3 from = StartOf(own.Who, attack, own);
        nearly.Goes(own.Place, roster.InPlace(own.Place, from), roster.InPlace(own.Place, from + Flat(lane.Aim) * attack.Reach));
        if (lane.At is ActorId at && Here(at, own.Place) is Standing met)
        {
            (nearly.First, nearly.Body) = (roster.InPlace(own.Place, met.Feet), met.Body);
            nearly.WouldHaveMet = attack.Lunge is null && met.From(from) <= attack.Reach && (attack.Speed > 0 || attack.Cast is { To: CastTo.Line } ? Past(from, lane.Aim, met.Feet, met.Body, attack.Girth, out _, out _) <= 0 : Toward(attack, lane.Aim, met.Middle - from, met.Body.Radius, out _, out _));
        }
        underWay.Add((own.Who, doing, lane, attack, nearly));
        return lane.Nearly = nearly;
    }

    /// <summary>They have committed themselves. From now on it only depends on the one it is meant for whether it meets them, so that is where they stood first.</summary>
    private void NoteCommitted(Nearly nearly, string place)
    {
        if (nearly.Whom is ActorId whom && Here(whom, place) is Standing met) nearly.First = roster.InPlace(place, met.Feet);
    }

    /// <summary>By how much one moment of a strike with a <see cref="Lunge"/> misses the one it is meant for, or anybody if that is nobody.</summary>
    private void NoteNear(Nearly nearly, in Standing own, Lunge lunge, in Striker by, float into, Doing.HandLane lane)
    {
        nearly.Goes(own.Place, roster.InPlace(own.Place, own.Middle), roster.InPlace(own.Place, own.Middle + by.Ahead * lunge.Curve.Climax));
        // Before it counts as far as it is seen the arm is still up, and how near that is to somebody says nothing.
        if (into < lunge.Curve.GrowsFrom) return;
        if (nearly.Whom is not ActorId whom)
        {
            foreach (ref readonly Standing one in near.All)
                if (one.Who != own.Who && one.Fate is not (Fate.Dead or Fate.Removed) && !lane.Struck.Contains(one.Who)) nearly.Notes(Missed(lunge, one, own.Place, by, into));
            return;
        }
        if (lane.Struck.Contains(whom) || Here(whom, own.Place) is not Standing met) return;
        nearly.Notes(Missed(lunge, met, own.Place, by, into));
        if (nearly.First is Vector3 first) nearly.WouldHaveMet |= lunge.Near(into, by, roster.InScene(own.Place, first), met.Body, HowStruck(whom)).Meets;
    }

    private KeptFrom Missed(Lunge lunge, in Standing met, string place, in Striker by, float into)
    {
        StruckAt at = HowStruck(met.Who);
        LungeNear now = lunge.Near(into, by, met.Feet, met.Body, at);
        (float misses, bool far) = (now.Blade, now.Ahead > lunge.Curve.Drawn);
        if (at.Smear && lunge.Curve.Reaches(into) is > 0 and float reaches)
        {
            float beyond = MathF.Max(now.Ahead - reaches, -now.Ahead), beside = MathF.Abs(now.Aside) - lunge.Curve.ToSide;
            (float smear, bool further) = lunge.Curve.From != SwingsFrom.Ahead ? (now.Gap, now.Beyond) : (new Vector2(MathF.Max(0, beyond), MathF.Max(0, beside)).Length(), now.Ahead > reaches && beyond > beside);
            float level = MathF.Max(0, smear), high = MathF.Abs(now.Above);
            (misses, far) = (new Vector2(level, high).Length(), further);
            if (high > level) return Of(met, place, Kept.Beside, misses, side: now.Above > 0 ? "under" : "over");
        }
        return Of(met, place, far ? Kept.TooFar : Kept.Beside, MathF.Max(0, misses), side: far ? null : now.Aside > 0 ? "right" : "left");
    }

    /// <summary>It leaves now. Whoever strikes at the controls has turned since they began, so whom it would meet counts from here.</summary>
    private void NoteLoosed(Nearly nearly, in Standing own, Doing.HandLane lane)
    {
        if (lane.At is not ActorId at || Here(at, own.Place) is not Standing met) return;
        Attack attack = lane.Making!;
        Vector3 from = StartOf(own.Who, attack, own);
        if (met.From(from) <= attack.Reach && Past(from, lane.Aim, met.Feet, met.Body, attack.Girth, out _, out _) <= 0) (nearly.First, nearly.WouldHaveMet) = (roster.InPlace(own.Place, met.Feet), true);
        nearly.Goes(own.Place, roster.InPlace(own.Place, from), roster.InPlace(own.Place, from));
    }

    /// <summary>For a shot that was in the air already when the log was switched on.</summary>
    private static Nearly Note(in Shot shot)
    {
        Nearly nearly = new(shot.Whom);
        nearly.Goes(shot.Place, shot.At - shot.Way * shot.Gone, shot.At);
        return nearly;
    }

    private Standing? Here(ActorId who, string place)
    {
        if (roster.PresenceOf(who) == Presence.Away) return null;
        Standing one = StandingOf(who);
        return roster.SameGround(place, one.Place) ? one : null;
    }

    private KeptFrom Of(in Standing met, string place, Kept what, float by = 0, float off = 0, string? side = null) => new(what, met.Who, roster.InPlace(place, met.Feet), met.Body, by, off, side);

    private void NoteBetween(Nearly nearly, in KeptFrom one, in SpatialHit wall)
    {
        if (nearly.Notes(one)) nearly.Wall = (Log!.NameOf(wall), wall.Point);
    }

    /// <summary>Notes those whom a swing had no reason to look at, because they are beyond its reach or not there.</summary>
    private void NoteBeyond(Nearly nearly, in Standing own, Attack attack, Vector3 from, Doing.HandLane lane)
    {
        if (nearly.Whom is ActorId whom)
        {
            if (lane.Struck.Contains(whom)) return;
            if (Here(whom, own.Place) is not Standing met) nearly.Notes(new(Kept.Gone, whom, nearly.First ?? nearly.From, nearly.Body, 0, 0, null));
            else if (met.Fate is Fate.Dead or Fate.Removed) nearly.Notes(Of(met, own.Place, Kept.Gone));
            else if (met.From(from) is float far && far > attack.Reach) nearly.Notes(Of(met, own.Place, Kept.TooFar, far - attack.Reach));
            // Of anybody else whom it can meet at all the swing has said why it didn't.
            else nearly.Notes(Of(met, own.Place, Kept.OutOfSight));
        }
        else if (lane.Struck.Count == 0)
        {
            roster.Near(own.Place, from, attack.Reach + Further, Log!.Near);
            foreach (ref readonly Standing met in Log.Near.All)
                if (met.Who != own.Who && met.Fate is not (Fate.Dead or Fate.Removed) && met.From(from) is float far && far > attack.Reach) nearly.Notes(Of(met, own.Place, Kept.TooFar, far - attack.Reach));
        }
    }

    /// <summary>Notes whom a shot has flown past on so much of its way.</summary>
    private void NotePassed(Nearly nearly, in Shot shot, Vector3 from, float far, ActorId? met)
    {
        foreach (Standing one in Meant(nearly, shot, from + shot.Way * (far / 2), far / 2 + shot.Attack.Girth))
        {
            float by = Past(from, shot.Way, one.Feet, one.Body, shot.Attack.Girth, out float along, out string? side);
            // One whom it was let past isn't one whom it went beside.
            if (one.Who != met && along > 0 && along <= far && (by > 0 || nearly.Best is not { Is: Kept.Spared })) nearly.Notes(Of(one, shot.Place, Kept.Beside, by, side: side));
        }
    }

    /// <summary>Notes those whom a shot hadn't come to yet when it was over: they were behind a wall, too far off, or it would have gone past them too.</summary>
    private void NoteAhead(Nearly nearly, in Shot shot, Meeting? meets, in SpatialHit wall)
    {
        // Another who was struck in their stead was in the way.
        if (nearly.Whom is ActorId whom && meets?.Who is ActorId other && other != whom && Here(whom, shot.Place) is Standing behind)
        {
            Vector3 stopped = roster.InScene(shot.Place, nearly.To);
            float past = Past(stopped, shot.Way, behind.Feet, behind.Body, shot.Attack.Girth, out float on, out string? beside);
            if (past > 0 || on <= 0) nearly.Notes(Of(behind, shot.Place, Kept.Beside, past, side: beside));
            else if (nearly.Notes(Of(behind, shot.Place, Kept.Between))) nearly.Wall = (Name(other), stopped);
            return;
        }
        if (meets is { Who: not null } or { Thing: not null }) return;
        Vector3 at = roster.InScene(shot.Place, nearly.To);
        foreach (Standing one in Meant(nearly, shot, at, 0))
        {
            float by = Past(at, shot.Way, one.Feet, one.Body, shot.Attack.Girth, out float along, out string? side);
            if (along <= 0)
            {
                // It was never on its way to them. If it has flown past them that is noted.
                if (nearly.Best is null && nearly.Whom is not null) nearly.Notes(Of(one, shot.Place, Kept.Beside, by, side: side));
            }
            else if (by > 0) nearly.Notes(Of(one, shot.Place, Kept.Beside, by, side: side));
            else if (wall.Present) NoteBetween(nearly, Of(one, shot.Place, Kept.Between), wall);
            else nearly.Notes(Of(one, shot.Place, Kept.TooFar, one.From(at)));
        }
        // One that is meant for nobody and passed everybody by far is about the wall that it flew into.
        if (wall.Present && (nearly.Best is null || nearly is { Whom: null, Best: { Is: Kept.Beside, By: > Close } })) nearly.IsStopped((Log!.NameOf(wall), wall.Point));
    }

    /// <summary>The one a shot is meant for, or whoever is near if it is meant for nobody.</summary>
    private IEnumerable<Standing> Meant(Nearly nearly, Shot shot, Vector3 at, float reach)
    {
        if (nearly.Whom is ActorId whom) return Here(whom, shot.Place) is Standing { Fate: not (Fate.Dead or Fate.Removed) } one ? [one] : [];
        roster.Near(shot.Place, at, reach + Further, Log!.Near);
        return Log.Near.Found.Where(one => one.Who != shot.By && one.Fate is not (Fate.Dead or Fate.Removed));
    }

    /// <summary>Keeps the attacks of those who have taken no part in this step, because they fell, fell asleep or left.</summary>
    private void KeepLost()
    {
        for (int i = underWay.Count - 1; i >= 0; i--)
        {
            (ActorId who, Doing doing, Doing.HandLane lane, Attack attack, Nearly nearly) = underWay[i];
            if (lane.Nearly == nearly && doing.Seen == step && ReferenceEquals(lane.Making, attack)) continue;
            underWay.RemoveAt(i);
            if (lane.Nearly != nearly) continue;
            KeepLost(who, attack, nearly, doing);
            lane.Nearly = null;
        }
    }

    private void KeepLost(ActorId who, Attack attack, Nearly nearly, Doing? now = null) => Keep(who, attack, nearly, WhyMissed.BrokenOff,
        ledger.FateIfKnown(who) is not Fate.Alive ? "because they went down first" : roster.PresenceOf(who) == Presence.Away ? "because they left"
        : now is null || now.Seen != step ? "because they fell asleep" : now.Is switch { DoingIs.Flinch => "because a hit had them flinch", DoingIs.Stagger => "because a hit had them stagger", _ => "because they gave it up" });

    /// <summary>It is over, and goes into the log.</summary>
    /// <param name="who">Who struck.</param>
    /// <param name="attack">With what.</param>
    /// <param name="nearly">What was noted of it, or null while the log is off.</param>
    /// <param name="over">Why it was over before it could land, or null if it could.</param>
    /// <param name="also">What there is to add to that.</param>
    private void Keep(ActorId who, Attack attack, Nearly? nearly, string? over = null, string? also = null)
    {
        if (nearly is null || Log is not { IsOn: true }) return;
        bool meant = nearly.Whom is not null, met = nearly.Whom is ActorId one ? nearly.Met.Contains(one) : nearly.Met.Count > 0 || nearly.Struck.Count > 0;
        // One that is meant for somebody and strikes another says why it missed the first.
        KeptFrom? best = met ? null : nearly.Best;
        ActorId? whom = nearly.Whom ?? best?.Who;
        bool stepped = best is { Is: Kept.Beside or Kept.TooFar } && nearly.WouldHaveMet && Vector3.Distance(best.Value.Stood, nearly.First!.Value) > LoggedStrike.AStep;
        string why = met ? "" : over ?? (stepped ? WhyMissed.SteppedAway : best?.Is switch
        {
            Kept.ByTheRules => nearly.Why ?? WhyMissed.ByTheRules,
            Kept.Between => WhyMissed.Between,
            Kept.Beside => WhyMissed.Beside,
            Kept.Spared => WhyMissed.Spared,
            Kept.TooFar => WhyMissed.TooFar,
            Kept.OutOfSight => WhyMissed.OutOfSight,
            Kept.Gone => WhyMissed.Gone,
            _ => nearly.Wall is not null ? WhyMissed.Between : meant ? WhyMissed.Gone : WhyMissed.Nobody,
        });
        // A swing across the floor misses by an angle, and everything else by so many metres.
        bool swings = attack is { Speed: <= 0, Lunge: null, Cast: null }, beside = over is null && best is { Is: Kept.Beside }, tooFar = over is null && best is { Is: Kept.TooFar };
        Log.Add(new LoggedStrike
        {
            By = Name(who), With = attack.Name, IsShot = attack.Speed > 0, Whom = whom is ActorId named ? Name(named) : null, WasMeant = meant, Struck = nearly.Struck, Through = nearly.Through, Why = why, Also = also,
            Metres = tooFar || beside && !swings ? best!.Value.By : null, Degrees = beside && swings ? Degrees(best!.Value.By) : null, Off = beside && swings ? Degrees(best!.Value.Off) : null, Side = beside ? best!.Value.Side : null,
            Between = why == WhyMissed.Between ? nearly.Wall?.What : null, StoppedAt = why == WhyMissed.Between && nearly.Wall is var (_, at) ? roster.InPlace(nearly.Place, at) : null,
            Place = nearly.Place, From = nearly.From, To = nearly.To, HalfArc = swings ? attack.HalfArc : 0, Outline = over is null ? OutlineOf(who, attack, whom, nearly.Place) : null, Stood = best?.Stood ?? nearly.First, StoodFirst = nearly.First, Body = best?.Body ?? nearly.Body,
        });
    }

    private List<Vector3>? OutlineOf(ActorId who, Attack attack, ActorId? whom, string place)
    {
        if (attack.Lunge is not Lunge lunge || Here(who, place) is not Standing own) return null;
        return lunge.Outline(new(roster.InPlace(place, own.Feet), own.Yaw, lunge.Leaps), whom is ActorId met ? HowStruck(met) : default);
    }

    private string Name(ActorId who) => ledger.Knows(who) ? Log!.NameOf(who) : who.ToString();

    /// <summary>
    /// By how much a line goes past somebody where it comes nearest to them, in metres, and nothing if it meets them.
    /// </summary>
    /// <param name="from">Where it begins.</param>
    /// <param name="way">Which way it goes, one metre long.</param>
    /// <param name="feet">Where they stand.</param>
    /// <param name="body">How much room they take.</param>
    /// <param name="girth">How thick it is.</param>
    /// <param name="along">After how many metres it comes nearest. Below nothing they are behind it, and then it is measured from its beginning.</param>
    /// <param name="side">On which side of it they are, or whether it goes over or under them.</param>
    private static float Past(Vector3 from, Vector3 way, Vector3 feet, BodySize body, float girth, out float along, out string? side)
    {
        Vector2 flat = new(way.X, way.Z), to = new(feet.X - from.X, feet.Z - from.Z);
        along = flat.LengthSquared() < .000001f ? 0 : Vector2.Dot(to, flat) / flat.LengthSquared();
        float gone = MathF.Max(0, along), at = from.Y + way.Y * gone;
        float beside = MathF.Max(0, (to - flat * gone).Length() - body.Radius - girth), over = at - girth - feet.Y - body.Height, under = feet.Y - at - girth, high = MathF.Max(0, MathF.Max(over, under));
        side = high > beside ? over > 0 ? "over" : "under" : SideOf(way, feet - from);
        return MathF.Sqrt(beside * beside + high * high);
    }

    private static string SideOf(Vector3 aim, Vector3 way) => aim.X * way.Z - aim.Z * way.X > 0 ? "right" : "left";
    private static Vector3 Flat(Vector3 way) => way with { Y = 0 } is var flat && flat.LengthSquared() > .000001f ? Vector3.Normalize(flat) : default;
    private static float Degrees(float radians) => radians * 180 / MathF.PI;
}
