namespace RustyWorlds.Playing;

/// <summary>
/// What can't be taken back asks first, also by typing: 'journal remove 2' only asks, and 'journal remove 2 yes' does it. The number stands in
/// both, so that a yes never answers another question than the one they read.
/// </summary>
internal static class Certain
{
    internal const string Yes = "yes", No = "no";

    /// <summary>Whether a line such as "journal remove 2" would take something out and doesn't say yes to it, so that it changes nothing.</summary>
    internal static bool Asks(string[] words, string remove) => words.Length > 2 && words[1].Equals(remove, StringComparison.OrdinalIgnoreCase) && Answer(words, out _) != true;

    /// <summary>What they say to it after the number: yes, no, or nothing yet.</summary>
    /// <param name="words">The line.</param>
    /// <param name="known">False when they said something else there.</param>
    internal static bool? Answer(string[] words, out bool known)
    {
        bool? said = words.Length != 4 ? null : words[3].Equals(Yes, StringComparison.OrdinalIgnoreCase) ? true : words[3].Equals(No, StringComparison.OrdinalIgnoreCase) ? false : null;
        known = said is not null || words.Length == 3;
        return said;
    }
}
