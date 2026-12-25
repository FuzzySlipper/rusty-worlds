using Rusty.Engine.Interaction;
using RustyWorlds.Handling;

namespace Crossroads.Player;

/// <summary>
/// How much the player is helped with pointing, for each device. The mouse is exact, so it only gets what is a little beside its
/// mark. A stick isn't: with it more counts, and the view holds on to things, people and enemies. <see cref="Much"/> is for
/// whoever tests the game and finds small things hard to hit, whatever they use.
/// </summary>
internal static class PointingFor
{
    private const float Degree = MathF.PI / 180;

    // Things and people to talk to hardly move, so there the view mostly slows down. In a fight it has somebody to follow. The last
    // two numbers would bend shots, and nothing here does.
    private static readonly AimAssistConfig Slows = new(10 * Degree, .4f, 6 * Degree, 0, 0), Follows = new(8 * Degree, .5f, 20 * Degree, 0, 0), Firmly = new(15 * Degree, .3f, 120 * Degree, 0, 0);
    private static readonly PointingHelp Some = new() { Beside = 9 * Degree, Slip = 14 * Degree, View = Slows }, Fight = Some with { View = Follows }, Most = new() { Beside = 20 * Degree, Slip = 30 * Degree, View = Firmly };

    internal static readonly PointingTuning Mouse = new(), Stick = new() { Things = Some, People = Some, Foes = Fight },
        Nothing = new() { Things = PointingHelp.None, People = PointingHelp.None }, Much = new() { Things = Most, People = Most, Foes = Most };
}
