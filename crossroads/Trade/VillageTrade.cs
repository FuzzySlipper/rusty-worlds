using System.Numerics;
using Crossroads.Containers;
using Crossroads.Scenes;
using Crossroads.Street;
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

namespace Crossroads.Trade;

/// <summary>What a save has of the goods in the villages.</summary>
/// <param name="Things">What lies on the counters and in the tills, of those that anybody has opened.</param>
/// <param name="Packs">What everybody has with them, by name.</param>
/// <param name="Tally">What has come into the world and what has left it.</param>
/// <param name="In">The towns they are in, by name, and how those were laid out.</param>
/// <param name="Bread">What each day brings and takes.</param>
/// <param name="Country">What the land gives.</param>
/// <param name="Promised">What is promised, and which houses are the player's.</param>
internal sealed record GoodsSave(ThingsState Things, IReadOnlyList<PackSave> Packs, TallyState Tally, SortedDictionary<string, string> In, BreadSave? Bread = null, CountrySave? Country = null, PromisedSave? Promised = null);

/// <summary>What somebody has with them, and in which places.</summary>
internal sealed record PackSave(string Who, string Pack, string? Laid);

/// <summary>A shop: a house with a counter that has goods to sell.</summary>
/// <param name="Key">What its goods belong to. No other shop anywhere has the same.</param>
/// <param name="In">The town it stands in.</param>
/// <param name="House">Which house.</param>
/// <param name="Stands">Its counter, as it stands there.</param>
internal sealed record Shop(string Key, LaidTown In, LaidHouse House, Box Stands)
{
    internal string Counter { get; } = $"{VillageTrade.Counter}.{Key}";
    internal string Till { get; } = $"{VillageTrade.Till}.{Key}";

    /// <summary>Where a bakery has its flour. No other shop has any.</summary>
    internal string Bin { get; } = $"{DailyBread.Bin}.{Key}";

    /// <summary>What a smith works at, what an inn keeps the player's money in, and where that sells a house. No other shop has any.</summary>
    internal string Bench { get; } = $"{VillagePromises.Bench}.{Key}";
    internal string Account { get; } = $"{VillagePromises.Account}.{Key}";
    internal string Bar { get; } = $"{VillagePromises.Bar}.{Key}";

    /// <summary>The till stands on one end of it, on the side of whoever sells.</summary>
    internal Box Box { get; } = new(Stands.Centre + new Vector3(MathF.Cos(House.Yaw), 0, MathF.Sin(House.Yaw)) * (Stands.Size.X / 2 - .3f) + Vector3.UnitY * (Stands.Size.Y / 2 + .1f), new(.34f, .2f, .26f), Color.FromSrgb(.32f, .22f, .14f)) { Turned = -House.Yaw };
}

/// <summary>
/// Trade in whatever villages stand: what lies on the counters and in the tills, what everybody has with them, and who sells just now. It asks a town for its houses and never for its name, so a village that is
/// laid out tomorrow has shops as soon as one of its houses has a counter. Whoever sells has their work in that house and is at it.
/// </summary>
internal sealed class VillageTrade
{
    internal const string Counter = "counter", Till = "till";

    /// <summary>When the counters are filled up again, by the clock.</summary>
    private const double Morning = 5;

    private static readonly Verb Look = new("search", "Looks what is there, or who has what.");
    private static readonly Use Prices = new(new("prices", "Asks whoever sells there what there is and what it costs."), "Ask what there is"), LookAt = new(Look, "Look at what is for sale"), LookEmpty = new(Look, "Look (nothing there)"), LookInBin = new(Look, "Look into the flour bin"), BinEmpty = new(Look, "Look into the flour bin (empty)"), LookOnWagon = new(Look, "Look what is on the wagon"), WagonEmpty = new(Look, "Look what is on the wagon (nothing)"), LookInto = new(Look, "Look into the till"), TillEmpty = new(Look, "Look into the till (empty)");

    private readonly TownLife life;
    private readonly TownDay day;
    private readonly Things things;
    private readonly Func<string, int, bool> isRuin;
    private readonly List<Shop> shops = [];
    private readonly List<LaidTown> stands = [];
    private readonly Dictionary<string, Shop> byKey = [];
    // The town that stood last under each name. Another one of that name begins with goods of its own.
    private readonly Dictionary<string, string> stood = [];
    private readonly Dictionary<string, PackSave> packs = [];
    private readonly ItemMarks marks = new();
    private readonly VillageUses uses;
    private readonly List<Portion> offers = [];
    private Shop? offeredAt;
    // What the containers' revision was when the offers were last looked through.
    private (ulong, ulong) offeredThen;

    /// <param name="life">Everybody who lives there, and the player.</param>
    /// <param name="day">Who has their work where.</param>
    /// <param name="entities">Where things that are like no other get their numbers.</param>
    /// <param name="things">What there is to use in the towns.</param>
    /// <param name="isRuin">Whether a house of a town has burnt down.</param>
    /// <param name="saved">What a save has of it, or null at the beginning.</param>
    internal VillageTrade(TownLife life, TownDay day, EntityStore entities, Things things, Func<string, int, bool> isRuin, GoodsSave? saved)
    {
        (this.life, this.day, this.things, this.isRuin, Gear) = (life, day, things, isRuin, new VillageGear(this, life, entities, things));
        uses = new VillageUses(new VillageFood(this), Gear);
        Tally = new Tally(() => Today);
        Whose = new Ownership(things, life.Ledger, marks, new ShopOwners(OwnerOf, key => $"{Has(key)}'s", life.NameOf, () => life.Player, (who, key) => byKey.TryGetValue(key, out Shop? shop) && WorksAt(who, shop), who => Country!.IsDeer(who)));
        Goods = new TradeGoods(entities, Whose, marks, static what => throw new InvalidOperationException(what), Tally, new GoesOff(() => Today, TradeGoods.Keeps), Gear.Wear, Gear.Lights) { Pockets = Gear.Pockets, Says = More };
        Contents = new Contents(things, life.Ledger, life.Roster, Goods.Containers, Goods) { Ownership = Whose, Drop = null };
        Bread = new DailyBread(this, life, saved?.Bread);
        Country = new Countryside(this, life, things, saved?.Country);
        Promised = new VillagePromises(this, life, things, saved?.Promised);
        if (saved is null) return;
        things.Restore(saved.Things);
        foreach (PackSave one in saved.Packs) packs[one.Who] = one;
        Tally.Restore(saved.Tally);
        foreach ((string name, string laid) in saved.In) stood[name] = laid;
    }

    internal Tally Tally { get; }
    internal Ownership Whose { get; }
    internal TradeGoods Goods { get; }
    internal Contents Contents { get; }
    internal ActorId Player => life.Player;

    /// <summary>What everybody wears and holds, and the lights.</summary>
    internal VillageGear Gear { get; }
    internal IReadOnlyList<Shop> Shops => shops;

    /// <summary>The flour, the bakers and whoever eats.</summary>
    internal DailyBread Bread { get; }

    /// <summary>The bushes, the deer and the chest in the shelter.</summary>
    internal Countryside Country { get; }

    /// <summary>What the smiths mend, what the inns keep, and the houses that are for sale.</summary>
    internal VillagePromises Promised { get; }

    /// <summary>Which day it is.</summary>
    internal long Today => (long)Math.Floor(life.Clock.Now / TownDay.Hours);

    /// <summary>What a save needs. Nothing changes by it.</summary>
    internal GoodsSave Save()
    {
        Dictionary<string, PackSave> all = new(packs);
        foreach (ActorId who in life.People.Append(Player).Concat(Country.Dead))
            if (life.Roster.TryGet(who, out Actor? actor) && Contents.PackOf(actor) is HoldsThings pack) all[life.NameOf(who)] = Written(who, pack);
        // A deer has nothing with it as long as it lives.
        foreach (string name in all.Keys.Where(name => name.StartsWith(Countryside.Deer, StringComparison.Ordinal) && all[name].Pack.Length == 0).ToArray()) all.Remove(name);
        ThingsState its = things.Read();
        return new(its with { Changed = [.. its.Changed.Where(state => ShopOf(state.Id) is not null || Countryside.Has(state.Id) || VillageGear.IsStanding(state.Id))] }, [.. all.Values.OrderBy(one => one.Who, StringComparer.Ordinal)], Tally.State, new(stood, StringComparer.Ordinal), Bread.Save(), Country.Save(), Promised.Save());
    }

    /// <summary>All of it, to tell whether anything has changed.</summary>
    internal string Everything()
    {
        GoodsSave all = Save();
        return $"{string.Join(' ', all.Packs)} {string.Join(' ', all.Things.Changed.Select(one => $"{one.Id} {string.Join(' ', one.Parts)}"))} {Offering} {Country.Everything()} {Promised.Everything()}";
    }

    // The shops.

    /// <summary>These towns stand here now, and no others.</summary>
    internal void Stand(IEnumerable<LaidTown> towns)
    {
        LaidTown[] now = [.. towns];
        foreach (LaidTown town in stands.Where(town => !now.Contains(town)).ToArray())
        {
            Promised.Leave(town);
            stands.Remove(town);
        }
        foreach (Shop shop in shops.Where(shop => !now.Contains(shop.In)).ToArray())
        {
            Close(shop);
            shops.Remove(shop);
            Bread.Leave(shop.In);
        }
        foreach (LaidTown town in now)
        {
            if (stands.Contains(town)) continue;
            stands.Add(town);
            // Another town has other goods, whatever its name is.
            bool isAnother = stood.TryGetValue(town.Name, out string? was) && was != Laid(town);
            if (isAnother) Forget(town.Name);
            stood[town.Name] = Laid(town);
            foreach (Shop shop in town.Houses.Select(house => ShopIn(town, house)).OfType<Shop>()) shops.Add(byKey[shop.Key] = shop);
            Bread.Stand(town, isAnother);
            Promised.Stand(town);
        }
        Offered(null);
        Step();
    }

    /// <summary>The counter is the box before the place of whoever serves there.</summary>
    private static Shop? ShopIn(LaidTown town, LaidHouse house)
    {
        if (TradeGoods.StockOf(house.Kind).Count == 0) return null;
        return CounterOf(HouseKind.Of(house.Kind), Counter) is Towns.Part counter ? new($"{town.Name}/{house.Number}", town, house, house.Box(counter)) : null;
    }

    /// <summary>The box before the place that goes by this name, or null when a kind of house has none.</summary>
    internal static Towns.Part? CounterOf(HouseKind kind, string place)
    {
        if (Array.Find(kind.Places, one => one.Name == place) is not { Name: not null } serves) return null;
        Towns.Part counter = kind.Parts.Where(part => part.Middle.Z > serves.Out && MathF.Abs(part.Middle.X - serves.Right) < part.Size.X / 2).MinBy(part => part.Middle.Z - serves.Out);
        return counter == default ? null : counter;
    }

    /// <summary>What a house with a till goes by from now on, though it has no goods to sell.</summary>
    internal Shop Knows(Shop shop) => byKey[shop.Key] = shop;

    /// <summary>What there was in a town that is no more goes out of the world with it, and is counted as gone.</summary>
    private void Forget(string town)
    {
        foreach (ThingState state in things.Read().Changed)
            if (ShopOf(state.Id)?.StartsWith($"{town}/", StringComparison.Ordinal) == true && !state.Id.StartsWith(VillagePromises.Door, StringComparison.Ordinal)) Contents.Change(state.Id, static (edit, its) => edit.Empty(its));
        Promised.Forget(town);
        things.Forget(town);
    }

    /// <summary>By this one tells a town from another of the same name: where it is, and which house stands where.</summary>
    private static string Laid(LaidTown town) => $"{town.Middle.X:R} {town.Middle.Z:R} {string.Join(' ', town.Houses.Select(house => $"{house.Number}{house.Kind}"))}";

    /// <summary>One step of the world. A counter that has burnt down is gone with what lay on it, until the house stands again.</summary>
    internal void Step()
    {
        for (int i = 0; i < shops.Count; i++)
        {
            Shop shop = shops[i];
            bool isHere = things.TryGet(shop.Counter, out Actor? _);
            if (isRuin(shop.In.Name, shop.House.Number) != isHere) continue;
            if (isHere) Close(shop);
            else Open(shop);
        }
        Bread.Step();
        Promised.Step();
        // Whatever somebody has set down comes with its island, and goes with it.
        things.Step(0);
        Contents.Step();
    }

    private void Open(Shop shop)
    {
        // A little larger than the counter itself, whose wood would be in the way of a hand.
        Box over = shop.Stands with { Centre = shop.Stands.Centre + Vector3.UnitY * .06f, Size = shop.Stands.Size + new Vector3(.08f, .14f, .08f) };
        Put(shop.Counter, over, Counter, new HoldsThings(Contents)
        {
            Look = LookAt, LookEmpty = LookEmpty, IsList = true, TakesIn = false,
            // Bread is there when somebody has baked it.
            FillsAgain = DailyBread.IsBakery(shop) ? null : last => Mornings(last) < Mornings(life.Clock.Now),
            // What somebody has sold there stays, and there is as much again of what the shop has every morning.
            Fills = filling =>
            {
                // What somebody has sold there and has gone off since is thrown away.
                foreach (InventoryStack stack in Goods.Containers.Read(filling.Container).Stacks)
                    if (Goods.HasGoneOff(filling.Container, stack)) filling.Edit.UseStack(filling.Container, stack.Id, stack.Quantity);
                foreach ((ItemDefinition item, ulong count) in TradeGoods.StockOf(shop.House.Kind))
                    if (Goods.HasNew(filling.Container, item) is ulong there && there < count) Goods.Put(filling.Edit, filling.Container, item, count - there);
            },
        }, new Counter(this, shop));
        PutTill(shop);
        if (DailyBread.IsBakery(shop))
            Put(shop.Bin, DailyBread.BinBox(shop), "bin", new HoldsThings(Contents) { Look = LookInBin, LookEmpty = BinEmpty, IsList = true, TakesIn = false, Fills = filling => Goods.Put(filling.Edit, filling.Container, TradeGoods.Flour, DailyBread.AtFirst) });

        void Put(string id, Box box, string sort, HoldsThings holds, IOffersUses? deals = null) => things.Add(id, new Spot(shop.In.Name, box.Centre, 0), Around(box), thing =>
        {
            // What it offers first is what the key does, so buying comes before taking.
            if (deals is not null) thing.Give(deals);
            thing.Give(holds).Give(new Called(Sort: sort));
            // It is asked over the counter, for whoever serves is further off than one talks to people.
            if (deals is not null) thing.Give(new OneUse(Prices, _ => Asked(shop)) { When = () => KeeperOf(shop) is ActorId who && !TurnsAway(who) });
        });
    }

    /// <summary>Whoever is paid in a house has a till there.</summary>
    internal void PutTill(Shop shop) => things.Add(shop.Till, new Spot(shop.In.Name, shop.Box.Centre, 0), Around(shop.Box), thing => thing.Give(new HoldsThings(Contents)
    {
        Look = LookInto, LookEmpty = TillEmpty, IsList = true, TakesIn = false, Fills = filling => { foreach ((ItemDefinition item, ulong count) in TradeGoods.InTill) Goods.Put(filling.Edit, filling.Container, item, count); },
    }).Give(new Called(Sort: Till)));

    /// <summary>Things aren't turned like houses, so it is the box around it.</summary>
    internal static Shape Around(Box box)
    {
        (float sin, float cos) = MathF.SinCos(box.Turned);
        Vector3 half = new((MathF.Abs(cos) * box.Size.X + MathF.Abs(sin) * box.Size.Z) / 2, box.Size.Y / 2, (MathF.Abs(sin) * box.Size.X + MathF.Abs(cos) * box.Size.Z) / 2);
        return new Shape(new Extent(-half, half));
    }

    private void Close(Shop shop)
    {
        things.Leave(shop.Counter);
        things.Leave(shop.Till);
        if (DailyBread.IsBakery(shop)) things.Leave(shop.Bin);
    }

    internal bool IsRuin(Shop shop) => isRuin(shop.In.Name, shop.House.Number);
    internal bool IsRuin(LaidTown town, LaidHouse house) => isRuin(town.Name, house.Number);
    internal bool IsRuin(string town, int house) => isRuin(town, house);
    internal bool IsHere(string thing) => things.TryGet(thing, out Actor? _);
    internal void Leaves(string thing) { if (IsHere(thing)) things.Leave(thing); }

    /// <summary>The wagon stands there now, with what is on it.</summary>
    internal void Puts(string wagon, Spot at)
    {
        Box box = new(at.Feet + Vector3.UnitY * .8f, new(1.5f, 1.2f, 2.5f), default) { Turned = -at.Yaw };
        things.Add(wagon, at with { Feet = box.Centre }, Around(box), thing => thing.Give(new HoldsThings(Contents) { Look = LookOnWagon, LookEmpty = WagonEmpty, IsList = true, TakesIn = false }).Give(new Called(DailyBread.Wagon)));
    }

    /// <summary>How many of a kind lie in something that stands here, or none when it doesn't.</summary>
    internal ulong Has(string thing, ItemDefinition item) => Contents.TryGet(thing, out HoldsThings? its) ? Goods.Has(its.Container, item) : 0;

    /// <summary>How many times its worth something has at a shop just now.</summary>
    internal decimal Dearth(Shop shop, ItemDefinitionId item) => item == TradeGoods.Bread.Id ? Bread.Dearth(shop.In) : 1;

    /// <summary>Who has what belongs to a shop or lies on the wagon.</summary>
    private string Has(string key) => byKey.TryGetValue(key, out Shop? shop) ? shop.House.Name : Promised.NameOf(key) ?? "the carter";

    private static double Mornings(double at) => Math.Floor((at - Morning) / TownDay.Hours);

    /// <summary>The shop that a thing is part of, or the wagon of a town, or null for anything else.</summary>
    internal static string? ShopOf(string thing) => thing.IndexOf('.') is > 0 and int at && thing[..at] is Counter or Till or DailyBread.Bin or DailyBread.Wagon or VillagePromises.Bench or VillagePromises.Account or VillagePromises.Door or VillagePromises.Trunk
        ? thing[(thing.IndexOf('.') + 1)..] : null;

    /// <summary>Whose something is that stands in a house. What the inn keeps for the player is the player's, and so is a house they have bought, with what stands in it.</summary>
    private Owner OwnerOf(string thing) => ShopOf(thing) is not string key ? Owner.Nobody
        : thing.StartsWith(VillagePromises.Account, StringComparison.Ordinal) || Promised.IsYours(key) ? Owner.Of(Player) : Owner.Of(key);

    internal bool WorksAt(ActorId who, Shop shop) => life.Laid == shop.In && day.PostOf(who) == shop.House.Number;

    /// <summary>Who stands behind a counter now to deal with whoever comes: they have their work there, it is the hour for it, and they have come and are on their feet.</summary>
    internal ActorId? KeeperOf(Shop shop)
    {
        if (!life.IsHere || life.Laid != shop.In || TownDay.At(life.Clock.Now).Part != DayPart.Work) return null;
        IReadOnlyList<ActorId> all = life.People;
        for (int i = 0; i < all.Count; i++) if (WorksAt(all[i], shop) && life.IsAtPlace(all[i]) && life.Answers.IsUp(all[i])) return all[i];
        return null;
    }

    internal bool IsOf(Shop shop, in Lot lot) => Whose.Now(Whose.Of(lot)).Group == shop.Key;
    internal string NameOf(ActorId who) => life.NameOf(who);
    /// <summary>How well somebody likes the player, in the steps that a price goes by. What they feel fades all the time, and the price stays as long as the step does.</summary>
    internal double Likes(ActorId who) => TradeGoods.Step(life.Feelings.Feelings.Of(life.NameOf(who), "player", life.Clock.Now).Liking);
    internal bool TurnsAway(ActorId who) => life.Ledger.Holds(who, Player) == Attitude.Hostile;

    // What the player offers.

    /// <summary>What the player offers at a shop for whatever they buy there next. It is still in their pack.</summary>
    internal IReadOnlyList<Portion> OffersAt(Shop shop)
    {
        StillOffered();
        return offeredAt == shop ? offers : [];
    }

    /// <summary>What has left the pack since, isn't that many any more, or has gone off, is no longer offered: it may have been sold, eaten or put down.</summary>
    private void StillOffered()
    {
        if (offers.Count == 0 || offeredThen == Contents.Revision) return;
        IReadOnlyList<Lot> lots = life.Roster.TryGet(Player, out Actor? player) && Contents.PackOf(player) is HoldsThings pack ? [.. pack.Lines, .. pack.Lots] : [];
        offeredThen = Contents.Revision;
        for (int i = offers.Count - 1; i >= 0; i--)
        {
            Portion one = offers[i];
            Lot? now = null;
            foreach (Lot lot in lots) if (now is null && lot.Is(one.Of!.Value) && !Goods.IsOff(lot)) now = lot;
            if (now is { } its && its.Count >= one.Many)
            {
                offers[i] = one with { Of = its };
                continue;
            }
            offers.RemoveAt(i);
            OfferedTimes++;
        }
    }

    /// <summary>Goes up whenever that changes.</summary>
    internal int OfferedTimes { get; private set; }

    /// <summary>Offers something, or takes the offer back. So many of the same are another offer in its place.</summary>
    internal void Toggle(Shop shop, Portion what)
    {
        Offered(shop);
        StillOffered();
        bool had = offers.Contains(what);
        offers.RemoveAll(one => one.Of!.Value.Is(what.Of!.Value));
        if (!had) offers.Add(what);
        OfferedTimes++;
        Tells("offer", had ? $"You take back your offer of {Say(what)}." : $"You offer {Say(what)} for what you buy next.");
    }

    private void Offered(Shop? shop)
    {
        if (offeredAt == shop) return;
        offeredAt = shop;
        offers.Clear();
        OfferedTimes++;
    }

    /// <summary>Something has been bought or sold.</summary>
    /// <param name="coins">The coins that the player has paid, or got when it is less than nothing.</param>
    internal void Done(Shop shop, bool bought, in Portion what, Price price, long coins)
    {
        // The offers as they went over: they have left the pack by now.
        string gave = bought && offeredAt == shop && offers.Count > 0 ? string.Join(" and ", offers.Select(one => Say(one))) : "";
        if (bought)
        {
            Offered(null);
            if (KeeperOf(shop) is ActorId keeper) life.HandsAcrossCounter(keeper);
        }
        string words = !bought ? $"You sell {Say(what)} for {TradeGoods.Say(price.Total)}."
            : $"You buy {Say(what)} for {(gave.Length == 0 ? TradeGoods.Say(price.Total) : coins > 0 ? $"{gave} and {TradeGoods.Say((ulong)coins)}" : $"{gave}{(coins < 0 ? $", and get {TradeGoods.Say((ulong)-coins)} back" : "")}")}.";
        Tells("trade", words);
    }

    /// <summary>The player reads it, and it is kept with what else has happened.</summary>
    /// <param name="of">The town it is about, if one has to be near to hear of it.</param>
    internal void Tells(string what, string words, LaidTown? of = null)
    {
        if (of is null || life.Laid == of && life.IsNear) life.Shows(words);
        life.Happened.Add(new Happening(0, life.Clock.Now, what) { Who = of is null ? "player" : null, Why = words });
    }

    private static string Say(in Portion what) => what.Of is not { } lot ? "everything" : lot.Unique is null ? $"{what.Many} {lot.Item.Value}" : $"a {VillageGear.Name(lot.Item)}";

    /// <summary>Whoever serves says what there is, what it costs, and how much is in the till.</summary>
    private string? Asked(Shop shop)
    {
        if (KeeperOf(shop) is not ActorId who || !Contents.TryGet(shop.Counter, out HoldsThings? counter) || !Contents.TryGet(shop.Till, out HoldsThings? till)) return "Nobody is here to ask.";
        double liking = Likes(who);
        string all = string.Join(", ", counter.Lots.Where(lot => IsOf(shop, lot)).Where(lot => Gear.Good(lot).Good == 1).GroupBy(lot => lot.Item).Select(kind => $"{kind.Key.Value} at {TradeGoods.Say(TradeGoods.Buying(kind.Key, 1, liking, Dearth(shop, kind.Key)).Total)}"));
        if (counter.Lots.Any(lot => lot.Item == TradeGoods.Bread.Id) && Bread.Dearth(shop.In) > 1) all += ". Bread is dear, for there is hardly any flour";
        life.Says(who, $"{NameOf(who)} says: \"{(all.Length == 0 ? "I have nothing left today" : $"I have {all}")}. There is {TradeGoods.Say(TradeGoods.Money.In(till.Lots))} in the till.\"");
        return null;
    }

    // What everybody carries.

    /// <summary>Gives somebody their pack, if they live here.</summary>
    internal void Give(ActorId who, Actor actor)
    {
        string name = life.NameOf(who);
        // Whoever comes from a farm for a day brings nothing, and would be in every save for good.
        bool isDeer = Country.IsDeer(who);
        if (who != life.Player && !isDeer && !TownLife.Names.Contains(name)) return;
        bool isPlayer = who == life.Player, isNew = !packs.TryGetValue(name, out PackSave? had);
        HoldsThings pack = new(Contents, Goods.Open(actor.Entity, who, had?.Pack ?? "", isPlayer ? TradeGoods.Places : 0), who) { Look = new(Look, "Search"), LookEmpty = new(Look, "Search (nothing left)"), TakesIn = isPlayer, Layout = isPlayer ? new PackLayout(TradeGoods.InARow) : null };
        if (isNew && !isDeer)
        {
            // It comes into the world with them, and is counted.
            using ContainerEdit edit = Goods.Containers.Edit();
            foreach ((ItemDefinition item, ulong count) in isPlayer ? TradeGoods.Player : TradeGoods.Villager) Goods.Put(edit, pack.Container, item, count);
            edit.Publish();
        }
        actor.Give(pack);
        // It is searched when it is dead, and does nothing with what it has.
        if (isDeer) return;
        actor.Give(new PackUses(Contents, uses));
        if (isNew) foreach (Lot lot in pack.Lots) if (lot.Item == TradeGoods.Coat.Id) Gear.Wearing.PutOn(lot);
        pack.Layout?.Restore(pack, had?.Laid);
        packs[name] = Written(who, pack);
    }

    /// <summary>Somebody isn't here any more, and what they have is written down until they are.</summary>
    internal void PutAway(ActorId who, Actor actor)
    {
        if (Contents.PackOf(actor) is not HoldsThings pack) return;
        if (Country.IsDeer(who) && pack.IsEmpty == true) packs.Remove(life.NameOf(who));
        else packs[life.NameOf(who)] = Written(who, pack);
        Goods.Close(pack.Container);
    }

    /// <summary>Somebody is gone for good, and nothing is kept of what they had.</summary>
    internal void Forget(ActorId who) => packs.Remove(life.NameOf(who));

    private PackSave Written(ActorId who, HoldsThings pack) => new(life.NameOf(who), Goods.Write(pack.Container), pack.Layout?.Write(pack));

    /// <summary>Somebody has used something. What the player takes from a shop nobody has sold them.</summary>
    internal void Told(in Used used)
    {
        Search?.Told(used);
        if (used.Who != Player || used.How != UsedHow.Done || used.Hands is not { Went.Count: > 0 } hands || used.Verb.Name != Contents.Take.Verb.Name || ShopOf(used.Thing) is not string key) return;
        string what = Belongings.Say(hands.Went.Select(one => (one.Item, one.Count)));
        string? how = Promised.Fetched(used.Thing);
        Tells("take", how is not null ? $"You take {what}. {how}" : used.Minded ? $"You take {what} without paying. It belongs to {Has(key)}." : $"You take {what}.");
    }

    /// <summary>What the player has open. Whoever makes it for them says so here.</summary>
    internal Search? Search { get; set; }

    // What the player reads.

    internal string? Titled(string thing) => ShopOf(thing) is not string key ? null : Promised.Titled(thing, key) is string its ? its : !byKey.TryGetValue(key, out Shop? shop) ? "On the wagon" : $"{(thing == shop.Till ? "In the till" : thing == shop.Counter ? "On the counter" : "In the flour bin")} of {shop.House.Name}";

    /// <summary>What sets something apart from others of its kind.</summary>
    private string More(Lot lot) => Goods.IsOff(lot) ? ", gone off" : Gear.Says(lot);

    internal string Line(in Lot lot) => Whose.Says(Player, $"{VillageGear.Name(lot.Item)}{(lot.Unique is null ? $" {lot.Count}" : "")}{More(lot)}", lot);

    /// <summary>What there is to say of a line besides its name: whose it is, what it weighs, and what a price is made of.</summary>
    internal string About(Lot lot)
    {
        ulong weighs = Goods.Weighs(lot.Item) * lot.Count;
        Shop? at = shops.Find(shop => Contents.TryGet(shop.Counter, out HoldsThings? counter) && counter.IsEmpty is not null && counter.Container.Owner == lot.In);
        string? costs = at is not null && IsOf(at, lot) ? Costs(at, lot) : null;
        return string.Join(", ", new[] { Whose.Says(Player, "", lot).Trim(' ', '(', ')'), Gear.About(lot) ?? "", weighs == 0 ? "" : $"weighs {weighs}", Goods.GoodUntil(lot) is not long until ? "" : until < Today ? "has gone off" : until == Today ? "good until tonight" : $"good for {until - Today} more day{(until - Today == 1 ? "" : "s")}", costs is null ? TradeGoods.Worth(lot.Item) is > 0 and ulong worth ? $"worth {worth} each" : "" : costs }.Where(said => said.Length > 0));
    }

    private readonly Dictionary<(ItemDefinitionId Item, decimal Good), (double Liking, decimal Dearth, string Says)> costs = [];

    /// <summary>What one of a kind costs at a shop now, and what that is made of. The page asks at every frame, so it is worked out again only when something about it has changed.</summary>
    internal string Costs(Shop shop, in Lot lot)
    {
        ItemDefinitionId item = lot.Item;
        (decimal Good, string Why) good = Gear.Good(lot);
        double liking = KeeperOf(shop) is ActorId who ? Likes(who) : 0;
        decimal dearth = Dearth(shop, item);
        if (costs.TryGetValue((item, good.Good), out var had) && had.Liking == liking && had.Dearth == dearth) return had.Says;
        string says = $"one costs {TradeGoods.Buying(item, 1, liking, dearth, good)}";
        costs[(item, good.Good)] = (liking, dearth, says);
        return says;
    }

    internal ulong Weighs(HoldsThings pack) => pack.Lots.Aggregate(0ul, (sum, lot) => sum + Goods.Weighs(lot.Item) * lot.Count);

    /// <summary>What the player can look for in their pack.</summary>
    internal static IReadOnlyList<PackFilter> Filters { get; } =
    [
        new("Food", static lot => lot.Item == Containers.Goods.Apple.Id || lot.Item == TradeGoods.Bread.Id || lot.Item == TradeGoods.Berries.Id || lot.Item == TradeGoods.Meat.Id || lot.Item == TradeGoods.Flour.Id),
        new("To wear and hold", static lot => Containers.Goods.IsWorn(TradeGoods.Of(lot.Item)) || lot.Item == Containers.Goods.Torch.Id),
        new("Lights", static lot => TradeGoods.LightOf(lot.Item) is not null || lot.Item == TradeGoods.Oil.Id),
        new("Money", static lot => TradeGoods.Money.Is(lot.Item)),
    ];

    /// <summary>The same for a bar: what it weighs, and how much they can carry.</summary>
    internal (double Has, double Most)? Load => life.Roster.TryGet(Player, out Actor? player) && Contents.PackOf(player) is HoldsThings pack ? (Weighs(pack), TradeGoods.Carries + Gear.Pockets(Player)) : null;

    /// <summary>How full the player's pack is.</summary>
    internal string HowFull => life.Roster.TryGet(Player, out Actor? player) && Contents.PackOf(player) is HoldsThings pack
        ? $"weighs {Weighs(pack)} of {Gear.Carries(pack)}, with {TradeGoods.Say(TradeGoods.Money.In(pack.Lots))}" : "";

    /// <summary>What the player has, and in which places, as a save has it. And what they offer, or null for nothing.</summary>
    internal string? Carried => life.Roster.TryGet(Player, out Actor? player) && Contents.PackOf(player) is HoldsThings pack && Written(Player, pack) is var its ? $"{its.Pack} {its.Laid}".TrimEnd() : null;
    internal string? Offering
    {
        get
        {
            StillOffered();
            return offers.Count == 0 ? null : string.Join(", ", offers.Select(one => Say(one)));
        }
    }

    /// <summary>
    /// How many there are of everything, wherever that is: on counters, in tills and with everybody, here or not. It opens all there is, so it is for a page and for tests. By <see cref="Tally"/> it is
    /// what came less what went, or something has doubled or vanished.
    /// </summary>
    internal IReadOnlyDictionary<ItemDefinitionId, ulong> Count()
    {
        Dictionary<ItemDefinitionId, ulong> all = [];
        Contents.Find(container =>
        {
            ContainerContents its = Goods.Containers.Read(container);
            foreach (InventoryStack stack in its.Stacks) all[stack.Definition] = all.GetValueOrDefault(stack.Definition) + stack.Quantity;
            foreach (ItemState one in its.UniqueItems) all[one.Definition.Id] = all.GetValueOrDefault(one.Definition.Id) + 1;
            return false;
        });
        return all;
    }

    /// <summary>The page about it in the developer menu.</summary>
    internal void Page(PageLines page)
    {
        IReadOnlyDictionary<ItemDefinitionId, ulong> now = Count();
        IReadOnlyList<Counted> all = Tally.All;
        long today = (long)Math.Floor(life.Clock.Now / TownDay.Hours);
        page.Says("Everything there is in both villages and with everybody in them. What there is now has to be what came less what went.");
        foreach (Counted one in all)
        {
            ulong there = now.GetValueOrDefault(one.Item);
            page.Says($"{one.Item.Value}: {there} now, {one.Came} came, {one.Went} went.{(there + one.Went == one.Came ? "" : $" WRONG: {(there + one.Went > one.Came ? $"{there + one.Went - one.Came} too many" : $"{one.Came - one.Went - there} have vanished")}")}");
        }
        Bread.Page(page);
        Country.Page(page);
        Gear.Page(page);
        Promised.Page(page);
        foreach (IGrouping<long, Counted> on in Tally.Days.GroupBy(one => one.Day).Reverse().Take(7))
            page.Says($"{(on.Key == today ? "Today" : $"Day {on.Key + 1}")}: {string.Join(", ", on.Select(one => $"{one.Item.Value}{(one.Came > 0 ? $" +{one.Came}" : "")}{(one.Went > 0 ? $" -{one.Went}" : "")}"))}");
    }

    // What one sees.

    /// <summary>Draws the tills, and something on each counter for every kind of goods there is on it.</summary>
    internal void Draw(BoxWorld world, ulong id)
    {
        id = Promised.Draw(world, Gear.Draw(world, Country.Draw(world, Bread.Draw(world, id))));
        foreach (Shop shop in shops)
        {
            if (!things.TryGet(shop.Counter, out Actor? _)) continue;
            world.Draw(id++, shop.Box, -shop.Box.Turned);
            if (DailyBread.IsBakery(shop) && DailyBread.BinBox(shop) is var bin) world.Draw(id++, bin, -bin.Turned);
            if (!Contents.TryGet(shop.Counter, out HoldsThings? counter)) continue;
            // What nobody has looked at yet is what the shop has in the morning.
            ItemDefinitionId[] kinds = counter.IsEmpty is null ? [.. TradeGoods.StockOf(shop.House.Kind).Select(one => one.Item.Id)] : [.. counter.Lots.Select(lot => lot.Item).Distinct()];
            Vector3 along = new(MathF.Cos(shop.House.Yaw), 0, MathF.Sin(shop.House.Yaw)), ahead = new(along.Z, 0, -along.X), left = shop.Stands.Centre - along * (shop.Stands.Size.X / 2 - .2f) + Vector3.UnitY * (shop.Stands.Size.Y / 2);
            for (int i = 0; i < Math.Min(kinds.Length, 7); i++)
            {
                (Vector3 size, Color color) = Looks(kinds[i]);
                // On the buyer's side, as far as it has room there, for whoever stands behind the counter wipes it on theirs.
                float over = Math.Clamp((shop.Stands.Size.Z - size.Z) / 2 - .02f, 0, .14f);
                world.Draw(id++, new Box(left + along * (i * .27f) + ahead * over + Vector3.UnitY * (size.Y / 2), size, color), shop.House.Yaw);
            }
        }
    }

    internal static (Vector3 Size, Color Color) Looks(ItemDefinitionId item) => item.Value switch
    {
        "bread" => (new(.22f, .1f, .14f), Color.FromSrgb(.72f, .49f, .25f)), "apple" => (new(.18f, .12f, .18f), Color.FromSrgb(.67f, .20f, .16f)), "torch" => (new(.06f, .06f, .42f), Color.FromSrgb(.46f, .33f, .20f)),
        "lantern" => (new(.14f, .24f, .14f), Color.FromSrgb(.80f, .66f, .28f)), "knife" => (new(.04f, .03f, .28f), Color.FromSrgb(.62f, .64f, .68f)), "cup" => (new(.1f, .14f, .1f), Color.FromSrgb(.82f, .83f, .86f)),
        "coat" => (new(.34f, .1f, .3f), Color.FromSrgb(.24f, .34f, .46f)), "sword" => (new(.05f, .04f, .7f), Color.FromSrgb(.70f, .73f, .78f)), "used-torch" => (new(.06f, .06f, .3f), Color.FromSrgb(.22f, .17f, .13f)),
        "oil" => (new(.1f, .16f, .1f), Color.FromSrgb(.62f, .50f, .18f)),
        "meat" => (new(.22f, .09f, .16f), Color.FromSrgb(.60f, .16f, .15f)), "hide" => (new(.34f, .06f, .3f), Color.FromSrgb(.56f, .37f, .21f)), "antlers" => (new(.3f, .22f, .06f), Color.FromSrgb(.78f, .72f, .60f)),
        _ => (new(.12f, .08f, .12f), Color.FromSrgb(.5f, .5f, .5f)),
    };
}
