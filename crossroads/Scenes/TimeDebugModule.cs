using Rusty.Engine.Debugging;

namespace Crossroads.Scenes;

/// <summary>Chooses from a tool whether the world runs or waits, and lets time pass by hand, as the keys do in the window.</summary>
internal sealed class TimeDebugModule(Func<Stage> stage, Func<DebugCommandResult> observe) : IDebugCommandModule
{
    [DebugCommand("time.waits", Description = "Have the world wait for the player, or run by itself.")]
    public DebugCommandResult Waits(bool waits)
    {
        stage().Play.Waits = waits;
        return observe();
    }

    [DebugCommand("time.pause", Description = "Pause the world, or let it go on.")]
    public DebugCommandResult Pause(bool paused)
    {
        stage().Paused = paused;
        return observe();
    }

    [DebugCommand("time.pass", Description = "Let this many seconds pass by hand, or one step for 0. They pass in the updates after this one.")]
    public DebugCommandResult Pass(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0) return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "It takes a number of seconds, or 0 for one step.");
        return stage().Play.LetPass(seconds) ? observe() : DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, stage().TimeInWords);
    }
}
