namespace RustyWorlds.Handling;

/// <summary>A kind of things that a player can look for in <see cref="Search"/>. What isn't of it fades where it lies, and nothing moves.</summary>
/// <param name="Name">What the player calls it: "Food".</param>
/// <param name="Has">Whether something is of that kind. It is asked for everything whenever the page is written, so it makes nothing new.</param>
public sealed record PackFilter(string Name, Func<Lot, bool> Has);
