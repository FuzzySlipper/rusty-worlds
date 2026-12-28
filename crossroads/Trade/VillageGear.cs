using System.Globalization;
using System.Numerics;
using Crossroads.Containers;
using Crossroads.Scenes;
using Crossroads.Towns;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Containers;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Walking;

namespace Crossroads.Trade;

/// <summary>
/// What is worn and held in the villages and on the land about them: a coat with pockets, a sword that gets notches, torches, and a lantern
/// with oil. Everybody wears them in the same way.
/// </summary>
internal sealed class VillageGear : IWearRules, IPackUseRules, IGearRules
{
    internal static readonly EquipmentSlotId Body = EquipmentSlotId.Parse("body"), Right = EquipmentSlotId.Parse("right-hand"), Left = EquipmentSlotId.Parse("left-hand");
    private static readonly EquipmentSlotDefinition[] places = [new(Body, [Goods.Clothes]), new(Right, [Goods.Weapon]), new(Left, [Goods.Light])];

    /// <summary>What a blow at a tree costs a sword, and what one at an animal does. One at nothing costs nothing.</summary>
    internal const ulong AtWood = 2, AtFlesh = 1;

    private static readonly Verb Wears = new("wear", "Puts on something of yours, or takes it in your hand. What was there goes into your pack."), Sheds = new("take-off", "Takes off something that you wear, or puts away what you hold. A light goes out by it."),
        Kindles = new("light", "Takes a torch or a lantern in your hand and lights it.") { OneAtATime = true }, Douses = new("put-out", "Puts out a light. It keeps what it has left."),
        Pours = new("pour", "Pours oil into the lantern that burns, or else into the emptiest one.") { OneAtATime = true }, SetsDown = new("set-down", "Sets a light down before you. One that is lit burns on there.");
    private static readonly Use PutOn = Of(Wears, "Put on"), InHand = Of(Wears, "Take in your hand"), Shed = Of(Sheds, "Take off"), PutAway = Of(Sheds, "Put away"), PutAwayLit = Of(Sheds, "Put away (it goes out)"),
        LightIt = Of(Kindles, "Light"), Douse = Of(Douses, "Put out"), Pour = Of(Pours, "Pour into your lantern"), Stand = Of(SetsDown, "Set down");
    private static readonly Verb Look = new("search", "Looks what is there, or who has what.");

    private static Use Of(Verb verb, string words) => new(verb with { Portions = true }, words);

    private readonly VillageTrade trade;
    private readonly TownLife life;
    private readonly EntityStore entities;
    private readonly Things things;
    // Why something can't be put on, taken off or lit, until anything changes.
    private readonly Dictionary<(string Verb, InventoryStackId? Stack, EntityId? One, ulong Many, EquipmentSlotId? Place), string?> whyNot = [];
    private ((ulong, ulong) Held, bool Swims) from;
    private readonly List<Shining> shining = [];
    private static readonly Func<Lot, decimal> pockets = static lot => lot.Item == TradeGoods.Coat.Id ? TradeGoods.InPockets : 0;

    internal VillageGear(VillageTrade trade, TownLife life, EntityStore entities, Things things)
    {
        (this.trade, this.life, this.entities, this.things) = (trade, life, entities, things);
        Lights = new Lights(() => life.Clock.Now, TradeGoods.LightOf) { Told = Over };
    }

    internal WearsOut Wear { get; } = new(TradeGoods.Lasts);
    internal Lights Lights { get; }
    internal Wearing Wearing => field ??= new Wearing(trade.Contents, this) { Wear = Wear, Lights = Lights };

    /// <summary>The places for all this beside the player's pack.</summary>
    internal Gear Places => field ??= new Gear(Wearing, this);
    IReadOnlyList<GearPlace> IGearRules.Places { get; } = [new(Body, "Body", 0, 0), new(Right, "Right hand", 0, 1), new(Left, "Left hand", 0, 2)];

    /// <summary>A light is taken in the hand to burn there.</summary>
    Verb? IGearRules.PutsOn(in Lot lot) => Lights.KindOf(lot.Item) is not null ? LightIt.Verb : Goods.IsWorn(TradeGoods.Of(lot.Item)) ? PutOn.Verb : null;
    Verb IGearRules.TakesOff => Shed.Verb;

    /// <summary>Whether the player swims. Nothing burns in the water.</summary>
    internal bool Swims
    {
        get;
        set
        {
            field = value;
            if (!value || Lights.NextAt is null || Pack is not HoldsThings pack) return;
            foreach (Lot lot in pack.Lots)
                if (lot.Unique is EntityId one && Lights.PutOut(one)) trade.Tells("put-out", $"Your {Name(lot.Item)} goes out in the water.");
        }
    }

    private HoldsThings? Pack => life.Roster.TryGet(trade.Player, out Actor? player) ? Contents.PackOf(player) : null;

    // What Worlds asks.

    public IReadOnlyList<EquipmentSlotDefinition> PlacesOf(ActorId who) => places;
    string? IWearRules.WhyNotOff(ActorId who, in Lot lot) => lot.Item == TradeGoods.Coat.Id && life.Roster.TryGet(who, out Actor? actor) && Contents.PackOf(actor) is HoldsThings pack && trade.Weighs(pack) > TradeGoods.Carries ? "You couldn't carry what is in its pockets." : null;
    ItemState IWearRules.Make(ItemDefinitionId item) => new(entities.Create(), TradeGoods.Of(item));

    /// <summary>How much more than anybody else somebody can carry for what they wear.</summary>
    internal ulong Pockets(ActorId who) => life.Roster.TryGet(who, out Actor? actor) && Contents.PackOf(actor) is HoldsThings pack ? (ulong)Wearing.Total(pack, pockets) : 0;

    public IReadOnlyList<Verb> Verbs { get; } = [PutOn.Verb, Shed.Verb, LightIt.Verb, Douse.Verb, Pour.Verb, Stand.Verb];

    public void Offer(in Asking asking, in Lot lot, List<Use> uses)
    {
        if (lot.Item == TradeGoods.Oil.Id)
        {
            uses.Add(Pour with { WhyNot = WhyNot(asking, Pour.Verb, lot) });
            return;
        }
        bool isLight = Lights.KindOf(lot.Item) is not null, isWorn = Wearing.IsWorn(lot), isLit = lot.Unique is EntityId one && Lights.IsLit(one);
        if (isLight)
        {
            uses.Add(isLit ? Douse : LightIt with { WhyNot = WhyNot(asking, LightIt.Verb, lot) });
            if (lot.Unique is not null) uses.Add(Stand with { WhyNot = WhyNot(asking, Stand.Verb, lot) });
        }
        if (isWorn) uses.Add((isLit ? PutAwayLit : lot.Item == TradeGoods.Coat.Id ? Shed : PutAway) with { WhyNot = WhyNot(asking, Shed.Verb, lot) });
        else if (!isLight && lot.Unique is not null && Goods.IsWorn(TradeGoods.Of(lot.Item))) uses.Add((lot.Item == TradeGoods.Coat.Id ? PutOn : InHand) with { WhyNot = WhyNot(asking, PutOn.Verb, lot) });
    }

    private string? WhyNot(in Asking asking, Verb verb, in Lot lot)
    {
        // These two are worked out each time: a lantern gets room for oil while it burns, and one comes to another island, without anything changing hands.
        if (verb == Pour.Verb)
            return Lights.ToFill(Contents.PackOf(asking.By)!, lot.Item) is not Lot into ? "You have no lantern with room for it." : Lights.Fits(into, lot.Item) < (asking.What?.Many ?? 1) ? "Not all of it would go in." : null;
        if (verb == Stand.Verb) return Swims ? "It would sink." : trade.Country.Place is null ? "There is no good place for it on this island." : null;
        if (from != (trade.Contents.Revision, Swims))
        {
            whyNot.Clear();
            from = (trade.Contents.Revision, Swims);
        }
        ulong many = asking.What?.Many ?? 1;
        EquipmentSlotId? place = asking.What?.Worn;
        if (whyNot.TryGetValue((verb.Name, lot.Stack, lot.Unique, many, place), out string? why)) return why;
        if (verb == LightIt.Verb) why = Swims ? "Nothing burns in the water." : many > 1 ? "One is enough." : Say(asking, Wearing.WhyNotLight(lot, place));
        else if (verb == PutOn.Verb) why = Say(asking, Wearing.WhyNot(lot, place));
        else why = Say(asking, Wearing.WhyNotOff(lot));
        return whyNot[(verb.Name, lot.Stack, lot.Unique, many, place)] = why;
    }

    private string? Say(in Asking asking, Refused? why) => why is Refused no ? trade.Contents.Say(asking, no) : null;

    public bool UsesUp(Verb verb, in Lot lot) => verb == Pour.Verb;

    public string? Do(in Asking asking, Verb verb, in Lot lot, ulong many)
    {
        string its = Name(lot.Item);
        if (verb == Pour.Verb)
        {
            if (Lights.ToFill(Contents.PackOf(asking.By)!, lot.Item) is not Lot into || !Lights.Pour(into, lot.Item, many)) return "Not all of it would go in.";
            Tells(asking, "pour", $"You pour oil into your lantern. It is good for {Hours(Lights.Left(into))}.");
            return null;
        }
        if (verb == Douse.Verb)
        {
            if (lot.Unique is not EntityId one || !Lights.PutOut(one)) return "It isn't lit.";
            Tells(asking, "put-out", $"You put out your {its}.");
            return null;
        }
        if (verb == Stand.Verb) return SetDown(asking, lot);
        if (verb == LightIt.Verb && many > 1) return "One is enough.";
        if (Say(asking, verb == LightIt.Verb ? Wearing.Light(lot, asking.What?.Worn) : verb == PutOn.Verb ? Wearing.PutOn(lot, asking.What?.Worn) : Wearing.TakeOff(lot)) is string why) return why;
        Tells(asking, verb.Name, verb == LightIt.Verb ? $"You light {(lot.Unique is null ? "a" : "your")} {its}. It is good for {Hours(Lights.Left(lot))}." : lot.Item == TradeGoods.Coat.Id ? $"You {(verb == PutOn.Verb ? "put on" : "take off")} your {its}."
            : verb == PutOn.Verb ? $"You take your {its} in your hand." : $"You put your {its} away.");
        return null;
    }

    private void Tells(in Asking asking, string what, string words) { if (asking.Who == trade.Player) trade.Tells(what, words); }

    // What stands about.

    /// <summary>Whether a thing is a light that somebody has set down.</summary>
    internal static bool IsStanding(string thing) => thing.StartsWith($"{Goods.Lantern.Id.Value}#", StringComparison.Ordinal) || thing.StartsWith($"{Goods.Torch.Id.Value}#", StringComparison.Ordinal);

    private static readonly Shape Stands = new(new Extent(new(-.18f, 0, -.18f), new(.18f, .45f, .18f)));

    /// <summary>What a light is made of that was set down. It is there as long as it isn't taken along again, and hasn't burnt down.</summary>
    internal Shape Makes(string kind, Actor thing)
    {
        thing.Give(new HoldsThings(trade.Contents) { Look = new(Look, "Look at it"), Whole = new(trade.Contents.Take.Verb, $"Take the {kind}"), IsList = true, TakesIn = false, GoesWhenEmpty = true, KnownAtOnce = true }).Give(new Called(Sort: kind));
        return Stands;
    }

    private string? SetDown(in Asking asking, in Lot lot)
    {
        if (trade.Country.Place is not string place) return "There is no good place for it on this island.";
        Standing at = life.Roster.StandingOf(asking.Who);
        string kind = lot.Item == Goods.Lantern.Id ? Goods.Lantern.Id.Value : Goods.Torch.Id.Value, id = things.Put(kind, new Spot(place, Before(at), at.Yaw));
        if (trade.Contents.Do(new Deal(new Goes(asking.Who, id, new Portion(lot, 1))), out Refused? why) is not Handover done)
        {
            things.Remove(id);
            return trade.Contents.Say(asking, why!.Value);
        }
        foreach (Handed one in done.Went) asking.Hands?.Add(one);
        Tells(asking, "set-down", $"You set your {kind} down{(lot.Unique is EntityId its && Lights.Shines(its) ? ", and it burns on" : "")}.");
        return null;
    }

    /// <summary>On the floor before somebody, or at their feet if a wall is there or a drop.</summary>
    private Vector3 Before(in Standing at)
    {
        Vector3 hands = at.Middle, before = hands + Facing.Forward(at.Yaw) * .8f;
        return !life.Ground.Barriers.Stops(Reaching.Hand, hands, before) && life.Ground.FloorUnder(before, 0, hands.Y - at.Feet.Y + .8f) is float floor ? before with { Y = floor } : at.Feet;
    }

    private void Over(BurntDown its)
    {
        string name = Name(its.Of.Kind);
        if (its.Of.In is not HoldsThings where) return;
        if (where.Person == trade.Player) trade.Tells("burnt-down", its.IsGone ? $"Your {name} has burnt down." : $"Your {name} goes dark. There is no oil left in it.");
        else if (where.Thing is not null && life.IsNear) life.Shows(its.IsGone ? $"The {name} that stood here has burnt down." : $"The {name} that stands here goes dark.");
    }

    // Blows.

    /// <summary>The sword in somebody's hand, or null for none.</summary>
    internal Lot? Sword => Pack is HoldsThings pack ? Wearing.In(pack, Right) : null;

    /// <summary>The player has struck something with the sword in their hand.</summary>
    internal void Struck(ulong costs, string words)
    {
        if (Sword is not Lot sword) return;
        double was = Wear.Good(sword.Unique!.Value, sword.Item);
        Wore how = Wearing.Use(sword, costs);
        trade.Tells("strike", how == Wore.Broke ? $"{words} Your {Name(sword.Item)} breaks, and you put it away." : Notches(was) != Notches(Wear.Good(sword.Unique.Value, sword.Item)) ? $"{words} Your {Name(sword.Item)} is {Notches(Wear.Good(sword.Unique.Value, sword.Item))} now." : words);
    }

    /// <summary>Whether the player has a light with them that shines.</summary>
    internal bool HasLight
    {
        get
        {
            if (Lights.NextAt is null || Pack is not HoldsThings pack) return false;
            foreach (Lot lot in pack.Lots) if (lot.Unique is EntityId one && Lights.Shines(one)) return true;
            return false;
        }
    }

    /// <summary>Something that has nothing to do with oil has all the lights that the player has with them go dark for a while. False when none of them shines.</summary>
    internal bool Darken(double hours)
    {
        bool any = false;
        foreach (Lot lot in Pack?.Lots ?? [])
            if (lot.Unique is EntityId one && Lights.Shines(one))
            {
                Lights.Darken(lot, hours);
                any = true;
            }
        return any;
    }

    /// <summary>Whether the player can be told from afar by what they hold. By day a light says nothing.</summary>
    internal bool IsSeenByLight
    {
        get
        {
            if (life.Hour is > 6 and < 20 || Pack is not HoldsThings pack || Wearing.In(pack, Left) is not { Unique: EntityId light }) return false;
            return Lights.Shines(light);
        }
    }

    // What there is to read of them.

    internal static string Name(ItemDefinitionId item) => item == TradeGoods.UsedTorch.Id ? "torch" : item.Value;

    /// <summary>How good a thing still is, as a share of its worth in whole tenths, and in which words a price says so. What is broken can still be mended.</summary>
    internal (decimal Good, string Why) Good(in Lot lot)
    {
        if (lot.Unique is not EntityId one) return (1, "");
        if (lot.Item == TradeGoods.UsedTorch.Id) return (Math.Ceiling((decimal)(Lights.Left(lot) / Lights.KindOf(lot.Item)!.Lasts) * 10) / 10, "what is left of it");
        double good = Wear.Good(one, lot.Item);
        return Wear.IsBroken(one, lot.Item) ? (.2m, "it is broken") : good >= 1 ? (1, "") : (Math.Ceiling((decimal)(.3 + .7 * good) * 10) / 10, "it is worn");
    }

    private static string Notches(double good) => good >= 1 ? "as good as new" : good > .5 ? "notched" : good > 0 ? "badly notched" : "broken";

    /// <summary>What there is to say of a thing that isn't like any other of its kind, such as ", in your hand, notched".</summary>
    internal string Says(in Lot lot)
    {
        if (lot.Unique is not EntityId one) return "";
        string says = !Wearing.IsWorn(lot) ? "" : lot.Item == TradeGoods.Coat.Id ? ", worn" : ", in hand";
        if (Wear.Lasts(lot.Item) is not null && Wear.Good(one, lot.Item) is < 1 and double good) says += $", {Notches(good)}";
        if (Lights.KindOf(lot.Item) is not null) says += Lights.Shines(one) ? ", lit" : Lights.Left(lot) <= 0 ? ", empty" : Lights.IsLit(one) ? ", lit but dark" : "";
        return says;
    }

    /// <summary>What more there is to say of it for whoever looks closer.</summary>
    internal string? About(in Lot lot) => Lights.KindOf(lot.Item) is not null ? $"burns for {Hours(Lights.Left(lot))}" : lot.Item == TradeGoods.Coat.Id ? $"you can carry {TradeGoods.InPockets} more in it"
        : lot.Item == TradeGoods.Oil.Id ? $"good for {Hours(TradeGoods.LightOf(Goods.Lantern.Id)!.Each)} in a lantern" : lot.Item == TradeGoods.Sword.Id && lot.Unique is EntityId one ? Notches(Wear.Good(one, lot.Item)) : null;

    /// <summary>What it does for the player to wear all this, line by line, beside its places.</summary>
    internal IReadOnlyList<string> Beside
    {
        get
        {
            if (Pack is not HoldsThings pack) return [];
            decimal more = Wearing.Total(pack, pockets);
            return [more > 0 ? $"Pockets for {more:0} more" : "No pockets",
                Sword is { Unique: EntityId sword } its ? $"Blade {Notches(Wear.Good(sword, its.Item))}" : "Nothing to strike with",
                Wearing.In(pack, Left) is { Unique: EntityId light } holds && Lights.Shines(light) ? $"Light for {Hours(Lights.Left(holds))}" : "No light"];
        }
    }

    private static string Hours(double hours) => hours <= 0 ? "no time at all" : hours < 1 ? $"{Math.Ceiling(hours * 60).ToString("0", CultureInfo.InvariantCulture)} minutes" : Math.Round(hours, 1) is var whole && whole == 1 ? "1 hour" : $"{whole.ToString("0.#", CultureInfo.InvariantCulture)} hours";

    /// <summary>What somebody can carry, and what that is made of: "22: you 16, coat 6".</summary>
    internal string Carries(HoldsThings pack)
    {
        WornSum more = Wearing.Sum(pack, pockets);
        return more.Parts.Count == 0 ? $"{TradeGoods.Carries}" : $"{TradeGoods.Carries + more.Total:0} ({TradeGoods.Carries} and {string.Join(", ", more.Parts.Select(part => $"{part.Amount:0} in your {Name(part.Lot.Item)}"))})";
    }

    /// <summary>The page about it in the developer menu.</summary>
    internal void Page(PageLines page)
    {
        IEnumerable<string> wear = life.People.Append(trade.Player).Select(who => life.Roster.TryGet(who, out Actor? actor) && Contents.PackOf(actor) is HoldsThings pack && Wearing.Of(pack) is { Count: > 0 } all
            ? $"{life.NameOf(who)}: {string.Join(", ", all.Select(one => $"{one.Place.Value} {Name(one.Lot.Item)}{Says(one.Lot)}"))}" : "").Where(line => line.Length > 0);
        page.Says($"What they wear:\n{string.Join('\n', wear.DefaultIfEmpty("nothing"))}");
        shining.Clear();
        Lights.Add(shining);
        page.Says($"{shining.Count} {(shining.Count == 1 ? "light burns" : "lights burn")} now.{(Lights.NextAt is double next ? $" The next one has burnt down in {Hours(next - life.Clock.Now)}." : "")}");
        page.Button("Something darkens your lights", "words.do darken", "They go dark for half an hour and shine again by themselves. It takes nothing of their oil.", HasLight ? null : "You have no light that shines.");
    }

    // What one sees.

    /// <summary>Where every light that shines is now, in the scene's coordinates.</summary>
    internal void Flames(List<Vector3> into)
    {
        shining.Clear();
        Lights.Add(shining);
        foreach (Shining one in shining)
            if (one.In?.Person is ActorId who && life.Roster.PresenceOf(who) != Presence.Away && life.Roster.StandingOf(who) is var at) into.Add(at.Feet + Vector3.UnitY * 1.15f + Facing.Forward(at.Yaw) * .45f + Facing.Forward(at.Yaw - MathF.PI / 2) * .3f);
            else if (one.In?.Thing is string thing && things.WhereIs(thing) is Spot stands) into.Add(stands.Feet + Vector3.UnitY * .4f);
    }

    /// <summary>Draws the lights that stand about.</summary>
    internal ulong Draw(BoxWorld world, ulong id)
    {
        foreach (string thing in things.Lying)
        {
            if (!IsStanding(thing) || !things.TryGet(thing, out Actor? _) || things.WhereIs(thing) is not Spot at) continue;
            bool isLantern = thing[0] == 'l';
            world.Draw(id++, isLantern ? new Box(at.Feet + Vector3.UnitY * .16f, new(.2f, .32f, .2f), Color.FromSrgb(.80f, .66f, .28f)) : new Box(at.Feet + Vector3.UnitY * .2f, new(.07f, .4f, .07f), Color.FromSrgb(.46f, .33f, .20f)), at.Yaw);
        }
        return id;
    }
}

/// <summary>All that can be done with what somebody carries: what each of the rules says, one after the other. No two have the same word.</summary>
internal sealed class VillageUses(params IPackUseRules[] all) : IPackUseRules
{
    public IReadOnlyList<Verb> Verbs { get; } = [.. all.SelectMany(rules => rules.Verbs)];
    public void Offer(in Asking asking, in Lot lot, List<Use> uses) { foreach (IPackUseRules rules in all) rules.Offer(asking, lot, uses); }
    public string? Do(in Asking asking, Verb verb, in Lot lot, ulong many) => For(verb).Do(asking, verb, lot, many);
    public bool UsesUp(Verb verb, in Lot lot) => For(verb).UsesUp(verb, lot);

    private IPackUseRules For(Verb verb)
    {
        foreach (IPackUseRules rules in all) if (rules.Verbs.Contains(verb)) return rules;
        throw new ArgumentException($"Nobody here knows how to '{verb.Name}'.", nameof(verb));
    }
}
