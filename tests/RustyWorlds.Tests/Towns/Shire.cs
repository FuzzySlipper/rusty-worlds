using System.Numerics;
using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Towns;
using AllTowns = RustyWorlds.Towns.Towns;

namespace RustyWorlds.Tests.Towns;

/// <summary>
/// A test game's towns, written as lists. It counts what it is asked, and writes down what it is told. A town that nobody has written has three houses,
/// an inn and a well.
/// </summary>
internal sealed class Shire : ITownSource, ITownRules, ISpotCheck
{
    internal const string Village = "village";
    internal const int Inn = 1, Forge = 2, Home = 3, Aunt = 4;
    internal static readonly GoodFor Bed = new("sleep", "household"), GuestBed = new("sleep", "guest"), Chair = new("sit", "guest"), Counter = new("work", "keeper"), Bench = new("work", "smith"),
        Help = new("work", "help"), Well = new("rest"), Window = new("look out", "guard");

    internal Dictionary<string, IReadOnlyList<Building>> Lists { get; } = [];
    internal Dictionary<string, TownPlan> Plans { get; } = [];

    /// <summary>The spots of a building, for one that has other ones than its list says.</summary>
    internal Dictionary<(string Town, int Building), IReadOnlyList<TownSpot>?> SpotsOf { get; } = [];
    internal HashSet<string> Bad { get; } = [];
    internal bool Loaded { get; set; } = true;
    internal Func<ActorId, Building, double, bool> May { get; set; } = (_, _, _) => true;
    internal List<string> Told { get; } = [];

    /// <summary>What goes wrong when the game is asked who may go where, or where something stands, if anything.</summary>
    internal Action? Trouble { get; set; }
    internal int ListsAsked { get; private set; }
    internal int PlansAsked { get; private set; }
    internal int SpotsAsked { get; private set; }
    internal List<string> Checked { get; } = [];
    internal int Shared { get; private set; }

    /// <summary>What the game does when it is told of a change, if anything.</summary>
    internal Action<Town>? OnChanged { get; set; }

    /// <summary>And when it is told that somebody has another place.</summary>
    internal Action<ActorId>? OnMoved { get; set; }

    internal Shire() => Lists[Village] =
    [
        new(Building.OpenAir, "The green", "green", [new(Well, 2)]),
        new(Inn, "The Heron", "inn", [new(Bed, 2), new(GuestBed, 6), new(Chair, 10), new(Counter, 1), new(Help, 2)]),
        new(Forge, "The forge", "forge", [new(Bed, 3), new(Bench, 1), new(Help, 1)]),
        new(Home, "Hill house", "house", [new(Bed, 4)]),
        new(Aunt, "Mill house", "house", [new(Bed, 2), new(GuestBed, 1)]),
    ];

    internal AllTowns? LastMade { get; private set; }

    internal AllTowns Make(IEnumerable<TownState>? saved = null, int askedAtOnce = 1000)
    {
        AllTowns towns = new(this, this, this) { AskedAtOnce = askedAtOnce };
        if (saved is not null) towns.Restore(saved);
        return LastMade = towns;
    }

    /// <summary>The same game loaded: what was saved goes through text, as in a real save.</summary>
    internal AllTowns Loads(AllTowns towns, int askedAtOnce = 1000)
    {
        JsonSerializerOptions fields = new() { IncludeFields = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
        return Make(JsonSerializer.Deserialize<TownState[]>(JsonSerializer.Serialize(towns.Read(), fields), fields), askedAtOnce);
    }

    internal static ActorId Person(int number) => new((ulong)(1000 + number));

    /// <summary>Somebody who sleeps at home, or else with the aunt, or else at the nearest inn.</summary>
    internal static Seeker Sleeper(int number, int home, int turn = 0) => new(Person(number), [new(Bed, home), new(GuestBed, Aunt), new(GuestBed)], turn, Seeker.DrawOf(Person(number), 1));

    IReadOnlyList<Building> ITownSource.Buildings(string town)
    {
        ListsAsked++;
        return Lists.TryGetValue(town, out IReadOnlyList<Building>? list) ? list : [new(1, "Inn", "inn", [new(GuestBed, 6)]), new(2, "A", "house", [new(Bed, 4)]), new(3, "B", "house", [new(Bed, 5)])];
    }

    /// <summary>Whether the plans are there. Until then it is not yet.</summary>
    internal bool Planned { get; set; } = true;

    /// <summary>Where buildings stand that the game has said something about, for those that don't stand where they did.</summary>
    internal Dictionary<(int Building, string? Kind), Site> Sites { get; } = [];

    Site? ITownSource.SiteOf(string town, BuildingChange change, TownPlan plan)
    {
        Trouble?.Invoke();
        return Sites.TryGetValue((change.Number, change.Kind), out Site? site) ? site : plan.SiteOf(change.Number);
    }

    TownPlan? ITownSource.Plan(string town)
    {
        PlansAsked++;
        Trouble?.Invoke();
        if (!Planned) return null;
        return Plans.TryGetValue(town, out TownPlan? plan) ? plan : new TownPlan([.. Lists.GetValueOrDefault(town, []).Where(one => one.Number != 0).Select(one => House(one.Number, new(one.Number * 20, 0, 0)))],
            [new Street("lane", [new(0, 0, 10), new(100, 0, 10)], 4)], [new WayIn("west gate", new Spot(town, new(0, 0, 10), MathF.PI / 2), 3, 4)]);
    }

    internal static Site House(int number, Vector3 at) => new(number, [new(at.X - 5, at.Z - 4), new(at.X + 5, at.Z - 4), new(at.X + 5, at.Z + 4), new(at.X - 5, at.Z + 4)], at.Y, 6, [new("front", new Spot(Village, at + new Vector3(0, 0, 4.6f), MathF.PI))]);

    IReadOnlyList<TownSpot>? ITownSource.Spots(string town, int building)
    {
        SpotsAsked++;
        if (SpotsOf.TryGetValue((town, building), out IReadOnlyList<TownSpot>? spots)) return spots;
        return [.. ((ITownSource)this).Buildings(town).Single(one => one.Number == building).Rooms.SelectMany(room => Named(town, room.For, room.Many, building))];
    }

    internal static IEnumerable<TownSpot> Named(string town, GoodFor what, int many, int building) =>
        Enumerable.Range(0, many).Select(i => new TownSpot($"{building} {what} {i}", what, new Spot(town, new(building * 20 + i, 0, what.What.Length * 20 + what.Whom.Length))));

    bool ITownRules.MayUse(ActorId who, Town town, Building building, GoodFor what, double at)
    {
        Trouble?.Invoke();
        return May(who, building, at);
    }

    void ITownRules.Changed(Town town, TownChange change)
    {
        Told.Add($"{change.GetType().Name}");
        OnChanged?.Invoke(town);
    }

    void ITownRules.ReliedOn(ActorId who, Town town, TownChange change) => Told.Add($"{who.Value} relied on it");

    void ITownRules.Moved(ActorId who, Town town, Seat? was, Seat? now)
    {
        Told.Add($"{who.Value} {was?.Building.ToString() ?? "nowhere"} to {now?.Building.ToString() ?? "nowhere"}");
        OnMoved?.Invoke(who);
    }

    void ITownRules.Shared(Town town) => Shared++;

    bool ISpotCheck.IsReady(in Spot at) => Loaded;

    Spot? ISpotCheck.Check(TownSpot spot, Func<Spot, bool> mayMoveTo)
    {
        Checked.Add(spot.Name);
        return Bad.Contains(spot.Name) ? null : spot.At;
    }
}
