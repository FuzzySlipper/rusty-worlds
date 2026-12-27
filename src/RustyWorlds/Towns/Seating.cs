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
    private bool tellShared;

    // Whether this was loaded, or let go of, in the middle of a part of the day, and nobody has named those whose day it is. Everything waits until somebody has.
    private bool unnamed;

    // Whether something is just being worked out, and the game must not begin anything else from within its own answer.
    private bool busy;

    internal void Restore(TownState? saved)
    {
        now = new Seats(this);
        if (saved is null) return;
        foreach (GuestEntry guest in saved.Guests) now.Guests.Add(guest.Who, guest);
        (placed, since, unnamed) = (saved.Placed, saved.Since, saved.Since is not null);
        Owe(saved.Guests);
    }

    internal bool IsPlanned => town.IsPlanned;

    /// <summary>Where a building is. The plan has to be in.</summary>
    /// <param name="place">Its places.</param>
    /// <param name="laying">How the town is laid out for whoever asks.</param>
    internal Vector3? MiddleOf(Slots place, Laying laying)
    {
        // Of a town that was made anew before anybody saw its plan there is only the new one.
        object by = place.Elsewhere ?? (object)(laying.Plan ?? town.Laying.Plan)!;
        if (place.Located.By != by) place.Located = (by, (by is Standing elsewhere ? town.Find(elsewhere) : ((TownPlan)by).SiteOf(place.Building.Number))?.Middle);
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

    internal Seat? OfGuest(ActorId who) => now.Guests.TryGetValue(who, out GuestEntry? guest) && guest.Seat is Seat seat && (!Waits || !IsDropped(who) && IsThere(seat)) ? seat : null;
    internal Seat? OfUsual(ActorId who) => now.Usual.TryGetValue(who, out Seat seat) && (!Waits || IsThere(seat)) ? seat : null;

    /// <summary>Whether somebody gives up what they had asked for by something that waits.</summary>
    private bool IsDropped(ActorId who)
    {
        foreach (Happening one in queue)
            if (one.Drops(who)) return true;
        return false;
    }

    /// <summary>Whether a place is still there after all that waits.</summary>
    private bool IsThere(Seat seat)
    {
        for (int i = queue.Count - 1; i >= 0; i--)
            if (queue[i] is Changing change && change.Of(seat.Building) is Changed building) return building.IsThere(seat);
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
        Ready(runs: false);
        bool begins = at != since;
        since = at;
        Sharing? last = queue.FindLast(one => one is Sharing) as Sharing;
        if (last is not null && !begins && last.IsFor(everyone))
        {
            // It is said again and again until it counts.
            int left = all.AskedAtOnce;
            return Run(ref left, last);
        }
        // The next part of the day has begun, and nobody will see how this one was.
        if (last is { Begins: true } && begins && queue[^1] == last) queue.RemoveAt(queue.Count - 1);
        Sharing next = new(this, everyone, at, begins);
        if (!unnamed) return Push(next, all.AskedAtOnce);
        unnamed = false;
        if (begins)
        {
            // Nobody will name those of the last part any more. Whoever came in addition goes on without them.
            List<Asker> rest = [.. now.Guests.Values.Where(guest => guest.Seat is null).Select(guest => new Asker(guest.Before ? 0 : 2, now.Guests.IndexOf(guest.Who), guest.Who)).Order()];
            queue.Insert(0, new Changing(this, [], town.Laying) { Rest = rest, IsDone = true });
            return Push(next, all.AskedAtOnce);
        }
        // They were there before all that has been said since.
        queue.Insert(0, next);
        int most = all.AskedAtOnce;
        return Run(ref most, next);
    }

    internal void Ask(ActorId who, IReadOnlyList<Choice> choices, double at)
    {
        Ready(runs: false);
        Push(new Asking(this, new GuestEntry(who, null, at, choices, false)));
    }

    internal void GiveUp(ActorId who)
    {
        Guard();
        if (GuestOf(who) is null) return;
        Ready(runs: false);
        Push(new Leaving(this, who));
    }

    /// <summary>A building isn't as it was. Nobody has to be told of anything if nobody has a place yet.</summary>
    internal void Change(IReadOnlyList<Changed> buildings)
    {
        Guard();
        if (!laid) return;
        foreach (Changed one in buildings)
            foreach (Slots place in now.Of(one.Number))
                foreach (ActorId who in place.Who.Values.Order()) Note(who);
        Push(new Changing(this, buildings, town.Laying));
    }

    /// <summary>
    /// Something is about to become otherwise. A town that was loaded is laid out first, as it was, so that whoever has a place in it loses it like anybody else.
    /// </summary>
    /// <param name="runs">Whether whoever has none any more asks at once. Otherwise that has to happen right after this.</param>
    internal void LayOutLoaded(bool runs)
    {
        if (!laid && (unnamed || now.Guests.Count > 0)) Ready(runs);
    }

    /// <summary>Goes on where it had to wait.</summary>
    internal void GoOn(ref int left)
    {
        if (queue.Count == 0 && !Owes) return;
        Guard();
        Ready(runs: false);
        if (queue.Count > 0 && left > 0) Run(ref left);
    }

    /// <summary>Throws when the game asks from within its own answer.</summary>
    internal void Guard()
    {
        if (busy) throw new InvalidOperationException($"'{town}' is just asking who may go where ({nameof(ITownRules.MayUse)}). Only what doesn't share out places can be asked from there.");
    }

    internal bool May(ActorId who, Building building, GoodFor what, double at)
    {
        bool was = busy;
        busy = true;
        try
        {
            return all.Rules.MayUse(who, town, building, what, at);
        }
        finally
        {
            busy = was;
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
        // One who has asked and has no place yet is still to be asked.
        bool hasWaited = !IsDropped(who) && now.Guests.GetValueOrDefault(who) is not { Seat: null } && hears.Remove(who);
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
        // Whoever is still to be told of the place they asked for hears of it. The others are for the game to ask, once it has named them again.
        foreach (ActorId who in untold)
            if (turns.ContainsKey(who) && !now.Guests.ContainsKey(who)) toldOf.Remove(who);
        (laid, seekers, turns, touched, tellShared, NeedsPlan, unnamed) = (false, null, [], false, false, false, since is not null);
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
        // The next part of the day begins as soon as nothing waits any more, and nothing is known of it.
        if (queue.Exists(one => one is Sharing { Begins: true })) return [];
        if (seekers is null) return placed;
        if (!touched && !Waits) return [];
        Guard();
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
    /// <param name="runs">Whether whoever was loaded and has no place asks for one now. Whoever has something else to add to that does so first, so that it isn't lost if the game throws.</param>
    private void Ready(bool runs = true)
    {
        Guard();
        if (laid) return;
        // The game may throw here, and then nothing has happened.
        Changed[] buildings = [.. town.AllAsTheyAre()];
        (laid, Owes) = (true, false);
        now.LayOut(town.Laying);
        foreach (Changed one in buildings)
            foreach (Room room in one.Rooms) now.Add(new Slots(one, room));
        List<Asker> lost = [];
        Seats empty = now.Empty();
        // Who has just been loaded sits where the save has them. If that isn't there, it is seen to when the places are shared out, or now if they never were.
        Bring(empty, now.Guests.Values, lost, begins: false);
        now = empty;
        foreach (Asker one in lost)
        {
            GuestEntry guest = now.Guests[one.Who];
            if (guest.Seat is null) hears.Add(one.Who);
            Note(one.Who, guest.Seat);
            now.Guests[one.Who] = guest with { Seat = null };
        }
        if (unnamed || lost.Count == 0) return;
        queue.Add(new Changing(this, [], town.Laying) { Rest = lost, IsDone = true });
        int whole = int.MaxValue;
        if (runs) Run(ref whole);
    }

    private bool Push(Happening one, int left = int.MaxValue)
    {
        queue.Add(one);
        return Run(ref left, one);
    }

    /// <summary>Lets what waits happen, one after the other, as far as that goes.</summary>
    /// <param name="left">How many may still be asked now.</param>
    /// <param name="last">
    /// If it is given, that number is only for this one, and what comes before it is finished, so that it finds everything as it will be.
    /// </param>
    /// <returns>Whether nothing waits any more.</returns>
    private bool Run(ref int left, Happening? last = null)
    {
        busy = true;
        try
        {
            if (queue.Count > 0 && unnamed || NeedsPlan && !IsPlanned)
            {
                town.FindAll();
                return false;
            }
            NeedsPlan = false;
            while (queue.Count > 0)
            {
                int whole = int.MaxValue;
                bool isFirst = last is not null && queue[0] != last;
                if (!(isFirst ? queue[0].Do(ref whole) : queue[0].Do(ref left)))
                {
                    NeedsPlan = isFirst || left > 0;
                    town.FindAll();
                    return false;
                }
                queue.RemoveAt(0);
            }
            return true;
        }
        finally
        {
            busy = false;
            // Also when the game has thrown. Then it goes on in the next step.
            if (queue.Count > 0)
            {
                foreach (Happening one in queue) one.HasWaited = true;
                all.GoesOn(town);
            }
        }
    }

    /// <summary>Remembers where somebody is before that changes, so that they can be told.</summary>
    private void Note(ActorId who)
    {
        if (!toldOf.ContainsKey(who)) Note(who, Of(who));
    }

    private void IsToTell() => all.GoesOn(town);

    private void Note(ActorId who, Seat? was)
    {
        if (!toldOf.TryAdd(who, was)) return;
        untold.Enqueue(who);
        // If the game throws before they are told, they are in the next step.
        IsToTell();
    }

    /// <summary>Puts those who came in addition where they have their place, and says who has none there any more.</summary>
    private static void Bring(Seats into, IEnumerable<GuestEntry> guests, List<Asker> lost, bool begins)
    {
        foreach (GuestEntry guest in guests)
        {
            GuestEntry one = begins ? guest with { Before = guest.Seat is not null } : guest;
            into.Guests.Add(one.Who, one);
            if (one.Seat is not Seat seat || !into.Take(one.Who, seat)) lost.Add(new Asker(one.Before ? 0 : 2, into.Guests.Count - 1, one.Who));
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
    /// <param name="into">The places.</param>
    /// <param name="rest">Who is still to be asked.</param>
    /// <param name="inVain">Those who came in addition and for whom nothing was free. They stay in their order until everybody has been asked.</param>
    /// <param name="everyone">Those whose day it is.</param>
    /// <param name="at">When this part of the day began.</param>
    /// <param name="tells">Whether they are to be told.</param>
    private bool AskAgain(Seats into, List<Asker> rest, List<ActorId> inVain, Seeker[] everyone, double at, bool tells)
    {
        while (rest.Count > 0)
        {
            Asker one = rest[0];
            IReadOnlyList<Choice> choices = one.Class == 1 ? everyone[one.Turn].Choices : into.Guests[one.Who].Choices;
            GuestEntry? guest = one.Class == 1 ? null : into.Guests[one.Who];
            double hour = Math.Max(at, guest?.At ?? at);
            if (!into.Find(one.Who, choices, hour, false, out Slots? found) || found is null && one.Class < 2 && !into.Find(one.Who, choices, hour, true, out found)) return false;
            rest.RemoveAt(0);
            if (tells) Note(one.Who);
            if (found is null)
            {
                if (guest is null) into.Without.Add(one.Who);
                else
                {
                    into.Guests[one.Who] = guest with { Seat = null };
                    inVain.Add(one.Who);
                }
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
        foreach (ActorId who in inVain)
        {
            if (tells) Note(who);
            into.Guests.Remove(who);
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
        /// <summary>Whether it didn't happen at once. Then whoever asked for something is told what became of it.</summary>
        internal bool HasWaited { get; set; }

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
        private readonly List<ActorId> inVain = [];
        private readonly Dictionary<ActorId, int> turns = [];
        private Seats? next;
        private int asked;
        private bool filled;

        internal bool Begins => begins;
        internal bool IsFor(Seeker[] others) => everyone.Length == others.Length && everyone.Zip(others).All(both => both.First with { Choices = both.Second.Choices } == both.Second && both.First.Choices.SequenceEqual(both.Second.Choices));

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
            if (!on.AskAgain(next, rest, inVain, everyone, at, tells: false)) return false;

            foreach (ActorId who in on.now.Guests.Keys) on.Note(who);
            // Where the day has somebody when a part of it begins is for the game to ask.
            if (!begins && on.seekers is not null)
            {
                foreach (ActorId who in on.now.Usual.Keys) on.Note(who);
                foreach (ActorId who in next.Usual.Keys) on.Note(who);
            }
            // Whoever is named again in the middle of it may be with others than the first time.
            on.touched = !begins && (on.touched || on.seekers is not null || on.placed.Count > 0);
            (on.now, on.seekers, on.turns, on.began, on.placed, on.tellShared) = (next, everyone, turns, at, [], true);
            on.IsToTell();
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
            if (HasWaited && on.hears.Add(entry.Who) || on.hears.Contains(entry.Who)) on.Note(entry.Who);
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
    private sealed class Changing(Seating on, IReadOnlyList<Changed> buildings, Laying laying) : Happening
    {
        /// <summary>Those who have lost their place, as far as that is known.</summary>
        internal List<Asker> Rest { get; init; } = [];

        /// <summary>Whether that is known of all the buildings.</summary>
        internal bool IsDone { get; set; }

        private readonly List<ActorId> inVain = [];
        private int next;
        private bool more;

        internal Changed? Of(int building)
        {
            foreach (Changed one in buildings)
                if (one.Number == building) return one;
            return null;
        }

        internal override bool Do(ref int left)
        {
            on.touched = true;
            on.now.LayOut(laying);
            for (; next < buildings.Count; next++) Change(buildings[next]);
            if (!IsDone)
            {
                IsDone = true;
                if (more)
                {
                    // There is more room than there was, so whoever has none asks again.
                    foreach (ActorId who in on.now.Without) Rest.Add(new Asker(1, on.turns[who], who));
                    on.now.Without.Clear();
                }
                Rest.Sort();
            }
            return on.AskAgain(on.now, Rest, inVain, on.seekers ?? [], on.seekers is null ? double.NegativeInfinity : on.began, tells: true);
        }

        /// <summary>
        /// The last to come leave if the house is too full, and whoever had a place that isn't there takes one that is free. Nobody else changes theirs.
        /// </summary>
        private void Change(Changed one)
        {
            Seats now = on.now;
            // The game is asked before anything is moved, since it may throw.
            List<(Slots Place, List<(Asker Who, int Index, bool May)> Whom)> all = [];
            foreach (Slots place in now.Of(one.Number))
            {
                bool stands = one.Has(place.For);
                List<(Asker Who, int Index, bool May)> whom = [];
                foreach ((int index, ActorId who) in place.Who) whom.Add((AskerOf(who, place.SeatOf(index)), index, stands));
                whom.Sort(static (one, other) => one.Who.CompareTo(other.Who));
                if (stands && one.IsAnew)
                    foreach (ref (Asker Who, int, bool May) its in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(whom)) its.May = on.May(its.Who.Who, one.Building!, place.For, HourOf(its.Who));
                all.Add((place, whom));
            }
            foreach (Room room in one.Rooms)
                if (now.At(one.Number, room.For) is not Slots place)
                {
                    now.Add(new Slots(one, room));
                    more |= room.Many > 0;
                }
                else
                {
                    more |= room.Many > place.Many;
                    place.Becomes(one, room);
                }
            foreach ((Slots place, List<(Asker Who, int Index, bool May)> whom) in all)
            {
                int stay = 0;
                List<Asker> move = [];
                foreach ((Asker who, int index, bool may) in whom)
                {
                    bool stays = may && stay < place.Many;
                    if (stays) stay++;
                    if (stays && place.IsThere(index)) continue;
                    on.Note(who.Who);
                    place.Leave(index);
                    if (stays) move.Add(who);
                    else
                    {
                        Rest.Add(who);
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
                if (!one.Has(place.For)) now.Remove(place);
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
/// <param name="Elsewhere">Where it is if that may be elsewhere than in the plan (<see cref="ITownSource.SiteOf"/>).</param>
internal sealed record Changed(int Number, Building? Building, IReadOnlyList<Room> Rooms, bool IsAnew, Standing? Elsewhere)
{
    internal bool IsThere(in Seat seat)
    {
        foreach (Room room in Rooms)
            if (room.For == seat.For) return room.IsThere(seat.Index);
        return false;
    }

    internal bool Has(GoodFor what)
    {
        foreach (Room room in Rooms)
            if (room.For == what) return true;
        return false;
    }
}
