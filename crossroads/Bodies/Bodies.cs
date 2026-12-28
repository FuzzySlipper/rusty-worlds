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

    /// <summary>One of the bodies, as the Engine has it.</summary>
    private readonly record struct Kind(RenderResource Mesh, RenderResource Pack, Appearance Look, Played[] Moves);

    /// <summary>A move as a body plays it.</summary>
    /// <param name="Lasts">In seconds.</param>
    /// <param name="Stride">How far it goes in that time, in metres, or nothing if it stays where it is.</param>
    private readonly record struct Played(uint Clip, float Lasts, float Stride);

    /// <summary>Somebody who is shown. How far along each move is, and how much of it is to be seen.</summary>
    private sealed class One(Kind kind, ulong thing, int moves)
    {
        internal readonly double[] Along = new double[moves];
        internal readonly float[] Share = new float[moves];
        // Their own, because the Engine's AnimationLayerSet makes a new list at every picture.
        internal readonly AnimationClipLayer[] Layers = new AnimationClipLayer[moves];
        internal Kind Kind => kind;
        internal ulong Thing => thing;
        internal AnimationInstance? Plays { get; set; }
        internal Vector3 Feet { get; set; }
        internal double At { get; set; }
        internal bool IsShown { get; set; }
    }

    private readonly IEngineContext engine;
    private readonly BoxWorld world;
    private readonly Motion[] motions;
    private readonly Dictionary<string, Kind> kinds = [];
    private readonly Dictionary<ulong, One> all = [];

    internal Bodies(IEngineContext engine, BoxWorld world, MoveTable table)
    {
        (this.engine, this.world) = (engine, world);
        motions = [.. Enum.GetValues<Move>().Select(move => table[move])];
        foreach ((string name, BodyFiles files) in table.Bodies) kinds.Add(name, Open(files));
        world.Published += Play;
    }

    private Kind Open(BodyFiles files)
    {
        using ContentReference model = engine.Content.OpenReference(new(files.Model)), clipsFile = engine.Content.OpenReference(new(files.Motions));
        RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(model)), pack = engine.Animation.OpenAnimationClipPackFromContent(new(clipsFile));
        engine.Animation.AssociateAnimationClipPack(new(mesh, pack, "crossroads/Bodies/make-people.mjs", "MIT"));
        ReadOnlySpan<AnimationClipInfo> clips = engine.Animation.ReadClips(mesh).Span;
        Played[] played = new Played[motions.Length];
        for (int i = 0; i < motions.Length; i++)
        {
            uint clip = AnimationClips.IndexOf(clips, motions[i].Clip);
            float lasts = clips[(int)clip].DurationSeconds;
            played[i] = new(clip, lasts, motions[i].Goes ? Stride(mesh, motions[i].Clip) : 0);
        }
        return new(mesh, pack, engine.Animation.CreateAnimatedMeshAppearance(new(mesh)), played);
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

    /// <summary>The names of the bodies there are.</summary>
    internal IReadOnlyCollection<string> Names => kinds.Keys;

    /// <summary>For a test: what moves somebody, once they were on a picture.</summary>
    internal AnimationInstance? MoverOf(ulong id) => all.TryGetValue(id, out One? one) ? one.Plays : null;

    /// <summary>Somebody is here now, for this picture only.</summary>
    /// <param name="id">Their own number among what the scene draws.</param>
    /// <param name="body">Which body they have.</param>
    /// <param name="move">What they do. Whoever stands and gets further all the same is walking.</param>
    /// <param name="at">Where their feet are, or the middle of the top of the seat or bed for whoever sits or lies.</param>
    /// <param name="yaw">Which way they face, or for whoever lies, which way their feet point.</param>
    /// <param name="now">The world's time in seconds. While it stands still, so do they.</param>
    internal void Show(ulong id, string body, Move move, Vector3 at, float yaw, double now)
    {
        Kind kind = kinds[body];
        if (!all.TryGetValue(id, out One? one))
        {
            all.Add(id, one = new(kind, world.IdOf(id), motions.Length) { Feet = at, At = now });
            // Nobody breathes in step with the others.
            for (int i = 0; i < motions.Length; i++) one.Along[i] = id * .37 % 1;
            one.Share[(int)move] = 1;
        }
        float seconds = (float)(now - one.At), went = Vector2.Distance(new(at.X, at.Z), new(one.Feet.X, one.Feet.Z));
        if (seconds > 0)
        {
            if (move == Move.Stand && went / seconds is > Slowest and < Fastest) move = Move.Walk;
            // Lying down and getting up have no motion yet, so they happen at once.
            bool atOnce = motions[(int)move].Laid is not null || one.Share[(int)Move.Lie] > 0;
            for (int i = 0; i < motions.Length; i++)
            {
                Played plays = kind.Moves[i];
                one.Along[i] = (one.Along[i] + (plays.Stride > 0 ? went < Fastest * seconds ? went / plays.Stride : 0 : seconds / plays.Lasts)) % 1;
                float whole = i == (int)move ? 1 : 0;
                one.Share[i] = atOnce ? whole : one.Share[i] + Math.Clamp(whole - one.Share[i], -seconds / Turns, seconds / Turns);
            }
            (one.Feet, one.At) = (at, now);
        }
        one.IsShown = true;
        world.Draw(id, kind.Look, motions[(int)move].Laid is float above ? Laid(at, yaw, above) : new Transform(at - Vector3.UnitY * motions[(int)move].Seat, Upright(yaw), Vector3.One));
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
            one.Plays ??= engine.Animation.CreateInstance(new(one.Kind.Look, one.Thing));
            // The first of them lies at the bottom, and each of the others covers as much of it as is due to it.
            float under = 0;
            for (int i = 0; i < motions.Length; i++)
            {
                under += one.Share[i];
                one.Layers[i] = new(one.Kind.Moves[i].Clip, Time: (float)one.Along[i], Normalized: true, Weight: one.Share[i] > 0 ? one.Share[i] / under : 0, Additive: false, ReferenceTime: 0, JointWeightsStart: 0, JointWeightsLen: 0);
            }
            engine.Animation.SetLayers(new(one.Plays, one.Layers, ReadOnlyMemory<AnimationJointWeight>.Empty));
        }
    }

    public void Dispose()
    {
        world.Published -= Play;
        foreach (One one in all.Values) one.Plays?.Dispose();
        all.Clear();
        foreach (Kind kind in kinds.Values)
        {
            kind.Look.Dispose();
            kind.Mesh.Dispose();
            kind.Pack.Dispose();
        }
    }
}
