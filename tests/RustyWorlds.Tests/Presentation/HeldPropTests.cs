using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.FirstPerson;
using Rusty.Engine.Testing;
using RustyWorlds.Motion;
using RustyWorlds.Presentation;

namespace RustyWorlds.Tests.Presentation;

public sealed class HeldPropTests
{
    private static string LocateCrossroadsPeopleGlb(string fileName)
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "crossroads", "content", "people", fileName);
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"Could not locate crossroads/content/people/{fileName} from test output directory.");
    }

    [Fact]
    public void DropFromJointAlignsDroppedShaftWithPreDropHorizontalHeading()
    {
        Transform identityJoint = new(new Vector3(2f, 1.2f, -1f), Quaternion.Identity, Vector3.One);

        // Regression from R13431-2: grip rotated +90° about X points local +Y straight along +Z.
        PropGrip forwardGrip = new("hand_r", Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI * 0.5f), 1f);
        foreach (float roll in new[] { MathF.PI * 0.5f, -MathF.PI * 0.5f, MathF.PI * 0.35f })
        {
            Transform dropped = HeldProp.DropFromJoint(identityJoint, forwardGrip, groundY: 0f, rollRadians: roll, groundClearance: 0.03f);
            Vector3 droppedShaft = Vector3.Transform(Vector3.UnitY, dropped.Rotation);
            Vector3 droppedHoriz = Vector3.Normalize(new Vector3(droppedShaft.X, 0f, droppedShaft.Z));
            Assert.True(Vector3.Dot(droppedHoriz, Vector3.UnitZ) > 0.9999f,
                $"Expected dropped horizontal shaft to align with +Z for roll={roll:F2}, got {droppedHoriz}");
        }

        // Arbitrary oblique joint + grip orientations must also align dropped horizontal shaft with pre-drop projection.
        Quaternion[] orientations =
        [
            Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(0.75f, 0.9f, -0.35f)),
            Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(-2.1f, 1.1f, 0.45f)),
            Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(1.57f, -0.8f, 0.2f)),
        ];
        foreach (Quaternion rot in orientations)
        {
            Transform joint = new(new Vector3(-1f, 1.1f, 3f), rot, Vector3.One);
            PropGrip grip = new("hand_r", new Vector3(0.02f, 0.05f, 0.01f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.3f), 1f);
            Transform preDropWorld = grip.PlaceInWorld(joint);
            Vector3 preShaft = Vector3.Transform(Vector3.UnitY, preDropWorld.Rotation);
            Vector3 preHoriz = Vector3.Normalize(new Vector3(preShaft.X, 0f, preShaft.Z));

            Transform dropped = HeldProp.DropFromJoint(joint, grip, groundY: 0.25f, groundClearance: 0.03f);
            Vector3 postShaft = Vector3.Transform(Vector3.UnitY, dropped.Rotation);
            Vector3 postHoriz = Vector3.Normalize(new Vector3(postShaft.X, 0f, postShaft.Z));
            Assert.True(MathF.Abs(postShaft.Y) < 1e-4f, $"Expected dropped weapon lying flat, got shaft.Y={postShaft.Y}");
            Assert.True(Vector3.Dot(preHoriz, postHoriz) > 0.9999f,
                $"Dropped horizontal shaft {postHoriz} diverged from pre-drop {preHoriz}");
        }
    }

    [Fact]
    public void RealEngineHandAttachmentWorksOnBothUe5Core82AndMpfb123Rigs()
    {
        byte[] ue5Glb = File.ReadAllBytes(LocateCrossroadsPeopleGlb("man.glb"));
        byte[] mpfbGlb = File.ReadAllBytes(LocateCrossroadsPeopleGlb("soldier-blue-a.glb"));

        Dictionary<string, ReadOnlyMemory<byte>> content = new(StringComparer.Ordinal)
        {
            ["people/man.glb"] = ue5Glb,
            ["people/soldier-blue-a.glb"] = mpfbGlb,
        };

        using EngineTestHost host = EngineTestHost.Create(new() { Content = content });

        // Track resources and the exact published AppearanceChangesRequest across calls so we verify the published
        // MeshJointAttachment + AppearanceFact binding itself against live Engine poses (not just the local PropGrip).
        Material? mat = null;
        MeshResource? propMesh = null;
        Appearance? propAppearance = null;
        AppearanceChangesRequest publishedChanges = default;
        var bearers = new List<(string Label, ContentReference Ref, RenderResource Mesh, Appearance App, AnimationInstance Inst, ulong BearerId, ulong PropId, uint HandJoint, uint UpperArmJoint, PropGrip Grip, MotionBankHandFrame HandFrame)>();

        try
        {
            Vector3 gripOrigin = new(0.01f, 0.075f, 0.025f);
            Vector3 shaftAnat = new(1f, 0.2f, 0.05f);
            Vector3 palmAnat = new(0f, 0.1f, 1f);

            // Call 1: Open both real shipped skeletons (ue5-core-82 & mpfb-123), derive MotionBankHandFrame & PropGrip,
            // publish both animated bearers + joint-attached props via PublishSnapshot + PublishChanges.
            host.Call(engine =>
            {
                mat = engine.Graphics.CreateMaterial(new MaterialRequest(
                    new Color(0.75f, 0.72f, 0.68f, 1f), default, 0.4f, new Color(1f, 1f, 1f, 1f), default, 0f, false));
                propMesh = engine.Graphics.CreateMeshResource(new MeshResourceCreateRequest(
                    new Vector3[] { new(0, 0, 0), new(0.08f, 0, 0), new(0, 0.9f, 0) },
                    new Vector3[] { Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ },
                    ReadOnlyMemory<Vector2>.Empty,
                    new uint[] { 0u, 1u, 2u },
                    new MeshGroup[] { new(0, 0, 3) },
                    new MeshMaterialBinding[] { new(0, mat) }));
                propAppearance = engine.Graphics.CreateMeshAppearance(propMesh);

                (string Label, string Path, ulong BearerId, ulong PropId, float PosX, int ExpectedMinJoints)[] specs =
                [
                    ("ue5-core-82", "people/man.glb", 8101UL, 8201UL, 0f, 82),
                    ("mpfb-123", "people/soldier-blue-a.glb", 8102UL, 8202UL, 2.5f, 120),
                ];

                List<AppearanceFact> snapshot = [];
                List<AppearanceFact> propFacts = [];
                List<MeshJointAttachment> attachments = [];

                foreach (var spec in specs)
                {
                    ContentReference cRef = engine.Content.OpenReference(new(spec.Path));
                    RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(cRef));
                    Appearance app = engine.Animation.CreateAnimatedMeshAppearance(new(mesh));
                    AnimationJointInfo[] joints = engine.Animation.ReadJoints(mesh).ToArray();
                    Assert.True(joints.Length >= spec.ExpectedMinJoints,
                        $"Expected >= {spec.ExpectedMinJoints} joints on {spec.Label}, got {joints.Length}");

                    Dictionary<string, uint> byName = new(joints.Length, StringComparer.Ordinal);
                    for (uint i = 0; i < joints.Length; i++) byName[joints[i].Id] = i;

                    uint handR = byName["hand_r"];
                    uint upperArmR = byName["upperarm_r"];
                    JointPose[] restPose = engine.Animation.SampleModelJointPose(
                        AnimationModelPoseSampleRequest.OfClip(mesh, "", 0f, new(Vector3.Zero, Quaternion.Identity, Vector3.One)),
                        new JointPose[joints.Length]).ToArray();

                    MotionBankHandFrame handFrameR = Assert.NotNull(MotionBankHandFrame.TryFromRestPose(
                        restPose, handR, byName["middle_01_r"], byName["index_01_r"], byName["pinky_01_r"], isRight: true));
                    MotionBankHandFrame handFrameL = Assert.NotNull(MotionBankHandFrame.TryFromRestPose(
                        restPose, byName["hand_l"], byName["middle_01_l"], byName["index_01_l"], byName["pinky_01_l"], isRight: false));

                    PropGrip gripR = PropGrip.FromHandFrame(handFrameR, gripOrigin, shaftAnat, palmAnat, scale: 1f);
                    PropGrip gripL = PropGrip.FromHandFrame(handFrameL, gripOrigin, shaftAnat, palmAnat, scale: 1f);
                    Assert.True(byName.ContainsKey(gripR.Joint), $"{spec.Label} missing resolved joint '{gripR.Joint}'");
                    Assert.True(byName.ContainsKey(gripL.Joint), $"{spec.Label} missing resolved joint '{gripL.Joint}'");

                    AnimationInstance inst = engine.Animation.CreateInstance(new(app, spec.BearerId));
                    Transform bearerPose = new(new Vector3(spec.PosX, 0f, 0f), Quaternion.Identity, Vector3.One);
                    snapshot.Add(new AppearanceFact(spec.BearerId, false, 0, bearerPose, app, true, RenderLayer.Scene));

                    PropAttachment att = HeldProp.Attach(spec.PropId, spec.BearerId, propAppearance, gripR);
                    snapshot.Add(att.Fact);
                    propFacts.Add(att.Fact);
                    attachments.Add(att.JointAttachment);

                    bearers.Add((spec.Label, cRef, mesh, app, inst, spec.BearerId, spec.PropId, handR, upperArmR, gripR, handFrameR));
                }

                publishedChanges = new AppearanceChangesRequest(propFacts.ToArray(), ReadOnlyMemory<ulong>.Empty, attachments.ToArray());
                engine.Graphics.PublishSnapshot(snapshot.ToArray());
                engine.Graphics.PublishChanges(publishedChanges);

                // Guard: omitting Attachments from PublishChanges must fail our published-binding resolver.
                AppearanceChangesRequest withoutAttachments = new(propFacts.ToArray(), ReadOnlyMemory<ulong>.Empty, ReadOnlyMemory<MeshJointAttachment>.Empty);
                Assert.False(TryResolvePublishedChildPose(
                    engine.Animation,
                    bearers[0].Mesh,
                    bearers[0].Inst,
                    bearers[0].BearerId,
                    bearers[0].PropId,
                    withoutAttachments,
                    out _,
                    out _));
            });

            // Cross-rig anatomical orientation equivalence on REAL ue5-core-82 and mpfb-123 hand frames:
            // placing both real hand frames into the same world orientation must produce identical world prop shaft/palm axes.
            Transform commonHandWorld = new(new Vector3(1f, 1.3f, 0.5f), Quaternion.Identity, Vector3.One);
            Vector3 ue5ShaftAtCommon = Vector3.Transform(Vector3.UnitY, bearers[0].Grip.PlaceInWorld(commonHandWorld).Rotation);
            Vector3 ue5ShaftExpected = Vector3.Normalize(bearers[0].HandFrame.ToBoneLocal(shaftAnat));
            Assert.True(Vector3.Dot(ue5ShaftAtCommon, ue5ShaftExpected) > 0.9999f);
            Vector3 mpfbShaftAtCommon = Vector3.Transform(Vector3.UnitY, bearers[1].Grip.PlaceInWorld(commonHandWorld).Rotation);
            Vector3 mpfbShaftExpected = Vector3.Normalize(bearers[1].HandFrame.ToBoneLocal(shaftAnat));
            Assert.True(Vector3.Dot(mpfbShaftAtCommon, mpfbShaftExpected) > 0.9999f);

            // Call 2: Resolve the PUBLISHED attachment binding (joint name -> Engine ReadJoints index, child/parent IDs,
            // and local fact transform) against live realized poses before raising upperarm_r on BOTH rigs.
            Transform[] beforeChildPose = new Transform[bearers.Count];
            host.Call(engine =>
            {
                for (int i = 0; i < bearers.Count; i++)
                {
                    var b = bearers[i];
                    Assert.True(
                        TryResolvePublishedChildPose(
                            engine.Animation, b.Mesh, b.Inst, b.BearerId, b.PropId, publishedChanges,
                            out uint resolvedJoint, out Transform resolvedChildWorld),
                        $"Published attachment for {b.Label} failed to resolve against real Engine skeleton.");
                    Assert.Equal(b.HandJoint, resolvedJoint);

                    Transform liveHandWorld = engine.Animation.ReadJointPose(b.Inst).Joints.Span[(int)b.HandJoint].World;
                    Transform expectedChildWorld = b.Grip.PlaceInWorld(liveHandWorld);
                    Assert.True(Vector3.Distance(expectedChildWorld.Translation, resolvedChildWorld.Translation) < 1e-5f);
                    Assert.True(MathF.Abs(Quaternion.Dot(expectedChildWorld.Rotation, resolvedChildWorld.Rotation)) > 0.99999f);
                    Assert.InRange(resolvedChildWorld.Translation.Y, 0.5f, 1.8f);
                    beforeChildPose[i] = resolvedChildWorld;

                    // Rotate upperarm_r by 75° to swing the hand upward/forward on both skeletons.
                    JointOverride[] raiseArm =
                    [
                        new JointOverride(
                            b.UpperArmJoint,
                            PoseSpace.Local,
                            Additive: true,
                            OverrideRotation: true,
                            Rotation: Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 1.3f),
                            OverrideTranslation: false,
                            Translation: Vector3.Zero,
                            OverrideScale: false,
                            Scale: 1f,
                            Weight: 1f),
                    ];
                    engine.Animation.SetPose(new AnimationPoseRequest(b.Inst, ReadOnlyMemory<TwoBoneIk>.Empty, raiseArm));
                }
            });

            // Call 3: Re-resolve the PUBLISHED attachment binding against the updated live pose on BOTH real rigs and verify
            // the attached child moved with the raised arm and matches the expected anatomical hand-frame placement.
            host.Call(engine =>
            {
                for (int i = 0; i < bearers.Count; i++)
                {
                    var b = bearers[i];
                    Assert.True(
                        TryResolvePublishedChildPose(
                            engine.Animation, b.Mesh, b.Inst, b.BearerId, b.PropId, publishedChanges,
                            out uint resolvedJoint, out Transform afterChildWorld),
                        $"Published attachment for {b.Label} failed to resolve after arm raise.");
                    Assert.Equal(b.HandJoint, resolvedJoint);

                    float moved = Vector3.Distance(beforeChildPose[i].Translation, afterChildWorld.Translation);
                    Assert.True(moved > 0.15f, $"Expected {b.Label} published attached prop to move when upperarm_r posed, moved={moved:F4}m");

                    Transform liveHandWorld = engine.Animation.ReadJointPose(b.Inst).Joints.Span[(int)b.HandJoint].World;
                    Transform expectedChildWorld = b.Grip.PlaceInWorld(liveHandWorld);
                    Assert.True(Vector3.Distance(expectedChildWorld.Translation, afterChildWorld.Translation) < 1e-5f);
                    Assert.True(MathF.Abs(Quaternion.Dot(expectedChildWorld.Rotation, afterChildWorld.Rotation)) > 0.99999f);
                    Assert.True(Vector3.Distance(afterChildWorld.Translation, liveHandWorld.Translation) < 0.20f);

                    // Verify anatomical shaft alignment from the resolved published child rotation against the live hand frame.
                    Vector3 resolvedShaftWorld = Vector3.Transform(Vector3.UnitY, afterChildWorld.Rotation);
                    Vector3 expectedShaftWorld = Vector3.Normalize(Vector3.Transform(b.HandFrame.ToBoneLocal(shaftAnat), liveHandWorld.Rotation));
                    Assert.True(Vector3.Dot(resolvedShaftWorld, expectedShaftWorld) > 0.9999f,
                        $"{b.Label} resolved prop shaft {resolvedShaftWorld} did not match live hand frame {expectedShaftWorld}");

                    Transform dropped = HeldProp.DropFromJoint(liveHandWorld, b.Grip, groundY: 0f);
                    Assert.Equal(0.03f, dropped.Translation.Y, 1e-4f);
                }
            });
        }
        finally
        {
            host.Call(engine =>
            {
                engine.Graphics.PublishSnapshot([]);
                foreach (var b in bearers)
                {
                    b.Inst.Dispose();
                    b.App.Dispose();
                    b.Mesh.Dispose();
                    b.Ref.Dispose();
                }
                propAppearance?.Dispose();
                propMesh?.Dispose();
                mat?.Dispose();
            });
        }
    }

    /// <summary>
    /// Resolves a published <see cref="AppearanceChangesRequest"/> binding (matching child/parent object IDs,
    /// published <see cref="MeshJointAttachment.Joint"/> resolved against <see cref="IAnimationService.ReadJoints"/>,
    /// and published local <see cref="AppearanceFact.Transform"/>) against the bearer's live Engine joint pose.
    /// Fails if <c>Attachments</c> is missing, the parent/child binding is misdirected, or the joint name does not exist.
    /// </summary>
    private static bool TryResolvePublishedChildPose(
        IAnimationService animation,
        RenderResource bearerMesh,
        AnimationInstance bearerInstance,
        ulong bearerObjectId,
        ulong propObjectId,
        in AppearanceChangesRequest published,
        out uint resolvedJointIndex,
        out Transform childWorldTransform)
    {
        resolvedJointIndex = uint.MaxValue;
        childWorldTransform = default;

        string? boundJointName = null;
        ReadOnlySpan<MeshJointAttachment> attachments = published.Attachments.Span;
        for (int i = 0; i < attachments.Length; i++)
        {
            if (attachments[i].ChildObjectId == propObjectId)
            {
                boundJointName = attachments[i].Joint;
                break;
            }
        }
        if (string.IsNullOrWhiteSpace(boundJointName)) return false;

        AppearanceFact? childFact = null;
        ReadOnlySpan<AppearanceFact> upserts = published.Upserts.Span;
        for (int i = 0; i < upserts.Length; i++)
        {
            if (upserts[i].ObjectId == propObjectId)
            {
                childFact = upserts[i];
                break;
            }
        }
        if (childFact is not AppearanceFact fact || !fact.HasParentObject || fact.ParentObjectId != bearerObjectId)
            return false;

        ReadOnlySpan<AnimationJointInfo> joints = animation.ReadJoints(bearerMesh).Span;
        for (uint i = 0; i < joints.Length; i++)
        {
            if (string.Equals(joints[(int)i].Id, boundJointName, StringComparison.Ordinal))
            {
                resolvedJointIndex = i;
                break;
            }
        }
        if (resolvedJointIndex == uint.MaxValue) return false;

        ReadOnlySpan<JointPose> liveJoints = animation.ReadJointPose(bearerInstance).Joints.Span;
        if (resolvedJointIndex >= (uint)liveJoints.Length) return false;

        Transform jointWorld = liveJoints[(int)resolvedJointIndex].World;
        childWorldTransform = new Transform(
            jointWorld.Translation + Vector3.Transform(fact.Transform.Translation * jointWorld.Scale, jointWorld.Rotation),
            Quaternion.Normalize(jointWorld.Rotation * fact.Transform.Rotation),
            jointWorld.Scale * fact.Transform.Scale);
        return true;
    }

    [Fact]
    public void PropGripFromHandFrameProducesIdenticalWorldPoseAcrossUe5AndMpfbRigs()
    {
        foreach (bool isRight in (bool[])[true, false])
        {
            float sx = isRight ? 1f : -1f;
            Vector3 handPos = new(-0.52f * sx, 1.35f, 0.04f);
            Vector3 middlePos = handPos + new Vector3(-0.095f * sx, 0f, 0f);
            Vector3 indexPos = handPos + new Vector3(-0.090f * sx, 0f, 0.032f);
            Vector3 pinkyPos = handPos + new Vector3(-0.088f * sx, 0f, -0.032f);

            Quaternion mpfbHandRot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, isRight ? MathF.PI / 2f : -MathF.PI / 2f);
            Quaternion ue5HandRot = Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(0.41f * sx, -0.63f, 1.72f * sx));

            JointPose[] PoseWith(Quaternion handRot) =>
            [
                new(new(handPos, handRot, Vector3.One), new(handPos, handRot, Vector3.One)),
                new(new(middlePos, handRot, Vector3.One), new(middlePos, handRot, Vector3.One)),
                new(new(indexPos, handRot, Vector3.One), new(indexPos, handRot, Vector3.One)),
                new(new(pinkyPos, handRot, Vector3.One), new(pinkyPos, handRot, Vector3.One)),
            ];

            MotionBankHandFrame mpfb = Assert.NotNull(MotionBankHandFrame.TryFromRestPose(PoseWith(mpfbHandRot), 0, 1, 2, 3, isRight));
            MotionBankHandFrame ue5 = Assert.NotNull(MotionBankHandFrame.TryFromRestPose(PoseWith(ue5HandRot), 0, 1, 2, 3, isRight));

            // Sword grip: shaft angled slightly forward out of thumb-side, blade edge out of palm.
            Vector3 origin = new(0.01f, 0.075f, 0.025f);
            Vector3 shaft = new(1f, 0.2f, 0.05f);
            Vector3 outOfPalm = new(0f, 0.1f, 1f);

            PropGrip gripMpfb = PropGrip.FromHandFrame(mpfb, origin, shaft, outOfPalm, scale: 1.15f);
            PropGrip gripUe5 = PropGrip.FromHandFrame(ue5, origin, shaft, outOfPalm, scale: 1.15f);

            Assert.Equal(isRight ? "hand_r" : "hand_l", gripUe5.Joint);
            Assert.Equal(gripMpfb.Joint, gripUe5.Joint);
            Assert.Equal(1.15f, gripUe5.Scale, 1e-5f);

            Transform worldMpfb = gripMpfb.PlaceInWorld(new Transform(handPos, mpfbHandRot, Vector3.One));
            Transform worldUe5 = gripUe5.PlaceInWorld(new Transform(handPos, ue5HandRot, Vector3.One));

            Assert.True(Vector3.Distance(worldMpfb.Translation, worldUe5.Translation) < 1e-5f,
                $"World origin mismatch: {Vector3.Distance(worldMpfb.Translation, worldUe5.Translation)}");
            Assert.True(MathF.Abs(Quaternion.Dot(worldMpfb.Rotation, worldUe5.Rotation)) > 0.99999f,
                $"World orientation mismatch: dot={Quaternion.Dot(worldMpfb.Rotation, worldUe5.Rotation)}");
            Assert.Equal(worldMpfb.Scale, worldUe5.Scale);

            // Check that prop's +Y aligns with the requested shaft direction in world space.
            Vector3 expectedShaftWorld = Vector3.Normalize(Vector3.Transform(ue5.ToBoneLocal(shaft), ue5HandRot));
            Vector3 actualShaftWorld = Vector3.Transform(Vector3.UnitY, worldUe5.Rotation);
            Assert.True(Vector3.Dot(expectedShaftWorld, actualShaftWorld) > 0.9999f);
        }
    }

    [Fact]
    public void PropGripFromWeaponMountAndSocketMatchEngineTransforms()
    {
        Quaternion turn = Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(0.3f, -0.2f, 0.1f));
        WeaponMount mount = new("weapon_r", new Vector3(0.015f, -0.02f, 0.04f), turn, 1.25f);
        PropGrip fromMount = PropGrip.FromWeaponMount(mount);

        Assert.Equal("weapon_r", fromMount.Joint);
        Assert.Equal(mount.Position, fromMount.Offset);
        Assert.True(MathF.Abs(Quaternion.Dot(mount.Turn, fromMount.Rotation)) > 0.99999f);
        Assert.Equal(1.25f, fromMount.Scale, 1e-5f);

        Vector3 jointPos = new(1.2f, 1.4f, -0.8f);
        Quaternion jointRot = Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(-0.7f, 0.25f, 0.15f));
        // WeaponMount.Place operates in FirstPersonArms camera space (-Z forward), which adds a 180° Y turn over
        // the glTF joint-local frame (+Z forward) used by MeshJointAttachment / PropGrip.
        Quaternion cameraFlipY = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        Transform enginePlaced = mount.Place((jointPos, jointRot));
        Transform worldsPlaced = fromMount.PlaceInWorld(new Transform(jointPos, Quaternion.Normalize(jointRot * cameraFlipY), Vector3.One));

        Assert.True(Vector3.Distance(enginePlaced.Translation, worldsPlaced.Translation) < 1e-5f);
        Assert.True(MathF.Abs(Quaternion.Dot(enginePlaced.Rotation, worldsPlaced.Rotation)) > 0.99999f);
        Assert.Equal(enginePlaced.Scale, worldsPlaced.Scale);

        MotionBankSocket socket = new(new Vector3(0.02f, 0.03f, -0.01f), turn, 0.9f);
        PropGrip fromSocket = PropGrip.FromSocket("hand_r", socket);
        (Vector3 sockPos, Quaternion sockRot, float sockScale) = socket.PlaceInWorld(jointPos, jointRot);
        Transform gripSocketPlaced = fromSocket.PlaceInWorld(new Transform(jointPos, jointRot, Vector3.One));
        Assert.True(Vector3.Distance(sockPos, gripSocketPlaced.Translation) < 1e-5f);
        Assert.True(MathF.Abs(Quaternion.Dot(sockRot, gripSocketPlaced.Rotation)) > 0.99999f);
        Assert.Equal(sockScale, gripSocketPlaced.Scale.X, 1e-5f);
    }

    [Fact]
    public void BuildsAttachmentsSwitchesStancesDropsToGroundAndAllocatesZeroBytes()
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Material mat = engine.Graphics.CreateMaterial(new MaterialRequest(
                new Color(0.7f, 0.7f, 0.75f, 1f), default, 0.4f, new Color(1f, 1f, 1f, 1f), default, 0f, false));
            using MeshResource mesh = engine.Graphics.CreateMeshResource(new MeshResourceCreateRequest(
                new Vector3[] { new(0, 0, 0), new(0.1f, 0, 0), new(0, 1f, 0) },
                new Vector3[] { Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ },
                ReadOnlyMemory<Vector2>.Empty,
                new uint[] { 0u, 1u, 2u },
                new MeshGroup[] { new(0, 0, 3) },
                new MeshMaterialBinding[] { new(0, mat) }));
            using Appearance swordAppearance = engine.Graphics.CreateMeshAppearance(mesh);

            PropGrip shoulder = new("hand_r", new Vector3(0.02f, 0.05f, 0.01f), Quaternion.Identity, 1f);
            PropGrip aim = new("hand_r", new Vector3(0.04f, 0.11f, -0.03f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.6f), 1f);
            PropGrip sheathed = new("spine_03", new Vector3(-0.18f, -0.05f, -0.14f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.4f), 1f);

            HeldProp prop = new(shoulder);
            Assert.True(prop.IsHeld);
            Assert.True(prop.ConsumeJointChanged());
            Assert.False(prop.ConsumeJointChanged());

            PropAttachment attached = prop.BuildAttachment(propObjectId: 5002, bearerObjectId: 5001, swordAppearance);
            Assert.Equal(5002UL, attached.Fact.ObjectId);
            Assert.True(attached.Fact.HasParentObject);
            Assert.Equal(5001UL, attached.Fact.ParentObjectId);
            Assert.Equal(shoulder.LocalTransform, attached.Fact.Transform);
            Assert.Equal(5002UL, attached.JointAttachment.ChildObjectId);
            Assert.Equal("hand_r", attached.JointAttachment.Joint);

            // Smooth blend on the same joint does not mark JointChanged.
            prop.SwitchGrip(aim, blendSeconds: 0.2f);
            Assert.False(prop.ConsumeJointChanged());
            Assert.True(prop.IsBlending);
            prop.Step(0.1f);
            Assert.InRange(prop.CurrentGrip.Offset.Y, shoulder.Offset.Y + 0.01f, aim.Offset.Y - 0.01f);
            prop.Step(0.15f);
            Assert.False(prop.IsBlending);
            Assert.True(Vector3.Distance(aim.Offset, prop.CurrentGrip.Offset) < 1e-5f);

            // Switching to spine_03 flags JointChanged once.
            prop.SwitchGrip(sheathed, blendSeconds: 0.15f);
            Assert.True(prop.ConsumeJointChanged());
            Assert.False(prop.ConsumeJointChanged());
            PropAttachment backAttached = prop.BuildAttachment(5002, 5001, swordAppearance);
            Assert.Equal("spine_03", backAttached.JointAttachment.Joint);

            // Drop from last hand joint pose -> grounded transform with HasParentObject = false.
            prop.SwitchGrip(aim, blendSeconds: 0f);
            Transform handWorld = new(new Vector3(3.5f, 1.15f, -2.25f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.8f), Vector3.One);
            prop.DropFromJointPose(handWorld, groundY: 0.5f, groundClearance: 0.03f);
            Assert.True(prop.IsDropped);
            Assert.Equal(0.53f, prop.DroppedTransform.Translation.Y, 1e-4f);
            Assert.True(Vector3.Distance(new Vector3(handWorld.Translation.X, 0f, handWorld.Translation.Z),
                new Vector3(prop.DroppedTransform.Translation.X, 0f, prop.DroppedTransform.Translation.Z)) < 0.25f);

            AppearanceFact droppedFact = prop.BuildDroppedFact(5002, swordAppearance);
            Assert.False(droppedFact.HasParentObject);
            Assert.Equal(0UL, droppedFact.ParentObjectId);
            Assert.Equal(prop.DroppedTransform, droppedFact.Transform);

            // Explicit DropTransform helper.
            Transform explicitDrop = HeldProp.DropTransform(new Vector3(1f, 2f, 3f), yaw: 0.5f, groundY: 0f, groundClearance: 0.04f);
            Assert.Equal(new Vector3(1f, 0.04f, 3f), explicitDrop.Translation);
            Vector3 droppedShaft = Vector3.Transform(Vector3.UnitY, explicitDrop.Rotation);
            Assert.True(MathF.Abs(droppedShaft.Y) < 1e-4f, $"Expected dropped shaft lying flat on ground, got Y={droppedShaft.Y}");

            // Steady-state zero-allocation check.
            prop.Pickup(shoulder);
            for (int i = 0; i < 32; i++)
            {
                prop.Step(1f / 60f);
                _ = prop.BuildAttachment(5002, 5001, swordAppearance);
            }

            Memory.None(() =>
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 120; i++)
                {
                    if (i == 10) prop.SwitchGrip(aim, blendSeconds: 0.2f);
                    if (i == 60) prop.SwitchGrip(shoulder, blendSeconds: 0.2f);
                    prop.Step(1f / 60f);
                    PropAttachment att = prop.BuildAttachment(5002, 5001, swordAppearance);
                    Transform dropPreview = HeldProp.DropFromJoint(handWorld, prop.CurrentGrip, groundY: 0f);
                    if (!att.Fact.HasParentObject || !float.IsFinite(dropPreview.Translation.Y))
                        throw new InvalidOperationException();
                }
                return GC.GetAllocatedBytesForCurrentThread() - before;
            });
        });
    }
}
