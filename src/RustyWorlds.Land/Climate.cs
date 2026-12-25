namespace RustyWorlds.Land;

/// <summary>The numbers <see cref="Climate"/> works with. Temperature and moisture run from 0 to 1 and are no physical units.</summary>
public sealed record ClimateSettings
{
    /// <summary>The way the wind blows and the way to the cold side, in radians from east towards south. The seed draws what isn't given.</summary>
    public double? WindToward { get; init; }
    public double? ColdToward { get; init; }

    /// <summary>The temperature at sea level on the warm side and on the cold one, what the highest peak loses, and how much it varies.</summary>
    public double WarmSide { get; init; } = 1.0;
    public double ColdSide { get; init; } = 0.12;
    public double PeakCooling { get; init; } = 0.22;
    public double TemperatureNoise { get; init; } = 0.12;
    public double RainNoise { get; init; } = 0.08;
    public double NoiseWavelength { get; init; } = 3600;

    /// <summary>How damp air is that comes in over the border, and how much of what it lacks it takes up over so many metres of sea.</summary>
    public double DampOnEntering { get; init; } = 0.75;
    public double DampFromSea { get; init; } = 0.35;
    /// <summary>How much of its damp it rains out over so many metres of plain, and how much for climbing the land's whole height.</summary>
    public double RainOnPlains { get; init; } = 0.07;
    public double RainOnClimbing { get; init; } = 4.0;
    /// <summary>The "so many metres" of the two above.</summary>
    public double DampMetres { get; init; } = 1000;
    /// <summary>How much of the rain the land gives back to the air. With more of it, rain reaches further inland.</summary>
    public double GivenBack { get; init; } = 0.45;
    /// <summary>Rain is spread over this many metres, so that country is wet or dry in whole regions and not in specks.</summary>
    public double RainSpread { get; init; } = 200;
    public double LeastRain { get; init; } = 0.15;
    public double MostRain { get; init; } = 2.5;

    /// <summary>How much drier hot country is for the same rain.</summary>
    public double DryHeat { get; init; } = 0.25;
    /// <summary>How much damper the banks of a river are, and the discharge from which on they are so in full.</summary>
    public double DampBanks { get; init; } = 0.22;
    public double DampBankDischarge { get; init; } = 400;

    /// <summary>Snow is all that falls where it is as cold as the first or colder, and nothing where it is as warm as the second.</summary>
    public double AllSnow { get; init; } = 0.18;
    public double NoSnow { get; init; } = 0.42;

    /// <summary>
    /// Weather in real metres. Without it all land has the same weather for its size: its highest peak is as cold and makes as much rain
    /// whether it is a hill or a great mountain, and a tenth of the land is in the driest tenth.
    /// </summary>
    public RealWeather? Real { get; init; }
}

/// <summary>
/// Weather that depends on how high land really is, and on nothing else of it. A place then has the same weather whatever the rest of
/// the land is like, and a land may be dry or wet as a whole. The numbers suit land of some hundred kilometres with peaks of two or
/// three thousand metres.
/// </summary>
public sealed record RealWeather
{
    /// <summary>How many metres air has to climb to lose <see cref="ClimateSettings.RainOnClimbing"/> of its damp.</summary>
    public double ClimbMetres { get; init; } = 2260;
    /// <summary>How many metres up it is colder by <see cref="ClimateSettings.PeakCooling"/>.</summary>
    public double CoolingMetres { get; init; } = 1800;
    /// <summary>
    /// How much of its damp air loses in a kilometre where the rain counts as 1. It goes with <see cref="ClimateSettings.DampMetres"/>: this
    /// is for about 40,000. In a small world with 1000, about 0.1 gives dry and wet country, and this would drown it all.
    /// </summary>
    public double RainOfOne { get; init; } = 0.00285;
    /// <summary>The rain that makes land 0 damp, 0.1 damp and so on up to 1, in steps that are all the same.</summary>
    public IReadOnlyList<double> RainForDamp { get; init; } = [0.15, 0.265, 0.38, 0.49, 0.615, 0.78, 0.985, 1.205, 1.485, 1.88, 2.5];
}

/// <summary>
/// The weather the land makes. Damp comes off the sea with the wind and falls as rain where the air has to climb, so that country
/// behind a range is dry. It is colder towards one side and higher up.
/// </summary>
public sealed class Climate
{
    private const ulong ColdSalt = 0x2545F4914F6CDD1DUL, WindSalt = 0x94D049BB133111EBUL;
    private const ulong TemperatureSalt = 0xBF58476D1CE4E5B9UL, RainSalt = 0x7FB5D329728EA185UL;

    private readonly ulong seed;
    private readonly ClimateSettings s;

    public Climate(ulong seed, ClimateSettings settings)
    {
        (this.seed, s) = (seed, settings);
        WindToward = s.WindToward ?? LandNoise.Unit(seed ^ WindSalt, 0, 0) * 2 * Math.PI;
        ColdToward = s.ColdToward ?? LandNoise.Unit(seed ^ ColdSalt, 0, 0) * 2 * Math.PI;
    }

    /// <summary>In radians from east towards south.</summary>
    public double WindToward { get; }
    public double ColdToward { get; }

    /// <summary>How much rain each node gets, about 1 on average over land. The heights can be in any unit.</summary>
    /// <param name="share">How much of its rain each node really gets, for country that is to be drier or wetter: 1 leaves it as it is.</param>
    /// <param name="metres">
    /// Whether the heights are in metres. <see cref="ClimateSettings.Real"/> counts only then, and the mean may be any other number.
    /// </param>
    public double[] Rainfall(LandGrid grid, double[] height, bool[] sea, double[]? share = null, bool metres = false)
    {
        RealWeather? real = metres ? s.Real : null;
        double[] rain = Blow(grid, height, sea, real?.ClimbMetres ?? Math.Max(1e-9, height.Max()));
        Spread(grid, rain, Math.Max(1, (int)Math.Round(s.RainSpread / grid.Spacing)));
        double sum = 0;
        int land = 0;
        for (int i = 0; i < grid.Count; i++)
            if (!sea[i]) { sum += rain[i]; land++; }
        double one = real?.RainOfOne ?? (land > 0 ? sum / land : 1);
        for (int i = 0; i < grid.Count; i++)
        {
            double varied = 1 + s.RainNoise * Vary(RainSalt, grid.X(i), grid.Z(i));
            rain[i] = Math.Clamp(rain[i] / Math.Max(one, 1e-9) * varied * (share?[i] ?? 1), s.LeastRain, s.MostRain);
        }
        return rain;
    }

    /// <summary>The temperature at a height, from 0 in the ice to 1 in the tropics.</summary>
    /// <param name="radius">From the middle of the land to its sides, in metres.</param>
    /// <param name="peak">The height that loses <see cref="ClimateSettings.PeakCooling"/>, in the unit of <paramref name="height"/>. Not used with <see cref="ClimateSettings.Real"/>.</param>
    public double Temperature(double x, double z, double radius, double height, double peak)
    {
        double t = Math.Clamp((x * Math.Cos(ColdToward) + z * Math.Sin(ColdToward)) / radius, -1, 1);
        double side = s.WarmSide + (s.ColdSide - s.WarmSide) * (t + 1) / 2;
        return Math.Clamp(side + s.TemperatureNoise * Vary(TemperatureSalt, x, z) - s.PeakCooling * Math.Max(0, height) / (s.Real?.CoolingMetres ?? peak), 0, 1);
    }

    /// <summary>How much of what falls at a temperature is snow, 0 to 1. It melts all at once, so such rivers cut harder.</summary>
    public double SnowShare(double temperature) => LandNoise.Smooth(Math.Clamp((s.NoSnow - temperature) / (s.NoSnow - s.AllSnow), 0, 1));

    /// <summary>
    /// How damp each node is, 0 to 1. It is the node's place among all land from the driest to the wettest, so every land has dry and
    /// wet country, however much it rains there. With <see cref="ClimateSettings.Real"/> it follows from the node's own rain alone. The
    /// sea is 1.
    /// </summary>
    public double[] Moisture(double[] rain, bool[] sea, double[] temperature)
    {
        if (s.Real is { } real)
            return [.. rain.Select((fell, i) => sea[i] ? 1 : Math.Clamp(Damp(fell, real.RainForDamp) - s.DryHeat * (temperature[i] - 0.5), 0, 1))];
        int[] land = [.. Enumerable.Range(0, rain.Length).Where(i => !sea[i]).OrderBy(i => rain[i]).ThenBy(i => i)];
        double[] moisture = new double[rain.Length];
        Array.Fill(moisture, 1);
        for (int place = 0; place < land.Length; place++)
        {
            int i = land[place];
            double rank = land.Length > 1 ? place / (double)(land.Length - 1) : 0.5;
            moisture[i] = Math.Clamp(rank - s.DryHeat * (temperature[i] - 0.5), 0, 1);
        }
        return moisture;
    }

    /// <summary>Makes land damper where much water runs through it.</summary>
    public void DampenBanks(double[] moisture, bool[] sea, double[] discharge)
    {
        for (int i = 0; i < moisture.Length; i++)
            if (!sea[i]) moisture[i] = Math.Min(1, moisture[i] + s.DampBanks * LandNoise.Smooth(Math.Clamp(discharge[i] / s.DampBankDischarge, 0, 1)));
    }

    private static double Damp(double rain, IReadOnlyList<double> rainFor)
    {
        if (rain <= rainFor[0]) return 0;
        for (int k = 1; k < rainFor.Count; k++)
            if (rain <= rainFor[k]) return (k - 1 + (rain - rainFor[k - 1]) / (rainFor[k] - rainFor[k - 1])) / (rainFor.Count - 1);
        return 1;
    }

    /// <summary>Sends air across the land on lines half a node apart and lets it rain.</summary>
    private double[] Blow(LandGrid grid, double[] height, bool[] sea, double highest)
    {
        double[] rain = new double[grid.Count];
        int[] visits = new int[grid.Count];
        double ux = Math.Cos(WindToward), uz = Math.Sin(WindToward);
        double reach = grid.Radius * Math.Sqrt(2), step = grid.Spacing * 0.5;
        for (double across = -reach; across <= reach; across += step)
        {
            double damp = s.DampOnEntering, before = double.NaN;
            for (double along = -reach; along <= reach; along += step)
            {
                double x = along * ux - across * uz, z = along * uz + across * ux;
                if (Math.Abs(x) > grid.Radius || Math.Abs(z) > grid.Radius) continue;
                int node = (int)Math.Round((z + grid.Radius) / grid.Spacing) * grid.Side + (int)Math.Round((x + grid.Radius) / grid.Spacing);
                double here = grid.Between(height, x, z) / highest;
                if (sea[node]) damp += (1 - damp) * Math.Min(1, s.DampFromSea * step / s.DampMetres);
                else
                {
                    double climb = double.IsNaN(before) ? 0 : Math.Max(0, here - before);
                    double falls = Math.Min(damp, damp * (s.RainOnPlains * step / s.DampMetres + s.RainOnClimbing * climb));
                    damp -= falls * (1 - s.GivenBack);
                    rain[node] += falls / (step / 1000);
                }
                visits[node]++;
                before = here;
            }
        }
        for (int i = 0; i < grid.Count; i++)
            if (visits[i] > 0) rain[i] /= visits[i];
        return rain;
    }

    private double Vary(ulong salt, double x, double z) => LandNoise.Fbm(seed ^ salt, x / s.NoiseWavelength, z / s.NoiseWavelength, 3, 0.5);

    /// <summary>Replaces each value by the mean of those up to <paramref name="reach"/> nodes away, along both axes, three times over.</summary>
    private static void Spread(LandGrid grid, double[] field, int reach)
    {
        double[] next = new double[field.Length];
        int side = grid.Side;
        for (int pass = 0; pass < 3; pass++)
            for (int axis = 0; axis < 2; axis++)
            {
                for (int row = 0; row < side; row++)
                {
                    int Node(int along) => axis == 0 ? row * side + Math.Clamp(along, 0, side - 1) : Math.Clamp(along, 0, side - 1) * side + row;
                    double sum = 0;
                    for (int k = -reach; k <= reach; k++) sum += field[Node(k)];
                    for (int along = 0; along < side; along++)
                    {
                        next[Node(along)] = sum / (2 * reach + 1);
                        sum += field[Node(along + reach + 1)] - field[Node(along - reach)];
                    }
                }
                next.CopyTo(field, 0);
            }
    }
}
