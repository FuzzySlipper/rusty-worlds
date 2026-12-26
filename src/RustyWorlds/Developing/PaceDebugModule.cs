using System.Globalization;
using System.Text.Json.Nodes;
using Rusty.Engine.Debugging;
using RustyWorlds.Time;

namespace RustyWorlds.Developing;

/// <summary>Has the world go faster, slower or by single steps, for a developer or a tool.</summary>
/// <param name="pace">How fast it goes.</param>
/// <param name="play">The play time of the game as it is now.</param>
public sealed class PaceDebugModule(Pace pace, Func<PlayTime> play) : IDebugCommandModule
{
    [DebugCommand("time.now", Description = "How fast the world goes, and what holds it.")]
    public DebugCommandResult Now() => DebugCommandResult.Success(pace.Says(play()));

    [DebugCommand("time.data", Description = "The same as data for a tool.")]
    public DebugCommandResult Data()
    {
        PlayTime now = play();
        return DebugCommandResult.Success(new JsonObject { ["speed"] = pace.Speed, ["reached"] = pace.Reached is double reached ? Math.Round(reached, 1) : null, ["goes"] = now.Goes, ["heldBy"] = Pace.WhatHolds(now) }.ToJsonString());
    }

    [DebugCommand("time.speed", Description = "Have the world go this many times as fast, from 0 to 60. 1 is its own pace, and 0 stops it.")]
    public DebugCommandResult Speed(double times)
    {
        if (!(times is >= 0 and <= Pace.Fastest)) return Refused(string.Create(CultureInfo.InvariantCulture, $"It goes from 0 to {Pace.Fastest} times as fast."));
        string adds = pace.Set(times);
        return DebugCommandResult.Success($"{pace.Says(play())}{adds}");
    }

    [DebugCommand("time.step", Description = "Stop the world, but for this many steps. A second has sixty.")]
    public DebugCommandResult Step(int steps)
    {
        if (steps is < 1 or > Pace.MostSteps) return Refused($"It takes from 1 to {Pace.MostSteps} steps.");
        return pace.Step(play(), steps) ? DebugCommandResult.Success($"The world stands still, but for {(steps == 1 ? "one step" : $"{steps} steps")}.") : Refused(pace.Says(play()));
    }

    private static DebugCommandResult Refused(string why) => DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, why);
}
