using Crossroads.Containers;
using Crossroads.Village;
using Crossroads.Walking;
using Rusty.Engine;

namespace Crossroads.Scenes;

/// <summary>Every scene by name, in the order the number keys start them. Add a scene by adding its line here.</summary>
internal static class SceneList
{
    internal static readonly (string Name, Func<IEngineContext, IScene> Make)[] All =
    [
        ("room", engine => new RoomScene(engine)),
        ("containers", engine => new ContainersScene(engine)),
        ("walking", engine => new WalkingScene(engine, pushed: false)),
        ("walking-pushed", engine => new WalkingScene(engine, pushed: true)),
        ("village", engine => new VillageScene(engine, new HomelyRules())),
        ("village-mortal", engine => new VillageScene(engine, new MortalRules(seed: 7))),
        ("raid", engine => new VillageScene(engine, new HomelyRules(), raiders: 6)),
    ];

    internal static bool Has(string name) => Array.Exists(All, scene => scene.Name == name);
}
