using Rusty.Engine;
using RustyWorlds.Lasting;

namespace Crossroads.Breach;

/// <summary>
/// The cubes of the wall while the player is near. They take a few updates to load, and what is loaded is the wall as it was when that began. Before anybody can see or
/// touch it, whatever has become of its parts since is made so. So a result that comes late never puts the old wall back.
/// </summary>
/// <param name="engine">The Engine.</param>
/// <param name="session">Where the cubes stand.</param>
/// <param name="game">What has the parts.</param>
/// <param name="loads">How many updates it takes. None, and it is there at once.</param>
internal sealed class NearWall(IEngineContext engine, SpatialSession session, BreachGame game, int loads)
{
    // The parts, in the order of the plans, and what each looks like now.
    private readonly SitePart[] parts = [.. game.Sites.All.SelectMany(site => site.Parts)];
    private Left[]? asked, shown;
    private int waits;

    internal bool IsHere => shown is not null;
    internal bool IsLoading => asked is not null;

    /// <summary>Told which cubes are about to go, while they are still there, and which have come.</summary>
    internal Action<SitePart, VoxelAddress[]>? Breaks { get; init; }
    internal Action? Changed { get; init; }

    /// <summary>Between two steps of play. It comes, it goes, or it is made like its parts are.</summary>
    internal void Step(bool near)
    {
        if (!near)
        {
            // What is still on its way is for nobody any more.
            asked = null;
            if (shown is null) return;
            Edit(BreachMap.Cubes.Where(cube => StandsNow(cube)).Select(cube => new VoxelEdit(0, VoxelEditKind.Clear, AddressOf(cube), 0)));
            shown = null;
            return;
        }
        if (shown is null)
        {
            if (asked is null) (asked, waits) = ([.. parts.Select(part => part.Left)], loads);
            if (waits-- > 0) return;
            (shown, asked) = (asked, null);
            Edit(BreachMap.Cubes.Where(cube => StandsNow(cube)).Select(cube => new VoxelEdit(0, VoxelEditKind.Set, AddressOf(cube), (uint)cube.Of)));
            Follow(seen: false);
        }
        else Follow(seen: true);
    }

    private void Follow(bool seen)
    {
        for (int i = 0; i < parts.Length; i++)
        {
            SitePart part = parts[i];
            Left was = shown![i];
            if (part.Left == was) continue;
            BreachMap.Built[] its = [.. BreachMap.Cubes.Where(cube => cube.Part == part.Name)];
            VoxelAddress[] goes = [.. its.Where(cube => BreachMap.Stands(cube, was) && !BreachMap.Stands(cube, part.Left)).Select(AddressOf)];
            if (seen && goes.Length > 0) Breaks?.Invoke(part, goes);
            shown[i] = part.Left;
            // What the masons have put there looks newer than the rest.
            Edit([.. goes.Select(at => new VoxelEdit(0, VoxelEditKind.Clear, at, 0)),
                .. its.Where(cube => !BreachMap.Stands(cube, was) && BreachMap.Stands(cube, part.Left)).Select(cube => new VoxelEdit(0, VoxelEditKind.Set, AddressOf(cube), (uint)(cube.Of == Of.Stone ? Of.New : cube.Of)))]);
        }
    }

    private bool StandsNow(BreachMap.Built cube) => cube.Part is null || BreachMap.Stands(cube, shown![Array.FindIndex(parts, part => part.Name == cube.Part)]);

    private void Edit(IEnumerable<VoxelEdit> edits)
    {
        engine.Voxel.ApplyEdits(new(session, edits.ToArray()));
        Changed?.Invoke();
    }

    private static VoxelAddress AddressOf(BreachMap.Built cube) => new(cube.X, cube.Y, cube.Z);
}
