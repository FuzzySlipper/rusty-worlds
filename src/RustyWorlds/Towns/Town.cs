using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Towns;

/// <summary>
/// What one town says about itself: which buildings it has, where they stand, and the spots in them. Each of the three is asked of the game's
/// <see cref="ITownSource"/> when somebody needs it, and then holds with whatever has changed since. It also has who has which place in it now.
/// <para>It is no list of places, people or posts. A town and a house are places (<see cref="Places.Atlas"/>), a post says who works there
/// (<see cref="Posts"/>), and the ledger has the people.</para>
/// </summary>
public sealed class Town
{
    private readonly Towns all;

    // What was said of it that differs from how it was made.
    private readonly SortedDictionary<int, BuildingChange> buildingChanges = [];
    private readonly SortedDictionary<string, StreetChange> streetChanges = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, WayInChange> wayChanges = new(StringComparer.Ordinal);
    private readonly Dictionary<(int Building, GoodFor For), Less> less = [];

    // What the source has said, and the same as it is now.
    private IReadOnlyList<Building>? made, now;
    private SortedDictionary<int, Building>? said;
    private TownPlan? madePlan, plan;
    private readonly SortedDictionary<int, UpClose> close = [];
    private readonly Dictionary<(int Building, string Door), Spot?> doorsteps = [];

    // Who has which place.
    private Dictionary<(int Building, GoodFor For), Slots>? slots;
    private readonly Dictionary<GoodFor, List<Slots>> byUse = [];
    private Seeker[] seekers = [];
    private Dictionary<ActorId, Seat> usual = [], before = [];
    private readonly List<GuestEntry> guests = [];
    private readonly List<Seat> givenUp = [];
    private double? since;
    private bool stale;

    private readonly List<(ActorId Who, string What)> relying = [];

    internal Town(Towns all, string name, TownState? saved)
    {
        (this.all, Name) = (all, name);
        if (saved is null) return;
        foreach (BuildingChange change in saved.Buildings) buildingChanges[change.Number] = change;
        foreach (StreetChange change in saved.Streets) streetChanges[change.Name] = change;
        foreach (WayInChange change in saved.WaysIn) wayChanges[change.Name] = change;
        foreach (FoundLess found in saved.Less) less[(found.Building, found.For)] = new Less { Spots = found.Spots, Bad = [.. found.Bad] };
        guests.AddRange(saved.Guests);
        givenUp.AddRange(saved.GivenUp);
        since = saved.Since;
    }

    /// <summary>The game's name for it, which is also the name of its place.</summary>
    public string Name { get; }
    public override string ToString() => Name;

    /// <summary>
    /// Its buildings, in the order of their numbers, and for how many each is good. It is known from afar, and for no more than were found where
    /// somebody has looked up close.
    /// </summary>
    public IReadOnlyList<Building> Buildings => now ??= [.. Said.Values.Select(WithLess)];

    /// <summary>The building of this number, or null when there is none now.</summary>
    public Building? BuildingOf(int number) => Said.TryGetValue(number, out Building? building) ? WithLess(building) : null;

    /// <summary>For how many the whole town is good for this.</summary>
    public int RoomFor(GoodFor what)
    {
        int many = 0;
        foreach (Building building in Buildings) many += building.RoomFor(what);
        return many;
    }

    /// <summary>Where everything stands, and how wide and how open it is now.</summary>
    public TownPlan Plan
    {
        get
        {
            if (plan is not null) return plan;
            madePlan ??= all.Source.Plan(Name);
            return plan = new TownPlan([.. madePlan.Sites.Where(site => Said.ContainsKey(site.Number))],
                [.. madePlan.Streets.Select(street => streetChanges.TryGetValue(street.Name, out StreetChange? change) && change.Width is float width ? street with { Width = width } : street)],
                [.. madePlan.WaysIn.Select(way => wayChanges.TryGetValue(way.Name, out WayInChange? change) ? Changed(way, change) : way), .. NewWaysIn(madePlan)]);
        }
    }

    /// <summary>The ways in through which something of this size gets now, in metres.</summary>
    public IEnumerable<WayIn> WaysIn(float width, float height = 0) => Plan.WaysIn.Where(way => way.Lets(width, height));

    /// <summary>
    /// The one place where the game says that something in the town has changed: a house has burnt, a gate has shut, a wall has a hole. Whoever
    /// asks from now on gets the new answer, and those who were counting on the old one are told (<see cref="ITownRules"/>).
    /// </summary>
    public void Say(TownChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        string? named = null;
        switch (change)
        {
            case BuildingChange of:
                if (!Made.Any(building => building.Number == of.Number)) throw new KeyNotFoundException($"'{this}' has no building {of.Number}.");
                Building? was = Said.GetValueOrDefault(of.Number);
                if (of.SaysNothing) buildingChanges.Remove(of.Number);
                else buildingChanges[of.Number] = of;
                (now, said, plan) = (null, null, null);
                // Another name over the door changes nothing inside.
                if (Said.GetValueOrDefault(of.Number) is not Building building || was is null || was.Kind != building.Kind || !was.Rooms.SequenceEqual(building.Rooms)) ForgetSpots(of.Number);
                break;
            case StreetChange of:
                if (of.Width is < 0) throw new ArgumentException($"'{of.Name}' can't be {of.Width} m wide.", nameof(change));
                named = of.Name;
                Known(named, madePlan?.Streets.Any(street => street.Name == named));
                if (of.Width is null) streetChanges.Remove(named);
                else streetChanges[named] = of;
                plan = null;
                break;
            case WayInChange of:
                named = of.Name;
                if (of.At is null) Known(named, of.SaysNothing || wayChanges.ContainsKey(named) ? null : madePlan?.WaysIn.Any(way => way.Name == named));
                else if (of.Width is null) throw new ArgumentException($"'{named}' wasn't there before, so how wide is it?", nameof(change));
                if (of.SaysNothing) wayChanges.Remove(named);
                else wayChanges[named] = of;
                plan = null;
                break;
            case MadeAnew of:
                (made, now, said, madePlan, plan) = (null, null, null, null, null);
                foreach (int number in of.Buildings ?? [.. close.Keys, .. less.Keys.Select(key => key.Building)]) ForgetSpots(number);
                break;
        }
        doorsteps.Clear();
        stale = true;
        List<(ActorId, Seat, Seat?)> moved = ShareAgain();
        all.Rules.Changed(this, change);
        foreach ((ActorId who, string what) in relying.ToArray())
            if (what == named || change is MadeAnew) all.Rules.ReliedOn(who, this, change);
        Tell(moved);

        void Known(string name, bool? known)
        {
            if (known == false) throw new KeyNotFoundException($"'{this}' has no '{name}'.");
        }
    }

    /// <summary>
    /// Somebody relies on these streets and ways in, such as a wagon on its way through, and wants to be told when one of them changes. It holds until
    /// they say something else, and isn't saved: whoever has the journey says it again.
    /// </summary>
    public void Rely(ActorId who, params IEnumerable<string> streetsAndWaysIn)
    {
        relying.RemoveAll(one => one.Who == who);
        foreach (string what in streetsAndWaysIn) relying.Add((who, what));
    }

    /// <summary>
    /// Shares out the town's places for a part of the day, to everyone at once whose day would bring them there, near or far. Say it when a
    /// part of the day begins, and after loading for the part that has begun, with the same people. It comes out the same each time.
    /// <para>Somebody who has been called away is among them too. They keep their place, and it stays empty.</para>
    /// </summary>
    /// <param name="since">When this part of the day began. The game is asked by that hour who may go where.</param>
    /// <param name="everyone">Everybody, in any order.</param>
    /// <returns>Those for whom nothing on their list was free.</returns>
    public IReadOnlyList<ActorId> Share(double since, IEnumerable<Seeker> everyone)
    {
        Seeker[] sorted = [.. everyone];
        Array.Sort(sorted, static (one, other) => one.Turn != other.Turn ? one.Turn.CompareTo(other.Turn) : one.Draw != other.Draw ? one.Draw.CompareTo(other.Draw) : one.Who.CompareTo(other.Who));
        for (int i = 1; i < sorted.Length; i++)
            if (sorted[i].Who == sorted[i - 1].Who) throw new ArgumentException($"{sorted[i].Who} can't have two places in '{this}'.", nameof(everyone));
        if (since != this.since) givenUp.Clear();
        (seekers, this.since) = (sorted, since);
        List<(ActorId Who, Seat, Seat?)> moved = ShareOut();
        // Where the day has somebody now is for the game to ask. A guest had their place whatever the hour.
        moved.RemoveAll(one => !hadGuest.Contains(one.Who));
        Tell(moved);
        return [.. seekers.Where(one => Of(one.Who) is null).Select(one => one.Who)];
    }

    /// <summary>
    /// Finds a place for somebody who comes in addition, because their house is gone or they are on the run. They get the first on their list that is free
    /// now, and keep it until they give it up (<see cref="GiveUp"/>) or it is gone. If two ask at one moment, the game asks for the one with the lower number first.
    /// </summary>
    /// <returns>Their place, or null when nothing on their list is free. Then they have the one of their usual day, if they had one.</returns>
    public Seat? Ask(ActorId who, IReadOnlyList<Choice> choices, double at)
    {
        GiveUp(who);
        Ready();
        if (Find(who, choices, at) is not Seat seat) return null;
        givenUp.Remove(seat);
        guests.Add(new GuestEntry(who, seat, at, choices));
        return seat;
    }

    /// <summary>Somebody who came in addition doesn't need their place any more. It is free from now on.</summary>
    public void GiveUp(ActorId who)
    {
        int index = guests.FindIndex(guest => guest.Who == who);
        if (index < 0) return;
        Ready();
        // Finding out may have moved them.
        if ((index = guests.FindIndex(guest => guest.Who == who)) < 0) return;
        Seat seat = guests[index].Seat;
        guests.RemoveAt(index);
        slots![(seat.Building, seat.For)].Leave(seat.Index);
        // Whoever missed it when the places were shared out doesn't move up now, nor after loading.
        if (since is not null) givenUp.Add(seat);
    }

    /// <summary>Somebody's place now, or null when they have none here. It only looks it up, so it doesn't matter who asks or when.</summary>
    public Seat? Of(ActorId who)
    {
        foreach (GuestEntry guest in guests)
            if (guest.Who == who) return guest.Seat;
        return usual.TryGetValue(who, out Seat seat) ? seat : null;
    }

    /// <summary>How many places for this are free in a building now.</summary>
    public int Free(int building, GoodFor what)
    {
        Ready();
        return slots!.TryGetValue((building, what), out Slots? places) ? places.Free : 0;
    }

    /// <summary>
    /// The nearest building in which a place for this is free now and that this person may use at that hour.
    /// </summary>
    /// <param name="who">For whom.</param>
    /// <param name="what">What they want there.</param>
    /// <param name="from">Where they are, in the town's own coordinates.</param>
    /// <param name="at">When.</param>
    public Building? NearestFree(ActorId who, GoodFor what, Vector3 from, double at)
    {
        Ready();
        return Nearest(who, new Choice(what, Near: from), at) is Slots found ? WithLess(found.Building) : null;
    }

    /// <summary>
    /// The very spot somebody has, with their feet on the floor and nothing solid before their eyes. If it turns out that nobody can stand there, they go on
    /// to the next on their list, as if it had been taken, and there is one place less from then on.
    /// <para>Null when they have no place here, or as long as it isn't known up close.</para>
    /// </summary>
    public Spot? SpotOf(ActorId who)
    {
        while (Of(who) is Seat seat)
        {
            UpClose? seen = Look(seat.Building);
            if (Of(who) != seat) continue;
            if (seen is null || !seen.Order.TryGetValue(seat.For, out List<int>? order)) return null;
            int spot = order[seat.Index];
            if (seen.Waits[spot])
            {
                if (!all.IsReady(seen.Spots[spot].At)) return null;
                Check(seen, spot);
                Tell(ShareAgain());
                if (Of(who) != seat) continue;
            }
            return seen.At[spot];
        }
        return null;
    }

    /// <summary>
    /// Everything there is to know of a building's spots, or of those in the open air. Say it too when somebody comes near, so that they are checked a few
    /// at a time (<see cref="Towns.Step"/>). Null when the game can't tell yet.
    /// </summary>
    public IReadOnlyList<SeenSpot>? LookUpClose(int building) => Look(building) is UpClose seen
        ? [.. seen.Spots.Select((spot, i) => new SeenSpot(spot, !seen.Waits[i], seen.Bad(i, less) ? null : seen.At[i]))] : null;

    /// <summary>
    /// Has the spots looked at again where the ground isn't as it was: water has risen, or a wall has fallen. Only those that the game points out are, and what was found of
    /// them before holds until then. A place that nobody could stand at is there again if they can now.
    /// </summary>
    public void LookAgain(Func<Spot, bool> where)
    {
        ArgumentNullException.ThrowIfNull(where);
        foreach (int building in less.Keys.Select(key => key.Building).Distinct().ToArray()) Look(building);
        foreach (UpClose seen in close.Values)
            for (int i = 0; i < seen.Spots.Count; i++)
                if (!seen.Waits[i] && where(seen.Spots[i].At))
                {
                    seen.Waits[i] = true;
                    all.Waits(this, seen, i);
                }
        doorsteps.Clear();
    }

    /// <summary>
    /// Where somebody stands who has come out of a door, on real ground. Null when the ground there isn't loaded, or when something solid leaves no room.
    /// From afar the plan has it (<see cref="TownDoor.Step"/>).
    /// </summary>
    public Spot? Doorstep(int building, string door)
    {
        if (doorsteps.TryGetValue((building, door), out Spot? known)) return known;
        if (Plan.SiteOf(building) is not Site site) return null;
        foreach (TownDoor one in site.Doors)
        {
            if (one.Name != door) continue;
            if (!all.IsReady(one.Step)) return null;
            return doorsteps[(building, door)] = all.Check(new TownSpot(door, new GoodFor(door), one.Step), static _ => true);
        }
        throw new KeyNotFoundException($"Building {building} of '{this}' has no door '{door}'.");
    }

    internal TownState? Read()
    {
        TownState state = new(Name, givenUp.Count > 0 ? since : null)
        {
            Buildings = [.. buildingChanges.Values],
            Streets = [.. streetChanges.Values],
            WaysIn = [.. wayChanges.Values],
            Less = [.. less.Where(one => one.Value.Bad.Count > 0 || one.Value.Spots < SaidOf(one.Key)).OrderBy(one => one.Key.Building).ThenBy(one => one.Key.For.What, StringComparer.Ordinal).ThenBy(one => one.Key.For.Whom, StringComparer.Ordinal)
                .Select(one => new FoundLess(one.Key.Building, one.Key.For, one.Value.Spots, [.. one.Value.Bad]))],
            Guests = [.. guests],
            GivenUp = [.. givenUp],
        };
        return state.Buildings.Count + state.Streets.Count + state.WaysIn.Count + state.Less.Count + state.Guests.Count + state.GivenUp.Count > 0 ? state : null;
    }

    /// <summary>Lets go of all that can be asked for again.</summary>
    internal void Forget()
    {
        foreach (UpClose seen in close.Values) seen.Gone = true;
        close.Clear();
        doorsteps.Clear();
        byUse.Clear();
        usual.Clear();
        (made, now, said, madePlan, plan, slots, seekers) = (null, null, null, null, null, null, []);
    }

    /// <summary>Looks at one spot whose turn it is. False when it is no longer asked for, or its ground isn't there.</summary>
    internal bool CheckWaiting(UpClose seen, int spot)
    {
        if (!all.IsReady(seen.Spots[spot].At)) return false;
        Check(seen, spot);
        return true;
    }

    internal void Settle() => Tell(ShareAgain());

    private IReadOnlyList<Building> Made => made ??= all.Source.Buildings(Name);

    /// <summary>The buildings with what the game has said since, but not with what was found up close.</summary>
    private SortedDictionary<int, Building> Said
    {
        get
        {
            if (said is not null) return said;
            SortedDictionary<int, Building> all = [];
            foreach (Building building in Made)
            {
                BuildingChange? change = buildingChanges.GetValueOrDefault(building.Number);
                if (change?.Gone == true) continue;
                if (!all.TryAdd(building.Number, change is null ? building : building with { Name = change.Name ?? building.Name, Kind = change.Kind ?? building.Kind, Rooms = change.Rooms ?? building.Rooms }))
                    throw new InvalidOperationException($"'{this}' has two buildings {building.Number}.");
            }
            return said = all;
        }
    }

    private int SaidOf((int Building, GoodFor For) what) => Said.TryGetValue(what.Building, out Building? building) ? building.RoomFor(what.For) : 0;

    private Building WithLess(Building building)
    {
        if (less.Count == 0) return building;
        bool differs = false;
        foreach (RoomFor room in building.Rooms) differs |= less.TryGetValue((building.Number, room.For), out Less? found) && found.Many(room.Many) < room.Many;
        return !differs ? building : building with { Rooms = [.. building.Rooms.Select(room => less.TryGetValue((building.Number, room.For), out Less? found) ? room with { Many = found.Many(room.Many) } : room)] };
    }

    private static WayIn Changed(WayIn way, WayInChange change) =>
        way with { At = change.At ?? way.At, Width = change.Width ?? way.Width, Height = change.Height ?? way.Height, Open = change.Open ?? way.Open };

    private IEnumerable<WayIn> NewWaysIn(TownPlan made)
    {
        foreach (WayInChange change in wayChanges.Values)
            if (change is { At: Spot at, Width: float width } && !made.WaysIn.Any(way => way.Name == change.Name))
                yield return new WayIn(change.Name, at, width, change.Height ?? float.PositiveInfinity, change.Open ?? true);
    }

    /// <summary>Forgets what was found in a building, because it isn't as it was.</summary>
    private void ForgetSpots(int building)
    {
        if (close.Remove(building, out UpClose? seen)) seen.Gone = true;
        foreach ((int, GoodFor) key in less.Keys.Where(key => key.Building == building).ToArray()) less.Remove(key);
    }

    private UpClose? Look(int building)
    {
        if (close.TryGetValue(building, out UpClose? seen)) return seen;
        if (!Said.TryGetValue(building, out Building? house) || all.Source.Spots(Name, building) is not IReadOnlyList<TownSpot> spots) return null;
        close.Add(building, seen = new UpClose(building, spots));
        foreach (RoomFor room in house.Rooms)
        {
            int many = seen.Order.TryGetValue(room.For, out List<int>? order) ? order.Count : 0;
            if (!less.TryGetValue((building, room.For), out Less? found)) less.Add((building, room.For), found = new Less());
            stale |= found.Many(room.Many) != Math.Min(room.Many, many - found.Bad.Count);
            found.Bad.RemoveWhere(index => index >= many);
            found.Spots = many;
        }
        for (int i = 0; i < spots.Count; i++)
            if (seen.Bad(i, less)) seen.Waits[i] = false;
            else all.Waits(this, seen, i);
        Tell(ShareAgain());
        return seen;
    }

    private void Check(UpClose seen, int spot)
    {
        TownSpot named = seen.Spots[spot];
        Spot? found = all.Check(named, to => KeepsToItself(seen, spot, to));
        seen.Waits[spot] = false;
        seen.At[spot] = found ?? named.At;
        // One that the building isn't said to be good for is nobody's.
        if (!less.TryGetValue((seen.Building, named.For), out Less? those)) return;
        int index = seen.Order[named.For].IndexOf(spot);
        if (found is null ? !those.Bad.Add(index) : !those.Bad.Remove(index)) return;
        (now, stale) = (null, true);
    }

    /// <summary>
    /// Whether a point is far enough on this spot's own side of every other spot. So two that are moved never come together, whichever was looked
    /// at first.
    /// </summary>
    private bool KeepsToItself(UpClose seen, int spot, in Spot to)
    {
        TownSpot own = seen.Spots[spot];
        if (to.Place != own.At.Place) return true;
        float radius = all.SizeOf(own).Radius;
        for (int i = 0; i < seen.Spots.Count; i++)
        {
            Spot other = seen.Spots[i].At;
            if (i == spot || other.Place != to.Place || MathF.Abs(other.Feet.Y - to.Feet.Y) >= all.SizeOf(own).Height) continue;
            Vector2 mine = Flat(own.At.Feet), theirs = Flat(other.Feet), there = Flat(to.Feet);
            float apart = Vector2.Distance(mine, theirs);
            // Of two on one point the first has it.
            if (apart == 0 && i < spot || apart > 0 && (Vector2.DistanceSquared(there, theirs) - Vector2.DistanceSquared(there, mine)) / (2 * apart) < MathF.Min(radius, apart / 2)) return false;
        }
        return true;

        static Vector2 Flat(Vector3 point) => new(point.X, point.Z);
    }

    /// <summary>Has the places counted, if nobody has yet.</summary>
    private void Ready()
    {
        if (slots is null) Tell(ShareOut());
        else Tell(ShareAgain());
    }

    private List<(ActorId, Seat, Seat?)> ShareAgain()
    {
        if (!stale) return [];
        now = null;
        if (slots is not null) return ShareOut();
        // Nobody has asked yet who has which place.
        stale = false;
        return [];
    }

    // Those who came in addition, before the places were shared out this time.
    private readonly HashSet<ActorId> hadGuest = [];

    /// <summary>
    /// Shares everything out from the start, by what is known now. It goes by nothing else, so a loaded game comes to the same. It returns those who
    /// had a place before and don't have the same one now.
    /// </summary>
    private List<(ActorId, Seat, Seat?)> ShareOut()
    {
        stale = false;
        (usual, before) = (before, usual);
        usual.Clear();
        hadGuest.Clear();
        foreach (GuestEntry guest in guests)
        {
            hadGuest.Add(guest.Who);
            before[guest.Who] = guest.Seat;
        }
        slots = [];
        byUse.Clear();
        foreach (Building building in Said.Values)
            foreach (RoomFor room in building.Rooms)
            {
                Slots places = new(building, room.Many, less.GetValueOrDefault((building.Number, room.For)));
                if (!slots.TryAdd((building.Number, room.For), places)) throw new InvalidOperationException($"Building {building.Number} of '{this}' says twice for how many it is good for {room.For}.");
                if (!byUse.TryGetValue(room.For, out List<Slots>? those)) byUse.Add(room.For, those = []);
                those.Add(places);
            }
        List<GuestEntry> without = [];
        foreach (GuestEntry guest in guests)
            if (!Take(guest.Seat)) without.Add(guest);
        givenUp.RemoveAll(seat => !Take(seat));
        foreach (Seeker seeker in seekers)
            if (Find(seeker.Who, seeker.Choices, since ?? 0) is Seat seat) usual.Add(seeker.Who, seat);
        foreach (Seat seat in givenUp) slots[(seat.Building, seat.For)].Leave(seat.Index);
        foreach (GuestEntry guest in without)
        {
            guests.Remove(guest);
            if (Find(guest.Who, guest.Choices, guest.Since) is not Seat seat) continue;
            givenUp.Remove(seat);
            guests.Add(guest with { Seat = seat });
        }
        List<(ActorId Who, Seat, Seat?)> moved = [];
        foreach ((ActorId who, Seat was) in before)
            if (Of(who) is var has && has != was) moved.Add((who, was, has));
        moved.Sort(static (one, other) => one.Who.CompareTo(other.Who));
        return moved;

        bool Take(Seat seat) => slots.TryGetValue((seat.Building, seat.For), out Slots? places) && places.Take(seat.Index);
    }

    private void Tell(List<(ActorId, Seat, Seat?)> moved)
    {
        foreach ((ActorId who, Seat was, Seat? has) in moved) all.Rules.Moved(who, this, was, has);
    }

    private Seat? Find(ActorId who, IReadOnlyList<Choice> choices, double at)
    {
        for (int i = 0; i < choices.Count; i++)
        {
            Choice choice = choices[i];
            Slots? found = choice.In is not int only ? Nearest(who, choice, at)
                : slots!.TryGetValue((only, choice.For), out Slots? places) && places.Free > 0 && all.Rules.MayUse(who, this, places.Building, choice.For, at) ? places : null;
            if (found is not null) return new Seat(found.Building.Number, choice.For, found.TakeFirst());
        }
        return null;
    }

    private Slots? Nearest(ActorId who, in Choice choice, double at)
    {
        if (!byUse.TryGetValue(choice.For, out List<Slots>? those)) return null;
        Slots? best = null;
        float least = float.PositiveInfinity;
        foreach (Slots one in those)
        {
            if (one.Free == 0) continue;
            // What lies in the open is nowhere in particular, so it comes after every house.
            float far = choice.Near is not Vector3 near ? 0 : Plan.SiteOf(one.Building.Number) is Site site ? Vector3.DistanceSquared(near, site.Middle) : float.MaxValue;
            if (best is not null && far >= least || !all.Rules.MayUse(who, this, one.Building, choice.For, at)) continue;
            (best, least) = (one, far);
        }
        return best;
    }
}

/// <summary>A building's spots, as the game named them, and what was found there.</summary>
internal sealed class UpClose
{
    internal UpClose(int building, IReadOnlyList<TownSpot> spots)
    {
        (Building, Spots, Waits, At) = (building, spots, new bool[spots.Count], [.. spots.Select(spot => spot.At)]);
        Array.Fill(Waits, true);
        for (int i = 0; i < spots.Count; i++)
        {
            if (!Order.TryGetValue(spots[i].For, out List<int>? order)) Order.Add(spots[i].For, order = []);
            order.Add(i);
        }
    }

    internal int Building { get; }
    internal IReadOnlyList<TownSpot> Spots { get; }

    /// <summary>Which of them there are for each thing, in their order.</summary>
    internal Dictionary<GoodFor, List<int>> Order { get; } = [];

    /// <summary>Whether each still has to be looked at.</summary>
    internal bool[] Waits { get; }

    /// <summary>Where one stands.</summary>
    internal Spot[] At { get; }

    /// <summary>Whether it isn't the town's any more.</summary>
    internal bool Gone { get; set; }

    internal bool Bad(int spot, Dictionary<(int, GoodFor), Less> less) => less.TryGetValue((Building, Spots[spot].For), out Less? found) && found.Bad.Contains(Order[Spots[spot].For].IndexOf(spot));
}
