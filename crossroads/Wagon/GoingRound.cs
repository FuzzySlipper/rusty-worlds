using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Walking;

namespace Crossroads.Wagon;

/// <summary>What somebody does whose way the player stands in.</summary>
internal enum Past { Goes, Waits, Asks }

/// <summary>
/// How somebody on a way of their own gets past the player who stands in it. They stop, and after a moment they step round on whichever side has room, and are back on their
/// way behind them. Only their body leaves the line: how far they have come is reckoned along it as ever, so going round makes nobody late beyond the moment they stood there.
/// Where there is no room they ask once, and wait.
/// </summary>
internal sealed class GoingRound
{
    /// <summary>How long they stand there first, in seconds of play.</summary>
    internal const double Patience = 2;

    /// <summary>How much room they leave between the two bodies as they go by, and how much faster than along the line they may step, for it is further round.</summary>
    private const float Beside = .05f, Quicker = 2;

    /// <summary>In how many places along the way round it is looked whether there is room.</summary>
    private const int Looks = 6;

    private double stood;
    // On which side they go round, 1 for the right as they walk and -1 for the left, or 0 while they keep to their line.
    private int side;
    private bool asked;

    /// <summary>Whether they stand there because of the player.</summary>
    internal bool IsHeld => stood > 0;

    /// <summary>Goes on by one step.</summary>
    /// <param name="feet">Where they stand, and from then on where they stand next.</param>
    /// <param name="line">Where their way would have them next, and which way it goes there.</param>
    /// <param name="you">Where the player stands.</param>
    /// <param name="near">How near the middles of the two may come.</param>
    /// <param name="stride">How far they come along their way in this step, in metres.</param>
    /// <param name="seconds">How long the step is, in seconds of play.</param>
    /// <param name="who">Who walks.</param>
    /// <param name="isFree">Whether they could stand at a point.</param>
    internal Past Step(ref Vector3 feet, Spot line, Vector3 you, float near, float stride, double seconds, ActorId who, Func<ActorId, Vector3, bool> isFree)
    {
        Vector3 way = Facing.Forward(line.Yaw), right = Facing.Forward(line.Yaw + MathF.PI / 2), off = Flat(line.Feet - you);
        float clear = near + Beside, ahead = Vector3.Dot(off, way), aside = Vector3.Dot(off, right);
        bool meets = off.Length() < clear;
        // Whoever is past already just goes on.
        if (side == 0 && meets && ahead < 0 && off.Length() < near)
        {
            stood += seconds;
            if (stood < Patience) return Past.Waits;
            // On the side on which they are already it is the shorter way.
            int first = aside < 0 ? -1 : 1;
            side = HasRoom(first) ? first : HasRoom(-first) ? -first : 0;
            if (side == 0)
            {
                bool asks = !asked;
                asked = true;
                return asks ? Past.Asks : Past.Waits;
            }
        }
        (stood, asked) = (0, false);
        Vector3 to = side != 0 && meets ? Round(ahead, side) : line.Feet;
        Vector3 step = Flat(to - feet);
        float far = step.Length(), most = MathF.Max(stride * Quicker, .001f);
        if (side == 0 && far <= stride * 1.01f + .001f) feet = line.Feet;
        else
        {
            feet = (far <= most ? to : feet + step / far * most) with { Y = line.Feet.Y };
            // Straight across would lead through the player.
            Vector3 beside = Flat(feet - you);
            if (side != 0 && beside.Length() is > .001f and var close && close < near) feet += beside / close * (near - close);
        }
        if (side != 0 && !meets && Flat(line.Feet - feet).Length() < .01f) side = 0;
        return Past.Goes;

        // Beside the player at the same height of the way, on the circle about them.
        Vector3 Round(float along, int on) => line.Feet + right * (on * MathF.Sqrt(clear * clear - along * along) - aside);

        bool HasRoom(int on)
        {
            for (int i = 0; i <= Looks; i++)
            {
                float along = ahead + (clear * .98f - ahead) * i / Looks;
                if (!isFree(who, Round(along, on) + way * (along - ahead))) return false;
            }
            return true;
        }
    }

    private static Vector3 Flat(Vector3 way) => way with { Y = 0 };
}
