using RustyWorlds.Actors;
using RustyWorlds.Weather;

namespace RustyWorlds.Days;

/// <summary>
/// Snapshot of outdoor weather severity at a moment, for <see cref="WeatherShelter"/>.
/// </summary>
/// <param name="Severity">Intensity of bad weather (such as rain mm/h or normalized 0..1 storm cover). Zero or negative means fair weather.</param>
/// <param name="Since">When this bad-weather spell began (used for per-person entry jitter). Null when unknown.</param>
/// <param name="Until">When this bad-weather spell ends, or null when only known as "until the weather clears".</param>
/// <param name="LastEnded">When the most recent bad-weather spell ended, allowing people to linger briefly indoors after the rain stops before stepping back out.</param>
public readonly record struct WeatherReading(double Severity, double? Since = null, double? Until = null, double? LastEnded = null);

/// <summary>Plain-value save state for <see cref="WeatherShelter"/> so actors who entered shelter stay sheltered across reloads.</summary>
/// <param name="SpellSince">Start time of the active bad-weather spell when known, or null.</param>
/// <param name="Sheltering">Actors currently sheltered for the active spell, ordered by <see cref="ActorId"/>.</param>
public sealed record WeatherShelterState(double? SpellSince, IReadOnlyList<ActorId> Sheltering);

/// <summary>What a game decides about who seeks shelter in bad weather and where they go.</summary>
public interface IWeatherShelterRules
{
    /// <summary>
    /// Whether <paramref name="who"/> is exposed outdoors at <paramref name="at"/> and should seek shelter.
    /// <para>Games may evaluate this against the person's underlying outdoor routine OR against their current physical position:
    /// once <see cref="WeatherShelter.Advance(double, IEnumerable{ActorId})"/> (invoked automatically by <see cref="Reasons.Begin"/>
    /// and <see cref="Reasons.Settle"/>) admits someone into shelter during a bad-weather spell, it retains them while
    /// <see cref="RemainsSheltered"/> returns true so arriving indoors does not immediately cancel sheltering.</para>
    /// </summary>
    bool NeedsShelter(ActorId who, double at);

    /// <summary>
    /// Whether someone who already entered shelter during the active weather spell should remain sheltered at <paramref name="at"/>.
    /// Defaults to true until the weather clears (and any leave jitter expires); override to release people early (for example at bedtime).
    /// </summary>
    bool RemainsSheltered(ActorId who, double at) => true;

    /// <summary>Ordered shelter choices (for example nearest inn, then home, then fallback). Return null if this person has nowhere to shelter.</summary>
    InTown? ShelterFor(ActorId who, double at);

    /// <summary>Words describing what they are doing while sheltering.</summary>
    string Does(ActorId who, double at) => "shelters from the weather";
}

/// <summary>
/// Reusable <see cref="Reason"/> rule for outdoor people sheltering indoors during bad weather.
/// Supports configurable severity thresholds, deterministic per-person enter/leave jitter (so a crowd doesn't snap indoors
/// in lockstep), active-spell shelter retention committed during settlement (<see cref="Advance(double, IEnumerable{ActorId})"/>,
/// <see cref="Reasons.Begin"/>, <see cref="Reasons.Settle"/>) while keeping <see cref="IsSheltering(ActorId, double)"/> and
/// <see cref="Ask"/> strictly read-only, and clean capacity/fallback sharing through <see cref="Reasons"/> and <see cref="Towns.Town"/>.
/// </summary>
public sealed class WeatherShelter
{
    private const ulong EnterSalt = 0x5745415448455231UL;
    private const ulong LeaveSalt = 0x5745415448455232UL;

    private readonly IWeatherShelterRules rules;
    private readonly Func<double, WeatherReading> weather;
    private readonly HashSet<ActorId> sheltering = [];
    private readonly List<ActorId> pruneScratch = [];
    private bool inSpell;
    private double? activeSpellSince;

    /// <param name="rules">Who needs shelter and where they prefer to go.</param>
    /// <param name="weather">Reads weather severity at a world-clock moment.</param>
    public WeatherShelter(IWeatherShelterRules rules, Func<double, WeatherReading> weather)
    {
        this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
        this.weather = weather ?? throw new ArgumentNullException(nameof(weather));
    }

    /// <summary>Minimum <see cref="WeatherReading.Severity"/> that sends exposed people indoors.</summary>
    public double Threshold
    {
        get;
        init => field = double.IsFinite(value) && value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    } = 0.25;

    /// <summary>Maximum per-person delay after bad weather begins before heading indoors, in clock units (0 disables jitter).</summary>
    public double MaxEnterJitter
    {
        get;
        init => field = double.IsFinite(value) && value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>Maximum per-person linger delay after bad weather clears before stepping back out, in clock units (0 disables linger).</summary>
    public double MaxLeaveJitter
    {
        get;
        init => field = double.IsFinite(value) && value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>Length of one day in clock units, used for deterministic daily jitter draws.</summary>
    public double DayLength
    {
        get;
        init => field = double.IsFinite(value) && value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    } = OpeningHours.DefaultDayLength;

    /// <summary>Cause text used in <see cref="Ends.When"/>.</summary>
    public string UntilCleared
    {
        get;
        init => field = string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("Cause must not be blank.", nameof(value)) : value;
    } = "the weather clears";

    /// <summary>Whether sheltering is shared out as part of the usual day (true) or claimed as a guest spot via <see cref="Reasons.Settle"/> (false).</summary>
    public bool IsUsual { get; init; } = true;

    /// <summary>Whether <paramref name="who"/> is currently retained in shelter for the active weather spell.</summary>
    public bool IsActivelySheltering(ActorId who) => sheltering.Contains(who);

    /// <summary>Deterministic reaction delay for <paramref name="who"/> on <paramref name="day"/> before heading indoors.</summary>
    public double EnterDelayOf(ActorId who, long day) => MaxEnterJitter <= 0 ? 0 : MaxEnterJitter * DayDraw.Unit(who, day, EnterSalt);

    /// <summary>Deterministic linger delay for <paramref name="who"/> on <paramref name="day"/> after bad weather clears.</summary>
    public double LeaveDelayOf(ActorId who, long day) => MaxLeaveJitter <= 0 ? 0 : MaxLeaveJitter * DayDraw.Unit(who, day, LeaveSalt);

    /// <summary>
    /// Commits active-spell shelter admissions and releases at <paramref name="at"/> for <paramref name="people"/>.
    /// Invoked automatically during <see cref="Reasons.Begin"/> and <see cref="Reasons.Settle"/>, or explicitly when weather advances.
    /// </summary>
    public void Advance(double at, IReadOnlyList<ActorId> people)
    {
        ArgumentNullException.ThrowIfNull(people);
        WeatherReading reading = weather(at);
        if (PrepareAdvance(reading))
        {
            for (int i = 0; i < people.Count; i++) UpdateActor(people[i], at, reading);
            FinishAdvance(at, reading);
        }
    }

    /// <inheritdoc cref="Advance(double, IReadOnlyList{ActorId})"/>
    public void Advance(double at, IEnumerable<ActorId> people)
    {
        ArgumentNullException.ThrowIfNull(people);
        if (people is IReadOnlyList<ActorId> list)
        {
            Advance(at, list);
            return;
        }
        WeatherReading reading = weather(at);
        if (PrepareAdvance(reading))
        {
            foreach (ActorId who in people) UpdateActor(who, at, reading);
            FinishAdvance(at, reading);
        }
    }

    /// <summary>
    /// Whether <paramref name="who"/> should be sheltering at <paramref name="at"/>.
    /// Strictly read-only (never mutates active shelter retention or <see cref="Read"/>) and allocates nothing in steady state.
    /// </summary>
    public bool IsSheltering(ActorId who, double at) => IsSheltering(who, at, out _);

    /// <summary>
    /// Whether <paramref name="who"/> should be sheltering at <paramref name="at"/>, along with the expected end moment if known.
    /// Strictly read-only (never mutates active shelter retention or <see cref="Read"/>).
    /// </summary>
    public bool IsSheltering(ActorId who, double at, out double? until)
    {
        WeatherReading reading = weather(at);
        if (reading.Severity >= Threshold)
        {
            long day = OpeningHours.DayOf(reading.Since ?? at, DayLength);
            if (reading.Since is double since && at < since + EnterDelayOf(who, day))
            {
                until = null;
                return false;
            }

            bool retained = IsRetainedForSpell(who, reading.Since);
            bool sheltered = retained ? rules.RemainsSheltered(who, at) : rules.NeedsShelter(who, at);
            if (!sheltered)
            {
                until = null;
                return false;
            }

            until = reading.Until is double end ? end + LeaveDelayOf(who, OpeningHours.DayOf(end, DayLength)) : null;
            return true;
        }

        if (MaxLeaveJitter > 0 && reading.LastEnded is double ended)
        {
            double leaveAt = ended + LeaveDelayOf(who, OpeningHours.DayOf(ended, DayLength));
            if (at >= ended && at < leaveAt)
            {
                bool stays = sheltering.Contains(who) ? rules.RemainsSheltered(who, at) : rules.NeedsShelter(who, at);
                if (stays)
                {
                    until = leaveAt;
                    return true;
                }
            }
        }

        until = null;
        return false;
    }

    /// <summary>Next jittered shelter enter or leave moment strictly after <paramref name="at"/> for <paramref name="who"/>, if known.</summary>
    public double? NextChangeFor(ActorId who, double at)
    {
        WeatherReading reading = weather(at);
        if (reading.Severity >= Threshold)
        {
            if (reading.Since is double since)
            {
                double enterAt = since + EnterDelayOf(who, OpeningHours.DayOf(since, DayLength));
                if (enterAt > at && rules.NeedsShelter(who, enterAt)) return enterAt;
            }
            if (reading.Until is double end && (IsRetainedForSpell(who, reading.Since) || rules.NeedsShelter(who, at)))
            {
                double leaveAt = end + LeaveDelayOf(who, OpeningHours.DayOf(end, DayLength));
                if (leaveAt > at) return leaveAt;
            }
            return null;
        }
        if (MaxLeaveJitter > 0 && reading.LastEnded is double ended && (sheltering.Contains(who) || rules.NeedsShelter(who, at)))
        {
            double leaveAt = ended + LeaveDelayOf(who, OpeningHours.DayOf(ended, DayLength));
            if (leaveAt > at) return leaveAt;
        }
        return null;
    }

    /// <summary>Earliest jittered shelter transition strictly after <paramref name="at"/> across <paramref name="people"/> (for scheduling clock wakeups).</summary>
    public double? NextChange(IReadOnlyList<ActorId> people, double at)
    {
        ArgumentNullException.ThrowIfNull(people);
        double? earliest = null;
        for (int i = 0; i < people.Count; i++)
            if (NextChangeFor(people[i], at) is double next && !(next >= earliest)) earliest = next;
        return earliest;
    }

    /// <summary>Evaluates this rule for <paramref name="who"/> at <paramref name="at"/>. Strictly read-only.</summary>
    public Stay? Ask(ActorId who, double at)
    {
        if (!IsSheltering(who, at, out double? until)) return null;
        if (rules.ShelterFor(who, at) is not InTown shelter) return null;
        return new Stay(rules.Does(who, at), until is double end ? Ends.When(UntilCleared, end) : Ends.When(UntilCleared)) { InTown = shelter };
    }

    /// <summary>Adapts this rule as a <see cref="Reason"/> line for <see cref="Reasons"/>, committing retention updates during <see cref="Reasons.Begin"/> and <see cref="Reasons.Settle"/>.</summary>
    public Reason AsReason(string name = "weather shelter") => new(name, Ask) { IsUsual = IsUsual, OnSettle = Advance };

    /// <summary>Clears active shelter retention state.</summary>
    public void Clear()
    {
        sheltering.Clear();
        inSpell = false;
        activeSpellSince = null;
    }

    /// <summary>Plain-value snapshot of active sheltering state for saving.</summary>
    public WeatherShelterState Read() => new(activeSpellSince, [.. sheltering.Order()]);

    /// <summary>Restores active sheltering state from a save.</summary>
    public void Restore(WeatherShelterState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        sheltering.Clear();
        foreach (ActorId who in state.Sheltering) sheltering.Add(who);
        activeSpellSince = state.SpellSince;
        inSpell = state.SpellSince is not null || sheltering.Count > 0;
    }

    /// <summary>
    /// Creates a weather callback backed by <see cref="Skies"/> at a town position <c>(x, z)</c>.
    /// Uses <see cref="Skies.Strongest"/> so <see cref="WeatherReading.Since"/> and <see cref="WeatherReading.Until"/> come straight from the active front.
    /// </summary>
    /// <param name="skies">The world's weather skies.</param>
    /// <param name="x">Town X coordinate in metres.</param>
    /// <param name="z">Town Z coordinate in metres.</param>
    /// <param name="covers">Minimum front coverage passed to <see cref="Skies.Strongest"/>.</param>
    /// <param name="least">Minimum front duration passed to <see cref="Skies.Strongest"/> so brief showers are ignored.</param>
    /// <param name="severityOf">Maps the active weather stay to a severity value; defaults to <see cref="Weather.Stay.Most"/>.</param>
    public static Func<double, WeatherReading> FromSkies(
        Skies skies,
        double x,
        double z,
        double covers = 1e-3,
        double least = 0,
        Func<Weather.Stay, double>? severityOf = null)
    {
        ArgumentNullException.ThrowIfNull(skies);
        return at => skies.Strongest(x, z, at, covers, least) is Weather.Stay active
            ? new WeatherReading(severityOf is not null ? severityOf(active) : active.Most, active.From, active.Until)
            : default;
    }

    private bool IsRetainedForSpell(ActorId who, double? readingSince) =>
        sheltering.Contains(who) && (readingSince is null || activeSpellSince is null || readingSince.Value == activeSpellSince.Value);

    private bool PrepareAdvance(in WeatherReading reading)
    {
        if (reading.Severity >= Threshold)
        {
            if (!inSpell || (reading.Since is double spellStart && activeSpellSince is double prev && spellStart != prev))
            {
                sheltering.Clear();
                inSpell = true;
                activeSpellSince = reading.Since;
            }
            else if (activeSpellSince is null && reading.Since is double known)
            {
                activeSpellSince = known;
            }
            return true;
        }

        if (MaxLeaveJitter > 0 && reading.LastEnded is double) return true;

        if (sheltering.Count > 0) sheltering.Clear();
        inSpell = false;
        activeSpellSince = null;
        return false;
    }

    private void UpdateActor(ActorId who, double at, in WeatherReading reading)
    {
        if (reading.Severity >= Threshold)
        {
            long day = OpeningHours.DayOf(reading.Since ?? at, DayLength);
            if (reading.Since is double since && at < since + EnterDelayOf(who, day)) return;

            if (sheltering.Contains(who))
            {
                if (!rules.RemainsSheltered(who, at)) sheltering.Remove(who);
            }
            else if (rules.NeedsShelter(who, at))
            {
                sheltering.Add(who);
            }
            return;
        }

        if (MaxLeaveJitter > 0 && reading.LastEnded is double ended)
        {
            double leaveAt = ended + LeaveDelayOf(who, OpeningHours.DayOf(ended, DayLength));
            if (at >= ended && at < leaveAt)
            {
                if (sheltering.Contains(who))
                {
                    if (!rules.RemainsSheltered(who, at)) sheltering.Remove(who);
                }
                else if (rules.NeedsShelter(who, at))
                {
                    sheltering.Add(who);
                }
            }
            else
            {
                sheltering.Remove(who);
            }
        }
    }

    private void FinishAdvance(double at, in WeatherReading reading)
    {
        if (reading.Severity >= Threshold || MaxLeaveJitter <= 0 || reading.LastEnded is not double ended) return;
        if (sheltering.Count > 0)
        {
            long endedDay = OpeningHours.DayOf(ended, DayLength);
            pruneScratch.Clear();
            foreach (ActorId who in sheltering)
                if (at < ended || at >= ended + LeaveDelayOf(who, endedDay)) pruneScratch.Add(who);
            for (int i = 0; i < pruneScratch.Count; i++) sheltering.Remove(pruneScratch[i]);
        }
        if (sheltering.Count == 0)
        {
            inSpell = false;
            activeSpellSince = null;
        }
    }
}
