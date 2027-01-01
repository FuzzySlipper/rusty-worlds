using System.Globalization;
using RustyWorlds.Actors;
using RustyWorlds.Towns;

namespace RustyWorlds.Days;

/// <summary>
/// A daily open window on a repeating day cycle, such as 08:00–20:00 or an overnight tavern window 18:00–02:00.
/// Times are in the game's own clock unit, with <see cref="DayLength"/> defaulting to 24 (hours).
/// </summary>
public readonly record struct OpeningHours
{
    /// <summary>Default length of one day in hours.</summary>
    public const double DefaultDayLength = 24.0;

    /// <summary>Creates a daily open window from <paramref name="opens"/> (inclusive) to <paramref name="closes"/> (exclusive).</summary>
    /// <param name="opens">Start of the open window within a day, in <c>[0, dayLength)</c>.</param>
    /// <param name="closes">End of the open window within a day, in <c>[0, dayLength]</c>. When less than <paramref name="opens"/>, the window wraps overnight across midnight. Equal values mean closed all day.</param>
    /// <param name="dayLength">Length of one full day in the game's clock unit (for example 24 for hours, 86400 for seconds).</param>
    public OpeningHours(double opens, double closes, double dayLength = DefaultDayLength)
    {
        if (!double.IsFinite(dayLength) || dayLength <= 0) throw new ArgumentOutOfRangeException(nameof(dayLength), dayLength, "Day length must be finite and positive.");
        if (!double.IsFinite(opens) || opens < 0 || opens >= dayLength) throw new ArgumentOutOfRangeException(nameof(opens), opens, "Opening time must lie in [0, dayLength).");
        if (!double.IsFinite(closes) || closes < 0 || closes > dayLength) throw new ArgumentOutOfRangeException(nameof(closes), closes, "Closing time must lie in [0, dayLength].");
        (Opens, Closes, DayLength) = (opens, closes, dayLength);
    }

    /// <summary>When the open window begins within each day, in <c>[0, DayLength)</c>.</summary>
    public double Opens { get; }

    /// <summary>When the open window ends within each day, in <c>[0, DayLength]</c>.</summary>
    public double Closes { get; }

    /// <summary>Length of one full day in the game's clock unit.</summary>
    public double DayLength { get; }

    /// <summary>Whether the open window wraps past midnight into the next day.</summary>
    public bool WrapsOvernight => Opens > Closes;

    /// <summary>Whether this schedule is closed all day.</summary>
    public bool IsAlwaysClosed => Opens == Closes;

    /// <summary>Whether this schedule is open all day.</summary>
    public bool IsAlwaysOpen => Opens == 0 && Closes == DayLength;

    /// <summary>Closed all day.</summary>
    public static OpeningHours Closed(double dayLength = DefaultDayLength) => new(0, 0, dayLength);

    /// <summary>Open all day.</summary>
    public static OpeningHours AlwaysOpen(double dayLength = DefaultDayLength) => new(0, dayLength, dayLength);

    /// <summary>Whole day index containing <paramref name="at"/>, consistent across negative and positive times.</summary>
    public long DayOf(double at) => DayIndex(at, DayLength);

    /// <summary>Whole day index containing <paramref name="at"/> for a given <paramref name="dayLength"/>.</summary>
    public static long DayOf(double at, double dayLength = DefaultDayLength) => DayIndex(at, dayLength);

    /// <summary>Time elapsed since the start of the day containing <paramref name="at"/>, in <c>[0, DayLength)</c>.</summary>
    public double TimeOfDay(double at)
    {
        double tod = at - DayIndex(at, DayLength) * DayLength;
        return tod < 0 || tod >= DayLength ? 0 : tod;
    }

    /// <summary>
    /// Whether this window is open at <paramref name="at"/>.
    /// Compares <paramref name="at"/> directly against the day's absolute <c>dayStart + Opens</c> and <c>dayStart + Closes</c>
    /// boundaries so fractional hours stay exact with <see cref="NextOpenAfter"/> and <see cref="NextCloseAfter"/> on every day.
    /// </summary>
    public bool IsOpen(double at)
    {
        if (IsAlwaysClosed) return false;
        if (IsAlwaysOpen) return true;
        double dayStart = DayIndex(at, DayLength) * DayLength;
        double openAt = dayStart + Opens;
        double closeAt = dayStart + Closes;
        return WrapsOvernight ? at >= openAt || at < closeAt : at >= openAt && at < closeAt;
    }

    /// <summary>
    /// The continuous <c>[Start, End)</c> open interval containing <paramref name="at"/>, or null when closed.
    /// For overnight windows, both sides of midnight return the same continuous interval so schedules stay steady across 00:00.
    /// </summary>
    public (double Start, double End)? CurrentWindow(double at)
    {
        if (IsAlwaysClosed) return null;
        long day = DayIndex(at, DayLength);
        double dayStart = day * DayLength;
        if (IsAlwaysOpen) return (dayStart, (day + 1) * DayLength);
        double openAt = dayStart + Opens;
        double closeAt = dayStart + Closes;
        if (!WrapsOvernight)
            return at >= openAt && at < closeAt ? (openAt, closeAt) : null;
        if (at >= openAt) return (openAt, (day + 1) * DayLength + Closes);
        if (at < closeAt) return ((day - 1) * DayLength + Opens, closeAt);
        return null;
    }

    /// <summary>The next opening boundary strictly after <paramref name="at"/>, or <see cref="double.PositiveInfinity"/> when always open or closed.</summary>
    public double NextOpenAfter(double at)
    {
        if (IsAlwaysClosed || IsAlwaysOpen) return double.PositiveInfinity;
        long day = DayIndex(at, DayLength);
        double candidate = day * DayLength + Opens;
        if (candidate <= at) candidate = (day + 1) * DayLength + Opens;
        return candidate;
    }

    /// <summary>The next closing boundary strictly after <paramref name="at"/>, or <see cref="double.PositiveInfinity"/> when always open or closed.</summary>
    public double NextCloseAfter(double at)
    {
        if (IsAlwaysClosed || IsAlwaysOpen) return double.PositiveInfinity;
        long day = DayIndex(at, DayLength);
        double candidate = day * DayLength + Closes;
        if (candidate <= at) candidate = (day + 1) * DayLength + Closes;
        return candidate;
    }

    /// <summary>The next open-to-closed or closed-to-open transition strictly after <paramref name="at"/>, or <see cref="double.PositiveInfinity"/> if never changing.</summary>
    public double NextChange(double at)
    {
        if (IsAlwaysClosed || IsAlwaysOpen) return double.PositiveInfinity;
        return IsOpen(at) ? NextCloseAfter(at) : NextOpenAfter(at);
    }

    /// <summary>Formats a time-of-day within <see cref="DayLength"/> as a 24-hour <c>HH:mm</c> string (for example <c>"08:00"</c>).</summary>
    public static string FormatTime(double timeOfDay, double dayLength = DefaultDayLength)
    {
        double normalized = ((timeOfDay % dayLength) + dayLength) % dayLength;
        int totalMinutes = (int)Math.Round(normalized / dayLength * 24.0 * 60.0) % (24 * 60);
        int hour = totalMinutes / 60;
        int minute = totalMinutes % 60;
        return string.Create(CultureInfo.InvariantCulture, $"{hour:00}:{minute:00}");
    }

    internal static long DayIndex(double at, double dayLength)
    {
        long day = (long)Math.Floor(at / dayLength);
        while ((day + 1) * dayLength <= at) day++;
        while (day * dayLength > at) day--;
        return day;
    }
}

/// <summary>Deterministic per-person daily draws in <c>[0, 1)</c> so jitter and attendance stay repeatable across time jumps and saves.</summary>
public static class DayDraw
{
    /// <summary>A uniform value in <c>[0, 1)</c> derived purely from <paramref name="who"/>, <paramref name="day"/>, and <paramref name="salt"/>.</summary>
    public static double Unit(ActorId who, long day, ulong salt = 0)
    {
        ulong hash = Seeker.DrawOf(who, day) ^ unchecked(salt * 0x9E3779B97F4A7C15UL);
        hash = unchecked((hash ^ (hash >> 30)) * 0xBF58476D1CE4E5B9UL);
        hash = unchecked((hash ^ (hash >> 27)) * 0x94D049BB133111EBUL);
        hash ^= hash >> 31;
        return (hash >> 11) * (1.0 / (1UL << 53));
    }
}
