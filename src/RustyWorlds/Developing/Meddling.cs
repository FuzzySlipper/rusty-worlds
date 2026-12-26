namespace RustyWorlds.Developing;

/// <summary>
/// Whether a developer has changed a game in a way that play couldn't, such as by a jump. Such a game no longer saves itself, so that a
/// test can't damage a world: give <see cref="Happened"/> to the <c>isOn</c> of <see cref="Saving.Autosave"/>. Whoever saves it by hand
/// means to. It is over when a game begins or is loaded.
/// </summary>
public sealed class Meddling
{
    /// <summary>What is said the first time.</summary>
    public const string Says = "From now on this game doesn't save itself, until it is started or loaded again. Saving by hand still works.";

    /// <summary>What the developer did first, or null while the game is as it was played.</summary>
    public string? By { get; private set; }
    public bool Happened => By is not null;

    /// <summary>A developer has done something. It returns what to add to the answer: something the first time, and nothing after that.</summary>
    public string Did(string what)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(what);
        if (Happened) return "";
        By = what;
        return $" {Says}";
    }

    /// <summary>Another game begins, or the same one from a save.</summary>
    public void Begin() => By = null;
}
