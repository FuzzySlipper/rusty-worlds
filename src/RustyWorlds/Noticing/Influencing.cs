using System.Numerics;
using RustyWorlds.Between;
using RustyWorlds.Playing;

namespace RustyWorlds.Noticing;

/// <summary>
/// The influences that Worlds brings. Somebody who stands upright by day and walks past, 15 metres before the eyes of another, brings in 1 in each
/// second, and that is about enough. Each can be had by itself by a game that wants only some of them.
/// </summary>
public static class Influencing
{
    /// <summary>From how far off somebody walking by day is noticed in about a second, in metres.</summary>
    public const float ASecond = 15;

    /// <summary>What <see cref="Distance"/> is called. A sentence that says how far off it was can leave it out.</summary>
    public const string Far = "distance";

    // A person as they stand there.
    private const float Tall = 1.75f, Wide = .6f, Walks = 1.5f, Runs = 4.5f;

    // Straight ahead is as much as is in the player's picture, and the corner of the eye reaches a little behind the shoulder.
    private static readonly float Ahead = MathF.Cos(MathF.PI / 4), Beside = MathF.Cos(100 * MathF.PI / 180);

    /// <summary>All of them that go for a look: how far, which way they face, how large it is, how it moves, and how much light is on it.</summary>
    public static void Sight(in Watcher watcher, in Subject subject, float metres, Influences into)
    {
        ArgumentNullException.ThrowIfNull(into);
        Facing(watcher, subject, into);
        if (into.All == 0) return;
        Distance(metres, into);
        Size(subject, into);
        Moving(subject, into);
        Open(watcher, subject, into);
        into.Add("dark", subject.Light);
    }

    /// <summary>Twice as far off a thing covers a quarter of what it did.</summary>
    public static void Distance(float metres, Influences into) => into.Add(Far, ASecond * ASecond / MathF.Max(1, metres * metres));

    /// <summary>All of it straight ahead, a third in the corner of the eye, and nothing behind their back.</summary>
    public static void Facing(in Watcher watcher, in Subject subject, Influences into)
    {
        Vector3 way = (subject.Thing.Middle - watcher.From.Eyes) with { Y = 0 }, ahead = watcher.From.Forward with { Y = 0 };
        float lengths = way.Length() * ahead.Length();
        if (lengths < .0001f) return;
        float cosine = Vector3.Dot(way, ahead) / lengths;
        if (cosine < Beside) into.Add("behind their back", 0);
        else if (cosine < Ahead) into.Add("in the corner of the eye", 1 / 3f);
    }

    public static void Size(in Subject subject, Influences into)
    {
        into.Add("size", subject.Thing.Body.Height * subject.Thing.Body.Radius * 2 / (Tall * Wide));
        if (subject.Crouched) into.Add("crouched", .5f);
    }

    /// <summary>
    /// What lets somebody be seen from afar. Four times as much is twice as far: a sentry sees twice as far as somebody who has other things in mind,
    /// ten together are seen three times as far as one, a bare field makes it three times as far as a street, and the sky behind them six times.
    /// </summary>
    public static void Open(in Watcher watcher, in Subject subject, Influences into)
    {
        ArgumentNullException.ThrowIfNull(into);
        if (watcher.Keen) into.Add("on the lookout", 4);
        if (subject.Many > 1) into.Add("many", subject.Many);
        if (subject.Against != Backdrop.Much) into.Add(subject.Against == Backdrop.Sky ? "against the sky" : "in the open", subject.Against == Backdrop.Sky ? 36 : 9);
    }

    /// <summary>From how far off something is never noticed, however long somebody looks, when so much of it comes in at <see cref="ASecond"/>.</summary>
    public static float Never(float atASecond, in Taking by) => ASecond * MathF.Sqrt(atASecond / by.Fades);

    /// <summary>Half for somebody who keeps still, and three times as much for one who runs. A thing that nobody expects to move counts in full.</summary>
    public static void Moving(in Subject subject, Influences into)
    {
        if (subject.Thing.Kind != ThingKind.Someone) return;
        float speed = subject.Speed;
        into.Add(speed < .1f ? "still" : speed < Walks ? "slow" : "fast", speed < Walks ? .5f + .5f * speed / Walks : MathF.Min(4, 1 + 2 * (speed - Walks) / (Runs - Walks)));
    }
}

/// <summary>A lamp, a fire or a lantern in somebody's hand.</summary>
/// <param name="At">Where its flame is.</param>
/// <param name="Reach">How far it lights anything, in metres.</param>
/// <param name="Bright">How light it is close by. 1 is as light as day.</param>
public readonly record struct Lamp(Vector3 At, float Reach, float Bright = 1);

/// <summary>
/// How much light is on something: that of the sky or the room, and of every lamp that shines on it past the walls. It is the sum of the lamps and no
/// more, without what bounces off a wall.
/// </summary>
public static class Lamplight
{
    /// <param name="barriers">What stands in the way of the light, as it does in the way of a look.</param>
    /// <param name="at">Where it is asked, such as the middle of a body.</param>
    /// <param name="everywhere">How light it is there without any lamp: 1 by day, .1 at night.</param>
    /// <param name="lamps">The lamps that burn.</param>
    /// <returns>From 0 to 1.</returns>
    public static float On(Barriers barriers, Vector3 at, float everywhere, ReadOnlySpan<Lamp> lamps)
    {
        ArgumentNullException.ThrowIfNull(barriers);
        float light = everywhere;
        foreach (ref readonly Lamp lamp in lamps)
        {
            float far = Vector3.Distance(lamp.At, at);
            if (far >= lamp.Reach || light >= 1) continue;
            float left = 1 - far / lamp.Reach;
            // A lamp in somebody's hand is no further from them than their own arm, and isn't hidden from them.
            if (far > .6f && barriers.Stops(Reaching.Look, lamp.At, at)) continue;
            light += lamp.Bright * left * left;
        }
        return MathF.Min(1, light);
    }
}
