using System.Text.Json.Nodes;

namespace Crossroads.Ring;

/// <summary>Ten blows, and what you do at each. It only counts: whether you did it, only you know.</summary>
internal sealed class Exercise(string name)
{
    internal const string None = "none";
    internal const int Blows = 10;

    /// <summary>Those there are, with what you are asked to do.</summary>
    internal static readonly IReadOnlyDictionary<string, string> All = new Dictionary<string, string>
    {
        ["stand"] = "Stand still",
        ["aside-early"] = "Step aside as soon as he commits himself: his weapon turns bright",
        ["aside-late"] = "Step aside only when it comes down",
        ["back"] = "Step back as soon as he commits himself: his weapon turns bright",
        ["guard"] = "Raise your guard as soon as he commits himself: his weapon turns bright",
        ["guard-late"] = "Raise your guard only when it comes down",
        ["free"] = "Do as you like",
    };

    private readonly List<JsonObject> blows = [];
    private readonly List<Seen> were = [];

    internal string Name => name;
    internal int Done => blows.Count;
    internal bool Over => Done >= Blows;
    private int Hits => blows.Count(one => (bool)one["hit"]!);
    private int Wrong => blows.Count(one => (bool)one["wrong"]!);

    /// <summary>Counts a blow that has come to its end. One that you broke off isn't one of the ten.</summary>
    internal void Count(Seen blow, bool hit)
    {
        if (Over) return;
        were.Add(blow);
        blows.Add(new()
        {
            ["exercise"] = name, ["who"] = blow.Foe.Name, ["counts"] = $"{blow.Foe.Counts}", ["blow"] = Words.Of(blow.Blow).Name, ["hit"] = hit, ["came"] = $"{blow.Came}", ["guard"] = $"{blow.Guard}", ["wrong"] = false,
            ["drawn"] = Math.Round(blow.Curve.Drawn, 3), ["climax"] = Math.Round(blow.Curve.Climax, 3), ["toSide"] = Math.Round(blow.Curve.ToSide, 3), ["leads"] = Math.Round(blow.Curve.Leads, 3), ["outAt"] = Math.Round(blow.Curve.OutAt, 3), ["says"] = blow.Says,
        });
    }

    /// <summary>That blow was wrong. Returns whether it is one of the ten.</summary>
    internal bool WasWrong(Seen blow)
    {
        int which = were.IndexOf(blow);
        if (which >= 0) blows[which]["wrong"] = true;
        return which >= 0;
    }

    internal string Says => Over
        ? $"All ten: {Hits} hit you and {Done - Hits} missed. {Wrong} of them {(Wrong == 1 ? "was" : "were")} wrong."
        : $"{All[name]}. Blow {Done + 1} of {Blows}. So far {Hits} hit you and {Done - Hits} missed.";

    internal JsonArray Written => new([.. blows.Select(one => one.DeepClone())]);
}
