using System.Numerics;
using System.Text.Json.Nodes;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Places;
using RustyWorlds.Walking;

namespace RustyWorlds.Developing;

/// <summary>
/// Answers who somebody is, where, what they are doing and why, near or far. It says itself what the roster and the ledger have of them,
/// asks their mind if that <see cref="IExplains"/>, and then whatever else the game gives it. It changes nothing: for somebody
/// away it tells what is written, and doesn't have what happened to them since worked out.
/// </summary>
/// <param name="roster">Who is here.</param>
/// <param name="ledger">Everybody.</param>
/// <param name="name">What somebody is called.</param>
/// <param name="time">How the game says a moment of its clock.</param>
/// <param name="player">Whom <c>nearest</c> and <c>ahead</c> are counted from.</param>
/// <param name="others">What else has something to say, in the order in which it is asked.</param>
public sealed class Inspector(Roster roster, Ledger ledger, Func<ActorId, string> name, Func<double, string> time, Func<ActorId> player, params IReadOnlyList<IExplains> others)
{
    /// <summary>The nearest one, and the one most nearly before the player, in place of a name.</summary>
    public const string Nearest = "nearest", Ahead = "ahead";

    /// <summary>How far off somebody ahead may be in metres, and how far to the side, as the cosine of the angle: fifteen degrees.</summary>
    private const float Far = 60, Aside = .966f;

    /// <summary>
    /// Which way the player looks at this moment. How they stand in the roster is as of the last step, and a player can look round while the world
    /// waits. Without it that counts.
    /// </summary>
    public Func<Vector3>? Looks { get; set; }

    /// <summary>
    /// Where an actor stands when something other than the roster is authoritative (such as the player on a map road trip,
    /// <see cref="Roads.RoadTravel.Where()"/>). Returning null falls back to the roster and ledger as usual.
    /// </summary>
    public Func<ActorId, Spot?>? Where { get; set; }

    /// <summary>
    /// Optional unified location authority (<see cref="Places.Locations"/>). When set, <see cref="Data"/>, <see cref="Of"/>,
    /// and <see cref="Find"/> consult it so travelling actors report non-resident and never match abandoned-body neighbours.
    /// </summary>
    public Locations? Locations { get; set; }

    public string NameOf(ActorId who) => name(who);
    public ActorId Player => player();
    internal Roster Roster => roster;
    internal Ledger Ledger => ledger;
    internal string TimeOf(double at) => time(at);

    /// <summary>Everybody the ledger knows: those here with the nearest first, and then the others by name.</summary>
    public IReadOnlyList<ActorId> Everybody =>
    [
        .. roster.Here.OrderBy(FromPlayer).ThenBy(name, StringComparer.Ordinal),
        .. ledger.Lines.Where(line => !line.Over && roster.PresenceOf(line.Id) == Presence.Away).Select(line => line.Id).OrderBy(name, StringComparer.Ordinal),
    ];

    /// <summary>Whom somebody means: by name, by number, <see cref="Nearest"/> or <see cref="Ahead"/>. Null when it is nobody.</summary>
    public ActorId? Find(string said)
    {
        ActorId you = player();
        if (said is Nearest or Ahead)
        {
            if (Locations is not null && !Locations.HasLiveBody(you)) return null;
            Spot? ownSpot = Where?.Invoke(you) ?? Locations?.SpotOf(you);
            if (ownSpot is null && roster.PresenceOf(you) == Presence.Away) return null;
            Vector3 ownFeet = ownSpot is Spot at ? roster.InScene(at.Place, at.Feet) : roster.StandingOf(you).Feet;
            float ownYaw = ownSpot?.Yaw ?? roster.StandingOf(you).Yaw;
            Vector3 way = Facing.Forward(Looks is null ? ownYaw : Facing.Yaw(Looks(), ownYaw));
            ActorId[] others = [.. roster.Here.Where(who => who != you && (Locations is null || Locations.ShareLiveGround(who, you)) && FromPlayer(who) <= Far).OrderBy(FromPlayer)];
            if (said == Nearest) return others.Length > 0 ? others[0] : null;
            (ActorId Who, float To)[] ahead = [.. others.Select(who => (who, Toward(SceneFeet(who) - ownFeet, way))).Where(one => one.Item2 >= Aside)];
            return ahead.Length > 0 ? ahead.MaxBy(one => one.To).Who : null;
        }
        foreach (ActorId who in Everybody) if (string.Equals(name(who), said, StringComparison.OrdinalIgnoreCase)) return who;
        return ulong.TryParse(said, out ulong number) && ledger.Knows(new ActorId(number)) ? new ActorId(number) : null;
    }

    /// <summary>
    /// The same as data, for a tool: who it is, whether they are here, and where they are: in their place, and in the scene if that is on the same ground as the player. Each line
    /// has what it answers, and is in the words of the other answer.
    /// </summary>
    public JsonObject Data(ActorId who)
    {
        Location? loc = Locations?.Of(who);
        bool here = loc?.HasLiveBody ?? roster.PresenceOf(who) != Presence.Away;
        Spot? authoritative = Where?.Invoke(who) ?? (loc is { IsTravelling: true } ? loc.Value.Spot : null);
        Standing? standing = authoritative is null && here ? roster.StandingOf(who) : null;
        Spot? spot = authoritative ?? loc?.Spot ?? roster.Where(who);
        string? place = standing?.Place ?? spot?.Place;
        Location? playerLoc = Locations?.Of(player());
        Spot? playerSpot = Where?.Invoke(player()) ?? (playerLoc is { IsTravelling: true } ? playerLoc.Value.Spot : null);
        string? players = playerSpot?.Place ?? (playerLoc is not null
            ? (playerLoc.Value.HasLiveBody ? playerLoc.Value.PlaceName : null)
            : (roster.PresenceOf(player()) == Presence.Away ? null : roster.StandingOf(player()).Place));
        bool sameLiveScene = Locations is null || (who == player() || (here && playerLoc?.HasLiveBody == true));
        Vector3? feet = authoritative is Spot over
            ? (players is not null && sameLiveScene && roster.SameGround(over.Place, players) ? roster.InScene(over.Place, over.Feet) : null)
            : (sameLiveScene ? standing?.Feet : null) ?? (spot is Spot at && players is not null && sameLiveScene && roster.SameGround(at.Place, players) ? roster.InScene(at.Place, at.Feet) : null);
        Vector3? own = standing is Standing one ? roster.InPlace(one.Place, one.Feet) : spot?.Feet;
        return new()
        {
            // A number of this size doesn't survive as a number in every language.
            ["name"] = name(who), ["number"] = $"{who.Value}", ["here"] = here, ["place"] = place, ["inPlace"] = Point(own), ["feet"] = Point(feet),
            ["yawDegrees"] = (standing?.Yaw ?? spot?.Yaw) * 180 / MathF.PI,
            ["lines"] = new JsonArray([.. Of(who).Lines.Select(one => new JsonObject { ["about"] = one.About.ToString().ToLowerInvariant(), ["line"] = one.Line })]),
        };

        static JsonArray? Point(Vector3? at) => at is Vector3 point ? new(point.X, point.Y, point.Z) : null;
    }

    /// <summary>Everything there is to say of somebody.</summary>
    public Inspected Of(ActorId who)
    {
        Inspected of = new(who, roster.TryGet(who, out Actor? actor) ? actor : null, roster.Now, name, time);
        ActorOrigin origin = ledger.OriginOf(who);
        of.Add(About.Who, $"{name(who)}, {origin.Kind switch { OriginKind.Made => "made here", OriginKind.Born => $"born to {origin.Name}", _ => $"always there as {origin.Name}" }}, number {who.Value}");
        Fate fate = ledger.FateOf(who);
        of.Add(About.Is, fate == Fate.Alive ? "alive" : $"{fate.ToString().ToLowerInvariant()} since {time(ledger.FateSince(who))}");
        if (actor is not null && Locations?.IsTravelling(who) != true) Here(of, actor, fate);
        else Away(of);
        if (actor?.TryGet(out IMind? mind) == true && fate == Fate.Alive && mind is IExplains knows) knows.Explain(of);
        foreach (IExplains other in others) other.Explain(of);
        return of;
    }

    private void Here(Inspected of, Actor actor, Fate fate)
    {
        ActorId who = of.Who;
        string far = who == player() || float.IsInfinity(FromPlayer(who)) ? "" : $", {FromPlayer(who):0.0} m from the player";
        if (Where?.Invoke(who) is Spot authoritative)
            of.Add(About.Where, $"here{Place(authoritative.Place)} at {Point(authoritative.Feet)}, facing {Degrees(authoritative.Yaw):0}°{far}");
        else
        {
            Standing one = roster.StandingOf(who);
            of.Add(About.Where, $"here{Place(one.Place)} at {Point(roster.Where(who)!.Value.Feet)}, facing {Degrees(one.Yaw):0}°{far}");
        }
        if (Locations?.Of(who) is { InApartPlace: true, ReturnSpot: Spot ret })
            of.Add(About.Where, $"returns to {ret.Place} at {Point(ret.Feet)}");
        if (fate == Fate.Alive && roster.PresenceOf(who) == Presence.Asleep) of.Add(About.Does, "asleep: they take no part in the steps");
        if (actor.TryGet(out OutOfSight? hidden)) of.Add(About.Where, $"out of sight: {hidden.Why}");
        if (Sent(ledger.WhereaboutsOf(who)) is string sent) of.Add(About.Where, sent);
        if (fate != Fate.Alive || !actor.TryGet(out Doing? doing)) return;
        int attacks = (doing.Primary.Making is not null ? 1 : 0) + (doing.LeftLane?.Making is not null ? 1 : 0) + (doing.NoneLane?.Making is not null ? 1 : 0);
        bool actorState = doing.Is is DoingIs.Flinch or DoingIs.Stagger or DoingIs.Down;
        if (attacks == 0) of.Add(About.Does, doing.Is == DoingIs.Free ? doing.Now.ToString().ToLowerInvariant() : PeopleOverlay.Named(doing.Is));
        else if (attacks == 1 && !actorState)
        {
            Doing.HandLane only = doing.Primary.Making is not null ? doing.Primary : doing.LeftLane?.Making is not null ? doing.LeftLane : doing.NoneLane!;
            Attack attack = only.Making!;
            of.Add(About.Does, $"{attack.Name}, {only.IntoTotal:0.0} of {only.Whole:0.0} s, {(only.IntoTotal < attack.WindUp ? "still coming" : "it has fallen")}");
            if (only.At is ActorId at) of.Add(About.After, name(at));
        }
        else
        {
            if (actorState) of.Add(About.Does, PeopleOverlay.Named(doing.Is));
            ActorId? seenTarget = null;
            InspectLane(of, doing.Primary, ref seenTarget);
            if (doing.LeftLane is Doing.HandLane left) InspectLane(of, left, ref seenTarget);
            if (doing.NoneLane is Doing.HandLane none) InspectLane(of, none, ref seenTarget);
        }
    }

    private void InspectLane(Inspected of, Doing.HandLane lane, ref ActorId? seenTarget)
    {
        if (lane.Making is not Attack attack) return;
        of.Add(About.Does, $"{PeopleOverlay.HandLabel(lane)}: {attack.Name}, {lane.IntoTotal:0.0} of {lane.Whole:0.0} s, {(lane.IntoTotal < attack.WindUp ? "still coming" : "it has fallen")}");
        if (lane.At is ActorId at && at != seenTarget)
        {
            of.Add(About.After, name(at));
            seenTarget = at;
        }
    }

    private void Away(Inspected of)
    {
        Location? loc = Locations?.Of(of.Who);
        if (loc is { IsTravelling: true, Spot: Spot travelling })
        {
            of.Add(About.Where, $"travelling{Place(travelling.Place)} at {Point(travelling.Feet)}, facing {Degrees(travelling.Yaw):0}°");
            return;
        }
        Whereabouts? written = ledger.WhereaboutsOf(of.Who);
        of.Add(About.Where, (Where?.Invoke(of.Who) ?? loc?.Spot ?? roster.Where(of.Who)) is Spot spot ? $"away{Place(spot.Place)} at {Point(spot.Feet)}" : written is null ? "away, at home, where their day has them" : "away");
        if (Sent(written) is string sent) of.Add(About.Where, sent);
    }

    private string? Sent(Whereabouts? written) => written?.Kind switch
    {
        WhereKind.Company => $"in the company of {name(written.With!.Value)}",
        WhereKind.Directed => $"where {written.Why} has them",
        WhereKind.Nowhere => $"nowhere: {written.Why}",
        _ => null,
    };

    /// <summary>How far somebody here is from the player, or without end when they are on other ground.</summary>
    private float FromPlayer(ActorId who)
    {
        ActorId you = player();
        if (Locations is not null)
        {
            if (!Locations.ShareLiveGround(you, who)) return float.PositiveInfinity;
            (Standing a, Standing b) = (roster.StandingOf(you), roster.StandingOf(who));
            return Vector3.Distance(a.Feet, b.Feet);
        }
        if (Where?.Invoke(you) is Spot ownSpot)
        {
            Spot? otherSpot = Where?.Invoke(who) ?? roster.Where(who);
            if (otherSpot is not Spot target || !roster.SameGround(ownSpot.Place, target.Place)) return float.PositiveInfinity;
            return Vector3.Distance(roster.InScene(ownSpot.Place, ownSpot.Feet), roster.InScene(target.Place, target.Feet));
        }
        if (roster.PresenceOf(you) == Presence.Away) return float.PositiveInfinity;
        (Standing own, Standing one) = (roster.StandingOf(you), roster.StandingOf(who));
        return roster.SameGround(own.Place, one.Place) ? Vector3.Distance(own.Feet, one.Feet) : float.PositiveInfinity;
    }

    private Vector3 SceneFeet(ActorId who) => (Where?.Invoke(who) ?? Locations?.SpotOf(who)) is Spot at ? roster.InScene(at.Place, at.Feet) : roster.StandingOf(who).Feet;

    private static float Toward(Vector3 off, Vector3 way)
    {
        off.Y = 0;
        return off.LengthSquared() < .0001f ? 1 : Vector3.Dot(Vector3.Normalize(off), way);
    }

    private static string Place(string place) => place.Length == 0 ? "" : $" in {place}";
    private static string Point(Vector3 at) => $"{at.X:0.0} {at.Y:0.0} {at.Z:0.0}";
    private static float Degrees(float yaw) => (yaw * 180 / MathF.PI % 360 + 360) % 360;
}
