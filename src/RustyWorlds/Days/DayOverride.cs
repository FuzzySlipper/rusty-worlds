using RustyWorlds.Actors;

namespace RustyWorlds.Days;

/// <summary>
/// Overrides a door or building's regular opening hours on a special day (holiday, festival, market day, curfew).
/// </summary>
/// <param name="Hours">Replacement opening hours (use <see cref="OpeningHours.Closed"/> for all-day closure, or <see cref="OpeningHours.AlwaysOpen"/> for open all day).</param>
/// <param name="WhyClosed">Optional refusal text shown when locked under this override (for example <c>"Closed for Harvest Day."</c>). Null falls back to the door's normal closed message.</param>
public readonly record struct HoursOverride(OpeningHours Hours, string? WhyClosed = null);

/// <summary>
/// Lightweight, composable hook that lets a game layer holidays, festivals, market days, or emergency curfews onto
/// both daily schedules (<see cref="Reasons"/>) and scheduled opening-hours door locks without duplicating the schedule engine.
/// </summary>
public interface IDayOverride
{
    /// <summary>Name of this override (for example <c>"holiday"</c> or <c>"curfew"</c>).</summary>
    string Name { get; }

    /// <summary>
    /// Optional schedule override for <paramref name="who"/> at <paramref name="at"/> (on <paramref name="day"/>).
    /// Return null to let the next override or regular schedule apply (for example, guards staying on watch during a curfew).
    /// </summary>
    Stay? StayFor(ActorId who, double at, long day) => null;

    /// <summary>
    /// Optional opening-hours override for a door or building at <paramref name="at"/> (on <paramref name="day"/>).
    /// Return null to keep regular opening hours. Implementations queried on hot paths (pointing at a door) should avoid allocating.
    /// </summary>
    HoursOverride? HoursFor(string doorOrBuilding, double at, long day) => null;

    /// <summary>
    /// Optional next moment strictly after <paramref name="at"/> at which <see cref="HoursFor"/> may change for
    /// <paramref name="doorOrBuilding"/> (for example the start or end of an intraday curfew such as 12:00 or 15:00).
    /// Return null when this override only changes on whole-day boundaries or never changes.
    /// </summary>
    double? NextHoursChange(string doorOrBuilding, double at) => null;
}

/// <summary>Delegate-backed <see cref="IDayOverride"/> for concise holiday, festival, market-day, or curfew rules.</summary>
public sealed class DayOverride : IDayOverride
{
    private readonly Func<ActorId, double, long, Stay?>? stayFor;
    private readonly Func<string, double, long, HoursOverride?>? hoursFor;
    private readonly Func<string, double, double?>? nextHoursChange;

    /// <param name="name">Name of this override.</param>
    /// <param name="stayFor">Optional schedule override callback.</param>
    /// <param name="hoursFor">Optional opening-hours override callback.</param>
    /// <param name="nextHoursChange">Optional intraday transition callback returning the next moment strictly after <c>at</c> when <paramref name="hoursFor"/> may change.</param>
    public DayOverride(
        string name,
        Func<ActorId, double, long, Stay?>? stayFor = null,
        Func<string, double, long, HoursOverride?>? hoursFor = null,
        Func<string, double, double?>? nextHoursChange = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        this.stayFor = stayFor;
        this.hoursFor = hoursFor;
        this.nextHoursChange = nextHoursChange;
    }

    public string Name { get; }

    public Stay? StayFor(ActorId who, double at, long day) => stayFor?.Invoke(who, at, day);

    public HoursOverride? HoursFor(string doorOrBuilding, double at, long day) => hoursFor?.Invoke(doorOrBuilding, at, day);

    public double? NextHoursChange(string doorOrBuilding, double at) => nextHoursChange?.Invoke(doorOrBuilding, at);

    /// <summary>Wraps any <see cref="IDayOverride"/> as a <see cref="Reason"/> for <see cref="Reasons"/>.</summary>
    /// <param name="dayOverride">The override to adapt.</param>
    /// <param name="name">Reason name in <see cref="Reasons"/>; defaults to <see cref="IDayOverride.Name"/>.</param>
    /// <param name="dayLength">Length of one day in the game's clock unit.</param>
    /// <param name="isUsual">Whether it counts as part of the usual day (true for holidays/feasts; false for call-away curfews).</param>
    public static Reason AsReason(IDayOverride dayOverride, string? name = null, double dayLength = OpeningHours.DefaultDayLength, bool isUsual = true)
    {
        ArgumentNullException.ThrowIfNull(dayOverride);
        if (!double.IsFinite(dayLength) || dayLength <= 0) throw new ArgumentOutOfRangeException(nameof(dayLength), dayLength, "Day length must be finite and positive.");
        return new Reason(string.IsNullOrWhiteSpace(name) ? dayOverride.Name : name, (who, at) => dayOverride.StayFor(who, at, OpeningHours.DayOf(at, dayLength))) { IsUsual = isUsual };
    }
}

/// <summary>
/// Ordered list of <see cref="IDayOverride"/> rules. The first override returning a non-null answer wins, matching <see cref="Reasons"/>.
/// Queries iterate without allocating so the same instance can feed both <see cref="Reasons"/> and scheduled door locks.
/// </summary>
public sealed class DayOverrides : IDayOverride
{
    private readonly List<IDayOverride> list = [];

    public DayOverrides(params IEnumerable<IDayOverride> overrides)
    {
        ArgumentNullException.ThrowIfNull(overrides);
        foreach (IDayOverride one in overrides) Add(one);
    }

    public string Name { get; init; } = "a special day";

    /// <summary>Registered overrides in priority order (first wins).</summary>
    public IReadOnlyList<IDayOverride> All => list;

    /// <summary>Adds an override to the end of the list (or replaces an existing override with the same name).</summary>
    public void Add(IDayOverride dayOverride)
    {
        ArgumentNullException.ThrowIfNull(dayOverride);
        for (int i = 0; i < list.Count; i++)
            if (string.Equals(list[i].Name, dayOverride.Name, StringComparison.Ordinal))
            {
                list[i] = dayOverride;
                return;
            }
        list.Add(dayOverride);
    }

    /// <summary>Inserts an override at the front so it takes precedence over existing overrides (replacing any existing entry with the same name).</summary>
    public void Prepend(IDayOverride dayOverride)
    {
        ArgumentNullException.ThrowIfNull(dayOverride);
        Remove(dayOverride.Name);
        list.Insert(0, dayOverride);
    }

    /// <summary>Removes an override by name.</summary>
    public bool Remove(string name)
    {
        for (int i = 0; i < list.Count; i++)
            if (string.Equals(list[i].Name, name, StringComparison.Ordinal))
            {
                list.RemoveAt(i);
                return true;
            }
        return false;
    }

    /// <summary>Removes all overrides.</summary>
    public void Clear() => list.Clear();

    public Stay? StayFor(ActorId who, double at, long day)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i].StayFor(who, at, day) is Stay stay) return stay;
        return null;
    }

    public HoursOverride? HoursFor(string doorOrBuilding, double at, long day)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i].HoursFor(doorOrBuilding, at, day) is HoursOverride hours) return hours;
        return null;
    }

    public double? NextHoursChange(string doorOrBuilding, double at)
    {
        double? earliest = null;
        for (int i = 0; i < list.Count; i++)
            if (list[i].NextHoursChange(doorOrBuilding, at) is double next && double.IsFinite(next) && next > at && !(next >= earliest))
                earliest = next;
        return earliest;
    }

    /// <summary>Resolves effective opening hours for <paramref name="doorOrBuilding"/> at <paramref name="at"/>, applying the first matching override.</summary>
    public OpeningHours ResolveHours(string doorOrBuilding, OpeningHours regular, double at, out string? whyClosed)
    {
        if (HoursFor(doorOrBuilding, at, regular.DayOf(at)) is HoursOverride over)
        {
            whyClosed = over.WhyClosed;
            return over.Hours;
        }
        whyClosed = null;
        return regular;
    }

    /// <summary>Adapts this composite override list as a <see cref="Reason"/> for <see cref="Reasons"/>.</summary>
    public Reason AsReason(string? name = null, double dayLength = OpeningHours.DefaultDayLength, bool isUsual = true) =>
        DayOverride.AsReason(this, name ?? Name, dayLength, isUsual);
}
