using System.Text.Json.Serialization;
using Rusty.Engine;
using Rusty.Engine.Debugging;
using Rusty.Engine.Input;
using RustyWorlds.Presentation;
using RustyWorlds.Pressing;

namespace Crossroads.Scenes;

/// <summary>Live-debug toggle and UI intent receiver for the Crossroads shared page controls showcase.</summary>
internal sealed class UiControlsDebugModule : IDebugCommandModule
{
    private static readonly UiIntent ControlsIntent = new("crossroads.controls", "crossroads.controls.v1");

    internal bool IsOpen { get; set; }

    [DebugCommand("ui.controls", Description = "Open or close the shared page controls showcase ('on' or 'off').")]
    public DebugCommandResult Controls(string state)
    {
        if (string.Equals(state, "on", StringComparison.OrdinalIgnoreCase)
            || string.Equals(state, "true", StringComparison.OrdinalIgnoreCase))
        {
            IsOpen = true;
            return DebugCommandResult.Success("Controls showcase open.");
        }
        if (string.Equals(state, "off", StringComparison.OrdinalIgnoreCase)
            || string.Equals(state, "false", StringComparison.OrdinalIgnoreCase))
        {
            IsOpen = false;
            return DebugCommandResult.Success("Controls showcase closed.");
        }
        return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Say 'on' or 'off'.");
    }

    internal bool Hear(in ProductInputEvent input)
    {
        if (!ControlsIntent.TryRead(input, UiControlsJson.Default.UiControlsRequest, out UiControlsRequest? request) || request is null)
            return false;
        IsOpen = request.Open;
        return true;
    }
}

internal sealed record UiControlsRequest(bool Open);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(UiControlsRequest))]
internal sealed partial class UiControlsJson : JsonSerializerContext;
