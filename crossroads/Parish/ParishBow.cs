using System.Numerics;
using Crossroads.Player;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Places;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;

namespace Crossroads.Parish;

/// <summary>The player's bow, and the straw on the heath to shoot at. Its arrows are blunt, and stop at whomever they meet without doing them any harm.</summary>
internal sealed class ParishBow : IStrikeRules, IHarmRules
{
    // The mark is at the player's eyes, so an arrow starts there. It is slow, so that they can be through a door before it lands.
    private static readonly PlayerTuning Eyes = new();
    internal static readonly Attack Bow = new("bow", 40, .4f, .3f) { Speed = 14, Starts = Eyes.EyeHeight / Eyes.Height };

    private readonly ActorId player;
    private readonly Atlas atlas;
    private readonly Grounds grounds;
    private readonly Ledger ledger;
    private readonly Roster roster;
    private readonly Action hit;

    /// <param name="hit">Told when an arrow has hit the straw.</param>
    internal ParishBow(ActorId player, Ledger ledger, Roster roster, Barriers barriers, Atlas atlas, Grounds grounds, Action hit)
    {
        (this.player, this.ledger, this.roster, this.atlas, this.grounds, this.hit) = (player, ledger, roster, atlas, grounds, hit);
        Strikes = new Strikes(ledger, roster, new Harm(ledger, roster, this), barriers, this) { Log = new(who => ledger.OriginOf(who).Name) };
    }

    internal Strikes Strikes { get; }

    // They have only just asked for it. Which way they look by the next step is the way it goes.
    private bool asked;

    /// <summary>Whether the player is drawing the bow, or has yet to lower it, and whether an arrow of theirs is in the air.</summary>
    internal bool Drawn => asked || roster.TryGet(player, out Actor? actor) && actor.TryGet(out Doing? doing) && doing.Attack is not null;
    internal bool Flies => Strikes.Shots.Length > 0;

    internal void Shoot() => asked = true;

    internal void Step(float seconds, Vector3 looking)
    {
        if (asked) Strikes.Begin(player, "shoot", looking);
        asked = false;
        Strikes.Step(seconds);
    }

    public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
    {
        refusal = null;
        return deed == "shoot" ? Bow : null;
    }

    public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
    {
        why = "blunt";
        return null;
    }

    public bool Spares(ActorId who, ActorId met) => ledger.OriginOf(met).Name == "dog";

    public void Breakables(string place, Vector3 at, float reach, List<Breakable> into)
    {
        if (!atlas.Together(place, ParishMap.Heath)) return;
        Vector3 zero = grounds.InScene(ParishMap.Home.Zero);
        (Vector3 min, Vector3 max) = ParishMap.Target;
        if (Vector3.Distance(Vector3.Clamp(at, zero + min, zero + max), at) <= reach) into.Add(new Breakable(1, zero + min, zero + max));
    }

    public void Struck(ActorId who, Attack attack, Breakable met) => hit();

    // Nobody in the parish has any health to lose.
    public TrackId Health { get; } = TrackId.Parse("health");
    public bool Protects(ActorId who, ActorOrigin origin) => true;
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Down;
    public void FateChanged(in FateChange change, Actor actor) { }
}
