namespace RustyWorlds.Land;

/// <summary>What a layer of relief may go by at a point.</summary>
/// <param name="Ground">The land there as the large map has it, before a river cuts into it.</param>
/// <param name="SlopeX">
/// With <paramref name="SlopeZ"/>, how much that land rises for each metre east and south, over the distance in
/// <see cref="WalkedSettings.LandSlopeOver"/>. Both are 0 unless the layer has <see cref="ReliefLayer.ReadsSlope"/>.
/// </param>
public readonly record struct LayerPoint(double X, double Z, Ground Ground, double SlopeX, double SlopeZ)
{
    /// <summary>Rise over run, uphill.</summary>
    public double Slope => Math.Sqrt(SlopeX * SlopeX + SlopeZ * SlopeZ);
}

/// <summary>
/// One size of bumps that the large map leaves out. By itself it is even noise. Where there is how much of it, and what shape it has, a
/// game can say with a function, which several threads call at once and which has to give the same for the same place.
/// </summary>
/// <param name="Wavelength">How long the bumps are, in metres.</param>
/// <param name="Height">How far they go up and down at most, in metres.</param>
public sealed record ReliefLayer(double Wavelength, double Height)
{
    /// <summary>How many sizes there are of them, each about half as long as the last and weaker by <see cref="Persistence"/>.</summary>
    public int Octaves { get; init; } = 1;
    public double Persistence { get; init; } = 0.5;
    /// <summary>How much of it there is at a place, usually 0 to 1. Without one it is the ground's <see cref="Ground.Uneven"/>.</summary>
    public Func<LayerPoint, double>? Weight { get; init; }
    /// <summary>Another shape in place of the noise, from the layer's own seed: about -1 to 1.</summary>
    public Func<ulong, LayerPoint, double>? Shape { get; init; }
    /// <summary>Whether <see cref="Weight"/> or <see cref="Shape"/> goes by the slope. That costs time, so it is worked out only for a layer that says so.</summary>
    public bool ReadsSlope { get; init; }
    /// <summary>
    /// Tells the layer's noise from that of the others: its seed is the land's with this laid over it. Without one it goes by the layer's place
    /// in the list, and one that is put before it changes it.
    /// </summary>
    public ulong? Salt { get; init; }

    internal double At(ulong seed, in LayerPoint at)
    {
        double weight = Weight is null ? at.Ground.Uneven : Weight(at);
        if (weight == 0) return 0;
        double shape = Shape is null ? LandNoise.Fbm(seed, at.X / Wavelength, at.Z / Wavelength, Octaves, Persistence) : Shape(seed, at);
        return Height * weight * shape;
    }
}
