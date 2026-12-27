using RustyWorlds.Time;

namespace RustyWorlds.Weather;

/// <summary>Lightning that strikes somewhere.</summary>
/// <param name="Front">The front it comes from.</param>
/// <param name="At">When, by the game's clock.</param>
/// <param name="X">Where, in metres.</param>
/// <param name="Z">The same.</param>
/// <param name="Draw">A number from 0 to 1 that is always the same for this strike, for whatever else the game draws about it.</param>
public readonly record struct Strike(Front Front, double At, double X, double Z, double Draw)
{
    /// <summary>How far off it is from a place, in metres.</summary>
    public double From(double x, double z) => Math.Sqrt((x - X) * (x - X) + (z - Z) * (z - Z));
}

/// <summary>
/// When and where the lightning of the fronts strikes (<see cref="WeatherKind.StrikesAnHour"/>). Each strike follows from the seed and its front, as the
/// front does from the seed and the clock. So it is the same for whoever stands under it, for whoever is far away, and in hours that passed at once, and
/// no save has anything of it. Where a front is weaker fewer strike, and one that is pushed takes its lightning along.
/// <para>By the day (<see cref="FrontsByDay"/>) the weather at the very place of a strike counts, however small the climate there is.</para>
/// <para>What a strike does is the game's (<see cref="Line"/>), and so is how it looks. Worlds says when its thunder is heard (<see cref="Thunder"/>).</para>
/// </summary>
/// <param name="fronts">Which fronts come.</param>
/// <param name="seed">Another one has other strikes under the same fronts.</param>
/// <param name="hour">How much of the game's clock is an hour: 3600 if it counts seconds.</param>
public sealed class Lightning(IFronts fronts, ulong seed, double hour)
{
    /// <summary>The ground is cut into squares and the time into pieces, so many metres and so short that at most every second one has a strike in it.</summary>
    private const double Square = 4000, Most = .5;

    /// <summary>How far ahead a line on the clock's list looks for the next one, in hours.</summary>
    private const double Ahead = 1;

    private readonly IFronts fronts = fronts ?? throw new ArgumentNullException(nameof(fronts));
    private readonly double hour = hour > 0 ? hour : throw new ArgumentOutOfRangeException(nameof(hour));
    private readonly List<Front> near = [], there = [];
    private readonly List<Strike> found = [];

    /// <summary>
    /// The most that strike by the day (<see cref="FrontsByDay"/>), counted as <see cref="WeatherKind.StrikesAnHour"/> is. Which climates lie about isn't
    /// known beforehand there, so as many places as this are tried, and each has a strike by the weather that it has. A kind with more is refused. Another
    /// number has other strikes. Fronts that pass over don't need it.
    /// </summary>
    public double MostByDay { get; init => field = value > 0 && double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(nameof(value)); } = 600;

    /// <summary>Changes whenever somebody has changed the fronts, and with them the strikes that are still to come.</summary>
    public int Revision => fronts.Revision;

    /// <summary>
    /// Adds every strike within so many metres of a place that comes after one time and not after another, in order. Asked for one stretch or for
    /// the pieces of it, it says the same.
    /// </summary>
    /// <param name="x">The place, in metres.</param>
    /// <param name="z">The same.</param>
    /// <param name="about">How far about it.</param>
    /// <param name="after">By the game's clock. A strike at that very moment isn't among them.</param>
    /// <param name="until">The same. One at that moment is.</param>
    /// <param name="into">What they are added to.</param>
    public void Between(double x, double z, double about, double after, double until, List<Strike> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        if (!(about >= 0)) throw new ArgumentOutOfRangeException(nameof(about));
        if (!(until > after)) return;
        int first = into.Count;
        near.Clear();
        fronts.Near(x, z, about, after / hour, until / hour, near);
        bool byClimate = false;
        foreach (Front front in near)
            if (front.Climate is not null) byClimate = true;
            else if (front.Kind.StrikesAnHour > 0)
                for (long i = Of(x - about); i <= Of(x + about); i++)
                    for (long k = Of(z - about); k <= Of(z + about); k++) In(front, i, k);
        // The weather of a climate lies over all the world as far as its front knows, so each place that is tried is asked about by itself.
        if (byClimate)
            for (long i = Of(x - about); i <= Of(x + about); i++)
                for (long k = Of(z - about); k <= Of(z + about); k++) In(null, i, k);
        if (into.Count - first > 1) into.Sort(first, into.Count - first, InOrder);

        static long Of(double metres) => (long)Math.Floor(metres / Square);

        // One square's strikes from a front, or from the weather of whatever climates lie in it. Each piece of time has one or none.
        void In(Front? front, long i, long k)
        {
            double anHour = (front?.Kind.StrikesAnHour ?? MostByDay) * (Square * Square / 1e8), pieces = Math.Max(1, Math.Ceiling(anHour / Most)), chance = anHour / pieces;
            ulong its = seed ^ Number(front?.Id ?? "by the day");
            long square = (i << 32) ^ (uint)k;
            double begins = Math.Max(after / hour, front?.Born ?? double.NegativeInfinity), ends = Math.Min(until / hour, front?.Ends ?? double.PositiveInfinity);
            for (long piece = (long)Math.Floor(begins * pieces), last = (long)Math.Floor(ends * pieces); piece <= last; piece++)
            {
                double there = Draws.Unit(its, square, piece);
                if (there >= chance) continue;
                // Never at the very edge of its piece, where rounding could put it into another.
                double hours = (piece + 1e-6 + Draw(1) * (1 - 2e-6)) / pieces, at = hours * hour;
                if (!(at > after && at <= until)) continue;
                double strikesX = (i + Draw(2)) * Square, strikesZ = (k + Draw(3)) * Square;
                if ((strikesX - x) * (strikesX - x) + (strikesZ - z) * (strikesZ - z) > about * about) continue;
                Front? of = front is null ? ByClimate(strikesX, strikesZ, hours, there / chance * MostByDay) : there < chance * front.Covers(strikesX, strikesZ, hours) ? front : null;
                if (of is not null) into.Add(new(of, at, strikesX, strikesZ, Draw(4)));

                double Draw(ulong which) => Draws.Unit(unchecked(its + which * Draws.Spread), square, piece);
            }
        }
    }

    /// <summary>The first strike within so many metres of a place that comes after one time and not after another, or null.</summary>
    public Strike? Next(double x, double z, double about, double after, double until)
    {
        for (double from = after; from < until; from += Ahead * hour)
        {
            found.Clear();
            Between(x, z, about, from, Math.Min(from + Ahead * hour, until), found);
            if (found.Count > 0) return found[0];
        }
        return null;
    }

    /// <summary>
    /// The strikes about a place as a line on the clock's list, for those that matter: a barn that burns, a tree that is split. They happen at their
    /// moments, also while hours pass at once. What is hit is the game's to say, and so is who is never hurt.
    /// </summary>
    /// <param name="name">The game's word for it.</param>
    /// <param name="x">The place, in metres.</param>
    /// <param name="z">The same.</param>
    /// <param name="about">How far about it: how far a tall tree draws them, or a whole town.</param>
    /// <param name="since">The time on the clock as the list is made, from a save too.</param>
    /// <param name="happens">Is given each.</param>
    public Due Line(string name, double x, double z, double about, double since, Action<Strike> happens)
    {
        ArgumentNullException.ThrowIfNull(happens);
        double done = since, looks = double.NaN;
        int revision = 0;
        Strike? next = null;
        return new Due(name, () =>
        {
            if (double.IsNaN(looks) || revision != Revision)
            {
                looks = done + Ahead * hour;
                (next, revision) = (Next(x, z, about, done, looks), Revision);
            }
            // Where there is none it looks again from there on.
            return next?.At ?? looks;
        }, at =>
        {
            Strike? was = next;
            (done, looks, next) = (at, double.NaN, null);
            if (was is { } strike) happens(strike);
        });
    }

    /// <summary>The weather of the climate there, if so many strikes an hour are fewer than it has, or null.</summary>
    private Front? ByClimate(double x, double z, double hours, double fewer)
    {
        there.Clear();
        fronts.Near(x, z, 0, hours, hours, there);
        foreach (Front one in there)
        {
            if (one.Climate is null) continue;
            if (one.Kind.StrikesAnHour > MostByDay)
                throw new InvalidOperationException($"The weather '{one.Kind.Name}' has {one.Kind.StrikesAnHour} strikes an hour, and by the day there are {MostByDay} at the most. Set Lightning.MostByDay.");
            if (fewer < one.Kind.StrikesAnHour * one.Covers(x, z, hours)) return one;
        }
        return null;
    }

    private static readonly Comparison<Strike> ByTime = (one, other) => one.At != other.At ? one.At.CompareTo(other.At) : one.X != other.X ? one.X.CompareTo(other.X) : one.Z.CompareTo(other.Z);
    private static readonly IComparer<Strike> InOrder = Comparer<Strike>.Create(ByTime);

    /// <summary>A number for a front's name, the same on every machine (FNV-1a).</summary>
    private static ulong Number(string id)
    {
        ulong number = 0xCBF2_9CE4_8422_2325UL;
        foreach (char one in id) number = unchecked((number ^ one) * 0x0000_0100_0000_01B3UL);
        return number;
    }
}
