using System.Numerics;
using System.Runtime.ExceptionServices;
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

    /// <summary>Of how many spots for one thing in one building all are looked at when somebody needs the first. Where there are more, each is looked at when somebody needs it.</summary>
    private const int LookedAtOnce = 24;

    // What was said of it that differs from how it was made.
    private readonly SortedDictionary<int, BuildingChange> buildingChanges = [];
    private readonly SortedDictionary<string, StreetChange> streetChanges = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, WayInChange> wayChanges = new(StringComparer.Ordinal);
    private readonly Dictionary<(int Building, GoodFor For), Less> less = [];

    // What the source has said, and the same as it is now.
    private IReadOnlyList<Building>? made, now;
    private SortedDictionary<int, Building>? said;
    private TownPlan? plan;
    private readonly SortedDictionary<int, UpClose> close = [];
    private readonly Dictionary<(int Building, string Door), Spot?> doorsteps = [];

    // Where buildings stand that the game has said something about.
    private readonly Dictionary<int, Standing> elsewhere = [];

    // Whether the places have still to be laid out as the town is now.
    private bool isMadeAnew;

    // Which spots there are in each square of the town, of those that are known up close.
    private readonly Dictionary<(string Place, int X, int Z), List<(UpClose Of, int Spot)>> squares = [];

    // Buildings that turned out to have more or less room, and whom that moves isn't worked out yet.
    private readonly SortedSet<int> differ = [];

    private readonly Seating seating;

    // What the game is still to be told of what it has said, and who of those who relied on something.
    private readonly Queue<(TownChange Change, ActorId? Who)> untold = [];
    private readonly List<(ActorId Who, string What)> relying = [];

    internal Town(Towns all, string name, TownState? saved)
    {
        (this.all, Name, seating) = (all, name, new Seating(this, all));
        foreach (BuildingChange change in saved?.Buildings ?? []) buildingChanges[change.Number] = change;
        foreach (StreetChange change in saved?.Streets ?? []) streetChanges[change.Name] = change;
        foreach (WayInChange change in saved?.WaysIn ?? []) wayChanges[change.Name] = change;
        foreach (FoundLess found in saved?.Less ?? []) less[(found.Building, found.For)] = new Less { Spots = found.Spots, Bad = [.. found.Bad], Again = [.. found.Again], HasSpare = true };
        seating.Restore(saved);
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

    /// <summary>The same as the game says it from afar, whatever was found up close.</summary>
    internal Building? SaidOf(int number) => Said.GetValueOrDefault(number);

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
    public TownPlan? Plan => plan ??= IsPlanned ? AsItIs(Laying.Plan!) : null;

    /// <summary>The ways in through which something of this size gets now, in metres. Null while the plan isn't in.</summary>
    public IEnumerable<WayIn>? WaysIn(float width, float height = 0) => Plan?.WaysIn.Where(way => way.Lets(width, height));

    /// <summary>
    /// The one place where the game says that something in the town has changed: a house has burnt, a gate has shut, a wall has a hole. Whoever
    /// asks from now on gets the new answer, and those who were counting on the old one are told (<see cref="ITownRules"/>).
    /// <para>While the plan isn't in, nobody can tell whether there is such a street or way in. If there turns out to be none, what was said of it makes no difference.</para>
    /// </summary>
    public void Say(TownChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        seating.Guard();
        string? named = null, alsoNamed = null;
        HashSet<int> anew = [];
        ExceptionDispatchInfo? wrong = null;
        switch (change)
        {
            case BuildingChange of:
                if (!Made.Any(building => building.Number == of.Number)) throw new KeyNotFoundException($"'{this}' has no building {of.Number}.");
                if (of.Rooms is not null) Sensible(of.Number, of.Rooms);
                seating.LayOutLoaded(runs: false);
                BuildingChange? was = buildingChanges.GetValueOrDefault(of.Number);
                if (of.SaysNothing) buildingChanges.Remove(of.Number);
                else buildingChanges[of.Number] = of with { Rooms = of.Rooms is null ? null : [.. of.Rooms] };
                if (said is not null)
                {
                    said.Remove(of.Number);
                    if (WithWhatWasSaid(made!.First(building => building.Number == of.Number)) is Building building) said.Add(of.Number, building);
                }
                (now, plan) = (null, null);
                differ.Add(of.Number);
                // Another name over the door changes nothing inside.
                if (of.IsMoreThanName || was?.IsMoreThanName == true) anew.Add(of.Number);
                break;
            case StreetChange of:
                if (of.Leaves is Narrow leaves && !(IsLength(leaves.Width) && leaves.From <= leaves.To && double.IsFinite(leaves.From) && double.IsFinite(leaves.To))) throw new ArgumentException($"'{of.Name}' can't leave {leaves}.", nameof(change));
                (named, alsoNamed) = (of.Street, streetChanges.GetValueOrDefault(of.Name)?.Street);
                if (PlanIfItCan(out wrong)?.Streets.Any(street => street.Name == of.Street) == false) throw new KeyNotFoundException($"'{this}' has no street '{of.Street}'.");
                if (of.Leaves is null) streetChanges.Remove(of.Name);
                else streetChanges[of.Name] = of;
                plan = null;
                break;
            case WayInChange of:
                named = of.Name;
                if (!IsLength(of.Width ?? 0) || !IsLength(of.Height ?? 0)) throw new ArgumentException($"'{named}' can't be {of.Width} wide and {of.Height} high.", nameof(change));
                if (wayChanges.GetValueOrDefault(named) is { At: not null } gap && !of.SaysNothing) of = of with { At = of.At ?? gap.At, Width = of.Width ?? gap.Width, Height = of.Height ?? gap.Height };
                else if (!of.SaysNothing && of.At is null && PlanIfItCan(out wrong)?.WaysIn.Any(way => way.Name == named) == false) throw new KeyNotFoundException($"'{this}' has no way in '{named}'.");
                if (of.At is not null && of.Width is null) throw new ArgumentException($"'{named}' wasn't there before, so how wide is it?", nameof(change));
                if (of.SaysNothing) wayChanges.Remove(named);
                else wayChanges[named] = of;
                plan = null;
                break;
            case MadeAnew of:
                // The game may throw here, and then nothing has changed.
                seating.LayOutLoaded(runs: false);
                IReadOnlyList<Building> next = AskForBuildings();
                SortedDictionary<int, Building>? before = said;
                (made, now, said, plan) = (next, null, null, null);
                LayAnew();
                isMadeAnew = true;
                if (of.Buildings is not null) anew.UnionWith(of.Buildings);
                else anew.UnionWith([.. close.Keys, .. less.Keys.Select(key => key.Building), .. Said.Keys]);
                // Whoever has a place in one that the game forgot to name must not keep it if it isn't there.
                foreach ((int number, Building had) in before ?? [])
                    if (!Said.TryGetValue(number, out Building? has) || !has.Rooms.SequenceEqual(had.Rooms)) anew.Add(number);
                if (before is not null) anew.UnionWith(Said.Keys.Where(number => !before.ContainsKey(number)));
                break;
        }
        doorsteps.Clear();
        untold.Enqueue((change, null));
        foreach (ActorId who in relying.Where(one => one.What == named || one.What == alsoNamed || change is MadeAnew).Select(one => one.Who).Distinct()) untold.Enqueue((change, who));
        // If the game throws from here on, it is told in the next step.
        all.GoesOn(this);
        wrong?.Throw();
        AskAnew(anew);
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
    /// (<see cref="Towns.AskedAtOnce"/>). Until it is, everybody has what they had, if that is still there. Nobody guesses, and whatever happens in the meantime waits for its turn, so it comes
    /// out as if the plan had been there.
    /// </summary>
    public bool Waits => seating.Waits || seating.Owes;

    /// <summary>
    /// Shares out the town's places for a part of the day, to everyone at once whose day would bring them there, near or far. Say it when a
    /// part of the day begins, and after loading for the part that has begun, with the same people. It comes out the same each time.
    /// <para>Somebody who has been called away is among them too. They keep their place, and it stays empty.</para>
    /// <para>If something changes before the next part begins, only those move who have lost their place, and they get what is free. If nothing is, somebody who came in addition since this part
    /// began makes room for them. Nobody goes back before the next part, also when their house stands again.</para>
    /// </summary>
    /// <param name="since">When this part of the day began. The game is asked by that hour who may go where.</param>
    /// <param name="everyone">Everybody, in any order.</param>
    /// <returns>Whether it counts already. If not, <see cref="ITownRules.Shared"/> says when it does.</returns>
    public bool Share(double since, IEnumerable<Seeker> everyone)
    {
        if (!double.IsFinite(since)) throw new ArgumentOutOfRangeException(nameof(since));
        // The lists are the game's, and it may use them for something else.
        Seeker[] sorted = [.. everyone.Select(one => one with { Choices = [.. one.Choices ?? throw new ArgumentException($"Where would {one.Who} be?", nameof(everyone))] })];
        Array.Sort(sorted, static (one, other) => one.Turn != other.Turn ? one.Turn.CompareTo(other.Turn) : one.Draw != other.Draw ? one.Draw.CompareTo(other.Draw) : one.Who.CompareTo(other.Who));
        HashSet<ActorId> named = [];
        foreach (Seeker one in sorted)
            if (!named.Add(one.Who)) throw new ArgumentException($"{one.Who} can't have two places in '{this}'.", nameof(everyone));
        bool counts = seating.Share(since, sorted);
        Tell();
        return counts;
    }

    /// <summary>Those whose day it is and who have no place, because nothing on their list was free.</summary>
    public IEnumerable<ActorId> Without => seating.Without;

    /// <summary>
    /// Finds a place for somebody who comes in addition, because their house is gone or they are on the run. They get the first on their list that is free
    /// now, and keep it until they give it up (<see cref="GiveUp"/>) or it is gone. If two ask at one moment, the game asks for the one with the lower number first.
    /// </summary>
    /// <returns>Their place, or null when nothing on their list is free. Then they have the one of their usual day, if they had one. It is null too as long as the town
    /// waits (<see cref="Waits"/>). Then they are told as soon as they have one (<see cref="ITownRules.Moved"/>).</returns>
    public Seat? Ask(ActorId who, IReadOnlyList<Choice> choices, double at)
    {
        ArgumentNullException.ThrowIfNull(choices);
        if (!double.IsFinite(at)) throw new ArgumentOutOfRangeException(nameof(at));
        seating.Ask(who, [.. choices], at);
        Tell();
        return seating.OfGuest(who);
    }

    /// <summary>Somebody who came in addition doesn't need their place any more. It is free from now on, and nobody moves up into it before the next part of the day.</summary>
    public void GiveUp(ActorId who)
    {
        seating.GiveUp(who);
        Tell();
    }

    /// <summary>Somebody's place now, or null when they have none here. It only looks it up, so it doesn't matter who asks or when.</summary>
    public Seat? Of(ActorId who) => seating.Of(who);

    /// <summary>
    /// The place somebody's usual day has for them, also while they are somewhere else. Null when they have none here.
    /// </summary>
    public Seat? UsualOf(ActorId who) => seating.OfUsual(who);

    /// <summary>What somebody has asked for in addition here (<see cref="Ask"/>), or null when that is nothing. They have no place yet as long as the town waits.</summary>
    public GuestEntry? GuestOf(ActorId who) => seating.GuestOf(who) is not GuestEntry guest ? null : seating.OfGuest(who) is var seat && seat == guest.Seat ? guest : guest with { Seat = seat };

    /// <summary>How many places for this are free in a building now. Null while that isn't known (<see cref="Waits"/>).</summary>
    public int? Free(int building, GoodFor what)
    {
        int? free = seating.Free(building, what);
        Tell();
        return free;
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
        Building? nearest = seating.NearestFree(who, new Choice(what, Near: from), at);
        Tell();
        return nearest;
    }

    /// <summary>
    /// The very spot somebody has, with their feet on the floor and nothing solid before their eyes. If it turns out that nobody can stand there, they get another in the same
    /// house, and the last to come there goes on to the next on their list. There is one place less from then on. When the first one asks, all the spots for the same thing in that house are
    /// looked at, so that this happens before anybody has sat down. Only where there are very many, such as in the open air, each is looked at by itself.
    /// <para>Null when they have no place here, or as long as it isn't known up close.</para>
    /// </summary>
    public Spot? SpotOf(ActorId who) => Found(who) is var (seen, spot) ? seen.At[spot] : null;

    /// <summary>
    /// Where they sit or lie once they have come to their spot (<see cref="SpotOf"/>). It is just as the game named it, also where the spot itself was moved a little to find room. Null where one
    /// stands, and whenever there is no spot.
    /// </summary>
    public Rest? RestOf(ActorId who) => Found(who) is var (seen, spot) ? seen.Spots[spot].Rest : null;

    /// <summary>What the game called the spot they have (<see cref="SpotOf"/>), so that it can say what one does there. Null whenever there is no spot.</summary>
    public string? NameOf(ActorId who) => Found(who) is var (seen, spot) ? seen.Spots[spot].Name : null;

    /// <summary>The spot somebody has among those of its house, once it has been looked at.</summary>
    private (UpClose Seen, int Spot)? Found(ActorId who)
    {
        seating.Guard();
        while (Of(who) is Seat seat)
        {
            UpClose? seen = Look(seat.Building);
            if (Of(who) != seat) continue;
            // A guest who has just been loaded has a place already, though nobody has shared any out. It may turn out not to be there.
            if (seen is null || !seen.Order.TryGetValue(seat.For, out List<int>? order) || seat.Index >= order.Count) return null;
            int spot = order[seat.Index];
            if (seen.Waits[spot] && !all.IsReady(seen.Spots[spot].At)) return null;
            if (seen.Gone) continue;
            if (seen.Waits[spot]) Check(seen, spot);
            if (order.Count <= LookedAtOnce)
                foreach (int one in order)
                    if (seen.Waits[one] && all.IsReady(seen.Spots[one].At)) Check(seen, one);
            Settle();
            // Whoever was told may have said something of this very house.
            if (seen.Gone || Of(who) != seat) continue;
            return seen.Bad(spot, less) ? null : (seen, spot);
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
        (IReadOnlyList<GuestEntry> guests, IReadOnlyList<PlacedEntry> placed) = (seating.ReadGuests(), seating.ReadPlaced());
        TownState state = new(Name, guests.Count + placed.Count > 0 ? seating.Since : null)
        {
            Buildings = [.. buildingChanges.Values],
            Streets = [.. streetChanges.Values],
            WaysIn = [.. wayChanges.Values],
            Less = [.. less.Where(one => one.Value.Bad.Count > 0 || one.Value.Spots < SaidOf(one.Key) || one.Value.HasSpare && one.Value.Spots > SaidOf(one.Key)).OrderBy(one => one.Key.Building).ThenBy(one => one.Key.For.What, StringComparer.Ordinal).ThenBy(one => one.Key.For.Whom, StringComparer.Ordinal)
                .Select(one => new FoundLess(one.Key.Building, one.Key.For, one.Value.Spots, [.. one.Value.Bad], [.. one.Value.Again.Order()]))],
            Guests = guests,
            Placed = placed,
        };
        return state.Buildings.Count + state.Streets.Count + state.WaysIn.Count + state.Less.Count + state.Guests.Count + state.Placed.Count > 0 ? state : null;
    }

    /// <summary>Lets go of all that can be asked for again.</summary>
    internal void Forget()
    {
        seating.Forget();
        foreach (UpClose seen in close.Values) seen.Gone = true;
        close.Clear();
        squares.Clear();
        doorsteps.Clear();
        differ.Clear();
        (made, now, said, plan, isMadeAnew) = (null, null, null, null, false);
        LayAnew();
    }

    /// <summary>Looks at one spot whose turn it is. False when its ground isn't there.</summary>
    internal bool CheckWaiting(UpClose seen, int spot)
    {
        if (!all.IsReady(seen.Spots[spot].At)) return false;
        Check(seen, spot);
        return true;
    }

    /// <summary>Moves those whose place turned out not to be there, and tells them.</summary>
    internal void Settle()
    {
        if (differ.Count > 0 || isMadeAnew) TakeIn();
        Tell();
    }

    /// <summary>Goes on with sharing out, if that isn't finished. Without the plan it may have to wait.</summary>
    /// <param name="left">How many may still be asked in this step.</param>
    internal void GoOn(ref int left)
    {
        if (differ.Count > 0 || isMadeAnew) TakeIn();
        seating.GoOn(ref left);
        Tell();
    }

    /// <summary>Whether its plan is in. The source is asked for it if it wasn't.</summary>
    internal bool IsPlanned => (Laying.Plan ??= all.Source.Plan(Name)) is not null;

    /// <summary>How the town is laid out now.</summary>
    internal Laying Laying { get; private set; } = new(new Dictionary<int, Standing>());

    private void LayAnew()
    {
        elsewhere.Clear();
        Laying = new(buildingChanges.Keys.Where(IsSaidOf).ToDictionary(number => number, StandingOf));
    }

    /// <summary>Whether the game has said something of a building, so that it may stand elsewhere than in the plan.</summary>
    private bool IsSaidOf(int building) => buildingChanges.TryGetValue(building, out BuildingChange? change) && change.IsMoreThanName;

    private Standing StandingOf(int building)
    {
        if (elsewhere.TryGetValue(building, out Standing? its)) return its;
        elsewhere.Add(building, its = new Standing(buildingChanges[building]));
        return its;
    }

    /// <summary>Where that is.</summary>
    internal Site? Find(Standing its, TownPlan plan)
    {
        if (its.IsKnown) return its.Site;
        Site? site = all.Source.SiteOf(Name, its.Change, plan);
        if (site is not null && site.Number != its.Change.Number) throw new InvalidOperationException($"Building {its.Change.Number} of '{this}' was asked for, and {site.Number} came.");
        (its.Site, its.IsKnown) = (site, true);
        return site;
    }

    /// <summary>The plan, to see whether there is what somebody speaks of. If the game throws, what it has said counts all the same.</summary>
    private TownPlan? PlanIfItCan(out ExceptionDispatchInfo? wrong)
    {
        wrong = null;
        try
        {
            return Plan;
        }
        catch (Exception thrown)
        {
            wrong = ExceptionDispatchInfo.Capture(thrown);
            return null;
        }
    }

    /// <summary>All its buildings, with their places as they are now.</summary>
    internal IEnumerable<Changed> AllAsTheyAre()
    {
        differ.Clear();
        return Said.Keys.Select(number => AsItIs(number, true));
    }

    private Changed AsItIs(int number, bool anew)
    {
        if (!Said.TryGetValue(number, out Building? building)) return new Changed(number, null, [], anew, null);
        return new Changed(number, WithLess(building), [.. building.Rooms.Select(room => less.TryGetValue((number, room.For), out Less? found)
            ? new Room(room.For, found.Many(room.Many), found.Within(room.Many), [.. found.Bad]) : new Room(room.For, room.Many, room.Many, []))], anew, IsSaidOf(number) ? StandingOf(number) : null);
    }

    /// <summary>A building has turned out to have more or less room. If the game throws before that is dealt with, it is in the next step.</summary>
    private bool IsOtherwise(int building)
    {
        all.GoesOn(this);
        return differ.Add(building);
    }

    /// <summary>Has whoever is in a building that isn't as it was move, if they must.</summary>
    private void TakeIn(HashSet<int>? anew = null)
    {
        if (anew is not null) differ.UnionWith(anew);
        if (differ.Count == 0 && !isMadeAnew) return;
        Changed[] buildings = [.. differ.Select(number => AsItIs(number, anew?.Contains(number) == true))];
        differ.Clear();
        isMadeAnew = false;
        seating.Change(buildings);
    }

    /// <summary>Tells the game what has changed, and then everybody who has another place. Each is told once, also if the game throws or says something more in between.</summary>
    private void Tell()
    {
        while (untold.TryDequeue(out (TownChange Change, ActorId? Who) one))
            if (one.Who is not ActorId who) all.Rules.Changed(this, one.Change);
            else if (relying.Exists(its => its.Who == who)) all.Rules.ReliedOn(who, this, one.Change);
        seating.Tell();
    }

    private static bool IsLength(float metres) => metres >= 0 && float.IsFinite(metres);

    private IReadOnlyList<Building> Made => made ??= AskForBuildings();

    private Building[] AskForBuildings()
    {
        // The list is the game's, and it may use it for something else.
        Building[] buildings = [.. all.Source.Buildings(Name)];
        HashSet<int> numbers = [];
        foreach (Building building in buildings)
        {
            if (!numbers.Add(building.Number)) throw new InvalidOperationException($"'{this}' has two buildings {building.Number}.");
            Sensible(building.Number, building.Rooms);
        }
        return buildings;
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
                if (WithWhatWasSaid(building) is Building its) all.Add(building.Number, its);
            return said = all;
        }
    }

    private Building? WithWhatWasSaid(Building building)
    {
        BuildingChange? change = buildingChanges.GetValueOrDefault(building.Number);
        return change is null ? building : change.Gone ? null : building with { Name = change.Name ?? building.Name, Kind = change.Kind ?? building.Kind, Rooms = change.Rooms ?? building.Rooms };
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
            [.. from.WaysIn.Select(way => wayChanges.TryGetValue(way.Name, out WayInChange? change) ? Changed(way, change) : way), .. added]) { Walls = from.Walls };
        return from.Given is not IReadOnlyList<StreetMeeting> given ? merged : merged with { Meetings = added.Length == 0 ? given : [.. given, .. from.Streets.SelectMany(street => Meet.Of(street, added))] };
    }

    private IEnumerable<Site> SitesOf(TownPlan from)
    {
        HashSet<int> anew = [.. buildingChanges.Values.Where(change => change.IsMoreThanName).Select(change => change.Number)];
        foreach (Site site in from.Sites)
            if (!anew.Contains(site.Number) && Said.ContainsKey(site.Number)) yield return site;
        foreach (int number in anew.Order())
            if (Said.ContainsKey(number) && Find(StandingOf(number), from) is Site site) yield return site;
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

    /// <summary>
    /// Forgets what was found in these buildings, because they aren't as they were, and has whoever is there move if they must. If somebody is near to one, its spots are asked for at once.
    /// </summary>
    private void AskAnew(HashSet<int> buildings)
    {
        differ.UnionWith(buildings);
        SortedDictionary<int, UpClose> near = [];
        foreach (int building in buildings)
        {
            elsewhere.Remove(building);
            if (!close.Remove(building, out UpClose? was)) continue;
            near.Add(building, was);
            was.Gone = true;
            for (int i = 0; i < was.Spots.Count; i++) squares[SquareOf(was.Spots[i].At)].Remove((was, i));
        }
        // What lies in the open is all over the town. Whatever is still there is as it was.
        Dictionary<TownSpot, Queue<Spot?>> known = [];
        if (near.TryGetValue(Building.OpenAir, out UpClose? open))
            for (int i = 0; i < open.Spots.Count; i++)
                if (!open.Waits[i])
                {
                    if (!known.TryGetValue(open.Spots[i], out Queue<Spot?>? alike)) known.Add(open.Spots[i], alike = []);
                    alike.Enqueue(open.Bad(i, less) ? null : open.At[i]);
                }
        foreach ((int, GoodFor) key in less.Keys.Where(key => buildings.Contains(key.Building)).ToArray()) less.Remove(key);
        try
        {
            foreach (int building in near.Keys) Open(building, building == Building.OpenAir ? known : null);
        }
        finally
        {
            // Also when the game has thrown. Its spots are asked for again when somebody needs them.
            TakeIn(buildings);
        }
    }

    private UpClose? Look(int building)
    {
        if (close.TryGetValue(building, out UpClose? seen)) return seen;
        seating.Guard();
        seating.LayOutLoaded(runs: true);
        Open(building);
        Settle();
        return close.GetValueOrDefault(building);
    }

    private UpClose? Open(int building, Dictionary<TownSpot, Queue<Spot?>>? known = null)
    {
        if (!Said.TryGetValue(building, out Building? house) || all.Source.Spots(Name, building) is not IReadOnlyList<TownSpot> list) return null;
        TownSpot[] spots = [.. list];
        UpClose seen = new(building, spots);
        close.Add(building, seen);
        for (int i = 0; i < spots.Length; i++)
        {
            if (!squares.TryGetValue(SquareOf(spots[i].At), out List<(UpClose, int)>? there)) squares.Add(SquareOf(spots[i].At), there = []);
            there.Add((seen, i));
        }
        foreach (RoomFor room in house.Rooms)
        {
            int many = seen.Order.TryGetValue(room.For, out List<int>? order) ? order.Count : 0;
            if (!less.TryGetValue((building, room.For), out Less? found)) less.Add((building, room.For), found = new Less());
            (int, int) before = (found.Many(room.Many), found.Within(room.Many));
            found.Bad.RemoveWhere(index => index >= many);
            found.Again.RemoveWhere(index => index >= many);
            found.Spots = many;
            if ((found.Many(room.Many), found.Within(room.Many)) != before) (now, _) = (null, IsOtherwise(building));
        }
        for (int i = 0; i < spots.Length; i++)
            if (known?.TryGetValue(spots[i], out Queue<Spot?>? alike) == true && alike.TryDequeue(out Spot? at)) Found(seen, i, at);
            else if (!seen.Bad(i, less) || less[(building, spots[i].For)].Again.Contains(seen.Order[spots[i].For].IndexOf(i))) all.Waits(this, seen, i);
            else seen.Waits[i] = false;
        return seen;
    }

    private void Check(UpClose seen, int spot)
    {
        TownSpot named = seen.Spots[spot];
        // What lies in the open may be right beside it, on a porch or in front of a stall.
        if (named.At.Place == Name && !close.ContainsKey(Building.OpenAir)) Open(Building.OpenAir);
        List<(UpClose Of, int Spot, float Apart)> about = About(seen, spot);
        // Where several were named on one point, each goes where those before it have left room.
        foreach ((UpClose of, int i, float apart) in about)
            if (apart == 0 && of.Waits[i] && IsBefore(of, i, seen, spot) && SameHeight(of.Spots[i], named)) Check(of, i);
        Found(seen, spot, all.Check(named, to => KeepsToItself(seen, spot, to, about)));
    }

    /// <summary>Which of two that were named on one point has it: the one that had it when they were looked at the last time, and otherwise the first on the list.</summary>
    private static bool IsBefore(UpClose one, int spot, UpClose other, int others) => one.HasPoint[spot] != other.HasPoint[others] ? one.HasPoint[spot] : one.Building != other.Building ? one.Building < other.Building : spot < others;
    private bool SameHeight(TownSpot one, TownSpot other) => MathF.Abs(one.At.Feet.Y - other.At.Feet.Y) < all.SizeOf(other).Height;

    private void Found(UpClose seen, int spot, Spot? found)
    {
        TownSpot named = seen.Spots[spot];
        (seen.Waits[spot], seen.At[spot]) = (false, found ?? named.At);
        (seen.IsGood[spot], seen.HasPoint[spot]) = (found is not null, found is Spot at && Flat(at.Feet, named.At.Feet) == 0);
        // One that the building isn't said to be good for is nobody's.
        if (!less.TryGetValue((seen.Building, named.For), out Less? those)) return;
        int index = seen.Order[named.For].IndexOf(spot);
        those.Again.Remove(index);
        if (found is not null ? !those.Bad.Remove(index) : those.Bad.Contains(index)) return;
        if (found is null) those.HasSpare = those.Bad.Add(index);
        now = null;
        IsOtherwise(seen.Building);
    }

    /// <summary>The spots that one that is moved could come near to, in whichever building.</summary>
    private List<(UpClose, int, float)> About(UpClose seen, int spot)
    {
        Spot own = seen.Spots[spot].At;
        List<(UpClose, int, float)> about = [];
        (string place, int x, int z) = SquareOf(own);
        for (int i = 0; i < 9; i++)
            foreach ((UpClose other, int one) in squares.GetValueOrDefault((place, x + i % 3 - 1, z + i / 3 - 1), []))
                if ((other != seen || one != spot) && Flat(other.Spots[one].At.Feet, own.Feet) is float apart && apart < Reach) about.Add((other, one, apart));
        return about;
    }

    private static (string, int, int) SquareOf(in Spot at) => (at.Place, (int)MathF.Floor(at.Feet.X / Reach), (int)MathF.Floor(at.Feet.Z / Reach));

    /// <summary>
    /// Whether a point is far enough on this spot's own side of every other spot, and from wherever one stands at a spot that was found good. So two never come together, whichever was looked at first
    /// and whichever house was known first. The point that was named is its own if nobody has it yet, and so is the one it had when it was looked at the last time.
    /// </summary>
    private bool KeepsToItself(UpClose seen, int spot, in Spot to, List<(UpClose Of, int Spot, float Apart)> about)
    {
        TownSpot own = seen.Spots[spot];
        if (to.Place != own.At.Place) return true;
        BodySize size = all.SizeOf(own);
        float moved = Flat(to.Feet, own.At.Feet);
        bool isBack = seen.IsGood[spot] && to.Feet == seen.At[spot].Feet;
        foreach ((UpClose of, int i, float apart) in about)
        {
            Vector3 named = of.Spots[i].At.Feet, stands = of.At[i].Feet;
            float radius = all.SizeOf(of.Spots[i]).Radius, room = size.Radius + radius;
            if (MathF.Abs((of.IsGood[i] ? stands : named).Y - to.Feet.Y) >= size.Height) continue;
            // Two that were named close together stay so, such as chairs at a table.
            if (of.IsGood[i] && (moved > 0 || apart == 0 || Flat(stands, named) > 0) && Flat(to.Feet, stands) < (of == seen && apart > 0 ? MathF.Min(2 * MathF.Min(size.Radius, radius), apart) - .001f : room)) return false;
            // Of several on one point the first that was looked at has it, and the others go where there is room beside it. Of those that are known at once that is the first on the list.
            if (apart == 0)
            {
                if (!of.IsGood[i] && of.Waits[i] && IsBefore(of, i, seen, spot) && moved < room) return false;
            }
            else if (moved > 0 && !isBack)
            {
                float far = Flat(to.Feet, named);
                if ((far * far - moved * moved) / (2 * apart) < MathF.Min(size.Radius, apart / 2)) return false;
            }
        }
        return true;
    }

    private static float Flat(Vector3 one, Vector3 other) => Vector2.Distance(new(one.X, one.Z), new(other.X, other.Z));
}

/// <summary>A building's spots, as the game named them, and what was found there.</summary>
internal sealed class UpClose
{
    internal UpClose(int building, IReadOnlyList<TownSpot> spots)
    {
        (Building, Spots, Waits, IsGood, HasPoint, At) = (building, spots, new bool[spots.Count], new bool[spots.Count], new bool[spots.Count], [.. spots.Select(spot => spot.At)]);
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

    /// <summary>Whether one could stand there when it was looked at the last time. It has that point until it is looked at again.</summary>
    internal bool[] IsGood { get; }

    /// <summary>Whether that is the very point that was named.</summary>
    internal bool[] HasPoint { get; }

    /// <summary>Whether it isn't the town's any more.</summary>
    internal bool Gone { get; set; }

    internal bool Bad(int spot, Dictionary<(int, GoodFor), Less> less) => less.TryGetValue((Building, Spots[spot].For), out Less? found) && found.Bad.Contains(Order[Spots[spot].For].IndexOf(spot));
}
