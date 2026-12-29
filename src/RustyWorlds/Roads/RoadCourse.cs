using RustyWorlds.Actors;

namespace RustyWorlds.Roads;

/// <summary>
/// Shared road arithmetic for wagons (<see cref="Journey"/>) and the travelling player (<see cref="RoadTravel"/>):
/// distance along a road by moment, the next gate or destination stop in either direction, and appointment times
/// rounded to a thousandth so simultaneous gate and arrival moments match regardless of how time is cut.
/// </summary>
public readonly record struct RoadCourse
{
    /// <summary>
    /// Moments are rounded to a thousandth. Otherwise it would depend on how a sum is done whether a gate that shuts at the moment
    /// somebody comes to it shuts in time.
    /// </summary>
    public const int TimeDigits = 3;

    public RoadCourse(Road road, double metres, double since, double speed, int passed, RoadDirection direction = RoadDirection.Forward)
        : this(road, metres, since, speed, passed, direction, direction == RoadDirection.Forward ? (road ?? throw new ArgumentNullException(nameof(road))).Length : 0)
    {
    }

    public RoadCourse(Road road, double metres, double since, double speed, int passed, RoadDirection direction, double destination)
    {
        ArgumentNullException.ThrowIfNull(road);
        if (!double.IsFinite(metres)) throw new ArgumentOutOfRangeException(nameof(metres), $"Metres must be finite, not {metres}.");
        if (!double.IsFinite(since)) throw new ArgumentOutOfRangeException(nameof(since), $"Reference time must be finite, not {since}.");
        if (!(speed >= 0) || double.IsInfinity(speed)) throw new ArgumentOutOfRangeException(nameof(speed), $"Nobody travels at {speed} metres a second.");
        if (passed < 0 || passed > road.Gates.Count) throw new ArgumentOutOfRangeException(nameof(passed), $"Passed gates {passed} is out of range for '{road.Name}' ({road.Gates.Count} gates).");
        if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (!double.IsFinite(destination) || destination < 0 || destination > road.Length)
            throw new ArgumentOutOfRangeException(nameof(destination), $"Destination {destination} lies outside '{road.Name}' (0..{road.Length}).");
        if (direction == RoadDirection.Forward && destination < metres)
            throw new ArgumentOutOfRangeException(nameof(destination), $"Forward destination {destination} cannot lie behind {metres} m.");
        if (direction == RoadDirection.Backward && destination > metres)
            throw new ArgumentOutOfRangeException(nameof(destination), $"Backward destination {destination} cannot lie ahead of {metres} m.");
        (Road, Metres, Since, Speed, Passed, Direction, Destination) = (road, metres, since, speed, passed, direction, destination);
    }

    public Road Road { get; }

    /// <summary>How far along the road it was when anything other than time last changed that.</summary>
    public double Metres { get; }

    /// <summary>The world time of reference for <see cref="Metres"/>.</summary>
    public double Since { get; }

    /// <summary>Metres for each unit of the game's world time.</summary>
    public double Speed { get; }

    /// <summary>How many of <see cref="Road.Gates"/> lie on the 0-side of this position.</summary>
    public int Passed { get; }

    /// <summary>Which way along the road this course faces and heads.</summary>
    public RoadDirection Direction { get; }

    /// <summary>Where along the road this course heads: <see cref="Road.Length"/> or 0 by default, or an explicit leg target.</summary>
    public double Destination { get; }

    /// <summary>The next gate ahead in <see cref="Direction"/> at or before <see cref="Destination"/>, or null when only <see cref="Destination"/> remains.</summary>
    public Gate? NextGate => Direction == RoadDirection.Forward
        ? Passed < Road.Gates.Count && Road.Gates[Passed].Metres <= Destination ? Road.Gates[Passed] : null
        : Passed > 0 && Road.Gates[Passed - 1].Metres >= Destination ? Road.Gates[Passed - 1] : null;

    /// <summary>How far along the road the next stop lies: the next gate ahead, or <see cref="Destination"/>.</summary>
    public double NextStop => NextGate is Gate gate ? gate.Metres : Destination;

    /// <summary>How far along the way it would be at <paramref name="moment"/> if moving from <paramref name="from"/>, not past <see cref="NextStop"/> and never behind an already-passed gate.</summary>
    public double Along(double moment, double from)
    {
        if (Direction == RoadDirection.Forward)
        {
            double low = Passed > 0 ? Math.Max(Metres, Road.Gates[Passed - 1].Metres) : Metres;
            double high = Math.Max(low, NextStop);
            return Math.Clamp(Metres + Speed * Math.Max(0, moment - from), low, high);
        }
        else
        {
            double high = Passed < Road.Gates.Count ? Math.Min(Metres, Road.Gates[Passed].Metres) : Metres;
            double low = Math.Min(high, NextStop);
            return Math.Clamp(Metres - Speed * Math.Max(0, moment - from), low, high);
        }
    }

    /// <summary>How far along the way it is at <paramref name="moment"/> while moving.</summary>
    public double At(double moment) => Along(moment, Since);

    /// <summary>Where it stands on the road at <paramref name="along"/>, facing <see cref="Direction"/>.</summary>
    public Spot SpotAt(double along) => Road.At(along, Direction);

    /// <summary>
    /// When it reaches <see cref="NextStop"/> while moving, rounded to <see cref="TimeDigits"/> decimal places,
    /// or null when <see cref="Speed"/> is 0.
    /// </summary>
    public double? NextWhenMoving
    {
        get
        {
            if (!(Speed > 0)) return null;
            double remaining = Direction == RoadDirection.Forward ? NextStop - Metres : Metres - NextStop;
            return Math.Max(Since, Math.Round(Since + remaining / Speed, TimeDigits));
        }
    }

    /// <summary>The same course after passing <see cref="NextGate"/>, preserving <see cref="Metres"/> and <see cref="Since"/> so later appointments keep full precision.</summary>
    public RoadCourse PassGate() => Direction == RoadDirection.Forward
        ? NextGate is not null ? new(Road, Metres, Since, Speed, Passed + 1, Direction, Destination) : throw new InvalidOperationException("No gate remains ahead.")
        : NextGate is not null ? new(Road, Metres, Since, Speed, Passed - 1, Direction, Destination) : throw new InvalidOperationException("No gate remains ahead.");

    /// <summary>The same course standing at <paramref name="along"/> from <paramref name="now"/> (or <see cref="Since"/> if already later).</summary>
    public RoadCourse Stand(double along, double now) => new(Road, along, Math.Max(now, Since), Speed, Passed, Direction, Destination);

    /// <summary>The same course standing at <paramref name="along"/> until an explicit <paramref name="goesOn"/> moment.</summary>
    public RoadCourse ChangeHands(double along, double goesOn) => new(Road, along, goesOn, Speed, Passed, Direction, Destination);

    /// <summary>The same course at a new speed from <paramref name="now"/>.</summary>
    public RoadCourse WithSpeed(double speed, double now, bool moving = true) =>
        speed == Speed ? this : new(Road, moving ? At(now) : Metres, Math.Max(now, Since), speed, Passed, Direction, Destination);

    /// <summary>The same course targeting a new <paramref name="destination"/> in the current direction.</summary>
    public RoadCourse WithDestination(double destination) => new(Road, Metres, Since, Speed, Passed, Direction, destination);

    /// <summary>
    /// The same course turned to the opposite direction at <paramref name="now"/>, heading to the far end of the road.
    /// Keeps <see cref="Passed"/> so turning back from a shut gate never tries to cross that gate.
    /// </summary>
    public RoadCourse Reverse(double now, bool moving = true)
    {
        RoadDirection opposite = Direction == RoadDirection.Forward ? RoadDirection.Backward : RoadDirection.Forward;
        return new(Road, moving ? At(now) : Metres, Math.Max(now, Since), Speed, Passed, opposite, opposite == RoadDirection.Forward ? Road.Length : 0);
    }

    /// <summary>
    /// The same course turned to the opposite direction at <paramref name="now"/> toward an explicit <paramref name="destination"/>.
    /// Keeps <see cref="Passed"/> so turning back from a shut gate never tries to cross that gate.
    /// </summary>
    public RoadCourse Reverse(double now, bool moving, double destination) => new(
        Road,
        moving ? At(now) : Metres,
        Math.Max(now, Since),
        Speed,
        Passed,
        Direction == RoadDirection.Forward ? RoadDirection.Backward : RoadDirection.Forward,
        destination);
}
