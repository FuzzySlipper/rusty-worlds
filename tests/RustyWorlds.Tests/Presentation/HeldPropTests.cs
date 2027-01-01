using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.FirstPerson;
using Rusty.Engine.Testing;
using RustyWorlds.Motion;
using RustyWorlds.Presentation;

namespace RustyWorlds.Tests.Presentation;

public sealed class HeldPropTests
{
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
