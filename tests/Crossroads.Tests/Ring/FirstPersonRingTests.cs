using System.Numerics;
using System.Text.Json;
using Crossroads.Ring;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.FirstPerson;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using Xunit;

namespace Crossroads.Tests.Ring;

/// <summary>
/// Real <see cref="EngineTestHost"/> verification of Crossroads' <c>fp-view-68</c> first-person combat arms and mounted sword
/// in the Ring: rig &amp; extras contract, twist chains, Engine <see cref="FirstPersonArms"/> + <see cref="WeaponMount"/>,
/// every player combat state, simulation invariance, and strictly 0 bytes steady-state GC.
/// </summary>
public sealed class FirstPersonRingTests
{
    private static readonly string[] ExpectedClips =
    [
        FirstPersonHand.IdleClip,
        FirstPersonHand.SlashRightClip,
        FirstPersonHand.SlashLeftClip,
        FirstPersonHand.OverheadClip,
        FirstPersonHand.GuardClip,
        FirstPersonHand.GuardJoltClip,
        FirstPersonHand.OpenClip,
    ];

    [Fact]
    public void LoadsRealFpView68ArmsTwistsAndWeaponMountOnRealEngine()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            // 1. Arms mesh: exact 68 joints matching Ue5FirstPersonRig, Follow + Counter arm twists, and firstPerson.eyeAnchorM extras.
            using ContentReference armsRef = engine.Content.OpenReference(new(FirstPersonHand.ArmsContentPath));
            using RenderResource armsMesh = engine.Animation.OpenAnimatedMeshFromContent(new(armsRef));
            AnimationJointInfo[] joints = engine.Animation.ReadJoints(armsMesh).ToArray();
            Assert.Equal(Ue5FirstPersonRig.Joints.Count, joints.Length);
            Assert.Equal(68, joints.Length);
            foreach (string required in Ue5FirstPersonRig.Joints)
                Assert.Contains(joints, j => j.Id == required);

            // Verify canonical arm twist chains resolve both forearm Follow twists and upper-arm Counter twists.
            RigTwist[] armTwists = [.. Ue5HumanoidRig.Twists.Where(t => t.Joint.Contains("arm", StringComparison.Ordinal))];
            JointTwist[] resolvedTwists = RigTwist.Resolve(joints, armTwists);
            Assert.Equal(8, resolvedTwists.Length);
            Assert.Equal(4, resolvedTwists.Count(t => t.Kind == JointTwistKind.Follow));
            Assert.Equal(4, resolvedTwists.Count(t => t.Kind == JointTwistKind.Counter));

            ReadOnlyMemory<byte> armsExtras = engine.Animation.ReadAssetExtras(armsMesh);
            Assert.False(armsExtras.IsEmpty);
            using (JsonDocument doc = JsonDocument.Parse(armsExtras))
            {
                JsonElement fpNode = doc.RootElement.GetProperty("firstPerson");
                JsonElement eye = fpNode.GetProperty("eyeAnchorM");
                Assert.Equal(3, eye.GetArrayLength());
                for (int i = 0; i < 3; i++) Assert.True(float.IsFinite(eye[i].GetSingle()));
            }

            // 2. Clip pack: ReadAssetExtras + WeaponMount.Read returns valid weapon_r mount with finite transform and positive scale.
            using ContentReference packRef = engine.Content.OpenReference(new(FirstPersonHand.SwordClipsContentPath));
            using RenderResource pack = engine.Animation.OpenAnimationClipPackFromContent(new(packRef));
            ReadOnlyMemory<byte> packExtras = engine.Animation.ReadAssetExtras(pack);
            Assert.False(packExtras.IsEmpty);
            WeaponMount? mount = WeaponMount.Read(packExtras);
            Assert.NotNull(mount);
            Assert.Equal(Ue5FirstPersonRig.RightWeapon, mount!.Joint);
            AssertFinite(mount.Position);
            AssertUnitQuaternion(mount.Turn);
            Assert.True(mount.Scale > 0f && float.IsFinite(mount.Scale));

            // 3. Sword mesh opens cleanly as a renderable GLB appearance.
            using ContentReference swordRef = engine.Content.OpenReference(new(FirstPersonHand.SwordContentPath));
            using RenderResource swordMesh = engine.Animation.OpenAnimatedMeshFromContent(new(swordRef));
            using Appearance swordAppearance = engine.Animation.CreateAnimatedMeshAppearance(new(swordMesh));
            Assert.NotNull(swordAppearance);

            // 4. End-to-end Engine Ue5FirstPersonRig.Arms + FirstPersonArms verification on the real Ring assets.
            ArmRig rig = FirstPersonHand.CreateRig();
            Assert.Empty(rig.Problems());

            using FirstPersonArms fp = new(engine.Animation, engine.Content, HeldArms.Clips, rig, objectId: 910_001);
            foreach (string clip in ExpectedClips)
            {
                Assert.Contains(clip, fp.Clips);
                Assert.Equal(mount, fp.Mount(clip));
            }

            fp.Lead(new ArmClipFrame(FirstPersonHand.SlashRightClip, 0.25f, MotionPhase.Commit, 0f), 1f / 60f);
            (Vector3 Grip, Quaternion Turn) ridden = fp.Ride(HandAim.Clip);
            fp.Aim(HandAim.Clip, HandAim.Clip);
            AppearanceFact fpFact = fp.Fact(true);
            Assert.Equal(RenderLayer.Viewmodel, fpFact.Layer);
            Assert.True(Vector3.Distance(FirstPersonHand.ArmsTransform.Translation, fpFact.Transform.Translation) < 1e-5f);
            Assert.True(MathF.Abs(Quaternion.Dot(FirstPersonHand.ArmsTransform.Rotation, fpFact.Transform.Rotation)) > 0.9999f);

            (Vector3 Grip, Quaternion Turn)? held = fp.Held(offHand: false);
            Assert.NotNull(held);
            Assert.Equal(ridden.Grip, held!.Value.Grip);
            Transform placed = mount.Place(held.Value);
            AssertFinite(placed.Translation);
            AssertUnitQuaternion(placed.Rotation);
            Assert.Equal(new Vector3(mount.Scale), placed.Scale);
        });
    }

    [Fact]
    public void DrivesEveryRingPlayerStateWithValidViewmodelAndMountedWeapon()
    {
        using EngineTestHost host = Loaded.Host();
        Stage stage = Loaded.Begin(host, "ring");
        host.Call(engine =>
        {
            using (stage)
            {
                RingScene scene = Assert.IsType<RingScene>(stage.Scene);
                Vector3 playerFeet = new(0, 0, 8.5f);

                // Capture the exact published snapshot facts for arms & joint-attached sword on every Publish().
                AppearanceFact? publishedArms = null;
                AppearanceFact? publishedSword = null;
                ulong expectedArmsId = scene.World.IdOf(FirstPersonHand.ArmsLocalId);
                ulong expectedSwordId = BoxWorld.HungIdOf(FirstPersonHand.SwordLocalId);
                scene.World.Published += () =>
                {
                    publishedArms = null;
                    publishedSword = null;
                    foreach (ref readonly AppearanceFact fact in scene.World.Snapshot)
                    {
                        if (fact.ObjectId == expectedArmsId) publishedArms = fact;
                        else if (fact.ObjectId == expectedSwordId) publishedSword = fact;
                    }
                };

                void StepAndPublish(float dt = 1f / 60f)
                {
                    scene.Step(dt, playerFeet);
                    scene.Publish();
                }

                Transform AssertActiveSword(string expectedClip)
                {
                    FirstPersonHand hand = scene.FirstPersonHand;
                    Assert.True(hand.WasShown);
                    Assert.NotNull(hand.Mover);
                    Assert.NotNull(hand.SwordMount);
                    Assert.True(hand.WeaponJointIndex >= 0);
                    Assert.Equal(expectedClip, hand.LastFrame.Clip);
                    Assert.InRange(hand.LastFrame.Time, 0f, 1f);

                    // Verify the live published snapshot actually contains BOTH arms and joint-attached sword on RenderLayer.Viewmodel.
                    Assert.NotNull(publishedArms);
                    Assert.True(publishedArms!.Value.Visible);
                    Assert.Equal(RenderLayer.Viewmodel, publishedArms.Value.Layer);
                    Assert.Equal(FirstPersonHand.ArmsTransform, publishedArms.Value.Transform);

                    Assert.NotNull(publishedSword);
                    Assert.True(publishedSword!.Value.Visible);
                    Assert.Equal(RenderLayer.Viewmodel, publishedSword.Value.Layer);
                    Assert.True(publishedSword.Value.HasParentObject);
                    Assert.Equal(expectedArmsId, publishedSword.Value.ParentObjectId);
                    var hung = scene.World.HangsOn(FirstPersonHand.SwordLocalId);
                    Assert.NotNull(hung);
                    Assert.Equal(FirstPersonHand.ArmsLocalId, hung!.Value.By);
                    Assert.Equal(hand.SwordMount!.Joint, hung.Value.Joint);
                    Assert.Equal(new Transform(hand.SwordMount.Position, hand.SwordMount.Turn, new Vector3(hand.SwordMount.Scale)), hung.Value.At);

                    // Sample the live weapon_r joint pose on the real Engine and verify WeaponMount.Place produces a valid camera-space sword transform.
                    JointPose[] pose = engine.Animation.SampleJointPose(
                        AnimationPoseSampleRequest.OfCurrentPlayback(hand.Mover!, FirstPersonHand.ArmsTransform, true)).ToArray();
                    Transform weaponJoint = pose[hand.WeaponJointIndex].World;
                    AssertFinite(weaponJoint.Translation);
                    AssertUnitQuaternion(weaponJoint.Rotation);

                    Transform swordWorld = hand.SwordMount!.Place((weaponJoint.Translation, weaponJoint.Rotation));
                    AssertFinite(swordWorld.Translation);
                    AssertUnitQuaternion(swordWorld.Rotation);
                    Assert.Equal(new Vector3(hand.SwordMount.Scale), swordWorld.Scale);
                    // Weapon must stay in front of the eye (-Z in Rusty Engine viewmodel space) and within arm's reach.
                    Assert.True(swordWorld.Translation.Z < 0f, $"Expected sword in front of eye (-Z), got {swordWorld.Translation}");
                    Assert.True(swordWorld.Translation.Length() < 1.2f, $"Expected sword within reach, got {swordWorld.Translation}");
                    return swordWorld;
                }

                // 1. Idle
                StepAndPublish();
                Transform idleSword = AssertActiveSword(FirstPersonHand.IdleClip);

                // 2. FromRight blow (windup + recovery)
                Assert.True(scene.Fight.Strike(hard: false));
                Assert.Equal(Crossroads.Ring.Blow.FromRight, scene.Fight.Yours.Blow);
                StepAndPublish(0.08f);
                Transform rlSword = AssertActiveSword(FirstPersonHand.SlashRightClip);
                Assert.True(Vector3.Distance(idleSword.Translation, rlSword.Translation) > 0.005f);
                while (scene.Fight.Yours.DrawsBack) StepAndPublish();
                Assert.Equal(DoingIs.Recovery, scene.Fight.Yours.Is);
                AssertActiveSword(FirstPersonHand.SlashRightClip);
                while (scene.Fight.Yours.Strikes) StepAndPublish();

                // 3. FromLeft alternating blow
                Assert.True(scene.Fight.Strike(hard: false));
                Assert.Equal(Crossroads.Ring.Blow.FromLeft, scene.Fight.Yours.Blow);
                StepAndPublish(0.08f);
                AssertActiveSword(FirstPersonHand.SlashLeftClip);
                while (scene.Fight.Yours.Strikes) StepAndPublish();

                // 4. Above heavy blow
                Assert.True(scene.Fight.Strike(hard: true));
                Assert.Equal(Crossroads.Ring.Blow.Above, scene.Fight.Yours.Blow);
                StepAndPublish(0.10f);
                AssertActiveSword(FirstPersonHand.OverheadClip);
                while (scene.Fight.Yours.Strikes) StepAndPublish();

                // 5. Guard rising & held up
                scene.Fight.Yours.Asks(true);
                StepAndPublish(0.05f);
                Assert.True(scene.Fight.Yours.Height > 0f);
                AssertActiveSword(FirstPersonHand.GuardClip);
                for (int i = 0; i < 30; i++) StepAndPublish();
                Assert.Equal(GuardIs.Up, scene.Fight.Yours.GuardIs);
                Transform guardSword = AssertActiveSword(FirstPersonHand.GuardClip);
                Assert.True(Vector3.Distance(idleSword.Translation, guardSword.Translation) > 0.01f);

                // 6. Caught blow recoil jolt while guarding
                scene.Fight.Yours.SeemsCaught();
                StepAndPublish(0.02f);
                AssertActiveSword(FirstPersonHand.GuardJoltClip);
                for (int i = 0; i < 15; i++) StepAndPublish();
                AssertActiveSword(FirstPersonHand.GuardClip);

                // Lower guard back to Idle
                scene.Fight.Yours.Asks(false);
                for (int i = 0; i < 40; i++) StepAndPublish();
                AssertActiveSword(FirstPersonHand.IdleClip);

                // 7. Turned aside / Open recovery
                scene.Fight.Yours.TurnedAside(0.5f);
                StepAndPublish(0.05f);
                Assert.True(scene.Fight.Yours.IsOpen);
                AssertActiveSword(FirstPersonHand.OpenClip);
                while (scene.Fight.Yours.IsOpen) StepAndPublish();

                // 8. Empty hands falls back cleanly to RingLook.Hand (fp arms & sword absent from published snapshot)
                scene.Values.Takes(RingValues.Empty);
                Assert.Equal(Held.Nothing, scene.Fight.Yours.Holding);
                StepAndPublish();
                Assert.False(scene.FirstPersonHand.WasShown);
                Assert.Null(publishedArms);
                Assert.Null(publishedSword);

                // Switch back to sword -> fp-view-68 arms resume cleanly
                scene.Values.Takes(RingValues.WithSword);
                Assert.Equal(Held.Sword, scene.Fight.Yours.Holding);
                StepAndPublish();
                AssertActiveSword(FirstPersonHand.IdleClip);

                // 9. InBoxes toggle disables fp-view-68 arms and restores them cleanly
                scene.InBoxes = true;
                StepAndPublish();
                Assert.False(scene.FirstPersonHand.WasShown);
                Assert.Null(publishedArms);
                Assert.Null(publishedSword);
                scene.InBoxes = false;
                StepAndPublish();
                AssertActiveSword(FirstPersonHand.IdleClip);
            }
        });
    }

    [Fact]
    public void FightOutcomesAreIdenticalWithOrWithoutFirstPersonArms()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            using FirstPersonHand hand = new(engine, world);
            RingFight withFp = BeginFight();
            RingFight withoutFp = BeginFight();

            for (int step = 0; step < 60 * 15; step++)
            {
                double played = step / 60d;
                foreach (RingFight fight in (RingFight[])[withFp, withoutFp])
                {
                    Vector3 look = Vector3.Normalize((fight.Foes[0].Feet - fight.You) with { Y = 0 });
                    fight.Step(1f / 60f, default, Vector3.UnitY * 1.6f, look);
                    if (step % 70 == 15) fight.Strike(hard: step / 140 % 2 == 1);
                    if (step % 95 == 50) fight.Yours.Asks(true, 0.45f);
                }

                hand.Show(withFp.Yours, played);
                world.Publish();

                Assert.Equal(withoutFp.Everything, withFp.Everything);
            }

            Assert.True(withFp.YouStruck + withFp.Struck + withFp.Missed + withFp.Stopped > 0);
        });

        static RingFight BeginFight()
        {
            RingValues values = new();
            RingFight fight = new(values, null, dice: 42) { Rules = EmptyHands.Rules };
            fight.Begin(new(0, 0, -values.Foe.Threatens), default);
            return fight;
        }
    }

    [Fact]
    public void SteadyStateFirstPersonHandAllocatesZeroBytes()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            using FirstPersonHand hand = new(engine, world);
            RingValues values = new();
            RingFight fight = new(values, null, dice: 11) { Rules = EmptyHands.Rules };
            fight.Begin(new(0, 0, -values.Foe.Threatens), default);

            // Warm up all clip states so lazy resources, joint attachment, and twist pose are initialized.
            double played = 0;
            for (int i = 0; i < 120; i++)
            {
                played += 1d / 60d;
                if (i is 10 or 45 or 80) fight.Strike(hard: i == 80);
                if (i == 100) fight.Yours.Asks(true, 0.25f);
                if (i == 108) fight.Yours.SeemsCaught();
                Vector3 look = Vector3.Normalize((fight.Foes[0].Feet - fight.You) with { Y = 0 });
                fight.Step(1f / 60f, default, Vector3.UnitY * 1.6f, look);
                hand.Show(fight.Yours, played);
                world.Publish();
            }

            // Full steady-state Show + BoxWorld.Publish (SetLayers + joint-attached sword) must allocate strictly 0 bytes.
            Memory.None(() =>
            {
                long total = 0;
                for (int i = 0; i < 60; i++)
                {
                    played += 1d / 60d;
                    if (i == 5) fight.Strike(hard: false);
                    if (i == 35) fight.Yours.Asks(true, 0.2f);
                    if (i == 42) fight.Yours.SeemsCaught();
                    Vector3 look = Vector3.Normalize((fight.Foes[0].Feet - fight.You) with { Y = 0 });
                    fight.Step(1f / 60f, default, Vector3.UnitY * 1.6f, look);

                    long before = GC.GetAllocatedBytesForCurrentThread();
                    hand.Show(fight.Yours, played);
                    world.Publish();
                    total += GC.GetAllocatedBytesForCurrentThread() - before;
                }
                return total;
            });
        });
    }

    private static void AssertFinite(Vector3 v)
    {
        Assert.True(float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z), $"Non-finite vector: {v}");
    }

    private static void AssertUnitQuaternion(Quaternion q)
    {
        Assert.True(float.IsFinite(q.X) && float.IsFinite(q.Y) && float.IsFinite(q.Z) && float.IsFinite(q.W), $"Non-finite quaternion: {q}");
        Assert.InRange(q.Length(), 0.999f, 1.001f);
    }
}
