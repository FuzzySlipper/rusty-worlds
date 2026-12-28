namespace RustyWorlds.Presentation;

/// <summary>
/// Where a page finds a picture that the game has named. It is a file of the game's own content, "pictures/apple.png", in a folder that the
/// project opens to its page: <c>&lt;RustyEngineProductUiContent Include="pictures" /&gt;</c>. Or it is the <c>Url()</c> of a <c>UiImage</c>
/// that the game keeps open, for one that lies in a bundle.
/// </summary>
public static class Pictures
{
    private const string Content = "product-content/", Granted = "/__rusty/product/runtime/ui-images/";

    /// <summary>The address for the page, or "" for no picture. Worlds' own pages ask this themselves, so it is for a game that shows the same picture on a page of its own.</summary>
    /// <exception cref="ArgumentException">It is neither of the two, such as an address from outside or a path that leaves the content.</exception>
    public static string AddressOf(string? picture)
    {
        if (string.IsNullOrEmpty(picture)) return "";
        if (picture.StartsWith(Granted, StringComparison.Ordinal) && picture.Length > Granted.Length && picture.AsSpan(Granted.Length).IndexOfAnyExceptInRange('0', '9') < 0) return picture;
        foreach (Range part in picture.AsSpan().Split('/'))
            if (picture.AsSpan(part) is "" or "." or ".." || !IsPlain(picture.AsSpan(part)))
                throw new ArgumentException($"\"{picture}\" is no picture that a page can show. Name a file of the game's content, such as \"pictures/apple.png\", with nothing in it but letters, digits and . - _ @ + ~", nameof(picture));
        return Content + picture;
    }

    private static bool IsPlain(ReadOnlySpan<char> part)
    {
        foreach (char one in part) if (!char.IsAsciiLetterOrDigit(one) && !".-_@+~".Contains(one)) return false;
        return true;
    }
}

/// <summary>The addresses that a page has asked for before, so that writing it again makes nothing new.</summary>
internal sealed class KnownPictures
{
    private readonly Dictionary<string, string> known = [];

    internal string AddressOf(string? picture)
    {
        if (string.IsNullOrEmpty(picture)) return "";
        if (!known.TryGetValue(picture, out string? address)) known.Add(picture, address = Pictures.AddressOf(picture));
        return address;
    }
}
