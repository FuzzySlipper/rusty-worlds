using System.Numerics;
using RustyWorlds.Weather;

namespace RustyWorlds.Tests.Weather;

/// <summary>A game's table of odds, by the day and passing over: six climates with four seasons each, and seven kinds.</summary>
[Collection(ByThemselves.Name)]
public sealed class FrontsByOddsTests
{
    private static readonly string[] Names = ["sunny", "cloudy", "overcast", "fog", "rain", "thunder", "snow"];
    private static readonly int[][] Table =
    [
        [75, 15, 0, 3, 5, 2, 0], [75, 15, 0, 0, 5, 5, 0], [85, 15, 0, 0, 0, 0, 0], [80, 15, 0, 0, 3, 2, 0],
        [18, 20, 25, 2, 0, 0, 35], [30, 23, 15, 2, 20, 10, 0], [45, 25, 15, 0, 10, 5, 0], [30, 18, 20, 2, 20, 10, 0],
        [15, 20, 25, 3, 25, 12, 0], [20, 15, 10, 3, 37, 15, 0], [35, 20, 10, 0, 25, 10, 0], [20, 20, 20, 0, 25, 15, 0],
        [15, 20, 25, 25, 0, 0, 15], [10, 10, 20, 20, 25, 15, 0], [25, 15, 15, 15, 20, 10, 0], [15, 15, 15, 20, 20, 15, 0],
        [20, 20, 20, 5, 25, 10, 0], [30, 15, 10, 3, 27, 15, 0], [40, 15, 10, 0, 20, 15, 0], [25, 20, 15, 0, 25, 15, 0],
        [25, 15, 20, 5, 10, 0, 25], [35, 15, 10, 5, 25, 10, 0], [60, 20, 5, 0, 10, 5, 0], [25, 15, 20, 10, 20, 10, 0],
    ];
    private static readonly WeatherKind[] Seven = [.. Names.Select(name => new WeatherKind(name, default))];
    private static readonly WeatherOdds[] Rows = [.. Table.Select(row => new WeatherOdds(row.Select((many, i) => (Seven[i], many))))];

    private const double Apart = 60_000, Year = 360 * 24;
    private static readonly Vector2 Wind = new(2400, 700);

    private static WeatherKind? KindAt(IFronts fronts, double x, double z, double hours) =>
        fronts.Near(x, z, 0, hours, hours).Where(front => front.Covers(x, z, hours) > 0).OrderByDescending(front => front.Covers(x, z, hours)).FirstOrDefault()?.Kind;

    [Fact]
    public void Over_a_hundred_years_each_climate_gets_each_kind_as_often_as_its_row_says()
    {
        // What counts is that every number comes equally often: then every row of any table comes out right. So each number is a kind here.
        WeatherKind[] numbers = [.. Enumerable.Range(0, 100).Select(i => new WeatherKind($"{i}", default))];
        WeatherOdds each = new(numbers.Select(kind => (kind, 1)));
        FrontsByOdds fronts = new(4, Wind, Apart, (_, _, _) => each);
        int[] came = new int[100];
        int looks = 0;
        for (double hour = 0; hour < 100 * Year; hour += 6)
        {
            looks++;
            if (KindAt(fronts, 12_000, 7_000, hour) is WeatherKind kind) came[int.Parse(kind.Name)]++;
        }
        // There is a front over a place practically always, so it always has one kind.
        Assert.InRange(looks - came.Sum(), 0, looks / 10_000);
        foreach (int[] row in Table)
        {
            int from = 0;
            foreach (int many in row)
            {
                Assert.InRange(100.0 * came.Skip(from).Take(many).Sum() / looks, many - 1.2, many + 1.2);
                from += many;
            }
        }
    }

    [Fact]
    public void The_weather_changes_about_once_a_day_and_at_any_hour()
    {
        FrontsByOdds fronts = new(4, Wind, Apart, (_, _, _) => Rows[21]);
        WeatherKind? was = null;
        List<double> changes = [];
        for (int hour = 0; hour < 2 * Year; hour++)
        {
            WeatherKind? kind = KindAt(fronts, 0, 0, hour);
            if (kind != was) changes.Add(hour % 24);
            was = kind;
        }
        Assert.InRange(changes.Count / 720.0, .6, 1.5);
        Assert.InRange(changes.Count(hour => hour < 12) / (double)changes.Count, .4, .6);
    }

    [Fact]
    public void What_is_rain_over_the_woods_is_snow_over_the_mountains()
    {
        // Woods in winter up to the line, and beyond it mountains, where it never rains then.
        WeatherOdds woods = new((Kinds.Fine, 60), (Kinds.Rain, 40)), mountains = new((Kinds.Fine, 60), (Kinds.Snow, 40));
        FrontsByOdds fronts = new(8, Wind, Apart, (x, _, _) => x < 300_000 ? woods : mountains);
        bool crossed = false;
        foreach (Front front in fronts.Near(300_000, 0, 100_000, 0, 1000))
        {
            for (double hour = front.Born; hour < front.Ends; hour++) Assert.True(front.Kind == Kinds.Fine || front.Kind == (front.Middle(hour).X < 300_000 ? Kinds.Rain : Kinds.Snow));
            crossed |= front.Kind == Kinds.Snow && front.Middle(front.Born).X < 303_000;
            Assert.Equal(front.Middle(front.Born), fronts.Find(front.Id)!.Middle(front.Born));
        }
        Assert.True(crossed);
    }

    [Fact]
    public void A_front_is_there_from_its_first_moment_for_whoever_asks_about_that_alone()
    {
        FrontsByOdds fronts = new(4, Wind, Apart, (_, _, _) => Rows[21]);
        int young = 0;
        foreach (Front front in fronts.Near(0, 0, 300_000, 0, 2000))
            foreach (double age in new[] { 0, .25, .9, 3, front.Lasts - .01 })
            {
                double at = front.Born + age;
                (double x, double z) = front.Middle(at);
                Assert.Contains(front.Id, fronts.Near(x, z, 0, at, at).Select(one => one.Id));
                young++;
            }
        Assert.True(young > 500);
    }

    [Fact]
    public void By_the_day_a_hundred_years_come_out_as_the_games_table_and_die_have_them_in_each_climate_and_season()
    {
        const int days = 360 * 100;
        FrontsByDay fronts = new((x, _) => $"{(int)(x / 10_000)}", (climate, day) => Rows[Row(int.Parse(climate), day)].Of(Die(int.Parse(climate), day)));
        int[,] came = new int[Rows.Length, 7];
        for (long day = 0; day < days; day++)
            for (int climate = 0; climate < 6; climate++)
            {
                Front its = Assert.Single(fronts.Near(climate * 10_000 + 5000, 0, 0, day * 24 + 12, day * 24 + 12));
                int row = Row(climate, day);
                Assert.Same(Rows[row].Of(Die(climate, day)), its.Kind);
                came[row, Array.IndexOf(Seven, its.Kind)]++;
            }
        for (int row = 0; row < Rows.Length; row++)
            for (int kind = 0; kind < 7; kind++)
                Assert.InRange(100.0 * came[row, kind] / (days / 4), Table[row][kind] - 2, Table[row][kind] + 2);

        // Four seasons of ninety days, the first of them winter as in the table.
        static int Row(int climate, long day) => climate * 4 + (int)(day / 90 % 4);
        static int Die(int climate, long day) => new Random(unchecked((int)(day * 6 + climate) * 7919)).Next(100);
    }

    [Fact]
    public void By_the_day_each_day_comes_as_the_games_own_die_has_it_and_changes_at_midnight()
    {
        static int Die(string climate, long day) => (int)((day * 37 + climate.Length * 11) % 100);
        FrontsByDay fronts = new((x, _) => x < 0 ? "woods" : "desert", (climate, day) => Rows[climate == "woods" ? 21 : 1].Of(Die(climate, day)));
        for (int hour = 0; hour < 400 * 24; hour++)
            foreach ((double x, string climate) in new[] { (-5000.0, "woods"), (8000.0, "desert") })
            {
                Front its = Assert.Single(fronts.Near(x, 0, 0, hour + .5, hour + .5));
                Assert.Equal(Rows[climate == "woods" ? 21 : 1].Of(Die(climate, hour / 24)), its.Kind);
                Assert.Equal(1, its.Covers(x, 0, hour + .5));
                Assert.Equal((hour / 24 * 24, hour / 24 * 24 + 24), ((int)its.Born, (int)its.Ends));
            }
        Assert.Equal("woods@3", fronts.Find("woods@3")!.Id);
    }
}
