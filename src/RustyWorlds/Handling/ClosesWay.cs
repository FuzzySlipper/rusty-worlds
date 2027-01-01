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
    private readonly List<Door> extra = [];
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
            foreach (Door door in extra) all.Add(door);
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

    internal void SetExtra(in Door door)
    {
        for (int i = 0; i < extra.Count; i++)
        {
            if (extra[i].Key != door.Key) continue;
            if (extra[i] == door) return;
            extra[i] = door;
            Revision++;
            return;
        }
        extra.Add(door);
        Revision++;
    }

    internal void RemoveExtra(ulong key)
    {
        for (int i = 0; i < extra.Count; i++)
        {
            if (extra[i].Key != key) continue;
            extra.RemoveAt(i);
            Revision++;
            return;
        }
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

    /// <summary>Adds the boxes it fills, each turned as it is.</summary>
    internal void AddTo(List<Door> all)
    {
        foreach (Extent box in Placed.Shape.Boxes)
        {
            Vector3 half = (box.Max - box.Min) / 2f, middle = Placed.At + Placed.Way(box.Middle);
            all.Add(new Door(key, middle - half, middle + half, Shut, Placed.Turn));
        }
    }
}
