using System.Numerics;

namespace RustyWorlds.Weather;

/// <summary>What somebody does to a front, for as long as they do it. It counts in hours, as fronts do.</summary>
/// <param name="Front">Which one (<see cref="Weather.Front.Id"/>).</param>
/// <param name="From">Since when.</param>
/// <param name="MetresAnHour">How fast it is pushed aside, on top of its own way.</param>
/// <param name="StrengthAnHour">How much of its strength it gains in an hour, or loses if it is below 0: -0.5 takes half of it away in one.</param>
/// <param name="By">Who does it, or with what, by the game's word for it.</param>
public sealed record Push(string Front, double From, Vector2 MetresAnHour, double StrengthAnHour = 0, string? By = null)
{
    /// <summary>When that ended, or null while it goes on.</summary>
    public double? Until { get; init; }

    /// <summary>Whether the front is gone from then on, with all its strength until just before it.</summary>
    public bool Ends { get; init; }

    /// <summary>For how many hours it has lasted by then.</summary>
    internal double Lasted(double hours) => Math.Max(0, Math.Min(hours, Until ?? double.PositiveInfinity) - From);
}

/// <summary>A front that somebody has called. It goes straight on.</summary>
/// <param name="Id">What it is called by.</param>
/// <param name="Kind">The name of its kind.</param>
/// <param name="X">Where its middle begins, in metres.</param>
/// <param name="Z">The same.</param>
/// <param name="MetresAnHour">Which way it goes, and how fast.</param>
/// <param name="Born">The hour at which it begins.</param>
/// <param name="Lasts">For how many hours.</param>
/// <param name="Radius">How far it reaches, in metres.</param>
/// <param name="By">Who called it, by the game's word for it.</param>
public sealed record CalledFront(string Id, string Kind, double X, double Z, Vector2 MetresAnHour, double Born, double Lasts, double Radius, string? By = null)
{
    /// <summary>Whether it is there with all its strength from its first hour to its last (<see cref="PushedFronts.Have"/>), and doesn't grow and fade like any other.</summary>
    public bool AtOnce { get; init; }
}

/// <summary>What was done to the weather, for a save. Nothing else of it needs one.</summary>
public sealed record PushedState(long Count, IReadOnlyList<CalledFront> Called, IReadOnlyList<Push> Pushes, double? KnownSince);

/// <summary>
/// The fronts of one of the three ways, and what somebody has done to them: turned one, weakened or strengthened it, or called one. It lasts as long as
/// its cause, and then the front goes on from where it is. Nothing that has been changes by it.
/// </summary>
/// <param name="fronts">Which fronts come by themselves.</param>
/// <param name="kinds">The kinds that can be called.</param>
public sealed class PushedFronts(IFronts fronts, params IReadOnlyList<WeatherKind> kinds) : IFronts
{
    /// <summary>The Engine lets wet ground dry for so long, in hours, and asks what fell in them.</summary>
    public const double Dries = 16;

    private readonly List<CalledFront> called = [];
    private readonly List<Push> pushes = [];

    // Everything that isn't as it would be by itself, as it is.
    private readonly Dictionary<string, Front> changed = [];
    private long count;

    public int Revision { get; private set; }
    public IReadOnlyList<double> Sudden { get; private set; } = [];
    public int Outright { get; private set; }
    public double KnownSince { get; private set; } = double.NegativeInfinity;
    public IReadOnlyList<Push> Pushes => pushes;
    public IReadOnlyList<CalledFront> Called => called;

    public void Near(double x, double z, double about, double from, double to, List<Front> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        int first = into.Count;
        fronts.Near(x, z, about, from, to, into);
        if (changed.Count == 0) return;
        for (int i = into.Count - 1; i >= first; i--)
        {
            if (!changed.TryGetValue(into[i].Id, out Front? front)) continue;
            // The weather of a climate stays in it, whatever is done to it.
            if (front.Climate is null) into.RemoveAt(i);
            else into[i] = front;
        }
        foreach (Front front in changed.Values) if (front.Climate is null && front.Touches(x, z, about, from, to)) into.Add(front);
    }

    public Front? Find(string id) => changed.TryGetValue(id, out Front? front) ? front : fronts.Find(id);

    /// <summary>Somebody begins to push a front at an hour, and does so until <see cref="Stop"/>.</summary>
    public Push Push(string front, double from, Vector2 metresAnHour, double strengthAnHour = 0, string? by = null)
    {
        if (Find(front) is null) throw new ArgumentException($"There is no front '{front}'.", nameof(front));
        Push push = new(front, from, metresAnHour, strengthAnHour, by);
        pushes.Add(push);
        Work(front);
        return push;
    }

    /// <summary>The cause is gone: the mast has fallen, the spell is over. Everything they pushed goes on from where it is by then.</summary>
    /// <returns>Whether they were pushing anything.</returns>
    public bool Stop(string by, double at)
    {
        bool any = false;
        for (int i = 0; i < pushes.Count; i++)
        {
            if (pushes[i].By != by || pushes[i].Until is not null) continue;
            pushes[i] = pushes[i] with { Until = Math.Max(at, pushes[i].From) };
            Work(pushes[i].Front);
            any = true;
        }
        return any;
    }

    /// <summary>
    /// Somebody calls a front. Where it begins is the game's to say: far enough off that it comes over the horizon like any other.
    /// </summary>
    public Front Call(WeatherKind kind, double x, double z, Vector2 metresAnHour, double born, double lasts, double radius, string? by = null)
    {
        ArgumentNullException.ThrowIfNull(kind);
        return Calls(kind, new("", kind.Name, x, z, metresAnHour, born, lasts, radius, by));
    }

    /// <summary>
    /// Has a kind of weather be over a place from an hour on, at once and out of a clear sky, for a developer or a picture. In play somebody calls a front that
    /// comes from afar (<see cref="Call"/>). Every other front that is over the place, or would come over it in that time, is gone from then on,
    /// wherever else it would have gone. What was before that hour stays as it was.
    /// </summary>
    /// <param name="kind">Which, or null for the sky as it is between the fronts.</param>
    /// <param name="x">The place, in metres.</param>
    /// <param name="z">The same.</param>
    /// <param name="from">From when, in hours. It needn't be one of the fixed moments: <see cref="Skies"/> has it from just then.</param>
    /// <param name="lasts">For how many hours.</param>
    /// <param name="radius">How far it reaches, in metres.</param>
    /// <param name="by">Who did it, by the game's word for it.</param>
    public void Have(WeatherKind? kind, double x, double z, double from, double lasts, double radius, string? by = null)
    {
        if (!(lasts > 0)) throw new ArgumentOutOfRangeException(nameof(lasts));
        if (!(radius > 0)) throw new ArgumentOutOfRangeException(nameof(radius));
        if (kind is not null) Known(kind);
        List<Front> there = [];
        Near(x, z, 0, from, from + lasts, there);
        foreach (Front front in there.Where(front => front.Ends > from))
        {
            pushes.Add(new(front.Id, from, default, By: by) { Until = from, Ends = true });
            Work(front.Id);
        }
        if (kind is not null) Calls(kind, new("", kind.Name, x, z, default, from, lasts, radius, by) { AtOnce = true });
        Outright++;
    }

    private void Known(WeatherKind kind)
    {
        if (!kinds.Contains(kind)) throw new ArgumentException($"'{kind.Name}' isn't among the kinds that can be called.", nameof(kind));
    }

    private Front Calls(WeatherKind kind, CalledFront call)
    {
        Known(kind);
        CalledFront one = call with { Id = $"called {++count}", Kind = kind.Name };
        called.Add(one);
        Work(one.Id);
        return changed[one.Id];
    }

    /// <summary>
    /// Lets go of what was done to fronts that are long gone. Whoever asks about hours in which one of them was there is told from now on that it isn't
    /// known (<see cref="KnownSince"/>).
    /// </summary>
    /// <param name="now">The hour it is.</param>
    /// <param name="keeps">For how many hours after a front it is still asked about, such as by tracks. If snow lies from what has fallen since the winter
    /// began, that is all of the winter. Never less than wet ground needs to dry.</param>
    public void Forget(double now, double keeps)
    {
        foreach (Front front in changed.Values.Where(front => front.EndsByItself + Math.Max(keeps, Dries) < now).ToArray())
        {
            changed.Remove(front.Id);
            called.RemoveAll(one => one.Id == front.Id);
            pushes.RemoveAll(push => push.Front == front.Id);
            KnownSince = Math.Max(KnownSince, front.EndsByItself);
            Look();
        }
    }

    public PushedState Read() => new(count, [.. called], [.. pushes], double.IsFinite(KnownSince) ? KnownSince : null);

    public void Restore(PushedState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        called.Clear();
        pushes.Clear();
        changed.Clear();
        called.AddRange(state.Called);
        pushes.AddRange(state.Pushes);
        (count, KnownSince) = (state.Count, state.KnownSince ?? double.NegativeInfinity);
        foreach (string id in called.Select(one => one.Id).Concat(pushes.Select(push => push.Front)).Distinct()) Work(id);
        Look();
        Outright++;
    }

    private void Work(string id)
    {
        // Another version of the game may not have the front or the kind any more, and then there is nothing to push.
        Front? own = called.Find(one => one.Id == id) is CalledFront call ? Of(call) : fronts.Find(id);
        if (own is null) changed.Remove(id);
        else changed[id] = own.With(pushes.Where(push => push.Front == id));
        Look();
    }

    private void Look()
    {
        // One that is replaced ends when it is replaced, and not when it would have.
        Sudden = [.. called.Where(one => one.AtOnce).SelectMany(one => changed.TryGetValue(one.Id, out Front? front) ? (double[])[front.Born, front.Ends] : []).Concat(pushes.Where(push => push.Ends).Select(push => push.From)).Distinct().Order()];
        Revision++;
    }

    private Front? Of(CalledFront call) => kinds.FirstOrDefault(kind => kind.Name == call.Kind) is not WeatherKind kind ? null
        : new Front(call.Id, kind, call.Born, call.Lasts,
            [new(call.X, call.Z, 1), new(call.X + call.MetresAnHour.X * call.Lasts, call.Z + call.MetresAnHour.Y * call.Lasts, 1)], call.Radius) { Grows = call.AtOnce ? 0 : .2, Fades = call.AtOnce ? 0 : .3 };
}
