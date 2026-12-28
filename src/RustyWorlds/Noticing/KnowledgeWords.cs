namespace RustyWorlds.Noticing;

/// <summary>What somebody knows and how something got about, in lines to read. They are for whoever works on a game: a player asks people.</summary>
public static class KnowledgeWords
{
    /// <summary>One thing that somebody knows: when it was, what, how they came to know it, and how sure they are.</summary>
    public static string Say(this Knowledge knowledge, Learned one)
    {
        ArgumentNullException.ThrowIfNull(knowledge);
        ArgumentNullException.ThrowIfNull(one);
        (IKnowingRules rules, Account of) = (knowledge.Rules, one.Account);
        string when = rules.Time(of.At), learned = rules.Time(one.Since), from = one.From is string teller ? rules.Name(teller) : "";
        string how = one.How switch
        {
            How.Saw => "Saw it",
            How.Heard => "Heard it",
            How.Smelled => "Smelled it",
            How.Felt => "Felt it",
            How.Found => "Found it",
            How.Reasoned => "Put it together",
            How.Read => $"Read it, {from}",
            _ => $"Told by {from}",
        };
        string began = one.From is not null && of.Began != one.From ? $", who has it from {rules.Name(of.Began)}" : "";
        if (one.How == How.Read && began.Length > 0) began = $", written by {rules.Name(of.Began)}";
        // While they go on seeing it, its time moves on, and when they learned it stays. Of a happening they can have heard a bang first, and seen only later what came of it.
        string since = learned == when ? "" : !one.Own || one.Since >= of.At ? $", {learned}" : of.Happening is null ? $" from {learned} on" : $", and knew that there was something from {learned} on";
        return $"{(of.GiveOrTake >= 60 ? "about " : "")}{when}  {rules.Say(of)}. {how}{since}{began}. {of.Sure switch { Sure.Certain => "Certain", Sure.Fairly => "Fairly sure", _ => "Hardly sure" }}.";
    }

    /// <summary>Everything that somebody knows, the latest first.</summary>
    public static IReadOnlyList<string> Tell(this Knowledge knowledge, string holder, double at)
    {
        ArgumentNullException.ThrowIfNull(knowledge);
        return [.. knowledge.Of(holder, at).OrderByDescending(one => one.Account.At).ThenByDescending(one => one.Since).Select(knowledge.Say)];
    }

    /// <summary>Why somebody takes something to be so: what they go by, and what they know that says otherwise.</summary>
    public static string Why(this Knowledge knowledge, string holder, string matter, double at)
    {
        ArgumentNullException.ThrowIfNull(knowledge);
        (Learned? goes, IReadOnlyList<Learned> others) = knowledge.GoesBy(holder, matter, at);
        return goes is null ? $"{knowledge.Rules.Name(holder)} knows nothing of it."
            : $"{knowledge.Say(goes)}{string.Concat(others.Select(one => $" Though: {knowledge.Say(one)}"))}";
    }

    /// <summary>Everybody whom a happening has reached, further in below whoever they have it from.</summary>
    public static IReadOnlyList<string> TellFollowed(this Knowledge knowledge, long happening, double at)
    {
        ArgumentNullException.ThrowIfNull(knowledge);
        return [.. knowledge.Follow(happening, at).Select(one => $"{new string(' ', one.Deep * 2)}{knowledge.Rules.Name(one.Holder)}: {knowledge.Say(one.Learned)}")];
    }
}
