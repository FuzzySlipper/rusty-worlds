using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Towns;

/// <summary>
/// Who has which place in a town. When a part of the day begins all are shared out from the start. After that each thing that happens moves only those whom it touches: somebody asks for a place or
/// gives theirs up, or a building isn't as it was.
/// <para>What happens is dealt with in its order. If one thing has to wait, because the plan isn't in, everything after it waits too. So it comes out as if the plan had been there.</para>
/// </summary>
internal sealed class Seating(Town town, Towns all)
{
    /// <summary>To look at so many houses for the nearest takes as long as to ask one more person.</summary>
    private const int LookedForOne = 32;

    private readonly List<Happening> queue = [];

    // How it is now. Its buildings are only there once somebody has asked.
    private Seats now = null!;
    private bool laid;

    // Those whose day it is, in the order in which they were asked, and when this part of it began. There are none until the places are shared out, also after loading.
    private Seeker[]? seekers;
    private Dictionary<ActorId, int> turns = [];
    private double began;

    // The same for what was said last, which may be waiting.
    private double? since;

    // Whether anything has happened since the places were shared out, and what a save says of it.
    private bool touched;
    private IReadOnlyList<PlacedEntry> placed = [];

    // Who has to be told that their place has changed, and which one they had when they were told last.
    private readonly Queue<ActorId> untold = [];
    private readonly Dictionary<ActorId, Seat?> toldOf = [];
    private readonly HashSet<ActorId> hears = [];
    private bool tellShared, asking;

    internal void Restore(TownState? saved)
    {
        now = new Seats(this);
        if (saved is null) return;
        foreach (GuestEntry guest in saved.Guests) now.Guests.Add(guest.Who, guest);
        (placed, since) = (saved.Placed, saved.Since);
        Owe(saved.Guests);
    }

    internal bool IsPlanned => town.IsPlanned;

    /// <summary>Where a building is. The plan has to be in.</summary>
    internal Vector3? MiddleOf(Slots place)
    {
        if (place.Located.Layout != town.Layout) place.Located = (town.Layout, town.MiddleOf(place.Building.Number));
        return place.Located.Middle;
    }

    /// <summary>Whether somebody was loaded who had asked for a place and waits for it, and nobody will share anything out here. It goes on by itself.</summary>
    internal bool Owes { get; private set; }

    private void Owe(IReadOnlyList<GuestEntry> guests)
    {
        Owes = since is null && guests.Any(guest => guest.Seat is null);
        if (Owes) all.GoesOn(town);
    }

    /// <summary>When the part of the day began for which the places were shared out last.</summary>
    internal double? Since => since;

    /// <summary>Whether something waits.</summary>
    internal bool Waits => queue.Count > 0;

    /// <summary>Whether it waits for the plan, and not only for the next step.</summary>
    internal bool NeedsPlan { get; private set; }

    internal IEnumerable<ActorId> Without => (seekers ?? []).Where(one => Of(one.Who) is null).Select(one => one.Who);

    /// <summary>Somebody's place: the one they asked for, and otherwise the one of their usual day.</summary>
    internal Seat? Of(ActorId who) => OfGuest(who) ?? OfUsual(who);

    internal Seat? OfGuest(ActorId who) => now.Guests.TryGetValue(who, out GuestEntry? guest) && guest.Seat is Seat seat && (!Waits || !queue.Exists(one => one.Drops(who)) && IsThere(seat)) ? seat : null;
    internal Seat? OfUsual(ActorId who) => now.Usual.TryGetValue(who, out Seat seat) && (!Waits || IsThere(seat)) ? seat : null;

    /// <summary>Whether a place is still there after all that waits.</summary>
    private bool IsThere(Seat seat)
    {
        for (int i = queue.Count - 1; i >= 0; i--)
            if (queue[i] is Changing change && change.Of(seat.Building) is Changed building) return building.Rooms.Any(room => room.For == seat.For && room.IsThere(seat.Index));
        return now.At(seat.Building, seat.For)?.IsThere(seat.Index) == true;
    }

    /// <summary>What somebody has asked for in addition, also while that waits.</summary>
    internal GuestEntry? GuestOf(ActorId who)
    {
        for (int i = queue.Count - 1; i >= 0; i--)
            if (queue[i].Drops(who)) return (queue[i] as Asking)?.Entry;
        return now.Guests.GetValueOrDefault(who);
    }

    internal int? Free(int building, GoodFor what)
    {
        Ready();
        return Waits ? null : Math.Max(0, now.At(building, what)?.Free ?? 0);
    }

    internal Building? NearestFree(ActorId who, in Choice choice, double at)
    {
        Ready();
        return !Waits && now.Find(who, [choice], at, before: false, out Slots? found) ? found?.Building : null;
    }

    internal bool Share(double at, Seeker[] everyone)
    {
        Ready();
        bool begins = at != since;
        if (queue.Count > 0 && queue[^1] is Sharing last)
        {
            // Nothing has happened since that hung on it.
            begins |= last.Begins;
            queue.RemoveAt(queue.Count - 1);
        }
        since = at;
        return Push(new Sharing(this, everyone, at, begins), all.AskedAtOnce);
    }

    internal void Ask(ActorId who, IReadOnlyList<Choice> choices, double at)
    {
        Ready();
        if (!Push(new Asking(this, new GuestEntry(who, null, at, choices, false)))) hears.Add(who);
    }

    internal void GiveUp(ActorId who)
    {
        Guard();
        if (GuestOf(who) is null) return;
        Ready();
        Push(new Leaving(this, who));
    }

    /// <summary>A building isn't as it was. Nobody has to be told of anything if nobody has asked for places yet.</summary>
    internal void Change(IReadOnlyCollection<Changed> buildings)
    {
        if (!laid) return;
        foreach (Changed one in buildings)
            foreach (Slots place in now.Of(one.Number))
                foreach (ActorId who in place.Who.Values.Order()) Note(who);
        Push(new Changing(this, buildings));
    }

    /// <summary>Goes on where it had to wait.</summary>
    internal void GoOn(ref int left)
    {
        if (!laid && Owes) Ready();
        if (queue.Count > 0 && left > 0 && (!NeedsPlan || IsPlanned)) Run(ref left);
    }

    /// <summary>Throws when the game asks from within its own answer.</summary>
    internal void Guard()
    {
        if (asking) throw new InvalidOperationException($"'{town}' is just asking who may go where ({nameof(ITownRules.MayUse)}). Only what doesn't share out places can be asked from there.");
    }

    internal bool May(ActorId who, Building building, GoodFor what, double at)
    {
        asking = true;
        try
        {
            return all.Rules.MayUse(who, town, building, what, at);
        }
        finally
        {
            asking = false;
        }
    }

    /// <summary>
    /// Tells everybody whose place isn't the one they were told of last. Whoever is told may say or ask something, and then the others hear only where they are in the end.
    /// </summary>
    internal void Tell()
    {
        if (tellShared)
        {
            tellShared = false;
            all.Rules.Shared(town);
        }
        while (untold.TryDequeue(out ActorId who)) Tell(who);
    }

    private void Tell(ActorId who)
    {
        if (!toldOf.Remove(who, out Seat? was)) return;
        Seat? has = Of(who);
        bool hasWaited = hears.Contains(who) && !queue.Exists(one => one.Drops(who)) && hears.Remove(who);
        if (has != was || hasWaited) all.Rules.Moved(who, town, was, has);
    }

    /// <summary>Lets go of all that can be worked out again.</summary>
    internal void Forget()
    {
        Guard();
        (IReadOnlyList<GuestEntry> guests, placed) = (ReadGuests(), ReadPlaced());
        now = new Seats(this);
        foreach (GuestEntry guest in guests) now.Guests.Add(guest.Who, guest);
        queue.Clear();
        untold.Clear();
        toldOf.Clear();
        hears.Clear();
        (laid, seekers, turns, touched, tellShared, NeedsPlan) = (false, null, [], false, false, false);
        Owe(guests);
    }

    /// <summary>Those who came in addition. Whatever still waits is taken as it will be: whoever has asked has no place yet, and whoever has given theirs up isn't there.</summary>
    internal IReadOnlyList<GuestEntry> ReadGuests()
    {
        int begins = queue.FindLastIndex(one => one is Sharing { Begins: true });
        List<GuestEntry> guests = [.. now.Guests.Values.Where(guest => !queue.Exists(one => one.Drops(guest.Who))).Select(guest => begins >= 0 && guest.Seat is not null ? guest with { Before = true } : guest)];
        for (int i = 0; i < queue.Count; i++)
            if (queue[i] is Asking ask && !queue.Skip(i + 1).Any(one => one.Drops(ask.Entry.Who))) guests.Add(ask.Entry);
        return guests;
    }

    /// <summary>
    /// Those who aren't where they would be if everything were shared out from the start now. In most towns there are none. While something waits that can't be worked out, and it is everybody.
    /// </summary>
    internal IReadOnlyList<PlacedEntry> ReadPlaced()
    {
        if (queue.FindLast(one => one is Sharing) is Sharing { Begins: var begins } && (begins || seekers is null)) return begins ? [] : placed;
        if (seekers is null) return placed;
        if (!touched && !Waits) return [];
        Seats? fresh = Waits ? null : now.Empty();
        (int next, int left) = (0, int.MaxValue);
        if (fresh is not null)
        {
            Bring(fresh, now.Guests.Values, [], begins: false);
            if (!Fill(fresh, seekers, began, ref next, ref left)) fresh = null;
        }
        List<PlacedEntry> all = [];
        foreach (Seeker one in seekers)
        {
            Seat? seat = OfUsual(one.Who);
            if (fresh is not null && seat == (fresh.Usual.TryGetValue(one.Who, out Seat its) ? its : null)) continue;
            all.Add(new PlacedEntry(one.Who, seat, seat is null && !now.Without.Contains(one.Who)));
        }
        return all;
    }

    /// <summary>Has the buildings there, if nobody has asked yet.</summary>
    private void Ready()
    {
        Guard();
        if (laid) return;
        (laid, Owes) = (true, false);
        foreach (Changed one in town.AllAsTheyAre())
            foreach (Room room in one.Rooms) now.Add(new Slots(one.Building!, room));
        List<Asker> lost = [];
        Seats empty = now.Empty();
        // Who has just been loaded sits where the save has them. If that isn't there, it is seen to when the places are shared out, or now if they never were.
        Bring(empty, now.Guests.Values, lost, begins: false);
        now = empty;
        foreach (Asker one in lost) hears.Add(one.Who);
        if (since is null && lost.Count > 0) Push(new Changing(this, []) { Rest = lost });
    }

    private bool Push(Happening one, int left = int.MaxValue)
    {
        // Whatever only waits for the next step is dealt with first, so that this finds everything as it will be.
        int whole = int.MaxValue;
        if (queue.Count > 0) GoOn(ref whole);
        queue.Add(one);
        return queue.Count == 1 && Run(ref left);
    }

    private bool Run(ref int left)
    {
        NeedsPlan = false;
        while (queue.Count > 0)
        {
            if (!queue[0].Do(ref left))
            {
                NeedsPlan = left > 0;
                all.GoesOn(town);
                return false;
            }
            queue.RemoveAt(0);
        }
        return true;
    }

    /// <summary>Remembers where somebody is before that changes, so that they can be told.</summary>
    private void Note(ActorId who)
    {
        if (toldOf.TryAdd(who, Of(who))) untold.Enqueue(who);
    }

    /// <summary>Puts those who came in addition where they have their place, and says who has none there any more.</summary>
    private static void Bring(Seats into, IEnumerable<GuestEntry> guests, List<Asker> lost, bool begins)
    {
        foreach (GuestEntry guest in guests)
        {
            GuestEntry one = begins ? guest with { Before = guest.Seat is not null } : guest;
            into.Guests.Add(one.Who, one);
            if (one.Seat is not Seat seat || !into.Take(one.Who, seat)) lost.Add(new Asker(one.Before ? 0 : 2, into.Guests.Count, one.Who));
        }
    }

    /// <summary>Gives everyone in turn the first on their list that is free.</summary>
    private static bool Fill(Seats into, Seeker[] everyone, double at, ref int next, ref int left)
    {
        for (; next < everyone.Length; next++)
        {
            Seeker one = everyone[next];
            if (left <= 0 || !into.Find(one.Who, one.Choices, at, before: false, out Slots? found)) return false;
            left -= 1 + into.Looked / LookedForOne;
            into.Looked = 0;
            if (found is null) into.Without.Add(one.Who);
            else into.Usual.Add(one.Who, found.TakeFirst(one.Who));
        }
        return true;
    }

    /// <summary>
    /// Has those ask again who have lost their place: first those who came in addition before this part of the day began, then those whose day it is, and then those who came since. They get what is
    /// free. Only one of the last has to make room for the others, and asks again too.
    /// </summary>
    private bool AskAgain(Seats into, List<Asker> rest, Seeker[] everyone, double at, bool tells)
    {
        while (rest.Count > 0)
        {
            Asker one = rest[0];
            GuestEntry? guest = one.Class == 1 ? null : into.Guests[one.Who];
            if (!into.Find(one.Who, guest?.Choices ?? everyone[one.Turn].Choices, Math.Max(at, guest?.At ?? at), one.Class < 2, out Slots? found)) return false;
            rest.RemoveAt(0);
            if (tells) Note(one.Who);
            if (found is null)
            {
                if (guest is null) into.Without.Add(one.Who);
                else into.Guests.Remove(one.Who);
                continue;
            }
            if (found.Free <= 0)
            {
                ActorId last = into.LastToCome(found)!.Value;
                if (tells) Note(last);
                into.Leave(into.Guests[last].Seat!.Value);
                into.Guests[last] = into.Guests[last] with { Seat = null };
                rest.Add(new Asker(2, into.Guests.IndexOf(last), last));
                rest.Sort();
            }
            Seat seat = found.TakeFirst(one.Who);
            if (guest is null) into.Usual[one.Who] = seat;
            else into.Guests[one.Who] = guest with { Seat = seat };
        }
        return true;
    }

    /// <summary>Somebody who needs a place.</summary>
    /// <param name="Class">0 for one who came in addition before this part of the day began, 1 for one whose day it is, and 2 for one who came since.</param>
    /// <param name="Turn">Who comes first among those.</param>
    /// <param name="Who">Who it is.</param>
    private readonly record struct Asker(int Class, int Turn, ActorId Who) : IComparable<Asker>
    {
        public int CompareTo(Asker other) => Class != other.Class ? Class.CompareTo(other.Class) : Turn != other.Turn ? Turn.CompareTo(other.Turn) : Who.CompareTo(other.Who);
    }

    /// <summary>Something that happens to the places.</summary>
    private abstract class Happening
    {
        /// <summary>Lets it happen. False when it has to wait. Then it goes on where it was the next time.</summary>
        /// <param name="left">How many may still be asked now.</param>
        internal abstract bool Do(ref int left);

        /// <summary>Whether somebody has given up what they had asked for by this.</summary>
        internal virtual bool Drops(ActorId who) => false;
    }

    /// <summary>A part of the day begins, or everybody is named again in the middle of it, such as after loading.</summary>
    private sealed class Sharing(Seating on, Seeker[] everyone, double at, bool begins) : Happening
    {
        private readonly List<Asker> rest = [];
        private readonly Dictionary<ActorId, int> turns = [];
        private Seats? next;
        private int asked;
        private bool filled;

        internal bool Begins => begins;

        internal override bool Do(ref int left)
        {
            if (next is null)
            {
                next = on.now.Empty();
                Bring(next, on.now.Guests.Values, rest, begins);
                for (int i = 0; i < everyone.Length; i++) turns.Add(everyone[i].Who, i);
                // In a large town that was enough for one step.
                if (everyone.Length > left) left = 0;
            }
            if (!filled)
            {
                if (!Fill(next, everyone, at, ref asked, ref left)) return false;
                filled = true;
                if (!begins) PutBack(next);
                rest.Sort();
            }
            if (!on.AskAgain(next, rest, everyone, at, tells: false)) return false;

            foreach (ActorId who in on.now.Guests.Keys) on.Note(who);
            // Where the day has somebody when a part of it begins is for the game to ask.
            if (!begins && on.seekers is not null)
            {
                foreach (ActorId who in on.now.Usual.Keys) on.Note(who);
                foreach (ActorId who in next.Usual.Keys) on.Note(who);
            }
            on.touched = !begins && (on.touched || on.placed.Count > 0);
            (on.now, on.seekers, on.turns, on.began, on.placed, on.tellShared) = (next, everyone, turns, at, [], true);
            return true;
        }

        /// <summary>Everybody has the place that they had in this part of the day already.</summary>
        private void PutBack(Seats next)
        {
            IReadOnlyList<PlacedEntry> had = on.seekers is null ? on.placed
                : [.. on.seekers.Select(one => new PlacedEntry(one.Who, on.now.Usual.TryGetValue(one.Who, out Seat seat) ? seat : null, false))];
            List<PlacedEntry> here = [.. had.Where(one => turns.ContainsKey(one.Who))];
            // Whoever is named for the first time takes nobody's place.
            if (on.seekers is not null) here.AddRange(everyone.Where(one => !on.turns.ContainsKey(one.Who)).Select(one => new PlacedEntry(one.Who, null, true)));
            foreach (PlacedEntry one in here)
            {
                if (next.Usual.Remove(one.Who, out Seat fresh)) next.Leave(fresh);
                next.Without.Remove(one.Who);
            }
            foreach (PlacedEntry one in here)
                if (one.Seat is Seat seat && next.Take(one.Who, seat)) next.Usual.Add(one.Who, seat);
                else if (one.Seat is null && !one.Asks) next.Without.Add(one.Who);
                else rest.Add(new Asker(1, turns[one.Who], one.Who));
        }
    }

    /// <summary>Somebody asks for a place in addition. If they had one, that is free first.</summary>
    private sealed class Asking(Seating on, GuestEntry entry) : Happening
    {
        internal GuestEntry Entry => entry;
        internal override bool Drops(ActorId who) => who == entry.Who;

        internal override bool Do(ref int left)
        {
            if (on.now.Guests.TryGetValue(entry.Who, out GuestEntry? before) && before.Seat is Seat had) on.now.Leave(had);
            on.now.Guests.Remove(entry.Who);
            on.touched = true;
            if (!on.now.Find(entry.Who, entry.Choices, entry.At, before: false, out Slots? found)) return false;
            if (on.hears.Contains(entry.Who)) on.Note(entry.Who);
            if (found is not null) on.now.Guests.Add(entry.Who, entry with { Seat = found.TakeFirst(entry.Who) });
            return true;
        }
    }

    /// <summary>Somebody who came in addition gives their place up. Nobody moves up into it before the next part of the day.</summary>
    private sealed class Leaving(Seating on, ActorId who) : Happening
    {
        internal override bool Drops(ActorId other) => other == who;

        internal override bool Do(ref int left)
        {
            if (on.now.Guests.Remove(who, out GuestEntry? guest) && guest.Seat is Seat had) on.now.Leave(had);
            on.touched = true;
            on.hears.Remove(who);
            return true;
        }
    }

    /// <summary>Buildings aren't as they were, or something else was found in them.</summary>
    private sealed class Changing(Seating on, IReadOnlyCollection<Changed> buildings) : Happening
    {
        /// <summary>Those who have lost their place, once that is known.</summary>
        internal List<Asker>? Rest { get; set; }

        internal Changed? Of(int building) => buildings.FirstOrDefault(one => one.Number == building);

        internal override bool Do(ref int left)
        {
            if (Rest is null)
            {
                Rest = [];
                bool more = false;
                foreach (Changed one in buildings) Change(one, Rest, ref more);
                if (more)
                {
                    // There is more room than there was, so whoever has none asks again.
                    foreach (ActorId who in on.now.Without) Rest.Add(new Asker(1, on.turns[who], who));
                    on.now.Without.Clear();
                }
                Rest.Sort();
                on.touched = true;
            }
            return on.AskAgain(on.now, Rest, on.seekers ?? [], on.seekers is null ? double.NegativeInfinity : on.began, tells: true);
        }

        /// <summary>
        /// The last to come leave if the house is too full, and whoever had a place that isn't there takes one that is free. Nobody else changes theirs.
        /// </summary>
        private void Change(Changed one, List<Asker> lost, ref bool more)
        {
            Seats now = on.now;
            foreach (Room room in one.Rooms)
                if (now.At(one.Number, room.For) is not Slots place)
                {
                    now.Add(new Slots(one.Building!, room));
                    more |= room.Many > 0;
                }
                else
                {
                    more |= room.Many > place.Many;
                    place.Becomes(one.Building!, room);
                }
            foreach (Slots place in now.Of(one.Number).ToArray())
            {
                bool stands = one.Rooms.Any(room => room.For == place.For);
                List<(Asker Who, int Index)> all = [.. place.Who.Select(its => (AskerOf(its.Value, place.SeatOf(its.Key)), its.Key))];
                all.Sort(static (one, other) => one.Item1.CompareTo(other.Item1));
                int stay = 0;
                List<Asker> move = [];
                foreach ((Asker who, int index) in all)
                {
                    bool may = stands && stay < place.Many && (!one.IsAnew || on.May(who.Who, place.Building, place.For, HourOf(who)));
                    if (may) stay++;
                    if (may && place.IsThere(index)) continue;
                    on.Note(who.Who);
                    place.Leave(index);
                    if (may) move.Add(who);
                    else
                    {
                        lost.Add(who);
                        if (who.Class == 1) now.Usual.Remove(who.Who);
                        else now.Guests[who.Who] = now.Guests[who.Who] with { Seat = null };
                    }
                }
                foreach (Asker who in move)
                {
                    Seat seat = place.TakeFirst(who.Who);
                    if (who.Class == 1) now.Usual[who.Who] = seat;
                    else now.Guests[who.Who] = now.Guests[who.Who] with { Seat = seat };
                }
                if (!stands) now.Remove(place);
            }
        }

        private Asker AskerOf(ActorId who, Seat seat) => on.now.Guests.TryGetValue(who, out GuestEntry? guest) && guest.Seat == seat ? new(guest.Before ? 0 : 2, on.now.Guests.IndexOf(who), who) : new(1, on.turns[who], who);
        private double HourOf(Asker who) => who.Class == 1 ? on.began : Math.Max(on.now.Guests[who.Who].At, on.seekers is null ? double.NegativeInfinity : on.began);
    }
}

/// <summary>How a building is now, as far as its places go.</summary>
/// <param name="Number">Which one.</param>
/// <param name="Building">What it is now, or null when it is gone.</param>
/// <param name="Rooms">What it is good for, and for how many. There are none when it is gone.</param>
/// <param name="IsAnew">Whether the game has said something of it, and not only looked. Then it is asked again who may be there.</param>
internal sealed record Changed(int Number, Building? Building, IReadOnlyList<Room> Rooms, bool IsAnew);
