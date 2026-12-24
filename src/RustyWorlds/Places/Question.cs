using RustyWorlds.Actors;

namespace RustyWorlds.Places;

/// <summary>
/// Something a game asks about where someone is: whether there is a roof, how dark it is, whose law holds. The questions are
/// the game's, and it writes each of them once. Ask what a place is like, never of what kind it is.
/// </summary>
/// <param name="name">The game's word for it, for messages and tests.</param>
/// <param name="otherwise">The answer where no place says anything.</param>
public sealed class Question<T>(string name, T otherwise)
{
    public string Name { get; } = name;
    public T Otherwise { get; } = otherwise;
    public override string ToString() => Name;
}

/// <summary>
/// Answers a question for a spot by looking there, such as up for a roof. False when it can't tell, as when the ground there
/// isn't loaded, and then the place answers. It is asked many times a step, so it makes nothing new.
/// </summary>
public delegate bool LooksThere<T>(in Spot at, out T answer);

/// <summary>What a place says to one question: always the same, or by the spot.</summary>
internal sealed class Answer<T>
{
    internal T Always { get; init; } = default!;
    internal Func<Spot, T>? There { get; init; }
    internal Func<Spot, T, T>? Shading { get; init; }
}
