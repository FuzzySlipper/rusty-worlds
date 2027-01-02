using System.Globalization;
using System.Text;

namespace RustyWorlds.Residents;

/// <summary>Severity level for a <see cref="ValidationIssue"/>.</summary>
public enum ValidationSeverity
{
    /// <summary>Blocking catalog, asset, or place error.</summary>
    Error,

    /// <summary>Advisory diagnostic such as a visual twin pair.</summary>
    Warning,
}

/// <summary>Structured diagnostic reported by <see cref="WardrobeValidator"/>.</summary>
/// <param name="Severity">Error or warning severity.</param>
/// <param name="Scope">Logical path identifying the catalog item, place, or resident.</param>
/// <param name="Message">Human-readable description of the issue.</param>
public sealed record ValidationIssue(
    ValidationSeverity Severity,
    string Scope,
    string Message);

/// <summary>Two residents in the same place who share face, hair, cut, ancestry, and visual traits.</summary>
/// <param name="Place">Place identifier.</param>
/// <param name="FirstId">Resident ID of the first appearance.</param>
/// <param name="SecondId">Resident ID of the duplicate appearance.</param>
/// <param name="Face">Shared face key.</param>
/// <param name="Hair">Shared hair key.</param>
/// <param name="Cut">Shared garment cut key.</param>
public sealed record TwinPair(
    string Place,
    string FirstId,
    string SecondId,
    string Face,
    string Hair,
    string Cut);

/// <summary>Aggregate result of a <see cref="WardrobeValidator"/> run.</summary>
/// <param name="Issues">All errors and warnings reported.</param>
/// <param name="Twins">All visual twin pairs detected across validated places.</param>
public sealed record ValidationReport(
    IReadOnlyList<ValidationIssue> Issues,
    IReadOnlyList<TwinPair> Twins)
{
    /// <summary><see langword="true"/> when <see cref="Issues"/> contains no <see cref="ValidationSeverity.Error"/> entries.</summary>
    public bool IsValid => !Issues.Any(i => i.Severity == ValidationSeverity.Error);

    /// <summary>All error-severity issues.</summary>
    public IEnumerable<ValidationIssue> Errors => Issues.Where(i => i.Severity == ValidationSeverity.Error);

    /// <summary>All warning-severity issues.</summary>
    public IEnumerable<ValidationIssue> Warnings => Issues.Where(i => i.Severity == ValidationSeverity.Warning);
}

/// <summary>
/// Maps catalog piece keys to content asset paths and optional game-specific piece-fitting and asset-validation hooks,
/// keeping <see cref="PieceAssemblyPlanner"/> and <see cref="WardrobeValidator"/> independent of any game's folder layout.
/// Multi-part pipelines supply head, hair, hat, beard, and texture delegates; whole-body pipelines may leave
/// sub-piece and texture delegates <see langword="null"/> and supply <paramref name="CutModel"/> (and optionally
/// <paramref name="FarCutModel"/>).
/// </summary>
/// <param name="FaceModel">Optional mapping from a face key to its head mesh path; omit on whole-body pipelines.</param>
/// <param name="FaceTexture">Optional mapping from a face key to its primary head texture path.</param>
/// <param name="FaceDryTexture">Optional mapping from a face key to a secondary/dry head texture path.</param>
/// <param name="HairModel">Optional mapping from <c>(faceKey, hairKey)</c> to the skull-fitted hair mesh path.</param>
/// <param name="CutModel">Maps a cut key to its near coat/body mesh path.</param>
/// <param name="FabricTexture">Optional mapping from a fabric/pattern key to its texture path.</param>
/// <param name="TrimTexture">Optional mapping from a trim key to its texture path (checked when <see cref="CutSpec.Pattern"/> is set).</param>
/// <param name="HatModel">Optional mapping from a hat key to its mesh path.</param>
/// <param name="HatTexture">Optional mapping from a hat key to its texture path.</param>
/// <param name="BeardModel">Optional mapping from a grooming/beard key to its mesh path.</param>
/// <param name="EyeTexture">Optional mapping from an eye paint key to its texture path.</param>
/// <param name="FitPieces">Optional hook invoked by <see cref="PieceAssemblyPlanner.Plan"/> to adjust pieces or attach game-specific slots.</param>
/// <param name="ValidateCustomAssets">Optional hook invoked by <see cref="WardrobeValidator.ValidateCatalog"/> to validate game-specific trait/ancestry assets.</param>
/// <param name="FarCutModel">Optional mapping from a cut key to its <see cref="PersonLod.Far"/> coat/body mesh path; falls back to <paramref name="CutModel"/> when <see langword="null"/>.</param>
public sealed record WardrobeAssetLayout(
    Func<string, string>? FaceModel,
    Func<string, string>? FaceTexture,
    Func<string, string>? FaceDryTexture,
    Func<string, string, string>? HairModel,
    Func<string, string> CutModel,
    Func<string, string>? FabricTexture = null,
    Func<string, string>? TrimTexture = null,
    Func<string, string>? HatModel = null,
    Func<string, string>? HatTexture = null,
    Func<string, string>? BeardModel = null,
    Func<string, string>? EyeTexture = null,
    Action<DrawnPerson, CutSpec, PersonLod, List<PieceSpec>>? FitPieces = null,
    Action<WardrobeCatalog, Func<string, bool>, List<ValidationIssue>>? ValidateCustomAssets = null,
    Func<string, string>? FarCutModel = null)
{
    /// <summary>
    /// Creates a whole-body <see cref="WardrobeAssetLayout"/> using <paramref name="cutModel"/> (and optional
    /// <paramref name="farCutModel"/>) with all multi-part sub-piece and texture delegates left <see langword="null"/>.
    /// </summary>
    public static WardrobeAssetLayout WholeBody(
        Func<string, string> cutModel,
        Func<string, string>? farCutModel = null,
        Action<DrawnPerson, CutSpec, PersonLod, List<PieceSpec>>? fitPieces = null,
        Action<WardrobeCatalog, Func<string, bool>, List<ValidationIssue>>? validateCustomAssets = null)
    {
        ArgumentNullException.ThrowIfNull(cutModel);
        return new WardrobeAssetLayout(
            FaceModel: null,
            FaceTexture: null,
            FaceDryTexture: null,
            HairModel: null,
            CutModel: cutModel,
            FitPieces: fitPieces,
            ValidateCustomAssets: validateCustomAssets,
            FarCutModel: farCutModel);
    }
}

/// <summary>
/// Full cross-set and cross-place validation check: confirms every referenced asset exists,
/// every piece fits its frame, every combination can be worn together, every trade works across
/// every applicable wardrobe set, every custom ancestry and trait fits its definition,
/// and reports any visual twins in a place.
/// </summary>
public static class WardrobeValidator
{
    /// <summary>Lower adult height bound in centimetres.</summary>
    public const int MinAdultHeightCm = 140;

    /// <summary>Upper adult height bound in centimetres.</summary>
    public const int MaxAdultHeightCm = 215;

    /// <summary>Validates <paramref name="catalog"/> and every place in <paramref name="places"/>.</summary>
    public static ValidationReport ValidateAll(
        WardrobeCatalog catalog,
        IReadOnlyList<PlacePeopleSpec> places,
        WardrobeAssetLayout layout,
        Func<string, bool> assetExists)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(places);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(assetExists);

        List<ValidationIssue> issues = [];
        List<TwinPair> twins = [];

        ValidateCatalog(catalog, layout, assetExists, issues);
        foreach (PlacePeopleSpec place in places)
            ValidatePlace(catalog, place, layout, assetExists, issues, twins);

        return new ValidationReport(issues, twins);
    }

    /// <summary>Validates all catalog references, hex colours, trait/ancestry tables, trade coverage, and asset files.</summary>
    public static void ValidateCatalog(
        WardrobeCatalog catalog,
        WardrobeAssetLayout layout,
        Func<string, bool> assetExists,
        List<ValidationIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(assetExists);
        ArgumentNullException.ThrowIfNull(issues);

        void Error(string scope, string message) => issues.Add(new(ValidationSeverity.Error, scope, message));
        void Warning(string scope, string message) => issues.Add(new(ValidationSeverity.Warning, scope, message));

        // 1. Frames & body weights
        HashSet<string> allBuildKeys = new(StringComparer.Ordinal);
        foreach ((string frameId, FrameSpec frame) in catalog.Frames)
        {
            if (frame.StatureM <= 0f) Error($"frame:{frameId}", "Frame stature must be positive.");
            if (frame.Builds.Length == 0) Error($"frame:{frameId}", "Frame has no builds.");
            if (frame.MinHeightCm > frame.MaxHeightCm)
                Error($"frame:{frameId}", $"Frame min height {frame.MinHeightCm} cm exceeds max height {frame.MaxHeightCm} cm.");
            if (frame.MinHeightCm < MinAdultHeightCm || frame.MaxHeightCm > MaxAdultHeightCm)
                Error($"frame:{frameId}", $"Frame height range [{frame.MinHeightCm}, {frame.MaxHeightCm}] cm falls outside adult bounds [{MinAdultHeightCm}, {MaxAdultHeightCm}].");
            foreach (FrameBuildSpec b in frame.Builds) allBuildKeys.Add(b.Key);
        }
        foreach (string buildKey in catalog.BodyWeights.Keys)
            if (!allBuildKeys.Contains(buildKey))
                Error($"bodyWeights:{buildKey}", $"Body weight references unknown build '{buildKey}'.");

        // 2. Inks & colours
        foreach ((string inkId, string hex) in catalog.Inks)
            if (!IsHexColor(hex)) Error($"ink:{inkId}", $"Ink '{inkId}' has invalid hex colour '{hex}'.");

        foreach ((string colId, string[] palette) in catalog.Colours)
        {
            if (palette.Length < 3) Error($"colour:{colId}", $"Colour '{colId}' needs at least 3 hex entries.");
            for (int i = 0; i < palette.Length; i++)
                if (!IsHexColor(palette[i])) Error($"colour:{colId}", $"Colour '{colId}[{i}]' is invalid hex '{palette[i]}'.");
        }

        // 3. Game-supplied custom asset validation hook
        layout.ValidateCustomAssets?.Invoke(catalog, assetExists, issues);

        // 4. Standalone trait groups
        if (catalog.TraitGroups is not null)
        {
            foreach ((string groupKey, TraitGroupSpec group) in catalog.TraitGroups)
            {
                string groupScope = $"traitGroup:{groupKey}";
                if (string.IsNullOrWhiteSpace(group.Key))
                    Error(groupScope, "Trait group key is empty.");
                else if (!string.Equals(group.Key, groupKey, StringComparison.Ordinal))
                    Error(groupScope, $"Trait group key '{group.Key}' does not match dictionary key '{groupKey}'.");

                foreach ((string origin, IReadOnlyDictionary<string, double> weights) in group.WeightsByOrigin)
                {
                    string originScope = $"{groupScope}/{origin}";
                    if (!string.Equals(origin, "default", StringComparison.Ordinal) && !catalog.Sets.ContainsKey(origin))
                        Error(originScope, $"Unknown origin '{origin}'.");
                    if (!weights.Values.Any(w => w > 0.0 && double.IsFinite(w)))
                        Error(originScope, "No positive weight.");
                    foreach ((string valueKey, double weight) in weights)
                    {
                        if (!string.Equals(valueKey, group.NoneKey, StringComparison.Ordinal) && !group.Values.Contains(valueKey))
                            Error(originScope, $"Unknown value '{valueKey}' for trait group '{group.Key}'.");
                        if (weight < 0.0 || !double.IsFinite(weight))
                            Error(originScope, $"Invalid weight for '{valueKey}'.");
                    }
                }
            }
        }

        // 5. Ancestries & ancestry weights
        if (catalog.Ancestries is { } families)
        {
            if (catalog.AncestryWeights is not null)
            {
                foreach ((string origin, IReadOnlyDictionary<string, double> weights) in catalog.AncestryWeights)
                {
                    string originScope = $"ancestryWeights:{origin}";
                    if (!string.Equals(origin, "default", StringComparison.Ordinal) && !catalog.Sets.ContainsKey(origin))
                        Error(originScope, $"Unknown origin '{origin}' for ancestry weights.");
                    if (!weights.Values.Any(w => w > 0.0 && double.IsFinite(w)))
                        Error(originScope, "No ancestry has positive weight.");
                    foreach ((string ancestryKey, double weight) in weights)
                    {
                        if (!families.ContainsKey(ancestryKey))
                            Error(originScope, $"Unknown ancestry '{ancestryKey}'.");
                        if (weight < 0.0 || !double.IsFinite(weight))
                            Error(originScope, $"Invalid weight for ancestry '{ancestryKey}'.");
                    }
                }
            }

            foreach ((string ancestryKey, AncestrySpec family) in families)
            {
                string ancestryScope = $"ancestry:{ancestryKey}";
                if (family.Traits is not null)
                {
                    foreach ((string traitKey, IReadOnlyDictionary<string, double> weights) in family.Traits)
                    {
                        if (!weights.Values.Any(w => w > 0.0 && double.IsFinite(w)))
                            Error(ancestryScope, $"No '{traitKey}' value has positive weight.");
                        foreach ((string valueKey, double weight) in weights)
                            if (weight < 0.0 || !double.IsFinite(weight))
                                Error(ancestryScope, $"Invalid weight for '{traitKey}' value '{valueKey}'.");
                    }
                }

                if (family.FaceTraits is not null)
                {
                    foreach ((string traitKey, IReadOnlyDictionary<string, string> byFace) in family.FaceTraits)
                    {
                        foreach (string faceId in catalog.Faces.Keys)
                            if (!byFace.ContainsKey(faceId))
                                Error(ancestryScope, $"No '{traitKey}' mapping for face '{faceId}'.");
                    }
                }
            }
        }

        // 6. Eyes
        if (catalog.Eyes.Count == 0) Error("eyes", "Catalog has no eye paints.");
        if (layout.EyeTexture is not null)
        {
            foreach (string eye in catalog.Eyes)
                CheckAsset($"eye:{eye}", layout.EyeTexture(eye), assetExists, issues);
        }

        // 7. Grooming (beards)
        if (layout.BeardModel is not null)
        {
            foreach (string beard in catalog.Grooming.Keys)
            {
                if (string.Equals(beard, "none", StringComparison.Ordinal)) continue;
                CheckAsset($"groom:{beard}", layout.BeardModel(beard), assetExists, issues);
            }
        }

        // 8. Faces & skull-fitted hair
        foreach ((string faceId, FaceSpec face) in catalog.Faces)
        {
            if (!catalog.Frames.ContainsKey(face.Frame))
                Error($"face:{faceId}", $"Face '{faceId}' references unknown frame '{face.Frame}'.");
            if (!IsHexColor(face.Skin))
                Error($"face:{faceId}", $"Face '{faceId}' has invalid skin hex '{face.Skin}'.");
            if (face.Hair.Length == 0)
                Error($"face:{faceId}", $"Face '{faceId}' has no hairstyles.");
            if (face.Inks.Length == 0)
                Error($"face:{faceId}", $"Face '{faceId}' has no hair inks.");

            if (layout.FaceModel is not null)
                CheckAsset($"face:{faceId}", layout.FaceModel(faceId), assetExists, issues);
            if (layout.FaceTexture is not null)
                CheckAsset($"face:{faceId}", layout.FaceTexture(faceId), assetExists, issues);
            if (layout.FaceDryTexture is not null)
                CheckAsset($"face:{faceId}", layout.FaceDryTexture(faceId), assetExists, issues);

            if (layout.HairModel is not null)
            {
                foreach (string hair in face.Hair)
                    CheckAsset($"face:{faceId}", layout.HairModel(faceId, hair), assetExists, issues);
            }
            foreach (string ink in face.Inks)
                if (!catalog.Inks.ContainsKey(ink))
                    Error($"face:{faceId}", $"Face '{faceId}' references unknown ink '{ink}'.");
        }

        // 9. Cuts
        foreach ((string cutId, CutSpec cut) in catalog.Cuts)
        {
            if (!catalog.Frames.ContainsKey(cut.Frame))
                Error($"cut:{cutId}", $"Cut '{cutId}' references unknown frame '{cut.Frame}'.");
            if (!catalog.Faces.TryGetValue(cut.BaseFace, out FaceSpec? baseFace))
                Error($"cut:{cutId}", $"Cut '{cutId}' references unknown base face '{cut.BaseFace}'.");
            else if (!string.Equals(baseFace.Frame, cut.Frame, StringComparison.Ordinal))
                Error($"cut:{cutId}", $"Cut '{cutId}' frame '{cut.Frame}' does not match base face '{cut.BaseFace}' frame '{baseFace.Frame}'.");

            CheckAsset($"cut:{cutId}", layout.CutModel(cutId), assetExists, issues);
            if (layout.FarCutModel is not null)
                CheckAsset($"cut:{cutId}", layout.FarCutModel(cutId), assetExists, issues);
            if (layout.FabricTexture is not null)
                CheckAsset($"cut:{cutId}", layout.FabricTexture(cut.Pattern ?? cutId), assetExists, issues);
            if (cut.Pattern is not null && layout.TrimTexture is not null)
                CheckAsset($"cut:{cutId}", layout.TrimTexture(cut.Trims), assetExists, issues);
        }

        // 10. Hats
        foreach ((string hatId, HatSpec hat) in catalog.Hats)
        {
            if (!catalog.Frames.ContainsKey(hat.Frame))
                Error($"hat:{hatId}", $"Hat '{hatId}' references unknown frame '{hat.Frame}'.");
            if (layout.HatModel is not null)
                CheckAsset($"hat:{hatId}", layout.HatModel(hatId), assetExists, issues);
            if (layout.HatTexture is not null)
                CheckAsset($"hat:{hatId}", layout.HatTexture(hatId), assetExists, issues);
        }

        // 11. Sets & their roles
        foreach ((string setId, DressSetSpec set) in catalog.Sets)
        {
            bool isLiverySet = !string.IsNullOrWhiteSpace(set.Livery);
            if (isLiverySet && !catalog.Colours.ContainsKey(set.Livery!))
                Error($"set:{setId}", $"Set '{setId}' references unknown livery colour '{set.Livery}'.");
            if (set.Liveries is not null)
            {
                foreach (string liv in set.Liveries)
                    if (!catalog.Colours.ContainsKey(liv))
                        Error($"set:{setId}", $"Set '{setId}' references unknown livery '{liv}' in liveries.");
            }

            foreach ((string slotId, RoleRecipe role) in set.Roles)
            {
                string scope = $"set:{setId}/{slotId}";
                if (role.Cuts.Length == 0) Error(scope, "Role defines no cuts.");
                string? expectedFrame = null;
                foreach (string cutId in role.Cuts)
                {
                    if (!catalog.Cuts.TryGetValue(cutId, out CutSpec? cut))
                        Error(scope, $"Role references unknown cut '{cutId}'.");
                    else
                    {
                        expectedFrame ??= cut.Frame;
                        if (!string.Equals(cut.Frame, expectedFrame, StringComparison.Ordinal))
                            Error(scope, $"Role mixes frames: cut '{cutId}' is '{cut.Frame}' vs '{expectedFrame}'.");
                    }
                }
                foreach (string hatId in role.Hats)
                {
                    if (string.Equals(hatId, "none", StringComparison.Ordinal)) continue;
                    if (!catalog.Hats.TryGetValue(hatId, out HatSpec? hat))
                        Error(scope, $"Role references unknown hat '{hatId}'.");
                    else if (expectedFrame is not null && !string.Equals(hat.Frame, expectedFrame, StringComparison.Ordinal))
                        Error(scope, $"Hat '{hatId}' frame '{hat.Frame}' does not match role cut frame '{expectedFrame}'.");
                }
                if (role.Colours is { Length: > 0 })
                {
                    foreach (string col in role.Colours)
                        if (!catalog.Colours.ContainsKey(col))
                            Error(scope, $"Role references unknown colour '{col}'.");
                }
                else if (!isLiverySet)
                {
                    Error(scope, "Non-livery role defines no colours.");
                }
            }
        }

        // 12. Trades across all compatible sets & frames
        foreach ((string tradeKey, TradeRecipe trade) in catalog.Trades)
        {
            string scope = $"trade:{tradeKey}";
            if (trade.TraitAffinities is not null)
            {
                foreach ((string traitKey, double mult) in trade.TraitAffinities)
                {
                    if (mult < 0.0 || !double.IsFinite(mult))
                        Error(scope, $"Trait affinity for '{traitKey}' must be a non-negative finite multiplier.");
                    if (catalog.TraitGroups is not null && !catalog.TraitGroups.ContainsKey(traitKey))
                        Error(scope, $"Trait affinity references unknown trait group '{traitKey}'.");
                }
            }

            string[] frames = trade.Frames is { Length: > 0 }
                ? trade.Frames
                : catalog.Frames.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
            if (frames.Length == 0) Error(scope, "Trade allows no frames.");

            foreach (string frame in frames)
            {
                if (!catalog.Frames.ContainsKey(frame))
                {
                    Error(scope, $"Trade references unknown frame '{frame}'.");
                    continue;
                }
                if (!trade.RoleSlotsByFrame.TryGetValue(frame, out string[]? slots) || slots.Length == 0)
                {
                    Error(scope, $"Trade has no role slot mapping for frame '{frame}'.");
                    continue;
                }

                foreach ((string setId, DressSetSpec set) in catalog.Sets)
                {
                    string requiredKind = trade.Guard ? "guard" : "civilian";
                    if (!string.Equals(set.SetKind, requiredKind, StringComparison.Ordinal)) continue;
                    (string[] cuts, string[] colours, string[] hats) = PlacePeopleGenerator.ResolveTradeWardrobe(catalog, trade, set, frame);
                    if (cuts.Length == 0)
                        Error(scope, $"Trade '{tradeKey}' yields no cuts for frame '{frame}' in set '{setId}'.");
                    if (colours.Length == 0)
                        Error(scope, $"Trade '{tradeKey}' yields no colours/livery for frame '{frame}' in set '{setId}'.");
                    if (hats.Length == 0)
                        Error(scope, $"Trade '{tradeKey}' yields no hats for frame '{frame}' in set '{setId}'.");
                }
            }
        }

        // 13. Name pools
        if (!catalog.Names.ContainsKey("default"))
            Error("names", "Catalog must provide a 'default' name pool.");
        string[] customFrames = catalog.Frames.Keys
            .Where(frameId => !string.Equals(frameId, "m", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(frameId, "f", StringComparison.OrdinalIgnoreCase))
            .OrderBy(frameId => frameId, StringComparer.Ordinal)
            .ToArray();
        foreach ((string poolKey, NamePoolSpec pool) in catalog.Names)
        {
            if (pool.MaleGiven.Length == 0 || pool.FemaleGiven.Length == 0 || pool.Surnames.Length == 0)
                Error($"names:{poolKey}", $"Name pool '{poolKey}' must have male given names, female given names, and surnames.");
            if (pool.GivenByFrame is not null)
            {
                foreach ((string frameKey, string[] names) in pool.GivenByFrame)
                    if (names.Length == 0)
                        Error($"names:{poolKey}", $"Name pool '{poolKey}' has an empty given-name list for frame '{frameKey}'.");
            }
            foreach (string frameId in customFrames)
            {
                if (pool.GivenByFrame is null || !pool.GivenByFrame.ContainsKey(frameId))
                {
                    Warning(
                        $"names:{poolKey}",
                        $"Name pool '{poolKey}' has no GivenByFrame entry for custom frame '{frameId}' and will fall back to MaleGiven.");
                }
            }
        }
    }

    /// <summary>Validates a single <see cref="PlacePeopleSpec"/>, generates its roster, checks every person's fit, and reports visual twins.</summary>
    public static void ValidatePlace(
        WardrobeCatalog catalog,
        PlacePeopleSpec place,
        WardrobeAssetLayout layout,
        Func<string, bool> assetExists,
        List<ValidationIssue> issues,
        List<TwinPair> twins)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(place);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(assetExists);
        ArgumentNullException.ThrowIfNull(issues);
        ArgumentNullException.ThrowIfNull(twins);

        string scope = $"place:{place.Place}";
        void Error(string sub, string msg) => issues.Add(new(ValidationSeverity.Error, sub, msg));

        if (string.IsNullOrWhiteSpace(place.Place))
            Error(scope, "Place id is empty.");
        if (!catalog.Sets.ContainsKey(place.People))
            Error(scope, $"Place people '{place.People}' is not a known wardrobe set.");

        if (place.Guard is not null)
        {
            if (!catalog.Sets.TryGetValue(place.Guard.Set, out DressSetSpec? guardSet))
                Error(scope, $"Place guard set '{place.Guard.Set}' is not a known wardrobe set.");
            else if (!string.IsNullOrWhiteSpace(place.Guard.Livery))
            {
                if (!catalog.Colours.ContainsKey(place.Guard.Livery))
                    Error(scope, $"Place guard livery '{place.Guard.Livery}' is not a known colour.");
                else if (guardSet.Liveries is { Length: > 0 } && !guardSet.Liveries.Contains(place.Guard.Livery, StringComparer.Ordinal))
                    Error(scope, $"Place guard livery '{place.Guard.Livery}' is not issued by guard set '{place.Guard.Set}'.");
            }
        }

        if (place.Outsiders is not null)
        {
            if (place.Outsiders.Share is < 0.0 or > 1.0)
                Error(scope, $"Outsider share {place.Outsiders.Share} must be between 0 and 1.");
            if (place.Outsiders.From is not null)
            {
                foreach ((string origin, double weight) in place.Outsiders.From)
                {
                    if (!catalog.Sets.ContainsKey(origin))
                        Error(scope, $"Outsider people '{origin}' is not a known wardrobe set.");
                    if (weight <= 0.0 || !double.IsFinite(weight))
                        Error(scope, $"Outsider people '{origin}' must have positive weight.");
                }
            }
        }

        if (place.Trades is not null)
        {
            foreach ((string tradeKey, int count) in place.Trades)
            {
                if (!catalog.Trades.ContainsKey(tradeKey))
                    Error(scope, $"Trade count references unknown trade '{tradeKey}'.");
                if (count < 0)
                    Error(scope, $"Trade count for '{tradeKey}' cannot be negative.");
            }
        }

        HashSet<string> seenIds = new(StringComparer.Ordinal);
        bool preCheckFailed = false;
        if (place.Named is not null)
        {
            foreach (PlaceResidentSpec spec in place.Named)
            {
                string rScope = $"{scope}/named:{spec.Id}";
                if (string.IsNullOrWhiteSpace(spec.Id))
                {
                    Error(rScope, "Named resident has empty id.");
                    preCheckFailed = true;
                    continue;
                }
                if (!seenIds.Add(spec.Id))
                {
                    Error(rScope, $"Duplicate resident id '{spec.Id}' in place '{place.Place}'.");
                    preCheckFailed = true;
                }
                if (!catalog.Trades.ContainsKey(spec.Trade))
                {
                    Error(rScope, $"Named resident references unknown trade '{spec.Trade}'.");
                    preCheckFailed = true;
                }
                if (spec.People is not null && !catalog.Sets.ContainsKey(spec.People))
                {
                    Error(rScope, $"Named resident references unknown people '{spec.People}'.");
                    preCheckFailed = true;
                }
                if (spec.Set is not null && !catalog.Sets.ContainsKey(spec.Set))
                {
                    Error(rScope, $"Named resident references unknown set '{spec.Set}'.");
                    preCheckFailed = true;
                }
                if (spec.Livery is not null && !catalog.Colours.ContainsKey(spec.Livery))
                {
                    Error(rScope, $"Named resident references unknown livery '{spec.Livery}'.");
                    preCheckFailed = true;
                }
                if (spec.Frame is not null && !catalog.Frames.ContainsKey(spec.Frame))
                {
                    Error(rScope, $"Named resident references unknown frame '{spec.Frame}'.");
                    preCheckFailed = true;
                }
                if (spec.Age is not null && !TryParseAge(spec.Age))
                {
                    Error(rScope, $"Named resident has invalid age '{spec.Age}' (adults only: young, adult, older).");
                    preCheckFailed = true;
                }
                if (spec.Means is not null && !TryParseMeans(spec.Means))
                {
                    Error(rScope, $"Named resident has invalid means '{spec.Means}'.");
                    preCheckFailed = true;
                }
                if (spec.Face is not null && !catalog.Faces.ContainsKey(spec.Face))
                {
                    Error(rScope, $"Named resident references unknown face '{spec.Face}'.");
                    preCheckFailed = true;
                }
                if (spec.Hair is not null && !catalog.Faces.Values.Any(f => f.Hair.Contains(spec.Hair, StringComparer.Ordinal)))
                {
                    Error(rScope, $"Named resident references unknown hair '{spec.Hair}'.");
                    preCheckFailed = true;
                }
                if (spec.Cut is not null && !catalog.Cuts.ContainsKey(spec.Cut))
                {
                    Error(rScope, $"Named resident references unknown cut '{spec.Cut}'.");
                    preCheckFailed = true;
                }
                if (spec.Hat is not null && !string.Equals(spec.Hat, "none", StringComparison.Ordinal) && !catalog.Hats.ContainsKey(spec.Hat))
                {
                    Error(rScope, $"Named resident references unknown hat '{spec.Hat}'.");
                    preCheckFailed = true;
                }
                if (spec.Colour is not null && !catalog.Colours.ContainsKey(spec.Colour))
                {
                    Error(rScope, $"Named resident references unknown colour '{spec.Colour}'.");
                    preCheckFailed = true;
                }
                if (spec.Ink is not null && !catalog.Inks.ContainsKey(spec.Ink))
                {
                    Error(rScope, $"Named resident references unknown ink '{spec.Ink}'.");
                    preCheckFailed = true;
                }
                if (spec.Eyes is not null && !catalog.Eyes.Contains(spec.Eyes, StringComparer.Ordinal))
                {
                    Error(rScope, $"Named resident references unknown eyes '{spec.Eyes}'.");
                    preCheckFailed = true;
                }
                if (spec.Beard is not null && !string.Equals(spec.Beard, "none", StringComparison.Ordinal) && !catalog.Grooming.ContainsKey(spec.Beard))
                {
                    Error(rScope, $"Named resident references unknown beard '{spec.Beard}'.");
                    preCheckFailed = true;
                }

                // Report all cross-frame pin incompatibilities up front so authors see every issue at once.
                string? pinnedFrame = spec.Frame
                    ?? (spec.Face is not null && catalog.Faces.TryGetValue(spec.Face, out FaceSpec? pf) ? pf.Frame : null)
                    ?? (spec.Cut is not null && catalog.Cuts.TryGetValue(spec.Cut, out CutSpec? pc) ? pc.Frame : null)
                    ?? (spec.Hat is not null && !string.Equals(spec.Hat, "none", StringComparison.Ordinal)
                        && catalog.Hats.TryGetValue(spec.Hat, out HatSpec? ph) ? ph.Frame : null);
                if (pinnedFrame is not null)
                {
                    if (catalog.Trades.TryGetValue(spec.Trade, out TradeRecipe? tradeRecipe)
                        && tradeRecipe.Frames is { Length: > 0 }
                        && !Array.Exists(tradeRecipe.Frames, f => string.Equals(f, pinnedFrame, StringComparison.Ordinal)))
                    {
                        Error(rScope, $"Trade '{spec.Trade}' does not allow frame '{pinnedFrame}'.");
                        preCheckFailed = true;
                    }
                    if (spec.Face is not null
                        && catalog.Faces.TryGetValue(spec.Face, out FaceSpec? faceSpec)
                        && !string.Equals(faceSpec.Frame, pinnedFrame, StringComparison.Ordinal))
                    {
                        Error(rScope, $"Face '{spec.Face}' belongs to frame '{faceSpec.Frame}', not '{pinnedFrame}'.");
                        preCheckFailed = true;
                    }
                    if (spec.Cut is not null
                        && catalog.Cuts.TryGetValue(spec.Cut, out CutSpec? cutSpec)
                        && !string.Equals(cutSpec.Frame, pinnedFrame, StringComparison.Ordinal))
                    {
                        Error(rScope, $"Cut '{spec.Cut}' belongs to frame '{cutSpec.Frame}', not '{pinnedFrame}'.");
                        preCheckFailed = true;
                    }
                    if (spec.Hat is not null
                        && !string.Equals(spec.Hat, "none", StringComparison.Ordinal)
                        && catalog.Hats.TryGetValue(spec.Hat, out HatSpec? hatSpec)
                        && !string.Equals(hatSpec.Frame, pinnedFrame, StringComparison.Ordinal))
                    {
                        Error(rScope, $"Hat '{spec.Hat}' belongs to frame '{hatSpec.Frame}', not '{pinnedFrame}'.");
                        preCheckFailed = true;
                    }
                    if (spec.Build is not null
                        && catalog.Frames.TryGetValue(pinnedFrame, out FrameSpec? frameSpec)
                        && !frameSpec.Builds.Any(b => string.Equals(b.Key, spec.Build, StringComparison.Ordinal)))
                    {
                        Error(rScope, $"Build '{spec.Build}' does not belong to frame '{pinnedFrame}'.");
                        preCheckFailed = true;
                    }
                    if (!PlacePeopleGenerator.FrameAllowsBeard(catalog, pinnedFrame)
                        && spec.Beard is not null
                        && !string.Equals(spec.Beard, "none", StringComparison.Ordinal))
                    {
                        Error(rScope, $"Frame '{pinnedFrame}' cannot wear beard '{spec.Beard}'.");
                        preCheckFailed = true;
                    }
                    if (spec.Hair is not null
                        && !catalog.Faces.Values.Any(f =>
                            string.Equals(f.Frame, pinnedFrame, StringComparison.Ordinal)
                            && f.Hair.Contains(spec.Hair, StringComparer.Ordinal)))
                    {
                        Error(rScope, $"Hair '{spec.Hair}' has no fitted head on frame '{pinnedFrame}'.");
                        preCheckFailed = true;
                    }
                }
                if (spec.Face is not null && spec.Hair is not null
                    && catalog.Faces.TryGetValue(spec.Face, out FaceSpec? pinnedHead)
                    && !pinnedHead.Hair.Contains(spec.Hair, StringComparer.Ordinal))
                {
                    Error(rScope, $"Hair '{spec.Hair}' is not fitted to skull '{spec.Face}'.");
                    preCheckFailed = true;
                }
            }
        }

        if (preCheckFailed || !catalog.Sets.ContainsKey(place.People))
            return;

        // Generate the entire place and verify every resolved outfit fits together cleanly.
        IReadOnlyList<DrawnPerson> drawn;
        try
        {
            drawn = PlacePeopleGenerator.Generate(catalog, place);
        }
        catch (Exception ex)
        {
            Error(scope, $"Generation failed: {ex.Message}");
            return;
        }

        HashSet<string> uniqueIds = new(StringComparer.Ordinal);
        HashSet<string> uniqueNames = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<(string Face, string Hair, string Cut, string Ancestry, string VisualTraits), string> seenLooks = [];

        foreach (DrawnPerson p in drawn)
        {
            string pScope = $"{scope}/person:{p.Id}";
            if (!uniqueIds.Add(p.Id))
                Error(pScope, $"Duplicate resident id '{p.Id}' in place '{place.Place}'.");
            if (!uniqueNames.Add(p.Name))
                Error(pScope, $"Duplicate name '{p.Name}' in place '{place.Place}'.");

            ValidatePersonFit(catalog, p, layout, assetExists, pScope, issues);

            var lookKey = (p.Face, p.Hair, p.Cut, p.Ancestry, VisualTraitSignature(catalog, p));
            if (seenLooks.TryGetValue(lookKey, out string? earlierId))
            {
                twins.Add(new TwinPair(place.Place, earlierId, p.Id, p.Face, p.Hair, p.Cut));
                issues.Add(new(ValidationSeverity.Warning, pScope,
                    $"Visual twin with '{earlierId}' (same face '{p.Face}', hair '{p.Hair}', cut '{p.Cut}')."));
            }
            else
            {
                seenLooks[lookKey] = p.Id;
            }
        }
    }

    /// <summary>Validates that a resolved <see cref="DrawnPerson"/> is internally consistent with <paramref name="catalog"/> and <paramref name="layout"/>.</summary>
    public static void ValidatePersonFit(
        WardrobeCatalog catalog,
        DrawnPerson p,
        WardrobeAssetLayout layout,
        Func<string, bool> assetExists,
        string scope,
        List<ValidationIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(assetExists);
        ArgumentNullException.ThrowIfNull(issues);

        void Error(string msg) => issues.Add(new(ValidationSeverity.Error, scope, msg));

        if (p.HeightCm is < MinAdultHeightCm or > MaxAdultHeightCm)
            Error($"Height {p.HeightCm} cm is outside adult bounds [{MinAdultHeightCm}, {MaxAdultHeightCm}].");

        // Ancestry and custom trait validation.
        ValidatePersonAncestryAndTraits(catalog, p, Error);

        if (!catalog.Frames.TryGetValue(p.Frame, out FrameSpec? frame))
        {
            Error($"Unknown frame '{p.Frame}'.");
            return;
        }

        if (catalog.Trades.TryGetValue(p.Trade, out TradeRecipe? tradeSpec)
            && tradeSpec.Frames is { Length: > 0 }
            && !Array.Exists(tradeSpec.Frames, f => string.Equals(f, p.Frame, StringComparison.Ordinal)))
        {
            Error($"Trade '{p.Trade}' does not allow frame '{p.Frame}'.");
        }

        if (!catalog.Faces.TryGetValue(p.Face, out FaceSpec? face))
            Error($"Unknown face '{p.Face}'.");
        else
        {
            if (!string.Equals(face.Frame, p.Frame, StringComparison.Ordinal))
                Error($"Face '{p.Face}' belongs to frame '{face.Frame}', not '{p.Frame}'.");
            if (!face.Hair.Contains(p.Hair, StringComparer.Ordinal))
                Error($"Hair '{p.Hair}' is not fitted to skull '{p.Face}'.");
            if (layout.HairModel is not null)
                CheckAsset(scope, layout.HairModel(p.Face, p.Hair), assetExists, issues);
        }

        if (!catalog.Cuts.TryGetValue(p.Cut, out CutSpec? cut))
            Error($"Unknown cut '{p.Cut}'.");
        else if (!string.Equals(cut.Frame, p.Frame, StringComparison.Ordinal))
            Error($"Cut '{p.Cut}' belongs to frame '{cut.Frame}', not '{p.Frame}'.");

        if (!string.Equals(p.Hat, "none", StringComparison.Ordinal))
        {
            if (!catalog.Hats.TryGetValue(p.Hat, out HatSpec? hat))
                Error($"Unknown hat '{p.Hat}'.");
            else if (!string.Equals(hat.Frame, p.Frame, StringComparison.Ordinal))
                Error($"Hat '{p.Hat}' belongs to frame '{hat.Frame}', not '{p.Frame}'.");
        }

        if (!catalog.Colours.ContainsKey(p.Colour))
            Error($"Unknown colour '{p.Colour}'.");
        if (!catalog.Sets.TryGetValue(p.Set, out DressSetSpec? dressSet))
        {
            Error($"Unknown wardrobe set '{p.Set}'.");
        }
        else if (dressSet.Liveries is { Length: > 0 })
        {
            if (string.IsNullOrWhiteSpace(p.Livery) || !dressSet.Liveries.Contains(p.Livery, StringComparer.Ordinal))
                Error($"Livery '{p.Livery ?? "(none)"}' is not issued by uniform set '{p.Set}'.");
            if (!dressSet.Liveries.Contains(p.Colour, StringComparer.Ordinal))
                Error($"Uniform colour '{p.Colour}' is not issued by uniform set '{p.Set}'.");
        }
        if (!catalog.Inks.ContainsKey(p.Ink))
            Error($"Unknown ink '{p.Ink}'.");
        if (!catalog.Eyes.Contains(p.Eyes, StringComparer.Ordinal))
            Error($"Unknown eyes '{p.Eyes}'.");
        if (!frame.Builds.Any(b => string.Equals(b.Key, p.Build, StringComparison.Ordinal)))
            Error($"Build '{p.Build}' does not belong to frame '{p.Frame}'.");

        if (!PlacePeopleGenerator.FrameAllowsBeard(catalog, p.Frame) && !string.Equals(p.Beard, "none", StringComparison.Ordinal))
            Error($"Frame '{p.Frame}' cannot wear beard '{p.Beard}'.");
        else if (!string.Equals(p.Beard, "none", StringComparison.Ordinal) && !catalog.Grooming.ContainsKey(p.Beard))
            Error($"Unknown beard '{p.Beard}'.");
    }

    private static void ValidatePersonAncestryAndTraits(WardrobeCatalog catalog, DrawnPerson p, Action<string> error)
    {
        HashSet<string> ancestryOwnedTraitKeys = new(StringComparer.Ordinal);
        if (catalog.Ancestries is { } families)
        {
            foreach (AncestrySpec spec in families.Values)
            {
                if (spec.Traits is not null)
                    foreach (string key in spec.Traits.Keys) ancestryOwnedTraitKeys.Add(key);
                if (spec.FaceTraits is not null)
                    foreach (string key in spec.FaceTraits.Keys) ancestryOwnedTraitKeys.Add(key);
            }

            if (!families.TryGetValue(p.Ancestry, out AncestrySpec? family))
            {
                error($"Unknown ancestry '{p.Ancestry}'.");
            }
            else
            {
                if (family.SuppressBeard && !string.Equals(p.Beard, "none", StringComparison.Ordinal))
                    error($"Ancestry '{p.Ancestry}' cannot wear beard '{p.Beard}'.");

                foreach (string traitKey in ancestryOwnedTraitKeys.OrderBy(k => k, StringComparer.Ordinal))
                {
                    bool hasValue = p.Traits.TryGetValue(traitKey, out string? actual);
                    if (family.Traits is not null && family.Traits.TryGetValue(traitKey, out IReadOnlyDictionary<string, double>? allowed))
                    {
                        if (hasValue)
                        {
                            if (!allowed.ContainsKey(actual!) || string.Equals(actual, family.NoneKey, StringComparison.Ordinal))
                                error($"Trait '{traitKey}' value '{actual}' does not fit ancestry '{p.Ancestry}'.");
                        }
                        else if (!allowed.ContainsKey(family.NoneKey))
                        {
                            error($"Trait '{traitKey}' value '(none)' does not fit ancestry '{p.Ancestry}'.");
                        }
                    }
                    else if (family.FaceTraits is not null && family.FaceTraits.TryGetValue(traitKey, out IReadOnlyDictionary<string, string>? byFace))
                    {
                        bool hasMapping = byFace.TryGetValue(p.Face, out string? expected);
                        bool expectsAbsent = !hasMapping
                            || string.IsNullOrWhiteSpace(expected)
                            || string.Equals(expected, family.NoneKey, StringComparison.Ordinal);
                        if (expectsAbsent)
                        {
                            if (hasValue)
                                error($"Trait '{traitKey}' value '{actual}' does not fit face '{p.Face}' on ancestry '{p.Ancestry}'.");
                        }
                        else if (!hasValue)
                        {
                            error($"Trait '{traitKey}' value '(none)' does not fit face '{p.Face}' on ancestry '{p.Ancestry}'.");
                        }
                        else if (!string.Equals(actual, expected, StringComparison.Ordinal))
                        {
                            error($"Trait '{traitKey}' value '{actual}' does not fit face '{p.Face}' on ancestry '{p.Ancestry}' (expected '{expected}').");
                        }
                    }
                    else if (hasValue && catalog.TraitGroups?.ContainsKey(traitKey) != true)
                    {
                        error($"Trait '{traitKey}' value '{actual}' does not fit ancestry '{p.Ancestry}'.");
                    }
                }
            }
        }

        // Validate standalone trait groups and catch any unregistered trait keys.
        foreach ((string traitKey, string actual) in p.Traits)
        {
            if (catalog.TraitGroups is not null && catalog.TraitGroups.TryGetValue(traitKey, out TraitGroupSpec? group))
            {
                if (!group.Values.Contains(actual))
                    error($"Unknown trait '{traitKey}' value '{actual}'.");
            }
            else if (!ancestryOwnedTraitKeys.Contains(traitKey))
            {
                error($"Unknown trait '{traitKey}'.");
            }
        }
    }

    private static string VisualTraitSignature(WardrobeCatalog catalog, DrawnPerson person)
    {
        if (person.Traits.Count == 0) return string.Empty;
        StringBuilder sb = new();
        foreach (string key in person.Traits.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            if (catalog.TraitGroups is not null
                && catalog.TraitGroups.TryGetValue(key, out TraitGroupSpec? group)
                && !group.IncludeInTwinCheck)
                continue;

            if (sb.Length > 0) sb.Append(';');
            sb.Append(key).Append('=').Append(person.Traits[key]);
        }
        return sb.ToString();
    }

    private static void CheckAsset(string scope, string path, Func<string, bool> assetExists, List<ValidationIssue> issues)
    {
        if (!assetExists(path))
            issues.Add(new(ValidationSeverity.Error, scope, $"Missing content asset '{path}'."));
    }

    private static bool IsHexColor(string hex) =>
        hex.Length == 7 && hex[0] == '#' && uint.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);

    private static bool TryParseAge(string s) => s.Trim().ToLowerInvariant() is "young" or "adult" or "older";
    private static bool TryParseMeans(string s) => s.Trim().ToLowerInvariant() is "humble" or "modest" or "comfortable" or "wealthy";
}
