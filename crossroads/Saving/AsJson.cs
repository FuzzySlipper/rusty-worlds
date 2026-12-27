using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace Crossroads.Saving;

/// <summary>
/// How Crossroads writes and reads JSON, for saves and for whoever asks how things are. Each has a resolver of its own, for .NET takes none by itself on a page in the
/// browser (<c>rusty build --web</c>), where every call without one throws. The tests run in the same way, so one that is forgotten shows there.
/// </summary>
internal static class AsJson
{
    /// <summary>For what is read again: with the fields, which the Engine's vectors have in place of properties.</summary>
    internal static readonly JsonSerializerOptions Whole = new() { IncludeFields = true, TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    internal static readonly JsonSerializerOptions Plain = new() { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    /// <summary>For whoever asks how things are.</summary>
    internal static JsonNode? Seen<T>(T what) => JsonSerializer.SerializeToNode(what, Plain);
}
