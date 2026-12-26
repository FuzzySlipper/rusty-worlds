namespace RustyWorlds.Developing;

/// <summary>
/// One thing a developer can have drawn over the game, such as where everyone is and what they do. Every system may bring its own, and so
/// may a game. It is asked for only while it is on, so it may do work that play couldn't afford.
/// </summary>
public interface IOverlay
{
    /// <summary>What it is switched by: one word, in small letters.</summary>
    string Name { get; }

    /// <summary>What it shows, in a sentence for whoever chooses one.</summary>
    string Shows { get; }

    /// <summary>Draws it as things are now. It changes nothing in the game.</summary>
    void Draw(Drawing on);

    /// <summary>It was switched off, or went with its scene. Whatever it kept or had others keep for it goes.</summary>
    void Off() { }
}

/// <summary>An overlay that is no more than a way to draw it.</summary>
public sealed class Overlay(string name, string shows, Action<Drawing> draw) : IOverlay
{
    public string Name => name;
    public string Shows => shows;
    public void Draw(Drawing on) => draw(on);
}
