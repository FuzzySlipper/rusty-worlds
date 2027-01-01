using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Footwork;
using RustyWorlds.Walking;

namespace RustyWorlds.Presentation;

/// <summary>What the joints of a leg are called in a game's bodies, from the hip down. <paramref name="Ball"/> may be null or empty for 3-bone creature legs without a separate toe/ball joint.</summary>
public readonly record struct LegNames(string Thigh, string Calf, string Foot, string? Ball = null)
{
    private readonly float bendSign;

    /// <summary>Direction the mid-joint (knee/hock) bends relative to forward: +1 forward (default, humanoid knees), -1 backward (avian/hock joints).</summary>
    public float BendSign { get => bendSign == 0f ? 1f : bendSign; init => bendSign = value; }
}

/// <summary>Where the hips of a model are all through one of its clips (<see cref="PlantedLegs.HipsIn"/>).</summary>
public sealed class HipsInClip
{
    internal const int Looks = 48;
    private readonly OfFeet<Vector3>[] at;

    internal HipsInClip(OfFeet<Vector3>[] at) => this.at = at;

    /// <summary>Where they are so far into the clip, from 0 to 1.</summary>
    public OfFeet<Vector3> At(float part)
    {
        float on = Math.Clamp(part, 0, 1) * Looks;
        int from = Math.Min((int)on, Looks - 1);
        return Mix(at[from], at[from + 1], on - from);
    }

    /// <summary>Where they are between the one and the other, as clips are mixed.</summary>
    public static OfFeet<Vector3> Mix(in OfFeet<Vector3> one, in OfFeet<Vector3> other, float share) => new(Vector3.Lerp(one.Left, other.Left, share), Vector3.Lerp(one.Right, other.Right, share));
}

/// <summary>
/// Both legs of a model, and how they are bent so that its feet are where <see cref="Steps"/> has them. All who have the same model share one. The model
/// looks to +Z, as glTF has it. It may be drawn larger or smaller than it was made, but the same in every direction: the scale of where it is placed says how large,
/// and its <see cref="Steps"/> then take a stride that is <see cref="Footwork.Stride.Scaled"/> by as much.
/// </summary>
/// <remarks>
/// It asks nothing of the Engine once it is made and makes no garbage: where the hips are in each clip is looked up once (<see cref="HipsIn"/>), because to sample
/// the pose of a hundred people in every picture costs more than all the rest. The game gives the Engine the chains and turns that come out together with its own,
/// because a pose has only one list of each.
/// </remarks>
/// <example><code>
/// // Once, for each clip in which feet stay on the ground.
/// HipsInClip standing = legs.HipsIn(engine.Animation, mesh, "Stand"), walking = legs.HipsIn(engine.Animation, mesh, "Walk");
/// // In every picture, by the same shares as the clips have.
/// OfFeet&lt;Vector3&gt; hips = HipsInClip.Mix(standing.At(along), walking.At(steps.Phase), steps.Walks);
/// placed = placed with { Translation = placed.Translation - Vector3.UnitY * legs.Lower(steps, placed, hips) };
/// legs.Pose(steps, placed, hips, 1, chains, turns);
/// engine.Animation.SetPose(new(body, chains, turns));
/// </code></example>
public sealed class PlantedLegs
{
    /// <summary>How many chains and how many turns <see cref="Pose(Steps, in Transform, in OfFeet{Vector3}, float, Span{TwoBoneIk}, Span{JointOverride})"/> writes for a 4-bone humanoid leg pair.</summary>
    public const int Chains = 2, Turns = 4;

    /// <summary>How many <see cref="JointOverride"/> turns this rig's legs actually require (4 with ball/toe joints, 2 for 3-bone creature legs without ball joints).</summary>
    public int TurnCount => (left.HasBall ? 2 : 1) + (right.HasBall ? 2 : 1);

    /// <summary>The part of a leg's whole length that the hip may be off the ankle. The body goes lower before it is more.</summary>
    private const float Stretches = .996f;
    /// <summary>How far the body goes down at the most, as a part of a leg's length, and over how many metres it stops doing so. A foot that is still out of reach then comes off the ground, as in a run.</summary>
    private const float Stoops = .12f, StoopsOver = .03f;
    /// <summary>Whoever breaks into a run no longer goes down for a foot from this much of a run on. The first long steps would pull them down and let them up again at once.</summary>
    private const float StoopsNoMore = .3f;
    /// <summary>How far a foot that is left behind rises over its ball before the body goes down for it, in radians, and in how many halvings that is looked for.</summary>
    private const float Rises = -1.3f;
    private const int Halvings = 7;
    /// <summary>Over how many metres a walking body begins to go down before a leg is too short. With much more, nobody has a straight leg under them.</summary>
    private const float GoesDownOver = .02f;
    /// <summary>How high a foot is lifted when the body no longer goes down for it, in metres. It makes room for one that comes down from the same height on.</summary>
    private const float LetGo = .03f;
    /// <summary>How far a foot has risen over its toes that carries nobody any more, in radians, and over how much it stops doing so. Whoever goes aside puts the feet up flat.</summary>
    private const float OnItsToes = -.9f, RollsOff = .3f;
    /// <summary>How far the body goes down at the most for a foot that is only on its toes any more, in metres.</summary>
    private const float ForToes = .025f;
    /// <summary>The height at which the toes have come off the ground, in metres.</summary>
    private const float ToesFree = .02f;
    /// <summary>How far the heel is behind the ankle, as a part of how far the ball is before it.</summary>
    private const float HeelBehind = .35f;
    /// <summary>At how many moments a clip is looked at, and how high over its lowest the ball of a foot is on the ground, in metres.</summary>
    private const int Looks = 96;
    private const float BallLow = .05f;
    /// <summary>The same for one who runs, whose ball is nearly still while it is down.</summary>
    private const float BallDown = .02f;

    private readonly Leg left, right;

    private PlantedLegs(Leg left, Leg right, Stride stride, OfFeet<Vector3> hips) => (this.left, this.right, Stride, Hips) = (left, right, stride, hips);

    /// <summary>How this body walks, as its clip has it, for its <see cref="Steps"/>.</summary>
    public Stride Stride { get; }

    /// <summary>Looks at a model in the clip it stands in and the one it walks in. The walk goes on the spot, for the game moves the body.</summary>
    /// <param name="animation">The Engine's animations. The clips have to be there for the model already.</param>
    /// <param name="mesh">The model.</param>
    /// <param name="one">What its left leg is called,</param>
    /// <param name="other">and its right one.</param>
    /// <param name="stands">The clip in which it stands,</param>
    /// <param name="walks">and the one in which it walks.</param>
    public static PlantedLegs Of(IAnimationService animation, RenderResource mesh, LegNames one, LegNames other, string stands, string walks)
    {
        AnimationJointInfo[] rig = animation.ReadJoints(mesh).ToArray();
        ReadOnlySpan<AnimationClipInfo> clips = animation.ReadClips(mesh).Span;
        float seconds = clips[(int)AnimationClips.IndexOf(clips, walks)].DurationSeconds;
        JointPose[] room = new JointPose[rig.Length];
        ReadOnlySpan<JointPose> At(string clip, float part) => animation.SampleModelJointPose(AnimationModelPoseSampleRequest.OfClip(mesh, clip, part, new(default, Quaternion.Identity, Vector3.One)), room).Span;

        // At rest the feet are flat, whatever a clip does with them.
        ReadOnlySpan<JointPose> pose = At("", 0);
        (Leg left, Leg right) = (new(rig, one, pose), new(rig, other, pose));
        OfFeet<Vector3> hips = new(pose[(int)left.Hip].Model.Translation, pose[(int)right.Hip].Model.Translation);
        pose = At(stands, 0);
        OfFeet<Footprint> standing = new(left.PrintIn(pose), right.PrintIn(pose));

        (Vector3 Ankle, Vector3 Ball)[][] feet = [new (Vector3, Vector3)[Looks], new (Vector3, Vector3)[Looks]];
        for (int i = 0; i < Looks; i++)
        {
            pose = At(walks, i / (float)Looks);
            feet[0][i] = (pose[(int)left.Ankle].Model.Translation, pose[(int)left.Ball].Model.Translation);
            feet[1][i] = (pose[(int)right.Ankle].Model.Translation, pose[(int)right.Ball].Model.Translation);
        }
        // Twice as far as the ankles come apart.
        float[] apart = [.. feet[0].Zip(feet[1], (its, others) => its.Ankle.Z - others.Ankle.Z)];
        (float Lifts, float Lands)[] turns = [.. feet.Select(Turn)];
        Footprint[] middles = new Footprint[2];
        for (int side = 0; side < 2; side++)
        {
            (float lifts, float lands) = turns[side];
            float down = lifts < lands ? lifts + 1 : lifts;
            Leg leg = side == 0 ? left : right;
            middles[side] = leg.PrintIn(At(walks, (lands + down) / 2 % 1));
        }
        return new(left, right, new(apart.Max() - apart.Min(), seconds, new(turns[0].Lifts, turns[1].Lifts), new(turns[0].Lands, turns[1].Lands), standing, new(middles[0], middles[1])), hips);

        // A foot is lifted where its ball is furthest back, and is down once it was furthest ahead and the ball is low again.
        static (float, float) Turn((Vector3 Ankle, Vector3 Ball)[] foot)
        {
            int back = 0, ahead = 0;
            for (int i = 1; i < Looks; i++)
            {
                if (foot[i].Ball.Z < foot[back].Ball.Z) back = i;
                if (foot[i].Ankle.Z > foot[ahead].Ankle.Z) ahead = i;
            }
            float low = foot.Min(its => its.Ball.Y) + BallLow;
            int lands = ahead;
            while (foot[lands % Looks].Ball.Y > low) lands++;
            return (back / (float)Looks, lands % Looks / (float)Looks);
        }
    }

    /// <summary>How this body runs in a clip, for its <see cref="Steps"/>. The run goes on the spot too.</summary>
    /// <param name="animation">The Engine's animations.</param>
    /// <param name="mesh">The model.</param>
    /// <param name="runs">The clip in which it runs.</param>
    public Stride RunIn(IAnimationService animation, RenderResource mesh, string runs)
    {
        ReadOnlySpan<AnimationClipInfo> clips = animation.ReadClips(mesh).Span;
        float seconds = clips[(int)AnimationClips.IndexOf(clips, runs)].DurationSeconds;
        JointPose[] room = new JointPose[animation.ReadJoints(mesh).Length];
        Vector3[][] balls = [new Vector3[Looks], new Vector3[Looks]];
        Footprint[][] prints = [new Footprint[Looks], new Footprint[Looks]];
        for (int i = 0; i < Looks; i++)
        {
            ReadOnlySpan<JointPose> pose = animation.SampleModelJointPose(AnimationModelPoseSampleRequest.OfClip(mesh, runs, i / (float)Looks, new(default, Quaternion.Identity, Vector3.One)), room).Span;
            (balls[0][i], balls[1][i]) = (pose[(int)left.Ball].Model.Translation, pose[(int)right.Ball].Model.Translation);
            (prints[0][i], prints[1][i]) = (left.PrintIn(pose), right.PrintIn(pose));
        }
        (int Lands, int Stands)[] down = [.. balls.Select(Down)];
        // A foot that is down goes back under the body as fast as the body gets on.
        float far = balls.Zip(down, (ball, on) => (ball[on.Lands].Z - ball[(on.Lands + on.Stands) % Looks].Z) / on.Stands * Looks).Average();
        OfFeet<float> Each(Func<(int Lands, int Stands), int> of) => new(of(down[0]) % Looks / (float)Looks, of(down[1]) % Looks / (float)Looks);
        float above = (balls[0].Min(at => at.Y) - left.BallHigh + balls[1].Min(at => at.Y) - right.BallHigh) / 2;
        return new(far, seconds, Each(on => on.Lands + on.Stands), Each(on => on.Lands), Stride.Stands, new(Middle(0), Middle(1))) { Above = above };

        Footprint Middle(int side) => prints[side][(down[side].Lands + down[side].Stands / 2) % Looks];

        // The time around its lowest in which its ball is on the ground.
        static (int, int) Down(Vector3[] ball)
        {
            int lowest = 0;
            for (int i = 1; i < Looks; i++)
                if (ball[i].Y < ball[lowest].Y) lowest = i;
            int lands = lowest, lifts = lowest;
            while (lands > lowest - Looks / 2 && ball[(lands - 1 + Looks) % Looks].Y < ball[lowest].Y + BallDown) lands--;
            while (lifts < lowest + Looks / 2 && ball[(lifts + 1) % Looks].Y < ball[lowest].Y + BallDown) lifts++;
            return ((lands + Looks) % Looks, Math.Max(1, lifts - lands));
        }
    }

    /// <summary>Where the hips of this body are at rest, in the model.</summary>
    public OfFeet<Vector3> Hips { get; }

    /// <summary>Looks up where the hips are all through a clip.</summary>
    public HipsInClip HipsIn(IAnimationService animation, RenderResource mesh, string clip)
    {
        JointPose[] room = new JointPose[animation.ReadJoints(mesh).Length];
        OfFeet<Vector3>[] at = new OfFeet<Vector3>[HipsInClip.Looks + 1];
        for (int i = 0; i < at.Length; i++)
        {
            ReadOnlySpan<JointPose> pose = animation.SampleModelJointPose(AnimationModelPoseSampleRequest.OfClip(mesh, clip, i / (float)HipsInClip.Looks, new(default, Quaternion.Identity, Vector3.One)), room).Span;
            at[i] = new(pose[(int)left.Hip].Model.Translation, pose[(int)right.Hip].Model.Translation);
        }
        return new(at);
    }

    /// <summary>How much lower than its clips have it the whole body has to be, in metres, so that both legs get to where the feet are: a wide step takes it down, but nobody to their knees. In a run it is what puts the clip's own feet on the ground.</summary>
    /// <param name="steps">The feet, as they are in this picture.</param>
    /// <param name="placed">Where the model is without it, and how large.</param>
    /// <param name="hips">Where its clips have the hips now, in the model.</param>
    public float Lower(Steps steps, in Transform placed, in OfFeet<Vector3> hips)
    {
        // The one leg takes over from the other as softly as each begins.
        float softness = GoesDownOver * steps.Walks * steps.Walks * (3 - 2 * steps.Walks), one = Needs(left, steps.Of(0), placed, hips.Left), other = Needs(right, steps.Of(1), placed, hips.Right);
        float down = MathF.Max(0, other + Softly(one - other, softness));
        return (down - Softly(down - MathF.Min(left.Long, right.Long) * placed.Scale.Y * Stoops, StoopsOver)) * MathF.Max(0, 1 - steps.Runs / StoopsNoMore) + steps.Above;

        float Needs(Leg leg, in Foot foot, in Transform placed, Vector3 hip)
        {
            (Vector3 at, float large) = (placed.Translation + Vector3.Transform(hip * placed.Scale, placed.Rotation), placed.Scale.Y);
            float flat = Lacks(foot), risen = foot.Roll is <= 0 and > Rises ? Lacks(foot with { Roll = Rises }) : flat;
            // One in the air is drawn along by the leg, and nobody stoops for it. One that leaves over its toes is let go before it is any higher, and nobody stoops far for it while it is
            // still down: they would come up again with a jerk.
            float needs = Softly(MathF.Min(flat, risen), softness), carries = Math.Clamp((foot.Roll - OnItsToes) / RollsOff, 0, 1);
            return foot.Down ? needs - MathF.Max(0, needs - ForToes) * (1 - carries) : needs * (1 - MathF.Min(1, foot.Lift / LetGo)) * carries;

            float Lacks(in Foot foot)
            {
                Vector3 along = at - leg.At(foot, large).Ankle;
                float across = along.X * along.X + along.Z * along.Z, most = leg.Long * large * Stretches;
                return along.Y - MathF.Sqrt(MathF.Max(0, most * most - across));
            }
        }
    }

    /// <summary>Returns a view of this <see cref="PlantedLegs"/> whose <see cref="Pose(Steps, in Transform, in OfFeet{Vector3}, float, Span{TwoBoneIk}, Span{JointOverride})"/> emits remapped joint indices (for split-skeleton multi-part assemblies) while <see cref="HipsIn"/> and <see cref="RunIn"/> keep sampling the source mesh's indices.</summary>
    internal PlantedLegs RemapOutputJoints(ReadOnlySpan<int> partToUnified) =>
        new(left.WithOutputJoints(partToUnified), right.WithOutputJoints(partToUnified), Stride, Hips);

    /// <summary>Bends both legs to where the feet are.</summary>
    /// <param name="steps">The feet.</param>
    /// <param name="placed">Where the model is drawn, and how large.</param>
    /// <param name="hips">Where its clips have the hips now, in the model.</param>
    /// <param name="weight">How much of it is so: 1 for one who stands or walks, and less for one whose clip is to have the feet.</param>
    /// <param name="chains">Where the two chains go.</param>
    /// <param name="turns">Where the turns go (4 slots when both legs have ball joints; unused slots on 3-bone legs are left zero-weight).</param>
    public void Pose(Steps steps, in Transform placed, in OfFeet<Vector3> hips, float weight, Span<TwoBoneIk> chains, Span<JointOverride> turns)
    {
        int written = Pose(steps, placed, hips, weight, chains, turns, compactTurns: false);
        _ = written;
    }

    /// <summary>
    /// Bends both legs to where the feet are and returns how many <see cref="JointOverride"/> turns were written
    /// (<see cref="TurnCount"/>: 4 for 4-bone humanoid legs, 2 for 3-bone creature legs without separate ball joints).
    /// </summary>
    public int Pose(Steps steps, in Transform placed, in OfFeet<Vector3> hips, float weight, Span<TwoBoneIk> chains, Span<JointOverride> turns, out int chainsWritten)
    {
        chainsWritten = Chains;
        return Pose(steps, placed, hips, weight, chains, turns, compactTurns: true);
    }

    private int Pose(Steps steps, in Transform placed, in OfFeet<Vector3> hips, float weight, Span<TwoBoneIk> chains, Span<JointOverride> turns, bool compactTurns)
    {
        // Whoever runs has the clip's own feet.
        weight *= 1 - steps.Runs;
        float large = placed.Scale.Y;
        int turnOffset = Bend(left, steps.Of(0), placed.Translation + Vector3.Transform(hips.Left * placed.Scale, placed.Rotation), chains, turns, compactTurns);
        turnOffset += Bend(right, steps.Of(1), placed.Translation + Vector3.Transform(hips.Right * placed.Scale, placed.Rotation), chains[1..], turns[turnOffset..], compactTurns);
        return turnOffset;

        int Bend(Leg leg, in Foot foot, Vector3 hip, Span<TwoBoneIk> chain, Span<JointOverride> turn, bool compact)
        {
            (Vector3 ankle, Quaternion turned, Quaternion toes) = leg.At(Reached(leg, foot, hip, large), large);
            // The knee goes ahead of the leg (or behind for backward-bending creature hock/avian joints). A place beside the clip's own knee can come to lie on the leg's line, and then the knee turns over.
            Vector3 knee = (hip + ankle) / 2 + (Facing.Forward(steps.Yaw) + Facing.Forward(foot.Sole.Yaw)) * leg.BendSign;
            chain[0] = new(leg.OutHip, leg.OutKnee, leg.OutAnkle, PoseSpace.World, ankle, knee, weight);
            turn[0] = JointOverride.Orient(leg.OutAnkle, PoseSpace.World, turned, weight);
            if (leg.HasBall)
            {
                turn[1] = JointOverride.Orient(leg.OutBall, PoseSpace.World, toes, weight);
                return 2;
            }
            if (compact) return 1;
            // Fixed-stride legacy callers expect 2 turn slots per leg; a zero-weight override on the knee is a no-op without duplicating OutAnkle.
            turn[1] = JointOverride.Orient(leg.OutKnee, PoseSpace.World, Quaternion.Identity, 0f);
            return 2;
        }
    }

    /// <summary>The foot, risen over its ball as far as the leg needs it, if that brings the ankle nearer to the hip.</summary>
    private static Foot Reached(Leg leg, in Foot foot, Vector3 hip, float large)
    {
        float most = leg.Long * large * Stretches;
        if (foot.Roll is > 0 or <= Rises || Off(foot) is var off && (off <= most || Off(foot with { Roll = Rises }) >= off)) return foot;
        (float little, float much) = (foot.Roll, Rises);
        for (int i = 0; i < Halvings; i++)
        {
            float middle = (little + much) / 2;
            if (Off(foot with { Roll = middle }) > most) little = middle;
            else much = middle;
        }
        return foot with { Roll = much };

        float Off(in Foot foot) => Vector3.Distance(hip, leg.At(foot, large).Ankle);
    }

    /// <summary>What is above 0 of a number, but rising from so much below 0 on.</summary>
    private static float Softly(float over, float softness) => over >= softness ? MathF.Max(0, over) : over <= -softness ? 0 : (over + softness) * (over + softness) / (4 * softness);

    // A model looks to +Z, and a yaw of nothing to -Z.
    private static Quaternion Upright(float yaw) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI - yaw);

    private sealed class Leg
    {
        /// <summary>The ankle and the ball over the sole of a flat foot, and how they are turned there.</summary>
        private readonly Vector3 ankleOver, ballOver;
        private readonly Quaternion ankleTurned, ballTurned, restAnkleInv;

        internal Leg(AnimationJointInfo[] rig, LegNames names, ReadOnlySpan<JointPose> rest)
        {
            HasBall = !string.IsNullOrWhiteSpace(names.Ball);
            BendSign = names.BendSign;
            Hip = AnimationJoints.IndexOf(rig, names.Thigh);
            Knee = AnimationJoints.IndexOf(rig, names.Calf);
            Ankle = AnimationJoints.IndexOf(rig, names.Foot);
            Ball = HasBall ? AnimationJoints.IndexOf(rig, names.Ball!) : Ankle;
            (OutHip, OutKnee, OutAnkle, OutBall) = (Hip, Knee, Ankle, Ball);
            restAnkleInv = Quaternion.Inverse(rest[(int)Ankle].Model.Rotation);

            Footprint print = PrintIn(rest);
            // A print is given for a yaw of 0, and the model itself looks the other way.
            Quaternion around = Upright(0), back = Quaternion.Inverse(Upright(print.Yaw));
            (Transform ankle, Transform ball) = (rest[(int)Ankle].Model, rest[(int)Ball].Model);
            (ankleOver, ballOver) = (Over(ankle), Over(ball));
            (ankleTurned, ballTurned) = (back * around * ankle.Rotation, back * around * ball.Rotation);
            Vector3 knee = rest[(int)Knee].Model.Translation;
            Long = Vector3.Distance(rest[(int)Hip].Model.Translation, knee) + Vector3.Distance(knee, ankle.Translation);

            Vector3 Over(in Transform joint) => Vector3.Transform(Vector3.Transform(joint.Translation, around) - print.At, back);
        }

        private Leg(Leg source, uint outHip, uint outKnee, uint outAnkle, uint outBall)
        {
            ankleOver = source.ankleOver;
            ballOver = source.ballOver;
            ankleTurned = source.ankleTurned;
            ballTurned = source.ballTurned;
            restAnkleInv = source.restAnkleInv;
            HasBall = source.HasBall;
            BendSign = source.BendSign;
            Hip = source.Hip;
            Knee = source.Knee;
            Ankle = source.Ankle;
            Ball = source.Ball;
            Long = source.Long;
            (OutHip, OutKnee, OutAnkle, OutBall) = (outHip, outKnee, outAnkle, outBall);
        }

        internal bool HasBall { get; }
        internal float BendSign { get; }
        internal uint Hip { get; }
        internal uint Knee { get; }
        internal uint Ankle { get; }
        internal uint Ball { get; }
        internal uint OutHip { get; }
        internal uint OutKnee { get; }
        internal uint OutAnkle { get; }
        internal uint OutBall { get; }
        internal float Long { get; }
        /// <summary>How high the ball of a flat foot is over the ground.</summary>
        internal float BallHigh => ballOver.Y;

        internal Leg WithOutputJoints(ReadOnlySpan<int> partToUnified) =>
            new(this, Remap(Hip, partToUnified), Remap(Knee, partToUnified), Remap(Ankle, partToUnified), Remap(Ball, partToUnified));

        private static uint Remap(uint joint, ReadOnlySpan<int> map) =>
            (int)joint < map.Length && map[(int)joint] >= 0 ? (uint)map[(int)joint] : joint;

        /// <summary>The foot under the ankle, pointing to the ball (or forward for 3-bone legs), for a model that isn't turned. It looks to +Z, and so has turned half round from a yaw of 0.</summary>
        internal Footprint PrintIn(ReadOnlySpan<JointPose> pose)
        {
            Vector3 ankle = pose[(int)Ankle].Model.Translation;
            if (HasBall)
            {
                Vector3 ball = pose[(int)Ball].Model.Translation - ankle;
                return new(new(-ankle.X, 0, -ankle.Z), Facing.Yaw(new(-ball.X, 0, -ball.Z)));
            }
            Vector3 forward = Vector3.Transform(Vector3.UnitZ, pose[(int)Ankle].Model.Rotation * restAnkleInv);
            return new(new(-ankle.X, 0, -ankle.Z), Facing.Yaw(new(-forward.X, 0, -forward.Z)));
        }

        /// <summary>Rolls a foot over its heel or its ball. The toes stay on the ground under a foot that rises over them.</summary>
        internal (Vector3 Ankle, Quaternion Turned, Quaternion Toes) At(in Foot foot, float large)
        {
            Quaternion sole = Upright(foot.Sole.Yaw), roll = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -foot.Roll);
            Vector3 over = foot.Roll > 0 ? Vector3.UnitZ * (-ballOver.Z * HeelBehind) : ballOver;
            Vector3 ankle = foot.Sole.At + Vector3.UnitY * foot.Lift + Vector3.Transform(over + Vector3.Transform(ankleOver - over, roll), sole) * large;
            float free = foot.Roll > 0 ? 1 : MathF.Min(1, foot.Lift / ToesFree);
            return (ankle, Quaternion.Normalize(sole * roll * ankleTurned), Quaternion.Normalize(sole * Quaternion.Slerp(Quaternion.Identity, roll, free) * ballTurned));
        }
    }
}
