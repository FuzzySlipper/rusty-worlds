using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Player;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using RustyWorlds.Moving;
using RustyWorlds.Playing;

namespace Crossroads.Scenes;

/// <summary>
/// Developer commands for inspecting and comparing first-person view alignment, world vs held-item lenses
/// (such as Chaos's 75° / 55.1° pair) and bounded purely-visual eye motion on/off (#13166).
/// Everything starts at its normal default (no feel change in any scene) until explicitly switched on.
/// </summary>
internal sealed class ViewDebugModule(Func<Stage> current) : IDebugCommandModule
{
    public string Name => "view";

    /// <summary>Optional temporary world FOV override in degrees (null = player Engine option).</summary>
    internal double? WorldFovOverride { get; private set; }

    /// <summary>Optional temporary held-item lens override in degrees (null = scene/tuning default, 0 = follow world).</summary>
    internal float? HandFovOverride { get; private set; }

    /// <summary>Whether the brief play-time visual motion comparison is switched on (default false).</summary>
    internal bool MotionDemo { get; private set; }

    /// <summary>A brief, bounded purely-visual eye sway driven strictly by play time so a held world stays still.</summary>
    internal ViewOffset DemoOffset(double playedSeconds)
    {
        if (!MotionDemo) return ViewOffset.None;
        float t = (float)playedSeconds;
        float swayX = MathF.Sin(t * 2.4f) * 0.045f;
        float bobY = MathF.Cos(t * 4.8f) * 0.035f;
        float roll = MathF.Sin(t * 2.4f) * 1.8f;
        return new ViewOffset(new Vector3(swayX, bobY, 0f), PitchDegrees: MathF.Cos(t * 4.8f) * 0.25f, RollDegrees: roll);
    }

    [DebugCommand("view.read", Description = "Read authoritative gaze, drawn camera pose, world/hand lenses, framing at hand depth and cut state.")]
    public DebugCommandResult Read()
    {
        Stage stage = current();
        PlayerBody player = stage.Player;
        FirstPersonView view = player.View;
        Gaze gaze = player.Gaze;
        ViewLens lens = view.Lens(player.Input);
        ViewFraming framing = lens.Framing(0.55f, 16f / 9f);
        CameraSampleRequest sample = view.LastSample;
        CameraPose drawn = view.LastDrawnPose;

        JsonObject json = new()
        {
            ["scene"] = stage.Name,
            ["flying"] = stage.View.IsUp,
            ["gazeEyes"] = Vec(gaze.Eyes),
            ["gazeForward"] = Vec(gaze.Forward),
            ["drawnEyes"] = Vec(drawn.Position),
            ["drawnPitchDegrees"] = Math.Round(drawn.PitchDegrees, 4),
            ["drawnYawDegrees"] = Math.Round(drawn.YawDegrees, 4),
            ["drawnRollDegrees"] = Math.Round(view.LastRollDegrees, 4),
            ["worldFovDegrees"] = Math.Round(lens.WorldFovDegrees, 3),
            ["handFovDegrees"] = Math.Round(lens.HandFovDegrees, 3),
            ["effectiveHandFovDegrees"] = Math.Round(lens.EffectiveHandFovDegrees, 3),
            ["cameraMotion"] = Math.Round(player.Input.CameraMotion, 3),
            ["aimProgress"] = Math.Round(view.AimProgress, 3),
            ["cut"] = sample.Cut,
            ["motionDemo"] = MotionDemo,
            ["framingAt055m"] = new JsonObject
            {
                ["handHalfWidth"] = Math.Round(framing.HalfWidth, 4),
                ["handHalfHeight"] = Math.Round(framing.HalfHeight, 4),
                ["worldHalfWidth"] = Math.Round(framing.WorldHalfWidth, 4),
                ["worldHalfHeight"] = Math.Round(framing.WorldHalfHeight, 4),
            },
        };
        return DebugCommandResult.Success(json.ToJsonString());
    }

    [DebugCommand("view.hand-lens", Description = "Set held-item vertical FOV in degrees (0 follows world lens, 55.1 matches Chaos, 'default' restores scene default).")]
    public DebugCommandResult SetHandLens(string value)
    {
        if (string.Equals(value, "default", StringComparison.OrdinalIgnoreCase))
        {
            HandFovOverride = null;
            return Read();
        }
        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float deg) || !float.IsFinite(deg) || deg < 0f || deg >= 179f)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Give degrees in [0, 179) or 'default'.");
        HandFovOverride = deg;
        return Read();
    }

    [DebugCommand("view.world-fov", Description = "Temporarily override world vertical FOV in degrees (0 or 'default' returns to the Engine player option).")]
    public DebugCommandResult SetWorldFov(string value)
    {
        if (string.Equals(value, "default", StringComparison.OrdinalIgnoreCase) || value == "0")
        {
            WorldFovOverride = null;
            return Read();
        }
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double deg) || !double.IsFinite(deg) || deg <= 1d || deg >= 179d)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Give degrees in (1, 179), 0, or 'default'.");
        WorldFovOverride = deg;
        return Read();
    }

    [DebugCommand("view.motion-demo", Description = "Turn the play-time visual eye-motion comparison on or off (scaled by Engine Camera Motion; gaze stays unchanged).")]
    public DebugCommandResult SetMotionDemo(string state)
    {
        if (string.Equals(state, "on", StringComparison.OrdinalIgnoreCase)) MotionDemo = true;
        else if (string.Equals(state, "off", StringComparison.OrdinalIgnoreCase)) MotionDemo = false;
        else return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Say 'on' or 'off'.");
        return Read();
    }

    [DebugCommand("view.stick-help", Description = "Turn Crossroads stick aiming help on or off (never applies to mouse deltas).")]
    public DebugCommandResult SetStickHelp(string state)
    {
        Stage stage = current();
        if (string.Equals(state, "on", StringComparison.OrdinalIgnoreCase))
            stage.Stick.Tuning = stage.Stick.Tuning with { AssistEnabled = true };
        else if (string.Equals(state, "off", StringComparison.OrdinalIgnoreCase))
            stage.Stick.Tuning = stage.Stick.Tuning with { AssistEnabled = false };
        else return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Say 'on' or 'off'.");
        return Read();
    }

    [DebugCommand("view.fine-aim", Description = "Turn stick fine-aim slowdown (0.45x stick turn, 1.0x mouse) on or off.")]
    public DebugCommandResult SetFineAim(string state)
    {
        Stage stage = current();
        if (string.Equals(state, "on", StringComparison.OrdinalIgnoreCase))
        {
            stage.Stick.Tuning = stage.Stick.Tuning with { FineAimTurnScale = 0.45f };
            stage.FineAim = true;
        }
        else if (string.Equals(state, "off", StringComparison.OrdinalIgnoreCase))
        {
            stage.FineAim = false;
            stage.Stick.Tuning = stage.Stick.Tuning with { FineAimTurnScale = 1f };
        }
        else return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Say 'on' or 'off'.");
        return Read();
    }

    private static JsonArray Vec(Vector3 v) => new(Math.Round(v.X, 4), Math.Round(v.Y, 4), Math.Round(v.Z, 4));
}
