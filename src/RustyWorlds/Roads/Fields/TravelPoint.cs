using RustyWorlds.Actors;

namespace RustyWorlds.Roads;

/// <summary>What kind of travel endpoint or waypoint a <see cref="TravelPoint"/> names.</summary>
public enum TravelPointKind
{
    /// <summary>An explicit position along a permanent <see cref="Road"/> in a <see cref="RoadNetwork"/>.</summary>
    Road,

    /// <summary>A named <see cref="RoadPlace"/> in a <see cref="RoadNetwork"/>.</summary>
    Place,

    /// <summary>A real world <see cref="Spot"/> on open ground (optionally pinned to a surface <see cref="TravelPoint.Layer"/>).</summary>
    Field,
}

/// <summary>
/// A travel start, waypoint, or destination on a road, at a named road place, or on real open ground.
/// </summary>
public readonly record struct TravelPoint
{
    private TravelPoint(TravelPointKind kind, OnRoad onRoad, string? placeName, Spot spot, int? layer)
    {
        Kind = kind;
        OnRoad = onRoad;
        PlaceName = placeName;
        Spot = spot;
        Layer = layer;
    }

    public TravelPointKind Kind { get; }
    public OnRoad OnRoad { get; }
    public string? PlaceName { get; }
    public Spot Spot { get; }

    /// <summary>Optional surface layer hint when <see cref="Kind"/> is <see cref="TravelPointKind.Field"/> (disambiguates bridge vs underpass).</summary>
    public int? Layer { get; }

    /// <summary>A point along an existing <see cref="Road"/>.</summary>
    public static TravelPoint Road(OnRoad position)
    {
        if (position.Road is null) throw new ArgumentException("OnRoad position is uninitialized.", nameof(position));
        return new(TravelPointKind.Road, position, null, position.At(), null);
    }

    /// <summary>A named <see cref="RoadPlace"/> inside a <see cref="RoadNetwork"/>.</summary>
    public static TravelPoint Place(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new(TravelPointKind.Place, default, name, default, null);
    }

    /// <summary>A real off-road world <see cref="Spot"/> on open ground, optionally pinned to a specific surface layer.</summary>
    public static TravelPoint Field(Spot spot, int? layer = null)
    {
        if (string.IsNullOrWhiteSpace(spot.Place)) throw new ArgumentException("Field spot must name a place.", nameof(spot));
        if (layer is int l && l < 0) throw new ArgumentOutOfRangeException(nameof(layer), "Surface layer must be non-negative.");
        return new(TravelPointKind.Field, default, null, spot, layer);
    }

    /// <summary>
    /// Resolves the traveller's current position: an <see cref="OnRoad"/> point when standing on a permanent road in
    /// <paramref name="network"/>, or a real <see cref="Field"/> spot when on foot or midway across an open-ground field leg.
    /// </summary>
    public static TravelPoint FromTravel(RoadTravel travel, RoadNetwork? network = null, int? layer = null)
    {
        ArgumentNullException.ThrowIfNull(travel);
        if (travel.CurrentPoint is OnRoad current && network is not null && network.TryGetRoad(current.Road.Name, out _))
            return Road(current);
        return Field(travel.Where(), layer);
    }
}
