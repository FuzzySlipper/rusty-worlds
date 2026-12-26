using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Wagon;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Time;

namespace Crossroads.Causeway;

/// <summary>What the factor has decided.</summary>
/// <param name="At">When.</param>
/// <param name="Sends">Whether the second wagon goes.</param>
/// <param name="Why">What he goes by, in half a sentence.</param>
internal sealed record FactorsOrder(double At, bool Sends, string Why);

/// <summary>Everything a save has of the note's morning beside what the clerk's walk and the gate have already.</summary>
internal sealed record NoteSave
{
    /// <summary>What everybody knows, and what stands in the note.</summary>
    public KnowledgeState? Knows { get; init; }

    /// <summary>Whether somebody has cut the bell's rope.</summary>
    public bool Cut { get; init; }

    /// <summary>When the storekeeper pulls the rope next, and how often still.</summary>
    public double? Pulls { get; init; }
    public int Left { get; init; }

    /// <summary>When the bell was last heard.</summary>
    public double? Rang { get; init; }

    /// <summary>When the factor decides, or null once that moment was.</summary>
    public double? Decides { get; init; }
    public FactorsOrder? Order { get; init; }
}

/// <summary>
/// The morning on which a clerk brings a note that is true and of no use (docs/people.md). He counts nothing in the store, the
/// shut gate keeps him in and the grain out, and once it is open the two pass each other. The storekeeper rings twice when the
/// grain is there. At 09:29 the factor at the depot has to say whether a second wagon goes, by what he knows and not by what is so.
/// <para>What anybody knows comes to them at a moment of the clock's, whether or not the player is near, so it is the same wherever they are.</para>
/// </summary>
internal sealed class ClerksNote : IExplains
{
    internal static readonly ActorOrigin Storekeeper = ActorOrigin.Named("storekeeper"), Factor = ActorOrigin.Named("factor");

    /// <summary>The clerk's note, which knows what he has written on it, wherever it is.</summary>
    internal const string Note = "note";

    // What there is to know, and what can be said of it.
    internal const string Store = WagonMap.Store, Empty = "empty", Holding = "holds", Delivery = "delivery", Waits = "waits", Silent = "silent";

    /// <summary>How long after one stroke of the bell the next comes, how many are the sign for a delivery, and how long it swings, in seconds.</summary>
    internal const double Between = 2, Swings = 4;
    internal const int Strokes = 2;

    /// <summary>How long it takes to cut the rope, in seconds, and how far the bell is heard, in metres.</summary>
    internal const float Cutting = 1, Heard = 150;

    private static readonly Verb Cuts = new("cut", "Cuts it through for good.") { Takes = Verb.AtIt };
    internal static readonly Verb Asks = new("ask", "Asks what they know, and from whom they have it.");

    /// <summary>Everybody who knows the sign and may hear it. To the player it is a bell that rings twice.</summary>
    private static readonly ActorOrigin[] KnowTheSign = [Factor, SmallFight.Clerk];

    private readonly WagonGame game;
    private NoteSave now;

    internal ClerksNote(WagonGame game, NoteSave? saved)
    {
        this.game = game;
        now = saved ?? new NoteSave { Decides = NoteMap.Decides };
        if (now.Knows is { } knows) Knowledge.Restore(knows);
    }

    internal Knowledge Knowledge { get; } = new(new NoteWords());
    internal NoteSave Now => now with { Knows = Knowledge.Read(game.Clock.Now) };
    internal bool Cut => now.Cut;
    internal FactorsOrder? Order => now.Order;

    internal void Begin()
    {
        game.Roster.Send(game.Of(Storekeeper), Whereabouts.At(NoteMap.StorekeeperAt));
        game.Roster.Send(game.Of(Factor), Whereabouts.At(NoteMap.FactorAt));
    }

    // What follows the clock.

    internal Timed Bell => new Due("the bell", () => now.Pulls, at =>
    {
        int left = now.Left - 1;
        now = now with { Left = left, Pulls = left > 0 ? at + Between : null };
        if (now.Cut)
        {
            now = now with { Pulls = null };
            Happening silent = game.Tell("no bell", NoteMap.Bell, Storekeeper.Name, at: at);
            Knowledge.Learns(Storekeeper.Name, new(NoteMap.Bell, Silent) { At = at, Happening = silent.Number }, How.Found, at);
            return;
        }
        now = now with { Rang = at };
        game.Tell("rings", NoteMap.Bell, Storekeeper.Name, at: at, heard: ("a stroke of a bell", NoteMap.Sounds));
        if (left == 0) Signal(at);
    });

    /// <summary>
    /// The second stroke makes it the agreed sign: a delivery has come. That is what the storekeeper saw, but for how much it was,
    /// which no bell can say.
    /// </summary>
    private void Signal(double at)
    {
        // What he rings for, which needn't be the last he knows: the clerk may have counted between the strokes.
        Account rung = Knowledge.Of(Storekeeper.Name, at).Where(one => one.Account.What == Delivery).MaxBy(one => one.Account.At)!.Account with { Much = null };
        Knowledge.Hears(NoteMap.Bell, Storekeeper.Name, rung, How.Told, at);
        foreach (ActorOrigin who in KnowTheSign)
            if (game.Roster.Where(game.Of(who)) is Spot there && Vector3.Distance(there.Feet, NoteMap.Sounds) < Heard) Knowledge.Hears(who.Name, NoteMap.Bell, rung, How.Told, at);
    }

    public void Explain(Inspected of)
    {
        string who = game.NameOf(of.Who);
        if (who == Factor.Name && now.Decides is double decides) of.Add(About.Next, $"they decide at {of.Time(decides)} whether the second wagon goes");
        if (who == Factor.Name && now.Order is { } order) of.Add(About.Why, $"at {of.Time(order.At)} they {(order.Sends ? "sent" : "kept back")} the second wagon: {order.Why}");
        if (who == Storekeeper.Name && now.Pulls is double pulls) of.Add(About.Next, $"they pull the bell's rope at {of.Time(pulls)}, and {now.Left} times in all");
    }

    internal Timed Decision => new Due("the factor decides", () => now.Decides, at =>
    {
        Weighed store = Knowledge.GoesBy(Factor.Name, Store, at);
        FactorsOrder order = new(at, Sends: store.Goes?.Account.What == Empty, NoteWords.Reason(store));
        now = now with { Decides = null, Order = order };
        game.Tell("orders", CausewayMap.Board, Factor.Name, order.Sends ? "sends" : "keeps", at: at, why: order.Why);
    });

    // What the others here do and find out.

    /// <summary>The clerk has counted, before the storekeeper's eyes, and writes it down.</summary>
    internal void Counted(Happening count)
    {
        Account store = new(Store, count.Much == 0 ? Empty : Holding) { Much = count.Much, At = count.At, Happening = count.Number };
        Account his = Knowledge.Learns(CausewayMap.Clerk, store, How.Found, count.At).Account;
        Knowledge.Hears(Note, CausewayMap.Clerk, his, How.Told, count.At);
        Knowledge.Learns(Storekeeper.Name, store, How.Saw, count.At);
    }

    /// <summary>The gate opens before the two who have waited for it on either side, and each sees the other.</summary>
    internal void Opens(double at)
    {
        if (IsHeld(game.Clerk) && IsHeld(game.Way)) Knowledge.Learns(CausewayMap.Clerk, new(WagonMap.Wagon, Waits) { At = at }, How.Saw, at);

        static bool IsHeld(RustyWorlds.Roads.Journey? one) => one?.Held?.By == WagonMap.Gate;
    }

    /// <summary>The wagon has brought so many. The storekeeper pulls the rope at once.</summary>
    internal void Delivered(Happening arrived)
    {
        if (arrived.Much is not > 0) return;
        Account came = new(Store, Delivery) { Much = arrived.Much, At = arrived.At, Happening = arrived.Number };
        Knowledge.Learns(Storekeeper.Name, came, How.Saw, arrived.At);
        Knowledge.Learns(WagonGame.Driver.Name, came, How.Saw, arrived.At);
        now = now with { Pulls = arrived.At, Left = Strokes };
    }

    /// <summary>The clerk has put the note on the board, and the factor, who stands before it, reads it.</summary>
    internal void OnTheBoard(double at)
    {
        ReadBy(Factor.Name, at);
        game.Roster.Send(game.Of(Factor), Whereabouts.At(NoteMap.FactorReads));
    }

    private void ReadBy(string who, double at)
    {
        foreach (Learned written in Knowledge.Of(Note, at)) Knowledge.Hears(who, Note, written.Account, How.Read, at);
    }

    // What the player can do.

    internal void SeeToThings() => game.ComesWithItsGround(NoteMap.Bell, NoteMap.Rope, bell => bell.Give(new OneUse(new(Cuts, "Cut the rope") { Takes = Cutting }, _ =>
    {
        now = now with { Cut = true };
        return null;
    }) { WhyNot = () => now.Cut ? "The rope is cut already." : null }));

    internal void Give(Actor actor, string who) => actor.Give(new OneUse(new(Asks, $"Ask the {who} what they know"), _ => null));

    /// <summary>What somebody answers whom the player asks. The player knows it from then on, from them.</summary>
    internal string Answer(string who)
    {
        double at = game.Clock.Now;
        IReadOnlyList<Learned> all = Knowledge.Of(who, at);
        foreach (Learned one in all) Knowledge.Hears(game.NameOf(game.Player), who, one.Account, How.Told, at);
        return NoteWords.Answer(who, all, now.Order);
    }

    /// <summary>What the player reads on the board.</summary>
    internal string Board()
    {
        double at = game.Clock.Now;
        bool isThere = game.Fight!.Now.OnTheBoard is not null;
        if (isThere) ReadBy(game.NameOf(game.Player), at);
        return NoteWords.Board(isThere ? Knowledge.Of(Note, at) : [], now.Order);
    }

    /// <summary>How everything that happened to the store got about, and through whom.</summary>
    internal IEnumerable<string> Followed()
    {
        double at = game.Clock.Now;
        foreach (long happening in Knowledge.Holders.SelectMany(who => Knowledge.Of(who, at)).Where(one => one.Account.Matter == Store).Select(one => one.Account.Happening!.Value).Distinct().Order().ToArray())
            foreach (string line in Knowledge.TellFollowed(happening, at)) yield return line;
    }

    /// <summary>How far to one side the bell hangs at a moment.</summary>
    internal float Swung(double moment) => now.Rang is double rang && moment - rang is >= 0 and < Swings and double since ? (float)(.14 * (1 - since / Swings) * Math.Sin(since * 5)) : 0;
}
