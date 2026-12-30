using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;

namespace RustyWorlds.Handling;

/// <summary>
/// Who gives or gets something: one thing or person, or several in the order in which they are asked, such as a purse and then
/// an account, or a pack and then the wagon. Or nobody: what comes from nobody is new, and what goes to nobody is used up.
/// Nobody and nothing of it has to be here.
/// </summary>
public readonly struct Party
{
    private readonly Holder[]? holders;

    private Party(Holder[] holders) => this.holders = holders;

    public static Party Nobody => default;
    public static Party Of(params Holder[] holders) => new([.. holders ?? throw new ArgumentNullException(nameof(holders))]);

    /// <summary>What a thing holds, by <see cref="Playing.Thing.Id"/>.</summary>
    public static implicit operator Party(string thing) => Of(new Holder(thing ?? throw new ArgumentNullException(nameof(thing)), null));

    /// <summary>What somebody carries.</summary>
    public static implicit operator Party(ActorId person) => Of(new Holder(null, person));
    public static implicit operator Party(Holder holder) => Of(holder);

    /// <summary>What this one holds, who is somebody or stands somewhere already.</summary>
    public static implicit operator Party(HoldsThings its) => Of(new Holder((its ?? throw new ArgumentNullException(nameof(its))).Thing, its.Person));

    public IReadOnlyList<Holder> Holders => holders ?? [];
    public bool IsNobody => Holders.Count == 0;
}

/// <summary>
/// One thing that goes from one side to the other in a <see cref="Deal"/>: the bread, or the coin for it. What is meant is a lot
/// that somebody chose, so many of a kind wherever they lie, everything there is, or something new.
/// </summary>
public sealed class Goes
{
    private Goes(Party from, Party to) => (From, To) = (from, to);

    /// <summary>So much of something that somebody chose, or everything in there. A lot is only known of what is here.</summary>
    public Goes(Party from, Party to, Portion what) : this(from, to)
    {
        if (from.IsNobody) throw new ArgumentException("Nobody has nothing to choose from. Say which kind is new.", nameof(from));
        (What, Many) = (what, what.Many);
    }

    /// <summary>So many of one kind. It may be a kind that lies in stacks, or one of which each is like no other.</summary>
    public Goes(Party from, Party to, ItemDefinitionId item, ulong many) : this(from, to)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentOutOfRangeException.ThrowIfZero(many);
        (Item, Many) = (item, many);
    }

    /// <summary>A new item that is like no other. The game has made its entity, and destroys it again if nothing comes of the deal.</summary>
    public Goes(Party to, ItemState made) : this(Party.Nobody, to) => (Made, Item, Many) = (made ?? throw new ArgumentNullException(nameof(made)), made.Definition.Id, 1);

    public Party From { get; }
    public Party To { get; }

    /// <summary>How many of it are meant, or 0 for everything.</summary>
    public ulong Many { get; }

    /// <summary>What was chosen, or null where a kind is said.</summary>
    public Portion? What { get; }

    /// <summary>The kind, or null where something was chosen.</summary>
    public ItemDefinitionId? Item { get; }

    /// <summary>The new item that is like no other.</summary>
    public ItemState? Made { get; }

    /// <summary>What the game knows about new ones that lie in stacks (<see cref="ContainerEdit.Add"/>).</summary>
    public object? Given { get; init; }

    /// <summary>Whose new ones are, if they aren't whoever's gets them.</summary>
    public Mark Mark { get; init; }

    /// <summary>
    /// Whether it goes only as far as it fits and as far as there is any, as when a wagon is unloaded, and the rest stays.
    /// Otherwise all of it goes or nothing of the whole deal. It goes last, into the room that everything else has left.
    /// </summary>
    public bool AsFarAsItFits { get; init; }

    /// <summary>With what leave they have it then: lent, or in trust. With <see cref="Leave.Free"/> it is theirs, if it was the giver's to give.</summary>
    public Leave With { get; init; } = Leave.Free;

    /// <summary>Whether it is theirs whoever else had a claim to it, because a fence bought it or a court says so.</summary>
    public bool Ends { get; init; }

    /// <summary>Whether it is only brought there and stays whose it was, as what a carter unloads is.</summary>
    public bool StaysTheirs { get; init; }

    /// <summary>What a history says of this part, if anything in it is followed. Left out, it is what the whole deal says (<see cref="Deal.Cause"/>).</summary>
    public Cause? Cause { get; init; }

    /// <summary>What is said when there isn't as much of it as this needs, such as "You haven't enough coins."</summary>
    public string? WhenShort { get; init; }
}

/// <summary>Why nothing comes of a deal.</summary>
/// <param name="Stop">What keeps it.</param>
/// <param name="Part">Which part of it, or null when that isn't about any one of them.</param>
/// <param name="At">Where: who has too little of it, or who can't take it.</param>
/// <param name="Said">In a sentence, if the deal itself says it (<see cref="Deal.Asks"/>, <see cref="Goes.WhenShort"/>).</param>
public readonly record struct Refused(ContainerStop Stop, Goes? Part = null, Holder? At = null, string? Said = null);

/// <summary>
/// Goods that go from here to there at one moment, all together or not at all: a purchase, a gift, a recipe, a meal, a wagon being
/// unloaded. It is only said here what goes. <see cref="Contents.WhyNot(Deal)"/> says whether it could, and
/// <see cref="Contents.Do(Deal, out Refused?)"/> does it.
/// <para>Everything leaves before anything arrives, so what counts is what everybody has afterwards: two full packs can swap, and
/// coins that are paid don't weigh any more. Whatever makes somebody lighter is always possible.</para>
/// </summary>
/// <example><code>
/// Deal bought = new(new Goes(shelf, buyer, what), new Goes(buyer, till, coin, price) { WhenShort = "You haven't enough coins." });
/// if (contents.Do(bought, out Refused? why) is not Handover done) return contents.Say(asking, why!.Value);
/// </code></example>
/// <param name="parts">What goes, in the order in which it finds its place.</param>
public sealed class Deal(params Goes[] parts)
{
    public IReadOnlyList<Goes> Parts { get; } = parts is { Length: > 0 } ? [.. parts] : throw new ArgumentException("Nothing goes anywhere.", nameof(parts));

    /// <summary>
    /// What else may say no, in a sentence, or null: nobody at the counter, a shop that is shut. It is asked first, both when
    /// somebody only looks and when it is done.
    /// </summary>
    public Func<string?>? Asks { get; init; }

    /// <summary>
    /// What a history says of it, if anything in it is followed (<see cref="Histories"/>): that it was sold, and by whom. Left out, it
    /// says only that it went from here to there, or was used up.
    /// </summary>
    public Cause? Cause { get; init; }

    /// <summary>
    /// What else changes with it or not at all, such as what somebody wears or what a thing weighs now. It is called for a trial
    /// too, so it does nothing but change the edit, and it refuses by leaving the edit refused.
    /// </summary>
    public Action<ContainerEdit>? Also { get; init; }

    /// <summary>What came of trying it, which holds until something changes.</summary>
    internal Dealing.Trial? Tried { get; set; }
}
