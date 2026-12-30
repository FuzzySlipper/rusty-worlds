using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Conversing;
using RustyWorlds.Handling;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;

namespace Crossroads.Towns;

/// <summary>
/// What one can ask the people of a town and say to them. That there is a list of it, and that one question comes after another, is Worlds' (<see cref="Conversations"/>).
/// <para>Each of them says what they took in themselves, what they were told, and by whom. What they hide in talk they hide here as well (<see cref="TownTalk"/>), and whoever is against the player says why and nothing else.</para>
/// </summary>
internal sealed class TownAsking : IConversationRules, ITalkViewRules
{
    private const string Player = "player", Ask = "ask", Mind = "mind", Sorry = "sorry";

    // After a minute of play without a word one begins anew.
    private const double Pause = .5;

    // From when on somebody is too afraid to say what they hold against the player.
    private const double Dares = 4;

    private static readonly Verb talk = new("talk", "Talks to somebody."), raise = new("raise", "Helps up whoever lies there.");

    private readonly TownLife life;

    /// <param name="life">The people, what they know and what they feel.</param>
    internal TownAsking(TownLife life)
    {
        this.life = life;
        Conversations = new Conversations(this,
        [
            new(new(Ask, "Asks what they know of the last shot."), _ => HasBeen ? "What do you know of the shot?" : null, spoken => Knows(Of(spoken))) { WhyNot = Runs },
            new(new("who-told", "Asks from whom they have it."), _ => HasBeen ? "From whom do you have it?" : null, spoken => FromWhom(Of(spoken))) { WhyNot = Runs, After = Ask, First = "They haven't told you anything yet." },
            new(new(Mind, "Asks whether they hold anything against you."), _ => "Do you hold anything against me?", spoken => Minds(Of(spoken))) { WhyNot = Runs },
            // Once the player has fired, they can say so to anybody. Who knows of it one finds out by that.
            new(new(Sorry, "Says that you are sorry."), _ => life.Feelings.HasFired ? "Say that you are sorry" : null, spoken => life.Feelings.SaysSorry(Of(spoken))) { WhyNot = Runs },
        ]);
    }

    internal Conversations Conversations { get; }

    /// <summary>What one can do with somebody.</summary>
    /// <param name="who">Who it is.</param>
    /// <param name="talks">Talks to them.</param>
    internal IOffersUses With(ActorId who, Func<ActorId, string?> talks) => new Dealings(this, who, talks);

    private sealed class Dealings(TownAsking asking, ActorId who, Func<ActorId, string?> talks) : IOffersUses
    {
        public IReadOnlyList<Verb> Verbs { get; } = [talk, raise, .. asking.Conversations.Verbs];

        public void Offer(in Asking by, List<Use> uses)
        {
            bool isUp = asking.life.Answers.IsUp(who);
            if (!isUp) uses.Add(new(raise, "Help up"));
            uses.Add(new(talk, "Talk"));
            if (isUp) asking.Conversations.Offer(asking.To(who), uses);
        }

        public string? Do(in Asking by, Verb verb)
        {
            if (verb == talk) return talks(who);
            if (verb == raise) return asking.life.Feelings.Helps(who);
            if (asking.Conversations.Ask(asking.To(who), verb.Name) is not Said said) return "They can't be asked that now.";
            asking.life.Says(who, said.Words);
            return null;
        }
    }

    private Spoken To(ActorId who) => new(life.NameOf(who), Player, life.Clock.Now);
    private ActorId Of(Spoken spoken) => life.Answers.Find(spoken.Who)!.Value;
    private bool HasBeen => life.Answers.Shots.Count > 0;

    double IConversationRules.Lasts => Pause;

    /// <summary>Whoever is held up wants to get on, and whoever is against the player only says why.</summary>
    Reply? IConversationRules.Refuses(Spoken spoken, Topic topic)
    {
        ActorId who = Of(spoken);
        if (life.IsHeldUp(who)) return $"{spoken.Who} looks past you. \"Not now. Let me by!\"";
        return topic.Verb.Name is not (Mind or Sorry) && life.Feelings.TurnsAway(who) is string no ? new Reply(no) : null;
    }

    private string? Runs(Spoken spoken) => life.IsRunning(Of(spoken)) && !life.IsHeldUp(Of(spoken)) ? "They run past. Talk to them, and they stop." : null;

    // What they answer.

    /// <summary>First what they took in themselves, and then the rest.</summary>
    private Reply Knows(ActorId who)
    {
        string name = life.NameOf(who);
        if (life.Talk.Tells(who) is not { } tells) return $"{name} thinks about it. \"Of a shot? I know nothing of that.\"";
        (Learned known, Account said, bool keepsBack, Learned? own) = tells;
        string words = known.Own && said.What == TownAnswers.ABang ? "I heard a bang at the well, and that is all I know."
            : known.Own ? $"{(known.How == How.Felt ? "" : "I saw it. ")}{What(said, name)}{ByWhom(said)}"
            : $"{(own is null ? "I wasn't there. I was told: " : own.Account.Who == name ? "" : own.Account.What == TownAnswers.ABang ? "I heard a bang at the well. The rest I was told: " : own.Account.Who is null ? "I saw that somebody shot. The rest I was told: " : $"I saw {own.Account.Who} lie there. The rest I was told: ")}{What(said, name)}{ByWhom(said)}";
        return new($"{name}: \"{words}\"{(keepsBack ? $" {name} looks away. There is something they aren't saying." : "")}") { KeepsBack = keepsBack };
    }

    private Reply FromWhom(ActorId who)
    {
        string name = life.NameOf(who);
        return life.Talk.Tells(who) is not { } tells ? $"{name}: \"From nobody. I know nothing.\""
            : tells.Known.Own ? $"{name}: \"From nobody. I was here myself.\""
            : tells.Known.How == How.Read ? $"{name}: \"It stood at the well, {When(tells.Known)}. The guard has put it up.\""
            : $"{name}: \"From {tells.Known.From}, {When(tells.Known)}.\"";
    }

    private Reply Minds(ActorId who) => life.Feelings.Against(life.NameOf(who)) is [var one, ..] ?
        life.Feelings.TurnsAway(who) is null && life.Feelings.FearOf(who) >= Dares
            ? new Reply($"{life.NameOf(who)} steps back. \"No, no. Nothing at all.\"") { KeepsBack = true }
            : $"{life.NameOf(who)}: \"{TownFeelings.Sentence(one)}. I haven't forgotten it.\""
        : $"{life.NameOf(who)}: \"{life.Feelings.For(life.NameOf(who)) switch
        {
            { Settled: string } settled => $"{TownFeelings.Sentence(settled)}. But you said that you were sorry, and it is over.",
            { } kind => $"No. {TownFeelings.Sentence(kind)}. I haven't forgotten that.",
            null => "No. Why should I?",
        }}\"";

    private static string What(Account said, string name) => said.Who == name ? "I was shot." : said.What == TownAnswers.ABang ? "There was a bang at the well." : $"{char.ToUpperInvariant(said.What[0])}{said.What[1..]}.";
    private static string ByWhom(Account said) => said.By switch { null when said.What == TownAnswers.ABang => "", null => " Who it was I can't say.", Player => " It was you.", var one => $" It was {one}." };

    private string When(Learned known)
    {
        double at = known.Since * TownLife.Pace;
        int days = (int)(life.Clock.Now / TownDay.Hours) - (int)(at / TownDay.Hours);
        return $"{days switch { 0 => "today", 1 => "yesterday", _ => $"{days} days ago" }} at {TownLife.Says(at)}";
    }

    /// <summary>What the player has been told and has read, the latest first.</summary>
    internal IReadOnlyList<string> Heard() => life.Answers.Knows.Tell(Player, TownAnswers.Seconds(life.Clock.Now));

    // ITalkViewRules: drives Worlds' TalkView conversation screen with stable, non-jumping topics.

    string ITalkViewRules.Name(string id) => id;

    void ITalkViewRules.Topics(string id, List<TalkTopic> into)
    {
        if (life.Answers.Find(id) is not ActorId who || !life.Answers.IsUp(who)) return;
        Spoken spoken = To(who);
        IReadOnlyList<Use> offered = Conversations.Of(spoken);
        // Find which topics were already answered in the current active conversation.
        int? current = null;
        foreach (Said one in Conversations.With(id, Player)) current = one.IsLast || spoken.At - one.At > Pause ? null : one.Conversation;
        foreach (Use use in offered)
        {
            bool asked = current is int conv && Conversations.With(id, Player).Any(one => one.Conversation == conv && one.Topic == use.Verb.Name && !one.Refused);
            into.Add(new TalkTopic(use.Verb.Name, use.Words) { WhyNot = use.WhyNot, Asked = asked });
        }
    }

    TalkReply ITalkViewRules.Ask(string id, string topicId)
    {
        if (life.Answers.Find(id) is not ActorId who)
            return new TalkReply("") { Ends = true, Refused = new(RefusalKind.Changed, "They are no longer here.") };
        if (Conversations.Ask(To(who), topicId) is not Said said)
            return new TalkReply("") { Refused = new(RefusalKind.AgainstTheRules, "They can't be asked that now.") };
        life.Says(who, said.Words);
        return new TalkReply(said.Words) { Ends = said.IsLast };
    }

    string? ITalkViewRules.WhyLost(string id)
    {
        if (!life.IsHere || life.Answers.Find(id) is not ActorId who || life.Roster.PresenceOf(who) == Presence.Away) return "They are no longer here.";
        if (!life.Answers.IsUp(who)) return $"{id} is down.";
        Vector3 player = life.Roster.StandingOf(life.Player).Feet, person = life.Roster.StandingOf(who).Feet;
        return Vector3.Distance(player, person) <= TownLife.TalkRange ? null : "You are too far away to talk.";
    }

    void ITalkViewRules.Part(string id) => Conversations.Part(id, Player);
}
