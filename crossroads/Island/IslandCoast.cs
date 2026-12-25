using RustyWorlds.Land;

namespace Crossroads.Island;

/// <summary>
/// The island as the Engine's sea wants it: how high the ground is about every place, and how much of the water there is the sea's. That is
/// all of it out at sea and on the beach, and none of it in a lake, in a river or in a hollow that the sea doesn't get to. At a river's mouth
/// the one goes over into the other. It is worked out once, with the land, and never changes.
/// </summary>
internal sealed class IslandCoast
{
    /// <summary>How far apart the places are, in metres. A river is hardly wider, but where it meets the sea is a matter of some tens of metres.</summary>
    internal const float Spacing = 8;

    /// <summary>Waves run up a beach no higher than this many metres above the sea, and no further than so many places beyond the water.</summary>
    private const float RunsUp = 3;
    private const int Beach = 3;

    /// <summary>
    /// A river becomes the sea while the ground beside it goes down from here to there, in metres under the sea. Its banks have run out by
    /// then: a bank is narrower than two places are apart, and the sea would take it for dry land from shore to shore.
    /// </summary>
    private const double RiverTo = .1, SeaFrom = .9;

    private readonly float[] bed, share;
    private readonly double radius;

    internal IslandCoast(IslandLand land)
    {
        radius = land.Grid.Radius;
        Side = (int)Math.Round(2 * radius / Spacing) + 1;
        (bed, share) = (new float[Side * Side], new float[Side * Side]);
        // Whether other water than the sea stands there, and how much of a river's is the sea's.
        bool[] inland = new bool[bed.Length];
        float[] mouth = new float[bed.Length];
        Parallel.For(0, Side, j =>
        {
            for (int i = 0; i < Side; i++)
            {
                (double x, double z, int at) = (i * Spacing - radius, j * Spacing - radius, j * Side + i);
                (double height, double level) = land.Stands(x, z);
                bed[at] = (float)(height - IslandLand.Sea);
                inland[at] = level > height && level > IslandLand.Sea;
                mouth[at] = bed[at] > RunsUp || land.Map.Rivers.Nearest(x, z) is null ? 1
                    : (float)LandNoise.Ease(RiverTo, SeaFrom, IslandLand.Sea - land.Map.WithoutRivers(x, z).Elevation);
            }
        });
        FindSea(inland);
        for (int at = 0; at < share.Length; at++) share[at] *= mouth[at];
    }

    /// <summary>How many places there are from side to side.</summary>
    internal int Side { get; }

    /// <summary>How high the ground is above the sea, and how much of the water is the sea's, from 0 to 1, row by row from the north-west.</summary>
    internal ReadOnlyMemory<float> Bed => bed;
    internal ReadOnlyMemory<float> Share => share;

    /// <summary>How much of the water is the sea's at any place, as the Engine reads it: evenly between the four about it.</summary>
    internal float ShareAt(double x, double z)
    {
        double gx = Math.Clamp((x + radius) / Spacing, 0, Side - 1), gz = Math.Clamp((z + radius) / Spacing, 0, Side - 1);
        int i = Math.Min((int)gx, Side - 2), j = Math.Min((int)gz, Side - 2), at = j * Side + i;
        float u = (float)(gx - i), v = (float)(gz - j);
        return float.Lerp(float.Lerp(share[at], share[at + 1], u), float.Lerp(share[at + Side], share[at + Side + 1], u), v);
    }

    /// <summary>The sea comes in from the border over all the ground that lies below it, and the beach beside that is its as well.</summary>
    private void FindSea(bool[] inland)
    {
        int[] reached = new int[share.Length];
        int count = 0;
        Func<int, bool> deep = at => bed[at] < 0, beach = at => bed[at] >= 0 && bed[at] < RunsUp && !inland[at];
        for (int k = 0; k < Side; k++)
            foreach (int at in (ReadOnlySpan<int>)[k, (Side - 1) * Side + k, k * Side, k * Side + Side - 1]) Reach(at, deep);
        int begins = 0;
        while (begins < count) Beside(reached[begins++], deep);
        begins = 0;
        for (int step = 0; step < Beach; step++)
            for (int end = count; begins < end; begins++) Beside(reached[begins], beach);

        void Beside(int at, Func<int, bool> goes)
        {
            int i = at % Side, j = at / Side;
            if (i > 0) Reach(at - 1, goes);
            if (i < Side - 1) Reach(at + 1, goes);
            if (j > 0) Reach(at - Side, goes);
            if (j < Side - 1) Reach(at + Side, goes);
        }

        void Reach(int at, Func<int, bool> goes)
        {
            if (share[at] > 0 || !goes(at)) return;
            (share[at], reached[count++]) = (1, at);
        }
    }
}
