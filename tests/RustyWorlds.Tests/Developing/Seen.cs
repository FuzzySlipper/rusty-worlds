using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Developing;

namespace RustyWorlds.Tests.Developing;

/// <summary>What the Engine has of each overlay, in place of a view.</summary>
internal sealed class Seen
{
    internal Seen(params IOverlay[] overlays)
    {
        Overlays = new(request =>
        {
            Sets[request.Name] = request.Items.ToArray();
            Told.Add($"{request.Name} {(request.Items.IsEmpty ? "nothing" : "something")}");
        }, request => Shown.Add($"{request.Name} {(request.Shown ? "shown" : "hidden")}"));
        Overlays.Are(overlays);
        Commands = new(Overlays);
    }

    internal Overlays Overlays { get; }
    internal OverlaysDebugModule Commands { get; }
    internal Dictionary<string, OverlayItem[]> Sets { get; } = [];
    internal List<string> Told { get; } = [];
    internal List<string> Shown { get; } = [];

    internal void Draw(int steps = 1, string place = "", Vector3 at = default, bool fromWithin = false) => Overlays.Draw(place, at, steps, fromWithin);
    internal string[] Words(string set) => [.. Sets[set].Where(one => one.Shape == OverlayShape.Label).Select(one => one.Text)];
    internal OverlayItem[] Of(string set, Color ink) => [.. Sets[set].Where(one => one.Color == ink && one.Shape != OverlayShape.Label)];
}
