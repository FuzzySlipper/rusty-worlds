using RustyWorlds.Actors;

namespace Crossroads.Ring;

/// <summary>
/// An example of what a game can say about guards, and Crossroads' own: with empty hands you can hold off fists like a boxer, but a weapon you
/// can only turn aside, in the first moments of a fresh guard. It goes for everybody alike, and never asks who is the player.
/// </summary>
internal static class EmptyHands
{
    /// <summary>How long after they come up empty hands can turn a weapon, in seconds, and how long whoever struck is open then.</summary>
    internal const float Turns = .25f, OpenFor = 1.2f;

    /// <summary>Hands that reach for a weapon, and fists that cover.</summary>
    internal static readonly WeaponArm Reaching = WeaponArm.Posed(new(.15f, 1.42f, .56f), 0, 78), Covering = WeaponArm.Posed(new(.12f, 1.46f, .34f), -10, 60);

    internal static readonly GuardRules Rules = new()
    {
        // One sees which of the two it is: first open hands, and then fists.
        Raises = static (ref RaisedGuard guard) =>
        {
            if (guard.Holds == Held.Nothing) (guard.AtFirst, guard.AtFirstFor, guard.Pose) = (Reaching, Turns, Covering);
        },
        Meets = static (ref GuardedBlow blow, ref Exchange of) =>
        {
            if (of.Holds != Held.Nothing || of.With is Held.Nothing or Held.Teeth || blow.Stops <= 0) return;
            if (blow.Up <= Turns && blow.Fresh) of.OpensFor = OpenFor;
            else (blow.Stops, blow.Costs, blow.Breaks, of.Why) = (0, 0, false, blow.Up <= Turns ? "hands up too often to turn a weapon" : TooLong(of.With));
        },
    };

    private static string TooLong(Held weapon) => weapon switch { Held.Sword => "hands up too long to turn a sword", Held.Axe => "hands up too long to turn an axe", _ => "hands up too long to turn a club" };
}
