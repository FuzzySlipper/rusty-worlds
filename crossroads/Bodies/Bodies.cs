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
    private readonly record struct Kind(RenderResource Mesh, Appearance Look, uint[] Clips);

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
    private readonly RenderResource pack;
    private readonly Motion[] motions;
    private readonly float[] lasts;
    private readonly Dictionary<string, Kind> kinds = [];
    private readonly Dictionary<ulong, One> all = [];

    internal Bodies(IEngineContext engine, BoxWorld world, MoveTable table)
    {
        (this.engine, this.world) = (engine, world);
        motions = [.. Enum.GetValues<Move>().Select(move => table[move])];
        lasts = new float[motions.Length];
        using (ContentReference file = engine.Content.OpenReference(new(table.Motions))) pack = engine.Animation.OpenAnimationClipPackFromContent(new(file));
        foreach ((string name, string path) in table.Bodies)
        {
            using ContentReference file = engine.Content.OpenReference(new(path));
            RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(file));
            engine.Animation.AssociateAnimationClipPackByJointNames(new(mesh, pack, "crossroads/Bodies/make-people.mjs", "MIT"));
            ReadOnlySpan<AnimationClipInfo> clips = engine.Animation.ReadClips(mesh).Span;
            uint[] indices = new uint[motions.Length];
            for (int i = 0; i < motions.Length; i++)
            {
                indices[i] = AnimationClips.IndexOf(clips, motions[i].Clip);
                lasts[i] = clips[(int)indices[i]].DurationSeconds;
            }
            kinds.Add(name, new(mesh, engine.Animation.CreateAnimatedMeshAppearance(new(mesh)), indices));
        }
        world.Published += Play;
    }

    /// <summary>The names of the bodies there are.</summary>
    internal IReadOnlyCollection<string> Names => kinds.Keys;

    /// <summary>Somebody is here now, for this picture only.</summary>
    /// <param name="id">Their own number among what the scene draws.</param>
    /// <param name="body">Which body they have.</param>
    /// <param name="move">What they do. Whoever stands and gets further all the same is walking.</param>
    /// <param name="at">Where their feet are, or the middle of the bed for whoever lies.</param>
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
                one.Along[i] = (one.Along[i] + (motions[i].Pace > 0 ? went < Fastest * seconds ? went / motions[i].Pace : 0 : seconds) / lasts[i]) % 1;
                float whole = i == (int)move ? 1 : 0;
                one.Share[i] = atOnce ? whole : one.Share[i] + Math.Clamp(whole - one.Share[i], -seconds / Turns, seconds / Turns);
            }
            (one.Feet, one.At) = (at, now);
        }
        one.IsShown = true;
        world.Draw(id, kind.Look, motions[(int)move].Laid is float above ? Laid(at, yaw, above) : new Transform(at, Upright(yaw), Vector3.One));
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
                one.Layers[i] = new(one.Kind.Clips[i], one.Share[i] > 0 ? one.Share[i] / under : 0, false, (float)one.Along[i], true, 0, 0, 0);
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
        }
        pack.Dispose();
    }
}
