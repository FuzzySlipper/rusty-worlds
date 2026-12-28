using System.Numerics;
using RustyWorlds.Actors;

namespace Crossroads.Ring;

/// <summary>The kinds of blow there are in the ring, an enemy's and your own.</summary>
internal enum Blow { Above, FromRight, FromLeft, Thrust, Bite, Shot }

/// <summary>What they are called.</summary>
internal static class Words
{
    internal static (string Name, string Says) Of(Blow blow) => blow switch
    {
        Blow.Above => ("above", "From above"),
        Blow.FromRight => ("side", "From the side"),
        Blow.FromLeft => ("left", "From the left"),
        Blow.Bite => ("bite", "Bite"),
        Blow.Shot => ("shot", "Shot"),
        _ => ("thrust", "Thrust"),
    };

    /// <summary>What somebody is at, in the word that stands over their head.</summary>
    internal static string Of(Doing doing) => doing.Is switch
    {
        DoingIs.Free => "free",
        DoingIs.Warning => "warning",
        DoingIs.Committed => "committed",
        DoingIs.Strike => "strike",
        DoingIs.Recovery => doing.IsOpen ? "open" : "recovery",
        DoingIs.Guard => doing.Guard!.Does switch { GuardIs.Rising => "guard-rises", GuardIs.Falling => "guard-falls", _ => "guard" },
        DoingIs.Keeping => "keeping",
        DoingIs.Flinch => "flinch",
        DoingIs.Stagger => "stagger",
        _ => "down",
    };
}

/// <summary>
/// The motion of a blow, and what follows from it. Everything here is seen from the one who strikes, with his feet at nothing: X is
/// to his right, Y is up and Z is ahead of him.
/// </summary>
internal static class Swing
{
    /// <summary>
    /// Which way the weapon moves at the hit point. Whoever is struck is pushed and thrown that way. It is a value and isn't read
    /// from the motion, so that it holds with nothing drawn, and a test compares the two.
    /// </summary>
    internal static Vector3 WayOf(Blow blow) => blow switch
    {
        Blow.Above => new(0, -1, 0),
        Blow.FromRight => new(-1, 0, 0),
        Blow.FromLeft => new(1, 0, 0),
        _ => new(0, 0, 1),
    };

    /// <summary>From which side the weapon comes round: 1 from his right, -1 from his left, and 0 for a blow that goes straight at you.</summary>
    internal static int SideOf(Blow blow) => blow switch { Blow.FromRight => 1, Blow.FromLeft => -1, _ => 0 };

    /// <summary>The same as the curve has it.</summary>
    internal static SwingsFrom From(Blow blow) => SideOf(blow) switch { 1 => SwingsFrom.Right, -1 => SwingsFrom.Left, _ => SwingsFrom.Ahead };

    /// <summary>One arm on the way to another. The blade turns with it.</summary>
    internal static WeaponArm Between(in WeaponArm from, in WeaponArm to, float far)
    {
        Vector3 blade = Vector3.Lerp(from.Blade, to.Blade, far);
        return new(Vector3.Lerp(from.Hand, to.Hand, far), blade.LengthSquared() < .0001f ? to.Blade : Vector3.Normalize(blade));
    }

    /// <summary>An arm whose weapon has been turned aside.</summary>
    internal static readonly WeaponArm ThrownOut = WeaponArm.Posed(new(.62f, 1.12f, .22f), 78, 4);

    internal static float Eased(float far) => Math.Clamp(far, 0, 1) is float t ? t * t * (3 - 2 * t) : 0;
}

/// <summary>How a body holds its weapon and moves it. A rat's weapon is its jaws.</summary>
internal sealed class Form(WeaponArm atRest, IReadOnlyDictionary<Blow, BlowPath> paths)
{
    internal static readonly Form Man = new(WeaponArm.Posed(new(.28f, 1.05f, .32f), 0, 48), new Dictionary<Blow, BlowPath>
    {
        [Blow.Above] = new(new(.2f, 1.95f, -.05f), new(.05f, 1.4f, .55f), 0, 140) { EndsUp = -8 },
        [Blow.FromRight] = new(new(.62f, 1.4f, -.1f), new(.05f, 1.3f, .5f), 125, 12),
        [Blow.FromLeft] = new(new(-.45f, 1.4f, .05f), new(0, 1.3f, .5f), -125, 12),
        [Blow.Thrust] = new(new(.3f, 1.25f, -.25f), new(.05f, 1.35f, .6f), 0, 2),
    });

    /// <summary>His hands are far above you, and come down to where you are.</summary>
    internal static readonly Form Giant = new(WeaponArm.Posed(new(.8f, 2.2f, .7f), 0, 40), new Dictionary<Blow, BlowPath>
    {
        [Blow.Above] = new(new(.5f, 4.3f, -.1f), new(.1f, 2.1f, .9f), 0, 130) { EndsUp = -22 },
        [Blow.FromRight] = new(new(1.4f, 2.6f, -.2f), new(.1f, 1.9f, .9f), 115, 10) { EndsUp = -15 },
    });

    internal static readonly Form Rat = new(WeaponArm.Posed(new(0, .26f, .24f), 0, 0), new Dictionary<Blow, BlowPath> { [Blow.Bite] = new(new(0, .22f, .1f), new(0, .3f, .26f), 0, 0) });

    /// <summary>Somebody with nothing in his hands. The one from above is only there for you.</summary>
    internal static readonly Form Fists = new(WeaponArm.Posed(new(.2f, 1.22f, .36f), 0, 35), new Dictionary<Blow, BlowPath>
    {
        [Blow.Above] = new(new(.2f, 1.85f, .1f), new(.05f, 1.4f, .6f), 0, 100) { EndsUp = -10 },
        [Blow.FromRight] = new(new(.6f, 1.38f, .05f), new(.04f, 1.42f, .62f), 80, 0),
        [Blow.FromLeft] = new(new(-.55f, 1.38f, .05f), new(-.04f, 1.42f, .62f), -80, 0),
        [Blow.Thrust] = new(new(.22f, 1.28f, -.02f), new(.05f, 1.44f, .7f), 0, 0),
    });

    /// <summary>With a bow the left hand is out, and with a gun both are nearer. They aim along the way in which the shot goes, and hold it there.</summary>
    internal static readonly Form Archer = new(WeaponArm.Posed(new(-.1f, 1.1f, .34f), 20, -25), new Dictionary<Blow, BlowPath> { [Blow.Shot] = new(new(-.02f, 1.42f, .62f), new(-.02f, 1.42f, .62f), 0, 0) });
    internal static readonly Form Gunner = new(WeaponArm.Posed(new(.1f, 1.1f, .3f), -35, 35), new Dictionary<Blow, BlowPath> { [Blow.Shot] = new(new(.05f, 1.42f, .4f), new(.05f, 1.42f, .4f), 0, 0) });

    /// <summary>A man on guard: the weapon across in front of him, from his right hip to over his left shoulder.</summary>
    internal static readonly WeaponArm OnGuard = WeaponArm.Posed(new(.24f, 1.18f, .46f), -58, 38);

    internal WeaponArm AtRest => atRest;
    internal WeaponArm Back(Blow blow) => Struck(blow, 0);

    /// <summary>How the weapon moves in a blow.</summary>
    internal BlowPath PathOf(Blow blow) => paths[blow];

    /// <summary>The arm this far into the strike. At 1 is the hit point, and past that the swing runs on without counting.</summary>
    internal WeaponArm Struck(Blow blow, float into) => paths[blow].At(into);

    /// <summary>After the hit point the swing runs on a little, and then the arm comes back to rest.</summary>
    internal WeaponArm Runs(Blow blow, float into) => into < .25f ? Struck(blow, 1 + into) : Swing.Between(Struck(blow, 1.25f), AtRest, Swing.Eased((into - .25f) / .75f));

    /// <summary>How long the weapon is, so that its tip is as far out at the hit point as the curve has it drawn.</summary>
    internal float LengthOf(Blow blow, float drawn) => paths[blow].LengthFor(drawn);
}
