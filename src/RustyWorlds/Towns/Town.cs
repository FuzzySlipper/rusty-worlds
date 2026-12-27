using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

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

    /// <summary>How far away another spot has to be for it not to matter to one that is moved a little, in metres.</summary>
    private const float Reach = 16;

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

    // Who has which place. There are no seekers until the places are shared out, also after loading.
    private Sharing? sharing;
    private Seeker[]? seekers;
    private Dictionary<ActorId, Seat> usual = [];
    private OrderedDictionary<ActorId, GuestEntry> guests = [];
    private readonly List<Seat> givenUp = [];
    private double? since;

    // Whether something has changed since it was worked out, and whether what was shared out hasn't begun to count.
    private bool stale, begins;

    // Who has to be told that their place has changed, and which one they had when they were told last.
    private readonly Queue<ActorId> untold = [];
    private readonly Dictionary<ActorId, Seat?> toldOf = [];
    private bool tellShared;

    // What is being worked out, and whether it can't go on without the plan.
    private Working? working;
    private bool needsPlan;

    private readonly List<(ActorId Who, string What)> relying = [];

    internal Town(Towns all, string name, TownState? saved)
    {
        (this.all, Name) = (all, name);
        if (saved is null) return;
        foreach (BuildingChange change in saved.Buildings) buildingChanges[change.Number] = change;
        foreach (StreetChange change in saved.Streets) streetChanges[change.Name] = change;
        foreach (WayInChange change in saved.WaysIn) wayChanges[change.Name] = change;
        foreach (FoundLess found in saved.Less) less[(found.Building, found.For)] = new Less { Spots = found.Spots, Bad = [.. found.Bad], Again = [.. found.Again] };
        foreach (GuestEntry guest in saved.Guests) guests.Add(guest.Who, guest);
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

    /// <summary>
    /// Where everything stands, and how wide and how open it is now. Null while the game's source hasn't got it yet. Ask for it ahead of time, such as when somebody sets out for the
    /// town, if it takes long.
    /// </summary>
    public TownPlan? Plan => plan ??= (madePlan ??= all.Source.Plan(Name)) is TownPlan from ? AsItIs(from) : null;

    /// <summary>The ways in through which something of this size gets now, in metres. Null while the plan isn't in.</summary>
    public IEnumerable<WayIn>? WaysIn(float width, float height = 0) => Plan?.WaysIn.Where(way => way.Lets(width, height));

    /// <summary>
    /// The one place where the game says that something in the town has changed: a house has burnt, a gate has shut, a wall has a hole. Whoever
    /// asks from now on gets the new answer, and those who were counting on the old one are told (<see cref="ITownRules"/>).
    /// </summary>
    public void Say(TownChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        string? named = null, alsoNamed = null;
        switch (change)
        {
            case BuildingChange of:
                if (!Made.Any(building => building.Number == of.Number)) throw new KeyNotFoundException($"'{this}' has no building {of.Number}.");
                if (of.Rooms is not null) Sensible(of.Number, of.Rooms);
                BuildingChange? was = buildingChanges.GetValueOrDefault(of.Number);
                if (of.SaysNothing) buildingChanges.Remove(of.Number);
                else buildingChanges[of.Number] = of;
                (now, said, plan) = (null, null, null);
                // Another name over the door changes nothing inside.
                if (of.IsMoreThanName || was?.IsMoreThanName == true) AskAnew(of.Number);
                break;
            case StreetChange of:
                if (of.Leaves is Narrow leaves && !(leaves.Width >= 0 && leaves.From <= leaves.To)) throw new ArgumentException($"'{of.Name}' can't leave {leaves}.", nameof(change));
                (named, alsoNamed) = (of.Street, streetChanges.GetValueOrDefault(of.Name)?.Street);
                if (Plan?.Streets.Any(street => street.Name == of.Street) == false) throw new KeyNotFoundException($"'{this}' has no street '{of.Street}'.");
                if (of.Leaves is null) streetChanges.Remove(of.Name);
                else streetChanges[of.Name] = of;
                plan = null;
                break;
            case WayInChange of:
                named = of.Name;
                if (wayChanges.GetValueOrDefault(named) is { At: not null } gap && !of.SaysNothing) of = of with { At = of.At ?? gap.At, Width = of.Width ?? gap.Width, Height = of.Height ?? gap.Height };
                else if (!of.SaysNothing && of.At is null && Plan?.WaysIn.Any(way => way.Name == named) == false) throw new KeyNotFoundException($"'{this}' has no way in '{named}'.");
                if (of.At is not null && of.Width is null) throw new ArgumentException($"'{named}' wasn't there before, so how wide is it?", nameof(change));
                if (of.SaysNothing) wayChanges.Remove(named);
                else wayChanges[named] = of;
                plan = null;
                break;
            case MadeAnew of:
                (made, now, said, madePlan, plan) = (null, null, null, null, null);
                foreach (int number in (int[])[.. of.Buildings ?? [.. close.Keys, .. less.Keys.Select(key => key.Building)]]) AskAnew(number);
                break;
        }
        doorsteps.Clear();
        stale = true;
        ShareAgain();
        all.Rules.Changed(this, change);
        foreach ((ActorId who, string what) in relying.ToArray())
            if (what == named || what == alsoNamed || change is MadeAnew) all.Rules.ReliedOn(who, this, change);
        Tell();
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
    /// Whether it isn't known yet who has which place: somebody wants the nearest and the town's plan isn't in, or the town is so large that sharing it out takes a few steps
    /// (<see cref="Towns.AskedAtOnce"/>). Until it is, everybody has what they had. Nobody guesses, or it would come out otherwise than when the plan had been there.
    /// </summary>
    public bool Waits { get; private set; }

    /// <summary>
    /// Shares out the town's places for a part of the day, to everyone at once whose day would bring them there, near or far. Say it when a
    /// part of the day begins, and after loading for the part that has begun, with the same people. It comes out the same each time.
    /// <para>Somebody who has been called away is among them too. They keep their place, and it stays empty.</para>
    /// <para>If something changes before the next part begins, it is worked out again as if it had been so from the start, and as few move as can be. Those who came in addition count
    /// as they stood when this part began, so whoever has come since takes nobody's place.</para>
    /// </summary>
    /// <param name="since">When this part of the day began. The game is asked by that hour who may go where.</param>
    /// <param name="everyone">Everybody, in any order.</param>
    /// <returns>Whether it counts already. If not, <see cref="ITownRules.Shared"/> says when it does.</returns>
    public bool Share(double since, IEnumerable<Seeker> everyone)
    {
        Seeker[] sorted = [.. everyone];
        Array.Sort(sorted, static (one, other) => one.Turn != other.Turn ? one.Turn.CompareTo(other.Turn) : one.Draw != other.Draw ? one.Draw.CompareTo(other.Draw) : one.Who.CompareTo(other.Who));
        HashSet<ActorId> named = [];
        foreach (Seeker one in sorted)
            if (!named.Add(one.Who)) throw new ArgumentException($"{one.Who} can't have two places in '{this}'.", nameof(everyone));
        if (since != this.since)
        {
            givenUp.Clear();
            foreach (GuestEntry guest in guests.Values.ToArray()) guests[guest.Who] = guest with { Before = guest.Seat is not null };
        }
        (seekers, this.since, begins, working) = (sorted, since, true, null);
        bool counts = ShareOut();
        Tell();
        return counts;
    }

    /// <summary>Those for whom nothing on their list was free when the places were shared out.</summary>
    public IEnumerable<ActorId> Without => (seekers ?? []).Where(one => Of(one.Who) is null).Select(one => one.Who);

    /// <summary>
    /// Finds a place for somebody who comes in addition, because their house is gone or they are on the run. They get the first on their list that is free
    /// now, and keep it until they give it up (<see cref="GiveUp"/>) or it is gone. If two ask at one moment, the game asks for the one with the lower number first.
    /// </summary>
    /// <returns>Their place, or null when nothing on their list is free. Then they have the one of their usual day, if they had one. It is null too as long as the town
    /// waits (<see cref="Waits"/>). Then they are told as soon as they have one (<see cref="ITownRules.Moved"/>).</returns>
    public Seat? Ask(ActorId who, IReadOnlyList<Choice> choices, double at)
    {
        ArgumentNullException.ThrowIfNull(choices);
        GiveUp(who);
        Ready();
        Slots? found = null;
        if (Waits || !sharing!.Find(who, choices, at, out found))
        {
            guests.Add(who, new GuestEntry(who, null, at, choices, false));
            needsPlan |= !Waits;
            Wait();
            return null;
        }
        if (found is null) return null;
        Seat seat = found.SeatOf(found.TakeFirst());
        guests.Add(who, new GuestEntry(who, seat, at, choices, false));
        return seat;
    }

    /// <summary>Somebody who came in addition doesn't need their place any more. It is free from now on.</summary>
    public void GiveUp(ActorId who)
    {
        if (!guests.Remove(who, out GuestEntry? guest)) return;
        // Nobody who missed it when the places were shared out moves up now, nor after loading.
        if (guest is { Seat: Seat seat, Before: true })
        {
            givenUp.Add(seat);
            working = null;
        }
        if (guest.Seat is Seat had && !stale && !Waits) sharing?.Leave(had);
    }

    /// <summary>Somebody's place now, or null when they have none here. It only looks it up, so it doesn't matter who asks or when.</summary>
    public Seat? Of(ActorId who) => guests.TryGetValue(who, out GuestEntry? guest) && guest.Seat is Seat its ? its : usual.TryGetValue(who, out Seat seat) ? seat : null;

    /// <summary>How many places for this are free in a building now. Null while that isn't known (<see cref="Waits"/>).</summary>
    public int? Free(int building, GoodFor what)
    {
        Ready();
        return Waits ? null : sharing!.Free(building, what);
    }

    /// <summary>
    /// The nearest building in which a place for this is free now and that this person may use at that hour. Null when there is none, and while that isn't known
    /// (<see cref="Waits"/>, <see cref="Plan"/>).
    /// </summary>
    /// <param name="who">For whom.</param>
    /// <param name="what">What they want there.</param>
    /// <param name="from">Where they are, in the town's own coordinates.</param>
    /// <param name="at">When.</param>
    public Building? NearestFree(ActorId who, GoodFor what, Vector3 from, double at)
    {
        Ready();
        return !Waits && sharing!.Find(who, [new Choice(what, Near: from)], at, out Slots? found) && found is not null ? WithLess(found.Building) : null;
    }

    /// <summary>
    /// The very spot somebody has, with their feet on the floor and nothing solid before their eyes. If it turns out that nobody can stand there, they get another in the same
    /// house, and the last to come there goes on to the next on their list. There is one place less from then on. When the first one asks, all the spots for the same thing in that house are
    /// looked at, so that this happens before anybody has sat down.
    /// <para>Null when they have no place here, or as long as it isn't known up close.</para>
    /// </summary>
    public Spot? SpotOf(ActorId who)
    {
        while (Of(who) is Seat seat)
        {
            UpClose? seen = Look(seat.Building);
            if (Of(who) != seat) continue;
            // A guest who has just been loaded has a place already, though nobody has shared any out. It may turn out not to be there.
            if (seen is null || !seen.Order.TryGetValue(seat.For, out List<int>? order) || seat.Index >= order.Count) return null;
            int spot = order[seat.Index];
            if (seen.Waits[spot] && !all.IsReady(seen.Spots[spot].At)) return null;
            foreach (int one in order)
                if (seen.Waits[one] && all.IsReady(seen.Spots[one].At)) Check(seen, one);
            Settle();
            if (Of(who) != seat) continue;
            return seen.Bad(spot, less) ? null : seen.At[spot];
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
    /// them before holds until then, also in a save. A place that nobody could stand at is there again if they can now.
    /// </summary>
    public void LookAgain(Func<Spot, bool> where)
    {
        ArgumentNullException.ThrowIfNull(where);
        foreach (UpClose seen in close.Values)
            for (int i = 0; i < seen.Spots.Count; i++)
                if (!seen.Waits[i] && where(seen.Spots[i].At))
                {
                    if (seen.Bad(i, less)) less[(seen.Building, seen.Spots[i].For)].Again.Add(seen.Order[seen.Spots[i].For].IndexOf(i));
                    seen.Waits[i] = true;
                    all.Waits(this, seen, i);
                }
        // Where the spots of the others are isn't known now, so all of theirs that are bad are looked at when somebody comes near.
        foreach (((int building, _), Less found) in less)
            if (!close.ContainsKey(building)) found.Again.UnionWith(found.Bad);
        doorsteps.Clear();
    }

    /// <summary>
    /// Where somebody stands who has come out of a door, on real ground. Null when the ground there isn't loaded, when the plan isn't in, or when something solid leaves no room.
    /// From afar the plan has it (<see cref="TownDoor.Step"/>).
    /// </summary>
    public Spot? Doorstep(int building, string door)
    {
        if (doorsteps.TryGetValue((building, door), out Spot? known)) return known;
        if (Plan?.SiteOf(building) is not Site site) return null;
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
        TownState state = new(Name, guests.Count + givenUp.Count > 0 ? since : null)
        {
            Buildings = [.. buildingChanges.Values],
            Streets = [.. streetChanges.Values],
            WaysIn = [.. wayChanges.Values],
            Less = [.. less.Where(one => one.Value.Bad.Count > 0 || one.Value.Spots < SaidOf(one.Key)).OrderBy(one => one.Key.Building).ThenBy(one => one.Key.For.What, StringComparer.Ordinal).ThenBy(one => one.Key.For.Whom, StringComparer.Ordinal)
                .Select(one => new FoundLess(one.Key.Building, one.Key.For, one.Value.Spots, [.. one.Value.Bad], [.. one.Value.Again.Order()]))],
            Guests = [.. guests.Values],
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
        usual.Clear();
        untold.Clear();
        toldOf.Clear();
        (made, now, said, madePlan, plan, sharing, seekers, working) = (null, null, null, null, null, null, null, null);
        (stale, begins, tellShared, Waits) = (false, false, false, false);
    }

    /// <summary>Looks at one spot whose turn it is. False when its ground isn't there.</summary>
    internal bool CheckWaiting(UpClose seen, int spot)
    {
        if (!all.IsReady(seen.Spots[spot].At)) return false;
        Check(seen, spot);
        return true;
    }

    /// <summary>Works out who has which place, if something has changed, and tells those for whom it has.</summary>
    internal void Settle()
    {
        ShareAgain();
        Tell();
    }

    /// <summary>Goes on with sharing out, if that isn't finished. Without the plan it may have to wait.</summary>
    /// <param name="left">How many may still be asked in this step.</param>
    internal void GoOn(ref int left)
    {
        if (!Waits || left <= 0 || needsPlan && Plan is null) return;
        ShareOut(ref left);
        Tell();
    }

    private IReadOnlyList<Building> Made
    {
        get
        {
            if (made is not null) return made;
            IReadOnlyList<Building> buildings = all.Source.Buildings(Name);
            HashSet<int> numbers = [];
            foreach (Building building in buildings)
            {
                if (!numbers.Add(building.Number)) throw new InvalidOperationException($"'{this}' has two buildings {building.Number}.");
                Sensible(building.Number, building.Rooms);
            }
            return made = buildings;
        }
    }

    private void Sensible(int building, IReadOnlyList<RoomFor> rooms)
    {
        for (int i = 0; i < rooms.Count; i++)
        {
            if (rooms[i].Many < 0) throw new ArgumentException($"Building {building} of '{this}' can't be good for {rooms[i].Many} of {rooms[i].For}.");
            for (int j = 0; j < i; j++)
                if (rooms[i].For == rooms[j].For) throw new ArgumentException($"Building {building} of '{this}' says twice for how many it is good for {rooms[i].For}.");
        }
    }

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
                if (change?.Gone != true) all.Add(building.Number, change is null ? building : building with { Name = change.Name ?? building.Name, Kind = change.Kind ?? building.Kind, Rooms = change.Rooms ?? building.Rooms });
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

    /// <summary>A plan with all that was said since.</summary>
    private TownPlan AsItIs(TownPlan from)
    {
        WayIn[] added = [.. NewWaysIn(from)];
        TownPlan merged = new([.. SitesOf(from)], [.. from.Streets.Select(WithWhatLiesThere)],
            [.. from.WaysIn.Select(way => wayChanges.TryGetValue(way.Name, out WayInChange? change) ? Changed(way, change) : way), .. added]);
        return from.Given is not IReadOnlyList<StreetMeeting> given ? merged : merged with { Meetings = added.Length == 0 ? given : [.. given, .. from.Streets.SelectMany(street => Meet.Of(street, added))] };
    }

    private IEnumerable<Site> SitesOf(TownPlan from)
    {
        HashSet<int> anew = [.. buildingChanges.Values.Where(change => change.IsMoreThanName).Select(change => change.Number)];
        foreach (Site site in from.Sites)
            if (!anew.Contains(site.Number) && Said.ContainsKey(site.Number)) yield return site;
        foreach (int number in anew.Order())
            if (Said.ContainsKey(number) && all.Source.SiteOf(Name, number) is Site site)
                yield return site.Number == number ? site : throw new InvalidOperationException($"Building {number} of '{this}' was asked for, and {site.Number} came.");
    }

    private Street WithWhatLiesThere(Street street)
    {
        Narrow[] lies = [.. streetChanges.Values.Where(change => change.Street == street.Name).Select(change => change.Leaves).OfType<Narrow>()];
        return lies.Length == 0 ? street : street with { Narrows = [.. street.Narrows, .. lies] };
    }

    private static WayIn Changed(WayIn way, WayInChange change) =>
        way with { At = change.At ?? way.At, Width = change.Width ?? way.Width, Height = change.Height ?? way.Height, Open = change.Open ?? way.Open };

    private IEnumerable<WayIn> NewWaysIn(TownPlan from)
    {
        foreach (WayInChange change in wayChanges.Values)
            if (change is { At: Spot at, Width: float width } && !from.WaysIn.Any(way => way.Name == change.Name))
                yield return new WayIn(change.Name, at, width, change.Height ?? float.PositiveInfinity, change.Open ?? true);
    }

    /// <summary>Forgets what was found in a building, because it isn't as it was. If somebody is near to it, its spots are asked for at once.</summary>
    private void AskAnew(int building)
    {
        bool near = close.Remove(building, out UpClose? was);
        // What lies in the open is all over the town. Whatever is still there is as it was.
        Dictionary<TownSpot, (bool Bad, Spot At)> known = [];
        if (was is not null)
        {
            was.Gone = true;
            if (building == Building.OpenAir)
                for (int i = 0; i < was.Spots.Count; i++)
                    if (!was.Waits[i]) known.TryAdd(was.Spots[i], (was.Bad(i, less), was.At[i]));
        }
        foreach ((int, GoodFor) key in less.Keys.Where(key => key.Building == building).ToArray()) less.Remove(key);
        if (near) Open(building, known);
    }

    private UpClose? Look(int building)
    {
        if (close.TryGetValue(building, out UpClose? seen)) return seen;
        seen = Open(building);
        Settle();
        return seen;
    }

    private UpClose? Open(int building, Dictionary<TownSpot, (bool Bad, Spot At)>? known = null)
    {
        if (!Said.TryGetValue(building, out Building? house) || all.Source.Spots(Name, building) is not IReadOnlyList<TownSpot> spots) return null;
        UpClose seen = new(building, spots);
        close.Add(building, seen);
        foreach (RoomFor room in house.Rooms)
        {
            int many = seen.Order.TryGetValue(room.For, out List<int>? order) ? order.Count : 0;
            if (!less.TryGetValue((building, room.For), out Less? found)) less.Add((building, room.For), found = new Less());
            int before = found.Many(room.Many);
            found.Bad.RemoveAll(index => index >= many);
            found.Spots = many;
            stale |= found.Many(room.Many) != before;
        }
        for (int i = 0; i < spots.Count; i++)
            if (known?.TryGetValue(spots[i], out (bool Bad, Spot At) its) == true) Found(seen, i, its.Bad ? null : its.At);
            else if (!seen.Bad(i, less) || less[(building, spots[i].For)].Again.Contains(seen.Order[spots[i].For].IndexOf(i))) all.Waits(this, seen, i);
            else seen.Waits[i] = false;
        return seen;
    }

    private void Check(UpClose seen, int spot)
    {
        TownSpot named = seen.Spots[spot];
        // What lies in the open may be right beside it, on a porch or in front of a stall.
        if (named.At.Place == Name && !close.ContainsKey(Building.OpenAir)) Open(Building.OpenAir);
        List<(UpClose Of, int Spot, float Apart)>? about = null;
        Found(seen, spot, all.Check(named, to => KeepsToItself(seen, spot, to, about ??= About(seen, spot))));
    }

    private void Found(UpClose seen, int spot, Spot? found)
    {
        TownSpot named = seen.Spots[spot];
        (seen.Waits[spot], seen.At[spot]) = (false, found ?? named.At);
        // One that the building isn't said to be good for is nobody's.
        if (!less.TryGetValue((seen.Building, named.For), out Less? those)) return;
        int index = seen.Order[named.For].IndexOf(spot);
        those.Again.Remove(index);
        if (found is not null ? !those.Bad.Remove(index) : those.Bad.Contains(index)) return;
        if (found is null) those.Bad.Add(index);
        (now, stale) = (null, true);
    }

    /// <summary>The spots that one that is moved could come near to, in whichever building.</summary>
    private List<(UpClose, int, float)> About(UpClose seen, int spot)
    {
        Spot own = seen.Spots[spot].At;
        List<(UpClose, int, float)> about = [];
        foreach (UpClose other in close.Values)
            for (int i = 0; i < other.Spots.Count; i++)
                if ((other != seen || i != spot) && other.Spots[i].At is Spot its && its.Place == own.Place && Flat(its.Feet, own.Feet) is float apart && apart < Reach) about.Add((other, i, apart));
        return about;
    }

    /// <summary>
    /// Whether a point is far enough on this spot's own side of every other spot. So two that are moved never come together, whichever was looked
    /// at first. The point that was named is always its own.
    /// </summary>
    private bool KeepsToItself(UpClose seen, int spot, in Spot to, List<(UpClose Of, int Spot, float Apart)> about)
    {
        TownSpot own = seen.Spots[spot];
        if (to.Place != own.At.Place) return true;
        BodySize size = all.SizeOf(own);
        float moved = Flat(to.Feet, own.At.Feet);
        foreach ((UpClose of, int i, float apart) in about)
        {
            Spot other = of.Spots[i].At;
            if (MathF.Abs(other.Feet.Y - to.Feet.Y) >= size.Height) continue;
            if (apart == 0)
            {
                // Of two on one point the first has it, and the other goes where there is room beside it.
                if (of.Building != seen.Building ? of.Building > seen.Building : i > spot) continue;
                if (moved < size.Radius + all.SizeOf(of.Spots[i]).Radius) return false;
            }
            else if (moved > 0)
            {
                float far = Flat(to.Feet, other.Feet);
                if ((far * far - moved * moved) / (2 * apart) < MathF.Min(size.Radius, apart / 2)) return false;
                // The spots of another building may not have been known when this one's were moved.
                if (of != seen && !of.Waits[i] && !of.Bad(i, less) && Flat(to.Feet, of.At[i].Feet) < size.Radius + all.SizeOf(of.Spots[i]).Radius) return false;
            }
        }
        return true;
    }

    private static float Flat(Vector3 one, Vector3 other) => Vector2.Distance(new(one.X, one.Z), new(other.X, other.Z));

    /// <summary>Has the places counted, if nobody has yet.</summary>
    private void Ready()
    {
        if (sharing is null && !Waits) ShareOut();
        else ShareAgain();
        Tell();
    }

    private void ShareAgain()
    {
        if (!stale) return;
        now = null;
        // Nobody has asked yet who has which place, or it is to be shared out before anybody can.
        if (sharing is null && !Waits && (since is not null || guests.Count == 0)) stale = false;
        else
        {
            working = null;
            ShareOut();
        }
    }

    private bool ShareOut()
    {
        int left = all.AskedAtOnce;
        return ShareOut(ref left);
    }

    private void Wait()
    {
        if (Waits) return;
        Waits = true;
        all.WaitForPlan(this);
    }

    /// <summary>
    /// Works out who has which place, by what is known now, and has it count when that is finished. False when it isn't yet, because the plan isn't in or there are too many for one step.
    /// Then those whose place isn't there any more have none until it is.
    /// </summary>
    /// <param name="left">How many may be asked now.</param>
    private bool ShareOut(ref int left)
    {
        bool from = working is null;
        (stale, needsPlan) = (false, false);
        if (Work(ref left) is not var (next, visitors))
        {
            Wait();
            if (!from) return false;
            foreach ((ActorId who, Seat seat) in usual)
                if (!IsThere(seat))
                {
                    Untold(who);
                    usual.Remove(who);
                }
            foreach (GuestEntry guest in guests.Values.ToArray())
                if (guest.Seat is Seat its && !IsThere(its))
                {
                    Untold(guest.Who);
                    guests[guest.Who] = guest with { Seat = null };
                }
            return false;
        }
        Waits = false;
        foreach (GuestEntry guest in guests.Values)
            if (visitors.GetValueOrDefault(guest.Who)?.Seat != guest.Seat) Untold(guest.Who);
        // Where the day has somebody when a part of it begins is for the game to ask.
        if (!begins)
        {
            foreach ((ActorId who, Seat was) in usual)
                if (!next.Usual.TryGetValue(who, out Seat has) || has != was) Untold(who);
            foreach (ActorId who in next.Usual.Keys)
                if (!usual.ContainsKey(who)) Untold(who);
        }
        tellShared |= begins;
        (sharing, usual, guests, begins) = (next, next.Usual, visitors, false);
        return true;

        void Untold(ActorId who)
        {
            if (toldOf.TryAdd(who, Of(who))) untold.Enqueue(who);
        }
    }

    private bool IsThere(in Seat seat) => SaidOf((seat.Building, seat.For)) is > 0 and int many
        && (less.TryGetValue((seat.Building, seat.For), out Less? found) ? seat.Index < found.Within(many) && !found.Bad.Contains(seat.Index) : seat.Index < many);

    /// <summary>
    /// Shares everything out from the start. It changes nothing here, and goes by nothing but what a save has and who was named, so a loaded game comes to the same.
    /// <para>First as the town was made, then with what was said of it since, and then with what was found up close. Each time those who can keep the place they had before that do,
    /// so a house that burns, or a chair that nobody can sit on, moves few.</para>
    /// </summary>
    private (Sharing, OrderedDictionary<ActorId, GuestEntry>)? Work(ref int left)
    {
        if (working is null)
        {
            working = Begin();
            // In a large town that was enough for one step.
            if (seekers?.Length > left) left = 0;
        }
        for (bool finished = false; !finished;)
        {
            working.Now ??= working.Earlier.TryDequeue(out Func<Sharing>? earlier) ? earlier() : working.Last;
            if (!working.Now.Fill(seekers ?? [], since ?? 0, working.Before, ref left))
            {
                needsPlan = left > 0;
                return null;
            }
            finished = working.Now == working.Last;
            (working.Before, working.Now) = (working.Now, null);
        }
        (Sharing last, HashSet<ActorId> stay) = (working.Last, working.Stay);
        working = null;
        foreach (Seat seat in givenUp) last.Leave(seat);
        OrderedDictionary<ActorId, GuestEntry> visitors = [];
        List<GuestEntry> lost = [];
        foreach (GuestEntry guest in guests.Values)
        {
            visitors.Add(guest.Who, guest);
            if (guest.Before ? !stay.Contains(guest.Who) : guest.Seat is not Seat seat || !last.Take(seat)) lost.Add(guest);
        }
        // Before the places of a day are shared out after loading, nobody gets another.
        if (seekers is null && since is not null) return (last, visitors);
        foreach (GuestEntry guest in lost)
        {
            if (!last.Find(guest.Who, guest.Choices, Math.Max(guest.At, since ?? guest.At), out Slots? found))
            {
                needsPlan = true;
                return null;
            }
            if (found is null) visitors.Remove(guest.Who);
            else visitors[guest.Who] = guest with { Seat = found.SeatOf(found.TakeFirst()), Before = false };
        }
        return (last, visitors);
    }

    private Working Begin()
    {
        Sharing last = new(this, all.Rules, Said.Values, () => Plan, less);
        // A guest whose place isn't there any more takes nobody else's, from the start. Once they have another they are one of those who came since, and after loading nothing else is known of them.
        HashSet<ActorId> stay = [.. guests.Values.Where(guest => guest is { Before: true, Seat: Seat seat } && last.Take(seat)).Select(guest => guest.Who)];
        foreach (Seat seat in givenUp) last.Take(seat);
        Queue<Func<Sharing>> earlier = [];
        if (seekers is { Length: > 0 })
        {
            if (buildingChanges.Values.Any(change => change.IsMoreThanName)) earlier.Enqueue(() => With(new(this, all.Rules, Made.OrderBy(building => building.Number), () => Plan is null ? null : madePlan)));
            if (less.Any(one => one.Value.Many(int.MaxValue) < SaidOf(one.Key) || one.Value.Bad.Count > 0)) earlier.Enqueue(() => With(new(this, all.Rules, Said.Values, () => Plan)));
        }
        return new Working(earlier, last, stay);

        Sharing With(Sharing stage)
        {
            foreach (ActorId who in stay) stage.Take(guests[who].Seat!.Value);
            foreach (Seat seat in givenUp) stage.Take(seat);
            return stage;
        }
    }

    /// <summary>
    /// Tells everybody whose place isn't the one they were told of last. Whoever is told may say or ask something, and then the others hear only where they are in the end.
    /// </summary>
    private void Tell()
    {
        if (tellShared)
        {
            tellShared = false;
            all.Rules.Shared(this);
        }
        while (untold.TryDequeue(out ActorId who))
            if (toldOf.Remove(who, out Seat? was) && Of(who) is var has && has != was) all.Rules.Moved(who, this, was, has);
    }
}

/// <summary>Who has which place, while that is being worked out.</summary>
/// <param name="Earlier">How it was with more room, one after the other. They are only made when it is their turn.</param>
/// <param name="Last">How it is now.</param>
/// <param name="Stay">The guests who had their place when this part of the day began and keep it.</param>
internal sealed record Working(Queue<Func<Sharing>> Earlier, Sharing Last, HashSet<ActorId> Stay)
{
    /// <summary>The one it is at, and the one that is finished.</summary>
    internal Sharing? Now { get; set; }
    internal Sharing? Before { get; set; }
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
