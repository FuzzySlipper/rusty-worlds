using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.FirstPerson;
using RustyWorlds.Motion;

namespace RustyWorlds.Presentation;

/// <summary>
/// Joint-local attachment grip for a weapon, tool, or gear prop, compatible with Engine's
/// <see cref="MeshJointAttachment"/>, <see cref="WeaponMount"/>, <see cref="MotionBankSocket"/>,
/// and rig-agnostic <see cref="MotionBankHandFrame"/> bases.
/// </summary>
/// <param name="Joint">Target skeleton joint name on the bearer (e.g. <c>hand_r</c>, <c>weapon_r</c>, <c>spine_03</c>).</param>
/// <param name="Offset">Joint-local translation offset in glTF right-handed +Y-up metres.</param>
/// <param name="Rotation">Joint-local orientation quaternion.</param>
/// <param name="Scale">Uniform prop scale relative to the attached joint.</param>
public readonly record struct PropGrip(string Joint, Vector3 Offset, Quaternion Rotation, float Scale = 1f)
{
    /// <summary>Joint-local <see cref="Transform"/> suitable for an attached child <see cref="AppearanceFact"/>.</summary>
    public Transform LocalTransform => new(Offset, Rotation, new Vector3(Scale));

    /// <summary>Computes the prop's world-space <see cref="Transform"/> given the bearer joint's world <see cref="Transform"/>.</summary>
    public Transform PlaceInWorld(in Transform jointWorldTransform) =>
        new(
            jointWorldTransform.Translation + Vector3.Transform(Offset * jointWorldTransform.Scale, jointWorldTransform.Rotation),
            Quaternion.Normalize(jointWorldTransform.Rotation * Rotation),
            jointWorldTransform.Scale * Scale);

    /// <summary>
    /// Builds a rig-agnostic <see cref="PropGrip"/> from an anatomical <see cref="MotionBankHandFrame"/> so a prop's
    /// local <c>+Y</c> shaft axis and local <c>+Z</c> palm-normal axis orient identically across <c>ue5-core-82</c>,
    /// <c>fp-view-68</c>, and <c>mpfb-123</c> skeletons.
    /// </summary>
    /// <param name="hand">Anatomical hand basis derived from the skeleton's rest pose.</param>
    /// <param name="gripOrigin">Prop origin in anatomical hand space <c>(thumbSide, fingers, palm)</c> in metres.</param>
    /// <param name="axisAlongShaft">Desired direction of the prop's local <c>+Y</c> shaft axis in anatomical hand space.</param>
    /// <param name="axisOutOfPalm">Desired direction of the prop's local <c>+Z</c> out-of-palm axis in anatomical hand space (orthogonalized against <paramref name="axisAlongShaft"/>).</param>
    /// <param name="scale">Uniform scale multiplier.</param>
    /// <param name="joint">Optional explicit joint name (defaults to <c>hand_r</c> for right hand or <c>hand_l</c> for left hand).</param>
    public static PropGrip FromHandFrame(
        in MotionBankHandFrame hand,
        Vector3 gripOrigin,
        Vector3 axisAlongShaft,
        Vector3 axisOutOfPalm,
        float scale = 1f,
        string? joint = null)
    {
        Vector3 yRaw = hand.ToBoneLocal(axisAlongShaft);
        if (yRaw.LengthSquared() < 1e-10f)
            throw new ArgumentException("Shaft axis must be non-zero.", nameof(axisAlongShaft));
        Vector3 yAxis = Vector3.Normalize(yRaw);

        Vector3 zRaw = hand.ToBoneLocal(axisOutOfPalm);
        zRaw -= yAxis * Vector3.Dot(zRaw, yAxis);
        if (zRaw.LengthSquared() < 1e-10f)
            throw new ArgumentException("Out-of-palm axis must not be zero or collinear with shaft axis.", nameof(axisOutOfPalm));
        Vector3 zAxis = Vector3.Normalize(zRaw);

        // Right-handed basis: (+X, +Y, +Z) with X = Cross(Y, Z).
        Vector3 xAxis = Vector3.Normalize(Vector3.Cross(yAxis, zAxis));

        // System.Numerics uses row vectors (v * M), so rows 1..3 hold the images of UnitX, UnitY, UnitZ.
        Matrix4x4 basis = new(
            xAxis.X, xAxis.Y, xAxis.Z, 0f,
            yAxis.X, yAxis.Y, yAxis.Z, 0f,
            zAxis.X, zAxis.Y, zAxis.Z, 0f,
            0f, 0f, 0f, 1f);

        Quaternion rotation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(basis));
        Vector3 offset = hand.ToBoneLocal(gripOrigin);
        string resolvedJoint = string.IsNullOrWhiteSpace(joint)
            ? (hand.IsRight ? Ue5HumanoidRig.RightArm.End : Ue5HumanoidRig.LeftArm.End)
            : joint;

        return new PropGrip(resolvedJoint, offset, rotation, scale);
    }

    /// <summary>Builds a <see cref="PropGrip"/> directly from an Engine <see cref="WeaponMount"/>.</summary>
    public static PropGrip FromWeaponMount(WeaponMount mount)
    {
        ArgumentNullException.ThrowIfNull(mount);
        return new PropGrip(mount.Joint, mount.Position, Quaternion.Normalize(mount.Turn), mount.Scale);
    }

    /// <summary>Builds a <see cref="PropGrip"/> directly from a <see cref="MotionBankSocket"/> and joint name.</summary>
    public static PropGrip FromSocket(string joint, in MotionBankSocket socket)
    {
        if (string.IsNullOrWhiteSpace(joint))
            throw new ArgumentException("Joint name is required.", nameof(joint));
        return new PropGrip(joint, socket.Position, Quaternion.Normalize(socket.Rotation), socket.Scale);
    }

    /// <summary>Linearly/spherically blends two grips on the same joint (or selects the nearer joint when different).</summary>
    public static PropGrip Lerp(in PropGrip from, in PropGrip to, float share)
    {
        float t = Math.Clamp(share, 0f, 1f);
        string joint = t < 0.5f ? from.Joint : to.Joint;
        return new PropGrip(
            joint,
            Vector3.Lerp(from.Offset, to.Offset, t),
            Quaternion.Normalize(Quaternion.Slerp(from.Rotation, to.Rotation, t)),
            from.Scale + (to.Scale - from.Scale) * t);
    }
}

/// <summary>
/// Paired Engine <see cref="AppearanceFact"/> (parented to the bearer) and <see cref="MeshJointAttachment"/>
/// ready for <c>PublishSnapshot</c> and <c>AppearanceChangesRequest</c> with zero heap allocations.
/// </summary>
public readonly record struct PropAttachment(AppearanceFact Fact, MeshJointAttachment JointAttachment);

/// <summary>
/// Zero-allocation helper and optional per-prop multi-stance controller for attaching weapons, tools, and gear
/// to animated skeleton joints via Engine's <see cref="MeshJointAttachment"/> and dropping them cleanly onto the ground.
/// </summary>
public sealed class HeldProp
{
    private PropGrip fromGrip;
    private PropGrip targetGrip;
    private PropGrip currentGrip;
    private float blendDuration;
    private float blendElapsed;
    private bool isHeld;
    private bool jointChanged;
    private Transform droppedTransform;

    /// <summary>Creates a held-prop controller initially attached with <paramref name="initialGrip"/>.</summary>
    public HeldProp(in PropGrip initialGrip)
    {
        ValidateGrip(initialGrip);
        fromGrip = initialGrip;
        targetGrip = initialGrip;
        currentGrip = initialGrip;
        isHeld = true;
        jointChanged = true;
        droppedTransform = new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One);
    }

    /// <summary>Active grip (smoothly blended across stance changes when staying on the same joint).</summary>
    public PropGrip CurrentGrip => currentGrip;

    /// <summary>Target grip being blended toward (equals <see cref="CurrentGrip"/> when settled).</summary>
    public PropGrip TargetGrip => targetGrip;

    /// <summary>Whether the prop is currently attached to its bearer.</summary>
    public bool IsHeld => isHeld;

    /// <summary>Whether the prop has been detached and dropped onto the ground.</summary>
    public bool IsDropped => !isHeld;

    /// <summary>Whether a multi-stance grip blend is currently in progress.</summary>
    public bool IsBlending => isHeld && blendDuration > 0f && blendElapsed < blendDuration;

    /// <summary>World-space grounded transform computed when <see cref="Drop"/> or <see cref="DropFromJointPose"/> was called.</summary>
    public Transform DroppedTransform => droppedTransform;

    /// <summary>
    /// Returns true once whenever the prop's joint attachment changed (initial attach, stance switch to a different joint,
    /// or re-pickup after drop) so callers only send <see cref="AppearanceChangesRequest"/> joint bindings when needed.
    /// </summary>
    public bool ConsumeJointChanged()
    {
        bool changed = jointChanged;
        jointChanged = false;
        return changed;
    }

    /// <summary>
    /// Switches to a new stance grip (for example musket <c>Shoulder</c> / <c>Load</c> / <c>Aim</c> / <c>Melee</c>
    /// or sword <c>Held</c> / <c>Sheathed</c>). Smoothly blends offset, rotation, and scale when staying on the same
    /// joint, or switches joints cleanly and flags <see cref="ConsumeJointChanged"/> when the joint changes.
    /// </summary>
    public void SwitchGrip(in PropGrip target, float blendSeconds = 0.12f)
    {
        ValidateGrip(target);
        bool sameJoint = isHeld && string.Equals(currentGrip.Joint, target.Joint, StringComparison.Ordinal);

        isHeld = true;
        if (!sameJoint)
        {
            fromGrip = target;
            targetGrip = target;
            currentGrip = target;
            blendDuration = 0f;
            blendElapsed = 0f;
            jointChanged = true;
            return;
        }

        if (!float.IsFinite(blendSeconds) || blendSeconds <= 0f)
        {
            fromGrip = target;
            targetGrip = target;
            currentGrip = target;
            blendDuration = 0f;
            blendElapsed = 0f;
            return;
        }

        fromGrip = currentGrip;
        targetGrip = target;
        blendDuration = blendSeconds;
        blendElapsed = 0f;
    }

    /// <summary>Advances any in-progress stance grip blend by <paramref name="deltaSeconds"/> with 0 allocations.</summary>
    public void Step(float deltaSeconds)
    {
        if (!isHeld || blendDuration <= 0f || blendElapsed >= blendDuration) return;
        if (!float.IsFinite(deltaSeconds) || deltaSeconds <= 0f) return;

        blendElapsed = MathF.Min(blendDuration, blendElapsed + deltaSeconds);
        float share = blendElapsed / blendDuration;
        // Smoothstep easing so stance transitions start and settle without a pop.
        float eased = share * share * (3f - 2f * share);
        currentGrip = PropGrip.Lerp(fromGrip, targetGrip, eased);
        if (blendElapsed >= blendDuration)
        {
            currentGrip = targetGrip;
            blendDuration = 0f;
            blendElapsed = 0f;
        }
    }

    /// <summary>Detaches the prop and places it on the ground at <paramref name="worldPos"/> with yaw <paramref name="yaw"/>.</summary>
    public void Drop(
        Vector3 worldPos,
        float yaw,
        float groundY,
        float rollRadians = MathF.PI * 0.5f,
        float groundClearance = 0.03f)
    {
        isHeld = false;
        blendDuration = 0f;
        blendElapsed = 0f;
        jointChanged = false;
        droppedTransform = DropTransform(worldPos, yaw, groundY, rollRadians, groundClearance, currentGrip.Scale);
    }

    /// <summary>Detaches the prop from its last sampled bearer joint pose so it lands beside a fallen or ragdolled fighter.</summary>
    public void DropFromJointPose(
        in Transform jointWorldTransform,
        float groundY,
        float rollRadians = MathF.PI * 0.5f,
        float groundClearance = 0.03f)
    {
        isHeld = false;
        blendDuration = 0f;
        blendElapsed = 0f;
        jointChanged = false;
        droppedTransform = DropFromJoint(jointWorldTransform, currentGrip, groundY, rollRadians, groundClearance);
    }

    /// <summary>Re-attaches a dropped prop to a bearer joint with <paramref name="grip"/>.</summary>
    public void Pickup(in PropGrip grip)
    {
        ValidateGrip(grip);
        fromGrip = grip;
        targetGrip = grip;
        currentGrip = grip;
        blendDuration = 0f;
        blendElapsed = 0f;
        isHeld = true;
        jointChanged = true;
    }

    /// <summary>Builds the parented <see cref="PropAttachment"/> for this prop's current grip with 0 allocations.</summary>
    public PropAttachment BuildAttachment(
        ulong propObjectId,
        ulong bearerObjectId,
        Appearance appearance,
        bool visible = true,
        RenderLayer layer = RenderLayer.Scene,
        ShadowCasting shadowCasting = ShadowCasting.Cast) =>
        Attach(propObjectId, bearerObjectId, appearance, currentGrip, visible, layer, shadowCasting);

    /// <summary>Builds the detached world-space <see cref="AppearanceFact"/> at <see cref="DroppedTransform"/> with 0 allocations.</summary>
    public AppearanceFact BuildDroppedFact(
        ulong propObjectId,
        Appearance appearance,
        bool visible = true,
        RenderLayer layer = RenderLayer.Scene,
        ShadowCasting shadowCasting = ShadowCasting.Cast) =>
        Detached(propObjectId, appearance, droppedTransform, visible, layer, shadowCasting);

    /// <summary>
    /// Builds a parented <see cref="AppearanceFact"/> (<c>HasParentObject = true</c>) paired with its
    /// <see cref="MeshJointAttachment"/> for <c>PublishSnapshot</c> / <see cref="AppearanceChangesRequest"/>.
    /// Allocates 0 bytes.
    /// </summary>
    public static PropAttachment Attach(
        ulong propObjectId,
        ulong bearerObjectId,
        Appearance appearance,
        in PropGrip grip,
        bool visible = true,
        RenderLayer layer = RenderLayer.Scene,
        ShadowCasting shadowCasting = ShadowCasting.Cast)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        ValidateGrip(grip);
        AppearanceFact fact = new(
            propObjectId,
            HasParentObject: true,
            ParentObjectId: bearerObjectId,
            grip.LocalTransform,
            appearance,
            visible,
            layer,
            shadowCasting);
        return new PropAttachment(fact, new MeshJointAttachment(propObjectId, grip.Joint));
    }

    /// <summary>Builds a detached world-space <see cref="AppearanceFact"/> (<c>HasParentObject = false</c>) with 0 allocations.</summary>
    public static AppearanceFact Detached(
        ulong propObjectId,
        Appearance appearance,
        in Transform worldTransform,
        bool visible = true,
        RenderLayer layer = RenderLayer.Scene,
        ShadowCasting shadowCasting = ShadowCasting.Cast)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        return new AppearanceFact(
            propObjectId,
            HasParentObject: false,
            ParentObjectId: 0,
            worldTransform,
            appearance,
            visible,
            layer,
            shadowCasting);
    }

    /// <summary>
    /// Computes a clean grounded world <see cref="Transform"/> for a dropped weapon or tool lying flat on
    /// <paramref name="groundY"/> + <paramref name="groundClearance"/>.
    /// </summary>
    public static Transform DropTransform(
        Vector3 worldPos,
        float yaw,
        float groundY,
        float rollRadians = MathF.PI * 0.5f,
        float groundClearance = 0.03f,
        float scale = 1f)
    {
        Vector3 restingPosition = new(worldPos.X, groundY + groundClearance, worldPos.Z);
        Quaternion rotation = Quaternion.Normalize(
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, rollRadians));
        return new Transform(restingPosition, rotation, new Vector3(scale));
    }

    /// <summary>
    /// Computes a grounded world drop <see cref="Transform"/> directly from the bearer's last sampled hand joint
    /// pose and <paramref name="grip"/>, preserving horizontal position and shaft heading so dropped weapons land
    /// cleanly beside a fallen or ragdolled fighter.
    /// </summary>
    public static Transform DropFromJoint(
        in Transform jointWorldTransform,
        in PropGrip grip,
        float groundY,
        float rollRadians = MathF.PI * 0.5f,
        float groundClearance = 0.03f)
    {
        Transform worldProp = grip.PlaceInWorld(jointWorldTransform);
        Vector3 shaftWorld = Vector3.Transform(Vector3.UnitY, worldProp.Rotation);
        float horizLenSq = shaftWorld.X * shaftWorld.X + shaftWorld.Z * shaftWorld.Z;

        // DropTransform applies R_Y(yaw) * R_Z(rollRadians). Under R_Z(rollRadians), local +Y maps to
        // (-sin(roll), cos(roll), 0), and then R_Y(yaw) maps it to (-sin(roll)*cos(yaw), cos(roll), sin(roll)*sin(yaw)).
        // Solve yaw so the dropped horizontal shaft projection aligns with the pre-drop horizontal shaft heading.
        float sinRoll = MathF.Sin(rollRadians);
        float yaw;
        if (MathF.Abs(sinRoll) > 1e-6f)
        {
            Vector3 targetDir = horizLenSq > 1e-6f
                ? shaftWorld
                : Vector3.Transform(Vector3.UnitZ, worldProp.Rotation);
            yaw = MathF.Atan2(targetDir.Z * sinRoll, -targetDir.X * sinRoll);
        }
        else
        {
            Vector3 forwardWorld = Vector3.Transform(Vector3.UnitZ, worldProp.Rotation);
            yaw = MathF.Atan2(forwardWorld.X, forwardWorld.Z);
        }

        float scale = worldProp.Scale.Y;
        return DropTransform(worldProp.Translation, yaw, groundY, rollRadians, groundClearance, scale);
    }

    private static void ValidateGrip(in PropGrip grip)
    {
        if (string.IsNullOrWhiteSpace(grip.Joint))
            throw new ArgumentException("PropGrip requires a non-empty joint name.", nameof(grip));
    }
}
