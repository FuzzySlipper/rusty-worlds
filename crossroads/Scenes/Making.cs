using System.Numerics;
using Crossroads.Cubes;
using Rusty.Engine;
using RustyWorlds.Time;

namespace Crossroads.Scenes;

/// <summary>
/// What a scene is made with. While it is made, the one the player is in still stands, and what of the new one belongs to the Engine is
/// noted here. If making it fails halfway, all of that is let go again, or its lamps would go on shining into the old scene.
/// </summary>
internal sealed class Making(IEngineContext engine, PlayTime play) : IDisposable
{
    private readonly Stack<IDisposable> owned = [];

    internal IEngineContext Engine => engine;

    /// <summary>The scene's own time, to which it adds what takes time in it and what holds it.</summary>
    internal PlayTime Play => play;

    /// <summary>How things with a model of small cubes are drawn. A scene for which nobody says so draws boxes.</summary>
    internal DrawnAs Drawn { get; init; } = new(Way.Boxes);

    /// <summary>Replaces the current scene in place with another variant of the same named scene (such as day/night or mortal rules).</summary>
    internal Action<Func<Making, IScene>, string>? Switch { get; init; }

    /// <summary>Notes something the scene will let go itself, once it is made.</summary>
    internal T Own<T>(T thing) where T : IDisposable
    {
        owned.Push(thing);
        return thing;
    }

    /// <summary>The boxes that nearly every scene is built from.</summary>
    internal BoxWorld World(ReadOnlySpan<Box> boxes, Vector3? lamp = null, DaySky? sky = null, bool dark = false, CubeScene? cubes = null, double voxelSize = 1) => Own(new BoxWorld(engine, boxes, lamp, sky, dark, cubes, voxelSize));

    /// <summary>It is made, and lets go of everything itself from here on.</summary>
    internal void Made() => owned.Clear();

    public void Dispose()
    {
        while (owned.TryPop(out IDisposable? thing)) thing.Dispose();
    }
}
