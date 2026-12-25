using System.Numerics;
using Rusty.Engine;

namespace Crossroads.Island;

/// <summary>
/// The trunks about the player, which are solid: they walk between them, and so does the grid. They come and go in squares as the player
/// walks, long before anybody there could reach one.
/// </summary>
/// <remarks>
/// The Engine can make the trees solid itself that it draws, but it draws them about whoever looks, which may be far from the player, and
/// nobody can ask it whether the trunks at a spot are there yet. So they are given to it here, each by its number.
/// </remarks>
internal sealed class IslandTrunks : IDisposable
{
    /// <summary>A square of trees is solid from when the player comes this near until they are so far off, in metres. The grid reaches less far.</summary>
    internal const float SolidTo = 72, SolidUntil = 88;
    private const double Square = 32;

    /// <summary>The player has to have gone this far before the squares are looked at again.</summary>
    private const float Moved = 4;

    // The other solid shapes of the scene are boxes, which have the first number.
    private const ulong Trunk = 2;

    /// <summary>A trunk is round to this many sides, as high as nobody jumps, and pointed, for nobody shall stand on it.</summary>
    private const int Sides = 8;
    private const float High = 4, Point = 6, IntoTheGround = 1;

    private readonly ISpatialService spatial;
    private readonly SpatialSession session;
    private readonly IslandPlants plants;
    private readonly Dictionary<(long X, long Z), List<Plant>> squares = [];
    private Vector2? looked;

    internal IslandTrunks(IEngineContext engine, SpatialSession session, IslandPlants plants)
    {
        (spatial, this.session, this.plants) = (engine.Spatial, session, plants);
        Vector3[] corners = new Vector3[Sides * 2 + 1];
        Triangle[] faces = new Triangle[Sides * 3];
        for (int side = 0; side < Sides; side++)
        {
            (float z, float x) = MathF.SinCos(side * MathF.Tau / Sides);
            (corners[side], corners[Sides + side]) = (new(x, -IntoTheGround, z), new(x, High, z));
            uint low = (uint)side, next = (uint)((side + 1) % Sides);
            faces[side * 3] = new(low, low + Sides, next);
            faces[side * 3 + 1] = new(next, low + Sides, next + Sides);
            faces[side * 3 + 2] = new(low + Sides, Sides * 2, next + Sides);
        }
        corners[^1] = new(0, Point, 0);
        spatial.ApplyCollisionResidency(new(session, new[] { new StaticMeshAsset(Trunk, 0, (uint)corners.Length, 0, (uint)faces.Length) }, corners, faces, default, default, default));
    }

    /// <summary>How many trunks are solid now.</summary>
    internal int Count { get; private set; }

    /// <summary>Makes the trunks about the player solid and lets go of those they have left behind.</summary>
    /// <param name="deferred">Whether the Engine may do it beside the game, so that they are solid an update or two later.</param>
    internal void Follow(Vector3 feet, bool deferred)
    {
        Vector2 at = new(feet.X, feet.Z);
        if (looked is Vector2 last && Vector2.Distance(at, last) < Moved) return;
        looked = at;
        List<ulong> gone = [];
        foreach (((long X, long Z) square, List<Plant> trees) in squares)
            if (Off(square, at) > SolidUntil)
            {
                foreach (Plant tree in trees) gone.Add(tree.Spot);
                squares.Remove(square);
            }
        List<StaticMeshInstance> come = [];
        for (long z = Of(at.Y - SolidTo); z <= Of(at.Y + SolidTo); z++)
            for (long x = Of(at.X - SolidTo); x <= Of(at.X + SolidTo); x++)
            {
                if (squares.ContainsKey((x, z)) || Off((x, z), at) > SolidTo) continue;
                List<Plant> trees = plants.Trees(x * Square, z * Square, Square);
                squares.Add((x, z), trees);
                foreach (Plant tree in trees) come.Add(new(tree.Spot, Trunk, new(tree.Foot, Quaternion.Identity, new(tree.Trunk, 1, tree.Trunk))));
            }
        Count += come.Count - gone.Count;
        if (come.Count + gone.Count > 0)
            spatial.ApplyCollisionResidency(new(session, default, default, default, come.ToArray(), default, gone.ToArray(), deferred));
    }

    /// <summary>The tree that is nearest to a spot of those that are solid, or null when there is none so near.</summary>
    internal Plant? Nearest(Vector3 spot, float within)
    {
        Plant? nearest = null;
        foreach (List<Plant> trees in squares.Values)
            foreach (Plant tree in trees)
                if (Off(tree, spot) is float off && off < within) (nearest, within) = (tree, off);
        return nearest;
    }

    /// <summary>How many trees of each kind stand so near.</summary>
    internal (int Oaks, int Pines, int Birches) About(Vector3 spot, float within)
    {
        (int Oaks, int Pines, int Birches) trees = default;
        foreach (List<Plant> square in squares.Values)
            foreach (Plant tree in square)
            {
                if (Off(tree, spot) >= within) continue;
                if (tree.Kind == PlantKind.Oak) trees.Oaks++;
                else if (tree.Kind == PlantKind.Pine) trees.Pines++;
                else trees.Birches++;
            }
        return trees;
    }

    private static long Of(double at) => (long)Math.Floor(at / Square);
    private static float Off(in Plant tree, Vector3 spot) => Vector2.Distance(new(tree.Foot.X, tree.Foot.Z), new(spot.X, spot.Z));

    /// <summary>How far a point is from a square, 0 inside it.</summary>
    private static float Off((long X, long Z) square, Vector2 at)
    {
        Vector2 low = new((float)(square.X * Square), (float)(square.Z * Square));
        return Vector2.Distance(at, Vector2.Clamp(at, low, low + new Vector2((float)Square)));
    }

    public void Dispose()
    {
        ulong[] all = [.. squares.Values.SelectMany(trees => trees).Select(tree => tree.Spot)];
        spatial.ApplyCollisionResidency(new(session, default, default, default, default, new[] { Trunk }, all));
        squares.Clear();
        Count = 0;
    }
}
