using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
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
            using Bodies bodies = new(engine, world, MoveTable.Read());
            Assert.Equal(["man", "woman"], bodies.Names.Order());
            double now = 0;
            foreach (Move move in Enum.GetValues<Move>())
                for (int step = 0; step < 30; step++, now += 1 / 60d)
                {
                    ulong id = 0;
                    foreach (string body in bodies.Names) bodies.Show(id++, body, move, new Vector3(id, 0, move == Move.Walk ? step / 45f : 0), 0, now);
                    world.Publish();
                }
        });
    }

    /// <summary>A body whose motions were made for other bones sinks into the ground or floats, by its ankles.</summary>
    [Theory]
    [InlineData("stand"), InlineData("walk"), InlineData("sit")]
    public void TheFeetOfEveryBodyAreOnTheGround(string move)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            MoveTable table = MoveTable.Read();
            foreach ((string name, BodyFiles files) in table.Bodies)
            {
                using ContentReference model = engine.Content.OpenReference(new(files.Model)), clips = engine.Content.OpenReference(new(files.Motions));
                using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(model)), pack = engine.Animation.OpenAnimationClipPackFromContent(new(clips));
                engine.Animation.AssociateAnimationClipPack(new(mesh, pack, "test", "MIT"));
                AnimationJointInfo[] joints = engine.Animation.ReadJoints(mesh).ToArray();
                int left = Array.FindIndex(joints, joint => joint.Id == "foot_l"), right = Array.FindIndex(joints, joint => joint.Id == "foot_r");
                float Lower(string clip, float at)
                {
                    ReadOnlySpan<JointPose> pose = engine.Animation.SampleModelJointPose(AnimationModelPoseSampleRequest.OfClip(mesh, clip, at, new(default, Quaternion.Identity, Vector3.One))).Span;
                    return MathF.Min(pose[left].Model.Translation.Y, pose[right].Model.Translation.Y);
                }
                float ankles = Lower("", 0), lowest = Enumerable.Range(0, 32).Min(i => Lower(table.Moves[move].Clip, i / 32f));
                Assert.True(MathF.Abs(lowest - ankles) < .015f, $"The {name}'s lower ankle comes down to {lowest:0.000} m, and belongs at {ankles:0.000} m.");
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
            using ContentReference model = engine.Content.OpenReference(new(table.Bodies["man"].Model));
            using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(model));
            AnimationJointInfo[] joints = engine.Animation.ReadJoints(mesh).ToArray();
            int hand = Array.FindIndex(joints, joint => joint.Id == "hand_l"), hips = Array.FindIndex(joints, joint => joint.Id == "pelvis");
            (float Hand, float Hips) After(Move move, double from)
            {
                for (int step = 0; step < 60; step++)
                {
                    bodies.Show(1, "man", move, default, 0, from + step / 60d);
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

    [Fact]
    public void ShowingThemMakesNoGarbage()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            using Bodies bodies = new(engine, world, MoveTable.Read());
            long before = 0;
            for (int step = 0; step < 60; step++)
            {
                if (step == 30) before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 12; i++) bodies.Show((ulong)i, i % 2 == 0 ? "man" : "woman", Move.Stand, new(i, 0, step / 45f), 0, step / 60d);
                world.Publish();
            }
            Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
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
                if (step % 3 != 1) bodies.Show(1, "man", Move.Stand, default, 0, step);
                else world.Draw(1, new Box(default, Vector3.One, new(1, 1, 1, 1)), 0);
                world.Publish();
            }
        });
    }
}
