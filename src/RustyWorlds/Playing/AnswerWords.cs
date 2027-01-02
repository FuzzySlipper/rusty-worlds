using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using RustyWorlds.Maps;

namespace RustyWorlds.Playing;

/// <summary>Puts an answer into words, or into JSON for a program. Both are made from the same data and from nothing else.</summary>
public static class AnswerWords
{
    /// <summary>So many things in view are told of one by one. Of those further off only how many there are, unless the player looks about.</summary>
    private const int Most = 10;

    // Without a resolver of its own it throws on a page in the browser, where .NET takes none by itself.
    internal static readonly JsonSerializerOptions Plain = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>The whole answer on one line, for a program.</summary>
    public static string Json(Answer answer) => JsonSerializer.Serialize(answer, Plain);

    /// <summary>A player-blind observation snapshot on one line, for an agent or tool.</summary>
    public static string Json(Observation observation) => JsonSerializer.Serialize(observation, Plain);

    /// <summary>A request-status answer on one line, for an agent checking uncertain delivery.</summary>
    public static string Json(RequestStatus status) => JsonSerializer.Serialize(status, Plain);

    /// <summary>A recorded QA repro on one line, for saving or promoting into a regression test.</summary>
    public static string Json(QaRepro repro) => JsonSerializer.Serialize(repro, Plain);

    /// <summary>A Channel 2 QA invariant violation on one line, for writing to <c>violations.jsonl</c>.</summary>
    public static string Json(QaViolation violation) => JsonSerializer.Serialize(violation, Plain);

    /// <summary>The answer as a player reads it: first what came of the command, and then how things are now.</summary>
    public static string Of(Answer answer)
    {
        StringBuilder text = new();
        Refused(answer, text);
        if (answer.Came is string came) text.AppendLine(came);
        foreach (Told told in answer.Happened) text.AppendLine(Line(told));
        for (int i = 0; i < answer.New.Count; i++) text.Append(i == 0 && answer.CutShort ? "Cut short: " : "New: ").AppendLine(answer.New[i].Said);
        if (answer.Took > 0) text.Append(Number($"({answer.Took:0.##} s went by.)")).AppendLine();
        if (answer.Commands is { } commands)
            foreach (Command command in commands) text.Append("  ").Append(command.Form).Append(": ").Append(command.Says).AppendLine(command.Keys is { Count: > 0 } keys ? $" ({string.Join(", ", keys)})" : "");
        if (answer.About is Shown about) text.AppendLine(Line(about));
        if (answer.Map is Map map) Draw(map, text);
        if (answer.Points is { } points)
            foreach (Pointed one in points) text.Append("  ").Append(one.Name).Append(one.Called is string called ? $" '{called}'" : "").AppendLine(one.At is Bearing at ? $": {(at.Far < 1 ? "here" : $"{Distance.Say(at.Far)}, {at.Way}, {at.Wind}")}" : "");
        // What was only asked for needs no more said, and after a refusal nothing has changed.
        if (answer.Refused is null && answer.Commands is null && answer.About is null && answer.Map is null && answer.Points is null && answer.Holds is null) Stand(answer, text);
        if (answer.Print is string print) text.Append("The world's mark is ").Append(print).AppendLine(".");
        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// Only what came of the command, for a player who sees the game itself and is told what happens while it does. What they asked
    /// to be told they are told whole.
    /// </summary>
    public static string Brief(Answer answer)
    {
        if (answer.Asked is "look" || answer is not { Commands: null, About: null, Map: null, Points: null }) return Of(answer);
        StringBuilder text = new();
        Refused(answer, text);
        if (answer.Came is string came) text.AppendLine(came);
        foreach (Alert alert in answer.New) text.AppendLine(alert.Said);
        if (answer.Took > 0) text.Append(Number($"({answer.Took:0.##} s)"));
        return text.ToString().TrimEnd();
    }

    private static void Refused(Answer answer, StringBuilder text)
    {
        if (answer.Refused is not Refusal refused) return;
        text.Append("Not done, and no time has passed: ").AppendLine(refused.Why);
        if (refused.Meant.Count > 0) text.Append(refused.Kind == RefusalKind.AgainstTheRules ? "You can: " : "You can say: ").Append(string.Join(", ", refused.Meant)).AppendLine(".");
    }

    private static void Stand(Answer answer, StringBuilder text)
    {
        Now now = answer.Now;
        text.Append(Number($"Now: {now.Scene}, {now.Played:0.0} s played. You face {now.Faces}."));
        foreach (Fact fact in now.You)
            if (fact.Words.Length > 0) text.Append(' ').Append(char.ToUpperInvariant(fact.Words[0])).Append(fact.Words.AsSpan(1)).Append('.');
        text.AppendLine();
        if (now.HeldBy is string held) text.Append("The world is held by ").Append(held).AppendLine(".");
        if (now.Busy is string busy) text.Append("You are still busy with ").Append(busy).AppendLine(".");
        bool all = answer.Asked is "look";
        if (now.Sees.Count == 0) text.AppendLine("You see nobody, and nothing worth a word.");
        else text.AppendLine("You see [and what you can do to it from here]:");
        for (int i = 0; i < now.Sees.Count; i++)
        {
            if (all || i < Most || now.Sees[i].Hostile) text.Append("  ").AppendLine(Line(now.Sees[i]));
        }
        int further = all ? 0 : now.Sees.Skip(Most).Count(one => !one.Hostile);
        if (further > 0) text.Append(Number($"  and {further} more further off: ")).Append(string.Join(", ", now.Sees.Skip(Most).Where(one => !one.Hostile).Select(one => one.Name))).AppendLine(".");
        if (now.Knows.Count > 0) text.Append("Out of view: ").Append(string.Join("; ", now.Knows.Select(Brief))).AppendLine(".");
        if (now.Can.Count > 0) text.Append("You can also: ").Append(string.Join(", ", now.Can)).AppendLine(".");
    }

    private static string Line(Shown one)
    {
        StringBuilder text = new(one.Name);
        text.Append(": ").Append(Where(one.At));
        if (one.Hostile) text.Append(", hostile");
        foreach (Fact fact in one.Facts)
            if (fact.Words.Length > 0) text.Append(", ").Append(fact.Words);
        if (one.Ago is double ago) text.Append(Number($", last seen {ago:0} s ago"));
        if (one.Can.Count > 0) text.Append(" [").Append(string.Join(", ", one.Can)).Append(']');
        return text.ToString();
    }

    private static string Brief(Shown one) => one.Kind == ThingKind.Someone
        ? $"{one.Name}, last seen {(one.Ago < 1 ? "just now" : Number($"{one.Ago:0} s ago"))}, {Number($"{one.At.Far:0} m {one.At.Wind}")}"
        : Number($"{one.Name} {one.At.Far:0} m {one.At.Wind}");

    internal static string Where(Bearing at) => at is { Far: 0, Up: < 1 and > -1 } ? "here" : Number($"{at.Far:0.#} m, {at.Way}, {at.Wind}") + (Math.Abs(at.Up) < 1 ? "" : Number($", {Math.Abs(at.Up):0.#} m {(at.Up > 0 ? "up" : "down")}"));

    private static string Line(Told told) => Number($"#{told.Number} after {told.After:0.0} s: {Heard(told)}");

    /// <summary>What happened in a sentence, with where it came from if they only heard it.</summary>
    internal static string Heard(Told told) => told.Heard is Bearing from ? Number($"{told.Said.TrimEnd('.')}, {from.Far:0} m to the {from.Wind}.") : told.Said;

    private static void Draw(Map map, StringBuilder text)
    {
        text.AppendLine($"North is up, and each mark is 1 m. {SeenGround.You} is you, {SeenGround.Open} is ground to walk on, {SeenGround.Solid} is not, and what is blank you haven't seen. A thing is at its middle here, and elsewhere you are told how far its edge is.");
        foreach (string row in map.Rows) text.AppendLine(row);
        text.AppendLine(string.Join(", ", map.Names.Select(one => $"{one.Key} {one.Value}")));
    }

    private static string Number(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
