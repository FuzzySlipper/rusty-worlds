using System.Numerics;

namespace RustyWorlds.Actors;

/// <summary>
/// The mind that does what someone at the controls asks: it drives the player, or anyone it is given to. Every press is one
/// wish, asked for once, and a held direction lasts until it is let go.
/// </summary>
public sealed class Controls : IMind
{
    private Vector3 way;
    private float pace;
    private Vector3? look;
    private (string Deed, ActorId? At)? pressed;

    /// <summary>What came of the last wish or was done to them, for the game to show.</summary>
    public News? Last { get; private set; }

    /// <summary>What is held now: a way across the floor, in the place's coordinates, none for standing still, and where they look.</summary>
    public void Hold(Vector3 toward, Vector3 looking) => (way, pace, look) = (toward, MathF.Min(1, toward.Length()), looking);

    /// <summary>A key for an action went down. It is asked for at the next step, and not again while the key stays down.</summary>
    /// <param name="deed">The game's name for the action.</param>
    /// <param name="at">
    /// Whom it is meant for. A key names nobody, so a game that wants whoever the view points at asks <see cref="Strikes.Ahead"/>.
    /// </param>
    public void Press(string deed, ActorId? at = null) => pressed = (deed, at);

    /// <summary>Lets everything go, as when the controls are taken away or the game pauses.</summary>
    public void Release() => (way, pace, look, pressed) = (default, 0, null, null);

    public Wish Choose(Knowing knowing)
    {
        (string? deed, ActorId? at) = pressed ?? default;
        pressed = null;
        return new Wish(pace > 0 ? Way.Along : Way.Stay, way, pace, look, deed, at);
    }

    public void Told(in News news) => Last = news;
}
