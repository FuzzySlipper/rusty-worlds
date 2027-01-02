using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Motion;
using RustyWorlds.Settling;
using RustyWorlds.Walking;

namespace Crossroads.Bodily;

/// <summary>Where the hands are at one moment of a move.</summary>
/// <param name="At">When that is, as a part of the move.</param>
internal readonly record struct Moment(float At, Grip Right, Grip Left = default);

/// <summary>
/// One thing that is done at a place of work, and where the hands have to be for what they hold to touch what is worked on. The motion has the rest. It was made without an anvil or a counter,
/// and by itself nobody's hand would meet one.
/// </summary>
/// <param name="Does">The move that shows it.</param>
internal sealed record Task(Move Does)
{
    /// <summary>
    /// Where the hands have to be, and when, in order. From one such moment to the next they go straight there if the two are close enough together that they couldn't leave the one and come to the
    /// other, and as the motion has it if they aren't. With one moment only and nothing to <see cref="Leaves"/> it is for all of the move.
    /// </summary>
    internal Moment[] Goes { get; init; } = [];

    /// <summary>For how much of the move a hand is on its way out of such a moment, and as long again on its way there. Nothing if it doesn't leave.</summary>
    internal float Leaves { get; init; }

    /// <summary>How far round the right hand goes from there once in the move, to the side and ahead, in metres. It begins and ends at its moment, and rests there for <see cref="Takes"/>, so that it can take something up.</summary>
    internal Vector2 Rounds { get; init; }

    /// <summary>For how much of the move it rests.</summary>
    internal const float Takes = .2f;

    /// <summary>How far the right arm is turned out to the side where it goes as the motion has it, in radians. Nobody had anything in their hand when the motion was made, and it goes by close to the head.</summary>
    internal float Out { get; init; }

    /// <summary>
    /// If it is a blow: how far along the move the hand is highest, and how far along their time at it they are by then. The motion comes down as slowly as it goes up, and a blow comes down fast and is
    /// at its fastest where it hits.
    /// </summary>
    internal (float Highest, float By)? Blow { get; init; }

    /// <summary>How far along the move is after so much of their time at it.</summary>
    internal float Along(float into) => Blow is not var (highest, by) ? into : into < by ? into / by * highest : highest + (into - by) / (1 - by) * (1 - highest);

    /// <summary>How far along their time at it they are when the move is so far along. It is <see cref="Along"/> the other way round.</summary>
    private float When(float along) => Blow is not var (highest, by) ? along : along < highest ? along / highest * by : by + (along - highest) / (1 - highest) * (1 - by);

    /// <summary>Those parts of their time at it in which both the place and the marks of the motion let them stop.</summary>
    /// <param name="own">What the place says, in their time.</param>
    /// <param name="marked">What the motion says, as parts of itself.</param>
    /// <param name="task">How it is done, or null if as the motion has it.</param>
    internal static Part[]? Stops(Part[]? own, Part[]? marked, Task? task)
    {
        if (marked is null) return own;
        if (task is not null) marked = [.. marked.Select(part => new Part(task.When(part.From), task.When(part.To)))];
        return own is null ? marked : [.. own.SelectMany(one => marked.Select(other => new Part(MathF.Max(one.From, other.From), MathF.Min(one.To, other.To)))).Where(part => part.From <= part.To)];
    }

    /// <summary>How far they lean ahead for their hands to get there, in radians.</summary>
    internal float Leans { get; init; }

    /// <summary>Where the left hand is all the time, if it is anywhere.</summary>
    internal Grip Keeps { get; init; }

    /// <summary>
    /// Whether the hands go through all their moments in one go, as with an axe that is swung. They rest only between two moments that are the same, and arrive at such a rest as fast as they came.
    /// </summary>
    internal bool Swings { get; init; }

    /// <summary>How high the hands of the man get for whom the moments of a swing are written down, in metres.</summary>
    internal const float Tall = 2.06f;

    /// <summary>How far down the handle from the right hand the left one is, in metres, where both hold the same thing.</summary>
    internal float Both { get; init; }

    /// <summary>The left hand where the right one holds something with it.</summary>
    internal static Grip Other(in Grip right, float down) => right with { At = right.At - right.Along * down, Fingers = right.Fingers with { X = -right.Fingers.X } };

    /// <summary>Where the hands go.</summary>
    /// <param name="into">How far along the move is.</param>
    /// <param name="up">How high their hands get.</param>
    internal Hands At(float into, float up)
    {
        if (Goes.Length == 0) return new(default, Keeps, 0, Leans);
        if (Swings)
        {
            Grip right = Swung(into);
            // Whoever is small swings lower, and still hits the same spot.
            Vector3 hits = Goes[0].Right.At;
            right = right with { At = hits + (right.At - hits) * ((up - hits.Y) / (Tall - hits.Y)) };
            return new(right, Both > 0 ? Other(right, Both) : Keeps, 0, Leans);
        }
        // The moment before this one and the one after it. The first comes again after the last.
        (Moment last, Moment next, float since, float until) = (Goes[^1], Goes[0], into + 1 - Goes[^1].At, Goes[0].At - into);
        foreach (Moment one in Goes)
            if (one.At <= into) (last, since) = (one, into - one.At);
        for (int i = Goes.Length - 1; i >= 0; i--)
            if (Goes[i].At > into) (next, until) = (Goes[i], Goes[i].At - into);
        if (until <= 0) until++;
        float round = MathF.Max(0, (into - Takes) / (1 - Takes)) * MathF.Tau;
        Vector3 off = new(Rounds.X * MathF.Sin(round), 0, Rounds.Y * (1 - MathF.Cos(round)));
        if (Leaves <= 0) return new(last.Right with { At = last.Right.At + off }, Keeps, 0, Leans);
        if (since + until <= 2 * Leaves)
        {
            float far = Eased(since / (since + until));
            return new(Grip.Mix(last.Right, next.Right, far), Keeps.Weight > 0 ? Keeps : Grip.Mix(last.Left, next.Left, far), 0, Leans);
        }
        (Moment near, float free) = since < until ? (last, Eased(since / Leaves)) : (next, Blow is null ? Eased(until / Leaves) : 1 - MathF.Pow(1 - Math.Clamp(until / Leaves, 0, 1), 2));
        return new(near.Right with { Weight = near.Right.Weight * (1 - free) }, Keeps.Weight > 0 ? Keeps : near.Left with { Weight = near.Left.Weight * (1 - free) }, Out * free, Leans);
    }

    /// <summary>Where the right hand is on its way through all moments. The way is a curve that has the hand go on at each of them as it came.</summary>
    private Grip Swung(float into)
    {
        int from = Goes.Length - 1;
        while (from > 0 && Goes[from].At > into) from--;
        (Moment last, Moment next) = (Goes[from], Goes[(from + 1) % Goes.Length]);
        float lasts = Until(from), far = Math.Clamp((into - last.At) / lasts, 0, 1);
        if (last.Right == next.Right) return last.Right;
        (Vector3 At, Vector3 Along, Vector3 Fingers) goes = Speed(from, arrives: false), comes = Speed((from + 1) % Goes.Length, arrives: true);
        return next.Right with
        {
            At = Curve(last.Right.At, goes.At * lasts, next.Right.At, comes.At * lasts, far),
            Along = Vector3.Normalize(Curve(last.Right.Along, goes.Along * lasts, next.Right.Along, comes.Along * lasts, far)),
            Fingers = Curve(last.Right.Fingers, goes.Fingers * lasts, next.Right.Fingers, comes.Fingers * lasts, far),
        };

        static Vector3 Curve(Vector3 a, Vector3 goes, Vector3 b, Vector3 comes, float t) =>
            a * ((1 + 2 * t) * (1 - t) * (1 - t)) + goes * (t * (1 - t) * (1 - t)) + b * (t * t * (3 - 2 * t)) + comes * (t * t * (t - 1));
    }

    // How long it is from a moment to the next one.
    private float Until(int from) => from + 1 < Goes.Length ? Goes[from + 1].At - Goes[from].At : Goes[0].At + 1 - Goes[from].At;

    // How fast the hand goes at a moment. Out of a rest it starts from nothing.
    private (Vector3 At, Vector3 Along, Vector3 Fingers) Speed(int at, bool arrives)
    {
        int before = (at + Goes.Length - 1) % Goes.Length, after = (at + 1) % Goes.Length;
        if (Goes[before].Right == Goes[at].Right) return default;
        if (Goes[after].Right == Goes[at].Right) after = arrives ? at : after;
        float takes = Until(before) + (after == at ? 0 : Until(at));
        (Grip a, Grip b) = (Goes[before].Right, Goes[after].Right);
        return ((b.At - a.At) / takes, (b.Along - a.Along) / takes, (b.Fingers - a.Fingers) / takes);
    }

    internal static float Eased(float far) => (far = Math.Clamp(far, 0, 1)) * far * (3 - 2 * far);
}

/// <summary>Where both hands go, how far the right arm is turned out, and how far they lean ahead.</summary>
internal readonly record struct Hands(Grip Right, Grip Left, float Out, float Leans);

/// <summary>Something one works with.</summary>
/// <param name="Right">Whether it belongs in the right hand.</param>
/// <param name="Parts">What it is made of, as its handle has it (<see cref="Fist.Holds"/>).</param>
internal sealed record Tool(bool Right, params Box[] Parts)
{
    /// <summary>In which move they have it in their hand, and from when to when, as parts of the move. Null for something they have in it for as long as they are at their place.</summary>
    internal (Move Does, float From, float To)? Held { get; init; }

    /// <summary>The hand that puts it down is here. It lies there until it is taken up again.</summary>
    internal Grip Lies { get; init; }
}

/// <summary>A place of work: what is done there by turns, and with what.</summary>
/// <param name="Work">What they do by turns. Each number is a <see cref="Move"/>.</param>
/// <param name="Tools">What there is to work with.</param>
/// <param name="Tasks">How each move of it is done. One that isn't here is done as the motion has it.</param>
internal sealed record Station(Work Work, Tool[] Tools, params Task[] Tasks)
{
    /// <summary>What stands there to work on where no house has it, as whoever works there sees it: X is to their right, and Z ahead of them.</summary>
    internal Box[] Stands { get; init; } = [];

    /// <summary>What stands there, in the world.</summary>
    /// <param name="spot">Where one stands who works there, <paramref name="yaw"/> and which way one faces.</param>
    internal IEnumerable<Box> StandsAt(Vector3 spot, float yaw) =>
        Stands.Select(box => box with { Centre = spot + Facing.Forward(yaw) * (box.Centre.Z + Closer) + Facing.Forward(yaw + MathF.PI / 2) * box.Centre.X + Vector3.UnitY * box.Centre.Y, Turned = -yaw });

    /// <summary>How many pieces everything at one place may have, in the hands and out of them.</summary>
    internal const int Most = 10;

    /// <summary>For which part of the way out they put down what they have in their hands.</summary>
    private const float Down = .55f;

    /// <summary>How long hands take from one task to another, in seconds.</summary>
    internal const float Reaches = .48f;

    /// <summary>How high the hands go over the edge of whatever they stand at, from one task to another.</summary>
    private float Over { get; init; } = .12f;

    /// <summary>How much further ahead one works than where one comes to, in metres. Nobody walks as close to a counter as they stand at it.</summary>
    internal float Closer { get; init; }

    /// <summary>How far somebody is in their place, from 0 to 1.</summary>
    internal static float IsIn(in AtWork works)
    {
        float far = works.Stage switch { Settles.GetsIn => works.Into, Settles.In => 1, Settles.GetsOut => 1 - works.Into, _ => 0 };
        return far * far * (3 - 2 * far);
    }

    /// <summary>Where somebody is who gets into their place, is in it or gets out of it.</summary>
    /// <param name="spot">Where one comes to, <paramref name="yaw"/> and which way one faces there.</param>
    internal Vector3 Feet(in AtWork works, Vector3 spot, float yaw) => spot + Facing.Forward(yaw) * (Closer * IsIn(works));

    /// <summary>Where both hands are while they stand there and do none of it, so that nothing they hold is inside of something.</summary>
    private (Grip Right, Grip Left) Waits { get; init; }

    /// <summary>The same place where nobody stops at a time at which what is written down in the motion bank says they have to go on. It has a say about each frame's own clips.</summary>
    /// <param name="clip">The name of the motion that shows a move.</param>
    internal Station Within(IEnumerable<MotionBankFrame> frames, Func<Move, string> clip) =>
        Within(frames.Select<MotionBankFrame, Func<Move, Part[]?>>(frame => move => frame.TryGetClip(clip(move), out MotionBankClip? meta) ? meta.Stops : null));

    /// <summary>The same place intersected with one or more per-move interrupt-window stop tables.</summary>
    internal Station Within(IEnumerable<Func<Move, Part[]?>> stopsByMove) => this with
    {
        Work = Work with
        {
            Does = new([.. Work.Does.Pieces.Select(piece => piece with
            {
                Stops = stopsByMove.Select(of => of((Move)piece.Does)).Aggregate(piece.Stops, (own, marked) => Task.Stops(own, marked, TaskOf((Move)piece.Does))),
            })]),
        },
    };

    /// <summary>Whether they have something in their hands all the time, and so put it down where it lies before they go.</summary>
    internal bool HasTheirHandsFull => begins is not null;

    /// <summary>How far they lean ahead then, in radians.</summary>
    private float WaitsLeaning { get; init; }

    /// <summary>What they begin with, as whoever has just come does.</summary>
    internal Move First { get; } = FirstOf(Work);

    /// <summary>Which move shows what they do and how far along it is, or null while they do nothing of it. Whoever takes up their tools or puts them down stands as they do when they begin.</summary>
    internal (Move Does, float Into)? Shows(in AtWork works) => works.Stage switch
    {
        Settles.In when !works.Pauses => ((Move)works.Does, TaskOf((Move)works.Does)?.Along(works.Into) ?? works.Into),
        Settles.GetsIn => (First, 0),
        Settles.GetsOut when works.Into < Down && begins is not null => (First, 0),
        _ => null,
    };

    // What they begin with if they have something in their hands all the time, and so have to take it up and put it down again.
    private readonly Task? begins = Tools.Any(tool => tool.Held is null) ? Array.Find(Tasks, task => task.Does == FirstOf(Work)) : null;

    private Task? TaskOf(Move does)
    {
        foreach (Task one in Tasks) if (one.Does == does) return one;
        return null;
    }

    private static Move FirstOf(Work work) => (Move)work.Does.Pieces.MaxBy(one => one.Often).Does;

    /// <summary>
    /// Whether the hands stay on what they are at while one turns a little, and let go of it when one turns away. A saw then stays in its cut. Nobody lets go of a hammer: that goes along with them.
    /// </summary>
    internal bool LetsGo { get; init; }

    // From when to when the hands leave it as one turns away, in radians.
    private const float Holds = .35f, Left = .7f;

    /// <summary>How much of a hand stays on what it is at when somebody has turned away from it so far, from 0 to 1.</summary>
    internal static float Stays(float turned) => 1 - Math.Clamp((MathF.Abs(turned) - Holds) / (Left - Holds), 0, 1);

    /// <summary>Where the hands go.</summary>
    /// <param name="works">What they are at. Whoever gets in has their hands go to what they begin with, and whoever gets out puts down what they have in them first.</param>
    /// <param name="up">How high their hands get.</param>
    /// <param name="turned">How far they have turned away from it, in radians.</param>
    /// <param name="share">How much of each move is to be seen in them, from 0 to 1.</param>
    /// <param name="along">How far along each move is.</param>
    internal Hands Hands(in AtWork works, float up, float turned, ReadOnlySpan<float> share, ReadOnlySpan<double> along)
    {
        float rest = 1, between = 1;
        foreach (Task task in Tasks) rest -= share[(int)task.Does];
        (Hands all, float under) = (new(Waits.Right, Waits.Left, 0, WaitsLeaning), MathF.Max(0, rest));
        foreach (Task task in Tasks)
        {
            float much = share[(int)task.Does];
            if (much <= 0) continue;
            Hands its = task.At((float)along[(int)task.Does], up);
            float part = much / (under += much), far = part * part * (3 - 2 * part);
            // The deeper lean comes first and goes last. Else a hand would leave what it is on while they straighten up or bend.
            float leans = its.Leans < all.Leans ? part * part : 1 - (1 - part) * (1 - part);
            all = new(Grip.Mix(all.Right, its.Right, far), Grip.Mix(all.Left, its.Left, far), all.Out + (its.Out - all.Out) * far, all.Leans + (its.Leans - all.Leans) * leans);
            between = MathF.Min(between, MathF.Abs(2 * far - 1));
        }
        Vector3 over = Vector3.UnitY * (Over * (1 - between * between));
        all = all with { Right = all.Right with { At = all.Right.At + over }, Left = all.Left with { At = all.Left.At + over } };
        float isIn = IsIn(works);
        if (works.Stage == Settles.GetsOut && begins is not null)
        {
            Hands lies = begins.At(0, up);
            float far = Task.Eased(works.Into / Down);
            all = new(Grip.Mix(all.Right, lies.Right, far), Grip.Mix(all.Left, lies.Left, far), all.Out + (lies.Out - all.Out) * far, all.Leans);
            isIn = 1 - Task.Eased((works.Into - Down) / (1 - Down));
        }
        if (LetsGo) isIn *= Stays(turned);
        return new(all.Right with { Weight = all.Right.Weight * isIn }, all.Left with { Weight = all.Left.Weight * isIn }, all.Out * isIn, all.Leans * isIn);
    }

    /// <summary>Whether they have a tool in their hand.</summary>
    /// <param name="turned">How far they have turned away from their place, in radians.</param>
    internal bool Has(Tool tool, in AtWork works, float turned, ReadOnlySpan<float> share, ReadOnlySpan<double> along) =>
        tool.Held is not { } held ? !(LetsGo && MathF.Abs(turned) > Holds) && (works.Stage == Settles.In || works.Stage == Settles.GetsOut && works.Into < Down) : works.Stage == Settles.In && share[(int)held.Does] > .98f && along[(int)held.Does] >= held.From && along[(int)held.Does] <= held.To;

    private static readonly Color Iron = Color.FromSrgb(.27f, .28f, .31f), Ash = Color.FromSrgb(.55f, .41f, .26f), Glows = Color.FromSrgb(.95f, .42f, .12f), Linen = Color.FromSrgb(.72f, .67f, .56f),
        Clay = Color.FromSrgb(.62f, .36f, .24f);

    /// <summary>Discrete quantization steps for cooling iron so BoxWorld caches at most 16 materials with 0 B/frame.</summary>
    internal const int IronHeatSteps = 16;

    private static readonly Color[] ironHeatPalette = BuildIronHeatPalette();

    private static Color[] BuildIronHeatPalette()
    {
        Color dullRed = Color.FromSrgb(.48f, .14f, .10f), cherry = Color.FromSrgb(.84f, .25f, .09f);
        Color[] palette = new Color[IronHeatSteps];
        for (int i = 0; i < IronHeatSteps; i++)
        {
            float t = i / (float)(IronHeatSteps - 1);
            palette[i] = t < .35f ? LerpColor(Iron, dullRed, t / .35f)
                : t < .70f ? LerpColor(dullRed, cherry, (t - .35f) / .35f)
                : LerpColor(cherry, Glows, (t - .70f) / .30f);
        }
        return palette;

        static Color LerpColor(Color a, Color b, float t) =>
            new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, 1);
    }

    /// <summary>Quantized iron bar colour from cold dark iron (0) through dull/cherry red to glowing orange (1).</summary>
    internal static Color IronColor(float heat)
    {
        int index = Math.Clamp((int)MathF.Round(heat * (IronHeatSteps - 1)), 0, IronHeatSteps - 1);
        return ironHeatPalette[index];
    }

    /// <summary>Whether the iron is still hot enough to emit self-lit glow.</summary>
    internal static bool IronShines(float heat) => heat > .25f;

    internal bool IsAnvil => ReferenceEquals(this, smithy);
    internal bool IsChopping => ReferenceEquals(this, block);

    // The face of the anvil is 80 cm high and as far ahead of the smith. The hammer lies on the iron at the beginning and at the end of a blow, and only there can one stop.
    private static readonly Vector3 OnTheAnvil = new(0, .815f, .64f), Handle = Vector3.Normalize(new(-.55f, -.12f, .84f)), Tongs = Vector3.Normalize(new(.55f, 0, .84f));
    private static readonly Grip hammers = new(OnTheAnvil + new Vector3(0, .09f, 0) - Handle * .27f, Handle, Fingers: -Vector3.UnitY), holds = new(OnTheAnvil + new Vector3(0, .008f, 0) - Tongs * .38f, Tongs);
    private static readonly Station anvil = new(
        new(new(new Piece((int)Move.Hammers, 1.2f, Often: 3, Least: 5, Most: 9) { Stops = [new(0, .06f), new(.94f, 1)] }, new Piece((int)Move.Idle, 2.6f)), new(.6f, 1)),
        [
            new(true, new(new(.11f, 0, 0), new(.34f, .032f, .026f), Ash), new(new(.27f, 0, 0), new(.05f, .13f, .05f), Iron)) { Lies = hammers },
            new(false, new(new(.13f, .012f, 0), new(.36f, .014f, .014f), Iron), new(new(.13f, -.012f, 0), new(.36f, .014f, .014f), Iron), new(new(.38f, 0, 0), new(.18f, .03f, .02f), Glows) { Shines = true }) { Lies = holds },
        ],
        new Task(Move.Hammers)
        {
            Goes = [new(0, hammers)], Leaves = .3f, Out = .6f, Keeps = holds, Blow = (.62f, .73f),
        })
    {
        Waits = (new(new(.31f, .8f, .08f), Vector3.Normalize(new(.3f, -.3f, .9f))), new(new(-.2f, 1, .34f), Vector3.Normalize(new(.35f, .35f, .87f)))),
    };

    private static readonly Station counter = Counter(1), bar = Counter(1.1f);
    private static readonly Station watch = new(new(new(new Piece((int)Move.Watches, 5.667f, Often: 2, Most: 3), new Piece((int)Move.Idle, 2.6f))), []);

    /// <summary>Behind a counter one wipes it, and looks over what one sells.</summary>
    /// <param name="high">How high its top is. Its edge is half a metre ahead of whoever comes there, and they go closer.</param>
    private static Station Counter(float high)
    {
        // Whoever does nothing has their hands on the wood.
        Grip right = new(new(.19f, high + .03f, .38f), Vector3.Normalize(new(-1, 0, .3f)), Fingers: new(.3f, 0, 1)), left = new(new(-.23f, high + .03f, .38f), Vector3.Normalize(new(1, 0, .3f)), Fingers: new(-.3f, 0, 1));
        // They look at it from all sides, with the right hand at its neck and the left at its foot.
        static Moment Looks(float when, Vector3 at, Vector3 up) => new(when, new(at, Vector3.Normalize(up), Fingers: new(-.7f, 0, .7f)), new(at - Vector3.Normalize(up) * .07f, Vector3.Normalize(up), Fingers: new(.7f, 0, .7f)));
        // A flat hand has its thumb to the left and its fingers ahead, and a jug is held with the thumb up.
        Grip wipes = new(new(.04f, high + .025f, .41f), -Vector3.UnitX, Fingers: Vector3.UnitZ), takes = new(new(.32f, high + .096f, .42f), Vector3.UnitY, Fingers: new(-.5f, 0, .85f));
        return new(
            new(new(new Piece((int)Move.Wipes, 2.6f, Often: 2, Most: 3) { Stops = [new(0, Task.Takes), new(1, 1)] }, new Piece((int)Move.Inspects, 2.8f, Often: 1.5f) { Stops = [new(0, .05f), new(.97f, 1)] }, new Piece((int)Move.Idle, 2.6f)), new(.5f, .5f)),
            [
                new(true, new Box(new(0, .01f, .016f), new(.16f, .2f, .018f), Linen)) { Held = (Move.Wipes, Task.Takes * .9f, 1), Lies = wipes },
                new(true, new Box(new(0, .02f, 0), new(.19f, .1f, .1f), Clay), new Box(new(.115f, .02f, 0), new(.04f, .06f, .06f), Clay)) { Held = (Move.Inspects, Takes, Puts), Lies = takes },
            ],
            new Task(Move.Wipes) { Goes = [new(0, wipes)], Rounds = new(.16f, .05f), Keeps = left, Leans = .45f - (high - 1) },
            new Task(Move.Inspects) { Goes = [new(0, right, left), new(Takes, takes, left), Looks(.44f, new(.05f, 1.27f, .36f), new(0, 1, .1f)), Looks(.6f, new(.07f, 1.28f, .35f), new(-.45f, .85f, .2f)), new(Puts, takes, left), new(1, right, left)], Leaves = .2f })
        { Closer = Closest, Over = .1f, LetsGo = true, Waits = (right, left) };
    }

    // A log stands on the block, and the edge of the axe goes into the end of it.
    private const float LogHigh = .74f, LogAhead = .93f;
    private static readonly Color Bark = Color.FromSrgb(.34f, .27f, .20f), Cut = Color.FromSrgb(.76f, .61f, .40f), Oak = Color.FromSrgb(.42f, .30f, .19f);
    // How far up the handle the head is from the right hand, and how far its edge is from the middle of the handle.
    private const float Head = .42f, Edge = .12f, Bites = .03f, Apart = .2f;
    private static readonly Vector3 struck = Vector3.Normalize(new(0, -.1f, 1));
    private static readonly Grip strikes = Axe(new Vector3(0, LogHigh - Bites, LogAhead) - struck * Head + Vector3.Normalize(new(0, 1, .1f)) * Edge, struck);
    private static readonly Station chopping = new(
        new(new(new Piece((int)Move.Chops, 2.8f, Often: 3, Least: 3, Most: 6) { Stops = [new(0, .4f), new(1, 1)] }, new Piece((int)Move.Idle, 2.6f)), new(.8f, 1)),
        [
            new(true, new(new(.08f, 0, 0), new(.78f, .036f, .028f), Ash), new(new(Head, Edge / 2 - .02f, 0), new(.07f, Edge, .045f), Iron), new(new(Head, Edge - .02f, 0), new(.1f, .04f, .018f), Iron)) { Lies = strikes },
        ],
        new Task(Move.Chops)
        {
            Swings = true, Both = Apart, Blow = (.75f, .78f),
            Goes =
            [
                new(0, strikes), new(.42f, strikes),
                new(.58f, Axe(new(.04f, 1.4f, .54f), new(.1f, .95f, .3f))),
                new(.75f, Axe(new(.03f, 1.9f, .26f), new(.05f, .3f, -.95f))),
                new(.86f, Axe(new(.03f, 1.72f, .46f), new(.03f, .9f, -.45f))),
                new(.94f, Axe(new(.01f, 1.22f, .56f), new(0, .8f, .6f))),
            ],
        })
    {
        WaitsLeaning = .12f, Over = .07f, Waits = (Axe(new(.12f, .93f, .34f), new(.76f, .22f, .56f)), Task.Other(Axe(new(.12f, .93f, .34f), new(.76f, .22f, .56f)), Apart)),
        // The chopping block stands statically; the log on top is drawn dynamically so it splits into two halves when the axe strikes.
        Stands = [new(new(0, .22f, LogAhead), new(.46f, .44f, .46f), Bark)],
    };

    /// <summary>
    /// Writes the log on the chopping block (whole when <paramref name="split"/> is 0, or split into two outward-leaning
    /// halves as the axe drives through it). Allocates 0 bytes.
    /// </summary>
    internal static int WriteChopLog(Vector3 spot, float yaw, float split, Span<(Box Box, Quaternion Turn)> into)
    {
        Vector3 ahead = Facing.Forward(yaw), right = Facing.Forward(yaw + MathF.PI / 2);
        const float blockTop = .44f, logHeight = LogHigh - blockTop;
        Quaternion upright = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw);
        Vector3 blockCenter = spot + ahead * LogAhead;

        if (split <= .01f)
        {
            into[0] = (new Box(blockCenter + Vector3.UnitY * (blockTop + logHeight / 2), new(.22f, logHeight, .22f), Cut), upright);
            return 1;
        }

        float s = Math.Clamp(split, 0f, 1f);
        float halfWide = .102f;
        float spread = .056f + .085f * s;
        float tilt = .40f * s;
        // Pivot halves slightly outward on the block top so neither half sinks into the block.
        float lift = MathF.Sin(tilt) * (halfWide * .5f) + (MathF.Cos(tilt) - 1f) * (logHeight * .5f);
        Vector3 baseCenter = blockCenter + Vector3.UnitY * (blockTop + logHeight / 2 + MathF.Max(0f, lift));

        Quaternion leftTurn = upright * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, tilt);
        Quaternion rightTurn = upright * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -tilt);
        into[0] = (new Box(baseCenter - right * spread, new(halfWide, logHeight, .22f), Cut), leftTurn);
        into[1] = (new Box(baseCenter + right * spread, new(halfWide, logHeight, .22f), Cut), rightTurn);
        return 2;
    }

    /// <summary>How far split the chopping log is for a given woodcutter work state (0 = fresh whole log, 1 = split halves).</summary>
    internal static float ChopSplitOf(in AtWork works)
    {
        if (works.Stage != Settles.In || works.Pauses || (Move)works.Does != Move.Chops) return 0f;
        // Move.Chops lands the blow as Into wraps 1 -> 0 and rests in the cut through 0.42; reset to a fresh log as the axe rises.
        if (works.Into >= .44f) return 0f;
        return Math.Clamp(.25f + works.Into / .10f * .75f, .25f, 1f);
    }

    // Tending a bean bed (including between crate hauls at beans -20): leaning gently to inspect and tend the plants.
    private static readonly Grip tendRight = new(new(.16f, .86f, .46f), Vector3.Normalize(new(-.3f, -.35f, .9f)), Fingers: new(0, -1, .3f)),
        tendLeft = new(new(-.16f, .86f, .46f), Vector3.Normalize(new(.3f, -.35f, .9f)), Fingers: new(0, -1, .3f));
    private static readonly Station tending = new(
        new(new(new Piece((int)Move.Inspects, 2.8f, Often: 2, Most: 3) { Stops = [new(0, .1f), new(.9f, 1)] }, new Piece((int)Move.Wipes, 2.6f, Often: 1.5f, Most: 2) { Stops = [new(0, .1f), new(.9f, 1)] }, new Piece((int)Move.Idle, 2.6f)), new(.35f, .35f)),
        [],
        new Task(Move.Inspects) { Goes = [new(0, tendRight, tendLeft), new(.5f, tendRight with { At = new(.06f, .98f, .42f) }, tendLeft with { At = new(-.10f, .94f, .44f) })], Leaves = .25f, Leans = .2f },
        new Task(Move.Wipes) { Goes = [new(0, tendRight)], Rounds = new(.14f, .05f), Keeps = tendLeft, Leans = .22f })
    { Closer = .18f, Over = .06f, LetsGo = true, Waits = (tendRight, tendLeft) };

    /// <summary>An axe in the right hand. Its edge is on the side that is down when the handle goes ahead.</summary>
    private static Grip Axe(Vector3 at, Vector3 along)
    {
        along = Vector3.Normalize(along);
        // The edge goes round with the handle, about the axis from the left to the right.
        return new(at, along, Fingers: Vector3.Normalize(Vector3.Cross(Vector3.UnitX, along)));
    }

    // Whoever saws pushes the saw ahead over the log and pulls it back, along its teeth.
    private const float TrestleHigh = .82f, LogThick = .17f, SawAhead = .5f, SawRight = .15f, Stroke = .2f;
    private static readonly Vector3 teeth = Vector3.Normalize(new(0, -.35f, 1)), behind = new(.35f, 1, -.6f);
    private static readonly Grip pushes = Saw(new(SawRight, TrestleHigh + .095f, .33f)), pulls = Saw(new Vector3(SawRight, TrestleHigh + .095f, .33f) - teeth * Stroke), holdsWood = new(new(-.17f, TrestleHigh + .03f, .46f), Vector3.Normalize(new(1, 0, .3f)), Fingers: new(-.3f, 0, 1));
    private static readonly Station sawing = new(
        new(new(new Piece((int)Move.Saws, 1.3f, Often: 3, Least: 6, Most: 12) { Stops = [new(0, .05f), new(.95f, 1)] }, new Piece((int)Move.Idle, 2.6f)), new(.6f, 1)),
        [
            new(true, new(new(0, -.01f, 0), new(.13f, .035f, .026f), Ash), new(new(-.03f, .31f, 0), new(.1f, .58f, .005f), Iron)) { Lies = pushes },
        ],
        new Task(Move.Saws) { Goes = [new(0, pushes), new(.5f, pulls)], Leaves = .3f, Keeps = holdsWood, Leans = .15f })
    {
        // The saw stays in the wood, also when they turn away and let go of it.
        Waits = (pushes, holdsWood), WaitsLeaning = .7f, Over = 0, LetsGo = true, Closer = .17f,
        Stands =
        [
            // The log, cut half through where the saw is.
            new(new(-.2f, TrestleHigh - LogThick / 2, SawAhead), new(2 * (SawRight + .2f) - .008f, LogThick, LogThick), Bark), new(new(SawRight + .14f, TrestleHigh - LogThick / 2, SawAhead), new(.272f, LogThick, LogThick), Bark),
            new(new(SawRight, TrestleHigh - LogThick * .75f, SawAhead), new(.012f, LogThick / 2, LogThick * .98f), Cut),
            .. Trestle(-.42f), .. Trestle(.02f),
        ],
    };

    private static IEnumerable<Box> Trestle(float right)
    {
        const float under = TrestleHigh - LogThick;
        yield return new(new(right, under - .03f, SawAhead), new(.08f, .06f, .44f), Oak);
        foreach (float side in (float[])[-.18f, .18f]) yield return new(new(right, (under + .1f) / 2, SawAhead + side), new(.07f, under + .1f, .06f), Oak);
    }

    /// <summary>A saw in the right hand, with its teeth down.</summary>
    private static Grip Saw(Vector3 at) => new(at, Vector3.Normalize(Vector3.Cross(teeth, Vector3.UnitX)), Fingers: teeth, Elbow: behind);

    /// <summary>With this their belly is just short of the edge.</summary>
    internal const float Closest = .2f;

    // When the hands of that motion are on the counter, and leave it again.
    private const float Takes = .24f, Puts = .78f;

    // Each of them as the marks of its motions allow it.
    private static readonly MoveTable moves = MoveTable.Read();
    private static readonly Station smithy = Marked(anvil), shop = Marked(counter), inn = Marked(bar), post = Marked(watch), block = Marked(chopping), trestle = Marked(sawing), garden = Marked(tending);

    private static Station Marked(Station station) => station.Within(moves.Bank.Frames.Values, move => moves[move].Clip);

    /// <summary>What there is to do at a place by its name in the plan of the town, or null where they only stand.</summary>
    internal static Station? Of(string? place) => place switch
    {
        "anvil" => smithy,
        "counter" => shop,
        "counter 1" or "counter 2" => inn,
        "beside the door" => post,
        // Where a town is made of blocks, the name goes on with where the block lies.
        _ when place is not null && place.StartsWith("wood 1", StringComparison.Ordinal) => block,
        _ when place is not null && place.StartsWith("wood 2", StringComparison.Ordinal) => trestle,
        _ when place is not null && place.StartsWith("beans", StringComparison.Ordinal) => garden,
        _ => null,
    };
}
