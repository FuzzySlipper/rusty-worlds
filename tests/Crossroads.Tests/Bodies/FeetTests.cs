using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Bodily;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;
using RustyWorlds.Footwork;
using RustyWorlds.Motion;
using RustyWorlds.Presentation;
using RustyWorlds.Settling;
using RustyWorlds.Walking;
using Xunit;
using Xunit.Abstractions;

namespace Crossroads.Tests.Bodily;

/// <summary>Where the feet of people really are once everything is applied, over the real Engine and with the files that are shipped.</summary>
public sealed class FeetTests(ITestOutputHelper says)
{
    private const double Second = 1 / 60d;
    private static readonly Transform Origin = new(default, Quaternion.Identity, Vector3.One);

    /// <summary>One of each body.</summary>
    private static string[] OneOfEach(MoveTable table) => [.. table.People.GroupBy(one => one.Value, one => one.Key).Select(those => those.First())];

    /// <summary>The ankles and balls as they are drawn, and how high the lower one of the ankles is when both stand.</summary>
    private sealed class Look(IEngineContext engine, Bodies bodies, MoveTable table, string who)
    {
        private readonly uint[] joints = Joints(engine, table.ModelOf(table.BodyOf(who)!));

        private static uint[] Joints(IEngineContext engine, string model)
        {
            using ContentReference file = engine.Content.OpenReference(new(model));
            using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file));
            AnimationJointInfo[] all = engine.Animation.ReadJoints(mesh).ToArray();
            return [.. ((string[])["ball_l", "ball_r", "foot_l", "foot_r", "pelvis", "calf_l", "calf_r", "thigh_l", "thigh_r", "neck_01"]).Select(name => AnimationJoints.IndexOf(all, name))];
        }

        private readonly Vector3[] heels = new Vector3[2];

        /// <summary>How high the ball of a flat foot is, in metres.</summary>
        internal float Balls { get; private set; }

        /// <summary>Takes the points of both heels from somebody who stands with their feet flat.</summary>
        internal void Heels(ulong id)
        {
            ReadOnlySpan<JointPose> pose = Pose(id);
            Balls = (pose[(int)joints[0]].World.Translation.Y + pose[(int)joints[1]].World.Translation.Y) / 2;
            for (int side = 0; side < 2; side++)
            {
                (Transform ankle, Vector3 ball) = (pose[(int)joints[side + 2]].World, pose[(int)joints[side]].World.Translation);
                Vector3 heel = (ankle.Translation - (ball - ankle.Translation) * .35f) with { Y = 0 };
                heels[side] = Vector3.Transform(heel - ankle.Translation, Quaternion.Inverse(ankle.Rotation));
            }
        }

        /// <summary>Where a heel is now.</summary>
        internal Vector3 Heel(ulong id, int side)
        {
            Transform ankle = Pose(id)[(int)joints[side + 2]].World;
            return ankle.Translation + Vector3.Transform(heels[side], ankle.Rotation);
        }

        private ReadOnlySpan<JointPose> Pose(ulong id) => engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(bodies.MoverOf(id)!, bodies.PlaceOf(id), true)).Span;

        internal Vector3[] At(ulong id)
        {
            ReadOnlySpan<JointPose> pose = Pose(id);
            Vector3[] at = new Vector3[joints.Length];
            for (int i = 0; i < at.Length; i++) at[i] = pose[(int)joints[i]].World.Translation;
            return at;
        }
    }

    /// <summary>They set off at once, walk, go round a bend, stop at once and turn round, as people in a town do.</summary>
    private static (Vector3 At, float Yaw, float ToGo) OnTheirWay(double now)
    {
        const float Fast = 1.4f, Round = 1.5f;
        float far = Math.Clamp((float)now - .5f, 0, 6) * Fast, bend = Math.Clamp((far - 3) / Round, 0, MathF.PI / 2), after = MathF.Max(0, far - 3 - Round * MathF.PI / 2);
        Vector3 at = new(Round * (1 - MathF.Cos(bend)) + after, 0, -MathF.Min(far, 3) - Round * MathF.Sin(bend));
        return (at, now > 7.5 ? -MathF.PI / 2 : bend, 6 * Fast - far);
    }

    [Fact]
    public void AFootOnTheGroundStaysThereOnEveryBody()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            bool failed = false;
            foreach (string who in OneOfEach(table))
            {
                Look look = new(engine, bodies, table, who);
                Vector3[]? before = null;
                bool[] onBall = [false, false], onHeel = [false, false];
                Vector3[] heels = new Vector3[2];
                List<string> worst = [];
                (float slides, float sinks, float floats, double went, int many, float low, float high) = (0, 0, 0, 0, 0, 9, 0);
                for (int step = 0; step < 60 * 10; step++)
                {
                    (Vector3 at, float yaw, float toGo) = OnTheirWay(step * Second);
                    bodies.SeenFrom = at;
                    bodies.Show(1, who, Move.Stand, at, yaw, step * Second, toGo: toGo);
                    world.Publish();
                    Vector3[] now = look.At(1);
                    if (step == 0) look.Heels(1);
                    (low, high) = (MathF.Min(low, now[4].Y), MathF.Max(high, now[4].Y));
                    for (int side = 0; side < 2; side++)
                    {
                        // A foot comes down on its heel and leaves on its ball, and between the two it is flat.
                        RustyWorlds.Footwork.Foot foot = bodies.StepsOf(1)!.Of(side);
                        (bool ball, bool heel, Vector3 behind) = (foot.Down && foot.Roll <= 0, foot.Down && foot.Roll >= 0, look.Heel(1, side));
                        float? slid = before is null ? null : ball && onBall[side] ? Vector3.Distance(now[side], before[side]) : heel && onHeel[side] ? Vector3.Distance(behind, heels[side]) : null;
                        if (slid is float far)
                        {
                            if (far > .004f) worst.Add($"{step}:{side} {far * 1000:0} mm roll {foot.Roll:0.00} walks {bodies.StepsOf(1)!.Walks:0.00}");
                            (slides, went, many) = (MathF.Max(slides, far), went + far, many + 1);
                        }
                        if (ball) (sinks, floats) = (MathF.Min(sinks, now[side].Y), MathF.Max(floats, now[side].Y));
                        (onBall[side], onHeel[side], heels[side]) = (ball, heel, behind);
                    }
                    before = now;
                }
                says.WriteLine($"{table.BodyOf(who),-12} slides {slides * 1000:0.0} mm at the most in a picture and {went / many * 60 * 1000:0.0} mm/s on the average, balls {sinks:0.000} to {floats:0.000} m, hips {low:0.00} to {high:0.00} m");
                says.WriteLine(string.Join("; slide ", worst.Take(12)));
                failed |= slides >= .004f || sinks < -.002f;
                Assert.True(high - low < .12f, $"The hips of the {table.BodyOf(who)} go down by {(high - low) * 100:0} cm in the walk.");
            }
            Assert.False(failed, "A foot that is on the ground slides or sinks in.");
        });
    }

    /// <summary>Somebody who just walks along has the leg nearly straight that carries them, and doesn't bob up and down more than people do.</summary>
    [Theory, InlineData(1f), InlineData(1.35f), InlineData(1.6f)]
    public void WhoeverWalksHasAStraightLegUnderThem(float fast)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            bool failed = false;
            foreach (string who in OneOfEach(table))
            {
                Look look = new(engine, bodies, table, who);
                List<float> hips = [];
                List<double> knees = [];
                float nearest = .1f;
                double bent = 0;
                for (int step = 0; step < 60 * 7; step++)
                {
                    Vector3 at = Facing.Forward(0) * fast * (float)(step * Second);
                    bodies.SeenFrom = at;
                    bodies.Show(1, who, Move.Stand, at, 0, step * Second);
                    world.Publish();
                    if (step < 120) continue;
                    Vector3[] joints = look.At(1);
                    hips.Add(joints[4].Y);
                    // The leg that carries them is the one whose ankle is down, and they are over it when it is under their hips.
                    int side = joints[2].Y < joints[3].Y ? 0 : 1;
                    float off = MathF.Abs(joints[2 + side].Z - joints[7 + side].Z);
                    if (off < nearest) (nearest, bent) = (off, Bent(joints[7 + side], joints[5 + side], joints[2 + side]));
                    if (off < .1f || nearest >= .1f) continue;
                    knees.Add(bent);
                    nearest = .1f;
                }
                float bobs = hips.Max() - hips.Min(), jerks = Enumerable.Range(1, hips.Count - 2).Max(i => MathF.Abs(hips[i + 1] - 2 * hips[i] + hips[i - 1]));
                says.WriteLine($"cost {table.BodyOf(who),-12} walks at {fast} m/s: hips {hips.Min():0.000} to {hips.Max():0.000} m, {bobs * 100:0.0} cm, knee under them {knees.Average():0} degrees, {knees.Max():0} at the most, and from one picture to the next they change their way by {jerks * 1000:0.0} mm at the most");
                failed |= bobs > .05f || knees.Average() > 22 || jerks > .01f;
            }
            Assert.False(failed, "Somebody walks with bent knees, or bobs up and down or by jerks.");
        });

        static double Bent(Vector3 hip, Vector3 knee, Vector3 ankle) => double.RadiansToDegrees(Math.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(knee - hip), Vector3.Normalize(ankle - knee)), -1, 1)));
    }

    /// <summary>When a foot is on its way stands in the marks beside the motions, so other marks there make other steps.</summary>
    [Fact]
    public void AFootIsOnItsWayWhenTheMarksOfTheWalkSaySo()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            foreach (string who in OneOfEach(table)) says.WriteLine($"{table.BodyOf(who),-12} lands and lifts at {Seen(table, who)}");
            string frameId = table.Bank.Body(table.BodyOf("Holm")!).Frame;
            string rawBankJson;
            using (Stream s = typeof(MoveTable).Assembly.GetManifestResourceStream("bank.runtime.json")!)
            using (StreamReader reader = new(s))
                rawBankJson = reader.ReadToEnd();
            (float lands, float lifts) = Seen(Marked(new MotionBankFootContactSpan(0, 0, .3f, .7f), new MotionBankFootContactSpan(0, 0, .75f, .85f)), "Holm");
            Assert.Equal(.3f, lands, .025f);
            Assert.Equal(.85f, lifts, .025f);
            (lands, lifts) = Seen(Marked(new MotionBankFootContactSpan(0, 0, .2f, .95f)), "Holm");
            Assert.Equal(.2f, lands, .025f);
            Assert.Equal(.95f, lifts, .025f);
            // The flat foot alone says when it lands, and one that slides says nothing.
            (float landsAnyway, float liftsAnyway) = Seen(Marked(), "Holm");
            (lands, lifts) = Seen(Marked(new MotionBankFootContactSpan(0, 0, .3f, .6f)), "Holm");
            Assert.Equal(.3f, lands, .025f);
            Assert.Equal(liftsAnyway, lifts, .025f);
            (lands, lifts) = Seen(Marked(new MotionBankFootContactSpan(0, 0, .1f, .7f, null, 400)), "Holm");
            Assert.Equal((landsAnyway, liftsAnyway), (lands, lifts));

            MoveTable Marked(params MotionBankFootContactSpan[] left)
            {
                JsonObject root = JsonNode.Parse(rawBankJson)!.AsObject();
                JsonObject clipNode = root["frames"]![frameId]!["clips"]![table[Move.Stroll].Clip]!.AsObject();
                if (left.Length == 0)
                {
                    clipNode.Remove("footContacts");
                }
                else
                {
                    JsonArray leftArr = [], rightArr = [];
                    foreach (MotionBankFootContactSpan span in left)
                    {
                        leftArr.Add(new JsonObject { ["startSec"] = 0f, ["endSec"] = 0f, ["startNorm"] = span.StartNorm, ["endNorm"] = span.EndNorm, ["maxSlideMmPerSec"] = span.MaxSlideMmPerSec });
                        rightArr.Add(new JsonObject { ["startSec"] = 0f, ["endSec"] = 0f, ["startNorm"] = span.StartNorm + .5f, ["endNorm"] = span.EndNorm + .5f, ["maxSlideMmPerSec"] = span.MaxSlideMmPerSec });
                    }
                    clipNode["footContacts"] = new JsonObject { ["left"] = leftArr, ["right"] = rightArr };
                }
                return table.WithBank(MotionBankManifest.Parse(root.ToJsonString()));
            }

            (float Lands, float Lifts) Seen(MoveTable marked, string who)
            {
                using Bodies bodies = new(engine, world, marked);
                (float lands, float lifts, bool was) = (0, 0, true);
                for (int step = 0; step < 60 * 6; step++)
                {
                    bodies.SeenFrom = Facing.Forward(0) * 1.3f * (float)(step * Second);
                    bodies.Show(1, who, Move.Stand, bodies.SeenFrom, 0, step * Second);
                    world.Publish();
                    RustyWorlds.Footwork.Steps steps = bodies.StepsOf(1)!;
                    bool down = steps.Of(0).Down;
                    if (step > 180 && down != was) (lands, lifts) = down ? (steps.Phase, lifts) : (lands, steps.Phase);
                    was = down;
                }
                return (lands, lifts);
            }
        });
    }

    /// <summary>People who hurry to help in a fight set off at once, turn sharply, stop dead and are off again, and nobody tells how far they still go.</summary>
    [Theory, InlineData(2), InlineData(3), InlineData(4)]
    public void WhoeverHurriesDoesntSinkToTheirKnees(float fast)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            bool failed = false;
            foreach (string who in OneOfEach(table))
            {
                Look look = new(engine, bodies, table, who);
                Vector3 at = default;
                float yaw = 0;
                List<float> hips = [];
                (int flies, int longest) = (0, 0);
                float apart = 0;
                for (int step = 0; step < 60 * 6; step++)
                {
                    double now = step * Second;
                    (yaw, bool goes) = now switch { < .5 => (0, false), < 1.5 => (-1.8f, true), < 2.5 => (-.2f, true), < 3.5 => (-.2f, false), < 4.5 => (2.6f, true), _ => (2.6f, false) };
                    if (goes) at += Facing.Forward(yaw) * fast * (float)Second;
                    bodies.SeenFrom = at;
                    bodies.Show(1, who, Move.Stand, at, yaw, now);
                    world.Publish();
                    Vector3[] joints = look.At(1);
                    hips.Add(joints[4].Y);
                    // Whoever stands again after a moment doesn't stand there with one leg stretched out.
                    if (now is > 2.95 and < 3.5 or > 4.95) for (int side = 0; side < 2; side++) apart = MathF.Max(apart, Vector2.Distance(new(joints[2 + side].X, joints[2 + side].Z), new(joints[4].X, joints[4].Z)));
                    // Whoever runs has both feet off the ground for a moment, and no longer.
                    flies = MathF.Min(joints[0].Y, joints[1].Y) > .06f ? flies + 1 : 0;
                    longest = Math.Max(longest, flies);
                }
                float low = hips.Min(), high = hips[0];
                says.WriteLine($"cost {table.BodyOf(who),-12} at {fast} m/s: hips {low:0.00} of {high:0.00} m, lowest at {hips.IndexOf(low) * Second:0.00} s, {hips.Count(its => its < high * .85f) * Second:0.00} s below 85 %, {longest * Second:0.00} s in the air, feet {apart:0.00} m off when they stand again");
                failed |= low < high * .8f || longest * Second > .2 || apart > .35f;
            }
            Assert.False(failed, "Somebody goes on bent knees or hangs in the air.");
        });
    }

    /// <summary>A game may draw one model smaller for one and larger for another. Crossroads doesn't, so this asks the public parts themselves.</summary>
    [Theory, InlineData(.88f), InlineData(1.12f)]
    public void ABodyDrawnSmallerOrLargerWalksWithItsFeetOnTheGroundToo(float large)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            using ContentReference file = engine.Content.OpenReference(new("people/man.glb")), clips = engine.Content.OpenReference(new("people/motions/tall-man-village.glb"));
            using RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file)), pack = engine.Animation.OpenAnimationClipPackFromContent(new(clips));
            engine.Animation.AssociateAnimationClipPack(new(mesh, pack, "test", "test"));
            PlantedLegs legs = PlantedLegs.Of(engine.Animation, mesh, new("thigh_l", "calf_l", "foot_l", "ball_l"), new("thigh_r", "calf_r", "foot_r", "ball_r"), "Village-Idle", "Village-Walk");
            HipsInClip stands = legs.HipsIn(engine.Animation, mesh, "Village-Idle"), walks = legs.HipsIn(engine.Animation, mesh, "Village-Walk");
            AnimationClipInfo[] all = engine.Animation.ReadClips(mesh).ToArray();
            AnimationJointInfo[] joints = engine.Animation.ReadJoints(mesh).ToArray();
            int[] balls = [(int)AnimationJoints.IndexOf(joints, "ball_l"), (int)AnimationJoints.IndexOf(joints, "ball_r")];
            using Appearance look = engine.Animation.CreateAnimatedMeshAppearance(new(mesh));
            Steps steps = new(legs.Stride.Scaled(large), new());
            AnimationInstance? body = null;
            AnimationClipLayer[] layers = new AnimationClipLayer[2];
            TwoBoneIk[] chains = new TwoBoneIk[PlantedLegs.Chains];
            JointOverride[] turns = new JointOverride[PlantedLegs.Turns];
            Vector3[] before = new Vector3[2];
            bool[] was = [false, false];
            (float flat, float slides, float off, float went) = (0, 0, 0, 0);
            for (int step = 0; step < 60 * 5; step++)
            {
                Vector3 at = -Vector3.UnitZ * 1.35f * MathF.Max(0, step - 30) * (float)Second;
                if (step == 0) steps.Appear(at, 0);
                else steps.Step(at, 0, (float)Second);
                Transform placed = new(steps.Feet, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI - steps.Yaw), new(large));
                OfFeet<Vector3> hips = HipsInClip.Mix(stands.At(0), walks.At(steps.Phase), steps.Walks);
                placed = placed with { Translation = placed.Translation - Vector3.UnitY * legs.Lower(steps, placed, hips) };
                world.Draw(1, look, placed);
                world.Publish();
                body ??= engine.Animation.CreateInstance(new(look, world.IdOf(1)));
                layers[0] = new(AnimationClips.IndexOf(all, "Village-Idle"), 0, true, 1, false, 0, 0, 0);
                layers[1] = new(AnimationClips.IndexOf(all, "Village-Walk"), steps.Phase, true, steps.Walks, false, 0, 0, 0);
                engine.Animation.SetLayers(new(body, layers, default));
                legs.Pose(steps, placed, hips, 1, chains, turns);
                engine.Animation.SetPose(new(body, chains, turns, ReadOnlyMemory<JointTwist>.Empty));
                ReadOnlySpan<JointPose> pose = engine.Animation.SampleJointPose(AnimationPoseSampleRequest.OfCurrentPlayback(body, placed, true)).Span;
                for (int side = 0; side < 2; side++)
                {
                    Vector3 ball = pose[balls[side]].World.Translation;
                    if (step == 0) flat = ball.Y;
                    bool stays = steps.Of(side) is { Down: true, Roll: <= 0 };
                    if (stays && was[side]) (slides, off) = (MathF.Max(slides, Vector3.Distance(ball, before[side])), MathF.Max(off, MathF.Abs(ball.Y - flat)));
                    (before[side], was[side]) = (ball, stays);
                }
                went = -steps.Feet.Z;
            }
            body!.Dispose();
            says.WriteLine($"cost {large} times as large: a foot on the ground slides {slides * 1000:0.0} mm at the most and is {off * 1000:0.0} mm off its height, after {went:0.0} m");
            Assert.InRange(went, 5, 7);
            Assert.InRange(slides, 0, .004f);
            Assert.InRange(off, 0, .012f);
        });
    }

    /// <summary>Whoever runs has a clip of their own for it, whose feet are the clip's, so it has to go on just as fast as the ground goes by.</summary>
    [Theory, InlineData(2.6f, false), InlineData(3.3f, false), InlineData(4.5f, false), InlineData(2.6f, true), InlineData(3.5f, true)]
    public void WhoeverRunsLeansIntoItAndPushesOffTheGround(float fast, bool flees)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            foreach (string who in OneOfEach(table))
            {
                Look look = new(engine, bodies, table, who);
                Vector3[]? before = null;
                (List<float> slides, List<float> leans, List<float> hips) = ([], [], []);
                int flies = 0, steps = 0;
                (float leaps, Vector3 at) = (0, default);
                for (int step = 0; step < 60 * 5; step++)
                {
                    // They come out of a walk and go back into one.
                    double now = step * Second;
                    float speed = now is > 1.5 and < 3.5 ? fast : 1.35f;
                    at -= Vector3.UnitZ * speed * (float)Second;
                    bodies.SeenFrom = at;
                    bodies.Show(1, who, Move.Stand, at, 0, now);
                    if (flees) bodies.Flees(1);
                    world.Publish();
                    Vector3[] joints = look.At(1);
                    if (step == 0) look.Heels(1);
                    if (before is not null) leaps = MathF.Max(leaps, MathF.Abs(joints[4].Y - before[4].Y));
                    if (now is > 2.3 and < 3.5)
                    {
                        Assert.Equal((1, flees ? 1 : 0), bodies.RunsOf(1));
                        steps++;
                        bool down = false;
                        for (int side = 0; side < 2; side++)
                        {
                            if (joints[side].Y > look.Balls + .015f) continue;
                            down = true;
                            slides.Add(Vector3.Distance(joints[side] with { Y = 0 }, before![side] with { Y = 0 }));
                        }
                        if (!down) flies++;
                        leans.Add(float.RadiansToDegrees(MathF.Atan2(joints[4].Z - joints[9].Z, joints[9].Y - joints[4].Y)));
                        hips.Add(joints[4].Y);
                    }
                    before = joints;
                }
                Assert.Equal(0, bodies.StepsOf(1)!.Runs);
                slides.Sort();
                says.WriteLine($"cost {table.BodyOf(who),-12} {(flees ? "runs away" : "runs")} at {fast} m/s: a foot on the ground slides {slides[slides.Count / 2] * 1000:0} mm in the middle and {slides[^1] * 1000:0} at the most, {100 * flies / steps} % in the air, leans {leans.Average():0} degrees, hips go {(hips.Max() - hips.Min()) * 100:0} cm up and down and {leaps * 1000:0} mm in a picture");
                // Whoever is afraid is bent much further, so that one sees it from far away.
                Assert.InRange(leans.Average(), flees ? 18 : 2, flees ? 40 : 16);
                Assert.InRange(flies / (float)steps, .05f, flees ? .65f : .5f);
                // The ground goes by 45 to 75 mm in a picture.
                Assert.InRange(slides[slides.Count / 2], 0, .25f * fast * (float)Second);
                Assert.InRange(leaps, 0, .03f);
            }
        });
    }

    /// <summary>How far the same walk slides when a clip is only played as fast as somebody gets on, which is how Crossroads had it before, and how the Engine still plays it for those who run.</summary>
    [Fact]
    public void AWalkThatIsOnlyPlayedSlidesManyTimesAsFar()
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            MoveTable table = MoveTable.Read();
            using MotionBank bank = new(engine, table.Bank, MoveTable.ContentPrefix);
            foreach (string who in OneOfEach(table))
            {
                MotionBankLoadedBody loaded = bank.OpenBody(table.BodyOf(who)!, loadFar: false);
                RenderResource mesh = loaded.Near.Mesh;
                AnimationJointInfo[] all = loaded.Near.Joints.ToArray();
                uint[] balls = [AnimationJoints.IndexOf(all, "ball_l"), AnimationJoints.IndexOf(all, "ball_r")];
                float stride = PlantedLegs.Of(engine.Animation, mesh, new("thigh_l", "calf_l", "foot_l", "ball_l"), new("thigh_r", "calf_r", "foot_r", "ball_r"), "Village-Idle", "Village-Walk").Stride.Far;
                Vector3?[] before = new Vector3?[2];
                (float most, double went, int many, float along) = (0, 0, 0, 0);
                Vector3 was = OnTheirWay(0).At;
                for (int step = 0; step < 60 * 7; step++)
                {
                    (Vector3 at, float yaw, _) = OnTheirWay(step * Second);
                    float gets = Vector3.Distance(at, was);
                    (along, was) = ((along + gets / stride) % 1, at);
                    if (gets <= 0) continue;
                    ReadOnlySpan<JointPose> pose = engine.Animation.SampleModelJointPose(AnimationModelPoseSampleRequest.OfClip(mesh, "Village-Walk", along, new(default, Quaternion.Identity, Vector3.One))).Span;
                    // The one that slides less is the one that is meant to stand. The other swings by it close over the ground.
                    float slid = float.MaxValue;
                    for (int side = 0; side < 2; side++)
                    {
                        Vector3 ball = at + Vector3.Transform(pose[(int)balls[side]].Model.Translation, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI - yaw));
                        slid = MathF.Min(slid, before[side] is Vector3 last ? Vector3.Distance(ball, last) : 0);
                        before[side] = ball;
                    }
                    (most, went, many) = (MathF.Max(most, slid), went + slid, many + 1);
                }
                says.WriteLine($"{table.BodyOf(who),-12} without it slides {most * 1000:0.0} mm at the most in a picture and {went / many * 60 * 1000:0} mm/s on the average");
                Assert.True(went / many * 60 > .02, "The walk that is only played doesn't slide, and so says nothing.");
            }
        });
    }

    /// <summary>What it costs to show a town full of people, all near by, as they walk, and what of that the feet are.</summary>
    [Theory, InlineData(50), InlineData(100)]
    public void WhatTheyCost(int many)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            string[] fighters = [.. table.People.Keys.Take(8)];
            double planted = Cost(Move.Stand, 1), played = Cost(Move.Run, 1000);
            says.WriteLine($"the cost of {many}: {planted:0.00} ms a picture with their feet on the ground, and {played:0.00} ms when a clip is only played");
            // A picture has 16.7 ms. The usual cost is a small part of this, which only a mistake gets near.
            Assert.InRange(planted, 0, 12);

            double Cost(Move move, ulong first)
            {
                List<double> all = [];
                for (int step = 0; step < 90; step++)
                {
                    long began = System.Diagnostics.Stopwatch.GetTimestamp();
                    for (int i = 0; i < many; i++) bodies.Show(first + (ulong)i, fighters[i % fighters.Length], move, new(i % 10, 0, i / 10 - step / 45f), 0, step * Second);
                    world.Publish();
                    if (step >= 30) all.Add(System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                }
                // Whatever else the machine does only makes a picture slower, so the quicker ones say what it costs.
                return all.Order().ElementAt(all.Count / 10);
            }
        });
    }

    [Theory, InlineData(.4f), InlineData(.48f), InlineData(.56f)]
    public void WhoeverSitsDownKeepsTheirFeetOnTheFloorAndGetsToTheSeat(float high)
    {
        using EngineTestHost host = Loaded.Host();
        host.Call(engine =>
        {
            using BoxWorld world = new(engine, []);
            MoveTable table = MoveTable.Read();
            using Bodies bodies = new(engine, world, table);
            Passage chair = new(1.4f, 1.3f);
            foreach (string who in OneOfEach(table))
            {
                Look look = new(engine, bodies, table, who);
                Settled sits = new();
                (Vector3 spot, Vector3 top) = (new(0, 0, -.72f), new(0, high, 0));
                Vector3[]? before = null;
                (float slides, float leaps, float lowest) = (0, 0, 9);
                for (int step = 0; step < 60 * 9; step++)
                {
                    double now = step * Second;
                    sits.Step(now is > 1.2 and < 5, true, chair, (float)Second);
                    bodies.SeenFrom = spot;
                    bodies.Show(1, who, new Seated(top, 0, sits), spot, now);
                    world.Publish();
                    Vector3[] at = look.At(1);
                    for (int side = 0; before is not null && side < 2; side++)
                        if (sits.IsAt) slides = MathF.Max(slides, Vector3.Distance(at[side], before[side]));
                    if (before is not null) leaps = MathF.Max(leaps, Vector3.Distance(at[4], before[4]));
                    lowest = MathF.Min(lowest, at[4].Y);
                    before = at;
                }
                says.WriteLine($"{table.BodyOf(who),-12} feet slide {slides * 1000:0.0} mm, hips go {leaps * 1000:0.0} mm in a picture at the most, and down to {lowest:0.00} m");
                Assert.True(slides < .004f, $"A foot of the {table.BodyOf(who)} slides by {slides * 1000:0.0} mm.");
                Assert.InRange(lowest - high, .02f, .17f);
                Assert.True(leaps < .02f, $"The hips of the {table.BodyOf(who)} leap by {leaps * 1000:0.0} mm.");
            }
        });
    }
}
