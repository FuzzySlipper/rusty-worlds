using Crossroads.Houses;
using RustyWorlds.Containers;
using RustyWorlds.Conversing;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Questing;

namespace Crossroads.Letter;

/// <summary>What one can say to the people of the letter, and what they answer. Everybody answers by what they know themselves, and what they say the player knows from then on, from them.</summary>
internal sealed class LetterAsking : IConversationRules, ITalkViewRules
{
    /// <summary>How near one has to be for it, in metres.</summary>
    internal const float Range = 3.5f;

    internal const string Wrong = "what-is-wrong", Yes = "promise", No = "refuse", Later = "later", SheHasIt = "she-has-it", BringBack = "bring-back", IsGone = "it-is-gone", WhatCame = "what-came-of-it", Pay = "pay", WhereIsShe = "where-is-she", WhereIsIt = "where-is-the-letter", Hand = "hand-over", Sell = "sell", Buy = "buy-back";

    private readonly LetterDay day;
    private readonly HousesGame game;

    internal LetterAsking(LetterDay day, HousesGame game)
    {
        (this.day, this.game) = (day, game);
        Conversations = new Conversations(this,
        [
            new(new(Wrong, "Asks what they want of you."), one => IsAsker(one) && Open is { Answer: not QuestAnswer.Yes } ? "What can I do for you?" : null, one => WhatIsWrong(one.Who)),
            new(new(Yes, "Says that you will take the letter."), one => !IsAsker(one) || !Has(one.Who) ? null : MayAnswer ? "I'll take it to her." : Open is { Answer: QuestAnswer.Yes } && day.For is not null ? "Give me the letter again. I'll take it to her." : null, one => Says(one.Who, QuestAnswer.Yes)),
            new(new(No, "Says that you can't."), one => IsAsker(one) && MayAnswer && Open!.Answer is QuestAnswer.None or QuestAnswer.Later ? "I can't." : null, one => Says(one.Who, QuestAnswer.No)),
            new(new(Later, "Says that you will think about it."), one => IsAsker(one) && MayAnswer && Open!.Answer is QuestAnswer.None ? "Let me think about it." : null, one => Says(one.Who, QuestAnswer.Later)),
            new(new(Hand, "Gives her the letter."), one => one.Who == day.For && Has(LetterMap.You) ? "I have a letter for you." : null, one => Gives(one.Who)),
            new(new(SheHasIt, "Tells them that she has the letter."), one => IsAsker(one) && Open is not null && Mine(Paper.Latest) == LetterDay.Arrived ? "She has your letter." : null, one => TellsArrived(one.Who)),
            new(new(BringBack, "Gives the letter back."), one => IsAsker(one) && Open is not null && Has(LetterMap.You) ? KnowsNobodyIsLeft ? "I couldn't give it to her. She is dead, and her daughter too." : KnowsSheIsDead ? "I couldn't give it to her. She is dead. Here is your letter." : "I can't do it after all. Here is your letter." : null, one => GivesBack(one.Who)),
            new(new(IsGone, "Tells them that you don't have the letter any more."), one => IsAsker(one) && Open is { Answer: QuestAnswer.Yes } && !Has(LetterMap.You) && Mine(Paper.Latest) != LetterDay.Arrived ? "I don't have your letter any more." : null, one => TellsGone(one.Who)),
            new(new(WhatCame, "Asks what has come of the letter."), one => IsAsker(one) && day.Quest is { IsOpen: false } && day.IsAsked && day.EndHeard is null ? "What has come of your letter?" : null, _ => TellsEnd()),
            new(new(Pay, "Takes what they have for you."), one => one.Who == day.Quest?.Asker && day.Owes > 0 ? "You have something for me?" : null, _ => Pays()),
            new(new(WhereIsShe, "Asks where the smith's sister is."), static one => one.Who is LetterMap.Weaver or LetterMap.Daughter ? "Where is the smith's sister?" : null, one => Where(one.Who)),
            new(new(WhereIsIt, "Asks whether they have seen the letter."), one => one.Who == LetterMap.Weaver && day.IsAsked && !Has(LetterMap.You) ? "Have you seen a letter for her?" : null, _ => WhereItIs()),
            new(new(Sell, "Sells the letter."), one => one.Who == LetterMap.Pedlar && Has(LetterMap.You) ? $"What would you give me for this letter?" : null, _ => Sells()),
            new(new(Buy, "Buys the letter back."), one => one.Who == LetterMap.Pedlar && Has(LetterMap.Pedlar) ? "I want the letter back." : null, _ => Buys()) { WhyNot = _ => day.Coins < LetterDay.Price ? $"He wants {LetterDay.Price} coins for it, and you have {day.Coins}." : null },
        ], kept: 16);
    }

    internal Conversations Conversations { get; }
    private TheLetter Paper => game.TheLetter;
    private Quest? Open => day.Quest is { IsOpen: true, Asker: not null } quest ? quest : null;

    /// <summary>Whether they have told the player what it is about. Before that they can't know what they would be saying yes to.</summary>
    private bool MayAnswer => Open is { Answer: not QuestAnswer.Yes } && day.IsAsked;
    private bool IsAsker(Spoken one) => one.Who == day.Quest?.Asker;
    private bool Has(string who) => Paper.With == who;
    private string? Mine(string matter) => day.What(LetterMap.You, matter);
    private bool KnowsSheIsDead => Mine(LetterMap.Sister) == LetterDay.IsDead;
    private bool KnowsNobodyIsLeft => KnowsSheIsDead && Mine(LetterMap.Daughter) == LetterDay.IsDead;
    private static Spoken To(string who, double at) => new(who, LetterMap.You, at);
    private Spoken To(string who) => To(who, game.Clock.Now);

    // A quarter of an hour without a word, and one begins anew.
    double IConversationRules.Lasts => 15 * 60;

    // What they answer.

    private Reply WhatIsWrong(string who)
    {
        Quest quest = Open!;
        bool another = quest.Has(LetterDay.HasWritten);
        day.HasAsked();
        string whose = who == LetterMap.Smith ? "my sister" : "my husband's sister", lost = another ? "The first letter is gone, so I have written it again. " : "";
        if (!Has(who)) return new($"\"I had a letter for {whose}. It is on its way already.\"") { Ends = true };
        string mourns = who == LetterMap.Wife ? "My husband is dead, and she has to hear of it. " : "";
        return $"\"{mourns}{lost}This letter is for {whose}. She lives in the left one of the two houses, west along the road, past the barn. Would you take it to her? I'd give you {LetterDay.Pays} coins. If I don't hear from you {(another ? "in a few hours" : "by two")} I'll send somebody else.\"";
    }

    private Reply Says(string who, QuestAnswer answer)
    {
        // Whoever has given their word needn't give it again.
        if (Open!.Answer != QuestAnswer.Yes && day.Answers(answer) is string no) return new Reply(no);
        if (answer == QuestAnswer.Yes) Paper.GoesTo(LetterMap.You, Became.Given, game.Clock.Now, by: who);
        return answer switch
        {
            QuestAnswer.Yes => new("\"Thank you. Into her own hands, if you can. And tell me when she has it.\"") { Ends = true },
            QuestAnswer.Later => new($"\"Do that. {(day.Quest!.Has(LetterDay.HasWritten) ? "In a few hours" : "At two")} I'll send somebody else.\"") { Ends = true },
            _ => new("\"Then I'll send somebody else.\"") { Ends = true },
        };
    }

    private Reply Gives(string who)
    {
        Paper.GoesTo(who, Became.Given, game.Clock.Now, by: LetterMap.You);
        day.LearnsOfIt(LetterMap.You, How.Saw);
        return who == LetterMap.Sister ? "She looks at the hand on it. \"From my brother! Thank you for coming all this way.\"" : "She turns it over. \"It is for my mother. I'll read it for her.\"";
    }

    private Reply TellsArrived(string who)
    {
        // It counts once they know of it, and they learn it from you.
        bool pays = Open!.Answer == QuestAnswer.Yes;
        day.Tells(LetterMap.You, who, Paper.Latest);
        return pays ? "\"She has it? Good. I have something for you.\"" : "\"She has it? Good. That is a weight off my mind.\"";
    }

    private Reply GivesBack(string who)
    {
        (bool nobody, bool dead) = (KnowsNobodyIsLeft, KnowsSheIsDead);
        // They hear it from the player, as far as the player knows it.
        day.Tells(LetterMap.You, who, LetterMap.Sister);
        day.Tells(LetterMap.You, who, LetterMap.Daughter);
        if (Open!.Answer == QuestAnswer.Yes && !nobody && day.For is not null) day.Answers(QuestAnswer.GivenBack);
        Paper.GoesTo(who, Became.Given, game.Clock.Now, by: LetterMap.You);
        return new(nobody ? "For a long while there is no answer. \"Then nobody will read it. Thank you for telling me yourself.\""
            : dead ? "For a long while there is no answer. \"Thank you for telling me yourself. Leave the letter here, I'll see to it.\"" : "\"Better so than that it lies about somewhere. I'll see to it.\"") { Ends = true };
    }

    private Reply TellsGone(string who)
    {
        // Whoever has sold it knows to whom, and here everybody knows when he goes.
        bool sold = Paper.WasWith(LetterMap.Pedlar), over = Paper.History.IsOver && (Mine(Paper.Latest) == LetterDay.Gone || sold);
        if (!over) return sold && Has(LetterMap.Pedlar) ? $"\"You have sold it? Then get it back from him. He is here until {LetterMap.PedlarGoes}:00.\"" : "\"Then it has to be somewhere. Look for it, or ask the weaver, who lives by the houses. She sees everything.\"";
        bool another = Open!.Has(LetterDay.HasWritten), left = day.For is not null;
        string how = Paper.History.Last switch
        {
            { What: LetterDay.WentAway } => "You have sold it, and he is gone.",
            { What: Became.Burnt, ByName: TheLetter.You } => "You have burnt it.",
            { What: Became.Burnt } => "Burnt.",
            _ => "Gone.",
        };
        day.LearnsOfIt(LetterMap.You, How.Reasoned);
        day.Tells(LetterMap.You, who, Paper.Latest);
        return !left ? $"\"{how} And who would have read it?\"" : another ? $"\"{how} That was the second one. I'll let it be, and go to see her myself some day.\"" : $"\"{how} Well, it was only paper. I'll write it again.\"";
    }

    private Reply TellsEnd()
    {
        day.HearsEnd();
        return day.Quest!.End switch
        {
            LetterDay.Kept => "\"She has it, and you have kept your word. I have something for you.\"",
            LetterDay.WithoutYou => "\"She has it by now. Somebody else took it to her.\"",
            LetterDay.BroughtBack => "\"It came back. There is nobody left to read it.\"",
            _ => "\"It is lost, and I'm not writing another.\"",
        };
    }

    private Reply Pays()
    {
        day.HearsEnd();
        return $"You are given {day.TakesPay()} coins. \"And thank you.\"";
    }

    private Reply Where(string who)
    {
        if (day.What(who, LetterMap.Sister) == LetterDay.IsDead || who == LetterMap.Daughter && !day.IsUp(LetterMap.Sister))
        {
            if (who == LetterMap.Daughter) day.LearnsThat(who, LetterMap.Sister, LetterDay.IsDead, How.Reasoned);
            day.Tells(who, LetterMap.You, LetterMap.Sister);
            if (day.What(who, LetterMap.Daughter) == LetterDay.IsDead)
            {
                day.Tells(who, LetterMap.You, LetterMap.Daughter);
                return "\"She is dead, and her daughter too. There is nobody left at the farm.\"";
            }
            return who == LetterMap.Daughter ? "\"My mother is dead. If there is anything for her, you can give it to me.\"" : "\"She is dead. Her daughter lives at the farm, further west, past the hedge.\"";
        }
        if (who == LetterMap.Daughter) return day.HomeOf(LetterMap.Sister) == LetterDay.Farm ? "\"My mother? She lives here with me now. If she isn't here she will be back soon.\"" : "\"My mother lives in the left one of the two houses, down the road.\"";
        if (day.What(who, LetterDay.LivesAt) is null) return "\"There, in the left house. She stands before her door.\"";
        double since = day.Knowledge.GoesBy(who, LetterDay.LivesAt, game.Clock.Now).Goes!.Account.At;
        day.Tells(who, LetterMap.You, LetterDay.LivesAt);
        return $"\"She has moved to the farm, to her daughter. That was at {LetterMap.Clock(since)}. You go west along the road and past the hedge. At noon she comes by to see whether anybody has left something for her.\"";
    }

    private Reply WhereItIs()
    {
        if (Has(LetterMap.Weaver)) return "\"I have it here. I got it out of the fire.\"";
        if (Paper.Is == LetterIs.InItsDrawer) return $"\"It lies in the drawer upstairs in the {HouseMap.Houses[Paper.House].Name} house.\"";
        if (day.HasArrived)
        {
            WeaverSays();
            return "\"She has it. She told me so.\"";
        }
        if (Paper.WasLostInItsDrawer)
        {
            WeaverSays();
            return $"\"It was in the {HouseMap.Houses[Paper.House].Name} house, and that is gone. I'm sorry.\"";
        }
        return "\"No, I haven't seen any.\"";

        void WeaverSays()
        {
            day.LearnsOfIt(LetterMap.Weaver, How.Saw);
            day.Tells(LetterMap.Weaver, LetterMap.You, Paper.Latest);
        }
    }

    private Reply Sells()
    {
        day.Sells();
        return $"He holds it against the light. \"A sealed one? There is always somebody who wants to know. {LetterDay.Price} coins. I'm here until {LetterMap.PedlarGoes}:00, should you be sorry.\"";
    }

    private Reply Buys()
    {
        day.BuysBack();
        return "\"I thought so. No harm done.\"";
    }

    // How one speaks to them: with a screen of its own for whoever plays with keys, and a word at a time for whoever types.

    /// <summary>Opens the screen for somebody. False for whoever plays in words.</summary>
    internal Func<string, bool>? Opens { get; set; }

    internal void Talk(string who)
    {
        if (Opens?.Invoke(who) != true) game.Happenings.Add(new(0, game.Clock.Now, "says") { Who = who, Why = Greeting(who) });
    }

    /// <summary>Whether somebody can be asked this now, or told.</summary>
    internal bool Offers(string who, string topic) => WhyNot(who) is null && Conversations.Of(To(who)).Any(use => use.Verb.Name == topic);
    internal string? WhyNot(string who, string topic) => Conversations.Of(To(who)).Where(use => use.Verb.Name == topic).Select(static use => use.WhyNot).FirstOrDefault();

    /// <summary>Whom one could talk to who stands nearest to the player, within a few steps.</summary>
    internal string? Nearest()
    {
        (string? Who, float Away) nearest = (null, Range);
        foreach (string who in (IEnumerable<string>)[.. LetterMap.Places.Keys, LetterMap.Weaver])
            if (WhyNot(who) is null && Stands(who) is System.Numerics.Vector3 feet && LetterMap.Flat(feet, day.Feet) is var away && away < nearest.Away) nearest = (who, away);
        return nearest.Who;
    }

    private string Greeting(string who) => who switch
    {
        _ when who == day.Quest?.Asker && day.Owes > 0 => "\"There you are! I have something for you.\"",
        _ when who == day.Quest?.Asker && Open is { Answer: QuestAnswer.Yes } => "\"Has she got it?\"",
        LetterMap.Smith when !Has(who) => "\"Good day.\" The hammer doesn't stop.",
        LetterMap.Smith => "\"Yes?\" The hammer goes down, and a hand goes to a letter.",
        LetterMap.Wife when day.IsUp(LetterMap.Smith) => "\"Good day. My husband is over there, at the anvil.\"",
        LetterMap.Carter => "\"Good day. I don't drive today.\"",
        LetterMap.Pedlar => "\"I buy, I sell. What have you got?\"",
        _ => "\"Good day.\"",
    };

    /// <summary>One says or asks something, and what comes of that comes at once.</summary>
    internal Said? Ask(string who, string topic)
    {
        if (Conversations.Ask(To(who), topic) is not Said said) return null;
        game.Happenings.Add(new(0, game.Clock.Now, "says") { Who = who, Why = said.Words });
        game.Clock.Look();
        return said;
    }

    /// <summary>Why nobody can talk to them just now, or null.</summary>
    internal string? WhyNot(string who) => !day.IsUp(who) ? "They are dead." : who != LetterMap.Weaver && day.IsWalking(who) ? "They are on their way. Wait until they stand." : null;

    /// <summary>Where somebody stands that one could talk to. The weaver is one of the neighbours, who say it themselves.</summary>
    internal System.Numerics.Vector3? Stands(string who)
    {
        if (who != LetterMap.Weaver) return Paper.WhereIs(who).Feet;
        foreach ((int one, System.Numerics.Vector3 feet, _, _, _) in game.Neighbours.Seen()) if (game.Neighbours.Helpers[one].Name == who) return feet;
        return null;
    }

    string ITalkViewRules.Name(string id) => LetterWords.Begin(LetterWords.Call(id));

    void ITalkViewRules.Topics(string id, List<TalkTopic> into)
    {
        Spoken spoken = To(id);
        int? going = null;
        foreach (Said one in Conversations.With(id, LetterMap.You)) going = one.IsLast || spoken.At - one.At > ((IConversationRules)this).Lasts ? null : one.Conversation;
        foreach (Use use in Conversations.Of(spoken))
            into.Add(new(use.Verb.Name, use.Words) { WhyNot = use.WhyNot, Asked = going is int talk && Conversations.With(id, LetterMap.You).Any(one => one.Conversation == talk && one.Topic == use.Verb.Name) });
    }

    TalkReply ITalkViewRules.Ask(string id, string topicId) => Ask(id, topicId) is Said said ? new(said.Words) { Ends = said.IsLast }
        : new("") { Refused = new(RefusalKind.AgainstTheRules, "They can't be asked that now.") };

    string? ITalkViewRules.WhyLost(string id) => !day.IsUp(id) ? "They are no longer here." : WhyNot(id) is not null ? "They have to go."
        : Stands(id) is not System.Numerics.Vector3 feet || LetterMap.Flat(feet, day.Feet) > Range ? "You are too far away to talk." : null;

    void ITalkViewRules.Part(string id) => Conversations.Part(id, LetterMap.You);
}
