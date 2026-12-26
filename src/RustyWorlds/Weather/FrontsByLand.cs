using System.Globalization;
using System.Numerics;

namespace RustyWorlds.Weather;

/// <summary>
/// A kind of weather that belongs to some land: where it is born and where it lasts, how large and fast it is, and how often it comes. Its lengths and
/// its pace are those in a large world, and <see cref="WeatherScale"/> fits them to a smaller one.
/// </summary>
/// <typeparam name="TGround">What the game knows about a place: its climate, its height.</typeparam>
/// <param name="Kind">What it brings.</param>
/// <param name="Born">How readily it is born over such ground, from 0 to 1.</param>
/// <param name="Holds">How strong it stays over such ground, from 0 to 1.</param>
public sealed record LandWeather<TGround>(WeatherKind Kind, Func<TGround, double> Born, Func<TGround, double> Holds)
{
    /// <summary>How far it reaches from its middle, in metres, how far it goes in an hour, and for how many hours.</summary>
    public required double Radius { get; init; }
    public required double MetresAnHour { get; init; }
    public required double Lasts { get; init; }

    /// <summary>How often: once at the most for each square of so many metres and each so many hours, and then with this chance.</summary>
    public required double Square { get; init; }
    public required double Slot { get; init; }
    public required double Chance { get; init; }

    /// <summary>How readily it is born at an hour, from 0 to 1, for a game with seasons. Without it, it is the same all year.</summary>
    public Func<double, double>? When { get; init; }

    internal double Reaches(WeatherScale scale) => MetresAnHour * scale.Paces * Lasts + Radius * scale.Lengths;
}

/// <summary>
/// What a small world makes of its fronts: they are smaller, and less so slower, so that one takes about as long to pass as in a large one.
/// </summary>
public readonly record struct WeatherScale(double Lengths, double Paces)
{
    public static WeatherScale Whole { get; } = new(1, 1);

    /// <summary>For a world so many metres across. From 100 kilometres on they are as they are.</summary>
    public static WeatherScale For(double across)
    {
        double lengths = Math.Clamp(across / 100_000, .2, 1);
        return new(lengths, Math.Sqrt(lengths));
    }
}

/// <summary>
/// Fronts that are born over land that suits them, go with the wind and fade where they don't belong. For each kind, each square of land and each stretch of
/// hours the seed says whether one is born, where in it and when, and the ground there has to agree.
/// </summary>
public sealed class FrontsByLand<TGround> : IFronts
{
    private const ulong SlotSalt = 0xC2B2_AE3D_27D4_EB4FUL;
    private const ulong ChanceDraw = 0, AcrossDraw = 1, DownDraw = 2, WhenDraw = 3;

    private readonly ulong seed;
    private readonly Func<double, double, TGround> ground;
    private readonly Func<double, double, Vector2> wind;
    private readonly IReadOnlyList<LandWeather<TGround>> kinds;
    private readonly WeatherScale scale;
    private readonly Remembered<Key, Front?> known;

    private readonly record struct Key(int Kind, long X, long Z, long Slot);

    /// <param name="seed">Another one brings other weather.</param>
    /// <param name="ground">What the land is like at a place (x, z).</param>
    /// <param name="wind">Which way the wind goes at a place (x, z), of length 1. It is always the same, so that a front's way is.</param>
    /// <param name="kinds">All there are. Their order counts: another one brings other weather.</param>
    /// <param name="scale">Fits them to the world.</param>
    public FrontsByLand(ulong seed, Func<double, double, TGround> ground, Func<double, double, Vector2> wind, IReadOnlyList<LandWeather<TGround>> kinds, WeatherScale? scale = null)
    {
        (this.seed, this.ground, this.wind, this.kinds) = (seed, ground ?? throw new ArgumentNullException(nameof(ground)), wind ?? throw new ArgumentNullException(nameof(wind)), kinds ?? throw new ArgumentNullException(nameof(kinds)));
        this.scale = scale ?? WeatherScale.Whole;
        known = new(16_384, Work);
    }

    public void Near(double x, double z, double about, double from, double to, List<Front> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        for (int kind = 0; kind < kinds.Count; kind++)
        {
            LandWeather<TGround> its = kinds[kind];
            double square = its.Square * scale.Lengths, reach = its.Reaches(scale) + about;
            for (long slot = (long)Math.Floor((from - its.Lasts) / its.Slot); slot <= (long)Math.Floor(to / its.Slot); slot++)
                for (long atX = (long)Math.Floor((x - reach) / square); atX <= (long)Math.Floor((x + reach) / square); atX++)
                    for (long atZ = (long)Math.Floor((z - reach) / square); atZ <= (long)Math.Floor((z + reach) / square); atZ++)
                        if (known[new(kind, atX, atZ, slot)] is Front front && front.Touches(x, z, about, from, to)) into.Add(front);
        }
    }

    public Front? Find(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        string[] parts = id.Split(',');
        long[] at = new long[3];
        if (parts.Length != 4) return null;
        for (int i = 0; i < 3; i++) if (!long.TryParse(parts[i + 1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out at[i])) return null;
        for (int kind = 0; kind < kinds.Count; kind++) if (kinds[kind].Kind.Name == parts[0]) return known[new(kind, at[0], at[1], at[2])];
        return null;
    }

    private Front? Work(Key key)
    {
        LandWeather<TGround> its = kinds[key.Kind];
        ulong draws = seed ^ unchecked(Draws.Spread * (ulong)(key.Kind + 1)) ^ unchecked((ulong)key.Slot * SlotSalt);
        double square = its.Square * scale.Lengths;
        double x = (key.X + Draws.Unit(draws + AcrossDraw, key.X, key.Z)) * square, z = (key.Z + Draws.Unit(draws + DownDraw, key.X, key.Z)) * square;
        double born = (key.Slot + Draws.Unit(draws + WhenDraw, key.X, key.Z)) * its.Slot;
        if (!(Draws.Unit(draws + ChanceDraw, key.X, key.Z) < its.Chance * its.Born(ground(x, z)) * (its.When?.Invoke(born) ?? 1))) return null;
        FrontPoint[] way = new FrontPoint[(int)Math.Ceiling(its.Lasts) + 1];
        double pace = its.MetresAnHour * scale.Paces;
        for (int hour = 0; hour < way.Length; hour++)
        {
            way[hour] = new(x, z, Holds(x, z));
            Vector2 goes = wind(x, z);
            x += goes.X * pace;
            z += goes.Y * pace;
        }
        return new Front(FormattableString.Invariant($"{its.Kind.Name},{key.X},{key.Z},{key.Slot}"), its.Kind, born, 1, way, its.Radius * scale.Lengths)
        {
            Lasts = its.Lasts, Grows = .2, Fades = .3, Holds = Holds,
        };

        double Holds(double atX, double atZ) => Math.Clamp(its.Holds(ground(atX, atZ)), 0, 1);
    }
}
