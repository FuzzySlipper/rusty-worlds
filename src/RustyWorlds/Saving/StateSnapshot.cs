using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace RustyWorlds.Saving;

/// <summary>
/// Lightweight JSON helper for Worlds plain-value state records (<see cref="JsonSerializerOptions.IncludeFields"/>
/// enabled so math structs such as <see cref="System.Numerics.Vector3"/> and <see cref="System.Numerics.Quaternion"/>
/// round-trip cleanly). Games keep their own save file formats and pass their source-generated
/// <see cref="JsonTypeInfo{T}"/> or use <see cref="Options"/> in tests and tools.
/// </summary>
public static class StateSnapshot
{
    /// <summary>Canonical JSON options for Worlds plain-value state records.</summary>
    public static JsonSerializerOptions Options { get; } = new() { IncludeFields = true };

    /// <summary>Serializes a Worlds state record using a source-generated <see cref="JsonTypeInfo{T}"/>.</summary>
    public static string Write<T>(T state, JsonTypeInfo<T> typeInfo)
    {
        ArgumentNullException.ThrowIfNull(typeInfo);
        return JsonSerializer.Serialize(state, typeInfo);
    }

    /// <summary>Deserializes a Worlds state record using a source-generated <see cref="JsonTypeInfo{T}"/>.</summary>
    public static T Read<T>(string json, JsonTypeInfo<T> typeInfo)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(typeInfo);
        return JsonSerializer.Deserialize(json, typeInfo)
            ?? throw new JsonException($"Saved {typeof(T).Name} deserialized to null.");
    }

    /// <summary>Round-trips a Worlds state record through JSON using a source-generated <see cref="JsonTypeInfo{T}"/>.</summary>
    public static T RoundTrip<T>(T state, JsonTypeInfo<T> typeInfo) => Read(Write(state, typeInfo), typeInfo);
}
