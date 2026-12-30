using System.Globalization;
using System.Text.Json.Nodes;

namespace RustyWorlds.Developing;

/// <summary>
/// One page of the developer menu: what a system, a game or a scene lets whoever works on it look at and change with the mouse. It is written
/// anew each time the page is read, so it always has things as they are now, and it is only read while somebody looks at it.
/// </summary>
/// <example><code>
/// new DeveloperPage("downpour", "The downpour", page =>
/// {
///     page.Says($"It is {clock}, and the storm is {storm.Off:0} m off.");
///     page.Switch("Push the storm away", storm.IsPushed, "words.do push", "words.do push");
///     page.Button("Just before the rain", "words.do before-the-rain");
/// })
/// </code></example>
/// <param name="name">What it is called by: one word, in small letters.</param>
/// <param name="title">What stands on its tab.</param>
/// <param name="write">Writes it as things are now. It changes nothing in the game.</param>
public sealed class DeveloperPage(string name, string title, Action<PageLines> write)
{
    public string Name { get; } = name.Length > 0 && !name.Any(char.IsWhiteSpace) ? name : throw new ArgumentException("A page's name is one word.", nameof(name));
    public string Title => title;

    internal JsonArray Lines()
    {
        PageLines lines = new();
        write(lines);
        return lines.Written;
    }
}

/// <summary>
/// What a page has on it, from the top down. Everything that does something is a command that also can be typed, so the menu, the console and a
/// script do the same thing and get the same answer.
/// </summary>
public sealed class PageLines
{
    /// <summary>Stands in a command for what a slider or a line to type in has.</summary>
    public const string Value = "{value}";

    internal JsonArray Written { get; } = [];

    /// <summary>How things stand.</summary>
    public void Says(string text) => Add("says", text);

    /// <summary>A picture, such as a town from above, with what it shows. It is drawn as wide as the page.</summary>
    /// <param name="shows">What it shows, for whoever can't see it.</param>
    /// <param name="svg">The picture. It is only looked at, so nothing in it does anything.</param>
    public void Picture(string shows, string svg)
    {
        ArgumentNullException.ThrowIfNull(svg);
        if (!svg.StartsWith("<svg", StringComparison.Ordinal)) throw new ArgumentException("A picture is an <svg>.", nameof(svg));
        Add("picture", shows)["svg"] = svg;
    }

    /// <summary>What the lines after it have in common.</summary>
    public void Under(string heading) => Add("under", heading);

    /// <summary>An extra panel on the page with a title and plain lines of text, for what holds right now.</summary>
    public void Panel(string heading, params IEnumerable<string> lines)
    {
        JsonObject line = Add("panel", heading);
        line["lines"] = new JsonArray([.. lines.Where(one => !string.IsNullOrWhiteSpace(one)).Select(one => JsonValue.Create(one))]);
    }

    /// <summary>
    /// Gives a command when it is clicked. The hint says what that does, for whoever rests the mouse on it. With a reason why not it can't be
    /// clicked, and says why.
    /// </summary>
    public void Button(string label, string command, string hint = "", string? whyNot = null)
    {
        JsonObject line = Add("button", label, hint);
        line["command"] = Checked(command);
        line["whyNot"] = whyNot;
    }

    /// <summary>A box to tick, with a command for each way.</summary>
    public void Switch(string label, bool isOn, string on, string off, string hint = "")
    {
        JsonObject line = Add("switch", label, hint);
        (line["isOn"], line["on"], line["off"]) = (isOn, Checked(on), Checked(off));
    }

    /// <summary>One of several, each with a command of its own. Which it is now is said by its label, and with null it is none of them.</summary>
    public void Choice(string label, string? now, params IEnumerable<(string Label, string Command)> choices)
    {
        JsonObject line = Add("choice", label);
        line["now"] = now;
        line["choices"] = Commands(choices);
    }

    /// <summary>A number to be dragged. The command is given once it is let go, with the number in place of <see cref="Value"/>.</summary>
    public void Slider(string label, string command, double value, double least, double most, double step, string unit = "")
    {
        if (!(double.IsFinite(least) && double.IsFinite(most) && least < most)) throw new ArgumentOutOfRangeException(nameof(most), most, "A slider goes from less to more.");
        if (!(step > 0)) throw new ArgumentOutOfRangeException(nameof(step), step, "A slider goes by steps.");
        JsonObject line = Add("slider", label);
        (line["command"], line["value"], line["least"], line["most"], line["step"], line["unit"]) = (WithValue(command), double.IsFinite(value) ? Math.Clamp(value, least, most) : least, least, most, step, unit);
    }

    /// <summary>A line to type in. What is typed takes the place of <see cref="Value"/> in the command, which is given with Enter. Numbers go in as they are, and anything else as one name.</summary>
    public void Ask(string label, string command, string hint = "", bool numbers = false)
    {
        JsonObject line = Add("ask", label, hint);
        (line["command"], line["numbers"]) = (WithValue(command), numbers);
    }

    /// <summary>One thing of a list: what it is called, what there is to say of it, and what can be done with it. The one that is chosen or playing is marked.</summary>
    public void Row(string title, string about, bool isNow, params IEnumerable<(string Label, string Command)> does)
    {
        JsonObject line = Add("row", title);
        (line["about"], line["isNow"]) = (about, isNow);
        line["choices"] = Commands(does);
    }

    /// <summary>A command with what it is given, each in quotes if it has to be.</summary>
    public static string Command(string name, params ReadOnlySpan<object> given)
    {
        string line = name;
        foreach (object one in given)
            line += $" {(one is string text ? Quoted(text) : one is bool so ? so ? "true" : "false" : Convert.ToString(one, CultureInfo.InvariantCulture))}";
        return line;
    }

    private static string Quoted(string text) => text.Length > 0 && !text.Any(one => char.IsWhiteSpace(one) || one is '"' or '\\' or '\'') ? text : $"\"{text.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";

    private static JsonArray Commands(IEnumerable<(string Label, string Command)> all) => [.. all.Select(one => new JsonObject { ["label"] = one.Label, ["command"] = Checked(one.Command) })];

    private static string WithValue(string command) => Checked(command).Contains(Value) ? command : throw new ArgumentException($"'{command}' has no {Value} in it.", nameof(command));

    private static string Checked(string command) => string.IsNullOrWhiteSpace(command) ? throw new ArgumentException("There is no command.", nameof(command)) : command;

    private JsonObject Add(string kind, string text, string hint = "")
    {
        JsonObject line = new() { ["kind"] = kind, ["text"] = text };
        if (hint.Length > 0) line["hint"] = hint;
        Written.Add(line);
        return line;
    }
}
