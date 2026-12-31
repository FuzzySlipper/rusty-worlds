using System.Numerics;
using RustyWorlds.Lasting;

namespace Crossroads.Houses;

/// <summary>What the houses are of, by the Engine's number for a material.</summary>
internal enum Of : uint { Nothing, Timber, Thatch, Char }

/// <summary>
/// Two small timber houses beside each other with their fronts to a road, in cubes of a quarter of a metre: a room before and one behind, a stair, and the same again upstairs under
/// a thatched roof. Every cube belongs to exactly one part.
/// </summary>
internal static class HouseMap
{
    internal const float Cube = .25f;
    /// <summary>How many cubes a house is wide, high and deep. Its front is where z is greatest.</summary>
    internal const int Wide = 20, High = 30, Deep = 24;
    internal const string Left = "left", Right = "right", Letter = "letter";
    internal const string Front = "front", Back = "back", Door = "door", Stair = "stair", UpperFront = "upper front", UpperBack = "upper back", RoofFront = "roof front", RoofBack = "roof back";
    /// <summary>What others ask of a part: whether a person gets through where it was, and whether one can still stand on it.</summary>
    internal const string Open = "open", Carries = "carries";

    private const int Floor = 11, Eaves = 20, Half = Deep / 2, StairWest = 16, StairFrom = 15;

    /// <summary>The corner of each house where its cubes begin, counted in cubes of the scene. Between the two there are two metres.</summary>
    internal static readonly (string Name, int X, int Z)[] Houses = [(Left, -24, -32), (Right, 4, -32)];

    internal static readonly PartPlan[] Parts =
    [
        new(Front) { SpreadsTo = [Back, Door, Stair, UpperFront], Asked = [Open] },
        new(Back) { SpreadsTo = [Front, Stair, UpperBack], Asked = [Open] },
        new(Door) { RestsOn = [Front], SpreadsTo = [Front] },
        new(Stair) { RestsOn = [Back], SpreadsTo = [Front, Back, UpperFront, UpperBack], Asked = [Carries] },
        new(UpperFront) { RestsOn = [Front], SpreadsTo = [UpperBack, Front, RoofFront], Asked = [Carries] },
        new(UpperBack) { RestsOn = [Back], SpreadsTo = [UpperFront, Back, RoofBack], Asked = [Carries] },
        new(RoofFront) { RestsOn = [UpperFront], SpreadsTo = [RoofBack, UpperFront] },
        new(RoofBack) { RestsOn = [UpperBack], SpreadsTo = [RoofFront, UpperBack] },
    ];

    /// <summary>On which floor a part is: the ground floor, upstairs, or the roof.</summary>
    internal static int FloorOf(int part) => part < 4 ? 0 : part < 6 ? 1 : 2;

    internal static SitePlan PlanOf(string house) => new(house, Parts);

    internal static int Index(int x, int y, int z) => x + Wide * (y + High * z);

    /// <summary>The drawer with the letter in it, upstairs at the back.</summary>
    internal static readonly (int X, int Y, int Z) Drawer = (3, Floor + 2, 2);

    /// <summary>Every cube of a house as it was built: what it is of, and which of <see cref="Parts"/> it belongs to.</summary>
    internal static readonly (Of Of, byte Part)[] Built = Build();

    // For each part, how many of its cubes lie in each layer.
    private static readonly int[,] Layers = Count();

    /// <summary>How much of a part lies no higher above the ground than so many metres, from nothing to 1.</summary>
    internal static double Under(int part, float high)
    {
        (int under, int all) = (0, 0);
        for (int y = 0; y < High; y++)
        {
            all += Layers[part, y];
            if ((y + .5f) * Cube <= high) under += Layers[part, y];
        }
        return under / (double)all;
    }

    private static int[,] Count()
    {
        int[,] layers = new int[Parts.Length, High];
        for (int i = 0; i < Built.Length; i++) if (Built[i].Of != Of.Nothing) layers[Built[i].Part, i / Wide % High]++;
        return layers;
    }

    /// <summary>The middle of a cube in the scene.</summary>
    internal static Vector3 Middle(int house, int x, int y, int z) => new Vector3(Houses[house].X + x + .5f, y + .5f, Houses[house].Z + z + .5f) * Cube;

    private static (Of, byte)[] Build()
    {
        var all = new (Of, byte)[Wide * High * Deep];
        void Set(int x, int y, int z, string part, Of of = Of.Timber) => all[Index(x, y, z)] = (of, (byte)Array.FindIndex(Parts, one => one.Name == part));
        for (int z = 0; z < Deep; z++)
            for (int x = 0; x < Wide; x++)
            {
                bool before = z >= Half, wall = x is 0 or Wide - 1 || z is 0 or Deep - 1;
                string ground = before ? Front : Back, upper = before ? UpperFront : UpperBack;
                // The stair comes up through a gap in the floor.
                if (!(x is >= StairWest and < Wide - 1 && z is > StairFrom - Floor and <= StairFrom)) Set(x, Floor, z, upper);
                for (int y = 0; wall && y < Eaves; y++)
                    if (y != Floor && !IsOpen(x, y, z)) Set(x, y, z, y < Floor ? ground : upper);
                // The roof goes up a cube for each cube inwards, and the ends below it are boarded up.
                int up = Math.Min(x, Wide - 1 - x);
                for (int y = Eaves; y < Eaves + up && z is 0 or Deep - 1; y++) if (y < Eaves + up) Set(x, y, z, upper);
                Set(x, Eaves + up, z, before ? RoofFront : RoofBack, Of.Thatch);
                if (up > 0) Set(x, Eaves + up - 1, z, before ? RoofFront : RoofBack, Of.Thatch);
            }
        // The wall between the rooms, with a way through on both floors.
        for (int x = 1; x < Wide - 1; x++)
            for (int y = 0; y < Eaves; y++)
                if (y != Floor && x is not (>= 8 and < 12) && x < StairWest) Set(x, y, Half - 1, y < Floor ? Back : UpperBack);
        for (int step = 0; step <= Floor; step++)
            for (int x = StairWest; x < Wide - 1; x++)
                for (int y = Math.Max(0, step - 1); y <= step; y++) Set(x, y, StairFrom - step, Stair);
        // The door stands open, inwards.
        for (int y = 0; y < 9; y++) for (int z = Deep - 5; z < Deep - 1; z++) Set(7, y, z, Door);
        // A chest of drawers.
        for (int x = 2; x < 6; x++) for (int y = Floor + 1; y < Floor + 4; y++) for (int z = 1; z < 3; z++) Set(x, y, z, UpperBack);
        return all;
    }

    /// <summary>The doorway and the windows.</summary>
    private static bool IsOpen(int x, int y, int z)
    {
        if (z == Deep - 1 && x is >= 8 and < 12 && y < 9) return true;
        bool high = y is >= 4 and < 8 or >= Floor + 3 and < Floor + 7;
        return high && (z is 0 or Deep - 1 ? x is >= 3 and < 6 or >= 14 and < 17 : z is >= 4 and < 7 or >= 17 and < 20);
    }
}
