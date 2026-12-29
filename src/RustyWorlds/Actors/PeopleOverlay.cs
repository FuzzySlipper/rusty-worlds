using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace RustyWorlds.Actors;

/// <summary>
/// Everyone here: who they are, which way they face and what they are doing, over their heads. Those who are asleep, down or out of sight
/// are grey, and it is said of them.
/// </summary>
/// <param name="roster">Who is here.</param>
/// <param name="name">What somebody is called.</param>
/// <param name="doing">What the game has to add about them, in a few words, or null for nothing.</param>
/// <param name="reach">How far off somebody is drawn, in metres.</param>
public sealed class PeopleOverlay(Roster roster, Func<ActorId, string> name, Func<ActorId, string?>? doing = null, float reach = 60) : IOverlay
{
    public string Name => "people";
    public string Shows => "Everyone here, which way they face, and what they are doing.";

    public void Draw(Drawing on)
    {
        foreach (ActorId who in roster.Here)
        {
            Standing one = roster.StandingOf(who);
            if (!on.IsNear(one.Feet, reach) || !roster.SameGround(on.Place, one.Place) || !roster.TryGet(who, out Actor? actor) || on.IsOwn(one.Feet, one.Body)) continue;
            bool sleeps = roster.PresenceOf(who) == Presence.Asleep;
            string? hidden = actor.TryGet(out OutOfSight? where) ? where.Why : null;
            Color ink = sleeps || hidden is not null || one.Fate != Fate.Alive ? Ink.Quiet : Ink.People;
            Vector3 eyes = one.Feet + Vector3.UnitY * (one.Body.Height * .9f);
            on.Line(one.Feet, eyes, ink);
            on.Line(eyes, eyes + Facing.Forward(one.Yaw) * .6f, ink);
            string?[] says = [name(who), one.Fate == Fate.Alive ? null : one.Fate == Fate.Dead ? "dead" : "down", hidden is null ? null : $"out of sight: {hidden}", one.Fate != Fate.Alive ? null : sleeps ? "asleep" : Does(actor), doing?.Invoke(who)];
            on.Words(one.Feet + Vector3.UnitY * (one.Body.Height + .3f), string.Join(", ", says.Where(said => !string.IsNullOrEmpty(said))), ink);
        }
    }

    /// <summary>What somebody is at, by the part that says so.</summary>
    private string? Does(Actor actor)
    {
        if (!actor.TryGet(out Doing? now)) return null;
        int attacks = (now.Primary.Making is not null ? 1 : 0) + (now.LeftLane?.Making is not null ? 1 : 0) + (now.NoneLane?.Making is not null ? 1 : 0);
        if (attacks == 0)
        {
            if (now.Is != DoingIs.Free) return Named(now.Is);
            return now.Now switch { Stance.Standing => "stands", Stance.Walking => "walks", Stance.Falling => "falls", _ => null };
        }
        bool actorState = now.Is is DoingIs.Flinch or DoingIs.Stagger or DoingIs.Down;
        if (attacks == 1 && !actorState)
        {
            Doing.HandLane only = now.Primary.Making is not null ? now.Primary : now.LeftLane?.Making is not null ? now.LeftLane : now.NoneLane!;
            return SayLane(only, label: false);
        }
        List<string> parts = [];
        if (actorState) parts.Add(Named(now.Is));
        if (now.Primary.Making is not null) parts.Add(SayLane(now.Primary, label: true));
        if (now.LeftLane?.Making is not null) parts.Add(SayLane(now.LeftLane, label: true));
        if (now.NoneLane?.Making is not null) parts.Add(SayLane(now.NoneLane, label: true));
        return string.Join("; ", parts);
    }

    private string SayLane(Doing.HandLane lane, bool label)
    {
        Attack attack = lane.Making!;
        string at = lane.At is ActorId other ? $" at {name(other)}" : "";
        string prefix = !label ? "" : $"{HandLabel(lane)}: ";
        return $"{prefix}{attack.Name}{at}, {lane.IntoTotal:0.0} of {lane.Whole:0.0} s";
    }

    internal static string HandLabel(Doing.HandLane lane) => lane.Slot switch
    {
        Hands.Left => "left",
        Hands.None => "none",
        _ => lane.Takes == Hands.Both ? "both" : "right",
    };

    /// <summary>Anything but an attack, in a word.</summary>
    internal static string Named(DoingIs doing) => doing switch
    {
        DoingIs.Flinch => "flinches", DoingIs.Stagger => "staggers", DoingIs.Guard => "guards", DoingIs.Keeping => "keeps a cast up", DoingIs.Recovery => "stands open", DoingIs.Down => "down", DoingIs.Free => "free", _ => "strikes",
    };
}
