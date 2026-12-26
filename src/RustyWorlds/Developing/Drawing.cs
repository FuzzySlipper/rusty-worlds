using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Walking;

namespace RustyWorlds.Developing;

/// <summary>
/// What an overlay draws on. Every point is in the scene's coordinates and every length in metres. What is drawn shows through walls unless
/// it says otherwise.
/// </summary>
public sealed class Drawing
{
    /// <summary>How many sides a circle has.</summary>
    private const int Sides = 12;

    /// <summary>Where the first note hangs before the eyes, in metres, and how far below it the next.</summary>
    private static readonly Vector3 FirstNote = new(0, .45f, -1.5f), NextNote = new(0, -.06f, 0);

    private int notes;
    private OverlayItem[] items = new OverlayItem[256];

    /// <summary>The place whose ground is drawn, by the game's name for it: the one the player is in.</summary>
    public string Place { get; private set; } = "";

    /// <summary>About where it is drawn: the player's feet, or the view while that flies.</summary>
    public Vector3 At { get; private set; }

    /// <summary>
    /// How many steps the world has taken since the last drawing. None, everything stands as it did then, except for what somebody has
    /// switched or moved from outside.
    /// </summary>
    public int Steps { get; private set; }

    /// <summary>Whether the view is out of the player's own eyes, and not one that flies about.</summary>
    public bool FromWithin { get; private set; }

    /// <summary>How much has been drawn.</summary>
    public int Count { get; private set; }

    internal ReadOnlyMemory<OverlayItem> Items => items.AsMemory(0, Count);

    internal void Begin(string place, Vector3 at, int steps, bool fromWithin = false) => (Place, At, Steps, FromWithin, Count) = (place, at, steps, fromWithin, 0);

    /// <summary>Whether somebody who stands here is the player who looks. What is drawn about their own body would only be in their way.</summary>
    public bool IsOwn(Vector3 feet, BodySize body) => FromWithin && IsNear(feet, body.Radius) && MathF.Abs(feet.Y - At.Y) < body.Height;

    /// <summary>Whether a point is no further from here than this across the ground.</summary>
    public bool IsNear(Vector3 point, float metres) => Vector2.DistanceSquared(new(point.X, point.Z), new(At.X, At.Z)) <= metres * metres;

    /// <summary>Draws anything else that the Engine can, such as a mark on somebody's hand.</summary>
    public void Add(in OverlayItem item)
    {
        if (Count == items.Length) Array.Resize(ref items, Count * 2);
        items[Count++] = item;
    }

    /// <summary>Draws all that another has kept from before.</summary>
    internal void Add(Drawing kept)
    {
        if (items.Length < Count + kept.Count) Array.Resize(ref items, Math.Max(items.Length * 2, Count + kept.Count));
        kept.items.AsSpan(0, kept.Count).CopyTo(items.AsSpan(Count));
        Count += kept.Count;
    }

    public void Line(Vector3 from, Vector3 to, Color ink, bool onTop = true) => Add(OverlayItem.Segment(OverlayPlace.World, from, to, ink, onTop));

    /// <summary>A small cross.</summary>
    public void Mark(Vector3 at, float size, Color ink, bool onTop = true) => Add(OverlayItem.Marker(OverlayPlace.World, at, size, ink, onTop));

    public void Ball(Vector3 middle, float radius, Color ink, bool onTop = true) => Add(OverlayItem.WireSphere(OverlayPlace.World, middle, radius, ink, onTop));

    /// <summary>A box, turned about the upright through its middle, in radians, as <see cref="Facing"/> counts it.</summary>
    public void Box(Vector3 min, Vector3 max, Color ink, float turn = 0, bool onTop = true) =>
        Add(OverlayItem.WireBox(OverlayPlace.World, (min + max) / 2, (max - min) / 2, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -turn), ink, onTop));

    public void Words(Vector3 at, string text, Color ink, bool onTop = true) => Add(OverlayItem.Label(OverlayPlace.World, at, text, ink, onTop));

    /// <summary>A line about the overlay as a whole, before the eyes wherever they look.</summary>
    public void Note(string text, Color ink) => Add(OverlayItem.Label(OverlayPlace.Camera, FirstNote + notes++ * NextNote, text, ink, onTop: true));

    /// <summary>The first overlay of an update has the first note.</summary>
    internal void NoNotes() => notes = 0;

    /// <summary>A level circle, or as much of one as lies no further to either side of a way than this, in radians.</summary>
    public void Circle(Vector3 middle, float radius, Color ink, float about = 0, float toEitherSide = MathF.PI, bool onTop = true)
    {
        int sides = Math.Max(1, (int)MathF.Ceiling(Sides * toEitherSide / MathF.PI));
        Vector3 last = middle + Facing.Forward(about - toEitherSide) * radius;
        for (int i = 1; i <= sides; i++)
        {
            Vector3 next = middle + Facing.Forward(about - toEitherSide + 2 * toEitherSide * i / sides) * radius;
            Line(last, next, ink, onTop);
            last = next;
        }
    }

    /// <summary>The room a body takes: how wide it is at its feet and its top, and four lines up its sides.</summary>
    public void Body(Vector3 feet, BodySize body, Color ink, bool onTop = true)
    {
        Vector3 up = Vector3.UnitY * body.Height;
        Circle(feet, body.Radius, ink, onTop: onTop);
        Circle(feet + up, body.Radius, ink, onTop: onTop);
        for (int i = 0; i < 4; i++)
        {
            Vector3 side = feet + Facing.Forward(i * MathF.PI / 2) * body.Radius;
            Line(side, side + up, ink, onTop);
        }
    }
}
