using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Rusty.Engine.Debugging;
using RustyWorlds.Walking;

namespace RustyWorlds.Developing;

/// <summary>Tells who got stuck in a crowd and went on by themselves (<see cref="WalkCrowd.TimesStuck"/>), for a developer or a tool. With nobody to wait for that is a fault, and where it happened is what whoever mends it has to know.</summary>
/// <param name="crowd">The crowd where the player is now, or null where nobody walks in one.</param>
public sealed class StuckDebugModule(Func<WalkCrowd?> crowd) : IDebugCommandModule
{
    [DebugCommand("stuck.list", Description = "How often somebody in the crowd got no nearer to where they were going, with nobody to wait for, and went on by themselves, and the last sixteen times, the latest first.")]
    public DebugCommandResult List() => crowd() is not WalkCrowd one ? Nobody : DebugCommandResult.Success(string.Join('\n', [Says(one), .. one.LastStuck().Select(About)]));

    [DebugCommand("stuck.data", Description = "The same as data for a tool, with where each was, where they were going, on which grid, how big they are and how fast they go.")]
    public DebugCommandResult Data() => crowd() is not WalkCrowd one ? Nobody : DebugCommandResult.Success(new JsonObject
    {
        ["times"] = one.TimesStuck,
        ["last"] = new JsonArray([.. one.LastStuck().Select(time => new JsonObject
        {
            ["walker"] = time.Walker, ["feet"] = At(time.Feet), ["goal"] = At(time.Goal), ["grid"] = time.Grid, ["radius"] = time.Body.Radius, ["height"] = time.Body.Height, ["speed"] = time.Speed,
        })]),
    }.ToJsonString());

    internal static string Says(WalkCrowd crowd) => crowd.TimesStuck switch
    {
        0 => "Nobody in the crowd got stuck.",
        1 => "Once somebody in the crowd got stuck and went on alone.",
        int times => $"{times} times somebody in the crowd got stuck and went on alone.",
    };

    internal static string About(CrowdStuck time) => string.Create(CultureInfo.InvariantCulture, $"{time.Walker} at {In(time.Feet)}, going to {In(time.Goal)} on grid {time.Grid} at {time.Speed:0.0#} m/s");

    private static string In(Vector3 point) => string.Create(CultureInfo.InvariantCulture, $"{point.X:0.00} {point.Y:0.00} {point.Z:0.00}");
    private static JsonArray At(Vector3 point) => new(point.X, point.Y, point.Z);

    private static DebugCommandResult Nobody => DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Nobody walks in a crowd here.");
}
