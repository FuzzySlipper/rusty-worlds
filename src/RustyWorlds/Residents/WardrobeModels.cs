using System.Collections.ObjectModel;

namespace RustyWorlds.Residents;

/// <summary>Adult age bands influencing face, hair, ink, and grooming weights.</summary>
public enum AdultAge
{
    /// <summary>Young adult.</summary>
    Young,

    /// <summary>Prime adult.</summary>
    Adult,

    /// <summary>Older adult.</summary>
    Older,
}

/// <summary>Socio-economic means band influencing garment cut and headwear weights within a trade's valid wardrobe.</summary>
public enum MeansBand
{
    /// <summary>Humble means.</summary>
    Humble,

    /// <summary>Modest means.</summary>
    Modest,

    /// <summary>Comfortable means.</summary>
    Comfortable,

    /// <summary>Wealthy means.</summary>
    Wealthy,
}

/// <summary>A named body-build morph option available on a <see cref="FrameSpec"/>.</summary>
/// <param name="Key">Stable morph target key.</param>
/// <param name="Name">Human-readable build name.</param>
public sealed record FrameBuildSpec(string Key, string Name);

/// <summary>Body frame definition supplying base stature, build options, height range, and grooming compatibility.</summary>
/// <param name="StatureM">Reference stature of the rigged frame mesh in metres.</param>
/// <param name="Builds">Valid build morph options for this frame.</param>
/// <param name="MinHeightCm">Minimum adult height in centimetres for this frame.</param>
/// <param name="MaxHeightCm">Maximum adult height in centimetres for this frame.</param>
/// <param name="AllowsBeard">
/// Optional explicit override indicating whether this frame can wear beards.
/// When <see langword="null"/>, defaults to <see langword="false"/> for frame key <c>"f"</c> and <see langword="true"/> otherwise.
/// </param>
public sealed record FrameSpec(
    float StatureM,
    FrameBuildSpec[] Builds,
    int MinHeightCm,
    int MaxHeightCm,
    bool? AllowsBeard = null);

/// <summary>Head/face definition specifying compatible frame, skin tone hex, fitted hairstyles, and hair ink options.</summary>
/// <param name="Frame">Body frame key this face belongs to.</param>
/// <param name="Skin">Skin hex colour (<c>#RRGGBB</c>).</param>
/// <param name="Hair">Hairstyle keys fitted to this skull.</param>
/// <param name="Inks">Hair ink keys natural to this face.</param>
/// <param name="Older">Whether this face represents an older adult appearance.</param>
public sealed record FaceSpec(
    string Frame,
    string Skin,
    string[] Hair,
    string[] Inks,
    bool Older = false);

/// <summary>Garment cut definition specifying compatible frame, base face, fabric pattern, trim, and fit flags.</summary>
/// <param name="Frame">Body frame key this cut is rigged for.</param>
/// <param name="Label">Human-readable garment label.</param>
/// <param name="BaseFace">Reference face key used when fitting the collar/neck.</param>
/// <param name="Pattern">Optional shared fabric pattern texture key; defaults to the cut key when <see langword="null"/>.</param>
/// <param name="Uniform">Whether this cut is a uniform garment.</param>
/// <param name="Trims">Trim texture key used when <paramref name="Pattern"/> is set.</param>
/// <param name="Panel">Whether the cut includes a front panel region.</param>
/// <param name="BoundLegs">Whether the cut binds the legs / activates jacket hair clearance morphs.</param>
/// <param name="Shoes">Optional footwear style tag consumed by game piece-fitting hooks.</param>
public sealed record CutSpec(
    string Frame,
    string Label,
    string BaseFace,
    string? Pattern = null,
    bool Uniform = false,
    string Trims = "trims",
    bool Panel = false,
    bool BoundLegs = false,
    string? Shoes = null);

/// <summary>Headwear definition specifying compatible frame, fit style, shade amount, and uniform tinting flag.</summary>
/// <param name="Frame">Body frame key this hat fits.</param>
/// <param name="Label">Human-readable hat label.</param>
/// <param name="Fit">Fit mode such as <c>"block"</c> (applies <c>hat-seat</c> hair morph) or <c>"sewn"</c> (uses <c>face-hair</c> hat morph).</param>
/// <param name="Shade">Shade factor cast over the brow.</param>
/// <param name="Uniform">Whether this hat takes the wearer's uniform colour/livery.</param>
public sealed record HatSpec(
    string Frame,
    string Label,
    string Fit,
    float Shade,
    bool Uniform = false);

/// <summary>Wardrobe role slot inside a <see cref="DressSetSpec"/> listing allowed cuts, hats, and optional colours.</summary>
/// <param name="TradeLabel">Display label for the role within the dress set.</param>
/// <param name="Cuts">Cut keys allowed for this role.</param>
/// <param name="Hats">Hat keys (or <c>"none"</c>) allowed for this role.</param>
/// <param name="Colours">Optional colour keys allowed for this role; omitted on livery-only uniform roles.</param>
public sealed record RoleRecipe(
    string TradeLabel,
    string[] Cuts,
    string[] Hats,
    string[]? Colours = null);

/// <summary>Regional, cultural, or uniform dress set grouping role recipes and optional issued liveries.</summary>
/// <param name="Id">Unique set identifier.</param>
/// <param name="Label">Human-readable set name.</param>
/// <param name="District">Perceived cultural or faction side signalled to witnesses by wearing this set.</param>
/// <param name="Roles">Role recipes keyed by slot identifier.</param>
/// <param name="Livery">Optional default livery colour key for uniformed sets.</param>
/// <param name="Liveries">Optional full list of valid livery colour keys issued by this set.</param>
/// <param name="SetKind">Category such as <c>"civilian"</c>, <c>"guard"</c>, or a game-defined service kind.</param>
public sealed record DressSetSpec(
    string Id,
    string Label,
    string District,
    IReadOnlyDictionary<string, RoleRecipe> Roles,
    string? Livery = null,
    string[]? Liveries = null,
    string SetKind = "civilian");

/// <summary>
/// Single-source trade definition: stable trade key, frame-compatible role references
/// into the wardrobe roster, workplace good/building preferences, adult age/means weight tendencies,
/// and optional per-trait-group affinity multipliers.
/// </summary>
/// <param name="Key">Stable trade key.</param>
/// <param name="Label">Human-readable trade title.</param>
/// <param name="Guard">Whether this trade wears guard/uniform sets rather than civilian cultural dress.</param>
/// <param name="RoleSlotsByFrame">Ordered role slot candidates per frame key; first matching slot wins unless <paramref name="CombineRoleSlots"/> is set.</param>
/// <param name="WorkplaceGood">Optional workplace good key matched against town buildings.</param>
/// <param name="PreferredBuildingKinds">Optional ordered list of preferred building kinds when multiple workplaces match.</param>
/// <param name="NeedsWorkplace">Whether <see cref="WorkplaceMatcher"/> expects to bind this trade to a building workplace.</param>
/// <param name="Frames">Optional subset of allowed frame keys; all catalog frames are allowed when <see langword="null"/>.</param>
/// <param name="Frequency">Relative trade frequency weight for procedural place builders.</param>
/// <param name="MeansWeights">Optional custom means-band weights for this trade.</param>
/// <param name="AgeWeights">Optional custom adult-age weights for this trade.</param>
/// <param name="DefaultWorkLine">Optional default work schedule/dialogue line.</param>
/// <param name="DefaultRestLine">Optional default rest schedule/dialogue line.</param>
/// <param name="CombineRoleSlots">When <see langword="true"/>, unions cuts, colours, and hats across all matching role slots rather than stopping at the first match.</param>
/// <param name="TraitAffinities">Optional multipliers applied to non-absent weights of named <see cref="TraitGroupSpec"/> dimensions.</param>
public sealed record TradeRecipe(
    string Key,
    string Label,
    bool Guard,
    IReadOnlyDictionary<string, string[]> RoleSlotsByFrame,
    string? WorkplaceGood = null,
    string[]? PreferredBuildingKinds = null,
    bool NeedsWorkplace = true,
    string[]? Frames = null,
    int Frequency = 1,
    IReadOnlyDictionary<string, int>? MeansWeights = null,
    IReadOnlyDictionary<string, int>? AgeWeights = null,
    string? DefaultWorkLine = null,
    string? DefaultRestLine = null,
    bool CombineRoleSlots = false,
    IReadOnlyDictionary<string, double>? TraitAffinities = null);

/// <summary>
/// Context passed to a <see cref="TraitGroupSpec.WeightAdjuster"/> callback so games can tune trait weights
/// by age, means, ancestry, frame, trade, or place without embedding game rules in Worlds.
/// </summary>
/// <param name="Place">Place population specification being generated.</param>
/// <param name="Spec">Resident specification being drawn.</param>
/// <param name="Trade">Resolved trade recipe.</param>
/// <param name="People">Resolved cultural origin key.</param>
/// <param name="Ancestry">Resolved ancestry key.</param>
/// <param name="Frame">Resolved body frame key.</param>
/// <param name="Age">Resolved adult age band.</param>
/// <param name="Means">Resolved means band.</param>
/// <param name="Face">Resolved face key.</param>
public readonly record struct TraitDrawContext(
    PlacePeopleSpec Place,
    PlaceResidentSpec Spec,
    TradeRecipe Trade,
    string People,
    string Ancestry,
    string Frame,
    AdultAge Age,
    MeansBand Means,
    string Face);

/// <summary>
/// Defines a game-supplied optional trait dimension (such as an acquired mark, accessory, guild badge,
/// or social characteristic) drawn independently of ancestry and wardrobe set.
/// </summary>
/// <param name="Key">Unique trait dimension key stored in <see cref="DrawnPerson.Traits"/>.</param>
/// <param name="Values">Set of valid non-absent values for this trait dimension.</param>
/// <param name="WeightsByOrigin">
/// Weighted value tables keyed by origin (<see cref="DrawnPerson.People"/>) with optional <c>"default"</c> fallback.
/// May be empty for manually pinned traits that are never drawn automatically.
/// </param>
/// <param name="NoneKey">Sentinel value meaning "absent / unmarked" in weights and pin overrides (defaults to <c>"plain"</c>).</param>
/// <param name="IncludeInTwinCheck">Whether differences in this trait distinguish visual twins in <see cref="WardrobeValidator"/>.</param>
/// <param name="WeightAdjuster">Optional callback <c>(context, candidateKey, effectiveWeight) =&gt; adjustedWeight</c> for game-specific weight tuning.</param>
public sealed record TraitGroupSpec(
    string Key,
    IReadOnlySet<string> Values,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> WeightsByOrigin,
    string NoneKey = "plain",
    bool IncludeInTwinCheck = true,
    Func<TraitDrawContext, string, double, double>? WeightAdjuster = null);

/// <summary>
/// Defines an ancestry (or lineage/species) with optional ancestry-specific weighted traits,
/// face-derived traits, and grooming rules such as beard suppression.
/// </summary>
/// <param name="Traits">
/// Optional ancestry-scoped weighted trait dimensions: maps trait key to weighted candidate values.
/// Include <paramref name="NoneKey"/> in a trait's weight table if the trait may be absent for this ancestry.
/// </param>
/// <param name="FaceTraits">
/// Optional traits derived deterministically from the resident's resolved <see cref="DrawnPerson.Face"/>:
/// maps trait key to a <c>faceKey -&gt; value</c> lookup table.
/// </param>
/// <param name="SuppressBeard">When <see langword="true"/>, residents of this ancestry default to <c>"none"</c> for beards and fail validation if given a beard.</param>
/// <param name="NoneKey">Sentinel value meaning "absent / unmarked" in ancestry trait weights and pins (defaults to <c>"plain"</c>).</param>
public sealed record AncestrySpec(
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>>? Traits = null,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? FaceTraits = null,
    bool SuppressBeard = false,
    string NoneKey = "plain");

/// <summary>Cultural naming pool supplying given names and surnames.</summary>
/// <param name="MaleGiven">Default male given names (used when no <paramref name="GivenByFrame"/> entry matches and frame is not <c>"f"</c>).</param>
/// <param name="FemaleGiven">Default female given names (used when no <paramref name="GivenByFrame"/> entry matches and frame is <c>"f"</c>).</param>
/// <param name="Surnames">Surnames paired with given names.</param>
/// <param name="GivenByFrame">Optional per-frame given name overrides for games with custom frame keys.</param>
public sealed record NamePoolSpec(
    string[] MaleGiven,
    string[] FemaleGiven,
    string[] Surnames,
    IReadOnlyDictionary<string, string[]>? GivenByFrame = null);

/// <summary>
/// Complete game-agnostic wardrobe, trade, ancestry, trait, and naming catalog consumed by
/// <see cref="PlacePeopleGenerator"/>, <see cref="PieceAssemblyPlanner"/>, and <see cref="WardrobeValidator"/>.
/// </summary>
/// <param name="Frames">Body frame definitions keyed by frame ID.</param>
/// <param name="Faces">Face definitions keyed by face ID.</param>
/// <param name="Cuts">Garment cut definitions keyed by cut ID.</param>
/// <param name="Hats">Hat definitions keyed by hat ID.</param>
/// <param name="Inks">Hair ink hex colours keyed by ink ID.</param>
/// <param name="Colours">Garment colour palettes (at least 3 hex entries each) keyed by colour ID.</param>
/// <param name="Eyes">Eye paint keys.</param>
/// <param name="BodyWeights">Relative weights per build key.</param>
/// <param name="Grooming">Relative weights per beard/grooming key (including <c>"none"</c>).</param>
/// <param name="Sets">Dress sets keyed by set ID.</param>
/// <param name="Trades">Trade definitions keyed by trade ID.</param>
/// <param name="Names">Name pools keyed by people/origin ID (must contain <c>"default"</c>).</param>
/// <param name="CutMeans">Optional socio-economic means tier per cut key.</param>
/// <param name="HatMeans">Optional socio-economic means tier per hat key.</param>
/// <param name="OlderInks">Optional hair inks favoured by older adults.</param>
/// <param name="OlderHairs">Optional hairstyles favoured by older adults.</param>
/// <param name="GroomingAgeMultipliers">Optional per-age multipliers applied to grooming weights.</param>
/// <param name="DefaultAncestry">Fallback ancestry key when no ancestry is pinned or drawn from <paramref name="AncestryWeights"/>.</param>
/// <param name="AncestryWeights">Optional origin-keyed ancestry distribution tables (with optional <c>"default"</c> fallback).</param>
/// <param name="Ancestries">Optional ancestry definitions keyed by ancestry ID.</param>
/// <param name="TraitGroups">Optional standalone game-supplied trait dimensions keyed by <see cref="TraitGroupSpec.Key"/>.</param>
public sealed record WardrobeCatalog(
    IReadOnlyDictionary<string, FrameSpec> Frames,
    IReadOnlyDictionary<string, FaceSpec> Faces,
    IReadOnlyDictionary<string, CutSpec> Cuts,
    IReadOnlyDictionary<string, HatSpec> Hats,
    IReadOnlyDictionary<string, string> Inks,
    IReadOnlyDictionary<string, string[]> Colours,
    IReadOnlyList<string> Eyes,
    IReadOnlyDictionary<string, int> BodyWeights,
    IReadOnlyDictionary<string, int> Grooming,
    IReadOnlyDictionary<string, DressSetSpec> Sets,
    IReadOnlyDictionary<string, TradeRecipe> Trades,
    IReadOnlyDictionary<string, NamePoolSpec> Names,
    IReadOnlyDictionary<string, MeansBand>? CutMeans = null,
    IReadOnlyDictionary<string, MeansBand>? HatMeans = null,
    IReadOnlySet<string>? OlderInks = null,
    IReadOnlySet<string>? OlderHairs = null,
    IReadOnlyDictionary<AdultAge, IReadOnlyDictionary<string, double>>? GroomingAgeMultipliers = null,
    string DefaultAncestry = "default",
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>>? AncestryWeights = null,
    IReadOnlyDictionary<string, AncestrySpec>? Ancestries = null,
    IReadOnlyDictionary<string, TraitGroupSpec>? TraitGroups = null);

/// <summary>Guard wardrobe set and issued livery for a place. Shift (day/night) lives on the person, never here.</summary>
/// <param name="Set">Guard dress set key.</param>
/// <param name="Livery">Optional livery colour override issued by this place.</param>
/// <param name="Allegiance">Optional allegiance override for guards of this place.</param>
public sealed record PlaceGuardSpec(
    string Set,
    string? Livery = null,
    string? Allegiance = null);

/// <summary>Share and weighted origins of residents whose cultural people differs from the place's primary people.</summary>
/// <param name="Share">Monotone probability in <c>[0, 1]</c> that a non-guard resident is drawn as an outsider.</param>
/// <param name="From">Weighted origin people keys for outsiders.</param>
public sealed record PlaceOutsidersSpec(
    double Share = 0.0,
    IReadOnlyDictionary<string, double>? From = null);

/// <summary>
/// Partial hand-authored person specification inside a place file's <see cref="PlacePeopleSpec.Named"/> list.
/// Any omitted field is drawn deterministically from <c>(place.Seed, Id)</c> and the wardrobe recipes.
/// People is cultural origin; ancestry and <see cref="Traits"/> belong to the individual, independent of their set.
/// Pin a trait to its group's <c>NoneKey</c> (typically <c>"plain"</c>) to leave the person unmarked.
/// </summary>
public sealed record PlaceResidentSpec(
    string Id,
    string Trade,
    string? Name = null,
    string? Shift = null,
    string? People = null,
    string? Allegiance = null,
    string? Set = null,
    string? Livery = null,
    string? Frame = null,
    string? Age = null,
    string? Means = null,
    string? Face = null,
    string? Hair = null,
    string? Ink = null,
    string? Eyes = null,
    string? Build = null,
    int? HeightCm = null,
    string? Cut = null,
    string? Colour = null,
    string? Hat = null,
    string? Beard = null,
    string? HomeKind = null,
    string? WorkLine = null,
    string? RestLine = null,
    string? Ancestry = null,
    IReadOnlyDictionary<string, string>? Traits = null)
{
    private readonly IReadOnlyDictionary<string, string> _traits = TraitMap.Normalize(Traits);

    /// <summary>Optional pinned game-supplied traits keyed by trait dimension (never <see langword="null"/>; empty when unpinned).</summary>
    public IReadOnlyDictionary<string, string> Traits
    {
        get => _traits;
        init => _traits = TraitMap.Normalize(value);
    }

    /// <summary>Returns the pinned value for <paramref name="key"/>, or <see langword="null"/> if unpinned.</summary>
    public string? Trait(string key) => _traits.TryGetValue(key, out string? value) ? value : null;

    /// <summary>Returns a copy with trait <paramref name="key"/> pinned to <paramref name="value"/> (or removed when <see langword="null"/>).</summary>
    public PlaceResidentSpec WithTrait(string key, string? value) => this with { Traits = TraitMap.With(_traits, key, value) };

    /// <summary>Returns a copy with any pin for trait <paramref name="key"/> removed.</summary>
    public PlaceResidentSpec WithoutTrait(string key) => this with { Traits = TraitMap.With(_traits, key, null) };

    /// <inheritdoc />
    public bool Equals(PlaceResidentSpec? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null) return false;
        return string.Equals(Id, other.Id, StringComparison.Ordinal)
            && string.Equals(Trade, other.Trade, StringComparison.Ordinal)
            && string.Equals(Name, other.Name, StringComparison.Ordinal)
            && string.Equals(Shift, other.Shift, StringComparison.Ordinal)
            && string.Equals(People, other.People, StringComparison.Ordinal)
            && string.Equals(Allegiance, other.Allegiance, StringComparison.Ordinal)
            && string.Equals(Set, other.Set, StringComparison.Ordinal)
            && string.Equals(Livery, other.Livery, StringComparison.Ordinal)
            && string.Equals(Frame, other.Frame, StringComparison.Ordinal)
            && string.Equals(Age, other.Age, StringComparison.Ordinal)
            && string.Equals(Means, other.Means, StringComparison.Ordinal)
            && string.Equals(Face, other.Face, StringComparison.Ordinal)
            && string.Equals(Hair, other.Hair, StringComparison.Ordinal)
            && string.Equals(Ink, other.Ink, StringComparison.Ordinal)
            && string.Equals(Eyes, other.Eyes, StringComparison.Ordinal)
            && string.Equals(Build, other.Build, StringComparison.Ordinal)
            && HeightCm == other.HeightCm
            && string.Equals(Cut, other.Cut, StringComparison.Ordinal)
            && string.Equals(Colour, other.Colour, StringComparison.Ordinal)
            && string.Equals(Hat, other.Hat, StringComparison.Ordinal)
            && string.Equals(Beard, other.Beard, StringComparison.Ordinal)
            && string.Equals(HomeKind, other.HomeKind, StringComparison.Ordinal)
            && string.Equals(WorkLine, other.WorkLine, StringComparison.Ordinal)
            && string.Equals(RestLine, other.RestLine, StringComparison.Ordinal)
            && string.Equals(Ancestry, other.Ancestry, StringComparison.Ordinal)
            && TraitMap.Equal(_traits, other._traits);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add(Id, StringComparer.Ordinal);
        hash.Add(Trade, StringComparer.Ordinal);
        hash.Add(Name, StringComparer.Ordinal);
        hash.Add(Shift, StringComparer.Ordinal);
        hash.Add(People, StringComparer.Ordinal);
        hash.Add(Allegiance, StringComparer.Ordinal);
        hash.Add(Set, StringComparer.Ordinal);
        hash.Add(Livery, StringComparer.Ordinal);
        hash.Add(Frame, StringComparer.Ordinal);
        hash.Add(Age, StringComparer.Ordinal);
        hash.Add(Means, StringComparer.Ordinal);
        hash.Add(Face, StringComparer.Ordinal);
        hash.Add(Hair, StringComparer.Ordinal);
        hash.Add(Ink, StringComparer.Ordinal);
        hash.Add(Eyes, StringComparer.Ordinal);
        hash.Add(Build, StringComparer.Ordinal);
        hash.Add(HeightCm);
        hash.Add(Cut, StringComparer.Ordinal);
        hash.Add(Colour, StringComparer.Ordinal);
        hash.Add(Hat, StringComparer.Ordinal);
        hash.Add(Beard, StringComparer.Ordinal);
        hash.Add(HomeKind, StringComparer.Ordinal);
        hash.Add(WorkLine, StringComparer.Ordinal);
        hash.Add(RestLine, StringComparer.Ordinal);
        hash.Add(Ancestry, StringComparer.Ordinal);
        hash.Add(TraitMap.HashCode(_traits));
        return hash.ToHashCode();
    }
}

/// <summary>
/// Declarative place population specification.
/// <paramref name="Named"/> residents keep their explicit IDs and partial hand overrides; <paramref name="Trades"/> counts
/// generate additional procedural residents with stable opaque birth IDs derived from <see cref="PlacePeopleGenerator.CountedResidentId"/>.
/// </summary>
/// <param name="Place">Unique place identifier.</param>
/// <param name="Seed">Deterministic generation seed for this place.</param>
/// <param name="People">Primary cultural people / dress set key of this place.</param>
/// <param name="Allegiance">Optional default allegiance for residents of this place (defaults to <paramref name="People"/>).</param>
/// <param name="Guard">Optional guard wardrobe set and issued livery for guard trades.</param>
/// <param name="Outsiders">Optional outsider share and origin weights.</param>
/// <param name="Trades">Optional procedural resident counts keyed by trade ID.</param>
/// <param name="Named">Optional hand-authored named or partially pinned residents.</param>
public sealed record PlacePeopleSpec(
    string Place,
    ulong Seed,
    string People,
    string? Allegiance = null,
    PlaceGuardSpec? Guard = null,
    PlaceOutsidersSpec? Outsiders = null,
    IReadOnlyDictionary<string, int>? Trades = null,
    PlaceResidentSpec[]? Named = null);

/// <summary>
/// Fully resolved, save-ready person produced from a <see cref="PlacePeopleSpec"/> and <see cref="WardrobeCatalog"/>.
/// Kept in saves so recipe edits never re-dress an existing resident mid-game unless explicitly redrawn.
/// </summary>
public sealed record DrawnPerson(
    string Id,
    string Name,
    string Trade,
    string? Shift,
    string People,
    string Allegiance,
    string Set,
    string? Livery,
    string Frame,
    AdultAge Age,
    MeansBand Means,
    string Face,
    string Hair,
    string Ink,
    string Eyes,
    string Build,
    int HeightCm,
    float StatureM,
    string Cut,
    string Colour,
    string Hat,
    string Beard,
    string? HomeKind,
    string? WorkLine,
    string? RestLine,
    bool IsGuard,
    bool IsOutsider,
    string Ancestry = "default",
    IReadOnlyDictionary<string, string>? Traits = null)
{
    /// <summary>Shared empty trait dictionary used when a person has no custom traits.</summary>
    public static IReadOnlyDictionary<string, string> EmptyTraits => TraitMap.Empty;

    private readonly IReadOnlyDictionary<string, string> _traits = TraitMap.Normalize(Traits);

    /// <summary>Resolved game-supplied traits for this person (never <see langword="null"/>; empty when unmarked).</summary>
    public IReadOnlyDictionary<string, string> Traits
    {
        get => _traits;
        init => _traits = TraitMap.Normalize(value);
    }

    /// <summary>Uniform scale factor mapping <see cref="StatureM"/> to <see cref="HeightCm"/>.</summary>
    public float Scale => StatureM > 0f ? HeightCm / (100f * StatureM) : 1f;

    /// <summary>Returns the resolved trait value for <paramref name="key"/>, or <see langword="null"/> if absent.</summary>
    public string? Trait(string key) => _traits.TryGetValue(key, out string? value) ? value : null;

    /// <summary>Returns <see langword="true"/> if this person carries a non-absent value for <paramref name="key"/>.</summary>
    public bool HasTrait(string key) => _traits.ContainsKey(key);

    /// <summary>Returns a copy with trait <paramref name="key"/> set to <paramref name="value"/> (or removed when <see langword="null"/>).</summary>
    public DrawnPerson WithTrait(string key, string? value) => this with { Traits = TraitMap.With(_traits, key, value) };

    /// <summary>Returns a copy with trait <paramref name="key"/> removed.</summary>
    public DrawnPerson WithoutTrait(string key) => this with { Traits = TraitMap.With(_traits, key, null) };

    /// <inheritdoc />
    public bool Equals(DrawnPerson? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null) return false;
        return string.Equals(Id, other.Id, StringComparison.Ordinal)
            && string.Equals(Name, other.Name, StringComparison.Ordinal)
            && string.Equals(Trade, other.Trade, StringComparison.Ordinal)
            && string.Equals(Shift, other.Shift, StringComparison.Ordinal)
            && string.Equals(People, other.People, StringComparison.Ordinal)
            && string.Equals(Allegiance, other.Allegiance, StringComparison.Ordinal)
            && string.Equals(Set, other.Set, StringComparison.Ordinal)
            && string.Equals(Livery, other.Livery, StringComparison.Ordinal)
            && string.Equals(Frame, other.Frame, StringComparison.Ordinal)
            && Age == other.Age
            && Means == other.Means
            && string.Equals(Face, other.Face, StringComparison.Ordinal)
            && string.Equals(Hair, other.Hair, StringComparison.Ordinal)
            && string.Equals(Ink, other.Ink, StringComparison.Ordinal)
            && string.Equals(Eyes, other.Eyes, StringComparison.Ordinal)
            && string.Equals(Build, other.Build, StringComparison.Ordinal)
            && HeightCm == other.HeightCm
            && StatureM.Equals(other.StatureM)
            && string.Equals(Cut, other.Cut, StringComparison.Ordinal)
            && string.Equals(Colour, other.Colour, StringComparison.Ordinal)
            && string.Equals(Hat, other.Hat, StringComparison.Ordinal)
            && string.Equals(Beard, other.Beard, StringComparison.Ordinal)
            && string.Equals(HomeKind, other.HomeKind, StringComparison.Ordinal)
            && string.Equals(WorkLine, other.WorkLine, StringComparison.Ordinal)
            && string.Equals(RestLine, other.RestLine, StringComparison.Ordinal)
            && IsGuard == other.IsGuard
            && IsOutsider == other.IsOutsider
            && string.Equals(Ancestry, other.Ancestry, StringComparison.Ordinal)
            && TraitMap.Equal(_traits, other._traits);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add(Id, StringComparer.Ordinal);
        hash.Add(Name, StringComparer.Ordinal);
        hash.Add(Trade, StringComparer.Ordinal);
        hash.Add(Shift, StringComparer.Ordinal);
        hash.Add(People, StringComparer.Ordinal);
        hash.Add(Allegiance, StringComparer.Ordinal);
        hash.Add(Set, StringComparer.Ordinal);
        hash.Add(Livery, StringComparer.Ordinal);
        hash.Add(Frame, StringComparer.Ordinal);
        hash.Add(Age);
        hash.Add(Means);
        hash.Add(Face, StringComparer.Ordinal);
        hash.Add(Hair, StringComparer.Ordinal);
        hash.Add(Ink, StringComparer.Ordinal);
        hash.Add(Eyes, StringComparer.Ordinal);
        hash.Add(Build, StringComparer.Ordinal);
        hash.Add(HeightCm);
        hash.Add(StatureM);
        hash.Add(Cut, StringComparer.Ordinal);
        hash.Add(Colour, StringComparer.Ordinal);
        hash.Add(Hat, StringComparer.Ordinal);
        hash.Add(Beard, StringComparer.Ordinal);
        hash.Add(HomeKind, StringComparer.Ordinal);
        hash.Add(WorkLine, StringComparer.Ordinal);
        hash.Add(RestLine, StringComparer.Ordinal);
        hash.Add(IsGuard);
        hash.Add(IsOutsider);
        hash.Add(Ancestry, StringComparer.Ordinal);
        hash.Add(TraitMap.HashCode(_traits));
        return hash.ToHashCode();
    }
}

internal static class TraitMap
{
    internal static readonly IReadOnlyDictionary<string, string> Empty =
        new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(StringComparer.Ordinal));

    internal static IReadOnlyDictionary<string, string> Normalize(IReadOnlyDictionary<string, string>? source)
    {
        if (source is null || source.Count == 0)
            return Empty;
        if (ReferenceEquals(source, Empty))
            return Empty;

        Dictionary<string, string> copy = new(source.Count, StringComparer.Ordinal);
        foreach ((string key, string value) in source)
            copy[key] = value;
        return new ReadOnlyDictionary<string, string>(copy);
    }

    internal static IReadOnlyDictionary<string, string> With(
        IReadOnlyDictionary<string, string> current,
        string key,
        string? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        Dictionary<string, string> copy = new(current.Count + 1, StringComparer.Ordinal);
        foreach ((string k, string v) in current)
            copy[k] = v;

        if (value is null)
            copy.Remove(key);
        else
            copy[key] = value;

        return copy.Count == 0 ? Empty : new ReadOnlyDictionary<string, string>(copy);
    }

    internal static bool Equal(IReadOnlyDictionary<string, string> left, IReadOnlyDictionary<string, string> right)
    {
        if (ReferenceEquals(left, right)) return true;
        if (left.Count != right.Count) return false;
        foreach ((string key, string value) in left)
        {
            if (!right.TryGetValue(key, out string? otherValue)
                || !string.Equals(value, otherValue, StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    internal static int HashCode(IReadOnlyDictionary<string, string> map)
    {
        if (map.Count == 0) return 0;
        int acc = map.Count;
        foreach ((string key, string value) in map)
        {
            acc ^= System.HashCode.Combine(
                StringComparer.Ordinal.GetHashCode(key),
                StringComparer.Ordinal.GetHashCode(value));
        }
        return acc;
    }
}
