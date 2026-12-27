using System.Numerics;
using Rusty.Engine;

namespace RustyWorlds.Developing;

/// <summary>
/// The overlays of a game: which there are in the scene it plays, and which a developer has switched on. Nothing of one that is off is worked
/// out or drawn. One that is on stays on from scene to scene, and is drawn again wherever there is one of its name.
/// <para>
/// The Engine keeps each as a set of its own (<see cref="IGraphicsService.PublishOverlaySet"/>), and draws a set only while it is told to show it
/// (<see cref="IGraphicsService.ShowOverlaySet"/>). It is told when one is switched and not again, so a set that a developer hides with
/// <c>engine.inspect.overlay hide set NAME</c> stays hidden. A host without live debug draws none.
/// </para>
/// </summary>
/// <param name="publish">What is told of a set that has changed.</param>
/// <param name="show">What is told that a set is to be seen from now on, or no longer.</param>
public sealed class Overlays(Action<OverlaySetRequest> publish, Action<OverlaySetShowRequest> show)
{
    private static readonly Part timedAs = new("overlays");

    /// <summary>What stands for all of them.</summary>
    internal const string All = "all";

    private readonly HashSet<string> wanted = new(StringComparer.Ordinal);
    private readonly Drawing drawing = new();
    private IOverlay[] here = [];
    private string[]? on;

    public Overlays(IGraphicsService graphics) : this((graphics ?? throw new ArgumentNullException(nameof(graphics))).PublishOverlaySet, graphics.ShowOverlaySet) { }

    /// <summary>Every overlay there is here, in the order in which they were given.</summary>
    public IReadOnlyList<IOverlay> Here => here;

    /// <summary>The names of those that are here and on. The same list until that changes.</summary>
    public IReadOnlyList<string> On => on ??= [.. here.Where(one => wanted.Contains(one.Name)).Select(one => one.Name)];

    /// <summary>These are the overlays from now on, as when another scene begins. What was on and isn't among them is gone from the view.</summary>
    public void Are(params IEnumerable<IOverlay> overlays)
    {
        IOverlay[] next = [.. overlays];
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (IOverlay one in next)
        {
            if (one.Name.Length == 0 || one.Name == All || one.Name.Any(char.IsWhiteSpace)) throw new ArgumentException($"An overlay can't be called '{one.Name}': its name is one word, and not '{All}'.", nameof(overlays));
            if (!names.Add(one.Name)) throw new ArgumentException($"There are two overlays called '{one.Name}'.", nameof(overlays));
        }
        foreach (IOverlay one in here)
            if (wanted.Contains(one.Name)) Clear(one);
        (here, on) = (next, null);
    }

    /// <summary>Switches one on or off. False when there is none of that name here.</summary>
    public bool Switch(string name, bool on)
    {
        if (Array.Find(here, one => one.Name == name) is not IOverlay overlay) return false;
        if (on ? !wanted.Add(name) : !wanted.Remove(name)) return true;
        this.on = null;
        if (!on) Clear(overlay);
        show(new(name, on));
        return true;
    }

    /// <summary>Switches off every one, also those that are on and not here.</summary>
    public void AllOff()
    {
        foreach (IOverlay one in here)
            if (wanted.Contains(one.Name)) Clear(one);
        foreach (string name in wanted) show(new(name, false));
        wanted.Clear();
        on = null;
    }

    /// <summary>Draws all that are on. Call it at every update, also while the world is held, after everything has moved.</summary>
    /// <param name="place">The place the player is in, or "" in a game without places.</param>
    /// <param name="at">About where to draw: the player's feet, or the view while that flies.</param>
    /// <param name="steps">How many steps the world has taken in this update.</param>
    /// <param name="fromWithin">Whether the view is out of the player's own eyes, who then isn't drawn themselves.</param>
    public void Draw(string place, Vector3 at, int steps, bool fromWithin = true)
    {
        using Timing timing = timedAs.Time();
        if (wanted.Count == 0) return;
        drawing.NoNotes();
        foreach (IOverlay one in here)
        {
            if (!wanted.Contains(one.Name)) continue;
            drawing.Begin(place, at, steps, fromWithin);
            one.Draw(drawing);
            publish(new OverlaySetRequest(one.Name, drawing.Items, ReadOnlyMemory<LandmarkPair>.Empty));
        }
    }

    private void Clear(IOverlay one)
    {
        one.Off();
        publish(new OverlaySetRequest(one.Name, ReadOnlyMemory<OverlayItem>.Empty, ReadOnlyMemory<LandmarkPair>.Empty));
    }
}
