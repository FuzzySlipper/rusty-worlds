using Crossroads.Player;
using Rusty.Engine.Debugging;

namespace Crossroads.Scenes;

/// <summary>How much whoever tests the game is helped with pointing, from outside the game.</summary>
internal sealed class PointingDebugModule(Func<Stage> stage) : IDebugCommandModule
{
    [DebugCommand("pointing.help", Description = "How much the player is helped with pointing: 'device' for what the device they use gets, 'none', 'stick' or 'much'. It stays so in every scene.")]
    public DebugCommandResult Help(string much)
    {
        if (much is not ("device" or "none" or "stick" or "much")) return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, $"There is no help '{much}': device, none, stick or much.");
        stage().Help = much switch { "none" => PointingFor.Nothing, "stick" => PointingFor.Stick, "much" => PointingFor.Much, _ => null };
        return DebugCommandResult.Success($"Help with pointing: {much}.");
    }
}
