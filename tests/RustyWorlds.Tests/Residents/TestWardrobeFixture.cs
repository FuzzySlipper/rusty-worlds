using RustyWorlds.Residents;

namespace RustyWorlds.Tests.Residents;

/// <summary>
/// Strictly game-agnostic synthetic wardrobe catalog and asset layout shared by the Residents test suite.
/// Contains zero game-specific lore identifiers while exercising every catalog feature: frames, faces,
/// skull-fitted hairs, cuts, hats, civilian and guard dress sets, trades, custom ancestries, and trait groups.
/// </summary>
internal static class TestWardrobeFixture
{
    internal static WardrobeAssetLayout CreateLayout(
        Action<DrawnPerson, CutSpec, PersonLod, List<PieceSpec>>? fitPieces = null,
        Action<WardrobeCatalog, Func<string, bool>, List<ValidationIssue>>? validateCustomAssets = null) =>
        new(
            FaceModel: face => $"people/faces/{face}.glb",
            FaceTexture: face => $"people/faces/{face}.png",
            FaceDryTexture: face => $"people/faces/{face}-dry.png",
            HairModel: (face, hair) => $"people/hair/{face}-{hair}.glb",
            CutModel: cut => $"people/cuts/{cut}.glb",
            FabricTexture: fabric => $"people/fabrics/{fabric}.png",
            TrimTexture: trim => $"people/trims/{trim}.png",
            HatModel: hat => $"people/hats/{hat}.glb",
            HatTexture: hat => $"people/hats/{hat}.png",
            BeardModel: beard => $"people/groom/{beard}.glb",
            EyeTexture: eye => $"people/eyes/{eye}.png",
            FitPieces: fitPieces,
            ValidateCustomAssets: validateCustomAssets);

    internal static WardrobeCatalog CreateCatalog(bool includeAncestriesAndTraits = true)
    {
        Dictionary<string, FrameSpec> frames = new(StringComparer.Ordinal)
        {
            ["m"] = new(
                StatureM: 1.78f,
                Builds: [new("lean", "Lean"), new("average", "Average"), new("broad", "Broad")],
                MinHeightCm: 166,
                MaxHeightCm: 186),
            ["f"] = new(
                StatureM: 1.65f,
                Builds: [new("slender", "Slender"), new("mid", "Mid"), new("sturdy", "Sturdy")],
                MinHeightCm: 155,
                MaxHeightCm: 174),
        };

        Dictionary<string, FaceSpec> faces = new(StringComparer.Ordinal)
        {
            ["m_young"] = new("m", "#D8B094", ["short", "parted"], ["brown", "black", "auburn"], Older: false),
            ["m_older"] = new("m", "#C99F84", ["short", "receding"], ["brown", "silver"], Older: true),
            ["f_young"] = new("f", "#E0B99E", ["bob", "bun", "braid"], ["brown", "black", "blonde"], Older: false),
            ["f_older"] = new("f", "#CFA88E", ["bun", "pinned"], ["brown", "silver"], Older: true),
        };

        Dictionary<string, CutSpec> cuts = new(StringComparer.Ordinal)
        {
            ["tunic_m"] = new("m", "Plain Tunic", "m_young"),
            ["coat_m"] = new("m", "Tailored Coat", "m_young", Pattern: "wool", Trims: "brass", BoundLegs: true, Shoes: "boots"),
            ["sentry_m"] = new("m", "Watch Coat", "m_young", Uniform: true, BoundLegs: true, Shoes: "marching"),
            ["tunic_f"] = new("f", "Plain Dress", "f_young"),
            ["coat_f"] = new("f", "Tailored Mantle", "f_young", Pattern: "linen", Trims: "braid", Panel: true, Shoes: "flats"),
            ["sentry_f"] = new("f", "Watch Mantle", "f_young", Uniform: true, Shoes: "marching"),
        };

        Dictionary<string, HatSpec> hats = new(StringComparer.Ordinal)
        {
            ["cap_m"] = new("m", "Work Cap", "block", 0.3f),
            ["brim_m"] = new("m", "Fine Brim", "block", 0.4f),
            ["helm_m"] = new("m", "Watch Cap", "block", 0.35f, Uniform: true),
            ["kerchief_f"] = new("f", "Kerchief", "sewn", 0.2f),
            ["bonnet_f"] = new("f", "Fine Bonnet", "block", 0.4f),
            ["helm_f"] = new("f", "Watch Kepi", "block", 0.35f, Uniform: true),
        };

        Dictionary<string, string> inks = new(StringComparer.Ordinal)
        {
            ["black"] = "#1C1A19",
            ["brown"] = "#5A3D2B",
            ["auburn"] = "#7E3F24",
            ["blonde"] = "#C8A664",
            ["silver"] = "#B8BDC2",
            ["iron"] = "#7A8086",
        };

        Dictionary<string, string[]> colours = new(StringComparer.Ordinal)
        {
            ["slate"] = ["#3A4652", "#5A6775", "#1F262E"],
            ["ochre"] = ["#9B7232", "#C49A52", "#5E431B"],
            ["russet"] = ["#7D3C2C", "#A85942", "#472017"],
            ["navy"] = ["#1E344D", "#335275", "#101D2B"],
            ["crimson"] = ["#7A1F28", "#A6323D", "#451016"],
            ["forest"] = ["#2E4F38", "#487354", "#182B1E"],
        };

        string[] eyes = ["amber", "blue", "hazel", "grey"];

        Dictionary<string, int> bodyWeights = new(StringComparer.Ordinal)
        {
            ["lean"] = 30,
            ["average"] = 50,
            ["broad"] = 20,
            ["slender"] = 30,
            ["mid"] = 50,
            ["sturdy"] = 20,
        };

        Dictionary<string, int> grooming = new(StringComparer.Ordinal)
        {
            ["none"] = 40,
            ["trim"] = 35,
            ["full"] = 25,
        };

        Dictionary<string, DressSetSpec> sets = new(StringComparer.Ordinal)
        {
            ["harbour"] = new(
                Id: "harbour",
                Label: "Harbourfolk",
                District: "harbour",
                Roles: new Dictionary<string, RoleRecipe>(StringComparer.Ordinal)
                {
                    ["labour_m"] = new("Labourer", ["tunic_m"], ["none", "cap_m"], ["slate", "ochre"]),
                    ["clerk_m"] = new("Clerk", ["coat_m"], ["none", "brim_m"], ["slate", "forest"]),
                    ["labour_f"] = new("Labourer", ["tunic_f"], ["none", "kerchief_f"], ["slate", "ochre"]),
                    ["clerk_f"] = new("Clerk", ["coat_f"], ["none", "bonnet_f"], ["slate", "forest"]),
                }),
            ["highland"] = new(
                Id: "highland",
                Label: "Highlanders",
                District: "highland",
                Roles: new Dictionary<string, RoleRecipe>(StringComparer.Ordinal)
                {
                    ["labour_m"] = new("Labourer", ["tunic_m", "coat_m"], ["none", "cap_m", "brim_m"], ["russet", "forest"]),
                    ["clerk_m"] = new("Clerk", ["coat_m"], ["brim_m"], ["russet", "ochre"]),
                    ["labour_f"] = new("Labourer", ["tunic_f", "coat_f"], ["none", "kerchief_f", "bonnet_f"], ["russet", "forest"]),
                    ["clerk_f"] = new("Clerk", ["coat_f"], ["bonnet_f"], ["russet", "ochre"]),
                }),
            ["steppe"] = new(
                Id: "steppe",
                Label: "Steppefolk",
                District: "steppe",
                Roles: new Dictionary<string, RoleRecipe>(StringComparer.Ordinal)
                {
                    ["labour_m"] = new("Labourer", ["tunic_m"], ["cap_m"], ["ochre", "russet"]),
                    ["clerk_m"] = new("Clerk", ["coat_m"], ["brim_m"], ["ochre", "slate"]),
                    ["labour_f"] = new("Labourer", ["tunic_f"], ["kerchief_f"], ["ochre", "russet"]),
                    ["clerk_f"] = new("Clerk", ["coat_f"], ["bonnet_f"], ["ochre", "slate"]),
                }),
            ["harbour_watch"] = new(
                Id: "harbour_watch",
                Label: "Harbour Watch",
                District: "harbour",
                Roles: new Dictionary<string, RoleRecipe>(StringComparer.Ordinal)
                {
                    ["sentry_m"] = new("Watchman", ["sentry_m"], ["helm_m"]),
                    ["sentry_f"] = new("Watchwoman", ["sentry_f"], ["helm_f"]),
                },
                Livery: "navy",
                Liveries: ["navy", "slate"],
                SetKind: "guard"),
            ["citadel_guard"] = new(
                Id: "citadel_guard",
                Label: "Citadel Guard",
                District: "highland",
                Roles: new Dictionary<string, RoleRecipe>(StringComparer.Ordinal)
                {
                    ["sentry_m"] = new("Guard", ["sentry_m"], ["helm_m"]),
                    ["sentry_f"] = new("Guard", ["sentry_f"], ["helm_f"]),
                },
                Livery: "crimson",
                Liveries: ["crimson", "ochre"],
                SetKind: "guard"),
        };

        Dictionary<string, TradeRecipe> trades = new(StringComparer.Ordinal)
        {
            ["porter"] = new(
                Key: "porter",
                Label: "Porter",
                Guard: false,
                RoleSlotsByFrame: new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["m"] = ["labour_m"],
                    ["f"] = ["labour_f"],
                },
                WorkplaceGood: "dock_work",
                PreferredBuildingKinds: ["warehouse", "wharf"],
                DefaultWorkLine: "Hauling crates.",
                DefaultRestLine: "Resting by the quay."),
            ["clerk"] = new(
                Key: "clerk",
                Label: "Clerk",
                Guard: false,
                RoleSlotsByFrame: new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["m"] = ["clerk_m", "labour_m"],
                    ["f"] = ["clerk_f", "labour_f"],
                },
                WorkplaceGood: "ledger_work",
                PreferredBuildingKinds: ["customs", "counting_house"],
                DefaultWorkLine: "Checking manifests.",
                DefaultRestLine: "Taking tea."),
            ["townsfolk"] = new(
                Key: "townsfolk",
                Label: "Townsfolk",
                Guard: false,
                RoleSlotsByFrame: new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["m"] = ["labour_m", "clerk_m"],
                    ["f"] = ["labour_f", "clerk_f"],
                },
                WorkplaceGood: "market",
                CombineRoleSlots: true),
            ["scholar"] = new(
                Key: "scholar",
                Label: "Scholar",
                Guard: false,
                RoleSlotsByFrame: new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["m"] = ["clerk_m"],
                    ["f"] = ["clerk_f"],
                },
                WorkplaceGood: "study",
                TraitAffinities: includeAncestriesAndTraits
                    ? new Dictionary<string, double>(StringComparer.Ordinal) { ["mark"] = 5.0 }
                    : null),
            ["gate_watch"] = new(
                Key: "gate_watch",
                Label: "Gate Watch",
                Guard: true,
                RoleSlotsByFrame: new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["m"] = ["captain_m", "sentry_m"],
                    ["f"] = ["captain_f", "sentry_f"],
                },
                WorkplaceGood: "watch",
                PreferredBuildingKinds: ["gatehouse", "watchtower"]),
            ["drifter"] = new(
                Key: "drifter",
                Label: "Drifter",
                Guard: false,
                RoleSlotsByFrame: new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["m"] = ["labour_m"],
                    ["f"] = ["labour_f"],
                },
                NeedsWorkplace: false),
        };

        Dictionary<string, NamePoolSpec> names = new(StringComparer.Ordinal)
        {
            ["default"] = new(
                MaleGiven: ["Alden", "Bram", "Caleb", "Dorian", "Ellis", "Felix", "Gideon", "Hugh", "Ivan", "Jonah"],
                FemaleGiven: ["Clara", "Della", "Edith", "Flora", "Greta", "Hazel", "Iris", "June", "Klara", "Lina"],
                Surnames: ["Ash", "Brook", "Cove", "Dale", "Fenn", "Grove", "Hale", "Lark", "Marsh", "Reed", "Stone", "Vale"]),
            ["highland"] = new(
                MaleGiven: ["Callum", "Duncan", "Ewan", "Fergus", "Gordon", "Hamish"],
                FemaleGiven: ["Ailsa", "Catriona", "Elspeth", "Fiona", "Isla", "Mairi"],
                Surnames: ["Crag", "Glen", "Heath", "Kerr", "Moor", "Ridge", "Tarn"]),
        };

        Dictionary<string, MeansBand> cutMeans = new(StringComparer.Ordinal)
        {
            ["tunic_m"] = MeansBand.Humble,
            ["coat_m"] = MeansBand.Wealthy,
            ["tunic_f"] = MeansBand.Humble,
            ["coat_f"] = MeansBand.Wealthy,
        };

        Dictionary<string, MeansBand> hatMeans = new(StringComparer.Ordinal)
        {
            ["none"] = MeansBand.Humble,
            ["cap_m"] = MeansBand.Modest,
            ["brim_m"] = MeansBand.Wealthy,
            ["kerchief_f"] = MeansBand.Modest,
            ["bonnet_f"] = MeansBand.Wealthy,
        };

        Dictionary<AdultAge, IReadOnlyDictionary<string, double>> groomingAge = new()
        {
            [AdultAge.Young] = new Dictionary<string, double>(StringComparer.Ordinal) { ["none"] = 2.0, ["trim"] = 1.0, ["full"] = 0.2 },
            [AdultAge.Adult] = new Dictionary<string, double>(StringComparer.Ordinal) { ["none"] = 1.0, ["trim"] = 1.2, ["full"] = 1.0 },
            [AdultAge.Older] = new Dictionary<string, double>(StringComparer.Ordinal) { ["none"] = 0.4, ["trim"] = 1.0, ["full"] = 2.5 },
        };

        Dictionary<string, IReadOnlyDictionary<string, double>>? ancestryWeights = null;
        Dictionary<string, AncestrySpec>? ancestries = null;
        Dictionary<string, TraitGroupSpec>? traitGroups = null;

        if (includeAncestriesAndTraits)
        {
            ancestries = new Dictionary<string, AncestrySpec>(StringComparer.Ordinal)
            {
                ["common"] = new(),
                ["ceramic"] = new(
                    Traits: new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal)
                    {
                        ["finish"] = new Dictionary<string, double>(StringComparer.Ordinal)
                        {
                            ["celadon"] = 2.0,
                            ["ivory"] = 2.0,
                            ["ochre_glaze"] = 1.0,
                        },
                    }),
                ["horned"] = new(
                    Traits: new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal)
                    {
                        ["crest"] = new Dictionary<string, double>(StringComparer.Ordinal)
                        {
                            ["arc"] = 1.0,
                            ["spire"] = 1.0,
                        },
                    },
                    FaceTraits: new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal)
                    {
                        ["coat_tone"] = new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["m_young"] = "wheat",
                            ["m_older"] = "ash",
                            ["f_young"] = "oat",
                            ["f_older"] = "mist",
                        },
                    },
                    SuppressBeard: true),
                ["aquatic"] = new(
                    Traits: new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal)
                    {
                        ["frill"] = new Dictionary<string, double>(StringComparer.Ordinal)
                        {
                            ["plain"] = 1.0,
                            ["kelp"] = 2.0,
                            ["coral"] = 1.0,
                        },
                    }),
            };

            ancestryWeights = new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal)
            {
                ["harbour"] = new Dictionary<string, double>(StringComparer.Ordinal) { ["common"] = 60, ["ceramic"] = 25, ["aquatic"] = 15 },
                ["highland"] = new Dictionary<string, double>(StringComparer.Ordinal) { ["common"] = 50, ["horned"] = 50 },
                ["default"] = new Dictionary<string, double>(StringComparer.Ordinal) { ["common"] = 100 },
            };

            traitGroups = new Dictionary<string, TraitGroupSpec>(StringComparer.Ordinal)
            {
                ["mark"] = new(
                    Key: "mark",
                    Values: new HashSet<string>(["minor", "major", "rare"], StringComparer.Ordinal),
                    WeightsByOrigin: new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal)
                    {
                        ["harbour"] = new Dictionary<string, double>(StringComparer.Ordinal)
                        {
                            ["plain"] = 85.0,
                            ["minor"] = 10.0,
                            ["major"] = 4.0,
                            ["rare"] = 1.0,
                        },
                        ["default"] = new Dictionary<string, double>(StringComparer.Ordinal)
                        {
                            ["plain"] = 96.0,
                            ["minor"] = 3.0,
                            ["major"] = 0.8,
                            ["rare"] = 0.2,
                        },
                    }),
                ["eyewear"] = new(
                    Key: "eyewear",
                    Values: new HashSet<string>(["round", "wire"], StringComparer.Ordinal),
                    WeightsByOrigin: new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal)
                    {
                        ["default"] = new Dictionary<string, double>(StringComparer.Ordinal)
                        {
                            ["plain"] = 80.0,
                            ["round"] = 12.0,
                            ["wire"] = 8.0,
                        },
                    },
                    WeightAdjuster: (ctx, key, weight) =>
                        key != "plain" && ctx.Age == AdultAge.Older ? weight * 6.0 : weight),
                ["guild"] = new(
                    Key: "guild",
                    Values: new HashSet<string>(["masons", "mariners"], StringComparer.Ordinal),
                    WeightsByOrigin: new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal),
                    IncludeInTwinCheck: false),
            };
        }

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
            DefaultAncestry: "common",
            AncestryWeights: ancestryWeights,
            Ancestries: ancestries,
            TraitGroups: traitGroups);
    }
}
