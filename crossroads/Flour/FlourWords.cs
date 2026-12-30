using System.Globalization;
using Crossroads.Scenes;
using Crossroads.Wagon;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Questing;
using RustyWorlds.Reading;

namespace Crossroads.Flour;

/// <summary>How the flour road says what there is to say, and what anybody makes of what they know.</summary>
internal sealed class FlourWords(WagonGame game) : IKnowingRules
{
    public double Lasts(string holder, Learned learned) => 30 * FlourMap.Day;
    public string Name(string id) => id == game.NameOf(game.Player) ? "you" : $"the {id}";
    public string Time(double at) => When(at);
    public string Say(Account account) => account.What switch
    {
        FlourMorning.Crack => "something came down beyond the bend with a crack",
        FlourMorning.Lies => "a tree lies across the road",
        FlourMorning.Cleared => $"the road was cleared{(account.By is string by ? $" by {Name(by)}" : "")}",
        _ => "the flour is in the bin",
    };

    /// <summary>Such as "09:50".</summary>
    internal static string Hour(double at) => string.Create(CultureInfo.InvariantCulture, $"{(int)(at / 3600 % 24):00}:{(int)(at / 60 % 60 + 1e-6):00}");

    /// <summary>With the day, such as "day 2, 08:30".</summary>
    internal static string When(double at) => $"day {(int)(at / FlourMap.Day) + 1}, {Hour(at)}";

    internal static string Notice(WagonGame game)
    {
        FlourMorning flour = game.Flour!;
        string wants = flour.Quest is { IsOpen: true, Answer: QuestAnswer.Yes } quest && quest.Until(FlourMorning.Bakes) is double bakes
            ? $" The baker counts on you for flour, by {(bakes - game.Clock.Now > FlourMap.HourOf(bakes) * FlourMap.Hour ? "tomorrow " : "")}{Hour(bakes)}." : "";
        return $"It is {When(game.Clock.Now)}.{wants}{(flour.Coins > 0 ? $" You have {flour.Coins} coins." : "")}";
    }

    internal static string Help(Func<InputAction, string, string> key) =>
        $"A bakery and a smithy at the end of a road. Every morning a wagon brings flour, and this morning it hasn't come. {key(Keys.Use, "talks to somebody and uses things")}, {key(Keys.Rest, "rests for an hour")}, {key(Keys.Journal, "opens your journal")}.";

    /// <summary>What happened, in words, or null for what the road says for itself.</summary>
    internal static string? Say(Happening one) => one.What switch
    {
        "says" => $"The {one.Who}: {one.Why}",
        "falls" => "A tree comes down over the road.",
        "cleared" => $"{(one.By == "player" ? one.With is null ? "You drag the tree aside" : "You and the smith drag the tree aside" : $"The {one.By} drags the tree aside")}. The road is free.",
        "bakes" => one.Much > 0 ? $"The baker takes {one.Much} loaves out of the oven." : "The oven stays cold. There is nothing to bake with.",
        "smith goes" => "The smith puts his hammer down and goes out to look for the wagon.",
        "brings" => $"The smith puts {one.Much} sacks of flour into the bin.",
        "warned" => one.Why!,
        "rested" => $"You rest until {Hour(one.At)}.",
        "stops" when one.By == FlourMap.Tree => "The wagon stops: a tree lies across the road.",
        "done" when one.With == "clear" => "",
        "arrived" => one.Much < one.Of ? $"The wagon is at the bakery. {one.Much} of its {one.Of} sacks of flour fit in the bin, and the rest stay on it." : $"The wagon is at the bakery, and its {one.Of} sacks of flour are in the bin.",
        "flour" => one.Why switch
        {
            FlourMorning.Kept => "\"The flour is here!\" The baker looks over at you. \"Come, I have something for you.\"",
            FlourMorning.WithoutYou => "\"The flour is here!\" The baker takes the lid off the bin.",
            FlourMorning.TooLate => "It is half past eight, and there is no flour. There will be no bread today.",
            _ => "Nobody waits for the flour any more.",
        },
        _ => null,
    };

    /// <summary>What a test and a typed word are told of it.</summary>
    internal static void Here(WagonGame game, List<Fact> facts)
    {
        FlourMorning flour = game.Flour!;
        facts.Add(new Fact("hour", FlourMap.HourOf(game.Clock.Now), $"it is {When(game.Clock.Now)}"));
        facts.Add(new Fact("sacks", (int)flour.Sacks, $"there {(flour.Sacks == 1 ? "is 1 sack" : $"are {flour.Sacks} sacks")} of flour in the bin"));
        if (flour.Loaves > 0) facts.Add(new Fact("loaves", flour.Loaves, $"{flour.Loaves} loaves lie on the baker's table"));
        if (flour.Coins > 0) facts.Add(new Fact("coins", flour.Coins, $"you have {flour.Coins} coins"));
        if (flour.Quest is { IsOpen: true } quest) facts.Add(new Fact("flour", quest.Answer.ToString().ToLowerInvariant(), "the baker waits for flour"));
    }
}

/// <summary>What the journal has of it: one page, which says what the player knows by now and no more.</summary>
internal sealed class FlourPages(FlourMorning flour) : IJournalRules
{
    internal const string OfTheFlour = "flour";
    public IReadOnlyList<string> Headings { get; } = ["What others want"];
    public Text? Find(string id) => id == OfTheFlour && flour.Quests.All.Count > 0 ? new(OfTheFlour, "Flour for the bakery", string.Join("\n\n", flour.Quests.All.Reverse().Where(one => one.Asker is not null).Select(Of))) { Under = Headings[0] } : null;

    private string Of(Quest quest)
    {
        List<string> lines = [$"{FlourWords.When(quest.AskedAt!.Value)}. The baker has no flour, for the wagon hasn't come. Three sacks would do, by half past eight the next morning, when she bakes. She gives four coins for them."];
        if (quest.AnsweredAt is double said)
            lines.Add($"{FlourWords.When(said)}. {quest.Answer switch { QuestAnswer.Yes => "I gave her my word.", QuestAnswer.No => "I said no.", QuestAnswer.Later => "I said I would think about it.", _ => "I took my word back." }}");
        double upTo = quest.EndedAt ?? double.PositiveInfinity;
        foreach (string known in flour.PlayerKnows(quest.Began, upTo)) lines.Add(known);
        if (quest.EndedAt is double over)
            lines.Add($"{FlourWords.When(over)}. {quest.End switch { FlourMorning.Kept => "She has her flour, and I kept my word.", FlourMorning.WithoutYou => "She has her flour, and she didn't need my word for it.", FlourMorning.TooLate => "It was too late. There was no bread.", _ => "Nobody waits for it any more." }}");
        return string.Join("\n", lines);
    }
}
