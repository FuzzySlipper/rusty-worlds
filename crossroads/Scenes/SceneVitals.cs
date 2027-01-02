namespace Crossroads.Scenes;

/// <summary>One numeric gauge displayed on the gameplay Vitals HUD and Character Sheet.</summary>
internal readonly record struct SceneVital(
    string Id,
    string Label,
    double Value,
    double Max,
    string Tone,
    string? Text = null,
    bool Low = false,
    bool Exhausted = false,
    bool Draining = false,
    bool Hidden = false,
    string? Tooltip = null);

/// <summary>One active buff, ailment, or need chip displayed alongside gameplay vitals.</summary>
internal readonly record struct SceneVitalEffect(
    string Id,
    string Label,
    string Kind,
    string? Badge = null,
    string? Tooltip = null);

/// <summary>Live player vitals reported by a scene to the gameplay HUD and Character Sheet.</summary>
internal sealed record SceneVitals(
    double Health = 100,
    double MaxHealth = 100,
    double? StaminaShare = null,
    bool StaminaExhausted = false,
    IReadOnlyList<SceneVital>? ExtraGauges = null,
    IReadOnlyList<SceneVitalEffect>? Effects = null);
