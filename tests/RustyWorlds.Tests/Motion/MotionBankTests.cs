using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Footwork;
using RustyWorlds.Motion;
using RustyWorlds.Presentation;
using RustyWorlds.Settling;

namespace RustyWorlds.Tests.Motion;

public sealed class MotionBankTests
{
    private const string SampleManifestJson = """
        {
          "schema": "motion-bank-runtime/1",
          "bankId": "crossroads-test",
          "version": "1.0.0",
          "builtAt": "2026-12-31T18:00:00Z",
          "rig": "ue5-core-82",
          "fps": 30,
          "frames": {
            "adult_man": {
              "rigSignature": "sha256:abcdef0123456789abcdef01",
              "referenceGlb": "tomas.glb",
              "heightM": 1.78,
              "clipPacks": [
                {
                  "packId": "village",
                  "glb": "motions/adult_man-village.glb",
                  "marks": "motions/adult_man-village.marks.json",
                  "license": "MIT",
                  "clips": [
                    "Villager_Standing_Idle",
                    "Villager_Walk_Loop",
                    "Blacksmith_Forge_In",
                    "Blacksmith_Forge_Strike_Loop",
                    "Blacksmith_Forge_Ack",
                    "Blacksmith_Forge_Out"
                  ]
                }
              ],
              "clips": {
                "Villager_Standing_Idle": {
                  "packId": "village",
                  "glb": "motions/adult_man-village.glb",
                  "durationSec": 2.0,
                  "loop": true,
                  "hubIn": "stand_neutral",
                  "hubOut": "stand_neutral"
                },
                "Villager_Walk_Loop": {
                  "packId": "village",
                  "glb": "motions/adult_man-village.glb",
                  "durationSec": 1.0,
                  "loop": true,
                  "strideM": 1.44,
                  "footContacts": {
                    "left": [
                      { "startSec": 0.10, "endSec": 0.65, "startNorm": 0.10, "endNorm": 0.65, "zone": "flat" },
                      { "startSec": 0.80, "endSec": 0.90, "startNorm": 0.80, "endNorm": 0.90, "maxSlideMmPerSec": 450 }
                    ],
                    "right": [
                      { "startSec": 0.60, "endSec": 1.00, "startNorm": 0.60, "endNorm": 1.00, "zone": "heel" },
                      { "startSec": 0.00, "endSec": 0.18, "startNorm": 0.00, "endNorm": 0.18, "zone": "forefoot" }
                    ]
                  }
                },
                "Blacksmith_Forge_Strike_Loop": {
                  "packId": "village",
                  "glb": "motions/adult_man-village.glb",
                  "durationSec": 1.2,
                  "loop": true,
                  "stationId": "anvil_work",
                  "interruptWindows": [
                    { "phase": "windup", "startSec": 0.0, "endSec": 0.36 },
                    { "phase": "impact", "startSec": 0.36, "endSec": 0.72 },
                    { "phase": "recovery", "startSec": 0.72, "endSec": 1.2 }
                  ]
                }
              },
              "props": {
                "hammer": {
                  "hand": "R",
                  "attachBone": "hand_r",
                  "preset": "hammer",
                  "socket": {
                    "position": [0.02, -0.04, 0.01],
                    "rotation": [0, 0, 0, 1],
                    "scale": 1.0
                  },
                  "fingerQuaternions": {
                    "index_01_r": [0, 0, 0.3826834, 0.9238795]
                  },
                  "fitScore": 99
                }
              }
            }
          },
          "bodies": {
            "tomas": {
              "frame": "adult_man",
              "nearGlb": "tomas.glb",
              "farGlb": "tomas-far.glb",
              "license": "Apache-2.0"
            },
            "guard": {
              "frame": "adult_man",
              "nearGlb": "guard.glb",
              "license": "Apache-2.0"
            }
          },
          "cast": {
            "Tomas": "tomas",
            "Guard": "guard"
          },
          "stations": {
            "anvil_work": {
              "id": "anvil_work",
              "label": "Blacksmith Anvil",
              "workSurfaceHeightM": 0.85,
              "standOrigin": [0, 0, 0],
              "props": { "R": "hammer" }
            }
          },
          "activities": {
            "stand": {
              "mode": "loop",
              "clip": "Villager_Standing_Idle",
              "blendSec": 0.25,
              "morphs": { "blinkLoop": true }
            },
            "walk": {
              "mode": "locomotion",
              "clip": "Villager_Walk_Loop",
              "locomotion": { "driveMode": "crowd_matched", "plantFeet": true }
            },
            "work.anvil": {
              "mode": "station",
              "inClip": "Blacksmith_Forge_In",
              "loopClip": "Blacksmith_Forge_Strike_Loop",
              "ackClip": "Blacksmith_Forge_Ack",
              "outClip": "Blacksmith_Forge_Out",
              "station": "anvil_work",
              "props": { "R": "hammer" }
            }
          },
          "interactions": {
            "handoff.standing_cup": {
              "kind": "handoff_standing",
              "prop": "cup",
              "giverActivity": "handoff.give",
              "receiverActivity": "handoff.take",
              "formation": {
                "giverOffset": [0, -0.45],
                "giverYawDeg": 0,
                "receiverOffset": [0, 0.45],
                "receiverYawDeg": 180,
                "laneSeparationM": 0.9,
                "propHeightM": 1.04
              },
              "timing": {
                "contactStartNorm": 0.28,
                "transferNorm": 0.45,
                "contactEndNorm": 0.60,
                "secureSec": 0.22,
                "timeoutSec": 4.5
              },
              "tolerances": {
                "maxReachShortfallM": 0.06,
                "stopPosM": 0.08,
                "stopYawDeg": 10
              }
            }
          },
          "provenance": [
            { "asset": "body:tomas", "kind": "body", "source": "tomas.glb", "license": "Apache-2.0" }
          ]
        }
        """;

    [Fact]
    public void ParsesManifestAndComputesStrideStopsSocketsAndGifts()
    {
        MotionBankManifest manifest = MotionBankManifest.Parse(SampleManifestJson);
        Assert.Equal("crossroads-test", manifest.BankId);
        Assert.Equal("ue5-core-82", manifest.Rig);
        Assert.Equal(30f, manifest.Fps);
        Assert.Equal("tomas", manifest.ResolveBodyId("Tomas"));
        Assert.Equal("tomas", manifest.ResolveBodyId("tomas"));
        Assert.Equal("people/motions/adult_man-village.glb", MotionBankManifest.ResolveContentPath("motions/adult_man-village.glb", "people/"));

        MotionBankFrame frame = manifest.FrameOfBody("tomas");
        MotionBankClip walk = frame.Clips["Villager_Walk_Loop"];
        Stride refined = walk.ApplyToStride(Stride.Usual);
        Assert.Equal(1.44f, refined.Far, 1e-4f);
        Assert.Equal(1.0f, refined.Seconds, 1e-4f);
        Assert.Equal(0.10f, refined.Lands.Left, 1e-3f);
        Assert.Equal(0.65f, refined.Lifts.Left, 1e-3f);
        // Right wraps across 1.0 -> 0.18 (span = 0.58 >= 0.50).
        Assert.Equal(0.60f, refined.Lands.Right, 1e-3f);
        Assert.Equal(0.18f, refined.Lifts.Right, 1e-3f);

        MotionBankClip strike = frame.Clips["Blacksmith_Forge_Strike_Loop"];
        Assert.NotNull(strike.Stops);
        Assert.Equal(2, strike.Stops!.Length);
        Assert.Equal(0f, strike.Stops[0].From, 1e-3f);
        Assert.Equal(0.30f, strike.Stops[0].To, 1e-3f);
        Assert.Equal(0.60f, strike.Stops[1].From, 1e-3f);
        Assert.Equal(1.0f, strike.Stops[1].To, 1e-3f);

        MotionBankProp hammer = frame.Props["hammer"];
        Assert.Equal("hand_r", hammer.AttachBone);
        (Vector3 wp, Quaternion wr, float ws) = hammer.Socket.PlaceInWorld(new Vector3(1, 2, 3), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f));
        Assert.Equal(1.01f, wp.X, 1e-4f);
        Assert.Equal(1.96f, wp.Y, 1e-4f);
        Assert.Equal(2.98f, wp.Z, 1e-4f);
        Assert.Equal(1f, ws, 1e-4f);
        Assert.True(MathF.Abs(Quaternion.Dot(wr, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f))) > 0.9999f);

        Assert.True(manifest.TryGetInteraction("handoff.standing_cup", out MotionBankInteraction interaction));
        Gift gift = interaction.ToGift(2.0f);
        Assert.Equal(0.90f, gift.Reaches, 1e-3f);
        Assert.Equal(1.10f, gift.DrawsBack, 1e-3f);
        Assert.Equal(4.5f, gift.Waits, 1e-3f);
        Assert.Equal(0.90f, gift.Apart, 1e-3f);
    }

    [Theory]
    [InlineData("""{"schema":"wrong/1","bankId":"a","frames":{"f":{}}}""")]
    [InlineData("""{"schema":"motion-bank-runtime/1","bankId":"","frames":{"f":{}}}""")]
    [InlineData("""{"schema":"motion-bank-runtime/1","bankId":"a","frames":{}}""")]
    [InlineData("""{"schema":"motion-bank-runtime/1","bankId":"a","frames":{"f":{}},"bodies":{"b":{"frame":"missing","nearGlb":"b.glb"}}}""")]
    [InlineData("""{"schema":"motion-bank-runtime/1","bankId":"a","frames":{"f":{}},"bodies":{"b":{"frame":"f","nearGlb":"b.glb"}},"cast":{"Hero":"ghost"}}""")]
    public void RejectsInvalidManifests(string json)
    {
        Assert.Throws<InvalidDataException>(() => MotionBankManifest.Parse(json));
    }

    [Fact]
    public void OpensUe5BodiesSharedFrameClipPacksRigMapPropsAndPlantedLegsOnRealEngine()
    {
        byte[] nearGlb = BuildMinimalUe5BodyGlb(includeMorphs: true);
        byte[] farGlb = BuildMinimalUe5BodyGlb(includeMorphs: false);
        byte[] packGlb = BuildMinimalUe5ClipPackGlb([
            "Villager_Standing_Idle",
            "Villager_Walk_Loop",
            "Blacksmith_Forge_In",
            "Blacksmith_Forge_Strike_Loop",
            "Blacksmith_Forge_Ack",
            "Blacksmith_Forge_Out",
        ]);

        Dictionary<string, ReadOnlyMemory<byte>> content = new(StringComparer.Ordinal)
        {
            ["people/bank.runtime.json"] = Encoding.UTF8.GetBytes(SampleManifestJson),
            ["people/tomas.glb"] = nearGlb,
            ["people/tomas-far.glb"] = farGlb,
            ["people/guard.glb"] = nearGlb,
            ["people/motions/adult_man-village.glb"] = packGlb,
        };

        using EngineTestHost host = EngineTestHost.Create(new() { Content = content });
        host.Call(engine =>
        {
            using MotionBank bank = MotionBank.Open(engine, "people/bank.runtime.json");
            MotionBankLoadedBody tomas = bank.OpenCast("Tomas");
            MotionBankLoadedBody guard = bank.OpenCast("Guard");

            Assert.Same(tomas, bank.OpenBody("tomas"));
            Assert.NotNull(tomas.Far);
            Assert.Null(guard.Far);

            // Near & far meshes both get every clip pack of the shared frame.
            Assert.True(tomas.Near.TryGetActivityClip("stand", out MotionBankLoadedClip standClip));
            Assert.Equal("Villager_Standing_Idle", standClip.Name);
            Assert.True(tomas.Far!.TryGetActivityClip("walk", out MotionBankLoadedClip farWalk));
            Assert.Equal("Villager_Walk_Loop", farWalk.Name);
            Assert.True(guard.Near.TryGetStationClips("work.anvil", out MotionBankStationClips anvil));
            Assert.Equal("Blacksmith_Forge_In", anvil.In?.Name);
            Assert.Equal("Blacksmith_Forge_Strike_Loop", anvil.Loop.Name);
            Assert.Equal("Blacksmith_Forge_Ack", anvil.Ack?.Name);
            Assert.Equal("Blacksmith_Forge_Out", anvil.Out?.Name);

            Piece strikePiece = tomas.Near.BuildPiece(1, "Blacksmith_Forge_Strike_Loop");
            Assert.NotNull(strikePiece.Stops);
            Assert.Equal(2, strikePiece.Stops!.Length);

            // Canonical UE5 rig map: eyes, arms with UE5 distal-first forearm twists (01 near wrist ~0.8, 02 near elbow ~0.2), face morphs.
            MotionBankRigMap rig = tomas.Near.Rig;
            Assert.NotNull(rig.Pelvis);
            Assert.NotNull(rig.EyeLeft);
            Assert.NotNull(rig.EyeRight);
            Assert.NotNull(rig.RightArm);
            Assert.NotNull(rig.RightArm!.Value.Twist01);
            Assert.NotNull(rig.RightArm.Value.Twist02);
            Assert.InRange(rig.RightArm.Value.Twist01!.Value.Share, 0.70f, 0.90f);
            Assert.InRange(rig.RightArm.Value.Twist02!.Value.Share, 0.10f, 0.30f);
            Assert.False(rig.UpperBodyWeights.IsEmpty);
            Assert.False(rig.LowerBodyWeights.IsEmpty);
            Assert.False(rig.HeadWeights.IsEmpty);
            Assert.True(rig.Face.HasBlinkAndSpeech);
            Assert.False(tomas.Far!.Rig.Face.HasBlinkAndSpeech);

            // Face morph writer & bound prop finger overrides run with zero heap allocations.
            Face face = default;
            face.Step(7, 1.0, asleep: false, speaking: true, 0.25f);
            float[] morphBuf = new float[rig.Face.Count];
            Assert.True(tomas.Near.TryGetProp("hammer", out MotionBankBoundProp hammer));
            Assert.Equal(1, hammer.FingerCount);
            JointOverride[] overrideBuf = new JointOverride[hammer.FingerCount];
            JointPose handPose = new(
                new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One),
                new Transform(new Vector3(0.5f, 1.0f, 0.2f), Quaternion.Identity, Vector3.One));

            // Warm once before measuring allocations.
            rig.Face.Write(face, morphBuf);
            hammer.CopyFingerOverrides(overrideBuf, 0.5f);
            _ = hammer.PlaceInWorld(handPose);

            int written = 0;
            Vector3 worldPos = default;
            Memory.None(() =>
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                rig.Face.Write(face, morphBuf);
                written = hammer.CopyFingerOverrides(overrideBuf, 0.5f);
                (worldPos, _, _) = hammer.PlaceInWorld(handPose);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            });

            Assert.Equal(1, written);
            Assert.Equal(0.5f, overrideBuf[0].Weight);
            Assert.Equal(0.52f, worldPos.X, 1e-4f);
            Assert.Equal(face.Shut, morphBuf[rig.Face.BlinkLeft]);
            Assert.Equal(face.Open, morphBuf[rig.Face.MouthOpen]);

            // PlantedLegs hydrates & applies bank StrideM + FootContacts.
            (PlantedLegs legs, Stride stride) = tomas.PlantedLegsOf("stand", "walk");
            Assert.NotNull(legs);
            Assert.Equal(1.44f, stride.Far, 1e-4f);
            Assert.Equal(0.10f, stride.Lands.Left, 1e-3f);
            Assert.Equal(0.65f, stride.Lifts.Left, 1e-3f);
        });
    }

    // ── Minimal in-memory UE5-core-shaped GLB builders for self-contained EngineTestHost tests ─

    private readonly record struct TestJoint(string Name, string? Parent, Vector3 LocalPos);

    private static readonly TestJoint[] MinimalUe5Joints =
    [
        new("root", null, Vector3.Zero),
        new("pelvis", "root", new(0f, 0.95f, 0f)),
        new("spine_01", "pelvis", new(0f, 0.12f, 0f)),
        new("spine_02", "spine_01", new(0f, 0.16f, 0f)),
        new("neck_01", "spine_02", new(0f, 0.30f, 0f)),
        new("head", "neck_01", new(0f, 0.12f, 0f)),
        new("eye_l", "head", new(0.032f, 0.04f, 0.08f)),
        new("eye_r", "head", new(-0.032f, 0.04f, 0.08f)),
        new("clavicle_l", "spine_02", new(0.05f, 0.24f, 0f)),
        new("upperarm_l", "clavicle_l", new(0.13f, -0.02f, 0f)),
        new("lowerarm_l", "upperarm_l", new(0.28f, 0f, 0f)),
        // UE5 distal-first forearm twist numbering: twist_01 near wrist (80%), twist_02 near elbow (20%).
        new("lowerarm_twist_01_l", "lowerarm_l", new(0.20f, 0f, 0f)),
        new("lowerarm_twist_02_l", "lowerarm_l", new(0.05f, 0f, 0f)),
        new("hand_l", "lowerarm_l", new(0.25f, 0f, 0f)),
        new("clavicle_r", "spine_02", new(-0.05f, 0.24f, 0f)),
        new("upperarm_r", "clavicle_r", new(-0.13f, -0.02f, 0f)),
        new("lowerarm_r", "upperarm_r", new(-0.28f, 0f, 0f)),
        new("lowerarm_twist_01_r", "lowerarm_r", new(-0.20f, 0f, 0f)),
        new("lowerarm_twist_02_r", "lowerarm_r", new(-0.05f, 0f, 0f)),
        new("hand_r", "lowerarm_r", new(-0.25f, 0f, 0f)),
        new("index_01_r", "hand_r", new(-0.08f, 0f, 0.02f)),
        new("thigh_l", "pelvis", new(0.10f, -0.03f, 0f)),
        new("calf_l", "thigh_l", new(0f, -0.42f, 0f)),
        new("foot_l", "calf_l", new(0f, -0.42f, 0f)),
        new("ball_l", "foot_l", new(0f, -0.08f, 0.14f)),
        new("thigh_r", "pelvis", new(-0.10f, -0.03f, 0f)),
        new("calf_r", "thigh_r", new(0f, -0.42f, 0f)),
        new("foot_r", "calf_r", new(0f, -0.42f, 0f)),
        new("ball_r", "foot_r", new(0f, -0.08f, 0.14f)),
    ];

    private static byte[] BuildMinimalUe5BodyGlb(bool includeMorphs)
    {
        List<byte> bin = [];
        List<object> views = [];
        List<object> accessors = [];

        int AddAccessor(byte[] data, int componentType, int count, string type, float[]? min = null, float[]? max = null)
        {
            while (bin.Count % 4 != 0) bin.Add(0);
            int offset = bin.Count;
            bin.AddRange(data);
            int viewIdx = views.Count;
            views.Add(new { buffer = 0, byteOffset = offset, byteLength = data.Length });
            int accIdx = accessors.Count;
            Dictionary<string, object> acc = new()
            {
                ["bufferView"] = viewIdx,
                ["componentType"] = componentType,
                ["count"] = count,
                ["type"] = type,
            };
            if (min is not null) acc["min"] = min;
            if (max is not null) acc["max"] = max;
            accessors.Add(acc);
            return accIdx;
        }

        // Single skinned triangle + optional 4 canonical face morph targets.
        int posAcc = AddAccessor(Floats([0f, 0f, 0f, 0.2f, 0f, 0f, 0f, 1.7f, 0f]), 5126, 3, "VEC3", [0f, 0f, 0f], [0.2f, 1.7f, 0f]);
        int nrmAcc = AddAccessor(Floats([0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f]), 5126, 3, "VEC3");
        int jntAcc = AddAccessor([0, 0, 0, 0, 1, 0, 0, 0, 5, 0, 0, 0], 5121, 3, "VEC4");
        int wgtAcc = AddAccessor(Floats([1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f]), 5126, 3, "VEC4");
        int idxAcc = AddAccessor(UShorts([0, 1, 2]), 5123, 3, "SCALAR");

        List<Dictionary<string, int>> targets = [];
        string[] morphNames = ["blink_L", "blink_R", "mouth_open", "mouth_oh"];
        if (includeMorphs)
        {
            for (int m = 0; m < morphNames.Length; m++)
            {
                int deltaAcc = AddAccessor(Floats([0f, 0f, 0f, 0f, 0f, 0f, 0f, 0.002f * (m + 1), 0f]), 5126, 3, "VEC3", [0f, 0f, 0f], [0f, 0.002f * (m + 1), 0f]);
                targets.Add(new Dictionary<string, int> { ["POSITION"] = deltaAcc });
            }
        }

        (List<Dictionary<string, object>> nodes, int[] jointIndices, int ibmAcc) = BuildSkeletonNodes(AddAccessor);
        int meshNodeIdx = nodes.Count;
        nodes.Add(new Dictionary<string, object> { ["name"] = "BodyMesh", ["mesh"] = 0, ["skin"] = 0 });

        Dictionary<string, object> prim = new()
        {
            ["attributes"] = new Dictionary<string, int>
            {
                ["POSITION"] = posAcc,
                ["NORMAL"] = nrmAcc,
                ["JOINTS_0"] = jntAcc,
                ["WEIGHTS_0"] = wgtAcc,
            },
            ["indices"] = idxAcc,
        };
        if (includeMorphs) prim["targets"] = targets;

        Dictionary<string, object> mesh = new()
        {
            ["name"] = "Body",
            ["primitives"] = new[] { prim },
        };
        if (includeMorphs)
        {
            mesh["weights"] = new[] { 0f, 0f, 0f, 0f };
            mesh["extras"] = new { targetNames = morphNames };
        }

        Dictionary<string, object> doc = new()
        {
            ["asset"] = new { version = "2.0" },
            ["scene"] = 0,
            ["scenes"] = new[] { new { nodes = new[] { 0, meshNodeIdx } } },
            ["nodes"] = nodes,
            ["meshes"] = new[] { mesh },
            ["skins"] = new[] { new { name = "ue5-core-82", joints = jointIndices, inverseBindMatrices = ibmAcc, skeleton = 0 } },
            ["accessors"] = accessors,
            ["bufferViews"] = views,
            ["buffers"] = new[] { new { byteLength = bin.Count } },
        };
        return PackGlb(doc, bin);
    }

    private static byte[] BuildMinimalUe5ClipPackGlb(string[] clipNames)
    {
        List<byte> bin = [];
        List<object> views = [];
        List<object> accessors = [];

        int AddAccessor(byte[] data, int componentType, int count, string type, float[]? min = null, float[]? max = null)
        {
            while (bin.Count % 4 != 0) bin.Add(0);
            int offset = bin.Count;
            bin.AddRange(data);
            int viewIdx = views.Count;
            views.Add(new { buffer = 0, byteOffset = offset, byteLength = data.Length });
            int accIdx = accessors.Count;
            Dictionary<string, object> acc = new()
            {
                ["bufferView"] = viewIdx,
                ["componentType"] = componentType,
                ["count"] = count,
                ["type"] = type,
            };
            if (min is not null) acc["min"] = min;
            if (max is not null) acc["max"] = max;
            accessors.Add(acc);
            return accIdx;
        }

        (List<Dictionary<string, object>> nodes, int[] jointIndices, int ibmAcc) = BuildSkeletonNodes(AddAccessor);
        int thighL = Array.FindIndex(MinimalUe5Joints, j => j.Name == "thigh_l");
        int thighR = Array.FindIndex(MinimalUe5Joints, j => j.Name == "thigh_r");

        int timeAcc = AddAccessor(Floats([0f, 0.5f, 1.0f]), 5126, 3, "SCALAR", [0f], [1.0f]);
        Quaternion qFwd = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.35f);
        Quaternion qBack = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.35f);
        int leftRotAcc = AddAccessor(Floats([qFwd.X, qFwd.Y, qFwd.Z, qFwd.W, qBack.X, qBack.Y, qBack.Z, qBack.W, qFwd.X, qFwd.Y, qFwd.Z, qFwd.W]), 5126, 3, "VEC4");
        int rightRotAcc = AddAccessor(Floats([qBack.X, qBack.Y, qBack.Z, qBack.W, qFwd.X, qFwd.Y, qFwd.Z, qFwd.W, qBack.X, qBack.Y, qBack.Z, qBack.W]), 5126, 3, "VEC4");
        int restRotAcc = AddAccessor(Floats([0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f]), 5126, 3, "VEC4");

        List<object> animations = [];
        foreach (string clip in clipNames)
        {
            bool isWalk = clip.Contains("Walk", StringComparison.OrdinalIgnoreCase);
            animations.Add(new
            {
                name = clip,
                samplers = new object[]
                {
                    new { input = timeAcc, output = isWalk ? leftRotAcc : restRotAcc, interpolation = "LINEAR" },
                    new { input = timeAcc, output = isWalk ? rightRotAcc : restRotAcc, interpolation = "LINEAR" },
                },
                channels = new object[]
                {
                    new { sampler = 0, target = new { node = thighL, path = "rotation" } },
                    new { sampler = 1, target = new { node = thighR, path = "rotation" } },
                },
            });
        }

        Dictionary<string, object> doc = new()
        {
            ["asset"] = new { version = "2.0" },
            ["scene"] = 0,
            ["scenes"] = new[] { new { nodes = new[] { 0 } } },
            ["nodes"] = nodes,
            ["skins"] = new[] { new { name = "ue5-core-82", joints = jointIndices, inverseBindMatrices = ibmAcc, skeleton = 0 } },
            ["animations"] = animations,
            ["accessors"] = accessors,
            ["bufferViews"] = views,
            ["buffers"] = new[] { new { byteLength = bin.Count } },
        };
        return PackGlb(doc, bin);
    }

    private static (List<Dictionary<string, object>> Nodes, int[] JointIndices, int IbmAcc) BuildSkeletonNodes(
        Func<byte[], int, int, string, float[]?, float[]?, int> addAccessor)
    {
        Dictionary<string, int> byName = new(StringComparer.Ordinal);
        List<int>[] children = [.. Enumerable.Range(0, MinimalUe5Joints.Length).Select(_ => new List<int>())];
        Vector3[] worldPos = new Vector3[MinimalUe5Joints.Length];

        for (int i = 0; i < MinimalUe5Joints.Length; i++)
        {
            TestJoint j = MinimalUe5Joints[i];
            byName[j.Name] = i;
            if (j.Parent is not null)
            {
                int parentIdx = byName[j.Parent];
                children[parentIdx].Add(i);
                worldPos[i] = worldPos[parentIdx] + j.LocalPos;
            }
            else
            {
                worldPos[i] = j.LocalPos;
            }
        }

        List<Dictionary<string, object>> nodes = new(MinimalUe5Joints.Length);
        int[] jointIndices = new int[MinimalUe5Joints.Length];
        float[] ibmFloats = new float[MinimalUe5Joints.Length * 16];
        for (int i = 0; i < MinimalUe5Joints.Length; i++)
        {
            TestJoint j = MinimalUe5Joints[i];
            Dictionary<string, object> node = new()
            {
                ["name"] = j.Name,
                ["translation"] = new[] { j.LocalPos.X, j.LocalPos.Y, j.LocalPos.Z },
                ["rotation"] = new[] { 0f, 0f, 0f, 1f },
            };
            if (children[i].Count > 0) node["children"] = children[i].ToArray();
            nodes.Add(node);
            jointIndices[i] = i;

            // Column-major inverse bind matrix for pure translation.
            int b = i * 16;
            ibmFloats[b + 0] = 1f;
            ibmFloats[b + 5] = 1f;
            ibmFloats[b + 10] = 1f;
            ibmFloats[b + 12] = -worldPos[i].X;
            ibmFloats[b + 13] = -worldPos[i].Y;
            ibmFloats[b + 14] = -worldPos[i].Z;
            ibmFloats[b + 15] = 1f;
        }
        int ibmAcc = addAccessor(Floats(ibmFloats), 5126, MinimalUe5Joints.Length, "MAT4", null, null);
        return (nodes, jointIndices, ibmAcc);
    }

    private static byte[] PackGlb(Dictionary<string, object> doc, List<byte> bin)
    {
        while (bin.Count % 4 != 0) bin.Add(0);
        byte[] jsonRaw = JsonSerializer.SerializeToUtf8Bytes(doc);
        int jsonPad = (4 - jsonRaw.Length % 4) & 3;
        int jsonChunkLen = jsonRaw.Length + jsonPad;
        int total = 12 + 8 + jsonChunkLen + 8 + bin.Count;
        byte[] glb = new byte[total];
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(0, 4), 0x46546c67);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(4, 4), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(8, 4), (uint)total);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(12, 4), (uint)jsonChunkLen);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(16, 4), 0x4e4f534a);
        jsonRaw.CopyTo(glb, 20);
        for (int i = 0; i < jsonPad; i++) glb[20 + jsonRaw.Length + i] = 0x20;
        int binOff = 20 + jsonChunkLen;
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(binOff, 4), (uint)bin.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(binOff + 4, 4), 0x004e4942);
        bin.CopyTo(glb, binOff + 8);
        return glb;
    }

    private static byte[] Floats(float[] values)
    {
        byte[] bytes = new byte[values.Length * 4];
        for (int i = 0; i < values.Length; i++)
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * 4, 4), values[i]);
        return bytes;
    }

    private static byte[] UShorts(ushort[] values)
    {
        byte[] bytes = new byte[values.Length * 2];
        for (int i = 0; i < values.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * 2, 2), values[i]);
        return bytes;
    }
}
