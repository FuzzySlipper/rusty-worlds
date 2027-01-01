using RustyWorlds.Actors;

namespace RustyWorlds.Days;

/// <summary>What a game decides about who visits evening social hubs (such as taverns or halls) and where they prefer to go.</summary>
public interface ISocialVisitRules
{
    /// <summary>Whether <paramref name="who"/> is eligible to visit right now (for example off-duty shopkeepers and workers, not sleeping or on watch).</summary>
    bool MayVisit(ActorId who, double at);

    /// <summary>Ordered choices for the visit (for example tavern chairs first, secondary hub second, and home fallback last). Return null if they have nowhere to go.</summary>
    InTown? HubFor(ActorId who, double at);

    /// <summary>Probability in <c>[0, 1]</c> that <paramref name="who"/> feels like visiting on <paramref name="sessionDay"/>. Defaults to 1.</summary>
    double ChanceOf(ActorId who, long sessionDay) => 1.0;

    /// <summary>Words describing what they are doing during the visit.</summary>
    string Does(ActorId who, double at) => "spends the evening out";
}

/// <summary>
/// Reusable <see cref="Reason"/> rule for off-hours shopkeepers and workers visiting evening social hubs (such as taverns).
/// Uses <see cref="OpeningHours"/> (including overnight wrap-around), optional <see cref="IDayOverride"/> closures/extensions,
/// deterministic daily attendance and arrival/departure jitter, and <see cref="Towns.Town"/> capacity sharing so no two people
/// share a spot and full hubs fall back cleanly.
/// </summary>
public sealed class SocialVisits
{
    private const ulong AttendSalt = 0x534F4349414C31UL;
    private const ulong ArriveSalt = 0x534F4349414C32UL;
    private const ulong DepartSalt = 0x534F4349414C33UL;

    private readonly OpeningHours window;
    private readonly ISocialVisitRules rules;

    /// <param name="window">Regular daily (or overnight) window when social visits occur.</param>
    /// <param name="rules">Eligibility, preferred social hub choices/fallbacks, and attendance chance.</param>
    public SocialVisits(OpeningHours window, ISocialVisitRules rules)
    {
        this.window = window;
        this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
    }

    /// <summary>The regular social-visit window.</summary>
    public OpeningHours Window => window;

    /// <summary>Optional day overrides consulted for <see cref="HubId"/> (for example curfews closing the hub or festivals extending hours).</summary>
    public IDayOverride? Overrides { get; init; }

    /// <summary>Optional door or building identifier checked against <see cref="Overrides"/> to adjust hub hours.</summary>
    public string? HubId { get; init; }

    /// <summary>Maximum per-person delay after window open before arriving, in clock units.</summary>
    public double MaxArrivalJitter
    {
        get;
        init => field = double.IsFinite(value) && value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>Maximum per-person early departure before window close, in clock units.</summary>
    public double MaxDepartureJitter
    {
        get;
        init => field = double.IsFinite(value) && value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>Whether social visits are shared out as part of the usual day (default true).</summary>
    public bool IsUsual { get; init; } = true;

    /// <summary>Whether <paramref name="who"/> decides to attend during the session starting on <paramref name="sessionDay"/>.</summary>
    public bool Attends(ActorId who, long sessionDay)
    {
        double chance = Math.Clamp(rules.ChanceOf(who, sessionDay), 0.0, 1.0);
        return chance > 0.0 && (chance >= 1.0 || DayDraw.Unit(who, sessionDay, AttendSalt) < chance);
    }

    /// <summary>
    /// The effective <c>[Arrive, Depart)</c> visit interval for <paramref name="who"/> during the active window containing <paramref name="at"/>,
    /// or null when the hub is closed or <paramref name="who"/> is not attending this session. Allocates nothing.
    /// </summary>
    public (double Arrive, double Depart)? SessionFor(ActorId who, double at)
    {
        OpeningHours effective = EffectiveWindow(at);
        if (effective.CurrentWindow(at) is not (double start, double end)) return null;
        long sessionDay = effective.DayOf(start);
        if (!Attends(who, sessionDay)) return null;
        double span = end - start;
        double maxArrive = Math.Min(MaxArrivalJitter, span * 0.45);
        double maxDepart = Math.Min(MaxDepartureJitter, span * 0.45);
        double arrive = maxArrive > 0 ? start + maxArrive * DayDraw.Unit(who, sessionDay, ArriveSalt) : start;
        double depart = maxDepart > 0 ? end - maxDepart * DayDraw.Unit(who, sessionDay, DepartSalt) : end;
        return (arrive, depart);
    }

    /// <summary>Whether <paramref name="who"/> is actively visiting a social hub at <paramref name="at"/>. Allocates nothing.</summary>
    public bool IsVisiting(ActorId who, double at) =>
        SessionFor(who, at) is (double arrive, double depart) && at >= arrive && at < depart && rules.MayVisit(who, at);

    /// <summary>Evaluates this rule for <paramref name="who"/> at <paramref name="at"/>.</summary>
    public Stay? Ask(ActorId who, double at)
    {
        if (SessionFor(who, at) is not (double arrive, double depart) || at < arrive || at >= depart) return null;
        if (!rules.MayVisit(who, at)) return null;
        if (rules.HubFor(who, at) is not InTown hub) return null;
        return new Stay(rules.Does(who, at), Ends.On(depart)) { InTown = hub };
    }

    /// <summary>Adapts this rule as a <see cref="Reason"/> line for <see cref="Reasons"/>.</summary>
    public Reason AsReason(string name = "evening social visit") => new(name, Ask) { IsUsual = IsUsual };

    /// <summary>
    /// Helper for <see cref="ISocialVisitRules.MayVisit"/>: returns true when a worker's shop or post is closed at <paramref name="at"/>,
    /// honouring an optional <see cref="IDayOverride"/> (for example a holiday closing the shop early or all day).
    /// </summary>
    public static bool IsOffDuty(OpeningHours workHours, double at, IDayOverride? dayOverride = null, string? workplaceId = null)
    {
        OpeningHours effective = dayOverride is not null && workplaceId is not null && dayOverride.HoursFor(workplaceId, at, workHours.DayOf(at)) is HoursOverride over
            ? over.Hours
            : workHours;
        return !effective.IsOpen(at);
    }

    private OpeningHours EffectiveWindow(double at) =>
        Overrides is not null && HubId is not null && Overrides.HoursFor(HubId, at, window.DayOf(at)) is HoursOverride over
            ? over.Hours
            : window;
}
