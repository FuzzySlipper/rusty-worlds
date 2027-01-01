using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Presentation;

namespace Crossroads.FieldOfWar;

internal enum SoldierTier : byte { None, Near, Mid, Far }

internal enum RigMode : byte { Pruned22, Full125 }

/// <summary>
/// Pre-admits all soldier meshes (near ~3,100 tris, mid merged ~1,000 tris in 22-joint and 125-joint variants) and
/// shared Motion Studio clip packs once before the battle begins, derives anatomical <see cref="MotionBankHandFrame"/>
/// bases for <c>hand_r</c> weapon grips, and manages per-soldier <see cref="AnimationInstance"/> lifecycle driven by
/// <see cref="MotionSequence"/> / <see cref="MotionFrame"/> including pausing hidden, still, or fallen soldiers.
/// </summary>
internal sealed class SoldierLooks : IDisposable
{
    internal const string RightHandJointName = "hand_r";

    internal sealed class SkinnedAsset
    {
        internal required RenderResource Mesh;
        internal required Appearance Look;
        internal required uint HandRJoint;
        internal required uint HandLJoint;
        internal required MotionBankHandFrame RightHandFrame;
        internal required bool DerivedHandFrameFromFingers;
        internal required Dictionary<string, float> ClipDurations;
        internal required bool HasLoad;
        internal required bool HasAim;
        internal required bool HasFall;
        internal required bool HasStagger;
        internal required bool HasStaggerLeft;
        internal required bool HasStaggerRight;
        internal required bool HasFlinch;
        internal required bool HasReady;
        internal required bool HasGuard;
        internal required bool HasThrust;
        internal required bool HasCutRight;
        internal required bool HasCutAbove;

        internal float ClipDuration(string name, float fallbackSeconds) =>
            ClipDurations.TryGetValue(name, out float duration) && duration > 0f ? duration : fallbackSeconds;
    }

    internal sealed class AnimatedSlot
    {
        internal SoldierTier Tier;
        internal RigMode Rig;
        internal int Variant;
        internal BattleSide Side;
        internal AnimationInstance? Instance;
        internal string Clip = "";
        internal float Rate;
        internal bool Loop;
        internal bool Paused;
        internal bool Sampled;
        internal float SampleAt;
    }

    private static readonly string[] BlueNearFiles = ["people/soldier-blue-a.glb", "people/soldier-blue-b.glb"];
    private static readonly string[] RedNearFiles = ["people/soldier-red-a.glb", "people/soldier-red-b.glb"];
    private static readonly string[] BlueMid22Files = ["people/soldier-blue-a-mid.glb", "people/soldier-blue-b-mid.glb"];
    private static readonly string[] RedMid22Files = ["people/soldier-red-a-mid.glb", "people/soldier-red-b-mid.glb"];
    private const string BlueMid125File = "people/soldier-blue-a-mid125.glb";
    private const string RedMid125File = "people/soldier-red-a-mid125.glb";
    private const string MotionsFile = "people/tall-man-motions.glb";
    private const string FightsFile = "people/tall-man-fights.glb";
    private const string LoadFile = "people/soldier-load.glb";

    private readonly IEngineContext engine;
    private readonly RenderResource motionsPack, fightsPack, loadPack;
    private readonly SkinnedAsset[,] near = new SkinnedAsset[2, 2];
    private readonly SkinnedAsset[,] mid22 = new SkinnedAsset[2, 2];
    private readonly SkinnedAsset[] mid125 = new SkinnedAsset[2];
    private readonly List<IDisposable> owned = [];

    internal SoldierLooks(IEngineContext engine)
    {
        this.engine = engine;
        motionsPack = OpenClipPack(MotionsFile);
        fightsPack = OpenClipPack(FightsFile);
        loadPack = OpenClipPack(LoadFile);
        for (int v = 0; v < 2; v++)
        {
            near[(int)BattleSide.Blue, v] = OpenSkinned(BlueNearFiles[v], fallbackHandFrame: null);
            near[(int)BattleSide.Red, v] = OpenSkinned(RedNearFiles[v], fallbackHandFrame: null);
            // Pruned 22-joint Mid meshes keep the exact same hand_r bone frame as their Near parent rig.
            mid22[(int)BattleSide.Blue, v] = OpenSkinned(BlueMid22Files[v], near[(int)BattleSide.Blue, v].RightHandFrame);
            mid22[(int)BattleSide.Red, v] = OpenSkinned(RedMid22Files[v], near[(int)BattleSide.Red, v].RightHandFrame);
        }
        mid125[(int)BattleSide.Blue] = OpenSkinned(BlueMid125File, near[(int)BattleSide.Blue, 0].RightHandFrame);
        mid125[(int)BattleSide.Red] = OpenSkinned(RedMid125File, near[(int)BattleSide.Red, 0].RightHandFrame);
        HasLoadClip = near[0, 0].HasLoad;
        ReferenceAsset = near[0, 0];
    }

    /// <summary>True when the standalone soldier-load clip pack bound cleanly onto the soldier rigs.</summary>
    internal bool HasLoadClip { get; }
    /// <summary>Reference Near skinned asset providing shared clip durations and anatomical hand frame.</summary>
    internal SkinnedAsset ReferenceAsset { get; }
    internal int LiveInstances { get; private set; }
    internal int TotalCreated { get; private set; }
    internal int TotalDisposed { get; private set; }

    internal SkinnedAsset AssetOf(BattleSide side, SoldierTier tier, RigMode rig, int variant)
    {
        int s = (int)side, v = variant & 1;
        if (tier == SoldierTier.Near) return near[s, v];
        return rig == RigMode.Full125 ? mid125[s] : mid22[s, v];
    }

    internal Appearance AppearanceOf(BattleSide side, SoldierTier tier, RigMode rig, int variant) =>
        AssetOf(side, tier, rig, variant).Look;

    /// <summary>Samples model-space <c>hand_r</c> and <c>hand_l</c> transforms at a clip pose for exact grip alignment.</summary>
    internal (Transform HandR, Transform HandL) SampleHandsInClip(SkinnedAsset asset, string clipName, float normalizedTime)
    {
        int jointCount = engine.Animation.ReadJoints(asset.Mesh).Length;
        string clip = ResolveClip(asset, clipName);
        float duration = asset.ClipDuration(clip, 1f);
        float sampleSeconds = Math.Clamp(normalizedTime, 0f, 1f) * duration;
        JointPose[] pose = engine.Animation.SampleModelJointPose(
            AnimationModelPoseSampleRequest.OfClip(asset.Mesh, clip, sampleSeconds, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)),
            new JointPose[jointCount]).ToArray();
        Transform handR = asset.HandRJoint < (uint)pose.Length ? pose[(int)asset.HandRJoint].Model : new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One);
        Transform handL = asset.HandLJoint < (uint)pose.Length ? pose[(int)asset.HandLJoint].Model : handR;
        return (handR, handL);
    }

    /// <summary>Attempts to read the live world-space transform of <c>hand_r</c> for a currently animated soldier.</summary>
    internal bool TryReadRightHandWorld(AnimatedSlot slot, out Transform worldTransform)
    {
        worldTransform = default;
        if (slot.Instance is not { } inst || slot.Tier is not (SoldierTier.Near or SoldierTier.Mid))
            return false;

        SkinnedAsset asset = AssetOf(slot.Side, slot.Tier, slot.Rig, slot.Variant);
        ReadOnlySpan<JointPose> joints = engine.Animation.ReadJointPose(inst).Joints.Span;
        if (asset.HandRJoint >= (uint)joints.Length)
            return false;

        worldTransform = joints[(int)asset.HandRJoint].World;
        return float.IsFinite(worldTransform.Translation.X)
            && float.IsFinite(worldTransform.Translation.Y)
            && float.IsFinite(worldTransform.Translation.Z);
    }

    /// <summary>Disposes any old animation instance when a soldier changes skinned mesh or drops to static/hidden.</summary>
    internal void ResetSlot(AnimatedSlot slot)
    {
        if (slot.Instance is not null)
        {
            slot.Instance.Dispose();
            LiveInstances--;
            TotalDisposed++;
        }
        slot.Instance = null;
        slot.Tier = SoldierTier.None;
        slot.Clip = "";
        slot.Rate = 0f;
        slot.Loop = false;
        slot.Paused = false;
        slot.Sampled = false;
    }

    /// <summary>
    /// Updates one skinned soldier's animation from a <see cref="MotionSequence"/> <see cref="MotionFrame"/> after its
    /// <see cref="AppearanceFact"/> has been published. Hidden, still, or settled fallen soldiers are explicitly paused
    /// so the Engine skips posing them.
    /// </summary>
    internal void SyncAnimation(
        AnimatedSlot slot,
        ulong objectId,
        BattleSide side,
        SoldierTier tier,
        RigMode rig,
        int variant,
        bool visible,
        in MotionFrame frame,
        bool sequenceCompleted,
        bool pauseWhenStill)
    {
        if (tier is not (SoldierTier.Near or SoldierTier.Mid))
        {
            if (slot.Instance is not null) ResetSlot(slot);
            return;
        }

        SkinnedAsset asset = AssetOf(side, tier, rig, variant);
        bool meshChanged = slot.Instance is null
            || slot.Tier != tier
            || slot.Rig != rig
            || slot.Side != side
            || ((tier == SoldierTier.Near || rig == RigMode.Pruned22) && slot.Variant != (variant & 1));
        if (meshChanged)
        {
            ResetSlot(slot);
            if (!visible) return; // Don't even allocate an AnimationInstance until first shown.
            slot.Instance = engine.Animation.CreateInstance(new AnimationInstanceRequest(asset.Look, objectId));
            LiveInstances++;
            TotalCreated++;
            slot.Tier = tier;
            slot.Rig = rig;
            slot.Side = side;
            slot.Variant = variant & 1;
        }

        AnimationInstance inst = slot.Instance!;
        if (!visible)
        {
            if (!slot.Paused)
            {
                engine.Animation.SetPlayback(new AnimationPlaybackRequest(inst, AnimationPlaybackKind.Pause, "", AnimationLoopMode.Repeat, 0f, 1f, false, 0f, false, 0f));
                slot.Paused = true;
            }
            return;
        }

        string clip = ResolveClip(asset, frame.HasClip ? frame.Clip : "Standing-Idle");
        float normTime = Math.Clamp(frame.NormalizedTime, 0f, 0.99f);

        // Settled HoldEnd clips (such as completed Fall) hold their final pose with Sample + Pause so they cost zero per-frame posing.
        if (frame.HoldEnd && sequenceCompleted)
        {
            if (!slot.Sampled || slot.Clip != clip || MathF.Abs(slot.SampleAt - normTime) > 0.02f)
            {
                engine.Animation.SetPlayback(new AnimationPlaybackRequest(inst, AnimationPlaybackKind.Sample, clip, AnimationLoopMode.Once, 0f, 1f, false, 0f, false, normTime));
                engine.Animation.SetPlayback(new AnimationPlaybackRequest(inst, AnimationPlaybackKind.Pause, "", AnimationLoopMode.Once, 0f, 1f, false, 0f, false, 0f));
                slot.Clip = clip;
                slot.Rate = 0f;
                slot.Loop = false;
                slot.Sampled = true;
                slot.SampleAt = normTime;
                slot.Paused = true;
            }
            return;
        }

        if (pauseWhenStill)
        {
            if (!slot.Sampled || slot.Clip != clip)
            {
                engine.Animation.SetPlayback(new AnimationPlaybackRequest(inst, AnimationPlaybackKind.Sample, clip, AnimationLoopMode.Repeat, 0f, 1f, false, 0f, false, normTime));
                engine.Animation.SetPlayback(new AnimationPlaybackRequest(inst, AnimationPlaybackKind.Pause, "", AnimationLoopMode.Repeat, 0f, 1f, false, 0f, false, 0f));
                slot.Clip = clip;
                slot.Rate = 0f;
                slot.Loop = frame.Loop;
                slot.Sampled = true;
                slot.SampleAt = normTime;
                slot.Paused = true;
            }
            return;
        }

        bool needsStart = frame.Changed
            || slot.Clip != clip
            || slot.Sampled
            || slot.Loop != frame.Loop
            || MathF.Abs(slot.Rate - frame.Rate) > 0.06f;
        if (needsStart)
        {
            bool restart = frame.Changed || slot.Clip != clip || slot.Sampled;
            bool crossFade = restart && slot.Clip.Length > 0 && !slot.Sampled && frame.CrossfadeSeconds > 0f;
            float fade = crossFade ? frame.CrossfadeSeconds : 0f;
            engine.Animation.SetPlayback(new AnimationPlaybackRequest(
                inst,
                AnimationPlaybackKind.Play,
                clip,
                frame.Loop ? AnimationLoopMode.Repeat : AnimationLoopMode.Once,
                frame.Rate,
                1f,
                restart,
                fade,
                crossFade,
                normTime));
            slot.Clip = clip;
            slot.Rate = frame.Rate;
            slot.Loop = frame.Loop;
            slot.Sampled = false;
            slot.Paused = false;
        }
        else if (slot.Paused)
        {
            engine.Animation.SetPlayback(new AnimationPlaybackRequest(
                inst,
                AnimationPlaybackKind.Resume,
                "",
                frame.Loop ? AnimationLoopMode.Repeat : AnimationLoopMode.Once,
                frame.Rate,
                1f,
                false,
                0f,
                false,
                0f));
            slot.Paused = false;
        }
    }

    private static string ResolveClip(SkinnedAsset asset, string wanted) => wanted switch
    {
        "Load" => asset.HasLoad ? "Load" : asset.HasReady ? "Ready" : "Standing-Idle",
        "Aim" => asset.HasAim ? "Aim" : "Standing-Idle",
        "Fall" => asset.HasFall ? "Fall" : "Lie",
        "Stagger" => asset.HasStagger ? "Stagger" : "Standing-Idle",
        "Stagger-Left" => asset.HasStaggerLeft ? "Stagger-Left" : asset.HasStagger ? "Stagger" : "Standing-Idle",
        "Stagger-Right" => asset.HasStaggerRight ? "Stagger-Right" : asset.HasStagger ? "Stagger" : "Standing-Idle",
        "Flinch" => asset.HasFlinch ? "Flinch" : "Standing-Idle",
        "Ready" => asset.HasReady ? "Ready" : "Standing-Idle",
        "Guard" => asset.HasGuard ? "Guard" : asset.HasReady ? "Ready" : "Standing-Idle",
        "Thrust" => asset.HasThrust ? "Thrust" : asset.HasReady ? "Ready" : "Standing-Idle",
        "Cut-Right" => asset.HasCutRight ? "Cut-Right" : asset.HasReady ? "Ready" : "Standing-Idle",
        "Cut-Above" => asset.HasCutAbove ? "Cut-Above" : asset.HasReady ? "Ready" : "Standing-Idle",
        _ => wanted,
    };

    private RenderResource OpenClipPack(string file)
    {
        using ContentReference r = engine.Content.OpenReference(new(file));
        RenderResource pack = engine.Animation.OpenAnimationClipPackFromContent(new(r));
        owned.Add(pack);
        return pack;
    }

    private SkinnedAsset OpenSkinned(string file, MotionBankHandFrame? fallbackHandFrame)
    {
        using ContentReference r = engine.Content.OpenReference(new(file));
        RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(r));
        owned.Add(mesh);
        engine.Animation.AssociateAnimationClipPackByJointNames(new AnimationClipPackAssociationRequest(mesh, motionsPack, "crossroads/FieldOfWar/make-soldiers.mjs", "MIT"));
        engine.Animation.AssociateAnimationClipPackByJointNames(new AnimationClipPackAssociationRequest(mesh, fightsPack, "crossroads/FieldOfWar/make-soldiers.mjs", "MIT"));
        engine.Animation.AssociateAnimationClipPackByJointNames(new AnimationClipPackAssociationRequest(mesh, loadPack, "crossroads/FieldOfWar/make-soldiers.mjs", "MIT"));

        ReadOnlySpan<AnimationClipInfo> clips = engine.Animation.ReadClips(mesh).Span;
        Dictionary<string, float> durations = new(clips.Length, StringComparer.Ordinal);
        for (int i = 0; i < clips.Length; i++)
            durations[clips[i].Id] = clips[i].DurationSeconds;

        AnimationJointInfo[] joints = engine.Animation.ReadJoints(mesh).ToArray();
        Dictionary<string, uint> byName = new(joints.Length, StringComparer.Ordinal);
        for (uint i = 0; i < joints.Length; i++)
            byName[joints[i].Id] = i;

        uint handR = byName.TryGetValue(RightHandJointName, out uint foundHandR) ? foundHandR : 0u;
        uint handL = byName.TryGetValue("hand_l", out uint foundHandL) ? foundHandL : handR;
        MotionBankHandFrame? derived = null;
        if (byName.TryGetValue(RightHandJointName, out uint hIdx)
            && byName.TryGetValue("middle_01_r", out uint midIdx)
            && byName.TryGetValue("index_01_r", out uint idxIdx)
            && byName.TryGetValue("pinky_01_r", out uint pnkIdx))
        {
            JointPose[] restPose = engine.Animation.SampleModelJointPose(
                AnimationModelPoseSampleRequest.OfClip(mesh, "", 0f, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)),
                new JointPose[joints.Length]).ToArray();
            derived = MotionBankHandFrame.TryFromRestPose(restPose, hIdx, midIdx, idxIdx, pnkIdx, isRight: true);
        }

        MotionBankHandFrame handFrame = derived
            ?? fallbackHandFrame
            ?? new MotionBankHandFrame(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, IsRight: true);

        Appearance look = engine.Animation.CreateAnimatedMeshAppearance(new AnimatedMeshAppearanceRequest(mesh));
        owned.Add(look);
        return new SkinnedAsset
        {
            Mesh = mesh,
            Look = look,
            HandRJoint = handR,
            HandLJoint = handL,
            RightHandFrame = handFrame,
            DerivedHandFrameFromFingers = derived.HasValue,
            ClipDurations = durations,
            HasLoad = durations.ContainsKey("Load"),
            HasAim = durations.ContainsKey("Aim"),
            HasFall = durations.ContainsKey("Fall"),
            HasStagger = durations.ContainsKey("Stagger"),
            HasStaggerLeft = durations.ContainsKey("Stagger-Left"),
            HasStaggerRight = durations.ContainsKey("Stagger-Right"),
            HasFlinch = durations.ContainsKey("Flinch"),
            HasReady = durations.ContainsKey("Ready"),
            HasGuard = durations.ContainsKey("Guard"),
            HasThrust = durations.ContainsKey("Thrust"),
            HasCutRight = durations.ContainsKey("Cut-Right"),
            HasCutAbove = durations.ContainsKey("Cut-Above"),
        };
    }

    public void Dispose()
    {
        for (int i = owned.Count - 1; i >= 0; i--) owned[i].Dispose();
        owned.Clear();
    }
}
