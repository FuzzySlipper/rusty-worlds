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
        if (now.Attack is null && now.Is != DoingIs.Free) return Named(now.Is);
        if (now.Attack is not Attack attack) return now.Now switch { Stance.Standing => "stands", Stance.Walking => "walks", Stance.Falling => "falls", _ => null };
        string at = now.At is ActorId other ? $" at {name(other)}" : "";
        return $"{attack.Name}{at}, {now.Into:0.0} of {now.Whole:0.0} s";
    }

    /// <summary>Anything but an attack, in a word.</summary>
    internal static string Named(DoingIs doing) => doing switch
    {
        DoingIs.Flinch => "flinches", DoingIs.Stagger => "staggers", DoingIs.Guard => "guards", DoingIs.Keeping => "keeps a cast up", DoingIs.Recovery => "stands open", DoingIs.Down => "down", DoingIs.Free => "free", _ => "strikes",
    };
}
