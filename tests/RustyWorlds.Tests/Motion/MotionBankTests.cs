using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Rusty.Engine;
using Rusty.Engine.FirstPerson;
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
    public void ParsesMultiPartBodiesCustomBoneMapsAndPerPairFootContacts()
    {
        const string json = """
            {
              "schema": "motion-bank-runtime/1",
              "bankId": "multipart-and-creatures",
              "version": "1.0.0",
              "frames": {
                "adult_man": {
                  "heightM": 1.78,
                  "clipPacks": [
                    { "packId": "village", "glb": "motions/adult_man.glb", "license": "MIT", "bindByJointNames": true }
                  ]
                },
                "wolf": {
                  "heightM": 0.85,
                  "bindByJointNames": true,
                  "boneMap": {
                    "pelvis": "hip",
                    "spine01": "back_1",
                    "spine02": "back_2",
                    "neck01": "neck",
                    "head": "skull",
                    "legPairs": [
                      {
                        "id": "hind",
                        "left":  { "thigh": "hind_thigh_l",  "calf": "hind_shin_l",  "foot": "hind_paw_l",  "bendSign": -1 },
                        "right": { "thigh": "hind_thigh_r",  "calf": "hind_shin_r",  "foot": "hind_paw_r",  "bendSign": -1 }
                      },
                      {
                        "id": "front",
                        "left":  { "thigh": "front_thigh_l", "calf": "front_shin_l", "foot": "front_ankle_l", "ball": "front_toe_l" },
                        "right": { "thigh": "front_thigh_r", "calf": "front_shin_r", "foot": "front_ankle_r", "ball": "front_toe_r" }
                      }
                    ],
                    "faceMorphs": { "blinkLeft": "eye_shut_l", "blinkRight": "eye_shut_r", "mouthOpen": "jaw_open" }
                  },
                  "clips": {
                    "Wolf_Walk": {
                      "packId": "wolf",
                      "glb": "motions/wolf.glb",
                      "durationSec": 0.8,
                      "loop": true,
                      "strideM": 1.2,
                      "footContacts": {
                        "left":  [{ "startSec": 0.08, "endSec": 0.56, "startNorm": 0.10, "endNorm": 0.70 }],
                        "right": [{ "startSec": 0.48, "endSec": 0.80, "startNorm": 0.60, "endNorm": 1.00 }, { "startSec": 0.0, "endSec": 0.16, "startNorm": 0.0, "endNorm": 0.20 }],
                        "pairs": {
                          "hind": {
                            "left":  [{ "startSec": 0.12, "endSec": 0.60, "startNorm": 0.15, "endNorm": 0.75 }],
                            "right": [{ "startSec": 0.52, "endSec": 0.80, "startNorm": 0.65, "endNorm": 1.00 }, { "startSec": 0.0, "endSec": 0.20, "startNorm": 0.0, "endNorm": 0.25 }]
                          },
                          "front": {
                            "left":  [{ "startSec": 0.24, "endSec": 0.72, "startNorm": 0.30, "endNorm": 0.90 }],
                            "right": [{ "startSec": 0.64, "endSec": 0.80, "startNorm": 0.80, "endNorm": 1.00 }, { "startSec": 0.0, "endSec": 0.32, "startNorm": 0.0, "endNorm": 0.40 }]
                          }
                        }
                      }
                    }
                  }
                }
              },
              "bodies": {
                "resident_smith": {
                  "frame": "adult_man",
                  "nearParts": [
                    { "id": "hair",    "glb": "parts/hair_short.glb", "slot": "hair",    "bindByJointNames": true },
                    { "id": "body",    "glb": "parts/body_male.glb",  "slot": "body",    "primary": true },
                    { "id": "garment", "glb": "parts/coat.glb",       "slot": "garment", "bindByJointNames": true },
                    { "id": "hat",     "glb": "parts/hat.glb",        "slot": "hat",     "bindByJointNames": true },
                    { "id": "beard",   "glb": "parts/beard.glb",      "slot": "beard",   "bindByJointNames": true }
                  ],
                  "farGlb": "parts/smith_far.glb",
                  "license": "Apache-2.0"
                },
                "wardrobe_alias": {
                  "frame": "adult_man",
                  "parts": [
                    { "slot": "body", "glb": "parts/body_male.glb" },
                    { "slot": "cloak", "glb": "parts/cloak.glb" }
                  ],
                  "farParts": [
                    { "slot": "body", "glb": "parts/body_far.glb" },
                    { "slot": "cloak", "glb": "parts/cloak_far.glb" }
                  ]
                },
                "single_classic": {
                  "frame": "adult_man",
                  "nearGlb": "tomas.glb",
                  "farGlb": "tomas-far.glb"
                }
              }
            }
            """;

        MotionBankManifest manifest = MotionBankManifest.Parse(json);

        // Multi-part body with explicit primary index and single farGlb.
        MotionBankBody smith = manifest.Body("resident_smith");
        Assert.True(smith.IsMultiPart);
        Assert.Equal(5, smith.NearParts.Count);
        Assert.Equal(1, smith.PrimaryNearPartIndex);
        Assert.Equal("parts/body_male.glb", smith.NearGlb);
        Assert.Equal("parts/smith_far.glb", smith.FarGlb);
        Assert.Single(smith.FarParts);
        Assert.True(smith.NearParts[0].BindByJointNames);
        Assert.Equal("Apache-2.0", smith.NearParts[2].License);

        // "parts" alias and multi-part "farParts".
        MotionBankBody wardrobe = manifest.Body("wardrobe_alias");
        Assert.True(wardrobe.IsMultiPart);
        Assert.Equal(2, wardrobe.NearParts.Count);
        Assert.Equal("body", wardrobe.NearParts[0].Id);
        Assert.Equal("cloak", wardrobe.NearParts[1].Id);
        Assert.Equal(2, wardrobe.FarParts.Count);

        // Backward-compatible single-GLB body.
        MotionBankBody classic = manifest.Body("single_classic");
        Assert.False(classic.IsMultiPart);
        Assert.Single(classic.NearParts);
        Assert.Equal("tomas.glb", classic.NearGlb);
        Assert.Single(classic.FarParts);
        Assert.Equal("tomas-far.glb", classic.FarGlb);

        // Custom creature bone map + per-pair foot contacts.
        MotionBankFrame wolf = manifest.Frame("wolf");
        Assert.True(wolf.BindByJointNames);
        Assert.NotNull(wolf.BoneMap);
        Assert.Equal("hip", wolf.BoneMap!.Pelvis);
        Assert.Equal(2, wolf.BoneMap.LegPairs!.Count);
        Assert.Equal(-1f, wolf.BoneMap.LegPairs[0].Left.EffectiveBendSign);
        Assert.Null(wolf.BoneMap.LegPairs[0].Left.Ball);
        Assert.Equal("front_toe_l", wolf.BoneMap.LegPairs[1].Left.Ball);

        MotionBankClip wolfWalk = wolf.Clips["Wolf_Walk"];
        Stride hindStride = wolfWalk.ApplyToStride(Stride.Usual, "hind");
        Stride frontStride = wolfWalk.ApplyToStride(Stride.Usual, "front");
        Assert.Equal(1.2f, hindStride.Far, 1e-4f);
        Assert.Equal(0.15f, hindStride.Lands.Left, 1e-3f);
        Assert.Equal(0.75f, hindStride.Lifts.Left, 1e-3f);
        Assert.Equal(0.30f, frontStride.Lands.Left, 1e-3f);
        Assert.Equal(0.90f, frontStride.Lifts.Left, 1e-3f);
    }

    [Theory]
    [InlineData("""{"schema":"motion-bank-runtime/1","bankId":"a","frames":{"f":{}},"bodies":{"b":{"frame":"f"}}}""")]
    [InlineData("""{"schema":"motion-bank-runtime/1","bankId":"a","frames":{"f":{}},"bodies":{"b":{"frame":"f","nearParts":[{"id":"a","glb":""}]}}}""")]
    [InlineData("""{"schema":"motion-bank-runtime/1","bankId":"a","frames":{"f":{}},"bodies":{"b":{"frame":"f","nearParts":[{"id":"dup","glb":"a.glb"},{"id":"dup","glb":"b.glb"}]}}}""")]
    [InlineData("""{"schema":"motion-bank-runtime/1","bankId":"a","frames":{"f":{}},"bodies":{"b":{"frame":"f","nearParts":[{"id":"a","glb":"a.glb","primary":true},{"id":"b","glb":"b.glb","primary":true}]}}}""")]
    public void RejectsInvalidMultiPartBodies(string json)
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

    [Fact]
    public void DrivesMultiPartAssemblyWithPlantedLegsMorphCoexistenceSettlingAndZeroAllocations()
    {
        // Simulates a Chaos/Wandering assembled resident:
        // - head/base body (full UE5 skeleton + build_broad & facial morphs)
        // - garment (reordered torso+limbs subset skeleton, no fingers/eyes + build_broad morph)
        // - hair (head-only subset skeleton + skull_fit morph)
        // - beard (head-only subset skeleton + mouth_open morph)
        // - hat (head-only subset skeleton, zero morphs)
        TestJoint[] headSubsetJoints =
        [
            new("root", null, Vector3.Zero),
            new("pelvis", "root", new(0f, 0.95f, 0f)),
            new("spine_01", "pelvis", new(0f, 0.12f, 0f)),
            new("spine_02", "spine_01", new(0f, 0.16f, 0f)),
            new("neck_01", "spine_02", new(0f, 0.30f, 0f)),
            new("head", "neck_01", new(0f, 0.12f, 0f)),
        ];

        // Garment has limbs + torso in a DIFFERENT joint order and lacks fingers/eyes.
        TestJoint[] garmentJoints =
        [
            new("root", null, Vector3.Zero),
            new("pelvis", "root", new(0f, 0.95f, 0f)),
            new("thigh_r", "pelvis", new(-0.10f, -0.03f, 0f)),
            new("calf_r", "thigh_r", new(0f, -0.42f, 0f)),
            new("foot_r", "calf_r", new(0f, -0.42f, 0f)),
            new("ball_r", "foot_r", new(0f, -0.08f, 0.14f)),
            new("thigh_l", "pelvis", new(0.10f, -0.03f, 0f)),
            new("calf_l", "thigh_l", new(0f, -0.42f, 0f)),
            new("foot_l", "calf_l", new(0f, -0.42f, 0f)),
            new("ball_l", "foot_l", new(0f, -0.08f, 0.14f)),
            new("spine_01", "pelvis", new(0f, 0.12f, 0f)),
            new("spine_02", "spine_01", new(0f, 0.16f, 0f)),
            new("clavicle_r", "spine_02", new(-0.05f, 0.24f, 0f)),
            new("upperarm_r", "clavicle_r", new(-0.13f, -0.02f, 0f)),
            new("lowerarm_r", "upperarm_r", new(-0.28f, 0f, 0f)),
            new("hand_r", "lowerarm_r", new(-0.25f, 0f, 0f)),
        ];

        byte[] bodyGlb = BuildBodyGlb(MinimalUe5Joints, ["build_broad", "blink_L", "blink_R", "mouth_open", "mouth_oh"]);
        byte[] garmentGlb = BuildBodyGlb(garmentJoints, ["build_broad"]);
        byte[] hairGlb = BuildBodyGlb(headSubsetJoints, ["skull_fit"]);
        byte[] beardGlb = BuildBodyGlb(headSubsetJoints, ["mouth_open"]);
        byte[] hatGlb = BuildBodyGlb(headSubsetJoints, []);
        byte[] farGlb = BuildBodyGlb(MinimalUe5Joints, []);
        byte[] packGlb = BuildClipPackGlb(
            MinimalUe5Joints,
            "thigh_l",
            "thigh_r",
            ["Villager_Standing_Idle", "Villager_Walk_Loop", "Blacksmith_Forge_In", "Blacksmith_Forge_Strike_Loop", "Blacksmith_Forge_Out"]);

        const string manifestJson = """
            {
              "schema": "motion-bank-runtime/1",
              "bankId": "multipart-resident-test",
              "version": "1.0.0",
              "rig": "ue5-core-82",
              "fps": 30,
              "frames": {
                "adult_man": {
                  "heightM": 1.78,
                  "clipPacks": [
                    {
                      "packId": "village",
                      "glb": "motions/adult_man-village.glb",
                      "license": "MIT",
                      "clips": ["Villager_Standing_Idle", "Villager_Walk_Loop", "Blacksmith_Forge_In", "Blacksmith_Forge_Strike_Loop", "Blacksmith_Forge_Out"]
                    }
                  ],
                  "clips": {
                    "Villager_Standing_Idle": { "packId": "village", "glb": "motions/adult_man-village.glb", "durationSec": 2.0, "loop": true },
                    "Villager_Walk_Loop": {
                      "packId": "village",
                      "glb": "motions/adult_man-village.glb",
                      "durationSec": 1.0,
                      "loop": true,
                      "strideM": 1.42,
                      "footContacts": {
                        "left":  [{ "startSec": 0.10, "endSec": 0.65, "startNorm": 0.10, "endNorm": 0.65 }],
                        "right": [{ "startSec": 0.60, "endSec": 1.00, "startNorm": 0.60, "endNorm": 1.00 }, { "startSec": 0.00, "endSec": 0.15, "startNorm": 0.00, "endNorm": 0.15 }]
                      }
                    },
                    "Blacksmith_Forge_In": { "packId": "village", "glb": "motions/adult_man-village.glb", "durationSec": 0.6, "loop": false },
                    "Blacksmith_Forge_Strike_Loop": {
                      "packId": "village",
                      "glb": "motions/adult_man-village.glb",
                      "durationSec": 1.2,
                      "loop": true,
                      "interruptWindows": [
                        { "phase": "windup", "startSec": 0.0, "endSec": 0.36 },
                        { "phase": "impact", "startSec": 0.36, "endSec": 0.72 },
                        { "phase": "recovery", "startSec": 0.72, "endSec": 1.2 }
                      ]
                    },
                    "Blacksmith_Forge_Out": { "packId": "village", "glb": "motions/adult_man-village.glb", "durationSec": 0.5, "loop": false }
                  },
                  "props": {
                    "hammer": {
                      "hand": "R",
                      "attachBone": "hand_r",
                      "socket": { "position": [0.02, -0.04, 0.01], "rotation": [0, 0, 0, 1], "scale": 1.0 },
                      "fingerQuaternions": { "index_01_r": [0, 0, 0.3826834, 0.9238795] }
                    }
                  }
                }
              },
              "bodies": {
                "porte_smith": {
                  "frame": "adult_man",
                  "nearParts": [
                    { "id": "hair",    "glb": "parts/hair.glb",    "slot": "hair",    "bindByJointNames": true },
                    { "id": "body",    "glb": "parts/body.glb",    "slot": "body",    "primary": true },
                    { "id": "garment", "glb": "parts/garment.glb", "slot": "garment", "bindByJointNames": true },
                    { "id": "beard",   "glb": "parts/beard.glb",   "slot": "beard",   "bindByJointNames": true },
                    { "id": "hat",     "glb": "parts/hat.glb",     "slot": "hat",     "bindByJointNames": true }
                  ],
                  "farGlb": "parts/far.glb",
                  "license": "Apache-2.0"
                }
              },
              "activities": {
                "stand": { "mode": "loop", "clip": "Villager_Standing_Idle" },
                "walk":  { "mode": "locomotion", "clip": "Villager_Walk_Loop" },
                "work.anvil": {
                  "mode": "station",
                  "inClip": "Blacksmith_Forge_In",
                  "loopClip": "Blacksmith_Forge_Strike_Loop",
                  "outClip": "Blacksmith_Forge_Out"
                }
              }
            }
            """;

        Dictionary<string, ReadOnlyMemory<byte>> content = new(StringComparer.Ordinal)
        {
            ["people/bank.runtime.json"] = Encoding.UTF8.GetBytes(manifestJson),
            ["people/parts/body.glb"] = bodyGlb,
            ["people/parts/garment.glb"] = garmentGlb,
            ["people/parts/hair.glb"] = hairGlb,
            ["people/parts/beard.glb"] = beardGlb,
            ["people/parts/hat.glb"] = hatGlb,
            ["people/parts/far.glb"] = farGlb,
            ["people/motions/adult_man-village.glb"] = packGlb,
        };

        using EngineTestHost host = EngineTestHost.Create(new() { Content = content });
        host.Call(engine =>
        {
            using MotionBank bank = MotionBank.Open(engine, "people/bank.runtime.json");
            MotionBankLoadedBody smith = bank.OpenBody("porte_smith");
            Assert.True(smith.Near.IsMultiPart);
            Assert.Equal(5, smith.Near.Parts.Count);
            Assert.Equal(1, smith.Near.PrimaryPartIndex);
            Assert.Equal("body", smith.Near.PrimaryPart.Id);
            Assert.NotNull(smith.Far);
            Assert.False(smith.Far!.IsMultiPart);

            // Dynamic assembly sharing the same part GLBs reuses the exact Engine RenderResource & Appearance.
            MotionBankBodyPart[] dynamicParts =
            [
                new("body", "parts/body.glb", "body"),
                new("garment", "parts/garment.glb", "garment", BindByJointNames: true),
            ];
            MotionBankBodyLevel dynamicResident = bank.OpenAssembly("adult_man", dynamicParts);
            Assert.Equal(smith.Near.Parts[1].Mesh, dynamicResident.Parts[0].Mesh);
            Assert.Equal(smith.Near.Parts[2].Appearance, dynamicResident.Parts[1].Appearance);

            // Unified morph map contains morphs from primary body + hair (skull_fit), while beard shares mouth_open and garment shares build_broad.
            Assert.True(smith.Near.TryGetMorphIndex("build_broad", out int buildBroadIdx));
            Assert.True(smith.Near.TryGetMorphIndex("skull_fit", out int skullFitIdx));
            Assert.True(smith.Near.Rig.Face.HasBlinkAndSpeech);
            Assert.Equal(0, smith.Near.Parts[4].MorphCount); // hat has no morphs

            // PlantedLegs + HipsIn work transparently over the multi-part body (even when PrimaryPartIndex != 0).
            (PlantedLegs legs, Stride stride) = smith.PlantedLegsOf("stand", "walk");
            Assert.Equal(1.42f, stride.Far, 1e-4f);
            HipsInClip standHips = smith.HipsIn(legs, "stand");
            HipsInClip walkHips = smith.HipsIn(legs, "walk");

            // Settling (AtWork + Passage + Piece.Stops) composes directly from station clips (engine clip duration is 1.0 s).
            Assert.True(smith.Near.TryGetStationClips("work.anvil", out MotionBankStationClips anvil));
            Work work = new(new Repertoire(smith.Near.BuildPiece(1, anvil.Loop.Name)), anvil.ToPassage());
            AtWork atWork = default;
            atWork.Step(work, wants: true, ready: true, kept: false, who: 11, seconds: 0.5f);
            Assert.Equal(Settles.GetsIn, atWork.Stage);
            atWork.Step(work, wants: true, ready: true, kept: false, who: 11, seconds: 0.6f);
            Assert.Equal(Settles.In, atWork.Stage);

            // Split-skeleton OpenAssembledBody where part 0 is head-only (no legs) and part 1 is garment (legs + torso in reordered indices):
            // PlantedLegs automatically locates part 1, remaps pose outputs to unified joint indices, and SetPose submits cleanly to both.
            MotionBankLoadedBody splitResident = bank.OpenAssembledBody(
                "split_resident",
                "adult_man",
                [
                    new("head", "parts/hair.glb", "head", BindByJointNames: true),
                    new("limbs", "parts/garment.glb", "limbs", BindByJointNames: true),
                ]);
            Assert.True(splitResident.Near.Rig.HasLegs);
            (PlantedLegs splitLegs, Stride splitStride) = splitResident.PlantedLegsOf("stand", "walk");
            HipsInClip splitWalkHips = splitResident.HipsIn(splitLegs, "walk");
            AnimationInstance[] splitInstances = new AnimationInstance[2];
            splitResident.Near.CreateInstances(engine.Animation, [301, 302], splitInstances);
            try
            {
                Steps splitSteps = new(splitStride, new StepsTuning());
                splitSteps.Appear(Vector3.Zero, 0f);
                splitSteps.Step(new Vector3(0f, 0f, -0.08f), 0f, 1f / 30f, 1f);
                TwoBoneIk[] splitChains = new TwoBoneIk[PlantedLegs.Chains];
                JointOverride[] splitTurns = new JointOverride[PlantedLegs.Turns];
                Transform splitPlaced = new(splitSteps.Feet, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI), Vector3.One);
                splitLegs.Pose(splitSteps, splitPlaced, splitWalkHips.At(splitSteps.Phase), 1f, splitChains, splitTurns);
                splitResident.Near.SetPose(engine.Animation, splitInstances, splitChains, splitTurns);
            }
            finally
            {
                foreach (AnimationInstance inst in splitInstances) inst?.Dispose();
            }

            // Create one AnimationInstance per part.
            ulong[] entityIds = [101, 102, 103, 104, 105];
            AnimationInstance[] instances = new AnimationInstance[smith.Near.Parts.Count];
            smith.Near.CreateInstances(engine.Animation, entityIds, instances);
            try
            {
                Assert.True(smith.Near.TryGetActivityClip("stand", out MotionBankLoadedClip standClip));
                Assert.True(smith.Near.TryGetActivityClip("walk", out MotionBankLoadedClip walkClip));
                Assert.True(smith.Near.TryGetProp("hammer", out MotionBankBoundProp hammer));
                Assert.Equal(1, hammer.AttachPartIndex); // primary body part

                Steps steps = new(stride, new StepsTuning());
                steps.Appear(Vector3.Zero, 0f);
                Face face = default;
                MotionBankPoseScratch scratch = new();

                // Unified morph buffer with persistent build_broad and skull_fit morphs.
                float[] morphWeights = new float[smith.Near.MorphTargets.Length];
                morphWeights[buildBroadIdx] = 0.72f;
                morphWeights[skullFitIdx] = 0.35f;

                // Layers: base walk + upper-body masked anvil strike + right-finger masked layer (which hair/garment/beard/hat must omit).
                AnimationJointWeight[] layerWeights = new AnimationJointWeight[smith.Near.Rig.UpperBodyWeights.Length + 1];
                smith.Near.Rig.UpperBodyWeights.Span.CopyTo(layerWeights);
                Assert.True(smith.Near.TryJoint("index_01_r", out uint fingerJoint));
                layerWeights[^1] = new AnimationJointWeight(fingerJoint, 1f);
                AnimationClipLayer[] layers =
                [
                    new(standClip.ClipIndex, 0.2f, Normalized: true, Weight: 1f, Additive: false, ReferenceTime: 0f, JointWeightsStart: 0, JointWeightsLen: 0),
                    new(walkClip.ClipIndex, 0.25f, Normalized: true, Weight: 0.6f, Additive: false, ReferenceTime: 0f, JointWeightsStart: 0, JointWeightsLen: 0),
                    new(anvil.Loop.ClipIndex, 0.1f, Normalized: true, Weight: 0.5f, Additive: false, ReferenceTime: 0f, JointWeightsStart: 0, JointWeightsLen: (uint)smith.Near.Rig.UpperBodyWeights.Length),
                    new(anvil.Loop.ClipIndex, 0.0f, Normalized: true, Weight: 1.0f, Additive: false, ReferenceTime: 0f, JointWeightsStart: (uint)smith.Near.Rig.UpperBodyWeights.Length, JointWeightsLen: 1),
                ];

                TwoBoneIk[] chains = new TwoBoneIk[PlantedLegs.Chains];
                JointOverride[] overrides = new JointOverride[PlantedLegs.Turns + 1 + hammer.FingerCount];
                JointTwist[] twists = new JointTwist[2];
                int twistCount = smith.Near.Rig.RightArm!.Value.CopyTwists(twists);
                uint headJoint = smith.Near.Rig.Head!.Value;

                void RunOneStep(float dt, Vector3 targetPos)
                {
                    steps.Step(targetPos, yaw: 0.2f, seconds: dt, toGo: 2f);
                    atWork.Step(work, wants: true, ready: true, kept: false, who: 11, seconds: dt);
                    face.Step(11, 1.5, asleep: false, speaking: true, dt);

                    // Face.Apply preserves persistent build_broad and skull_fit morphs.
                    smith.Near.Rig.Face.Apply(face, morphWeights);

                    OfFeet<Vector3> hips = HipsInClip.Mix(standHips.At(0.1f), walkHips.At(steps.Phase), steps.Walks);
                    Transform placed = new(steps.Feet, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI - steps.Yaw), Vector3.One);
                    placed = placed with { Translation = placed.Translation - Vector3.UnitY * legs.Lower(steps, placed, hips) };

                    legs.Pose(steps, placed, hips, 1f, chains, overrides);
                    overrides[PlantedLegs.Turns] = JointOverride.AddLocalRotation(headJoint, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.25f), 1f);
                    int fingersWritten = hammer.CopyFingerOverrides(overrides.AsSpan(PlantedLegs.Turns + 1), 1f);

                    smith.Near.SetLayers(engine.Animation, instances, layers, layerWeights, scratch);
                    smith.Near.SetPose(
                        engine.Animation,
                        instances,
                        chains,
                        overrides.AsMemory(0, PlantedLegs.Turns + 1 + fingersWritten),
                        twists.AsMemory(0, twistCount),
                        scratch);
                    smith.Near.SetMorphWeights(engine.Animation, instances, morphWeights, scratch: scratch);
                }

                // Warm once (initializes scratch arrays).
                RunOneStep(1f / 30f, new Vector3(0f, 0f, -0.05f));

                // Verify build & skull-fit morphs coexisted untouched alongside blink & speech.
                Assert.Equal(0.72f, morphWeights[buildBroadIdx], 1e-5f);
                Assert.Equal(0.35f, morphWeights[skullFitIdx], 1e-5f);
                Assert.Equal(face.Open, morphWeights[smith.Near.Rig.Face.MouthOpen], 1e-5f);

                // Measure steady-state allocations across the full multi-part update path: must be strictly zero.
                long before = GC.GetAllocatedBytesForCurrentThread();
                RunOneStep(1f / 30f, new Vector3(0f, 0f, -0.10f));
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.Equal(0, allocated);

                // Regression R13396-2: multiple layers sharing the same joint-weight mask slice (start 0, len 1)
                // on a fresh scratch must size scratch for the sum of referenced mask lengths without throwing
                // IndexOutOfRangeException, and allocate 0 bytes in steady state after warmup.
                MotionBankPoseScratch freshScratch = new();
                AnimationJointWeight[] sharedHeadMask = [new AnimationJointWeight(headJoint, 1f)];
                AnimationClipLayer[] sharedMaskLayers =
                [
                    new(standClip.ClipIndex, 0.1f, Normalized: true, Weight: 0.5f, Additive: false, ReferenceTime: 0f, JointWeightsStart: 0, JointWeightsLen: 1),
                    new(anvil.Loop.ClipIndex, 0.4f, Normalized: true, Weight: 0.5f, Additive: false, ReferenceTime: 0f, JointWeightsStart: 0, JointWeightsLen: 1),
                ];
                smith.Near.SetLayers(engine.Animation, instances, sharedMaskLayers, sharedHeadMask, freshScratch);
                long sharedBefore = GC.GetAllocatedBytesForCurrentThread();
                smith.Near.SetLayers(engine.Animation, instances, sharedMaskLayers, sharedHeadMask, freshScratch);
                Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - sharedBefore);
            }
            finally
            {
                foreach (AnimationInstance inst in instances) inst?.Dispose();
            }
        });
    }

    [Fact]
    public void DrivesCustomQuadrupedCreatureRigAndLeglessRigOnRealEngine()
    {
        TestJoint[] wolfJoints =
        [
            new("root", null, Vector3.Zero),
            new("hip", "root", new(0f, 0.60f, -0.35f)),
            new("back_1", "hip", new(0f, 0.02f, 0.35f)),
            new("back_2", "back_1", new(0f, 0.02f, 0.35f)),
            new("neck", "back_2", new(0f, 0.12f, 0.15f)),
            new("skull", "neck", new(0f, 0.08f, 0.18f)),
            // Hind 3-bone legs (no ball joint, backward-bending hock).
            new("hind_thigh_l", "hip", new(0.12f, -0.05f, 0f)),
            new("hind_shin_l", "hind_thigh_l", new(0f, -0.28f, -0.05f)),
            new("hind_paw_l", "hind_shin_l", new(0f, -0.27f, 0.05f)),
            new("hind_thigh_r", "hip", new(-0.12f, -0.05f, 0f)),
            new("hind_shin_r", "hind_thigh_r", new(0f, -0.28f, -0.05f)),
            new("hind_paw_r", "hind_shin_r", new(0f, -0.27f, 0.05f)),
            // Front 4-bone legs (with toe joint).
            new("front_thigh_l", "back_2", new(0.12f, -0.06f, 0f)),
            new("front_shin_l", "front_thigh_l", new(0f, -0.27f, 0f)),
            new("front_ankle_l", "front_shin_l", new(0f, -0.25f, 0f)),
            new("front_toe_l", "front_ankle_l", new(0f, -0.04f, 0.08f)),
            new("front_thigh_r", "back_2", new(-0.12f, -0.06f, 0f)),
            new("front_shin_r", "front_thigh_r", new(0f, -0.27f, 0f)),
            new("front_ankle_r", "front_shin_r", new(0f, -0.25f, 0f)),
            new("front_toe_r", "front_ankle_r", new(0f, -0.04f, 0.08f)),
        ];

        TestJoint[] wormJoints =
        [
            new("root", null, Vector3.Zero),
            new("seg_1", "root", new(0f, 0.1f, 0.2f)),
            new("seg_2", "seg_1", new(0f, 0f, 0.2f)),
        ];

        byte[] wolfGlb = BuildBodyGlb(wolfJoints, []);
        byte[] wolfPackGlb = BuildClipPackGlb(wolfJoints, "hind_thigh_l", "hind_thigh_r", ["Wolf_Idle", "Wolf_Walk"]);
        byte[] wormGlb = BuildBodyGlb(wormJoints, []);

        const string manifestJson = """
            {
              "schema": "motion-bank-runtime/1",
              "bankId": "creature-families-test",
              "version": "1.0.0",
              "rig": "custom-creature",
              "frames": {
                "wolf": {
                  "heightM": 0.72,
                  "bindByJointNames": true,
                  "boneMap": {
                    "pelvis": "hip",
                    "spine01": "back_1",
                    "spine02": "back_2",
                    "neck01": "neck",
                    "head": "skull",
                    "legPairs": [
                      {
                        "id": "hind",
                        "left":  { "thigh": "hind_thigh_l",  "calf": "hind_shin_l",  "foot": "hind_paw_l",  "bendSign": -1 },
                        "right": { "thigh": "hind_thigh_r",  "calf": "hind_shin_r",  "foot": "hind_paw_r",  "bendSign": -1 }
                      },
                      {
                        "id": "front",
                        "left":  { "thigh": "front_thigh_l", "calf": "front_shin_l", "foot": "front_ankle_l", "ball": "front_toe_l" },
                        "right": { "thigh": "front_thigh_r", "calf": "front_shin_r", "foot": "front_ankle_r", "ball": "front_toe_r" }
                      }
                    ]
                  },
                  "clipPacks": [
                    { "packId": "loco", "glb": "motions/wolf.glb", "license": "MIT", "clips": ["Wolf_Idle", "Wolf_Walk"] }
                  ],
                  "clips": {
                    "Wolf_Idle": { "packId": "loco", "glb": "motions/wolf.glb", "durationSec": 1.0, "loop": true },
                    "Wolf_Walk": {
                      "packId": "loco",
                      "glb": "motions/wolf.glb",
                      "durationSec": 0.8,
                      "loop": true,
                      "strideM": 1.10,
                      "footContacts": {
                        "pairs": {
                          "hind": {
                            "left":  [{ "startSec": 0.08, "endSec": 0.56, "startNorm": 0.10, "endNorm": 0.70 }],
                            "right": [{ "startSec": 0.48, "endSec": 0.80, "startNorm": 0.60, "endNorm": 1.00 }, { "startSec": 0.0, "endSec": 0.16, "startNorm": 0.0, "endNorm": 0.20 }]
                          },
                          "front": {
                            "left":  [{ "startSec": 0.24, "endSec": 0.72, "startNorm": 0.30, "endNorm": 0.90 }],
                            "right": [{ "startSec": 0.64, "endSec": 0.80, "startNorm": 0.80, "endNorm": 1.00 }, { "startSec": 0.0, "endSec": 0.32, "startNorm": 0.0, "endNorm": 0.40 }]
                          }
                        }
                      }
                    }
                  }
                },
                "worm": {
                  "heightM": 0.20,
                  "clipPacks": []
                }
              },
              "bodies": {
                "timber_wolf": { "frame": "wolf", "nearGlb": "wolf.glb", "license": "MIT" },
                "cave_worm":   { "frame": "worm", "nearGlb": "worm.glb", "license": "MIT" }
              },
              "activities": {
                "stand": { "mode": "loop", "clip": "Wolf_Idle" },
                "walk":  { "mode": "locomotion", "clip": "Wolf_Walk" }
              }
            }
            """;

        Dictionary<string, ReadOnlyMemory<byte>> content = new(StringComparer.Ordinal)
        {
            ["creatures/bank.runtime.json"] = Encoding.UTF8.GetBytes(manifestJson),
            ["creatures/wolf.glb"] = wolfGlb,
            ["creatures/motions/wolf.glb"] = wolfPackGlb,
            ["creatures/worm.glb"] = wormGlb,
        };

        using EngineTestHost host = EngineTestHost.Create(new() { Content = content });
        host.Call(engine =>
        {
            using MotionBank bank = MotionBank.Open(engine, "creatures/bank.runtime.json");

            // Legless creature reports HasLegs == false and TryPlantedLegsOf == false without throwing.
            MotionBankLoadedBody worm = bank.OpenBody("cave_worm");
            Assert.False(worm.Near.Rig.HasLegs);
            Assert.False(worm.TryPlantedLegsOf(out _, out _));

            // Quadruped wolf resolves custom bones and both hind (3-bone) and front (4-bone) leg pairs.
            MotionBankLoadedBody wolf = bank.OpenBody("timber_wolf");
            Assert.True(wolf.Near.Rig.HasLegs);
            Assert.NotNull(wolf.Near.Rig.Pelvis);
            Assert.NotNull(wolf.Near.Rig.Head);
            Assert.Equal(2, wolf.Near.Rig.LegPairs.Count);
            Assert.All(wolf.Near.Rig.LegPairs, p => Assert.True(p.IsComplete));

            (PlantedLegs hindLegs, Stride hindStride) = wolf.PlantedLegsOfPair("hind", "stand", "walk");
            (PlantedLegs frontLegs, Stride frontStride) = wolf.PlantedLegsOfPair("front", "stand", "walk");
            Assert.Equal(2, hindLegs.TurnCount);  // 3-bone hind legs without ball joint
            Assert.Equal(4, frontLegs.TurnCount); // 4-bone front legs with toe joint
            Assert.Equal(0.10f, hindStride.Lands.Left, 1e-3f);
            Assert.Equal(0.70f, hindStride.Lifts.Left, 1e-3f);
            Assert.Equal(0.30f, frontStride.Lands.Left, 1e-3f);
            Assert.Equal(0.90f, frontStride.Lifts.Left, 1e-3f);

            // Regression R13396-1: default PlantedLegsOf() and TryPlantedLegsOf() inherit the default named pair ("hind")
            // so they apply its authored footContacts.pairs.hind timing instead of falling back to measured timing.
            Assert.Equal("hind", wolf.Near.Rig.DefaultLegPairId);
            (PlantedLegs defaultLegs, Stride defaultStride) = wolf.PlantedLegsOf("stand", "walk");
            Assert.Same(hindLegs, defaultLegs);
            Assert.Equal(hindStride, defaultStride);
            Assert.True(wolf.TryPlantedLegsOf(out PlantedLegs tryLegs, out Stride tryStride, "stand", "walk"));
            Assert.Same(hindLegs, tryLegs);
            Assert.Equal(hindStride, tryStride);

            HipsInClip hindHips = wolf.HipsIn(hindLegs, "walk");
            HipsInClip frontHips = wolf.HipsIn(frontLegs, "walk");
            Steps hindSteps = new(hindStride, new StepsTuning());
            Steps frontSteps = new(frontStride, new StepsTuning());
            hindSteps.Appear(Vector3.Zero, 0f);
            frontSteps.Appear(Vector3.Zero, 0f);

            AnimationInstance[] instances = new AnimationInstance[1];
            wolf.Near.CreateInstances(engine.Animation, [201], instances);
            try
            {
                TwoBoneIk[] chains = new TwoBoneIk[PlantedLegs.Chains * 2];
                JointOverride[] turns = new JointOverride[hindLegs.TurnCount + frontLegs.TurnCount];

                void StepWolf(float dt, Vector3 pos)
                {
                    hindSteps.Step(pos, 0f, dt, 1f);
                    frontSteps.Step(pos, 0f, dt, 1f);
                    Transform placed = new(hindSteps.Feet, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI), Vector3.One);
                    OfFeet<Vector3> hh = hindHips.At(hindSteps.Phase);
                    OfFeet<Vector3> fh = frontHips.At(frontSteps.Phase);
                    float lower = MathF.Max(hindLegs.Lower(hindSteps, placed, hh), frontLegs.Lower(frontSteps, placed, fh));
                    placed = placed with { Translation = placed.Translation - Vector3.UnitY * lower };

                    int hindTurns = hindLegs.Pose(hindSteps, placed, hh, 1f, chains.AsSpan(0, 2), turns, out _);
                    int frontTurns = frontLegs.Pose(frontSteps, placed, fh, 1f, chains.AsSpan(2, 2), turns.AsSpan(hindTurns), out _);
                    wolf.Near.SetPose(engine.Animation, instances, chains, turns.AsMemory(0, hindTurns + frontTurns));
                }

                // Warm once then verify zero steady-state allocations.
                StepWolf(1f / 30f, new Vector3(0f, 0f, -0.04f));
                long before = GC.GetAllocatedBytesForCurrentThread();
                StepWolf(1f / 30f, new Vector3(0f, 0f, -0.08f));
                Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            finally
            {
                instances[0]?.Dispose();
            }
        });
    }

    [Fact]
    public void ResolvesAllSixteenUe5HumanoidRigTwistsAndToleratesLegacyPartialRigs()
    {
        byte[] fullUe5Glb = BuildBodyGlb(FullUe5TwistsJoints, [.. Ue5HumanoidRig.FaceMorphs]);
        byte[] legacyPartialGlb = BuildBodyGlb(MinimalUe5Joints, ["blink_l", "blink_r", "mouth_open", "mouth_oh"]);
        byte[] torsoOnlyGlb = BuildBodyGlb(
        [
            new("root", null, Vector3.Zero),
            new("pelvis", "root", new(0f, 0.95f, 0f)),
            new("spine_01", "pelvis", new(0f, 0.12f, 0f)),
            new("spine_02", "spine_01", new(0f, 0.16f, 0f)),
            new("neck_01", "spine_02", new(0f, 0.30f, 0f)),
            new("head", "neck_01", new(0f, 0.12f, 0f)),
        ],
        []);

        const string manifestJson = """
            {
              "schema": "motion-bank-runtime/1",
              "bankId": "ue5-twists-test",
              "version": "1.0.0",
              "rig": "ue5-core-82",
              "frames": {
                "ue5":    { "heightM": 1.78, "clipPacks": [] },
                "legacy": { "heightM": 1.75, "clipPacks": [] },
                "torso":  { "heightM": 1.70, "clipPacks": [] }
              },
              "bodies": {
                "full":   { "frame": "ue5",    "nearGlb": "full.glb" },
                "legacy": { "frame": "legacy", "nearGlb": "legacy.glb" },
                "torso":  { "frame": "torso",  "nearGlb": "torso.glb" }
              }
            }
            """;

        Dictionary<string, ReadOnlyMemory<byte>> content = new(StringComparer.Ordinal)
        {
            ["rigs/bank.runtime.json"] = Encoding.UTF8.GetBytes(manifestJson),
            ["rigs/full.glb"] = fullUe5Glb,
            ["rigs/legacy.glb"] = legacyPartialGlb,
            ["rigs/torso.glb"] = torsoOnlyGlb,
        };

        using EngineTestHost host = EngineTestHost.Create(new() { Content = content });
        host.Call(engine =>
        {
            using MotionBank bank = MotionBank.Open(engine, "rigs/bank.runtime.json");

            // Full ue5-core-82 skeleton resolves all 16 Ue5HumanoidRig.Twists (8 Counter + 8 Follow) identically to RigTwist.Resolve.
            MotionBankLoadedBody full = bank.OpenBody("full");
            MotionBankRigMap rig = full.Near.Rig;
            JointTwist[] expectedTwists = RigTwist.Resolve(full.Near.Joints.Span, Ue5HumanoidRig.Twists);
            Assert.Equal(16, expectedTwists.Length);
            Assert.Equal(expectedTwists.Length, rig.Twists.Count);
            Assert.Equal(8, rig.Twists.Count(t => t.Kind == JointTwistKind.Counter));
            Assert.Equal(8, rig.Twists.Count(t => t.Kind == JointTwistKind.Follow));
            for (int i = 0; i < expectedTwists.Length; i++)
                Assert.Equal(expectedTwists[i], rig.Twists[i]);

            // Canonical Ue5HumanoidRig joint names & all 8 facial morph targets align directly.
            Assert.NotNull(rig.Root);
            Assert.Equal(Ue5HumanoidRig.Root, full.Near.Joints.Span[(int)rig.Root!.Value].Id);
            Assert.Equal(Ue5HumanoidRig.Pelvis, full.Near.Joints.Span[(int)rig.Pelvis!.Value].Id);
            Assert.Equal(Ue5HumanoidRig.Head, full.Near.Joints.Span[(int)rig.Head!.Value].Id);
            Assert.Equal(Ue5HumanoidRig.LeftEye, full.Near.Joints.Span[(int)rig.EyeLeft!.Value].Id);
            Assert.Equal(Ue5HumanoidRig.RightEye, full.Near.Joints.Span[(int)rig.EyeRight!.Value].Id);
            Assert.Equal(Ue5HumanoidRig.LeftLeg.Upper, rig.LeftLeg.Thigh);
            Assert.Equal(Ue5HumanoidRig.LeftBall, rig.LeftLeg.Ball);
            Assert.Equal(Ue5HumanoidRig.RightLeg.Upper, rig.RightLeg.Thigh);
            Assert.Equal(Ue5HumanoidRig.RightBall, rig.RightLeg.Ball);
            Assert.True(rig.Face.HasBlinkAndSpeech);
            Assert.Equal(8, rig.Face.Count);
            Assert.Equal(0, rig.Face.BlinkLeft);
            Assert.Equal(1, rig.Face.BlinkRight);
            Assert.Equal(2, rig.Face.MouthOpen);
            Assert.Equal(3, rig.Face.MouthOh);
            Assert.Equal(4, rig.Face.MouthSmile);
            Assert.Equal(5, rig.Face.MouthFrown);
            Assert.Equal(6, rig.Face.BrowUp);
            Assert.Equal(7, rig.Face.BrowFurrow);

            // MotionBankArm exposes backwards-compatible forearm Follow twists AND optional upper-arm Counter twists.
            MotionBankArm rightArm = rig.RightArm!.Value;
            Assert.NotNull(rightArm.Twist01);
            Assert.NotNull(rightArm.Twist02);
            Assert.Equal(JointTwistKind.Follow, rightArm.Twist01!.Value.Kind);
            Assert.Equal(JointTwistKind.Follow, rightArm.Twist02!.Value.Kind);
            Assert.NotNull(rightArm.UpperTwist01);
            Assert.NotNull(rightArm.UpperTwist02);
            Assert.Equal(JointTwistKind.Counter, rightArm.UpperTwist01!.Value.Kind);
            Assert.Equal(-0.8f, rightArm.UpperTwist01.Value.Share, 1e-5f);
            Assert.Equal(JointTwistKind.Counter, rightArm.UpperTwist02!.Value.Kind);
            Assert.Equal(-0.2f, rightArm.UpperTwist02.Value.Share, 1e-5f);

            // Backwards-compatible 2-slot buffer gets forearm Follow twists; 4-slot buffer gets all 4 arm twists.
            JointTwist[] armBuf2 = new JointTwist[2];
            Assert.Equal(2, rightArm.CopyTwists(armBuf2));
            Assert.Equal(JointTwistKind.Follow, armBuf2[0].Kind);
            Assert.Equal(JointTwistKind.Follow, armBuf2[1].Kind);
            JointTwist[] armBuf4 = new JointTwist[4];
            Assert.Equal(4, rightArm.CopyTwists(armBuf4));
            Assert.Equal(JointTwistKind.Counter, armBuf4[2].Kind);
            Assert.Equal(JointTwistKind.Counter, armBuf4[3].Kind);

            // MotionBankRigMap.CopyTwists is strictly zero-allocation.
            JointTwist[] allTwistsBuf = new JointTwist[16];
            int copied = rig.CopyTwists(allTwistsBuf);
            Assert.Equal(16, copied);
            Memory.None(() =>
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                copied = rig.CopyTwists(allTwistsBuf);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            });
            Assert.Equal(16, copied);
            for (int i = 0; i < 16; i++) Assert.Equal(expectedTwists[i], allTwistsBuf[i]);

            // Legacy/partial rig (only 4 forearm twists, lowercase blink morphs) skips missing twists cleanly without throwing.
            MotionBankLoadedBody legacy = bank.OpenBody("legacy");
            Assert.Equal(4, legacy.Near.Rig.Twists.Count);
            Assert.All(legacy.Near.Rig.Twists, t => Assert.Equal(JointTwistKind.Follow, t.Kind));
            Assert.Null(legacy.Near.Rig.RightArm!.Value.UpperTwist01);
            Assert.Null(legacy.Near.Rig.RightArm.Value.UpperTwist02);
            Assert.True(legacy.Near.Rig.Face.HasBlinkAndSpeech);

            // Torso-only rig (no arms, legs, or twists) tolerates absence cleanly without throwing.
            MotionBankLoadedBody torso = bank.OpenBody("torso");
            Assert.Empty(torso.Near.Rig.Twists);
            Assert.Null(torso.Near.Rig.LeftArm);
            Assert.Null(torso.Near.Rig.RightArm);
            Assert.False(torso.Near.Rig.HasLegs);
        });
    }

    [Fact]
    public void CanonicalArmAndRigTwistsAgreeViaRigTwistResolveEvenWithOffRatioRestGeometry()
    {
        // Regression R13412-1: place lowerarm_twist_01_r at 0.15 m along a 0.25 m forearm (60% geometric ratio)
        // and lowerarm_twist_02_r at 0.10 m (40% geometric ratio). Both MotionBankRigMap.Twists AND
        // MotionBankRigMap.RightArm must return the exact RigTwist.Resolve results (0.8f and 0.2f),
        // while a custom boneMap arm twist still derives its share geometrically (0.6f).
        TestJoint[] offRatioUe5Joints = [.. FullUe5TwistsJoints.Select(j => j.Name switch
        {
            "lowerarm_twist_01_r" => j with { LocalPos = new(-0.15f, 0f, 0f) },
            "lowerarm_twist_02_r" => j with { LocalPos = new(-0.10f, 0f, 0f) },
            _ => j,
        })];

        TestJoint[] customArmJoints =
        [
            new("root", null, Vector3.Zero),
            new("pelvis", "root", new(0f, 0.95f, 0f)),
            new("arm_upper_r", "pelvis", new(-0.15f, 0.45f, 0f)),
            new("arm_lower_r", "arm_upper_r", new(-0.28f, 0f, 0f)),
            new("arm_twist_01_r", "arm_lower_r", new(-0.15f, 0f, 0f)), // 0.15 / 0.25 = 0.60
            new("arm_hand_r", "arm_lower_r", new(-0.25f, 0f, 0f)),
        ];

        const string manifestJson = """
            {
              "schema": "motion-bank-runtime/1",
              "bankId": "off-ratio-twists-test",
              "version": "1.0.0",
              "rig": "ue5-core-82",
              "frames": {
                "ue5": { "heightM": 1.78, "clipPacks": [] },
                "custom": {
                  "heightM": 1.70,
                  "clipPacks": [],
                  "boneMap": {
                    "rightArm": {
                      "upper": "arm_upper_r",
                      "lower": "arm_lower_r",
                      "hand": "arm_hand_r",
                      "twist01": "arm_twist_01_r"
                    }
                  }
                }
              },
              "bodies": {
                "off_ratio": { "frame": "ue5",    "nearGlb": "off_ratio.glb" },
                "custom":    { "frame": "custom", "nearGlb": "custom.glb" }
              }
            }
            """;

        Dictionary<string, ReadOnlyMemory<byte>> content = new(StringComparer.Ordinal)
        {
            ["offratio/bank.runtime.json"] = Encoding.UTF8.GetBytes(manifestJson),
            ["offratio/off_ratio.glb"] = BuildBodyGlb(offRatioUe5Joints, []),
            ["offratio/custom.glb"] = BuildBodyGlb(customArmJoints, []),
        };

        using EngineTestHost host = EngineTestHost.Create(new() { Content = content });
        host.Call(engine =>
        {
            using MotionBank bank = MotionBank.Open(engine, "offratio/bank.runtime.json");

            // Canonical UE5 skeleton with off-ratio twist rest placement: rig.Twists and rig.RightArm agree bit-for-bit with RigTwist.Resolve.
            MotionBankLoadedBody offRatio = bank.OpenBody("off_ratio");
            MotionBankRigMap rig = offRatio.Near.Rig;
            JointTwist[] resolved = RigTwist.Resolve(offRatio.Near.Joints.Span, Ue5HumanoidRig.Twists);
            Assert.Equal(resolved.Length, rig.Twists.Count);
            for (int i = 0; i < resolved.Length; i++) Assert.Equal(resolved[i], rig.Twists[i]);

            MotionBankArm rightArm = rig.RightArm!.Value;
            JointTwist expectedLower01 = Assert.Single(rig.Twists, t => t.Joint == rightArm.Twist01!.Value.Joint);
            JointTwist expectedLower02 = Assert.Single(rig.Twists, t => t.Joint == rightArm.Twist02!.Value.Joint);
            JointTwist expectedUpper01 = Assert.Single(rig.Twists, t => t.Joint == rightArm.UpperTwist01!.Value.Joint);
            JointTwist expectedUpper02 = Assert.Single(rig.Twists, t => t.Joint == rightArm.UpperTwist02!.Value.Joint);
            Assert.Equal(expectedLower01, rightArm.Twist01!.Value);
            Assert.Equal(expectedLower02, rightArm.Twist02!.Value);
            Assert.Equal(expectedUpper01, rightArm.UpperTwist01!.Value);
            Assert.Equal(expectedUpper02, rightArm.UpperTwist02!.Value);
            Assert.Equal(0.8f, rightArm.Twist01.Value.Share, 1e-6f);
            Assert.Equal(0.2f, rightArm.Twist02.Value.Share, 1e-6f);

            // Custom boneMap arm twist keeps geometric share derivation (0.15 / 0.25 = 0.6) and agrees with rig.Twists.
            MotionBankLoadedBody custom = bank.OpenBody("custom");
            MotionBankArm customArm = custom.Near.Rig.RightArm!.Value;
            Assert.NotNull(customArm.Twist01);
            Assert.Equal(0.6f, customArm.Twist01!.Value.Share, 1e-5f);
            Assert.Equal(JointTwistKind.Follow, customArm.Twist01.Value.Kind);
            Assert.Single(custom.Near.Rig.Twists);
            Assert.Equal(customArm.Twist01.Value, custom.Near.Rig.Twists[0]);
        });
    }

    [Fact]
    public void SetPosePreservesCounterTwistsAcrossMultiPartAssembliesWithZeroAllocations()
    {
        // Reordered garment subset with upper-arm Counter twists + forearm Follow twists + leg twists in a different joint order.
        TestJoint[] garmentJoints =
        [
            new("root", null, Vector3.Zero),
            new("pelvis", "root", new(0f, 0.95f, 0f)),
            new("spine_01", "pelvis", new(0f, 0.12f, 0f)),
            new("spine_02", "spine_01", new(0f, 0.16f, 0f)),
            new("clavicle_r", "spine_02", new(-0.05f, 0.24f, 0f)),
            new("upperarm_r", "clavicle_r", new(-0.13f, -0.02f, 0f)),
            new("upperarm_twist_02_r", "upperarm_r", new(-0.22f, 0f, 0f)),
            new("upperarm_twist_01_r", "upperarm_r", new(-0.06f, 0f, 0f)),
            new("lowerarm_r", "upperarm_r", new(-0.28f, 0f, 0f)),
            new("lowerarm_twist_02_r", "lowerarm_r", new(-0.05f, 0f, 0f)),
            new("lowerarm_twist_01_r", "lowerarm_r", new(-0.20f, 0f, 0f)),
            new("hand_r", "lowerarm_r", new(-0.25f, 0f, 0f)),
        ];

        TestJoint[] hatJoints =
        [
            new("root", null, Vector3.Zero),
            new("pelvis", "root", new(0f, 0.95f, 0f)),
            new("spine_01", "pelvis", new(0f, 0.12f, 0f)),
            new("spine_02", "spine_01", new(0f, 0.16f, 0f)),
            new("neck_01", "spine_02", new(0f, 0.30f, 0f)),
            new("head", "neck_01", new(0f, 0.12f, 0f)),
        ];

        byte[] bodyGlb = BuildBodyGlb(FullUe5TwistsJoints, []);
        byte[] garmentGlb = BuildBodyGlb(garmentJoints, []);
        byte[] hatGlb = BuildBodyGlb(hatJoints, []);
        byte[] packGlb = BuildClipPackGlb(FullUe5TwistsJoints, "thigh_l", "thigh_r", ["Idle"]);

        const string manifestJson = """
            {
              "schema": "motion-bank-runtime/1",
              "bankId": "counter-twist-multipart-test",
              "version": "1.0.0",
              "rig": "ue5-core-82",
              "frames": {
                "ue5": {
                  "heightM": 1.78,
                  "clipPacks": [{ "packId": "base", "glb": "motions/base.glb", "license": "MIT", "bindByJointNames": true }],
                  "clips": { "Idle": { "packId": "base", "glb": "motions/base.glb", "durationSec": 1.0, "loop": true } }
                }
              },
              "bodies": {
                "smith": {
                  "frame": "ue5",
                  "nearParts": [
                    { "id": "body",    "glb": "parts/body.glb",    "slot": "body",    "primary": true },
                    { "id": "garment", "glb": "parts/garment.glb", "slot": "garment", "bindByJointNames": true },
                    { "id": "hat",     "glb": "parts/hat.glb",     "slot": "hat",     "bindByJointNames": true }
                  ]
                }
              }
            }
            """;

        Dictionary<string, ReadOnlyMemory<byte>> content = new(StringComparer.Ordinal)
        {
            ["mp/bank.runtime.json"] = Encoding.UTF8.GetBytes(manifestJson),
            ["mp/parts/body.glb"] = bodyGlb,
            ["mp/parts/garment.glb"] = garmentGlb,
            ["mp/parts/hat.glb"] = hatGlb,
            ["mp/motions/base.glb"] = packGlb,
        };

        using EngineTestHost host = EngineTestHost.Create(new() { Content = content });
        host.Call(engine =>
        {
            using MotionBank bank = MotionBank.Open(engine, "mp/bank.runtime.json");
            MotionBankLoadedBody smith = bank.OpenBody("smith");
            Assert.False(smith.Near.Parts[1].HasIdenticalJointLayout); // forces remap path on garment
            Assert.Equal(16, smith.Near.Rig.Twists.Count);

            ulong[] entityIds = [401, 402, 403];
            Transform identityWorld = new(Vector3.Zero, Quaternion.Identity, Vector3.One);
            AppearanceFact[] facts =
            [
                new(entityIds[0], false, 0, identityWorld, smith.Near.Parts[0].Appearance, true, RenderLayer.Scene, ShadowCasting.None),
                new(entityIds[1], false, 0, identityWorld, smith.Near.Parts[1].Appearance, true, RenderLayer.Scene, ShadowCasting.None),
                new(entityIds[2], false, 0, identityWorld, smith.Near.Parts[2].Appearance, true, RenderLayer.Scene, ShadowCasting.None),
            ];
            engine.Graphics.PublishSnapshot(facts);

            AnimationInstance[] instances = new AnimationInstance[3];
            smith.Near.CreateInstances(engine.Animation, entityIds, instances);
            try
            {
                Assert.True(smith.Near.TryGetClip("Idle", out MotionBankLoadedClip idle));
                AnimationClipLayer[] layers = [new(idle.ClipIndex, 0f, Normalized: true, Weight: 1f, Additive: false, ReferenceTime: 0f, JointWeightsStart: 0, JointWeightsLen: 0)];
                MotionBankPoseScratch scratch = new();
                smith.Near.SetLayers(engine.Animation, instances, layers, scratch: scratch);

                // Roll upperarm_r by +60 deg about X (the limb axis from upperarm_r to lowerarm_r) and hand_r by +60 deg about X.
                uint upperR = smith.Near.Rig.RightArm!.Value.Upper;
                uint handR = smith.Near.Rig.RightArm.Value.Hand;
                Quaternion roll = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 3f);
                JointOverride[] overrides =
                [
                    JointOverride.AddLocalRotation(upperR, roll, 1f),
                    JointOverride.AddLocalRotation(handR, roll, 1f),
                ];

                JointTwist[] allTwists = new JointTwist[smith.Near.Rig.Twists.Count];
                int twistCount = smith.Near.Rig.CopyTwists(allTwists);
                Assert.Equal(16, twistCount);

                // First sample garment without twists (baseline: twist joints inherit parent's exact roll).
                smith.Near.SetPose(engine.Animation, instances, ReadOnlyMemory<TwoBoneIk>.Empty, overrides, ReadOnlyMemory<JointTwist>.Empty, scratch);
                Assert.True(smith.Near.Parts[1].TryJoint("upperarm_twist_01_r", out uint gUpperTwist1));
                Assert.True(smith.Near.Parts[1].TryJoint("upperarm_r", out uint gUpperR));
                Assert.True(smith.Near.Parts[1].TryJoint("lowerarm_twist_01_r", out uint gLowerTwist1));
                JointPose[] noTwistPose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(instances[1], identityWorld, true)).ToArray();
                Quaternion upperBaseRot = noTwistPose[gUpperR].Model.Rotation;
                Quaternion upperTwistBaseRot = noTwistPose[gUpperTwist1].Model.Rotation;
                Quaternion lowerTwistBaseRot = noTwistPose[gLowerTwist1].Model.Rotation;
                Assert.True(MathF.Abs(Quaternion.Dot(upperBaseRot, upperTwistBaseRot)) > 0.999f);

                // Now submit all 16 Follow + Counter twists through MotionBankBodyLevel.SetPose across the multi-part assembly.
                smith.Near.SetPose(engine.Animation, instances, ReadOnlyMemory<TwoBoneIk>.Empty, overrides, allTwists.AsMemory(0, twistCount), scratch);
                JointPose[] withTwistPose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(instances[1], identityWorld, true)).ToArray();
                Quaternion upperTwistAfter = withTwistPose[gUpperTwist1].Model.Rotation;
                Quaternion lowerTwistAfter = withTwistPose[gLowerTwist1].Model.Rotation;

                // Counter twist (Share = -0.8) rotates upperarm_twist_01_r BACK towards rest (identity), leaving only ~20% of the 60 deg roll (~12 deg)
                // instead of the full 60 deg inherited roll (which would remain unchanged if Kind were dropped to Follow!).
                float baseAngleFromRest = 2f * MathF.Acos(Math.Clamp(MathF.Abs(upperTwistBaseRot.W), 0f, 1f));
                float afterAngleFromRest = 2f * MathF.Acos(Math.Clamp(MathF.Abs(upperTwistAfter.W), 0f, 1f));
                Assert.InRange(baseAngleFromRest, 0.95f, 1.15f); // ~60 deg (1.047 rad)
                Assert.InRange(afterAngleFromRest, 0.15f, 0.30f); // ~12 deg (0.209 rad) proves Counter twist preserved!

                // Follow twist (Share = +0.8) rotated lowerarm_twist_01_r significantly from its no-twist orientation.
                float lowerFollowDelta = 2f * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(lowerTwistBaseRot, lowerTwistAfter)), 0f, 1f));
                Assert.True(lowerFollowDelta > 0.5f, $"Expected forearm Follow twist to roll on remapped part, got {lowerFollowDelta} rad.");

                // Steady-state SetPose with all 16 Counter + Follow twists must allocate strictly zero bytes.
                Memory.None(() =>
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    smith.Near.SetPose(engine.Animation, instances, ReadOnlyMemory<TwoBoneIk>.Empty, overrides, allTwists.AsMemory(0, twistCount), scratch);
                    return GC.GetAllocatedBytesForCurrentThread() - before;
                });
            }
            finally
            {
                engine.Graphics.PublishSnapshot([]);
                foreach (AnimationInstance inst in instances) inst?.Dispose();
            }
        });
    }

    [Fact]
    public void LoadsUe5FirstPersonRigWeaponMountAndReadAssetExtrasOnRealEngine()
    {
        TestJoint[] fpJoints = BuildUe5FirstPersonTestJoints();
        Assert.Equal(Ue5FirstPersonRig.Joints.Count, fpJoints.Length);

        byte[] armsGlb = BuildFirstPersonArmsGlb(fpJoints, ["FP_Idle"]);
        object weaponExtras = new
        {
            firstPerson = new
            {
                weapon = new
                {
                    joint = Ue5FirstPersonRig.RightWeapon,
                    mount = new
                    {
                        position = new[] { 0.015f, -0.025f, 0.04f },
                        quaternion = new[] { 0f, 0f, 0f, 1f },
                        scale = 1.2f,
                    },
                },
            },
        };
        byte[] swordPackGlb = BuildClipPackGlb(fpJoints, Ue5FirstPersonRig.RightWeapon, Ue5FirstPersonRig.Camera, ["FP_Swing"], weaponExtras);

        Dictionary<string, ReadOnlyMemory<byte>> content = new(StringComparer.Ordinal)
        {
            ["fp/arms.glb"] = armsGlb,
            ["fp/sword.glb"] = swordPackGlb,
        };

        using EngineTestHost host = EngineTestHost.Create(new() { Content = content });
        host.Call(engine =>
        {
            // Direct IAnimationService.ReadAssetExtras + WeaponMount.Read on clip pack & arms mesh.
            using ContentReference packRef = engine.Content.OpenReference(new("fp/sword.glb"));
            using RenderResource pack = engine.Animation.OpenAnimationClipPackFromContent(new(packRef));
            ReadOnlyMemory<byte> packExtras = engine.Animation.ReadAssetExtras(pack);
            Assert.False(packExtras.IsEmpty);
            WeaponMount? mount = WeaponMount.Read(packExtras);
            Assert.NotNull(mount);
            Assert.Equal(Ue5FirstPersonRig.RightWeapon, mount!.Joint);
            Assert.Equal(new Vector3(0.015f, -0.025f, 0.04f), mount.Position);
            Assert.True(MathF.Abs(Quaternion.Dot(Quaternion.Identity, mount.Turn)) > 0.9999f);
            Assert.Equal(1.2f, mount.Scale, 1e-5f);

            using ContentReference armsRef = engine.Content.OpenReference(new("fp/arms.glb"));
            using RenderResource armsMesh = engine.Animation.OpenAnimatedMeshFromContent(new(armsRef));
            ReadOnlyMemory<byte> emptyExtras = engine.Animation.ReadAssetExtras(armsMesh);
            Assert.True(emptyExtras.IsEmpty);
            Assert.Null(WeaponMount.Read(emptyExtras));

            // End-to-end Ue5FirstPersonRig.Arms + FirstPersonArms clip playback, Mount lookup, Held pose & WeaponMount.Place.
            ArmRig fpRig = Ue5FirstPersonRig.Arms("fp/arms.glb", "FP_Idle", new ArmClipPack("fp/sword.glb", "test", "MIT"));
            Assert.Empty(fpRig.Problems());

            using FirstPersonArms fp = new(engine.Animation, engine.Content, HeldArms.Clips, fpRig, objectId: 9001);
            Assert.Contains("FP_Idle", fp.Clips);
            Assert.Contains("FP_Swing", fp.Clips);
            Assert.Null(fp.Mount("FP_Idle"));
            Assert.Equal(mount, fp.Mount("FP_Swing"));

            fp.Lead(new ArmClipFrame("FP_Swing", 0.25f, null, 0f), 1f / 60f);
            (Vector3 riddenGrip, Quaternion riddenTurn) = fp.Ride(HandAim.Clip);
            fp.Aim(HandAim.Clip, HandAim.Clip);
            (Vector3 Grip, Quaternion Turn)? held = fp.Held(offHand: false);
            Assert.NotNull(held);
            Assert.Equal(riddenGrip, held!.Value.Grip);
            Assert.True(MathF.Abs(Quaternion.Dot(riddenTurn, held.Value.Turn)) > 0.9999f);
            Transform placed = mount.Place(held.Value);
            Assert.Equal(new Vector3(1.2f), placed.Scale);
            Assert.True(float.IsFinite(placed.Translation.X) && float.IsFinite(placed.Translation.Y) && float.IsFinite(placed.Translation.Z));
        });
    }

    [Fact]
    public void HandFrameDerivesIdenticalAnatomicalGripAcrossUe5AndMpfbHandAxes()
    {
        // Same physical hand landmarks in model space, expressed under two differently rotated hand bone frames:
        // MPFB (+Y fingers, +X thumb, +Z palm) vs UE5 (-X fingers, +Z thumb, -Y palm on right; +X/-Z/+Y on left).
        foreach (bool isRight in (bool[])[true, false])
        {
            float sx = isRight ? 1f : -1f;
            Vector3 handPos = new(-0.55f * sx, 1.38f, 0.02f);
            Vector3 middlePos = handPos + new Vector3(-0.10f * sx, 0f, 0f);
            Vector3 indexPos = handPos + new Vector3(-0.095f * sx, 0f, 0.035f);
            Vector3 pinkyPos = handPos + new Vector3(-0.090f * sx, 0f, -0.035f);

            Quaternion mpfbHandRot = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, isRight ? MathF.PI / 2f : -MathF.PI / 2f);
            Quaternion ue5HandRot = Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(0.35f * sx, -0.52f, 1.85f * sx));

            JointPose[] PoseWith(Quaternion handRot) =>
            [
                new(new(handPos, handRot, Vector3.One), new(handPos, handRot, Vector3.One)),
                new(new(middlePos, handRot, Vector3.One), new(middlePos, handRot, Vector3.One)),
                new(new(indexPos, handRot, Vector3.One), new(indexPos, handRot, Vector3.One)),
                new(new(pinkyPos, handRot, Vector3.One), new(pinkyPos, handRot, Vector3.One)),
            ];

            MotionBankHandFrame mpfb = Assert.NotNull(MotionBankHandFrame.TryFromRestPose(PoseWith(mpfbHandRot), 0, 1, 2, 3, isRight));
            MotionBankHandFrame ue5 = Assert.NotNull(MotionBankHandFrame.TryFromRestPose(PoseWith(ue5HandRot), 0, 1, 2, 3, isRight));

            // Orthonormal basis with expected handedness.
            Assert.Equal(1f, mpfb.ThumbSide.Length(), 4);
            Assert.Equal(1f, ue5.Fingers.Length(), 4);
            Assert.Equal(0f, Vector3.Dot(ue5.ThumbSide, ue5.Fingers), 4);
            Assert.Equal(0f, Vector3.Dot(ue5.Fingers, ue5.Palm), 4);
            Assert.Equal(0f, Vector3.Dot(ue5.ThumbSide, ue5.Palm), 4);

            // Converting the same anatomical grip point into bone-local space and transforming by each bone's model
            // rotation yields the EXACT same model-space point on both rigs.
            Vector3 anatomical = new(0.005f, 0.085f, 0.030f);
            Vector3 worldMpfb = handPos + Vector3.Transform(mpfb.ToBoneLocal(anatomical), mpfbHandRot);
            Vector3 worldUe5 = handPos + Vector3.Transform(ue5.ToBoneLocal(anatomical), ue5HandRot);
            Assert.True(Vector3.Distance(worldMpfb, worldUe5) < 1e-5f, $"Expected identical world grip point, diff={Vector3.Distance(worldMpfb, worldUe5)}");

            Vector3 roundTrip = ue5.FromBoneLocal(ue5.ToBoneLocal(anatomical));
            Assert.True(Vector3.Distance(anatomical, roundTrip) < 1e-5f);
        }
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

    private static readonly TestJoint[] FullUe5TwistsJoints =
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
        new("upperarm_twist_01_l", "upperarm_l", new(0.06f, 0f, 0f)),
        new("upperarm_twist_02_l", "upperarm_l", new(0.22f, 0f, 0f)),
        new("lowerarm_l", "upperarm_l", new(0.28f, 0f, 0f)),
        new("lowerarm_twist_01_l", "lowerarm_l", new(0.20f, 0f, 0f)),
        new("lowerarm_twist_02_l", "lowerarm_l", new(0.05f, 0f, 0f)),
        new("hand_l", "lowerarm_l", new(0.25f, 0f, 0f)),
        new("clavicle_r", "spine_02", new(-0.05f, 0.24f, 0f)),
        new("upperarm_r", "clavicle_r", new(-0.13f, -0.02f, 0f)),
        new("upperarm_twist_01_r", "upperarm_r", new(-0.06f, 0f, 0f)),
        new("upperarm_twist_02_r", "upperarm_r", new(-0.22f, 0f, 0f)),
        new("lowerarm_r", "upperarm_r", new(-0.28f, 0f, 0f)),
        new("lowerarm_twist_01_r", "lowerarm_r", new(-0.20f, 0f, 0f)),
        new("lowerarm_twist_02_r", "lowerarm_r", new(-0.05f, 0f, 0f)),
        new("hand_r", "lowerarm_r", new(-0.25f, 0f, 0f)),
        new("thigh_l", "pelvis", new(0.10f, -0.03f, 0f)),
        new("thigh_twist_01_l", "thigh_l", new(0f, -0.08f, 0f)),
        new("thigh_twist_02_l", "thigh_l", new(0f, -0.28f, 0f)),
        new("calf_l", "thigh_l", new(0f, -0.42f, 0f)),
        new("calf_twist_01_l", "calf_l", new(0f, -0.34f, 0f)),
        new("calf_twist_02_l", "calf_l", new(0f, -0.14f, 0f)),
        new("foot_l", "calf_l", new(0f, -0.42f, 0f)),
        new("ball_l", "foot_l", new(0f, -0.08f, 0.14f)),
        new("thigh_r", "pelvis", new(-0.10f, -0.03f, 0f)),
        new("thigh_twist_01_r", "thigh_r", new(0f, -0.08f, 0f)),
        new("thigh_twist_02_r", "thigh_r", new(0f, -0.28f, 0f)),
        new("calf_r", "thigh_r", new(0f, -0.42f, 0f)),
        new("calf_twist_01_r", "calf_r", new(0f, -0.34f, 0f)),
        new("calf_twist_02_r", "calf_r", new(0f, -0.14f, 0f)),
        new("foot_r", "calf_r", new(0f, -0.42f, 0f)),
        new("ball_r", "foot_r", new(0f, -0.08f, 0.14f)),
    ];

    private static TestJoint[] BuildUe5FirstPersonTestJoints()
    {
        List<TestJoint> joints =
        [
            new("root", null, Vector3.Zero),
            new("camera", "root", Vector3.Zero),
            new("weapon_r", "root", new(-0.18f, -0.15f, 0.40f)),
            new("weapon_l", "root", new(0.18f, -0.15f, 0.40f)),
            new("pelvis", "root", new(0f, -0.75f, 0f)),
            new("spine_05", "pelvis", new(0f, 0.50f, 0f)),
        ];

        void AddArm(string side, float sx)
        {
            joints.Add(new($"clavicle_{side}", "spine_05", new(sx * 0.05f, 0.05f, 0f)));
            joints.Add(new($"upperarm_{side}", $"clavicle_{side}", new(sx * 0.13f, -0.02f, 0f)));
            joints.Add(new($"upperarm_twist_01_{side}", $"upperarm_{side}", new(sx * 0.06f, 0f, 0.05f)));
            joints.Add(new($"upperarm_twist_02_{side}", $"upperarm_{side}", new(sx * 0.22f, 0f, 0.15f)));
            joints.Add(new($"lowerarm_{side}", $"upperarm_{side}", new(sx * 0.04f, -0.10f, 0.26f)));
            joints.Add(new($"lowerarm_twist_01_{side}", $"lowerarm_{side}", new(0f, 0f, 0.20f)));
            joints.Add(new($"lowerarm_twist_02_{side}", $"lowerarm_{side}", new(0f, 0f, 0.05f)));
            joints.Add(new($"hand_{side}", $"lowerarm_{side}", new(0f, 0f, 0.25f)));
            joints.Add(new($"thumb_01_{side}", $"hand_{side}", new(-sx * 0.02f, -0.01f, 0.03f)));
            joints.Add(new($"thumb_02_{side}", $"thumb_01_{side}", new(0f, 0f, 0.03f)));
            joints.Add(new($"thumb_03_{side}", $"thumb_02_{side}", new(0f, 0f, 0.025f)));
            string[] fingers = ["index", "middle", "ring", "pinky"];
            for (int f = 0; f < fingers.Length; f++)
            {
                string fn = fingers[f];
                float lateral = sx * (-0.02f + f * 0.015f);
                joints.Add(new($"{fn}_metacarpal_{side}", $"hand_{side}", new(lateral, 0f, 0.05f)));
                joints.Add(new($"{fn}_01_{side}", $"{fn}_metacarpal_{side}", new(0f, 0f, 0.04f)));
                joints.Add(new($"{fn}_02_{side}", $"{fn}_01_{side}", new(0f, 0f, 0.03f)));
                joints.Add(new($"{fn}_03_{side}", $"{fn}_02_{side}", new(0f, 0f, 0.02f)));
            }
        }

        AddArm("l", 1f);
        AddArm("r", -1f);

        joints.Add(new("thigh_l", "pelvis", new(0.10f, -0.03f, 0f)));
        joints.Add(new("calf_l", "thigh_l", new(0f, -0.42f, 0f)));
        joints.Add(new("foot_l", "calf_l", new(0f, -0.42f, 0f)));
        joints.Add(new("ball_l", "foot_l", new(0f, -0.08f, 0.14f)));
        joints.Add(new("thigh_r", "pelvis", new(-0.10f, -0.03f, 0f)));
        joints.Add(new("calf_r", "thigh_r", new(0f, -0.42f, 0f)));
        joints.Add(new("foot_r", "calf_r", new(0f, -0.42f, 0f)));
        joints.Add(new("ball_r", "foot_r", new(0f, -0.08f, 0.14f)));
        return [.. joints];
    }

    private static byte[] BuildFirstPersonArmsGlb(TestJoint[] joints, string[] clipNames)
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

        int posAcc = AddAccessor(Floats([0f, 0f, 0f, 0.1f, 0f, 0.2f, 0f, 0.1f, 0.2f]), 5126, 3, "VEC3", [0f, 0f, 0f], [0.1f, 0.1f, 0.2f]);
        int nrmAcc = AddAccessor(Floats([0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f]), 5126, 3, "VEC3");
        int jntAcc = AddAccessor([0, 0, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0], 5121, 3, "VEC4");
        int wgtAcc = AddAccessor(Floats([1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f]), 5126, 3, "VEC4");
        int idxAcc = AddAccessor(UShorts([0, 1, 2]), 5123, 3, "SCALAR");

        (List<Dictionary<string, object>> nodes, int[] jointIndices, int ibmAcc) = BuildSkeletonNodes(joints, AddAccessor);
        int meshNodeIdx = nodes.Count;
        nodes.Add(new Dictionary<string, object> { ["name"] = "ArmsMesh", ["mesh"] = 0, ["skin"] = 0 });

        int timeAcc = AddAccessor(Floats([0f, 0.5f, 1.0f]), 5126, 3, "SCALAR", [0f], [1.0f]);
        int restRotAcc = AddAccessor(Floats([0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f]), 5126, 3, "VEC4");
        int weaponNode = Array.FindIndex(joints, j => j.Name == Ue5FirstPersonRig.RightWeapon);

        List<object> animations = [];
        foreach (string clip in clipNames)
        {
            animations.Add(new
            {
                name = clip,
                samplers = new object[] { new { input = timeAcc, output = restRotAcc, interpolation = "LINEAR" } },
                channels = new object[] { new { sampler = 0, target = new { node = weaponNode, path = "rotation" } } },
            });
        }

        Dictionary<string, object> doc = new()
        {
            ["asset"] = new { version = "2.0" },
            ["scene"] = 0,
            ["scenes"] = new[] { new { nodes = new[] { 0, meshNodeIdx } } },
            ["nodes"] = nodes,
            ["meshes"] = new[]
            {
                new Dictionary<string, object>
                {
                    ["name"] = "Arms",
                    ["primitives"] = new[]
                    {
                        new Dictionary<string, object>
                        {
                            ["attributes"] = new Dictionary<string, int>
                            {
                                ["POSITION"] = posAcc,
                                ["NORMAL"] = nrmAcc,
                                ["JOINTS_0"] = jntAcc,
                                ["WEIGHTS_0"] = wgtAcc,
                            },
                            ["indices"] = idxAcc,
                        },
                    },
                },
            },
            ["skins"] = new[] { new { name = "rig", joints = jointIndices, inverseBindMatrices = ibmAcc, skeleton = 0 } },
            ["animations"] = animations,
            ["accessors"] = accessors,
            ["bufferViews"] = views,
            ["buffers"] = new[] { new { byteLength = bin.Count } },
        };
        return PackGlb(doc, bin);
    }

    private static byte[] BuildMinimalUe5BodyGlb(bool includeMorphs) =>
        BuildBodyGlb(MinimalUe5Joints, includeMorphs ? ["blink_L", "blink_R", "mouth_open", "mouth_oh"] : []);

    private static byte[] BuildBodyGlb(TestJoint[] joints, string[] morphNames)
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

        byte j2 = (byte)Math.Min(1, joints.Length - 1);
        byte j3 = (byte)Math.Min(5, joints.Length - 1);
        int posAcc = AddAccessor(Floats([0f, 0f, 0f, 0.2f, 0f, 0f, 0f, 1.7f, 0f]), 5126, 3, "VEC3", [0f, 0f, 0f], [0.2f, 1.7f, 0f]);
        int nrmAcc = AddAccessor(Floats([0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f]), 5126, 3, "VEC3");
        int jntAcc = AddAccessor([0, 0, 0, 0, j2, 0, 0, 0, j3, 0, 0, 0], 5121, 3, "VEC4");
        int wgtAcc = AddAccessor(Floats([1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f]), 5126, 3, "VEC4");
        int idxAcc = AddAccessor(UShorts([0, 1, 2]), 5123, 3, "SCALAR");

        bool includeMorphs = morphNames.Length > 0;
        List<Dictionary<string, int>> targets = [];
        if (includeMorphs)
        {
            for (int m = 0; m < morphNames.Length; m++)
            {
                int deltaAcc = AddAccessor(Floats([0f, 0f, 0f, 0f, 0f, 0f, 0f, 0.002f * (m + 1), 0f]), 5126, 3, "VEC3", [0f, 0f, 0f], [0f, 0.002f * (m + 1), 0f]);
                targets.Add(new Dictionary<string, int> { ["POSITION"] = deltaAcc });
            }
        }

        (List<Dictionary<string, object>> nodes, int[] jointIndices, int ibmAcc) = BuildSkeletonNodes(joints, AddAccessor);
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
            mesh["weights"] = new float[morphNames.Length];
            mesh["extras"] = new { targetNames = morphNames };
        }

        Dictionary<string, object> doc = new()
        {
            ["asset"] = new { version = "2.0" },
            ["scene"] = 0,
            ["scenes"] = new[] { new { nodes = new[] { 0, meshNodeIdx } } },
            ["nodes"] = nodes,
            ["meshes"] = new[] { mesh },
            ["skins"] = new[] { new { name = "rig", joints = jointIndices, inverseBindMatrices = ibmAcc, skeleton = 0 } },
            ["accessors"] = accessors,
            ["bufferViews"] = views,
            ["buffers"] = new[] { new { byteLength = bin.Count } },
        };
        return PackGlb(doc, bin);
    }

    private static byte[] BuildMinimalUe5ClipPackGlb(string[] clipNames) =>
        BuildClipPackGlb(MinimalUe5Joints, "thigh_l", "thigh_r", clipNames);

    private static byte[] BuildClipPackGlb(TestJoint[] joints, string leftSwingJoint, string rightSwingJoint, string[] clipNames, object? assetExtras = null)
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

        (List<Dictionary<string, object>> nodes, int[] jointIndices, int ibmAcc) = BuildSkeletonNodes(joints, AddAccessor);
        int thighL = Array.FindIndex(joints, j => j.Name == leftSwingJoint);
        int thighR = Array.FindIndex(joints, j => j.Name == rightSwingJoint);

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

        Dictionary<string, object> asset = new() { ["version"] = "2.0" };
        if (assetExtras is not null) asset["extras"] = assetExtras;

        Dictionary<string, object> doc = new()
        {
            ["asset"] = asset,
            ["scene"] = 0,
            ["scenes"] = new[] { new { nodes = new[] { 0 } } },
            ["nodes"] = nodes,
            ["skins"] = new[] { new { name = "rig", joints = jointIndices, inverseBindMatrices = ibmAcc, skeleton = 0 } },
            ["animations"] = animations,
            ["accessors"] = accessors,
            ["bufferViews"] = views,
            ["buffers"] = new[] { new { byteLength = bin.Count } },
        };
        return PackGlb(doc, bin);
    }

    private static (List<Dictionary<string, object>> Nodes, int[] JointIndices, int IbmAcc) BuildSkeletonNodes(
        TestJoint[] joints,
        Func<byte[], int, int, string, float[]?, float[]?, int> addAccessor)
    {
        Dictionary<string, int> byName = new(StringComparer.Ordinal);
        List<int>[] children = [.. Enumerable.Range(0, joints.Length).Select(_ => new List<int>())];
        Vector3[] worldPos = new Vector3[joints.Length];

        for (int i = 0; i < joints.Length; i++)
        {
            TestJoint j = joints[i];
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

        List<Dictionary<string, object>> nodes = new(joints.Length);
        int[] jointIndices = new int[joints.Length];
        float[] ibmFloats = new float[joints.Length * 16];
        for (int i = 0; i < joints.Length; i++)
        {
            TestJoint j = joints[i];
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
        int ibmAcc = addAccessor(Floats(ibmFloats), 5126, joints.Length, "MAT4", null, null);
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
