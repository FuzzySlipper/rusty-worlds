using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Developing;

namespace RustyWorlds.Walking;

/// <summary>
/// The way everyone near by is on: the whole route to where they are going, its next corner, and what came of their last step. Whoever has no way there has a
/// grey line straight to it. It is known from the next step the world takes after this is switched on.
/// </summary>
/// <param name="ways">Whoever finds the ways, and the grids they are found on. A game that loads its ground in pieces has several.</param>
/// <param name="spatial">The Engine's spatial service.</param>
/// <param name="name">What a walker is called, by their number; null calls them by that.</param>
/// <param name="reach">How far off a walker is drawn, in metres.</param>
/// <param name="most">How many walkers at most, the nearest first: each has a search of its own.</param>
public sealed class WaysOverlay(Func<IEnumerable<(Wayfinder Ways, WalkGrid Grid)>> ways, ISpatialService spatial, Func<ulong, string>? name = null, float reach = 40, int most = 24) : IOverlay
{
    /// <summary>For how many steps the last way is still drawn of somebody who asks for none any more, for not everyone asks at every step.</summary>
    private const int Lasts = 20;

    /// <summary>How far whoever looks goes in a world that is held before the nearest are chosen again, in metres.</summary>
    private const float Further = .5f;

    private readonly Drawing kept = new();
    private readonly HashSet<Wayfinder> watched = [];
    private readonly List<(float Off, Walked Walked, Wayfinder Ways)> near = [];

    public string Name => "ways";
    public string Shows => "The way everyone is on, and where to.";

    public void Draw(Drawing on)
    {
        // A view that flies goes on while the world is held.
        if (on.Steps > 0 || on.Place != kept.Place || Vector3.Distance(on.At, kept.At) > Further) Find(on);
        else Watch();
        on.Add(kept);
        if (near.Count > most) on.Note($"ways: the nearest {most} of {near.Count}", Ink.Asked);
    }

    public void Off()
    {
        foreach (Wayfinder one in watched) one.Watched = null;
        watched.Clear();
        kept.Begin("", default, 0);
        near.Clear();
    }

    private Dictionary<ulong, WalkGrid> Watch()
    {
        Dictionary<ulong, WalkGrid> grids = [];
        HashSet<Wayfinder> now = [];
        foreach ((Wayfinder one, WalkGrid grid) in ways())
        {
            grids[grid.Id] = grid;
            now.Add(one);
            one.Watched ??= [];
        }
        foreach (Wayfinder gone in watched.Except(now)) gone.Watched = null;
        watched.Clear();
        watched.UnionWith(now);
        return grids;
    }

    private void Find(Drawing on)
    {
        Dictionary<ulong, WalkGrid> grids = Watch();
        kept.Begin(on.Place, on.At, 0);
        near.Clear();
        foreach (Wayfinder one in watched)
            foreach ((ulong id, Walked walked) in one.Watched!.ToArray())
            {
                if (walked.Age > Lasts) one.Watched!.Remove(id);
                else one.Watched![id] = walked with { Age = walked.Age + on.Steps };
                if (walked.Age <= Lasts && on.IsNear(walked.Step.Feet, reach)) near.Add((Vector3.DistanceSquared(walked.Step.Feet, on.At), walked, one));
            }
        near.Sort(static (one, other) => one.Off.CompareTo(other.Off));
        foreach ((_, Walked walked, Wayfinder one) in near.Take(most)) Draw(walked, one, grids);
    }

    private void Draw(in Walked walked, Wayfinder finder, Dictionary<ulong, WalkGrid> grids)
    {
        Vector3 lift = Vector3.UnitY * .15f, feet = walked.Step.Feet, goal = walked.Request.Goal, last = feet + lift;
        int left = 0;
        foreach (Vector3 point in Points(walked, finder, grids))
        {
            kept.Line(last, point + lift, Ink.Asked);
            // The next corner, which is what they walk toward now.
            if (left == 0 && Vector3.DistanceSquared(point, goal) > .01f) kept.Mark(point + lift, .15f, Ink.Coming);
            last = point + lift;
            left++;
        }
        if (left == 0) kept.Line(last, goal + lift, Ink.Quiet);
        kept.Mark(goal + lift, .3f, left == 0 ? Ink.Quiet : Ink.Asked);
        string who = name?.Invoke(walked.Walker.Id) ?? $"{walked.Walker.Id}";
        kept.Words(feet + Vector3.UnitY * .6f, $"{who}: {walked.Step.Kind}, {walked.Step.Route}{(left == 0 ? "" : $", {left} cells")}", walked.Step.Joined ? Ink.Asked : Ink.Refused);
    }

    /// <summary>The rest of the route they keep to, or one searched for from where they are.</summary>
    private IEnumerable<Vector3> Points(Walked walked, Wayfinder finder, Dictionary<ulong, WalkGrid> grids)
    {
        if (walked.Request.Route is { Planned: true } own) return own.Points.Skip(own.Index);
        Vector3 floor = walked.Step.Feet;
        if (walked.Request.Height is float height && finder.Ground.FloorUnder(floor, .25f, 16 + height) is float under) floor.Y = under;
        if (walked.Step.Grid is not ulong id || !grids.TryGetValue(id, out WalkGrid? grid) || !grid.Usable) return [];
        WalkRoute route = new(grid, 0);
        return route.Plan(spatial, floor, walked.Request.Goal, walked.Request.MostVisited, finder.Rules.LeavesOut?.Invoke(walked.Walker) ?? default) == NavigationPathOutcome.Reached ? route.Points : [];
    }
}
