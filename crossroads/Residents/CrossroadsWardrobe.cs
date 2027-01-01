using Crossroads.Towns;
using Rusty.Engine;
using RustyWorlds.Residents;
using RustyWorlds.Towns;

namespace Crossroads.Residents;

/// <summary>
/// Crossroads' declarative resident wardrobe, asset layout, and place population recipes built strictly on
/// the public <see cref="RustyWorlds.Residents"/> API against Crossroads' four body frames, ten shipped
/// near/far body GLBs (<c>content/people/*.glb</c>), and real <see cref="Town.Buildings"/> workplaces.
/// </summary>
internal static class CrossroadsWardrobe
{
    /// <summary>Crossroads' four rigged body frames from <c>Bodies/bank.json</c>.</summary>
    internal static readonly string[] Frames = ["tall-man", "short-man", "short-woman", "tall-woman"];

    /// <summary>All ten shipped near+far body GLB stems under <c>content/people/</c>.</summary>
    internal static readonly string[] ShippedBodies =
    [
        "man", "guard", "farmhand", "robber",
        "keeper", "raider",
        "woman", "grandmother",
        "maid", "weaver",
    ];

    /// <summary>Maps Crossroads trade <see cref="TradeRecipe.WorkplaceGood"/> keys to <see cref="Town"/> <see cref="GoodFor"/> constants.</summary>
    internal static IReadOnlyDictionary<string, GoodFor> WorkplaceGoods { get; } =
        new Dictionary<string, GoodFor>(StringComparer.Ordinal)
        {
            ["work"] = Good.Work,
            ["guest_bed"] = Good.GuestBed,
        };

    /// <summary>Default near/far LOD hysteresis and culling thresholds for Crossroads residents.</summary>
    internal static PersonLodTuning DefaultLodTuning { get; } = new(
        FarEnterMetres: 22.0f,
        FarLeaveMetres: 19.0f,
        CullMetres: 115.0f,
        MaxOpensPerFrame: 2);

    /// <summary>Shared Crossroads wardrobe catalog.</summary>
    internal static WardrobeCatalog Catalog { get; } = CreateCatalog();

    /// <summary>Shared Crossroads asset layout backed by shipped <c>content/people/*.glb</c> files.</summary>
    internal static WardrobeAssetLayout AssetLayout { get; } = CreateAssetLayout();

    /// <summary>Builds Crossroads' complete <see cref="WardrobeCatalog"/>.</summary>
    internal static WardrobeCatalog CreateCatalog()
    {
        Dictionary<string, FrameSpec> frames = new(StringComparer.Ordinal)
        {
            ["tall-man"] = new(
                StatureM: 1.86f,
                Builds: [new("lean", "Lean"), new("average", "Average"), new("broad", "Broad")],
                MinHeightCm: 178,
                MaxHeightCm: 194,
                AllowsBeard: true),
            ["short-man"] = new(
                StatureM: 1.72f,
                Builds: [new("lean", "Lean"), new("average", "Average"), new("stout", "Stout")],
                MinHeightCm: 164,
                MaxHeightCm: 178,
                AllowsBeard: true),
            ["short-woman"] = new(
                StatureM: 1.56f,
                Builds: [new("slender", "Slender"), new("mid", "Mid"), new("sturdy", "Sturdy")],
                MinHeightCm: 148,
                MaxHeightCm: 163,
                AllowsBeard: false),
            ["tall-woman"] = new(
                StatureM: 1.70f,
                Builds: [new("slender", "Slender"), new("mid", "Mid"), new("sturdy", "Sturdy")],
                MinHeightCm: 162,
                MaxHeightCm: 177,
                AllowsBeard: false),
        };

        Dictionary<string, FaceSpec> faces = new(StringComparer.Ordinal)
        {
            ["tall_man_young"] = new("tall-man", "#D8B094", ["cropped", "parted", "swept"], ["brown", "black", "chestnut"], Older: false),
            ["tall_man_older"] = new("tall-man", "#C8A084", ["cropped", "receding"], ["brown", "silver", "iron"], Older: true),
            ["short_man_young"] = new("short-man", "#D5AC8F", ["cropped", "parted", "curly"], ["brown", "black", "auburn"], Older: false),
            ["short_man_older"] = new("short-man", "#C49C80", ["cropped", "receding"], ["brown", "silver", "iron"], Older: true),
            ["short_woman_young"] = new("short-woman", "#E0B99E", ["bob", "braid", "bun"], ["brown", "black", "blonde"], Older: false),
            ["short_woman_older"] = new("short-woman", "#CEA68C", ["bun", "pinned"], ["brown", "silver", "iron"], Older: true),
            ["tall_woman_young"] = new("tall-woman", "#DCB498", ["braid", "bun", "swept"], ["brown", "auburn", "blonde"], Older: false),
            ["tall_woman_older"] = new("tall-woman", "#CA9F84", ["bun", "pinned"], ["brown", "silver", "iron"], Older: true),
        };

        Dictionary<string, CutSpec> cuts = new(StringComparer.Ordinal)
        {
            ["man"] = new("tall-man", "Townsman's Coat", "tall_man_young", BoundLegs: true, Shoes: "boots"),
            ["farmhand"] = new("tall-man", "Farmhand's Tunic", "tall_man_young", Shoes: "clogs"),
            ["guard"] = new("tall-man", "Watchman's Coat", "tall_man_young", Uniform: true, BoundLegs: true, Shoes: "marching"),
            ["robber"] = new("tall-man", "Moorland Cloak", "tall_man_young", Shoes: "boots"),
            ["keeper"] = new("short-man", "Keeper's Apron Coat", "short_man_young", Panel: true, Shoes: "boots"),
            ["raider"] = new("short-man", "Outrider's Jerkin", "short_man_young", Uniform: true, Shoes: "marching"),
            ["woman"] = new("short-woman", "Village Gown", "short_woman_young", Shoes: "flats"),
            ["grandmother"] = new("short-woman", "Elder's Shawl Dress", "short_woman_older", Panel: true, Shoes: "flats"),
            ["maid"] = new("tall-woman", "Maid's Apron Dress", "tall_woman_young", Panel: true, Shoes: "flats"),
            ["weaver"] = new("tall-woman", "Weaver's Mantle", "tall_woman_young", BoundLegs: true, Shoes: "boots"),
        };

        Dictionary<string, HatSpec> hats = new(StringComparer.Ordinal)
        {
            ["cap_tall_m"] = new("tall-man", "Wool Cap", "block", 0.30f),
            ["helm_tall_m"] = new("tall-man", "Watch Cap", "block", 0.35f, Uniform: true),
            ["brim_short_m"] = new("short-man", "Merchant Brim", "block", 0.35f),
            ["helm_short_m"] = new("short-man", "Outrider Cap", "block", 0.35f, Uniform: true),
            ["shawl_short_w"] = new("short-woman", "Head Shawl", "sewn", 0.25f),
            ["kerchief_tall_w"] = new("tall-woman", "Linen Kerchief", "sewn", 0.20f),
        };

        Dictionary<string, string> inks = new(StringComparer.Ordinal)
        {
            ["black"] = "#1C1A19",
            ["brown"] = "#5A3D2B",
            ["chestnut"] = "#6E4229",
            ["auburn"] = "#7E3F24",
            ["blonde"] = "#C8A664",
            ["silver"] = "#B8BDC2",
            ["iron"] = "#7A8086",
        };

        Dictionary<string, string[]> colours = new(StringComparer.Ordinal)
        {
            ["ochre"] = ["#9B7232", "#C49A52", "#5E431B"],
            ["russet"] = ["#7D3C2C", "#A85942", "#472017"],
            ["slate"] = ["#3A4652", "#5A6775", "#1F262E"],
            ["moss"] = ["#3B5234", "#58754E", "#212E1D"],
            ["linen"] = ["#C2B8A3", "#DDD5C4", "#857C6A"],
            ["navy"] = ["#1E344D", "#335275", "#101D2B"],
            ["crimson"] = ["#7A1F28", "#A6323D", "#451016"],
            ["ash"] = ["#595652", "#78746E", "#33312E"],
        };

        string[] eyes = ["hazel", "grey", "brown", "blue"];

        Dictionary<string, int> bodyWeights = new(StringComparer.Ordinal)
        {
            ["lean"] = 30,
            ["average"] = 50,
            ["broad"] = 20,
            ["stout"] = 25,
            ["slender"] = 30,
            ["mid"] = 50,
            ["sturdy"] = 20,
        };

        Dictionary<string, int> grooming = new(StringComparer.Ordinal)
        {
            ["none"] = 45,
            ["short"] = 35,
            ["full"] = 20,
        };

        Dictionary<AdultAge, IReadOnlyDictionary<string, double>> groomingAge = new()
        {
            [AdultAge.Young] = new Dictionary<string, double>(StringComparer.Ordinal) { ["none"] = 2.0, ["short"] = 1.0, ["full"] = 0.25 },
            [AdultAge.Adult] = new Dictionary<string, double>(StringComparer.Ordinal) { ["none"] = 1.0, ["short"] = 1.2, ["full"] = 1.0 },
            [AdultAge.Older] = new Dictionary<string, double>(StringComparer.Ordinal) { ["none"] = 0.4, ["short"] = 1.0, ["full"] = 2.4 },
        };

        Dictionary<string, DressSetSpec> sets = new(StringComparer.Ordinal)
        {
            ["valley"] = new(
                Id: "valley",
                Label: "Valley Folk",
                District: "valley",
                Roles: new Dictionary<string, RoleRecipe>(StringComparer.Ordinal)
                {
                    ["work_tall_m"] = new("Field Hand", ["farmhand", "man"], ["none", "cap_tall_m"], ["ochre", "moss", "slate"]),
                    ["craft_tall_m"] = new("Craftsman", ["man"], ["none", "cap_tall_m"], ["slate", "russet", "ochre"]),
                    ["work_short_m"] = new("Keeper", ["keeper"], ["none", "brim_short_m"], ["ochre", "russet", "slate"]),
                    ["work_short_w"] = new("Villager", ["woman", "grandmother"], ["none", "shawl_short_w"], ["linen", "ochre", "moss"]),
                    ["work_tall_w"] = new("Maid", ["maid", "weaver"], ["none", "kerchief_tall_w"], ["linen", "slate", "moss"]),
                    ["craft_tall_w"] = new("Weaver", ["weaver"], ["none", "kerchief_tall_w"], ["slate", "russet", "linen"]),
                }),
            ["moor"] = new(
                Id: "moor",
                Label: "Moorlanders",
                District: "moor",
                Roles: new Dictionary<string, RoleRecipe>(StringComparer.Ordinal)
                {
                    ["work_tall_m"] = new("Moor Hand", ["robber", "farmhand"], ["none", "cap_tall_m"], ["ash", "russet", "moss"]),
                    ["craft_tall_m"] = new("Moor Trader", ["robber", "man"], ["cap_tall_m", "none"], ["ash", "slate", "russet"]),
                    ["work_short_m"] = new("Moor Factor", ["raider", "keeper"], ["none", "brim_short_m"], ["ash", "russet", "slate"]),
                    ["work_short_w"] = new("Moor Woman", ["woman", "grandmother"], ["shawl_short_w", "none"], ["ash", "russet", "moss"]),
                    ["work_tall_w"] = new("Moor Weaver", ["weaver", "maid"], ["kerchief_tall_w", "none"], ["ash", "russet", "slate"]),
                    ["craft_tall_w"] = new("Moor Clothier", ["weaver"], ["kerchief_tall_w"], ["ash", "russet"]),
                }),
            ["parish_watch"] = new(
                Id: "parish_watch",
                Label: "Parish Watch",
                District: "valley",
                Roles: new Dictionary<string, RoleRecipe>(StringComparer.Ordinal)
                {
                    ["watch_tall_m"] = new("Gate Watchman", ["guard"], ["helm_tall_m"]),
                    ["watch_short_m"] = new("Outrider Watchman", ["raider"], ["helm_short_m"]),
                },
                Livery: "navy",
                Liveries: ["navy", "crimson"],
                SetKind: "guard"),
            ["road_watch"] = new(
                Id: "road_watch",
                Label: "Road Watch",
                District: "moor",
                Roles: new Dictionary<string, RoleRecipe>(StringComparer.Ordinal)
                {
                    ["watch_tall_m"] = new("Road Guard", ["guard"], ["helm_tall_m"]),
                    ["watch_short_m"] = new("Road Outrider", ["raider"], ["helm_short_m"]),
                },
                Livery: "crimson",
                Liveries: ["crimson", "slate"],
                SetKind: "guard"),
        };

        Dictionary<string, TraitGroupSpec> traitGroups = new(StringComparer.Ordinal)
        {
            ["scarf"] = new(
                Key: "scarf",
                Values: new HashSet<string>(["wool_scarf", "linen_kerchief", "braided_cord"], StringComparer.Ordinal),
                WeightsByOrigin: new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal)
                {
                    ["valley"] = new Dictionary<string, double>(StringComparer.Ordinal)
                    {
                        ["plain"] = 45.0,
                        ["wool_scarf"] = 25.0,
                        ["linen_kerchief"] = 20.0,
                        ["braided_cord"] = 10.0,
                    },
                    ["moor"] = new Dictionary<string, double>(StringComparer.Ordinal)
                    {
                        ["plain"] = 20.0,
                        ["wool_scarf"] = 55.0,
                        ["linen_kerchief"] = 5.0,
                        ["braided_cord"] = 20.0,
                    },
                    ["default"] = new Dictionary<string, double>(StringComparer.Ordinal)
                    {
                        ["plain"] = 60.0,
                        ["wool_scarf"] = 20.0,
                        ["linen_kerchief"] = 10.0,
                        ["braided_cord"] = 10.0,
                    },
                },
                NoneKey: "plain",
                IncludeInTwinCheck: true,
                WeightAdjuster: static (ctx, key, weight) =>
                    string.Equals(key, "wool_scarf", StringComparison.Ordinal) && ctx.Age == AdultAge.Older
                        ? weight * 2.5
                        : weight),
            ["dialect"] = new(
                Key: "dialect",
                Values: new HashSet<string>(["valley_burr", "moor_drawl", "road_cant"], StringComparer.Ordinal),
                WeightsByOrigin: new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal)
                {
                    ["valley"] = new Dictionary<string, double>(StringComparer.Ordinal)
                    {
                        ["plain"] = 20.0,
                        ["valley_burr"] = 75.0,
                        ["road_cant"] = 5.0,
                    },
                    ["moor"] = new Dictionary<string, double>(StringComparer.Ordinal)
                    {
                        ["plain"] = 10.0,
                        ["moor_drawl"] = 70.0,
                        ["road_cant"] = 20.0,
                    },
                    ["default"] = new Dictionary<string, double>(StringComparer.Ordinal)
                    {
                        ["plain"] = 50.0,
                        ["valley_burr"] = 25.0,
                        ["road_cant"] = 25.0,
                    },
                },
                NoneKey: "plain",
                IncludeInTwinCheck: false),
        };

        Dictionary<string, string[]> allFrameCraftSlots = new(StringComparer.Ordinal)
        {
            ["tall-man"] = ["craft_tall_m", "work_tall_m"],
            ["short-man"] = ["work_short_m"],
            ["short-woman"] = ["work_short_w"],
            ["tall-woman"] = ["craft_tall_w", "work_tall_w"],
        };

        Dictionary<string, string[]> allFrameWorkSlots = new(StringComparer.Ordinal)
        {
            ["tall-man"] = ["work_tall_m", "craft_tall_m"],
            ["short-man"] = ["work_short_m"],
            ["short-woman"] = ["work_short_w"],
            ["tall-woman"] = ["work_tall_w", "craft_tall_w"],
        };

        Dictionary<string, TradeRecipe> trades = new(StringComparer.Ordinal)
        {
            ["innkeeper"] = new(
                Key: "innkeeper",
                Label: "Innkeeper",
                Guard: false,
                RoleSlotsByFrame: allFrameCraftSlots,
                WorkplaceGood: "guest_bed",
                PreferredBuildingKinds: ["inn", "town inn"],
                NeedsWorkplace: true,
                DefaultWorkLine: "Tending the inn counter.",
                DefaultRestLine: "Sitting by the hearth.",
                TraitAffinities: new Dictionary<string, double>(StringComparer.Ordinal) { ["scarf"] = 1.8 }),
            ["smith"] = new(
                Key: "smith",
                Label: "Smith",
                Guard: false,
                RoleSlotsByFrame: allFrameCraftSlots,
                WorkplaceGood: "work",
                PreferredBuildingKinds: ["smithy", "town smithy"],
                NeedsWorkplace: true,
                DefaultWorkLine: "Working at the anvil.",
                DefaultRestLine: "Cooling off beside the forge."),
            ["baker"] = new(
                Key: "baker",
                Label: "Baker",
                Guard: false,
                RoleSlotsByFrame: allFrameWorkSlots,
                WorkplaceGood: "work",
                PreferredBuildingKinds: ["bakery", "oven house"],
                NeedsWorkplace: true,
                DefaultWorkLine: "Baking loaves at the oven.",
                DefaultRestLine: "Dusting flour off the apron."),
            ["shopkeeper"] = new(
                Key: "shopkeeper",
                Label: "Shopkeeper",
                Guard: false,
                RoleSlotsByFrame: allFrameCraftSlots,
                WorkplaceGood: "work",
                PreferredBuildingKinds: ["shop", "corner shop"],
                NeedsWorkplace: true,
                DefaultWorkLine: "Keeping the shop counter.",
                DefaultRestLine: "Tallying the day's coin.",
                TraitAffinities: new Dictionary<string, double>(StringComparer.Ordinal) { ["scarf"] = 2.0 }),
            ["farmhand"] = new(
                Key: "farmhand",
                Label: "Farmhand",
                Guard: false,
                RoleSlotsByFrame: allFrameWorkSlots,
                WorkplaceGood: "work",
                PreferredBuildingKinds: ["barn", "open"],
                NeedsWorkplace: true,
                DefaultWorkLine: "Tending the barn and bean beds.",
                DefaultRestLine: "Resting on a bench by the well.",
                CombineRoleSlots: true),
            ["watch"] = new(
                Key: "watch",
                Label: "Watchman",
                Guard: true,
                RoleSlotsByFrame: new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["tall-man"] = ["watch_tall_m"],
                    ["short-man"] = ["watch_short_m"],
                },
                WorkplaceGood: "work",
                PreferredBuildingKinds: ["guardhouse", "guard post", "open"],
                NeedsWorkplace: true,
                Frames: ["tall-man", "short-man"],
                DefaultWorkLine: "Keeping watch beside the gate.",
                DefaultRestLine: "Off shift at the guardhouse."),
            ["drifter"] = new(
                Key: "drifter",
                Label: "Drifter",
                Guard: false,
                RoleSlotsByFrame: allFrameWorkSlots,
                WorkplaceGood: null,
                NeedsWorkplace: false,
                DefaultWorkLine: "Passing through the crossroads.",
                DefaultRestLine: "Lingering on the green."),
        };

        string[] valleyMale = ["Bram", "Dell", "Finn", "Holm", "Joss", "Lorn", "Tam", "Wil", "Hob", "Rafe", "Jory", "Dunn", "Cole", "Ned"];
        string[] valleyFemale = ["Ada", "Cora", "Edda", "Greta", "Ines", "Kaya", "Nan", "Meg", "Sib", "Alys", "Peg", "Ivy", "Maud"];
        string[] valleySurnames = ["Birch", "Marsh", "Hollow", "Ridge", "Ford", "Heath", "Thorn", "Brook", "Combe", "Larch", "Stile", "Moss", "Fallow", "Reed", "Croft", "Dale"];

        string[] moorMale = ["Alder", "Cairn", "Garr", "Orin", "Soren", "Tor", "Barrow", "Kestrel"];
        string[] moorFemale = ["Bryn", "Fen", "Maren", "Rowan", "Tamsin", "Yara", "Lark", "Sable"];
        string[] moorSurnames = ["Crag", "Fell", "Mire", "Peat", "Scree", "Tarn", "Wold", "Bracken"];

        Dictionary<string, NamePoolSpec> names = new(StringComparer.Ordinal)
        {
            ["default"] = BuildNamePool(valleyMale, valleyFemale, valleySurnames),
            ["valley"] = BuildNamePool(valleyMale, valleyFemale, valleySurnames),
            ["moor"] = BuildNamePool(moorMale, moorFemale, moorSurnames),
        };

        Dictionary<string, MeansBand> cutMeans = new(StringComparer.Ordinal)
        {
            ["farmhand"] = MeansBand.Humble,
            ["robber"] = MeansBand.Humble,
            ["maid"] = MeansBand.Humble,
            ["man"] = MeansBand.Modest,
            ["woman"] = MeansBand.Modest,
            ["keeper"] = MeansBand.Comfortable,
            ["grandmother"] = MeansBand.Comfortable,
            ["weaver"] = MeansBand.Comfortable,
        };

        Dictionary<string, MeansBand> hatMeans = new(StringComparer.Ordinal)
        {
            ["none"] = MeansBand.Humble,
            ["cap_tall_m"] = MeansBand.Modest,
            ["shawl_short_w"] = MeansBand.Modest,
            ["kerchief_tall_w"] = MeansBand.Modest,
            ["brim_short_m"] = MeansBand.Comfortable,
        };

        return new WardrobeCatalog(
            Frames: frames,
            Faces: faces,
            Cuts: cuts,
            Hats: hats,
            Inks: inks,
            Colours: colours,
            Eyes: eyes,
            BodyWeights: bodyWeights,
            Grooming: grooming,
            Sets: sets,
            Trades: trades,
            Names: names,
            CutMeans: cutMeans,
            HatMeans: hatMeans,
            OlderInks: new HashSet<string>(["silver", "iron"], StringComparer.Ordinal),
            OlderHairs: new HashSet<string>(["receding", "pinned"], StringComparer.Ordinal),
            GroomingAgeMultipliers: groomingAge,
            TraitGroups: traitGroups);
    }

    /// <summary>
    /// Builds Crossroads' <see cref="WardrobeAssetLayout"/> mapped directly onto the shipped
    /// <c>content/people/*.glb</c> near+far whole-body meshes and frame motion packs.
    /// Because Crossroads ships complete single-figure GLBs with embedded textures and no build morphs,
    /// <see cref="FitCrossroadsPieces"/> collapses each runtime assembly plan to a single near/far body piece.
    /// </summary>
    internal static WardrobeAssetLayout CreateAssetLayout() => new(
        FaceModel: static face => NearModel(BodyForFace(face)),
        FaceTexture: static face => NearModel(BodyForFace(face)),
        FaceDryTexture: null,
        HairModel: static (face, _) => NearModel(BodyForFace(face)),
        CutModel: static cut => NearModel(cut),
        FabricTexture: static fabric => NearModel(fabric),
        TrimTexture: null,
        HatModel: static hat => NearModel(BodyForHat(hat)),
        HatTexture: static hat => NearModel(BodyForHat(hat)),
        BeardModel: static beard => NearModel(BodyForBeard(beard)),
        EyeTexture: static _ => NearModel("man"),
        FitPieces: FitCrossroadsPieces,
        ValidateCustomAssets: ValidateShippedFarAndMotionAssets);

    /// <summary>Declarative population spec for <see cref="OldVillage"/>.</summary>
    internal static PlacePeopleSpec CreateOldVillageSpec() => new(
        Place: OldVillage.Name,
        Seed: 0x4352_4F53_5352_4F41UL,
        People: "valley",
        Allegiance: "valley",
        Guard: new PlaceGuardSpec(Set: "parish_watch", Livery: "navy", Allegiance: "valley"),
        Outsiders: new PlaceOutsidersSpec(
            Share: 0.35,
            From: new Dictionary<string, double>(StringComparer.Ordinal) { ["moor"] = 1.0 }),
        Trades: new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["farmhand"] = 4,
            ["watch"] = 1,
            ["innkeeper"] = 1,
        },
        Named:
        [
            new(
                Id: "ada",
                Trade: "innkeeper",
                Name: "Ada Kettle",
                Frame: "tall-woman",
                Cut: "maid",
                HomeKind: "inn",
                Traits: new Dictionary<string, string>(StringComparer.Ordinal) { ["scarf"] = "linen_kerchief" }),
            new(
                Id: "bram",
                Trade: "shopkeeper",
                Name: "Bram Mercer",
                Frame: "short-man",
                Cut: "keeper",
                HomeKind: "shop"),
            new(
                Id: "edda",
                Trade: "baker",
                Name: "Edda Hearth",
                Frame: "short-woman",
                Age: "older",
                Cut: "grandmother",
                HomeKind: "bakery",
                Traits: new Dictionary<string, string>(StringComparer.Ordinal) { ["scarf"] = "wool_scarf" }),
            new(
                Id: "finn",
                Trade: "smith",
                Name: "Finn Anvil",
                Frame: "tall-man",
                Beard: "full",
                HomeKind: "smithy"),
            new(
                Id: "holm",
                Trade: "watch",
                Name: "Holm Gate",
                Shift: "day",
                Frame: "tall-man",
                HomeKind: "guardhouse"),
            new(
                Id: "rafe",
                Trade: "drifter",
                Name: "Rafe Moor",
                People: "moor",
                Allegiance: "valley",
                Cut: "robber",
                Traits: new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["scarf"] = "plain",
                    ["dialect"] = "moor_drawl",
                }),
        ]);

    /// <summary>Declarative population spec for a procedurally laid <see cref="WalledVillage"/>.</summary>
    internal static PlacePeopleSpec CreateWalledVillageSpec(int number = 1) => new(
        Place: WalledVillage.Called(number),
        Seed: 0x5741_4C4C_4544_0000UL + (ulong)number,
        People: "valley",
        Allegiance: "valley",
        Guard: new PlaceGuardSpec(Set: "parish_watch", Livery: "crimson", Allegiance: "valley"),
        Outsiders: new PlaceOutsidersSpec(
            Share: 0.40,
            From: new Dictionary<string, double>(StringComparer.Ordinal) { ["moor"] = 1.0 }),
        Trades: new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["farmhand"] = 2,
            ["watch"] = 1,
            ["shopkeeper"] = 1,
            ["baker"] = 1,
        },
        Named:
        [
            new(Id: "walled_innkeeper", Trade: "innkeeper", Frame: "tall-woman", HomeKind: "town inn"),
            new(Id: "walled_smith", Trade: "smith", Frame: "tall-man", HomeKind: "town smithy"),
            new(Id: "walled_captain", Trade: "watch", Shift: "day", Frame: "tall-man", HomeKind: "guard post"),
            new(Id: "walled_visitor", Trade: "drifter", People: "moor", Allegiance: "moor", Cut: "raider"),
        ]);

    /// <summary>Validates Crossroads' catalog and places against any asset-existence predicate.</summary>
    internal static ValidationReport Validate(
        IReadOnlyList<PlacePeopleSpec> places,
        Func<string, bool> assetExists,
        WardrobeCatalog? catalog = null,
        WardrobeAssetLayout? layout = null) =>
        WardrobeValidator.ValidateAll(catalog ?? Catalog, places, layout ?? AssetLayout, assetExists);

    /// <summary>Validates Crossroads' catalog and default places against shipped files on disk under <paramref name="contentRoot"/>.</summary>
    internal static ValidationReport ValidateOnDisk(string contentRoot, IReadOnlyList<PlacePeopleSpec>? places = null) =>
        Validate(places ?? [CreateOldVillageSpec(), CreateWalledVillageSpec()], AssetExistsOnDisk(contentRoot));

    /// <summary>Validates Crossroads' catalog and default places through the real Engine's <see cref="IEngineContext.Content"/>.</summary>
    internal static ValidationReport ValidateInContent(IEngineContext engine, IReadOnlyList<PlacePeopleSpec>? places = null) =>
        Validate(places ?? [CreateOldVillageSpec(), CreateWalledVillageSpec()], AssetExistsInContent(engine));

    /// <summary>Generates deterministic residents for <paramref name="place"/>, preserving any saved entries in <paramref name="keptById"/>.</summary>
    internal static IReadOnlyList<DrawnPerson> GenerateCast(
        PlacePeopleSpec place,
        IReadOnlyDictionary<string, DrawnPerson>? keptById = null,
        WardrobeCatalog? catalog = null) =>
        PlacePeopleGenerator.Generate(catalog ?? Catalog, place, keptById);

    /// <summary>Re-dresses an existing resident for a new trade while keeping their birth ID, body, identity, and traits intact.</summary>
    internal static DrawnPerson Redress(
        PlacePeopleSpec place,
        DrawnPerson person,
        string newTradeKey,
        string? newShift = null,
        string? overrideSet = null,
        string? overrideLivery = null,
        WardrobeCatalog? catalog = null) =>
        PlacePeopleGenerator.RedressForTrade(catalog ?? Catalog, place, person, newTradeKey, newShift, overrideSet, overrideLivery);

    /// <summary>Selects the distance LOD tier with hysteresis.</summary>
    internal static PersonLod? ChooseLod(PersonLod? current, float distanceSquared, PersonLodTuning? tuning = null) =>
        PieceAssemblyPlanner.ChooseLod(current, distanceSquared, tuning ?? DefaultLodTuning);

    /// <summary>Builds the piece assembly plan for a single resident at <paramref name="lod"/>.</summary>
    internal static PersonAssemblyPlan PlanAssembly(DrawnPerson person, PersonLod lod, WardrobeCatalog? catalog = null, WardrobeAssetLayout? layout = null) =>
        PieceAssemblyPlanner.Plan(catalog ?? Catalog, layout ?? AssetLayout, person, lod);

    /// <summary>Collects deduplicated far-first preload mesh paths across <paramref name="people"/>.</summary>
    internal static string[] CollectPreloadMeshes(IEnumerable<DrawnPerson> people, WardrobeCatalog? catalog = null, WardrobeAssetLayout? layout = null) =>
        PieceAssemblyPlanner.CollectPreloadMeshes(catalog ?? Catalog, layout ?? AssetLayout, people);

    /// <summary>Matches every generated resident needing a workplace against a real <see cref="Town"/>'s buildings.</summary>
    internal static WorkplaceReport MatchWorkplaces(IReadOnlyList<DrawnPerson> people, Town town, WardrobeCatalog? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(town);
        return MatchWorkplaces(people, town.Buildings, catalog);
    }

    /// <summary>Matches every generated resident needing a workplace against a town's <see cref="Building"/> list.</summary>
    internal static WorkplaceReport MatchWorkplaces(IReadOnlyList<DrawnPerson> people, IReadOnlyList<Building> buildings, WardrobeCatalog? catalog = null) =>
        WorkplaceMatcher.Match(people, catalog ?? Catalog, buildings, WorkplaceGoods);

    /// <summary>Creates a disk-backed <c>assetExists</c> predicate rooted at Crossroads' <c>content/</c> folder.</summary>
    internal static Func<string, bool> AssetExistsOnDisk(string contentRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentRoot);
        return relativePath => File.Exists(Path.Combine(contentRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
    }

    /// <summary>Creates an <see cref="IEngineContext.Content"/>-backed <c>assetExists</c> predicate.</summary>
    internal static Func<string, bool> AssetExistsInContent(IEngineContext engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        return relativePath =>
        {
            try
            {
                using ContentReference reference = engine.Content.OpenReference(new(relativePath));
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        };
    }

    internal static string NearModel(string body) => $"people/{body}.glb";
    internal static string FarModel(string body) => $"people/{body}-far.glb";

    private static NamePoolSpec BuildNamePool(string[] male, string[] female, string[] surnames) => new(
        MaleGiven: male,
        FemaleGiven: female,
        Surnames: surnames,
        GivenByFrame: new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["tall-man"] = male,
            ["short-man"] = male,
            ["short-woman"] = female,
            ["tall-woman"] = female,
        });

    private static string BodyForFace(string face) => face switch
    {
        "tall_man_young" or "tall_man_older" => "man",
        "short_man_young" or "short_man_older" => "keeper",
        "short_woman_young" => "woman",
        "short_woman_older" => "grandmother",
        "tall_woman_young" => "maid",
        "tall_woman_older" => "weaver",
        _ => "man",
    };

    private static string BodyForHat(string hat) => hat switch
    {
        "cap_tall_m" => "farmhand",
        "helm_tall_m" => "guard",
        "brim_short_m" => "keeper",
        "helm_short_m" => "raider",
        "shawl_short_w" => "grandmother",
        "kerchief_tall_w" => "weaver",
        _ => "man",
    };

    private static string BodyForBeard(string beard) => beard switch
    {
        "full" => "farmhand",
        _ => "man",
    };

    private static void FitCrossroadsPieces(DrawnPerson person, CutSpec cut, PersonLod lod, List<PieceSpec> pieces)
    {
        // Crossroads ships complete single-figure GLBs (people/<cut>.glb and people/<cut>-far.glb) with embedded
        // head, face, hair, and garments and without build or hat-seat morphs. Collapse the multi-piece default
        // plan to one whole-body piece per resident so a renderer never draws overlapping figures; custom traits
        // such as scarf and dialect remain as metadata on DrawnPerson.Traits.
        string meshPath = lod == PersonLod.Far ? FarModel(person.Cut) : NearModel(person.Cut);
        string appearanceKey = lod == PersonLod.Far
            ? $"body-far:{person.Cut}|{cut.Frame}|{person.Colour}"
            : $"body-near:{person.Cut}|{cut.Frame}|{person.Colour}";

        pieces.Clear();
        pieces.Add(new PieceSpec(
            Slot: PersonPieceSlot.Coat,
            MeshPath: meshPath,
            AppearanceKey: appearanceKey,
            MorphTargets: []));
    }

    private static void ValidateShippedFarAndMotionAssets(
        WardrobeCatalog catalog,
        Func<string, bool> assetExists,
        List<ValidationIssue> issues)
    {
        foreach (string cutId in catalog.Cuts.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            string farPath = FarModel(cutId);
            if (!assetExists(farPath))
                issues.Add(new ValidationIssue(ValidationSeverity.Error, $"cut:{cutId}", $"Missing companion far mesh '{farPath}'."));
        }

        foreach (string frameId in catalog.Frames.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            string baseMotion = $"people/motions/{frameId}-base.glb";
            if (!assetExists(baseMotion))
                issues.Add(new ValidationIssue(ValidationSeverity.Error, $"frame:{frameId}", $"Missing frame motion pack '{baseMotion}'."));
        }
    }
}
