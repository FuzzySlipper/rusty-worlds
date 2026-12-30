using Crossroads.Wagon;
using RustyWorlds.Actors;
using RustyWorlds.Conversing;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Questing;
using RustyWorlds.Roads;

namespace Crossroads.Flour;

/// <summary>
/// What one can say to the three of the flour road, and what they answer. Everybody answers by what they know themselves, and what they say
/// the player knows from then on, from them.
/// </summary>
internal sealed class FlourAsking : IConversationRules, ITalkViewRules
{
    /// <summary>How near one has to be for it, in metres.</summary>
    private const float Range = 3.5f;

    internal const string Wrong = "what-is-wrong", Yes = "promise", No = "refuse", Later = "later", GiveBack = "give-back", IsHere = "it-is-here", HasCome = "has-it-come", Pay = "pay", Wagon = "wagon", Cleared = "who-cleared";
    internal static readonly Verb Talk = new("talk", "Talks to somebody.");

    private readonly FlourMorning flour;
    private readonly WagonGame game;

    internal FlourAsking(FlourMorning flour, WagonGame game)
    {
        (this.flour, this.game) = (flour, game);
        Conversations = new Conversations(this,
        [
            new(new(Wrong, "Asks the baker what is wrong."), one => IsBaker(one) && Open is { Answer: not QuestAnswer.Yes } ? "What is wrong?" : null, _ => Asks()),
            new(new(Yes, "Says that you will see to it."), one => IsBaker(one) && Open is { Answer: not QuestAnswer.Yes } && HasHeard ? "I'll see to it." : null, _ => Says(QuestAnswer.Yes)),
            new(new(No, "Says that you can't."), one => IsBaker(one) && Open is { Answer: QuestAnswer.None or QuestAnswer.Later } && HasHeard ? "I can't." : null, _ => Says(QuestAnswer.No)),
            new(new(Later, "Says that you will think about it."), one => IsBaker(one) && Open is { Answer: QuestAnswer.None } && HasHeard ? "Let me think about it." : null, _ => Says(QuestAnswer.Later)),
            new(new(IsHere, "Tells the baker that the flour is there."), one => IsBaker(one) && Open is { IsKnown: false } && flour.Sacks >= FlourMorning.Wanted ? "Your flour is in the bin." : null, _ => Shows()),
            new(new(HasCome, "Asks what has come of it."), one => IsBaker(one) && flour.OverUnheard is not null ? "What has come of the flour?" : null, _ => TellsEnd(flour.OverUnheard!)),
            new(new(GiveBack, "Takes back your word."), one => IsBaker(one) && Open is { Answer: QuestAnswer.Yes } ? "I can't do it after all." : null, _ => Says(QuestAnswer.GivenBack)),
            new(new(Pay, "Takes what she has for you."), one => IsBaker(one) && flour.Owes > 0 && flour.OverUnheard is null ? "You have something for me?" : null, _ => Pays()),
            new(new(Wagon, "Asks what they know of the wagon."), one => Open is null && IsBaker(one) ? null : "What do you know of the wagon?", one => Tells(one.Who)),
            new(new(Cleared, "Asks who has cleared the road."), one => flour.Tree is string tree && What(one.Who, tree) is { What: FlourMorning.Cleared }
                ? What(Player, tree) is Account own && flour.IsOwnDoing(own) ? "Have you heard who cleared the road?" : "Who cleared the road?" : null, one => Who(one.Who)),
        ], kept: 12);
    }

    internal Conversations Conversations { get; }
    private Quest? Open => flour.Quest is { IsOpen: true, Asker: not null } quest ? quest : null;

    /// <summary>Whether she has told the player what is wrong. Before that they can't know what they would be saying yes to.</summary>
    private bool HasHeard => flour.HeardOf(Open!) is not null;

    private static bool IsBaker(Spoken one) => one.Who == FlourMap.Baker;
    private Spoken To(string who) => new(who, Player, game.Clock.Now);
    private string Player => game.NameOf(game.Player);
    private Account? What(string who, string matter) => flour.Knowledge.GoesBy(who, matter, game.Clock.Now).Goes?.Account;

    // A quarter of an hour without a word, and one begins anew.
    double IConversationRules.Lasts => 15 * 60;

    // What they answer.

    private Reply Asks()
    {
        // She says that there was no bread this morning. That tells what came of a request for this very morning, and of no other.
        if (flour.OverUnheard is { End: FlourMorning.TooLate } last && flour.HeardOf(last)!.Loaves == 0 && DaysSince(last) == 0) flour.LearnsEnd(last);
        flour.Hears(flour.Quest!);
        string lately = flour.Quest!.Answer is QuestAnswer.GivenBack ? "You took your word back. It is still the same, though. " : "";
        string comes = flour.Quests.All.Count > 1 ? "The wagon hasn't come today either." : "The wagon should have been here at six. It is never late.", brother = flour.IsUp(FlourMorning.Smith) ? ", and my brother can't leave the forge before noon" : "";
        return $"\"{lately}{comes} I have no flour, and there was no bread this morning. I can't leave the oven{brother}. Three sacks would do. If they are here by half past eight tomorrow I can bake. I'd give you four coins.\"";
    }

    private Reply Says(QuestAnswer answer)
    {
        if (flour.Answers(answer) is string no) return new Reply(no);
        return answer switch
        {
            QuestAnswer.Yes => new("\"Thank you. It comes from the west, through the gate and round the bend. Don't let it get late.\"") { Ends = true },
            QuestAnswer.Later => new("\"Don't think too long. It is the bread for all of us.\"") { Ends = true },
            QuestAnswer.GivenBack => new($"She looks at you for a moment. \"Better now than tomorrow morning. {Brother()}\"") { Ends = true },
            _ => new($"\"Then I know. {Brother()}\"") { Ends = true },
        };
    }

    private string Brother()
    {
        double hour = FlourMap.HourOf(game.Clock.Now);
        return !flour.IsUp(FlourMorning.Smith) ? "I have nobody else to send." : hour < FlourMap.Noon ? "My brother goes at noon, when he can leave the forge." : hour < FlourMap.TooLateToGo ? "I'll send my brother." : "My brother can go tomorrow at noon, but that is too late for the bread.";
    }

    private Reply Shows()
    {
        flour.LearnsIt(How.Found, game.Clock.Now);
        return "She lifts the lid of the bin and puts her hand in. \"So it is!\"";
    }

    /// <summary>How many days ago the morning was by which it had to be there. Below nought while it is still to come.</summary>
    private int DaysSince(Quest quest) => (int)(game.Clock.Now / FlourMap.Day) - (int)(FlourMorning.NeededBy(quest) / FlourMap.Day);

    private Reply TellsEnd(Quest quest)
    {
        int loaves = flour.HeardOf(quest)!.Loaves, days = DaysSince(quest);
        string which = days < 1 ? "" : days == 1 ? "Yesterday? " : $"{days} days ago? ";
        flour.LearnsEnd(quest);
        return quest.End switch
        {
            FlourMorning.Kept => "\"It is here, and in good time. I have something for you.\"",
            FlourMorning.WithoutYou when days > 0 => $"\"{which}It came, and I could bake.\"",
            FlourMorning.WithoutYou => "\"It is here. I can bake.\"",
            _ when loaves > 0 => $"\"{which}There was flour for {FlourWords.Of(loaves)}, and that isn't bread for everybody.\"",
            _ => $"\"{which}It didn't come in time. There was no bread.\"",
        };
    }

    private Reply Pays() => $"She counts {flour.TakesPay()} coins into your hand. \"I don't forget that.\"";

    private Reply Tells(string who)
    {
        double at = game.Clock.Now;
        Account? tree = flour.Tree is string its ? What(who, its) : null;
        if (tree is not null) flour.Knowledge.Hears(Player, who, tree, How.Told, at);
        return who switch
        {
            FlourMap.Carter when tree?.What == FlourMorning.Lies => "\"There is a tree across the road, and I can't move it by myself. With two it would go. If they are in a hurry at the bakery, take some sacks along. I have fourteen.\"",
            FlourMap.Carter when tree?.What == FlourMorning.Cleared => "\"There was a tree across the road. It is gone now.\"",
            FlourMap.Carter => "\"I set out at a quarter past five, every morning, with fourteen sacks for the bakery.\"",
            FlourMap.Smith when tree?.What == FlourMorning.Crack => $"\"I haven't seen it. But I heard something in the night, at {FlourWords.Hour(tree.At)}: a crack, and something heavy coming down. It was over there, beyond the bend.\"",
            FlourMap.Smith when tree?.What == FlourMorning.Lies => "\"There is a tree across the road, beyond the bend. The wagon can't get past.\"",
            FlourMap.Smith when tree?.What == FlourMorning.Cleared => "\"A tree lay across the road. It is gone now, and the wagon can get through.\"",
            FlourMap.Baker when tree?.What == FlourMorning.Lies => "\"My brother says there is a tree across the road.\"",
            FlourMap.Baker => "\"Nothing. It sets out at a quarter past five and is here before six. I have been to the gate and looked down the road as far as the bend. I saw nobody.\"",
            _ => "\"I haven't seen it.\"",
        };
    }

    private Reply Who(string who)
    {
        Learned known = flour.Knowledge.GoesBy(who, flour.Tree!, game.Clock.Now).Goes!;
        flour.Knowledge.Hears(Player, who, known.Account, How.Told, game.Clock.Now);
        string by = known.Account.By == who ? "I did" : known.Account.By == Player ? "You did" : $"The {known.Account.By} did";
        return known.From is string from ? $"\"{by}. {(from == FlourMap.Smith && who == FlourMap.Baker ? "My brother" : $"The {from}")} told me so.\"" : known.Account.By == who ? $"\"{by}.\"" : $"\"{by}. I was there.\"";
    }

    // How one speaks to them: with a screen of its own for whoever plays with keys, and a word at a time for whoever types.

    /// <summary>Opens the screen for somebody. False for whoever plays in words.</summary>
    internal Func<string, bool>? Opens { get; set; }

    /// <summary>Whom the player has a conversation open with. The baker doesn't go looking for the wagon meanwhile. A save has none, for it is over after a load.</summary>
    internal string? TalksTo { get; private set; }

    internal IOffersUses With(string who) => new Uses(this, who);

    private sealed class Uses(FlourAsking asking, string who) : IOffersUses
    {
        public IReadOnlyList<Verb> Verbs { get; } = [Talk, .. asking.Conversations.Verbs];

        public void Offer(in Asking by, List<Use> uses)
        {
            uses.Add(new(Talk, $"Talk to the {who}") { WhyNot = asking.Walks(who) });
            if (asking.Walks(who) is null) asking.Conversations.Offer(asking.To(who), uses);
        }

        public string? Do(in Asking by, Verb verb)
        {
            asking.Faces(who);
            if (verb != Talk)
            {
                if (asking.Ask(who, verb.Name) is not Said said) return "They can't be asked that now.";
                if (said.IsLast) asking.TurnsBack();
                return null;
            }
            if (asking.Opens?.Invoke(who) == true) asking.TalksTo = who;
            else asking.Greets(who);
            return null;
        }
    }

    private string? Walks(string who) => game.Journeys.All.Any(one => one.Name != WagonMap.Wagon && game.NameOf(one.People[0]) == who && !game.WaitsForYou(one)) ? "They are on their way. Wait until they stand." : null;

    private void Greets(string who)
    {
        game.Tell("says", who, why: Greeting(who));
        // What she says then tells how it ended.
        if (who == FlourMap.Baker && flour.Owes > 0 && flour.OverUnheard is { End: FlourMorning.Kept } kept) flour.LearnsEnd(kept);
    }

    private string Greeting(string who) => who switch
    {
        FlourMap.Baker when flour.Owes > 0 => "\"There you are! I have something for you.\"",
        FlourMap.Baker when !flour.Trusts => "She goes on with her work. \"I can't count on you.\"",
        FlourMap.Baker when Open is { Answer: QuestAnswer.None } => "She looks past you to the gate, and then at you. \"Have you come along the road? Then you have seen nothing either.\"",
        FlourMap.Baker when Open is not null => "\"Is there news?\"",
        FlourMap.Baker => "\"Good day to you.\"",
        FlourMap.Smith => "He puts the hammer down. \"Yes?\"",
        _ => "\"Good day.\"",
    };

    private Said? Ask(string who, string topic)
    {
        if (Conversations.Ask(To(who), topic) is not Said said) return null;
        game.Tell("says", who, why: said.Words);
        // What was said may be what a quest waits for.
        game.Clock.Look();
        return said;
    }

    /// <summary>They turn to whoever speaks to them, and back to their work when that one goes.</summary>
    private void Faces(string who)
    {
        if (flour.Turned != who) TurnsBack();
        if (game.Called(who) is not ActorId one || LooksTo(who) is null) return;
        System.Numerics.Vector3 feet = game.Roster.StandingOf(one).Feet;
        game.Roster.Walk(one, feet, RustyWorlds.Walking.Facing.Yaw(game.PlayerSpot.Feet - feet));
        flour.Turns(who);
    }

    /// <summary>Which way somebody looks who stands at their work, or null while they walk or drive.</summary>
    private float? LooksTo(string who) => Walks(who) is not null ? null
        : who != FlourMap.Carter ? flour.WorksAt(who)?.Yaw
        : game.Way is not Journey way ? FlourMap.Road.At(FlourMap.Road.Length).Yaw
        : way.Held is null ? null : way.SpotAt(way.At(game.Clock.Now)).Yaw;

    /// <summary>Whoever has turned to the player goes on with what they were at.</summary>
    private void TurnsBack()
    {
        if (flour.Turned is not string who) return;
        if (LooksTo(who) is float yaw && game.Called(who) is ActorId one && game.Ledger.FateOf(one) == Fate.Alive) game.Roster.Walk(one, game.Roster.StandingOf(one).Feet, yaw);
        flour.Turns(null);
    }

    /// <summary>Whoever plays in words doesn't say that they are done. They have gone then, or said nothing for a while.</summary>
    internal void Step()
    {
        if (flour.Turned is not string who || TalksTo == who || game.Called(who) is not ActorId one) return;
        if (LooksTo(who) is null || System.Numerics.Vector3.Distance(game.Roster.StandingOf(one).Feet, game.PlayerSpot.Feet) > Range
            || game.Clock.Now - flour.TurnedAt > ((IConversationRules)this).Lasts) TurnsBack();
    }

    string ITalkViewRules.Name(string id) => $"The {id}";

    void ITalkViewRules.Topics(string id, List<TalkTopic> into)
    {
        Spoken spoken = To(id);
        int? going = null;
        foreach (Said one in Conversations.With(id, Player)) going = one.IsLast || spoken.At - one.At > ((IConversationRules)this).Lasts ? null : one.Conversation;
        foreach (Use use in Conversations.Of(spoken))
            into.Add(new(use.Verb.Name, use.Words) { WhyNot = use.WhyNot, Asked = going is int talk && Conversations.With(id, Player).Any(one => one.Conversation == talk && one.Topic == use.Verb.Name) });
    }

    TalkReply ITalkViewRules.Ask(string id, string topicId) => Ask(id, topicId) is Said said ? new(said.Words) { Ends = said.IsLast }
        : new("") { Refused = new(RefusalKind.AgainstTheRules, "They can't be asked that now.") };

    string? ITalkViewRules.WhyLost(string id) => Walks(id) is not null ? "They have to go."
        : game.Called(id) is not ActorId who || game.Ledger.FateOf(who) != Fate.Alive ? "They are no longer here." : System.Numerics.Vector3.Distance(game.Roster.StandingOf(who).Feet, game.PlayerSpot.Feet) <= Range ? null : "You are too far away to talk.";

    void ITalkViewRules.Part(string id)
    {
        TalksTo = null;
        Conversations.Part(id, Player);
        TurnsBack();
    }
}
