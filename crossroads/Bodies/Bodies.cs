using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;

namespace Crossroads.Bodily;

/// <summary>
/// People with a real body, drawn into a scene of boxes. The game says each time who is where and what they do, and gives the time too: nobody
/// walks on while the world waits, and the feet go exactly as far as somebody really went.
/// </summary>
internal sealed class Bodies : IDisposable
{
    /// <summary>How long one move takes to go over into another, in seconds.</summary>
    private const float Turns = .25f;
    /// <summary>What counts as walking, in metres a second. Whoever is faster was put somewhere else.</summary>
    private const float Slowest = .1f, Fastest = 4;
    /// <summary>From how far off the plainer body does, in metres. Whoever has it keeps it until they are a little nearer, so that nobody changes to and fro.</summary>
    private const float Far = 18, NearAgain = 16;

    /// <summary>How far a head turns on its neck, in radians. Whoever looks further round turns all of themselves.</summary>
    private const float Neck = 1.2f;

    /// <summary>One of the bodies, as the Engine has it.</summary>
    private sealed record Kind(Level Near, Level Far);

    /// <summary>The same body with more or fewer triangles.</summary>
    private sealed record Level(RenderResource Mesh, Appearance Look, Played[] Moves, uint Neck, uint Head);

    /// <summary>A move as a body plays it.</summary>
    /// <param name="Lasts">In seconds.</param>
    /// <param name="Stride">How far it goes in that time, in metres, or nothing if it stays where it is.</param>
    private readonly record struct Played(uint Clip, float Lasts, float Stride);

    /// <summary>Somebody who is shown. How far along each move is, and how much of it is to be seen.</summary>
    private sealed class One(string who, ulong thing, int moves)
    {
        internal readonly double[] Along = new double[moves];
        internal readonly float[] Share = new float[moves];
        // Their own, because the Engine's AnimationLayerSet makes a new list at every picture.
        internal readonly AnimationClipLayer[] Layers = new AnimationClipLayer[moves];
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
        internal float Told { get; set; }
        internal JointOverride[] Head { get; } = new JointOverride[2];
        internal bool IsShown { get; set; }
    }

    private readonly IEngineContext engine;
    private readonly BoxWorld world;
    private readonly MoveTable table;
    private readonly Motion[] motions;
    private readonly Dictionary<string, Kind> kinds = [];
    private readonly Dictionary<string, RenderResource> packs = [];
    // Whom the table was asked for already.
    private readonly Dictionary<string, Kind?> known = [];
    private readonly Dictionary<ulong, One> all = [];

    internal Bodies(IEngineContext engine, BoxWorld world, MoveTable table)
    {
        (this.engine, this.world, this.table) = (engine, world, table);
        motions = [.. Enum.GetValues<Move>().Select(move => table[move])];
        world.Published += Play;
    }

    /// <summary>A body as the Engine has it, opened when somebody with it is first to be seen.</summary>
    private Kind Open(string body)
    {
        if (kinds.TryGetValue(body, out Kind? kind)) return kind;
        BodyFiles files = table.Bodies[body];
        if (!packs.TryGetValue(files.Motions, out RenderResource? pack))
        {
            using ContentReference clips = engine.Content.OpenReference(new(files.Motions));
            packs.Add(files.Motions, pack = engine.Animation.OpenAnimationClipPackFromContent(new(clips)));
        }
        kinds.Add(body, kind = new(Open(files.Model, pack), Open(files.Far, pack)));
        return kind;
    }

    private Level Open(string file, RenderResource pack)
    {
        using ContentReference model = engine.Content.OpenReference(new(file));
        RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(model));
        engine.Animation.AssociateAnimationClipPack(new(mesh, pack, "crossroads/Bodies/make-people.mjs", "MIT"));
        ReadOnlySpan<AnimationClipInfo> clips = engine.Animation.ReadClips(mesh).Span;
        Played[] played = new Played[motions.Length];
        for (int i = 0; i < motions.Length; i++)
        {
            uint clip = AnimationClips.IndexOf(clips, motions[i].Clip);
            float lasts = clips[(int)clip].DurationSeconds;
            played[i] = new(clip, lasts, motions[i].Goes ? Stride(mesh, motions[i].Clip) : 0);
        }
        ReadOnlySpan<AnimationJointInfo> joints = engine.Animation.ReadJoints(mesh).Span;
        return new(mesh, engine.Animation.CreateAnimatedMeshAppearance(new(mesh)), played, AnimationJoints.IndexOf(joints, "neck_01"), AnimationJoints.IndexOf(joints, "head"));
    }

    /// <summary>How far one goes in one turn of a walk, in metres: as far as the foot that is on the ground goes back under the body.</summary>
    private float Stride(RenderResource mesh, string clip)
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
            if (i > 0) back.Add(now.Left.Y + before.Left.Y < now.Right.Y + before.Right.Y ? before.Left.Z - now.Left.Z : before.Right.Z - now.Right.Z);
            before = now;
        }
        back.Sort();
        return back[Looks / 2] * Looks;
    }

    /// <summary>Where they are looked at from. Whoever is far from there has a plainer body.</summary>
    internal Vector3 SeenFrom { get; set; }

    /// <summary>For a test: what moves somebody, once they were on a picture.</summary>
    internal AnimationInstance? MoverOf(ulong id) => all.TryGetValue(id, out One? one) ? one.Plays : null;

    /// <summary>Somebody is here now, for this picture only.</summary>
    /// <param name="id">Their own number among what the scene draws.</param>
    /// <param name="who">Their name, by which the table knows their body.</param>
    /// <param name="move">What they do. Whoever stands and gets further all the same is walking.</param>
    /// <param name="at">Where their feet are, or the middle of the top of the seat or bed for whoever sits or lies.</param>
    /// <param name="yaw">Which way they face, or for whoever lies, which way their feet point.</param>
    /// <param name="now">The world's time in seconds. While it stands still, so do they.</param>
    /// <param name="looks">Which way they look, if not where they face.</param>
    /// <returns>False for somebody without a body in the table. The scene draws them in its own way.</returns>
    internal bool Show(ulong id, string who, Move move, Vector3 at, float yaw, double now, float? looks = null)
    {
        if (!known.TryGetValue(who, out Kind? kind)) known.Add(who, kind = table.BodyOf(who) is string body ? Open(body) : null);
        if (kind is null) return false;
        if (!all.TryGetValue(id, out One? one) || one.Who != who)
        {
            one?.Plays?.Dispose();
            all[id] = one = new(who, world.IdOf(id), motions.Length) { Feet = at, At = now, Does = move };
            // Nobody breathes in step with the others.
            for (int i = 0; i < motions.Length; i++) one.Along[i] = id * .37 % 1;
            one.Share[(int)move] = 1;
        }
        float seconds = MathF.Max(0, (float)(now - one.At)), went = Vector2.Distance(new(at.X, at.Z), new(one.Feet.X, one.Feet.Z));
        if (seconds > 0 || move != one.Does)
        {
            one.Does = move;
            if (seconds > 0 && move == Move.Stand && went / seconds is > Slowest and < Fastest) move = Move.Walk;
            // Lying down and getting up have no motion yet, so they happen at once, and so does everything while the world stands still.
            bool atOnce = seconds <= 0 || motions[(int)move].Laid is not null || one.Share[(int)Move.Lie] > 0;
            for (int i = 0; i < motions.Length; i++)
            {
                Played plays = kind.Near.Moves[i];
                one.Along[i] = (one.Along[i] + (plays.Stride > 0 ? went < Fastest * seconds ? went / plays.Stride : 0 : seconds / plays.Lasts)) % 1;
                float whole = i == (int)move ? 1 : 0;
                one.Share[i] = atOnce ? whole : one.Share[i] + Math.Clamp(whole - one.Share[i], -seconds / Turns, seconds / Turns);
            }
            (one.Feet, one.At) = (at, now);
        }
        float aside = looks is float way ? MathF.IEEERemainder(way - yaw, MathF.Tau) : 0;
        one.Turned = Math.Clamp(aside, -Neck, Neck);
        yaw += aside - one.Turned;
        one.IsShown = true;
        Level level = Vector3.DistanceSquared(at, SeenFrom) > (one.Level == kind.Far ? NearAgain * NearAgain : Far * Far) ? kind.Far : kind.Near;
        if (level != one.Level)
        {
            // Another model is moved by a player of its own, which goes on where the one before it was.
            one.Plays?.Dispose();
            (one.Plays, one.Level, one.Told) = (null, level, 0);
        }
        world.Draw(id, level.Look, motions[(int)move].Laid is float above ? Laid(at, yaw, above) : new Transform(at - Vector3.UnitY * motions[(int)move].Seat, Upright(yaw), Vector3.One));
        return true;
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
            one.Plays ??= engine.Animation.CreateInstance(new(one.Level!.Look, one.Thing));
            // The first of them lies at the bottom, and each of the others covers as much of it as is due to it.
            float under = 0;
            for (int i = 0; i < motions.Length; i++)
            {
                under += one.Share[i];
                one.Layers[i] = new(one.Level!.Moves[i].Clip, Time: (float)one.Along[i], Normalized: true, Weight: one.Share[i] > 0 ? one.Share[i] / under : 0, Additive: false, ReferenceTime: 0, JointWeightsStart: 0, JointWeightsLen: 0);
            }
            engine.Animation.SetLayers(new(one.Plays, one.Layers, ReadOnlyMemory<AnimationJointWeight>.Empty));
            if (one.Turned == one.Told) continue;
            // The neck does some of it and the head the rest, about the body's own up axis. A model looks the other way than a yaw counts.
            one.Head[0] = Turn(one.Level!.Neck, one.Turned * .4f);
            one.Head[1] = Turn(one.Level.Head, one.Turned * .6f);
            engine.Animation.SetPose(new(one.Plays, ReadOnlyMemory<TwoBoneIk>.Empty, one.Head, ReadOnlyMemory<JointTwist>.Empty));
            one.Told = one.Turned;
        }
    }

    private static JointOverride Turn(uint joint, float far) => new(joint, PoseSpace.Model, Additive: true, OverrideRotation: true, Rotation: Quaternion.CreateFromAxisAngle(Vector3.UnitY, -far),
        OverrideTranslation: false, Translation: default, OverrideScale: false, Scale: 1, Weight: 1);

    public void Dispose()
    {
        world.Published -= Play;
        foreach (One one in all.Values) one.Plays?.Dispose();
        all.Clear();
        foreach (Level level in kinds.Values.SelectMany(kind => (Level[])[kind.Near, kind.Far]))
        {
            level.Look.Dispose();
            level.Mesh.Dispose();
        }
        foreach (RenderResource pack in packs.Values) pack.Dispose();
    }
}
