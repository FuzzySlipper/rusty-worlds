using System.Text.Json;
using Crossroads.Barrels;
using Crossroads.Battles;
using Crossroads.Breach;
using Crossroads.Causeway;
using Crossroads.Checks;
using Crossroads.Containers;
using Crossroads.Field;
using Crossroads.FieldOfWar;
using Crossroads.WatchGate;
using Crossroads.Holding;
using Crossroads.Houses;
using Crossroads.Island;
using Crossroads.Market;
using Crossroads.Parish;
using Crossroads.Ring;
using Crossroads.Skirmish;
using Crossroads.Street;
using Crossroads.Village;
using Crossroads.Wagon;
using Crossroads.Walking;
using Crossroads.Water;
using Crossroads.Yard;
using Rusty.Engine;
using RustyWorlds.Time;

namespace Crossroads.Scenes;

/// <summary>
/// Every scene by name, in the order of the numbers that start them with Y held. Add a scene by adding its line here. A scene in which the
/// player does something that takes time, or something can hold the world, adds that to the play time it is given.
/// </summary>
internal static class SceneList
{
    internal static readonly (string Name, string Says, Func<Making, IScene> Make)[] All =
    [
        ("room", "A bare room with a post in it, to walk, jump and turn in.", making => new RoomScene(making)),
        ("containers", "A room with a chest that sells and a corpse that holds more than you can carry. You can take from both and put things in.", making => new ContainersScene(making)),
        ("walking", Den, making => new WalkingScene(making, pushed: false)),
        ("walking-pushed", Den, making => new WalkingScene(making, pushed: true)),
        ("village", $"{Village} Nobody of the village dies here.", making => new VillageScene(making, new HomelyRules())),
        ("village-mortal", $"{Village} Anyone can die here, a blow can miss, and wounds don't heal by themselves.", making => new VillageScene(making, new MortalRules(seed: 7))),
        ("raid", "The village while six raiders come in at the gateway. You have a sword and a bow.", making => new VillageScene(making, new HomelyRules(), raiders: 6)),
        ("robber", "The village on a day when a robber has his fire out on the moor. The guard at the gate pays for an end of that until nightfall. If you only wound him, his friends come. He holds a trader who asks to be taken to the stall.",
            making => new VillageScene(making, new HomelyRules(), robbers: true)),
        ("street", "A street inside a town's wall, with a shop, a house, an inn and a gate. Nearly everything in it can be used, by you and by the people who live there.", making => new StreetScene(making)),
        ("parish", "A hamlet on a heath, with a cottage you can walk into and a cave that runs under the street. The page says where you are and what it is like there. A dog goes with you. There is a cellar behind a door in the cottage and a ruin behind one in the rocks to the west, and whoever is close behind comes through after you. A ring, a journey and a faint take you further than you can walk. You have a bow with blunt arrows. In the ruin there is a closet with a hammer in it, and what you do there stays done until you have been away for a month.", making => new ParishScene(making)),
        ("island", "An island nearly seven kilometres across, made from a number: mountains about a bay, rivers, lakes and a long coast. You can walk all of it, wade its rivers and swim. A dog comes along. Every number is another island, and always the same one.", making => new IslandScene(making)),
        ("wagon", "A road with two bends, a grain wagon, a roadside post, and tracks at the bend.", making => new WagonScene(making)),
        ("causeway", "The wagon's road on a morning when a gun on a hill has orders to fire at its gatehouse and at its store. The wagon stands at a checkpoint for five minutes, the shots are in the air for ten seconds, and a clerk writes down what is left. All of it goes on wherever you are. You can watch from the ridge, rob the wagon, shut the gate, carry the grain out, or put the gun out of action, and the man who serves it hits you for that. If you are knocked down, rest, and you wake three days later and find what came of it. One second is one second, and lying down lets half a minute pass at once, or up to ten if you type how long.", making => new WagonScene(making, causeway: new CausewayStart())),
        ("ring", "A room with one man in it who strikes at you, to find out how a blow should count. Every number of it can be changed while you play. After a blow you can hold the world and see from above what counted.", making => new RingScene(making)),
        ("note", "The causeway on another morning, without a gun. The gate is shut. A clerk counts an empty store and writes it down, and the shut gate keeps him in and the grain out. When it opens at 09:28 he sets out with a true note that is of no use any more. The storekeeper rings the bell twice when the grain is there, and at 09:29 the factor at the depot decides whether to send another wagon. You can ask each of them what they know and from whom, and reach over the yard's wall by the bell to cut its rope. Lying down lets half a minute pass at once.", making => new WagonScene(making, causeway: CausewayStart.OfTheNote)),
        ("night", "The street after the bell, when nobody may be out. A watchman goes his round with a lantern, the shopkeeper sleeps above her shop and a dog lies by the inn. Get a loaf out of the shop and be back on your straw with it. They hear steps and shutters, they see you the sooner the more light is on you, and they show it before they know. The page says why, and in the morning who knows what.", making => new StreetScene(making, night: true)),
        ("downpour", $"{Rain} It is at the depot at 09:36.", making => new WagonScene(making, causeway: Rains(Storm.Comes))),
        ("downpour-early", $"{Rain} This time it comes sooner, while the store burns.", making => new WagonScene(making, causeway: Rains(Storm.Early))),
        ("downpour-by-day", "The morning of the downpour without a storm. The weather is drawn from a table instead, one kind for the whole day, and on this one it rains from midnight to midnight. Everybody goes by it in the same way.", making => new WagonScene(making, causeway: Rains(Storm.ByTheDay))),
        ("downpour-near", $"{Rain} You come at 09:34, and the first drops fall a minute later.", making => new WagonScene(making, causeway: Rains(Storm.Comes) with { From = 9 + 34 / 60d })),
        ("barrels", "The street with four barrels of powder in it, and people who stand about: in the open, behind a wall, and round a corner. Shoot at a barrel, or throw a flask with a fuse. The page says how much of the blast reached whom.", making => new BarrelsScene(making)),
        ("market", "The street on market day, with a lane between two rows of stalls. After a few seconds a lamp falls over there and its oil burns, and twelve people have to get past. Shut the way round with handcarts, throw a jar of burning oil, or walk among them in a ring of fire. You can save in the middle of it.", making => new MarketScene(making)),
        ("hands", "A small room with a target post to try switching hands and held items on the real action timeline: a blade, a rifle with a support hand and a two-stage prime, a two-handed staff, an empty hand, an off-hand lantern, a right-hand guard, and left-hand spells. You can save partway and hide the first-person view.", making => new HoldingScene(making)),
        ("water", "A river basin with a gentle bank to wade in from, a still pool beside a flowing current, a submerged stone arch to dive under (hold C to dive, Space to rise), and 15 seconds of air with switchable drowning policies.", making => new WaterScene(making)),
        ("field", "A valley with a road fork, meadow, river, narrow footbridge, stone bridge over an underpass, and east-bank branch.", making => new FieldScene(making)),
        ("flour", "A bakery at the end of a road, on a morning when the flour hasn't come. The baker asks whoever is there. The wagon stands where nobody can see it, behind a tree that came down in the night. Clear the road, carry the sacks, say no, or sleep: she bakes at half past eight tomorrow with what there is. If you say no, her brother goes at noon.",
            making => new WagonScene(making, flour: true)),
        ("gate", "A stone gateway guarded by the Watch, with uniform pieces in a chest round the corner.", making => new GateScene(making)),
        ("battle-bridge", "A battle for a bridge, in words. Nobody is drawn: the page says what you see and hear where you are. You can stand with them, do one of the few things that turn it, or leave.", making => new BattleScene(making, field: false)),
        ("battle-field", "A battle in a field, in words, with fifteen companies of forty on each side, over two days with a night between.", making => new BattleScene(making, field: true)),
        ("field-of-war", "Two lines of soldiers that load, fire by volley, march, waver and fall, a 40-man melee on the flank, a 12-pounder gun and crew on a hill 400 m off, camps with rows of reserves, and powder smoke.", making => new FieldOfWarScene(making)),
        ("breach", "A wall across a road, a gun that fires at it, and a messenger and a wagon that wait before it. The first shot lets the messenger through and the second the wagon. Then two masons close it in some days. Walk off round the hedge, or rest: all of it goes on.", making => new BreachScene(making)),
        ("skirmish", "Ten against ten in the open, and ten more behind each who march in when a third of the first are down. You are one of the blue. Near you they are people who fight, and far away the same soldiers are only counted. Walk in, strike somebody down, leave and come back: it goes on without you, with just those who are left.", making => new SkirmishScene(making)),
        ("houses", "Two timber houses by a road. Set one alight or lay a bomb by it, put it out again, or walk off past the barn: it burns on while nobody is there. In the left one a letter lies upstairs at the back.", making => new HousesScene(making)),
        ("letter", "The road of the two houses, with a smithy at one end and a farm at the other. The smith has a letter for his sister, and she moves on this very day. Take it to her, put it off, sell it, burn it or lose it. Her house can burn and people can die, and somebody else goes on with it as long as anybody can. The page of this place in the developer menu says how to bring each of these about.",
            making => new HousesScene(making, letter: true)),
        ("yard", "A farmyard with a barn, a cart, a well and a gate behind you, and four raiders who fight as a group: leader, archer and two with blades. Press V to look from above at each fighter's part, place and turn, or switch to the wolves on the road.",
            making => new YardScene(making, YardScenario.Raiders)),
        ("road", "A dark road at night with three wolves and a companion beside you. One wolf howls to call the pack while the other two flank through the grass, and your companion holds a melee circle and turns of his own. Press V to look from above.",
            making => new YardScene(making, YardScenario.Wolves)),
        ("hill", "The farmyard without you, watched from the north hill overlook: four raiders against four of the village watch, with places and no turn throttling. Walk off the ridge or rest (F, or 'rest 60' for an hour) and the fight goes on counted on the clock with the same wounds, arrows, courage and dice.",
            making => new YardScene(making, YardScenario.Watch)),
    ];

    /// <summary>Scenes for a check of what is drawn. A tool starts them by name, and neither the menu nor any list has them, for there is nothing to play in them.</summary>
    internal static readonly (string Name, string Says, Func<Making, IScene> Make)[] ForChecks = DrawnScene.All;

    private static CausewayStart Rains(Storm storm) => new(Storm: storm);

    private const string Rain = "The causeway on the morning of the gun, with a storm that comes over the horizon. Behind the depot the road forks, and two carts set out from there, one before the rain and one after it. The people go in when it gets too hard for them, and lightning strikes the old tree in the field. At half past ten a scout looks in the sunshine for the marks of the first. You can push the storm away, have time go faster, and ask everybody.";

    private const string Den = "A room, and a corridor north to a den behind a shut door. What lives there comes for you when the door opens. You can't fight, but you can work the door and flood the corridor.",
        Village = "A village in the morning. There are people to deal with, a stall, an inn, and beyond the gateway a moor with deer and wolves. You have a sword and a bow.";

    /// <summary>
    /// How a scene is made again from what it wrote of itself (<see cref="IScene.Written"/>). The text is read here, before anything
    /// is left, so a damaged one throws a <see cref="JsonException"/> while the scene now playing goes on.
    /// </summary>
    internal static Func<Making, IScene> From(string name, string text) => name switch
    {
        "village" => VillageScene.From(text, () => new HomelyRules()),
        "village-mortal" => VillageScene.From(text, () => new MortalRules(seed: 7)),
        "raid" => VillageScene.From(text, () => new HomelyRules()),
        "robber" => VillageScene.From(text, () => new HomelyRules(), robbers: true),
        "street" => StreetScene.From(text),
        "night" => StreetScene.From(text, night: true),
        "parish" => ParishScene.From(text),
        "island" => IslandScene.From(text),
        "wagon" => WagonScene.From(text),
        "flour" => WagonScene.From(text, flour: true),
        "causeway" => WagonScene.From(text, new CausewayStart()),
        "note" => WagonScene.From(text, CausewayStart.OfTheNote),
        "downpour" or "downpour-near" => WagonScene.From(text, Rains(Storm.Comes)),
        "downpour-early" => WagonScene.From(text, Rains(Storm.Early)),
        "downpour-by-day" => WagonScene.From(text, Rains(Storm.ByTheDay)),
        "market" => MarketScene.From(text),
        "ring" => RingScene.From(text),
        "hands" => HoldingScene.From(text),
        "water" => WaterScene.From(text),
        "field" => FieldScene.From(text),
        "gate" => GateScene.From(text),
        "breach" => BreachScene.From(text),
        "skirmish" => SkirmishScene.From(text),
        "houses" => HousesScene.From(text),
        "letter" => HousesScene.From(text, letter: true),
        "yard" or "road" or "hill" => YardScene.From(text),
        "battle-bridge" or "battle-field" => BattleScene.From(text, field: name == "battle-field"),
        _ => throw new ArgumentException($"The {name} is never saved.", nameof(name)),
    };

    internal static bool IsSaved(string name) => name is "village" or "robber" or "skirmish" or "battle-bridge" or "battle-field" or "village-mortal" or "raid" or "street" or "night" or "parish" or "island" or "wagon" or "flour" or "causeway" or "note" or "downpour" or "downpour-early" or "downpour-by-day" or "downpour-near" or "market" or "ring" or "hands" or "water" or "field" or "gate" or "breach" or "houses" or "letter" or "yard" or "road" or "hill";

    internal static bool Has(string name) => Maker(name) is not null;

    internal static Func<Making, IScene>? Maker(string name) => Array.Find([.. All, .. ForChecks], scene => scene.Name == name).Make;

    /// <summary>What the scene list says of how a scene is played.</summary>
    internal static string Says(string name) => Array.Find(All, scene => scene.Name == name).Says ?? "";
}
