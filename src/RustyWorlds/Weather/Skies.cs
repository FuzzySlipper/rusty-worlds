using Rusty.Engine;
using RustyWorlds.Developing;

namespace RustyWorlds.Weather;

/// <summary>A front over a place, and how much of it covers that, from 0 to 1.</summary>
public readonly record struct Covering(Front Front, double Much);

/// <summary>What the weather is outside, at a place and a moment.</summary>
/// <param name="At">The moment, by the game's clock.</param>
/// <param name="Air">What it is like there, as the Engine has it: rain, cloud, fog, wind, wet ground.</param>
/// <param name="Fronts">The fronts over the place, the strongest first.</param>
public sealed record Outside(double At, WeatherAir Air, IReadOnlyList<Covering> Fronts)
{
    /// <summary>The kind of the strongest front, or null when there is none and the sky is as it always is between them.</summary>
    public WeatherKind? Kind => Fronts.Count > 0 ? Fronts[0].Front.Kind : null;
}

/// <summary>Somebody will be there then, in metres on the ground and by the game's clock.</summary>
public readonly record struct Waypoint(double X, double Z, double At);

/// <summary>A front that somebody on their way comes under, and when.</summary>
public readonly record struct Meeting(Front Front, double At);

/// <summary>
/// The one answer to what the weather is at a place, now, before or later. Which front that is, since when and until when, it works out itself. What the
/// hills make of it the Engine says, and it is asked for nothing twice.
/// <para>All times here are by the game's clock. For the rules the weather changes at fixed moments of it and holds in between, so it doesn't matter into
/// what pieces the time is cut. The game sets the land, the fair weather and the Engine's clock on <see cref="IWeatherService"/> itself, and has it drawn.</para>
/// <para>The Engine has one set of fronts, and they are this one's. Whoever makes another for the same Engine goes on with that one alone.</para>
/// </summary>
public sealed class Skies
{
    private static readonly Part timedAs = new("weather");

    private readonly IWeatherService engine;
    private readonly IFronts fronts;
    private readonly double hour, every;
    private readonly List<Front> near = [];

    // What the Engine has. Those of one climate lie over all the world for it, so they are kept apart.
    private readonly Dictionary<string, Front> given = [];
    private readonly List<Front> drawn = [];
    private string? climate;
    private int revision = -1;
    private WeatherFrontsRequest has;

    // What it was lent last to say what has fallen. The next place is often under the same.
    private Front[] lent = [];
    private WeatherFrontsRequest lending;
    private readonly WeatherPlace[] place = new WeatherPlace[1];
    private readonly WeatherAir[] air = new WeatherAir[1];

    // How often the weather had been set outright when it was last drawn, or null while none was.
    private int? outright;

    /// <param name="engine">The Engine's weather.</param>
    /// <param name="fronts">Which fronts come.</param>
    /// <param name="hour">How much of the game's clock is an hour: 3600 if it counts seconds.</param>
    /// <param name="every">How far apart the moments are at which the weather changes for the rules, by the game's clock.</param>
    public Skies(IWeatherService engine, IFronts fronts, double hour, double every)
    {
        if (!(hour > 0)) throw new ArgumentOutOfRangeException(nameof(hour));
        if (!(every > 0)) throw new ArgumentOutOfRangeException(nameof(every));
        (this.engine, this.fronts, this.hour, this.every) = (engine ?? throw new ArgumentNullException(nameof(engine)), fronts ?? throw new ArgumentNullException(nameof(fronts)), hour, every);
        Measured = every;
    }

    /// <summary>How far apart the moments are at which it is measured how much falls, for <see cref="Fell"/>. Further apart is cheaper for tracks that are days old.</summary>
    public double Measured { get; init; }

    /// <summary>How many fronts the Engine keeps before those that nobody has asked about lately are taken away again. Each one it has makes every
    /// question dearer, wherever it is. Those that are drawn and those a question needs stay in any case.</summary>
    public int Most { get; init; } = 32;

    /// <summary>How many fronts the Engine has now, and how often it was given others.</summary>
    public int Given => given.Count;
    public long Handed { get; private set; }

    /// <summary>The moment whose weather holds at a time: the last fixed one, or a later one at which weather that somebody had at once began or ended.</summary>
    public double Moment(double at) => MomentOf(at).At;

    private (double At, double Hours) MomentOf(double at)
    {
        double fixedAt = Math.Floor(at / every + 1e-9) * every;
        (double At, double Hours) moment = (fixedAt, fixedAt / hour);
        // Its hour is taken as it was given: worked out from the clock again it might be a hair before the front is there.
        foreach (double sudden in fronts.Sudden) if (sudden > moment.Hours && sudden * hour <= at + every * 1e-9) moment = (sudden * hour, sudden);
        return moment;
    }

    /// <summary>The next moment after one, if there is a fixed one so often.</summary>
    private double After(double at, double step)
    {
        double next = (Math.Floor(at / step + 1e-9) + 1) * step;
        foreach (double sudden in fronts.Sudden) if (sudden * hour > at + step * 1e-9 && sudden * hour < next) next = sudden * hour;
        return next;
    }

    /// <summary>What the weather is at a place.</summary>
    public Outside At(double x, double z, double at)
    {
        using Timing timing = timedAs.Time();
        (double moment, double hours) = MomentOf(at);
        return new(moment, Ask(x, z, hours), Over(x, z, hours));
    }

    /// <summary>The fronts over a place at an hour of the clock, the strongest first, without asking the Engine for anything.</summary>
    private List<Covering> Over(double x, double z, double hours)
    {
        near.Clear();
        fronts.Near(x, z, 0, hours, hours, near);
        List<Covering> over = [];
        foreach (Front front in near) if (front.Covers(x, z, hours) is > 0 and double much) over.Add(new(front, much));
        // Two that cover it alike are put in an order that doesn't depend on who asked before.
        over.Sort((one, other) => other.Much.CompareTo(one.Much) is not 0 and int by ? by : string.CompareOrdinal(one.Front.Id, other.Front.Id));
        return over;
    }

    /// <summary>
    /// Which front gives a place its kind of weather, for whoever goes by one kind at a time. One that is over the place for less than so long is passed
    /// over from the start: a street needn't run in and out for a shower. It goes by what was known up to that time: a storm that is pushed off later has
    /// counted all the same, and a shower that somebody holds back counts from then on.
    /// </summary>
    /// <param name="x">The place, in metres.</param>
    /// <param name="z">The same.</param>
    /// <param name="at">When.</param>
    /// <param name="covers">How much of it has to cover the place to count, from 0 to 1.</param>
    /// <param name="least">How long it has to do so, by the game's clock.</param>
    public Stay? Strongest(double x, double z, double at, double covers = 1e-3, double least = 0)
    {
        using Timing timing = timedAs.Time();
        double hours = MomentOf(at).Hours;
        foreach (Covering one in Over(x, z, hours))
        {
            if (one.Much < covers) break;
            foreach (Stay stay in one.Front.Over(x, z, covers))
                if (stay.From <= hours && hours < stay.Until && (least <= 0 || one.Front.WasToStay(x, z, covers, stay.From, hours, least / hour))) return Told(stay);
        }
        return null;
    }

    /// <summary>
    /// Every front that will be over a place between two times, the first first, with when it comes and goes. It is the same that <see cref="At"/> goes by, so
    /// it comes true, unless somebody pushes it.
    /// </summary>
    /// <param name="x">The place, in metres.</param>
    /// <param name="z">The same.</param>
    /// <param name="from">From when.</param>
    /// <param name="to">Until when.</param>
    /// <param name="covers">How much of it has to cover the place to count, from 0 to 1.</param>
    public IReadOnlyList<Stay> Coming(double x, double z, double from, double to, double covers = .3)
    {
        using Timing timing = timedAs.Time();
        near.Clear();
        fronts.Near(x, z, 0, from / hour, to / hour, near);
        return [.. near.SelectMany(front => front.Over(x, z, covers)).Where(one => one.Until * hour > from && one.From * hour <= to).Select(Told).OrderBy(one => one.From).ThenBy(one => one.Front.Id, StringComparer.Ordinal)];
    }

    /// <summary>The fronts that somebody comes under who will be at these places at these times, each once, where it first covers them so much.</summary>
    public IReadOnlyList<Meeting> Met(IEnumerable<Waypoint> way, double covers = .3)
    {
        using Timing timing = timedAs.Time();
        ArgumentNullException.ThrowIfNull(way);
        List<Meeting> met = [];
        foreach (Waypoint point in way)
            foreach (Covering over in Over(point.X, point.Z, point.At / hour))
                if (over.Much >= covers && !met.Any(one => one.Front.Id == over.Front.Id)) met.Add(new(over.Front, point.At));
        return met;
    }

    /// <summary>
    /// The first moment after a time, and no later than another, at which something holds of the weather at a place: that it rains so hard, that it doesn't
    /// any more. It is for a line on the clock's list. Only moments at which a front is over the place are looked at, and the one after each.
    /// </summary>
    public double? When(double x, double z, double after, double until, Func<Outside, bool> holds)
    {
        using Timing timing = timedAs.Time();
        ArgumentNullException.ThrowIfNull(holds);
        near.Clear();
        fronts.Near(x, z, 0, after / hour, until / hour, near);
        (double From, double To)[] spans = [.. near.SelectMany(front => front.Over(x, z, 1e-3)).Select(one => (one.From * hour, one.Until * hour)).OrderBy(one => one.Item1)];
        double next = After(after, every);
        // Before anything comes it is as it is now, whatever that is.
        if (next <= until && holds(At(x, z, next))) return next;
        foreach ((double from, double to) in spans)
        {
            // A moment later than it ends it is dry again.
            for (next = Math.Max(next, Moment(from)); next <= Math.Min(until, to + every); next = After(next, every))
                if (holds(At(x, z, next))) return Moment(next);
        }
        return null;
    }

    /// <summary>
    /// How much rain and snow has fallen on a place between two times, in millimetres of water, or null if that isn't known any more
    /// (<see cref="IFronts.KnownSince"/>). It comes out the same whenever it is asked, and however the hours were cut. It is measured at fixed moments
    /// (<see cref="Measured"/>), and what falls at one goes on until the next, or until somebody has other weather at once. So nothing that comes after a time says anything about what had fallen by then.
    /// </summary>
    /// <param name="x">The place, in metres.</param>
    /// <param name="z">The same.</param>
    /// <param name="from">From when.</param>
    /// <param name="to">Until when.</param>
    /// <param name="enough">How much is enough to know, such as what washes a track away. Once so much has fallen it looks no further, and says what it had
    /// come to by then: that much or more. Where less has fallen the number is the same as without it. It saves most where it has rained for hours.</param>
    public double? Fell(double x, double z, double from, double to, double enough = double.PositiveInfinity)
    {
        using Timing timing = timedAs.Time();
        long first = (long)Math.Floor(from / Measured);
        if (first * Measured / hour < fronts.KnownSince) return null;
        if (to <= from) return 0;
        near.Clear();
        fronts.Near(x, z, 0, first * Measured / hour, to / hour, near);
        (double From, double To)[] spans = [.. near.Where(front => front.Kind.Brings.Rain > 0).SelectMany(front => front.Over(x, z, 1e-3)).Select(one => (one.From * hour, one.Until * hour)).OrderBy(one => one.Item1)];
        if (spans.Length == 0) return 0;
        // The Engine has them for as long as it takes to ask, and nothing else: it goes through all it has for each question, and there may be hundreds drawn.
        // How wet the ground is comes out wrong by that, but not what falls.
        if (!near.SequenceEqual(lent)) (lent, lending) = ([.. near], Told(near));
        engine.SetFronts(lending);
        try
        {
            place[0] = new(x, z);
            double fell = 0, next = first * Measured;
            foreach ((double begins, double ends) in spans)
            {
                // What comes at once is measured at once, and whatever comes by itself at the next moment.
                if (next < begins) next = Math.Max(next, After(begins - Measured * 1e-6, Measured));
                for (; next < Math.Min(to, ends); next = After(next, Measured))
                {
                    // Only as much of what falls until the next moment as was asked about.
                    double piece = Math.Min(to, After(next, Measured)) - Math.Max(from, next);
                    if (piece > 0) fell += engine.Ask(new WeatherAskRequest(place, HoursAt(next)), air).Span[0].Rain * piece / hour;
                    if (fell >= enough) return fell;
                }
            }
            return fell;
        }
        finally
        {
            engine.SetFronts(has);
        }
    }

    private double HoursAt(double moment)
    {
        foreach (double sudden in fronts.Sudden) if (sudden * hour == moment) return sudden;
        return moment / hour;
    }

    /// <summary>
    /// Gives the Engine what it needs to draw the weather about a place: every front that is, was or will be within so many metres of it, from as far back
    /// as the ground is still wet from to so far ahead. It does nothing while that is what it has, so it can be called at every moment.
    /// <para>The first weather that is shown is drawn at once, and so is any that was set outright since (<see cref="IFronts.Outright"/>), also while the
    /// time stands. All other weather the Engine goes over to within ten seconds or so.</para>
    /// </summary>
    public void Show(double x, double z, double about, double at, double ahead)
    {
        using Timing timing = timedAs.Time();
        // Also when a question has given the Engine these fronts already: that drew nothing.
        if (outright != fronts.Outright) engine.DrawAtOnce();
        outright = fronts.Outright;
        near.Clear();
        fronts.Near(x, z, about, at / hour - PushedFronts.Dries, (at + ahead) / hour, near);
        bool same = revision == fronts.Revision && drawn.Count == near.Count;
        for (int i = 0; same && i < near.Count; i++) same = drawn[i] == near[i];
        if (same && near.All(front => front.Climate == climate)) return;
        drawn.Clear();
        drawn.AddRange(near);
        climate = near.Count > 0 ? near[0].Climate : null;
        given.Clear();
        foreach (Front front in near) given[front.Id] = front;
        Hand(given.Values);
    }

    private WeatherAir Ask(double x, double z, double hours)
    {
        near.Clear();
        fronts.Near(x, z, 0, hours - PushedFronts.Dries, hours, near);
        if (near.Find(front => front.Climate is not null && front.Climate != climate) is Front apart)
        {
            if (drawn.Count == 0)
            {
                // Nothing is drawn, so it may as well keep them.
                climate = apart.Climate;
                given.Clear();
                foreach (Front front in near) given[front.Id] = front;
                Hand(given.Values);
                return engine.Ask(x, z, hours);
            }
            // The weather of another climate than the one that is drawn. The Engine has it for as long as it takes to ask.
            Hand(near);
            WeatherAir air = engine.Ask(x, z, hours);
            Hand(given.Values);
            return air;
        }
        bool others = revision != fronts.Revision;
        if (others)
        {
            // Some that it has may be others by now. Those that are drawn are given again as they are.
            Front[] had = [.. drawn.Select(front => fronts.Find(front.Id)).OfType<Front>()];
            given.Clear();
            drawn.Clear();
            foreach (Front front in had) given[front.Id] = front;
        }
        foreach (Front front in near)
            if (!given.TryGetValue(front.Id, out Front? has) || has != front)
            {
                if (given.Count >= Most)
                {
                    given.Clear();
                    foreach (Front seen in drawn) given[seen.Id] = seen;
                    foreach (Front its in near) given[its.Id] = its;
                }
                given[front.Id] = front;
                others = true;
            }
        if (others) Hand(given.Values);
        return engine.Ask(x, z, hours);
    }

    private void Hand(IReadOnlyCollection<Front> all)
    {
        has = Told(all);
        engine.SetFronts(has);
        revision = fronts.Revision;
        Handed++;
    }

    /// <summary>Fronts as the Engine takes them.</summary>
    private static WeatherFrontsRequest Told(IEnumerable<Front> all)
    {
        WeatherTrack[] tracks = [.. all.SelectMany(front => front.Tracks())];
        WeatherPoint[] points = new WeatherPoint[tracks.Sum(track => track.Points.Length)];
        int count = 0;
        foreach (WeatherTrack track in tracks)
        {
            track.Points.CopyTo(points.AsMemory(count));
            count += track.Points.Length;
        }
        return new(tracks.Select(track => new WeatherFront(track.Brings, track.Radius, track.Core, track.BornHours, track.StepHours, (uint)track.Points.Length)).ToArray(), points);
    }

    private Stay Told(Stay stay) => stay with { From = stay.From * hour, Until = stay.Until * hour };
}
