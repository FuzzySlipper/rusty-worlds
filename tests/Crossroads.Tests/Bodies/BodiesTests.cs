using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Causeway;
using Crossroads.Houses;
using Crossroads.Letter;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Crossroads.Towns;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Motion;
using RustyWorlds.Presentation;
using RustyWorlds.Settling;
using Xunit;

namespace Crossroads.Tests.Bodily;

/// <summary>People with a real body, over the real Engine and with the files that are shipped.</summary>
public sealed class BodiesTests
{
    [Fact]
    public void EveryBodyPlaysEveryMoveOnItsOwnBones()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            // One of each body near by, and one far away.
            string[] people = [.. table.People.GroupBy(one => one.Value, one => one.Key).Select(those => those.First())];
            Assert.Equal(table.Bodies.Count, people.Length);
            double now = 0;
            foreach (Move move in Enum.GetValues<Move>())
                for (int step = 0; step < 30; step++, now += 1 / 60d)
                {
                    ulong id = 0;
                    foreach (string who in people)
                        foreach (float off in (float[])[0, 100])
                            Assert.True(bodies.Show(id++, who, move, new Vector3(off, 0, move == Move.Walk ? step / 45f : 0), 0, now));
                    world.Publish();
                }
        });
    }

    /// <summary>A body whose motions were made for other bones sinks into the ground or floats, by its ankles. Of listening and nodding only the head is ever shown.</summary>
    [Theory]
    [InlineData("stand"), InlineData("walk"), InlineData("sit"), InlineData("idle"), InlineData("talk"), InlineData("wave"), InlineData("stroll")]
    public void TheFeetOfEveryBodyAreOnTheGround(string move)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            MoveTable table = MoveTable.Read();
            using MotionBank bank = new(engine, table.Bank, MoveTable.ContentPrefix);
            string clip = table.Moves[move].Clip;
            foreach (string name in table.Bodies.Keys)
            {
                MotionBankLoadedBody body = bank.OpenBody(name, loadFar: false);
                RenderResource mesh = body.Near.Mesh;
                AnimationJointInfo[] joints = body.Near.Joints.ToArray();
                int left = Array.FindIndex(joints, joint => joint.Id == "foot_l"), right = Array.FindIndex(joints, joint => joint.Id == "foot_r");
                float Lower(string clipName, float at)
                {
                    ReadOnlySpan<JointPose> pose = engine.Animation.SampleModelJointPose(AnimationModelPoseSampleRequest.OfClip(mesh, clipName, at, new(default, Quaternion.Identity, Vector3.One))).Span;
                    return MathF.Min(pose[left].Model.Translation.Y, pose[right].Model.Translation.Y);
                }
                float ankles = Lower("", 0), lowest = Enumerable.Range(0, 32).Min(i => Lower(clip, i / 32f));
                Assert.True(MathF.Abs(lowest - ankles) < .015f, $"The {name}'s lower ankle comes down to {lowest:0.000} m, and belongs at {ankles:0.000} m.");
            }
        });
    }

    /// <summary>A person who waits stands on nearly straight legs, with the hips over the feet. The first motions of the villages had everybody on bent knees, leaning back.</summary>
    [Fact]
    public void WhoeverWaitsOrListensStandsUpright()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            MoveTable table = MoveTable.Read();
            using MotionBank bank = new(engine, table.Bank, MoveTable.ContentPrefix);
            foreach (string name in table.Bodies.Keys)
            {
                MotionBankLoadedBody body = bank.OpenBody(name, loadFar: false);
                RenderResource mesh = body.Near.Mesh;
                AnimationJointInfo[] joints = body.Near.Joints.ToArray();
                foreach (Move move in (Move[])[Move.Idle, Move.Listen, Move.Nod, Move.Talk])
                {
                    JointPose[] pose = engine.Animation.SampleModelJointPose(AnimationModelPoseSampleRequest.OfClip(mesh, table[move].Clip, .3f, new(default, Quaternion.Identity, Vector3.One))).ToArray();
                    foreach (string side in (string[])["_l", "_r"])
                    {
                        (Vector3 hip, Vector3 knee, Vector3 ankle) = (At("thigh" + side), At("calf" + side), At("foot" + side));
                        float bent = 180 - MathF.Acos(Vector3.Dot(Vector3.Normalize(hip - knee), Vector3.Normalize(ankle - knee))) * 180 / MathF.PI;
                        Assert.True(bent < 15, $"The {name} stands on a knee bent by {bent:0} degrees ({move}).");
                    }
                    float off = (At("thigh_l").Z + At("thigh_r").Z - At("foot_l").Z - At("foot_r").Z) / 2;
                    Assert.True(MathF.Abs(off) < (move == Move.Talk ? .12f : .05f), $"The {name}'s hips are {off:0.00} m from over the ankles ({move}).");
                    Vector3 At(string joint) => pose[Array.FindIndex(joints, one => one.Id == joint)].Model.Translation;
                }
            }
        });
    }

    /// <summary>The rammer is drawn by itself, so whoever holds it up has to reach it.</summary>
    [Fact]
    public void TheGunnerHoldsHisRammerInHisFists()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            MoveTable table = MoveTable.Read();
            using MotionBank bank = new(engine, table.Bank, MoveTable.ContentPrefix);
            MotionBankLoadedBody body = bank.OpenBody(table.BodyOf(SmallFight.Gunner.Name)!, loadFar: false);
            RenderResource mesh = body.Near.Mesh;
            AnimationJointInfo[] joints = body.Near.Joints.ToArray();
            JointPose[] pose = engine.Animation.SampleModelJointPose(AnimationModelPoseSampleRequest.OfClip(mesh, table[Move.Raise].Clip, 0, new(default, Quaternion.Identity, Vector3.One))).ToArray();
            foreach (string knuckle in (string[])["middle_01_l", "middle_01_r"])
            {
                Vector3 at = pose[Array.FindIndex(joints, joint => joint.Id == knuckle)].Model.Translation;
                Assert.Equal(CausewayLook.RammerHigh, at.Y, .08f);
                Assert.Equal(0, at.Z, .08f);
            }
        });
    }

    [Fact]
    public void WhatIsShownIsTheMoveAndNotTheBonesAtRest()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            using ContentReference model = engine.Content.OpenReference(new(table.ModelOf("man")));
            using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(model));
            AnimationJointInfo[] joints = engine.Animation.ReadJoints(mesh).ToArray();
            int hand = Array.FindIndex(joints, joint => joint.Id == "hand_l"), hips = Array.FindIndex(joints, joint => joint.Id == "pelvis");
            (float Hand, float Hips) After(Move move, double from)
            {
                for (int step = 0; step < 60; step++)
                {
                    bodies.Show(1, "Finn", move, default, 0, from + step / 60d);
                    world.Publish();
                }
                ReadOnlySpan<JointPose> pose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(1)!, new(default, Quaternion.Identity, Vector3.One), true)).Span;
                return (pose[hand].Model.Translation.Y, pose[hips].Model.Translation.Y);
            }
            // At rest the arms are spread, with the hands at 1.16 m.
            Assert.InRange(After(Move.Stand, 0).Hand, .8f, 1);
            Assert.InRange(After(Move.Sit, 1).Hips, .5f, .65f);
            Assert.InRange(After(Move.Stand, 2).Hips, .95f, 1.05f);
        });
    }

    /// <summary>Somebody may be hit while the world is held. Then the model is laid down at once, and the pose has to go with it.</summary>
    [Fact]
    public void WhoeverChangesWhatTheyDoWhileTheWorldStandsStillIsShownDoingIt()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            using ContentReference model = engine.Content.OpenReference(new(table.ModelOf(table.BodyOf("Finn")!)));
            using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(model));
            int hips = Array.FindIndex(engine.Animation.ReadJoints(mesh).ToArray(), joint => joint.Id == "pelvis");
            // How high the hips are over the feet in what is shown, before the model itself is laid down.
            float Hips(Move move)
            {
                bodies.Show(1, "Finn", move, default, 0, 5);
                world.Publish();
                return engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(1)!, new(default, Quaternion.Identity, Vector3.One), true)).Span[hips].Model.Translation.Y;
            }
            float sits = Hips(Move.Sit), lies = Hips(Move.Lie), stands = Hips(Move.Stand);
            Assert.InRange(sits, .5f, .65f);
            Assert.True(lies > .9f, $"The hips are at {lies:0.00} m, as if somebody lay down in a chair.");
            Assert.InRange(stands, .95f, 1.05f);
            Assert.Equal(sits, Hips(Move.Sit), .001f);
        });
    }

    [Fact]
    public void TheHeadTurnsToWhateverTheyLookAtAsFarAsANeckGoes()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            using ContentReference model = engine.Content.OpenReference(new(table.ModelOf(table.BodyOf("watchman")!)));
            using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(model));
            int head = Array.FindIndex(engine.Animation.ReadJoints(mesh).ToArray(), joint => joint.Id == "head");
            Quaternion Looking(float? way)
            {
                // The world stands still, so nothing but the look can turn it.
                bodies.Show(1, "watchman", Move.Stand, default, 0, 0, way);
                world.Publish();
                return engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(1)!, new(default, Quaternion.Identity, Vector3.One), true)).Span[head].Model.Rotation;
            }
            Quaternion ahead = Looking(null);
            float Far(float? way)
            {
                Vector3 now = Vector3.Transform(Vector3.UnitZ, Looking(way) * Quaternion.Inverse(ahead));
                // A model looks to +Z, where its right is at -X.
                return MathF.Atan2(-now.X, now.Z);
            }
            Assert.Equal(.5f, Far(.5f), .01f);
            Assert.Equal(-.5f, Far(-.5f), .01f);
            Assert.Equal(1.2f, Far(2.5f), .01f);
            Assert.Equal(0, Far(null), .01f);
        });
    }

    /// <summary>A town hands on what somebody does at a table too, and listening is done with the head alone.</summary>
    [Fact]
    public void WhoeverListensOnAChairMovesTheirHeadAndStaysOnIt()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using ContentReference model = engine.Content.OpenReference(new(table.ModelOf(table.BodyOf("Cora")!)));
            using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(model));
            AnimationJointInfo[] joints = engine.Animation.ReadJoints(mesh).ToArray();
            int head = Array.FindIndex(joints, joint => joint.Id == "head"), hips = Array.FindIndex(joints, joint => joint.Id == "pelvis"), hand = Array.FindIndex(joints, joint => joint.Id == "hand_r");
            Settled sits = new();
            sits.Put(Settles.In);
            (Quaternion Head, Vector3 Hips, Vector3 Hand)[] After(Move does)
            {
                // The same person each time, for no two breathe together.
                using Bodies bodies = new(engine, world, table);
                List<(Quaternion, Vector3, Vector3)> seen = [];
                for (int step = 0; step < 180; step++)
                {
                    bodies.Show(1, "Cora", new Seated(new(0, .48f, 0), 0, sits), new(0, 0, -.72f), step / 60d, null, does);
                    world.Publish();
                    ReadOnlySpan<JointPose> pose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(1)!, bodies.PlaceOf(1), true)).Span;
                    if (step > 60) seen.Add((pose[head].World.Rotation, pose[hips].World.Translation, pose[hand].World.Translation));
                }
                return [.. seen];
            }
            (Quaternion Head, Vector3 Hips, Vector3 Hand)[] sitting = After(Move.Sit), listening = After(Move.Listen);
            Assert.True(sitting.Zip(listening, (one, other) => 1 - MathF.Abs(Quaternion.Dot(one.Head, other.Head))).Max() > 1e-5f, "Nobody sees that she listens.");
            Assert.All(sitting.Zip(listening), pair => Assert.True(Vector3.Distance(pair.First.Hips, pair.Second.Hips) < .001f && Vector3.Distance(pair.First.Hand, pair.Second.Hand) < .001f));
        });
    }

    [Fact]
    public void WhoeverIsFarAwayHasThePlainerBodyUntilTheyAreClearlyNearer()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            using Bodies bodies = new(engine, world, MoveTable.Read());
            AnimationInstance At(float off)
            {
                bodies.Show(1, "Ada", Move.Stand, new(off, 0, 0), 0, off);
                world.Publish();
                return bodies.MoverOf(1)!;
            }
            AnimationInstance near = At(17), far = At(19);
            Assert.NotSame(near, far);
            Assert.Same(far, At(17));
            Assert.NotSame(far, At(15));
        });
    }

    /// <summary>A scene lets go of its world when it is left. If it had to think of its people as well, the Engine would keep them wherever that was forgotten.</summary>
    [Fact]
    public void WhoeverIsDrawnInAWorldIsLetGoWithIt()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            BoxWorld world = new(engine, []);
            Bodies bodies = new(engine, world, MoveTable.Read());
            bodies.Show(1, "Ada", Move.Stand, default, 0, 0);
            world.Publish();
            Assert.NotNull(bodies.MoverOf(1));
            world.Dispose();
            Assert.Null(bodies.MoverOf(1));
            // Whoever lets go of them once more does no harm.
            bodies.Dispose();
        });
    }

    [Fact]
    public void EverybodyWithANameHasABodyAndABeastHasNone()
    {
        MoveTable table = MoveTable.Read();
        Assert.All(TownLife.Names, name => Assert.NotNull(table.BodyOf(name)));
        Assert.All(Enumerable.Range(0, TownFolk.Many), number => Assert.NotNull(table.BodyOf(TownFolk.NameOf(number))));
        Assert.All((string[])["guard", "watchman", "keeper", "neighbour", "cousin", "traveller", "folk-1", "folk-4", "raider-12",
            "driver", "guard-2", "gunner", "clerk", "storekeeper", "factor", "baker", "mason", "scout", "cook", "porter", "robber-1", "outlaw-2", "trader-1"], name => Assert.NotNull(table.BodyOf(name)));
        Assert.All([.. HousesScene.LooksLike.Values, .. HousesScene.Pumpers], name => Assert.NotNull(table.BodyOf(name)));
        Assert.All([.. LetterMap.Coats.Keys, .. LetterMap.Neighbours.Concat(Helper.Two).Where(static one => one.People == 1).Select(static one => one.Name)], name => Assert.Contains(name, HousesScene.LooksLike.Keys));
        // One sees which of them the guard pays for.
        Assert.NotEqual(table.BodyOf("robber-1"), table.BodyOf("outlaw-1"));
        Assert.All((string[])["wolf-2", "deer-1", "fox", "dog"], name => Assert.Null(table.BodyOf(name)));
    }

    [Fact]
    public void ShowingThemMakesNoGarbage()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            using Bodies bodies = new(engine, world, MoveTable.Read());
            Manners manners = new();
            Settled sits = new();
            sits.Put(Settles.In);
            // They do the same every step, so what a step uses, every step shows. A single one may show some that nobody used, from other tests in the same collector.
            long least = long.MaxValue;
            for (int step = 0; step < 60; step++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                double now = step / 60d;
                for (int i = 0; i < 12; i++) bodies.Show((ulong)i, i % 2 == 0 ? "Finn" : "Cora", Move.Stand, new(i, 0, step / 45f), 0, now);
                // Two pairs who stand and talk, and one who does so on a seat.
                manners.Begin();
                for (int i = 0; i < 4; i++) manners.Sees((ulong)i, new(i, 0, -5), i % 2 == 0 ? -MathF.PI / 2 : MathF.PI / 2, "here", now);
                for (int i = 0; i < 4; i++)
                {
                    (Move does, float? looks) = manners.Of((ulong)i, WithPlayer.Nothing, now);
                    bodies.Show(20 + (ulong)i, "Finn", does, new(i, 0, -5), i % 2 == 0 ? -MathF.PI / 2 : MathF.PI / 2, now, looks);
                }
                bodies.Show(30, "Cora", new Seated(new(0, .48f, -8), 0, sits), new(0, 0, -8.72f), now, null, Move.Talk);
                world.Publish();
                if (step >= 30) least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            Assert.Equal(0, least);
        });
    }

    [Fact]
    public void WhoeverIsNoLongerShownIsLetGoAndMayComeAgain()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            using Bodies bodies = new(engine, world, MoveTable.Read());
            for (int step = 0; step < 9; step++)
            {
                if (step % 3 != 1) bodies.Show(1, "Finn", Move.Stand, default, 0, step);
                else world.Draw(1, new Box(default, Vector3.One, new(1, 1, 1, 1)), 0);
                world.Publish();
            }
        });
    }

    /// <summary>
    /// Verifies Crossroads' shipped <c>bank.runtime.json</c> opens cleanly through <see cref="MotionBank.Open"/>
    /// on canonical <c>ue5-core-82</c>, resolves all 16 <see cref="Ue5HumanoidRig"/> Follow+Counter twists and
    /// rig-derived <see cref="MotionBankHandFrame"/> axes, and ships all four frames with combat clips.
    /// </summary>
    [Fact]
    public void ShippedMotionBankLoadsUe5Core82WithAllSixteenTwistsAcrossAllFourFrames()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using MotionBank bank = MotionBank.Open(engine, "people/bank.runtime.json");
            Assert.Equal("ue5-core-82", bank.Manifest.Rig);
            Assert.Equal(4, bank.Manifest.Frames.Count);
            Assert.Equal(10, bank.Manifest.Bodies.Count);

            foreach (MotionBankFrame frame in bank.Manifest.Frames.Values)
            {
                Assert.False(string.IsNullOrWhiteSpace(frame.RigSignature));
                Assert.Contains(frame.ClipPacks, p => p.PackId == "base");
                Assert.Contains(frame.ClipPacks, p => p.PackId == "village");
                Assert.Contains(frame.ClipPacks, p => p.PackId == "fights");
            }

            foreach (string bodyId in bank.Manifest.Bodies.Keys)
            {
                MotionBankLoadedBody loaded = bank.OpenBody(bodyId, loadFar: true);
                Assert.Equal(82, loaded.Near.Joints.Length);
                Assert.NotNull(loaded.Far);
                Assert.Equal(82, loaded.Far!.Joints.Length);
                Assert.True(loaded.Near.Rig.Face.HasBlinkAndSpeech);
                Assert.False(loaded.Far.Rig.Face.HasBlinkAndSpeech);

                // All 16 canonical Ue5HumanoidRig twists: 8 Follow (forearms + calves) and 8 Counter (upperarms + thighs).
                Assert.Equal(16, loaded.Near.Rig.Twists.Count);
                Assert.Equal(8, loaded.Near.Rig.Twists.Count(t => t.Kind == JointTwistKind.Follow));
                Assert.Equal(8, loaded.Near.Rig.Twists.Count(t => t.Kind == JointTwistKind.Counter));

                // Rig-agnostic anatomical hand frames resolve on both arms.
                Assert.NotNull(loaded.Near.Rig.RightArm?.HandFrame);
                Assert.NotNull(loaded.Near.Rig.LeftArm?.HandFrame);
            }
        });
    }

    /// <summary>
    /// Regression for #13426: verifies the shipped <c>bank.runtime.json</c> built directly by Asset Studio
    /// natively preserves foot-contact <c>maxSlideMmPerSec</c>, non-null <c>interruptWindows[].policy</c>,
    /// and zero unscaled <c>strideM</c> on <c>in_place</c> locomotion loops across every frame.
    /// </summary>
    [Fact]
    public void ShippedRuntimeManifestPreservesFootSlideInterruptPoliciesAndInPlaceStrides()
    {
        MotionBankManifest bank = MoveTable.Read().Bank;
        Assert.Equal(4, bank.Frames.Count);

        string[] inPlaceLoops = ["Walk", "Village-Walk", "Village-Run"];
        int totalFootSpans = 0, nonZeroSlideSpans = 0, totalInterruptWindows = 0;
        HashSet<string> seenPolicies = new(StringComparer.Ordinal);

        foreach ((string frameId, MotionBankFrame frame) in bank.Frames)
        {
            foreach (string clipName in inPlaceLoops)
            {
                Assert.True(frame.TryGetClip(clipName, out MotionBankClip? clip), $"Frame '{frameId}' is missing clip '{clipName}'.");
                Assert.Equal(0f, clip!.StrideM);
            }

            foreach (MotionBankClip clip in frame.Clips.Values)
            {
                if (clip.FootContacts is { } contacts)
                {
                    foreach (MotionBankFootContactSpan span in contacts.Left.Concat(contacts.Right))
                    {
                        totalFootSpans++;
                        if (span.MaxSlideMmPerSec > 0f) nonZeroSlideSpans++;
                    }
                }

                foreach (MotionBankInterruptWindow window in clip.InterruptWindows)
                {
                    totalInterruptWindows++;
                    Assert.False(string.IsNullOrWhiteSpace(window.Policy), $"Frame '{frameId}' clip '{clip.Name}' phase '{window.Phase}' is missing interruptWindow.policy.");
                    seenPolicies.Add(window.Policy!);
                }
            }
        }

        Assert.True(totalFootSpans > 0, "Expected foot contact spans in bank.runtime.json.");
        Assert.True(nonZeroSlideSpans > 0, "Expected non-zero maxSlideMmPerSec on shipped foot contact spans.");
        Assert.True(totalInterruptWindows > 0, "Expected interrupt windows in bank.runtime.json.");
        Assert.Contains("abort", seenPolicies);
        Assert.Contains("commit_then_ack", seenPolicies);
        Assert.Contains("immediate_exit", seenPolicies);
    }

    /// <summary>
    /// Regression for R13413-1: a direct <see cref="Move.Lie"/> (such as Street's sleep path) with zero look offset
    /// must submit the 16 <see cref="Ue5HumanoidRig"/> Follow+Counter twists on first publish and after every near/far
    /// LOD replacement, while keeping fighting <c>Hold</c> poses intact and remaining zero-allocation in steady state.
    /// </summary>
    [Fact]
    public void SleepingBodyAppliesFollowAndCounterTwistsAtFirstPublishAndAcrossLodSwitch()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            List<(AnimationInstance Instance, int IkCount, JointTwist[] Twists)> poses = [];
            IEngineContext spying = PoseSpy.Wrap(engine, poses);

            using (BoxWorld world = new(spying, []))
            using (Bodies bodies = new(spying, world, MoveTable.Read()))
            {
                // First publish: direct Move.Lie with looks: null (Turned == 0).
                bodies.Show(1, "Ada", Move.Lie, new(0, 0, 0), 0, 0);
                world.Publish();
                AnimationInstance near1 = bodies.MoverOf(1)!;
                Assert.Single(poses);
                Assert.Same(near1, poses[0].Instance);
                Assert.Equal(16, poses[0].Twists.Length);
                Assert.Equal(8, poses[0].Twists.Count(t => t.Kind == JointTwistKind.Follow));
                Assert.Equal(8, poses[0].Twists.Count(t => t.Kind == JointTwistKind.Counter));

                // Second publish at same LOD and zero look offset reuses cached head pose (no redundant SetPose).
                poses.Clear();
                bodies.Show(1, "Ada", Move.Lie, new(0, 0, 0), 0, 1 / 60d);
                world.Publish();
                Assert.Empty(poses);

                // Near -> far LOD switch while still asleep with zero look offset submits all 16 twists on the new far instance.
                bodies.Show(1, "Ada", Move.Lie, new(20, 0, 0), 0, 1);
                world.Publish();
                AnimationInstance far = bodies.MoverOf(1)!;
                Assert.NotSame(near1, far);
                Assert.Single(poses);
                Assert.Same(far, poses[0].Instance);
                Assert.Equal(16, poses[0].Twists.Length);
                Assert.Equal(8, poses[0].Twists.Count(t => t.Kind == JointTwistKind.Follow));
                Assert.Equal(8, poses[0].Twists.Count(t => t.Kind == JointTwistKind.Counter));

                // Far -> near LOD switch while still asleep with zero look offset submits all 16 twists on the new near instance.
                poses.Clear();
                bodies.Show(1, "Ada", Move.Lie, new(14, 0, 0), 0, 2);
                world.Publish();
                AnimationInstance near2 = bodies.MoverOf(1)!;
                Assert.NotSame(far, near2);
                Assert.Single(poses);
                Assert.Same(near2, poses[0].Instance);
                Assert.Equal(16, poses[0].Twists.Length);
                Assert.Equal(8, poses[0].Twists.Count(t => t.Kind == JointTwistKind.Follow));
                Assert.Equal(8, poses[0].Twists.Count(t => t.Kind == JointTwistKind.Counter));

                // Fighting first publish keeps Hold()'s arm IK pose intact and does not overwrite it with an empty-IK head pose.
                poses.Clear();
                Grip grip = new(new(.25f, 1.15f, .45f), Vector3.UnitZ);
                bodies.Show(2, "Finn", new Fighting(Move.Ready) { Right = grip }, default, 0, 0);
                world.Publish();
                AnimationInstance fighter = bodies.MoverOf(2)!;
                Assert.Single(poses);
                Assert.Same(fighter, poses[0].Instance);
                Assert.Equal(1, poses[0].IkCount);
                Assert.Equal(16, poses[0].Twists.Length);
            }

            // Steady-state sleeping with zero look offset stays zero-allocation against the real Engine.
            using BoxWorld plainWorld = new(engine, []);
            using Bodies plainBodies = new(engine, plainWorld, MoveTable.Read());
            long least = long.MaxValue;
            for (int step = 0; step < 60; step++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                plainBodies.Show(1, "Ada", Move.Lie, new(14, 0, 0), 0, step / 60d);
                plainWorld.Publish();
                if (step >= 30) least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            Assert.Equal(0, least);
        });
    }

    private class PoseSpy : System.Reflection.DispatchProxy
    {
        private object target = null!;
        private IAnimationService? animationOverride;
        private List<(AnimationInstance Instance, int IkCount, JointTwist[] Twists)>? poses;

        internal static IEngineContext Wrap(IEngineContext inner, List<(AnimationInstance Instance, int IkCount, JointTwist[] Twists)> poses)
        {
            IAnimationService animProxy = Create<IAnimationService, PoseSpy>();
            PoseSpy animSpy = (PoseSpy)(object)animProxy;
            animSpy.target = inner.Animation;
            animSpy.poses = poses;

            IEngineContext ctxProxy = Create<IEngineContext, PoseSpy>();
            PoseSpy ctxSpy = (PoseSpy)(object)ctxProxy;
            ctxSpy.target = inner;
            ctxSpy.animationOverride = animProxy;
            return ctxProxy;
        }

        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args)
        {
            if (animationOverride is not null && targetMethod?.Name == "get_" + nameof(IEngineContext.Animation))
                return animationOverride;
            if (poses is not null && targetMethod?.Name == nameof(IAnimationService.SetPose) && args is [AnimationPoseRequest req])
                poses.Add((req.Instance, req.TwoBoneIk.Length, req.Twists.ToArray()));
            return targetMethod!.Invoke(target, args);
        }
    }
}
