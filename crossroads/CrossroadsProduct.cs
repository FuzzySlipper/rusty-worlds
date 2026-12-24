using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Player;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using RustyWorlds;
using RustyWorlds.Presentation;

namespace Crossroads;

/// <summary>The reference game: a room to walk in, and a notice naming the Rusty Worlds it runs on.</summary>
public sealed class CrossroadsProduct : IEngineProduct, IDebugCommandModuleSource
{
    private readonly Room room;
    private readonly PlayerBody player;
    private readonly UiStream stream;
    private readonly UiProjectionPublisher projection;
    private readonly UiValueBuilder values = new();
    private bool running, disposed;

    public CrossroadsProduct(ProductCreateContext context)
    {
        IEngineContext engine = context.Engine;
        room = new Room(engine);
        player = new PlayerBody(engine, room.Session, new PlayerTuning());
        stream = engine.Ui.OpenStream(new UiStreamRequest("crossroads", "crossroads.room.v1"));
        projection = new UiProjectionPublisher(engine.Ui, stream);
        player.Place(Room.SpawnFeet, 0);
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
        FpsInputFrame frame = player.ReadInput(update.Input, (float)facts.HostElapsedSeconds);
        for (uint step = 0; step < facts.AdmittedStepCount; step++) player.Step(frame, (float)facts.FixedDeltaSeconds);
        Publish((facts.SimulationStep + facts.AdmittedStepCount) * facts.FixedDeltaSeconds);
        return ProductUpdateResult.None;
    }

    public void Pause()
    {
        running = false;
        player.ReleaseInput();
    }

    public void Resume()
    {
        running = true;
        player.ReleaseInput();
    }

    public void Restart()
    {
        player.Place(Room.SpawnFeet, 0);
        running = true;
        Publish(0);
    }

    public void Shutdown() => Dispose();

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        player.Dispose();
        room.Dispose();
        stream.Dispose();
    }

    public void RegisterDebugCommands(IDebugCommandModuleRegistrar registrar) =>
        registrar.Register(new PlaytestDebugModule(Observe, Action, ["forward", "back", "left", "right", "jump"], LookBy));

    private void Publish(double worldSeconds)
    {
        player.Publish(worldSeconds);
        room.Publish();
        values.Clear();
        projection.Publish(values, values.Object(("worlds", SampleNotice.Write(values))));
    }

    private DebugCommandResult Observe()
    {
        Vector3 feet = player.Feet;
        return DebugCommandResult.Success(new JsonObject
        {
            ["worlds"] = new JsonObject { ["version"] = WorldsBuild.Version, ["greeting"] = Sample.Greeting },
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
        _ => new(id, "", 0, false, false, "Unknown action"),
    };

    private DebugCommandResult LookBy(double yawDegrees, double pitchDegrees)
    {
        if (!double.IsFinite(yawDegrees) || !double.IsFinite(pitchDegrees) || Math.Abs(yawDegrees) > 360 || Math.Abs(pitchDegrees) > 180)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Look is in degrees: yaw within 360, pitch within 180.");
        player.LookBy(yawDegrees, pitchDegrees);
        return Observe();
    }
}
