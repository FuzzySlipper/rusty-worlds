namespace RustyWorlds.Weather;

/// <summary>One kind of weather a day for each climate, the same all over it. It changes at midnight.</summary>
/// <param name="climate">Which climate a place has, by the game's word for it.</param>
/// <param name="draws">What the weather of a climate is on a day, counted from the clock's first. The game has the odds (<see cref="WeatherOdds"/>) and the die, and has to say the same each time.</param>
public sealed class FrontsByDay(Func<double, double, string> climate, Func<string, long, WeatherKind> draws) : IFronts
{
    private const double Day = 24;

    // So wide that all of a world lies in its middle, and nobody ever comes to its edge.
    private const double Wide = 1e9;

    private readonly Remembered<(string Climate, long Day), Front> known = new(1024, of => Of(of.Climate, of.Day, draws));

    /// <summary>What is within so many metres doesn't count here: whoever asks is told of the climate they ask about, for the weather of two climates can't be told apart by how far off it is.</summary>
    public void Near(double x, double z, double about, double from, double to, List<Front> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        string its = climate(x, z);
        for (long day = (long)Math.Floor(from / Day); day * Day <= to; day++) into.Add(known[(its, day)]);
    }

    public Front? Find(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        int at = id.LastIndexOf('@');
        return at > 0 && long.TryParse(id.AsSpan(at + 1), System.Globalization.CultureInfo.InvariantCulture, out long day) ? known[(id[..at], day)] : null;
    }

    private static Front Of(string climate, long day, Func<string, long, WeatherKind> draws) =>
        new(FormattableString.Invariant($"{climate}@{day}"), draws(climate, day), day * Day, Day, [new(0, 0, 1), new(0, 0, 1)], Wide, .5) { Climate = climate };
}
