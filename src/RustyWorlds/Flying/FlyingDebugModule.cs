using System.Text.Json.Nodes;
using Rusty.Engine;
using Rusty.Engine.Debugging;

namespace RustyWorlds.Flying;

/// <summary>
/// Flies the view from a tool or a developer's line, for a look at a spot or a picture of it. A game registers it with its other
/// commands.
/// </summary>
public sealed class FlyingDebugModule(FlyingView view) : IDebugCommandModule
{
    [DebugCommand("fly.over", Description = "Have the view leave the player and look from so many metres above the ground at x and z. Yaw 0 looks along -Z and 90 along +X; pitch -90 looks straight down.")]
    public DebugCommandResult Over(double x, double z, double above, double yawDegrees, double pitchDegrees)
    {
        if (!double.IsFinite(x + z + above + yawDegrees) || above < 0 || !(Math.Abs(pitchDegrees) <= 90))
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "It takes x, z and the height above the ground in metres, and then yaw and pitch in degrees, the pitch from -90 to 90.");
        // Straight up or down there would be no telling which way is ahead.
        view.GoOver((float)x, (float)z, (float)above, new LookState((float)double.DegreesToRadians(yawDegrees), (float)double.DegreesToRadians(Math.Clamp(pitchDegrees, -89.9, 89.9))));
        return Read();
    }

    [DebugCommand("fly.up", Description = "Have the view leave the player from where they look, as their key for it does.")]
    public DebugCommandResult Up()
    {
        if (!view.IsUp) view.Lift();
        return Read();
    }

    [DebugCommand("fly.back", Description = "Bring the view back to the player.")]
    public DebugCommandResult Back()
    {
        view.Return();
        return Read();
    }

    [DebugCommand("fly.set-down", Description = "Set the player down on the ground under the view.")]
    public DebugCommandResult SetDown() =>
        !view.IsUp ? DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "The view isn't flying. 'fly.over' has it fly.")
            : view.SetDown() ? Read() : DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, view.WhyNot!);

    [DebugCommand("fly.read", Description = "Say where the view is while it flies, how far above the ground, and how fast it goes.")]
    public DebugCommandResult Read() => DebugCommandResult.Success(Facts(view).ToJsonString());

    /// <summary>The same for what a game tells its tools of itself.</summary>
    public static JsonObject Facts(FlyingView view) => !view.IsUp ? new() { ["flies"] = false } : new()
    {
        ["flies"] = true,
        ["eyes"] = new JsonArray(view.Eyes.X, view.Eyes.Y, view.Eyes.Z),
        ["yawDegrees"] = view.Pose.YawDegrees,
        ["pitchDegrees"] = view.Pose.PitchDegrees,
        ["above"] = view.Above,
        ["speed"] = view.Speed,
        ["level"] = view.Level,
        ["stays"] = view.Stays,
    };
}
