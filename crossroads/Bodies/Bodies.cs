using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Footwork;
using RustyWorlds.Motion;
using RustyWorlds.Presentation;
using RustyWorlds.Settling;
using RustyWorlds.Walking;

namespace Crossroads.Bodily;

/// <summary>
/// People with a real body, drawn into a scene of boxes. The game says each time who is where and what they do, and gives the time too: nobody
/// walks on while the world waits, and the feet go exactly as far as somebody really went.
/// </summary>
internal sealed class Bodies : IDisposable
{
    /// <summary>How long one move takes to go over into another, in seconds.</summary>
    private const float Turns = .25f;
    /// <summary>The same for somebody who fights, and how long their legs take to fall into step.</summary>
    private const float TurnsInFight = .1f, FallsIn = .15f;
    /// <summary>What counts as walking, in metres a second. Whoever is faster was put somewhere else.</summary>
    private const float Slowest = .1f, Fastest = 4;
    /// <summary>From how far off the plainer body does, in metres. Whoever has it keeps it until they are a little nearer, so that nobody changes to and fro.</summary>
    private const float Far = 18, NearAgain = 16;

    /// <summary>How far a head turns on its neck, in radians. Whoever looks further round turns all of themselves.</summary>
    private const float Neck = 1.2f;

    /// <summary>How fast somebody backs up to the seat they stand before, in metres a second, and how much faster they are out of the way of it again.</summary>
    internal const float BacksUp = .6f;
    private const float GoesOn = .5f;

    /// <summary>For how long one stands beside a bed before one sits down on it, in seconds: until one has gone the last bit and has both feet on the floor.</summary>
    internal const float StandsByTheBed = 1;

    private static readonly StepsTuning onFoot = new();

    /// <summary>One of the bodies, as the Engine has it.</summary>
    /// <param name="Walks">How it walks. When its feet are down stands in the marks of its walk.</param>
    /// <param name="ReachScale">Arm-reach ratio against the <c>tall-man</c> frame (<c>1f</c> for <c>tall-man</c>).</param>
    private sealed record Kind(Level Near, Level Far, Stride Walks, float ReachScale);

    /// <summary>The same body with more or fewer triangles, backed by <see cref="MotionBankBodyLevel"/>.</summary>
    /// <param name="Weights">Which joints a motion moves that has only a part of the body, one part after another.</param>
    /// <param name="Legs">The hips and everything below them, for steps under a body that does something else.</param>
    /// <param name="Upper">Everything from the ribs up, for somebody who talks with their hands while they sit.</param>
    /// <param name="Heads">The neck and the head, for somebody who nods.</param>
    /// <param name="Afraid">All of them, but only half of the arms, for somebody who runs away.</param>
    /// <param name="Fist">The fingers of the right hand, for somebody who has a handle in it.</param>
    /// <param name="Thigh">How long its thigh is, in metres, and so how far before a seat its feet are.</param>
    /// <param name="Planted">How its legs are bent so that its feet stay where they are.</param>
    /// <param name="Run">How it runs.</param>
    /// <param name="Hips">Where its hips are in each move in which they do.</param>
    /// <param name="Lies">For getting in and out of bed: how they lie there at the end at which they do.</param>
    /// <param name="Twists">All canonical <see cref="Ue5HumanoidRig"/> <c>Follow</c> and <c>Counter</c> limb twists resolved on this skeleton.</param>
    private sealed record Level(RenderResource Mesh, Appearance Look, Played[] Moves, uint Neck, uint Head, uint Spine, AnimationJointWeight[] Weights, Part Legs, Part Upper, Part Heads, Part Afraid, Part Fist, PlantedLegs Planted, Stride Run, HipsInClip?[] Hips, Lying[] Lies, float Thigh, Vector3 Back, Arm Right, Arm Left, JointTwist[] Twists, JointPose[] Room, MotionBankFaceMorphs Face);

    /// <summary>Where the joints of a part of the body are in <see cref="Level.Weights"/>.</summary>
    private readonly record struct Part(uint Start, uint Many);

    /// <summary>Where the hips of somebody are who lies in a clip, and which way their feet point there, in radians about the model's up from its +Z to its +X.</summary>
    private readonly record struct Lying(Vector3 Hips, float Feet)
    {
        internal static Lying Mix(in Lying one, in Lying other, float share) => new(Vector3.Lerp(one.Hips, other.Hips, share), one.Feet + MathF.IEEERemainder(other.Feet - one.Feet, MathF.Tau) * share);
    }

    /// <summary>The joints of an arm and its rig-agnostic anatomical hand basis.</summary>
    /// <param name="Long">How long it is from the shoulder to the wrist, in metres.</param>
    /// <param name="Up">How high the wrist gets if they stand upright and stretch it.</param>
    private readonly record struct Arm(uint Upper, uint Lower, uint Hand, float Long, float Up, MotionBankHandFrame HandFrame);

    /// <summary>Where a wrist goes and how the hand is turned, as the model has it, and how much of it is so.</summary>
    private readonly record struct Reaching(Vector3 Wrist, Quaternion Turned, float Weight, Vector3 Elbow);

    /// <summary>How far down they are when they begin to sit as one sits, and until when they still stand as one stands.</summary>
    private const float NearlySits = .7f, StillStands = .15f;

    /// <summary>A move as a body plays it.</summary>
    /// <param name="Lasts">In seconds.</param>
    /// <param name="Stride">How far it goes in that time, in metres, or nothing if it stays where it is.</param>
    private readonly record struct Played(uint Clip, float Lasts, float Stride);

    /// <summary>Somebody who is shown. How far along each move is, and how much of it is to be seen.</summary>
    private sealed class One(ulong id, string who, ulong thing, int moves)
    {
        internal readonly double[] Along = new double[moves];
        internal readonly float[] Share = new float[moves];
        /// <summary>The same for where their hands are at work. A hand has further to go than the rest of a body, and takes longer.</summary>
        internal readonly float[] Busy = new float[moves];
        /// <summary>Which tools of their place they have in their hands.</summary>
        internal readonly bool[] Has = new bool[2];
        // Their own, because the Engine's AnimationLayerSet makes a new list at every picture. Steps to both ways, a reaction, and a flinch may lie over the moves.
        internal readonly AnimationClipLayer[] Layers = new AnimationClipLayer[moves + 6];
        internal ulong Id => id;
        internal string Who => who;
        internal ulong Thing => thing;
        internal Level? Level { get; set; }
        internal AnimationInstance? Plays { get; set; }
        internal Vector3 Feet { get; set; }
        /// <summary>What the game said they do. Whoever walks was said to stand.</summary>
        internal Move Does { get; set; }
        internal double At { get; set; }
        /// <summary>How far they turn their head, in radians, and the turn as the Engine was last told it.</summary>
        internal float Turned { get; set; }
        internal float Told { get; set; } = float.NaN;
        internal JointOverride[] Head { get; } = new JointOverride[2];

        /// <summary>Where their feet are, unless they lie or fight, and where their hips are in the model.</summary>
        internal Steps? Walks { get; set; }
        internal bool IsPlanted { get; set; }
        internal OfFeet<Vector3> Hips { get; set; }
        /// <summary>How much their feet are where they stand or walk and not where the clip has them, which is all of it but for somebody who gets into bed or out of it.</summary>
        internal float Held { get; set; } = 1;

        /// <summary>How far they are drawn from where the game has them: nearer to the seat they are about to take.</summary>
        internal Vector3 Off { get; set; }
        /// <summary>How much of what is between standing and sitting is getting up, and not sitting down.</summary>
        internal float GetsUp { get; set; }
        /// <summary>How far along they are in what they do, if the scene says so and not the clock.</summary>
        internal float? Into { get; set; }
        internal TwoBoneIk[] Bends { get; } = new TwoBoneIk[PlantedLegs.Chains + 2];
        internal JointOverride[] Turns { get; } = new JointOverride[PlantedLegs.Turns + 7];

        /// <summary>Whether they run away in fear, as the game said for the last picture, and how much of that is to be seen when they run.</summary>
        internal bool Flees { get; set; }
        internal float Fear { get; set; }

        /// <summary>What they do with their head and hands over what the whole of them does, and how much of it is to be seen.</summary>
        internal Move Gestures { get; set; }
        internal float Gesture { get; set; }

        /// <summary>What they are at if they fight, how much their legs step, and how much of that goes to the side.</summary>
        internal Fighting? Fights { get; set; }
        internal float Steps { get; set; }
        internal float Aside { get; set; }
        internal Transform Stands { get; set; }
        internal Reaching Right { get; set; }
        internal Reaching Left { get; set; }
        /// <summary>How far the right arm is turned out to the side, and what its hand holds is tipped, in radians.</summary>
        internal float Out { get; set; }
        /// <summary>How far they lean ahead from where they stand, in radians.</summary>
        internal float Leans { get; set; }

        /// <summary>Whether they have their right hand closed round a handle on this picture, whatever the motion does with it.</summary>
        internal bool Grasps { get; set; }

        /// <summary>The last blow they were at outside the ring, and when that was.</summary>
        internal (Blowing Blow, double At)? Struck { get; set; }

        /// <summary>Where the middle of what they carry is in their right hand.</summary>
        internal Vector3 Hauled { get; set; }
        internal TwoBoneIk[] Reach { get; } = new TwoBoneIk[2];
        internal JointOverride[] Hands { get; } = new JointOverride[2];
        internal bool IsShown { get; set; }
        /// <summary>True once this body's <see cref="AnimationInstance"/> has been published at least once while alive.</summary>
        internal bool HasPublished { get; set; }
        /// <summary>True for this frame when a live physics <see cref="HumanoidRagdoll"/> owns this body's skeleton pose.</summary>
        internal bool IsRagdoll { get; set; }
        /// <summary>Active <see cref="MotionSequence"/> hit-reaction overlay for this frame.</summary>
        internal Move ReactionMove { get; set; }
        internal MotionFrame ReactionFrame { get; set; }
        internal float ReactionWeight { get; set; }

        /// <summary>Whether they speak on this picture, whatever their hands are at.</summary>
        internal bool Speaks { get; set; }
        /// <summary>What their face does, when it was last asked, and what the Engine was last told of it.</summary>
        internal Face Face;
        internal double Faced { get; set; }
        internal float[] Shapes { get; set; } = [];
        internal (float Shut, float Open, float Round) Makes { get; set; }
    }

    private readonly IEngineContext engine;
    private readonly BoxWorld world;
    private readonly MoveTable table;
    private readonly MotionBank bank;
    private readonly Motion[] motions;
    private readonly Dictionary<string, Kind> kinds = [];
    // Whom the table was asked for already.
    private readonly Dictionary<string, Kind?> known = [];
    private readonly Dictionary<ulong, One> all = [];
    private bool isGone;

    /// <param name="engine">The Engine.</param>
    /// <param name="world">Where they are drawn. They are let go together with it, so no scene has to see to that.</param>
    /// <param name="table">Who has which body, and which motion plays each move.</param>
    internal Bodies(IEngineContext engine, BoxWorld world, MoveTable table)
    {
        (this.engine, this.world, this.table) = (engine, world, table);
        bank = new MotionBank(engine, table.Bank, MoveTable.ContentPrefix);
        motions = [.. Enum.GetValues<Move>().Select(move => table[move])];
        world.Published += Play;
        world.Own(this);
    }

    /// <summary>For tests: the underlying <see cref="MotionBank"/> loaded from <c>bank.runtime.json</c>.</summary>
    internal MotionBank Bank => bank;

    /// <summary>The move and cast table backing this body set.</summary>
    internal MoveTable Table => table;

    /// <summary>For tests: the rig-derived anatomical hand frame of a character's near body.</summary>
    internal MotionBankHandFrame HandFrameOf(string who, bool right) =>
        (right ? KindOf(who)!.Near.Right : KindOf(who)!.Near.Left).HandFrame;

    /// <summary>For tests: all resolved <see cref="Ue5HumanoidRig"/> twists (<c>Follow</c> + <c>Counter</c>) on a character's near body.</summary>
    internal IReadOnlyList<JointTwist> TwistsOf(string who) => KindOf(who)!.Near.Twists;

    /// <summary>A body as the Engine has it, opened through <see cref="MotionBank"/> when somebody with it is first to be seen.</summary>
    private Kind Open(string body)
    {
        if (kinds.TryGetValue(body, out Kind? kind)) return kind;
        MotionBankLoadedBody loaded = bank.OpenBody(body, loadFar: true);
        (PlantedLegs planted, Stride walks) = loaded.PlantedLegsOf(motions[(int)Move.Stand].Clip, motions[(int)Move.Stroll].Clip);
        Stride run = loaded.RunStrideOf(planted, motions[(int)Move.Hurry].Clip);
        HipsInClip?[] hips = [.. motions.Select((motion, move) =>
            IsOnFeet((Move)move) || (Move)move is Move.Flees or Move.LiesDownLeft or Move.LiesDownRight or Move.RisesLeft or Move.RisesRight or Move.GetsUp or Move.Sit or Move.SitsDown or Move.StandsUp or Move.Lie
                ? loaded.HipsIn(planted, motion.Clip)
                : null)];
        Level near = OpenLevel(loaded.Near, planted, run, hips);
        MotionBankBodyLevel farBank = loaded.Far ?? loaded.Near;
        bool sameJoints = SameJointLayout(loaded.Near.Joints.Span, farBank.Joints.Span);
        PlantedLegs farPlanted = sameJoints
            ? planted
            : PlantedLegs.Of(engine.Animation, farBank.Mesh, farBank.Rig.LeftLeg, farBank.Rig.RightLeg, motions[(int)Move.Stand].Clip, motions[(int)Move.Stroll].Clip);
        Stride farRun = sameJoints ? run : farPlanted.RunIn(engine.Animation, farBank.Mesh, motions[(int)Move.Hurry].Clip);
        HipsInClip?[] farHips = sameJoints
            ? hips
            : [.. motions.Select((motion, move) =>
                IsOnFeet((Move)move) || (Move)move is Move.Flees or Move.LiesDownLeft or Move.LiesDownRight or Move.RisesLeft or Move.RisesRight or Move.GetsUp or Move.Sit or Move.SitsDown or Move.StandsUp or Move.Lie
                    ? farPlanted.HipsIn(engine.Animation, farBank.Mesh, motion.Clip)
                    : null)];
        Level far = OpenLevel(farBank, farPlanted, farRun, farHips);
        float reachScale = string.Equals(table.Bank.Body(body).Frame, "tall-man", StringComparison.Ordinal) ? 1f : near.Right.Up / Task.Tall;
        kinds.Add(body, kind = new(near, far, walks, reachScale));
        return kind;
    }

    private static bool SameJointLayout(ReadOnlySpan<AnimationJointInfo> a, ReadOnlySpan<AnimationJointInfo> b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (!string.Equals(a[i].Id, b[i].Id, StringComparison.Ordinal)) return false;
        return true;
    }

    private Level OpenLevel(MotionBankBodyLevel bankLevel, PlantedLegs planted, Stride run, HipsInClip?[] hips)
    {
        RenderResource mesh = bankLevel.Mesh;
        MotionBankRigMap rig = bankLevel.Rig;
        Played[] played = new Played[motions.Length];
        for (int i = 0; i < motions.Length; i++)
        {
            if (!bankLevel.TryGetClip(motions[i].Clip, out MotionBankLoadedClip clip)) continue;
            played[i] = new(
                clip.ClipIndex,
                clip.DurationSeconds,
                motions[i].Goes ? Stride(mesh, motions[i].Clip, Vector3.UnitZ) : motions[i].GoesLeft ? Stride(mesh, motions[i].Clip, Vector3.UnitX) : 0);
        }

        ReadOnlySpan<AnimationJointInfo> joints = bankLevel.Joints.Span;
        uint pelvis = rig.Pelvis ?? AnimationJoints.IndexOf(joints, Ue5HumanoidRig.Pelvis);
        uint spine = rig.Spine01 ?? AnimationJoints.IndexOf(joints, Ue5HumanoidRig.Spine[0]);
        uint neck = rig.Neck01 ?? AnimationJoints.IndexOf(joints, Ue5HumanoidRig.Spine[5]);
        uint head = rig.Head ?? AnimationJoints.IndexOf(joints, Ue5HumanoidRig.Head);
        MotionBankArm rightArm = rig.RightArm ?? throw new InvalidDataException("Motion bank rig is missing right arm joints.");
        MotionBankArm leftArm = rig.LeftArm ?? throw new InvalidDataException("Motion bank rig is missing left arm joints.");

        uint[] arms = [AnimationJoints.IndexOf(joints, "clavicle_l"), AnimationJoints.IndexOf(joints, "clavicle_r")];
        List<AnimationJointWeight> weights = [];
        Part legs = AppendWeights(rig.LowerBodyWeights.Span);
        Part upper = AppendWeights(rig.UpperBodyWeights.Span);
        Part heads = AppendWeights(rig.HeadWeights.Span);
        Part afraid = PartOf(joint => arms.Any(arm => Under(joint, arm)) ? ArmsInFear : 1);
        uint palm = rightArm.Hand;
        Part fist = PartOf(joint => joint != palm && Under(joint, palm) ? 1 : 0);

        JointPose[] rest = engine.Animation.SampleModelJointPose(
            AnimationModelPoseSampleRequest.OfClip(mesh, "", 0, new(default, Quaternion.Identity, Vector3.One)),
            new JointPose[joints.Length]).ToArray();

        float thigh = Vector3.Distance(
            rest[(int)AnimationJoints.IndexOf(joints, rig.LeftLeg.Thigh)].Model.Translation,
            rest[(int)AnimationJoints.IndexOf(joints, rig.LeftLeg.Calf)].Model.Translation);

        ReadOnlySpan<JointPose> stands = engine.Animation.SampleModelJointPose(
            AnimationModelPoseSampleRequest.OfClip(mesh, motions[(int)Move.Stand].Clip, 0, new(default, Quaternion.Identity, Vector3.One)),
            new JointPose[joints.Length]).Span;
        Vector3 back = stands[(int)spine].Model.Translation
            - (stands[(int)AnimationJoints.IndexOf(joints, rig.LeftLeg.Thigh)].Model.Translation
               + stands[(int)AnimationJoints.IndexOf(joints, rig.RightLeg.Thigh)].Model.Translation) / 2;

        Arm BuildArm(in MotionBankArm arm, bool isRight) =>
            new(arm.Upper, arm.Lower, arm.Hand, arm.ReachLength, rest[(int)arm.Upper].Model.Translation.Y + arm.ReachLength, arm.HandFrame ?? Fist.Canonical(isRight));

        return new(
            mesh,
            bankLevel.Appearance,
            played,
            neck,
            head,
            spine,
            [.. weights],
            legs,
            upper,
            heads,
            afraid,
            fist,
            planted,
            run,
            hips,
            [LiesIn(Move.LiesDownLeft, 1), LiesIn(Move.LiesDownRight, 1), LiesIn(Move.RisesLeft, 0), LiesIn(Move.RisesRight, 0), LiesIn(Move.GetsUp, 0)],
            thigh,
            back,
            BuildArm(rightArm, isRight: true),
            BuildArm(leftArm, isRight: false),
            [.. rig.Twists],
            new JointPose[joints.Length],
            rig.Face);

        bool Under(uint joint, uint above)
        {
            AnimationJointInfo[] allJoints = bankLevel.Joints.ToArray();
            while (joint != above && joint != uint.MaxValue) joint = allJoints[joint].Parent;
            return joint == above;
        }

        Part AppendWeights(ReadOnlySpan<AnimationJointWeight> span)
        {
            uint start = (uint)weights.Count;
            for (int i = 0; i < span.Length; i++) weights.Add(span[i]);
            return new(start, (uint)span.Length);
        }

        Part PartOf(Func<uint, float> much)
        {
            uint start = (uint)weights.Count;
            for (uint joint = 0; joint < (uint)bankLevel.Joints.Length; joint++)
                if (much(joint) is > 0 and float share) weights.Add(new(joint, share));
            return new(start, (uint)weights.Count - start);
        }

        Lying LiesIn(Move move, float part)
        {
            ReadOnlySpan<JointPose> pose = engine.Animation.SampleModelJointPose(AnimationModelPoseSampleRequest.OfClip(mesh, motions[(int)move].Clip, part, new(default, Quaternion.Identity, Vector3.One))).Span;
            Vector3 torso = pose[(int)pelvis].Model.Translation - pose[(int)neck].Model.Translation;
            OfFeet<Vector3> at = hips[(int)move]!.At(part);
            return new((at.Left + at.Right) / 2, MathF.Atan2(torso.X, torso.Z));
        }
    }

    /// <summary>How far one goes in one turn of a walk, in metres: as far as the foot that is on the ground goes back under the body.</summary>
    private float Stride(RenderResource mesh, string clip, Vector3 way)
    {
        const int Looks = 48;
        AnimationJointInfo[] joints = engine.Animation.ReadJoints(mesh).ToArray();
        int left = Array.FindIndex(joints, joint => joint.Id == "ball_l"), right = Array.FindIndex(joints, joint => joint.Id == "ball_r");
        List<float> back = [];
        (Vector3 Left, Vector3 Right) before = default;
        for (int i = 0; i <= Looks; i++)
        {
            ReadOnlySpan<JointPose> pose = engine.Animation.SampleModelJointPose(AnimationModelPoseSampleRequest.OfClip(mesh, clip, i / (float)Looks, new(default, Quaternion.Identity, Vector3.One))).Span;
            (Vector3 Left, Vector3 Right) now = (pose[left].Model.Translation, pose[right].Model.Translation);
            if (i > 0) back.Add(now.Left.Y + before.Left.Y < now.Right.Y + before.Right.Y ? Vector3.Dot(before.Left - now.Left, way) : Vector3.Dot(before.Right - now.Right, way));
            before = now;
        }
        back.Sort();
        return back[Looks / 2] * Looks;
    }

    /// <summary>Where they are looked at from. Whoever is far from there has a plainer body.</summary>
    internal Vector3 SeenFrom { get; set; }

    /// <summary>The scene's origin has moved, and everybody with it by so much.</summary>
    internal void MoveOrigin(Vector3 by)
    {
        SeenFrom += by;
        foreach (One one in all.Values)
        {
            one.Feet += by;
            one.Stands = one.Stands with { Translation = one.Stands.Translation + by };
            one.Walks?.MoveOrigin(by);
        }
    }

    /// <summary>For a test: what moves somebody, once they were on a picture.</summary>
    internal AnimationInstance? MoverOf(ulong id) => all.TryGetValue(id, out One? one) ? one.Plays : null;

    /// <summary>For a test: where what somebody carries is in their right hand, and how it is turned there.</summary>
    internal Box HeldOf(ulong id) => new(all[id].Hauled, Vector3.One, default);
    internal Quaternion HeldTurned(ulong id) => Quaternion.Inverse(all[id].Right.Turned);

    /// <summary>For a test: how far the Engine was told to shut each eye of somebody, to open their mouth and to make it round, or null for a body without a face.</summary>
    internal (float Left, float Right, float Open, float Round)? FaceOf(ulong id) =>
        all[id] is { Level.Face: { HasBlinkAndSpeech: true } face } one ? one.Shapes.Length == 0 ? default((float, float, float, float)) : (one.Shapes[face.BlinkLeft], one.Shapes[face.BlinkRight], one.Shapes[face.MouthOpen], one.Shapes[face.MouthOh]) : null;

    /// <summary>Whoever was just shown speaks on this picture. Whoever is shown to talk does so anyway: this is for those whose hands are at something else.</summary>
    internal void Speaks(ulong id)
    {
        if (all.TryGetValue(id, out One? one) && one.IsShown) one.Speaks = true;
    }

    /// <summary>Whoever was just shown is afraid of something. When they run, one sees that they run away, and not after somebody.</summary>
    internal void Flees(ulong id)
    {
        if (all.TryGetValue(id, out One? one) && one.IsShown) one.Flees = true;
    }

    /// <summary>How much the arms of whoever flees do as they do in fear. That holds them quite still, so the other run is left to swing them a little.</summary>
    private const float ArmsInFear = .5f;

    /// <summary>For a test: how much of a run is to be seen on somebody, and how much of that is fear.</summary>
    internal (float Runs, float Fear) RunsOf(ulong id) => all[id] is { Walks: Steps steps } one ? (steps.Runs, one.Fear) : default;

    /// <summary>How far along somebody is in a move, from 0 to 1.</summary>
    internal float AlongOf(ulong id, Move move) => all.TryGetValue(id, out One? one) ? (float)one.Along[(int)move] : 0;

    /// <summary>For a test: where the feet of somebody are who is on them.</summary>
    internal Steps? StepsOf(ulong id) => all.TryGetValue(id, out One? one) && one.IsPlanted ? one.Walks : null;

    /// <summary>For a test: how high the arms of somebody reach.</summary>
    internal float ReachOf(ulong id) => all[id].Level!.Right.Up;

    /// <summary>How high the right wrist of somebody with this body reaches when standing upright, in metres, or null if they have no body.</summary>
    internal float? ReachOf(string who) => KindOf(who)?.Near.Right.Up;

    /// <summary>
    /// Arm-reach ratio of <paramref name="who"/> relative to the <c>tall-man</c> reference frame used to author Ring swing paths
    /// (<c>1f</c> for <c>tall-man</c> and for anyone without a body, proportionally smaller for shorter frames).
    /// </summary>
    internal float ReachScaleOf(string who) => KindOf(who)?.ReachScale ?? 1f;

    /// <summary>For a test: where the model of somebody was put who fights or is on their feet.</summary>
    internal Transform PlaceOf(ulong id) => all[id].Stands;

    /// <summary>Somebody is here now, for this picture only.</summary>
    /// <param name="id">Their own number among what the scene draws.</param>
    /// <param name="who">Their name, by which the table knows their body.</param>
    /// <param name="move">What they do. Whoever stands and gets further all the same is walking.</param>
    /// <param name="at">Where their feet are, or the middle of the top of the seat or bed for whoever sits or lies.</param>
    /// <param name="yaw">Which way they face, or for whoever lies, which way their feet point.</param>
    /// <param name="now">The world's time in seconds. While it stands still, so do they.</param>
    /// <param name="looks">Which way they look, if not where they face.</param>
    /// <param name="toGo">How far they still go before they stop, if the scene knows, in metres. Then their last steps are short ones.</param>
    /// <returns>False for somebody without a body in the table. The scene draws them in its own way.</returns>
    internal bool Show(ulong id, string who, Move move, Vector3 at, float yaw, double now, float? looks = null, float? toGo = null, float? into = null)
    {
        if (KindOf(who) is not { } kind) return false;
        One one = Known(id, who, move, at, now);
        if (IsOnFeet(move))
        {
            one.Into = into;
            // Whoever listens stands as they would, and only their head has to do with it.
            bool listens = move is Move.Listen or Move.Nod;
            Gestures(one, listens ? move : Move.Sit, now);
            Stands(one, kind, listens ? Move.Idle : move is Move.Walk or Move.Stroll or Move.Hurry ? Move.Stand : move, at, yaw, now, looks, toGo, default);
            return true;
        }
        LetsGoOfTheGround(one);
        if (one.Fights is not null) (one.Fights, one.Told) = (null, float.NaN);
        float seconds = MathF.Max(0, (float)(now - one.At)), went = Vector2.Distance(new(at.X, at.Z), new(one.Feet.X, one.Feet.Z));
        if (seconds > 0 || move != one.Does)
        {
            // Lying down and getting up have no motion yet, so they happen at once, and so does everything while the world stands still.
            Does(one, kind, move, seconds, went, seconds <= 0 || motions[(int)move].Laid is not null || one.Share[(int)Move.Lie] > 0);
            (one.Feet, one.At) = (at, now);
        }
        float aside = looks is float way ? MathF.IEEERemainder(way - yaw, MathF.Tau) : 0;
        one.Turned = Math.Clamp(aside, -Neck, Neck);
        yaw += aside - one.Turned;
        Level level = LevelOf(one, kind, at);
        world.Draw(id, level.Look, motions[(int)move].Laid is float above ? Laid(at, yaw, above) : new Transform(at - Vector3.UnitY * motions[(int)move].Seat, Upright(yaw), Vector3.One));
        return true;
    }

    /// <summary>Somebody with a seat is here now, for this picture only: they back up to it, sit down, sit there or get up again.</summary>
    /// <param name="seat">Where it is, and how far they have got with it.</param>
    /// <param name="feet">Where the game has them stand before it.</param>
    /// <param name="gestures">What they do with their hands while they sit, or <see cref="Move.Sit"/> for nothing.</param>
    internal bool Show(ulong id, string who, in Seated seat, Vector3 feet, double now, float? looks = null, Move gestures = Move.Sit)
    {
        if (KindOf(who) is not { } kind) return false;
        One one = Known(id, who, seat.Is.Stage == Settles.In ? Move.Sit : Move.Stand, feet, now);
        Gestures(one, seat.Is.Stage == Settles.In ? gestures : Move.Sit, now);
        Stands(one, kind, Move.Sit, feet, seat.Yaw, now, looks, null, seat);
        return true;
    }

    /// <summary>Somebody with a bed is here now, for this picture only: they step up to it, sit down on its edge, swing their legs in and lie down, sleep there or get up again.</summary>
    /// <param name="bed">Where it is, and how far they have got with it.</param>
    /// <param name="feet">Where the game has them stand beside it.</param>
    internal bool Show(ulong id, string who, in Bedded bed, Vector3 feet, double now)
    {
        if (KindOf(who) is not { } kind) return false;
        One one = Known(id, who, Move.Stand, feet, now);
        Gestures(one, Move.Sit, now);
        // A yaw counts the other way round than the model's own angle, and a model looks to +Z.
        Vector3 left = Vector3.Transform(Vector3.UnitX, Upright(bed.Yaw));
        bool onLeft = Vector3.Dot(feet - bed.At, left) > 0;
        (int down, int up) = onLeft ? ((int)Move.LiesDownLeft, (int)Move.RisesLeft) : ((int)Move.LiesDownRight, (int)Move.RisesRight);
        (Lying lies, Lying wakes) = (kind.Near.Lies[onLeft ? 0 : 1], kind.Near.Lies[onLeft ? 2 : 3]);
        if (bed.IsGround) ((down, up), lies, wakes) = (((int)Move.GetsUp, (int)Move.GetsUp), kind.Near.Lies[4], kind.Near.Lies[4]);
        // On the ground they lie where the motion has them, and stand where the game has their feet.
        Vector3 aside = bed.IsGround ? default : left * (onLeft ? SitsOut : -SitsOut);
        (Vector3 beside, float looks) = bed.IsGround ? (feet, bed.Yaw) : Beside(bed, lies, feet.Y);
        beside += aside;
        if (bed.Is.Stage == Settles.Out)
        {
            Stands(one, kind, Move.Stand, feet, looks, now, null, null, default, beside - feet);
            return true;
        }

        float seconds = MathF.Max(0, (float)(now - one.At)), into = bed.Is.Into;
        bool gets = bed.Is.Stage == Settles.GetsIn, rises = bed.Is.Stage == Settles.GetsOut;
        // They begin and end as somebody stands, and between the two motions they lie as in the one and then as in the other.
        float from = gets ? into * kind.Near.Moves[down].Lasts : rises ? (1 - into) * kind.Near.Moves[up].Lasts : float.MaxValue;
        // Their feet hold on to where they are for longer than the rest of them, since they still stand there while the back begins to bend.
        float stands = 1 - Eased(Math.Min(1, from / Turns)), held = 1 - Eased(Math.Min(1, from / LetsGo));
        float wake = bed.IsGround ? 1 : rises ? Eased(Math.Min(1, into * kind.Near.Moves[up].Lasts / Stirs)) : 0;
        Does(one, kind, Move.Stand, seconds, 0, false);
        Array.Clear(one.Share);
        (one.Share[(int)Move.Stand], one.Share[down], one.Share[up]) = (stands, (1 - stands) * (1 - wake), (1 - stands) * wake);
        (one.Along[down], one.Along[up]) = (gets ? into : 1, rises ? into : 0);

        Steps steps = one.Walks ??= new(kind.Walks, onFoot, kind.Near.Run);
        if (rises && !bed.IsGround)
        {
            (beside, looks) = Beside(bed, wakes, feet.Y);
            beside += aside;
        }
        if (!one.IsPlanted || rises && held <= 0)
        {
            steps.Appear(beside, looks);
            (one.IsPlanted, one.Off) = (true, beside - feet);
        }
        // Whoever begins to sit down may have come there with their last step.
        else if (held > 0)
        {
            Goes(one, beside - feet, BacksUp * seconds);
            steps.Step(feet + one.Off, looks, seconds, 0);
        }
        one.Held = held;
        Level level = LevelOf(one, kind, feet);
        Lying rest = Lying.Mix(lies, wakes, wake);
        (Vector3 at, float yaw) = bed.IsGround ? (feet, bed.Yaw) : Beside(bed, rest, feet.Y);
        // Every bed is as high as it is. The body comes to that height while its legs are off the floor.
        float high = gets ? Eased(Math.Clamp((into - SitsOnIt) / SwingsIn, 0, 1)) : rises ? 1 - Eased(Math.Clamp((into - SwingsOut) / SwingsIn, 0, 1)) : 1;
        // They sit on its edge, and get to its middle and away from there while their legs are up.
        at += aside * (gets ? 1 - Eased(Math.Clamp((into - MovesIn) / Moves, 0, 1)) : rises ? Eased(Math.Clamp((into - MovesOut) / Moves, 0, 1)) : 0);
        if (bed.IsGround) at.Y += float.Lerp(level.Planted.Hips.Left.Y - level.Hips[up]!.At(1).Left.Y, HipsAbove + .03f - rest.Hips.Y, high);
        else
        {
            // It carries them wherever they sit on it, however short their legs are.
            OfFeet<Vector3> hips = level.Hips[rises && wake > .5f ? up : down]!.At(rises ? into : gets ? into : 1);
            at.Y += MathF.Max((bed.At.Y + HipsAbove - feet.Y - rest.Hips.Y) * high, bed.At.Y + SitsAbove - feet.Y - MathF.Min(hips.Left.Y, hips.Right.Y));
        }
        one.Hips = HipsOf(one, level);
        Transform placed = new(Vector3.Lerp(at, steps.Feet, held), Upright(yaw + MathF.IEEERemainder(steps.Yaw - yaw, MathF.Tau) * held), Vector3.One);
        one.Stands = placed with { Translation = placed.Translation - Vector3.UnitY * (level.Planted.Lower(steps, placed, one.Hips) * held) };
        // Whoever sleeps has their eyes shut, and has them shut a little before that and after.
        one.Does = gets && into < FallsAsleep || rises && into > WakesUp ? Move.Stand : Move.Lie;
        (one.Feet, one.At, one.Fights, one.Right, one.Left, one.Out, one.Leans, one.Turned) = (feet, now, null, default, default, 0, 0, 0);
        if (bed.IsGround) one.Left = Props(one, level, rises ? into * Raising.Up : 0);
        else if (gets || rises)
        {
            ReadOnlySpan<JointPose> pose = Pose(level, (Move)(rises ? up : down), into);
            float top = bed.At.Y - one.Stands.Translation.Y, much = 1 - stands;
            if (rises) much *= wake;
            (one.Right, one.Left) = (OnTop(level.Right, pose, top, much), OnTop(level.Left, pose, top, much));
        }
        world.Draw(one.Id, level.Look, one.Stands);
        return true;
    }

    /// <summary>Whoever props themselves up on a bed has the arm on it and not in it. An arm that is over it anyway is left alone.</summary>
    /// <param name="top">How high the bed is, as the model has it.</param>
    /// <param name="much">How much of the pose is that of the motion.</param>
    private static Reaching OnTop(in Arm arm, ReadOnlySpan<JointPose> pose, float top, float much)
    {
        Transform hand = pose[(int)arm.Hand].Model;
        Vector3 elbow = pose[(int)arm.Lower].Model.Translation, shoulder = pose[(int)arm.Upper].Model.Translation;
        float deep = top + ArmAbove - MathF.Min(elbow.Y, hand.Translation.Y);
        if (deep <= 0 || much <= 0) return default;
        // The elbow goes out to the side as it comes up, for the upper arm stays as long as it is.
        Vector3 aside = (elbow - shoulder) with { Y = 0 };
        Vector3 points = elbow with { Y = MathF.Max(elbow.Y, top + ArmAbove) } + (aside.LengthSquared() > 1e-6f ? Vector3.Normalize(aside) * (2 * MathF.Max(0, top + ArmAbove - elbow.Y)) : default);
        return new(hand.Translation with { Y = MathF.Max(hand.Translation.Y, top + ArmAbove) }, hand.Rotation, much * Eased(MathF.Min(1, deep / (2 * ArmAbove))), points);
    }

    /// <summary>How far the elbow and the wrist of an arm are at least above the bed that it lies on, in metres.</summary>
    private const float ArmAbove = .03f;

    /// <summary>Whoever lies on the ground has the left hand beside them, and props themselves up on it to sit up. The motion has the elbow in the ground for that, so it is led out to the side, and the hand stays above it.</summary>
    private Reaching Props(One one, Level level, float seconds)
    {
        float much = 1 - Eased(Math.Clamp((seconds - 1.5f) / .4f, 0, 1)), floor = .05f + one.Feet.Y - one.Stands.Translation.Y;
        if (much <= 0) return default;
        Transform hand = Pose(level, Move.GetsUp, (float)one.Along[(int)Move.GetsUp])[(int)level.Left.Hand].Model;
        return new(hand.Translation with { Y = MathF.Max(floor, float.Lerp(floor, hand.Translation.Y, Eased(Math.Clamp(seconds / .4f, 0, 1)))) }, hand.Rotation, much, new(1.2f, .4f, -1.3f));
    }

    /// <summary>They get nearer to how far from where the game has them they are to be drawn.</summary>
    private static void Goes(One one, Vector3 off, float most)
    {
        float far = Vector3.Distance(one.Off, off);
        one.Off = far <= most ? off : one.Off + (off - one.Off) * (most / far);
    }

    /// <summary>Where the model stands for somebody to lie in the middle of a bed as they lie in a clip, and which way it looks.</summary>
    private static (Vector3 At, float Yaw) Beside(in Bedded bed, in Lying lies, float floor)
    {
        float yaw = bed.Yaw + lies.Feet;
        return ((bed.At - Vector3.Transform(lies.Hips, Upright(yaw))) with { Y = floor }, yaw);
    }

    /// <summary>How long it takes until somebody who lies there lies as they do who are about to get up, in seconds, and how far their hips are above what they lie on, in metres.</summary>
    private const float Stirs = .6f, HipsAbove = .1f;

    /// <summary>How much further out than they lie somebody sits on the edge, so that their legs are before the bed and not in it, in metres, and when they begin to move in and out and for how long.</summary>
    private const float SitsOut = .2f, MovesIn = .52f, MovesOut = .12f, Moves = .34f;

    /// <summary>How far the joints of the hips are at least above what one sits on, in metres.</summary>
    private const float SitsAbove = .06f;

    /// <summary>How long their feet hold on to the floor where they stood, when they begin to sit down on a bed and when they have got up from it, in seconds.</summary>
    private const float LetsGo = .6f;

    /// <summary>How far they are when they sit on the edge and their legs leave the floor, how long that takes, and how far they are on the way out when they begin to swing them out.</summary>
    private const float SitsOnIt = .45f, SwingsIn = .3f, SwingsOut = .25f;

    /// <summary>From when on their eyes are shut on the way in, and until when on the way out.</summary>
    private const float FallsAsleep = .9f, WakesUp = .12f;

    /// <summary>What they do at a place of work, for this picture only: they have their tools in their hands, and where those have to touch something the hands go there.</summary>
    /// <param name="first">The number under which the scene draws the first piece of a tool. The others follow, <see cref="Station.Most"/> of them in a hand and as many that lie there.</param>
    /// <param name="works">How far they are in it.</param>
    /// <param name="at">Where one stands while one works there.</param>
    /// <param name="yaw">Which way one faces there. They may have turned round to somebody.</param>
    internal void Works(ulong first, ulong id, Station station, in AtWork works, Vector3 at, float yaw, float ironHeat = 1f)
    {
        if (!all.TryGetValue(id, out One? one) || !one.IsShown || !one.IsPlanted) return;
        // Whoever gets in is about to begin.
        if (works.Stage == Settles.GetsIn) for (int i = 0; i < one.Busy.Length; i++) (one.Busy[i], one.Along[i]) = i == (int)station.First ? (1, 0) : (0, one.Along[i]);
        float turned = MathF.IEEERemainder(one.Walks!.Yaw - yaw, MathF.Tau);
        Hands hands = station.Hands(works, one.Level!.Right.Up, turned, one.Busy, one.Along);
        (one.Right, one.Left, one.Out, one.Leans) = (Reaches(hands.Right, one.Level.Right.HandFrame, 1), Reaches(hands.Left, one.Level.Left.HandFrame, 1), hands.Out, hands.Leans);
        // What they are at doesn't turn with them, and so their hands don't either for as long as they are on it.
        if (station.LetsGo && turned != 0)
        {
            Quaternion back = Quaternion.CreateFromAxisAngle(Vector3.UnitY, turned);
            one.Right = one.Right with { Wrist = Vector3.Transform(one.Right.Wrist, back), Turned = back * one.Right.Turned };
            one.Left = one.Left with { Wrist = Vector3.Transform(one.Left.Wrist, back), Turned = back * one.Left.Turned };
        }
        bool coolIron = station.IsAnvil;
        for (int t = 0; t < station.Tools.Length; t++)
        {
            Tool tool = station.Tools[t];
            if (one.Has[t] = station.Has(tool, works, turned, one.Busy, one.Along))
                for (int p = 0; p < tool.Parts.Length; p++)
                {
                    Box part = tool.Parts[p];
                    if (coolIron && t == 1 && p == 2) part = part with { Color = Station.IronColor(ironHeat), Shines = Station.IronShines(ironHeat) };
                    (Vector3 where, Quaternion turn) = Fist.Holds(tool.Right ? one.Level.Right.HandFrame : one.Level.Left.HandFrame, part.Centre);
                    world.Hang(first++, id, tool.Right ? "hand_r" : "hand_l", part with { Centre = where }, turn);
                }
            else first = Lies(first + Station.Most, tool, at, yaw, coolIron && t == 1 ? ironHeat : (float?)null) - Station.Most;
        }
    }

    /// <summary>What they carry, for this picture only: both hands are on it, and it is between them for as long as they have it.</summary>
    /// <param name="first">The number under which the scene draws the first piece of it.</param>
    internal void Hauls(ulong first, ulong id, Haulage what, in Hauling hauls)
    {
        if (!all.TryGetValue(id, out One? one) || !one.IsShown || !one.IsPlanted) return;
        float up = one.Level!.Right.Up;
        (Grip right, Grip left) = what.Hands(hauls, up);
        (one.Right, one.Left) = (Reaches(right, one.Level.Right.HandFrame, 1), Reaches(left, one.Level.Left.HandFrame, 1));
        if (!hauls.Has(what.Load)) return;
        // It hangs in the right hand, and the left one is led to where its other side is then.
        (Quaternion back, Vector3 at) = (Quaternion.Inverse(one.Right.Turned), Sees(what.Held(Haulage.Along(hauls), up)));
        one.Hauled = Vector3.Transform(at - one.Right.Wrist, back);
        foreach (Box part in what.Parts) world.Hang(first++, id, "hand_r", part with { Centre = Vector3.Transform(at + part.Centre - one.Right.Wrist, back) }, back);
    }

    /// <summary>What they have in their right hand or reach for, for this picture only. They may walk, stand or sit with it.</summary>
    /// <param name="first">The number under which the scene draws it.</param>
    internal void Handles(ulong first, ulong id, Present what, in Handles handles)
    {
        if (!all.TryGetValue(id, out One? one) || !one.IsShown || !one.IsPlanted) return;
        one.Right = Reaches(what.Hand(handles, one.Level!.Right.Up), one.Level.Right.HandFrame, 1);
        if (!handles.Has) return;
        (Vector3 where, Quaternion turn) = Fist.Holds(one.Level.Right.HandFrame, what.Part.Centre);
        world.Hang(first, id, "hand_r", what.Part with { Centre = where }, turn);
    }

    /// <summary>They pump, for this picture only, and have the bar in both hands for as long as they do and face it.</summary>
    /// <param name="high">How high the bar is.</param>
    /// <param name="yaw">Which way one faces who stands at it.</param>
    internal void Pumps(ulong id, float high, float yaw)
    {
        if (!all.TryGetValue(id, out One? one) || !one.IsShown || !one.IsPlanted) return;
        float much = Eased(one.Busy[(int)Move.Pumps]) * Station.Stays(MathF.IEEERemainder(one.Walks!.Yaw - yaw, MathF.Tau));
        (Grip right, Grip left) = Pumping.Hands(high);
        (one.Right, one.Left) = (Reaches(right with { Weight = much }, one.Level!.Right.HandFrame, 1), Reaches(left with { Weight = much }, one.Level.Left.HandFrame, 1));
    }

    /// <summary>They have a bucket in their right hand or throw water from it, for this picture only.</summary>
    /// <param name="first">The number under which the scene draws the first piece of it.</param>
    /// <param name="seconds">How long ago they began to throw, or null while they only carry it.</param>
    /// <param name="full">Whether there is water in it.</param>
    internal void Carries(ulong first, ulong id, float? seconds, bool full)
    {
        if (!all.TryGetValue(id, out One? one) || !one.IsShown || !one.IsPlanted) return;
        one.Grasps = true;
        (Grip right, Grip left, float tips) = Pail.Hands(seconds, one.Level!.Right.Up);
        (one.Right, one.Left) = (Reaches(right, one.Level.Right.HandFrame, 1), Reaches(left, one.Level.Left.HandFrame, 1));
        // It is where the right hand is, and tips as the left one has it.
        Quaternion back = Quaternion.Inverse(one.Right.Turned), turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, tips);
        Vector3 at = Sees(right.At);
        foreach (Box part in full ? Pail.Full : Pail.Empty) world.Hang(first++, id, "hand_r", part with { Centre = Vector3.Transform(at + Vector3.Transform(part.Centre, turn) - one.Right.Wrist, back) }, back * turn);
    }

    /// <summary>How long it takes until nothing is left of a blow that was broken off, in seconds.</summary>
    private const float BreaksOff = .15f;

    /// <summary>Clip duration in seconds for <paramref name="move"/> on a shown body (0 if unknown).</summary>
    internal float DurationOf(ulong id, Move move) => all.TryGetValue(id, out One? one) && one.Level is Level level ? level.Moves[(int)move].Lasts : 0f;

    /// <summary>Returns the anatomical hand frame of a shown body with zero allocations.</summary>
    internal bool TryGetHandFrame(ulong id, bool right, out MotionBankHandFrame frame)
    {
        if (all.TryGetValue(id, out One? one) && one.Level is Level level)
        {
            frame = (right ? level.Right : level.Left).HandFrame;
            return true;
        }
        frame = default;
        return false;
    }

    /// <summary>
    /// Overlays a <see cref="MotionSequence"/> hit-reaction clip (<see cref="Move.Flinch"/> or <see cref="Move.Stagger"/>)
    /// onto a shown body for this frame without allocating.
    /// </summary>
    internal void React(ulong id, Move move, in MotionFrame frame, float weight)
    {
        if (!all.TryGetValue(id, out One? one) || !one.IsShown || weight <= 0f) return;
        one.ReactionMove = move;
        one.ReactionFrame = frame;
        one.ReactionWeight = Math.Clamp(weight, 0f, 1f);
    }

    /// <summary>
    /// Returns the live animated instance, mesh, world transform, and right-hand joint info for a body that has been
    /// published at least once, ready to spawn a <see cref="HumanoidRagdoll"/> and drop a <see cref="HeldProp"/>.
    /// </summary>
    internal bool TryGetRagdollSource(
        ulong id,
        out AnimationInstance instance,
        out RenderResource mesh,
        out Transform stands,
        out MotionBankHandFrame rightHandFrame,
        out uint rightHandJoint)
    {
        if (all.TryGetValue(id, out One? one) && one.HasPublished && one.Plays is AnimationInstance plays && one.Level is Level level)
        {
            instance = plays;
            mesh = level.Mesh;
            stands = one.Stands;
            rightHandFrame = level.Right.HandFrame;
            rightHandJoint = level.Right.Hand;
            return true;
        }
        instance = null!;
        mesh = null!;
        stands = default;
        rightHandFrame = default;
        rightHandJoint = 0;
        return false;
    }

    /// <summary>For a test: what move this body was last shown performing, if any.</summary>
    internal Move? CurrentMoveOf(ulong id) => all.TryGetValue(id, out One? one) ? one.Does : null;

    /// <summary>
    /// Releases live ragdoll control on <paramref name="id"/> by disposing its <see cref="AnimationInstance"/> so the
    /// Engine creates a clean instance with no lingering ragdoll override when the actor stands back up.
    /// Call only after the corresponding <see cref="HumanoidRagdoll"/> has been disposed.
    /// </summary>
    internal void ReleaseRagdoll(ulong id)
    {
        if (!all.TryGetValue(id, out One? one)) return;
        one.Plays?.Dispose();
        one.Plays = null;
        one.HasPublished = false;
        one.IsRagdoll = false;
        one.IsPlanted = false;
        one.Told = float.NaN;
        one.Struck = null;
    }

    /// <summary>
    /// Keeps an already-published body visible under live <see cref="HumanoidRagdoll"/> control without overwriting its
    /// layers, IK pose, root transform, or LOD.
    /// </summary>
    internal bool ShowRagdoll(ulong id)
    {
        if (!all.TryGetValue(id, out One? one) || one.Plays is null || one.Level is null) return false;
        one.IsShown = true;
        one.IsRagdoll = true;
        world.Draw(one.Id, one.Level.Look, one.Stands);
        return true;
    }

    /// <summary>Poses a shown body's hands and arm IK for wielding <paramref name="weapon"/> without hanging box parts.</summary>
    internal bool PoseWield(ulong id, Weapon weapon, in Blowing? blow, bool inCombat = false)
    {
        if (!all.TryGetValue(id, out One? one) || !one.IsShown || !one.IsPlanted) return false;
        one.Grasps = weapon.Parts.Length > 0;
        float recoil = 1f - one.ReactionWeight * 0.85f;
        if (blow is not null)
        {
            one.Struck = (blow.Value, one.At);
            (Grip right, Grip left) = weapon.Hands(blow.Value, one.Level!.Right.Up, fromReady: inCombat);
            (one.Right, one.Left) = (
                Reaches(right with { Weight = right.Weight * recoil }, one.Level.Right.HandFrame, 1),
                Reaches(left with { Weight = left.Weight * recoil }, one.Level.Left.HandFrame, 1));
            return true;
        }
        if (inCombat)
        {
            (Grip readyRight, Grip readyLeft) = weapon.ReadyHands(one.Level!.Right.Up, one.At, one.Id);
            float readyShare = one.Share[(int)Move.Ready] + one.Share[(int)Move.Guards]
                + one.Share[(int)Move.StrikesAbove] + one.Share[(int)Move.StrikesRight]
                + one.Share[(int)Move.Stabs] + one.Share[(int)Move.Punches];
            float stanceWeight = Eased(Math.Clamp(readyShare, 0f, 1f)) * recoil;
            if (one.Struck is { } last && 1f - (float)(one.At - last.At) / BreaksOff is > 0f and <= 1f and float tail)
            {
                (Grip blowRight, Grip blowLeft) = weapon.Hands(last.Blow, one.Level.Right.Up, fromReady: true);
                float toReady = Eased(1f - tail);
                readyRight = Grip.Mix(blowRight, readyRight, toReady);
                readyLeft = Grip.Mix(blowLeft, readyLeft, toReady);
            }
            (one.Right, one.Left) = (
                Reaches(readyRight with { Weight = readyRight.Weight * stanceWeight }, one.Level.Right.HandFrame, 1),
                Reaches(readyLeft with { Weight = readyLeft.Weight * stanceWeight }, one.Level.Left.HandFrame, 1));
            return true;
        }
        // A blow that is broken off lets go of the hands over a moment, and one that is over has done so already.
        if (one.Struck is { } prev && 1 - (float)(one.At - prev.At) / BreaksOff is > 0 and <= 1 and float much)
        {
            float weightScale = much * recoil;
            (Grip right, Grip left) = weapon.Hands(prev.Blow, one.Level!.Right.Up);
            (one.Right, one.Left) = (
                Reaches(right with { Weight = right.Weight * weightScale }, one.Level.Right.HandFrame, 1),
                Reaches(left with { Weight = left.Weight * weightScale }, one.Level.Left.HandFrame, 1));
        }
        return true;
    }

    /// <summary>They have a weapon in their right hand, for this picture only, and strike with it. Else it goes along with whatever the hand does.</summary>
    /// <param name="first">The number under which the scene draws the first piece of it.</param>
    /// <param name="blow">The blow they are at.</param>
    internal void Wields(ulong first, ulong id, Weapon weapon, in Blowing? blow)
    {
        if (!PoseWield(id, weapon, blow)) return;
        One one = all[id];
        foreach (Box part in weapon.Parts)
        {
            (Vector3 where, Quaternion turn) = Fist.Holds(one.Level!.Right.HandFrame, part.Centre);
            world.Hang(first++, id, "hand_r", part with { Centre = where }, turn);
        }
    }

    /// <summary>One of them pulls the other up, and their right hands clasp half way between where both motions have them, or as near to that as both arms get. Both were just shown.</summary>
    /// <param name="seconds">How long ago they began.</param>
    internal void Clasp(ulong pulls, ulong rises, float seconds)
    {
        float much = Eased(Math.Clamp((seconds - Raising.Meet) / Raising.Reach + 1, 0, 1)) * (1 - Eased(Math.Clamp((seconds - Raising.LetGo) / Raising.Reach, 0, 1)));
        if (much <= 0 || !all.TryGetValue(pulls, out One? one) || !all.TryGetValue(rises, out One? other) || !one.IsShown || !other.IsShown) return;
        (Vector3 mine, Vector3 from) = HandOf(one, Move.PullsUp);
        (Vector3 theirs, Vector3 to) = HandOf(other, Move.GetsUp);
        Vector3 at = (mine + theirs) / 2;
        // Two arms' lengths from both shoulders are more than there is between them, so this comes to rest at once.
        for (int i = 0; i < 4; i++) at = Within(Within(at, from, one.Level!.Right.Long), to, other.Level!.Right.Long);
        Vector3 way = Vector3.Normalize((to - from) with { Y = 0 });
        one.Right = Clasps(one, way);
        other.Right = Clasps(other, -way);

        (Vector3 Hand, Vector3 Shoulder) HandOf(One who, Move does)
        {
            ReadOnlySpan<JointPose> pose = Pose(who.Level!, does, (float)who.Along[(int)does]);
            return (Of(who.Level!.Right.Hand, pose), Of(who.Level!.Right.Upper, pose));

            Vector3 Of(uint joint, ReadOnlySpan<JointPose> pose) => who.Stands.Translation + Vector3.Transform(pose[(int)joint].Model.Translation, who.Stands.Rotation);
        }

        static Vector3 Within(Vector3 at, Vector3 shoulder, float far) => Vector3.Distance(at, shoulder) is var off && off > far * .97f ? shoulder + (at - shoulder) * (far * .97f / off) : at;

        // The thumb is up and the fingers point to the other, and each has its palm on the other's.
        Reaching Clasps(One who, Vector3 ahead)
        {
            Quaternion back = Quaternion.Inverse(who.Stands.Rotation);
            Vector3 palm = new(-ahead.Z * Palm, 0, ahead.X * Palm);
            (Vector3 wrist, Quaternion turned) = Fist.Holding(who.Level!.Right.HandFrame, Vector3.Transform(at + palm - who.Stands.Translation, back), Vector3.UnitY, pointing: Vector3.Transform(ahead, back));
            return new(wrist, turned, much, Fist.Points(true, false, default));
        }
    }

    /// <summary>How far the middle of a hand is from the palm of another that it clasps, in metres.</summary>
    private const float Palm = .02f;

    /// <summary>What there is to work with at a place where nobody is.</summary>
    internal void Lies(ulong first, Station station, Vector3 at, float yaw, float ironHeat = 0f)
    {
        bool coolIron = station.IsAnvil;
        for (int t = 0; t < station.Tools.Length; t++)
            first = Lies(first, station.Tools[t], at, yaw, coolIron && t == 1 ? ironHeat : (float?)null);
    }

    private ulong Lies(ulong first, Tool tool, Vector3 at, float yaw, float? ironHeat = null)
    {
        for (int p = 0; p < tool.Parts.Length; p++)
        {
            Box part = tool.Parts[p];
            if (ironHeat is float heat && p == 2) part = part with { Color = Station.IronColor(heat), Shines = Station.IronShines(heat) };
            (Vector3 where, Quaternion turn) = Lies(tool, part, at, yaw);
            world.Draw(first++, part with { Centre = where }, turn);
        }
        return first;
    }

    /// <summary>Whether they have a tool of their place in their hand in this picture.</summary>
    internal bool Has(ulong id, Station station, Tool tool) => all.TryGetValue(id, out One? one) && one.Has[Array.IndexOf(station.Tools, tool)];

    /// <summary>Where a piece of a tool is while nobody has it in their hand.</summary>
    internal static (Vector3 Centre, Quaternion Turned) Lies(Tool tool, Box part, Vector3 at, float yaw)
    {
        MotionBankHandFrame canonical = Fist.Canonical(tool.Right);
        (Vector3 where, Quaternion turn) = Fist.Holds(canonical, part.Centre);
        Reaching hand = Reaches(tool.Lies, canonical, 1);
        Quaternion upright = Upright(yaw);
        return (at + Vector3.Transform(hand.Wrist + Vector3.Transform(where, hand.Turned), upright), upright * hand.Turned * turn);
    }

    /// <summary>The moves in which a foot that is on the ground stays there.</summary>
    private static bool IsOnFeet(Move move) => move is Move.Stand or Move.Walk or Move.Stroll or Move.Hurry or Move.Raise or Move.Ready or Move.Guards or Move.Idle or Move.Listen or Move.Nod or Move.Talk or Move.Gives or Move.Takes or Move.Wave or Move.Hammers or Move.Wipes or Move.Inspects or Move.Watches or Move.Chops or Move.Saws or Move.Lifts or Move.PullsUp or Move.Pumps or Move.ThrowsWater || Weapon.IsBlow(move);

    /// <summary>What they do with their head and hands over the move of the whole of them, or <see cref="Move.Sit"/> for nothing. One gesture ends before the next begins.</summary>
    private static void Gestures(One one, Move does, double now)
    {
        if (one.Gesture <= 0) one.Gestures = does;
        one.Gesture = Math.Clamp(one.Gesture + (does != Move.Sit && does == one.Gestures ? 1 : -1) * MathF.Max(0, (float)(now - one.At)) / Turns, 0, 1);
    }

    /// <summary>They are on their feet, or on a seat with their feet before it, and a foot that is on the ground stays there.</summary>
    private void Stands(One one, Kind kind, Move move, Vector3 at, float yaw, double now, float? looks, float? toGo, in Seated seat, Vector3 beside = default)
    {
        float seconds = MathF.Max(0, (float)(now - one.At)), went = Vector2.Distance(new(at.X, at.Z), new(one.Feet.X, one.Feet.Z));
        // From where they stand to right before the seat.
        bool sits = seat.Is.Stage != Settles.Out, first = !one.IsPlanted;
        Vector3 before = seat.At == default ? beside : (seat.At + Facing.Forward(seat.Yaw) * kind.Near.Thigh - at) with { Y = 0 };
        Goes(one, before, sits || first ? float.MaxValue : (before == default ? GoesOn : BacksUp) * seconds);

        // Whoever looks further round than a neck goes turns all of themselves. The head is there first, and the feet follow.
        float aside = looks is float way ? MathF.IEEERemainder(way - yaw, MathF.Tau) : 0, wants = sits ? yaw : yaw + aside - Math.Clamp(aside, -Neck, Neck);
        Steps steps = one.Walks ??= new(kind.Walks, onFoot, kind.Near.Run);
        if (first) steps.Appear(at + one.Off, wants);
        else steps.Step(at + one.Off, wants, seconds, toGo);
        one.IsPlanted = true;
        one.Turned = Math.Clamp(MathF.IEEERemainder((looks ?? yaw) - steps.Yaw, MathF.Tau), -Neck, Neck);

        float down = seat.Is.Stage switch { Settles.In => 1, Settles.GetsIn => Eased(seat.Is.Into), Settles.GetsOut => 1 - Eased(seat.Is.Into), _ => 0 };
        if (seconds > 0 || first || move != one.Does)
        {
            Does(one, kind, move == Move.Sit && !sits ? Move.Stand : move, seconds, went, seconds <= 0 || one.Share[(int)Move.Lie] > 0);
            one.Does = move;
        }
        if (one.Into is float into && move != Move.Sit) one.Along[(int)move] = into;
        if (move == Move.Sit)
        {
            // How far down they are is the seat's to say, and not how long ago they began.
            Array.Clear(one.Share);
            OnTheSeat(one, seat.Is, seconds);
        }
        (one.Feet, one.At, one.Fights, one.Right, one.Left, one.Out, one.Leans, one.Held) = (at, now, null, default, default, 0, 0, 1);
        (one.Along[(int)Move.Stroll], one.Along[(int)Move.Hurry], one.Along[(int)Move.Flees]) = (steps.Phase, steps.RunPhase, steps.RunPhase);
        // Whoever breaks into a run knows by then what they run from.
        float fear = one.Flees ? 1 : 0;
        one.Fear = steps.Runs <= 0 ? fear : one.Fear + Math.Clamp(fear - one.Fear, -seconds / Turns, seconds / Turns);
        one.Flees = false;
        Level level = LevelOf(one, kind, at);
        Vector3 stands = steps.Feet, sat = seat.At with { Y = seat.At.Y - SeatOf(one, level) };
        Transform placed = new(Vector3.Lerp(stands, sat, down), Upright(steps.Yaw), Vector3.One);
        one.Hips = HipsOf(one, level);
        one.Stands = placed with { Translation = placed.Translation - Vector3.UnitY * level.Planted.Lower(steps, placed, one.Hips) };
        world.Draw(one.Id, level.Look, one.Stands);
    }

    /// <summary>They stand, sit down, sit or get up. The motion between begins as they stand and ends as they sit, or the other way round.</summary>
    private static void OnTheSeat(One one, in Settled seat, float seconds)
    {
        if (seat.Stage is Settles.In or Settles.Out)
        {
            one.Share[(int)(seat.Stage == Settles.In ? Move.Sit : Move.Stand)] = 1;
            one.GetsUp = seat.Stage == Settles.In ? 1 : 0;
            return;
        }
        // Somebody may think better of it halfway, and then the one goes over into the other.
        bool up = seat.Stage == Settles.GetsOut;
        one.GetsUp = Math.Clamp(one.GetsUp + (up ? 1 : -1) * seconds / Turns, 0, 1);
        float lower = up ? 1 - seat.Into : seat.Into, sits = Eased(Math.Clamp((lower - NearlySits) / (1 - NearlySits), 0, 1)), stands = 1 - Eased(Math.Min(1, lower / StillStands)), between = 1 - sits - stands;
        (one.Share[(int)Move.Stand], one.Share[(int)Move.Sit]) = (stands, sits);
        (one.Share[(int)Move.SitsDown], one.Share[(int)Move.StandsUp]) = (between * (1 - one.GetsUp), between * one.GetsUp);
        (one.Along[(int)Move.SitsDown], one.Along[(int)Move.StandsUp]) = (lower, 1 - lower);
    }

    /// <summary>How high the seat is that they are drawn for. Each of the motions was made at a seat of its own, so all are measured by where the hips are at its lower end.</summary>
    private float SeatOf(One one, Level level)
    {
        float hips = level.Hips[(int)Move.Sit]!.At(0).Left.Y;
        return motions[(int)Move.Sit].Seat + one.Share[(int)Move.SitsDown] * (level.Hips[(int)Move.SitsDown]!.At(1).Left.Y - hips) + one.Share[(int)Move.StandsUp] * (level.Hips[(int)Move.StandsUp]!.At(0).Left.Y - hips);
    }

    /// <summary>How much of each move is to be seen goes over from what they did into what they do now.</summary>
    private void Does(One one, Kind kind, Move move, float seconds, float went, bool atOnce)
    {
        one.Does = move;
        // Nobody has much time to draw back or raise their guard.
        float turns = Weapon.IsBlow(move) || move is Move.Ready or Move.Guards ? TurnsInFight : Turns;
        for (int i = 0; i < motions.Length; i++)
        {
            Played plays = kind.Near.Moves[i];
            // What is done once begins at its beginning, and is held at its end.
            if (motions[i].Once) one.Along[i] = one.Share[i] <= 0 && !(one.Gesture > 0 && (int)one.Gestures == i) ? 0 : Math.Min(1, one.Along[i] + seconds / plays.Lasts);
            else one.Along[i] = (one.Along[i] + (plays.Stride > 0 ? went < Fastest * seconds ? went / plays.Stride : 0 : seconds / plays.Lasts)) % 1;
            float whole = i == (int)move ? 1 : 0;
            one.Share[i] = atOnce ? whole : one.Share[i] + Math.Clamp(whole - one.Share[i], -seconds / turns, seconds / turns);
            one.Busy[i] = atOnce ? whole : one.Busy[i] + Math.Clamp(whole - one.Busy[i], -seconds / Station.Reaches, seconds / Station.Reaches);
        }
    }

    /// <summary>Where their hips are in the model, by how much of each move is to be seen, as the layers have it.</summary>
    private OfFeet<Vector3> HipsOf(One one, Level level)
    {
        (OfFeet<Vector3> hips, float under) = (level.Planted.Hips, 0);
        for (int i = 0; i < motions.Length; i++)
            if (one.Share[i] > 0) hips = HipsInClip.Mix(hips, level.Hips[i]?.At((float)one.Along[i]) ?? hips, one.Share[i] / (under += one.Share[i]));
        hips = HipsInClip.Mix(hips, level.Hips[(int)Move.Stroll]!.At((float)one.Along[(int)Move.Stroll]), one.Walks!.Walks * one.Held);
        hips = HipsInClip.Mix(hips, level.Hips[(int)Move.Hurry]!.At((float)one.Along[(int)Move.Hurry]), one.Walks.Runs * one.Held);
        return HipsInClip.Mix(hips, level.Hips[(int)Move.Flees]!.At((float)one.Along[(int)Move.Flees]), one.Walks.Runs * one.Fear * one.Held);
    }

    private static float Eased(float part) => part * part * (3 - 2 * part);

    /// <summary>Nothing holds their feet from here on: they lie, run or fight.</summary>
    private static void LetsGoOfTheGround(One one)
    {
        if (!one.IsPlanted) return;
        // What the Engine was told of their legs has to be taken back with the next turn of the head.
        (one.IsPlanted, one.Off, one.Told) = (false, default, float.NaN);
    }

    /// <summary>Somebody who fights is here now, for this picture only. Everything about them is where the fight has it, and their hands are just where it says.</summary>
    /// <param name="yaw">Which way they face.</param>
    internal bool Show(ulong id, string who, in Fighting does, Vector3 at, float yaw, double now)
    {
        if (KindOf(who) is not { } kind) return false;
        One one = Known(id, who, does.Move, at, now);
        LetsGoOfTheGround(one);
        if (one.Fights is not null) (one.Fights, one.Told) = (null, float.NaN);
        float seconds = MathF.Max(0, (float)(now - one.At));
        if (seconds > 0 || does.Move != one.Does)
        {
            one.Does = does.Move;
            for (int i = 0; i < motions.Length; i++)
            {
                float whole = i == (int)does.Move ? 1 : 0;
                one.Share[i] = seconds <= 0 ? whole : one.Share[i] + Math.Clamp(whole - one.Share[i], -seconds / TurnsInFight, seconds / TurnsInFight);
                if (kind.Near.Moves[i] is { Stride: 0, Lasts: > 0 } plays && i != (int)does.Move) one.Along[i] = Turned(one.Along[i], motions[i].Steps ? seconds / plays.Lasts : 0);
            }
            // One that goes somewhere is as far along as they got.
            if (does.Into is null && !motions[(int)does.Move].Goes) one.Along[(int)does.Move] = Turned(one.Along[(int)does.Move], seconds / kind.Near.Moves[(int)does.Move].Lasts);
            Steps(one, kind.Near, at - one.Feet, yaw, seconds, motions[(int)does.Move].Steps, does.Large);
            (one.Feet, one.At) = (at, now);
        }
        if (does.Into is float into) one.Along[(int)does.Move] = into;
        one.Fights = does;
        Level level = LevelOf(one, kind, at);
        Quaternion turned = does.Tips * Upright(yaw);
        one.Stands = new(at + Vector3.Transform(Vector3.UnitZ * (Reaches(one, level, does) * does.Large), turned), turned, new(does.Large));
        world.Draw(id, level.Look, one.Stands);
        return true;
    }

    /// <summary>Settles where their wrists go, and returns how far the whole body has to come ahead for it, as the model has it.</summary>
    private float Reaches(One one, Level level, in Fighting does)
    {
        (one.Right, one.Left) = (Reaches(does.Right, level.Right.HandFrame, does.Large), Reaches(does.Left, level.Left.HandFrame, does.Large));
        if (one.Right.Weight <= 0 && one.Left.Weight <= 0) return 0;
        // Where the shoulders are now, while one move may still go over into another.
        (Vector3 right, Vector3 left, float all) = (default, default, 0);
        for (int i = 0; i < motions.Length; i++)
        {
            if (one.Share[i] <= 0) continue;
            ReadOnlySpan<JointPose> pose = Pose(level, (Move)i, (float)one.Along[i]);
            right += pose[(int)level.Right.Upper].Model.Translation * one.Share[i];
            left += pose[(int)level.Left.Upper].Model.Translation * one.Share[i];
            all += one.Share[i];
        }
        (right, left) = (right / all, left / all);
        // A little less than all of its length, for an arm is never quite straight.
        float comes = MathF.Max(does.Right.TooFar == TooFar.ComesAfter ? Lacks(one.Right, right, level.Right.Long * .99f) : 0, does.Left.TooFar == TooFar.ComesAfter ? Lacks(one.Left, left, level.Left.Long * .99f) : 0);
        Vector3 back = Vector3.UnitZ * comes;
        (one.Right, one.Left) = (one.Right with { Wrist = one.Right.Wrist - back }, one.Left with { Wrist = one.Left.Wrist - back });
        if (does.Right.TooFar == TooFar.LetsGo) one.Right = LetsGo(one.Right, right, level.Right.Long);
        if (does.Left.TooFar == TooFar.LetsGo) one.Left = LetsGo(one.Left, left, level.Left.Long);
        return comes;

        static float Lacks(in Reaching hand, Vector3 shoulder, float reach)
        {
            Vector3 to = hand.Wrist - shoulder;
            return hand.Weight <= 0 ? 0 : hand.Weight * MathF.Max(0, to.Z - MathF.Sqrt(MathF.Max(0, reach * reach - to.X * to.X - to.Y * to.Y)));
        }

        // It opens over the last few centimetres.
        static Reaching LetsGo(in Reaching hand, Vector3 shoulder, float reach) => hand with { Weight = hand.Weight * Math.Clamp((reach + .01f - Vector3.Distance(hand.Wrist, shoulder)) / .05f, 0, 1) };
    }

    private static Reaching Reaches(in Grip grip, in MotionBankHandFrame frame, float large)
    {
        if (grip.Weight <= 0 || grip.Along == default) return default;
        Vector3 elbow = Sees(grip.Elbow) / large;
        (Vector3 wrist, Quaternion turned) = Fist.Holding(frame, Sees(grip.At) / large, Sees(grip.Along), grip.ElbowUp, Sees(grip.Fingers), elbow);
        return new(wrist, turned, grip.Weight, Fist.Points(frame.IsRight, grip.ElbowUp, elbow));
    }

    /// <summary>The joints of a body in a move, in a place that the next question uses again.</summary>
    private ReadOnlySpan<JointPose> Pose(Level level, Move move, float into) =>
        engine.Animation.SampleModelJointPose(AnimationModelPoseSampleRequest.OfClip(level.Mesh, motions[(int)move].Clip, into, new(default, Quaternion.Identity, Vector3.One)), level.Room).Span;

    /// <summary>Their legs go as far ahead, back and to the side as they got.</summary>
    private static void Steps(One one, Level level, Vector3 went, float yaw, float seconds, bool walks, float large)
    {
        if (seconds <= 0) return;
        Vector3 forward = new(MathF.Sin(yaw), 0, -MathF.Cos(yaw));
        float ahead = Vector3.Dot(went, forward) / large, left = Vector3.Dot(went, new(forward.Z, 0, -forward.X)) / large, far = MathF.Sqrt(ahead * ahead + left * left), pace = far / seconds;
        one.Along[(int)Move.Walk] = Turned(one.Along[(int)Move.Walk], ahead / level.Moves[(int)Move.Walk].Stride);
        // Both runs go step for step, so that somebody can look back in the middle of one.
        one.Along[(int)Move.Run] = one.Along[(int)Move.RunsLooking] = Turned(one.Along[(int)Move.Run], ahead / level.Moves[(int)Move.Run].Stride);
        one.Along[(int)Move.Sidestep] = Turned(one.Along[(int)Move.Sidestep], left / level.Moves[(int)Move.Sidestep].Stride);
        float most = seconds / FallsIn, wants = walks ? Math.Clamp((pace - Slowest) / .5f, 0, 1) : 0;
        one.Steps += Math.Clamp(wants - one.Steps, -most, most);
        if (pace > Slowest) one.Aside += Math.Clamp(left * left / (far * far) - one.Aside, -most, most);
    }

    private static double Turned(double along, double by) => (along + by) % 1 is double now && now < 0 ? now + 1 : (along + by) % 1;

    /// <summary>
    /// Where a weapon is that goes with somebody's own motion and no longer with the fight, as when they fall. It is as they see it, and as long as nothing of it
    /// is loose, it is just what the fight has.
    /// </summary>
    /// <param name="loose">How much of it the motion has, from 0 to 1.</param>
    internal WeaponArm Loosely(string who, Move move, float into, in WeaponArm arm, float loose, float large, bool right = true)
    {
        if (loose <= 0 || KindOf(who) is not { } kind) return arm;
        Arm armOf = right ? kind.Near.Right : kind.Near.Left;
        Transform hand = Pose(kind.Near, move, into)[(int)armOf.Hand].Model;
        (Vector3 at, Vector3 along) = Fist.Held(armOf.HandFrame, hand.Translation, hand.Rotation);
        Vector3 blade = Vector3.Lerp(arm.Blade, Sees(along), loose);
        return new(Vector3.Lerp(arm.Hand, Sees(at) * large, loose), blade.LengthSquared() < 1e-6f ? arm.Blade : Vector3.Normalize(blade));
    }

    // A model looks to +Z, so what is to its right is at -X. Whoever fights has it at +X.
    private static Vector3 Sees(Vector3 at) => at with { X = -at.X };

    private Kind? KindOf(string who)
    {
        if (!known.TryGetValue(who, out Kind? kind)) known.Add(who, kind = table.BodyOf(who) is string body ? Open(body) : null);
        return kind;
    }

    private One Known(ulong id, string who, Move move, Vector3 at, double now)
    {
        if (all.TryGetValue(id, out One? one) && one.Who == who) return one;
        one?.Plays?.Dispose();
        all[id] = one = new(id, who, world.IdOf(id), motions.Length) { Feet = at, At = now, Does = move };
        // Nobody breathes in step with the others.
        for (int i = 0; i < motions.Length; i++) one.Along[i] = id * .37 % 1;
        one.Share[(int)move] = 1;
        return one;
    }

    /// <summary>The near or the far model for somebody, who is on this picture from now on.</summary>
    private Level LevelOf(One one, Kind kind, Vector3 at)
    {
        one.IsShown = true;
        Level level = Vector3.DistanceSquared(at, SeenFrom) > (one.Level == kind.Far ? NearAgain * NearAgain : Far * Far) ? kind.Far : kind.Near;
        if (level == one.Level) return level;
        // Another model is moved by a player of its own, which goes on where the one before it was.
        one.Plays?.Dispose();
        (one.Plays, one.Level, one.Told, one.Makes, one.HasPublished) = (null, level, float.NaN, default, false);
        return level;
    }

    /// <summary>How long somebody is, near enough to lay them in the middle of a bed.</summary>
    private const float Long = 1.7f;

    // A model looks to +Z, and a yaw of nothing to -Z.
    private static Quaternion Upright(float yaw) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI - yaw);

    /// <summary>On one's back, with the feet where the yaw points and the middle of the body where it is said.</summary>
    private static Transform Laid(Vector3 middle, float yaw, float above)
    {
        Vector3 feet = new(MathF.Sin(yaw), 0, -MathF.Cos(yaw));
        return new(middle + feet * (Long / 2) + Vector3.UnitY * above, Quaternion.Normalize(Upright(yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2)), Vector3.One);
    }

    /// <summary>They are on the picture now, and only then can they move. Whoever wasn't shown is let go.</summary>
    private void Play()
    {
        foreach ((ulong id, One one) in all)
        {
            if (!one.IsShown)
            {
                one.Plays?.Dispose();
                all.Remove(id);
                continue;
            }
            one.IsShown = false;
            if (one.IsRagdoll)
            {
                one.IsRagdoll = false;
                one.Grasps = false;
                one.ReactionWeight = 0f;
                one.Speaks = false;
                continue;
            }
            bool speaks = one.Speaks || one.Does == Move.Talk || one.Gestures == Move.Talk && one.Gesture > .5f;
            one.Speaks = false;
            one.Plays ??= engine.Animation.CreateInstance(new(one.Level!.Look, one.Thing));
            // The first of them lies at the bottom, and each of the others covers as much of it as is due to it.
            float under = 0;
            int many = 0;
            bool parts = false;
            for (int i = 0; i < motions.Length; i++)
                if (one.Share[i] > 0) Lay(i, one.Along[i], one.Share[i] / (under += one.Share[i]));
            if (one.Fights is { } does)
            {
                float aside = one.Steps * one.Aside;
                if (one.Steps > aside) Lay((int)Move.Walk, one.Along[(int)Move.Walk], (one.Steps - aside) / (1 - aside), one.Level!.Legs);
                if (aside > 0) Lay((int)Move.Sidestep, one.Along[(int)Move.Sidestep], aside, one.Level!.Legs);
                if (does.Jolt.Much > 0) Lay((int)Move.Flinch, does.Jolt.Into, does.Jolt.Much);
            }
            if (one.IsPlanted)
            {
                (float walks, float runs) = (one.Walks!.Walks * one.Held, one.Walks.Runs * one.Held);
                // Keep upper-body combat stance & swings intact while feet stride/sprint underneath.
                Part loco = one.Does is Move.Ready or Move.Guards || Weapon.IsBlow(one.Does) ? one.Level!.Legs : default;
                if (walks > 0) Lay((int)Move.Stroll, one.Along[(int)Move.Stroll], walks, loco);
                if (runs > 0) Lay((int)Move.Hurry, one.Along[(int)Move.Hurry], runs, loco);
                if (runs * one.Fear > 0) Lay((int)Move.Flees, one.Along[(int)Move.Flees], runs * one.Fear, one.Level!.Afraid);
                if (one.Gesture > 0) Lay((int)one.Gestures, one.Along[(int)one.Gestures], one.Gesture, one.Gestures is Move.Nod or Move.Listen ? one.Level!.Heads : one.Level!.Upper);
                if (one.ReactionWeight > 0f)
                    one.Layers[many++] = one.ReactionFrame.ToClipLayer(one.Level!.Moves[(int)one.ReactionMove].Clip, one.ReactionWeight);
                // Every blow has a fist, and so its beginning does for whoever only stands there with something in their hand.
                if (one.Grasps) Lay((int)Move.StrikesAbove, 0, 1, one.Level!.Fist);
            }
            one.Grasps = false;
            one.ReactionWeight = 0f;
            engine.Animation.SetLayers(new(one.Plays, one.Layers.AsMemory(0, many), parts ? one.Level!.Weights : default));
            one.HasPublished = true;
            if (one.Fights is null && one.Level!.Face.HasBlinkAndSpeech) Look(one, one.Level.Face, speaks);
            if (one.IsPlanted)
            {
                Plant(one);
                continue;
            }
            if (one.Fights is not null)
            {
                Hold(one);
                continue;
            }
            if (one.Turned == one.Told) continue;
            // The neck does some of it and the head the rest, about the body's own up axis. A model looks the other way than a yaw counts.
            one.Head[0] = Turn(one.Level!.Neck, one.Turned * .4f);
            one.Head[1] = Turn(one.Level.Head, one.Turned * .6f);
            engine.Animation.SetPose(new(one.Plays, ReadOnlyMemory<TwoBoneIk>.Empty, one.Head, one.Level.Twists));
            one.Told = one.Turned;

            void Lay(int move, double along, float much, Part part = default)
            {
                parts |= part.Many > 0;
                one.Layers[many++] = new(one.Level!.Moves[move].Clip, Time: (float)along, Normalized: true, Weight: much, Additive: false, ReferenceTime: 0, JointWeightsStart: part.Start, JointWeightsLen: part.Many);
            }
        }
    }

    /// <summary>Their eyes blink, or are shut while they lie there, and their mouth moves while they talk. From further away nobody sees it.</summary>
    private void Look(One one, in MotionBankFaceMorphs face, bool speaks)
    {
        if (Vector3.DistanceSquared(one.Feet, SeenFrom) > SeesFaces * SeesFaces) return;
        one.Face.Step(one.Id, one.At, one.Does == Move.Lie, speaks, (float)Math.Clamp(one.At - one.Faced, 0, 60));
        one.Faced = one.At;
        (float Shut, float Open, float Round) makes = (one.Face.Shut, one.Face.Open * Opens, one.Face.Round * Opens);
        if (makes == one.Makes) return;
        one.Makes = makes;
        if (one.Shapes.Length != face.Count) one.Shapes = new float[face.Count];
        (one.Shapes[face.BlinkLeft], one.Shapes[face.BlinkRight], one.Shapes[face.MouthOpen], one.Shapes[face.MouthOh]) = (makes.Shut, makes.Shut, makes.Open, makes.Round);
        engine.Animation.SetMorphWeights(new(one.Plays!, one.Shapes));
    }

    // From how far away faces are seen, in metres, and how far somebody who talks opens their mouth, against how far it goes.
    private const float SeesFaces = 12, Opens = .8f;

    /// <summary>Their legs go to where their feet are, and their head to where they look.</summary>
    private void Plant(One one)
    {
        Level level = one.Level!;
        level.Planted.Pose(one.Walks!, one.Stands, one.Hips, one.Held, one.Bends, one.Turns);
        (one.Turns[PlantedLegs.Turns], one.Turns[PlantedLegs.Turns + 1]) = (Turn(level.Neck, one.Turned * .4f), Turn(level.Head, one.Turned * .6f));
        if (one.Leans != 0)
        {
            // The Engine bends the arms first and turns the joints after that, and so the hands go along with the lean, though they stay turned as they are. They go to where it will take them to the right place from.
            (Vector3 about, Quaternion back) = ((one.Hips.Left + one.Hips.Right) / 2 + level.Back, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -one.Leans));
            (one.Right, one.Left) = (Before(one.Right), Before(one.Left));
            Reaching Before(in Reaching hand) => hand with { Wrist = about + Vector3.Transform(hand.Wrist - about, back) };
        }
        int many = Hands(one, one.Bends.AsSpan(PlantedLegs.Chains), one.Turns.AsSpan(PlantedLegs.Turns + 2));
        int turns = PlantedLegs.Turns + 2 + many;
        if (one.Out != 0)
        {
            one.Turns[turns++] = Turn(level.Right.Upper, one.Out);
            one.Turns[turns++] = Turn(level.Right.Hand, -one.Out, Vector3.UnitZ);
        }
        if (one.Leans != 0) one.Turns[turns++] = Turn(level.Spine, -one.Leans, Vector3.UnitX);
        engine.Animation.SetPose(new(one.Plays!, one.Bends.AsMemory(0, PlantedLegs.Chains + many), one.Turns.AsMemory(0, turns), level.Twists));
    }

    /// <summary>Their hands go to what they hold, and their arms after them.</summary>
    private void Hold(One one)
    {
        int many = Hands(one, one.Reach, one.Hands);
        engine.Animation.SetPose(new(one.Plays!, one.Reach.AsMemory(0, many), one.Hands.AsMemory(0, many), one.Level!.Twists));
    }

    /// <summary>What the Engine has to do for each hand that goes somewhere, and how many those are.</summary>
    private static int Hands(One one, Span<TwoBoneIk> reach, Span<JointOverride> hands)
    {
        int many = 0;
        foreach (bool right in (ReadOnlySpan<bool>)[true, false])
        {
            Reaching hand = right ? one.Right : one.Left;
            if (hand.Weight <= 0) continue;
            Arm arm = right ? one.Level!.Right : one.Level!.Left;
            reach[many] = new(arm.Upper, arm.Lower, arm.Hand, PoseSpace.Model, hand.Wrist, hand.Elbow, hand.Weight);
            hands[many] = JointOverride.Orient(arm.Hand, PoseSpace.Model, hand.Turned, hand.Weight);
            many++;
        }
        return many;
    }

    private static JointOverride Turn(uint joint, float far) => Turn(joint, far, Vector3.UnitY);

    private static JointOverride Turn(uint joint, float far, Vector3 about) => new(joint, PoseSpace.Model, Additive: true, OverrideRotation: true, Rotation: Quaternion.CreateFromAxisAngle(about, -far),
        OverrideTranslation: false, Translation: default, OverrideScale: false, Scale: 1, Weight: 1);

    public void Dispose()
    {
        if (isGone) return;
        isGone = true;
        world.Published -= Play;
        foreach (One one in all.Values) one.Plays?.Dispose();
        all.Clear();
        kinds.Clear();
        known.Clear();
        bank.Dispose();
    }
}
