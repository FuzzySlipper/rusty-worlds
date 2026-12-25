namespace RustyWorlds.Land;

/// <summary>The numbers <see cref="Rock"/> works with. Lengths are in metres.</summary>
public sealed record RockSettings
{
    /// <summary>The size of the bands of hard and soft rock, and how strongly they differ.</summary>
    public double Wavelength { get; init; } = 1100;
    public double Contrast { get; init; } = 1.1;
    /// <summary>How the bands are bent. With <see cref="SeededLandSettings"/>' own numbers they follow its ranges.</summary>
    public double WarpWavelength { get; init; } = 3500;
    public double WarpDistance { get; init; } = 1400;
    public double Persistence { get; init; } = 0.5;

    /// <summary>The size of limestone country and of the patches in it, and how sharply it is set off from the rest.</summary>
    public double LimestoneWavelength { get; init; } = 26_000;
    public double LimestonePatches { get; init; } = 5_200;
    public double LimestoneContrast { get; init; } = 2.4;
    /// <summary>Rock is limestone from this much solubility on. The rest goes by its hardness.</summary>
    public double LimestoneFrom { get; init; } = 0.55;
    public double CrystallineFrom { get; init; } = 0.75;
    public double SandstoneFrom { get; init; } = 0.5;
}

/// <summary>The kinds of rock that hardness and solubility make.</summary>
public enum RockKind : byte { Shale, Sandstone, Limestone, Crystalline }

/// <summary>What the land is made of. Erosion asks how hard it is; a game that makes caves asks where it dissolves.</summary>
public static class Rock
{
    private const ulong HardnessSalt = 0x9B05688C2B3E6C1FUL;
    private const ulong LimestoneSalt = 0x7A4D9B2E5C1F8361UL, PatchSalt = 0x3E91C4A7F20B65D3UL;

    /// <summary>How hard the rock is at each node, 0 to 1.</summary>
    public static double[] Hardness(LandGrid grid, ulong seed, RockSettings s) =>
        [.. Enumerable.Range(0, grid.Count).Select(i => Hardness(seed, grid.X(i), grid.Z(i), s))];

    public static double Hardness(ulong seed, double x, double z, RockSettings s)
    {
        (double wx, double wz) = SeededLand.Warp(seed, x, z, s.WarpWavelength, s.WarpDistance, s.Persistence);
        return LandNoise.Smooth(Math.Clamp(0.5 + (s.Contrast * LandNoise.Fbm(seed ^ HardnessSalt, wx / s.Wavelength, wz / s.Wavelength, 3, s.Persistence)), 0, 1));
    }

    /// <summary>How easily water dissolves the rock at a point, 0 to 1. It has nothing to do with the hardness or the climate.</summary>
    public static double Solubility(ulong seed, double x, double z, RockSettings s)
    {
        double country = 0.5 + (0.5 * LandNoise.Fbm(seed ^ LimestoneSalt, x / s.LimestoneWavelength, z / s.LimestoneWavelength, 4, 0.52));
        double patch = 0.5 + (0.5 * LandNoise.Fbm(seed ^ PatchSalt, x / s.LimestonePatches, z / s.LimestonePatches, 3, 0.5));
        double both = (0.65 * country) + (0.35 * patch);
        return Math.Clamp(0.5 + ((both - 0.5) * s.LimestoneContrast), 0.0, 1.0);
    }

    public static RockKind Kind(double hardness, double solubility, RockSettings s) =>
        solubility >= s.LimestoneFrom ? RockKind.Limestone
        : hardness >= s.CrystallineFrom ? RockKind.Crystalline
        : hardness >= s.SandstoneFrom ? RockKind.Sandstone
        : RockKind.Shale;
}
