using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Footwork;
using RustyWorlds.Motion;
using RustyWorlds.Settling;

namespace RustyWorlds.Presentation;

/// <summary>
/// Loads and caches the Engine resources declared in a <c>bank.runtime.json</c> (<see cref="MotionBankManifest"/>):
/// one shared set of clip-pack <see cref="RenderResource"/> handles per skeleton frame, near/far animated meshes per body,
/// pre-indexed clip handles, canonical <c>ue5-core-82</c> joint &amp; twist maps, canonical face morph indices,
/// and pre-compiled zero-allocation prop finger overrides.
/// </summary>
public sealed class MotionBank : IDisposable
{
    private readonly IEngineContext engine;
    private readonly string contentPrefix;
    private readonly string producer;
    private readonly Dictionary<string, RenderResource> clipPacksByPath = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MotionBankLoadedBody> bodies = new(StringComparer.Ordinal);
    private bool disposed;

    public MotionBank(
        IEngineContext engine,
        MotionBankManifest manifest,
        string contentPrefix = "",
        string producer = "studio motion build-bank")
    {
        this.engine = engine ?? throw new ArgumentNullException(nameof(engine));
        Manifest = manifest ?? throw new ArgumentNullException(nameof(manifest));
        this.contentPrefix = contentPrefix ?? "";
        this.producer = string.IsNullOrWhiteSpace(producer) ? "studio motion build-bank" : producer;
    }

    public MotionBankManifest Manifest { get; }

    /// <summary>
    /// Opens a <c>bank.runtime.json</c> directly from the Engine's content service.
    /// Relative asset paths inside the manifest resolve under the manifest's directory unless <paramref name="contentPrefix"/> is given.
    /// </summary>
    public static MotionBank Open(
        IEngineContext engine,
        string manifestContentPath,
        string? contentPrefix = null,
        string producer = "studio motion build-bank")
    {
        ArgumentNullException.ThrowIfNull(engine);
        if (string.IsNullOrWhiteSpace(manifestContentPath))
            throw new ArgumentException("Manifest content path is required.", nameof(manifestContentPath));

        string normalized = manifestContentPath.Replace('\\', '/').TrimStart('/');
        using ContentReference reference = engine.Content.OpenReference(new(normalized));
        byte[] bytes = ReadAllContentBytes(engine.Content, reference);
        MotionBankManifest manifest = MotionBankManifest.Parse(bytes);

        string prefix = contentPrefix ?? ParentDirectory(normalized);
        return new MotionBank(engine, manifest, prefix, producer);
    }

    private static byte[] ReadAllContentBytes(IContentService content, ContentReference reference)
    {
        const uint ChunkSize = 1024 * 1024;
        using MemoryStream buffer = new();
        ulong offset = 0;
        while (true)
        {
            ReadOnlyMemory<byte> slice = content.ReadBytes(new(reference, offset, ChunkSize));
            if (slice.IsEmpty) break;
            buffer.Write(slice.Span);
            offset += (ulong)slice.Length;
            if ((uint)slice.Length < ChunkSize) break;
        }
        return buffer.ToArray();
    }

    /// <summary>Opens (or returns the cached) near/far body resources for a cast role or body id.</summary>
    public MotionBankLoadedBody OpenCast(string castOrBodyId, bool loadFar = true) =>
        OpenBody(Manifest.ResolveBodyId(castOrBodyId), loadFar);

    /// <summary>Opens (or returns the cached) near/far body resources and associates every clip pack of its skeleton frame.</summary>
    public MotionBankLoadedBody OpenBody(string bodyId, bool loadFar = true)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (bodies.TryGetValue(bodyId, out MotionBankLoadedBody? cached)) return cached;

        MotionBankBody bodySpec = Manifest.Body(bodyId);
        MotionBankFrame frameSpec = Manifest.Frame(bodySpec.Frame);
        (MotionBankClipPack Spec, RenderResource Resource)[] framePacks = OpenFramePacks(frameSpec);

        MotionBankBodyLevel near = OpenLevel(bodySpec.NearGlb, frameSpec, framePacks);
        MotionBankBodyLevel? far = loadFar && !string.IsNullOrWhiteSpace(bodySpec.FarGlb)
            ? OpenLevel(bodySpec.FarGlb, frameSpec, framePacks)
            : null;

        MotionBankLoadedBody loaded = new(engine, Manifest, bodySpec, frameSpec, near, far);
        bodies.Add(bodyId, loaded);
        return loaded;
    }

    private (MotionBankClipPack Spec, RenderResource Resource)[] OpenFramePacks(MotionBankFrame frameSpec)
    {
        (MotionBankClipPack, RenderResource)[] opened = new (MotionBankClipPack, RenderResource)[frameSpec.ClipPacks.Count];
        for (int i = 0; i < frameSpec.ClipPacks.Count; i++)
        {
            MotionBankClipPack packSpec = frameSpec.ClipPacks[i];
            string path = MotionBankManifest.ResolveContentPath(packSpec.Glb, contentPrefix);
            if (!clipPacksByPath.TryGetValue(path, out RenderResource? pack))
            {
                using ContentReference reference = engine.Content.OpenReference(new(path));
                pack = engine.Animation.OpenAnimationClipPackFromContent(new(reference));
                clipPacksByPath.Add(path, pack);
            }
            opened[i] = (packSpec, pack);
        }
        return opened;
    }

    private MotionBankBodyLevel OpenLevel(
        string glbRelativePath,
        MotionBankFrame frameSpec,
        (MotionBankClipPack Spec, RenderResource Resource)[] framePacks)
    {
        string path = MotionBankManifest.ResolveContentPath(glbRelativePath, contentPrefix);
        using ContentReference modelRef = engine.Content.OpenReference(new(path));
        RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(modelRef));
        Appearance? appearance = null;
        try
        {
            for (int i = 0; i < framePacks.Length; i++)
            {
                (MotionBankClipPack packSpec, RenderResource pack) = framePacks[i];
                engine.Animation.AssociateAnimationClipPack(new(mesh, pack, producer, packSpec.License));
            }
            appearance = engine.Animation.CreateAnimatedMeshAppearance(new(mesh));

            ReadOnlySpan<AnimationClipInfo> engineClips = engine.Animation.ReadClips(mesh).Span;
            Dictionary<string, MotionBankLoadedClip> clips = new(engineClips.Length, StringComparer.Ordinal);
            for (uint i = 0; i < engineClips.Length; i++)
            {
                AnimationClipInfo info = engineClips[(int)i];
                frameSpec.TryGetClip(info.Id, out MotionBankClip? meta);
                clips[info.Id] = new MotionBankLoadedClip(i, info.Id, info.DurationSeconds, meta);
            }

            AnimationJointInfo[] joints = engine.Animation.ReadJoints(mesh).ToArray();
            Dictionary<string, uint> jointIndex = new(joints.Length, StringComparer.Ordinal);
            for (uint i = 0; i < joints.Length; i++) jointIndex[joints[i].Id] = i;

            JointPose[] restPose = engine.Animation.SampleModelJointPose(
                AnimationModelPoseSampleRequest.OfClip(mesh, "", 0, new(default, Quaternion.Identity, Vector3.One)),
                new JointPose[joints.Length]).ToArray();

            AnimationMorphTarget[] morphs = engine.Animation.ReadMorphTargets(mesh).ToArray();
            MotionBankRigMap rig = MotionBankRigMap.Build(joints, jointIndex, restPose, morphs);

            Dictionary<string, MotionBankBoundProp> props = new(frameSpec.Props.Count, StringComparer.Ordinal);
            foreach ((string key, MotionBankProp prop) in frameSpec.Props)
            {
                if (!jointIndex.TryGetValue(prop.AttachBone, out uint attachJoint)) continue;
                List<JointOverride> overrides = new(prop.FingerQuaternions.Count);
                foreach ((string fingerBone, Quaternion localRot) in prop.FingerQuaternions)
                {
                    if (!jointIndex.TryGetValue(fingerBone, out uint fingerIdx)) continue;
                    overrides.Add(new JointOverride(
                        fingerIdx,
                        PoseSpace.Local,
                        Additive: false,
                        OverrideRotation: true,
                        Rotation: localRot,
                        OverrideTranslation: false,
                        Translation: Vector3.Zero,
                        OverrideScale: false,
                        Scale: 1f,
                        Weight: 1f));
                }
                props[key] = new MotionBankBoundProp(prop, attachJoint, [.. overrides]);
            }

            return new MotionBankBodyLevel(mesh, appearance, joints, jointIndex, rig, clips, props, Manifest);
        }
        catch
        {
            appearance?.Dispose();
            mesh.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (MotionBankLoadedBody body in bodies.Values) body.Dispose();
        bodies.Clear();
        foreach (RenderResource pack in clipPacksByPath.Values) pack.Dispose();
        clipPacksByPath.Clear();
    }

    private static string ParentDirectory(string normalizedPath)
    {
        int slash = normalizedPath.LastIndexOf('/');
        return slash > 0 ? normalizedPath[..slash] : "";
    }
}

/// <summary>One opened body from a <see cref="MotionBank"/>: its near mesh, optional far LOD mesh, and cached <see cref="PlantedLegs"/>.</summary>
public sealed class MotionBankLoadedBody : IDisposable
{
    private readonly IEngineContext engine;
    private readonly MotionBankManifest manifest;
    private readonly Dictionary<(string Stand, string Walk), (PlantedLegs Legs, Stride Stride)> plantedCache = new();

    internal MotionBankLoadedBody(
        IEngineContext engine,
        MotionBankManifest manifest,
        MotionBankBody body,
        MotionBankFrame frame,
        MotionBankBodyLevel near,
        MotionBankBodyLevel? far)
    {
        this.engine = engine;
        this.manifest = manifest;
        Body = body;
        Frame = frame;
        Near = near;
        Far = far;
    }

    public string BodyId => Body.Id;
    public string FrameId => Frame.Id;
    public MotionBankBody Body { get; }
    public MotionBankFrame Frame { get; }
    public MotionBankBodyLevel Near { get; }
    public MotionBankBodyLevel? Far { get; }

    /// <summary>
    /// Builds (or returns cached) <see cref="PlantedLegs"/> and bank-refined <see cref="Stride"/> for this body.
    /// Accepts either domain activity ids (e.g. <c>"stand"</c>, <c>"walk"</c>) or direct clip names.
    /// </summary>
    public (PlantedLegs Legs, Stride Stride) PlantedLegsOf(string standActivityOrClip = "stand", string walkActivityOrClip = "walk")
    {
        string standClip = ResolveClipName(standActivityOrClip);
        string walkClip = ResolveClipName(walkActivityOrClip);
        (string, string) key = (standClip, walkClip);
        if (plantedCache.TryGetValue(key, out (PlantedLegs Legs, Stride Stride) cached)) return cached;

        PlantedLegs legs = PlantedLegs.Of(engine.Animation, Near.Mesh, Near.Rig.LeftLeg, Near.Rig.RightLeg, standClip, walkClip);
        Stride stride = Frame.TryGetClip(walkClip, out MotionBankClip? walkMeta)
            ? walkMeta.ApplyToStride(legs.Stride)
            : legs.Stride;
        (PlantedLegs, Stride) result = (legs, stride);
        plantedCache.Add(key, result);
        return result;
    }

    private string ResolveClipName(string activityOrClip)
    {
        if (manifest.TryGetActivity(activityOrClip, out MotionBankActivity? activity))
        {
            string? clip = activity.Clip ?? activity.LoopClip;
            if (!string.IsNullOrEmpty(clip)) return clip;
        }
        return activityOrClip;
    }

    internal void Dispose()
    {
        Near.Dispose();
        Far?.Dispose();
    }

    void IDisposable.Dispose() => Dispose();
}

/// <summary>One opened mesh LOD (near or far) of a <see cref="MotionBankLoadedBody"/>.</summary>
public sealed class MotionBankBodyLevel
{
    private readonly AnimationJointInfo[] joints;
    private readonly Dictionary<string, uint> jointIndex;
    private readonly Dictionary<string, MotionBankLoadedClip> clips;
    private readonly Dictionary<string, MotionBankBoundProp> props;
    private readonly MotionBankManifest manifest;

    internal MotionBankBodyLevel(
        RenderResource mesh,
        Appearance appearance,
        AnimationJointInfo[] joints,
        Dictionary<string, uint> jointIndex,
        MotionBankRigMap rig,
        Dictionary<string, MotionBankLoadedClip> clips,
        Dictionary<string, MotionBankBoundProp> props,
        MotionBankManifest manifest)
    {
        Mesh = mesh;
        Appearance = appearance;
        this.joints = joints;
        this.jointIndex = jointIndex;
        Rig = rig;
        this.clips = clips;
        this.props = props;
        this.manifest = manifest;
    }

    public RenderResource Mesh { get; }
    public Appearance Appearance { get; }
    public ReadOnlyMemory<AnimationJointInfo> Joints => joints;
    public MotionBankRigMap Rig { get; }
    public IReadOnlyDictionary<string, MotionBankLoadedClip> Clips => clips;
    public IReadOnlyDictionary<string, MotionBankBoundProp> Props => props;

    public bool TryJoint(string name, out uint index) => jointIndex.TryGetValue(name, out index);
    public bool TryGetClip(string clipName, out MotionBankLoadedClip clip) => clips.TryGetValue(clipName, out clip);
    public bool TryGetProp(string propKey, out MotionBankBoundProp prop) => props.TryGetValue(propKey, out prop!);

    /// <summary>Resolves a domain activity's primary clip (either <c>clip</c> or <c>loopClip</c>).</summary>
    public bool TryGetActivityClip(string activityId, out MotionBankLoadedClip clip)
    {
        clip = default;
        if (!manifest.TryGetActivity(activityId, out MotionBankActivity? activity)) return false;
        string? name = activity.Clip ?? activity.LoopClip;
        return !string.IsNullOrEmpty(name) && clips.TryGetValue(name, out clip);
    }

    /// <summary>Resolves a station activity's lifecycle clips (<c>inClip</c>, <c>loopClip</c>, <c>ackClip</c>, <c>outClip</c>).</summary>
    public bool TryGetStationClips(string activityId, out MotionBankStationClips stationClips)
    {
        stationClips = default;
        if (!manifest.TryGetActivity(activityId, out MotionBankActivity? activity)) return false;
        MotionBankLoadedClip? Lookup(string? name) =>
            !string.IsNullOrEmpty(name) && clips.TryGetValue(name, out MotionBankLoadedClip found) ? found : null;

        MotionBankLoadedClip? loop = Lookup(activity.LoopClip ?? activity.Clip);
        if (loop is null) return false;
        stationClips = new MotionBankStationClips(Lookup(activity.InClip), loop.Value, Lookup(activity.AckClip), Lookup(activity.OutClip));
        return true;
    }

    /// <summary>Builds a <see cref="Piece"/> for <see cref="Repertoire"/> using this clip's exact duration and interrupt windows.</summary>
    public Piece BuildPiece(int moveId, string clipName, float often = 1f, int least = 1, int most = 1)
    {
        if (!clips.TryGetValue(clipName, out MotionBankLoadedClip clip))
            throw new KeyNotFoundException($"Clip '{clipName}' was not loaded on mesh.");
        return new Piece(moveId, clip.DurationSeconds, often, least, most) { Stops = clip.Meta?.Stops };
    }

    internal void Dispose()
    {
        Appearance.Dispose();
        Mesh.Dispose();
    }
}

public readonly record struct MotionBankLoadedClip(
    uint ClipIndex,
    string Name,
    float DurationSeconds,
    MotionBankClip? Meta);

public readonly record struct MotionBankStationClips(
    MotionBankLoadedClip? In,
    MotionBankLoadedClip Loop,
    MotionBankLoadedClip? Ack,
    MotionBankLoadedClip? Out);

/// <summary>Pre-bound prop socket &amp; finger overrides for a specific skeleton; zero allocations on render steps.</summary>
public sealed class MotionBankBoundProp
{
    private readonly JointOverride[] fingerOverrides;

    internal MotionBankBoundProp(MotionBankProp spec, uint attachJoint, JointOverride[] fingerOverrides)
    {
        Spec = spec;
        AttachJoint = attachJoint;
        this.fingerOverrides = fingerOverrides;
    }

    public MotionBankProp Spec { get; }
    public uint AttachJoint { get; }
    public ReadOnlySpan<JointOverride> FingerOverrides => fingerOverrides;
    public int FingerCount => fingerOverrides.Length;

    /// <summary>Computes the prop's world placement from the sampled pose of <see cref="AttachJoint"/>.</summary>
    public (Vector3 Position, Quaternion Rotation, float Scale) PlaceInWorld(in JointPose attachBonePose) =>
        Spec.Socket.PlaceInWorld(attachBonePose.World.Translation, attachBonePose.World.Rotation, attachBonePose.World.Scale.X);

    /// <summary>Copies this prop's finger grip overrides into <paramref name="destination"/> with the given blend weight, returning how many were written.</summary>
    public int CopyFingerOverrides(Span<JointOverride> destination, float weight = 1f)
    {
        int count = Math.Min(fingerOverrides.Length, destination.Length);
        if (MathF.Abs(weight - 1f) < 1e-6f)
        {
            fingerOverrides.AsSpan(0, count).CopyTo(destination);
            return count;
        }
        for (int i = 0; i < count; i++)
            destination[i] = fingerOverrides[i] with { Weight = weight };
        return count;
    }
}

/// <summary>One arm's resolved IK &amp; forearm twist topology (auto-computes geometric twist shares for both UE5 and legacy layouts).</summary>
public readonly record struct MotionBankArm(
    uint Upper,
    uint Lower,
    uint Hand,
    float ReachLength,
    JointTwist? Twist01,
    JointTwist? Twist02)
{
    /// <summary>Writes this arm's available forearm twists into <paramref name="destination"/>, returning how many were written.</summary>
    public int CopyTwists(Span<JointTwist> destination)
    {
        int written = 0;
        if (Twist01 is { } first && written < destination.Length) destination[written++] = first;
        if (Twist02 is { } second && written < destination.Length) destination[written++] = second;
        return written;
    }
}

/// <summary>Canonical 8 <c>humanoid-v2</c> facial morph target indices on an animated mesh.</summary>
public readonly record struct MotionBankFaceMorphs(
    int BlinkLeft,
    int BlinkRight,
    int MouthOpen,
    int MouthOh,
    int MouthSmile,
    int MouthFrown,
    int BrowUp,
    int BrowFurrow,
    int Count)
{
    public bool HasBlinkAndSpeech => BlinkLeft >= 0 && BlinkRight >= 0 && MouthOpen >= 0 && MouthOh >= 0;

    /// <summary>Writes <see cref="Face"/> blink &amp; speech weights into a caller-owned buffer for <c>IAnimationService.SetMorphWeights</c>.</summary>
    public void Write(in Face face, Span<float> weights)
    {
        if (Count <= 0 || weights.Length < Count) return;
        weights[..Count].Clear();
        if (BlinkLeft >= 0) weights[BlinkLeft] = face.Shut;
        if (BlinkRight >= 0) weights[BlinkRight] = face.Shut;
        if (MouthOpen >= 0) weights[MouthOpen] = face.Open;
        if (MouthOh >= 0) weights[MouthOh] = face.Round;
    }
}

/// <summary>Resolved canonical <c>ue5-core-82</c> (and <c>mpfb-123</c>-compatible) joint &amp; morph topology for a loaded mesh.</summary>
public sealed class MotionBankRigMap
{
    private readonly AnimationJointWeight[] upperBodyWeights;
    private readonly AnimationJointWeight[] lowerBodyWeights;
    private readonly AnimationJointWeight[] headWeights;

    private MotionBankRigMap(
        uint? pelvis,
        uint? spine01,
        uint? spine02,
        uint? neck01,
        uint? head,
        uint? eyeLeft,
        uint? eyeRight,
        MotionBankArm? leftArm,
        MotionBankArm? rightArm,
        LegNames leftLeg,
        LegNames rightLeg,
        MotionBankFaceMorphs face,
        AnimationJointWeight[] upperBodyWeights,
        AnimationJointWeight[] lowerBodyWeights,
        AnimationJointWeight[] headWeights)
    {
        Pelvis = pelvis;
        Spine01 = spine01;
        Spine02 = spine02;
        Neck01 = neck01;
        Head = head;
        EyeLeft = eyeLeft;
        EyeRight = eyeRight;
        LeftArm = leftArm;
        RightArm = rightArm;
        LeftLeg = leftLeg;
        RightLeg = rightLeg;
        Face = face;
        this.upperBodyWeights = upperBodyWeights;
        this.lowerBodyWeights = lowerBodyWeights;
        this.headWeights = headWeights;
    }

    public uint? Pelvis { get; }
    public uint? Spine01 { get; }
    public uint? Spine02 { get; }
    public uint? Neck01 { get; }
    public uint? Head { get; }
    public uint? EyeLeft { get; }
    public uint? EyeRight { get; }
    public MotionBankArm? LeftArm { get; }
    public MotionBankArm? RightArm { get; }
    public LegNames LeftLeg { get; }
    public LegNames RightLeg { get; }
    public MotionBankFaceMorphs Face { get; }

    public ReadOnlyMemory<AnimationJointWeight> UpperBodyWeights => upperBodyWeights;
    public ReadOnlyMemory<AnimationJointWeight> LowerBodyWeights => lowerBodyWeights;
    public ReadOnlyMemory<AnimationJointWeight> HeadWeights => headWeights;

    internal static MotionBankRigMap Build(
        AnimationJointInfo[] joints,
        Dictionary<string, uint> index,
        JointPose[] rest,
        AnimationMorphTarget[] morphs)
    {
        uint? Find(params string[] candidates)
        {
            foreach (string name in candidates)
                if (index.TryGetValue(name, out uint hit)) return hit;
            return null;
        }

        bool Under(uint joint, uint ancestor)
        {
            while (joint != ancestor && joint != uint.MaxValue) joint = joints[joint].Parent;
            return joint == ancestor;
        }

        AnimationJointWeight[] Mask(Func<uint, bool> include)
        {
            List<AnimationJointWeight> list = [];
            for (uint i = 0; i < joints.Length; i++)
                if (include(i)) list.Add(new AnimationJointWeight(i, 1f));
            return [.. list];
        }

        MotionBankArm? BuildArm(string side)
        {
            if (Find($"upperarm_{side}") is not { } upper
                || Find($"lowerarm_{side}") is not { } lower
                || Find($"hand_{side}") is not { } hand)
                return null;

            Vector3 shoulder = rest[upper].Model.Translation;
            Vector3 elbow = rest[lower].Model.Translation;
            Vector3 forearm = rest[hand].Model.Translation - elbow;
            float forearmLenSq = forearm.LengthSquared();
            float reach = Vector3.Distance(shoulder, elbow) + forearm.Length();

            JointTwist? Twist(string name)
            {
                if (!index.TryGetValue(name, out uint twistIdx)) return null;
                float share = forearmLenSq > 1e-8f
                    ? Math.Clamp(Vector3.Dot(rest[twistIdx].Model.Translation - elbow, forearm) / forearmLenSq, 0f, 1f)
                    : 0.5f;
                return new JointTwist(twistIdx, lower, hand, share);
            }

            return new MotionBankArm(upper, lower, hand, reach, Twist($"lowerarm_twist_01_{side}"), Twist($"lowerarm_twist_02_{side}"));
        }

        int MorphIndex(params string[] candidates)
        {
            foreach (string name in candidates)
            {
                for (int i = 0; i < morphs.Length; i++)
                    if (string.Equals(morphs[i].Name, name, StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        uint? pelvis = Find("pelvis");
        uint? spine01 = Find("spine_01");
        uint? spine02 = Find("spine_02");
        uint? neck01 = Find("neck_01");
        uint? head = Find("head");

        AnimationJointWeight[] upper = spine02 is { } ribs ? Mask(j => Under(j, ribs)) : [];
        AnimationJointWeight[] lower = pelvis is { } p && spine01 is { } s1 ? Mask(j => Under(j, p) && !Under(j, s1)) : [];
        AnimationJointWeight[] heads = neck01 is { } n ? Mask(j => Under(j, n)) : [];

        MotionBankFaceMorphs face = new(
            MorphIndex("blink_L", "blink_l"),
            MorphIndex("blink_R", "blink_r"),
            MorphIndex("mouth_open"),
            MorphIndex("mouth_oh"),
            MorphIndex("mouth_smile"),
            MorphIndex("mouth_frown"),
            MorphIndex("brow_up"),
            MorphIndex("brow_furrow"),
            morphs.Length);

        return new MotionBankRigMap(
            pelvis,
            spine01,
            spine02,
            neck01,
            head,
            Find("eye_l", "eye.L"),
            Find("eye_r", "eye.R"),
            BuildArm("l"),
            BuildArm("r"),
            new LegNames("thigh_l", "calf_l", "foot_l", "ball_l"),
            new LegNames("thigh_r", "calf_r", "foot_r", "ball_r"),
            face,
            upper,
            lower,
            heads);
    }
}
