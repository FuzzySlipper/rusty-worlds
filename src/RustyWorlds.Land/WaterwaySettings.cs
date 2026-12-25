namespace RustyWorlds.Land;

/// <summary>What boats need of a river, and how a river runs and floods. Flows are in cubic metres a second and gradients are rise over run.</summary>
public sealed record WaterwaySettings
{
    /// <summary>The least mean flow that each needs, and the steepest water it can go on. Steeper water is rapids.</summary>
    public double CanoeFlow { get; init; } = 5;
    public double BoatFlow { get; init; } = 40;
    public double GreatFlow { get; init; } = 150;
    public double CanoeGradient { get; init; } = 0.01;
    public double BoatGradient { get; init; } = 0.002;
    public double GreatGradient { get; init; } = 0.001;
    /// <summary>On foot one gets through a canoe's river where it runs no steeper than this.</summary>
    public double FordGradient { get; init; } = 0.002;

    /// <summary>
    /// A river fills its banks at so many times its mean flow where the country is damp, and at so many times more where it is dry. A
    /// flood like that comes about every other year.
    /// </summary>
    public double DampSwelling { get; init; } = 3;
    public double DrySwelling { get; init; } = 7;
    /// <summary>Its flood plain is what lies no higher above the full river than this, in metres, and no further off than so many of its widths.</summary>
    public double StormMargin { get; init; } = 1;
    public double FloodPlainWidths { get; init; } = 20;

    /// <summary>A steeper river cuts down into rock.</summary>
    public double IncisedGradient { get; init; } = 0.01;
    /// <summary>A river parts into many above a gradient of the first times its flow to the power of the second (Leopold and Wolman, 1957).</summary>
    public double BraidGradient { get; init; } = 0.012;
    public double BraidExponent { get; init; } = -0.44;

    /// <summary>How rough a bed is, by Manning's rule. This is a winding river with some weeds and stones.</summary>
    public double Roughness { get; init; } = 0.035;
    /// <summary>Metres a second, from a slack river in the plain to a torrent.</summary>
    public double Slowest { get; init; } = 0.2;
    public double Fastest { get; init; } = 3;
    /// <summary>Water that stands level still drains as if it had this gradient.</summary>
    public double LeastGradient { get; init; } = 1e-4;

    /// <summary>
    /// How deep the water stands, in metres, in a bed so many metres wide that carries this flow: Manning's rule for a wide bed. How much
    /// a flood rises is the difference of two of these. It is less in a wide bed and in a steep one.
    /// </summary>
    public double Stage(double flow, double width, double gradient) =>
        Math.Pow(Math.Max(0, flow) * Roughness / (width * Math.Sqrt(Math.Max(gradient, LeastGradient))), 3.0 / 5.0);

    /// <summary>How fast the water of a wide bed runs on the whole.</summary>
    public double Velocity(double depth, double gradient) =>
        Math.Clamp(Math.Pow(depth, 2.0 / 3.0) * Math.Sqrt(Math.Max(0, gradient)) / Roughness, Slowest, Fastest);
}
