using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Ring;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Actors;
using Xunit;
using Xunit.Abstractions;

namespace Crossroads.Tests.Ring;

/// <summary>The enemy's body follows the fight: his hands are where it has them, and the fight never knows of his body.</summary>
public sealed class FightingBodyTests(ITestOutputHelper output)
{
    /// <summary>
    /// The weapon itself can meet you, so it is drawn just where the fight has it, and his fist has to be there too: within a centimetre, at every moment of a fight.
    /// Only a bare fist may fall short once the hit point is over, because nothing counts then and no weapon would be left in the air.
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
            using ContentReference model = engine.Content.OpenReference(new(table.Bodies[table.BodyOf($"enemy-{who}")!].Model));
            using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(model));
            AnimationJointInfo[] joints = engine.Animation.ReadJoints(mesh).ToArray();
            int right = Array.FindIndex(joints, joint => joint.Id == "hand_r"), left = Array.FindIndex(joints, joint => joint.Id == "hand_l");
            float large = he.Kind.Body.Height / 1.8f;
            float most = 0;
            string where = "";
            HashSet<DoingIs> seen = [];
            for (int step = 0; step < 60 * 45; step++)
            {
                fight.Step(1 / 60f, default, Vector3.UnitY * 1.6f, Vector3.Normalize(he.Feet with { Y = 0 }));
                // He is struck now and then, so that he flinches, staggers and falls as well.
                if (step > 900 && step % 45 == 0) fight.Strike(hard: step > 1800);
                (RingLook.Frame stands, RingLook.Holds holds) = FightingBody.Show(bodies, he, large, step / 60d)!.Value;
                world.Publish();
                JointPose[] pose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(100_000ul + (ulong)he.Number)!, bodies.PlaceOf(100_000ul + (ulong)he.Number), true)).ToArray();
                (Grip r, Grip l) = FightingBody.Grips(he, holds, he.Is is DoingIs.Down or DoingIs.Stagger ? 0 : 1);
                seen.Add(he.Is);
                Near(pose[right].World, true, r);
                Near(pose[left].World, false, l);

                void Near(Transform hand, bool ofRight, Grip grip)
                {
                    // While he falls or staggers it is the other way round: his weapon goes along with his arm.
                    if (grip.TooFar == TooFar.LetsGo || grip.Weight < 1 || grip.TooFar == TooFar.Stretches && he.Is == DoingIs.Recovery || Off(hand, ofRight, grip, stands) is not (float off and > .001f) || off <= most) return;
                    (most, where) = (off, $"{(ofRight ? "right" : "left")} hand, {he.Is} {(he.UnderWay ?? he.Last)?.Blow}, {he.State.Over:0.00} of it over");
                }
            }
            Assert.True(most < .01f, $"His {where}: {most * 100:0.0} cm from where the fight has it.");
            Assert.Superset(new HashSet<DoingIs> { DoingIs.Free, DoingIs.Warning, DoingIs.Strike, DoingIs.Recovery }, seen);
            output.WriteLine($"{who}: at most {most * 100:0.00} cm, {string.Join(", ", seen)}");

            float Off(Transform hand, bool ofRight, Grip grip, RingLook.Frame stands)
            {
                Vector3 fist = (Fist.Held(ofRight, Vector3.Zero, hand.Rotation).At * large) + hand.Translation, held = grip.At with { Z = -grip.At.Z };
                return Vector3.Distance(fist, stands.Feet + Vector3.Transform(Vector3.Transform(held, stands.Faces), stands.Lean));
            }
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
            RingValues values = new();
            RingFight fight = new(values, null, 7) { Rules = EmptyHands.Rules };
            fight.Begin(new(0, 0, -values.Foe.Threatens), default);
            Fighter he = fight.Foes[0];
            long left = 0;
            for (int step = 0; step < 60 * 40; step++)
            {
                fight.Step(1 / 60f, default, Vector3.UnitY * 1.6f, Vector3.Normalize(he.Feet with { Y = 0 }));
                if (step % 45 == 0) fight.Strike(hard: step / 600 % 2 == 1);
                long before = GC.GetAllocatedBytesForCurrentThread();
                FightingBody.Show(bodies, he, 1, step / 60d);
                // The first twenty seconds have all of it in them once.
                if (step >= 1200) left += GC.GetAllocatedBytesForCurrentThread() - before;
                world.Publish();
            }
            Assert.Equal(0, left);
        });
    }
}
