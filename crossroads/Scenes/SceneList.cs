using Crossroads.Containers;
using Crossroads.Village;
using Crossroads.Walking;
using Rusty.Engine;
using RustyWorlds.Time;

namespace Crossroads.Scenes;

/// <summary>
/// Every scene by name, in the order the number keys start them. Add a scene by adding its line here. A scene in which the
/// player does something that takes time, or something can hold the world, adds that to the play time it is given.
/// </summary>
internal static class SceneList
{
    internal static readonly (string Name, Func<IEngineContext, PlayTime, IScene> Make)[] All =
    [
        ("room", (engine, _) => new RoomScene(engine)),
        ("containers", (engine, _) => new ContainersScene(engine)),
        ("walking", (engine, _) => new WalkingScene(engine, pushed: false)),
        ("walking-pushed", (engine, _) => new WalkingScene(engine, pushed: true)),
        ("village", (engine, play) => new VillageScene(engine, play, new HomelyRules())),
        ("village-mortal", (engine, play) => new VillageScene(engine, play, new MortalRules(seed: 7))),
        ("raid", (engine, play) => new VillageScene(engine, play, new HomelyRules(), raiders: 6)),
    ];

    internal static bool Has(string name) => Array.Exists(All, scene => scene.Name == name);
}
