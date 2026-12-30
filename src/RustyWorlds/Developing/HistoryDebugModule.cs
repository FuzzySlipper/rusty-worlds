using Rusty.Engine.Debugging;
using RustyWorlds.Actors;
using RustyWorlds.Containers;

namespace RustyWorlds.Developing;

/// <summary>Asks what has become of anything that is followed, for a developer or a tool.</summary>
/// <param name="histories">The histories where the player is now, or null where nothing is followed.</param>
/// <param name="when">How a time is said there. Left out, in seconds of the game's clock.</param>
public sealed class HistoryDebugModule(Func<Histories?> histories, Func<double, string>? when = null) : IDebugCommandModule
{
    [DebugCommand("history.list", Description = "Everything that is or was followed, each with where it is now or how it ended.")]
    public DebugCommandResult List() => Ask(all => all.All.Count == 0 ? "Nothing is followed yet." : string.Join('\n', all.All.OrderBy(one => one.Name, StringComparer.Ordinal).Select(one => $"{one.Name}: {Line(one.Last)}")));

    [DebugCommand("history.of", Description = "What has become of one of them, line by line, by its name.")]
    public DebugCommandResult Of(string name) => Ask(name, one => string.Join('\n', one.Lines.Select(Line).Take(1).Concat(one.Missing > 0 ? [$"({one.Missing} more)"] : []).Concat(one.Lines.Skip(1).Select(Line))));

    [DebugCommand("history.last", Description = "Only the last line of one of them, by its name.")]
    public DebugCommandResult Last(string name) => Ask(name, one => Line(one.Last));

    private DebugCommandResult Ask(string name, Func<History, string> says) => histories() is not Histories all ? None : all.Of(name) is History one ? DebugCommandResult.Success(says(one)) : Refused($"Nothing was ever followed as '{name}'. history.list has everything that was.");
    private DebugCommandResult Ask(Func<Histories, string> says) => histories() is Histories all ? DebugCommandResult.Success(says(all)) : None;

    private string Line(Happened one)
    {
        string where = one.Where is Spot spot ? FormattableString.Invariant($", {one.WhereName ?? spot.Place} ({spot.Feet.X:0.0} {spot.Feet.Y:0.0} {spot.Feet.Z:0.0})") : "";
        return $"{when?.Invoke(one.At) ?? FormattableString.Invariant($"{one.At:0.0} s")}  {(one.IsEnd ? "END " : "")}{one.What}{(one.InName is null ? "" : $", {(one.IsEnd ? "last with" : "with")} {one.InName}")}{where}{(one.ByName is null ? "" : $", by {one.ByName}")}{(one.Because is null ? "" : $": {one.Because}")}";
    }

    private static DebugCommandResult None => Refused("Nothing is followed here.");
    private static DebugCommandResult Refused(string why) => DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, why);
}
