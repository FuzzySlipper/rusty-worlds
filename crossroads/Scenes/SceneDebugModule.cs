using Rusty.Engine.Debugging;

namespace Crossroads.Scenes;

/// <summary>Chooses scenes from a tool, as the developer menu does in the window.</summary>
internal sealed class SceneDebugModule(Func<Stage> stage, Func<DebugCommandResult> observe) : IDebugCommandModule
{
    [DebugCommand("scene.list", Description = "Name every scene, and the one now playing.")]
    public DebugCommandResult List() =>
        DebugCommandResult.Success($"{string.Join(", ", SceneList.All.Select(scene => scene.Name))}; now playing {stage().Name}");

    [DebugCommand("scene.start", Description = "Start the named scene from its beginning. At once, but on a page in the browser by way of the loading screen.")]
    public DebugCommandResult Start(string name)
    {
        if (!SceneList.Has(name)) return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, $"There is no scene '{name}': see scene.list.");
        if (stage().WhyNot(name) is string why) return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, why);
        stage().Start(name, shows: stage().OnAPage);
        return observe();
    }

    [DebugCommand("scene.dawdle", Description = "Have something keep the next step of the world for so many milliseconds, to see how slow.list finds it.")]
    public DebugCommandResult Dawdle(double milliseconds)
    {
        if (!(milliseconds is >= 1 and <= 2000)) return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "It takes from 1 to 2000 milliseconds.");
        stage().Dawdles = milliseconds;
        return DebugCommandResult.Success(System.FormattableString.Invariant($"Something takes {milliseconds} ms in the next step."));
    }

    [DebugCommand("scene.reset", Description = "Start the scene now playing again, in the same way as scene.start.")]
    public DebugCommandResult Reset()
    {
        stage().Reset(shows: stage().OnAPage);
        return observe();
    }
}
