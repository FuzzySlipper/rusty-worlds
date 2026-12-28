using Rusty.Engine.Mechanics;

namespace RustyWorlds.Containers;

/// <summary>How many of a kind came into the world on a day, and how many left it.</summary>
public readonly record struct Counted(long Day, ItemDefinitionId Item, ulong Came, ulong Went);

/// <summary>The same as a save has it, with the kind by its name.</summary>
public sealed record CountedState(long Day, string Item, ulong Came, ulong Went);

/// <summary>What a <see cref="Tally"/> has to save.</summary>
/// <param name="Before">The days that are too long ago to be kept one by one, all in one, by kind. Their day is the last of them.</param>
/// <param name="Days">The days since.</param>
public sealed record TallyState(IReadOnlyList<CountedState> Before, IReadOnlyList<CountedState> Days);

/// <summary>
/// Counts what comes into the world and what leaves it, by kind and day: what is found, baked, eaten or worn out. What only goes
/// from one to another isn't in it, and neither is loading, or putting somebody away who isn't here. So what there is now is what
/// there was when it began, and what came, less what went. If it isn't, something has doubled or vanished.
/// <para>It sees every <see cref="ContainerEdit"/>. What a game grants or consumes directly in the Engine's edit goes past it, as does
/// emptying something with <see cref="ContainerEdit.Empty"/> only to put it away: <see cref="ItemContainers.Retire"/> is for that.</para>
/// </summary>
/// <param name="today">The day it is now, by the game's own clock.</param>
/// <param name="keeps">How many days are kept one by one. Older ones are added up.</param>
public sealed class Tally(Func<long> today, int keeps = 30)
{
    private readonly Dictionary<ItemDefinitionId, (ulong Came, ulong Went)> before = [];
    private readonly SortedDictionary<long, Dictionary<ItemDefinitionId, (ulong Came, ulong Went)>> days = [];
    private long until = long.MinValue;

    /// <summary>Goes up with everything counted, so that a page knows when to look again.</summary>
    public long Changes { get; private set; }

    /// <summary>What has been counted day by day, the oldest first, and by kind within a day.</summary>
    public IReadOnlyList<Counted> Days => [.. days.SelectMany(day => In(day.Key, day.Value))];

    /// <summary>All that has come and gone since it began, by kind. Its day is the last on which anything did.</summary>
    public IReadOnlyList<Counted> All
    {
        get
        {
            Dictionary<ItemDefinitionId, (ulong Came, ulong Went)> all = new(before);
            foreach (Dictionary<ItemDefinitionId, (ulong Came, ulong Went)> day in days.Values)
                foreach ((ItemDefinitionId item, (ulong came, ulong went)) in day) Put(all, item, came, went);
            return [.. In(days.Count > 0 ? days.Keys.Last() : until, all)];
        }
    }

    public TallyState State => new(Saved(In(until, before)), Saved(Days));

    private static CountedState[] Saved(IEnumerable<Counted> all) => [.. all.Select(one => new CountedState(one.Day, one.Item.Value, one.Came, one.Went))];

    /// <summary>Starts over with what a save had.</summary>
    public void Restore(TallyState? state)
    {
        before.Clear();
        days.Clear();
        until = long.MinValue;
        Changes++;
        if (state is null) return;
        foreach (CountedState one in state.Before)
        {
            Put(before, ItemDefinitionId.Parse(one.Item), one.Came, one.Went);
            until = Math.Max(until, one.Day);
        }
        foreach (CountedState one in state.Days) Put(On(one.Day), ItemDefinitionId.Parse(one.Item), one.Came, one.Went);
    }

    /// <summary>Counts what one change to the containers added to the world or took from it, by kind.</summary>
    internal void Count(Dictionary<ItemDefinitionId, long> change)
    {
        Dictionary<ItemDefinitionId, (ulong Came, ulong Went)>? now = null;
        foreach ((ItemDefinitionId item, long many) in change)
            if (many != 0) Put(now ??= On(today()), item, many > 0 ? (ulong)many : 0, many < 0 ? (ulong)-many : 0);
        if (now is null) return;
        Changes++;
        while (days.Count > Math.Max(1, keeps))
        {
            (long first, Dictionary<ItemDefinitionId, (ulong Came, ulong Went)> oldest) = days.First();
            foreach ((ItemDefinitionId item, (ulong came, ulong went)) in oldest) Put(before, item, came, went);
            until = Math.Max(until, first);
            days.Remove(first);
        }
    }

    private Dictionary<ItemDefinitionId, (ulong Came, ulong Went)> On(long day)
    {
        if (!days.TryGetValue(day, out Dictionary<ItemDefinitionId, (ulong Came, ulong Went)>? its)) days.Add(day, its = []);
        return its;
    }

    private static void Put(Dictionary<ItemDefinitionId, (ulong Came, ulong Went)> into, ItemDefinitionId item, ulong came, ulong went)
    {
        (ulong had, ulong lost) = into.GetValueOrDefault(item);
        into[item] = (checked(had + came), checked(lost + went));
    }

    private static IEnumerable<Counted> In(long day, Dictionary<ItemDefinitionId, (ulong Came, ulong Went)> its) =>
        its.OrderBy(one => one.Key.Value, StringComparer.Ordinal).Select(one => new Counted(day, one.Key, one.Value.Came, one.Value.Went));
}
