using System.Numerics;
using Crossroads.Containers;
using Crossroads.Scenes;
using Crossroads.Towns;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Trading;
using RustyWorlds.Walking;

namespace Crossroads.Trade;

/// <summary>What a save has of what is promised in the villages, besides the goods themselves.</summary>
/// <param name="Promises">Who owes what to whom.</param>
/// <param name="Homes">The houses that the player has bought.</param>
internal sealed record PromisedSave(PromisesState Promises, IReadOnlyList<string> Homes);

/// <summary>A house in which nobody lives and which is for sale at an inn, or has been bought.</summary>
/// <param name="Key">What belongs to it goes by this. No other house anywhere has the same.</param>
/// <param name="House">Which house.</param>
/// <param name="Inn">Where it is sold.</param>
internal sealed record Home(string Key, LaidHouse House, Shop Inn)
{
    private const float Leaf = .08f, Wide = HouseKind.DoorWide - .04f, High = HouseKind.DoorHigh - .02f;

    internal string Door { get; } = $"{VillagePromises.Door}.{Key}";
    internal string Trunk { get; } = $"{VillagePromises.Trunk}.{Key}";

    private HouseKind Kind => HouseKind.Of(House.Kind);

    /// <summary>The leaf of its door while that is shut, as it is seen from the house: to the right, up, and in.</summary>
    internal static readonly Shape Shut = new(new Extent(new(-Wide / 2, -High / 2, -Leaf / 2), new(Wide / 2, High / 2, Leaf / 2)));

    /// <summary>The same while it is open. It opens into the house.</summary>
    internal static readonly Shape Open = Shut.Swung(new(-Wide / 2, 0, 0), right: true);

    internal Vector3 DoorAt => House.At(new(0, High / 2 + .01f, (Kind.Deep - HouseKind.Thick) / 2));

    /// <summary>The leaf when it is open so far, from 0 to 1, and which way it is turned then.</summary>
    internal (Box Box, float Yaw) LeafAt(float far)
    {
        float yaw = House.Yaw + far * MathF.PI / 2;
        Vector3 along = new(MathF.Cos(House.Yaw), 0, MathF.Sin(House.Yaw)), now = new(MathF.Cos(yaw), 0, MathF.Sin(yaw));
        return (new(DoorAt - along * (Wide / 2) + now * (Wide / 2), new(Wide, High, Leaf), Color.FromSrgb(.40f, .28f, .18f)), yaw);
    }

    /// <summary>A trunk stands in the corner beside the door.</summary>
    internal Box TrunkBox => new(House.At(new(Kind.Wide / 2 - HouseKind.Thick - .6f, HouseKind.Floor + .28f, Kind.Deep / 2 - HouseKind.Thick - .4f)), new(1, .56f, .55f), Color.FromSrgb(.38f, .27f, .17f)) { Turned = -House.Yaw };
}

/// <summary>
/// What takes its time in the villages, or isn't settled on the spot: a smith mends a sword by the next day, an inn keeps the player's money in a strongbox that only the innkeeper opens, and a house in which nobody
/// lives can be bought there. Like the shops it asks a town for its houses and never for its name.
/// </summary>
internal sealed class VillagePromises : IPromiseRules
{
    internal const string Bench = "bench", Account = "strongbox", Bar = "bar", Door = "door", Trunk = "trunk";

    /// <summary>At what hour of the next day something is ready.</summary>
    internal const double Noon = 12;

    /// <summary>What an empty house costs, whichever it is, in the smallest coin.</summary>
    internal const ulong House = 30;

    internal static readonly Verb Mend = new("mend", "Leaves something with the smith to have it mended.") { Portions = true, HandsOver = true }, BuyHouse = new("buy-house", "Buys the house that is for sale.");

    private static readonly Verb Look = new("search", "Looks what is there, or who has what."), Opens = new("open", "Opens it."), Shuts = new("shut", "Shuts it.");
    private static readonly Use OnBench = new(Look, "Look at the bench"), BenchEmpty = new(Look, "Look at the bench (nothing on it)"), InBox = new(Look, "Have your strongbox opened"), BoxEmpty = new(Look, "Have your strongbox opened (empty)"),
        InTrunk = new(Look, "Look into the trunk"), TrunkEmpty = new(Look, "Look into the trunk (empty)"), ToOpen = new(Opens, "Open") { Carries = 6 }, ToShut = new(Shuts, "Shut") { Carries = 6 };

    private const string NoSmith = "The smith isn't at work.", NoKeeper = "Nobody is here to open it. The innkeeper is at the bar from 8 to 12 and from 13 to 17.";

    /// <summary>What lies in the trunk of a house that is for sale. It goes with the house.</summary>
    private static readonly (ItemDefinition Item, ulong Count)[] inTrunk = [(Goods.Torch, 2), (TradeGoods.Oil, 2)];

    private readonly VillageTrade trade;
    private readonly TownLife life;
    private readonly Things things;
    private readonly List<Shop> smithies = [], inns = [];
    private readonly List<Home> homes = [];
    private readonly SortedSet<string> bought = new(StringComparer.Ordinal);

    internal VillagePromises(VillageTrade trade, TownLife life, Things things, PromisedSave? saved)
    {
        (this.trade, this.life, this.things) = (trade, life, things);
        Promises = new Promises(this, trade.Whose);
        if (saved is null) return;
        Promises.Restore(saved.Promises);
        bought.UnionWith(saved.Homes);
    }

    /// <summary>Who owes what to whom. The clock's list has it.</summary>
    internal Promises Promises { get; }
    internal IReadOnlyList<Shop> Smithies => smithies;
    internal IReadOnlyList<Shop> Inns => inns;

    /// <summary>The houses that are for sale, and those that were.</summary>
    internal IReadOnlyList<Home> Homes => homes;
    internal bool IsYours(string key) => bought.Contains(key);

    internal PromisedSave Save() => new(Promises.Read(), [.. bought]);
    internal string Everything() => $"{string.Join(' ', Promises.Open)} {string.Join(' ', bought)}";

    // The towns.

    internal void Stand(LaidTown town)
    {
        Shop? inn = null;
        foreach (LaidHouse house in town.Houses)
        {
            HouseKind kind = HouseKind.Of(house.Kind);
            if (Array.Find(kind.Parts, part => part == HouseKind.Workbench) is { Size.X: > 0 } bench) smithies.Add(trade.Knows(new($"{town.Name}/{house.Number}", town, house, house.Box(bench))));
            else if (Array.Exists(kind.Places, place => place.For == Good.GuestBed) && VillageTrade.CounterOf(kind, "counter 1") is Towns.Part bar) inns.Add(inn = trade.Knows(new($"{town.Name}/{house.Number}", town, house, house.Box(bar))));
        }
        if (inn is not null && TownDay.Empty(town.Buildings, TownLife.Names.Count) is int empty) homes.Add(new($"{town.Name}/{empty}", town.House(empty), inn));
    }

    internal void Leave(LaidTown town)
    {
        foreach (Shop smithy in smithies) if (smithy.In == town) Close(smithy);
        foreach (Shop inn in inns) if (inn.In == town) Close(inn);
        foreach (Home home in homes) if (home.Inn.In == town) Close(home);
        smithies.RemoveAll(one => one.In == town);
        inns.RemoveAll(one => one.In == town);
        homes.RemoveAll(one => one.Inn.In == town);
    }

    /// <summary>A town is no more, and with it goes what was promised there and whose its houses were.</summary>
    internal void Forget(string town)
    {
        foreach (Promise one in Promises.Open.ToArray()) if (VillageTrade.ShopOf(one.About!)!.StartsWith($"{town}/", StringComparison.Ordinal)) Promises.End(one.Number);
        bought.RemoveWhere(key => key.StartsWith($"{town}/", StringComparison.Ordinal));
    }

    /// <summary>One step of the world. What stood in a house that has burnt down is there again when the house is.</summary>
    internal void Step()
    {
        for (int i = 0; i < smithies.Count; i++)
        {
            if (trade.IsRuin(smithies[i]) != trade.IsHere(smithies[i].Till)) continue;
            if (trade.IsRuin(smithies[i])) Close(smithies[i]);
            else OpenSmithy(smithies[i]);
        }
        for (int i = 0; i < inns.Count; i++)
        {
            if (trade.IsRuin(inns[i]) != trade.IsHere(inns[i].Till)) continue;
            if (trade.IsRuin(inns[i])) Close(inns[i]);
            else OpenInn(inns[i]);
        }
        for (int i = 0; i < homes.Count; i++)
        {
            if (IsRuin(homes[i]) == trade.IsHere(homes[i].Door))
            {
                if (IsRuin(homes[i])) Close(homes[i]);
                else OpenHome(homes[i]);
            }
            // As long as it is for sale one can ask for it at the bar.
            string bar = homes[i].Inn.Bar;
            bool isSold = trade.IsHere(homes[i].Inn.Till) && !IsYours(homes[i].Key);
            if (isSold == trade.IsHere(bar)) continue;
            if (isSold) OpenBar(homes[i]);
            else trade.Leaves(bar);
        }
    }

    private bool IsRuin(Home home) => trade.IsRuin(home.Inn.In, home.House);

    private void Close(Shop shop)
    {
        trade.Leaves(shop.Bench);
        trade.Leaves(shop.Account);
        trade.Leaves(shop.Bar);
        trade.Leaves(shop.Till);
    }

    private void Close(Home home)
    {
        trade.Leaves(home.Door);
        trade.Leaves(home.Trunk);
    }

    private void OpenSmithy(Shop smithy)
    {
        Put(smithy.In, smithy.Bench, Over(smithy.Stands), Bench, thing => thing.Give(new TakesWork(this, smithy)).Give(new HoldsThings(trade.Contents) { Look = OnBench, LookEmpty = BenchEmpty, IsList = true, TakesIn = false }));
        trade.PutTill(smithy);
    }

    private void OpenInn(Shop inn)
    {
        Put(inn.In, inn.Account, BoxOf(inn), Account, thing => thing.Give(new HoldsThings(trade.Contents) { Look = InBox, LookEmpty = BoxEmpty, IsList = true, WhyShut = _ => trade.KeeperOf(inn) is null ? NoKeeper : null }));
        trade.PutTill(inn);
    }

    private void OpenBar(Home home) => Put(home.Inn.In, home.Inn.Bar, Over(home.Inn.Stands), Bar, thing => thing.Give(new SellsHouse(this, home)));

    private void OpenHome(Home home)
    {
        things.Add(home.Door, new Spot(home.Inn.In.Name, home.DoorAt, home.House.Yaw), Home.Shut, thing =>
            thing.Give(new Openable(life.Doorways, ToOpen, ToShut) { Takes = .8f, WhenOpen = Home.Open }).Give(new OnlyYours(this, home)).Give(new ClosesWay(life.Doorways)).Give(new Called(Sort: Door)));
        Put(home.Inn.In, home.Trunk, home.TrunkBox, Trunk, thing => thing.Give(new HoldsThings(trade.Contents)
        {
            Look = InTrunk, LookEmpty = TrunkEmpty, IsList = true, Fills = filling => { foreach ((ItemDefinition item, ulong count) in inTrunk) trade.Goods.Put(filling.Edit, filling.Container, item, count); },
        }));
    }

    private void Put(LaidTown town, string id, Box box, string sort, Action<Actor> make) => things.Add(id, new Spot(town.Name, box.Centre), VillageTrade.Around(box), thing =>
    {
        make(thing);
        thing.Give(new Called(Sort: sort));
    });

    // A little larger than the wood itself, which would be in the way of a hand.
    private static Box Over(Box box) => box with { Centre = box.Centre + Vector3.UnitY * .06f, Size = box.Size + new Vector3(.08f, .14f, .08f) };

    /// <summary>The strongbox stands on the end of the bar that hasn't the till.</summary>
    private static Box BoxOf(Shop inn) => new(inn.Stands.Centre - new Vector3(MathF.Cos(inn.House.Yaw), 0, MathF.Sin(inn.House.Yaw)) * (inn.Stands.Size.X / 2 - .35f) + Vector3.UnitY * (inn.Stands.Size.Y / 2 + .16f), new(.5f, .32f, .36f), Color.FromSrgb(.27f, .29f, .33f))
    {
        Turned = -inn.House.Yaw,
    };

    // The smith.

    /// <summary>What a smith does with something that somebody lays on the bench.</summary>
    private sealed class TakesWork(VillagePromises its, Shop smithy) : IOffersUses
    {
        // What was worked out last holds until something changes. The page asks at every frame.
        private ((ulong, ulong) Held, ulong Promised, ActorId? Smith, double Liking, long Day, Portion What) from;
        private (Deal? Deal, string Words, string? WhyNot, Refused? No)? last;

        public IReadOnlyList<Verb> Verbs { get; } = [Mend];

        public void Offer(in Asking asking, List<Use> uses)
        {
            VillageTrade trade = its.trade;
            if (asking.Who != trade.Player || asking.What is not { Of: { Unique: not null } lot } what || Contents.PackOf(asking.By) is not HoldsThings pack || lot.In != pack.Container.Owner || trade.Gear.Wear.Lasts(lot.Item) is null) return;
            var (_, words, whyNot, no) = Of(what, lot, pack);
            uses.Add(new Use(Mend, words) { WhyNot = trade.Contents.Short(asking) ?? whyNot ?? (no is Refused why ? trade.Contents.Say(asking, why) : null) });
        }

        public string? Do(in Asking asking, Verb verb)
        {
            VillageTrade trade = its.trade;
            if (asking.What is not { Of: { Unique: not null } lot } what || Contents.PackOf(asking.By) is not HoldsThings pack) return "Say what.";
            var (deal, _, whyNot, _) = Of(what, lot, pack);
            if (deal is null) return whyNot;
            if (trade.Contents.Do(deal, out Refused? why) is not Handover done) return trade.Contents.Say(asking, why!.Value);
            foreach (Handed one in done.Went) if (one.For == deal.Parts[0]) asking.Hands?.Add(one);
            // Whatever was promised before of this bench is over: it lay empty.
            string bench = smithy.Bench, name = VillageGear.Name(lot.Item);
            while (its.Promises.About(bench) is Promise old) its.Promises.End(old.Number);
            its.Promises.Give(name, Owner.Of(smithy.Key), Owner.Of(asking.Who), its.life.Clock.Now, (trade.Today + 1) * TownDay.Hours + Noon, bench);
            trade.Tells("mend", $"You leave your {name} at {smithy.House.Name}. It will be mended tomorrow at {TownLife.Says(Noon)}, and waits for you there. If you fetch it before that, the coins stay with the smith.");
            return null;
        }

        private (Deal? Deal, string Words, string? WhyNot, Refused? No) Of(Portion what, Lot lot, HoldsThings pack)
        {
            VillageTrade trade = its.trade;
            ActorId? smith = trade.KeeperOf(smithy);
            double liking = smith is ActorId who ? trade.Likes(who) : 0;
            var now = (trade.Contents.Revision, its.Promises.Revision, smith, liking, trade.Today, what);
            if (last is null || from != now)
            {
                last = Make();
                // The first one opens the till, which decides what is in it.
                from = now with { Item1 = trade.Contents.Revision };
            }
            return last.Value;

            (Deal?, string, string?, Refused?) Make()
            {
                EntityId one = lot.Unique!.Value;
                ulong price = TradeGoods.Mending(trade.Gear.Wear.IsBroken(one, lot.Item), liking).Total;
                string bench = smithy.Bench, words = $"Have it mended ({TradeGoods.Say(price)}, ready tomorrow at {TownLife.Says(Noon)})";
                if (trade.Gear.Wear.Used(one) == 0) return (null, words, "It is as good as new.", null);
                if (smith is null) return (null, words, NoSmith, null);
                if (trade.TurnsAway(smith.Value)) return (null, words, $"{trade.NameOf(smith.Value)} doesn't deal with you.", null);
                if (!trade.Contents.TryGet(bench, out HoldsThings? lies) || !trade.Contents.TryGet(smithy.Till, out HoldsThings? till)) return (null, words, NoSmith, null);
                if (lies.Lots.Count > 0) return (null, words, "Something of yours lies on the bench already. One thing at a time.", null);
                if (TradeGoods.Money.Pay(price, trade.Player, pack.Lots, smithy.Till, till.Lots, out Unpaid why) is not Goes[] coins) return (null, words, Cannot(why, pack), null);
                // It only lies there, and stays whoever's it is.
                Deal deal = new([new Goes(trade.Player, bench, what) { StaysTheirs = true }, .. coins]);
                return (deal, words, null, trade.Contents.WhyNot(deal));
            }
        }
    }

    private static string Cannot(Unpaid why, HoldsThings pack) => why == Unpaid.NoChange ? "Nobody here has the change for it." : $"You have only {TradeGoods.Say(TradeGoods.Money.In(pack.Lots))}.";

    /// <summary>The smith has had the time that was asked for. What lies on the bench is mended there, whoever sees it.</summary>
    Falls IPromiseRules.Due(Promise its, double at)
    {
        string bench = its.About!, key = VillageTrade.ShopOf(bench)!;
        Shop? smithy = smithies.Find(one => one.Key == key);
        if (WhyNotNow(key, smithy) is string why)
        {
            trade.Tells("late", $"Your {its.What} isn't mended yet: {why}. It will take a day more.", smithy?.In);
            return Falls.Later(at + TownDay.Hours);
        }
        bool any = false;
        trade.Contents.Change(bench, (_, there) =>
        {
            foreach (ItemState one in trade.Goods.Containers.Read(there).UniqueItems)
            {
                trade.Gear.Wear.Mend(one.Entity);
                any = true;
            }
        });
        if (smithy is not null) trade.Tells("ready", any ? $"Your {its.What} lies mended at {smithy.House.Name}." : $"The smith would have mended your {its.What}, but it no longer lies there.", smithy.In);
        return any ? Falls.Kept : Falls.Over;
    }

    /// <summary>Why nothing is mended, or null when it is. Of a town that is far away one knows only which houses stand.</summary>
    private string? WhyNotNow(string key, Shop? smithy)
    {
        int at = key.LastIndexOf('/');
        if (trade.IsRuin(key[..at], int.Parse(key[(at + 1)..], System.Globalization.CultureInfo.InvariantCulture))) return "the smithy has burnt down";
        if (smithy is null || life.Laid != smithy.In) return null;
        IReadOnlyList<ActorId> all = life.People;
        for (int i = 0; i < all.Count; i++) if (trade.WorksAt(all[i], smithy) && life.Answers.IsUp(all[i])) return null;
        return "the smith couldn't work";
    }

    /// <summary>The player has taken something from a bench. What was promised of it is over, and this says how.</summary>
    internal string? Fetched(string bench)
    {
        if (Promises.About(bench) is not Promise its) return null;
        Promises.End(its.Number);
        return its.IsKept ? "It is as good as new." : "It isn't mended, and the coins stay with the smith.";
    }

    /// <summary>Somebody carries off what lies at a smithy. It stays the player's all the same.</summary>
    internal string? Steal()
    {
        foreach (Shop smithy in smithies)
        {
            if (!trade.Contents.TryGet(smithy.Bench, out HoldsThings? bench) || bench.IsEmpty != false) continue;
            foreach (ActorId who in life.People)
            {
                if (trade.WorksAt(who, smithy) || !TownLife.Names.Contains(life.NameOf(who)) || trade.Contents.Do(new Deal(new Goes(smithy.Bench, who, Portion.Everything) { StaysTheirs = true }), out _) is null) continue;
                // What was mended is no longer owed. What wasn't yet stays promised until the smith comes to do it and finds nothing.
                if (Promises.About(smithy.Bench) is { IsKept: true } done) Promises.End(done.Number);
                trade.Tells("steal", $"{life.NameOf(who)} has carried off what lay at {smithy.House.Name}.");
                return null;
            }
        }
        return "Nothing lies at a smithy here.";
    }

    // The houses.

    private sealed class SellsHouse(VillagePromises its, Home home) : IOffersUses
    {
        private readonly string words = $"Buy {home.House.Name} ({TradeGoods.Say(House)})";

        public IReadOnlyList<Verb> Verbs { get; } = [BuyHouse];

        public void Offer(in Asking asking, List<Use> uses)
        {
            if (asking.Who != its.trade.Player || Contents.PackOf(asking.By) is not HoldsThings pack) return;
            uses.Add(new Use(BuyHouse, words) { WhyNot = its.trade.Contents.Short(asking) ?? WhyNot() ?? (TradeGoods.Money.In(pack.Lots) < House ? Cannot(Unpaid.NotEnough, pack) : null) });
        }

        private string? WhyNot() => its.IsYours(home.Key) ? "It is yours already." : its.IsRuin(home) ? "It has burnt down." : its.trade.KeeperOf(home.Inn) is not ActorId who ? "The innkeeper isn't at the bar."
            : its.trade.TurnsAway(who) ? $"{its.trade.NameOf(who)} doesn't deal with you." : null;

        public string? Do(in Asking asking, Verb verb)
        {
            VillageTrade trade = its.trade;
            if (Contents.PackOf(asking.By) is not HoldsThings pack || !trade.Contents.TryGet(home.Inn.Till, out HoldsThings? till)) return "There is nobody to pay.";
            if (TradeGoods.Money.Pay(House, trade.Player, pack.Lots, home.Inn.Till, till.Lots, out Unpaid unpaid) is not Goes[] coins) return Cannot(unpaid, pack);
            // Everything that can refuse is asked by the deal. Whose the house is is written once the coins have gone over, and nothing can keep it then.
            if (trade.Contents.Do(new Deal(coins) { Asks = WhyNot }, out Refused? why) is null) return trade.Contents.Say(asking, why!.Value);
            its.bought.Add(home.Key);
            trade.Tells("house", $"You buy {home.House.Name} for {TradeGoods.Say(House)}. The door opens for you now, and what is in the trunk is yours.");
            return null;
        }
    }

    /// <summary>The door of a house that is for sale stays shut for everybody but whoever has bought it.</summary>
    private sealed class OnlyYours(VillagePromises its, Home home) : IHoldsShut
    {
        private readonly string why = $"It is locked. Nobody lives here, and {home.Inn.House.Name} sells it for {TradeGoods.Say(House)}.";
        public string? WhyShut(in Asking asking) => asking.Who == its.trade.Player && its.IsYours(home.Key) ? null : why;
    }

    // What one reads and sees.

    internal string? Titled(string thing, string key) => thing.StartsWith(Bench, StringComparison.Ordinal) ? $"On the bench of {smithies.Find(one => one.Key == key)?.House.Name}" : thing.StartsWith(Account, StringComparison.Ordinal)
        ? $"In your strongbox at {inns.Find(one => one.Key == key)?.House.Name}" : thing.StartsWith(Trunk, StringComparison.Ordinal) ? $"In the trunk of {NameOf(key)}" : null;

    /// <summary>What a house is called that was or is for sale, or null for any other.</summary>
    internal string? NameOf(string key) => homes.Find(one => one.Key == key)?.House.Name;

    internal void Page(PageLines page)
    {
        foreach (Promise one in Promises.Open) page.Says(Says(one));
        foreach (Home home in homes) page.Says($"{home.House.Name}: {(IsYours(home.Key) ? "yours" : $"for sale at {home.Inn.House.Name} for {TradeGoods.Say(House)}")}.");
        page.Button("A thief goes to the smithy", "town.steal", "Somebody of the village carries off what you have left there. It isn't there to be mended then.",
            smithies.Exists(one => trade.Contents.TryGet(one.Bench, out HoldsThings? bench) && bench.IsEmpty == false) ? null : "Nothing of yours lies there.");
    }

    /// <summary>What the page says of something that was left at a smithy.</summary>
    internal string Says(Promise one) => $"Your {one.What} {(one.IsKept ? $"lies mended at the smithy since {life.SaysDay(one.KeptAt!.Value)}" : $"is to be mended {life.SaysDay(one.Due)}{(trade.Contents.TryGet(one.About!, out HoldsThings? bench) && bench.IsEmpty == true ? ", but it no longer lies there" : null)}")}.";

    internal ulong Draw(BoxWorld world, ulong id)
    {
        foreach (Shop smithy in smithies)
        {
            if (!trade.IsHere(smithy.Till)) continue;
            world.Draw(id++, smithy.Box, -smithy.Box.Turned);
            if (!trade.Contents.TryGet(smithy.Bench, out HoldsThings? bench) || bench.IsEmpty != false) continue;
            foreach (Lot lot in bench.Lots)
            {
                (Vector3 size, Color color) = VillageTrade.Looks(lot.Item);
                world.Draw(id++, new Box(smithy.Stands.Centre + Vector3.UnitY * (smithy.Stands.Size.Y / 2 + size.Y / 2), size, color), smithy.House.Yaw + MathF.PI / 2);
            }
        }
        foreach (Shop inn in inns)
        {
            if (!trade.IsHere(inn.Till)) continue;
            world.Draw(id++, inn.Box, -inn.Box.Turned);
            world.Draw(id++, BoxOf(inn), inn.House.Yaw);
        }
        foreach (Home home in homes)
        {
            if (!things.TryGet(home.Door, out Actor? door)) continue;
            (Box leaf, float yaw) = home.LeafAt(door.Get<Openable>().Far);
            world.Draw(id++, leaf, yaw);
            world.Draw(id++, home.TrunkBox, home.House.Yaw);
        }
        return id;
    }
}
