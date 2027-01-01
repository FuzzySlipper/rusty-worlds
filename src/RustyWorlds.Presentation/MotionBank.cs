using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Footwork;
using RustyWorlds.Motion;
using RustyWorlds.Settling;

namespace RustyWorlds.Presentation;

/// <summary>
/// Loads and caches the Engine resources declared in a <c>bank.runtime.json</c> (<see cref="MotionBankManifest"/>):
/// one shared set of clip-pack <see cref="RenderResource"/> handles per skeleton frame, single-mesh or multi-part
/// near/far animated meshes per body, pre-indexed clip handles, rig-agnostic joint &amp; twist maps (defaulting to
/// canonical <c>ue5-core-82</c>), unified cross-part morph maps, and pre-compiled zero-allocation prop finger overrides.
/// </summary>
public sealed class MotionBank : IDisposable
{
    private readonly record struct PartCacheKey(string FrameId, string ResolvedPath, bool BindByJointNames);

    private readonly IEngineContext engine;
    private readonly string contentPrefix;
    private readonly string producer;
    private readonly Dictionary<string, RenderResource> clipPacksByPath = new(StringComparer.Ordinal);
    private readonly Dictionary<PartCacheKey, OpenedPartMesh> openedParts = new();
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

    /// <summary>Opens (or returns the cached) near/far body resources (single-GLB or multi-part) and associates every clip pack of its skeleton frame.</summary>
    public MotionBankLoadedBody OpenBody(string bodyId, bool loadFar = true)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (bodies.TryGetValue(bodyId, out MotionBankLoadedBody? cached)) return cached;

        MotionBankBody bodySpec = Manifest.Body(bodyId);
        MotionBankFrame frameSpec = Manifest.Frame(bodySpec.Frame);
        (MotionBankClipPack Spec, RenderResource Resource)[] framePacks = OpenFramePacks(frameSpec);

        MotionBankBodyLevel near = BuildLevel(bodySpec.NearParts, bodySpec.PrimaryNearPartIndex, frameSpec, framePacks, boneMapOverride: null);
        MotionBankBodyLevel? far = loadFar && bodySpec.FarParts.Count > 0
            ? BuildLevel(bodySpec.FarParts, bodySpec.PrimaryFarPartIndex, frameSpec, framePacks, boneMapOverride: null)
            : null;

        MotionBankLoadedBody loaded = new(engine, Manifest, bodySpec, frameSpec, near, far);
        bodies.Add(bodyId, loaded);
        return loaded;
    }

    /// <summary>
    /// Opens and composes a multi-part skinned assembly sharing one frame's clip packs (e.g. a procedural resident
    /// built from head, hair, garment, hat and beard parts, or a wardrobe Parahuman). Underlying part meshes and
    /// clip-pack associations are cached by <c>(frameId, glbPath, bindByJointNames)</c> across assemblies.
    /// </summary>
    public MotionBankBodyLevel OpenAssembly(
        string frameId,
        ReadOnlySpan<MotionBankBodyPart> parts,
        int primaryPartIndex = 0,
        MotionBankBoneMap? boneMapOverride = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (parts.IsEmpty) throw new ArgumentException("At least one body part is required.", nameof(parts));
        if ((uint)primaryPartIndex >= (uint)parts.Length)
            throw new ArgumentOutOfRangeException(nameof(primaryPartIndex));

        MotionBankFrame frameSpec = Manifest.Frame(frameId);
        (MotionBankClipPack Spec, RenderResource Resource)[] framePacks = OpenFramePacks(frameSpec);
        MotionBankBodyPart[] copy = parts.ToArray();
        return BuildLevel(copy, primaryPartIndex, frameSpec, framePacks, boneMapOverride);
    }

    /// <summary>
    /// Opens (or returns the cached) dynamically assembled multi-part body under <paramref name="bodyId"/> on
    /// <paramref name="frameId"/>, without requiring it to be pre-listed in <c>manifest.Bodies</c>.
    /// </summary>
    public MotionBankLoadedBody OpenAssembledBody(
        string bodyId,
        string frameId,
        ReadOnlySpan<MotionBankBodyPart> nearParts,
        ReadOnlySpan<MotionBankBodyPart> farParts = default,
        int primaryNearPartIndex = 0,
        int primaryFarPartIndex = 0,
        MotionBankBoneMap? boneMapOverride = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (string.IsNullOrWhiteSpace(bodyId)) throw new ArgumentException("Body id is required.", nameof(bodyId));
        if (bodies.TryGetValue(bodyId, out MotionBankLoadedBody? cached)) return cached;
        if (nearParts.IsEmpty) throw new ArgumentException("At least one near part is required.", nameof(nearParts));
        if ((uint)primaryNearPartIndex >= (uint)nearParts.Length)
            throw new ArgumentOutOfRangeException(nameof(primaryNearPartIndex));
        if (!farParts.IsEmpty && (uint)primaryFarPartIndex >= (uint)farParts.Length)
            throw new ArgumentOutOfRangeException(nameof(primaryFarPartIndex));

        MotionBankFrame frameSpec = Manifest.Frame(frameId);
        (MotionBankClipPack Spec, RenderResource Resource)[] framePacks = OpenFramePacks(frameSpec);
        MotionBankBodyPart[] nearCopy = nearParts.ToArray();
        MotionBankBodyPart[] farCopy = farParts.IsEmpty ? [] : farParts.ToArray();

        MotionBankBodyLevel near = BuildLevel(nearCopy, primaryNearPartIndex, frameSpec, framePacks, boneMapOverride);
        MotionBankBodyLevel? far = farCopy.Length > 0
            ? BuildLevel(farCopy, primaryFarPartIndex, frameSpec, framePacks, boneMapOverride)
            : null;

        MotionBankBody bodySpec = new(
            bodyId,
            frameId,
            nearCopy[primaryNearPartIndex].Glb,
            farCopy.Length > 0 ? farCopy[primaryFarPartIndex].Glb : null,
            nearCopy[primaryNearPartIndex].License,
            nearCopy[primaryNearPartIndex].Attribution)
        {
            NearParts = nearCopy,
            FarParts = farCopy,
            PrimaryNearPartIndex = primaryNearPartIndex,
            PrimaryFarPartIndex = primaryFarPartIndex,
        };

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

    private OpenedPartMesh OpenOrGetPartMesh(
        MotionBankBodyPart partSpec,
        MotionBankFrame frameSpec,
        (MotionBankClipPack Spec, RenderResource Resource)[] framePacks)
    {
        string path = MotionBankManifest.ResolveContentPath(partSpec.Glb, contentPrefix);
        bool bindByNames = partSpec.BindByJointNames || frameSpec.BindByJointNames;
        PartCacheKey key = new(frameSpec.Id, path, bindByNames);
        if (openedParts.TryGetValue(key, out OpenedPartMesh? cached)) return cached;

        using ContentReference modelRef = engine.Content.OpenReference(new(path));
        RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(modelRef));
        Appearance? appearance = null;
        try
        {
            for (int i = 0; i < framePacks.Length; i++)
            {
                (MotionBankClipPack packSpec, RenderResource pack) = framePacks[i];
                AnimationClipPackAssociationRequest request = new(mesh, pack, producer, packSpec.License);
                if (bindByNames || packSpec.BindByJointNames)
                    engine.Animation.AssociateAnimationClipPackByJointNames(request);
                else
                    engine.Animation.AssociateAnimationClipPack(request);
            }
            appearance = engine.Animation.CreateAnimatedMeshAppearance(new(mesh));

            ReadOnlySpan<AnimationClipInfo> engineClips = engine.Animation.ReadClips(mesh).Span;
            Dictionary<string, MotionBankLoadedClip> clips = new(engineClips.Length, StringComparer.Ordinal);
            string[] clipNamesByIndex = new string[engineClips.Length];
            for (uint i = 0; i < engineClips.Length; i++)
            {
                AnimationClipInfo info = engineClips[(int)i];
                clipNamesByIndex[i] = info.Id;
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
            Dictionary<string, int> morphIndex = new(morphs.Length, StringComparer.Ordinal);
            for (int i = 0; i < morphs.Length; i++) morphIndex.TryAdd(morphs[i].Name, i);

            OpenedPartMesh opened = new(mesh, appearance, joints, jointIndex, restPose, morphs, morphIndex, clips, clipNamesByIndex);
            openedParts.Add(key, opened);
            return opened;
        }
        catch
        {
            appearance?.Dispose();
            mesh.Dispose();
            throw;
        }
    }

    private MotionBankBodyLevel BuildLevel(
        IReadOnlyList<MotionBankBodyPart> partSpecs,
        int primaryPartIndex,
        MotionBankFrame frameSpec,
        (MotionBankClipPack Spec, RenderResource Resource)[] framePacks,
        MotionBankBoneMap? boneMapOverride)
    {
        if (partSpecs.Count == 0)
            throw new InvalidDataException($"Body on frame '{frameSpec.Id}' has no parts.");
        if ((uint)primaryPartIndex >= (uint)partSpecs.Count)
            primaryPartIndex = 0;

        MotionBankBoneMap? boneMap = boneMapOverride ?? frameSpec.BoneMap;
        OpenedPartMesh[] opened = new OpenedPartMesh[partSpecs.Count];
        for (int i = 0; i < partSpecs.Count; i++)
            opened[i] = OpenOrGetPartMesh(partSpecs[i], frameSpec, framePacks);

        OpenedPartMesh primary = opened[primaryPartIndex];

        // Unified joint list: primary part's joints keep indices 0..P-1; any extra joints on secondary parts follow.
        List<AnimationJointInfo> unifiedJoints = new(primary.Joints.Length);
        List<JointPose> unifiedRest = new(primary.RestPose.Length);
        Dictionary<string, uint> unifiedJointIndex = new(primary.Joints.Length, StringComparer.Ordinal);
        for (uint j = 0; j < primary.Joints.Length; j++)
        {
            unifiedJoints.Add(primary.Joints[j]);
            unifiedRest.Add(primary.RestPose[j]);
            unifiedJointIndex[primary.Joints[j].Id] = j;
        }

        for (int p = 0; p < opened.Length; p++)
        {
            if (p == primaryPartIndex) continue;
            OpenedPartMesh part = opened[p];
            // First assign unified indices to every new joint so parent links resolve cleanly regardless of order.
            int firstAdded = unifiedJoints.Count;
            for (int j = 0; j < part.Joints.Length; j++)
            {
                if (unifiedJointIndex.ContainsKey(part.Joints[j].Id)) continue;
                uint idx = (uint)unifiedJoints.Count;
                unifiedJointIndex[part.Joints[j].Id] = idx;
                unifiedJoints.Add(new AnimationJointInfo(part.Joints[j].Id, uint.MaxValue));
                unifiedRest.Add(part.RestPose[j]);
            }
            for (int u = firstAdded; u < unifiedJoints.Count; u++)
            {
                uint partJoint = part.JointIndex[unifiedJoints[u].Id];
                uint partParent = part.Joints[partJoint].Parent;
                uint unifiedParent = partParent != uint.MaxValue && partParent < part.Joints.Length
                    && unifiedJointIndex.TryGetValue(part.Joints[partParent].Id, out uint mappedParent)
                    ? mappedParent
                    : uint.MaxValue;
                unifiedJoints[u] = new AnimationJointInfo(unifiedJoints[u].Id, unifiedParent);
            }
        }

        AnimationJointInfo[] unifiedJointArray = [.. unifiedJoints];
        JointPose[] unifiedRestArray = [.. unifiedRest];

        // Unified morph targets: primary part's morphs first, then distinct morphs from secondary parts.
        List<AnimationMorphTarget> unifiedMorphs = new(primary.Morphs.Length);
        Dictionary<string, int> unifiedMorphIndex = new(primary.Morphs.Length, StringComparer.Ordinal);
        for (int m = 0; m < primary.Morphs.Length; m++)
        {
            if (unifiedMorphIndex.TryAdd(primary.Morphs[m].Name, unifiedMorphs.Count))
                unifiedMorphs.Add(primary.Morphs[m]);
        }
        for (int p = 0; p < opened.Length; p++)
        {
            if (p == primaryPartIndex) continue;
            foreach (AnimationMorphTarget mt in opened[p].Morphs)
            {
                if (unifiedMorphIndex.TryAdd(mt.Name, unifiedMorphs.Count))
                    unifiedMorphs.Add(mt);
            }
        }
        AnimationMorphTarget[] unifiedMorphArray = [.. unifiedMorphs];

        // Build per-part bound views with precomputed zero-allocation remap tables.
        MotionBankBodyPartLevel[] boundParts = new MotionBankBodyPartLevel[opened.Length];
        for (int p = 0; p < opened.Length; p++)
        {
            OpenedPartMesh part = opened[p];

            int[] unifiedToPartJoint = new int[unifiedJointArray.Length];
            bool identicalJoints = part.Joints.Length == unifiedJointArray.Length;
            for (int u = 0; u < unifiedJointArray.Length; u++)
            {
                if (part.JointIndex.TryGetValue(unifiedJointArray[u].Id, out uint pj))
                {
                    unifiedToPartJoint[u] = (int)pj;
                    if (pj != (uint)u) identicalJoints = false;
                }
                else
                {
                    unifiedToPartJoint[u] = -1;
                    identicalJoints = false;
                }
            }

            int[] partToUnifiedJoint = new int[part.Joints.Length];
            for (int j = 0; j < part.Joints.Length; j++)
                partToUnifiedJoint[j] = (int)unifiedJointIndex[part.Joints[j].Id];

            int[] primaryToPartClip = new int[primary.ClipNamesByIndex.Length];
            bool identicalClips = part.ClipNamesByIndex.Length == primary.ClipNamesByIndex.Length;
            for (int c = 0; c < primary.ClipNamesByIndex.Length; c++)
            {
                if (part.Clips.TryGetValue(primary.ClipNamesByIndex[c], out MotionBankLoadedClip foundClip))
                {
                    primaryToPartClip[c] = (int)foundClip.ClipIndex;
                    if (foundClip.ClipIndex != (uint)c) identicalClips = false;
                }
                else
                {
                    primaryToPartClip[c] = -1;
                    identicalClips = false;
                }
            }

            int[] partToUnifiedMorph = new int[part.Morphs.Length];
            bool identicalMorphs = part.Morphs.Length == unifiedMorphArray.Length;
            for (int m = 0; m < part.Morphs.Length; m++)
            {
                int uIdx = unifiedMorphIndex[part.Morphs[m].Name];
                partToUnifiedMorph[m] = uIdx;
                if (uIdx != m) identicalMorphs = false;
            }

            MotionBankRigMap partRig = MotionBankRigMap.Build(part.Joints, part.JointIndex, part.RestPose, part.Morphs, boneMap);
            boundParts[p] = new MotionBankBodyPartLevel(
                partSpecs[p].Id,
                partSpecs[p].Slot,
                partSpecs[p].Glb,
                part,
                partRig,
                unifiedToPartJoint,
                partToUnifiedJoint,
                primaryToPartClip,
                partToUnifiedMorph,
                identicalJoints,
                identicalClips,
                identicalMorphs);
        }

        MotionBankRigMap unifiedRig = boundParts.Length == 1
            ? boundParts[0].Rig
            : MotionBankRigMap.Build(unifiedJointArray, unifiedJointIndex, unifiedRestArray, unifiedMorphArray, boneMap);

        Dictionary<string, MotionBankBoundProp> props = new(frameSpec.Props.Count, StringComparer.Ordinal);
        foreach ((string key, MotionBankProp prop) in frameSpec.Props)
        {
            if (!unifiedJointIndex.TryGetValue(prop.AttachBone, out uint attachJoint)) continue;
            int attachPartIndex = primaryPartIndex;
            uint partAttachJoint = attachJoint;
            if (boundParts[primaryPartIndex].UnifiedToPartJoint[(int)attachJoint] is >= 0 and int primPartJoint)
            {
                partAttachJoint = (uint)primPartJoint;
            }
            else
            {
                for (int p = 0; p < boundParts.Length; p++)
                {
                    int mapped = boundParts[p].UnifiedToPartJoint[(int)attachJoint];
                    if (mapped >= 0)
                    {
                        attachPartIndex = p;
                        partAttachJoint = (uint)mapped;
                        break;
                    }
                }
            }

            List<JointOverride> overrides = new(prop.FingerQuaternions.Count);
            foreach ((string fingerBone, Quaternion localRot) in prop.FingerQuaternions)
            {
                if (!unifiedJointIndex.TryGetValue(fingerBone, out uint fingerIdx)) continue;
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
            props[key] = new MotionBankBoundProp(prop, attachJoint, [.. overrides], attachPartIndex, partAttachJoint);
        }

        return new MotionBankBodyLevel(
            boundParts,
            primaryPartIndex,
            unifiedJointArray,
            unifiedJointIndex,
            unifiedMorphArray,
            unifiedMorphIndex,
            unifiedRig,
            primary.Clips,
            props,
            Manifest);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        bodies.Clear();
        foreach (OpenedPartMesh part in openedParts.Values) part.Dispose();
        openedParts.Clear();
        foreach (RenderResource pack in clipPacksByPath.Values) pack.Dispose();
        clipPacksByPath.Clear();
    }

    private static string ParentDirectory(string normalizedPath)
    {
        int slash = normalizedPath.LastIndexOf('/');
        return slash > 0 ? normalizedPath[..slash] : "";
    }
}

/// <summary>Cached Engine resources for one opened part GLB on a frame, owned and disposed by <see cref="MotionBank"/>.</summary>
internal sealed class OpenedPartMesh : IDisposable
{
    private bool disposed;

    internal OpenedPartMesh(
        RenderResource mesh,
        Appearance appearance,
        AnimationJointInfo[] joints,
        Dictionary<string, uint> jointIndex,
        JointPose[] restPose,
        AnimationMorphTarget[] morphs,
        Dictionary<string, int> morphIndex,
        Dictionary<string, MotionBankLoadedClip> clips,
        string[] clipNamesByIndex)
    {
        Mesh = mesh;
        Appearance = appearance;
        Joints = joints;
        JointIndex = jointIndex;
        RestPose = restPose;
        Morphs = morphs;
        MorphIndex = morphIndex;
        Clips = clips;
        ClipNamesByIndex = clipNamesByIndex;
    }

    internal RenderResource Mesh { get; }
    internal Appearance Appearance { get; }
    internal AnimationJointInfo[] Joints { get; }
    internal Dictionary<string, uint> JointIndex { get; }
    internal JointPose[] RestPose { get; }
    internal AnimationMorphTarget[] Morphs { get; }
    internal Dictionary<string, int> MorphIndex { get; }
    internal Dictionary<string, MotionBankLoadedClip> Clips { get; }
    internal string[] ClipNamesByIndex { get; }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Appearance.Dispose();
        Mesh.Dispose();
    }
}

/// <summary>One opened body from a <see cref="MotionBank"/>: its near level (single-mesh or multi-part), optional far LOD, and cached <see cref="PlantedLegs"/>.</summary>
public sealed class MotionBankLoadedBody : IDisposable
{
    private readonly record struct PlantedKey(string Stand, string Walk, LegNames Left, LegNames Right, string? PairId);

    private readonly IEngineContext engine;
    private readonly MotionBankManifest manifest;
    private readonly Dictionary<PlantedKey, (PlantedLegs Legs, Stride Stride, MotionBankBodyPartLevel LegPart)> plantedCache = new();
    private readonly Dictionary<PlantedLegs, (MotionBankBodyPartLevel LegPart, string? PairId)> partByLegs = new(ReferenceEqualityComparer.Instance);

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
    /// Builds (or returns cached) <see cref="PlantedLegs"/> and bank-refined <see cref="Stride"/> for this body's default leg pair.
    /// Accepts either domain activity ids (e.g. <c>"stand"</c>, <c>"walk"</c>) or direct clip names.
    /// Works identically for single-mesh and multi-part assemblies (automatically measuring the part holding the leg joints
    /// and emitting unified joint indices when split across parts).
    /// </summary>
    public (PlantedLegs Legs, Stride Stride) PlantedLegsOf(string standActivityOrClip = "stand", string walkActivityOrClip = "walk") =>
        PlantedLegsOf(Near.Rig.LeftLeg, Near.Rig.RightLeg, standActivityOrClip, walkActivityOrClip, Near.Rig.DefaultLegPairId);

    /// <summary>
    /// Builds (or returns cached) <see cref="PlantedLegs"/> and bank-refined <see cref="Stride"/> for an explicit leg pair
    /// (e.g. custom creature leg joints or a quadruped's front/hind legs).
    /// </summary>
    public (PlantedLegs Legs, Stride Stride) PlantedLegsOf(
        LegNames leftLeg,
        LegNames rightLeg,
        string standActivityOrClip = "stand",
        string walkActivityOrClip = "walk",
        string? legPairId = null)
    {
        string standClip = ResolveClipName(standActivityOrClip);
        string walkClip = ResolveClipName(walkActivityOrClip);
        PlantedKey key = new(standClip, walkClip, leftLeg, rightLeg, legPairId);
        if (plantedCache.TryGetValue(key, out (PlantedLegs Legs, Stride Stride, MotionBankBodyPartLevel LegPart) cached))
            return (cached.Legs, cached.Stride);

        MotionBankBodyPartLevel legPart = Near.TryFindPartWithLegs(leftLeg, rightLeg, out MotionBankBodyPartLevel? found)
            ? found
            : Near.PrimaryPart;

        PlantedLegs legs = PlantedLegs.Of(engine.Animation, legPart.Mesh, leftLeg, rightLeg, standClip, walkClip);
        if (!legPart.HasIdenticalJointLayout)
            legs = legs.RemapOutputJoints(legPart.PartToUnifiedJoint);

        Stride stride = Frame.TryGetClip(walkClip, out MotionBankClip? walkMeta)
            ? walkMeta.ApplyToStride(legs.Stride, legPairId)
            : legs.Stride;

        plantedCache.Add(key, (legs, stride, legPart));
        partByLegs[legs] = (legPart, legPairId);
        return (legs, stride);
    }

    /// <summary>
    /// Builds (or returns cached) <see cref="PlantedLegs"/> and bank-refined <see cref="Stride"/> for a named leg pair
    /// declared in <see cref="MotionBankRigMap.LegPairs"/> (e.g. <c>"hind"</c> or <c>"front"</c> on a quadruped).
    /// </summary>
    public (PlantedLegs Legs, Stride Stride) PlantedLegsOfPair(
        string legPairId,
        string standActivityOrClip = "stand",
        string walkActivityOrClip = "walk")
    {
        if (!Near.Rig.TryGetLegPair(legPairId, out MotionBankResolvedLegPair pair))
            throw new KeyNotFoundException($"Body '{BodyId}' on frame '{FrameId}' has no leg pair '{legPairId}'.");
        return PlantedLegsOf(pair.Left, pair.Right, standActivityOrClip, walkActivityOrClip, legPairId);
    }

    /// <summary>Tries to build <see cref="PlantedLegs"/> for this body, returning false cleanly for legless rigs or missing walk clips.</summary>
    public bool TryPlantedLegsOf(
        out PlantedLegs legs,
        out Stride stride,
        string standActivityOrClip = "stand",
        string walkActivityOrClip = "walk")
    {
        legs = null!;
        stride = null!;
        if (!Near.Rig.HasLegs) return false;
        string walkClip = ResolveClipName(walkActivityOrClip);
        if (!Near.TryFindPartWithLegs(Near.Rig.LeftLeg, Near.Rig.RightLeg, out MotionBankBodyPartLevel? legPart)
            || !legPart.TryGetClip(walkClip, out _))
        {
            return false;
        }
        (legs, stride) = PlantedLegsOf(Near.Rig.LeftLeg, Near.Rig.RightLeg, standActivityOrClip, walkActivityOrClip, Near.Rig.DefaultLegPairId);
        return true;
    }

    /// <summary>Samples <see cref="HipsInClip"/> on the mesh part that owns <paramref name="legs"/>.</summary>
    public HipsInClip HipsIn(PlantedLegs legs, string activityOrClip)
    {
        ArgumentNullException.ThrowIfNull(legs);
        MotionBankBodyPartLevel legPart = partByLegs.TryGetValue(legs, out (MotionBankBodyPartLevel LegPart, string? PairId) found) ? found.LegPart : Near.PrimaryPart;
        return legs.HipsIn(engine.Animation, legPart.Mesh, ResolveClipName(activityOrClip));
    }

    /// <summary>Measures and bank-refines a run <see cref="Stride"/> on the mesh part that owns <paramref name="legs"/>.</summary>
    public Stride RunStrideOf(PlantedLegs legs, string runActivityOrClip = "run", string? legPairId = null)
    {
        ArgumentNullException.ThrowIfNull(legs);
        (MotionBankBodyPartLevel legPart, string? defaultPairId) = partByLegs.TryGetValue(legs, out (MotionBankBodyPartLevel LegPart, string? PairId) found)
            ? found
            : (Near.PrimaryPart, Near.Rig.DefaultLegPairId);
        string runClip = ResolveClipName(runActivityOrClip);
        Stride measured = legs.RunIn(engine.Animation, legPart.Mesh, runClip);
        return Frame.TryGetClip(runClip, out MotionBankClip? runMeta)
            ? runMeta.ApplyToStride(measured, legPairId ?? defaultPairId)
            : measured;
    }

    private string ResolveClipName(string activityOrClip)
    {
        if (string.IsNullOrEmpty(activityOrClip)) return "";
        if (manifest.TryGetActivity(activityOrClip, out MotionBankActivity? activity))
        {
            string? clip = activity.Clip ?? activity.LoopClip;
            if (!string.IsNullOrEmpty(clip)) return clip;
        }
        return activityOrClip;
    }

    // Engine resources are cached and disposed by MotionBank.Dispose() so shared part meshes are never double-disposed.
    void IDisposable.Dispose() { }
}

/// <summary>
/// Caller-owned reusable scratch buffers for zero-allocation multi-part pose, layer, and morph submission on
/// <see cref="MotionBankBodyLevel"/>. One instance can be shared across every actor on a render thread.
/// </summary>
public sealed class MotionBankPoseScratch
{
    internal AnimationClipLayer[] Layers = [];
    internal AnimationJointWeight[] JointWeights = [];
    internal TwoBoneIk[] Chains = [];
    internal JointOverride[] Overrides = [];
    internal JointTwist[] Twists = [];
    internal float[] MorphWeights = [];
    internal float[] MorphShares = [];

    internal void EnsureLayers(int count)
    {
        if (Layers.Length < count) Layers = new AnimationClipLayer[Math.Max(count, Layers.Length * 2)];
    }

    internal void EnsureJointWeights(int count)
    {
        if (JointWeights.Length < count) JointWeights = new AnimationJointWeight[Math.Max(count, JointWeights.Length * 2)];
    }

    internal void EnsureChains(int count)
    {
        if (Chains.Length < count) Chains = new TwoBoneIk[Math.Max(count, Chains.Length * 2)];
    }

    internal void EnsureOverrides(int count)
    {
        if (Overrides.Length < count) Overrides = new JointOverride[Math.Max(count, Overrides.Length * 2)];
    }

    internal void EnsureTwists(int count)
    {
        if (Twists.Length < count) Twists = new JointTwist[Math.Max(count, Twists.Length * 2)];
    }

    internal void EnsureMorphs(int count, bool needShares)
    {
        if (MorphWeights.Length < count) MorphWeights = new float[Math.Max(count, MorphWeights.Length * 2)];
        if (needShares && MorphShares.Length < count) MorphShares = new float[Math.Max(count, MorphShares.Length * 2)];
    }
}

/// <summary>One skinned mesh piece bound into a <see cref="MotionBankBodyLevel"/> with precomputed joint, clip, and morph remapping.</summary>
public sealed class MotionBankBodyPartLevel
{
    private readonly OpenedPartMesh part;
    private readonly int[] unifiedToPartJoint;
    private readonly int[] partToUnifiedJoint;
    private readonly int[] primaryToPartClip;
    private readonly int[] partToUnifiedMorph;

    internal MotionBankBodyPartLevel(
        string id,
        string? slot,
        string glbPath,
        OpenedPartMesh part,
        MotionBankRigMap rig,
        int[] unifiedToPartJoint,
        int[] partToUnifiedJoint,
        int[] primaryToPartClip,
        int[] partToUnifiedMorph,
        bool hasIdenticalJointLayout,
        bool hasIdenticalClipLayout,
        bool hasIdenticalMorphLayout)
    {
        Id = id;
        Slot = slot;
        GlbPath = glbPath;
        this.part = part;
        Rig = rig;
        this.unifiedToPartJoint = unifiedToPartJoint;
        this.partToUnifiedJoint = partToUnifiedJoint;
        this.primaryToPartClip = primaryToPartClip;
        this.partToUnifiedMorph = partToUnifiedMorph;
        HasIdenticalJointLayout = hasIdenticalJointLayout;
        HasIdenticalClipLayout = hasIdenticalClipLayout;
        HasIdenticalMorphLayout = hasIdenticalMorphLayout;
    }

    public string Id { get; }
    public string? Slot { get; }
    public string GlbPath { get; }
    public RenderResource Mesh => part.Mesh;
    public Appearance Appearance => part.Appearance;
    public ReadOnlyMemory<AnimationJointInfo> Joints => part.Joints;
    public ReadOnlyMemory<AnimationMorphTarget> MorphTargets => part.Morphs;
    public int MorphCount => part.Morphs.Length;
    public IReadOnlyDictionary<string, MotionBankLoadedClip> Clips => part.Clips;
    public MotionBankRigMap Rig { get; }
    public bool HasIdenticalJointLayout { get; }
    public bool HasIdenticalClipLayout { get; }
    public bool HasIdenticalMorphLayout { get; }

    internal ReadOnlySpan<int> UnifiedToPartJoint => unifiedToPartJoint;
    internal ReadOnlySpan<int> PartToUnifiedJoint => partToUnifiedJoint;
    internal ReadOnlySpan<int> PrimaryToPartClip => primaryToPartClip;
    internal ReadOnlySpan<int> PartToUnifiedMorph => partToUnifiedMorph;

    public bool TryJoint(string name, out uint index) => part.JointIndex.TryGetValue(name, out index);
    public bool TryGetClip(string clipName, out MotionBankLoadedClip clip) => part.Clips.TryGetValue(clipName, out clip);
    public bool TryGetMorphIndex(string morphName, out int index) => part.MorphIndex.TryGetValue(morphName, out index);

    internal bool HasLegJoints(in LegNames leg) =>
        part.JointIndex.ContainsKey(leg.Thigh)
        && part.JointIndex.ContainsKey(leg.Calf)
        && part.JointIndex.ContainsKey(leg.Foot)
        && (string.IsNullOrWhiteSpace(leg.Ball) || part.JointIndex.ContainsKey(leg.Ball));

    internal bool DescendsFrom(uint joint, uint ancestor)
    {
        AnimationJointInfo[] joints = part.Joints;
        if (joint >= (uint)joints.Length || ancestor >= (uint)joints.Length) return false;
        uint cur = joint;
        int guard = joints.Length;
        while (cur != ancestor && cur != uint.MaxValue && cur < (uint)joints.Length && guard-- > 0)
            cur = joints[cur].Parent;
        return cur == ancestor;
    }
}

/// <summary>One opened LOD (near or far) of a <see cref="MotionBankLoadedBody"/>, backing either a single mesh or a multi-part skinned assembly.</summary>
public sealed class MotionBankBodyLevel
{
    [ThreadStatic]
    private static MotionBankPoseScratch? threadScratch;

    private readonly MotionBankBodyPartLevel[] parts;
    private readonly AnimationJointInfo[] joints;
    private readonly Dictionary<string, uint> jointIndex;
    private readonly AnimationMorphTarget[] morphTargets;
    private readonly Dictionary<string, int> morphIndex;
    private readonly Dictionary<string, MotionBankLoadedClip> clips;
    private readonly Dictionary<string, MotionBankBoundProp> props;
    private readonly MotionBankManifest manifest;

    internal MotionBankBodyLevel(
        MotionBankBodyPartLevel[] parts,
        int primaryPartIndex,
        AnimationJointInfo[] joints,
        Dictionary<string, uint> jointIndex,
        AnimationMorphTarget[] morphTargets,
        Dictionary<string, int> morphIndex,
        MotionBankRigMap rig,
        Dictionary<string, MotionBankLoadedClip> clips,
        Dictionary<string, MotionBankBoundProp> props,
        MotionBankManifest manifest)
    {
        this.parts = parts;
        PrimaryPartIndex = primaryPartIndex;
        this.joints = joints;
        this.jointIndex = jointIndex;
        this.morphTargets = morphTargets;
        this.morphIndex = morphIndex;
        Rig = rig;
        this.clips = clips;
        this.props = props;
        this.manifest = manifest;
    }

    public int PrimaryPartIndex { get; }
    public MotionBankBodyPartLevel PrimaryPart => parts[PrimaryPartIndex];
    public IReadOnlyList<MotionBankBodyPartLevel> Parts => parts;
    public bool IsMultiPart => parts.Length > 1;

    /// <summary>Primary part's animated mesh (for single-mesh bodies, the only mesh).</summary>
    public RenderResource Mesh => PrimaryPart.Mesh;

    /// <summary>Primary part's appearance (for single-mesh bodies, the only appearance).</summary>
    public Appearance Appearance => PrimaryPart.Appearance;

    /// <summary>Unified joint list across all parts (primary part's joints occupy indices <c>0..PrimaryPart.Joints.Length - 1</c>).</summary>
    public ReadOnlyMemory<AnimationJointInfo> Joints => joints;

    /// <summary>Unified morph target list across all parts (primary part's morphs first, followed by unique morphs from secondary parts).</summary>
    public ReadOnlyMemory<AnimationMorphTarget> MorphTargets => morphTargets;

    public MotionBankRigMap Rig { get; }
    public IReadOnlyDictionary<string, MotionBankLoadedClip> Clips => clips;
    public IReadOnlyDictionary<string, MotionBankBoundProp> Props => props;

    public bool TryJoint(string name, out uint index) => jointIndex.TryGetValue(name, out index);
    public bool TryGetMorphIndex(string morphName, out int index) => morphIndex.TryGetValue(morphName, out index);
    public bool TryGetClip(string clipName, out MotionBankLoadedClip clip) => clips.TryGetValue(clipName, out clip);
    public bool TryGetProp(string propKey, out MotionBankBoundProp prop) => props.TryGetValue(propKey, out prop!);

    public bool TryFindPart(string partId, out MotionBankBodyPartLevel part)
    {
        for (int i = 0; i < parts.Length; i++)
        {
            if (string.Equals(parts[i].Id, partId, StringComparison.Ordinal))
            {
                part = parts[i];
                return true;
            }
        }
        part = null!;
        return false;
    }

    public bool TryFindPartWithLegs(in LegNames left, in LegNames right, out MotionBankBodyPartLevel part)
    {
        if (PrimaryPart.HasLegJoints(left) && PrimaryPart.HasLegJoints(right))
        {
            part = PrimaryPart;
            return true;
        }
        for (int i = 0; i < parts.Length; i++)
        {
            if (i == PrimaryPartIndex) continue;
            if (parts[i].HasLegJoints(left) && parts[i].HasLegJoints(right))
            {
                part = parts[i];
                return true;
            }
        }
        part = null!;
        return false;
    }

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

    /// <summary>Creates one Engine <see cref="AnimationInstance"/> per part into <paramref name="destination"/>, aligned with <see cref="Parts"/>.</summary>
    public void CreateInstances(IAnimationService animation, ReadOnlySpan<ulong> entityIds, Span<AnimationInstance> destination)
    {
        ArgumentNullException.ThrowIfNull(animation);
        if (entityIds.Length != parts.Length)
            throw new ArgumentException($"Expected {parts.Length} entity ids (one per part), got {entityIds.Length}.", nameof(entityIds));
        if (destination.Length < parts.Length)
            throw new ArgumentException($"Destination span must hold at least {parts.Length} instances.", nameof(destination));

        int created = 0;
        try
        {
            for (; created < parts.Length; created++)
                destination[created] = animation.CreateInstance(new(parts[created].Appearance, entityIds[created]));
        }
        catch
        {
            for (int i = 0; i < created; i++)
            {
                destination[i].Dispose();
                destination[i] = null!;
            }
            throw;
        }
    }

    /// <summary>
    /// Submits clip layers authored in this level's primary clip &amp; unified joint index space to every part instance
    /// in lockstep, remapping clip and masked joint indices per part with zero steady-state allocations.
    /// Masked layers whose joints do not exist on a part are cleanly omitted on that part.
    /// </summary>
    public void SetLayers(
        IAnimationService animation,
        ReadOnlySpan<AnimationInstance> instances,
        ReadOnlyMemory<AnimationClipLayer> layers,
        ReadOnlyMemory<AnimationJointWeight> jointWeights = default,
        MotionBankPoseScratch? scratch = null)
    {
        ArgumentNullException.ThrowIfNull(animation);
        ValidateInstances(instances);

        ReadOnlySpan<AnimationClipLayer> srcLayers = layers.Span;
        ReadOnlySpan<AnimationJointWeight> srcWeights = jointWeights.Span;

        int maxRemappedWeights = 0;
        for (int i = 0; i < srcLayers.Length; i++)
        {
            AnimationClipLayer layer = srcLayers[i];
            if (layer.JointWeightsLen > 0 && layer.JointWeightsStart < (uint)srcWeights.Length)
            {
                uint avail = (uint)srcWeights.Length - layer.JointWeightsStart;
                maxRemappedWeights += (int)Math.Min(avail, layer.JointWeightsLen);
            }
        }

        for (int p = 0; p < parts.Length; p++)
        {
            MotionBankBodyPartLevel part = parts[p];
            if (part.HasIdenticalClipLayout && (srcWeights.IsEmpty || part.HasIdenticalJointLayout))
            {
                animation.SetLayers(new(instances[p], layers, jointWeights));
                continue;
            }

            MotionBankPoseScratch buf = scratch ??= (threadScratch ??= new MotionBankPoseScratch());
            buf.EnsureLayers(srcLayers.Length);
            buf.EnsureJointWeights(maxRemappedWeights);

            ReadOnlySpan<int> clipMap = part.PrimaryToPartClip;
            ReadOnlySpan<int> jointMap = part.UnifiedToPartJoint;
            int outLayers = 0;
            int outWeights = 0;

            for (int i = 0; i < srcLayers.Length; i++)
            {
                AnimationClipLayer layer = srcLayers[i];
                if ((int)layer.Clip >= clipMap.Length) continue;
                int mappedClip = clipMap[(int)layer.Clip];
                if (mappedClip < 0) continue;

                if (layer.JointWeightsLen > 0)
                {
                    if (layer.JointWeightsStart >= (uint)srcWeights.Length) continue;
                    uint newStart = (uint)outWeights;
                    int start = (int)layer.JointWeightsStart;
                    int len = (int)Math.Min((uint)(srcWeights.Length - start), layer.JointWeightsLen);
                    int end = start + len;
                    for (int w = start; w < end; w++)
                    {
                        AnimationJointWeight jw = srcWeights[w];
                        if ((int)jw.Joint >= jointMap.Length) continue;
                        int pj = jointMap[(int)jw.Joint];
                        if (pj >= 0) buf.JointWeights[outWeights++] = new AnimationJointWeight((uint)pj, jw.Weight);
                    }
                    uint newLen = (uint)outWeights - newStart;
                    if (newLen == 0) continue;
                    buf.Layers[outLayers++] = layer with { Clip = (uint)mappedClip, JointWeightsStart = newStart, JointWeightsLen = newLen };
                }
                else
                {
                    buf.Layers[outLayers++] = layer with { Clip = (uint)mappedClip };
                }
            }

            animation.SetLayers(new(
                instances[p],
                outLayers > 0 ? buf.Layers.AsMemory(0, outLayers) : ReadOnlyMemory<AnimationClipLayer>.Empty,
                outWeights > 0 ? buf.JointWeights.AsMemory(0, outWeights) : ReadOnlyMemory<AnimationJointWeight>.Empty));
        }
    }

    /// <summary>
    /// Submits IK chains, joint overrides, and limb twists (<see cref="JointTwistKind.Follow"/> and
    /// <see cref="JointTwistKind.Counter"/>) authored in this level's unified joint index space to every part
    /// instance in lockstep, automatically remapping indices while preserving each twist's <c>Share</c> and
    /// <c>Kind</c> and skipping controls for joints absent from a part (e.g. leg IK on a hat or hair mesh) with
    /// zero steady-state allocations.
    /// </summary>
    public void SetPose(
        IAnimationService animation,
        ReadOnlySpan<AnimationInstance> instances,
        ReadOnlyMemory<TwoBoneIk> chains,
        ReadOnlyMemory<JointOverride> overrides = default,
        ReadOnlyMemory<JointTwist> twists = default,
        MotionBankPoseScratch? scratch = null)
    {
        ArgumentNullException.ThrowIfNull(animation);
        ValidateInstances(instances);

        ReadOnlySpan<TwoBoneIk> srcChains = chains.Span;
        ReadOnlySpan<JointOverride> srcOverrides = overrides.Span;
        ReadOnlySpan<JointTwist> srcTwists = twists.Span;

        for (int p = 0; p < parts.Length; p++)
        {
            MotionBankBodyPartLevel part = parts[p];
            if (part.HasIdenticalJointLayout)
            {
                animation.SetPose(new(instances[p], chains, overrides, twists));
                continue;
            }

            MotionBankPoseScratch buf = scratch ??= (threadScratch ??= new MotionBankPoseScratch());
            buf.EnsureChains(srcChains.Length);
            buf.EnsureOverrides(srcOverrides.Length);
            buf.EnsureTwists(srcTwists.Length);

            ReadOnlySpan<int> map = part.UnifiedToPartJoint;
            int outChains = 0;
            for (int i = 0; i < srcChains.Length; i++)
            {
                TwoBoneIk ik = srcChains[i];
                if ((int)ik.Root >= map.Length || (int)ik.Mid >= map.Length || (int)ik.End >= map.Length) continue;
                int r = map[(int)ik.Root], m = map[(int)ik.Mid], e = map[(int)ik.End];
                if (r < 0 || m < 0 || e < 0) continue;
                if (!part.DescendsFrom((uint)m, (uint)r) || !part.DescendsFrom((uint)e, (uint)m)) continue;
                buf.Chains[outChains++] = ik with { Root = (uint)r, Mid = (uint)m, End = (uint)e };
            }

            int outOverrides = 0;
            for (int i = 0; i < srcOverrides.Length; i++)
            {
                JointOverride ov = srcOverrides[i];
                if ((int)ov.Joint >= map.Length) continue;
                int j = map[(int)ov.Joint];
                if (j >= 0) buf.Overrides[outOverrides++] = ov with { Joint = (uint)j };
            }

            int outTwists = 0;
            for (int i = 0; i < srcTwists.Length; i++)
            {
                JointTwist tw = srcTwists[i];
                if ((int)tw.Joint >= map.Length || (int)tw.From >= map.Length || (int)tw.To >= map.Length) continue;
                int j = map[(int)tw.Joint], f = map[(int)tw.From], t = map[(int)tw.To];
                if (j >= 0 && f >= 0 && t >= 0)
                    buf.Twists[outTwists++] = tw with { Joint = (uint)j, From = (uint)f, To = (uint)t };
            }

            animation.SetPose(new(
                instances[p],
                outChains > 0 ? buf.Chains.AsMemory(0, outChains) : ReadOnlyMemory<TwoBoneIk>.Empty,
                outOverrides > 0 ? buf.Overrides.AsMemory(0, outOverrides) : ReadOnlyMemory<JointOverride>.Empty,
                outTwists > 0 ? buf.Twists.AsMemory(0, outTwists) : ReadOnlyMemory<JointTwist>.Empty));
        }
    }

    /// <summary>
    /// Submits morph target weights authored in this level's unified <see cref="MorphTargets"/> space across every part
    /// that carries morph targets (skipping parts with no morphs), enabling build morphs and facial blink/speech morphs
    /// to coexist across head, beard, hair, and garment parts with zero steady-state allocations.
    /// </summary>
    public void SetMorphWeights(
        IAnimationService animation,
        ReadOnlySpan<AnimationInstance> instances,
        ReadOnlyMemory<float> weights,
        ReadOnlyMemory<float> shares = default,
        MotionBankPoseScratch? scratch = null)
    {
        ArgumentNullException.ThrowIfNull(animation);
        ValidateInstances(instances);

        ReadOnlySpan<float> srcWeights = weights.Span;
        ReadOnlySpan<float> srcShares = shares.Span;
        bool hasShares = !srcShares.IsEmpty;

        for (int p = 0; p < parts.Length; p++)
        {
            MotionBankBodyPartLevel part = parts[p];
            int count = part.MorphCount;
            if (count == 0) continue;

            if (part.HasIdenticalMorphLayout && srcWeights.Length <= count && (!hasShares || srcShares.Length <= count))
            {
                animation.SetMorphWeights(hasShares ? new(instances[p], weights, shares) : new(instances[p], weights));
                continue;
            }

            MotionBankPoseScratch buf = scratch ??= (threadScratch ??= new MotionBankPoseScratch());
            buf.EnsureMorphs(count, hasShares);
            ReadOnlySpan<int> map = part.PartToUnifiedMorph;

            for (int m = 0; m < count; m++)
            {
                int u = map[m];
                buf.MorphWeights[m] = (uint)u < (uint)srcWeights.Length ? srcWeights[u] : 0f;
                if (hasShares)
                    buf.MorphShares[m] = (uint)u < (uint)srcShares.Length ? srcShares[u] : 1f;
            }

            animation.SetMorphWeights(hasShares
                ? new(instances[p], buf.MorphWeights.AsMemory(0, count), buf.MorphShares.AsMemory(0, count))
                : new(instances[p], buf.MorphWeights.AsMemory(0, count)));
        }
    }

    private void ValidateInstances(ReadOnlySpan<AnimationInstance> instances)
    {
        if (instances.Length != parts.Length)
            throw new ArgumentException($"Expected {parts.Length} animation instances (one per part), got {instances.Length}.", nameof(instances));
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
    MotionBankLoadedClip? Out)
{
    /// <summary>Builds a <see cref="Passage"/> for <see cref="Settled"/> or <see cref="AtWork"/> from this station's entry and exit clip durations.</summary>
    public Passage ToPassage(float turnsBack = 0.45f) => new(In?.DurationSeconds ?? 0f, Out?.DurationSeconds ?? 0f, turnsBack);
}

/// <summary>Pre-bound prop socket &amp; finger overrides for a specific skeleton; zero allocations on render steps.</summary>
public sealed class MotionBankBoundProp
{
    private readonly JointOverride[] fingerOverrides;

    internal MotionBankBoundProp(
        MotionBankProp spec,
        uint attachJoint,
        JointOverride[] fingerOverrides,
        int attachPartIndex = 0,
        uint partAttachJoint = 0)
    {
        Spec = spec;
        AttachJoint = attachJoint;
        this.fingerOverrides = fingerOverrides;
        AttachPartIndex = attachPartIndex;
        PartAttachJoint = partAttachJoint;
    }

    public MotionBankProp Spec { get; }

    /// <summary>Unified joint index of the attach bone on the owning <see cref="MotionBankBodyLevel"/>.</summary>
    public uint AttachJoint { get; }

    /// <summary>Index in <see cref="MotionBankBodyLevel.Parts"/> of the part whose skeleton holds <see cref="AttachJoint"/>.</summary>
    public int AttachPartIndex { get; }

    /// <summary>Local joint index of the attach bone on <c>Parts[AttachPartIndex]</c> (for <c>IAnimationService.ReadJointPose</c>).</summary>
    public uint PartAttachJoint { get; }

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

/// <summary>
/// Rig-agnostic anatomical hand coordinate basis in <c>hand_{l,r}</c> bone-local space, derived once from
/// the skeleton's rest pose (<c>hand</c>, <c>middle_01</c>, <c>index_01</c>, <c>pinky_01</c>).
/// Works identically across canonical <c>ue5-core-82</c>, <c>fp-view-68</c>, and legacy <c>mpfb-123</c> rigs
/// without hardcoding bone-local axes.
/// </summary>
/// <param name="ThumbSide">Unit vector in hand-local space pointing across the knuckles toward the thumb/index side.</param>
/// <param name="Fingers">Unit vector in hand-local space pointing along the palm toward the middle knuckle.</param>
/// <param name="Palm">Unit vector in hand-local space pointing outward from the palm surface.</param>
/// <param name="IsRight">True for a right hand (<c>Cross(ThumbSide, Fingers) == Palm</c>), false for a left hand (<c>Cross(Fingers, ThumbSide) == Palm</c>).</param>
public readonly record struct MotionBankHandFrame(
    Vector3 ThumbSide,
    Vector3 Fingers,
    Vector3 Palm,
    bool IsRight)
{
    /// <summary>Converts an anatomical hand-space vector <c>(thumbSide, fingers, palm)</c> into hand-bone-local coordinates.</summary>
    public Vector3 ToBoneLocal(Vector3 anatomical) =>
        ThumbSide * anatomical.X + Fingers * anatomical.Y + Palm * anatomical.Z;

    /// <summary>Converts a hand-bone-local vector into anatomical <c>(thumbSide, fingers, palm)</c> coordinates.</summary>
    public Vector3 FromBoneLocal(Vector3 boneLocal) =>
        new(Vector3.Dot(boneLocal, ThumbSide), Vector3.Dot(boneLocal, Fingers), Vector3.Dot(boneLocal, Palm));

    /// <summary>
    /// Derives a <see cref="MotionBankHandFrame"/> from a skeleton's rest pose.
    /// Returns <see langword="null"/> when any required finger landmark is absent or degenerate.
    /// </summary>
    public static MotionBankHandFrame? TryFromRestPose(
        ReadOnlySpan<JointPose> restPose,
        uint hand,
        uint middle01,
        uint index01,
        uint pinky01,
        bool isRight)
    {
        if (hand >= (uint)restPose.Length || middle01 >= (uint)restPose.Length
            || index01 >= (uint)restPose.Length || pinky01 >= (uint)restPose.Length)
            return null;

        Transform handPose = restPose[(int)hand].Model;
        Quaternion invHand = Quaternion.Inverse(handPose.Rotation);
        Vector3 mid = Vector3.Transform(restPose[(int)middle01].Model.Translation - handPose.Translation, invHand);
        Vector3 idx = Vector3.Transform(restPose[(int)index01].Model.Translation - handPose.Translation, invHand);
        Vector3 pnk = Vector3.Transform(restPose[(int)pinky01].Model.Translation - handPose.Translation, invHand);

        if (mid.LengthSquared() < 1e-8f) return null;
        Vector3 fingers = Vector3.Normalize(mid);
        Vector3 across = idx - pnk;
        across -= fingers * Vector3.Dot(across, fingers);
        if (across.LengthSquared() < 1e-8f) return null;
        Vector3 thumbSide = Vector3.Normalize(across);
        Vector3 palmCross = isRight ? Vector3.Cross(thumbSide, fingers) : Vector3.Cross(fingers, thumbSide);
        if (palmCross.LengthSquared() < 1e-8f) return null;
        return new MotionBankHandFrame(thumbSide, fingers, Vector3.Normalize(palmCross), isRight);
    }
}

/// <summary>One arm's resolved IK, forearm (<see cref="JointTwistKind.Follow"/>), and optional upper-arm (<see cref="JointTwistKind.Counter"/>) twist topology.</summary>
public readonly record struct MotionBankArm(
    uint Upper,
    uint Lower,
    uint Hand,
    float ReachLength,
    JointTwist? Twist01,
    JointTwist? Twist02)
{
    /// <summary>Optional proximal upper-arm counter-twist (e.g. <c>upperarm_twist_01_*</c>, <see cref="JointTwistKind.Counter"/>).</summary>
    public JointTwist? UpperTwist01 { get; init; }

    /// <summary>Optional distal upper-arm counter-twist (e.g. <c>upperarm_twist_02_*</c>, <see cref="JointTwistKind.Counter"/>).</summary>
    public JointTwist? UpperTwist02 { get; init; }

    /// <summary>Optional rig-agnostic anatomical hand basis derived from the skeleton's rest pose.</summary>
    public MotionBankHandFrame? HandFrame { get; init; }

    /// <summary>
    /// Writes this arm's available twists into <paramref name="destination"/> (forearm <c>Follow</c> twists first,
    /// followed by any upper-arm <c>Counter</c> twists), returning how many were written.
    /// </summary>
    public int CopyTwists(Span<JointTwist> destination)
    {
        int written = 0;
        if (Twist01 is { } first && written < destination.Length) destination[written++] = first;
        if (Twist02 is { } second && written < destination.Length) destination[written++] = second;
        if (UpperTwist01 is { } upperFirst && written < destination.Length) destination[written++] = upperFirst;
        if (UpperTwist02 is { } upperSecond && written < destination.Length) destination[written++] = upperSecond;
        return written;
    }
}

/// <summary>One resolved left/right leg pair on a <see cref="MotionBankRigMap"/>.</summary>
public readonly record struct MotionBankResolvedLegPair(
    string Id,
    LegNames Left,
    LegNames Right,
    bool IsComplete);

/// <summary>Canonical 8 <c>humanoid-v2</c> (or custom-mapped) facial morph target indices on an animated mesh or multi-part level.</summary>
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

    /// <summary>Clears <paramref name="weights"/> up to <see cref="Count"/> and writes <see cref="Face"/> blink &amp; speech weights for <c>IAnimationService.SetMorphWeights</c>.</summary>
    public void Write(in Face face, Span<float> weights)
    {
        if (Count <= 0 || weights.Length < Count) return;
        weights[..Count].Clear();
        Apply(face, weights);
    }

    /// <summary>
    /// Writes <see cref="Face"/> blink &amp; speech weights into <paramref name="weights"/> WITHOUT clearing other
    /// morph targets (preserving body-build, skull-fit, or expression morphs that coexist on the same mesh or assembly).
    /// </summary>
    public void Apply(in Face face, Span<float> weights, float mouthScale = 1f)
    {
        if (Count <= 0) return;
        if ((uint)BlinkLeft < (uint)weights.Length) weights[BlinkLeft] = face.Shut;
        if ((uint)BlinkRight < (uint)weights.Length) weights[BlinkRight] = face.Shut;
        if ((uint)MouthOpen < (uint)weights.Length) weights[MouthOpen] = face.Open * mouthScale;
        if ((uint)MouthOh < (uint)weights.Length) weights[MouthOh] = face.Round * mouthScale;
    }
}

/// <summary>Resolved rig topology (canonical <see cref="Ue5HumanoidRig"/> <c>ue5-core-82</c>/<c>mpfb-123</c> by default, or custom humanoid/creature bone map) for a loaded mesh or multi-part assembly.</summary>
public sealed class MotionBankRigMap
{
    private readonly AnimationJointWeight[] upperBodyWeights;
    private readonly AnimationJointWeight[] lowerBodyWeights;
    private readonly AnimationJointWeight[] headWeights;
    private readonly MotionBankResolvedLegPair[] legPairs;
    private readonly JointTwist[] twists;

    private MotionBankRigMap(
        uint? root,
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
        string? defaultLegPairId,
        bool hasLegs,
        MotionBankResolvedLegPair[] legPairs,
        MotionBankFaceMorphs face,
        JointTwist[] twists,
        AnimationJointWeight[] upperBodyWeights,
        AnimationJointWeight[] lowerBodyWeights,
        AnimationJointWeight[] headWeights)
    {
        Root = root;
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
        DefaultLegPairId = defaultLegPairId;
        HasLegs = hasLegs;
        this.legPairs = legPairs;
        Face = face;
        this.twists = twists;
        this.upperBodyWeights = upperBodyWeights;
        this.lowerBodyWeights = lowerBodyWeights;
        this.headWeights = headWeights;
    }

    public uint? Root { get; }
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
    public string? DefaultLegPairId { get; }
    public bool HasLegs { get; }
    public IReadOnlyList<MotionBankResolvedLegPair> LegPairs => legPairs;
    public MotionBankFaceMorphs Face { get; }

    /// <summary>
    /// All resolved limb twists present on this skeleton (all 16 <see cref="Ue5HumanoidRig.Twists"/> — 8
    /// <see cref="JointTwistKind.Counter"/> upper-arm/thigh twists and 8 <see cref="JointTwistKind.Follow"/>
    /// forearm/calf twists — on canonical <c>ue5-core-82</c>, skipping missing optional twists cleanly on
    /// legacy or partial rigs).
    /// </summary>
    public IReadOnlyList<JointTwist> Twists => twists;

    public ReadOnlyMemory<AnimationJointWeight> UpperBodyWeights => upperBodyWeights;
    public ReadOnlyMemory<AnimationJointWeight> LowerBodyWeights => lowerBodyWeights;
    public ReadOnlyMemory<AnimationJointWeight> HeadWeights => headWeights;

    /// <summary>Copies this rig's resolved limb twists into <paramref name="destination"/> with zero allocations, returning how many were written.</summary>
    public int CopyTwists(Span<JointTwist> destination)
    {
        int count = Math.Min(twists.Length, destination.Length);
        twists.AsSpan(0, count).CopyTo(destination);
        return count;
    }

    public bool TryGetLegPair(string pairId, out MotionBankResolvedLegPair pair)
    {
        for (int i = 0; i < legPairs.Length; i++)
        {
            if (string.Equals(legPairs[i].Id, pairId, StringComparison.Ordinal))
            {
                pair = legPairs[i];
                return true;
            }
        }
        pair = default;
        return false;
    }

    internal static MotionBankRigMap Build(
        AnimationJointInfo[] joints,
        Dictionary<string, uint> index,
        JointPose[] rest,
        AnimationMorphTarget[] morphs,
        MotionBankBoneMap? boneMap = null)
    {
        uint? Find(string? mapped, params string[] fallbacks)
        {
            if (!string.IsNullOrWhiteSpace(mapped) && index.TryGetValue(mapped, out uint hitMapped)) return hitMapped;
            foreach (string name in fallbacks)
                if (!string.IsNullOrEmpty(name) && index.TryGetValue(name, out uint hit)) return hit;
            return null;
        }

        bool Under(uint joint, uint ancestor)
        {
            int guard = joints.Length;
            while (joint != ancestor && joint != uint.MaxValue && joint < (uint)joints.Length && guard-- > 0)
                joint = joints[joint].Parent;
            return joint == ancestor;
        }

        AnimationJointWeight[] Mask(Func<uint, bool> include)
        {
            List<AnimationJointWeight> list = [];
            for (uint i = 0; i < joints.Length; i++)
                if (include(i)) list.Add(new AnimationJointWeight(i, 1f));
            return [.. list];
        }

        // Resolve all present canonical Ue5HumanoidRig.Twists through Engine's RigTwist.Resolve (skipping absent joints cleanly).
        List<RigTwist> presentCanonicalTwists = new(Ue5HumanoidRig.Twists.Count);
        for (int i = 0; i < Ue5HumanoidRig.Twists.Count; i++)
        {
            RigTwist rt = Ue5HumanoidRig.Twists[i];
            if (index.ContainsKey(rt.Joint) && index.ContainsKey(rt.From) && index.ContainsKey(rt.To))
                presentCanonicalTwists.Add(rt);
        }
        JointTwist[] canonicalTwists = presentCanonicalTwists.Count > 0
            ? RigTwist.Resolve(joints, presentCanonicalTwists)
            : [];

        MotionBankArm? BuildArm(RigLimb canonicalLimb, MotionBankArmNames? mapped)
        {
            if (Find(mapped?.Upper, canonicalLimb.Upper) is not { } upper
                || Find(mapped?.Lower, canonicalLimb.Lower) is not { } lower
                || Find(mapped?.Hand, canonicalLimb.End) is not { } hand)
                return null;

            Vector3 shoulder = rest[upper].Model.Translation;
            Vector3 elbow = rest[lower].Model.Translation;
            Vector3 forearm = rest[hand].Model.Translation - elbow;
            float forearmLenSq = forearm.LengthSquared();
            float reach = Vector3.Distance(shoulder, elbow) + forearm.Length();

            RigTwist? expectedLower01 = null;
            RigTwist? expectedLower02 = null;
            RigTwist? expectedUpper01 = null;
            RigTwist? expectedUpper02 = null;
            for (int i = 0; i < Ue5HumanoidRig.Twists.Count; i++)
            {
                RigTwist rt = Ue5HumanoidRig.Twists[i];
                if (rt.Kind == JointTwistKind.Follow
                    && string.Equals(rt.From, canonicalLimb.Lower, StringComparison.Ordinal)
                    && string.Equals(rt.To, canonicalLimb.End, StringComparison.Ordinal))
                {
                    if (expectedLower01 is null) expectedLower01 = rt;
                    else if (expectedLower02 is null) expectedLower02 = rt;
                }
                else if (rt.Kind == JointTwistKind.Counter
                    && string.Equals(rt.From, canonicalLimb.Upper, StringComparison.Ordinal)
                    && string.Equals(rt.To, canonicalLimb.Lower, StringComparison.Ordinal))
                {
                    if (expectedUpper01 is null) expectedUpper01 = rt;
                    else if (expectedUpper02 is null) expectedUpper02 = rt;
                }
            }

            JointTwist? FindCanonical(RigTwist? expected)
            {
                if (expected is null) return null;
                uint expectedFrom = expected.Kind == JointTwistKind.Follow ? lower : upper;
                uint expectedTo = expected.Kind == JointTwistKind.Follow ? hand : lower;
                for (int i = 0; i < canonicalTwists.Length; i++)
                {
                    if (ReferenceEquals(presentCanonicalTwists[i], expected)
                        && canonicalTwists[i].From == expectedFrom
                        && canonicalTwists[i].To == expectedTo)
                    {
                        return canonicalTwists[i];
                    }
                }
                return null;
            }

            JointTwist? ForearmTwist(string? mappedTwist, RigTwist? expectedCanonical)
            {
                if (string.IsNullOrWhiteSpace(mappedTwist))
                    return FindCanonical(expectedCanonical);

                if (!index.TryGetValue(mappedTwist, out uint j))
                    return FindCanonical(expectedCanonical);

                for (int i = 0; i < canonicalTwists.Length; i++)
                {
                    JointTwist tw = canonicalTwists[i];
                    if (tw.Joint == j && tw.From == lower && tw.To == hand && tw.Kind == JointTwistKind.Follow)
                        return tw;
                }

                // Custom/non-canonical mapped arm twist: derive twist share geometrically from rest pose.
                float share = forearmLenSq > 1e-8f
                    ? Math.Clamp(Vector3.Dot(rest[j].Model.Translation - elbow, forearm) / forearmLenSq, 0f, 1f)
                    : 0.5f;
                return new JointTwist(j, lower, hand, share, JointTwistKind.Follow);
            }

            bool isRight = string.Equals(canonicalLimb.End, Ue5HumanoidRig.RightArm.End, StringComparison.Ordinal);
            string suffix = isRight ? "_r" : "_l";
            MotionBankHandFrame? handFrame =
                index.TryGetValue($"middle_01{suffix}", out uint mid01)
                && index.TryGetValue($"index_01{suffix}", out uint idx01)
                && index.TryGetValue($"pinky_01{suffix}", out uint pnk01)
                    ? MotionBankHandFrame.TryFromRestPose(rest, hand, mid01, idx01, pnk01, isRight)
                    : null;

            return new MotionBankArm(
                upper,
                lower,
                hand,
                reach,
                ForearmTwist(mapped?.Twist01, expectedLower01),
                ForearmTwist(mapped?.Twist02, expectedLower02))
            {
                UpperTwist01 = FindCanonical(expectedUpper01),
                UpperTwist02 = FindCanonical(expectedUpper02),
                HandFrame = handFrame,
            };
        }

        int MorphIndex(string? mapped, params string[] fallbacks)
        {
            if (!string.IsNullOrWhiteSpace(mapped))
            {
                for (int i = 0; i < morphs.Length; i++)
                    if (string.Equals(morphs[i].Name, mapped, StringComparison.Ordinal)) return i;
            }
            foreach (string name in fallbacks)
            {
                for (int i = 0; i < morphs.Length; i++)
                    if (string.Equals(morphs[i].Name, name, StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        static LegNames ToLegNames(in MotionBankLegNames leg) =>
            new(leg.Thigh, leg.Calf, leg.Foot, leg.Ball) { BendSign = leg.EffectiveBendSign };

        bool HasLeg(in LegNames leg) =>
            index.ContainsKey(leg.Thigh)
            && index.ContainsKey(leg.Calf)
            && index.ContainsKey(leg.Foot)
            && (string.IsNullOrWhiteSpace(leg.Ball) || index.ContainsKey(leg.Ball));

        IReadOnlyList<string> spine = Ue5HumanoidRig.Spine;
        uint? root = Find(null, Ue5HumanoidRig.Root);
        uint? pelvis = Find(boneMap?.Pelvis, Ue5HumanoidRig.Pelvis);
        uint? spine01 = Find(boneMap?.Spine01, spine[0]);
        uint? spine02 = Find(boneMap?.Spine02, spine[1]);
        uint? neck01 = Find(boneMap?.Neck01, spine[5]);
        uint? head = Find(boneMap?.Head, Ue5HumanoidRig.Head);

        AnimationJointWeight[] upper = spine02 is { } ribs ? Mask(j => Under(j, ribs)) : [];
        AnimationJointWeight[] lower = pelvis is { } p && spine01 is { } s1 ? Mask(j => Under(j, p) && !Under(j, s1)) : [];
        AnimationJointWeight[] heads = neck01 is { } n ? Mask(j => Under(j, n)) : [];

        MotionBankArm? leftArm = BuildArm(Ue5HumanoidRig.LeftArm, boneMap?.LeftArm);
        MotionBankArm? rightArm = BuildArm(Ue5HumanoidRig.RightArm, boneMap?.RightArm);

        List<JointTwist> resolvedTwists = [.. canonicalTwists];

        static void AppendCustomArmTwists(List<JointTwist> list, MotionBankArm? arm)
        {
            if (arm is not { } a) return;
            TryAdd(list, a.Twist01);
            TryAdd(list, a.Twist02);
            TryAdd(list, a.UpperTwist01);
            TryAdd(list, a.UpperTwist02);

            static void TryAdd(List<JointTwist> dst, JointTwist? candidate)
            {
                if (candidate is not { } tw) return;
                for (int i = 0; i < dst.Count; i++)
                    if (dst[i].Joint == tw.Joint) return;
                dst.Add(tw);
            }
        }

        AppendCustomArmTwists(resolvedTwists, leftArm);
        AppendCustomArmTwists(resolvedTwists, rightArm);

        MotionBankResolvedLegPair[] pairs;
        LegNames leftLeg;
        LegNames rightLeg;
        string? defaultLegPairId = null;
        if (boneMap?.LegPairs is { Count: > 0 } mappedPairs)
        {
            pairs = new MotionBankResolvedLegPair[mappedPairs.Count];
            for (int i = 0; i < mappedPairs.Count; i++)
            {
                LegNames l = ToLegNames(mappedPairs[i].Left);
                LegNames r = ToLegNames(mappedPairs[i].Right);
                pairs[i] = new MotionBankResolvedLegPair(mappedPairs[i].Id, l, r, HasLeg(l) && HasLeg(r));
            }
            leftLeg = boneMap.LeftLeg is { } explicitLeft ? ToLegNames(explicitLeft) : pairs[0].Left;
            rightLeg = boneMap.RightLeg is { } explicitRight ? ToLegNames(explicitRight) : pairs[0].Right;
            for (int i = 0; i < pairs.Length; i++)
            {
                if (pairs[i].Left == leftLeg && pairs[i].Right == rightLeg)
                {
                    defaultLegPairId = pairs[i].Id;
                    break;
                }
            }
        }
        else
        {
            leftLeg = boneMap?.LeftLeg is { } ml
                ? ToLegNames(ml)
                : new LegNames(Ue5HumanoidRig.LeftLeg.Upper, Ue5HumanoidRig.LeftLeg.Lower, Ue5HumanoidRig.LeftLeg.End, Ue5HumanoidRig.LeftBall);
            rightLeg = boneMap?.RightLeg is { } mr
                ? ToLegNames(mr)
                : new LegNames(Ue5HumanoidRig.RightLeg.Upper, Ue5HumanoidRig.RightLeg.Lower, Ue5HumanoidRig.RightLeg.End, Ue5HumanoidRig.RightBall);
            pairs = [new MotionBankResolvedLegPair("legs", leftLeg, rightLeg, HasLeg(leftLeg) && HasLeg(rightLeg))];
        }

        IReadOnlyList<string> canonicalFace = Ue5HumanoidRig.FaceMorphs;
        MotionBankFaceMorphNames? fm = boneMap?.FaceMorphs;
        MotionBankFaceMorphs face = new(
            MorphIndex(fm?.BlinkLeft, canonicalFace[0], "blink_l"),
            MorphIndex(fm?.BlinkRight, canonicalFace[1], "blink_r"),
            MorphIndex(fm?.MouthOpen, canonicalFace[2]),
            MorphIndex(fm?.MouthOh, canonicalFace[3]),
            MorphIndex(fm?.MouthSmile, canonicalFace[4]),
            MorphIndex(fm?.MouthFrown, canonicalFace[5]),
            MorphIndex(fm?.BrowUp, canonicalFace[6]),
            MorphIndex(fm?.BrowFurrow, canonicalFace[7]),
            morphs.Length);

        return new MotionBankRigMap(
            root,
            pelvis,
            spine01,
            spine02,
            neck01,
            head,
            Find(boneMap?.EyeLeft, Ue5HumanoidRig.LeftEye, "eye.L"),
            Find(boneMap?.EyeRight, Ue5HumanoidRig.RightEye, "eye.R"),
            leftArm,
            rightArm,
            leftLeg,
            rightLeg,
            defaultLegPairId,
            HasLeg(leftLeg) && HasLeg(rightLeg),
            pairs,
            face,
            [.. resolvedTwists],
            upper,
            lower,
            heads);
    }
}
