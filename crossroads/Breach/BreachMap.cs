using System.Numerics;
using RustyWorlds.Lasting;
using RustyWorlds.Roads;

namespace Crossroads.Breach;

/// <summary>What the cubes of the wall are made of.</summary>
internal enum Of : byte { Nothing, Stone = 1, Oak = 2, New = 3 }

/// <summary>
/// A road that a wall lies across, and further along the wall a porch with a door, behind which the wall goes on. The wall is made of cubes of half a metre. What is left
/// of a part says which of its cubes stand, so the hole that one can see and the answer that the wagon gets come from the same place.
/// </summary>
internal static class BreachMap
{
    internal const string Place = "road", Wall = "wall", Porch = "porch", Stretch = "stretch", Inner = "inner", Door = "door", GateOfTheRoad = "the wall";
    internal const string Person = "a person", Wagon = "the wagon";
    internal const float Cube = .5f;

    /// <summary>The wagon is drawn, so its driver goes first and this far before its middle.</summary>
    internal const float Trace = 1.7f;
    internal static readonly Vector3 CartSize = new(1.2f, 1.4f, 1.8f);

    /// <summary>In the order in which the masons mend them, too.</summary>
    internal static readonly SitePlan[] Plans =
    [
        new(Wall, new PartPlan(Stretch) { Asked = [Person, Wagon] }, new PartPlan(Inner) { Asked = [Person, Wagon] }),
        new(Porch, new PartPlan(Door) { Asked = [Person] }),
    ];

    /// <summary>The wagon's way to the store. Its driver waits before the wall.</summary>
    internal static readonly Road Way = new("the road", Place, [new(0, 0, 40), new(0, 0, -30)], new Gate(GateOfTheRoad, 36.25));

    /// <summary>The messenger's own way beside it. They wait to the right of the wagon, and only go through where it does.</summary>
    internal static readonly Road Path = new("the path", Place, [new(3, 0, 30), new(3, 0, 3), new(0, 0, 1.25f), new(0, 0, -1.5f), new(-3, 0, -5), new(-3, 0, -28)], new Gate(GateOfTheRoad, 27));

    internal static readonly Vector3 GunAt = new(-22, 0, 46), GunnerAt = new(-23.2f, 0, 47.2f), HeapAt = new(-5, 0, -3.5f), PlayerStart = new(6, 0, 14);
    internal static readonly Vector3[] MasonsAt = [new(-3.4f, 0, -2.6f), new(-6.4f, 0, -2.4f)];

    /// <summary>One cube of what was built, and the part it belongs to, if to any. One cube of the wall is at (0, 0, 0) and one at (0, 0, -1).</summary>
    internal readonly record struct Built(int X, int Y, int Z, Of Of, string? Site, string? Part);

    internal const int Long = 24, High = 6, Middle = 17;

    internal static readonly Built[] Cubes = [.. All()];

    private static IEnumerable<Built> All()
    {
        for (int x = -Long; x < Long; x++)
            for (int y = 0; y < High; y++)
                for (int z = -1; z <= 0; z++)
                    yield return new(x, y, z, Of.Stone, IsIn(x, 0) || IsIn(x, Middle) ? Wall : null, IsIn(x, 0) ? Stretch : IsIn(x, Middle) ? Inner : null);
        // The porch before the inner stretch: a side wall on the left and on the right, and a front with a door in it.
        for (int y = 0; y < High - 1; y++)
            for (int z = 1; z <= 6; z++)
                for (int x = Middle - 5; x < Middle + 5; x++)
                {
                    bool side = x == Middle - 5 || x == Middle + 4;
                    if (!side && z < 6) continue;
                    bool door = z == 6 && y < 4 && x - Middle is -1 or 0 && z == 6 && y < 4;
                    yield return door ? new(x, y, z, Of.Oak, Porch, Door) : new(x, y, z, Of.Stone, null, null);
                }

        static bool IsIn(int x, int middle) => x >= middle - 6 && x < middle + 6 && (middle != Middle || x >= Middle - 4 && x < Middle + 4);
    }

    /// <summary>Whether this cube stands when so much is left of its part.</summary>
    internal static bool Stands(in Built cube, Left left)
    {
        if (cube.Part == Door) return left == Left.Whole;
        int along = cube.X - (cube.Part == Inner ? Middle : 0);
        return left switch
        {
            Left.Whole => true,
            // A bite out of the top, which lets nobody through.
            Left.Damaged => !(cube.Y >= 4 && along is >= -2 and < 2),
            // Below it a hole one metre wide and two high.
            Left.Through => along is not (-1 or 0) && !(cube.Y >= 4 && along is >= -2 and < 2),
            // Three metres wide, and open to the sky.
            _ => along is < -3 or >= 3,
        };
    }

    /// <summary>Where the middle of the hole is, on the ground.</summary>
    internal static Vector3 HoleOf(string part) => part switch
    {
        Stretch => default,
        Inner => new(Middle * Cube, 0, 0),
        Door => new(Middle * Cube, 0, 6.5f * Cube),
        _ => throw new ArgumentException($"There is no '{part}'.", nameof(part)),
    };
}
