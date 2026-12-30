using RustyWorlds.Noticing;

namespace Crossroads.Causeway;

/// <summary>What the people of the note's morning remember, whom they believe, and what they say of it.</summary>
internal sealed class NoteWords : IKnowingRules
{
    private const double Month = 30 * 24 * 60 * 60;

    public double Lasts(string holder, Learned learned) => holder == ClerksNote.Note ? double.PositiveInfinity : Month;

    /// <summary>The note says what he wrote, and the bell is as good as the storekeeper's word.</summary>
    public Sure Trusts(string holder, string from, Account account, How how) =>
        how == How.Read || holder is ClerksNote.Note or NoteMap.Bell || from == NoteMap.Bell || account.Sure == Sure.Hardly ? account.Sure : account.Sure - 1;

    public string Name(string id) => id == "player" ? "you" : $"the {id}";
    public string Time(double at) => CausewayWords.Hour(at);
    public string Say(Account account) => account.What switch
    {
        ClerksNote.Empty => "the store is empty",
        ClerksNote.Holding => $"there are {Sacks(account.Much)} in the store",
        ClerksNote.Delivery => $"{(account.Much is null ? "a delivery" : Sacks(account.Much))} came to the store",
        ClerksNote.Waits => "the wagon stood at the gate with its grain",
        _ => "the bell doesn't ring",
    };

    private static readonly string[] Numbers = ["no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen"];
    private static string Sacks(double? many) => $"{(many is >= 0 and <= 14 ? Numbers[(int)many] : many)} {(many == 1 ? "sack" : "sacks")}";

    // What they say to the player.

    internal static string Answer(string who, IReadOnlyList<Learned> all, FactorsOrder? order)
    {
        List<string> says = [.. all.Select(one => Spoken(who, one))];
        bool counted = all.Any(one => one.Account.What is ClerksNote.Empty or ClerksNote.Holding), came = all.Any(one => one.Account.What == ClerksNote.Delivery);
        if (who == ClerksNote.Factor.Name)
        {
            if (all.Count == 0) says.Add("I have heard nothing from the store yet.");
            says.Add(order is null ? $"At {CausewayWords.Hour(NoteMap.Decides)} I have to say whether a second wagon goes." : $"So the second wagon {(order.Sends ? "goes" : "stays here")}: {order.Why}.");
        }
        else if (who == ClerksNote.Storekeeper.Name)
        {
            if (all.Count == 0) says.Add("The clerk is about to count what is in the store.");
            if (counted && came && Last(all, ClerksNote.Delivery) > all.Where(one => one.Account.What != ClerksNote.Delivery && one.Account.Matter == ClerksNote.Store).Max(one => one.Account.At)) says.Add("The clerk wrote his note before that, so it doesn't say so.");
        }
        else if (who == CausewayMap.Clerk) says.Add(counted ? "My note says what I counted, and nothing else. Nobody has asked me for more." : "I am here to count what is in the store.");
        else if (all.Count == 0) says.Add("I have fourteen sacks for the store. I hope the gate is open.");
        return $"\"{string.Join(" ", says)}\"";

        static double Last(IReadOnlyList<Learned> all, string what) => all.Where(one => one.Account.What == what).Max(one => one.Account.At);
    }

    private static string Spoken(string who, Learned one)
    {
        (string at, string since, double? many) = (CausewayWords.Hour(one.Account.At), CausewayWords.Hour(one.Since), one.Account.Much);
        string store = one.Account.What == ClerksNote.Empty ? "The store was empty" : $"There {(many == 1 ? "was" : "were")} {Sacks(many)} in the store";
        return one.Account.What switch
        {
            ClerksNote.Waits => $"The wagon stood at the gate at {at} with its grain. I saw it as I went out.",
            ClerksNote.Silent => $"I pulled the rope at {at}, and the bell didn't ring. Somebody has cut the rope.",
            ClerksNote.Delivery when one.From == NoteMap.Bell => $"A delivery came to the store at {at}. I heard the bell ring twice, and that is what it means. It doesn't say how much.",
            ClerksNote.Delivery when who == Wagon.WagonGame.Driver.Name => $"I brought {Sacks(many)} to the store at {at}.",
            ClerksNote.Delivery => $"{Sacks(many)[..1].ToUpperInvariant()}{Sacks(many)[1..]} came at {at}. I saw them brought in.",
            _ when one.How == How.Read => $"{store} at {at}. I read that at {since} in the clerk's note, and he counted it himself.",
            _ when who == CausewayMap.Clerk => $"{store} at {at}. I counted it myself.",
            _ => $"{store} at {at}. I saw the clerk count.",
        };
    }

    /// <summary>What the factor goes by, in half a sentence.</summary>
    internal static string Reason(in Weighed store)
    {
        if (store.Goes is not Learned goes) return "nobody has told me anything of the store";
        string at = CausewayWords.Hour(goes.Account.At);
        if (goes.Account.What == ClerksNote.Empty) return $"the store was empty at {at}, and I have heard of nothing that came later";
        if (goes.Account.What == ClerksNote.Holding) return $"there {(goes.Account.Much == 1 ? "was" : "were")} {Sacks(goes.Account.Much)} in the store at {at}";
        return store.Others.FirstOrDefault(one => one.Account.What == ClerksNote.Empty) is not Learned note ? $"a delivery came at {at}"
            : $"a delivery came at {at}, and the note tells of {CausewayWords.Hour(note.Account.At)}{(note.Since > goes.Since ? ", though I read it last" : "")}";
    }

    /// <summary>What there is to read on the board.</summary>
    internal static string Board(IReadOnlyList<Learned> written, FactorsOrder? order)
    {
        string note = string.Concat(written.Select(one => $"\"In the store at {CausewayWords.Hour(one.Account.At)}: {(one.Account.What == ClerksNote.Empty ? "nothing" : Sacks(one.Account.Much))}. The clerk.\""));
        string its = order is null ? "" : $"\"{CausewayWords.Hour(order.At)}: the second wagon {(order.Sends ? "goes to the store" : "stays here")}. The factor.\"";
        return note.Length + its.Length == 0 ? "There is nothing on it." : string.Join(" ", new[] { note, its }.Where(one => one.Length > 0));
    }

    /// <summary>What the page has to say, which is no more than the player could find out.</summary>
    internal static string? Say(RustyWorlds.Playing.Happening one) => one.What switch
    {
        "rings" => "The bell in the yard rings.",
        "no bell" => $"{(one.By == RustyWorlds.Playing.Sight.Someone ? "Someone" : "The storekeeper")} pulls what is left of the rope, and no bell rings.",
        "orders" => $"{(one.By == RustyWorlds.Playing.Sight.Someone ? "Someone" : "The factor")} pins an order to the board: the second wagon {(one.With == "sends" ? "goes" : "stays here")}.",
        "followed" => one.Why is { Length: > 0 } lines ? $"So it got about:\n{lines}" : "Nobody knows anything of the store yet.",
        _ => null,
    };

    /// <summary>What the page says all the time: the hour, the gate, and what happened last.</summary>
    internal static string Notice(Wagon.WagonGame game, string last)
    {
        string hour = CausewayWords.Hour(Math.Floor(game.Clock.Now)), next = game.GateShut ? $"The gate opens at {CausewayWords.Hour(CausewayMap.At(9, 28))}." : "The gate is open.";
        string factor = game.Note!.Order is FactorsOrder order ? $"The factor has decided: the second wagon {(order.Sends ? "goes" : "stays here")}." : $"The factor decides at {CausewayWords.Hour(NoteMap.Decides)}.";
        // The page draws several spaces as one, and how far a line is set in says from whom they have it.
        return last.Length > 0 ? $"It is {hour}. {next} {factor}\n{last.Replace("  ", "\u00a0\u00a0")}" : $"It is {hour}. {next} {factor}";
    }

    /// <summary>What one can do on the morning of the note, shown in the developer menu.</summary>
    internal static string Help(Func<Rusty.Engine.Input.InputAction, string, string> key) =>
        $"{key(Scenes.Keys.Use, " uses what you point at: ask the storekeeper, the clerk, the driver or the factor, cut the bell's rope, read the board, pull the lever by the gate. ")}{key(Scenes.Keys.UseChosen, " does what is chosen on the hotbar. ")}{key(Scenes.Keys.Rest, " lies down for half a minute. ")}{key(Scenes.Keys.Commands, " has \"Who knows of it\", which shows how the news got about.")}".Trim();
}
