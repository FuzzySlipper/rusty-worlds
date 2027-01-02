using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Ring;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using RustyWorlds.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Crossroads.Tests.Ring;

/// <summary>The enemy's body follows the fight: his hands are where it has them, and the fight never knows of his body.</summary>
public sealed class FightingBodyTests(ITestOutputHelper output)
{
    /// <summary>
    /// The weapon itself can meet you, and a shot begins at his hand. So whichever hand the fight has him strike or shoot with is drawn there, within a centimetre.
    /// </summary>
    [Theory]
    [InlineData(RingValues.Sword), InlineData(RingValues.Axe), InlineData(RingValues.Fists), InlineData(RingValues.Giant), InlineData(RingValues.Archer), InlineData(RingValues.Gunner)]
    public void HisHandsAreWhereTheFightHasThem(string who)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            RingValues values = new();
            Assert.True(values.Choose(who));
            RingFight fight = new(values, null, 7) { Rules = EmptyHands.Rules };
            fight.Begin(new(0, 0, -values.Foe.Threatens), default);
            Fighter he = fight.Foes[0];
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            using ContentReference model = engine.Content.OpenReference(new(table.ModelOf(table.BodyOf($"enemy-{who}")!)));
            using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(model));
            AnimationJointInfo[] joints = engine.Animation.ReadJoints(mesh).ToArray();
            int right = Array.FindIndex(joints, joint => joint.Id == "hand_r"), left = Array.FindIndex(joints, joint => joint.Id == "hand_l");
            MotionBankHandFrame rightHand = bodies.HandFrameOf($"enemy-{who}", true), leftHand = bodies.HandFrameOf($"enemy-{who}", false);
            float large = he.Kind.Body.Height / 1.8f;
            float most = 0;
            string where = "";
            HashSet<DoingIs> seen = [];
            for (int step = 0; step < 60 * 45; step++)
            {
                fight.Step(1 / 60f, default, Vector3.UnitY * 1.6f, Vector3.Normalize(he.Feet with { Y = 0 }));
                // He is struck now and then, so that he flinches, staggers and falls as well.
                if (step > 900 && step % 45 == 0) fight.Strike(hard: step > 1800);
                Assert.NotNull(FightingBody.Show(bodies, he, large, step / 60d));
                world.Publish();
                JointPose[] pose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(100_000ul + (ulong)he.Number)!, bodies.PlaceOf(100_000ul + (ulong)he.Number), true)).ToArray();
                seen.Add(he.Is);
                // While he staggers or lies his weapon goes along with his arm. Nothing of a bare fist counts once the hit point is over, and no weapon would be left in the air.
                bool empty = he.Kind.Holds == Held.Nothing;
                if (he.Is is DoingIs.Stagger or DoingIs.Down || empty && he.Is == DoingIs.Recovery) continue;
                // A bow is in his left hand, and a bare-handed blow from the left is his left fist's as soon as his arm is back.
                bool fromLeft = empty && he.UnderWay is { Blow: Crossroads.Ring.Blow.FromLeft };
                if (fromLeft && !he.Holds && he.Is != DoingIs.Strike) continue;
                bool ofLeft = he.Kind.Holds == Held.Bow || fromLeft;
                Transform wrist = pose[ofLeft ? left : right].World;
                Vector3 fist = wrist.Translation + (Fist.Held(ofLeft ? leftHand : rightHand, Vector3.Zero, wrist.Rotation).At * large);
                // Asked of the fight itself, and not of what the body was told.
                Vector3 hand = he.ArmDrawn().Hand;
                float off = Vector3.Distance(fist, he.Feet + Vector3.Transform(hand with { Z = -hand.Z }, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -he.Yaw)));
                if (off > most) (most, where) = (off, $"{(ofLeft ? "left" : "right")} hand, {he.Is} {(he.UnderWay ?? he.Last)?.Blow}, {he.State.Over:0.00} of it over");
            }
            Assert.True(most < .01f, $"His {where}: {most * 100:0.0} cm from where the fight has it.");
            Assert.Superset(new HashSet<DoingIs> { DoingIs.Free, DoingIs.Warning, DoingIs.Strike, DoingIs.Recovery }, seen);
            output.WriteLine($"{who}: at most {most * 100:0.00} cm, {string.Join(", ", seen)}");
        });
    }

    /// <summary>The same fight twice, and only one of them is shown. Nothing about the shown one is a bit sooner, nearer or elsewhere.</summary>
    [Theory]
    [InlineData(RingValues.Sword), InlineData(RingValues.Axe), InlineData(RingValues.Fists), InlineData(RingValues.Giant), InlineData(RingValues.Archer), InlineData(RingValues.Gunner)]
    public void TheFightIsTheSameWithoutABody(string who)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            using Bodies bodies = new(engine, world, MoveTable.Read());
            (RingFight shown, RingFight alone) = (Begins(), Begins());
            for (int step = 0; step < 60 * 30; step++)
            {
                foreach (RingFight fight in (RingFight[])[shown, alone])
                {
                    fight.Step(1 / 60f, default, Vector3.UnitY * 1.6f, Vector3.Normalize(fight.Foes[0].Feet with { Y = 0 }));
                    if (step > 600 && step % 45 == 0) fight.Strike(hard: step > 1200);
                }
                FightingBody.Show(bodies, shown.Foes[0], shown.Foes[0].Kind.Body.Height / 1.8f, step / 60d);
                world.Publish();
                Assert.Equal(Says(alone), Says(shown));
            }

            RingFight Begins()
            {
                RingValues values = new();
                Assert.True(values.Choose(who));
                RingFight fight = new(values, null, 7) { Rules = EmptyHands.Rules };
                fight.Begin(new(0, 0, -values.Foe.Threatens), default);
                return fight;
            }

            static (DoingIs, float, Vector3, float, WeaponArm, int, int) Says(RingFight fight) =>
                (fight.Foes[0].Is, fight.Foes[0].Into, fight.Foes[0].Feet, fight.Foes[0].Yaw, fight.Foes[0].ArmDrawn(), fight.Struck, fight.Missed);
        });
    }

    /// <summary>The Engine has each model only once, for the scene that is left as well as for the one that comes.</summary>
    [Theory]
    [InlineData("village", "ring"), InlineData("ring", "parish")]
    public void TheRingOpensFromASceneWithTheSameBodies(string from, string into) => Loaded.InTheWindow(from, (product, window) =>
    {
        Assert.True(product.Console.Do($"start {into}").Done);
        for (int i = 0; i < 2000 && product.Stage.Loading!.IsOpen; i++) window.Update(1);
        Assert.True(product.Stage.Name == into, product.Stage.Refused?.Why);
    }, () => new(1, 1, 0, 0));

    /// <summary>Whatever he does, his body leaves nothing behind for the garbage collector.</summary>
    [Fact]
    public void ShowingAFighterMakesNoGarbage()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            using Bodies bodies = new(engine, world, MoveTable.Read());
            // The same fight three times, and of each step the least. .NET counts a thread's bytes by the block, and other tests share its collector, so one
            // time may show some that nobody used. What a step does use shows every time.
            const int steps = 60 * 40;
            long[] least = new long[steps];
            Array.Fill(least, long.MaxValue);
            for (int time = 0; time < 3; time++)
            {
                RingValues values = new();
                RingFight fight = new(values, null, 7) { Rules = EmptyHands.Rules };
                fight.Begin(new(0, 0, -values.Foe.Threatens), default);
                Fighter he = fight.Foes[0];
                for (int step = 0; step < steps; step++)
                {
                    fight.Step(1 / 60f, default, Vector3.UnitY * 1.6f, Vector3.Normalize(he.Feet with { Y = 0 }));
                    if (step % 45 == 0) fight.Strike(hard: step / 600 % 2 == 1);
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    FightingBody.Show(bodies, he, 1, (time * steps + step) / 60d);
                    least[step] = Math.Min(least[step], GC.GetAllocatedBytesForCurrentThread() - before);
                    world.Publish();
                }
            }
            Assert.All(least, bytes => Assert.Equal(0, bytes));
        });
    }

    /// <summary>
    /// All four Crossroads frames (tall-man, short-man, short-woman, tall-woman) ship the full third-person combat pack
    /// and place weapon hands within 1 cm of the fight's grip targets on canonical <c>ue5-core-82</c>.
    /// </summary>
    [Theory]
    [InlineData("Finn", "tall-man")]
    [InlineData("Bram", "short-man")]
    [InlineData("Cora", "short-woman")]
    [InlineData("Ada", "tall-woman")]
    public void EveryFrameFightsCleanlyThroughMotionBank(string castName, string expectedFrame)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            string? bodyId = table.BodyOf(castName);
            Assert.NotNull(bodyId);
            Assert.Equal(expectedFrame, table.Bank.Body(bodyId).Frame);

            using Bodies bodies = new(engine, world, table);
            Assert.Equal(16, bodies.TwistsOf(castName).Count);

            MotionBankHandFrame rightHand = bodies.HandFrameOf(castName, true);
            MotionBankHandFrame leftHand = bodies.HandFrameOf(castName, false);
            using ContentReference model = engine.Content.OpenReference(new(table.ModelOf(bodyId)));
            using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(model));
            AnimationJointInfo[] joints = engine.Animation.ReadJoints(mesh).ToArray();
            int rightIdx = Array.FindIndex(joints, j => j.Id == "hand_r");
            int leftIdx = Array.FindIndex(joints, j => j.Id == "hand_l");

            // Exercise combat clips (strikes, guards, spells, stagger, fall, kneel) and verify 1 cm right-hand grip accuracy.
            Move[] combatMoves = [Move.Ready, Move.Guards, Move.Above, Move.Slam, Move.FromRight, Move.Thrust, Move.Punch, Move.HookLeft, Move.Aim, Move.Bolt, Move.Fireball, Move.Flinch, Move.Stagger, Move.Fall, Move.Kneel];
            Vector3 targetRight = new(.28f, 1.15f, .42f);
            Vector3 targetAlong = Vector3.Normalize(new(.1f, .4f, .9f));
            double now = 0;
            float worstErr = 0;
            foreach (Move move in combatMoves)
            {
                bool driveGrip = move is not (Move.Fall or Move.Stagger or Move.Kneel or Move.Bolt or Move.Fireball);
                Fighting does = driveGrip
                    ? new(move, Fighting.Part(1, 0.5f)) { Right = new(targetRight, targetAlong) }
                    : new(move, Fighting.Part(1, 0.5f));
                for (int step = 0; step < 15; step++, now += 1 / 60d)
                {
                    Assert.True(bodies.Show(1, castName, does, default, 0, now));
                    world.Publish();
                }
                JointPose[] pose = engine.Animation.SampleJointPose(
                    AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(1)!, bodies.PlaceOf(1), true)).ToArray();
                Assert.True(float.IsFinite(pose[rightIdx].World.Translation.Y) && float.IsFinite(pose[leftIdx].World.Translation.Y));
                if (driveGrip)
                {
                    Transform wrist = pose[rightIdx].World;
                    Vector3 fist = wrist.Translation + Fist.Held(rightHand, Vector3.Zero, wrist.Rotation).At;
                    Vector3 expected = targetRight with { Z = -targetRight.Z };
                    worstErr = MathF.Max(worstErr, Vector3.Distance(fist, expected));
                }
            }
            output.WriteLine($"{castName} ({expectedFrame}): max combat right-hand grip error = {worstErr * 1000:0.0} mm");
            Assert.True(worstErr < .01f, $"{castName} ({expectedFrame}) combat hand off by {worstErr * 100:0.00} cm.");
        });
    }

    /// <summary>
    /// Third-person Ring swing targets scale with each loaded frame's arm reach (<c>tall-man</c> = 1.0 unchanged),
    /// keeping the drawn sword grip anchored squarely inside the solved <c>hand_r</c> fist across <see cref="Blow.Above"/>
    /// overhead apex, <see cref="Blow.FromRight"/>, <see cref="Blow.Thrust"/>, and <c>Guard</c> for every Crossroads frame.
    /// </summary>
    [Theory]
    [InlineData("Finn", "tall-man")]
    [InlineData("Bram", "short-man")]
    [InlineData("Cora", "short-woman")]
    [InlineData("Ada", "tall-woman")]
    public void RingSwingTargetsScaleByFrameReachWithoutFloatingHilt(string castName, string expectedFrame)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            string? bodyId = table.BodyOf(castName);
            Assert.NotNull(bodyId);
            Assert.Equal(expectedFrame, table.Bank.Body(bodyId).Frame);

            using Bodies bodies = new(engine, world, table);
            float? reach = bodies.ReachOf(castName);
            Assert.NotNull(reach);
            float scale = bodies.ReachScaleOf(castName);
            if (expectedFrame == "tall-man") Assert.Equal(1f, scale);
            else Assert.InRange(scale, 0.75f, 0.99f);

            MotionBankHandFrame rightHand = bodies.HandFrameOf(castName, true);
            using ContentReference model = engine.Content.OpenReference(new(table.ModelOf(bodyId)));
            using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(model));
            AnimationJointInfo[] joints = engine.Animation.ReadJoints(mesh).ToArray();
            int rightIdx = Array.FindIndex(joints, j => j.Id == "hand_r");

            double now = 0;
            float worstAboveApex = 0f, worstAboveFull = 0f, worstFromRight = 0f, worstThrust = 0f, worstGuard = 0f, worstReady = 0f;
            bool sawAboveApex = false, sawFromRight = false, sawThrust = false, sawGuard = false, sawReady = false;

            foreach (Crossroads.Ring.Blow targetBlow in (Crossroads.Ring.Blow[])[Crossroads.Ring.Blow.Above, Crossroads.Ring.Blow.FromRight, Crossroads.Ring.Blow.Thrust])
            {
                RingValues values = new();
                Assert.True(values.Choose(RingValues.Sword));
                RingFight fight = new(values, null, 7) { Rules = EmptyHands.Rules, Only = targetBlow };
                fight.Begin(new(0, 0, -values.Foe.Threatens), default);
                Fighter he = fight.Foes[0];
                float large = he.Kind.Body.Height / 1.8f;

                for (int step = 0; step < 60 * 10; step++, now += 1 / 60d)
                {
                    fight.Step(1 / 60f, default, Vector3.UnitY * 1.6f, Vector3.Normalize(he.Feet with { Y = 0 }));
                    var shown = FightingBody.Show(bodies, he, large, now, castName);
                    Assert.NotNull(shown);
                    world.Publish();

                    if (expectedFrame == "tall-man" && he.Is is not (DoingIs.Stagger or DoingIs.Down) && he.Bout == Bout.Fights)
                        Assert.Equal(he.ArmDrawn().Hand, shown.Value.Holds.Arm.Hand);

                    JointPose[] pose = engine.Animation.SampleJointPose(
                        AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(100_000ul + (ulong)he.Number)!, bodies.PlaceOf(100_000ul + (ulong)he.Number), true)).ToArray();
                    Transform wrist = pose[rightIdx].World;
                    Vector3 solvedFist = wrist.Translation + (Fist.Held(rightHand, Vector3.Zero, wrist.Rotation).At * large);
                    Vector3 drawnGrip = shown.Value.Stands.At(shown.Value.Holds.Arm.Hand);
                    float gap = Vector3.Distance(solvedFist, drawnGrip);

                    if (he.UnderWay is { Blow: Crossroads.Ring.Blow.Above })
                    {
                        worstAboveFull = MathF.Max(worstAboveFull, gap);
                        if (he.Holds)
                        {
                            sawAboveApex = true;
                            worstAboveApex = MathF.Max(worstAboveApex, gap);
                        }
                    }
                    else if (he.UnderWay is { Blow: Crossroads.Ring.Blow.FromRight })
                    {
                        sawFromRight = true;
                        worstFromRight = MathF.Max(worstFromRight, gap);
                    }
                    else if (he.UnderWay is { Blow: Crossroads.Ring.Blow.Thrust })
                    {
                        sawThrust = true;
                        worstThrust = MathF.Max(worstThrust, gap);
                    }
                    else if (he.Is == DoingIs.Free)
                    {
                        sawReady = true;
                        worstReady = MathF.Max(worstReady, gap);
                    }
                    if (he.Is == DoingIs.Guard && he.GuardUp > 0.9f)
                    {
                        sawGuard = true;
                        worstGuard = MathF.Max(worstGuard, gap);
                    }
                }
            }

            // Also guarantee Guard is exercised deterministically even if random waits didn't trigger it.
            if (!sawGuard)
            {
                RingValues values = new();
                Assert.True(values.Choose(RingValues.Sword));
                Dial? guardOften = RingValues.All.FirstOrDefault(d => d.Id == $"{RingValues.Sword}.guard.often");
                Assert.NotNull(guardOften);
                values.Set(guardOften, 1f);
                RingFight fight = new(values, null, 7) { Rules = EmptyHands.Rules };
                fight.Begin(new(0, 0, -values.Foe.Threatens), default);
                Fighter he = fight.Foes[0];
                float large = he.Kind.Body.Height / 1.8f;
                for (int step = 0; step < 60 * 12; step++, now += 1 / 60d)
                {
                    fight.Step(1 / 60f, default, Vector3.UnitY * 1.6f, Vector3.Normalize(he.Feet with { Y = 0 }));
                    var shown = FightingBody.Show(bodies, he, large, now, castName);
                    Assert.NotNull(shown);
                    world.Publish();
                    if (he.Is == DoingIs.Guard && he.GuardUp > 0.9f)
                    {
                        sawGuard = true;
                        JointPose[] pose = engine.Animation.SampleJointPose(
                            AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(100_000ul + (ulong)he.Number)!, bodies.PlaceOf(100_000ul + (ulong)he.Number), true)).ToArray();
                        Transform wrist = pose[rightIdx].World;
                        Vector3 solvedFist = wrist.Translation + (Fist.Held(rightHand, Vector3.Zero, wrist.Rotation).At * large);
                        Vector3 drawnGrip = shown.Value.Stands.At(shown.Value.Holds.Arm.Hand);
                        worstGuard = MathF.Max(worstGuard, Vector3.Distance(solvedFist, drawnGrip));
                    }
                }
            }

            output.WriteLine($"{castName} ({expectedFrame}, reach={reach.Value:0.000} m, scale={scale:0.000}): AboveApex={worstAboveApex * 1000:0.00} mm, AboveFull={worstAboveFull * 1000:0.00} mm, FromRight={worstFromRight * 1000:0.00} mm, Thrust={worstThrust * 1000:0.00} mm, Guard={worstGuard * 1000:0.00} mm, Ready={worstReady * 1000:0.00} mm");
            Assert.True(sawAboveApex, $"Never observed Blow.Above apex for {castName}.");
            Assert.True(sawFromRight, $"Never observed Blow.FromRight for {castName}.");
            Assert.True(sawThrust, $"Never observed Blow.Thrust for {castName}.");
            Assert.True(sawGuard, $"Never observed Guard for {castName}.");
            Assert.True(sawReady, $"Never observed Ready for {castName}.");
            Assert.True(worstAboveApex <= 0.03f, $"{castName} ({expectedFrame}) Blow.Above apex grip gap {worstAboveApex * 100:0.00} cm > 3 cm.");
            Assert.True(worstAboveFull <= 0.03f, $"{castName} ({expectedFrame}) Blow.Above full grip gap {worstAboveFull * 100:0.00} cm > 3 cm.");
            Assert.True(worstFromRight <= 0.03f, $"{castName} ({expectedFrame}) Blow.FromRight grip gap {worstFromRight * 100:0.00} cm > 3 cm.");
            Assert.True(worstThrust <= 0.03f, $"{castName} ({expectedFrame}) Blow.Thrust grip gap {worstThrust * 100:0.00} cm > 3 cm.");
            Assert.True(worstGuard <= 0.03f, $"{castName} ({expectedFrame}) Guard grip gap {worstGuard * 100:0.00} cm > 3 cm.");
            Assert.True(worstReady <= 0.03f, $"{castName} ({expectedFrame}) Ready grip gap {worstReady * 100:0.00} cm > 3 cm.");
        });
    }

    /// <summary>Showing a shorter-frame fighter in the Ring still allocates zero bytes per step on the hot path.</summary>
    [Fact]
    public void ShowingAShorterFrameFighterMakesNoGarbage()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            using Bodies bodies = new(engine, world, MoveTable.Read());
            const int steps = 60 * 15;
            long[] least = new long[steps];
            Array.Fill(least, long.MaxValue);
            for (int time = 0; time < 3; time++)
            {
                RingValues values = new();
                RingFight fight = new(values, null, 7) { Rules = EmptyHands.Rules };
                fight.Begin(new(0, 0, -values.Foe.Threatens), default);
                Fighter he = fight.Foes[0];
                for (int step = 0; step < steps; step++)
                {
                    fight.Step(1 / 60f, default, Vector3.UnitY * 1.6f, Vector3.Normalize(he.Feet with { Y = 0 }));
                    if (step % 45 == 0) fight.Strike(hard: step / 300 % 2 == 1);
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    FightingBody.Show(bodies, he, 1, (time * steps + step) / 60d, "Cora");
                    least[step] = Math.Min(least[step], GC.GetAllocatedBytesForCurrentThread() - before);
                    world.Publish();
                }
            }
            Assert.All(least, bytes => Assert.Equal(0, bytes));
        });
    }
}
