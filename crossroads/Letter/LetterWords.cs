using Crossroads.Houses;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Containers;
using RustyWorlds.Developing;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Questing;
using RustyWorlds.Reading;

namespace Crossroads.Letter;

/// <summary>How the road of the letter says what there is to say.</summary>
internal sealed class LetterWords : IKnowingRules
{
    public double Lasts(string holder, Learned learned) => 30 * LetterMap.Day;
    public string Name(string id) => id == LetterMap.You ? "you" : Call(id);

    /// <summary>What somebody is called in a sentence. Most of them are something to the smith.</summary>
    internal static string Call(string who) => who switch { LetterMap.Wife => "the smith's wife", LetterMap.Sister => "the smith's sister", LetterMap.Daughter => "her daughter", _ => $"the {who}" };
    internal static string Begin(string words) => $"{char.ToUpperInvariant(words[0])}{words[1..]}";
    public string Time(double at) => LetterMap.When(at);
    string IKnowingRules.Say(Account account) => Say(account);
    internal static string Say(Account account) => account switch
    {
        { What: LetterDay.Arrived } => "the letter is in her hands",
        { What: LetterDay.Gone } => "the letter is gone for good",
        { Matter: LetterDay.LivesAt } => $"the smith's sister has moved to the farm, at {LetterMap.Clock(account.At)}",
        { What: LetterDay.IsDead } => $"{Call(account.Matter)} is dead",
        _ => $"{account.Matter}: {account.What}",
    };

    /// <summary>What the player did with the letter, as the journal has it, or null where something else on the page says it.</summary>
    internal static string? Did(string what) => what switch
    {
        LetterDay.Sold => $"I sold the letter to the pedlar, who stays until {LetterMap.Clock(LetterMap.At(LetterMap.PedlarGoes))}.",
        LetterDay.BoughtBack => "I bought the letter back.",
        Became.PutIn => "I laid the letter in a drawer.",
        Became.PutDown => "I laid the letter on the ground.",
        Became.Burnt => "I burnt the letter.",
        _ => null,
    };

    internal static string Notice(HousesGame game)
    {
        LetterDay day = game.Day!;
        string has = game.Letter == LetterIs.WithYou ? " You have the letter." : "", coins = day.Coins > 0 ? $" You have {day.Coins} coins." : "";
        return $"It is {LetterMap.When(game.Clock.Now)}.{has}{coins}";
    }

    internal static string Help(Func<InputAction, string, string> key) =>
        $"The smith has a letter for his sister, who lives in one of the two houses down the road. {key(Keys.Use, " talks to somebody and takes the letter. ")}{key(Keys.PutLetter, " puts it down, or into a drawer beside you. ")}{key(Keys.BurnLetter, " burns it. ")}{key(Keys.SetFire, " holds a torch to a house. ")}{key(Keys.ThrowWater, " throws water. ")}{key(Keys.LayBomb, " lays a bomb. ")}{key(Keys.Rest, " rests for an hour.")}".TrimEnd();

    /// <summary>What happened, in words.</summary>
    internal static string Say(Happening one) => one.What switch
    {
        "says" => $"{Begin(Call(one.Who!))}: {one.Why}",
        "moves" => "The smith's sister shuts her door, takes a bundle and goes west along the road.",
        "takes" => $"{Begin(Call(one.Who!))} finds the letter and takes it.",
        "sent" => $"{Begin(Call(one.Who!))} is to take the letter to her.",
        "gives" => $"{Begin(Call(one.Who!))} hands over the letter.",
        "dies" => $"{Begin(Call(one.Who!))} is dead.",
        "pedlar goes" => "The pedlar takes up his pack and goes.",
        "put down" => "You lay the letter on the ground. The wind gets up in the evening.",
        "put in" => "You lay the letter into the drawer.",
        "burns it" => "You hold your torch to the letter. It is gone.",
        _ => one.What,
    };

    /// <summary>What a test and a typed word are told of it.</summary>
    internal static void Here(HousesGame game, List<Fact> facts)
    {
        LetterDay day = game.Day!;
        facts.Add(new Fact("hour", LetterMap.HourOf(game.Clock.Now), $"it is {LetterMap.When(game.Clock.Now)}"));
        if (game.Letter == LetterIs.WithYou) facts.Add(new Fact("letter", "yours", "you have the letter"));
        if (day.Coins > 0) facts.Add(new Fact("coins", day.Coins, $"you have {day.Coins} coins"));
    }

    // For whoever wants to see each loss.

    internal static readonly (string Name, string Button, string Says)[] Losses =
    [
        ("she-moves", "She moves now", "She lives somewhere else. At eleven she goes to the farm by herself, and at once when her house burns. The weaver by the well can tell you where she is."),
        ("her-house-burns", "Her house burns", "Hold your torch to the left house, or press this. With the letter in its drawer the weaver may save it, if the neighbours help. Rest, and it burns on without you."),
        ("smith-dies", "The smith dies", "Whoever asked is dead. His wife takes it up, and what you have said stands."),
        ("wife-dies", "His wife dies", "After the smith nobody is left who asks for it, and it is over."),
        ("sister-dies", "The sister dies", "You can do this yourself while she stands before her house, with a bomb at its front. Then the letter is for her daughter at the farm."),
        ("daughter-dies", "The daughter dies", "After her mother nobody is left whom it is for. Bring it back to the smith."),
        ("carter-dies", "The carter dies", "Say no, and the smith sends the carter. If he dies on the way the letter lies on the road, and somebody else goes for it."),
    ];

    internal static DeveloperPage Page(HousesGame game) => new("letter", "The letter", page =>
    {
        page.Says("Each of these takes something away that the smith's letter needs. Ask 'quests.why letter' in the console at any time to see how it stands.");
        foreach ((string name, string button, string says) in Losses)
        {
            page.Says(says);
            page.Button(button, PageLines.Command("words.do", $"befalls {name}"), "", WhyNot(game, name));
        }
        page.Says("The letter itself you can lose in four ways. Burn it with your torch. Sell it to the pedlar beside the smithy: he takes it along at five in the afternoon. Lay it on the ground: the wind has it at eight in the evening. Or lay it into the drawer upstairs in either house and set that alight.");
        page.Says("If you say nothing at all, he sends somebody at two.");
        page.Switch("The neighbours help", game.Neighbours.Help, "words.do neighbours", "words.do neighbours", "They fetch water when a house burns, and the weaver sees to the letter first.");
    });

    internal static string? WhyNot(HousesGame game, string loss)
    {
        LetterDay day = game.Day!;
        return loss switch
        {
            "she-moves" => !day.IsUp(LetterMap.Sister) ? "She is dead." : day.HomeOf(LetterMap.Sister) == LetterDay.Farm ? "She lives at the farm already." : null,
            "her-house-burns" => day.HerHouseIsGone ? "It has burnt down." : null,
            _ => day.IsUp(loss[..^"-dies".Length]) ? null : "They are dead already.",
        };
    }

    internal static void Befalls(HousesGame game, string loss)
    {
        LetterDay day = game.Day!;
        if (loss == "she-moves") day.MovesNow();
        else if (loss == "her-house-burns") game.Light(game.SiteOf(LetterMap.HerHouse).Part(HouseMap.Front));
        else day.Kills(loss[..^"-dies".Length], "a developer's word");
        game.Clock.Look();
    }
}

/// <summary>What the journal has of it: one page, which says what the player knows by now and no more.</summary>
internal sealed class LetterPages(LetterDay day) : IJournalRules
{
    internal const string OfTheLetter = "letter";
    public IReadOnlyList<string> Headings { get; } = ["What others want"];
    public Text? Find(string id) => id == OfTheLetter && day.Quest is Quest quest && (day.IsAsked || quest.Has(LetterDay.HasWritten)) ? new(OfTheLetter, "A letter for the smith's sister", Of(quest)) { Under = Headings[0] } : null;

    private string Of(Quest quest)
    {
        // Somebody else may have taken it up since, and then it was not they who asked.
        string asked = day.AskedBy ?? quest.Asker!;
        List<(double At, string Says)> lines = [(quest.AskedAt!.Value, $"{LetterWords.Begin(LetterWords.Call(asked))} wants a letter taken to {(asked == LetterMap.Smith ? "his" : "the smith's")} sister. She lives in the left one of the two houses, west along the road, I was told. It is worth {LetterDay.Pays} coins.")];
        if (quest.AnsweredAt is double said)
            lines.Add((said, quest.Answer switch { QuestAnswer.Yes => "I gave my word.", QuestAnswer.No => "I said no.", QuestAnswer.Later => "I said I would think about it.", _ => "I gave the letter back." }));
        foreach (Learned one in day.Knowledge.Of(LetterMap.You, day.Clock))
        {
            // The page is about the letter, and only some of them have to do with it.
            if (one.Account is { What: LetterDay.IsDead, Matter: LetterMap.Carter or LetterMap.Pedlar }) continue;
            string teller = one.From is string told ? $", says {LetterWords.Call(told)}" : "";
            string next = asked != quest.Asker && one.Account is { What: LetterDay.IsDead } && one.Account.Matter == asked ? $" It is {LetterWords.Call(quest.Asker!)} now who wants to hear of it." : "";
            lines.Add((one.Since, $"{LetterWords.Begin(LetterWords.Say(one.Account))}{teller}.{next}"));
        }
        foreach ((double at, string did) in day.Paper.DoneBy(LetterMap.You)) if (LetterWords.Did(did) is string says) lines.Add((at, says));
        if (day.EndHeard is double heard)
            lines.Add((heard, quest.End switch
            {
                LetterDay.Kept => $"{LetterWords.Begin(LetterWords.Call(quest.Asker!))} knows that she has it, and I kept my word.",
                LetterDay.WithoutYou => $"{LetterWords.Begin(LetterWords.Call(quest.Asker!))} knows that she has it. I hadn't given my word for it.",
                LetterDay.BroughtBack => "The letter is back where it came from. Nobody is left whom it was for.",
                LetterDay.GoneForGood => "The letter is lost, and there won't be another.",
                _ => "Nobody is left who asks for it.",
            }));
        return string.Join('\n', lines.OrderBy(static line => line.At).Select(static line => $"{LetterMap.When(line.At)}. {line.Says}"));
    }
}
