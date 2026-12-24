using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Walking;

namespace RustyWorlds.Handling;

/// <summary>
/// The ways that things here can close, as walking, looks, hands and blows ask about them (<see cref="IDoors"/>). A scene has
/// one, made before anything that asks it. The things themselves put their ways in and take them out.
/// </summary>
public sealed class ClosedWays : IDoors
{
    private readonly List<ClosesWay> ways = [];
    private readonly List<Door> all = [];
    private ulong read;

    public ulong Revision { get; private set; } = 1;

    public IReadOnlyList<Door> All
    {
        get
        {
            if (read == Revision) return all;
            all.Clear();
            foreach (ClosesWay way in ways) way.AddTo(all);
            read = Revision;
            return all;
        }
    }

    internal void Put(ClosesWay way)
    {
        if (!ways.Contains(way)) ways.Add(way);
        Revision++;
    }

    internal void Take(ClosesWay way)
    {
        if (ways.Remove(way)) Revision++;
    }

    internal void Changed() => Revision++;
}

/// <summary>
/// The part of a thing that closes a way with the shape it was made with. While it does, nothing gets past: no body, no hand,
/// no blow, no look and no path. A door that opens (<see cref="Openable"/>) closes its way while it is shut. Without that part
/// it always does, as a seal grown across a doorway: put it there once it is whole, and take it away when it is broken.
/// <para>It never closes on anyone: until they have moved it lets everything through.</para>
/// </summary>
/// <param name="doorways">What it belongs to.</param>
public sealed class ClosesWay(Doorways doorways) : IStands
{
    /// <summary>Two turns that differ by less than this are the same, in radians.</summary>
    private const float Straight = .001f;

    /// <summary>How long a piece is of something that stands askew, in metres.</summary>
    private const float Piece = .15f;

    private Shape? shape;
    private ulong key;

    /// <summary>Whether nothing gets past now.</summary>
    public bool Shut { get; private set; }

    /// <summary>Where it is when it is shut, however far it stands open now.</summary>
    internal Placed Placed { get; private set; }

    void IStands.Stood(in Usable thing)
    {
        (Placed, key) = (thing.Placed with { Shape = shape ??= thing.Placed.Shape }, thing.Actor.Entity.Value);
        doorways.Ways.Put(this);
        if (thing.Actor.TryGet(out Openable? its)) its.Settle(this);
        else doorways.Close(this);
    }

    void IStands.Gone()
    {
        Shut = false;
        doorways.Ways.Take(this);
        doorways.Forget(this);
    }

    internal void Set(bool shut)
    {
        if (Shut == shut) return;
        Shut = shut;
        doorways.Ways.Changed();
    }

    /// <summary>
    /// Adds the upright boxes it fills. One that stands askew is cut into short pieces, or the box round it would close the
    /// ground and the wall beside it as well.
    /// </summary>
    internal void AddTo(List<Door> all)
    {
        float askew = MathF.Abs(MathF.IEEERemainder(Placed.Turn, MathF.PI / 2));
        foreach (Extent box in Placed.Shape.Boxes)
        {
            Vector3 size = box.Max - box.Min;
            int pieces = askew < Straight ? 1 : Math.Max(1, (int)MathF.Ceiling(MathF.Max(size.X, size.Z) / Piece));
            Vector3 step = (size.X >= size.Z ? new Vector3(size.X, 0, 0) : new Vector3(0, 0, size.Z)) / pieces;
            for (int i = 0; i < pieces; i++)
            {
                Vector3 min = box.Min + step * i;
                Extent bounds = (Placed with { Shape = new Shape(new Extent(min, pieces == 1 ? box.Max : box.Max - step * (pieces - 1 - i))) }).Bounds;
                all.Add(new Door(key, bounds.Min, bounds.Max, Shut));
            }
        }
    }
}
