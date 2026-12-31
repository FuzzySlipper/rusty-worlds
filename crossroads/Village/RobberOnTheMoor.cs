using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Playing;
using RustyWorlds.Questing;

namespace Crossroads.Village;

/// <summary>
/// A quest written in the manner of an old game's scripts, with words, names and places of our own: a time limit, a foe whose friends come once he
/// is hurt, somebody he may be holding who asks to be taken home, and two ways to end well. The guard pays for a robber on the moor until nightfall.
/// <para>It is there to see whether that kind of quest runs on what every quest here stands on. docs/quests-in-code.md says what came of it.</para>
/// </summary>
internal static class RobberOnTheMoor
{
    internal const string Name = "the robber", Guard = "guard", Robber = "robber", Trader = "trader";

    // What comes about.
    internal const string Asks = "he asks", IsHurt = "he is hurt", MayCome = "another may come", Friend = "a friend comes", IsDead = "he is dead", SheAsks = "she asks", Along = "she comes along",
        There = "she is there", ThereLast = "she is there, and he has paid", Pays = "he pays", PaysFirst = "he pays, and she is still on her way", PaysLast = "he pays, and she is there", Dusk = "nightfall",
        DuskPaid = "nightfall, and he has paid", DuskUnpaid = "nightfall, and he hasn't paid";

    // How it ends.
    internal const string Done = "paid", Both = "paid, and she is safe", TooLate = "too late", NobodyAsks = "nobody asks any more";

    // What the village tells it.
    internal const string Struck = "struck", Fell = "fell", Learns = "learns", Joins = "joins";

    internal const ulong Bounty = 10, HerThanks = 5, Bandages = 2;

    /// <summary>How many times a friend may come, how far apart that is in the village's time, and once in how many times one does.</summary>
    internal const int Times = 6, OnceIn = 2;
    internal const double Apart = 5 * 60;

    /// <summary>Where his fire is, where he keeps whoever he holds, and from where his friends come.</summary>
    internal static readonly Vector3 Camp = new(-9, 0, -35), Holds = new(-12.5f, 0, -38), Bale = new(-11, 0, -36.8f);
    internal static readonly Vector3[] Edges = [new(-15, 0, -43), new(-1, 0, -43), new(-15, 0, -24)];

    /// <summary>The guard knows it from the player, and from nobody else.</summary>
    internal static bool Knows(Hours hours, Quest quest) => hours.Dealings.Reported == quest.Name;

    // What waits for where somebody is has no name to be told by, and is asked at every look.
    internal static QuestKind Kind(Village village, Hours hours)
    {
        return new(Name, [Done, Both, TooLate, NobodyAsks],
        [
            new(Asks, _ => hours.IsAbout, quest => Tell("asks", quest.Until(Dusk))) { Offers = static quest => quest[Guard]!, Starts = [Dusk], Needs = "to be about in the village by day" },
            // Hurt and dead can come at one blow. Then he has no time to call anybody.
            new(IsHurt, quest => IsUp(quest[Robber]!) && village.HealthOf(village.Of(quest[Robber]!)) < 1, quest =>
            {
                hours.Tried(0);
                Tell("hurt");
            })
            { On = [Struck], Opens = [MayCome], Needs = "a wound of his that doesn't kill him", Brings = quest => village.Wounds(quest[Robber]!) },
            // It counts, and waits for the player to be there, or a rest would have all of them come at once.
            new(MayCome, quest => hours.Dealings.FriendsTried < Times && IsUp(quest[Robber]!) && hours.IsOnTheMoor) { AtFirst = false, Starts = [Friend], Needs = $"him alive, you on the moor, and fewer than {Times} tries" },
            new(IsDead, quest => !IsUp(quest[Robber]!), quest => Tell("dead")) { On = [Fell], Opens = [Pays, PaysFirst, PaysLast], Needs = "his death, by whomever", Brings = quest => village.Dies(quest[Robber]!) },
            new(SheAsks, quest => quest.Holds(Trader) && village.IsHeld(quest[Trader]!) && village.IsBeside(quest[Trader]!), quest => Tell("she asks")) { Needs = "to be beside her while he holds her" },
            new(Along, quest => quest.Holds(Trader) && village.IsWithYou(quest[Trader]!), quest => Tell("along")) { On = [Joins], Opens = [There, ThereLast], Needs = "that you say you will take her", Brings = quest => village.Frees(quest[Trader]) },
            // Whatever goes with an end stands in one step with it. In two, something else that is due could come in between.
            new(There, quest => IsHome(quest) && !quest.Has(PaysFirst), quest => Thanks(quest)) { AtFirst = false, Lets = [Trader], Needs = "her at the stall", Brings = quest => village.IsBrought(quest[Trader]) },
            new(ThereLast, quest => IsHome(quest) && quest.Has(PaysFirst), quest => Thanks(quest)) { AtFirst = false, Ends = Both, Needs = "her at the stall, once he has paid", Brings = quest => village.IsBrought(quest[Trader]) },
            new(Pays, quest => quest.IsKnown && !quest.Has(There) && !IsOnHerWay(quest), Paid) { AtFirst = false, On = [Learns], Ends = Done, Needs = "that he hears of it, with nobody on her way to the stall", Brings = Hears },
            new(PaysFirst, quest => quest.IsKnown && IsOnHerWay(quest), Paid) { AtFirst = false, On = [Learns], Needs = "that he hears of it while she is on her way", Brings = Hears },
            new(PaysLast, quest => quest.IsKnown && quest.Has(There), Paid) { AtFirst = false, On = [Learns], Ends = Both, Needs = "that he hears of it once she is there", Brings = Hears },
            new(DuskPaid, quest => quest.Has(PaysFirst), quest => Tell("dusk, paid")) { AtFirst = false, Ends = Done, Needs = "nightfall, with his money in your pocket" },
            new(DuskUnpaid, quest => !quest.Has(PaysFirst), quest => Tell(quest.Has(IsDead) ? "dusk, dead" : quest.Has(Along) && !quest.Has(There) && IsUp(quest[Trader]!) ? "dusk, with her" : "dusk")) { AtFirst = false, Ends = TooLate, Needs = "nightfall without his money" },
        ])
        {
            Nothing = NobodyAsks,
            Limits =
            [
                new(Dusk, _ => village.NextDusk(), "by nightfall he has moved on") { Opens = [DuskPaid, DuskUnpaid] },
                new(Friend, _ => hours.Now + Apart, "they are a few minutes off, and hear him") { Opens = [MayCome], Then = quest => Comes(quest) },
            ],
            Parts =
            [
                new(Guard, _ => IsUp(Guard) ? [Guard] : [], null) { Shared = true, IsLost = (_, who) => !IsUp(who), On = [Fell], Loses = (_, who) => village.Dies(who), Losses = [new("nobody is left to pay for it", then: _ => Tell("nobody")) { Ends = NobodyAsks }] },
                // That he dies is what is wanted, and so he can't be lost.
                new(Robber, _ => [$"{Robber}-{Next()}"], (_, who) => village.MovesOn(who)),
                // The first has always somebody. After that it is one in three.
                new(Trader, quest => Next() == 1 || Dice.Falls("a trader in his camp", quest.Began, onceIn: 3) ? [$"{Trader}-{Next()}"] : [], (quest, who) => village.GoesHerWay(who, quest[Robber]!))
                {
                    MayLack = true, IsLost = (_, who) => !IsUp(who), On = [Fell], Loses = (_, who) => village.Dies(who),
                    Losses = [new("she is dead, and he has paid", static quest => quest.Has(PaysFirst), quest => Tell("she dies")) { Ends = Done }, new("she is dead", then: quest => Tell("she dies"))],
                },
            ],
        };

        bool IsUp(string who) => village.IsUp(who);
        bool IsHome(Quest quest) => quest.Holds(Trader) && village.IsAtTheStall(quest[Trader]!);
        int Next() => hours.Quests.All.Count(static quest => quest.Kind.Name == Name) + 1;
        void Tell(string why, double? much = null) => village.Tell("robber", village.Player, why: why, much: much);

        void Paid(Quest quest)
        {
            village.Gets("coin", Bounty);
            Tell("paid");
        }

        void Thanks(Quest quest)
        {
            village.Gets("coin", HerThanks);
            Tell("thanks");
        }

        string? Hears(Quest quest)
        {
            hours.Reports(quest);
            return null;
        }

        void Comes(Quest quest)
        {
            // The player may have left since, or lie there beaten. That one is tried again once they are back.
            if (!IsUp(quest[Robber]!) || !hours.IsOnTheMoor) return;
            hours.Tried(hours.Dealings.FriendsTried + 1);
            if (!Dice.Falls("a friend of his", hours.Now, OnceIn)) return;
            village.Comes();
            Tell("friend");
        }
    }

    /// <summary>What there is still to do, in a sentence, or null when nothing is.</summary>
    internal static string? Says(Village village)
    {
        if (village.Hours.Robbery is not { IsOpen: true } quest || quest.Until(Dusk) is not double dusk) return null;
        string by = VillageFacts.TimeOf(dusk).Split(", ")[1], her = IsOnHerWay(quest) ? " The trader wants to get to the stall." : "";
        return quest.Has(PaysFirst) ? $"The guard has paid you.{her}" : quest.Has(IsDead) ? $"The robber is dead. Tell the guard before {by}.{her}" : $"The guard pays {Bounty} coins for the robber on the moor, until {by}.{her}";
    }

    private static bool IsOnHerWay(Quest quest) => quest.Has(Along) && quest.Holds(Trader);

    /// <summary>What is told of it as it happens.</summary>
    internal static string Say(Happening one) => one.Why switch
    {
        "asks" => $"The guard has it cried in the street: a robber has his fire on the moor, to the north-west. Whoever puts an end to that by {VillageFacts.TimeOf(one.Much!.Value).Split(", ")[1]} gets {Bounty} coins at the gate.",
        "yes" => $"You tell the guard that you will see to it. He gives you {Bandages} bandages.",
        "no" => "You tell the guard that it is nothing for you. His offer stands until nightfall.",
        "not yet" => "The guard hears you out. Come back when it is done, he says.",
        "hurt" => "The robber is hurt, and shouts for his friends.",
        "friend" => "One of the robber's friends comes running.",
        "dead" => "The robber is dead. The guard will want to hear of it.",
        "she asks" => "A trader sits behind the fire. She asks you to take her to the stall in the village.",
        "along" => "The trader comes with you, and keeps close.",
        "she dies" => "The trader is dead.",
        "thanks" => $"The trader is at the stall and safe. She gives you {HerThanks} coins.",
        "paid" => $"You tell the guard that the robber is dead. He gives you {Bounty} coins.",
        "dusk" => "Night falls. The robber has moved on, and the guard pays nobody now.",
        "dusk, dead" => "Night falls. You haven't been to the guard, and he has shut his purse.",
        "dusk, with her" => "Night falls. The trader won't walk with you in the dark, and the guard pays nobody now.",
        "dusk, paid" => "Night falls. The trader won't walk with you in the dark. The guard has paid you, at least.",
        "nobody" => "The guard is dead. Nobody pays for the robber any more.",
        _ => one.Why!,
    };

    // For whoever wants to see how it can go.

    internal static readonly (string Name, string Button, string Says)[] Befallings =
    [
        ("robber-hurt", "He is hurt", $"Wound him with an arrow or your sword. From then on a friend of his may come every {Apart / Village.Pace:0} seconds, {Times} times at most, while he lives and you are on the moor."),
        ("friend-comes", "A friend comes", "Has one of them come now, whether he is hurt or not."),
        ("robber-dies", "The robber dies", "Then tell the guard at the gate, and he pays."),
        ("trader-comes", "She comes along", "Go to the trader behind the fire and say that you will take her. The robbers go for her from then on. Without her the guard's money ends it, and with her it goes on until she is at the stall."),
        ("trader-dies", "The trader dies", "It happens in play if you let the robbers get at her. The bounty stands without her."),
        ("guard-dies", "The guard dies", "Nobody pays any more, and it is over. In play nobody of the village dies."),
        ("dusk", "Night falls", "At eight in the evening it is too late. Resting six hours brings you nearer to it."),
        ("next-morning", "The next morning", "Once it is over, another robber comes in the morning. One in three holds a trader."),
    ];

    internal static DeveloperPage Page(Village village) => new("robber", "The robber", page =>
    {
        page.Says("Written in the manner of an old game's quests. Ask 'quests.why robber' in the console at any time to see how it stands.");
        foreach ((string name, string button, string says) in Befallings)
        {
            page.Says(says);
            page.Button(button, PageLines.Command("words.do", $"befalls {name}"), "", WhyNot(village, name));
        }
    });

    internal static string? WhyNot(Village village, string what)
    {
        Quest? quest = village.Hours.Robbery is { IsOpen: true } open ? open : null;
        if (what == "next-morning") return quest is null ? village.Hours.WhyNoRest(Hours.Rests) : "It isn't over yet.";
        if (quest is null) return "It is over. Another comes in the morning.";
        return what switch
        {
            "dusk" => quest.Until(Dusk) is null ? "The guard hasn't asked yet." : null,
            "guard-dies" => null,
            "robber-dies" => village.IsUp(quest[Robber]!) ? null : "He is dead already.",
            "robber-hurt" => !village.IsUp(quest[Robber]!) ? "He is dead already." : quest.Has(IsHurt) ? "He is hurt already." : null,
            "friend-comes" => village.IsUp(quest[Robber]!) ? null : "He is dead, and nobody comes for him any more.",
            _ => !quest.Holds(Trader) ? "There is no trader, or she is safe already." : what == "trader-comes" && !village.IsHeld(quest[Trader]!) ? "She is with you, or too far away." : null,
        };
    }

    internal static void Befalls(Village village, string what)
    {
        Quest quest = village.Hours.Robbery!;
        switch (what)
        {
            case "robber-hurt": village.Wounds(quest[Robber]!); break;
            case "robber-dies": village.Dies(quest[Robber]!); break;
            case "friend-comes": village.Comes(); break;
            case "trader-comes": village.Frees(quest[Trader]); break;
            case "trader-dies": village.Dies(quest[Trader]!); break;
            case "guard-dies": village.Dies(Guard); break;
            case "dusk": village.Hours.Quests.Make(quest.Name, Dusk, village.Hours.Now); break;
            case "next-morning": village.Hours.PassTo(VillageMap.Morning + .01); break;
        }
        village.Hours.Clock.Look();
    }
}
