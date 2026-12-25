using RustyWorlds.Land;

namespace Crossroads.Island;

/// <summary>
/// The island as the Engine's sea wants it: how high the ground is about every place, and how much of the water there is the sea's. That is
/// all of it out at sea and on the beach, up to a river's bed, and none of it in a lake, in a river or in a hollow that the sea doesn't get
/// to. At a river's mouth the one goes over into the other. It is worked out once, with the land, and never changes.
/// </summary>
internal sealed class IslandCoast
{
    /// <summary>How far apart the places are, in metres. A river is hardly wider, but where it meets the sea is a matter of some tens of metres.</summary>
    internal const float Spacing = 8;

    /// <summary>Waves run up a beach no higher than this many metres above the sea, and no further than so many places beyond the water.</summary>
    private const float RunsUp = 3;
    private const int Beach = 3;

    /// <summary>A river becomes the sea where the beach beside it goes under, and has become it where the beach lies so many metres deep.</summary>
    private const double AllSea = .3;

    /// <summary>A river that stands no higher than this many metres above the sea has come down to it. The sea may then lie beside its bed.</summary>
    private const double Level = .1;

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
                inland[at] = level > height && level > IslandLand.Sea;
                NearRiver? river = height > IslandLand.Sea + RunsUp ? null : land.Map.RiverAt(x, z);
                // A river's bed and its banks are narrower than two places are apart. The sea would take one bank for a bar from shore to
                // shore, so it is told of the beach as it would be without the river. The banks stand out of the water all the same.
                bed[at] = (float)((river is null ? height : land.WithoutRivers(x, z)) - IslandLand.Sea);
                if (river is not NearRiver near) mouth[at] = 1;
                else mouth[at] = (float)Math.Max(LandNoise.Ease(0, AllSea, -bed[at]),
                    near.WaterSurface > IslandLand.Sea + Level ? 0 : LandNoise.Ease(near.HalfWidth, near.HalfWidth + Spacing, near.Distance));
            }
        });
        FindSea(inland);
        for (int at = 0; at < share.Length; at++) share[at] *= mouth[at];
    }

    /// <summary>How many places there are from side to side.</summary>
    internal int Side { get; }

    /// <summary>
    /// How high the ground is above the sea, had no river cut into it, and how much of the water is the sea's, from 0 to 1. Both go row by row
    /// from the north-west.
    /// </summary>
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
