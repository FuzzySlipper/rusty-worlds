using System.Numerics;
using RustyWorlds.Between;

namespace RustyWorlds.Walking;

/// <summary>
/// Which way somebody looks who stands somewhere: as they were meant to if that is open, and otherwise to the most open side. So nobody faces a wall or a corner.
/// <para>It looks along sixteen ways at two heights, both over a counter or a fence. That is too much to do for a whole town in one step.</para>
/// </summary>
/// <param name="barriers">What stands in the way of a look. A game whose doors open and shut gives it one that knows none, or whoever stands by a door turns by whether it was open.</param>
public sealed class Outlook(Barriers barriers)
{
    private const int Ways = 16;
    private const float Apart = MathF.Tau / Ways;

    /// <summary>How high it looks from, as a share of the body: at the chest and at the eyes.</summary>
    private const float Chest = .64f, Eyes = .83f;

    /// <summary>What is open to within so much is as good, in metres. Then the way that is nearer to what was meant is taken.</summary>
    private const float AsGood = .15f;

    /// <summary>How far one has to see straight ahead, in metres.</summary>
    public float Ahead { get; init; } = 2;

    /// <summary>How far one has to see a little to either side of that, in metres. In a corner one can't.</summary>
    public float Aside { get; init; } = 1.35f;

    /// <summary>What is further off than this is as good as endless, in metres.</summary>
    public float Far { get; init; } = 4;

    /// <summary>Whether it is open that way.</summary>
    public bool IsOpen(BodySize body, Vector3 feet, float yaw) => See(body, feet, yaw) >= Ahead && See(body, feet, yaw + Apart) >= Aside && See(body, feet, yaw - Apart) >= Aside;

    /// <summary>The yaw to look along from a point, in radians (<see cref="Facing"/>): the one that was meant, to the last digit, or the most open.</summary>
    public float From(BodySize body, Vector3 feet, float meant)
    {
        if (IsOpen(body, feet, meant)) return meant;
        Span<float> sees = stackalloc float[Ways];
        for (int way = 0; way < Ways; way++) sees[way] = See(body, feet, meant + way * Apart);
        (int best, float least, float mean, int turned) = (0, float.NegativeInfinity, 0, 0);
        for (int way = 0; way < Ways; way++)
        {
            (float ahead, float right, float left) = (sees[way], sees[(way + 1) % Ways], sees[(way + Ways - 1) % Ways]);
            (float its, float all, int turn) = (MathF.Min(ahead, MathF.Min(right, left)), ahead / 2 + (right + left) / 4, Math.Min(way, Ways - way));
            bool same = MathF.Abs(its - least) <= AsGood, level = same && MathF.Abs(all - mean) <= AsGood;
            if (its > least + AsGood || same && all > mean + AsGood || level && turn < turned) (best, least, mean, turned) = (way, its, all, turn);
        }
        return MathF.IEEERemainder(meant + best * Apart, MathF.Tau);
    }

    private float See(BodySize body, Vector3 feet, float yaw)
    {
        Vector3 way = Facing.Forward(yaw) * Far, chest = feet + Vector3.UnitY * (body.Height * Chest), eyes = feet + Vector3.UnitY * (body.Height * Eyes);
        float low = barriers.Clear(Reaching.Look, chest, chest + way);
        return low == 0 ? 0 : MathF.Min(low, barriers.Clear(Reaching.Look, eyes, eyes + way));
    }
}
