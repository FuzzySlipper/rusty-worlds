using System.Numerics;
using Crossroads.Ring;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Presentation;

namespace Crossroads.Bodily;

/// <summary>A blow that somebody is at outside the ring.</summary>
/// <param name="Move">How they strike.</param>
/// <param name="Into">How long ago they began,</param>
/// <param name="Falls">how long after that it falls,</param>
/// <param name="Recovers">and how long after that they are done with it, in seconds.</param>
internal readonly record struct Blowing(Move Move, float Into, float Falls, float Recovers)
{
    // The strike itself is short, and so whoever takes his time has his arm back for longer.
    private const float Longest = .18f, Share = .45f;

    /// <summary>Maps simulation timing onto the canonical 3-equal-thirds combat clip via <see cref="CombatTiming.Sample(float, float, float, float)"/>.</summary>
    internal StrikeSample Sample
    {
        get
        {
            float strikes = MathF.Min(Longest, Falls * Share), back = Falls - strikes;
            return CombatTiming.Sample(Into, back, strikes, Recovers);
        }
    }

    /// <summary>Which of its three parts it is in, and how far along that: the arm goes back, it strikes, and it recovers.</summary>
    internal (int Part, float Far) Now => Sample switch
    {
        { Phase: StrikePhase.WindUp, PhaseProgress: float p } => (0, p),
        { Phase: StrikePhase.Active, PhaseProgress: float p } => (1, p),
        { Phase: StrikePhase.Recovery, PhaseProgress: float p } => (2, p),
        _ => (2, 1f),
    };

    /// <summary>How far along its motion is, whose three parts are of the same length.</summary>
    internal float Along => Sample.ClipNormalizedTime;
}

/// <summary>
/// What somebody strikes with outside the ring, who may be anybody. The rules there say when a blow falls. The hand goes the way it does in the ring, so
/// that whoever knows the one blow knows the other.
/// </summary>
/// <param name="Parts">What it is made of, with X along the handle and out by the thumb, from the middle of the fist.</param>
/// <param name="Blows">The blows one strikes with it, by turns.</param>
internal sealed record Weapon(Box[] Parts, params Move[] Blows)
{
    // The arm of the body with which the ring's blows were made reaches this high, in metres.
    private const float MadeFor = 2.03f;

    // For how much of the way back the hand is on its way to where the blow has it, and for how much of the recovery it is so again.
    private const float Takes = .8f, Leaves = .4f;

    private static readonly Color Wood = Color.FromSrgb(.40f, .29f, .19f), Iron = Color.FromSrgb(.30f, .31f, .34f), Steel = Color.FromSrgb(.72f, .74f, .78f);

    // Whoever has a sword has a quarter of a second to draw back in the village, and nobody gets it over their head in that.
    internal static readonly Weapon
        Cudgel = new([new(new(.2f, 0, 0), new(.64f, .042f, .042f), Wood), new(new(.45f, 0, 0), new(.24f, .075f, .075f), Wood)], Move.StrikesAbove, Move.StrikesRight),
        Sword = new([new(new(-.02f, 0, 0), new(.2f, .034f, .034f), Wood), new(new(.09f, 0, 0), new(.03f, .19f, .04f), Iron), new(new(.47f, 0, 0), new(.74f, .05f, .014f), Steel)], Move.StrikesRight, Move.Stabs),
        Knife = new([new(default, new(.13f, .03f, .03f), Wood), new(new(.17f, 0, 0), new(.21f, .034f, .01f), Steel)], Move.Stabs),
        Hammer = new([new(new(.11f, 0, 0), new(.34f, .032f, .026f), Wood), new(new(.27f, 0, 0), new(.05f, .13f, .05f), Iron)], Move.StrikesAbove),
        Fists = new([], Move.Punches);

    /// <summary>The most pieces that any of them has.</summary>
    internal const int Most = 3;

    internal static bool IsBlow(Move move) => move is Move.StrikesAbove or Move.StrikesRight or Move.Stabs or Move.Punches;

    /// <summary>The blow that comes after so many others.</summary>
    internal Move After(uint blows) => CombatTiming.SelectCombo<Move>(Blows, blows);

    /// <summary>Where both hands are in a blow.</summary>
    /// <param name="up">How high they reach.</param>
    /// <param name="fromReady">True when swinging out of a live <see cref="Move.Ready"/> combat guard so IK stays continuous instead of dropping to 0 at wind-up/recovery ends.</param>
    internal (Grip Right, Grip Left) Hands(in Blowing blow, float up, bool fromReady = false)
    {
        (int part, float far) = blow.Now;
        bool bare = blow.Move == Move.Punches;
        // A knife goes the way of a fist; a sword draws back along the full Form.Man lunge so all combo hits share Form.Man.AtRest.
        Form form = bare || ReferenceEquals(this, Knife) ? Form.Fists : Form.Man;
        Ring.Blow kind = blow.Move switch { Move.StrikesAbove => Ring.Blow.Above, Move.StrikesRight => Ring.Blow.FromRight, _ => Ring.Blow.Thrust };
        WeaponArm arm = part switch { 0 => Swing.Between(form.AtRest, form.Back(kind), Swing.Eased(far)), 1 => form.Struck(kind, far), _ => form.Runs(kind, far) };
        float weight = fromReady
            ? 1f
            : part == 0 ? Swing.Eased(far / Takes) : part == 1 ? 1f : 1f - Swing.Eased((far - 1f + Leaves) / Leaves);
        float size = up / MadeFor;
        if (!bare) return (new(arm.Hand * size, arm.Blade, weight), default);
        // Both fists are up, with the thumbs on top, and the left one stays before the chest.
        Vector3 thumb = Vector3.Cross(Vector3.Cross(arm.Blade, Vector3.UnitY), arm.Blade);
        thumb = thumb.LengthSquared() < .01f ? -Vector3.UnitZ : Vector3.Normalize(thumb);
        return (new(arm.Hand * size, thumb, weight), new(new Vector3(-.2f, 1.25f, .34f) * size, Vector3.UnitY, weight));
    }

    /// <summary>Where both hands rest in a live combat guard (<see cref="Move.Ready"/>) between blows, with subtle per-fighter breathing sway.</summary>
    internal (Grip Right, Grip Left) ReadyHands(float up, double now, ulong id)
    {
        bool bare = ReferenceEquals(this, Fists);
        Form form = bare || ReferenceEquals(this, Knife) ? Form.Fists : Form.Man;
        float size = up / MadeFor;
        float phase = (float)(now * 2.4 + (id % 17) * 0.73);
        Vector3 sway = new(MathF.Sin(phase * 0.7f) * 0.010f, MathF.Sin(phase) * 0.014f, MathF.Cos(phase * 0.5f) * 0.006f);
        WeaponArm rest = form.AtRest;
        if (!bare)
            return (new((rest.Hand + sway) * size, rest.Blade, 1f), default);
        Vector3 thumb = Vector3.Cross(Vector3.Cross(rest.Blade, Vector3.UnitY), rest.Blade);
        thumb = thumb.LengthSquared() < .01f ? -Vector3.UnitZ : Vector3.Normalize(thumb);
        Vector3 leftSway = new(-sway.X * 0.8f, sway.Y * 0.8f, -sway.Z * 0.5f);
        return (new((rest.Hand + sway) * size, thumb, 1f), new((new Vector3(-.2f, 1.25f, .34f) + leftSway) * size, Vector3.UnitY, 1f));
    }
}
