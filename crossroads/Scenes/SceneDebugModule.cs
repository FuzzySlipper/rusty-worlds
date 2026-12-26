using Rusty.Engine.Debugging;

namespace Crossroads.Scenes;

/// <summary>Chooses scenes from a tool, as the developer menu does in the window.</summary>
internal sealed class SceneDebugModule(Func<Stage> stage, Func<DebugCommandResult> observe) : IDebugCommandModule
{
    [DebugCommand("scene.list", Description = "Name every scene, and the one now playing.")]
    public DebugCommandResult List() =>
        DebugCommandResult.Success($"{string.Join(", ", SceneList.All.Select(scene => scene.Name))}; now playing {stage().Name}");

    [DebugCommand("scene.start", Description = "Start the named scene from its beginning.")]
    public DebugCommandResult Start(string name)
    {
        if (!SceneList.Has(name)) return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, $"There is no scene '{name}': see scene.list.");
        stage().Start(name);
        return observe();
    }

    [DebugCommand("scene.reset", Description = "Start the scene now playing again.")]
    public DebugCommandResult Reset()
    {
        stage().Reset();
        return observe();
    }
}
