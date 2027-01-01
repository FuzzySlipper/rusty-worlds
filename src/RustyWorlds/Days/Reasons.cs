using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Towns;

namespace RustyWorlds.Days;

/// <summary>
/// Where are they, what are they doing there, and until when? A game's list of reasons to be somewhere, and the one place that answers it. The first that applies wins. The order and the lines are
/// the game's, and a line may be added, left out or replaced.
/// <para><see cref="Now"/> only looks up. Places are handed out in two moments, and both are over before anybody asks: when a part of the day begins (<see cref="Begin"/>), and when something has
/// become of somebody (<see cref="Settle"/>).</para>
/// </summary>
/// <example><code>
/// Reasons reasons = new(towns, Reason.WhatBecame(ledger), Reason.WithSomebody(ledger), setOut.AsReason(), homeless, new Reason("their day", DayOf) { IsUsual = true });
/// reasons.Begin("village", people, clock.Now, day);
/// Being? being = reasons.Now(mara, clock.Now);
/// </code></example>
public sealed class Reasons : IExplains
{
    private readonly Towns.Towns towns;
    private readonly Reason[] lines;

    // For whom each town's places were shared out last, and whom the game has named there. It isn't saved: a loaded game says it again.
    private readonly SortedDictionary<string, (double Since, long Day, Dictionary<ActorId, Seeker> Seekers, HashSet<ActorId> People)> begun = new(StringComparer.Ordinal);

    /// <param name="towns">The game's towns.</param>
    /// <param name="lines">The list, with whatever comes before everything else at the top.</param>
    public Reasons(Towns.Towns towns, params IEnumerable<Reason> lines)
    {
        (this.towns, this.lines) = (towns, [.. lines]);
        if (this.lines.Select(line => line.Name).Distinct().Count() < this.lines.Length) throw new ArgumentException("Two reasons have one name.", nameof(lines));
    }

    /// <summary>The list, in its order.</summary>
    public IReadOnlyList<Reason> Lines => lines;

    /// <summary>Where somebody is and why, or null when nothing on the list applies to them. It hands out nothing and changes nothing.</summary>
    /// <param name="who">Who it is.</param>
    /// <param name="at">When. Which place they have is known for the present only: whoever goes home before the next part of the day begins has none yet.</param>
    public Being? Now(ActorId who, double at)
    {
        if (First(who, at, usual: false) is not var (line, stay)) return null;
        if (stay.InTown is not InTown wish) return new Being(line.Name, stay, null, false);
        Town town = towns[wish.Town];
        Seat? seat = line.IsUsual ? town.UsualOf(who) : town.GuestOf(who)?.Seat;
        // What they have for something else is no place for this.
        return new Being(line.Name, stay, seat is Seat its && Matches(wish.Choices, its) ? seat : null, town.Waits);
    }

    private static bool Matches(IReadOnlyList<Choice> choices, in Seat seat)
    {
        for (int i = 0; i < choices.Count; i++)
        {
            Choice choice = choices[i];
            if (choice.For == seat.For && (choice.In is null || choice.In == seat.Building)) return true;
        }
        return false;
    }

    /// <summary>What their day has for them, whether or not something else calls them away from it.</summary>
    public Stay? Usual(ActorId who, double at) => First(who, at, usual: true)?.Stay;

    /// <summary>
    /// A part of the day begins in a town, or the weather turns. First everybody gives up what they had asked for and don't need any more, in whichever town. Then its places are shared out for
    /// everybody's usual day, and after that whoever has been called away and wants a place for that asks for one, also if there was none for them before. If a part begins in several towns at one
    /// moment, say them always in the same order.
    /// </summary>
    /// <param name="town">The town.</param>
    /// <param name="people">Everybody whose day may bring them there. Whoever has been called away is counted, and the dead are left out.</param>
    /// <param name="since">The moment at which it begins.</param>
    /// <param name="day">Which day it is. Who comes first is another every day.</param>
    /// <returns>Whether it counts already (<see cref="Town.Share"/>).</returns>
    public bool Begin(string town, IEnumerable<ActorId> people, double since, long day)
    {
        ArgumentNullException.ThrowIfNull(people);
        HashSet<ActorId> all = [.. people];
        Commit(since, all);
        foreach (ActorId who in Everybody.Union(all).Order()) GivesUp(who, AwayTo(who, since));
        Resume(town, all, since, day);
        SettleAll(since);
        return !towns[town].Waits;
    }

    /// <summary>After loading: the part of the day that has begun goes on, with the same people as in <see cref="Begin"/>. Nobody asks for anything anew. Say it for each town before anything else.</summary>
    /// <inheritdoc cref="Begin"/>
    public bool Resume(string town, IEnumerable<ActorId> people, double since, long day)
    {
        ArgumentNullException.ThrowIfNull(people);
        HashSet<ActorId> all = [.. people];
        Dictionary<ActorId, Seeker> seekers = [];
        foreach (ActorId who in all)
            if (SeekerOf(who, town, since, day) is Seeker its) seekers.Add(who, its);
        begun[town] = (since, day, seekers, all);
        return towns[town].Share(since, seekers.Values);
    }

    /// <summary>
    /// Something has become of somebody, or is over: they have set out, their house is gone or stands again, they are back, or dead. First everybody gives up what they had asked for and don't need any
    /// more, and then whoever needs a place for it asks. If something has become free, those who had asked in vain ask as well. Whoever has what they need keeps it.
    /// </summary>
    /// <param name="at">When.</param>
    /// <param name="who">All of whom it is true at that moment, in one go: two who want one bed get it by their turn and their number, and not by whom the game names first.</param>
    public void Settle(double at, params IEnumerable<ActorId> who)
    {
        SortedSet<ActorId> these = [.. who];
        Commit(at, these);
        bool free = Rename(these);
        List<(InTown Wish, ActorId Who)> asks = [];
        foreach (ActorId one in these)
        {
            InTown? wish = AwayTo(one, at);
            free |= GivesUp(one, wish);
            if (wish is not null && towns.GuestIn(one) is null) asks.Add((wish, one));
        }
        if (free)
            foreach (ActorId one in Everybody.Distinct())
                if (!these.Contains(one) && AwayTo(one, at) is InTown wish && towns.GuestIn(one) is null) asks.Add((wish, one));
        foreach ((InTown wish, ActorId one) in asks.OrderBy(ask => ask.Wish.Turn).ThenBy(ask => ask.Who)) towns[wish.Town].Ask(one, wish.Choices, at);
    }

    /// <summary>The same for everybody in all the towns. Say it when a town has changed: a house burns or stands again, or an inn has more beds (<see cref="Town.Say"/>).</summary>
    public void SettleAll(double at) => Settle(at, Everybody);

    /// <summary>Which reason has them where they are, and which others would, each with when it ends.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        bool first = true;
        foreach (Reason line in lines)
        {
            if (line.Asks(of.Who, of.Now) is not Stay stay || stay.Until.Over(of.Now)) continue;
            string until = $"until {string.Join(" or ", new[] { stay.Until.With, stay.Until.At is double at ? of.Time(at) : null }.OfType<string>())}";
            if (first) of.Add(About.Does, stay.Does);
            of.Add(About.Why, first ? $"{line.Name}, {until}" : $"otherwise {line.Name}: {stay.Does}, {until}");
            first = false;
        }
    }

    /// <summary>All whom the game has named, some of them more than once.</summary>
    private IEnumerable<ActorId> Everybody => begun.Values.SelectMany(town => town.People);

    /// <summary>Whether somebody gives up what they had asked for, because they want something else now or nothing.</summary>
    private bool GivesUp(ActorId who, InTown? wish)
    {
        if (towns.GuestIn(who) is not Town town || town.Name == wish?.Town && town.GuestOf(who)!.Choices.SequenceEqual(wish.Choices)) return false;
        town.GiveUp(who);
        return true;
    }

    /// <summary>Where they want a place for whatever calls them away, or null when nothing does.</summary>
    private InTown? AwayTo(ActorId who, double at) => First(who, at, usual: false) is { Line.IsUsual: false } now ? now.Stay.InTown : null;

    private Seeker? SeekerOf(ActorId who, string town, double since, long day) => Usual(who, since)?.InTown is InTown wish && wish.Town == town && First(who, since, usual: false)?.Stay.KeepsPlace != false
        ? new Seeker(who, wish.Choices, wish.Turn, Seeker.DrawOf(who, day)) : null;

    /// <summary>Whoever has died, or lives again, is left out or counted from now on, as they are when the game is loaded.</summary>
    private bool Rename(SortedSet<ActorId> these)
    {
        bool any = false;
        foreach ((string town, (double since, long day, Dictionary<ActorId, Seeker> seekers, HashSet<ActorId> people)) in begun)
        {
            bool differs = false;
            foreach (ActorId who in these)
                if (people.Contains(who) && SeekerOf(who, town, since, day) is var its && its is null == seekers.ContainsKey(who))
                {
                    differs = true;
                    if (its is Seeker again) seekers.Add(who, again);
                    else seekers.Remove(who);
                }
            if (differs) towns[town].Share(since, seekers.Values);
            any |= differs;
        }
        return any;
    }

    private void Commit(double at, IEnumerable<ActorId> people)
    {
        for (int i = 0; i < lines.Length; i++) lines[i].OnSettle?.Invoke(at, people);
    }

    private (Reason Line, Stay Stay)? First(ActorId who, double at, bool usual)
    {
        foreach (Reason line in lines)
        {
            if (usual && !line.IsUsual || line.Asks(who, at) is not Stay stay) continue;
            if (stay.Until is { At: null, With: null }) throw new InvalidOperationException($"'{line.Name}' doesn't say when it is over for {who}.");
            // When its cause is gone, it ends too.
            if (!stay.Until.Over(at)) return (line, stay);
        }
        return null;
    }
}
