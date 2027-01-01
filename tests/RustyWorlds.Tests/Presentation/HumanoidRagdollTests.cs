using System.Numerics;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Presentation;

namespace RustyWorlds.Tests.Presentation;

public sealed class HumanoidRagdollTests
{
    private static string LocateManGlb()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "crossroads", "content", "people", "man.glb");
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException("Could not locate crossroads/content/people/man.glb from test output directory.");
    }

    [Fact]
    public void RigResolvesRegardlessOfJointOrderAndRejectsNonHumanoidSkeletons()
    {
        AnimationJointInfo[] canonical = new AnimationJointInfo[Ue5HumanoidRig.Joints.Count];
        for (int i = 0; i < canonical.Length; i++)
            canonical[i] = new AnimationJointInfo(Ue5HumanoidRig.Joints[i], i == 0 ? uint.MaxValue : (uint)(i - 1));

        // Reverse order to prove resolution is strictly name-driven and order-independent.
        AnimationJointInfo[] reversed = [.. canonical.Reverse()];

        HumanoidRagdollRig rigA = HumanoidRagdollRig.Resolve(canonical, scale: 1f);
        HumanoidRagdollRig rigB = HumanoidRagdollRig.Resolve(reversed, scale: 1f);

        Assert.Equal(11, rigA.BoneCount);
        Assert.Equal(10, rigA.LinkCount);
        Assert.Equal(rigA.BoneCount, rigB.BoneCount);
        Assert.Equal(rigA.LinkCount, rigB.LinkCount);

        // Verify each bone's resolved joint index actually points to the same joint name in both tables.
        for (int i = 0; i < rigA.BoneCount; i++)
        {
            uint jA = rigA.Bones.Span[i].Joint;
            uint jB = rigB.Bones.Span[i].Joint;
            Assert.Equal(canonical[jA].Id, reversed[jB].Id);
        }

        AnimationJointInfo[] quadrupedStub = [new("root", uint.MaxValue), new("spine", 0), new("tail", 1)];
        Assert.False(HumanoidRagdollRig.TryResolve(quadrupedStub, out HumanoidRagdollRig? missing));
        Assert.Null(missing);
    }

    [Fact]
    public void SpawnsRealUe5RagdollAppliesStrikeImpulseSettlesOnGroundAndReadsZeroAlloc()
    {
        byte[] manGlb = File.ReadAllBytes(LocateManGlb());
        Dictionary<string, ReadOnlyMemory<byte>> content = new(StringComparer.Ordinal)
        {
            ["people/man.glb"] = manGlb,
        };

        using EngineTestHost host = EngineTestHost.Create(new() { Content = content });

        SpatialSession? session = null;
        DynamicsWorld? world = null;
        ContentReference? meshRef = null;
        RenderResource? mesh = null;
        Appearance? bodyAppearance = null;
        AnimationInstance? instance = null;
        HumanoidRagdollRig? rig = null;
        const ulong fighterObjectId = 7001;

        try
        {
            // Call 1: build solid floor slab (y in [-1, 0]) via SpatialSession + BindWorldCollision, load real ue5-core-82 body (man.glb), and publish snapshot so Engine computes a live pose.
            host.Call(engine =>
            {
                session = engine.Spatial.CreateSession(new SpatialSessionConfig(1.0, 16, VoxelSurfaceMode.GreedyCubes));
                Vector3 min = new(-30f, -1f, -30f), max = new(30f, 0f, 30f);
                Vector3[] floorVerts =
                [
                    new(min.X, min.Y, min.Z), new(max.X, min.Y, min.Z), new(max.X, max.Y, min.Z), new(min.X, max.Y, min.Z),
                    new(min.X, min.Y, max.Z), new(max.X, min.Y, max.Z), new(max.X, max.Y, max.Z), new(min.X, max.Y, max.Z),
                ];
                Triangle[] floorTris =
                [
                    new(0, 2, 1), new(0, 3, 2), new(4, 5, 6), new(4, 6, 7),
                    new(0, 1, 5), new(0, 5, 4), new(3, 7, 6), new(3, 6, 2),
                    new(0, 4, 7), new(0, 7, 3), new(1, 2, 6), new(1, 6, 5),
                ];
                engine.Spatial.ReplaceCollision(new CollisionReplaceRequest(
                    session,
                    new StaticMeshAsset[] { new(1, 0, (uint)floorVerts.Length, 0, (uint)floorTris.Length) },
                    floorVerts,
                    floorTris,
                    new StaticMeshInstance[] { new(2, 1, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One)) }));

                world = engine.Dynamics.CreateWorld(new DynamicsWorldConfig(new Vector3(0f, -9.81f, 0f)));
                engine.Dynamics.BindWorldCollision(new DynamicsWorldCollisionBindingRequest(world, session));

                meshRef = engine.Content.OpenReference(new("people/man.glb"));
                mesh = engine.Animation.OpenAnimatedMeshFromContent(new(meshRef));
                bodyAppearance = engine.Animation.CreateAnimatedMeshAppearance(new(mesh));
                ReadOnlySpan<AnimationJointInfo> joints = engine.Animation.ReadJoints(mesh).Span;
                rig = HumanoidRagdollRig.Resolve(joints, scale: 1f);

                instance = engine.Animation.CreateInstance(new(bodyAppearance, fighterObjectId));
                Transform startTransform = new(Vector3.Zero, Quaternion.Identity, Vector3.One);
                engine.Graphics.PublishSnapshot([new AppearanceFact(fighterObjectId, false, 0, startTransform, bodyAppearance, true, RenderLayer.Scene)]);
            });

            // Call 2: Engine has realized the published pose from Call 1; spawn ragdoll, apply strike impulse, step, and verify.
            host.Call(engine =>
            {
                HumanoidRagdollTuning defaults = HumanoidRagdollTuning.Default;
                Assert.Equal(1u, defaults.CollisionGroups);
                Assert.Equal(uint.MaxValue, defaults.CollisionMask);
                Assert.Equal(1f, defaults.Blend);

                using HumanoidRagdoll ragdoll = HumanoidRagdoll.Spawn(engine.Dynamics, world!, instance!, rig!);
                Assert.False(ragdoll.IsDisposed);
                Assert.Equal(rig!.BoneCount, ragdoll.Bones.Length);

                Vector3 initialPelvis = ragdoll.RootPosition;
                Assert.True(IsFinite(initialPelvis), $"Initial pelvis must be finite: {initialPelvis}");
                Assert.InRange(initialPelvis.Y, 0.70f, 1.25f);

                // Apply a strong sideways/backwards lethal sword strike impulse to the chest.
                ragdoll.ApplyHitImpulse(
                    engine.Dynamics,
                    RagdollRegion.Chest,
                    impulse: new Vector3(140f, 15f, -35f),
                    torque: new Vector3(0f, 8f, -12f));

                // Simulate at 60 Hz until Engine reports IsResting == true (bounded at 10 s / 600 steps),
                // verifying IsResting is false while actively falling/knocked back and becomes true upon settling.
                const float dt = 1f / 60f;
                const int maxSteps = 600;
                bool sawActiveMotion = false;
                int restedAtStep = -1;
                for (int step = 0; step < maxSteps; step++)
                {
                    engine.Dynamics.Step(new DynamicsStepRequest(world!, dt, 1, ReadOnlyMemory<DynamicsAction>.Empty));
                    ragdoll.ReadPose(engine.Dynamics);

                    ReadOnlySpan<Transform> bones = ragdoll.Bones;
                    Assert.Equal(rig.BoneCount, bones.Length);
                    for (int b = 0; b < bones.Length; b++)
                    {
                        Assert.True(IsFinite(bones[b].Translation), $"Non-finite bone {b} translation at step {step}: {bones[b].Translation}");
                        Assert.True(IsFinite(bones[b].Rotation), $"Non-finite bone {b} rotation at step {step}: {bones[b].Rotation}");
                        Assert.True(bones[b].Translation.Length() < 40f, $"Bone {b} exploded at step {step}: {bones[b].Translation}");
                    }

                    if (step < 30 && !ragdoll.IsResting)
                        sawActiveMotion = true;

                    if (step >= 30 && ragdoll.IsResting)
                    {
                        restedAtStep = step;
                        break;
                    }
                }

                Vector3 finalPelvis = ragdoll.RootPosition;
                // Must report active (IsResting == false) while falling/knocked back and reach true Engine sleep within the bounded window.
                Assert.True(sawActiveMotion, "Expected IsResting == false during active fall and strike knockback.");
                Assert.True(ragdoll.IsResting && restedAtStep >= 0,
                    $"Expected Engine to report IsResting == true within {maxSteps} steps ({maxSteps * dt:F1}s), finalPelvis={finalPelvis}.");

                // Pelvis dropped from standing height (~0.98m) to near the ground (y=0) without falling through the floor.
                Assert.True(finalPelvis.Y < initialPelvis.Y - 0.35f,
                    $"Expected pelvis to collapse toward ground: initialY={initialPelvis.Y:F3}, finalY={finalPelvis.Y:F3}");
                Assert.True(finalPelvis.Y > -0.15f,
                    $"Expected ground plane to catch pelvis above y=-0.15: finalY={finalPelvis.Y:F3}");
                // Chest strike impulse (+X) knocked the body visibly in +X.
                Assert.True(finalPelvis.X > initialPelvis.X + 0.25f,
                    $"Expected +X strike impulse to knock body sideways: initialX={initialPelvis.X:F3}, finalX={finalPelvis.X:F3}");

                // Active drive + blend adjustment work cleanly without Engine errors.
                DynamicsRagdollLinkDrive[] drives = new DynamicsRagdollLinkDrive[rig.LinkCount];
                Array.Fill(drives, new DynamicsRagdollLinkDrive(Stiffness: 20f, Damping: 4f, MaxTorque: 15f));
                ragdoll.SetDrive(engine.Dynamics, drives, DynamicsRagdollRoot.Simulated);
                ragdoll.SetBlend(engine.Dynamics, 0.75f);
                Assert.Equal(0.75f, ragdoll.Blend, 1e-4f);
                ragdoll.ClearDrive(engine.Dynamics);
                ragdoll.SetBlend(engine.Dynamics, 1f);

                // Strictly 0 bytes/frame GC for steady-state ReadPose.
                for (int i = 0; i < 16; i++)
                    ragdoll.ReadPose(engine.Dynamics);

                Memory.None(() =>
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    for (int i = 0; i < 120; i++)
                    {
                        ragdoll.ReadPose(engine.Dynamics);
                        Vector3 root = ragdoll.RootPosition;
                        Transform chest = ragdoll.PoseOf(RagdollRegion.Chest);
                        if (!IsFinite(root) || !IsFinite(chest.Translation))
                            throw new InvalidOperationException();
                    }
                    return GC.GetAllocatedBytesForCurrentThread() - before;
                });

                // Idempotent disposal with zero leaks/errors.
                ragdoll.Dispose();
                Assert.True(ragdoll.IsDisposed);
                ragdoll.Dispose();
            });
        }
        finally
        {
            host.Call(engine =>
            {
                engine.Graphics.PublishSnapshot([]);
                instance?.Dispose();
                bodyAppearance?.Dispose();
                mesh?.Dispose();
                meshRef?.Dispose();
                world?.Dispose();
                session?.Dispose();
            });
        }
    }

    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static bool IsFinite(Quaternion q) =>
        float.IsFinite(q.X) && float.IsFinite(q.Y) && float.IsFinite(q.Z) && float.IsFinite(q.W);
}
