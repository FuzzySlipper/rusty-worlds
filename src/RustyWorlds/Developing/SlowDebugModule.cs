using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Rusty.Engine.Debugging;

namespace RustyWorlds.Developing;

/// <summary>Says what made the game slow and which part of it (<see cref="Timings"/>), to a developer or a tool. A game registers it with its other commands.</summary>
public sealed class SlowDebugModule(Timings timings) : IDebugCommandModule
{
    /// <summary>Of a moment only parts are told that took at least this share of it. The data has all of them.</summary>
    private const double Told = .01;

    [DebugCommand("slow.on", Description = "Time the parts of every update from now on, and keep the slowest moments of the last ten minutes. It begins anew.")]
    public DebugCommandResult On()
    {
        bool was = timings.IsOn;
        timings.Switch(true);
        return DebugCommandResult.Success(was ? "It is on already. slow.forget begins anew." : "The parts of every update are timed from now on.");
    }

    [DebugCommand("slow.off", Description = "Time nothing any more. What was found stays to be read.")]
    public DebugCommandResult Off()
    {
        timings.Switch(false);
        return DebugCommandResult.Success("Nothing is timed.");
    }

    [DebugCommand("slow.forget", Description = "Begin anew, to look at what comes next by itself.")]
    public DebugCommandResult Forget()
    {
        timings.Forget();
        return DebugCommandResult.Success("All of it is forgotten.");
    }

    [DebugCommand("slow.list", Description = "The slowest moments of the last ten minutes, the longest first, and which part took the time in each.")]
    public DebugCommandResult List() => DebugCommandResult.Success(string.Join('\n', [Says(timings), .. timings.Slowest().Select(one => $"{Title(one)}, {About(one)}")]));

    [DebugCommand("slow.show", Description = "Everything about one of these moments, by its number in slow.list: each part, how long it took, how often it ran, and what it takes as a rule.")]
    public DebugCommandResult Show(long number) => timings.Find(number) is { } one ? DebugCommandResult.Success(Whole(one)) : None(number);

    [DebugCommand("slow.parts", Description = "What each part of an update takes as a rule, and the longest it ever took.")]
    public DebugCommandResult Parts() => DebugCommandResult.Success(string.Join('\n', [Says(timings), .. timings.Parts().Select(part => $"{new string(' ', part.Path.Count * 2)}{part.Path[^1]}: {About(part)}")]));

    [DebugCommand("slow.data", Description = "All of it as data for a tool: the moments and what each part takes as a rule. The parts of one moment are in slow.moment.")]
    public DebugCommandResult Data() => DebugCommandResult.Success(new JsonObject
    {
        ["on"] = timings.IsOn, ["updates"] = timings.Updates, ["usualMs"] = Round(timings.Usual), ["tooManyParts"] = timings.TooMany,
        ["moments"] = new JsonArray([.. timings.Slowest().Select(Short)]),
        ["parts"] = new JsonArray([.. timings.Parts().Select(part => new JsonObject
        {
            ["path"] = Names(part.Path), ["usualMs"] = Round(part.Usual), ["longestMs"] = Round(part.Longest), ["share"] = Round(part.Share), ["updates"] = part.Updates, ["seldom"] = part.Seldom, ["engine"] = part.Engine,
        })]),
    }.ToJsonString());

    [DebugCommand("slow.moment", Description = "One of these moments with all its parts, as data for a tool.")]
    public DebugCommandResult Moment(long number)
    {
        if (timings.Find(number) is not { } one) return None(number);
        JsonObject all = Short(one);
        all["parts"] = new JsonArray([.. one.Parts.Select(part =>
        {
            JsonObject line = Took(part);
            line["path"] = Names(part.Path);
            line["engine"] = part.Engine;
            return line;
        })]);
        return DebugCommandResult.Success(all.ToJsonString());
    }

    private static DebugCommandResult None(long number) => DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, $"There is no moment {number}, or it is more than {Timings.Minutes} minutes ago.");

    private static JsonObject Short(SlowMoment one) => new()
    {
        ["number"] = one.Number, ["secondsAgo"] = Round(one.Ago), ["where"] = one.Where, ["simulationStep"] = one.Step, ["ms"] = Round(one.Milliseconds), ["outsideMs"] = Round(one.Outside), ["engineMs"] = Round(one.Engine),
        ["update"] = Took(one.Whole), ["most"] = one.Most is { } most ? Names(most.Path) : null,
    };

    private static JsonObject Took(TimedPart part) => new()
    {
        ["ms"] = Round(part.Milliseconds), ["itselfMs"] = Round(part.Itself), ["calls"] = part.Calls, ["bytes"] = part.Bytes, ["clearingMs"] = Round(part.Clearing), ["usualMs"] = Round(part.Usual), ["updates"] = part.Updates,
    };

    private static JsonArray Names(IReadOnlyList<string> path) => [.. path.Select(name => (JsonNode)name)];
    private static double Round(double number) => Math.Round(number, 4);

    /// <summary>How things stand, in a sentence or two.</summary>
    internal static string Says(Timings timings)
    {
        if (timings.Updates == 0) return timings.IsOn ? "No update is over yet." : "Nothing is timed.";
        string says = $"{(timings.IsOn ? "" : "Nothing is timed any more. ")}An update {(timings.IsOn ? "takes" : "took")} {In(timings.Usual)} as a rule, by {timings.Updates} of them.";
        return timings.TooMany ? $"{says} There are more than {Timings.MostParts} parts, and the time of the others is with those they are inside of." : says;
    }

    /// <summary>What a moment is called. It stays the same, so that a row on a page stays under the mouse.</summary>
    internal static string Title(SlowMoment one) => $"{one.Number}: {In(one.Milliseconds)}";

    /// <summary>When a moment was and where its time went, in a line.</summary>
    internal static string About(SlowMoment one)
    {
        string took = one.Outside > one.Whole.Milliseconds ? "Most of it was outside the game's update"
            : one.Most is not { } most ? "No part alone took half of it"
            : $"{Path(most.Path)}: {In(most.Milliseconds)}{(most.Calls == 1 ? "" : $" in {most.Calls} calls")}, {(most.Updates == 1 ? "and it ran only then" : $"as a rule {In(most.Usual)}")}";
        string clearing = one.Whole.Clearing * 4 >= one.Milliseconds ? $". Clearing up memory took {In(one.Whole.Clearing)} of it" : "";
        return $"{When(one)}. {took}{clearing}";
    }

    internal static string About(UsualPart part) =>
        $"{In(part.Usual)} as a rule, {In(part.Longest)} at the longest, {part.Share.ToString("0.#%", CultureInfo.InvariantCulture)} of the time{(part.Updates < part.Of ? $", in {part.Updates} of {part.Of} updates" : "")}{(part.Seldom ? ". Slow once in a while" : "")}";

    internal static string Path(IReadOnlyList<string> path) => string.Join(" > ", path);

    private static string Whole(SlowMoment one)
    {
        StringBuilder text = new();
        text.Append($"{Title(one)}, {When(one)}, simulation step {one.Step}\n");
        if (one.Outside > 0) text.Append($"outside the update {In(one.Outside)}: nothing of the game ran, so the Engine or the machine was busy\n");
        // The names come last, where a long one is in nobody's way: in the menu there is room for some seventy letters.
        List<(string Took, string Calls, string Usual, string Memory, string Name)> lines = [Line(one.Whole, Timings.WholeUpdate)];
        lines.AddRange(one.Parts.Where(part => part.Milliseconds >= one.Whole.Milliseconds * Told).Select(part => Line(part, new string(' ', part.Path.Count * 2) + part.Path[^1])));
        lines.Insert(0, ("took", "calls", "as a rule", "new memory", ""));
        (int took, int calls, int usual, int memory) = (lines.Max(line => line.Took.Length), lines.Max(line => line.Calls.Length), lines.Max(line => line.Usual.Length), lines.Max(line => line.Memory.Length));
        foreach (var line in lines)
            text.Append($"{line.Took.PadLeft(took)}  {line.Calls.PadLeft(calls)}  {line.Usual.PadLeft(usual)}  {line.Memory.PadLeft(memory)}  {line.Name}".TrimEnd()).Append('\n');
        int left = one.Parts.Count + 1 - (lines.Count - 1);
        if (left > 0) text.Append($"and {left} more that took next to nothing\n");
        if (one.Engine > 0) text.Append($"Calls to the Engine took {In(one.Engine)} of it.\n");
        if (one.Whole.Clearing > 0)
        {
            TimedPart held = one.Parts.Where(part => part.Clearing * 2 >= one.Whole.Clearing).MaxBy(part => part.Path.Count) ?? one.Whole;
            text.Append($"Clearing up memory took {In(one.Whole.Clearing)} of it{(held.Path.Count > 0 ? $", while {Path(held.Path)} ran" : "")}.\n");
        }
        return text.ToString().TrimEnd('\n');

        static (string, string, string, string, string) Line(TimedPart part, string name) => (In(part.Milliseconds), $"{part.Calls}", part.Updates == 1 ? "ran once" : In(part.Usual), Size(part.Bytes), name);
    }

    private static string In(double milliseconds) => milliseconds < .0005 ? "0 ms" : $"{milliseconds.ToString(milliseconds switch { >= 10 => "0", >= 1 => "0.0", >= .01 => "0.00", _ => "0.000" }, CultureInfo.InvariantCulture)} ms";

    private static string When(SlowMoment one) => one.Where.Length > 0 ? $"{Ago(one.Ago)}, {one.Where}" : Ago(one.Ago);

    private static string Ago(double seconds) => seconds < 90 ? $"{(int)seconds} s ago" : $"{(int)Math.Round(seconds / 60)} min ago";

    private static string Size(long bytes) => bytes switch
    {
        0 => "none",
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{(bytes / 1024.0).ToString("0.#", CultureInfo.InvariantCulture)} KB",
        _ => $"{(bytes / 1024.0 / 1024).ToString("0.#", CultureInfo.InvariantCulture)} MB",
    };
}
