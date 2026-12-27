using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Towns;

/// <summary>All the places of a town at one moment, and who has which. It only keeps count. What happens to them is up to <see cref="Seating"/>.</summary>
internal sealed class Seats(Seating seating)
{
    private readonly Dictionary<int, List<Slots>> buildings = [];
    private readonly Dictionary<GoodFor, List<Slots>> byUse = [];

    /// <summary>How the town is laid out, as far as what has happened up to now goes.</summary>
    internal Laying? Laying { get; private set; }

    /// <summary>The places of those whose day it is.</summary>
    internal Dictionary<ActorId, Seat> Usual { get; } = [];

    /// <summary>Those whose day it is and for whom nothing was free.</summary>
    internal HashSet<ActorId> Without { get; } = [];

    /// <summary>Those who came in addition, in the order in which they came.</summary>
    internal OrderedDictionary<ActorId, GuestEntry> Guests { get; } = [];

    /// <summary>How many houses were looked at to find the nearest, since somebody last asked.</summary>
    internal int Looked { get; set; }

    internal Slots? At(int building, GoodFor what) => buildings.TryGetValue(building, out List<Slots>? its) ? its.Find(one => one.For == what) : null;
    internal IReadOnlyList<Slots> Of(int building) => buildings.TryGetValue(building, out List<Slots>? its) ? its : [];
    internal bool Take(ActorId who, in Seat seat) => At(seat.Building, seat.For)?.Take(who, seat.Index) == true;
    internal void Leave(in Seat seat) => At(seat.Building, seat.For)?.Leave(seat.Index);

    /// <summary>The same buildings with nobody in them.</summary>
    internal Seats Empty()
    {
        Seats empty = new(seating) { Laying = Laying };
        foreach ((int building, List<Slots> its) in buildings) empty.buildings.Add(building, its.ConvertAll(static one => one.Empty()));
        foreach ((GoodFor what, List<Slots> those) in byUse) empty.byUse.Add(what, those.ConvertAll(one => empty.At(one.Building.Number, what)!));
        return empty;
    }

    /// <summary>The town is laid out otherwise from now on.</summary>
    internal void LayOut(Laying laying)
    {
        if (Laying == laying) return;
        Laying = laying;
        foreach ((int number, List<Slots> its) in buildings)
            foreach (Slots place in its) place.Elsewhere = laying.Elsewhere.GetValueOrDefault(number);
    }

    internal void Add(Slots place)
    {
        int number = place.Building.Number;
        if (!buildings.TryGetValue(number, out List<Slots>? its)) buildings.Add(number, its = []);
        its.Add(place);
        if (!byUse.TryGetValue(place.For, out List<Slots>? those)) byUse.Add(place.For, those = []);
        int after = those.Count;
        while (after > 0 && those[after - 1].Building.Number > number) after--;
        those.Insert(after, place);
    }

    internal void Remove(Slots place)
    {
        buildings[place.Building.Number].Remove(place);
        byUse[place.For].Remove(place);
    }

    /// <summary>Finds the first on a list where there is room. False when that can't be told yet, because the plan isn't in.</summary>
    /// <param name="who">For whom.</param>
    /// <param name="choices">Their list.</param>
    /// <param name="at">By which hour the game says whether they may.</param>
    /// <param name="before">Whether they come before those who have come in addition since this part of the day began, so that one of these makes room.</param>
    /// <param name="found">Where there is room, or null when there is none.</param>
    internal bool Find(ActorId who, IReadOnlyList<Choice> choices, double at, bool before, out Slots? found)
    {
        found = null;
        for (int i = 0; i < choices.Count && found is null; i++)
        {
            Choice choice = choices[i];
            if (choice.In is not int only)
            {
                if (!Nearest(who, choice, at, before, out found)) return false;
            }
            else if (At(only, choice.For) is Slots place && HasRoom(place, before) && seating.May(who, place.Building, choice.For, at)) found = place;
        }
        return true;
    }

    /// <summary>Whoever came last of those who came since this part of the day began, and has a place there.</summary>
    internal ActorId? LastToCome(Slots place)
    {
        (ActorId? last, int latest) = (null, -1);
        foreach ((int index, ActorId who) in place.Who)
            if (Guests.TryGetValue(who, out GuestEntry? guest) && !guest.Before && guest.Seat == place.SeatOf(index) && Guests.IndexOf(who) is int came && came > latest) (last, latest) = (who, came);
        return last;
    }

    private bool HasRoom(Slots place, bool before) => place.Free > 0 || before && LastToCome(place) is not null;

    private bool Nearest(ActorId who, in Choice choice, double at, bool before, out Slots? best)
    {
        best = null;
        if (!byUse.TryGetValue(choice.For, out List<Slots>? those) || those.Count == 0) return true;
        if (choice.Near is not null && !seating.IsPlanned) return false;
        float least = float.PositiveInfinity;
        foreach (Slots one in those)
        {
            Looked++;
            // What lies in the open is nowhere in particular, so it comes after every house.
            float far = choice.Near is not Vector3 near ? 0 : seating.MiddleOf(one, Laying!) is Vector3 middle ? Vector3.DistanceSquared(near, middle) : float.MaxValue;
            if (best is not null && far >= least || !HasRoom(one, before) || !seating.May(who, one.Building, choice.For, at)) continue;
            (best, least) = (one, far);
            // Nobody comes before the first.
            if (choice.Near is null) break;
        }
        return true;
    }
}
