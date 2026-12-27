using System.Text.Json.Nodes;
using Rusty.Engine.Debugging;
using RustyWorlds.Actors;

namespace RustyWorlds.Developing;

/// <summary>Tells the last blows and shots with why they missed, for a developer or a tool. <see cref="BlowsOverlay"/> switches them on.</summary>
/// <param name="log">Where they are kept where the player is now, or null where nobody strikes.</param>
public sealed class BlowsDebugModule(Func<StrikeLog?> log) : IDebugCommandModule
{
    [DebugCommand("blows.list", Description = "The last blows and shots, the last one first: who struck at whom, whether it landed, and if not why and by how much. 'overlays.on blows' has them kept, and draws those that missed.")]
    public DebugCommandResult List() => log() switch
    {
        null => Nobody,
        { IsOn: false } => DebugCommandResult.Success("They aren't kept now. 'overlays.on blows' begins it."),
        { Last.Count: 0 } => DebugCommandResult.Success("Nobody has struck since it was switched on."),
        StrikeLog one => DebugCommandResult.Success(string.Join('\n', one.Last.Reverse().Select(blow => $"{blow.Number}  {Ago(one, blow)}  {blow}"))),
    };

    [DebugCommand("blows.data", Description = "The same as data for a tool, the first one first, with every figure and where it was.")]
    public DebugCommandResult Data() => log() is not StrikeLog one ? Nobody
        : DebugCommandResult.Success(new JsonObject { ["isOn"] = one.IsOn, ["now"] = Math.Round(one.Now, 3), ["blows"] = new JsonArray([.. one.Last.Select(blow => blow.Data())]) }.ToJsonString());

    internal static string Ago(StrikeLog log, LoggedStrike blow) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Math.Max(0, log.Now - blow.When):0.0} s ago");

    private static DebugCommandResult Nobody => DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Nobody strikes here in a way that is kept.");
}
