using Crossroads.Containers;
using Rusty.Engine;

namespace Crossroads.Scenes;

/// <summary>Every scene by name, in the order the number keys start them. Add a scene by adding its line here.</summary>
internal static class SceneList
{
    internal static readonly (string Name, Func<IEngineContext, IScene> Make)[] All =
    [
        ("room", engine => new RoomScene(engine)),
        ("containers", engine => new ContainersScene(engine)),
    ];

    internal static bool Has(string name) => Array.Exists(All, scene => scene.Name == name);
}
