namespace RustyWorlds.Presentation;

/// <summary>
/// How bright a flash of lightning is, for the light that a game puts into the scene for it: at once at its brightest, gone in half a second, and weaker the
/// further off it struck. What colour it has and what the bolt looks like is the game's.
/// </summary>
/// <example><code>
/// float strong = flash.Of(ago, strike.From(eye.X, eye.Z), strike.Draw);
/// engine.Graphics.UpdateLight(new(light, new LightRequest(id, false, 0, Flash(strong))));
/// // The storm's own cloud, lit from within. How far off that is, the Engine shows by itself, so none of it is taken off here.
/// engine.CameraView.SetCloudLight(new(1, new((float)strike.X, (float)strike.Z), 4500, colour * flash.Of(ago, 0, strike.Draw)));
/// </code></example>
public sealed record LightningFlash
{
    /// <summary>For how long there is something of it, in seconds.</summary>
    public double Lasts { get; init; } = .5;

    /// <summary>How strong its light is right beside it, and at what distance half of that is left, in metres.</summary>
    public float Brightest { get; init; } = 9;
    public float Half { get; init; } = 2500;

    /// <summary>
    /// Whether it lights up a second time before it is gone, as most do. More often it never does: light that flickers more than three times in a second
    /// can bring on a fit. For whoever minds even that, a game offers to turn this off.
    /// </summary>
    public bool Twice { get; init; } = true;

    /// <summary>How strong its light is.</summary>
    /// <param name="ago">How many seconds ago it struck.</param>
    /// <param name="metres">How far off.</param>
    /// <param name="draw">The strike's own number from 0 to 1, so that no two are quite alike.</param>
    public float Of(double ago, double metres, double draw)
    {
        if (!(ago >= 0 && ago < Lasts)) return 0;
        // The second begins between a third and half of the way through.
        double part = ago / Lasts, second = 1 / 3.0 + draw / 6, light = Math.Exp(-9 * part);
        if (Twice && part >= second) light += (.45 + .4 * draw) * Math.Exp(-9 * (part - second));
        double off = metres / Half;
        return (float)(Brightest * light * (1 - part) / (1 + off * off));
    }
}
