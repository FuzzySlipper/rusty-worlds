namespace RustyWorlds.Reading;

/// <summary>
/// Where the pages of a text begin, by the number of the letter. Whoever draws a text knows how much of it fits and says so. Until then, and for
/// whoever plays in words, it is so many letters to a page.
/// </summary>
public static class Pages
{
    /// <summary>What begins a new page in a text, wherever the last one ends.</summary>
    public const char Break = '\f';

    /// <summary>How many letters a page has at most when nobody draws it.</summary>
    public const int Letters = 900;

    /// <summary>
    /// Where the pages begin when each has at most so many letters. One ends after a paragraph if at least half of it is full by then, or else
    /// after a sentence or a word.
    /// </summary>
    public static IReadOnlyList<int> Of(string text, int letters = Letters)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(letters, 2);
        List<int> starts = [0];
        for (int from = 0; ;)
        {
            int forced = text.IndexOf(Break, from);
            int end = forced < 0 ? text.Length : forced;
            if (end - from > letters)
            {
                from = Ends(text, from, letters);
                // The next page begins with a letter, and there is none for nothing.
                while (from < text.Length && text[from] is ' ' or '\n') from++;
                if (from == text.Length) return starts;
                if (from == end) from++;
            }
            else if (forced < 0) return starts;
            else from = forced + 1;
            starts.Add(from);
        }
    }

    private static int Ends(string text, int from, int letters)
    {
        int most = from + letters, half = from + letters / 2;
        int at = Last("\n");
        if (at < 0) at = Math.Max(Last(". "), Math.Max(Last("? "), Last("! ")));
        if (at < 0) at = text.LastIndexOf(' ', most - 1, letters - 1);
        if (at > from) return at + 1 < most && text[at] != ' ' && text[at] != '\n' ? at + 2 : at + 1;
        // One word without an end. Two halves of one letter stay together.
        return char.IsLowSurrogate(text[most]) ? most - 1 : most;

        // The last of these that ends within the second half of the page.
        int Last(string what) => text.LastIndexOf(what, most - 1, most - half, StringComparison.Ordinal);
    }

    /// <summary>Whether these can be the pages of a text: the first begins at 0 and each after the one before, within the text.</summary>
    public static bool Fit(string text, IReadOnlyList<int> starts)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(starts);
        if (starts.Count == 0 || starts[0] != 0) return false;
        for (int i = 1; i < starts.Count; i++) if (starts[i] <= starts[i - 1] || starts[i] > text.Length) return false;
        return true;
    }

    /// <summary>On which page a spot is, from 0 on.</summary>
    public static int At(IReadOnlyList<int> starts, int spot)
    {
        ArgumentNullException.ThrowIfNull(starts);
        int page = 0;
        while (page + 1 < starts.Count && starts[page + 1] <= spot) page++;
        return page;
    }

    /// <summary>What stands on a page.</summary>
    public static string Read(string text, IReadOnlyList<int> starts, int page)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(starts);
        int from = starts[page], to = page + 1 < starts.Count ? starts[page + 1] : text.Length;
        return text[from..to].Trim(Break, '\n', ' ');
    }
}
