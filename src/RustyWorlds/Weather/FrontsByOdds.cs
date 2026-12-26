using System.Globalization;
using System.Numerics;

namespace RustyWorlds.Weather;

/// <summary>
/// The odds of a table, but the weather travels. Fronts follow each other without a gap, each with a number from 0 to 99, and the row of the climate that
/// a front's middle is over says what the number means there. Fine weather is a front as well, one that brings nothing. The strongest over a place gives
/// it its kind, so over the years each kind comes as often as the table says.
/// <para>Once in many years there is no front over a place for an hour or so. The sky is fair then, as the game has set it on the Engine.</para>
/// </summary>
public sealed class FrontsByOdds : IFronts
{
    // Draws of their own for where a front is in its square, when it gives way to the next, and its number.
    private const ulong AcrossDraw = 1, DownDraw = 2, WhenDraw = 3, NumberDraw = 4, LifeSalt = 0xC2B2_AE3D_27D4_EB4FUL;

    /// <summary>How far a front reaches, in the distance from one to the next: far enough that there is no gap between them.</summary>
    private const double Reach = 1.1;

    private readonly ulong seed;
    private readonly Vector2 wind;
    private readonly double apart;
    private readonly Func<double, double, double, WeatherOdds> odds;
    private readonly Remembered<(long I, long J, long Life), Front[]> known;

    /// <param name="seed">Another one brings other weather.</param>
    /// <param name="wind">How they all go, in metres an hour.</param>
    /// <param name="apart">How far it is from one front to the next, in metres.</param>
    /// <param name="odds">The row of the table for a place (x, z) and an hour: the game knows its climates and seasons.</param>
    public FrontsByOdds(ulong seed, Vector2 wind, double apart, Func<double, double, double, WeatherOdds> odds)
    {
        if (!(apart > 0)) throw new ArgumentOutOfRangeException(nameof(apart));
        (this.seed, this.wind, this.apart, this.odds) = (seed, wind, apart, odds ?? throw new ArgumentNullException(nameof(odds)));
        known = new(4096, Work);
    }

    /// <summary>For how many hours a front goes on before another takes its place, over some of which the one fades and the other grows.</summary>
    public int Lives { get; init; } = 240;
    private const int Changes = 6;

    public void Near(double x, double z, double about, double from, double to, List<Front> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        // They lie still on a sheet that is drawn over the land, so it is the place that wanders over them.
        double reach = apart * Reach + about;
        double ax = x - wind.X * from, bx = x - wind.X * to, az = z - wind.Y * from, bz = z - wind.Y * to;
        for (long i = Cell(Math.Min(ax, bx) - reach); i <= Cell(Math.Max(ax, bx) + reach); i++)
            for (long j = Cell(Math.Min(az, bz) - reach); j <= Cell(Math.Max(az, bz) + reach); j++)
            {
                double phase = Draws.Unit(seed + WhenDraw, i, j);
                // They come on whole hours, which is up to an hour before their time.
                for (long life = Life(from, phase) - 1; life <= Life(to + 1, phase); life++)
                    foreach (Front front in known[(i, j, life)])
                        if (front.Touches(x, z, about, from, to)) into.Add(front);
            }
    }

    public Front? Find(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        long[] key = new long[4];
        string[] parts = id.Split(',');
        if (parts.Length != 4) return null;
        for (int i = 0; i < 4; i++) if (!long.TryParse(parts[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out key[i])) return null;
        return known[(key[0], key[1], key[2])].FirstOrDefault(front => front.Id == id);
    }

    private long Cell(double at) => (long)Math.Floor(at / apart);
    private long Life(double hours, double phase) => (long)Math.Floor(hours / Lives - phase);

    // One front, cut where the row under its middle gives its number another meaning: rain over the woods is snow over the mountains.
    private Front[] Work((long I, long J, long Life) key)
    {
        ulong draws = seed ^ unchecked((ulong)key.Life * LifeSalt);
        double atX = (key.I + Draws.Unit(draws + AcrossDraw, key.I, key.J)) * apart, atZ = (key.J + Draws.Unit(draws + DownDraw, key.I, key.J)) * apart;
        int number = Math.Min(99, (int)(Draws.Unit(draws + NumberDraw, key.I, key.J) * 100));
        // It comes and goes on whole hours, and the one after it grows while it fades.
        double born = Math.Floor((key.Life + Draws.Unit(seed + WhenDraw, key.I, key.J)) * Lives);
        int hours = Lives + Changes;
        List<Front> pieces = [];
        List<FrontPoint> way = new(hours + 1);
        WeatherKind? kind = null;
        double since = born;
        for (int hour = 0; hour <= hours; hour++)
        {
            double at = born + hour, x = atX + wind.X * at, z = atZ + wind.Y * at;
            FrontPoint point = new(x, z, Math.Clamp(Math.Min(hour, hours - hour) / (double)Changes, 0, 1));
            WeatherKind now = odds(x, z, at).Of(number);
            way.Add(point);
            if ((now == kind || kind is null) && hour < hours)
            {
                kind = now;
                continue;
            }
            // Most go whole from beginning to end, straight and at one pace. Then a point for each hour says no more than one wherever it may change, and a
            // game remembers thousands of them.
            bool whole = pieces.Count == 0 && hour == hours && hours % Changes == 0;
            pieces.Add(new Front(FormattableString.Invariant($"{key.I},{key.J},{key.Life},{pieces.Count}"), kind!, since, whole ? Changes : 1,
                whole ? [.. way.Where((_, i) => i % Changes == 0)] : way, apart * Reach, .3));
            (kind, since) = (now, at);
            way = [point];
        }
        return [.. pieces];
    }
}
