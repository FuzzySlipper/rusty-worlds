using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using RustyWorlds.Footwork;
using RustyWorlds.Settling;

namespace RustyWorlds.Motion;

/// <summary>
/// A compiled <c>motion-bank-runtime/1</c> manifest emitted by Asset Studio (<c>studio motion build-bank</c>).
/// Holds a game's skeleton frames, near/far bodies, cast bindings, clip packs, pre-measured strides,
/// foot contacts, interrupt windows, prop sockets, stations, domain activities, and multi-actor interactions.
/// </summary>
public sealed class MotionBankManifest
{
    public const string ExpectedSchema = "motion-bank-runtime/1";

    private readonly Dictionary<string, MotionBankFrame> frames;
    private readonly Dictionary<string, MotionBankBody> bodies;
    private readonly Dictionary<string, string> cast;
    private readonly Dictionary<string, MotionBankStation> stations;
    private readonly Dictionary<string, MotionBankActivity> activities;
    private readonly Dictionary<string, MotionBankInteraction> interactions;

    private MotionBankManifest(
        string schema,
        string bankId,
        string version,
        string builtAt,
        string rig,
        float fps,
        Dictionary<string, MotionBankFrame> frames,
        Dictionary<string, MotionBankBody> bodies,
        Dictionary<string, string> cast,
        Dictionary<string, MotionBankStation> stations,
        Dictionary<string, MotionBankActivity> activities,
        Dictionary<string, MotionBankInteraction> interactions,
        IReadOnlyList<MotionBankProvenance> provenance)
    {
        Schema = schema;
        BankId = bankId;
        Version = version;
        BuiltAt = builtAt;
        Rig = rig;
        Fps = fps;
        this.frames = frames;
        this.bodies = bodies;
        this.cast = cast;
        this.stations = stations;
        this.activities = activities;
        this.interactions = interactions;
        Provenance = provenance;
    }

    public string Schema { get; }
    public string BankId { get; }
    public string Version { get; }
    public string BuiltAt { get; }
    public string Rig { get; }
    public float Fps { get; }
    public IReadOnlyDictionary<string, MotionBankFrame> Frames => frames;
    public IReadOnlyDictionary<string, MotionBankBody> Bodies => bodies;
    public IReadOnlyDictionary<string, string> Cast => cast;
    public IReadOnlyDictionary<string, MotionBankStation> Stations => stations;
    public IReadOnlyDictionary<string, MotionBankActivity> Activities => activities;
    public IReadOnlyDictionary<string, MotionBankInteraction> Interactions => interactions;
    public IReadOnlyList<MotionBankProvenance> Provenance { get; }

    /// <summary>Parses and validates a <c>bank.runtime.json</c> string.</summary>
    public static MotionBankManifest Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        RawManifest raw = JsonSerializer.Deserialize(json, MotionBankJsonContext.Default.RawManifest)
            ?? throw new InvalidDataException("Motion bank manifest is empty.");
        return FromRaw(raw);
    }

    /// <summary>Parses and validates UTF-8 bytes of a <c>bank.runtime.json</c> manifest.</summary>
    public static MotionBankManifest Parse(ReadOnlySpan<byte> utf8Json)
    {
        RawManifest raw = JsonSerializer.Deserialize(utf8Json, MotionBankJsonContext.Default.RawManifest)
            ?? throw new InvalidDataException("Motion bank manifest is empty.");
        return FromRaw(raw);
    }

    /// <summary>Reads, parses, and validates a <c>bank.runtime.json</c> file from disk.</summary>
    public static MotionBankManifest ReadFile(string path) => Parse(File.ReadAllBytes(path));

    /// <summary>Resolves a cast name or direct body id to its body id, or null if neither exists.</summary>
    public string? TryResolveBodyId(string castOrBodyId)
    {
        if (string.IsNullOrEmpty(castOrBodyId)) return null;
        if (cast.TryGetValue(castOrBodyId, out string? mapped)) return mapped;
        return bodies.ContainsKey(castOrBodyId) ? castOrBodyId : null;
    }

    /// <summary>Resolves a cast name or direct body id to its body id, throwing if missing.</summary>
    public string ResolveBodyId(string castOrBodyId) =>
        TryResolveBodyId(castOrBodyId) ?? throw new KeyNotFoundException($"Motion bank '{BankId}' has no cast or body '{castOrBodyId}'.");

    public MotionBankBody Body(string bodyId) =>
        bodies.TryGetValue(bodyId, out MotionBankBody? body)
            ? body
            : throw new KeyNotFoundException($"Motion bank '{BankId}' has no body '{bodyId}'.");

    public MotionBankFrame Frame(string frameId) =>
        frames.TryGetValue(frameId, out MotionBankFrame? frame)
            ? frame
            : throw new KeyNotFoundException($"Motion bank '{BankId}' has no frame '{frameId}'.");

    public MotionBankFrame FrameOfBody(string bodyId) => Frame(Body(bodyId).Frame);

    public bool TryGetActivity(string activityId, out MotionBankActivity activity) =>
        activities.TryGetValue(activityId, out activity!);

    public MotionBankActivity Activity(string activityId) =>
        activities.TryGetValue(activityId, out MotionBankActivity? activity)
            ? activity
            : throw new KeyNotFoundException($"Motion bank '{BankId}' has no activity '{activityId}'.");

    public bool TryGetStation(string stationId, out MotionBankStation station) =>
        stations.TryGetValue(stationId, out station!);

    public bool TryGetInteraction(string interactionId, out MotionBankInteraction interaction) =>
        interactions.TryGetValue(interactionId, out interaction!);

    /// <summary>Resolves a bank-relative content path under an optional content prefix (e.g. <c>"people"</c>).</summary>
    public static string ResolveContentPath(string relativePath, string contentPrefix = "")
    {
        string normalized = relativePath.Replace('\\', '/').TrimStart('/');
        if (string.IsNullOrWhiteSpace(contentPrefix)) return normalized;
        string prefix = contentPrefix.Replace('\\', '/').Trim('/');
        return string.IsNullOrEmpty(prefix) ? normalized : $"{prefix}/{normalized}";
    }

    private static MotionBankManifest FromRaw(RawManifest raw)
    {
        if (!string.Equals(raw.Schema, ExpectedSchema, StringComparison.Ordinal))
            throw new InvalidDataException($"Unsupported motion bank schema '{raw.Schema ?? ""}' (expected '{ExpectedSchema}').");
        if (string.IsNullOrWhiteSpace(raw.BankId))
            throw new InvalidDataException("Motion bank manifest requires a non-empty 'bankId'.");
        if (raw.Frames is null || raw.Frames.Count == 0)
            throw new InvalidDataException($"Motion bank '{raw.BankId}' declares no frames.");

        Dictionary<string, MotionBankFrame> frames = new(raw.Frames.Count, StringComparer.Ordinal);
        foreach ((string frameId, RawFrame rf) in raw.Frames)
        {
            if (rf is null) throw new InvalidDataException($"Frame '{frameId}' is null.");
            MotionBankClipPack[] packs = rf.ClipPacks is null
                ? []
                : [.. rf.ClipPacks.Select(p => new MotionBankClipPack(
                    p.PackId ?? "",
                    p.Glb ?? "",
                    p.Marks,
                    string.IsNullOrWhiteSpace(p.License) ? "-" : p.License,
                    p.Clips ?? []))];

            Dictionary<string, MotionBankClip> clips = new(rf.Clips?.Count ?? 0, StringComparer.Ordinal);
            if (rf.Clips is not null)
            {
                foreach ((string clipName, RawClip rc) in rf.Clips)
                {
                    if (rc is null) continue;
                    if (rc.DurationSec < 0)
                        throw new InvalidDataException($"Clip '{clipName}' on frame '{frameId}' has negative durationSec ({rc.DurationSec}).");
                    if (rc.StrideM < 0)
                        throw new InvalidDataException($"Clip '{clipName}' on frame '{frameId}' has negative strideM ({rc.StrideM}).");
                    MotionBankFootContacts? contacts = rc.FootContacts is null
                        ? null
                        : new MotionBankFootContacts(
                            ConvertContacts(rc.FootContacts.Left),
                            ConvertContacts(rc.FootContacts.Right));
                    MotionBankInterruptWindow[] windows = rc.InterruptWindows is null
                        ? []
                        : [.. rc.InterruptWindows.Select(w => new MotionBankInterruptWindow(
                            w.Phase ?? "",
                            w.StartSec,
                            w.EndSec,
                            w.Priority,
                            w.Policy))];
                    clips[clipName] = new MotionBankClip(
                        clipName,
                        rc.PackId ?? "",
                        rc.Glb ?? "",
                        rc.DurationSec,
                        rc.Loop,
                        rc.StrideM,
                        contacts,
                        windows,
                        rc.HubIn,
                        rc.HubOut,
                        rc.StationId,
                        rc.MorphTargets ?? [],
                        rc.AuditStatus);
                }
            }

            Dictionary<string, MotionBankProp> props = new(rf.Props?.Count ?? 0, StringComparer.Ordinal);
            if (rf.Props is not null)
            {
                foreach ((string propKey, RawProp rp) in rf.Props)
                {
                    if (rp is null) continue;
                    Vector3 pos = ReadVec3(rp.Socket?.Position);
                    Quaternion rot = ReadQuat(rp.Socket?.Rotation);
                    float scale = rp.Socket is { Scale: > 0 } ? rp.Socket.Scale : 1f;
                    Dictionary<string, Quaternion> fingers = new(rp.FingerQuaternions?.Count ?? 0, StringComparer.Ordinal);
                    if (rp.FingerQuaternions is not null)
                    {
                        foreach ((string jointName, float[] q) in rp.FingerQuaternions)
                            fingers[jointName] = ReadQuat(q);
                    }
                    props[propKey] = new MotionBankProp(
                        propKey,
                        rp.Hand ?? "R",
                        string.IsNullOrWhiteSpace(rp.AttachBone) ? (string.Equals(rp.Hand, "L", StringComparison.OrdinalIgnoreCase) ? "hand_l" : "hand_r") : rp.AttachBone,
                        rp.Preset,
                        rp.PropGlb,
                        rp.Role,
                        new MotionBankSocket(pos, rot, scale),
                        fingers,
                        rp.FitScore,
                        rp.WeaponRigPath);
                }
            }

            frames[frameId] = new MotionBankFrame(
                frameId,
                rf.RigSignature ?? "",
                rf.ReferenceGlb ?? "",
                rf.HeightM,
                packs,
                clips,
                props);
        }

        Dictionary<string, MotionBankBody> bodies = new(raw.Bodies?.Count ?? 0, StringComparer.Ordinal);
        if (raw.Bodies is not null)
        {
            foreach ((string bodyId, RawBody rb) in raw.Bodies)
            {
                if (rb is null) continue;
                if (string.IsNullOrWhiteSpace(rb.Frame) || !frames.ContainsKey(rb.Frame))
                    throw new InvalidDataException($"Body '{bodyId}' references unknown frame '{rb.Frame ?? ""}'.");
                if (string.IsNullOrWhiteSpace(rb.NearGlb))
                    throw new InvalidDataException($"Body '{bodyId}' requires a non-empty 'nearGlb'.");
                bodies[bodyId] = new MotionBankBody(
                    bodyId,
                    rb.Frame,
                    rb.NearGlb,
                    string.IsNullOrWhiteSpace(rb.FarGlb) ? null : rb.FarGlb,
                    string.IsNullOrWhiteSpace(rb.License) ? "-" : rb.License,
                    rb.Attribution);
            }
        }

        Dictionary<string, string> cast = new(raw.Cast?.Count ?? 0, StringComparer.Ordinal);
        if (raw.Cast is not null)
        {
            foreach ((string role, string bodyId) in raw.Cast)
            {
                if (!bodies.ContainsKey(bodyId))
                    throw new InvalidDataException($"Cast entry '{role}' references unknown body '{bodyId}'.");
                cast[role] = bodyId;
            }
        }

        Dictionary<string, MotionBankStation> stations = new(raw.Stations?.Count ?? 0, StringComparer.Ordinal);
        if (raw.Stations is not null)
        {
            foreach ((string id, RawStation rs) in raw.Stations)
            {
                if (rs is null) continue;
                stations[id] = new MotionBankStation(
                    string.IsNullOrWhiteSpace(rs.Id) ? id : rs.Id,
                    rs.Label,
                    rs.WorkSurfaceHeightM,
                    rs.SeatHeightM,
                    rs.HubIn,
                    rs.HubOut,
                    ReadVec3(rs.StandOrigin),
                    rs.Props is null ? EmptyStringMap : new Dictionary<string, string>(rs.Props, StringComparer.Ordinal));
            }
        }

        Dictionary<string, MotionBankActivity> activities = new(raw.Activities?.Count ?? 0, StringComparer.Ordinal);
        if (raw.Activities is not null)
        {
            foreach ((string id, RawActivity ra) in raw.Activities)
            {
                if (ra is null) continue;
                MotionBankLocomotion? loco = ra.Locomotion is null
                    ? null
                    : new MotionBankLocomotion(ra.Locomotion.DriveMode ?? "crowd_matched", ra.Locomotion.PlantFeet);
                MotionBankActivityMorphs? morphs = ra.Morphs is null
                    ? null
                    : new MotionBankActivityMorphs(
                        ra.Morphs.CloseEyes,
                        ra.Morphs.BlinkLoop,
                        ra.Morphs.Overrides is null ? EmptyFloatMap : new Dictionary<string, float>(ra.Morphs.Overrides, StringComparer.Ordinal));
                MotionBankHandIntent[] intents = ra.HandIntents is null
                    ? []
                    : [.. ra.HandIntents.Select(h => new MotionBankHandIntent(h.Side ?? "R", h.Mode ?? "", h.Prop))];
                activities[id] = new MotionBankActivity(
                    id,
                    ra.Description,
                    ra.Mode ?? "loop",
                    ra.Clip,
                    ra.InClip,
                    ra.LoopClip,
                    ra.AckClip,
                    ra.OutClip,
                    ra.Station,
                    ra.Props is null ? EmptyStringMap : new Dictionary<string, string>(ra.Props, StringComparer.Ordinal),
                    ra.HubIn,
                    ra.HubOut,
                    ra.BlendSec > 0 ? ra.BlendSec : 0.22f,
                    loco,
                    morphs,
                    intents,
                    ra.Tags ?? []);
            }
        }

        Dictionary<string, MotionBankInteraction> interactions = new(raw.Interactions?.Count ?? 0, StringComparer.Ordinal);
        if (raw.Interactions is not null)
        {
            foreach ((string id, RawInteraction ri) in raw.Interactions)
            {
                if (ri is null) continue;
                MotionBankFormation? formation = ri.Formation is null
                    ? null
                    : new MotionBankFormation(
                        ReadVec2(ri.Formation.GiverOffset),
                        ri.Formation.GiverYawDeg,
                        ReadVec2(ri.Formation.ReceiverOffset),
                        ri.Formation.ReceiverYawDeg,
                        ri.Formation.LaneSeparationM,
                        ri.Formation.PropHeightM);
                MotionBankInteractionTiming? timing = ri.Timing is null
                    ? null
                    : new MotionBankInteractionTiming(
                        ri.Timing.ContactStartNorm,
                        ri.Timing.TransferNorm,
                        ri.Timing.ContactEndNorm,
                        ri.Timing.SecureSec,
                        ri.Timing.TimeoutSec);
                MotionBankInteractionTolerances? tolerances = ri.Tolerances is null
                    ? null
                    : new MotionBankInteractionTolerances(
                        ri.Tolerances.MaxReachShortfallM,
                        ri.Tolerances.StopPosM,
                        ri.Tolerances.StopYawDeg);
                interactions[id] = new MotionBankInteraction(
                    id,
                    ri.Description,
                    ri.Kind ?? "",
                    ri.Prop,
                    ri.GiverActivity,
                    ri.ReceiverActivity,
                    ri.RefuseActivity,
                    formation,
                    timing,
                    tolerances);
            }
        }

        MotionBankProvenance[] provenance = raw.Provenance is null
            ? []
            : [.. raw.Provenance.Select(p => new MotionBankProvenance(
                p.Asset ?? "",
                p.Kind ?? "",
                p.Source ?? "",
                p.License,
                p.Attribution))];

        return new MotionBankManifest(
            ExpectedSchema,
            raw.BankId,
            raw.Version ?? "0.0.0",
            raw.BuiltAt ?? "",
            string.IsNullOrWhiteSpace(raw.Rig) ? "ue5-core-82" : raw.Rig,
            raw.Fps > 0 ? raw.Fps : 30f,
            frames,
            bodies,
            cast,
            stations,
            activities,
            interactions,
            provenance);
    }

    private static MotionBankFootContactSpan[] ConvertContacts(RawFootContactSpan[]? list) =>
        list is null
            ? []
            : [.. list.Select(c => new MotionBankFootContactSpan(c.StartSec, c.EndSec, c.StartNorm, c.EndNorm, c.Zone, c.MaxSlideMmPerSec))];

    private static Vector2 ReadVec2(float[]? values) =>
        values is { Length: >= 2 } ? new Vector2(values[0], values[1]) : Vector2.Zero;

    private static Vector3 ReadVec3(float[]? values) =>
        values is { Length: >= 3 } ? new Vector3(values[0], values[1], values[2]) : Vector3.Zero;

    private static Quaternion ReadQuat(float[]? values)
    {
        if (values is not { Length: >= 4 }) return Quaternion.Identity;
        Quaternion q = new(values[0], values[1], values[2], values[3]);
        return q.LengthSquared() > 1e-12f ? Quaternion.Normalize(q) : Quaternion.Identity;
    }

    private static readonly IReadOnlyDictionary<string, string> EmptyStringMap = new Dictionary<string, string>(0, StringComparer.Ordinal);
    private static readonly IReadOnlyDictionary<string, float> EmptyFloatMap = new Dictionary<string, float>(0, StringComparer.Ordinal);
}

public sealed class MotionBankFrame
{
    internal MotionBankFrame(
        string id,
        string rigSignature,
        string referenceGlb,
        float heightM,
        IReadOnlyList<MotionBankClipPack> clipPacks,
        IReadOnlyDictionary<string, MotionBankClip> clips,
        IReadOnlyDictionary<string, MotionBankProp> props)
    {
        Id = id;
        RigSignature = rigSignature;
        ReferenceGlb = referenceGlb;
        HeightM = heightM;
        ClipPacks = clipPacks;
        Clips = clips;
        Props = props;
    }

    public string Id { get; }
    public string RigSignature { get; }
    public string ReferenceGlb { get; }
    public float HeightM { get; }
    public IReadOnlyList<MotionBankClipPack> ClipPacks { get; }
    public IReadOnlyDictionary<string, MotionBankClip> Clips { get; }
    public IReadOnlyDictionary<string, MotionBankProp> Props { get; }

    public bool TryGetClip(string clipName, out MotionBankClip clip) => Clips.TryGetValue(clipName, out clip!);
    public bool TryGetProp(string propKey, out MotionBankProp prop) => Props.TryGetValue(propKey, out prop!);
}

public sealed record MotionBankClipPack(
    string PackId,
    string Glb,
    string? Marks,
    string License,
    IReadOnlyList<string> Clips);

public sealed record MotionBankFootContactSpan(
    float StartSec,
    float EndSec,
    float StartNorm,
    float EndNorm,
    string? Zone = null,
    float MaxSlideMmPerSec = 0);

public sealed record MotionBankFootContacts(
    IReadOnlyList<MotionBankFootContactSpan> Left,
    IReadOnlyList<MotionBankFootContactSpan> Right);

public sealed record MotionBankInterruptWindow(
    string Phase,
    float StartSec,
    float EndSec,
    string? Priority = null,
    string? Policy = null)
{
    /// <summary>True when this window must finish before breaking off (e.g. a hammer strike impact).</summary>
    public bool MustCommit =>
        string.Equals(Policy, InterruptWindow.Finishes, StringComparison.OrdinalIgnoreCase)
        || string.Equals(Priority, InterruptWindow.Finishes, StringComparison.OrdinalIgnoreCase)
        || (string.IsNullOrEmpty(Policy) && string.IsNullOrEmpty(Priority) && string.Equals(Phase, "impact", StringComparison.OrdinalIgnoreCase));

    public InterruptWindow ToInterruptWindow() =>
        new(StartSec, EndSec, MustCommit ? InterruptWindow.Finishes : Policy ?? Priority ?? Phase);
}

public sealed class MotionBankClip
{
    // Contacts closer than this fraction of a cycle merge into one stance phase (flat foot + toe roll-off).
    private const float ContactMergeGap = 0.2f;
    // Shorter stance spans are ignored; spans shorter than WalkStanceMin only carry flat-foot contact, not lift-off.
    private const float MinStanceSpan = 0.2f, WalkStanceMin = 0.5f;
    private const float MaxPlantedSlideMmPerSec = 300f;

    private readonly Part[]? stops;

    internal MotionBankClip(
        string name,
        string packId,
        string glb,
        float durationSec,
        bool loop,
        float strideM,
        MotionBankFootContacts? footContacts,
        IReadOnlyList<MotionBankInterruptWindow> interruptWindows,
        string? hubIn,
        string? hubOut,
        string? stationId,
        IReadOnlyList<string> morphTargets,
        string? auditStatus)
    {
        Name = name;
        PackId = packId;
        Glb = glb;
        DurationSec = durationSec;
        Loop = loop;
        StrideM = strideM;
        FootContacts = footContacts;
        InterruptWindows = interruptWindows;
        HubIn = hubIn;
        HubOut = hubOut;
        StationId = stationId;
        MorphTargets = morphTargets;
        AuditStatus = auditStatus;
        stops = interruptWindows.Count > 0 && durationSec > 0
            ? InterruptWindow.StopsOf(interruptWindows.Select(w => w.ToInterruptWindow()), durationSec)
            : null;
    }

    public string Name { get; }
    public string PackId { get; }
    public string Glb { get; }
    public float DurationSec { get; }
    public bool Loop { get; }
    public float StrideM { get; }
    public MotionBankFootContacts? FootContacts { get; }
    public IReadOnlyList<MotionBankInterruptWindow> InterruptWindows { get; }
    public string? HubIn { get; }
    public string? HubOut { get; }
    public string? StationId { get; }
    public IReadOnlyList<string> MorphTargets { get; }
    public string? AuditStatus { get; }

    /// <summary>Parts of the clip in which it may be interrupted (<see cref="Piece.Stops"/>), or null if interruptible anywhere.</summary>
    public Part[]? Stops => stops;

    /// <summary>
    /// Refines a measured <see cref="Stride"/> using this clip's pre-measured stride length, duration,
    /// and foot-contact intervals from <c>bank.runtime.json</c>. Leaves fields untouched when absent or degenerate.
    /// </summary>
    public Stride ApplyToStride(Stride seen)
    {
        Stride updated = seen;
        if (StrideM > 0.05f) updated = updated with { Far = StrideM };
        if (DurationSec > 0.05f) updated = updated with { Seconds = DurationSec };
        if (FootContacts is null) return updated;
        (float leftLands, float leftLifts) = ResolveStance(FootContacts.Left, updated, 0);
        (float rightLands, float rightLifts) = ResolveStance(FootContacts.Right, updated, 1);
        return updated with { Lands = new(leftLands, rightLands), Lifts = new(leftLifts, rightLifts) };
    }

    private static (float Lands, float Lifts) ResolveStance(IReadOnlyList<MotionBankFootContactSpan> marked, Stride seen, int side)
    {
        MotionBankFootContactSpan[] inOrder = [.. marked.Where(s => s.MaxSlideMmPerSec <= MaxPlantedSlideMmPerSec).OrderBy(s => s.StartNorm)];
        (float from, float to) = (0f, 0f);
        for (int first = 0; first < inOrder.Length; first++)
        {
            (float begins, float ends) = (inOrder[first].StartNorm, inOrder[first].EndNorm);
            for (int next = 1; next < inOrder.Length; next++)
            {
                (MotionBankFootContactSpan other, int round) = (inOrder[(first + next) % inOrder.Length], first + next >= inOrder.Length ? 1 : 0);
                if (other.StartNorm + round - ends > ContactMergeGap) break;
                ends = MathF.Max(ends, other.EndNorm + round);
            }
            if (ends - begins > to - from) (from, to) = (begins, ends);
        }
        return to - from is < MinStanceSpan or >= 1f
            ? (seen.Lands[side], seen.Lifts[side])
            : (from % 1f, to - from < WalkStanceMin ? seen.Lifts[side] : to % 1f);
    }
}

public readonly record struct MotionBankSocket(Vector3 Position, Quaternion Rotation, float Scale)
{
    /// <summary>Transforms this attach-bone-local socket into world space given the attach bone's world pose.</summary>
    public (Vector3 Position, Quaternion Rotation, float Scale) PlaceInWorld(Vector3 bonePosition, Quaternion boneRotation, float boneScale = 1f) =>
        (bonePosition + Vector3.Transform(Position * boneScale, boneRotation),
         Quaternion.Normalize(boneRotation * Rotation),
         Scale * boneScale);
}

public sealed class MotionBankProp
{
    internal MotionBankProp(
        string key,
        string hand,
        string attachBone,
        string? preset,
        string? propGlb,
        string? role,
        MotionBankSocket socket,
        IReadOnlyDictionary<string, Quaternion> fingerQuaternions,
        float fitScore,
        string? weaponRigPath)
    {
        Key = key;
        Hand = hand;
        AttachBone = attachBone;
        Preset = preset;
        PropGlb = propGlb;
        Role = role;
        Socket = socket;
        FingerQuaternions = fingerQuaternions;
        FitScore = fitScore;
        WeaponRigPath = weaponRigPath;
    }

    public string Key { get; }
    public string Hand { get; }
    public string AttachBone { get; }
    public string? Preset { get; }
    public string? PropGlb { get; }
    public string? Role { get; }
    public MotionBankSocket Socket { get; }
    public IReadOnlyDictionary<string, Quaternion> FingerQuaternions { get; }
    public float FitScore { get; }
    public string? WeaponRigPath { get; }
}

public sealed record MotionBankBody(
    string Id,
    string Frame,
    string NearGlb,
    string? FarGlb,
    string License,
    string? Attribution);

public sealed record MotionBankStation(
    string Id,
    string? Label,
    float WorkSurfaceHeightM,
    float SeatHeightM,
    string? HubIn,
    string? HubOut,
    Vector3 StandOrigin,
    IReadOnlyDictionary<string, string> Props);

public sealed record MotionBankLocomotion(string DriveMode, bool PlantFeet);

public sealed record MotionBankActivityMorphs(
    bool CloseEyes,
    bool BlinkLoop,
    IReadOnlyDictionary<string, float> Overrides);

public sealed record MotionBankHandIntent(string Side, string Mode, string? Prop);

public sealed record MotionBankActivity(
    string Id,
    string? Description,
    string Mode,
    string? Clip,
    string? InClip,
    string? LoopClip,
    string? AckClip,
    string? OutClip,
    string? Station,
    IReadOnlyDictionary<string, string> Props,
    string? HubIn,
    string? HubOut,
    float BlendSec,
    MotionBankLocomotion? Locomotion,
    MotionBankActivityMorphs? Morphs,
    IReadOnlyList<MotionBankHandIntent> HandIntents,
    IReadOnlyList<string> Tags)
{
    public bool IsStation => string.Equals(Mode, "station", StringComparison.OrdinalIgnoreCase);
    public bool IsLocomotion => string.Equals(Mode, "locomotion", StringComparison.OrdinalIgnoreCase);
    public bool IsOneShot => string.Equals(Mode, "oneshot", StringComparison.OrdinalIgnoreCase);
}

public sealed record MotionBankFormation(
    Vector2 GiverOffset,
    float GiverYawDeg,
    Vector2 ReceiverOffset,
    float ReceiverYawDeg,
    float LaneSeparationM,
    float PropHeightM);

public sealed record MotionBankInteractionTiming(
    float ContactStartNorm,
    float TransferNorm,
    float ContactEndNorm,
    float SecureSec,
    float TimeoutSec);

public sealed record MotionBankInteractionTolerances(
    float MaxReachShortfallM,
    float StopPosM,
    float StopYawDeg);

public sealed record MotionBankInteraction(
    string Id,
    string? Description,
    string Kind,
    string? Prop,
    string? GiverActivity,
    string? ReceiverActivity,
    string? RefuseActivity,
    MotionBankFormation? Formation,
    MotionBankInteractionTiming? Timing,
    MotionBankInteractionTolerances? Tolerances)
{
    /// <summary>Converts this handoff interaction's timing and separation into a <see cref="Gift"/> for <see cref="Giving"/>.</summary>
    /// <param name="giverClipDurationSec">Duration of <see cref="GiverActivity"/>'s clip in seconds (defaults to 1.6 s if unknown).</param>
    public Gift ToGift(float giverClipDurationSec = 1.6f)
    {
        float duration = giverClipDurationSec > 0.1f ? giverClipDurationSec : 1.6f;
        float transferNorm = Timing is { TransferNorm: > 0.05f and < 0.95f } ? Timing.TransferNorm : 0.45f;
        float reaches = duration * transferNorm;
        float drawsBack = duration * (1f - transferNorm);
        float waits = Timing is { TimeoutSec: > 0 } ? Timing.TimeoutSec : 20f;
        float apart = Formation is { LaneSeparationM: > 0.2f }
            ? Formation.LaneSeparationM
            : Formation is not null
                ? Vector2.Distance(Formation.GiverOffset, Formation.ReceiverOffset)
                : 1.1f;
        return new Gift(reaches, drawsBack, waits, apart > 0.2f ? apart : 1.1f);
    }
}

public sealed record MotionBankProvenance(
    string Asset,
    string Kind,
    string Source,
    string? License,
    string? Attribution);

// ── Source-generated JSON DTOs (zero reflection, AOT-safe) ──────────────────────────────────

internal sealed class RawManifest
{
    public string? Schema { get; set; }
    public string? BankId { get; set; }
    public string? Version { get; set; }
    public string? BuiltAt { get; set; }
    public string? Rig { get; set; }
    public float Fps { get; set; }
    public Dictionary<string, RawFrame>? Frames { get; set; }
    public Dictionary<string, RawBody>? Bodies { get; set; }
    public Dictionary<string, string>? Cast { get; set; }
    public Dictionary<string, RawStation>? Stations { get; set; }
    public Dictionary<string, RawActivity>? Activities { get; set; }
    public Dictionary<string, RawInteraction>? Interactions { get; set; }
    public RawProvenance[]? Provenance { get; set; }
}

internal sealed class RawFrame
{
    public string? RigSignature { get; set; }
    public string? ReferenceGlb { get; set; }
    public float HeightM { get; set; }
    public RawClipPack[]? ClipPacks { get; set; }
    public Dictionary<string, RawClip>? Clips { get; set; }
    public Dictionary<string, RawProp>? Props { get; set; }
}

internal sealed class RawClipPack
{
    public string? PackId { get; set; }
    public string? Glb { get; set; }
    public string? Marks { get; set; }
    public string? License { get; set; }
    public string[]? Clips { get; set; }
}

internal sealed class RawClip
{
    public string? PackId { get; set; }
    public string? Glb { get; set; }
    public float DurationSec { get; set; }
    public bool Loop { get; set; }
    public float StrideM { get; set; }
    public RawFootContacts? FootContacts { get; set; }
    public RawInterruptWindow[]? InterruptWindows { get; set; }
    public string? HubIn { get; set; }
    public string? HubOut { get; set; }
    public string? StationId { get; set; }
    public string[]? MorphTargets { get; set; }
    public string? AuditStatus { get; set; }
}

internal sealed class RawFootContacts
{
    public RawFootContactSpan[]? Left { get; set; }
    public RawFootContactSpan[]? Right { get; set; }
}

internal sealed class RawFootContactSpan
{
    public float StartSec { get; set; }
    public float EndSec { get; set; }
    public float StartNorm { get; set; }
    public float EndNorm { get; set; }
    public string? Zone { get; set; }
    public float MaxSlideMmPerSec { get; set; }
}

internal sealed class RawInterruptWindow
{
    public string? Phase { get; set; }
    public float StartSec { get; set; }
    public float EndSec { get; set; }
    public string? Priority { get; set; }
    public string? Policy { get; set; }
}

internal sealed class RawProp
{
    public string? Hand { get; set; }
    public string? AttachBone { get; set; }
    public string? Preset { get; set; }
    public string? PropGlb { get; set; }
    public string? Role { get; set; }
    public RawSocket? Socket { get; set; }
    public Dictionary<string, float[]>? FingerQuaternions { get; set; }
    public float FitScore { get; set; }
    public string? WeaponRigPath { get; set; }
}

internal sealed class RawSocket
{
    public float[]? Position { get; set; }
    public float[]? Rotation { get; set; }
    public float Scale { get; set; } = 1f;
}

internal sealed class RawBody
{
    public string? Frame { get; set; }
    public string? NearGlb { get; set; }
    public string? FarGlb { get; set; }
    public string? License { get; set; }
    public string? Attribution { get; set; }
}

internal sealed class RawStation
{
    public string? Id { get; set; }
    public string? Label { get; set; }
    public float WorkSurfaceHeightM { get; set; }
    public float SeatHeightM { get; set; }
    public string? HubIn { get; set; }
    public string? HubOut { get; set; }
    public float[]? StandOrigin { get; set; }
    public Dictionary<string, string>? Props { get; set; }
}

internal sealed class RawActivity
{
    public string? Description { get; set; }
    public string? Mode { get; set; }
    public string? Clip { get; set; }
    public string? InClip { get; set; }
    public string? LoopClip { get; set; }
    public string? AckClip { get; set; }
    public string? OutClip { get; set; }
    public string? Station { get; set; }
    public Dictionary<string, string>? Props { get; set; }
    public string? HubIn { get; set; }
    public string? HubOut { get; set; }
    public float BlendSec { get; set; }
    public RawLocomotion? Locomotion { get; set; }
    public RawActivityMorphs? Morphs { get; set; }
    public RawHandIntent[]? HandIntents { get; set; }
    public string[]? Tags { get; set; }
}

internal sealed class RawLocomotion
{
    public string? DriveMode { get; set; }
    public bool PlantFeet { get; set; }
}

internal sealed class RawActivityMorphs
{
    public bool CloseEyes { get; set; }
    public bool BlinkLoop { get; set; }
    public Dictionary<string, float>? Overrides { get; set; }
}

internal sealed class RawHandIntent
{
    public string? Side { get; set; }
    public string? Mode { get; set; }
    public string? Prop { get; set; }
}

internal sealed class RawInteraction
{
    public string? Description { get; set; }
    public string? Kind { get; set; }
    public string? Prop { get; set; }
    public string? GiverActivity { get; set; }
    public string? ReceiverActivity { get; set; }
    public string? RefuseActivity { get; set; }
    public RawFormation? Formation { get; set; }
    public RawInteractionTiming? Timing { get; set; }
    public RawInteractionTolerances? Tolerances { get; set; }
}

internal sealed class RawFormation
{
    public float[]? GiverOffset { get; set; }
    public float GiverYawDeg { get; set; }
    public float[]? ReceiverOffset { get; set; }
    public float ReceiverYawDeg { get; set; }
    public float LaneSeparationM { get; set; }
    public float PropHeightM { get; set; }
}

internal sealed class RawInteractionTiming
{
    public float ContactStartNorm { get; set; }
    public float TransferNorm { get; set; }
    public float ContactEndNorm { get; set; }
    public float SecureSec { get; set; }
    public float TimeoutSec { get; set; }
}

internal sealed class RawInteractionTolerances
{
    public float MaxReachShortfallM { get; set; }
    public float StopPosM { get; set; }
    public float StopYawDeg { get; set; }
}

internal sealed class RawProvenance
{
    public string? Asset { get; set; }
    public string? Kind { get; set; }
    public string? Source { get; set; }
    public string? License { get; set; }
    public string? Attribution { get; set; }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(RawManifest))]
internal sealed partial class MotionBankJsonContext : JsonSerializerContext;
