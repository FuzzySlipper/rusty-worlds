using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;
using RustyWorlds.Places;
using RustyWorlds.Presentation;
using RustyWorlds.Roads;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Island;

/// <summary>Persistent save snapshot of Crossroads' Mount &amp; Blade island overland travel mode.</summary>
internal sealed record IslandTravelSave(
    bool IsOpen,
    TravelState? Trip,
    IReadOnlyList<FieldRoadState>? FieldRoads,
    string PaceId,
    double TimeScale,
    int Rations,
    double Stamina,
    double Health,
    Vector3 CameraFocus,
    float CameraYaw,
    float CameraDistance,
    IReadOnlyList<IslandPartySave>? Parties,
    IReadOnlyList<RangePairState>? Ranges,
    MeetingOffer? Meeting,
    string? SelectedMarkerId,
    double? LastHour);

/// <summary>
/// Full Mount &amp; Blade-style overland travel controller for Crossroads' 7 km procedural <see cref="IslandScene"/>:
/// - Real <see cref="RoadNetwork"/> + <see cref="FieldNetwork"/> over the procedural island
/// - Real <see cref="RoadTravel"/>, <see cref="RoadRanges"/>, <see cref="RoadSightings"/>, and <see cref="RoadMeetings"/>
/// - Angled overhead 3D camera (pan, orbit, zoom) with exact terrain raycasting and world-to-screen marker projection
/// - Three living parties (Merchant Caravan, Island Watch Patrol, Roaming Bandits) sharing the same clock
/// - Seamless drop-in to first-person 3D anywhere on the island, including live bandit combat, and full save/load persistence.
/// </summary>
internal sealed class IslandTravel : ITravelRules, IRangeRules, ISightingRules, IMeetingRules, IKnowingRules, IDisposable
{
    internal const string IconPlayer = "product-content/ui-art/travel/party-player.png";
    internal const string IconCamp = "product-content/ui-art/travel/landmark-camp.png";

    private const float MinCameraDistance = 95f;
    private const float MaxCameraDistance = 1650f;
    private const float DefaultCameraDistance = 350f;
    private const float DefaultFovDegrees = 52f;
    private const double BaseSpeedMetresPerHour = 1900.0;
    private const double OverlandHoursPerRealSecond = 1.0 / 60.0; // 1× = 1 game min per real second
    private const double CampHours = 4.0;
    private const double BaseSightingRange = 420.0;
    private const double ContactRange = 28.0;
    private const int MaxRations = 12;
    private const ulong PlayerDrawBase = 50_000;
    private const ulong RouteDrawBase = 51_000;

    private static readonly Color Gold = Color.FromSrgb(.96f, .81f, .44f);
    private static readonly Color SkyBlue = Color.FromSrgb(.22f, .52f, .82f);
    private static readonly Color DarkIron = Color.FromSrgb(.18f, .16f, .15f);
    private static readonly Color Cream = Color.FromSrgb(.94f, .88f, .74f);

    private readonly IEngineContext engine;
    private readonly IslandLand land;
    private readonly string place;
    private readonly Clock clock;
    private readonly EntityStore travelStore = new();
    private readonly Ledger<object, object> travelLedger;
    private readonly Roster travelRoster;
    private readonly ActorId player;
    private readonly Action<Vector3, float> bringTo;
    private readonly Action<string> log;
    private readonly Func<bool> hasRain;
    private readonly Action<double> syncSky;
    private readonly Action<int> addSuppliesToPack;

    private readonly IslandTravelGraph graph;
    private readonly FieldNetwork fields;
    private readonly Atlas atlas = new();
    private readonly Edges edges;
    private readonly Crossings crossings;
    private readonly Knowledge knowledge;
    private readonly RoadTravel travel;
    private readonly RoadRanges ranges;
    private readonly RoadSightings sightings;
    private readonly RoadMeetings meetings;
    private readonly IslandParties parties;
    private readonly RoadSubject playerSubject;

    private bool isOpen;
    private bool isCamping;
    private string paceId = "normal";
    private double timeScale = 1.0;
    private int rations = 6;
    private double stamina = 100.0;
    private double health = 100.0;
    private string? selectedMarkerId;
    private string? hoveredMarkerId;
    private RoutePreview? hoverPreview;
    private string? hoverLabel;
    private string? hoverRefusal;
    private TravelEncounterFacts? activeEncounter;
    private string statusMessage = "Click the island or select a landmark to plot a route.";
    private string? lastRefusal;
    private float cameraYaw = -0.72f;
    private float cameraDistance = DefaultCameraDistance;
    private Vector3 cameraFocus;
    private float aspectRatio = 16f / 9f;
    private float worldFovDegrees = DefaultFovDegrees;
    private bool cameraFollowsParty = true;
    private float waveTime;
    private readonly Dictionary<string, bool> partySpotted = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> lastKnownRumour = new(StringComparer.Ordinal);
    private readonly List<TravelScreenPoint> activeScreenPts = [];
    private readonly List<TravelScreenPoint> hoverScreenPts = [];
    private readonly List<TravelMapMarker> markersBuf = [];
    private readonly List<TravelSpottedParty> spottedBuf = [];

    private Vector3 footSpot;
    private float footYaw;
    private bool disposed;

    internal IslandTravel(
        IEngineContext engine,
        IslandLand land,
        string place,
        IEnumerable<Crossroads.Towns.LaidTown> standing,
        Clock clock,
        Action<Vector3, float> bringTo,
        Action<string> log,
        Func<bool> hasRain,
        Action<double> syncSky,
        Action<int> addSuppliesToPack)
    {
        this.engine = engine;
        this.land = land;
        this.place = place;
        this.clock = clock;
        travelStore.Register(EngineComponentTypes.Transform);
        travelLedger = new Ledger<object, object>(new TravelActorMaker());
        travelRoster = new Roster(travelStore, travelLedger, new TravelRosterRules(), clock.Now);
        player = travelLedger.Know(ActorOrigin.Named("player"));
        travelRoster.Send(player, Whereabouts.At(new Spot(place, land.Start, land.StartYaw)));
        travelRoster.Step(travelRoster.Now);
        this.bringTo = bringTo;
        this.log = log;
        this.hasRain = hasRain;
        this.syncSky = syncSky;
        this.addSuppliesToPack = addSuppliesToPack;

        graph = new IslandTravelGraph(land, place, standing);
        fields = new FieldNetwork(engine.Spatial, graph.OpenGround, graph.Network);
        atlas.Outermost(place);
        edges = new Edges(atlas, travelRoster);
        crossings = new Crossings(player, atlas, travelRoster, edges, new ImmediateCrossingRules());
        knowledge = new Knowledge(this);
        travel = new RoadTravel(player, travelRoster, clock, crossings, this);
        ranges = new RoadRanges(clock, this);
        sightings = new RoadSightings(clock, knowledge, this, travel);
        meetings = new RoadMeetings(travel, clock, this);
        parties = new IslandParties(land, graph, clock.Now);

        playerSubject = RoadSubject.Of("player", travel, player);
        for (int i = 0; i < parties.Subjects.Count; i++)
        {
            RoadSubject s = parties.Subjects[i];
            string sightWatchId = $"sight:{s.Id}";
            ranges.Watch(new RangeWatch(sightWatchId, playerSubject, s, BaseSightingRange, kind: "sighting", exitRange: BaseSightingRange + 45));
            ranges.Watch(new RangeWatch($"meet:{s.Id}", playerSubject, s, ContactRange, kind: "contact", exitRange: ContactRange + 16));
            sightings.Watch(new SightingWatch($"see:{s.Id}", sightWatchId, playerSubject, s, checkEvery: 0.02, matter: s.Id, observerHolder: "player"));
        }

        footSpot = land.Start;
        footYaw = land.StartYaw;
        cameraFocus = land.Start;
        selectedMarkerId = graph.FindLandmark(IslandTravelGraph.VillageId)?.Id
            ?? graph.FindLandmark(IslandTravelGraph.ShelterId)?.Id
            ?? graph.Landmarks[0].Id;
    }

    internal bool IsOpen => isOpen;
    internal IslandTravelGraph Graph => graph;
    internal IslandParties Parties => parties;
    internal RoadTravel Travel => travel;
    internal double Stamina => stamina;
    internal double Health => health;
    internal int Rations => rations;
    internal string PaceId => paceId;
    internal double TimeScale => timeScale;
    internal float CameraDistance => cameraDistance;
    internal float CameraYaw => cameraYaw;
    internal Vector3 CameraFocus => cameraFocus;
    internal TravelEncounterFacts? ActiveEncounter => activeEncounter;
    internal string StatusMessage => statusMessage;

    // Clock hook forwarding
    internal double? NextAt => travel.NextAt;
    internal void SettleAt(double moment) => travel.SettleAt(moment);
    internal double? RangesNextAt => ranges.NextAt;
    internal void RangesSettleAt(double moment) => ranges.SettleAt(moment);
    internal double? SightingsNextAt => sightings.NextAt;
    internal void SightingsSettleAt(double moment) => sightings.SettleAt(moment);

    internal double PaceSpeedFactor => paceId switch
    {
        "careful" => 0.75,
        "forced" => 1.45,
        _ => 1.0,
    };

    internal double SightingFactor => paceId switch
    {
        "careful" => 1.25,
        "forced" => 0.80,
        _ => 1.0,
    };

    internal Vector3 CurrentWorldPosition
    {
        get
        {
            if (travel.IsActive)
            {
                Spot sp = travel.Where();
                return new Vector3(sp.Feet.X, (float)land.Walks(sp.Feet.X, sp.Feet.Z).Height, sp.Feet.Z);
            }
            return footSpot;
        }
    }

    internal float CurrentHeadingYaw
    {
        get
        {
            if (travel.IsActive)
                return Facing.Yaw(Vector3.Transform(-Vector3.UnitZ, travel.Where().Turn));
            return footYaw;
        }
    }

    internal CameraPose? OverheadCamera
    {
        get
        {
            if (!isOpen) return null;
            float pitchDeg = Math.Clamp(42f + (cameraDistance - MinCameraDistance) / (MaxCameraDistance - MinCameraDistance) * 20f, 42f, 62f);
            float pitch = pitchDeg * MathF.PI / 180f;
            float horiz = cameraDistance * MathF.Cos(pitch);
            float height = cameraDistance * MathF.Sin(pitch);
            Vector3 groundAtFocus = cameraFocus with { Y = (float)land.Walks(cameraFocus.X, cameraFocus.Z).Height };
            Vector3 pos = groundAtFocus + new Vector3(MathF.Sin(cameraYaw) * horiz, height, MathF.Cos(cameraYaw) * horiz);
            // Keep camera comfortably above mountain peaks beneath it.
            float minCamY = (float)land.Walks(pos.X, pos.Z).Height + 28f;
            if (pos.Y < minCamY) pos.Y = minCamY;
            Vector3 forward = Vector3.Normalize(groundAtFocus - pos);
            double pitchDegOut = Math.Asin(Math.Clamp(forward.Y, -1f, 1f)) * (180.0 / Math.PI);
            double yawDegOut = Math.Atan2(forward.X, -forward.Z) * (180.0 / Math.PI);
            return new CameraPose(pos, pitchDegOut, yawDegOut);
        }
    }

    internal void SetViewportInfo(float fovDegrees, float aspect = 16f / 9f)
    {
        if (float.IsFinite(fovDegrees) && fovDegrees is >= 25f and <= 120f) worldFovDegrees = fovDegrees;
        if (float.IsFinite(aspect) && aspect is >= 0.4f and <= 4.0f) aspectRatio = aspect;
    }

    internal void SyncFootSpot(Vector3 feet, float yaw)
    {
        footSpot = feet;
        footYaw = yaw;
    }

    internal void Open()
    {
        if (isOpen) return;
        isOpen = true;
        activeEncounter = null;
        lastRefusal = null;
        cameraFollowsParty = true;
        Vector3 start = CurrentWorldPosition;
        cameraFocus = start;
        travelRoster.Send(player, Whereabouts.At(new Spot(place, start, footYaw)));
        travelRoster.Step(travelRoster.Now);
        RefreshSpottedStates();
        PreviewLandmark(selectedMarkerId);
        statusMessage = "Overland travel active. Click the island or pick a landmark to march.";
        log("You pull back over the island to plan your route.");
    }

    internal void Close(bool stepIntoWorld = true)
    {
        if (!isOpen) return;
        Vector3 dropPos = CurrentWorldPosition;
        float dropYaw = CurrentHeadingYaw;
        bool wasForced = activeEncounter?.Forced == true;
        if (wasForced && stepIntoWorld)
        {
            // Dropping straight into a forced ambush spawns the raiders right around the player!
            parties.SpawnBanditAmbush(dropPos, dropYaw, clock.Now);
        }
        activeEncounter = null;
        if (meetings.Offer is not null && !wasForced) meetings.Pass();
        Vector3 safe = new(dropPos.X, (float)land.Walks(dropPos.X, dropPos.Z).Height, dropPos.Z);
        if (travel.IsActive)
        {
            travel.StepDown(new Spot(place, safe, dropYaw));
            crossings.Step();
        }
        isOpen = false;
        hoverPreview = null;
        hoverLabel = null;
        hoverRefusal = null;
        if (stepIntoWorld)
        {
            footSpot = safe;
            footYaw = dropYaw;
            bringTo(safe, dropYaw);
            log($"You step into the world at {DescribeRegion(safe)}.");
        }
    }

    internal bool Toggle()
    {
        if (isOpen) Close(stepIntoWorld: true);
        else Open();
        return isOpen;
    }

    internal void Step(float realSeconds)
    {
        waveTime += realSeconds;
        foreach (IslandParty p in parties.All) p.ReviveIfDue(clock.Now);
        if (!isOpen) return;

        // Keep travel playback active when moving/waiting and time isn't paused.
        double dtHours = realSeconds * OverlandHoursPerRealSecond * timeScale;
        if (activeEncounter is null && timeScale > 0 && dtHours > 0)
        {
            if (travel.IsActive && travel.Phase is TravelPhase.Moving or TravelPhase.Waiting)
            {
                travel.Advance(dtHours);
                // Pace-driven stamina drain while marching, slow recovery while waiting.
                if (travel.Phase == TravelPhase.Moving)
                {
                    double drain = (paceId == "forced" ? 8.5 : paceId == "careful" ? 1.4 : 3.2) * dtHours * 10.0;
                    stamina = Math.Max(0, stamina - drain);
                    if (stamina <= 0 && paceId == "forced")
                    {
                        paceId = "normal";
                        travel.RefreshCondition();
                        statusMessage = "Your party is exhausted — slowing from Forced March to Normal pace.";
                    }
                }
                else
                {
                    stamina = Math.Min(100, stamina + 10.0 * dtHours);
                }
            }
            else
            {
                // Keep living parties moving cleanly even while stopped? Pause time when halted (classic Mount & Blade!).
                // Only advance clock when moving/waiting or camping!
            }
        }

        // Advance day-night sky smoothly with the clock!
        syncSky(clock.Now % 24.0);
        RefreshSpottedStates();
        if (cameraFollowsParty && travel.Phase == TravelPhase.Moving)
            cameraFocus = Vector3.Lerp(cameraFocus, CurrentWorldPosition, Math.Clamp(realSeconds * 4.5f, 0f, 1f));
    }

    internal float StepOnFoot(float seconds, Vector3 playerFeet, float playerYaw)
    {
        waveTime += seconds;
        SyncFootSpot(playerFeet, playerYaw);
        float dmg = parties.StepOnFoot(seconds, clock.Now, playerFeet, playerYaw, msg =>
        {
            statusMessage = msg;
            log(msg);
        });
        if (dmg > 0) health = Math.Max(0, health - dmg);
        if (health <= 0)
        {
            health = 25;
            statusMessage = "You stagger back bruised after taking heavy blows!";
            log(statusMessage);
        }
        return dmg;
    }

    internal bool TryPlayerStrike(Vector3 eyes, Vector3 look, out string? msg) =>
        parties.TryPlayerStrike(eyes, look, reach: 2.9f, damage: 22f, out msg);

    internal bool TryPlayerShoot(Vector3 eyes, Vector3 look, out string? msg) =>
        parties.TryPlayerShoot(eyes, look, range: 65f, damage: 28f, out msg);

    internal bool Handle(TravelRequest req)
    {
        if (!isOpen && req.Act != "open") return false;
        lastRefusal = null;

        switch (req.Act)
        {
            case "speed":
                timeScale = Math.Clamp(req.Value, 0, 8);
                statusMessage = timeScale == 0 ? "Time paused." : $"Overland speed set to {timeScale:0.#}×.";
                return true;

            case "pace":
                if (req.Id is "careful" or "normal" or "forced")
                {
                    paceId = req.Id;
                    if (travel.IsActive) travel.RefreshCondition();
                    PreviewLandmark(hoveredMarkerId ?? selectedMarkerId);
                    statusMessage = $"Pace set to {(paceId == "forced" ? "Forced March" : paceId == "careful" ? "Careful" : "Normal")}.";
                }
                return true;

            case "halt":
                if (travel.IsActive && travel.Phase == TravelPhase.Moving)
                {
                    travel.Halt("Halted on the road.");
                    statusMessage = "Party halted.";
                }
                return true;

            case "resume":
                if (travel.IsActive && travel.Phase is TravelPhase.Paused or TravelPhase.Blocked)
                {
                    travel.Resume();
                    if (timeScale <= 0) timeScale = 1.0;
                    cameraFollowsParty = true;
                    statusMessage = "Resuming march.";
                }
                return true;

            case "camp":
                Camp();
                return true;

            case "step-in":
            case "close":
                if (activeEncounter?.Forced == true && req.Act == "close") return true;
                Close(stepIntoWorld: true);
                return true;

            case "select-marker":
                selectedMarkerId = req.Id;
                PreviewLandmark(req.Id);
                return true;

            case "hover-marker":
                hoveredMarkerId = req.Id;
                PreviewLandmark(req.Id);
                return true;

            case "travel-marker":
                if (req.Id is string mid)
                {
                    selectedMarkerId = mid;
                    TravelToId(mid);
                }
                return true;

            case "map-hover":
                if (ScreenToGround((float)req.X, (float)req.Y, out Vector3 hoverHit))
                    PreviewPoint(hoverHit, DescribeRegion(hoverHit));
                return true;

            case "map-click":
                if (ScreenToGround((float)req.X, (float)req.Y, out Vector3 clickHit))
                    TravelToPoint(clickHit, DescribeRegion(clickHit));
                return true;

            case "camera-drag":
                cameraFollowsParty = false;
                Vector3 fwdFlat = Vector3.Normalize(new(-MathF.Sin(cameraYaw), 0, -MathF.Cos(cameraYaw)));
                Vector3 rightFlat = new(-fwdFlat.Z, 0, fwdFlat.X);
                float panScale = cameraDistance * 1.15f;
                Vector3 nextFocus = cameraFocus - rightFlat * ((float)req.Dx * panScale) + fwdFlat * ((float)req.Dy * panScale);
                float bound = (float)land.Grid.Radius - 120f;
                cameraFocus = new(Math.Clamp(nextFocus.X, -bound, bound), nextFocus.Y, Math.Clamp(nextFocus.Z, -bound, bound));
                return true;

            case "camera-orbit":
                cameraYaw += (float)req.Dx * MathF.PI * 1.6f;
                return true;

            case "camera-zoom":
                float factor = req.Steps > 0 ? 0.80f : 1.25f;
                cameraDistance = Math.Clamp(cameraDistance * factor, MinCameraDistance, MaxCameraDistance);
                return true;

            case "party-action":
                HandlePartyAction(req.Id ?? "", req.Action ?? "");
                return true;

            case "encounter-action":
                HandleEncounterAction(req.Id ?? "", req.Action ?? "");
                return true;

            default:
                return false;
        }
    }

    internal bool Camp()
    {
        if (activeEncounter?.Forced == true)
        {
            lastRefusal = "Cannot camp while under attack!";
            return false;
        }
        if (travel.IsActive && travel.Phase == TravelPhase.Moving) travel.Halt();
        if (rations > 0)
        {
            rations--;
            stamina = 100.0;
            health = 100.0;
            statusMessage = $"You pitch camp for {CampHours:0} hours, share a meal, and recover fully ({rations} rations left).";
        }
        else
        {
            stamina = Math.Min(100.0, stamina + 45.0);
            health = Math.Min(100.0, health + 15.0);
            statusMessage = $"You rest {CampHours:0} hours without rations — partial recovery only.";
        }
        bool wasCamping = isCamping;
        isCamping = true;
        try
        {
            clock.Begin("camping", CampHours);
            clock.Pass();
        }
        finally
        {
            isCamping = wasCamping;
        }
        syncSky(clock.Now % 24.0);
        log(statusMessage);
        RefreshSpottedStates();
        return true;
    }

    internal RoutePreview? PlanRouteTo(Vector3 target, out string? refusal)
    {
        refusal = null;
        double startHour = clock.Now;
        IslandFieldPolicy policy = graph.PolicyFor(PaceSpeedFactor, hasRain() ? 4f : 0f, BaseSpeedMetresPerHour);
        Vector3 start = CurrentWorldPosition;
        if (IslandTravelGraph.Flat(start, target) < 8f)
        {
            refusal = "You are already at that spot.";
            return null;
        }
        (double h, double l) = land.Walks(target.X, target.Z);
        if (l - h > IslandLand.Wades - 0.15)
        {
            refusal = "Deep water — choose a dry point or shore.";
            return null;
        }

        // First try fast direct RoadNetwork route if both ends are near roads.
        OnRoad? fromRoad = travel.CurrentPoint ?? graph.Network.Nearest(new Spot(place, start, 0));
        OnRoad? toRoad = graph.Network.Nearest(new Spot(place, target, 0));
        if (fromRoad is OnRoad fr && toRoad is OnRoad tr
            && IslandTravelGraph.Flat(fr.At().Feet, start) <= 60f
            && IslandTravelGraph.Flat(tr.At().Feet, target) <= 60f)
        {
            RouteChoices roadChoices = graph.Network.Routes(fr, tr, startHour, policy, maxRoutes: 1);
            if (roadChoices.HasRoute) return roadChoices.Best;
        }

        // Otherwise query FieldNetwork (Rusty Engine coarse weighted search over the 7 km island).
        TravelPoint fromPt = travel.CurrentPoint is OnRoad cur && IslandTravelGraph.Flat(cur.At().Feet, start) <= 25f
            ? TravelPoint.Road(cur)
            : TravelPoint.Field(new Spot(place, start, 0));
        TravelPoint toPt = toRoad is OnRoad tr2 && IslandTravelGraph.Flat(tr2.At().Feet, target) <= 35f
            ? TravelPoint.Road(tr2)
            : TravelPoint.Field(new Spot(place, target with { Y = (float)h }, 0));

        RouteChoices choices = fields.Routes(fromPt, toPt, startHour, policy, maxRoutes: 1);
        if (choices.HasRoute) return choices.Best;

        // Safe fallback dry-land straight polyline if coarse grid edge was clipped near shore/steep ridge.
        Vector3[] directPts = [start with { Y = (float)land.Walks(start.X, start.Z).Height }, target with { Y = (float)h }];
        Road direct = new("field:direct", place, directPts);
        if (graph.Network.TryPrice([new RouteLeg(direct, 0, direct.Length, RoadDirection.Forward)], startHour, policy, out RoutePreview? directPreview, out _))
            return directPreview;

        refusal = choices.WhyNot ?? "No route reaches that spot.";
        return null;
    }

    internal bool TravelToId(string id)
    {
        if (parties.Find(id) is IslandParty party && party.IsActive(clock.Now))
        {
            Spot ps = party.SpotAt(clock.Now);
            if (IslandTravelGraph.Flat(CurrentWorldPosition, ps.Feet) <= ContactRange + 6f)
            {
                OpenEncounterForParty(party, forced: false);
                return true;
            }
            return TravelToPoint(ps.Feet, party.Name);
        }
        if (graph.FindLandmark(id) is IslandLandmark lm)
            return TravelToPoint(lm.Position, lm.Name);
        return false;
    }

    internal bool TravelToPoint(Vector3 target, string destinationName)
    {
        if (activeEncounter?.Forced == true)
        {
            lastRefusal = "Resolve the ambush first!";
            return false;
        }
        if (meetings.Offer is not null) meetings.Pass();
        activeEncounter = null;

        RoutePreview? preview = PlanRouteTo(target, out string? refusal);
        if (preview is null || preview.Legs.Count == 0)
        {
            lastRefusal = refusal ?? "Cannot travel there.";
            statusMessage = lastRefusal;
            return false;
        }

        if (travel.IsActive) travel.Reroute(preview, resume: true, destination: destinationName);
        else travel.SetOut(preview, paused: false, playback: 1.0, destination: destinationName);
        if (timeScale <= 0) timeScale = 1.0;
        cameraFollowsParty = true;
        hoverPreview = null;
        hoverLabel = null;
        hoverRefusal = null;
        statusMessage = $"Marching toward {destinationName} ({TravelPage.FormatDistance(preview.Distance)}).";
        log($"Party sets out for {destinationName}.");
        return true;
    }

    private void PreviewLandmark(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            hoverPreview = null;
            hoverLabel = null;
            hoverRefusal = null;
            return;
        }
        if (parties.Find(id) is IslandParty party && party.IsActive(clock.Now))
        {
            PreviewPoint(party.SpotAt(clock.Now).Feet, party.Name);
            return;
        }
        if (graph.FindLandmark(id) is IslandLandmark lm)
            PreviewPoint(lm.Position, lm.Name);
    }

    private void PreviewPoint(Vector3 target, string label)
    {
        hoverLabel = label;
        hoverPreview = PlanRouteTo(target, out hoverRefusal);
    }

    private void HandlePartyAction(string partyId, string action)
    {
        IslandParty? party = parties.Find(partyId);
        if (party is null || !party.IsActive(clock.Now)) return;
        if (action == "avoid")
        {
            Vector3 away = Vector3.Normalize(CurrentWorldPosition - party.SpotAt(clock.Now).Feet);
            if (!float.IsFinite(away.X)) away = Vector3.UnitX;
            TravelToPoint(CurrentWorldPosition + away * 180f, "Away from " + party.Name);
            return;
        }
        TravelToId(party.Id);
    }

    private void HandleEncounterAction(string encId, string action)
    {
        if (activeEncounter is null || activeEncounter.Id != encId) return;
        if (action == "dismiss")
        {
            if (activeEncounter.Forced) return;
            activeEncounter = null;
            if (meetings.Offer is not null) meetings.Pass();
            statusMessage = "You break off and continue on your way.";
            return;
        }
        if (encId.Contains(IslandParties.CaravanId, StringComparison.Ordinal))
        {
            if (action == "trade")
            {
                int gained = Math.Min(4, MaxRations - rations);
                rations += gained;
                stamina = Math.Min(100, stamina + 20);
                addSuppliesToPack(gained);
                statusMessage = gained > 0
                    ? $"You resupply from the caravan (+{gained} rations, provisions added to pack)."
                    : "Your satchel is already brimming with provisions.";
                log(statusMessage);
                return;
            }
            if (action == "news")
            {
                Spot bs = parties.Bandits.SpotAt(clock.Now);
                string bearing = TravelPage.BearingLabel(bs.Feet.X - CurrentWorldPosition.X, bs.Feet.Z - CurrentWorldPosition.Z);
                double dist = IslandTravelGraph.Flat(bs.Feet, CurrentWorldPosition);
                lastKnownRumour[IslandParties.BanditsId] = parties.Bandits.IsActive(clock.Now)
                    ? $"Caravan warns of raiders {TravelPage.FormatDistance(dist)} {bearing}."
                    : "Caravan reports the roads are quiet today.";
                statusMessage = lastKnownRumour[IslandParties.BanditsId];
                log(statusMessage);
                return;
            }
            if (action == "step-in")
            {
                Close(stepIntoWorld: true);
                return;
            }
            if (action == "leave")
            {
                activeEncounter = null;
                if (meetings.Offer is not null) meetings.Pass();
                statusMessage = "You bid the caravan safe travels.";
                return;
            }
        }
        else if (encId.Contains(IslandParties.PatrolId, StringComparison.Ordinal))
        {
            if (action == "report")
            {
                if (parties.Bandits.IsActive(clock.Now))
                {
                    Spot bs = parties.Bandits.SpotAt(clock.Now);
                    string bearing = TravelPage.BearingLabel(bs.Feet.X - CurrentWorldPosition.X, bs.Feet.Z - CurrentWorldPosition.Z);
                    double dist = IslandTravelGraph.Flat(bs.Feet, CurrentWorldPosition);
                    lastKnownRumour[IslandParties.BanditsId] = $"Watch report: raiders last sighted {TravelPage.FormatDistance(dist)} {bearing}.";
                    Learned patrolSaw = knowledge.Learns(IslandParties.PatrolId, new Account(IslandParties.BanditsId, "spotted") { At = clock.Now, Where = bs, Sure = Sure.Fairly }, How.Saw, clock.Now);
                    sightings.ReceiveReport("player", IslandParties.PatrolId, patrolSaw.Account, How.Told, clock.Now);
                    partySpotted[IslandParties.BanditsId] = true;
                    statusMessage = lastKnownRumour[IslandParties.BanditsId];
                }
                else
                {
                    statusMessage = "Watch sergeant nods: \"Trail's clear — good work out there.\"";
                }
                log(statusMessage);
                return;
            }
            if (action == "step-in")
            {
                Close(stepIntoWorld: true);
                return;
            }
            if (action == "leave")
            {
                activeEncounter = null;
                if (meetings.Offer is not null) meetings.Pass();
                statusMessage = "You part ways with the watch patrol.";
                return;
            }
        }
        else if (encId.Contains(IslandParties.BanditsId, StringComparison.Ordinal))
        {
            if (action is "attack" or "step-in")
            {
                Vector3 meetPos = CurrentWorldPosition;
                float meetYaw = CurrentHeadingYaw;
                parties.SpawnBanditAmbush(meetPos, meetYaw, clock.Now);
                activeEncounter = null;
                if (meetings.Offer is not null) meetings.Pass();
                Close(stepIntoWorld: true);
                log("Steel flashes — defend yourself against the Hill Raiders!");
                return;
            }
            if (action == "toll")
            {
                if (rations >= 2)
                {
                    rations -= 2;
                    activeEncounter = null;
                    if (meetings.Offer is not null) meetings.Pass();
                    statusMessage = "You toss 2 rations to the raiders and slip past unharmed.";
                    log(statusMessage);
                }
                else
                {
                    statusMessage = "You lack 2 rations to buy them off!";
                }
                return;
            }
            if (action == "evade")
            {
                if (stamina >= 25)
                {
                    stamina -= 25;
                    activeEncounter = null;
                    if (meetings.Offer is not null) meetings.Pass();
                    Vector3 escape = Vector3.Normalize(CurrentWorldPosition - parties.Bandits.SpotAt(clock.Now).Feet);
                    if (!float.IsFinite(escape.X)) escape = -Vector3.UnitX;
                    TravelToPoint(CurrentWorldPosition + escape * 160f, "Evade Raiders");
                    statusMessage = "You break away sharply and outrun the raiders!";
                    log(statusMessage);
                }
                else
                {
                    statusMessage = "Too exhausted to outrun them — draw steel!";
                }
                return;
            }
        }
    }

    internal void OpenEncounterForParty(IslandParty party, bool forced)
    {
        if (travel.IsActive && travel.Phase == TravelPhase.Moving) travel.Halt($"Met {party.Name}.");
        double dist = IslandTravelGraph.Flat(party.SpotAt(clock.Now).Feet, CurrentWorldPosition);
        string distLabel = TravelPage.FormatDistance(dist);

        if (party.Id == IslandParties.CaravanId)
        {
            activeEncounter = new TravelEncounterFacts(
                $"enc-{party.Id}",
                "Merchant Caravan",
                "caravan",
                "friendly",
                "A stout wooden wagon piled with grain sacks, oil flasks, and trail loaves rolls beside the road. The caravan master raises a brass lantern in greeting.",
                [
                    new("trade", "Trade / Resupply", Enabled: true, Hint: "Restock rations & provisions", Tone: "primary"),
                    new("news", "Ask for News", Enabled: true, Hint: "Hear rumours of the roads"),
                    new("step-in", "Step Into World", Enabled: true, Hint: "Drop into 3D beside the wagon"),
                    new("leave", "Break Off", Enabled: true, Hint: "Continue on your journey"),
                ],
                Speaker: "Aldric the Trader",
                DistanceLabel: distLabel,
                Forced: false,
                Icon: party.Icon);
        }
        else if (party.Id == IslandParties.PatrolId)
        {
            activeEncounter = new TravelEncounterFacts(
                $"enc-{party.Id}",
                "Island Watch Patrol",
                "patrol",
                "friendly",
                "Three watchmen in weathered iron-and-azure livery halt in formation. Their sergeant leans on a halberd and eyes the outer ridge.",
                [
                    new("report", "Share Sightings", Enabled: true, Hint: "Locate roaming bandits", Tone: "primary"),
                    new("step-in", "Step Into World", Enabled: true, Hint: "Join the patrol on foot"),
                    new("leave", "Break Off", Enabled: true, Hint: "Continue on your journey"),
                ],
                Speaker: "Watch Sergeant Maren",
                DistanceLabel: distLabel,
                Forced: false,
                Icon: party.Icon);
        }
        else
        {
            activeEncounter = new TravelEncounterFacts(
                $"enc-{party.Id}",
                "Hill Raiders",
                "bandit",
                "hostile",
                "Three armed raiders emerge from the scrubland with notched sabers and a crimson war pennant, blocking the trail ahead.",
                [
                    new("attack", "Attack / Ambush", Enabled: true, Hint: "Drop into live 3D melee", Tone: "danger"),
                    new("toll", "Pay Toll (2 Rations)", Enabled: rations >= 2, Reason: rations < 2 ? "Need 2 rations" : null),
                    new("evade", "Break Off", Enabled: !forced && stamina >= 25, Reason: forced ? "Ambushed!" : stamina < 25 ? "Need 25 stamina" : null),
                    new("step-in", "Step Into World", Enabled: true, Hint: "Confront them on foot"),
                ],
                Speaker: "Raider Captain",
                DistanceLabel: distLabel,
                Forced: forced,
                Icon: party.Icon,
                BannerNote: forced ? "Intercepted on the trail — prepare to fight!" : null);
        }
    }

    private void RefreshSpottedStates()
    {
        Vector3 here = CurrentWorldPosition;
        double sight = BaseSightingRange * SightingFactor;
        for (int i = 0; i < parties.All.Count; i++)
        {
            IslandParty p = parties.All[i];
            if (!p.IsActive(clock.Now))
            {
                partySpotted[p.Id] = false;
                continue;
            }
            double dist = IslandTravelGraph.Flat(p.SpotAt(clock.Now).Feet, here);
            if (dist <= sight) partySpotted[p.Id] = true;
            else if (dist > sight + 90) partySpotted[p.Id] = false;
        }
    }

    internal TravelScreenState? BuildProjection()
    {
        if (!isOpen) return null;
        CameraPose? cam = OverheadCamera;
        Vector3 partyPos = CurrentWorldPosition;
        float headingDeg = CurrentHeadingYaw * (180f / MathF.PI);

        float? psx = null, psy = null;
        if (cam is CameraPose c && WorldToScreen(c, partyPos + Vector3.UnitY * 5f, out float tx, out float ty))
            (psx, psy) = (tx, ty);

        double hour = ((clock.Now % 24.0) + 24.0) % 24.0;
        int day = (int)Math.Floor(clock.Now / 24.0) + 1;
        (double weatherFactor, string weatherLabel) = IslandTravelGraph.WeatherAt(hour, hasRain() ? 4f : 0f);
        (double terrainFactor, string terrainLabel) = graph.TerrainAt(partyPos.X, partyPos.Z);

        // Landmarks + spotted party markers projected onto viewport.
        markersBuf.Clear();
        for (int i = 0; i < graph.Landmarks.Count; i++)
        {
            IslandLandmark lm = graph.Landmarks[i];
            float? sx = null, sy = null;
            if (cam is CameraPose c1 && WorldToScreen(c1, lm.Position + Vector3.UnitY * 2.5f, out float mx, out float my))
                (sx, sy) = (mx, my);
            double dist = IslandTravelGraph.Flat(lm.Position, partyPos);
            markersBuf.Add(new TravelMapMarker(
                lm.Id,
                lm.Name,
                lm.Kind,
                lm.Position.X,
                lm.Position.Z,
                sx,
                sy,
                dist,
                Subtitle: lm.Subtitle,
                Selected: lm.Id == selectedMarkerId,
                Highlighted: lm.Id == hoveredMarkerId,
                Clickable: true,
                Icon: lm.Icon));
        }

        spottedBuf.Clear();
        for (int i = 0; i < parties.All.Count; i++)
        {
            IslandParty p = parties.All[i];
            if (!p.IsActive(clock.Now)) continue;
            Spot sp = p.SpotAt(clock.Now);
            double dist = IslandTravelGraph.Flat(sp.Feet, partyPos);
            bool seen = partySpotted.GetValueOrDefault(p.Id, false);
            bool hasRumour = lastKnownRumour.ContainsKey(p.Id);
            if (!seen && !hasRumour) continue;

            float? sx = null, sy = null;
            if (cam is CameraPose c2 && WorldToScreen(c2, sp.Feet + Vector3.UnitY * 8f, out float px, out float py))
                (sx, sy) = (px, py);
            markersBuf.Add(new TravelMapMarker(
                p.Id,
                p.Name,
                p.Kind,
                sp.Feet.X,
                sp.Feet.Z,
                sx,
                sy,
                dist,
                Disposition: p.Disposition,
                Subtitle: seen ? p.StatusLine : "Rumoured",
                Selected: p.Id == selectedMarkerId,
                Highlighted: p.Id == hoveredMarkerId,
                Clickable: true,
                Icon: p.Icon,
                IsParty: true,
                Stale: !seen));

            string bearing = TravelPage.BearingLabel(sp.Feet.X - partyPos.X, sp.Feet.Z - partyPos.Z);
            TravelActionOption[] acts = p.Id == IslandParties.CaravanId
                ? [new("hail", "Hail / Trade", Tone: "primary"), new("avoid", "Avoid")]
                : p.Id == IslandParties.PatrolId
                    ? [new("hail", "Hail / Report", Tone: "primary"), new("avoid", "Avoid")]
                    : [new("intercept", "Intercept", Tone: "danger"), new("avoid", "Avoid")];
            spottedBuf.Add(new TravelSpottedParty(
                p.Id,
                p.Name,
                p.Kind,
                p.Disposition,
                bearing,
                dist,
                seen ? p.StatusLine : lastKnownRumour[p.Id],
                acts,
                Detail: p.DetailLine,
                Icon: p.Icon,
                Stale: !seen));
        }

        // Project active route & hover preview polylines.
        TravelRouteFacts? activeRoute = null;
        if (travel.IsActive && travel.Phase is not TravelPhase.Arrived)
        {
            ProjectLegs(cam, travel.RemainingLegs, activeScreenPts);
            double remaining = 0;
            IReadOnlyList<RouteLeg> rem = travel.RemainingLegs;
            for (int i = 0; i < rem.Count; i++) remaining += rem[i].Distance;
            double totalDist = Math.Max(remaining, travel.Distance + remaining);
            double speed = Math.Max(180.0, BaseSpeedMetresPerHour * PaceSpeedFactor * terrainFactor * weatherFactor);
            double etaHours = remaining / speed;
            activeRoute = new TravelRouteFacts(
                travel.Destination ?? "Destination",
                remaining,
                etaHours,
                terrainFactor,
                weatherFactor,
                travel.IncurredCosts,
                $"{terrainLabel} · {weatherLabel}",
                Refusal: null,
                ScreenPoints: [.. activeScreenPts],
                ProgressShare: totalDist > 0 ? Math.Clamp(travel.Distance / totalDist, 0, 1) : 0,
                IsPreview: false);
        }

        TravelRouteFacts? hoverRoute = null;
        if (hoverPreview is not null && hoverLabel is not null)
        {
            ProjectRoute(cam, hoverPreview, hoverScreenPts);
            hoverRoute = TravelRouteFacts.FromPreview(
                hoverLabel,
                hoverPreview,
                secondsPerHour: 1.0,
                terrainFactor: terrainFactor,
                weatherFactor: weatherFactor,
                screenPoints: [.. hoverScreenPts],
                isPreview: true);
        }
        else if (hoverRefusal is not null && hoverLabel is not null)
        {
            hoverRoute = new TravelRouteFacts(hoverLabel, 0, 0, terrainFactor, weatherFactor, Refusal: hoverRefusal, IsPreview: true);
        }

        return new TravelScreenState
        {
            Active = true,
            Title = "Crossroads Island",
            Region = DescribeRegion(partyPos),
            DayLabel = $"Day {day}",
            TimeLabel = $"{(int)hour:00}:{(int)((hour % 1) * 60):00}",
            WeatherLabel = weatherLabel,
            Phase = TravelPage.PhaseName(travel.Phase, activeEncounter is not null),
            IsPaused = timeScale <= 0 || travel.Phase is TravelPhase.Paused,
            TimeScale = timeScale,
            PaceId = paceId,
            PartyName = "Your Party",
            PartyStatus = travel.Phase == TravelPhase.Moving ? $"Marching · {terrainLabel}" : "Halted",
            PartyIcon = IconPlayer,
            SpeedMetresPerSecond = BaseSpeedMetresPerHour * PaceSpeedFactor * terrainFactor * weatherFactor / 3600.0,
            HeadingDegrees = headingDeg,
            PositionX = partyPos.X,
            PositionZ = partyPos.Z,
            PartyScreenX = psx,
            PartyScreenY = psy,
            ActiveRoute = activeRoute,
            HoverRoute = hoverRoute,
            Gauges =
            [
                new("health", "Vitality", health, 100, $"{health:0}%", "health", Low: health <= 30),
                new("stamina", "Stamina", stamina, 100, $"{stamina:0}%", "stamina", Low: stamina <= 25),
                new("rations", "Rations", rations, MaxRations, $"{rations}/{MaxRations}", "sustenance", Low: rations <= 2, Tooltip: "Used when camping to recover fully."),
            ],
            Markers = [.. markersBuf],
            Spotted = [.. spottedBuf],
            Encounter = activeEncounter,
            SelectedMarkerId = selectedMarkerId,
            CanCamp = activeEncounter?.Forced != true,
            CanStepIntoWorld = true,
            CanHaltOrResume = travel.IsActive && travel.Phase is TravelPhase.Moving or TravelPhase.Paused or TravelPhase.Blocked,
            Refusal = lastRefusal,
            StatusMessage = statusMessage,
            KeysHelp = "Left-click terrain: travel · Left-drag / WASD: pan · Right-drag / Q·R: orbit · Wheel: zoom · Space: pause · 1–4: speed · [ ]: pace · C: camp · M / Esc: step in",
            Camera = new TravelCameraFacts(cameraYaw, 48f, (cameraDistance - MinCameraDistance) / (MaxCameraDistance - MinCameraDistance)),
        };
    }

    internal void Publish(BoxWorld world, Vector3 playerFeet, float playerYaw, bool isDrawn)
    {
        if (!isDrawn) return;
        parties.Publish(world, clock.Now, playerFeet, isOpen, waveTime);
        if (!isOpen) return;

        // Draw Mount & Blade player party figure + waving azure/gold banner + compass ring!
        Vector3 pos = CurrentWorldPosition;
        float yaw = CurrentHeadingYaw;
        Vector3 fwd = Facing.Forward(yaw);
        float s = 5.0f;
        float bob = MathF.Sin(waveTime * 3.8f) * 0.75f;
        ulong id = PlayerDrawBase;

        world.Draw(id++, new Box(pos + Vector3.UnitY * 0.35f, new(2.9f * s, 0.45f, 2.9f * s), Gold) { Shines = true }, yaw);
        world.Draw(id++, new Box(pos + Vector3.UnitY * (0.65f * s), new(0.55f * s, 1.3f * s, 0.42f * s), SkyBlue), yaw);
        world.Draw(id++, new Box(pos + Vector3.UnitY * (1.55f * s), new(0.45f * s, 0.5f * s, 0.45f * s), DarkIron), yaw);
        world.Draw(id++, new Box(pos + Vector3.UnitY * (2.05f * s), new(0.32f * s, 0.32f * s, 0.32f * s), Color.FromSrgb(.86f, .68f, .52f)), yaw);
        world.Draw(id++, new Box(pos + Vector3.UnitY * (2.6f * s), new(0.20f * s, 5.2f * s, 0.20f * s), DarkIron), yaw);
        world.Draw(id++, new Box(pos + Vector3.UnitY * (4.3f * s + bob) - fwd * (1.15f * s), new(0.22f * s, 1.6f * s, 2.3f * s), SkyBlue), yaw);
        world.Draw(id++, new Box(pos + Vector3.UnitY * (5.4f * s), new(0.48f * s, 0.48f * s, 0.48f * s), Gold) { Shines = true }, yaw);

        // Draw gleaming golden breadcrumb beacons along the active route so the path pops in 3D space.
        if (travel.IsActive && travel.Phase is not TravelPhase.Arrived)
        {
            ulong rid = RouteDrawBase;
            IReadOnlyList<RouteLeg> rem = travel.RemainingLegs;
            int drawn = 0;
            for (int l = 0; l < rem.Count && drawn < 36; l++)
            {
                RouteLeg leg = rem[l];
                double span = Math.Abs(leg.ToMetres - leg.FromMetres);
                int count = Math.Clamp((int)(span / 38.0), 1, 18);
                for (int k = 1; k <= count && drawn < 36; k++)
                {
                    double m = leg.FromMetres + (leg.ToMetres - leg.FromMetres) * (k / (double)count);
                    Vector3 bp = leg.Road.At(m, leg.Direction).Feet;
                    bp.Y = (float)land.Walks(bp.X, bp.Z).Height + 1.3f;
                    bool isGoal = l == rem.Count - 1 && k == count;
                    world.Draw(rid++, new Box(bp, isGoal ? new(7.5f, 1.6f, 7.5f) : new(3.6f, 0.85f, 3.6f), isGoal ? Gold : Cream) { Shines = true }, 0);
                    drawn++;
                }
            }
        }
    }

    private static void CameraBasis(in CameraPose cam, out Vector3 forward, out Vector3 right, out Vector3 up)
    {
        float yawRad = (float)(cam.YawDegrees * Math.PI / 180.0);
        float pitchRad = (float)(cam.PitchDegrees * Math.PI / 180.0);
        float cosP = MathF.Cos(pitchRad);
        forward = Vector3.Normalize(new Vector3(MathF.Sin(yawRad) * cosP, MathF.Sin(pitchRad), -MathF.Cos(yawRad) * cosP));
        right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
        up = Vector3.Normalize(Vector3.Cross(right, forward));
    }

    internal bool ScreenToGround(float sx, float sy, out Vector3 hit)
    {
        hit = default;
        if (OverheadCamera is not CameraPose cam) return false;
        CameraBasis(cam, out Vector3 forward, out Vector3 right, out Vector3 up);
        float tanHalfY = MathF.Tan(worldFovDegrees * MathF.PI / 360f);
        float tanHalfX = tanHalfY * aspectRatio;
        float ndcX = sx * 2f - 1f;
        float ndcY = 1f - sy * 2f;
        Vector3 dir = Vector3.Normalize(forward + right * (ndcX * tanHalfX) + up * (ndcY * tanHalfY));
        if (dir.Y >= -0.02f) return false;

        float prevT = 0f;
        float prevDiff = cam.Position.Y - (float)land.Walks(cam.Position.X, cam.Position.Z).Height;
        for (float t = 18f; t <= 4200f; t += 24f)
        {
            Vector3 p = cam.Position + dir * t;
            float diff = p.Y - (float)land.Walks(p.X, p.Z).Height;
            if (diff <= 0f)
            {
                float lo = prevT, hi = t;
                for (int i = 0; i < 8; i++)
                {
                    float mid = (lo + hi) * 0.5f;
                    Vector3 mp = cam.Position + dir * mid;
                    if (mp.Y - (float)land.Walks(mp.X, mp.Z).Height <= 0f) hi = mid;
                    else lo = mid;
                }
                Vector3 hp = cam.Position + dir * hi;
                double r = land.Grid.Radius - 80;
                hp.X = Math.Clamp(hp.X, -(float)r, (float)r);
                hp.Z = Math.Clamp(hp.Z, -(float)r, (float)r);
                hp.Y = (float)land.Walks(hp.X, hp.Z).Height;
                hit = hp;
                return true;
            }
            prevT = t;
            prevDiff = diff;
        }
        return false;
    }

    internal bool WorldToScreen(in CameraPose cam, Vector3 world, out float sx, out float sy)
    {
        CameraBasis(cam, out Vector3 forward, out Vector3 right, out Vector3 up);
        Vector3 delta = world - cam.Position;
        float depth = Vector3.Dot(delta, forward);
        if (depth <= 1f)
        {
            sx = sy = -1;
            return false;
        }
        float tanHalfY = MathF.Tan(worldFovDegrees * MathF.PI / 360f);
        float tanHalfX = tanHalfY * aspectRatio;
        float ndcX = Vector3.Dot(delta, right) / (depth * tanHalfX);
        float ndcY = Vector3.Dot(delta, up) / (depth * tanHalfY);
        sx = (ndcX + 1f) * 0.5f;
        sy = (1f - ndcY) * 0.5f;
        return float.IsFinite(sx) && float.IsFinite(sy);
    }

    private void ProjectRoute(CameraPose? cam, RoutePreview preview, List<TravelScreenPoint> into)
    {
        into.Clear();
        if (cam is not CameraPose c) return;
        for (int i = 0; i < preview.Legs.Count; i++)
        {
            RouteLeg leg = preview.Legs[i].Leg;
            int samples = Math.Clamp((int)Math.Ceiling(leg.Distance / 40.0), 1, 24);
            for (int k = i == 0 ? 0 : 1; k <= samples; k++)
            {
                double m = leg.FromMetres + (leg.ToMetres - leg.FromMetres) * (k / (double)samples);
                Vector3 wp = leg.Road.At(m, leg.Direction).Feet;
                wp.Y = (float)land.Walks(wp.X, wp.Z).Height + 3.0f;
                if (WorldToScreen(c, wp, out float sx, out float sy)) into.Add(new(sx, sy));
            }
        }
    }

    private void ProjectLegs(CameraPose? cam, IReadOnlyList<RouteLeg> legs, List<TravelScreenPoint> into)
    {
        into.Clear();
        if (cam is not CameraPose c) return;
        for (int i = 0; i < legs.Count; i++)
        {
            RouteLeg leg = legs[i];
            int samples = Math.Clamp((int)Math.Ceiling(leg.Distance / 40.0), 1, 24);
            for (int k = i == 0 ? 0 : 1; k <= samples; k++)
            {
                double m = leg.FromMetres + (leg.ToMetres - leg.FromMetres) * (k / (double)samples);
                Vector3 wp = leg.Road.At(m, leg.Direction).Feet;
                wp.Y = (float)land.Walks(wp.X, wp.Z).Height + 3.0f;
                if (WorldToScreen(c, wp, out float sx, out float sy)) into.Add(new(sx, sy));
            }
        }
    }

    private string DescribeRegion(Vector3 p)
    {
        IslandLandmark? nearest = null;
        float best = float.PositiveInfinity;
        for (int i = 0; i < graph.Landmarks.Count; i++)
        {
            float d = IslandTravelGraph.Flat(graph.Landmarks[i].Position, p);
            if (d < best) (nearest, best) = (graph.Landmarks[i], d);
        }
        if (nearest is not null && best < 110f) return nearest.Name;
        return land.Country(p.X, p.Z) switch
        {
            "in woodland" => "Woodland",
            "in cold woodland" => "Cold Woodland",
            "in scrubland" => "Scrubland",
            "on grassland" => "Grassland",
            "on the beach" => "Coast",
            "on bare rock" => "Highlands",
            _ => "Island Wilds",
        };
    }

    internal IslandTravelSave Save() => new(
        isOpen,
        travel.Read(),
        FieldRoadState.Capture(travel, graph.Network),
        paceId,
        timeScale,
        rations,
        stamina,
        health,
        cameraFocus,
        cameraYaw,
        cameraDistance,
        parties.Save(),
        ranges.Read(),
        meetings.Read(),
        selectedMarkerId,
        clock.Now);

    internal void Restore(IslandTravelSave? saved)
    {
        if (saved is null) return;
        paceId = saved.PaceId is "careful" or "normal" or "forced" ? saved.PaceId : "normal";
        timeScale = Math.Clamp(saved.TimeScale, 0, 8);
        rations = Math.Clamp(saved.Rations, 0, MaxRations);
        stamina = Math.Clamp(saved.Stamina, 0, 100);
        health = Math.Clamp(saved.Health, 1, 100);
        cameraFocus = saved.CameraFocus;
        cameraYaw = saved.CameraYaw;
        cameraDistance = Math.Clamp(saved.CameraDistance, MinCameraDistance, MaxCameraDistance);
        selectedMarkerId = saved.SelectedMarkerId;
        parties.Restore(saved.Parties);
        if (saved.Trip is not null)
        {
            Func<string, Road> lookup = FieldRoadState.Lookup(graph.Network, saved.FieldRoads);
            travel.Restore(saved.Trip, lookup);
        }
        ranges.Restore(saved.Ranges);
        meetings.Restore(saved.Meeting);
        isOpen = saved.IsOpen;
        if (isOpen)
        {
            RefreshSpottedStates();
            if (meetings.Offer is { } offer && parties.Find(offer.OtherId) is IslandParty party)
                OpenEncounterForParty(party, offer.Forced);
        }
    }

    // ITravelRules
    public bool MayPass(RoadCourse course, Gate gate, double moment) => true;

    public TravelCondition? ActualConditionAt(Road road, RoadDirection direction, double along, double moment)
    {
        Vector3 spot = road.At(along, direction).Feet;
        (double terrainFactor, string terrainLabel) = graph.TerrainAt(spot.X, spot.Z);
        (double weatherFactor, string weatherLabel) = IslandTravelGraph.WeatherAt(moment, hasRain() ? 4f : 0f);
        double speed = Math.Max(180.0, BaseSpeedMetresPerHour * PaceSpeedFactor * terrainFactor * weatherFactor);
        double nextDist = Math.Min(road.Length, along + 60.0);
        double prevDist = Math.Max(0, along - 60.0);
        double? untilMetres = direction == RoadDirection.Forward && nextDist > along + 1.0 && nextDist < road.Length
            ? nextDist
            : direction == RoadDirection.Backward && prevDist < along - 1.0 && prevDist > 0
                ? prevDist
                : null;
        return new TravelCondition(speed, [new TravelCostRate("stamina", perMetre: 0.012 * PaceSpeedFactor)], untilMetres: untilMetres, note: $"{terrainLabel} · {weatherLabel}");
    }

    public void Arrived(RoadCourse course, double moment)
    {
        string dest = travel.Destination ?? "destination";
        statusMessage = $"Arrived at {dest}. Step Into World or pick another destination.";
        log(statusMessage);
    }

    // IRangeRules
    public void Entered(RangeEvent entered)
    {
        if (entered.Kind == "sighting")
        {
            sightings.RangeEntered(entered);
            string otherId = entered.First.Id == "player" ? entered.Second.Id : entered.First.Id;
            partySpotted[otherId] = true;
            if (parties.Find(otherId) is IslandParty party && isOpen)
                log($"Spotted {party.Name} ahead!");
        }
        else if (entered.Kind == "contact")
        {
            meetings.ContactEntered(entered);
        }
    }

    public void Exited(RangeEvent exited)
    {
        if (exited.Kind == "sighting") sightings.RangeExited(exited);
        else if (exited.Kind == "contact") meetings.ContactExited(exited);
    }

    // ISightingRules
    public SightingCheck Check(SightingWatch watch, double moment, in Spot observer, in Spot target)
    {
        double dist = IslandTravelGraph.Flat(observer.Feet, target.Feet);
        return dist <= BaseSightingRange * SightingFactor
            ? SightingCheck.Clear(target, what: "spotted", why: $"{watch.Target.Id} in sight")
            : SightingCheck.None;
    }

    // IKnowingRules
    public double Lasts(string holder, Learned learned) => 12.0;

    // IMeetingRules
    public MeetingDecision OnContact(RangeEvent entered)
    {
        if (!isOpen || isCamping) return MeetingDecision.Pass;
        string otherId = entered.First.Id == "player" ? entered.Second.Id : entered.First.Id;
        IslandParty? party = parties.Find(otherId);
        if (party is null || !party.IsActive(clock.Now)) return MeetingDecision.Pass;
        return MeetingDecision.Offer($"Met {party.Name}.");
    }

    public void Offered(MeetingOffer offer)
    {
        if (parties.Find(offer.OtherId) is IslandParty party)
            OpenEncounterForParty(party, offer.Forced);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        fields.Dispose();
    }

    private sealed class TravelActorMaker : IActorMaker<object, object>
    {
        public void Make(ActorId who, Actor actor, ActorOrigin origin, object? kept, object? notes) { }
        public object? Read(ActorId who, Actor actor, ActorOrigin origin) => null;
    }

    private sealed class TravelRosterRules : IRosterRules
    {
        public Ground GroundAt(in Spot spot) => Ground.Ready;
        public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
        public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }
    }

    private sealed class ImmediateCrossingRules : ICrossingRules
    {
        public string? Refuses(Trip trip) => null;
        public IGetsReady MakeReady(Trip trip) => new ReadyNow();
        public Spot? Room(in Traveller who, in Spot near, IReadOnlyList<Arrival> taken) => near;
    }

    private sealed class ReadyNow : IGetsReady
    {
        public Readiness Look() => Readiness.Ready;
        public void Arrived() { }
        public void LetGo() { }
    }
}
