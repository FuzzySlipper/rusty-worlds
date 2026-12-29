using RustyWorlds.Roads;

namespace Crossroads.Wagon;

/// <summary>How the player travels on the wagon road network in the Crossroads W2a proof.</summary>
internal enum TravelMode
{
    /// <summary>On foot: permitted on the main road, the narrow footpath around the yard, and the ridge lane.</summary>
    Walker,

    /// <summary>By wagon: heavier load and lower speed, permitted on the main road and ridge lane, not on the footpath.</summary>
    Wagon,
}

/// <summary>Saved travel permissions, weather schedule, and traveller knowledge for the Crossroads W2a routing proof.</summary>
/// <param name="Enabled">Whether W2a condition pricing is active (false preserves plain W1 fixed-speed travel).</param>
/// <param name="Mode">Walker or wagon permissions and pace.</param>
/// <param name="ActualRainAt">World time when actual rain begins on the road, or null for dry weather.</param>
/// <param name="ForecastRainAt">World time when the traveller expects rain to begin, or null when expecting dry weather.</param>
/// <param name="KnowsGateShut">Whether the traveller currently knows the 56 m deck gate is shut.</param>
internal sealed record TravelSetup(
    bool Enabled = false,
    TravelMode Mode = TravelMode.Walker,
    double? ActualRainAt = null,
    double? ForecastRainAt = null,
    bool KnowsGateShut = false);

/// <summary>
/// Shared travel speed and cost arithmetic for Crossroads' wagon road network.
/// Previews pass the traveller's forecast and knowledge via <see cref="WagonRoutePolicy"/>; live travel passes actual
/// conditions via <see cref="WagonGame"/>. Two separate inputs, one shared sum.
/// </summary>
internal static class WagonTravel
{
    private static readonly TravelCostRate[] DryWalkerRates = [new("fatigue", perTime: 0.5), new("rations", perTime: 0.1)];
    private static readonly TravelCostRate[] RainWalkerRates = [new("fatigue", perTime: 1.0), new("rations", perTime: 0.1), new("light", perTime: 0.25)];
    private static readonly TravelCostRate[] DryWagonRates = [new("fatigue", perMetre: 0.05, perTime: 0.2), new("rations", perTime: 0.1)];
    private static readonly TravelCostRate[] RainWagonRates = [new("fatigue", perMetre: 0.1, perTime: 0.5), new("rations", perTime: 0.1), new("light", perTime: 0.25)];

    internal static TravelCondition Condition(TravelMode mode, double? rainStartsAt, double pace, double moment)
    {
        bool raining = rainStartsAt is double starts && moment >= starts;
        double baseSpeed = mode == TravelMode.Wagon
            ? (raining ? 0.7 : 1.0)
            : (raining ? 1.0 : WagonGame.Speed);
        TravelCostRate[] rates = mode == TravelMode.Wagon
            ? (raining ? RainWagonRates : DryWagonRates)
            : (raining ? RainWalkerRates : DryWalkerRates);
        double? until = !raining && rainStartsAt is double next ? next : null;
        return new TravelCondition(baseSpeed / pace, rates, until, note: raining ? "rain" : "dry");
    }
}

/// <summary>Read-only route policy reflecting what the traveller currently knows and expects.</summary>
internal sealed class WagonRoutePolicy(TravelMode mode, bool knowsGateShut, double? forecastRainAt, double pace) : IRoutePolicy
{
    public bool MayUse(RouteLeg leg, out string? whyNot)
    {
        if (mode == TravelMode.Wagon && leg.Road == WagonMap.Footpath)
        {
            whyNot = "too narrow for a wagon";
            return false;
        }
        whyNot = null;
        return true;
    }

    public bool KnownMayPass(Road road, Gate gate, double moment, out string? whyNot)
    {
        if (knowsGateShut && gate.Name == WagonMap.Gate)
        {
            whyNot = "the deck is closed";
            return false;
        }
        whyNot = null;
        return true;
    }

    public TravelCondition ExpectedConditionAt(Road road, RoadDirection direction, double along, double moment) =>
        WagonTravel.Condition(mode, forecastRainAt, pace, moment);
}
