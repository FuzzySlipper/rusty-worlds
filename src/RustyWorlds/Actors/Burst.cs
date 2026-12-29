using System.Numerics;
using Rusty.Engine;

namespace RustyWorlds.Actors;

/// <summary>
/// Something that goes off, with the game's numbers, in metres and seconds: a grenade, a barrel of powder, a fireball. It hits as an attack does, and by the same steps
/// from a hit to a wound.
/// </summary>
/// <param name="With">
/// What it hits with. Its reach is how far the blast goes, its push how far it throws a man who stands right beside it, and <see cref="Attack.As"/> what a wall takes it for.
/// How long an attack takes means nothing here.
/// </param>
public sealed record Charge(Attack With)
{
    /// <summary>What the game knows it by, which is also how a save has it.</summary>
    public string Name => With.Name;

    /// <summary>Whether it is as strong at the edge as in the middle. Otherwise nothing is left of it at the edge.</summary>
    public bool Even { get; init; }

    /// <summary>From how much of it on people stagger, if it is a heavy one (<see cref="Attack.Heavy"/>). Whoever gets less only flinches.</summary>
    public float StaggersFrom { get; init; } = .35f;

    /// <summary>How long it burns before it goes off, once it is lit.</summary>
    public float Fuse { get; init; } = 2;

    // How it flies when it is thrown, and rolls.

    /// <summary>How far its middle is from its skin.</summary>
    public float Radius { get; init; } = .06f;

    /// <summary>What share of its speed against something it keeps as it bounces off it, and what share of its speed along it.</summary>
    public float Bounces { get; init; } = .3f;
    public float Slides { get; init; } = .7f;

    /// <summary>How fast it falls and how fast it slows down as it rolls, in metres a second for each second.</summary>
    public float Falls { get; init; } = 9.81f;
    public float Slows { get; init; } = 2.5f;
}

/// <summary>
/// Something that goes off here and now. It hurts whom it reaches by the game's own numbers. The Engine's <c>Blast</c> is another thing: the pressure that runs through rooms
/// made of cubes, which a game may let off at the same spot for what breaks and what is heard.
/// </summary>
/// <param name="Of">What it is.</param>
/// <param name="Place">The place it is in, whose coordinates the rest is in.</param>
/// <param name="At">Its middle.</param>
/// <param name="By">Whose it is, or null for nobody's, such as a trap or a barrel left too near the stove.</param>
public readonly record struct Burst(Charge Of, string Place, Vector3 At, ActorId? By = null)
{
    /// <summary>
    /// Which way is away from what it burst on: up from a floor, back from a wall. It is looked out from a little that way, or whatever it lies against would shut everybody out.
    /// </summary>
    public Vector3 Off { get; init; } = Vector3.UnitY;

    /// <summary>
    /// What burst, if that was a thing in the scene, such as a barrel: its own box is in nobody's way. If something had set it off already and it still burned, it goes off now
    /// and not once more after that, and belongs to whoever set it off first. In the coordinates of the place, like the rest.
    /// </summary>
    public Breakable? Thing { get; init; }

    /// <summary>
    /// Which deed began this blast (from <see cref="Attack.Deed"/>), or 0 when none did.
    /// What a blast sets off in a chain keeps this number, so it says which deed began the chain and not what burst:
    /// a game that keeps a spell's strength under it must check <see cref="Of"/>'s name too, or a chained barrel gets that strength.
    /// </summary>
    public ulong Deed { get; init; }

    /// <summary>A shot that bursts where it ended.</summary>
    public static Burst Where(in ShotEnd end, Charge of) => new(of, end.Shot.Place, end.Shot.At, end.Shot.By) { Off = end.Wall is SpatialHit wall ? wall.Normal : -end.Shot.Way, Deed = end.Shot.Attack.Deed };
}

/// <summary>Something that burns and is about to go off: thrown, rolling, lying there or still in a hand.</summary>
/// <param name="Of">What it is.</param>
/// <param name="Place">The place it is in, whose coordinates the rest is in.</param>
/// <param name="At">Its middle.</param>
/// <param name="By">Whose it is. It stays theirs, whatever becomes of them.</param>
public readonly record struct Lit(Charge Of, string Place, Vector3 At, ActorId? By)
{
    /// <summary>Its own number for as long as it burns, for whatever a game draws of it. A save doesn't have it.</summary>
    public uint Number { get; init; }

    /// <summary>How long it burns yet, in seconds.</summary>
    public float Fuse { get; init; } = Of.Fuse;

    /// <summary>Which way and how fast it goes, in metres a second, and how it lies.</summary>
    public Vector3 Going { get; init; }
    public Quaternion Turn { get; init; } = Quaternion.Identity;

    /// <summary>Who holds it in their hand, or null.</summary>
    public ActorId? Holder { get; init; }

    /// <summary>Which thing in the scene it is, if it is one that something else has set off. That stays where it is.</summary>
    public Breakable? Thing { get; init; }

    /// <summary>Which deed began this, from <see cref="Attack.Deed"/>, or 0 when none did.</summary>
    public ulong Deed { get; init; }

    /// <summary>Who has been told of it (<see cref="NewsKind.AboutToGoOff"/>).</summary>
    internal HashSet<ActorId>? Told { get; init; }
}

/// <summary>What a save keeps of something that burns, as plain values.</summary>
public sealed record LitState(string Of, string Place, Vector3 At, Vector3 Going, Quaternion Turn, float Fuse, ActorId? By = null, ActorId? Holder = null, Breakable? Thing = null, ulong Deed = 0);

/// <summary>What something that flies has met besides what stops a blow.</summary>
/// <param name="After">After how many metres.</param>
/// <param name="Normal">Which way is away from it, one metre long.</param>
public readonly record struct Bump(float After, Vector3 Normal);

/// <summary>What a blast has set off.</summary>
/// <param name="Of">What goes off now.</param>
/// <param name="After">In how many seconds. A tenth or two looks like one after the other.</param>
public readonly record struct SetsOff(Charge Of, float After = .15f);

/// <summary>What one look from a blast came to: where it went, and how much of the blast got there past what stands between.</summary>
public readonly record struct BurstLook(Vector3 From, Vector3 To, float Gets);

/// <summary>Whom or what a blast has reached, for the game and for whoever works on it. Points are in the scene.</summary>
/// <param name="Who">Whom, or null for a thing.</param>
/// <param name="Thing">Or what.</param>
/// <param name="Share">How much of the blast reached them, from 0 to 1.</param>
/// <param name="Away">How far they were from it.</param>
public readonly record struct BurstMet(ActorId? Who, Breakable? Thing, float Share, float Away)
{
    /// <summary>Which way they are pushed, along the floor and one metre long, or nothing for somebody right above it.</summary>
    public Vector3 Way { get; init; }

    /// <summary>The three looks: to the head, the chest and the feet of a person, and as high on a thing.</summary>
    public BurstLook Head { get; init; }
    public BurstLook Chest { get; init; }
    public BurstLook Feet { get; init; }

    /// <summary>Whether the game had it spare them.</summary>
    public bool Spared { get; init; }

    /// <summary>How much health it took, or -1 when the game or a guard had it come to nothing, and then perhaps why.</summary>
    public double Lost { get; init; }
    public string? Why { get; init; }
}

/// <summary>What the game decides about blasts.</summary>
public interface IBlastRules
{
    /// <summary>What it does to one it has reached: harm, or null when it does them none after all. Its owner may have left, or died.</summary>
    /// <param name="blast">The blast.</param>
    /// <param name="met">Whom it has reached.</param>
    /// <param name="share">How much of it, from 0 to 1.</param>
    /// <param name="why">Why it does them none, in a word or two, or null. Only a developer sees it.</param>
    Blow? BlowOf(in Burst blast, ActorId met, float share, out string? why);

    /// <summary>
    /// Whether it goes past somebody as if they weren't there. It is asked for each of them, because it may go by what the blast does. Nobody is spared unless the game says
    /// so, not even whoever threw it.
    /// </summary>
    bool Spares(in Burst blast, ActorId met) => false;

    /// <summary>
    /// How it goes on through a wall that stops a blow, or null when nothing gets through. It is asked for every look that a blast takes, so it may change nothing.
    /// </summary>
    /// <param name="blast">The blast.</param>
    /// <param name="wall">What a look has met, in the coordinates of the scene.</param>
    /// <param name="way">Which way it goes there, one metre long.</param>
    /// <param name="force">How much is left of it here, as a share of the whole.</param>
    GoesOn? Through(in Burst blast, in SpatialHit wall, Vector3 way, float force) => null;

    /// <summary>
    /// It has reached something that can be struck and is nobody (<see cref="IStrikeRules.Breakables"/>), after everybody has had their share. What that does to it is the
    /// game's. If it is something that bursts, the answer says what, and Worlds has that go off a moment later. It then belongs to whoever began all this. Once a thing has
    /// gone off (<see cref="Burst.Thing"/> in <see cref="WentOff"/>) the game takes it away, or the next blast would set it off again.
    /// </summary>
    SetsOff? Reached(in Burst blast, in Breakable thing, float share) => null;

    /// <summary>
    /// It is over, and everybody has had their share by the walls as they stood. Now is the time for the crater, the broken wall, the smoke and the noise.
    /// </summary>
    /// <param name="blast">The blast.</param>
    /// <param name="met">Whom and what it reached. It is used again for the next one, so keep a copy.</param>
    void WentOff(in Burst blast, ReadOnlySpan<BurstMet> met) { }

    /// <summary>
    /// What something thrown meets first between two points besides what stops a blow, such as a crate that moves, or null. The game may push that as it answers.
    /// </summary>
    Bump? Bumps(in Lit thrown, Vector3 from, Vector3 to) => null;
}
