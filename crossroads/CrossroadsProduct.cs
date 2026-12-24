using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using RustyWorlds;
using RustyWorlds.Presentation;

namespace Crossroads;

/// <summary>The reference game: named scenes to walk about in, and a notice naming the Rusty Worlds it runs on.</summary>
public sealed class CrossroadsProduct : IEngineProduct, IDebugCommandModuleSource
{
    private const KeyboardControl ResetKey = KeyboardControl.KeyR;
    private readonly Stage stage;
    private readonly UiStream stream;
    private readonly UiProjectionPublisher projection;
    private readonly UiValueBuilder values = new();
    private bool running, disposed;

    public CrossroadsProduct(ProductCreateContext context)
    {
        IEngineContext engine = context.Engine;
        stage = new Stage(engine, new PlayerTuning(), SceneList.All[0].Name);
        stream = engine.Ui.OpenStream(new UiStreamRequest("crossroads", "crossroads.room.v1"));
        projection = new UiProjectionPublisher(engine.Ui, stream);
    }

    public void Start()
    {
        running = true;
        Publish(0);
    }

    public ProductUpdateResult Update(ProductUpdate update)
    {
        if (!running || disposed) return ProductUpdateResult.None;
        ProductUpdateFacts facts = update.Facts;
        FpsInputFrame frame = stage.Player.ReadInput(update.Input, (float)facts.HostElapsedSeconds);
        // A scene chosen now starts on the next update, with no keys held.
        if (!ChooseScene())
        {
            if (stage.Player.Pressed(PointerButton.Primary) || stage.Player.Pressed(KeyboardControl.KeyJ)) stage.Scene.Strike();
            if (stage.Player.Pressed(PointerButton.Secondary) || stage.Player.Pressed(KeyboardControl.KeyK)) stage.Scene.Shoot();
            for (uint step = 0; step < facts.AdmittedStepCount; step++) stage.Step(frame, (float)facts.FixedDeltaSeconds);
            if (stage.Player.Pressed(KeyboardControl.KeyE)) stage.Scene.Take();
            if (stage.Player.Pressed(KeyboardControl.KeyF)) stage.Scene.Stow();
        }
        Publish((facts.SimulationStep + facts.AdmittedStepCount) * facts.FixedDeltaSeconds);
        return ProductUpdateResult.None;
    }

    public void Pause()
    {
        running = false;
        stage.Player.ReleaseInput();
    }

    public void Resume()
    {
        running = true;
        stage.Player.ReleaseInput();
    }

    public void Restart()
    {
        stage.Reset();
        running = true;
        Publish(0);
    }

    public void Shutdown() => Dispose();

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        stage.Dispose();
        stream.Dispose();
    }

    public void RegisterDebugCommands(IDebugCommandModuleRegistrar registrar)
    {
        registrar.Register(new PlaytestDebugModule(Observe, Action, ["forward", "back", "left", "right", "jump", "reset", "take", "stow", "strike", "shoot"], LookBy));
        registrar.Register(new SceneDebugModule(() => stage, Observe));
    }

    /// <summary>The number keys start the scenes in their order, and R starts the one now playing again.</summary>
    private bool ChooseScene()
    {
        for (int i = 0; i < SceneList.All.Length; i++)
        {
            if (!stage.Player.Pressed(KeyboardControl.Digit1 + (uint)i)) continue;
            stage.Start(SceneList.All[i].Name);
            return true;
        }
        if (!stage.Player.Pressed(ResetKey)) return false;
        stage.Reset();
        return true;
    }

    private void Publish(double worldSeconds)
    {
        stage.Player.Publish(worldSeconds);
        stage.Scene.Publish();
        values.Clear();
        projection.Publish(values, values.Object(
            ("worlds", SampleNotice.Write(values)),
            ("scene", values.String(stage.Name)),
            ("notice", values.String(stage.Scene.Notice)),
            ("scenes", values.Array(Array.ConvertAll(SceneList.All, scene => values.String(scene.Name))))));
    }

    private DebugCommandResult Observe()
    {
        PlayerBody player = stage.Player;
        Vector3 feet = player.Feet;
        return DebugCommandResult.Success(new JsonObject
        {
            ["worlds"] = new JsonObject { ["version"] = WorldsBuild.Version, ["greeting"] = Sample.Greeting },
            ["scene"] = stage.Name,
            ["facts"] = stage.Scene.Observe(),
            ["feet"] = new JsonArray(feet.X, feet.Y, feet.Z),
            ["yawDegrees"] = player.YawDegrees,
            ["pitchDegrees"] = player.PitchDegrees,
            ["grounded"] = player.Grounded,
        }.ToJsonString());
    }

    private static PlaytestAction Action(string id) => id switch
    {
        "forward" => new(id, "KeyW", 500, true),
        "back" => new(id, "KeyS", 500, true),
        "left" => new(id, "KeyA", 500, true),
        "right" => new(id, "KeyD", 500, true),
        "jump" => new(id, "Space", 100, false),
        "reset" => new(id, "KeyR", 100, false),
        "take" => new(id, "KeyE", 100, false),
        "stow" => new(id, "KeyF", 100, false),
        "strike" => new(id, "KeyJ", 100, false),
        "shoot" => new(id, "KeyK", 100, false),
        _ => new(id, "", 0, false, false, "Unknown action"),
    };

    private DebugCommandResult LookBy(double yawDegrees, double pitchDegrees)
    {
        if (!double.IsFinite(yawDegrees) || !double.IsFinite(pitchDegrees) || Math.Abs(yawDegrees) > 360 || Math.Abs(pitchDegrees) > 180)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Look is in degrees: yaw within 360, pitch within 180.");
        stage.Player.LookBy(yawDegrees, pitchDegrees);
        return Observe();
    }
}
