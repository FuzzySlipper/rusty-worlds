namespace RustyWorlds.Land;

/// <summary>What kind of country a place is, by its weather, its height and how bare it is.</summary>
public enum Biome : byte { Sea, IceField, Tundra, BorealForest, ColdSteppe, TemperateForest, Grassland, Shrubland, Desert, Rainforest, Alpine }

/// <summary>Where one kind of country ends and the next begins. A game that wants other kinds has its own rule instead.</summary>
public sealed record BiomeSettings
{
    /// <summary>Up to these temperatures: ice, tundra, and boreal forest or cold steppe.</summary>
    public double Ice { get; init; } = 0.14;
    public double Tundra { get; init; } = 0.28;
    public double Cool { get; init; } = 0.45;
    /// <summary>Above these, dry country is shrubland and wet country rainforest.</summary>
    public double Hot { get; init; } = 0.62;
    public double Tropical { get; init; } = 0.72;
    /// <summary>Drier than this is desert, and drier than this in the heat is shrubland.</summary>
    public double Desert { get; init; } = 0.22;
    public double Shrub { get; init; } = 0.45;
    /// <summary>Damper than these is forest: boreal, temperate and rainforest.</summary>
    public double Boreal { get; init; } = 0.4;
    public double Forest { get; init; } = 0.55;
    public double Rainforest { get; init; } = 0.7;
    /// <summary>From this much bare rock on, it is alpine.</summary>
    public double AlpineRock { get; init; } = 0.72;
}

public static class Biomes
{
    /// <param name="bareRock">0 to 1, as <see cref="Ground.Rock"/>.</param>
    public static Biome Of(double temperature, double moisture, double bareRock, BiomeSettings s)
    {
        if (temperature < s.Ice) return Biome.IceField;
        if (bareRock >= s.AlpineRock) return Biome.Alpine;
        if (temperature < s.Tundra) return Biome.Tundra;
        if (temperature < s.Cool) return moisture > s.Boreal ? Biome.BorealForest : Biome.ColdSteppe;
        if (moisture < s.Desert) return Biome.Desert;
        if (temperature > s.Tropical && moisture > s.Rainforest) return Biome.Rainforest;
        if (temperature > s.Hot && moisture < s.Shrub) return Biome.Shrubland;
        return moisture > s.Forest ? Biome.TemperateForest : Biome.Grassland;
    }
}
