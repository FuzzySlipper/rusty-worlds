using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Scenes;
using Rusty.Engine.Debugging;
using RustyWorlds.Holding;

namespace Crossroads.Holding;

/// <summary>
/// Developer commands backing the "Hands &amp; view feel" sliders in scene <c>hands</c> (#13171 / #13172).
/// Lets Patch tune every gait, landing, breath, blow and hitstop amount independently down to 0 without changing any other scene.
/// </summary>
internal sealed class FeelDebugModule(Func<Stage> current) : IDebugCommandModule
{
    public string Name => "feel";

    private static DebugCommandResult OnlyInHands =>
        DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Start scene 'hands' first: words.do \"start hands\".");

    private HoldingScene? Holding => current().Scene as HoldingScene;

    [DebugCommand("feel.read", Description = "Read current motion amounts, eye/hand offsets, gait distance, last blow cue and hitstop rate in 'hands'.")]
    public DebugCommandResult Read()
    {
        if (Holding is not { } scene) return OnlyInHands;
        BodyMotion m = scene.Game.Motion;
        MotionAmounts a = m.Amounts;
        HandOffset right = m.RightHand;
        HandOffset left = m.LeftHand;
        JsonObject json = new()
        {
            ["scene"] = "hands",
            ["amounts"] = new JsonObject
            {
                ["eyeBob"] = Math.Round(a.EyeBob, 3),
                ["handSway"] = Math.Round(a.HandSway, 3),
                ["landingDip"] = Math.Round(a.LandingDip, 3),
                ["idleBreath"] = Math.Round(a.IdleBreath, 3),
                ["viewBlow"] = Math.Round(a.ViewBlow, 3),
                ["handBlow"] = Math.Round(a.HandBlow, 3),
                ["hitstopScale"] = Math.Round(a.HitstopScale, 3),
            },
            ["aiming"] = scene.Game.Aiming,
            ["sprinting"] = current().Player.OnFoot.SprintOn,
            ["gaitDistance"] = Math.Round(m.GaitDistance, 4),
            ["landingCount"] = m.LandingCount,
            ["cueCount"] = m.CueCount,
            ["lastOutcome"] = m.LastCue?.Outcome.ToString() ?? "none",
            ["lastHand"] = m.LastCue?.Hand.ToString() ?? "None",
            ["hitstopRate"] = Math.Round(m.HitstopRate, 3),
            ["viewOffset"] = new JsonObject
            {
                ["x"] = Math.Round(m.ViewOffset.LocalPosition.X, 4),
                ["y"] = Math.Round(m.ViewOffset.LocalPosition.Y, 4),
                ["z"] = Math.Round(m.ViewOffset.LocalPosition.Z, 4),
                ["pitch"] = Math.Round(m.ViewOffset.PitchDegrees, 4),
                ["yaw"] = Math.Round(m.ViewOffset.YawDegrees, 4),
                ["roll"] = Math.Round(m.ViewOffset.RollDegrees, 4),
            },
            ["rightHand"] = Vec(right.Position),
            ["leftHand"] = Vec(left.Position),
        };
        return DebugCommandResult.Success(json.ToJsonString());
    }

    [DebugCommand("feel.amount", Description = "Set one motion slider in [0, 1]: eye, hand, land, breath, view-blow, hand-blow, or hitstop.")]
    public DebugCommandResult SetAmount(string channel, string value)
    {
        if (Holding is not { } scene) return OnlyInHands;
        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) || !float.IsFinite(v) || v < 0f || v > 1f)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Give a number in [0, 1].");

        MotionAmounts a = scene.Game.Motion.Amounts;
        scene.Game.Motion.Amounts = channel.ToLowerInvariant() switch
        {
            "eye" => a with { EyeBob = v },
            "hand" => a with { HandSway = v },
            "land" => a with { LandingDip = v },
            "breath" => a with { IdleBreath = v },
            "view-blow" => a with { ViewBlow = v },
            "hand-blow" => a with { HandBlow = v },
            "hitstop" => a with { HitstopScale = v },
            _ => throw new ArgumentException($"Unknown channel '{channel}'. Use eye, hand, land, breath, view-blow, hand-blow or hitstop."),
        };
        return Read();
    }

    [DebugCommand("feel.preset", Description = "Apply a motion preset in 'hands': 'off' (all 0), 'gentle' (begin small), or 'strong'.")]
    public DebugCommandResult Preset(string name)
    {
        if (Holding is not { } scene) return OnlyInHands;
        scene.Game.Motion.Amounts = name.ToLowerInvariant() switch
        {
            "off" or "none" or "zero" => MotionAmounts.None,
            "gentle" or "small" or "default" => MotionAmounts.Gentle,
            "strong" or "full" => new MotionAmounts
            {
                EyeBob = .75f,
                HandSway = .85f,
                LandingDip = .80f,
                IdleBreath = .50f,
                ViewBlow = .80f,
                HandBlow = .90f,
                HitstopScale = .65f,
            },
            _ => throw new ArgumentException($"Unknown preset '{name}'. Use off, gentle or strong."),
        };
        return Read();
    }

    [DebugCommand("feel.aim", Description = "Toggle steady aiming on or off in 'hands' (calms hand/eye sway without altering gaze).")]
    public DebugCommandResult SetAim(string state)
    {
        if (Holding is not { } scene) return OnlyInHands;
        bool on = string.Equals(state, "on", StringComparison.OrdinalIgnoreCase);
        if (!on && !string.Equals(state, "off", StringComparison.OrdinalIgnoreCase))
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Say 'on' or 'off'.");
        scene.Game.Aiming = on;
        current().Player.View.Aiming = on;
        return Read();
    }

    [DebugCommand("feel.sprint", Description = "Toggle sprinting on or off in 'hands' to compare walking and sprinting gait.")]
    public DebugCommandResult SetSprint(string state)
    {
        if (Holding is not { }) return OnlyInHands;
        bool on = string.Equals(state, "on", StringComparison.OrdinalIgnoreCase);
        if (!on && !string.Equals(state, "off", StringComparison.OrdinalIgnoreCase))
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Say 'on' or 'off'.");
        current().Player.Sprint(on);
        return Read();
    }

    private static JsonArray Vec(Vector3 v) => new(Math.Round(v.X, 4), Math.Round(v.Y, 4), Math.Round(v.Z, 4));
}
