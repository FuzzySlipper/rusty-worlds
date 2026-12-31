using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Walking;
using Xunit;
using Xunit.Abstractions;

namespace Crossroads.Tests.Bodily;

/// <summary>How people pump and throw water, over the real Engine and with the files that are shipped.</summary>
public sealed class WaterTests(ITestOutputHelper says)
{
    private const float Second = 1 / 60f;
    private static readonly string[] names = ["pelvis", "head", "ball_l", "ball_r", "hand_l", "hand_r", "lowerarm_l", "lowerarm_r"], middle = ["middle_01_r", "middle_02_r", "middle_03_r"];
    internal const int LeftBall = 2, RightBall = 3, LeftHand = 4, RightHand = 5;

    /// <summary>The wrist of each hand stays as far from the bar as a fist is long, from when they have it until they let go.</summary>
    [Fact]
    public void WhoeverPumpsHasBothHandsOnTheBarAllTheTime() => Each((bodies, world, who, id, where, _) =>
    {
        (float far, float near, float low, float high, float most, float slides) = (0, 9, 9, 0, 0, 0);
        Vector3[]? before = null;
        for (int step = 0; step < 60 * 6; step++)
        {
            float now = step * Second, much = Math.Clamp((now - 1) * 2, 0, 1), into = Pumping.Into(now, false);
            bool runs = now is > 1 and < 5;
            bodies.Show(id, who, runs ? Move.Pumps : Move.Stand, default, 0, now, null, 0, runs ? into : null);
            bodies.Pumps(id, Pumping.High(into, much), 0);
            world.Publish();
            Vector3[] all = where();
            if (now is > 2 and < 5)
            {
                Vector3 bar = Facing.Forward(0) * Pumping.Ahead + Vector3.UnitY * Pumping.High(into, much);
                foreach (int hand in (int[])[LeftHand, RightHand])
                {
                    float off = Vector3.Distance(all[hand] with { X = 0 }, bar);
                    (far, near) = (MathF.Max(far, off), MathF.Min(near, off));
                }
                (low, high) = (MathF.Min(low, all[1].Y), MathF.Max(high, all[1].Y));
            }
            Moved(all, before, ref most, ref slides);
            before = all;
        }
        says.WriteLine($"cost {who,-8} pumps: wrists {near * 100:0.0} to {far * 100:0.0} cm from the bar, head goes {(high - low) * 100:0} cm, jumps {most * 1000:0} mm, feet slide {slides * 1000:0.0} mm");
        return far < .1f && high - low > .08f && most < .08f && slides < .012f;
    });

    /// <summary>The bucket is behind them before the water flies and before them when it does, and nobody lets go of it.</summary>
    [Fact]
    public void WhoeverThrowsWaterSwingsTheBucketBackAndThenAhead() => Each((bodies, world, who, id, where, fist) =>
    {
        (float most, float slides, float back, float ahead, float apart, float off) = (0, 0, 9, 0, 0, 0);
        Vector3[]? before = null;
        for (int step = 0; step < 60 * 4; step++)
        {
            float now = step * Second, since = now - 1;
            float? throws = since is >= 0 and < Pail.Swings + Pail.Follows ? since : null;
            bodies.Show(id, who, throws is null ? Move.Stand : Move.ThrowsWater, default, 0, now, null, 0, throws is float s ? Pail.Into(s) : null);
            bodies.Carries(100, id, throws, since < Pail.Swings);
            world.Publish();
            // Some piece of it goes through the fist, and that is its bail.
            float nearest = 9;
            for (int i = 0; i < Pail.Empty.Length; i++)
            {
                Transform part = OnRightHand(world, id, 100 + (ulong)i);
                Vector3 beside = Vector3.Abs(Vector3.Transform(fist() - part.Translation, Quaternion.Inverse(part.Rotation))) - part.Scale / 2;
                nearest = MathF.Min(nearest, Vector3.Max(beside, default).Length());
            }
            off = MathF.Max(off, nearest);
            Vector3[] all = where();
            float reaches = Vector3.Dot(all[RightHand], Facing.Forward(0));
            if (since is > 0 and < Pail.Swings) back = MathF.Min(back, reaches);
            if (MathF.Abs(since - Pail.Swings) < Second) (ahead, apart) = (reaches, Vector3.Distance(all[LeftHand], all[RightHand]));
            Moved(all, before, ref most, ref slides);
            before = all;
        }
        says.WriteLine($"cost {who,-8} throws: right wrist from {back * 100:0} to {ahead * 100:0} cm ahead, both {apart * 100:0} cm apart then, the bail {off * 1000:0} mm from the fist, jumps {most * 1000:0} mm, feet slide {slides * 1000:0.0} mm");
        return back < .05f && ahead > .35f && apart < .3f && off < .03f && most < .1f && slides < .012f;
    });

    internal static void Moved(Vector3[] all, Vector3[]? before, ref float most, ref float slides)
    {
        if (before is null) return;
        for (int i = 0; i < all.Length; i++) most = MathF.Max(most, Vector3.Distance(all[i], before[i]));
        foreach (int ball in (int[])[LeftBall, RightBall]) slides = MathF.Max(slides, Vector3.Distance(all[ball] with { Y = 0 }, before[ball] with { Y = 0 }));
    }

    /// <summary>Where a piece is as the right hand of somebody has it. It has to hang on this one's, and on no other joint.</summary>
    internal static Transform OnRightHand(BoxWorld world, ulong id, ulong piece)
    {
        (ulong by, string joint, Transform at) = Assert.NotNull(world.HangsOn(piece));
        Assert.Equal((id, "hand_r"), (by, joint));
        return at;
    }

    /// <summary>Has every kind of body do it, and says at the end whether one of them didn't pass. It gets where the joints are, and where the middle of the right fist is as the hand has it: amid the joints of the middle finger, however they are bent on this picture.</summary>
    internal static void Each(Func<Bodies, BoxWorld, string, ulong, Func<Vector3[]>, Func<Vector3>, bool> check)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            ulong id = 0;
            List<string> failed = [];
            foreach (string who in table.People.GroupBy(one => one.Value, one => one.Key).Select(those => those.First()))
            {
                using ContentReference file = engine.Content.OpenReference(new(table.Bodies[table.BodyOf(who)!].Model));
                using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file));
                AnimationJointInfo[] all = engine.Animation.ReadJoints(mesh).ToArray();
                int[] joints = [.. names.Select(name => (int)AnimationJoints.IndexOf(all, name))], fingers = [.. middle.Select(name => (int)AnimationJoints.IndexOf(all, name))];
                ulong one = ++id;
                if (!check(bodies, world, who, one, Where, Fist)) failed.Add(who);

                ReadOnlySpan<JointPose> Pose() => engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(one)!, bodies.PlaceOf(one), true)).Span;

                Vector3 Fist()
                {
                    ReadOnlySpan<JointPose> pose = Pose();
                    Vector3 sum = default;
                    foreach (int finger in fingers) sum += pose[finger].World.Translation;
                    Transform hand = pose[joints[RightHand]].World;
                    return Vector3.Transform(sum / fingers.Length - hand.Translation, Quaternion.Inverse(hand.Rotation));
                }

                Vector3[] Where()
                {
                    ReadOnlySpan<JointPose> pose = Pose();
                    Vector3[] at = new Vector3[joints.Length];
                    for (int i = 0; i < at.Length; i++) at[i] = pose[joints[i]].World.Translation;
                    return at;
                }
            }
            Assert.Empty(failed);
        });
    }
}
