using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace RustyWorlds.Living;

/// <summary>
/// Where each goes who stands in a danger they know of. Of the ground about them the nearest that is free is taken that a way leads to without going into anything else. If there is
/// none, the nearest behind another danger. If there is none of that either, because walls or a zone that keeps them out shut them in, the spot farthest from the danger.
/// </summary>
internal sealed class ZoneExits(Zones zones, Roster roster)
{
    private static readonly Part timedAs = new("ways out of zones");

    /// <summary>How far outside its edge a spot must lie, in metres. A walker slows down as it gets to its goal, and would stop at the very edge.</summary>
    private const float Clear = .5f;

    /// <summary>
    /// How many spots are tried before it is taken that there is none, how far apart they lie at least, and for each metre from whoever looks. Near ones are tried
    /// closely, and the ground behind a ward doesn't take up all the tries.
    /// </summary>
    private const int Tries = 48;
    private const float Apart = .9f, Wider = .4f;

    /// <summary>
    /// After how many looks it is looked again while a zone goes with somebody, for that one moves without a word, and for whoever is held up on the way, because something has
    /// thrown them to where it leads through another danger.
    /// </summary>
    private const int Again = 60;

    /// <summary>
    /// After how many ways looked for in one step the others wait for the next. In the open the first way will do, and a crowd is served at once. Whoever is shut in takes many, and
    /// eighteen of them at once would hold everything up for a moment that is seen.
    /// </summary>
    private const int AtOnce = 24;

    private long looked;
    private int searches;
    private readonly Dictionary<ActorId, Exit> exits = [];
    private readonly List<(float Far, Vector3 At)> spots = [];
    private readonly List<Vector3> tried = [];
    private WalkRoute? way;

    /// <summary>Where somebody goes, whether through another danger because there is no other way, and of what zones, what they take them for, what grid and what look that was found.</summary>
    private readonly record struct Exit(Vector3 To, bool Through, ulong Laid, ulong Takes, ulong Grid, long Look);

    /// <summary>What a way leads into that its walker isn't in yet. The higher counts for more.</summary>
    private enum Into { Nothing, Danger, KeptOut, NoWay }

    /// <summary>Whether somebody may go from the danger they are in into another. Whoever was never asked about (<see cref="Of"/>) may.</summary>
    internal bool MayCross(ActorId who) => !exits.TryGetValue(who, out Exit exit) || exit.Through;

    /// <summary>Whoever has got out is forgotten.</summary>
    internal void Step()
    {
        foreach (ActorId who in exits.Keys)
            if (roster.PresenceOf(who) == Presence.Away || !zones.Endangers(who, roster.StandingOf(who).Feet)) exits.Remove(who);
    }

    internal Vector3? Of(ActorId who, WalkGrid grid, in StandInSearch search, long look)
    {
        if (roster.PresenceOf(who) == Presence.Away || !zones.Endangers(who, roster.StandingOf(who).Feet))
        {
            exits.Remove(who);
            return null;
        }
        ulong takes = zones.Takes(who);
        bool has = exits.TryGetValue(who, out Exit known);
        if (has && known.Laid == zones.Laid && known.Takes == takes && known.Grid == grid.Revision
            && (look - known.Look < Again || !zones.AnyGoes && zones.HeldSince(who) is null)) return known.To;
        if (looked != look) (looked, searches) = (look, 0);
        if (searches >= AtOnce)
        {
            // They go on as before, or stand for a moment. Until they know better they go into nothing else.
            exits[who] = has ? known with { Through = false } : new(roster.StandingOf(who).Feet, false, 0, 0, 0, look);
            return exits[who].To;
        }
        using Timing timing = timedAs.Time();
        (Vector3 to, bool through) = Find(who, grid, search);
        exits[who] = new(to, through, zones.Laid, takes, grid.Revision, look);
        return to;
    }

    private (Vector3 To, bool Through) Find(ActorId who, WalkGrid grid, in StandInSearch search)
    {
        Walker walker = roster.WalkerOf(who);
        if (way?.Grid != grid) way = new(grid, .5f);
        ReadOnlyMemory<ulong> leavesOut = zones.LeavesOut(walker);
        // As many cells as are looked at, and as many again for a way that leads round outside them. With fewer, somebody runs through a fire who had another way.
        uint most = (uint)((2 * search.Rings + 1) * (2 * search.Rings + 1) * 2);
        spots.Clear();
        grid.StandIn(walker.Feet, search, (spots, walker.Feet), static (about, at) =>
        {
            about.spots.Add((Vector3.Distance(at, about.Feet), at));
            return false;
        });
        Vector3? behind = null;
        tried.Clear();
        foreach ((_, Vector3 at) in spots)
        {
            if (tried.Count >= Tries) break;
            if (Near(walker.Feet, at) || zones.Shunned(who, at, Clear) is not null) continue;
            tried.Add(at);
            Into into = Leads(who, walker.Feet, at, most, leavesOut);
            if (into == Into.Nothing) return (at, false);
            if (into == Into.Danger) behind ??= at;
        }
        if (behind is Vector3 beyond) return (beyond, true);

        // They are shut in with it. Nobody goes all the way across it for a hand's breadth.
        for (int i = 0; i < spots.Count; i++) spots[i] = (zones.FromDanger(who, spots[i].At) - spots[i].Far * .1f, spots[i].At);
        spots.Sort(static (one, other) => other.Far.CompareTo(one.Far));
        tried.Clear();
        float here = zones.FromDanger(who, walker.Feet);
        foreach ((float far, Vector3 at) in spots)
        {
            if (tried.Count >= Tries || far < here + .3f) break;
            if (Near(walker.Feet, at)) continue;
            tried.Add(at);
            if (Leads(who, walker.Feet, at, most, leavesOut) == Into.Nothing) return (at, false);
        }
        return (walker.Feet, false);
    }

    private bool Near(Vector3 from, Vector3 at)
    {
        float apart = MathF.Max(Apart, Vector3.Distance(from, at) * Wider);
        foreach (Vector3 one in tried) if (Vector3.DistanceSquared(one, at) < apart * apart) return true;
        return false;
    }

    private Into Leads(ActorId who, Vector3 from, Vector3 to, uint mostVisited, ReadOnlyMemory<ulong> leavesOut)
    {
        searches++;
        if (way!.Plan(way.Grid.Spatial, from, to, mostVisited, leavesOut) != NavigationPathOutcome.Reached) return Into.NoWay;
        Into worst = Into.Nothing;
        Vector3 last = from;
        for (int i = 0; i < way.Points.Count; i++)
        {
            Vector3 next = way.Points[i];
            // Something may be thinner than a cell.
            for (int part = 1; part <= 2; part++)
            {
                Zones.Entry entry = zones.Enters(who, from, Vector3.Lerp(last, next, part / 2f));
                if (entry == Zones.Entry.KeptOut) return Into.KeptOut;
                if (entry == Zones.Entry.Danger) worst = Into.Danger;
            }
            last = next;
        }
        return worst;
    }
}
