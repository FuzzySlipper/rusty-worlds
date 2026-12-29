using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Playing;

namespace RustyWorlds.Noticing;

/// <summary>Somebody who can notice things.</summary>
/// <param name="Id">Who, by their <see cref="Thing.Id"/>.</param>
/// <param name="From">Where their eyes and ears are, and which way they face.</param>
public readonly record struct Watcher(string Id, Gaze From)
{
    /// <summary>Whether their eyes are open. Somebody asleep only hears.</summary>
    public bool Looks { get; init; } = true;

    /// <summary>Whether they are on the lookout and do nothing else: a sentry, a hunter.</summary>
    public bool Keen { get; init; }
}

/// <summary>Something that can be noticed for as long as it is there: a person, a fire, an open door, a gap on a shelf.</summary>
/// <param name="Thing">What it is, and where.</param>
public readonly record struct Subject(Thing Thing)
{
    /// <summary>How fast it moves, in metres a second.</summary>
    public float Speed { get; init; }

    /// <summary>Whether somebody makes themselves small. That they are lower then is in their body.</summary>
    public bool Crouched { get; init; }

    /// <summary>How much light is on it: 1 by day, .1 at night. A game that gives its <see cref="INoticingRules.Lights"/> leaves this out, and it is worked out from those.</summary>
    public float Light { get; init; } = 1;

    /// <summary>How many go close together as this one thing, such as a troop on the march.</summary>
    public int Many { get; init; } = 1;

    /// <summary>What is behind it.</summary>
    public Backdrop Against { get; init; }
}

/// <summary>What somebody sees behind a thing. In a street there is much else to look at, and on a bare field there is nothing.</summary>
public enum Backdrop
{
    /// <summary>Houses, people, trees, rock.</summary>
    Much,

    /// <summary>A meadow, a beach, a plain road.</summary>
    Bare,

    /// <summary>The sky, for whoever stands on a ridge or a wall.</summary>
    Sky,
}

/// <summary>What a game says of who notices what.</summary>
public interface INoticingRules
{
    /// <summary>Adds everybody who can notice something here, and everything there is to be noticed. Both are asked at every step, so they give plain values.</summary>
    void Watchers(List<Watcher> watchers);
    void Subjects(List<Subject> subjects);

    /// <summary>
    /// The lights that burn here now, as they are drawn, in the session's coordinates. How much of them falls on everything there is to be noticed is
    /// then asked of the Engine, all in one call and only in a step in which somebody looks. Walls and shut doors stop those that ask for shadows. Left
    /// alone, everything is as light as <see cref="Subjects"/> says.
    /// </summary>
    ReadOnlyMemory<LightDescriptor> Lights => default;

    /// <summary>How light that makes something, from 0 to 1. A game whose day is brighter or darker than usual says so here, and so does one that has a thing shine by itself.</summary>
    /// <param name="subject">What the light falls on.</param>
    /// <param name="luminance">How much of the <see cref="Lights"/> falls on it.</param>
    float Lit(in Subject subject, float luminance) => Influencing.Lit(luminance);

    /// <summary>Whether this matters to them at all. A neighbour on her way to the well is nothing to notice. It is asked first and most often.</summary>
    /// <param name="watcher">Who might notice it.</param>
    /// <param name="subject">It is as <see cref="Subjects"/> gave it. How much of the <see cref="Lights"/> falls on it isn't known yet, only from <see cref="Sees"/> on.</param>
    bool Minds(in Watcher watcher, in Subject subject);

    /// <summary>
    /// Adds what makes it easier or harder for them to see this, beside what stands in between. A game that wants Worlds' own begins with
    /// <see cref="Influencing.Sight"/>, and one that doesn't leaves that out.
    /// </summary>
    void Sees(in Watcher watcher, in Subject subject, float metres, Influences influences) => Influencing.Sight(watcher, subject, metres, influences);

    /// <summary>Adds what makes it easier or harder for them to hear something, beside what stands in between: asleep, rain.</summary>
    void Hears(in Watcher watcher, in Sound sound, float metres, Influences influences) { }

    /// <summary>What they can say of it once they know: who it is to them, and where. At night and from afar that may be no more than "somebody".</summary>
    Account Knows(in Watcher watcher, in Subject subject, double at);

    /// <summary>
    /// What they can say of something they have just seen somebody do. Left alone it is all of it when they can tell who that is
    /// (<see cref="Account.By"/> of what they <see cref="Knows"/>), and otherwise it leaves out who did it. What is said of it in words has to leave that out as well.
    /// </summary>
    /// <param name="watcher">Who saw it.</param>
    /// <param name="subject">Who did it.</param>
    /// <param name="act">What there is to know of it for somebody who sees it all.</param>
    /// <param name="known">Whether they had them before them already, and haven't only noticed them by this.</param>
    Account Saw(in Watcher watcher, in Subject subject, Account act, bool known) =>
        act.By is null || known && Knows(watcher, subject, act.At).By == act.By ? act : act with { By = null };

    /// <summary>
    /// Where something is now, in its place. What somebody knows of it is kept up with this at every look, together with the time. Null when nobody is to
    /// know where it is, and then <see cref="Knows"/> says nothing of it either.
    /// </summary>
    Spot? SpotOf(in Thing thing);

    /// <summary>
    /// How many metres a sound has to go round walls and through open doors, or endlessly many when there is no way or it is further than
    /// that. It is asked only when something stands in the way. Null leaves it to the Engine (<see cref="Barriers.Around"/>), which is asked for a few of them
    /// in each step (<see cref="Noticing.MostAround"/>).
    /// </summary>
    float? Round(Vector3 from, Vector3 to, float within) => null;

    /// <summary>How somebody takes things in.</summary>
    Taking By(string watcher) => new();
}

/// <summary>Something that is heard once and is over.</summary>
/// <param name="By">Who or what made it, by <see cref="Thing.Id"/>. What they have already taken in of that one counts towards it.</param>
/// <param name="Where">Where it was made.</param>
/// <param name="Carries">How far off it can be heard with nothing in between, in metres.</param>
/// <param name="Says">What there is to know of it for somebody who only hears it. It names nobody, unless they know the voice.</param>
public readonly record struct Sound(string By, Vector3 Where, float Carries, Account Says)
{
    /// <summary>Whether it is a cry that says something. Whoever hears it is then told by whoever cries what they know (<see cref="Account"/>), and hasn't only heard a noise.</summary>
    public bool Tells { get; init; }
}

/// <summary>Somebody has got further in noticing something, or has lost it.</summary>
/// <param name="Watcher">Who.</param>
/// <param name="Of">What of, by its <see cref="Thing.Id"/>.</param>
/// <param name="Was">How it was before.</param>
/// <param name="Is">How it is now.</param>
/// <param name="Learned">What they know since now, if that is new.</param>
/// <param name="At">When.</param>
public readonly record struct Change(string Watcher, string Of, Awareness Was, Awareness Is, Learned? Learned, double At);

/// <summary>What was heard or seen in a moment by somebody who only knows what it was a little later.</summary>
public sealed record Dawns(string Of, Account Account, How How, double At)
{
    /// <summary>Who told them of it, if it was a cry.</summary>
    public string? From { get; init; }
}

/// <summary>
/// A sound that may have come to somebody round a corner, which hasn't been asked yet. Everything else about it is as it was when it sounded: rain that begins
/// a moment later drowns nothing of it.
/// </summary>
/// <param name="Turn">In how many steps it is asked.</param>
/// <param name="Sound">What sounded.</param>
/// <param name="At">When.</param>
/// <param name="Watcher">Who may have heard it, as they were then.</param>
public readonly record struct Unheard(long Turn, Sound Sound, double At, Watcher Watcher)
{
    /// <summary>How far off they could hear it with nothing in between, in metres.</summary>
    public float Carries { get; init; }

    /// <summary>How much of it was left for them behind what stood in between, from 0 to 1.</summary>
    public float Left { get; init; }

    /// <summary>What made it easier or harder for them to hear.</summary>
    public IReadOnlyList<Influence> Influences { get; init; } = [];

    /// <summary>How they took things in.</summary>
    public Taking By { get; init; }
}

/// <summary>What a save has of one who notices things.</summary>
public sealed record Noticer(string Who, long Looked, IReadOnlyList<Aware> Of, IReadOnlyList<Dawns> Dawns)
{
    /// <summary>What they may have heard round a corner just before.</summary>
    public IReadOnlyList<Unheard> Unheard { get; init; } = [];
}

/// <summary>
/// Who takes in what. Everybody near enough to something that matters to them looks at it now and then, listens, and after a while knows of it,
/// and that goes into <see cref="Knowledge"/>. The player is a thing here like any other. They notice nothing here: what is in their picture they
/// see, and what sounds they hear.
/// <para>Whose turn it is to look follows from the world's clock and from nothing else, so it doesn't matter how a second is cut up. How much is
/// enough is drawn once, from who it is and when it began.</para>
/// <para>What they do about it is no business of its own. The game reads <see cref="Changes"/> after each step, and asks <see cref="Of(string, string)"/>.</para>
/// </summary>
/// <param name="rules">What the game says of who notices what.</param>
/// <param name="barriers">What stands in the way of a look, and how much of a sound is left behind it.</param>
/// <param name="knowledge">Where it goes what they know.</param>
public sealed class Noticing(INoticingRules rules, Barriers barriers, Knowledge knowledge)
{
    private static readonly Part timedAs = new("noticing");

    /// <summary>How often in a second somebody looks at what makes them uneasy, or would within a second.</summary>
    public const int Often = 8;

    // They look at everything else at one of so many of these.
    private const int Seldom = 4;

    private const ulong Seed = 14695981039346656037;

    // The way round a corner is asked for so many steps after a sound. A door often moves with its own noise, and by then the Engine has worked out its air again.
    private const int FirstWait = 20;

    // Whoever would have to wait longer than so many steps hears a sound only through the wall.
    private const int LongestWait = 50;

    // One that is heard at half the distance is enough for anybody.
    private const float OneIsEnough = 1.25f;

    private readonly Dictionary<string, Mind> minds = new(StringComparer.Ordinal);
    private readonly List<Watcher> watchers = [];
    private readonly List<Mind> looking = [];
    // What the game gave, and the same as the lights show it.
    private readonly List<Subject> subjects = [], inLight = [];
    private readonly Influences influences = new();
    private readonly List<Change> changes = [];
    // In the order of their turns, which count on from the steps. All that have the same one belong to one sound.
    private readonly List<Unheard> unheard = [];
    private SpatialLightPoint[] places = [];
    private SpatialLightSample[] lightSamples = [];
    private Vector3[] ears = [];
    private float[] around = [];
    private int first;
    private long steps;
    private bool lit;

    /// <summary>One who notices, and everything they have begun to take in.</summary>
    private sealed class Mind
    {
        internal Mind(string who) => Hash = Mixed(Seed, who);

        internal readonly ulong Hash;
        internal readonly Dictionary<string, Aware> Of = new(StringComparer.Ordinal);
        internal readonly List<Dawns> Dawns = [];
        internal long Looked = long.MinValue;

        /// <summary>The last step in which they were here.</summary>
        internal long Here;

        /// <summary>When they look for the so-manieth time.</summary>
        internal double When(long look) => (look + Hash % 1024 / 1024.0) / Often;
        internal long Last(double at) => (long)Math.Floor(at * Often - Hash % 1024 / 1024.0 + 1e-9);
        internal bool LooksAtAll(long look) => (look + (long)(Hash >> 32) % Seldom) % Seldom == 0;
    }

    public Knowledge Knowledge => knowledge;

    /// <summary>How many lines may be drawn in one step before the others have to wait for the next.</summary>
    public int MostLines { get; init; } = 100;

    /// <summary>
    /// For how many the Engine is asked in one step how a sound comes to them round a corner, and only for one sound. The first are asked a third of a
    /// second after it, and the others in the steps after that, those farther off later. It counts from when it sounded all the same.
    /// </summary>
    public int MostAround { get; init; } = 4;

    /// <summary>How many were drawn in the last one.</summary>
    public int Lines { get; private set; }

    /// <summary>Who has got further or has lost something since the last step began, in order.</summary>
    public IReadOnlyList<Change> Changes => changes;

    /// <summary>How far somebody has got in noticing something, or null when none of it has reached them or all of it has faded.</summary>
    public Aware? Of(string watcher, string thing) => minds.TryGetValue(watcher, out Mind? mind) && mind.Of.TryGetValue(thing, out Aware? aware) ? aware : null;
    public Awareness HowMuch(string watcher, string thing) => Of(watcher, thing)?.How ?? Awareness.Unaware;

    /// <summary>Everything that somebody has begun to take in.</summary>
    public IEnumerable<Aware> Of(string watcher) => minds.TryGetValue(watcher, out Mind? mind) ? mind.Of.Values : [];

    /// <summary>Everybody here who can notice something, as the game says it now. It is for whoever works on the game, and changes nothing.</summary>
    public IReadOnlyList<Watcher> Watching()
    {
        Gather();
        return [.. watchers];
    }

    internal Taking TakingOf(string watcher) => rules.By(watcher);

    /// <summary>
    /// Everybody who looks has done so up to now. What was heard or happened in between has been told already. However long ago the last step was, every look
    /// that was due since then is made, and finds things as they are now. When so much time has passed at once that this wouldn't be true,
    /// say so first (<see cref="Passes"/>). Whoever isn't among the watchers looks at nothing meanwhile.
    /// </summary>
    /// <param name="at">The time by the game's clock, in seconds.</param>
    public void Step(double at)
    {
        using Timing timing = timedAs.Time();
        changes.Clear();
        Gather();
        Lines = 0;
        steps++;
        looking.Clear();
        foreach (ref readonly Watcher watcher in CollectionsMarshal.AsSpan(watchers))
        {
            Mind mind = Its(watcher.Id);
            mind.Here = steps;
            looking.Add(mind);
        }
        if (unheard.Count > 0 && unheard[0].Turn <= steps) Around();
        // Everybody here has a mind by now, so any more of them belong to somebody who is away.
        if (minds.Count > watchers.Count)
            foreach ((string who, Mind mind) in minds) if (mind.Here != steps) Unseeing(mind, who, at);
        for (int i = 0; i < watchers.Count; i++)
        {
            int which = (first + i) % watchers.Count;
            if (Lines >= MostLines)
            {
                // Whoever has to wait is the first next time.
                first = which;
                return;
            }
            ref readonly Watcher watcher = ref CollectionsMarshal.AsSpan(watchers)[which];
            Mind mind = looking[which];
            long last = mind.Last(at);
            if (mind.Looked == long.MinValue) mind.Looked = last - 1;
            while (mind.Looked < last)
            {
                // One thing after another, however long the step was.
                Dawn(mind, watcher.Id, mind.When(mind.Looked + 1));
                Look(mind, watcher, ++mind.Looked);
            }
            Dawn(mind, watcher.Id, at);
        }
        first = 0;
    }

    /// <summary>
    /// Time has passed in which nobody looked at anything, such as hours that go by at once. What they had begun to take in fades, and what they heard just
    /// before they know. Say it before the <see cref="Step"/> that ends at the same moment.
    /// </summary>
    /// <param name="at">Until when, by the game's clock.</param>
    public void Passes(double at)
    {
        using Timing timing = timedAs.Time();
        while (unheard.Count > 0) Around();
        foreach ((string who, Mind mind) in minds) Unseeing(mind, who, at);
    }

    private void Gather()
    {
        watchers.Clear();
        subjects.Clear();
        rules.Watchers(watchers);
        rules.Subjects(subjects);
        lit = false;
    }

    /// <summary>One of the subjects with the light that falls on it. How much that is, is asked for all of them once somebody looks at any.</summary>
    private ref readonly Subject InLight(int which)
    {
        if (!lit) Light();
        return ref CollectionsMarshal.AsSpan(inLight)[which];
    }

    private void Light()
    {
        lit = true;
        inLight.Clear();
        inLight.AddRange(subjects);
        ReadOnlyMemory<LightDescriptor> lights = rules.Lights;
        if (lights.Length == 0 || inLight.Count == 0) return;
        if (places.Length < inLight.Count) (places, lightSamples) = (new SpatialLightPoint[inLight.Count * 2], new SpatialLightSample[inLight.Count * 2]);
        Span<Subject> all = CollectionsMarshal.AsSpan(inLight);
        for (int i = 0; i < all.Length; i++) places[i] = new(all[i].Thing.Middle);
        ReadOnlySpan<SpatialLightSample> samples = barriers.Lit(places.AsMemory(0, all.Length), lights, lightSamples.AsMemory(0, all.Length)).Span;
        for (int i = 0; i < all.Length; i++) all[i] = all[i] with { Light = rules.Lit(all[i], samples[i].Luminance) };
    }

    private Mind Its(string who) => CollectionsMarshal.GetValueRefOrAddDefault(minds, who, out _) ??= new Mind(who);

    private void Look(Mind mind, in Watcher watcher, long look)
    {
        double at = mind.When(look);
        bool all = mind.LooksAtAll(look);
        Taking by = rules.By(watcher.Id);
        ReadOnlySpan<Subject> given = CollectionsMarshal.AsSpan(subjects);
        for (int which = 0; which < given.Length; which++)
        {
            string id = given[which].Thing.Id;
            if (id == watcher.Id || !watcher.Looks || !rules.Minds(watcher, given[which])) continue;
            ref readonly Subject subject = ref InLight(which);
            mind.Of.TryGetValue(id, out Aware? aware);
            float metres = Vector3.Distance(watcher.From.Eyes, subject.Thing.Middle), brings = Brings(watcher, subject, metres);
            if (aware is null && (brings <= by.Fades || !all && brings < 1)) continue;
            if (brings > 0)
            {
                Showing shows = Sight.Shown(barriers, watcher.From.Eyes, subject.Thing);
                Lines += shows == Showing.Whole ? 1 : 2;
                if (shows == Showing.Top) influences.Add("half hidden", .5f);
                brings = shows == Showing.Nothing ? 0 : shows == Showing.Top ? brings * .5f : brings;
            }
            if (aware is null)
            {
                if (brings <= by.Fades) continue;
                aware = Begins(mind, id, at, by);
            }
            Awareness was = aware.How;
            aware.Look(at, brings, by);
            // A look that doesn't find it says nothing of where it is, even while they are still sure of it.
            if (brings > 0) aware.Where = subject.Thing.Feet;
            if (aware.How == Awareness.Knows && was == Awareness.Knows && brings > 0) knowledge.Keeps(watcher.Id, aware.Number, at, rules.SpotOf(subject.Thing));
            else if (aware.How != was) Changed(watcher, subject, aware, was, metres, brings, at);
        }
        Lose(mind, watcher.Id, at, by);
    }

    /// <summary>What no look has found up to now fades: it is gone, or doesn't matter to them any more, or they are asleep or away.</summary>
    private void Lose(Mind mind, string who, double at, in Taking by)
    {
        foreach ((string id, Aware aware) in mind.Of)
        {
            if (aware.Looked < at)
            {
                Awareness was = aware.How;
                aware.Look(at, 0, by);
                // In a long time they first lose sight of it, and then it fades.
                if (aware.How == Awareness.Uneasy && aware.Sum <= 0) aware.Look(at, 0, by);
                if (aware.How != was) changes.Add(new(who, id, was, aware.How, null, at));
            }
            if (aware.Gone(by)) mind.Of.Remove(id);
        }
    }

    private void Unseeing(Mind mind, string who, double at)
    {
        long last = mind.Last(at);
        if (mind.Looked < last)
        {
            mind.Looked = last;
            if (mind.Of.Count > 0) Lose(mind, who, mind.When(last), rules.By(who));
        }
        Dawn(mind, who, at);
    }

    private void Changed(in Watcher watcher, in Subject subject, Aware aware, Awareness was, float metres, float brings, double at)
    {
        Learned? learned = null;
        if (aware.How > was) aware.Why = new(How.Saw, metres, brings, (float)aware.Enough, [.. influences.Each]);
        if (aware.How == Awareness.Knows)
        {
            learned = knowledge.Learns(watcher.Id, rules.Knows(watcher, subject, at), How.Saw, at);
            aware.Number = learned.Account.Number;
        }
        changes.Add(new(watcher.Id, subject.Thing.Id, was, aware.How, learned, at));
    }

    /// <summary>How much of it would come in in each second, if nothing stood in between.</summary>
    private float Brings(in Watcher watcher, in Subject subject, float metres)
    {
        influences.Clear();
        rules.Sees(watcher, subject, metres, influences);
        return influences.All;
    }

    /// <summary>
    /// How much is enough for somebody this time. Which occasion it is follows from when it began, so nothing is drawn again after a save, and it is
    /// the same near and far.
    /// </summary>
    public static double Enough(string watcher, string of, double began, in Taking by) => Enough(Mixed(Seed, watcher), of, began, by);

    private static double Enough(ulong watcher, string of, double began, in Taking by) =>
        1 + by.Chance * ((Mixed(Mixed(watcher, of), (ulong)(long)Math.Round(began * 1000)) >> 11) * (2.0 / (1ul << 53)) - 1);

    private static Aware Begins(Mind mind, string of, double at, in Taking by)
    {
        Aware aware = new() { Of = of, Looked = at, Enough = Enough(mind.Hash, of, at, by) };
        mind.Of.Add(of, aware);
        return aware;
    }

    /// <summary>
    /// Something sounds. Whoever is near enough hears it, asleep or not, and may only know a moment later what it was. It is told when it happens, before
    /// the step ends in which it did.
    /// </summary>
    public void Sounds(in Sound sound, double at)
    {
        ArgumentNullException.ThrowIfNull(sound.Says);
        Gather();
        int before = unheard.Count;
        foreach (ref readonly Watcher watcher in CollectionsMarshal.AsSpan(watchers))
        {
            if (watcher.Id == sound.By || !Reaches(watcher, sound, out float metres, out float carries, out float left)) continue;
            float straight = Through(metres, left), way = straight;
            // What is loud enough for anybody through the wall isn't louder round the corner.
            if (straight > metres && straight > carries / 2)
            {
                if (rules.Round(Source(sound), watcher.From.Eyes, MathF.Min(straight, carries)) is float round) way = MathF.Min(way, round);
                else if (barriers.KnowsWays)
                {
                    unheard.Add(new(0, sound, at, watcher) { Carries = carries, Left = left, Influences = [.. influences.Each], By = rules.By(watcher.Id) });
                    continue;
                }
            }
            Hears(watcher, sound, at, metres, carries, straight, way, null);
        }
        if (unheard.Count > before) TakeTurns(before);
    }

    /// <summary>Whether somebody is near enough to hear a sound, and how much of it is left behind what stands in between.</summary>
    private bool Reaches(in Watcher watcher, in Sound sound, out float metres, out float carries, out float left)
    {
        metres = Vector3.Distance(watcher.From.Eyes, sound.Where);
        left = 1;
        influences.Clear();
        rules.Hears(watcher, sound, metres, influences);
        carries = sound.Carries * influences.All;
        if (metres >= carries) return false;
        left = barriers.Heard(Source(sound), watcher.From.Eyes);
        Lines += 2;
        return true;
    }

    /// <summary>How far off a sound seems the straight way when so much of it is left: farther than it is, if something stands in between.</summary>
    private static float Through(float metres, float left) => left >= 1 ? metres : left > 0 ? metres / left : float.PositiveInfinity;

    // What sounds at somebody's feet sounds a little above the floor.
    private static Vector3 Source(in Sound sound) => sound.Where + Vector3.UnitY * .3f;

    /// <summary>
    /// A sound comes to somebody the louder way, straight or round a corner. All of it within half the distance it carries is enough, and at the end of
    /// that nothing is left.
    /// </summary>
    private void Hears(in Watcher watcher, in Sound sound, double at, float metres, float carries, float straight, float way, Taking? took)
    {
        if (straight > metres) influences.Add(way < straight ? "round the corner" : "through a wall", metres / way);
        float piece = Math.Clamp(2 * (1 - way / carries), 0, 1) * OneIsEnough;
        if (piece <= 0) return;
        Mind mind = Its(watcher.Id);
        Taking by = took ?? rules.By(watcher.Id);
        if (!mind.Of.TryGetValue(sound.By, out Aware? aware)) aware = Begins(mind, sound.By, at, by);
        Awareness was = aware.How;
        bool enough = aware.Take(at, piece);
        // Whoever has it before their eyes goes by those.
        if (was != Awareness.Knows || aware.Brought <= 0) aware.Where = sound.Where;
        if (aware.How != was)
        {
            aware.Why = new(How.Heard, metres, piece, (float)aware.Enough, [.. influences.Each]);
            changes.Add(new(watcher.Id, sound.By, was, aware.How, null, at));
        }
        if (enough) mind.Dawns.Add(new(sound.By, sound.Says, sound.Tells ? How.Told : How.Heard, Math.Max(at, aware.Since + by.Warns)) { From = sound.Tells ? sound.By : null });
    }

    /// <summary>It comes to one who waited for it, by this way or straight, whichever is shorter.</summary>
    private void Hears(in Unheard one, float way)
    {
        influences.Clear();
        foreach (Influence influence in one.Influences) influences.Add(influence.Name, influence.Factor);
        float metres = Vector3.Distance(one.Watcher.From.Eyes, one.Sound.Where), straight = Through(metres, one.Left);
        Hears(one.Watcher, one.Sound, one.At, metres, one.Carries, straight, MathF.Min(straight, way), one.By);
    }

    /// <summary>Those who may hear a new sound round a corner get their turns after everybody who waits already, the nearest first.</summary>
    private void TakeTurns(int from)
    {
        unheard.Sort(from, unheard.Count - from, Nearest);
        barriers.Readies(Source(unheard[from].Sound));
        long turn = Math.Max(steps + FirstWait, from > 0 ? unheard[from - 1].Turn + 1 : 0);
        Span<Unheard> all = CollectionsMarshal.AsSpan(unheard);
        int waits = Math.Min(all.Length, from + (int)Math.Max(0, steps + LongestWait - turn + 1) * MostAround);
        for (int i = from; i < waits; i++) all[i] = all[i] with { Turn = turn + (i - from) / MostAround };
        for (int i = waits; i < unheard.Count; i++) Hears(unheard[i], float.PositiveInfinity);
        unheard.RemoveRange(waits, unheard.Count - waits);
        for (int i = from; i < unheard.Count; i++) Its(unheard[i].Watcher.Id);
    }

    private static readonly Comparer<Unheard> Nearest = Comparer<Unheard>.Create((one, other) =>
        Vector3.DistanceSquared(one.Watcher.From.Eyes, one.Sound.Where).CompareTo(Vector3.DistanceSquared(other.Watcher.From.Eyes, other.Sound.Where)) is not 0 and int nearer
            ? nearer : string.CompareOrdinal(one.Watcher.Id, other.Watcher.Id));

    /// <summary>Asks the Engine how a sound comes round a corner to those whose turn it is.</summary>
    private void Around()
    {
        int asked = 1;
        while (asked < unheard.Count && unheard[asked].Turn == unheard[0].Turn) asked++;
        if (ears.Length < asked) (ears, around) = (new Vector3[asked], new float[asked]);
        float within = 0;
        for (int i = 0; i < asked; i++)
        {
            Unheard one = unheard[i];
            ears[i] = one.Watcher.From.Eyes;
            within = MathF.Max(within, MathF.Min(one.Carries, Through(Vector3.Distance(ears[i], one.Sound.Where), one.Left)));
        }
        barriers.Around(Source(unheard[0].Sound), ears.AsMemory(0, asked), within, around);
        for (int i = 0; i < asked; i++) Hears(unheard[i], around[i]);
        unheard.RemoveRange(0, asked);
    }

    /// <summary>
    /// Somebody does something that can be seen, in one moment. Whoever has them before their eyes sees it, and who it was if they can tell. Whoever hadn't
    /// noticed them may do so by this. What there is to hear of it is told beside this (<see cref="Sounds"/>), and they keep the better of the two.
    /// </summary>
    /// <param name="by">Who did it, by <see cref="Thing.Id"/>.</param>
    /// <param name="account">What there is to know of it for somebody who sees it all. What each of them can say of it is the game's (<see cref="INoticingRules.Saw"/>).</param>
    /// <param name="plain">How much it catches the eye. 1 is somebody walking.</param>
    /// <param name="at">When.</param>
    public void Shows(string by, Account account, float plain, double at)
    {
        ArgumentNullException.ThrowIfNull(account);
        Gather();
        int which = subjects.FindIndex(one => one.Thing.Id == by);
        if (which < 0) return;
        foreach (ref readonly Watcher watcher in CollectionsMarshal.AsSpan(watchers))
        {
            if (watcher.Id == by || !watcher.Looks || !rules.Minds(watcher, subjects[which])) continue;
            ref readonly Subject subject = ref InLight(which);
            Taking taking = rules.By(watcher.Id);
            float metres = Vector3.Distance(watcher.From.Eyes, subject.Thing.Middle), brings = Brings(watcher, subject, metres) * plain;
            Awareness was = HowMuch(watcher.Id, by);
            if (brings <= (was == Awareness.Unaware ? taking.Fades : 0)) continue;
            Lines += 2;
            Showing shows = Sight.Shown(barriers, watcher.From.Eyes, subject.Thing);
            if (shows == Showing.Nothing) continue;
            if (shows == Showing.Top) brings *= .5f;
            if (was == Awareness.Knows)
            {
                changes.Add(new(watcher.Id, by, was, was, knowledge.Learns(watcher.Id, rules.Saw(watcher, subject, account, known: true), How.Saw, at), at));
                continue;
            }
            Mind mind = Its(watcher.Id);
            if (!mind.Of.TryGetValue(by, out Aware? aware)) aware = Begins(mind, by, at, taking);
            bool enough = aware.Take(at, brings);
            aware.Where = subject.Thing.Feet;
            if (aware.How != was)
            {
                aware.Why = new(How.Saw, metres, brings, (float)aware.Enough, [.. influences.Each]);
                changes.Add(new(watcher.Id, by, was, aware.How, null, at));
            }
            if (enough) mind.Dawns.Add(new(by, rules.Saw(watcher, subject, account, known: false), How.Saw, Math.Max(at, aware.Since + taking.Warns)));
        }
    }

    /// <summary>Somebody is touched or struck, and knows at once by whom.</summary>
    public void Touches(string watcher, string thing, double at)
    {
        Gather();
        int who = watchers.FindIndex(one => one.Id == watcher), what = subjects.FindIndex(one => one.Thing.Id == thing);
        if (who < 0 || what < 0) return;
        ref readonly Subject subject = ref InLight(what);
        Mind mind = Its(watcher);
        if (!mind.Of.TryGetValue(thing, out Aware? aware)) aware = Begins(mind, thing, at, rules.By(watcher));
        Awareness was = aware.How;
        aware.Touch(at);
        aware.Where = subject.Thing.Feet;
        if (was == Awareness.Knows) return;
        aware.Why = new(How.Felt, 0, 1, (float)aware.Enough, []);
        Learned learned = knowledge.Learns(watcher, rules.Knows(watchers[who], subject, at), How.Felt, at);
        aware.Number = learned.Account.Number;
        changes.Add(new(watcher, thing, was, Awareness.Knows, learned, at));
    }

    /// <summary>What they heard or saw a moment ago they now know.</summary>
    private void Dawn(Mind mind, string who, double at)
    {
        for (int i = 0; i < mind.Dawns.Count; i++)
        {
            Dawns one = mind.Dawns[i];
            if (one.At > at) continue;
            mind.Dawns.RemoveAt(i--);
            Awareness how = mind.Of.TryGetValue(one.Of, out Aware? aware) ? aware.How : Awareness.Unaware;
            changes.Add(new(who, one.Of, how, how, one.From is string teller ? knowledge.Hears(who, teller, one.Account, one.How, one.At) : knowledge.Learns(who, one.Account, one.How, one.At), one.At));
        }
    }

    /// <summary>
    /// Why somebody would or wouldn't notice something as things are now: what counts, how much comes in, and how much is enough. It is for whoever works on the
    /// game, and changes nothing. Null when one of them isn't here or it doesn't matter to them.
    /// </summary>
    public Reason? Explain(string watcher, string thing)
    {
        Gather();
        int who = watchers.FindIndex(one => one.Id == watcher), what = subjects.FindIndex(one => one.Thing.Id == thing);
        if (who < 0 || what < 0 || !rules.Minds(watchers[who], subjects[what])) return null;
        ref readonly Subject subject = ref InLight(what);
        float metres = Vector3.Distance(watchers[who].From.Eyes, subject.Thing.Middle), brings = Brings(watchers[who], subject, metres);
        if (!watchers[who].Looks) influences.Add("eyes shut", 0);
        else if (Sight.Shown(barriers, watchers[who].From.Eyes, subject.Thing) is var shows and not Showing.Whole) influences.Add(shows == Showing.Top ? "half hidden" : "behind something", shows == Showing.Top ? .5f : 0);
        return new(How.Saw, metres, Math.Min(brings, influences.All), (float)(Of(watcher, thing)?.Enough ?? 1), [.. influences.Each]);
    }

    /// <summary>
    /// In how many seconds somebody will know of something if everything stays as <see cref="Explain"/> says it is: 0 when they do already, and endless
    /// when it never comes to that. It is right to about an eighth of a second, because they only know at one of their looks.
    /// </summary>
    public double KnowsIn(string watcher, string thing, Reason now)
    {
        ArgumentNullException.ThrowIfNull(now);
        Aware? aware = Of(watcher, thing);
        if (aware?.How == Awareness.Knows) return 0;
        Taking by = rules.By(watcher);
        double each = (double)now.Comes - by.Fades, left = now.Enough - (aware?.Sum ?? 0);
        if (each <= 0) return double.PositiveInfinity;
        // They are uneasy for a while first. How much of that is over goes by the look from which the sum is.
        double warned = aware is { How: Awareness.Uneasy } ? aware.Since - aware.Looked : Math.Max(0, Math.Min(left - now.Enough / 2, left - each) / each);
        return Math.Max(0, Math.Max(left / each, warned + by.Warns));
    }

    /// <summary>Somebody notices nothing any more, and what they had begun to take in is gone: they are dead, or have left for good.</summary>
    public void Forget(string watcher)
    {
        minds.Remove(watcher);
        unheard.RemoveAll(one => one.Watcher.Id == watcher);
    }

    /// <summary>The scene's origin has moved, so everything lies this much further on.</summary>
    public void MoveOrigin(Vector3 by)
    {
        foreach (Mind mind in minds.Values) foreach (Aware aware in mind.Of.Values) aware.Where += by;
        foreach (ref Unheard one in CollectionsMarshal.AsSpan(unheard))
            one = one with { Sound = one.Sound with { Where = one.Sound.Where + by }, Watcher = one.Watcher with { From = one.Watcher.From with { Eyes = one.Watcher.From.Eyes + by } } };
    }

    /// <summary>For a save: how much of what everybody has taken in, since when they have been uneasy, and what their last look found. What they know is in <see cref="Knowledge"/>.</summary>
    public IReadOnlyList<Noticer> Read() =>
    [
        .. from one in minds
           let waits = unheard.Where(each => each.Watcher.Id == one.Key).Select(each => each with { Turn = each.Turn - steps }).ToArray()
           where one.Value.Looked > long.MinValue || one.Value.Of.Count > 0 || one.Value.Dawns.Count > 0 || waits.Length > 0
           select new Noticer(one.Key, one.Value.Looked, [.. one.Value.Of.Values.Select(aware => aware.Copy())], [.. one.Value.Dawns]) { Unheard = waits },
    ];

    /// <summary>Goes on from a save. Nobody gets a second chance by it, and nobody loses their warning.</summary>
    public void Restore(IReadOnlyList<Noticer> state)
    {
        ArgumentNullException.ThrowIfNull(state);
        minds.Clear();
        unheard.Clear();
        foreach (Noticer one in state)
        {
            Mind mind = Its(one.Who);
            mind.Looked = one.Looked;
            foreach (Aware aware in one.Of) mind.Of.Add(aware.Of, aware.Copy());
            mind.Dawns.AddRange(one.Dawns);
            unheard.AddRange((one.Unheard ?? []).Select(each => each with { Turn = each.Turn + steps }));
        }
        unheard.Sort((one, other) => one.Turn != other.Turn ? one.Turn.CompareTo(other.Turn) : Nearest.Compare(one, other));
    }

    // The same on every machine and in every run, which HashCode isn't.
    private static ulong Mixed(ulong with, string word)
    {
        foreach (char letter in word) with = (with ^ letter) * 1099511628211;
        return Mixed(with, 0ul);
    }

    private static ulong Mixed(ulong with, ulong number)
    {
        ulong mixed = with + number + 0x9E3779B97F4A7C15;
        mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9;
        mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EB;
        return mixed ^ (mixed >> 31);
    }
}
