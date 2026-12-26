using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>One thing that can be done with things, by a single word. Each is one of the player's actions, under this name.</summary>
/// <param name="Name">The word, as it is typed: "open".</param>
/// <param name="Says">What it does, in a line for whoever looks through the list.</param>
public sealed record Verb(string Name, string Says)
{
    /// <summary>
    /// What it takes time for in play, as <see cref="PlayerAction.Takes"/> has it: <see cref="AtIt"/> for one with a time of its
    /// own (<see cref="Use.Takes"/>), or something of the game's that it begins, such as a journey. Null when it is done at once.
    /// </summary>
    public string? Takes { get; init; }

    /// <summary>
    /// Whether it is done to what a container holds, such as to take it or to eat it. Then they can say which of it, and how
    /// many (<see cref="Portion"/>).
    /// </summary>
    public bool Portions { get; init; }

    /// <summary>
    /// Whether it is done to one when they don't say how many, as with whatever is used up by it: "eat bread" eats one. Otherwise
    /// they mean all there is, as when they take it along.
    /// </summary>
    public bool OneAtATime { get; init; }

    /// <summary>
    /// Whether it hands what they mean over from one side to the other, all of it or nothing, as buying and selling do
    /// (<see cref="Contents.Give"/>). Whoever carries something across and puts it down there does this with it
    /// (<see cref="Search.PutDown"/>). <see cref="Contents.Take"/> and <see cref="Contents.Put"/> do that in any case, and those move
    /// as much as fits.
    /// </summary>
    public bool HandsOver { get; init; }

    /// <summary>For a use with a time of its own. The game says so to its <see cref="Time.PlayTime"/>: <c>play.Takes(Verb.AtIt, () => uses.Busy(player))</c>.</summary>
    public const string AtIt = "what your hands are at";
}

/// <summary>Someone asks what they can do with something, or does it.</summary>
/// <param name="Who">Who asks.</param>
/// <param name="By">Their parts, with what they carry and hold.</param>
/// <param name="Of">The thing or person it is about.</param>
public readonly record struct Asking(ActorId Who, Actor By, Usable Of)
{
    /// <summary>Where they stand, for what depends on the side they are on.</summary>
    public Vector3 From { get; init; }

    /// <summary>Which of what it holds they mean, or of what they carry themselves. Null when it is about the thing as a whole.</summary>
    public Portion? What { get; init; }

    /// <summary>Whether it is about something they carry, and nobody else has a part in it.</summary>
    public bool OfTheirOwn => Of.Person == Who;

    /// <summary>For the part that does it, to tell what changed hands. Null while it is only asked what could be done.</summary>
    public Handover? Hands { get; init; }
}

/// <summary>One use, as it stands for whoever asks now.</summary>
/// <param name="Verb">Which one it is.</param>
/// <param name="Words">How it is put to the player: "Open", "Pick the lock". A part keeps its words ready, because it is asked at every step.</param>
public readonly record struct Use(Verb Verb, string Words)
{
    /// <summary>Why it can't be done now, in a sentence, or null when it can.</summary>
    public string? WhyNot { get; init; }

    /// <summary>How long it takes until it is done, in seconds of play. A blow breaks it off. Nothing, it happens at once.</summary>
    public float Takes { get; init; }

    /// <summary>
    /// How long it keeps them once it is done, in seconds of play. They can use nothing else meanwhile, and no blow ends it: the
    /// potion is gone and has worked, and they are still putting the bottle away. See <see cref="Uses.Owed"/>.
    /// </summary>
    public float Keeps { get; init; }

    /// <summary>Whether somebody would mind. The player never does such a thing by a mere tap of the key.</summary>
    public bool Minded { get; init; }

    /// <summary>Who has the say about it: whoever the thing belongs to, if that isn't whoever asks and it isn't free to them. Nobody else.</summary>
    public Owner Whose { get; init; }

    /// <summary>How far off it is heard with nothing in between, in metres.</summary>
    public float Carries { get; init; }

    internal IUsePart? By { get; init; }
}

/// <summary>What the parts that have uses have in common.</summary>
public interface IUsePart
{
    /// <summary>Every verb it may ever offer, whether or not it does now.</summary>
    IReadOnlyList<Verb> Verbs { get; }

    /// <summary>
    /// Does one of the uses it has just offered. Null when that is done, or in a sentence why it came to nothing. In that case
    /// it has left everything as it was.
    /// </summary>
    string? Do(in Asking asking, Verb verb);
}

/// <summary>
/// A part of a thing or a person that others can do something with. A lid opens, a lock is picked, a shopkeeper is talked to.
/// A game adds one of its own by giving it to the thing (<see cref="Giving.Give"/>), and nothing else has to know.
/// </summary>
public interface IOffersUses : IUsePart
{
    /// <summary>
    /// Adds what can be done with it as it is now, the plainest first. It is asked at every step while someone points at it, so
    /// it changes nothing and makes nothing new.
    /// </summary>
    void Offer(in Asking asking, List<Use> uses);

    /// <summary>
    /// Whether it is still asked once the person it belongs to is dead. Whatever one does with the living ends with them, so
    /// nobody is talked to and searched at once.
    /// </summary>
    bool ForTheDead => false;
}

/// <summary>A part of whoever uses things, such as a lockpick they carry or a spell they hold ready. It adds uses to what they point at, or changes what is there.</summary>
public interface IBringsUses : IUsePart
{
    /// <summary>
    /// Adds what they can do with this besides, given what it offers by itself. Put at the front, it is what a tap of the key
    /// does. It is asked as often as <see cref="IOffersUses.Offer"/>.
    /// </summary>
    void Bring(in Asking asking, List<Use> uses);
}

/// <summary>A part that comes before a use of the thing it belongs to, such as a warning written on a door.</summary>
public interface IComesFirst
{
    /// <summary>What comes first, in words for whoever asked, and then the use isn't done and waits to be asked for again. Null when nothing does.</summary>
    string? Before(in Asking asking, Verb verb);
}

/// <summary>A part of a thing that can change, and keeps that when the game is saved.</summary>
public interface IKeeps
{
    /// <summary>What it is called in a save. It stays the same for good, and no other part of the thing has it.</summary>
    string Part { get; }

    /// <summary>How it stands, in its own words, or null while it is as it was when the place began.</summary>
    string? Read();

    void Restore(string kept);

    /// <summary>The one thing that keeps it, for a part that several things have together, such as the lock of a house. Null for a part that is this thing's alone.</summary>
    string? KeptWith => null;
}

/// <summary>
/// A part that has to know where its thing stands, such as one that closes a way. Whatever it does about that ends when its
/// thing goes.
/// </summary>
public interface IStands
{
    /// <summary>The thing has been put here, moved, or has other coordinates now because the world's origin has moved.</summary>
    void Stood(in Usable thing);

    /// <summary>The thing is no longer here.</summary>
    void Gone();
}

/// <summary>
/// A part that can hold a thing shut: a lock, a bar on one side, magic. Several may, and it opens once none of them does.
/// </summary>
public interface IHoldsShut
{
    /// <summary>
    /// Why it doesn't open for whoever asks, in a sentence, or null when this part lets them. It is asked each time, so what
    /// was true on their last visit doesn't count, and as often as <see cref="IOffersUses.Offer"/>.
    /// </summary>
    string? WhyShut(in Asking asking);
}

/// <summary>A part that others can see something of.</summary>
public interface IShows
{
    /// <summary>Adds what shows of it, such as that a chest is open.</summary>
    void Show(List<Fact> facts);
}

/// <summary>The part that says what a thing is called. Without it, it goes by its identity.</summary>
/// <param name="Name">A name that nothing else here has, in one word, or null for one of many.</param>
/// <param name="Sort">What sort of thing it is, for one of many: the first barrel that the player sees is barrel-1 to them.</param>
/// <param name="Kind">Whether it is a thing or a way to somewhere.</param>
public sealed record Called(string? Name = null, string? Sort = null, ThingKind Kind = ThingKind.Something);

/// <summary>
/// The part of a thing that nobody has found. It looks like part of the wall: it has no words, no use and no name until
/// <see cref="Things.Find"/>.
/// </summary>
public sealed record Hidden;

/// <summary>Gives parts to things and to people.</summary>
public static class Giving
{
    /// <summary>Gives a thing or a person a part. What it offers, brings, shows and keeps counts from now on.</summary>
    public static Actor Give<T>(this Actor to, T part) where T : class
    {
        ArgumentNullException.ThrowIfNull(to);
        to.Add(part);
        if (!to.TryGet(out Parts? parts)) to.Add(parts = new Parts());
        parts.Add(part);
        return to;
    }

    /// <summary>Takes a part away again. False when it had none of this kind.</summary>
    public static bool Take<T>(this Actor from) where T : class
    {
        ArgumentNullException.ThrowIfNull(from);
        if (!from.TryGet(out T? part)) return false;
        if (from.TryGet(out Parts? parts)) parts.Remove(part);
        return from.Remove<T>();
    }

    /// <summary>
    /// Why a thing doesn't open for whoever asks, or null when it does or stands open already: no hand moves it, or the first
    /// of its parts that holds it (<see cref="IHoldsShut"/>). A part that leads somewhere asks this as well, so that a door
    /// that doesn't open lets nobody in, and says why in the same words.
    /// </summary>
    public static string? WhyShut(this in Asking asking)
    {
        if (asking.Of.Actor.TryGet(out Openable? its))
        {
            if (!its.Shut) return null;
            if (its.NoHand is string no) return no;
        }
        if (asking.Of.Actor.TryGet(out Parts? parts))
            foreach (IHoldsShut part in parts.Holds)
                if (part.WhyShut(asking) is string why) return why;
        return null;
    }
}

/// <summary>The parts of one thing or person, by what each of them can do, in the order in which they were given.</summary>
internal sealed class Parts
{
    internal List<IOffersUses> Offers { get; } = [];
    internal List<IBringsUses> Brings { get; } = [];
    internal List<IComesFirst> First { get; } = [];
    internal List<IKeeps> Keeps { get; } = [];
    internal List<IShows> Shows { get; } = [];
    internal List<IStands> Stands { get; } = [];
    internal List<IHoldsShut> Holds { get; } = [];

    internal void Add(object part)
    {
        if (part is IOffersUses offers) Offers.Add(offers);
        if (part is IBringsUses brings) Brings.Add(brings);
        if (part is IComesFirst first) First.Add(first);
        if (part is IKeeps keeps) Keeps.Add(keeps);
        if (part is IShows shows) Shows.Add(shows);
        if (part is IStands stands) Stands.Add(stands);
        if (part is IHoldsShut holds) Holds.Add(holds);
    }

    internal void Remove(object part)
    {
        Offers.RemoveAll(one => ReferenceEquals(one, part));
        Brings.RemoveAll(one => ReferenceEquals(one, part));
        First.RemoveAll(one => ReferenceEquals(one, part));
        Keeps.RemoveAll(one => ReferenceEquals(one, part));
        Shows.RemoveAll(one => ReferenceEquals(one, part));
        Stands.RemoveAll(one => ReferenceEquals(one, part));
        Holds.RemoveAll(one => ReferenceEquals(one, part));
    }
}
