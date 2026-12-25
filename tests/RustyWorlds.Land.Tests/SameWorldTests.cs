namespace RustyWorlds.Land.Tests;

/// <summary>
/// The steps make the same worlds, bit for bit, as the generator they come from. A few small ones are made each time; the rest take
/// a minute and are asked for by name: <c>LAND_WORLDS=all dotnet test tests/RustyWorlds.Land.Tests --filter Recorded</c>.
/// </summary>
public class SameWorldTests
{
    [Theory]
    [InlineData("plain-4096-1")]
    [InlineData("lakes-4096-1")]
    [InlineData("lakes-4096-2")]
    [InlineData("lakes-4096-11")]
    [InlineData("tuned-4096-7")]
    // No whole number of 32 m steps, then the two smallest grids: one that is coarsened only just and one that isn't.
    [InlineData("plain-5000-1")]
    [InlineData("plain-512-1")]
    [InlineData("plain-256-1")]
    public void Small_worlds_are_the_same(string name) => Compare(name);

    [Fact]
    public void A_world_of_eight_kilometres_is_the_same() => Compare("lakes-8192-1");

    internal static void Compare(string name)
    {
        ulong seed = Recorded.Seed(name);
        SmallWorldSettings settings = Settings(name);
        LandFields made = SmallWorld.Make(seed, Recorded.Size(name), settings);
        string[] different = Recorded.Differences(name, [.. Saved(made), .. WorkedOut(SmallWorld.Map(made, seed, settings), seed, Recorded.Size(name))]);
        // Before the heights are metres, the last bits of a number may differ from one processor to another, so those steps only help
        // to find where a difference begins.
        Assert.True(different.Length == 0, $"{name} differs in {string.Join(", ", different)}. Steps that differ: {string.Join(", ", Recorded.Differences(name, Steps(name, seed, settings)))}.");
    }

    private static SmallWorldSettings Settings(string name) => name.Split('-')[0] switch
    {
        // Lakes of a size for a whole continent, which land this small has no room for.
        "plain" => new()
        {
            Lakes = new()
            {
                ValleyCatchment = 150, ValleyHardness = 0.45, ValleyLowest = 60, ValleyLength = 9000, ValleyHalfWidth = 2200, ValleyRise = 45, ValleyDepth = 35,
                BasinRain = 0.6, BasinCatchment = 40, BasinRadius = 14000, BasinDepth = 60, FromSea = 30000, Apart = 40000,
            },
        },
        "lakes" => new(),
        "tuned" => new()
        {
            Shape = new() { LandWavelength = 3000, SeaSideChance = 0.9, RangeUplift = 0.8, LeastSea = 0.3 },
            Heights = new() { Peak = 150 }, Steps = 30, FineSteps = 4, Steepest = 0.5, Lakes = null,
        },
        _ => throw new ArgumentException(name),
    };

    private static List<(string, string)> Saved(LandFields f) =>
    [
        ("elevation", Recorded.Of(f.Elevation)), ("temperature", Recorded.Of(f.Temperature)), ("moisture", Recorded.Of(f.Moisture)),
        ("hardness", Recorded.Of(f.Hardness)), ("discharge", Recorded.Of(f.Discharge)), ("sinks", Recorded.Of(f.Sinks)),
    ];

    private static List<(string, string)> WorkedOut(LandMap map, ulong seed, int size)
    {
        double[] damp = DampMiddle(map.Fields);
        RockSettings rocks = new();
        return
        [
            ("reach-count", map.Rivers.Reaches.Count.ToString()),
            ("reaches", Recorded.Of(w =>
            {
                foreach (RiverPoint[] reach in map.Rivers.Reaches)
                {
                    w.Write(reach.Length);
                    foreach (RiverPoint p in reach) Write(w, p.X, p.Z, p.Surface, p.HalfWidth, p.Depth);
                }
            })),
            ("lake-count", string.Join('+', Enum.GetValues<LakeKind>().Select(k => map.Lakes.Count(l => l.Kind == k)))),
            ("lakes", Recorded.Of(w =>
            {
                foreach (Lake l in map.Lakes)
                {
                    w.Write(l.Id); w.Write((int)l.Kind); w.Write(l.Nodes.Length);
                    foreach (int n in l.Nodes) w.Write(n);
                    w.Write(l.Basin.Length);
                    foreach (int n in l.Basin) w.Write(n);
                    Write(w, l.Level, l.Spill); w.Write(l.Closed); w.Write(l.Outlet); Write(w, l.Area, l.Depth, l.Inflow, l.DryingUp);
                    foreach ((double level, double area) in l.AreaAtLevel) Write(w, level, area);
                }
            })),
            ("nearest-river", Ask(size, (w, x, z) =>
            {
                NearRiver? river = map.Rivers.Nearest(x, z);
                w.Write(river is not null);
                if (river is { } r) Write(w, r.Distance, r.Surface, r.HalfWidth, r.Depth, r.Bank, r.DownX, r.DownZ);
            })),
            ("closest-river", Ask(size, (w, x, z) =>
            {
                (double Distance, double Surface)? river = map.Rivers.Closest(x, z, 200);
                w.Write(river is not null);
                if (river is { } r) Write(w, r.Distance, r.Surface);
            })),
            ("ground", Ask(size, (w, x, z) =>
            {
                Ground g = map.At(x, z);
                Write(w, g.Elevation, g.Temperature, g.Rock, g.Uneven, g.RiverSurface, g.LakeSurface, g.FlowX, g.FlowZ);
            })),
            ("moisture-biome", Ask(size, (w, x, z) =>
            {
                Ground g = map.At(x, z);
                double moisture = map.Between(damp, x, z);
                w.Write(moisture);
                w.Write((byte)(g.Elevation < 2 ? Biome.Sea : Biomes.Of(g.Temperature, moisture, g.Rock, new())));
            })),
            ("rock", Ask(size, (w, x, z) =>
            {
                double hardness = Math.Clamp(map.Fields.Grid.Between(map.Fields.Hardness, x, z), 0, 1), solubility = Rock.Solubility(seed, x, z, rocks);
                w.Write((byte)Rock.Kind(hardness, solubility, rocks));
                Write(w, hardness, solubility);
            })),
        ];
    }

    /// <summary>A rule that only one game has and the package knows nothing of: its land is damp about the middle, where the player arrives.</summary>
    private static double[] DampMiddle(LandFields f) => [.. f.Moisture.Select((m, i) =>
    {
        double x = f.Grid.X(i), z = f.Grid.Z(i), near = 1 - LandNoise.Ease(600, 2000, Math.Sqrt(x * x + z * z));
        return f.Elevation[i] >= 2 && m < 0.5 ? m + (0.5 - m) * near : m;
    })];

    private static List<(string, string)> Steps(string name, ulong seed, SmallWorldSettings s)
    {
        LandGrid grid = LandGrid.For(Recorded.Size(name)), coarse = grid.Coarser();
        Climate climate = new(seed, s.Climate);
        Relief relief = Relief.Start(coarse, seed, SeededLand.Shape(coarse, seed, s.Shape), Rock.Hardness(coarse, seed, s.Rock), s.Relief);
        List<(string, string)> made =
        [
            ("start-height", Recorded.Of(relief.Height)), ("start-uplift", Recorded.Of(relief.Uplift)), ("start-hardness", Recorded.Of(relief.Hardness)),
            ("start-sea", Recorded.Of(relief.Sea)), ("start-outlet", Recorded.Of(relief.Outlet)),
            ("start-rain", Recorded.Of(climate.Rainfall(coarse, relief.Height, relief.Sea))),
        ];
        Erosion.Evolve(relief, h => climate.Rainfall(coarse, h, relief.Sea), s.Steps, s.RainEvery, s.Erosion);
        made.Add(("coarse-height", Recorded.Of(relief.Height)));
        if (coarse == grid) return made;
        Relief finer = Relief.Refine(relief, grid, seed, s.Relief);
        made.Add(("refined-height", Recorded.Of(finer.Height)));
        Erosion.Evolve(finer, h => climate.Rainfall(grid, h, finer.Sea), s.FineSteps, s.FineSteps, s.Erosion);
        made.Add(("eroded-height", Recorded.Of(finer.Height)));
        return made;
    }

    /// <summary>97 by 97 points that fall on no node, from a little outside one border to a little outside the other.</summary>
    private static string Ask(int size, Action<BinaryWriter, double, double> ask) => Recorded.Of(w =>
    {
        double from = -0.505 * size, step = 1.01 * size / 96;
        for (int j = 0; j < 97; j++)
            for (int i = 0; i < 97; i++) ask(w, from + (i * step), from + (j * step));
    });

    private static void Write(BinaryWriter w, params ReadOnlySpan<double> values)
    {
        foreach (double v in values) w.Write(v);
    }
}

/// <summary>Every world that was recorded. In three classes, because xunit runs those beside each other.</summary>
public class RecordedWorldsOf4Km
{
    [AllWorlds, MemberData(nameof(Names))]
    public void Are_the_same(string name) => SameWorldTests.Compare(name);

    public static TheoryData<string> Names => [.. Recorded.Names.Where(n => Recorded.Size(n) < 8192)];
}

public class RecordedWorldsOf8Km
{
    [AllWorlds, MemberData(nameof(Names))]
    public void Are_the_same(string name) => SameWorldTests.Compare(name);

    public static TheoryData<string> Names => [.. Recorded.Names.Where(n => Recorded.Size(n) == 8192)];
}

public class RecordedWorldsOf16Km
{
    [AllWorlds, MemberData(nameof(Names))]
    public void Are_the_same(string name) => SameWorldTests.Compare(name);

    public static TheoryData<string> Names => [.. Recorded.Names.Where(n => Recorded.Size(n) == 16384)];
}

/// <summary>A test that runs only with LAND_WORLDS=all.</summary>
internal sealed class AllWorldsAttribute : TheoryAttribute
{
    public AllWorldsAttribute()
    {
        if (!Asked) Skip = "Runs with LAND_WORLDS=all.";
    }

    internal static bool Asked => Environment.GetEnvironmentVariable("LAND_WORLDS") == "all";
}

/// <inheritdoc cref="AllWorldsAttribute"/>
internal sealed class AllWorldsFactAttribute : FactAttribute
{
    public AllWorldsFactAttribute()
    {
        if (!AllWorldsAttribute.Asked) Skip = "Runs with LAND_WORLDS=all.";
    }
}
