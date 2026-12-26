namespace RustyWorlds.Reading;

/// <summary>
/// Letters to choose one by one, for whoever writes with a controller. The rows are the game's, for its own language, and beneath them lie the
/// space, a new line, large letters and taking back the last.
/// </summary>
public sealed class LetterPad
{
    /// <summary>The letters there are when a game says nothing.</summary>
    public static IReadOnlyList<string> English { get; } = ["abcdefghij", "klmnopqrst", "uvwxyz.,?!", "0123456789", "-'\"():;/&+"];

    /// <summary>What lies beneath the letters, from the left.</summary>
    public static IReadOnlyList<string> Below { get; } = ["space", "line", "large", "back"];

    private readonly IReadOnlyList<string> rows;

    public LetterPad(IReadOnlyList<string>? rows = null)
    {
        this.rows = rows ?? English;
        if (this.rows.Count == 0 || this.rows.Any(string.IsNullOrEmpty)) throw new ArgumentException("A row of letters is empty.", nameof(rows));
    }

    public IReadOnlyList<string> Rows => rows;

    /// <summary>The row they are on, from 0 on. The one after the last of the letters is <see cref="Below"/>.</summary>
    public int Row { get; private set; }
    public int Column { get; private set; }

    /// <summary>Whether the letters are large. After one of them they are small again.</summary>
    public bool IsLarge { get; private set; }

    private int Width(int row) => row < rows.Count ? rows[row].Length : Below.Count;

    /// <summary>To the next one in a direction, and from the edge to the other side.</summary>
    public void Move(int right, int down)
    {
        int was = Width(Row), row = ((Row + down) % (rows.Count + 1) + rows.Count + 1) % (rows.Count + 1);
        // What lies beneath is wider than a letter, so they come down to what is under them.
        if (row != Row) (Column, Row) = (Math.Min(Column * Width(row) / was, Width(row) - 1), row);
        Column = ((Column + right) % Width(Row) + Width(Row)) % Width(Row);
    }

    /// <summary>Goes to one of them, by a click. False when there is none there.</summary>
    public bool Point(int row, int column)
    {
        if (row < 0 || row > rows.Count || column < 0 || column >= Width(row)) return false;
        (Row, Column) = (row, column);
        return true;
    }

    /// <summary>What a text becomes when they press the one they are on.</summary>
    public string Press(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Row < rows.Count)
        {
            string letter = rows[Row][Column].ToString();
            if (IsLarge) letter = letter.ToUpperInvariant();
            IsLarge = false;
            return text + letter;
        }
        switch (Below[Column])
        {
            case "space": return text + " ";
            case "line": return text + "\n";
            case "large": IsLarge = !IsLarge; return text;
            default: return Back(text);
        }
    }

    /// <summary>The text without its last letter, however many characters that is made of.</summary>
    public static string Back(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        int[] letters = System.Globalization.StringInfo.ParseCombiningCharacters(text);
        return letters.Length == 0 ? "" : text[..letters[^1]];
    }
}
