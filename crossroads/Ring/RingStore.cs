using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Rusty.Engine;
using Rusty.Engine.Persistence;

namespace Crossroads.Ring;

/// <summary>
/// What of the ring outlasts it: the values as they were last, the sets that were saved under a name, and the blows somebody said were wrong.
/// Nothing of a fight is saved. A game that was started without a place to save in, as in a test, only keeps it for as long as the scene goes on.
/// </summary>
internal sealed class RingStore : IDisposable
{
    private const string Now = "now", Sets = "sets", Wrong = "wrong";

    /// <summary>How many wrong blows are kept. The oldest goes first.</summary>
    private const int Most = 500;

    internal static readonly JsonSerializerOptions Readable = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly ProductStateStore<JsonNode>? store;
    private readonly Dictionary<string, JsonNode> here = [];

    internal RingStore(IEngineContext engine)
    {
        try
        {
            store = new(engine.Persistence, "ring", new AsText());
        }
        catch (EngineCallException none) when (none.Message.Contains("CSHARP_PERSISTENCE_ROOT", StringComparison.Ordinal))
        {
        }
    }

    /// <summary>Whether it is still there once the game has ended.</summary>
    internal bool Lasts => store is not null;
    internal JsonObject? Last { get => Load(Now) as JsonObject; set => Save(Now, value!); }
    internal JsonObject Named => Load(Sets) as JsonObject ?? [];
    internal JsonArray WrongOnes => Load(Wrong) as JsonArray ?? [];

    private JsonNode? Load(string key) => store is not null ? store.Load(key).State : here.GetValueOrDefault(key)?.DeepClone();

    private void Save(string key, JsonNode value)
    {
        if (store is null) here[key] = value.DeepClone();
        else store.Save(key, value);
    }

    internal void SaveAs(string name, JsonObject values)
    {
        JsonObject all = Named;
        all[name] = values;
        Save(Sets, all);
    }

    internal int Note(JsonObject wrong)
    {
        JsonArray all = WrongOnes;
        all.Add(wrong);
        while (all.Count > Most) all.RemoveAt(0);
        Save(Wrong, all);
        return all.Count;
    }

    public void Dispose() => store?.Dispose();

    private sealed class AsText : IProductStateCodec<JsonNode>
    {
        public void Encode(in JsonNode state, IBufferWriter<byte> destination) => destination.Write(Encoding.UTF8.GetBytes(state.ToJsonString(Readable)));
        public JsonNode Decode(ReadOnlySpan<byte> payload) => JsonNode.Parse(payload)!;
    }
}
