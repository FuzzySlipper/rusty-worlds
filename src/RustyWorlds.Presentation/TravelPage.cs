using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Rusty.Engine;
using RustyWorlds.Roads;

namespace RustyWorlds.Presentation;

/// <summary>One time-scale choice on the shared overland travel bar (for example Pause, 1×, 2×, 4×).</summary>
public sealed record TravelTimeOption(string Id, string Label, double Scale, string? Hint = null);

/// <summary>One marching-pace choice supplied by the game (for example Careful, Normal, Forced March).</summary>
public sealed record TravelPaceOption(string Id, string Label, double SpeedFactor, string? Summary = null, string? CostHint = null);

/// <summary>One action button on a spotted traveller row or live encounter banner.</summary>
public sealed record TravelActionOption(
    string Id,
    string Label,
    bool Enabled = true,
    string? Hint = null,
    string? Tone = null,
    string? Reason = null,
    string? Icon = null);

/// <summary>One compact vital or supply gauge displayed on the overland travel bar.</summary>
public sealed record TravelGaugeFacts(
    string Id,
    string Label,
    double Value,
    double Max,
    string? Text = null,
    string Tone = "default",
    bool Low = false,
    string? Tooltip = null);

/// <summary>One viewport-normalized point (0..1 across width/height) for drawing a route polyline over the 3D scene.</summary>
public readonly record struct TravelScreenPoint(float X, float Y);

/// <summary>One settlement, landmark, or live travelling party marker shown on the overland view.</summary>
public sealed record TravelMapMarker(
    string Id,
    string Name,
    string Kind,
    float X,
    float Z,
    float? ScreenX = null,
    float? ScreenY = null,
    double? DistanceMetres = null,
    string? Disposition = null,
    string? Subtitle = null,
    bool Selected = false,
    bool Highlighted = false,
    bool Clickable = true,
    string? Icon = null,
    bool IsParty = false,
    bool Stale = false);

/// <summary>One nearby travelling party known to the player through sightings or rumours.</summary>
public sealed record TravelSpottedParty(
    string Id,
    string Name,
    string Kind,
    string Disposition,
    string Bearing,
    double DistanceMetres,
    string Status,
    IReadOnlyList<TravelActionOption> Actions,
    string? Detail = null,
    string? Icon = null,
    bool Stale = false);

/// <summary>An active road-meeting or encounter decision banner shown over the overland travel map.</summary>
public sealed record TravelEncounterFacts(
    string Id,
    string Title,
    string Kind,
    string Disposition,
    string Summary,
    IReadOnlyList<TravelActionOption> Actions,
    string? Speaker = null,
    string? DistanceLabel = null,
    bool Forced = false,
    string? Icon = null,
    string? BannerNote = null);

/// <summary>Projected facts for either an active marching route or a hover/selection route preview.</summary>
public sealed record TravelRouteFacts(
    string Destination,
    double DistanceMetres,
    double EstimatedHours,
    double TerrainFactor = 1.0,
    double WeatherFactor = 1.0,
    IReadOnlyList<TravelCost>? Costs = null,
    string? ConditionNote = null,
    string? Refusal = null,
    IReadOnlyList<TravelScreenPoint>? ScreenPoints = null,
    double ProgressShare = 0,
    bool IsPreview = false)
{
    /// <summary>Builds HUD route facts directly from a <see cref="RoadNetwork"/> or <see cref="FieldNetwork"/> <see cref="RoutePreview"/>.</summary>
    public static TravelRouteFacts FromPreview(
        string destination,
        RoutePreview preview,
        double secondsPerHour = 3600,
        double terrainFactor = 1.0,
        double weatherFactor = 1.0,
        string? conditionNote = null,
        IReadOnlyList<TravelScreenPoint>? screenPoints = null,
        bool isPreview = true)
    {
        ArgumentNullException.ThrowIfNull(preview);
        if (!(secondsPerHour > 0) || !double.IsFinite(secondsPerHour))
            throw new ArgumentOutOfRangeException(nameof(secondsPerHour), $"secondsPerHour must be positive and finite, not {secondsPerHour}.");
        string? note = conditionNote;
        if (string.IsNullOrWhiteSpace(note) && preview.Legs.Count > 0)
        {
            List<string> notes = [];
            for (int i = 0; i < preview.Legs.Count; i++)
            {
                IReadOnlyList<RouteSlicePreview> slices = preview.Legs[i].Slices;
                for (int s = 0; s < slices.Count; s++)
                {
                    if (slices[s].Note is { Length: > 0 } sliceNote && !notes.Contains(sliceNote, StringComparer.Ordinal))
                        notes.Add(sliceNote);
                }
            }
            if (notes.Count > 0) note = string.Join(" · ", notes);
        }
        return new TravelRouteFacts(
            destination,
            preview.Distance,
            preview.Duration / secondsPerHour,
            terrainFactor,
            weatherFactor,
            preview.Costs,
            note,
            Refusal: null,
            ScreenPoints: screenPoints,
            ProgressShare: 0,
            IsPreview: isPreview);
    }
}

/// <summary>Camera readout for the overland overhead view.</summary>
public readonly record struct TravelCameraFacts(
    float YawRadians = 0,
    float PitchDegrees = 48,
    float ZoomShare = 0.5f,
    bool CanOrbit = true,
    bool CanZoom = true);

/// <summary>Complete skinnable snapshot published by <see cref="TravelPage.Write"/> to <c>ui/worlds-travel.ts</c>.</summary>
public sealed record TravelScreenState
{
    public bool Active { get; init; } = true;
    public string Title { get; init; } = "Overland Travel";
    public string Region { get; init; } = "";
    public string TimeLabel { get; init; } = "";
    public string DayLabel { get; init; } = "";
    public string WeatherLabel { get; init; } = "";
    public string Phase { get; init; } = "idle";
    public bool IsPaused { get; init; }
    public double TimeScale { get; init; } = 1;
    public IReadOnlyList<TravelTimeOption> TimeOptions { get; init; } = TravelPage.DefaultTimeOptions;
    public string PaceId { get; init; } = "normal";
    public IReadOnlyList<TravelPaceOption> PaceOptions { get; init; } = TravelPage.DefaultPaceOptions;
    public string PartyName { get; init; } = "Party";
    public string PartyStatus { get; init; } = "";
    public string? PartyIcon { get; init; }
    public double SpeedMetresPerSecond { get; init; }
    public double HeadingDegrees { get; init; }
    public float PositionX { get; init; }
    public float PositionZ { get; init; }
    public float? PartyScreenX { get; init; }
    public float? PartyScreenY { get; init; }
    public TravelRouteFacts? ActiveRoute { get; init; }
    public TravelRouteFacts? HoverRoute { get; init; }
    public IReadOnlyList<TravelGaugeFacts> Gauges { get; init; } = [];
    public IReadOnlyList<TravelMapMarker> Markers { get; init; } = [];
    public IReadOnlyList<TravelSpottedParty> Spotted { get; init; } = [];
    public TravelEncounterFacts? Encounter { get; init; }
    public string? SelectedMarkerId { get; init; }
    public bool CanCamp { get; init; } = true;
    public string CampLabel { get; init; } = "Camp / Rest";
    public bool CanStepIntoWorld { get; init; } = true;
    public string StepIntoWorldLabel { get; init; } = "Step Into World";
    public bool CanHaltOrResume { get; init; }
    public string? Refusal { get; init; }
    public string StatusMessage { get; init; } = "";
    public string KeysHelp { get; init; } = "";
    public bool ShowLandmarks { get; init; } = true;
    public TravelCameraFacts Camera { get; init; } = new();
}

/// <summary>One request sent from <c>ui/worlds-travel.ts</c> back to the game.</summary>
public sealed record TravelRequest(
    string Act,
    string? Id = null,
    string? Action = null,
    double Value = 0,
    double X = 0,
    double Y = 0,
    double Dx = 0,
    double Dy = 0,
    int Steps = 0,
    int Number = 0);

/// <summary>
/// Shared projection and intent bridge for <c>ui/worlds-travel.ts</c>: Mount &amp; Blade-style overland travel HUD
/// over <see cref="RustyWorlds.Roads"/> (<see cref="RoadNetwork"/>, <see cref="RoadTravel"/>, <see cref="RoadSightings"/>,
/// <see cref="RoadMeetings"/>, and <see cref="FieldNetwork"/>).
/// <para>The game supplies its own time scales, paces, costs, landmarks, spotted parties, encounter choices, and optional
/// icon URLs. Worlds owns no game names, tuning, or art.</para>
/// <para>Declare the request in the game project: <c>&lt;RustyEngineProductInputIntent Include="worlds.travel"
/// Value="payload:worlds.travel.v1" /&gt;</c>.</para>
/// </summary>
public sealed class TravelPage
{
    /// <summary>The intent contract as declared by the game project.</summary>
    public static UiIntent Intent { get; } = new("worlds.travel", "worlds.travel.v1");

    /// <summary>Default time-bar choices: Pause (0×), 1×, 2×, 4×.</summary>
    public static IReadOnlyList<TravelTimeOption> DefaultTimeOptions { get; } =
    [
        new("pause", "Pause", 0, "Freeze overland time"),
        new("1x", "1×", 1, "Normal travel clock"),
        new("2x", "2×", 2, "Brisk travel clock"),
        new("4x", "4×", 4, "Rapid travel clock"),
    ];

    /// <summary>Default pace choices (games supply their own multipliers and fatigue rules).</summary>
    public static IReadOnlyList<TravelPaceOption> DefaultPaceOptions { get; } =
    [
        new("careful", "Careful", 0.75, "Wider watch · Lower fatigue"),
        new("normal", "Normal", 1.0, "Balanced road march"),
        new("forced", "Forced March", 1.45, "Faster · Heavy fatigue"),
    ];

    private uint[] timeBuf = [];
    private uint[] paceBuf = [];
    private uint[] gaugeBuf = [];
    private uint[] markerBuf = [];
    private uint[] spottedBuf = [];
    private uint[] actionBuf = [];
    private uint[] costBuf = [];
    private uint[] pointBuf = [];

    /// <summary>Maps a <see cref="TravelPhase"/> (and optional open encounter) onto a stable HUD phase token.</summary>
    public static string PhaseName(TravelPhase phase, bool hasEncounter = false) =>
        hasEncounter ? "encounter" : phase switch
        {
            TravelPhase.Moving => "moving",
            TravelPhase.Paused => "paused",
            TravelPhase.Waiting => "waiting",
            TravelPhase.Blocked => "blocked",
            TravelPhase.Arrived => "arrived",
            _ => "idle",
        };

    /// <summary>Formats a flat distance in metres cleanly for compact HUD readouts.</summary>
    public static string FormatDistance(double metres)
    {
        if (!double.IsFinite(metres) || metres <= 0) return "0 m";
        if (metres < 1000) return string.Create(CultureInfo.InvariantCulture, $"{Math.Round(metres):0} m");
        return string.Create(CultureInfo.InvariantCulture, $"{metres / 1000.0:0.0} km");
    }

    /// <summary>Formats an estimated duration in world hours cleanly (for example <c>"42m"</c> or <c>"1h 15m"</c>).</summary>
    public static string FormatDurationHours(double hours)
    {
        if (!double.IsFinite(hours) || hours <= 0) return "0m";
        int totalMinutes = Math.Max(1, (int)Math.Round(hours * 60.0));
        int h = totalMinutes / 60;
        int m = totalMinutes % 60;
        if (h == 0) return string.Create(CultureInfo.InvariantCulture, $"{m}m");
        if (m == 0) return string.Create(CultureInfo.InvariantCulture, $"{h}h");
        return string.Create(CultureInfo.InvariantCulture, $"{h}h {m}m");
    }

    /// <summary>Eight-wind compass bearing label in Rusty Worlds' coordinate frame (-Z north, +X east).</summary>
    public static string BearingLabel(float dx, float dz)
    {
        if (MathF.Abs(dx) < 1e-4f && MathF.Abs(dz) < 1e-4f) return "—";
        double angle = Math.Atan2(dx, -dz); // 0 = north (-Z), +pi/2 = east (+X)
        int sector = (int)Math.Round(angle / (Math.PI / 4.0)) & 7;
        return sector switch
        {
            0 => "N",
            1 => "NE",
            2 => "E",
            3 => "SE",
            4 => "S",
            5 => "SW",
            6 => "W",
            _ => "NW",
        };
    }

    /// <summary>Writes the overland travel HUD state into <paramref name="values"/>, returning null when inactive.</summary>
    public uint Write(UiValueBuilder values, TravelScreenState? state)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (state is null || !state.Active) return values.Null();

        IReadOnlyList<TravelTimeOption> timeOptions = state.TimeOptions;
        Ensure(ref timeBuf, timeOptions.Count);
        for (int i = 0; i < timeOptions.Count; i++)
        {
            TravelTimeOption opt = timeOptions[i];
            timeBuf[i] = values.Object(
                ("id", values.String(opt.Id)),
                ("label", values.String(opt.Label)),
                ("scale", values.Number(opt.Scale)),
                ("hint", opt.Hint is null ? values.Null() : values.String(opt.Hint)));
        }

        IReadOnlyList<TravelPaceOption> paceOptions = state.PaceOptions;
        Ensure(ref paceBuf, paceOptions.Count);
        for (int i = 0; i < paceOptions.Count; i++)
        {
            TravelPaceOption opt = paceOptions[i];
            paceBuf[i] = values.Object(
                ("id", values.String(opt.Id)),
                ("label", values.String(opt.Label)),
                ("speedFactor", values.Number(opt.SpeedFactor)),
                ("summary", opt.Summary is null ? values.Null() : values.String(opt.Summary)),
                ("costHint", opt.CostHint is null ? values.Null() : values.String(opt.CostHint)));
        }

        IReadOnlyList<TravelGaugeFacts> gauges = state.Gauges;
        Ensure(ref gaugeBuf, gauges.Count);
        for (int i = 0; i < gauges.Count; i++)
        {
            TravelGaugeFacts g = gauges[i];
            gaugeBuf[i] = values.Object(
                ("id", values.String(g.Id)),
                ("label", values.String(g.Label)),
                ("value", values.Number(g.Value)),
                ("max", values.Number(g.Max)),
                ("text", g.Text is null ? values.Null() : values.String(g.Text)),
                ("tone", values.String(g.Tone)),
                ("low", values.Boolean(g.Low)),
                ("tooltip", g.Tooltip is null ? values.Null() : values.String(g.Tooltip)));
        }

        IReadOnlyList<TravelMapMarker> markers = state.Markers;
        Ensure(ref markerBuf, markers.Count);
        for (int i = 0; i < markers.Count; i++)
        {
            TravelMapMarker m = markers[i];
            markerBuf[i] = values.Object(
                ("id", values.String(m.Id)),
                ("name", values.String(m.Name)),
                ("kind", values.String(m.Kind)),
                ("x", values.Number(m.X)),
                ("z", values.Number(m.Z)),
                ("screenX", m.ScreenX is float sx && float.IsFinite(sx) ? values.Number(sx) : values.Null()),
                ("screenY", m.ScreenY is float sy && float.IsFinite(sy) ? values.Number(sy) : values.Null()),
                ("distanceMetres", m.DistanceMetres is double dm && double.IsFinite(dm) ? values.Number(dm) : values.Null()),
                ("disposition", m.Disposition is null ? values.Null() : values.String(m.Disposition)),
                ("subtitle", m.Subtitle is null ? values.Null() : values.String(m.Subtitle)),
                ("selected", values.Boolean(m.Selected)),
                ("highlighted", values.Boolean(m.Highlighted)),
                ("clickable", values.Boolean(m.Clickable)),
                ("icon", m.Icon is null ? values.Null() : values.String(m.Icon)),
                ("isParty", values.Boolean(m.IsParty)),
                ("stale", values.Boolean(m.Stale)));
        }

        IReadOnlyList<TravelSpottedParty> spotted = state.Spotted;
        Ensure(ref spottedBuf, spotted.Count);
        for (int i = 0; i < spotted.Count; i++)
        {
            TravelSpottedParty p = spotted[i];
            spottedBuf[i] = values.Object(
                ("id", values.String(p.Id)),
                ("name", values.String(p.Name)),
                ("kind", values.String(p.Kind)),
                ("disposition", values.String(p.Disposition)),
                ("bearing", values.String(p.Bearing)),
                ("distanceMetres", values.Number(p.DistanceMetres)),
                ("status", values.String(p.Status)),
                ("detail", p.Detail is null ? values.Null() : values.String(p.Detail)),
                ("icon", p.Icon is null ? values.Null() : values.String(p.Icon)),
                ("stale", values.Boolean(p.Stale)),
                ("actions", WriteActions(values, p.Actions)));
        }

        return values.Object(
            ("title", values.String(state.Title)),
            ("region", values.String(state.Region)),
            ("timeLabel", values.String(state.TimeLabel)),
            ("dayLabel", values.String(state.DayLabel)),
            ("weatherLabel", values.String(state.WeatherLabel)),
            ("phase", values.String(state.Phase)),
            ("isPaused", values.Boolean(state.IsPaused)),
            ("timeScale", values.Number(state.TimeScale)),
            ("timeOptions", values.Array(timeBuf.AsSpan(0, timeOptions.Count))),
            ("paceId", values.String(state.PaceId)),
            ("paceOptions", values.Array(paceBuf.AsSpan(0, paceOptions.Count))),
            ("partyName", values.String(state.PartyName)),
            ("partyStatus", values.String(state.PartyStatus)),
            ("partyIcon", state.PartyIcon is null ? values.Null() : values.String(state.PartyIcon)),
            ("speedMetresPerSecond", values.Number(state.SpeedMetresPerSecond)),
            ("headingDegrees", values.Number(state.HeadingDegrees)),
            ("positionX", values.Number(state.PositionX)),
            ("positionZ", values.Number(state.PositionZ)),
            ("partyScreenX", state.PartyScreenX is float psx && float.IsFinite(psx) ? values.Number(psx) : values.Null()),
            ("partyScreenY", state.PartyScreenY is float psy && float.IsFinite(psy) ? values.Number(psy) : values.Null()),
            ("activeRoute", WriteRoute(values, state.ActiveRoute)),
            ("hoverRoute", WriteRoute(values, state.HoverRoute)),
            ("gauges", values.Array(gaugeBuf.AsSpan(0, gauges.Count))),
            ("markers", values.Array(markerBuf.AsSpan(0, markers.Count))),
            ("spotted", values.Array(spottedBuf.AsSpan(0, spotted.Count))),
            ("encounter", WriteEncounter(values, state.Encounter)),
            ("selectedMarkerId", state.SelectedMarkerId is null ? values.Null() : values.String(state.SelectedMarkerId)),
            ("canCamp", values.Boolean(state.CanCamp)),
            ("campLabel", values.String(state.CampLabel)),
            ("canStepIntoWorld", values.Boolean(state.CanStepIntoWorld)),
            ("stepIntoWorldLabel", values.String(state.StepIntoWorldLabel)),
            ("canHaltOrResume", values.Boolean(state.CanHaltOrResume)),
            ("refusal", state.Refusal is null ? values.Null() : values.String(state.Refusal)),
            ("statusMessage", values.String(state.StatusMessage)),
            ("keysHelp", values.String(state.KeysHelp)),
            ("showLandmarks", values.Boolean(state.ShowLandmarks)),
            ("camera", values.Object(
                ("yawRadians", values.Number(state.Camera.YawRadians)),
                ("pitchDegrees", values.Number(state.Camera.PitchDegrees)),
                ("zoomShare", values.Number(state.Camera.ZoomShare)),
                ("canOrbit", values.Boolean(state.Camera.CanOrbit)),
                ("canZoom", values.Boolean(state.Camera.CanZoom)))));
    }

    /// <summary>Reads a typed request sent by <c>ui/worlds-travel.ts</c>, returning false for unrelated inputs.</summary>
    public bool Do(in ProductInputEvent input, out TravelRequest? request)
    {
        if (!Intent.TryRead(input, TravelJson.Default.TravelRequest, out TravelRequest? parsed)
            || parsed is null
            || string.IsNullOrWhiteSpace(parsed.Act))
        {
            request = null;
            return false;
        }
        request = parsed;
        return true;
    }

    private uint WriteRoute(UiValueBuilder values, TravelRouteFacts? route)
    {
        if (route is null) return values.Null();
        int costCount = route.Costs?.Count ?? 0;
        Ensure(ref costBuf, costCount);
        for (int i = 0; i < costCount; i++)
        {
            TravelCost cost = route.Costs![i];
            costBuf[i] = values.Object(
                ("kind", values.String(cost.Kind)),
                ("amount", values.Number(cost.Amount)));
        }

        int pointCount = route.ScreenPoints?.Count ?? 0;
        Ensure(ref pointBuf, pointCount);
        for (int i = 0; i < pointCount; i++)
        {
            TravelScreenPoint pt = route.ScreenPoints![i];
            pointBuf[i] = values.Object(
                ("x", values.Number(pt.X)),
                ("y", values.Number(pt.Y)));
        }

        return values.Object(
            ("destination", values.String(route.Destination)),
            ("distanceMetres", values.Number(route.DistanceMetres)),
            ("estimatedHours", values.Number(route.EstimatedHours)),
            ("terrainFactor", values.Number(route.TerrainFactor)),
            ("weatherFactor", values.Number(route.WeatherFactor)),
            ("costs", values.Array(costBuf.AsSpan(0, costCount))),
            ("conditionNote", route.ConditionNote is null ? values.Null() : values.String(route.ConditionNote)),
            ("refusal", route.Refusal is null ? values.Null() : values.String(route.Refusal)),
            ("screenPoints", values.Array(pointBuf.AsSpan(0, pointCount))),
            ("progressShare", values.Number(Math.Clamp(route.ProgressShare, 0, 1))),
            ("isPreview", values.Boolean(route.IsPreview)));
    }

    private uint WriteEncounter(UiValueBuilder values, TravelEncounterFacts? encounter)
    {
        if (encounter is null) return values.Null();
        return values.Object(
            ("id", values.String(encounter.Id)),
            ("title", values.String(encounter.Title)),
            ("kind", values.String(encounter.Kind)),
            ("disposition", values.String(encounter.Disposition)),
            ("summary", values.String(encounter.Summary)),
            ("speaker", encounter.Speaker is null ? values.Null() : values.String(encounter.Speaker)),
            ("distanceLabel", encounter.DistanceLabel is null ? values.Null() : values.String(encounter.DistanceLabel)),
            ("forced", values.Boolean(encounter.Forced)),
            ("icon", encounter.Icon is null ? values.Null() : values.String(encounter.Icon)),
            ("bannerNote", encounter.BannerNote is null ? values.Null() : values.String(encounter.BannerNote)),
            ("actions", WriteActions(values, encounter.Actions)));
    }

    private uint WriteActions(UiValueBuilder values, IReadOnlyList<TravelActionOption> actions)
    {
        Ensure(ref actionBuf, actions.Count);
        for (int i = 0; i < actions.Count; i++)
        {
            TravelActionOption a = actions[i];
            actionBuf[i] = values.Object(
                ("id", values.String(a.Id)),
                ("label", values.String(a.Label)),
                ("enabled", values.Boolean(a.Enabled)),
                ("hint", a.Hint is null ? values.Null() : values.String(a.Hint)),
                ("tone", a.Tone is null ? values.Null() : values.String(a.Tone)),
                ("reason", a.Reason is null ? values.Null() : values.String(a.Reason)),
                ("icon", a.Icon is null ? values.Null() : values.String(a.Icon)));
        }
        return values.Array(actionBuf.AsSpan(0, actions.Count));
    }

    private static void Ensure(ref uint[] buffer, int needed)
    {
        if (buffer.Length < needed) buffer = new uint[Math.Max(needed, buffer.Length * 2)];
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(TravelRequest))]
internal sealed partial class TravelJson : JsonSerializerContext;
