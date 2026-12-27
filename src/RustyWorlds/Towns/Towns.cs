using System.Runtime.ExceptionServices;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Walking;

namespace RustyWorlds.Towns;

/// <summary>
/// Every town of a game, by name. It holds only those that somebody has asked about, and of each only as much as was asked for. A game makes
/// one, and steps it once a step.
/// </summary>
/// <param name="source">Where its towns come from.</param>
/// <param name="rules">What it decides and is told.</param>
/// <param name="ground">Looks whether one can stand at a spot (<see cref="SpotCheck"/>). None, every spot is as the game named it.</param>
public sealed class Towns(ITownSource source, ITownRules rules, ISpotCheck? ground = null) : IExplains
{
    private static readonly Part timedAs = new("towns");

    /// <summary>How many spots are asked in a step whether their ground is there, for each that may be looked at.</summary>
    private const int AskedForEach = 8;

    private static readonly BodySize onFoot = new(.3f, 1.8f);

    private readonly Dictionary<string, Town> towns = [];
    private readonly Queue<(Town Town, UpClose Seen, int Spot)> waiting = [];
    private readonly HashSet<Town> looked = [], goOn = [];
    private bool steps;
    private ExceptionDispatchInfo? wrong;

    /// <summary>How much room somebody on foot needs, for a spot that says nothing else.</summary>
    public BodySize OnFoot { get; init; } = onFoot;

    /// <summary>
    /// How many people are asked for their wishes in one go when a town is shared out. A larger town takes a few steps, and then all of it counts at once (<see cref="Town.Waits"/>). If
    /// somebody says or asks something there in the meantime, the rest is done at once.
    /// </summary>
    public int AskedAtOnce { get; init => field = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value)); } = 1000;

    internal ITownSource Source => source;
    internal ITownRules Rules => rules;

    /// <summary>The town of this name. It costs nothing until something is asked of it.</summary>
    public Town this[string name]
    {
        get
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            if (!towns.TryGetValue(name, out Town? town)) towns.Add(name, town = new Town(this, name, null));
            return town;
        }
    }

    /// <summary>How many spots wait to be looked at, with those whose ground isn't loaded.</summary>
    public int Waiting => waiting.Count;

    /// <summary>
    /// Looks at a few of the spots that somebody has come near to, so that a whole town never holds the game up. A spot that somebody needs at once is
    /// looked at when they do (<see cref="Town.SpotOf"/>). It also goes on with sharing out the towns where that isn't finished (<see cref="Town.Waits"/>).
    /// </summary>
    /// <param name="most">At how many.</param>
    public void Step(int most = 2)
    {
        // Whoever is told something in a step may not take the next one.
        if (steps || waiting.Count == 0 && goOn.Count == 0) return;
        using Timing timing = timedAs.Time();
        steps = true;
        try
        {
            GoOn();
            Look(most);
        }
        finally
        {
            looked.Clear();
            steps = false;
        }
        // One town that can't go on doesn't hold up the others.
        ExceptionDispatchInfo? first = wrong;
        wrong = null;
        first?.Throw();
    }

    private void GoOn()
    {
        foreach (Town town in goOn) looked.Add(town);
        int left = AskedAtOnce;
        foreach (Town town in looked)
            try
            {
                town.GoOn(ref left);
                if (!town.Waits) goOn.Remove(town);
            }
            catch (Exception thrown)
            {
                wrong ??= ExceptionDispatchInfo.Capture(thrown);
            }
        looked.Clear();
    }

    private void Look(int most)
    {
        for (long asked = Math.Min(waiting.Count, (long)most * AskedForEach); asked > 0 && most > 0; asked--)
        {
            (Town town, UpClose seen, int spot) = waiting.Dequeue();
            if (seen.Gone || !seen.Waits[spot]) continue;
            bool isThere = true;
            try
            {
                isThere = town.CheckWaiting(seen, spot);
            }
            catch (Exception thrown)
            {
                wrong ??= ExceptionDispatchInfo.Capture(thrown);
            }
            if (seen.Waits[spot]) waiting.Enqueue((town, seen, spot));
            if (!isThere) continue;
            most--;
            looked.Add(town);
        }
        foreach (Town town in looked)
            try
            {
                town.Settle();
            }
            catch (Exception thrown)
            {
                wrong ??= ExceptionDispatchInfo.Capture(thrown);
            }
    }

    /// <summary>
    /// Lets go of what can be asked for again of a town that nobody is near to. What has changed there, who came in addition and who relies on its streets stays. Its
    /// places have to be shared out again before anybody asks for theirs.
    /// </summary>
    public void LetGo(string name)
    {
        if (towns.TryGetValue(name, out Town? town)) town.Forget();
    }

    /// <summary>The town in which somebody has asked for a place in addition (<see cref="Town.Ask"/>), or null when there is none.</summary>
    public Town? GuestIn(ActorId who)
    {
        foreach (Town town in towns.Values)
            if (town.GuestOf(who) is not null) return town;
        return null;
    }

    /// <summary>What a save needs: for each town only what differs. One where nothing has happened isn't in it.</summary>
    public IReadOnlyList<TownState> Read() => [.. towns.Values.OrderBy(town => town.Name, StringComparer.Ordinal).Select(town => town.Read()).OfType<TownState>()];

    /// <summary>Takes up a save, before anything is asked of a town.</summary>
    public void Restore(IEnumerable<TownState> saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (towns.Count > 0) throw new InvalidOperationException("Somebody has asked about a town already. Take up a save in new towns.");
        foreach (TownState state in saved) towns.Add(state.Name, new Town(this, state.Name, state));
    }

    /// <summary>Which place somebody has in which town.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        foreach (Town town in towns.Values)
            if (town.Of(of.Who) is Seat seat)
                of.Add(About.Where, $"has place {seat.Index + 1} for {seat.For} in {town.BuildingOf(seat.Building)?.Name ?? $"building {seat.Building}"}, {town}");
    }

    internal BodySize SizeOf(TownSpot spot) => spot.Size ?? OnFoot;
    internal bool IsReady(in Spot at) => ground?.IsReady(at) ?? true;
    internal Spot? Check(TownSpot spot, Func<Spot, bool> mayMoveTo) => ground is null ? spot.At : ground.Check(spot.Size is null ? spot with { Size = OnFoot } : spot, mayMoveTo);
    internal void GoesOn(Town town) => goOn.Add(town);
    internal void Waits(Town town, UpClose seen, int spot) => waiting.Enqueue((town, seen, spot));
}
