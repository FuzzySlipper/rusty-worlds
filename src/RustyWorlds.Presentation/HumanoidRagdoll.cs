using System.Numerics;
using Rusty.Engine;

namespace RustyWorlds.Presentation;

/// <summary>Anatomical impact regions on a <see cref="HumanoidRagdollRig"/> for directional knockback impulses and pose queries.</summary>
public enum RagdollRegion
{
    Pelvis,
    Chest,
    Head,
    LeftArm,
    RightArm,
    LeftLeg,
    RightLeg,
}

/// <summary>Game-supplied physical tuning for spawning a <see cref="HumanoidRagdoll"/> on Rusty Engine's <see cref="IDynamicsService"/>.</summary>
public readonly record struct HumanoidRagdollTuning(
    uint CollisionGroups,
    uint CollisionMask,
    float Friction,
    float Restitution,
    float LinearDamping,
    float AngularDamping,
    float Blend)
{
    /// <summary>Initializes balanced default humanoid ragdoll tuning (full blend, grounded friction, low bounce, steady settling).</summary>
    public HumanoidRagdollTuning()
        : this(
            CollisionGroups: 1u,
            CollisionMask: uint.MaxValue,
            Friction: 0.7f,
            Restitution: 0.05f,
            LinearDamping: 0.35f,
            AngularDamping: 0.8f,
            Blend: 1f)
    {
    }

    /// <summary>Balanced default humanoid ragdoll tuning (full blend, grounded friction, low bounce, steady settling).</summary>
    public static HumanoidRagdollTuning Default => new();
}

/// <summary>
/// Shared, immutable per-skeleton humanoid ragdoll template resolved dynamically from <see cref="IAnimationService.ReadJoints"/>
/// using canonical <see cref="Ue5HumanoidRig"/> joint names (<c>ue5-core-82</c>).
/// </summary>
/// <remarks>
/// Builds 11 anatomically proportioned rigid bodies (pelvis, chest, head, left/right upper &amp; lower arms, left/right
/// thighs &amp; calves; ~76.5 kg total at scale 1) connected by 10 constrained cone/hinge <see cref="DynamicsRagdollLink"/>s.
/// One template can be shared across every actor sharing that skeleton.
/// </remarks>
public sealed class HumanoidRagdollRig
{
    private readonly DynamicsRagdollBone[] bones;
    private readonly DynamicsRagdollLink[] links;

    private HumanoidRagdollRig(
        DynamicsRagdollBone[] bones,
        DynamicsRagdollLink[] links,
        float scale,
        uint pelvisBone,
        uint chestBone,
        uint headBone,
        uint leftArmBone,
        uint rightArmBone,
        uint leftLegBone,
        uint rightLegBone,
        uint leftForearmBone,
        uint rightForearmBone,
        uint leftCalfBone,
        uint rightCalfBone)
    {
        this.bones = bones;
        this.links = links;
        Scale = scale;
        PelvisBone = pelvisBone;
        ChestBone = chestBone;
        HeadBone = headBone;
        LeftArmBone = leftArmBone;
        RightArmBone = rightArmBone;
        LeftLegBone = leftLegBone;
        RightLegBone = rightLegBone;
        LeftForearmBone = leftForearmBone;
        RightForearmBone = rightForearmBone;
        LeftCalfBone = leftCalfBone;
        RightCalfBone = rightCalfBone;
    }

    /// <summary>Engine ragdoll bone definitions ready for <see cref="DynamicsRagdollRequest"/>.</summary>
    public ReadOnlyMemory<DynamicsRagdollBone> Bones => bones;

    /// <summary>Engine ragdoll joint links ready for <see cref="DynamicsRagdollRequest"/>.</summary>
    public ReadOnlyMemory<DynamicsRagdollLink> Links => links;

    /// <summary>Number of rigid-body bones in this ragdoll template.</summary>
    public int BoneCount => bones.Length;

    /// <summary>Number of constrained joint links in this ragdoll template.</summary>
    public int LinkCount => links.Length;

    /// <summary>Uniform skeleton scale used when sizing capsules.</summary>
    public float Scale { get; }

    /// <summary>Bone index in <see cref="Bones"/> for the pelvis (ragdoll root).</summary>
    public uint PelvisBone { get; }

    /// <summary>Bone index in <see cref="Bones"/> for the upper torso / chest.</summary>
    public uint ChestBone { get; }

    /// <summary>Bone index in <see cref="Bones"/> for the head.</summary>
    public uint HeadBone { get; }

    /// <summary>Bone index in <see cref="Bones"/> for the left upper arm.</summary>
    public uint LeftArmBone { get; }

    /// <summary>Bone index in <see cref="Bones"/> for the right upper arm.</summary>
    public uint RightArmBone { get; }

    /// <summary>Bone index in <see cref="Bones"/> for the left thigh.</summary>
    public uint LeftLegBone { get; }

    /// <summary>Bone index in <see cref="Bones"/> for the right thigh.</summary>
    public uint RightLegBone { get; }

    /// <summary>Bone index in <see cref="Bones"/> for the left forearm.</summary>
    public uint LeftForearmBone { get; }

    /// <summary>Bone index in <see cref="Bones"/> for the right forearm.</summary>
    public uint RightForearmBone { get; }

    /// <summary>Bone index in <see cref="Bones"/> for the left calf.</summary>
    public uint LeftCalfBone { get; }

    /// <summary>Bone index in <see cref="Bones"/> for the right calf.</summary>
    public uint RightCalfBone { get; }

    /// <summary>Maps a <see cref="RagdollRegion"/> to its bone index in <see cref="Bones"/>.</summary>
    public uint BoneFor(RagdollRegion region) => region switch
    {
        RagdollRegion.Pelvis => PelvisBone,
        RagdollRegion.Chest => ChestBone,
        RagdollRegion.Head => HeadBone,
        RagdollRegion.LeftArm => LeftArmBone,
        RagdollRegion.RightArm => RightArmBone,
        RagdollRegion.LeftLeg => LeftLegBone,
        RagdollRegion.RightLeg => RightLegBone,
        _ => throw new ArgumentOutOfRangeException(nameof(region), region, "Unknown ragdoll region."),
    };

    /// <summary>
    /// Resolves a canonical 11-bone humanoid ragdoll template from a mesh's joint table (as returned by
    /// <see cref="IAnimationService.ReadJoints"/>). Works regardless of joint ordering.
    /// </summary>
    /// <param name="joints">Skeleton joints read from the animated mesh.</param>
    /// <param name="scale">Uniform character scale multiplier (must be positive).</param>
    /// <param name="massScale">Uniform mass multiplier (defaults to <c>scale^3</c> when omitted or non-positive).</param>
    public static HumanoidRagdollRig Resolve(
        ReadOnlySpan<AnimationJointInfo> joints,
        float scale = 1f,
        float massScale = 0f)
    {
        if (!TryResolve(joints, out HumanoidRagdollRig? rig, out string? missing, scale, massScale))
            throw new InvalidOperationException($"Skeleton cannot form a canonical humanoid ragdoll: missing required joint '{missing}'.");
        return rig!;
    }

    /// <summary>Attempts to resolve a canonical humanoid ragdoll template, returning false cleanly for non-humanoid rigs.</summary>
    public static bool TryResolve(
        ReadOnlySpan<AnimationJointInfo> joints,
        out HumanoidRagdollRig? rig,
        float scale = 1f,
        float massScale = 0f) =>
        TryResolve(joints, out rig, out _, scale, massScale);

    private static bool TryResolve(
        ReadOnlySpan<AnimationJointInfo> joints,
        out HumanoidRagdollRig? rig,
        out string? missingJoint,
        float scale,
        float massScale)
    {
        if (!float.IsFinite(scale) || scale <= 0f)
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "Ragdoll scale must be positive and finite.");

        float effectiveMassScale = float.IsFinite(massScale) && massScale > 0f
            ? massScale
            : scale * scale * scale;

        rig = null;
        missingJoint = null;

        bool Find(ReadOnlySpan<AnimationJointInfo> table, string name, out uint index)
        {
            for (int i = 0; i < table.Length; i++)
            {
                if (string.Equals(table[i].Id, name, StringComparison.Ordinal))
                {
                    index = (uint)i;
                    return true;
                }
            }
            index = 0;
            return false;
        }

        bool FindFirst(ReadOnlySpan<AnimationJointInfo> table, out uint index, string first, string? second = null, string? third = null)
        {
            if (Find(table, first, out index)) return true;
            if (second is not null && Find(table, second, out index)) return true;
            if (third is not null && Find(table, third, out index)) return true;
            return false;
        }

        if (!Find(joints, Ue5HumanoidRig.Pelvis, out uint pelvis)) { missingJoint = Ue5HumanoidRig.Pelvis; return false; }
        if (!FindFirst(joints, out uint chest, "spine_02", "spine_03", "spine_01")) { missingJoint = "spine_02"; return false; }
        if (!Find(joints, Ue5HumanoidRig.Head, out uint head)) { missingJoint = Ue5HumanoidRig.Head; return false; }
        uint chestEnd = FindFirst(joints, out uint neckOrUpperSpine, "neck_01", "spine_05", "spine_03") && neckOrUpperSpine != chest
            ? neckOrUpperSpine
            : head;

        if (!Find(joints, Ue5HumanoidRig.LeftArm.Upper, out uint upperArmL)) { missingJoint = Ue5HumanoidRig.LeftArm.Upper; return false; }
        if (!Find(joints, Ue5HumanoidRig.LeftArm.Lower, out uint lowerArmL)) { missingJoint = Ue5HumanoidRig.LeftArm.Lower; return false; }
        if (!Find(joints, Ue5HumanoidRig.LeftArm.End, out uint handL)) { missingJoint = Ue5HumanoidRig.LeftArm.End; return false; }

        if (!Find(joints, Ue5HumanoidRig.RightArm.Upper, out uint upperArmR)) { missingJoint = Ue5HumanoidRig.RightArm.Upper; return false; }
        if (!Find(joints, Ue5HumanoidRig.RightArm.Lower, out uint lowerArmR)) { missingJoint = Ue5HumanoidRig.RightArm.Lower; return false; }
        if (!Find(joints, Ue5HumanoidRig.RightArm.End, out uint handR)) { missingJoint = Ue5HumanoidRig.RightArm.End; return false; }

        if (!Find(joints, Ue5HumanoidRig.LeftLeg.Upper, out uint thighL)) { missingJoint = Ue5HumanoidRig.LeftLeg.Upper; return false; }
        if (!Find(joints, Ue5HumanoidRig.LeftLeg.Lower, out uint calfL)) { missingJoint = Ue5HumanoidRig.LeftLeg.Lower; return false; }
        if (!Find(joints, Ue5HumanoidRig.LeftLeg.End, out uint footL)) { missingJoint = Ue5HumanoidRig.LeftLeg.End; return false; }

        if (!Find(joints, Ue5HumanoidRig.RightLeg.Upper, out uint thighR)) { missingJoint = Ue5HumanoidRig.RightLeg.Upper; return false; }
        if (!Find(joints, Ue5HumanoidRig.RightLeg.Lower, out uint calfR)) { missingJoint = Ue5HumanoidRig.RightLeg.Lower; return false; }
        if (!Find(joints, Ue5HumanoidRig.RightLeg.End, out uint footR)) { missingJoint = Ue5HumanoidRig.RightLeg.End; return false; }

        // Canonical 11-bone layout (~76.5 kg total at scale 1).
        const uint BonePelvis = 0;
        const uint BoneChest = 1;
        const uint BoneHead = 2;
        const uint BoneUpperArmL = 3;
        const uint BoneLowerArmL = 4;
        const uint BoneUpperArmR = 5;
        const uint BoneLowerArmR = 6;
        const uint BoneThighL = 7;
        const uint BoneCalfL = 8;
        const uint BoneThighR = 9;
        const uint BoneCalfR = 10;

        DynamicsRagdollBone[] bones =
        [
            DynamicsRagdollBone.Capsule(pelvis, chest, 0.135f * scale, 14.0f * effectiveMassScale),
            DynamicsRagdollBone.Capsule(chest, chestEnd, 0.145f * scale, 24.0f * effectiveMassScale),
            // Nearly spherical cranial capsule centered at the head joint so orientation does not depend on bone +Y direction.
            DynamicsRagdollBone.CapsuleAlong(head, 0.02f * scale, 0.11f * scale, 4.5f * effectiveMassScale),
            DynamicsRagdollBone.Capsule(upperArmL, lowerArmL, 0.055f * scale, 2.2f * effectiveMassScale),
            DynamicsRagdollBone.Capsule(lowerArmL, handL, 0.045f * scale, 1.8f * effectiveMassScale),
            DynamicsRagdollBone.Capsule(upperArmR, lowerArmR, 0.055f * scale, 2.2f * effectiveMassScale),
            DynamicsRagdollBone.Capsule(lowerArmR, handR, 0.045f * scale, 1.8f * effectiveMassScale),
            DynamicsRagdollBone.Capsule(thighL, calfL, 0.080f * scale, 8.5f * effectiveMassScale),
            DynamicsRagdollBone.Capsule(calfL, footL, 0.055f * scale, 4.5f * effectiveMassScale),
            DynamicsRagdollBone.Capsule(thighR, calfR, 0.080f * scale, 8.5f * effectiveMassScale),
            DynamicsRagdollBone.Capsule(calfR, footR, 0.055f * scale, 4.5f * effectiveMassScale),
        ];

        // Anatomical limits authored in ue5-core-82 child-joint rest frames:
        // - Spine/head: +X points up along the torso; cone swing + axial twist.
        // - Arms: upperarm_l extends along +X, upperarm_r along -X; both elbows flex around -Z.
        // - Legs: thigh_l extends along -X, thigh_r along +X; both knees flex backward around -Z.
        DynamicsRagdollLink[] links =
        [
            new(BonePelvis, BoneChest, Vector3.UnitX, DynamicsJointLimits.Cone(swing: 0.45f, twistMin: -0.45f, twistMax: 0.45f, damping: 2.0f)),
            new(BoneChest, BoneHead, Vector3.UnitX, DynamicsJointLimits.Cone(swing: 0.55f, twistMin: -0.70f, twistMax: 0.70f, damping: 1.2f)),
            new(BoneChest, BoneUpperArmL, Vector3.UnitX, DynamicsJointLimits.Cone(swing: 1.35f, twistMin: -0.90f, twistMax: 0.90f, damping: 0.8f)),
            new(BoneUpperArmL, BoneLowerArmL, -Vector3.UnitZ, DynamicsJointLimits.Hinge(min: -0.15f, max: 2.10f, damping: 0.6f)),
            new(BoneChest, BoneUpperArmR, -Vector3.UnitX, DynamicsJointLimits.Cone(swing: 1.35f, twistMin: -0.90f, twistMax: 0.90f, damping: 0.8f)),
            new(BoneUpperArmR, BoneLowerArmR, -Vector3.UnitZ, DynamicsJointLimits.Hinge(min: -0.15f, max: 2.10f, damping: 0.6f)),
            new(BonePelvis, BoneThighL, -Vector3.UnitX, DynamicsJointLimits.Cone(swing: 1.15f, twistMin: -0.55f, twistMax: 0.55f, damping: 1.5f)),
            new(BoneThighL, BoneCalfL, -Vector3.UnitZ, DynamicsJointLimits.Hinge(min: -0.08f, max: 2.25f, damping: 1.0f)),
            new(BonePelvis, BoneThighR, Vector3.UnitX, DynamicsJointLimits.Cone(swing: 1.15f, twistMin: -0.55f, twistMax: 0.55f, damping: 1.5f)),
            new(BoneThighR, BoneCalfR, -Vector3.UnitZ, DynamicsJointLimits.Hinge(min: -0.08f, max: 2.25f, damping: 1.0f)),
        ];

        rig = new HumanoidRagdollRig(
            bones,
            links,
            scale,
            BonePelvis,
            BoneChest,
            BoneHead,
            BoneUpperArmL,
            BoneUpperArmR,
            BoneThighL,
            BoneThighR,
            BoneLowerArmL,
            BoneLowerArmR,
            BoneCalfL,
            BoneCalfR);
        return true;
    }
}

/// <summary>
/// Per-actor live humanoid ragdoll controller built directly on Rusty Engine's <see cref="IDynamicsService"/>
/// and <see cref="DynamicsRagdoll"/> with a pre-allocated pose readout buffer (0 bytes/frame steady-state GC).
/// </summary>
public sealed class HumanoidRagdoll : IDisposable
{
    private readonly Transform[] poseBuffer;
    private int poseCount;
    private bool disposed;

    private HumanoidRagdoll(DynamicsRagdoll handle, HumanoidRagdollRig rig)
    {
        Handle = handle;
        Rig = rig;
        poseBuffer = new Transform[rig.BoneCount];
    }

    /// <summary>Underlying Engine <see cref="DynamicsRagdoll"/> handle.</summary>
    public DynamicsRagdoll Handle { get; }

    /// <summary>Shared <see cref="HumanoidRagdollRig"/> template this ragdoll was spawned from.</summary>
    public HumanoidRagdollRig Rig { get; }

    /// <summary>Whether this ragdoll has been disposed and removed from its <see cref="DynamicsWorld"/>.</summary>
    public bool IsDisposed => disposed;

    /// <summary>True once Rusty Engine reports every ragdoll body is sleeping.</summary>
    public bool IsResting { get; private set; }

    /// <summary>Current ragdoll-over-clip blend factor reported by the Engine (<c>[0, 1]</c>).</summary>
    public float Blend { get; private set; }

    /// <summary>Most recently read world-space bone transforms, in <see cref="HumanoidRagdollRig.Bones"/> order.</summary>
    public ReadOnlySpan<Transform> Bones => poseBuffer.AsSpan(0, poseCount);

    /// <summary>World-space position of the pelvis bone from the latest <see cref="ReadPose"/> (useful for loot/weapon drops and corpse markers).</summary>
    public Vector3 RootPosition => poseCount > (int)Rig.PelvisBone ? poseBuffer[Rig.PelvisBone].Translation : Vector3.Zero;

    /// <summary>
    /// Spawns a live <see cref="HumanoidRagdoll"/> in <paramref name="world"/> from the current animated pose of
    /// <paramref name="instance"/>. The instance must have been published at least once so the Engine has a live pose.
    /// </summary>
    public static HumanoidRagdoll Spawn(
        IDynamicsService dynamics,
        DynamicsWorld world,
        AnimationInstance instance,
        HumanoidRagdollRig rig,
        HumanoidRagdollTuning? tuning = null)
    {
        ArgumentNullException.ThrowIfNull(dynamics);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(rig);

        HumanoidRagdollTuning cfg = tuning ?? HumanoidRagdollTuning.Default;
        DynamicsRagdoll handle = dynamics.CreateRagdoll(new DynamicsRagdollRequest(
            world,
            instance,
            rig.Bones,
            rig.Links,
            cfg.CollisionGroups,
            cfg.CollisionMask,
            cfg.Friction,
            cfg.Restitution,
            cfg.LinearDamping,
            cfg.AngularDamping,
            Math.Clamp(cfg.Blend, 0f, 1f)));

        HumanoidRagdoll ragdoll = new(handle, rig);
        ragdoll.ReadPose(dynamics);
        return ragdoll;
    }

    /// <summary>Returns the latest read world-space <see cref="Transform"/> for <paramref name="region"/>.</summary>
    public Transform PoseOf(RagdollRegion region)
    {
        int index = (int)Rig.BoneFor(region);
        return index < poseCount ? poseBuffer[index] : new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One);
    }

    /// <summary>
    /// Applies a directional hit impulse (in N·s) to the bone corresponding to <paramref name="region"/> at its current
    /// world position, plus an optional angular impulse <paramref name="torque"/> (in N·m·s) delivered via a zero-net-force couple.
    /// </summary>
    public void ApplyHitImpulse(
        IDynamicsService dynamics,
        RagdollRegion region,
        Vector3 impulse,
        Vector3? torque = null)
    {
        ArgumentNullException.ThrowIfNull(dynamics);
        ObjectDisposedException.ThrowIf(disposed, this);

        if (poseCount == 0) ReadPose(dynamics);

        uint bone = Rig.BoneFor(region);
        Vector3 center = (int)bone < poseCount ? poseBuffer[bone].Translation : Vector3.Zero;

        if (impulse.LengthSquared() > 1e-12f)
            dynamics.ApplyRagdollImpulse(new DynamicsRagdollImpulseRequest(Handle, bone, center, impulse));

        if (torque is Vector3 tau && tau.LengthSquared() > 1e-10f)
        {
            Vector3 reference = MathF.Abs(Vector3.Dot(Vector3.Normalize(tau), Vector3.UnitY)) < 0.9f
                ? Vector3.UnitY
                : Vector3.UnitX;
            Vector3 lever = Vector3.Normalize(Vector3.Cross(tau, reference));
            // For |r| = 1 and r ⊥ tau: r × (0.5 * (tau × r)) + (-r) × (-0.5 * (tau × r)) = tau, with net linear impulse 0.
            Vector3 couple = 0.5f * Vector3.Cross(tau, lever);
            dynamics.ApplyRagdollImpulse(new DynamicsRagdollImpulseRequest(Handle, bone, center + lever, couple));
            dynamics.ApplyRagdollImpulse(new DynamicsRagdollImpulseRequest(Handle, bone, center - lever, -couple));
        }
    }

    /// <summary>Applies a linear impulse (in N·s) at an explicit world-space impact point on <paramref name="region"/>.</summary>
    public void ApplyPointImpulse(
        IDynamicsService dynamics,
        RagdollRegion region,
        Vector3 worldPoint,
        Vector3 impulse)
    {
        ArgumentNullException.ThrowIfNull(dynamics);
        ObjectDisposedException.ThrowIf(disposed, this);
        uint bone = Rig.BoneFor(region);
        dynamics.ApplyRagdollImpulse(new DynamicsRagdollImpulseRequest(Handle, bone, worldPoint, impulse));
    }

    /// <summary>Updates how strongly this ragdoll blends over the animation instance's clips (<c>0..1</c>).</summary>
    public void SetBlend(IDynamicsService dynamics, float blend)
    {
        ArgumentNullException.ThrowIfNull(dynamics);
        ObjectDisposedException.ThrowIf(disposed, this);
        float clamped = Math.Clamp(blend, 0f, 1f);
        dynamics.SetRagdollBlend(new DynamicsRagdollBlendRequest(Handle, clamped));
        Blend = clamped;
    }

    /// <summary>Drives the ragdoll's links with motors toward the animation instance's pose (active ragdoll / stagger).</summary>
    public void SetDrive(
        IDynamicsService dynamics,
        ReadOnlyMemory<DynamicsRagdollLinkDrive> drives,
        DynamicsRagdollRoot root = DynamicsRagdollRoot.Simulated)
    {
        ArgumentNullException.ThrowIfNull(dynamics);
        ObjectDisposedException.ThrowIf(disposed, this);
        dynamics.SetRagdollDrive(new DynamicsRagdollDriveRequest(Handle, drives, root));
    }

    /// <summary>Releases all motor drives so the ragdoll falls completely limp under gravity.</summary>
    public void ClearDrive(IDynamicsService dynamics) =>
        SetDrive(dynamics, ReadOnlyMemory<DynamicsRagdollLinkDrive>.Empty, DynamicsRagdollRoot.Simulated);

    /// <summary>
    /// Reads the latest simulated bone poses into this controller's pre-allocated buffer with 0 bytes allocated per frame.
    /// Updates <see cref="Bones"/>, <see cref="RootPosition"/>, <see cref="IsResting"/>, and <see cref="Blend"/>.
    /// </summary>
    public void ReadPose(IDynamicsService dynamics)
    {
        ArgumentNullException.ThrowIfNull(dynamics);
        ObjectDisposedException.ThrowIf(disposed, this);

        DynamicsRagdollResult result = dynamics.ReadRagdoll(Handle, poseBuffer);
        poseCount = Math.Min(result.Bones.Length, poseBuffer.Length);
        IsResting = result.Resting;
        Blend = result.Blend;
    }

    /// <summary>Destroys the Engine ragdoll handle cleanly (idempotent).</summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        poseCount = 0;
        Handle.Dispose();
    }
}
