using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Settling;
using Xunit;
using Xunit.Abstractions;

namespace Crossroads.Tests.Bodily;

/// <summary>How everybody gets into bed and out of it again, on either side, over the real Engine.</summary>
public sealed class BedsTests(ITestOutputHelper says)
{
    private const float Second = 1 / 60f, Top = .47f;
    private static readonly Passage passage = new(4, 3.9f, .3f);

    /// <summary>Where the joints of somebody are who is shown.</summary>
    private sealed class Joints
    {
        private readonly IEngineContext engine;
        private readonly Bodies bodies;
        private readonly int[] which;
        internal string[] Names { get; } = ["pelvis", "head", "ball_l", "ball_r", "foot_l", "foot_r", "calf_l", "calf_r", "thigh_l", "thigh_r", "neck_01", "lowerarm_l", "lowerarm_r", "hand_l", "hand_r"];
        internal int Pelvis => 0;
        internal int Head => 1;
        internal int[] Feet { get; } = [2, 3];

        internal Joints(IEngineContext engine, Bodies bodies, MoveTable table, string who)
        {
            (this.engine, this.bodies) = (engine, bodies);
            using ContentReference file = engine.Content.OpenReference(new(table.Bodies[table.BodyOf(who)!].Model));
            using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file));
            AnimationJointInfo[] all = engine.Animation.ReadJoints(mesh).ToArray();
            which = [.. Names.Select(name => (int)AnimationJoints.IndexOf(all, name))];
        }

        internal Vector3[] At(ulong id)
        {
            ReadOnlySpan<JointPose> pose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(id)!, bodies.PlaceOf(id), true)).Span;
            Vector3[] at = new Vector3[which.Length];
            for (int i = 0; i < at.Length; i++) at[i] = pose[which[i]].World.Translation;
            return at;
        }
    }

    /// <summary>From standing beside it to sleeping in it and back, with nothing that jumps, sinks or slides on the way.</summary>
    [Theory, InlineData(1), InlineData(-1)]
    public void EverybodyGetsIntoBedAndOutOfItWithoutAJump(int side)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            foreach (string who in table.People.GroupBy(one => one.Value, one => one.Key).Select(those => those.First()))
            {
                Joints look = new(engine, bodies, table, who);
                // The feet point to -Z, and so whoever lies there has their left at -X.
                Vector3 bed = new(0, Top, 0), feet = new(side * .95f, 0, -.3f);
                Settled sleeps = default;
                Vector3[]? before = null;
                (float most, string at, string where) = (0, "", "");
                (float sunk, string deepest) = (-1, "");
                (float lowest, float slides, float hips, float middle, float flat) = (9, 0, 0, 0, 0);
                for (int step = 0; step < 60 * 14; step++)
                {
                    float now = step * Second;
                    // They come there by walking, and sit down as soon as they are where one does.
                    Vector3 comes = feet + Vector3.UnitZ * -1.35f * MathF.Max(0, 1 - now);
                    sleeps.Step(now is > 1 and < 7, now > 1 + Bodies.StandsByTheBed, passage, Second);
                    if (now <= 1) bodies.Show(1, who, Move.Stand, comes, MathF.PI, now, toGo: Vector3.Distance(comes, feet));
                    else if (sleeps.IsAt || now < 6) bodies.Show(1, who, new Bedded(bed, 0, sleeps), feet, now);
                    else bodies.Show(1, who, Move.Stand, feet, MathF.PI, now);
                    world.Publish();
                    Vector3[] joints = look.At(1);
                    string when = $"{sleeps.Stage} {sleeps.Into:0.00} at {now:0.00} s";
                    for (int i = 0; before is not null && now > 1.8f && i < joints.Length; i++)
                        if (Vector3.Distance(joints[i], before[i]) is float far && far > most) (most, at) = (far, $"{look.Names[i]} {when}");
                    // Whatever is over the bed is on it and not in it, from the first step to the last. Beside it the feet are on the floor.
                    for (int i = 0; sleeps.IsAt && i < joints.Length; i++)
                        if (MathF.Abs(joints[i].X) < .5f && MathF.Abs(joints[i].Z) < 1 && Top - joints[i].Y is float deep && deep > sunk) (sunk, deepest) = (deep, $"{look.Names[i]} {when}");
                    lowest = MathF.Min(lowest, joints.Min(one => one.Y));
                    // A foot that is flat on the floor stays where it is.
                    if (step == 0) flat = look.Feet.Max(foot => joints[foot].Y) + .008f;
                    if (before is not null && sleeps.IsAt)
                        foreach (int foot in look.Feet)
                            if (joints[foot].Y < flat && before[foot].Y < flat && Vector3.Distance(joints[foot] with { Y = 0 }, before[foot] with { Y = 0 }) is float slid && slid > slides) (slides, where) = (slid, $"{look.Names[foot]} {joints[foot].Y:0.000} high, {when}");
                    if (sleeps.Stage == Settles.In)
                    {
                        (hips, middle) = (joints[look.Pelvis].Y - Top, new Vector2(joints[look.Pelvis].X, joints[look.Pelvis].Z).Length());
                        Assert.True(joints[look.Head].Z > .3f && joints[look.Feet[0]].Z < -.5f, $"{who} lies the wrong way round: {joints[look.Head]} {joints[look.Feet[0]]}");
                        Assert.All(joints, one => Assert.InRange(one.Y, Top - .04f, Top + .3f));
                        Assert.All(joints, one => Assert.InRange(one.X, -.5f, .5f));
                    }
                    before = joints;
                }
                says.WriteLine($"cost {who}: jumps {most * 1000:0} mm in a picture ({at}), lowest {lowest * 1000:0} mm, a foot slides {slides * 1000:0} mm ({where}), hips {hips:0.00} over the bed and {middle:0.00} from its middle");
                says.WriteLine($"cost {who}: nearest to the bed or deepest in it {-sunk * 1000:0} mm over it ({deepest})");
                Assert.InRange(sunk, -1, .015f);
                Assert.InRange(most, 0, .07f);
                Assert.InRange(lowest, -.01f, .1f);
                Assert.InRange(slides, 0, .015f);
                Assert.InRange(middle, 0, .1f);
            }
        });
    }
}
