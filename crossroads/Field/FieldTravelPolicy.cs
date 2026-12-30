using RustyWorlds.Roads;

namespace Crossroads.Field;

/// <summary>How the player travels in the Crossroads <c>field</c> proof scene.</summary>
internal enum FieldMode
{
    /// <summary>On foot: may cross open fields, the narrow 1.0 m timber footbridge, and the underpass.</summary>
    Walker,

    /// <summary>By wagon: wider body (1.8 m) cannot use the narrow footbridge; must use roads or wait when blocked.</summary>
    Wagon,
}

/// <summary>Saved travel mode, gate/crossing knowledge, weather schedule, and chosen goal for the <c>field</c> scene.</summary>
internal sealed record FieldSetup(
    FieldMode Mode = FieldMode.Walker,
    bool ActualBridgeGateShut = false,
    bool KnowsBridgeGateShut = false,
    bool ActualFootbridgeOut = false,
    bool KnowsFootbridgeOut = false,
    double? ActualRainAt = null,
    double? ForecastRainAt = null,
    string Goal = FieldMap.StorePlace);

/// <summary>
/// Shared travel speed and cost arithmetic for Crossroads' <c>field</c> valley.
/// Previews feed traveller knowledge via <see cref="FieldRoutePolicy"/>; live <see cref="RoadTravel"/> feeds physical
/// reality via <see cref="FieldGame"/>. Both use identical piecewise <see cref="FieldRoad.ConditionAt"/> arithmetic.
/// </summary>
internal static class FieldTravelRules
{
    internal const double WalkerRoadSpeed = 2.0;
    internal const double WalkerFieldSpeed = 1.6;
    internal const double WalkerMudSpeed = 0.8;
    internal const double WagonRoadSpeed = 1.4;
    internal const double WagonFieldSpeed = 0.9;

    private static readonly TravelCostRate[] WalkerDryRoad = [new("fatigue", perMetre: 0.08, perTime: 0.15)];
    private static readonly TravelCostRate[] WalkerRainRoad = [new("fatigue", perMetre: 0.12, perTime: 0.25), new("light", perTime: 0.2)];
    private static readonly TravelCostRate[] WalkerDryField = [new("fatigue", perMetre: 0.12, perTime: 0.2)];
    private static readonly TravelCostRate[] WalkerRainField = [new("fatigue", perMetre: 0.18, perTime: 0.35), new("light", perTime: 0.2)];
    private static readonly TravelCostRate[] WalkerDryMud = [new("fatigue", perMetre: 0.35, perTime: 0.4)];
    private static readonly TravelCostRate[] WalkerRainMud = [new("fatigue", perMetre: 0.45, perTime: 0.55), new("light", perTime: 0.2)];
    private static readonly TravelCostRate[] WagonDryRoad = [new("fatigue", perMetre: 0.05, perTime: 0.12), new("wear", perMetre: 0.04)];
    private static readonly TravelCostRate[] WagonRainRoad = [new("fatigue", perMetre: 0.08, perTime: 0.2), new("wear", perMetre: 0.07), new("light", perTime: 0.2)];
    private static readonly TravelCostRate[] WagonDryField = [new("fatigue", perMetre: 0.18, perTime: 0.25), new("wear", perMetre: 0.12)];
    private static readonly TravelCostRate[] WagonRainField = [new("fatigue", perMetre: 0.25, perTime: 0.35), new("wear", perMetre: 0.18), new("light", perTime: 0.2)];

    internal static TravelCondition RoadCondition(FieldMode mode, double? rainStartsAt, double moment)
    {
        bool raining = rainStartsAt is double starts && moment >= starts;
        double speed = mode == FieldMode.Wagon
            ? (raining ? WagonRoadSpeed * 0.75 : WagonRoadSpeed)
            : (raining ? WalkerRoadSpeed * 0.8 : WalkerRoadSpeed);
        TravelCostRate[] rates = mode == FieldMode.Wagon
            ? (raining ? WagonRainRoad : WagonDryRoad)
            : (raining ? WalkerRainRoad : WalkerDryRoad);
        double? until = !raining && rainStartsAt is double next ? next : null;
        return new TravelCondition(speed, rates, until, note: raining ? "road (rain)" : "road");
    }

    internal static TravelCondition FieldCondition(
        FieldMode mode,
        in GroundPoint point,
        double? rainStartsAt,
        double moment,
        double? nextBoundaryMetres)
    {
        bool raining = rainStartsAt is double starts && moment >= starts;
        bool mud = point.Kind == "mud";
        double baseSpeed = mode == FieldMode.Wagon
            ? (mud ? WagonFieldSpeed * 0.5 : WagonFieldSpeed)
            : (mud ? WalkerMudSpeed : WalkerFieldSpeed);
        double speed = raining ? baseSpeed * 0.8 : baseSpeed;
        TravelCostRate[] rates = mode == FieldMode.Wagon
            ? (raining ? WagonRainField : WagonDryField)
            : mud
                ? (raining ? WalkerRainMud : WalkerDryMud)
                : (raining ? WalkerRainField : WalkerDryField);
        double? until = !raining && rainStartsAt is double next ? next : null;
        string note = raining ? $"{point.Kind} (rain)" : point.Kind;
        return new TravelCondition(speed, rates, until, nextBoundaryMetres, note);
    }
}

/// <summary>Read-only mixed road + field policy reflecting what the traveller currently knows and expects.</summary>
internal sealed class FieldRoutePolicy(
    FieldMode mode,
    bool knowsBridgeGateShut,
    bool knowsFootbridgeOut,
    double? forecastRainAt,
    ulong revision) : IFieldRoutePolicy
{
    public string ModeKey => mode == FieldMode.Wagon ? "wagon" : "walker";
    public ulong PolicyRevision => revision;
    public double BodyWidth => mode == FieldMode.Wagon ? 1.8 : 0.6;
    public double MaxSlopeRadians => mode == FieldMode.Wagon ? 0.35 : 0.65;
    public double MaxStepUp => mode == FieldMode.Wagon ? 0.35 : 0.65;
    public double MaxDrop => mode == FieldMode.Wagon ? 0.35 : 0.65;

    public bool MayUseField(out string? whyNot)
    {
        whyNot = null;
        return true;
    }

    public bool MayCrossSurface(in GroundSurface surface, out string? whyNot)
    {
        if (!surface.Passable)
        {
            whyNot = string.IsNullOrWhiteSpace(surface.WhyNot) ? $"{surface.Kind} is impassable" : surface.WhyNot;
            return false;
        }
        if (mode == FieldMode.Wagon && surface.Kind == "mud")
        {
            whyNot = "mud is too soft for a wagon";
            return false;
        }
        whyNot = null;
        return true;
    }

    public bool MayUse(RouteLeg leg, out string? whyNot)
    {
        whyNot = null;
        return true;
    }

    public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot)
    {
        if (knowsBridgeGateShut && gate.Name == FieldMap.BridgeGate)
        {
            whyNot = "the bridge gate is shut";
            return false;
        }
        whyNot = null;
        return true;
    }

    public bool KnownMayCross(FieldCrossing crossing, double moment, out string? whyNot)
    {
        if (knowsFootbridgeOut && crossing.Name == FieldMap.Footbridge)
        {
            whyNot = "the footbridge is washed out";
            return false;
        }
        whyNot = null;
        return true;
    }

    public bool KnowsArea(FieldArea area) => area.Id != 101 || knowsFootbridgeOut;

    public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment) =>
        FieldTravelRules.RoadCondition(mode, forecastRainAt, moment);

    public TravelCondition ExpectedFieldConditionAt(in GroundPoint point, double along, double moment, double? nextBoundaryMetres) =>
        FieldTravelRules.FieldCondition(mode, point, forecastRainAt, moment, nextBoundaryMetres);
}
