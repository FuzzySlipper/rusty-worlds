using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using RustyWorlds;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;

namespace Crossroads;

/// <summary>
/// The reference game: named scenes to walk about in, and a notice naming the Rusty Worlds it runs on. The view turns, scenes
/// are chosen and the page is shown at every update, also while the world stands still.
/// </summary>
public sealed class CrossroadsProduct : IEngineProduct, IDebugCommandModuleSource
{
    private readonly IEngineContext engine;
    private readonly Stage stage;
    private readonly UiStream stream;
    private readonly UiProjectionPublisher projection;
    private readonly UiValueBuilder values = new();
    private readonly PlayConsole console;
    private readonly Func<bool> step;
    private float stepSeconds;
    private bool running, disposed, typing;

    public CrossroadsProduct(ProductCreateContext context) : this(context.Engine) { }

    internal CrossroadsProduct(IEngineContext engine)
    {
        this.engine = engine;
        stage = new Stage(engine, new PlayerTuning(), SceneList.All[0].Name);
        console = new PlayConsole(stage, Heading.Now, () => $"start {stage.Name}");
        step = () => stage.Step(stepSeconds);
        stream = engine.Ui.OpenStream(new UiStreamRequest("crossroads", "crossroads.room.v1"));
        projection = new UiProjectionPublisher(engine.Ui, stream);
    }

    internal Stage Stage => stage;
    internal PlayConsole Console => console;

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
        bool began = Keys(update.Input, (float)facts.HostElapsedSeconds);
        // A scene chosen now starts on the next update, with no keys held.
        stepSeconds = (float)facts.FixedDeltaSeconds;
        if (!began) console.Go(facts.AdmittedStepCount, step);
        // What is loading comes on also in an update with no step in it, as while the world is held for it.
        if (facts.AdmittedStepCount == 0) stage.Meanwhile();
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
        stage.LoseKeys("the pause");
    }

    public void Resume()
    {
        running = true;
        stage.Player.ReleaseInput();
        stage.RegainKeys();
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
        registrar.Register(new PlaytestDebugModule(Observe, Action, ["forward", "back", "left", "right", "jump", "crouch", "reset", "take", "stow", "strike", "strike-hard", "shoot", "wait", "pause", "one-step", "half-second", "until-ready", "until-news", "place-1", "place-2", "place-3", "place-4", "use-chosen", "use", "uses", "next-use", "pack", "fewer", "more", "another-use", "other-side", "close"], LookBy));
        registrar.Register(new SceneDebugModule(() => stage, Observe));
        registrar.Register(new TimeDebugModule(() => stage, Observe));
        registrar.Register(new PointingDebugModule(() => stage));
        registrar.Register(new ConsoleDebugModule(console));
    }

    /// <summary>
    /// Turns the view, holds what is held and passes on every key that went down or came up, in the order in which they did. True
    /// when that began another scene. While the keys belong to the console the game reads none, and no key that was held then
    /// stays down for either.
    /// <para>The Engine is getting a part that says by name what was pressed, held and let go, with the player's own keys
    /// (rusty-engine #12620). It takes the place of the loop here and of the controls in <see cref="Scenes.Keys"/>.</para>
    /// </summary>
    private bool Keys(ReadOnlySpan<ProductInputEvent> input, float hostSeconds)
    {
        if (console.TakesKeys != typing)
        {
            typing = !typing;
            stage.Player.LetGoOfKeys();
            if (typing) stage.LoseKeys("the console");
            else stage.RegainKeys();
        }
        if (typing)
        {
            stage.Hold(default);
            return false;
        }
        (float yaw, float pitch) = (stage.Player.YawDegrees, stage.Player.PitchDegrees);
        FpsInputFrame frame = stage.Player.ReadInput(input, hostSeconds);
        stage.Hold(frame);
        if (frame.Movement != Vector2.Zero || yaw != stage.Player.YawDegrees || pitch != stage.Player.PitchDegrees) console.Touched();
        IScene before = stage.Scene;
        int since = 0;
        for (int i = 0; i < input.Length; i++)
        {
            ref readonly ProductInputEvent one = ref input[i];
            if (one.Kind == InputEventKind.Clear)
            {
                stage.LoseKeys(one.ClearReason == InputClearReason.FocusLoss ? "another window" : "the window");
                stage.RegainKeys();
            }
            // The Engine will count a touchpad's many small scrolls as a wheel's few (rusty-engine #12620). Until then each is a place.
            if (one.Kind == InputEventKind.Wheel && one.Y != 0) stage.GoAlong(MathF.Sign(one.Y));
            if (Control.Of(one) is not Control control) continue;
            bool open = stage.IsOpen, taken = stage.Press(control, one.Edge == InputEdge.Pressed);
            if (stage.IsOpen != open) since = i + 1;
            if (!taken) continue;
            console.Touched();
            if (stage.Scene != before) return true;
        }
        // What was held when something opened or closed has ended with that. What went down after it is held for whoever has the keys now.
        if (since > 0) stage.Hold(stage.Player.HeldAfter(input[since..]));
        if (stage.Use(hostSeconds)) console.Touched();
        return false;
    }

    private void Publish(double worldSeconds)
    {
        // Where they point is worked out last, so that the key does what the words on the screen say.
        stage.Look();
        stage.Player.Publish(worldSeconds);
        stage.Scene.Publish();
        values.Clear();
        projection.Publish(values, values.Object(
            ("worlds", SampleNotice.Write(values)),
            ("scene", values.String(stage.Name)),
            ("time", values.String(stage.TimeInWords)),
            // That they are still busy the player can see, and hears often enough.
            ("notice", values.String(stage.Refused is { Kind: not RefusalKind.NotReady, Why: string why } ? $"{stage.Scene.Notice}\n{why}" : stage.Scene.Notice)),
            ("use", values.String(stage.Hands?.Shown ?? "")),
            ("hotbar", values.Array(console.IsOpen ? [] : [.. stage.OnHotbar().Select(place => values.Object(("text", values.String(place.Text)), ("whyNot", values.String(place.WhyNot)), ("chosen", values.Boolean(place.Chosen))))])),
            // The help names what they have in their hands.
            ("controller", values.Boolean(stage.Player.OnStick)),
            // Somebody may have opened the console from outside, and the page shows it then.
            ("typing", values.Boolean(console.IsOpen)),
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
        "crouch" => new(id, "KeyC", 100, false),
        "reset" => new(id, "KeyR", 100, false),
        "take" => new(id, "KeyE", 100, false),
        "stow" => new(id, "KeyF", 100, false),
        "strike" => new(id, "KeyJ", 100, false),
        "strike-hard" => new(id, "KeyJ", 600, false),
        "shoot" => new(id, "KeyK", 100, false),
        "wait" => new(id, "KeyT", 100, false),
        "pause" => new(id, "KeyP", 100, false),
        "one-step" => new(id, "KeyN", 100, false),
        "half-second" => new(id, "KeyH", 100, false),
        "until-ready" => new(id, "KeyG", 100, false),
        "until-news" => new(id, "KeyB", 100, false),
        "place-1" => new(id, "Digit1", 100, false),
        "place-2" => new(id, "Digit2", 100, false),
        "place-3" => new(id, "Digit3", 100, false),
        "place-4" => new(id, "Digit4", 100, false),
        "use-chosen" => new(id, "Digit0", 100, false),
        "use" => new(id, "KeyE", 100, false),
        "uses" => new(id, "KeyE", 600, false),
        "next-use" => new(id, "ArrowDown", 100, false),
        "pack" => new(id, "KeyI", 100, false),
        "fewer" => new(id, "ArrowLeft", 100, false),
        "more" => new(id, "ArrowRight", 100, false),
        "another-use" => new(id, "KeyF", 100, false),
        "other-side" => new(id, "KeyX", 100, false),
        "close" => new(id, "KeyQ", 100, false),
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
