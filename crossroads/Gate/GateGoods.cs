using Crossroads.Containers;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;

namespace Crossroads.WatchGate;

/// <summary>
/// The Watch's uniform pieces (coat, cap, sash), worn places (head, body, waist), and pack verbs for the <c>gate</c> scene.
/// Every weight and side assignment lives here as plain game data.
/// </summary>
internal sealed class GateGoods : Belongings, IWearRules, IPackUseRules, IGearRules
{
    internal const string WatchSide = "watch";
    internal const ulong PackCarries = 20;
    internal const int PackPlaces = 4;

    internal static readonly ItemClassificationId HeadClass = ItemClassificationId.Parse("head");
    internal static readonly ItemClassificationId BodyClass = ItemClassificationId.Parse("body");
    internal static readonly ItemClassificationId WaistClass = ItemClassificationId.Parse("waist");

    internal static readonly EquipmentSlotId HeadSlot = EquipmentSlotId.Parse("head");
    internal static readonly EquipmentSlotId BodySlot = EquipmentSlotId.Parse("body");
    internal static readonly EquipmentSlotId WaistSlot = EquipmentSlotId.Parse("waist");

    internal static readonly ItemDefinition WatchCoat = WornItem("coat", BodyClass, 3);
    internal static readonly ItemDefinition WatchCap = WornItem("cap", HeadClass, 1);
    internal static readonly ItemDefinition WatchSash = WornItem("sash", WaistClass, 1);

    private static readonly EquipmentSlotDefinition[] SlotDefinitions =
    [
        new(HeadSlot, [HeadClass]),
        new(BodySlot, [BodyClass]),
        new(WaistSlot, [WaistClass]),
    ];

    private static readonly Dictionary<ItemDefinitionId, UniformPiece> UniformPieces = new()
    {
        [WatchCoat.Id] = new(WatchSide, 0.5f, "coat"),
        [WatchCap.Id] = new(WatchSide, 0.3f, "cap"),
        [WatchSash.Id] = new(WatchSide, 0.3f, "sash"),
    };

    private static readonly Verb WearVerb = new("wear", "Puts on a uniform piece from your pack.") { Portions = true };
    private static readonly Verb TakeOffVerb = new("take-off", "Takes off a piece you are wearing, back into your pack.") { Portions = true };
    private static readonly Use PutOnUse = new(WearVerb, "Put on");
    private static readonly Use TakeOffUse = new(TakeOffVerb, "Take off");

    private readonly Func<ActorId, HoldsThings?> packOf;
    private readonly Action<string, string?> onChanged;
    private readonly Action<string, string> tells;

    internal GateGoods(
        EntityStore entities,
        Ownership whose,
        ItemMarks marks,
        Action<string> warn,
        Func<ActorId, HoldsThings?> packOf,
        Action<string, string?> onChanged,
        Action<string, string> tells)
        : base(entities, whose, marks, Define, PackCarries, warn, wear: new WearsOut(static _ => null))
    {
        this.packOf = packOf;
        this.onChanged = onChanged;
        this.tells = tells;
    }

    internal Contents? Contents { get; set; }
    internal Uniforms? Uniforms { get; set; }

    internal Wearing Wearing => field ??= new Wearing(Contents!, this);
    internal Gear Places => field ??= new Gear(Wearing, this);

    IReadOnlyList<GearPlace> IGearRules.Places { get; } =
    [
        new(HeadSlot, "Head", 0, 0),
        new(BodySlot, "Body", 0, 1),
        new(WaistSlot, "Waist", 0, 2),
    ];

    Verb? IGearRules.PutsOn(in Lot lot) => UniformPieces.ContainsKey(lot.Item) ? WearVerb : null;
    Verb IGearRules.TakesOff => TakeOffVerb;

    public IReadOnlyList<EquipmentSlotDefinition> PlacesOf(ActorId who) => SlotDefinitions;

    public IReadOnlyList<Verb> Verbs { get; } = [WearVerb, TakeOffVerb];

    public void Offer(in Asking asking, in Lot lot, List<Use> uses)
    {
        if (!UniformPieces.ContainsKey(lot.Item) || lot.Unique is null) return;
        if (Wearing.IsWorn(lot))
            uses.Add(TakeOffUse with { WhyNot = SayRefused(asking, Wearing.WhyNotOff(lot)) });
        else
            uses.Add(PutOnUse with { WhyNot = SayRefused(asking, Wearing.WhyNot(lot, asking.What?.Worn)) });
    }

    public bool UsesUp(Verb verb, in Lot lot) => false;

    public string? Do(in Asking asking, Verb verb, in Lot lot, ulong many)
    {
        string? beforeSide = Uniforms?.WearingAs("player") is { Kind: DressKind.Uniform } before ? before.Side : null;
        Refused? refused = verb == WearVerb
            ? Wearing.PutOn(lot, asking.What?.Worn)
            : Wearing.TakeOff(lot);
        if (SayRefused(asking, refused) is string why) return why;

        string label = DisplayName(lot.Item);
        tells(verb.Name, verb == WearVerb ? $"You put on the {label}." : $"You take off the {label}.");
        onChanged("player", beforeSide);
        return null;
    }

    internal static UniformPiece? PieceOf(in Lot lot) => UniformPieces.TryGetValue(lot.Item, out UniformPiece piece) ? piece : null;

    internal static string DisplayName(ItemDefinitionId id) => id == WatchCoat.Id ? "Watch coat"
        : id == WatchCap.Id ? "Watch cap"
        : id == WatchSash.Id ? "Watch sash"
        : id.Value;

    internal static string DescribeLot(in Lot lot) => lot.Item == WatchCoat.Id ? "Watch uniform (coat, 50%)"
        : lot.Item == WatchCap.Id ? "Watch uniform (cap, 30%)"
        : lot.Item == WatchSash.Id ? "Watch uniform (sash, 30%)"
        : "";

    internal string WearingTag(in Lot lot) => Wearing.IsWorn(lot) ? ", worn" : "";

    internal IReadOnlyList<Worn> WornBy(ActorId who) => packOf(who) is HoldsThings pack ? Wearing.Of(pack) : [];

    private string? SayRefused(in Asking asking, Refused? refused) => refused is Refused no ? Contents!.Say(asking, no) : null;

    private static ItemDefinition Define(ItemDefinitionId id) =>
        id == WatchCoat.Id ? WatchCoat
        : id == WatchCap.Id ? WatchCap
        : id == WatchSash.Id ? WatchSash
        : Goods.Of(id);

    private static ItemDefinition WornItem(string id, ItemClassificationId slotClass, ulong weight) =>
        new(ItemDefinitionId.Parse(id), ItemKind.Unique, 1, [slotClass], [new(Goods.Weight, weight)], new ItemEquipmentPolicy(1));
}
