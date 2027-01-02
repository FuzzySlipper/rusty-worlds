using System.Text.Json;
using Crossroads.Checks;
using Crossroads.FieldOfWar;
using Crossroads.Holding;
using Crossroads.Island;
using Crossroads.Parish;
using Crossroads.Ring;
using Crossroads.Street;
using Crossroads.Village;
using Crossroads.Water;
using Crossroads.Yard;
using Rusty.Engine;

namespace Crossroads.Scenes;

/// <summary>
/// Every flagship scene by name, in order (<see cref="All"/>[0] is the default boot scene). Add a scene by adding its line here.
/// A scene in which the player does something that takes time, or something can hold the world, adds that to the play time it is given.
/// </summary>
internal static class SceneList
{
    internal static readonly (string Name, string Says, Func<Making, IScene> Make)[] All =
    [
        ("street", "A street inside a town's wall, with a shop, a house, an inn and a gate. Nearly everything in it can be used, by you and by the people who live there. Type 'night' or 'day' (or switch in the developer menu) to play the watchman stealth night.", making => new StreetScene(making)),
        ("island", "An island nearly seven kilometres across, made from a number: mountains about a bay, rivers, lakes and a long coast. You can walk all of it, wade its rivers and swim. A dog comes along. Every number is another island, and always the same one.", making => new IslandScene(making)),
        ("village", $"{Village} Nobody of the village dies under homely rules; switch 'mortal' rules or the 'robber' moor quest in words or the developer menu.", making => new VillageScene(making, new HomelyRules())),
        ("raid", "The village while six raiders come in at the gateway. You have a sword and a bow.", making => new VillageScene(making, new HomelyRules(), raiders: 6)),
        ("yard", "A farmyard with a barn, a cart, a well and a gate behind you, and four raiders who fight as a group: leader, archer and two with blades. Press V to look from above at each fighter's part, place and turn, or switch to the night road wolves or hill watch overlook.", making => new YardScene(making, YardScenario.Raiders)),
        ("ring", "A room with one man in it who strikes at you, to find out how a blow should count. Every number of it can be changed while you play. After a blow you can hold the world and see from above what counted.", making => new RingScene(making)),
        ("hands", "A small room with a target post to try switching hands and held items on the real action timeline: a blade, a rifle with a support hand and a two-stage prime, a two-handed staff, an empty hand, an off-hand lantern, a right-hand guard, and left-hand spells. You can save partway and hide the first-person view.", making => new HoldingScene(making)),
        ("parish", "A hamlet on a heath, with a cottage you can walk into and a cave that runs under the street. The page says where you are and what it is like there. A dog goes with you. There is a cellar behind a door in the cottage and a ruin behind one in the rocks to the west, and whoever is close behind comes through after you. A ring, a journey and a faint take you further than you can walk. You have a bow with blunt arrows. In the ruin there is a closet with a hammer in it, and what you do there stays done until you have been away for a month.", making => new ParishScene(making)),
        ("water", "A river basin with a gentle bank to wade in from, a still pool beside a flowing current, a submerged stone arch to dive under (hold C to dive, Space to rise), and 15 seconds of air with switchable drowning policies.", making => new WaterScene(making)),
        ("field-of-war", "Two lines of soldiers that load, fire by volley, march, waver and fall, a 40-man melee on the flank, a 12-pounder gun and crew on a hill 400 m off, camps with rows of reserves, and powder smoke.", making => new FieldOfWarScene(making)),
    ];

    /// <summary>Scenes for a check of what is drawn. A tool starts them by name, and neither the menu nor any list has them, for there is nothing to play in them.</summary>
    internal static readonly (string Name, string Says, Func<Making, IScene> Make)[] ForChecks = DrawnScene.All;

    private const string Village = "A village in the morning. There are people to deal with, a stall, an inn, and beyond the gateway a moor with deer and wolves. You have a sword and a bow.";

    /// <summary>
    /// How a scene is made again from what it wrote of itself (<see cref="IScene.Written"/>). The text is read here, before anything
    /// is left, so a damaged one throws a <see cref="JsonException"/> while the scene now playing goes on.
    /// </summary>
    internal static Func<Making, IScene> From(string name, string text) => name switch
    {
        "street" => StreetScene.From(text),
        "island" => IslandScene.From(text),
        "village" or "raid" => VillageScene.From(text),
        "yard" => YardScene.From(text),
        "ring" => RingScene.From(text),
        "hands" => HoldingScene.From(text),
        "parish" => ParishScene.From(text),
        "water" => WaterScene.From(text),
        _ => throw new ArgumentException($"The {name} is never saved.", nameof(name)),
    };

    internal static bool IsSaved(string name) => name is "street" or "island" or "village" or "raid" or "yard" or "ring" or "hands" or "parish" or "water";

    internal static bool Has(string name) => Maker(name) is not null;

    internal static Func<Making, IScene>? Maker(string name) => Array.Find([.. All, .. ForChecks], scene => scene.Name == name).Make;

    /// <summary>What the scene list says of how a scene is played.</summary>
    internal static string Says(string name) => Array.Find(All, scene => scene.Name == name).Says ?? "";
}
