using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using RustyWorlds;
using RustyWorlds.Presentation;
using RustyWorlds.Time;

namespace Crossroads;

/// <summary>
/// The reference game: named scenes to walk about in, and a notice naming the Rusty Worlds it runs on. The view turns, scenes
/// are chosen and the page is shown at every update, also while the world stands still.
/// </summary>
public sealed class CrossroadsProduct : IEngineProduct, IDebugCommandModuleSource
{
    private const KeyboardControl ResetKey = KeyboardControl.KeyR;

    /// <summary>How long time by hand goes on at most when it is let pass until something comes about.</summary>
    private const double Longest = 30;
    private readonly IEngineContext engine;
    private readonly Stage stage;
    private readonly UiStream stream;
    private readonly UiProjectionPublisher projection;
    private readonly UiValueBuilder values = new();
    private bool running, disposed;

    public CrossroadsProduct(ProductCreateContext context) : this(context.Engine) { }

    internal CrossroadsProduct(IEngineContext engine)
    {
        this.engine = engine;
        stage = new Stage(engine, new PlayerTuning(), SceneList.All[0].Name);
        stream = engine.Ui.OpenStream(new UiStreamRequest("crossroads", "crossroads.room.v1"));
        projection = new UiProjectionPublisher(engine.Ui, stream);
    }

    internal Stage Stage => stage;

    public void Start()
    {
        running = true;
        engine.GameplayTime.SetRate(stage.Play.Rate);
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
            stage.Hold(frame);
            ChooseTime();
            if (stage.Player.Pressed(PointerButton.Primary) || stage.Player.Pressed(KeyboardControl.KeyJ)) stage.Scene.Strike();
            if (stage.Player.Pressed(PointerButton.Secondary) || stage.Player.Pressed(KeyboardControl.KeyK)) stage.Scene.Shoot();
            // The Engine may have admitted more than the world still needed. Those pass nobody by.
            for (uint step = 0; step < facts.AdmittedStepCount && stage.Step((float)facts.FixedDeltaSeconds); step++) { }
            if (stage.Player.Pressed(KeyboardControl.KeyE)) stage.Scene.Take();
            if (stage.Player.Pressed(KeyboardControl.KeyF)) stage.Scene.Stow();
        }
        // The Engine is told only when it changes, and updates us either way once it has been told anything.
        double rate = stage.Play.Rate;
        if (rate != facts.GameplayRate) engine.GameplayTime.SetRate(rate);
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
        Start();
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
        registrar.Register(new PlaytestDebugModule(Observe, Action, ["forward", "back", "left", "right", "jump", "reset", "take", "stow", "strike", "shoot", "wait", "pause", "one-step", "half-second", "until-ready", "until-news"], LookBy));
        registrar.Register(new SceneDebugModule(() => stage, Observe));
        registrar.Register(new TimeDebugModule(() => stage, Observe));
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

    /// <summary>T has the world wait or run, and P pauses it. The rest let time pass by hand: N one step, H half a second, G until you can act again, B until something happens.</summary>
    private void ChooseTime()
    {
        PlayTime play = stage.Play;
        if (stage.Player.Pressed(KeyboardControl.KeyT)) play.Waits = !play.Waits;
        if (stage.Player.Pressed(KeyboardControl.KeyP))
        {
            // Pausing also ends what was let pass by hand.
            stage.Paused = !stage.Paused || play.ByHand;
            play.Stop();
        }
        if (stage.Player.Pressed(KeyboardControl.KeyN)) play.LetPass(0);
        if (stage.Player.Pressed(KeyboardControl.KeyH)) play.LetPass(.5);
        if (stage.Player.Pressed(KeyboardControl.KeyG)) stage.LetPassUntilReady(Longest);
        if (stage.Player.Pressed(KeyboardControl.KeyB)) stage.LetPassUntilNews(Longest);
    }

    private void Publish(double worldSeconds)
    {
        stage.Player.Publish(worldSeconds);
        stage.Scene.Publish();
        values.Clear();
        projection.Publish(values, values.Object(
            ("worlds", SampleNotice.Write(values)),
            ("scene", values.String(stage.Name)),
            ("time", values.String(stage.TimeInWords)),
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
            ["world"] = stage.TimeFacts(),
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
        "wait" => new(id, "KeyT", 100, false),
        "pause" => new(id, "KeyP", 100, false),
        "one-step" => new(id, "KeyN", 100, false),
        "half-second" => new(id, "KeyH", 100, false),
        "until-ready" => new(id, "KeyG", 100, false),
        "until-news" => new(id, "KeyB", 100, false),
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
