using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Towns;

/// <summary>
/// Who has which place in a town, worked out in one go from what it is given and nothing else. So a loaded game comes to the same, and until it is finished
/// everybody has what they had.
/// </summary>
internal sealed class Sharing
{
    /// <summary>To look at so many houses for the nearest takes as long as to ask one more person.</summary>
    private const int LookedForOne = 32;

    private readonly Town town;
    private readonly ITownRules rules;
    private readonly Func<TownPlan?> plan;
    private readonly Dictionary<(int Building, GoodFor For), Slots> places = [];
    private readonly Dictionary<GoodFor, List<Slots>> byUse = [];
    private bool located;

    // Where each goes, and who is next to be asked.
    private Slots?[]? to;
    private int next, looked;

    /// <param name="town">The town.</param>
    /// <param name="rules">Whom the game lets in where.</param>
    /// <param name="buildings">Its buildings, in the order of their numbers.</param>
    /// <param name="plan">Where they stand, or null as long as that isn't in. It is asked only when somebody wants the nearest.</param>
    /// <param name="less">What was found up close, if that is to count.</param>
    internal Sharing(Town town, ITownRules rules, IEnumerable<Building> buildings, Func<TownPlan?> plan, IReadOnlyDictionary<(int, GoodFor), Less>? less = null)
    {
        (this.town, this.rules, this.plan) = (town, rules, plan);
        foreach (Building building in buildings)
            foreach (RoomFor room in building.Rooms)
            {
                Slots place = new(building, room, less?.GetValueOrDefault((building.Number, room.For)));
                if (!places.TryAdd((building.Number, room.For), place)) throw new InvalidOperationException($"Building {building.Number} of '{town}' says twice for how many it is good for {room.For}.");
                if (!byUse.TryGetValue(room.For, out List<Slots>? those)) byUse.Add(room.For, those = []);
                those.Add(place);
            }
    }

    /// <summary>The places of those whose day it is.</summary>
    internal Dictionary<ActorId, Seat> Usual { get; } = [];

    internal int Free(int building, GoodFor what) => places.TryGetValue((building, what), out Slots? place) ? place.Free : 0;
    internal bool Take(in Seat seat) => places.TryGetValue((seat.Building, seat.For), out Slots? place) && place.Take(seat.Index);

    internal void Leave(in Seat seat)
    {
        if (places.TryGetValue((seat.Building, seat.For), out Slots? place)) place.Leave(seat.Index);
    }

    /// <summary>
    /// Gives everyone in turn the first on their list that is free. If it was shared out before with more room, whoever still comes to the same house keeps the place they had
    /// there, so that few have to move.
    /// </summary>
    /// <param name="seekers">Who wants one, in the order in which they are asked.</param>
    /// <param name="at">By which hour the game says who may go where.</param>
    /// <param name="before">How it was with more room.</param>
    /// <param name="left">How many may be asked now. When it is used up, it goes on where it was the next time.</param>
    /// <returns>Whether it is finished.</returns>
    internal bool Fill(Seeker[] seekers, double at, Sharing? before, ref int left)
    {
        to ??= new Slots?[seekers.Length];
        for (; next < seekers.Length; next++)
        {
            int i = next;
            if (left <= 0 || !Find(seekers[i].Who, seekers[i].Choices, at, out Slots? found)) return false;
            left -= 1 + looked / LookedForOne;
            looked = 0;
            if (found is null) continue;
            if (before is null) Usual.Add(seekers[i].Who, found.SeatOf(found.TakeFirst()));
            else (to[i], found.Promised) = (found, found.Promised + 1);
        }
        if (before is null) return true;

        Dictionary<Slots, List<Had>> shorter = [];
        for (int i = 0; i < seekers.Length; i++)
        {
            if (!before.Usual.TryGetValue(seekers[i].Who, out Seat had) || !places.TryGetValue((had.Building, had.For), out Slots? there)) continue;
            if (!there.IsShort) Keep(i, there, had.Index);
            else
            {
                if (!shorter.TryGetValue(there, out List<Had>? those)) shorter.Add(there, those = []);
                those.Add(new Had(i, had.Index, to[i] == there));
            }
        }
        foreach ((Slots there, List<Had> those) in shorter)
            foreach ((int index, int seeker) in there.MoveUp(those)) Keep(seeker, there, index);
        for (int i = 0; i < seekers.Length; i++)
            if (to[i] is Slots found)
            {
                found.Promised--;
                Usual.Add(seekers[i].Who, found.SeatOf(found.TakeFirst()));
            }
        return true;

        void Keep(int seeker, Slots there, int index)
        {
            if (to[seeker] != there) return;
            there.Promised--;
            if (!there.Take(index)) there.Promised++;
            else
            {
                Usual.Add(seekers[seeker].Who, there.SeatOf(index));
                to[seeker] = null;
            }
        }
    }

    /// <summary>Finds the first on a list where there is room. False when that can't be told yet, because the plan isn't in.</summary>
    internal bool Find(ActorId who, IReadOnlyList<Choice> choices, double at, out Slots? found)
    {
        found = null;
        for (int i = 0; i < choices.Count && found is null; i++)
        {
            Choice choice = choices[i];
            if (choice.In is not int only)
            {
                if (!Nearest(who, choice, at, out found)) return false;
            }
            else if (places.TryGetValue((only, choice.For), out Slots? place) && place.Free > 0 && rules.MayUse(who, town, place.Building, choice.For, at)) found = place;
        }
        return true;
    }

    private bool Nearest(ActorId who, in Choice choice, double at, out Slots? best)
    {
        best = null;
        if (!byUse.TryGetValue(choice.For, out List<Slots>? those)) return true;
        if (choice.Near is not null && !Locate()) return false;
        float least = float.PositiveInfinity;
        foreach (Slots one in those)
        {
            looked++;
            if (one.Free <= 0) continue;
            // What lies in the open is nowhere in particular, so it comes after every house.
            float far = choice.Near is not Vector3 near ? 0 : one.Middle is Vector3 middle ? Vector3.DistanceSquared(near, middle) : float.MaxValue;
            if (best is not null && far >= least || !rules.MayUse(who, town, one.Building, choice.For, at)) continue;
            (best, least) = (one, far);
            // Nobody comes before the first.
            if (choice.Near is null) break;
        }
        return true;
    }

    private bool Locate()
    {
        if (located) return true;
        if (plan() is not TownPlan where) return false;
        foreach (Slots place in places.Values) place.Middle = where.SiteOf(place.Building.Number)?.Middle;
        return located = true;
    }
}

/// <summary>Somebody who had a place in a house that turned out to have less room.</summary>
/// <param name="Seeker">Which of the seekers.</param>
/// <param name="Index">Which place they had.</param>
/// <param name="Stays">Whether there is still room for them in the house.</param>
internal readonly record struct Had(int Seeker, int Index, bool Stays);

/// <summary>The places for one thing in one building, and which are taken.</summary>
internal sealed class Slots
{
    private readonly List<int>? bad;
    private readonly int spots, said;
    private HashSet<int>? taken;
    // Nothing below this is free.
    private int from;

    internal Slots(Building building, RoomFor room, Less? less)
    {
        (Building, For, said, bad) = (building, room.For, room.Many, less?.Bad);
        (Many, spots) = (less?.Many(said) ?? said, less?.Within(said) ?? said);
    }

    internal Building Building { get; }
    internal GoodFor For { get; }
    internal Vector3? Middle { get; set; }
    internal int Many { get; }

    /// <summary>Whether a place that somebody had by the building's word alone may not be there.</summary>
    internal bool IsShort => spots < said || bad?.Count > 0;

    /// <summary>For how many more there is room. Somebody may be sure of a place before it is settled which.</summary>
    internal int Free => Many - (taken?.Count ?? 0) - Promised;
    internal int Promised { get; set; }

    internal Seat SeatOf(int index) => new(Building.Number, For, index);

    internal bool Take(int index)
    {
        if (Free <= 0 || index < 0 || index >= spots || bad?.Contains(index) == true) return false;
        return (taken ??= []).Add(index);
    }

    internal int TakeFirst()
    {
        while (!Take(from)) from++;
        return from++;
    }

    internal void Leave(int index)
    {
        if (taken?.Remove(index) == true) from = Math.Min(from, index);
    }

    /// <summary>
    /// Goes through the places that aren't there one after another, as they were found. Each time the last to come leaves if the house is too full, and whoever had that place
    /// takes one that is free. Nobody else changes theirs, however many are found.
    /// </summary>
    /// <param name="those">Who had a place here, in the order in which they were asked.</param>
    /// <returns>Who has which place now, by its index.</returns>
    internal Dictionary<int, int> MoveUp(List<Had> those)
    {
        Dictionary<int, int> has = [];
        for (int i = 0; i < those.Count; i++) has.Add(those[i].Index, i);
        HashSet<int> gone = [];
        int last = those.Count - 1;
        for (int index = spots; index < said; index++) Lose(index);
        foreach (int index in bad ?? []) Lose(index);
        foreach ((int index, int who) in has.ToArray())
            if (those[who].Stays) has[index] = those[who].Seeker;
            else has.Remove(index);
        return has;

        void Lose(int index)
        {
            gone.Add(index);
            int room = Math.Min(said, Math.Max(said, spots) - gone.Count) - (taken?.Count ?? 0);
            for (; has.Count > room && last >= 0; last--)
                if (!those[last].Stays)
                    foreach ((int its, int one) in has)
                        if (one == last)
                        {
                            has.Remove(its);
                            break;
                        }
            if (!has.Remove(index, out int who)) return;
            for (int free = 0; free < spots; free++)
                if (!has.ContainsKey(free) && !gone.Contains(free) && taken?.Contains(free) != true)
                {
                    has.Add(free, who);
                    return;
                }
        }
    }
}

/// <summary>What was found up close of one building's spots for one thing.</summary>
internal sealed class Less
{
    /// <summary>How many there are, or null when nobody has looked.</summary>
    internal int? Spots { get; set; }

    /// <summary>Which of them nobody can stand at, in the order in which that was found.</summary>
    internal List<int> Bad { get; init; } = [];

    /// <summary>Which of those are to be looked at again.</summary>
    internal HashSet<int> Again { get; init; } = [];

    internal int Many(int said) => Spots is int spots ? Math.Min(said, spots - Bad.Count) : said;

    /// <summary>
    /// How many of the spots are taken into account. Whoever named more than they said has some to spare for those that nobody can stand at, and only for those: a save has nothing of
    /// a house where all is well.
    /// </summary>
    internal int Within(int said) => Spots is not int spots ? said : Bad.Count > 0 ? spots : Math.Min(said, spots);
}
