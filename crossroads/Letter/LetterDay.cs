using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Houses;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Conversing;
using RustyWorlds.Lasting;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Questing;
using RustyWorlds.Reading;
using RustyWorlds.Roads;
using RustyWorlds.Time;

namespace Crossroads.Letter;

/// <summary>What a save has of the people of the letter, beside where they are.</summary>
internal sealed record DaySave
{
    /// <summary>What everybody is on the way for who walks, or who waits at the end of a way.</summary>
    public IReadOnlyDictionary<string, string> Errands { get; init; } = new Dictionary<string, string>();

    /// <summary>Whether the sister lives at the farm by now.</summary>
    public bool HasMoved { get; init; }

    /// <summary>What they have for the player, and what the player has had from them.</summary>
    public int Owes { get; init; }
    public int Coins { get; init; }

    /// <summary>Who has told the player what they want, or null while nobody has, and since when the player knows how it ended.</summary>
    public string? AskedBy { get; init; }
    public double? EndHeard { get; init; }
    public QuestsState? Quests { get; init; }
    public KnowledgeState? Knows { get; init; }
    public IReadOnlyList<Said>? Said { get; init; }
    public JournalState? Journal { get; init; }
}

/// <summary>
/// The letter for somebody who has left (docs/quests.md). The smith wants a letter taken to his sister. On the same morning she moves to the farm. Her house can burn, she can die,
/// he can die and his wife take it up, and the letter can burn, be sold or lie in the grass. Whatever becomes of it, the quest comes to an end that has a name.
/// <para>All of it follows the clock, wherever the player is, and nobody waits for them.</para>
/// </summary>
internal sealed class LetterDay : IQuestRules, IJourneyRules
{
    // The quest's name and its ends.
    internal const string Kind = "letter", Kept = "kept", WithoutYou = "without you", BroughtBack = "brought back", GoneForGood = "gone for good", NobodyAsks = "nobody asks for it any more";

    // What it waits for, its limit, and what it needs.
    internal const string Asks = "he asks", HasIt = "she has it", KnowsYours = "he knows it, and you gave your word", KnowsOthers = "he knows it, and you hadn't given your word", IsBack = "it is back with him", Sends = "he sends somebody", Writes = "he writes another",
        HasWritten = "the other letter is written", LetsBe = "he lets it be", Word = "word gets round";
    internal const string Asker = "asker", Receiver = "receiver", Home = "home", TheLetterItself = "letter", Messenger = "messenger";

    // Where she can live.
    internal const string LeftHouse = "the left house", Farm = "the farm";

    // What is told to the quest.
    private const string Moved = "the letter moved", Learns = "somebody learns something", Died = "somebody died", MovedOut = "she has moved";

    // What somebody is on the way for, or waits for.
    internal const string Moving = "moves", ComesBy = "comes by", GoesHome = "goes home", Fetches = "fetches it", Brings = "brings it", ToTheFarm = "brings it to the farm", Waits = "waits at the farm", Returns = "brings it back", GoesOff = "goes off";

    // What there is to know: of the letter by its name, of where she lives, and of somebody's death by their name.
    internal const string Arrived = "arrived", Gone = "gone", LivesAt = "where she lives", IsDead = "dead";

    // How the letter goes from one to another and is lost, in its history.
    internal const string Sold = "sold", BoughtBack = "bought back", WentAway = "went away", BlownAway = "blown away";

    /// <summary>What they give for it, and what the pedlar gives and takes for a letter.</summary>
    internal const int Pays = 3, Price = 2;
    /// <summary>How long it takes until he hears of it without anybody telling him.</summary>
    internal const double Round = 3 * LetterMap.Hour;
    /// <summary>How near one has to be to see what lies there, and what goes on.</summary>
    private const float SeesTheDead = 9, SeesTheHouse = 22, Notices = 16;
    private const double Walks = 1.5, Hurries = 2.2;

    private readonly HousesGame game;
    private DaySave now;

    internal LetterDay(HousesGame game, DaySave? saved)
    {
        this.game = game;
        now = saved ?? new DaySave();
        People = new(LetterMap.Places, LetterMap.Smith, this, LetterMap.Named, HasDied, () => Told(Moved));
        Knowledge = new Knowledge(new LetterWords());
        Quests = new Quests([Letter()], Warned.Add, this);
        Asking = new LetterAsking(this, game);
        Journal = new Journal(new LetterPages(this), saved?.Journal);
        if (saved?.Knows is { } knows) Knowledge.Restore(knows);
        if (saved?.Quests is { } quests) Quests.Restore(quests);
        if (saved?.Said is { } said) Asking.Conversations.Restore(said);
    }

    /// <summary>The first morning. Everybody has to be there before anybody can ask.</summary>
    internal void Begin()
    {
        Quests.Take(Kind, game.Clock.Now);
        game.Clock.Look();
    }

    // What the quest waits for has happened. If the clock doesn't look by itself before the next step, it is made to look then.
    private bool told;
    private void Told(string what)
    {
        Quests.Tell(what);
        told = true;
    }

    internal LetterPeople People { get; }
    internal Knowledge Knowledge { get; }
    internal Quests Quests { get; }
    internal Quest? Quest => Quests.All.Count > 0 ? Quests.All[0] : null;
    internal LetterAsking Asking { get; }
    internal Journal Journal { get; }
    internal List<string> Warned { get; } = [];
    internal DaySave Now => now with { Quests = Quests.Read(), Knows = Knowledge.Read(game.Clock.Now), Said = Asking.Conversations.Read(), Journal = Journal.Save() };
    internal TheLetter Paper => game.TheLetter;
    internal double Clock => game.Clock.Now;
    internal Vector3 Feet { get; private set; } = LetterMap.Comes;

    internal int Owes => now.Owes;
    internal int Coins => now.Coins;
    internal bool IsAsked => now.AskedBy is not null;
    internal string? AskedBy => now.AskedBy;
    internal double? EndHeard => now.EndHeard;
    internal string? ErrandOf(string who) => now.Errands.GetValueOrDefault(who);
    internal bool IsWalking(string who) => Paper.Walks!.TryGet(who, out _);
    internal bool IsUp(string who) => who == LetterMap.Weaver || Paper.IsUp(who);
    internal bool PedlarIsHere => IsUp(LetterMap.Pedlar) && !IsWalking(LetterMap.Pedlar) && Paper.WhereIs(LetterMap.Pedlar).Feet.X < 100;

    // What is wanted.

    private QuestKind Letter() => new(Kind, [Kept, WithoutYou, BroughtBack, GoneForGood, NobodyAsks],
    [
        new(Asks, static _ => true) { Offers = static quest => quest[Asker]!, Opens = [HasIt, Sends], Needs = "nothing: it begins with that" },
        new(HasIt, quest => quest[Receiver] is string she && Paper.With == she) { AtFirst = false, On = [Moved], Opens = [KnowsYours, KnowsOthers], Starts = [Word], Lets = [Receiver, Home, TheLetterItself, Messenger], Needs = "the letter in the hands of whom it is for", Brings = quest => Brought(quest) },
        new(KnowsYours, static quest => quest.Answer == QuestAnswer.Yes && quest.IsKnown, _ => now = now with { Owes = now.Owes + Pays }) { AtFirst = false, On = [Learns], Ends = Kept, Needs = "that whoever asked hears of it, with your word given", Brings = Hears },
        new(KnowsOthers, static quest => quest.Answer != QuestAnswer.Yes && quest.IsKnown) { AtFirst = false, On = [Learns], Ends = WithoutYou, Needs = "that whoever asked hears of it, without your word", Brings = Hears },
        new(IsBack, quest => Paper.With == quest[Asker]) { AtFirst = false, On = [Moved], Ends = BroughtBack, Needs = "the letter with whoever asked, when nobody is left whom it is for" },
        new(Sends, SendsNow) { AtFirst = false, Opens = [Sends], Lets = [Messenger], Holds = [Messenger], Needs = "a no, or no word in time, and the letter with whoever asked" },
        new(Writes, quest => HearsItIsGone(quest) && MayWrite(quest), quest => Paper.Write(quest[Asker]!, game.Clock.Now)) { AtFirst = false, On = [Learns, Died], Opens = [HasWritten], Needs = "that whoever asked hears that the first letter is gone, and that somebody is left whom it is for" },
        new(LetsBe, quest => HearsItIsGone(quest) && !MayWrite(quest)) { AtFirst = false, On = [Learns, Died], Ends = GoneForGood, Needs = "that whoever asked hears that the second letter is gone too, or that nobody is left whom it is for" },
        new(HasWritten, static _ => true, _ => now = now with { AskedBy = null }) { AtFirst = false, Offers = static quest => quest[Asker]!, Holds = [TheLetterItself], Opens = [HasIt, Sends], Lets = [Messenger], Needs = "nothing: it comes with that" },
    ])
    {
        Nothing = NobodyAsks,
        Limits = [new(Word, _ => game.Clock.Now + Round, "after a few hours everybody on the road has heard of it") { Then = GetsRound }],
        Parts =
        [
            new(Asker, _ => ((string[])[LetterMap.Smith, LetterMap.Wife]).Where(IsUp), null)
            {
                Shared = true, IsLost = (_, who) => !IsUp(who), On = [Died], Loses = Dies,
                Losses = [new("his wife takes it up", then: _ => TakesWhatLiesThere()) { Another = _ => ((string[])[LetterMap.Wife]).Where(IsUp), TakenUpBy = static quest => quest[Asker]! }],
            },
            new(Receiver, _ => ((string[])[LetterMap.Sister, LetterMap.Daughter]).Where(IsUp), null)
            {
                Shared = true, IsLost = (_, who) => !IsUp(who), On = [Died], Loses = Dies,
                Losses = [new("it is for her daughter now") { Another = _ => ((string[])[LetterMap.Daughter]).Where(IsUp) }, new("nobody is left whom it is for") { Opens = [IsBack], Lets = [Home] }],
            },
            new(Home, quest => quest[Receiver] is string she ? [HomeOf(she)] : [], null)
            {
                Shared = true, IsLost = (quest, where) => quest[Receiver] is string she && HomeOf(she) != where, On = [MovedOut, Died], Loses = (_, _) => MovesNow(),
                Losses = [new("she lives somewhere else now") { Another = quest => quest[Receiver] is string she ? [HomeOf(she)] : [] }],
            },
            new(TheLetterItself, _ => Paper.History.IsOver ? [] : [Paper.Latest], null)
            {
                IsLost = (_, letter) => Paper.HistoryOf(letter).IsOver, On = [Moved],
                Loses = (_, _) =>
                {
                    Paper.Ends(Became.Lost, game.Clock.Now);
                    return null;
                },
                Losses = [new("the letter is gone") { Opens = [Writes, LetsBe], Starts = [Word] }],
            },
            new(Messenger, quest => ((string[])[LetterMap.Carter, LetterMap.Wife, LetterMap.Smith]).Where(who => IsUp(who)), (_, who) =>
            {
                // Whoever has the letter finishes what they are about.
                if (ErrandOf(who) == Fetches) Goes(who, GoesHome, LetterMap.Places[who].Feet, Walks);
                return null;
            })
            {
                AtFirst = false, IsLost = (_, who) => !IsUp(who), On = [Died], Loses = Dies, Then = (_, who) => Fetch(who),
                Losses = [new("somebody else goes") { Another = _ => ((string[])[LetterMap.Carter, LetterMap.Wife, LetterMap.Smith]).Where(IsUp) }],
            },
        ],
    };

    /// <summary>What a tool reads of it.</summary>
    internal JsonObject Read() => new()
    {
        ["letter"] = Paper.With ?? Paper.Is.ToString(), ["quest"] = Quest is Quest quest ? quest.IsOpen ? string.Join(", ", quest.Waits) : quest.End : null, ["answer"] = Quest?.Answer.ToString(), ["coins"] = now.Coins,
        ["people"] = new JsonObject(LetterMap.Places.Keys.Select(who => KeyValuePair.Create(who, (JsonNode?)JsonValue.Create(string.Create(CultureInfo.InvariantCulture, $"{(IsUp(who) ? ErrandOf(who) ?? "stands" : "dead")} {Paper.WhereIs(who).Feet.X:0.0} {Paper.WhereIs(who).Feet.Z:0.0}"))))),
    };

    /// <summary>What in it could never come, for a test.</summary>
    internal IReadOnlyList<string> Faults() => QuestKind.Check([Letter()], [Moved, Learns, Died, MovedOut]);

    private bool SendsNow(Quest quest) =>
        quest.Holds(Receiver) && Paper.With == quest[Asker] && !(quest[Messenger] is string who && ErrandOf(who) is not (null or GoesHome))
        && (quest.Answer is QuestAnswer.No or QuestAnswer.GivenBack || game.Clock.Now >= SendsAt(quest));

    /// <summary>
    /// When they send somebody without having heard from the player: at two on the first day, and otherwise three hours after they asked. With the player's word given they wait as
    /// long as it takes, unless the letter has come back to them by itself: then it is three hours from there.
    /// </summary>
    internal double SendsAt(Quest quest) => quest.Answer == QuestAnswer.Yes ? Paper.Since + Round : quest.AskedAt is double at && at > LetterMap.At(LetterMap.SendsUnasked) - Round ? at + Round : LetterMap.At(LetterMap.SendsUnasked);

    // Whom it was for can still be read once the quest has let go of them, so it asks whether it still has them.
    private static bool MayWrite(Quest quest) => quest.Holds(Receiver) && !quest.Has(HasWritten);
    private bool HearsItIsGone(Quest quest) => What(quest[Asker]!, Paper.Latest) == Gone;
    internal string? What(string who, string matter) => Knowledge.GoesBy(who, matter, game.Clock.Now).Goes?.Account.What;
    bool IQuestRules.Knows(string asker, Quest quest) => What(asker, Paper.Latest) == Arrived;

    internal bool HasArrived => Paper.WasWith(LetterMap.Sister) || Paper.WasWith(LetterMap.Daughter);

    /// <summary>Whether anybody has told the player of the farm: that she lives there, or that her daughter does.</summary>
    internal bool KnowsTheFarm => What(LetterMap.You, LivesAt) == Farm || What(LetterMap.You, LetterMap.Sister) == IsDead;

    private void GetsRound(Quest quest)
    {
        if (quest[Asker] is string who) LearnsOfIt(who, How.Reasoned);
    }

    /// <summary>Somebody learns what has become of the letter, if it has come to anything.</summary>
    internal void LearnsOfIt(string who, How how)
    {
        if (!HasArrived && !Paper.History.IsOver) return;
        LearnsThat(who, Paper.Latest, HasArrived ? Arrived : Gone, how);
    }

    internal void LearnsThat(string who, string matter, string what, How how)
    {
        if (What(who, matter) == what) return;
        Knowledge.Learns(who, new(matter, what) { At = game.Clock.Now }, how, game.Clock.Now);
        Told(Learns);
        if (who == Quest?.Asker && matter == Paper.Latest) AfterThat(who);
    }

    /// <summary>One tells another what they know of something.</summary>
    internal void Tells(string teller, string to, string matter)
    {
        if (Knowledge.GoesBy(teller, matter, game.Clock.Now).Goes is not Learned knows || What(to, matter) == knows.Account.What) return;
        Knowledge.Hears(to, teller, knows.Account, How.Told, game.Clock.Now);
        Told(Learns);
        if (to == Quest?.Asker && matter == Paper.Latest) AfterThat(to);
    }

    // They say it aloud, and whoever stands there has heard it.
    private void AfterThat(string asker)
    {
        if (IsNoticed(Paper.WhereIs(asker).Feet)) hearsEnd = true;
    }

    // Since the last step.
    private bool hearsEnd;

    private string? Brought(Quest quest)
    {
        if (!quest.Holds(Receiver) || quest[Receiver] is not string she) return "There is nobody left whom it is for.";
        return Paper.GoesTo(she, Became.Given, game.Clock.Now) ? null : "The letter is gone.";
    }

    private string? Hears(Quest quest)
    {
        LearnsOfIt(quest[Asker]!, How.Found);
        return null;
    }

    private string? Dies(Quest quest, string who)
    {
        Kills(who, "a developer's word");
        return null;
    }

    // The day.

    internal Timed[] Lines =>
    [
        new Due("those on the way", () => Paper.Walks!.NextAt, at =>
        {
            Paper.GoesOn(at);
            Paper.Walks!.SettleAt(at);
        }),
        new Every("she moves", LetterMap.Day, _ => MovesNow(), LetterMap.At(LetterMap.Moves)),
        new Every("somebody comes by the old house", LetterMap.Day, _ => ComeBy(), LetterMap.At(LetterMap.ComesBy)),
        new Every("she looks into her drawer, and whoever waits looks round", LetterMap.Hour, LooksRound, LetterMap.Hour / 2),
        new Every("the pedlar goes", LetterMap.Day, _ => PedlarGoes(), LetterMap.At(LetterMap.PedlarGoes)),
        new Every("the pedlar comes", LetterMap.Day, _ => { if (IsUp(LetterMap.Pedlar)) Paper.StandsAt(LetterMap.Pedlar, LetterMap.Places[LetterMap.Pedlar]); }, LetterMap.At(LetterMap.PedlarComes)),
        new Every("the wind gets up", LetterMap.Day, at => { if (Paper.Is == LetterIs.OnTheGround) Paper.Ends(BlownAway, at); }, LetterMap.At(LetterMap.Wind)),
        new LooksAgain("her house", _ =>
        {
            if (!now.HasMoved && HerHouseBurns) MovesNow();
            return false;
        }),
        new Due("what quests wait for", () => Quests.NextAt, Quests.SettleAt),
        new LooksAgain("quests", Quests.Look),
    ];

    // Where she lives.

    private Site HerHouse => game.SiteOf(LetterMap.HerHouse);
    internal bool HerHouseIsGone => HerHouse.Part(HouseMap.UpperBack).Left == Left.Gone;
    private bool HerHouseBurns
    {
        get
        {
            Site house = HerHouse;
            for (int i = 0; i < house.Parts.Count; i++) if (house.Parts[i].Left != Left.Whole || game.Burns(house.Parts[i])) return true;
            return false;
        }
    }

    internal string HomeOf(string who) => who == LetterMap.Sister && !now.HasMoved ? LeftHouse : Farm;

    /// <summary>She sets out for the farm, and has told the weaver.</summary>
    internal string? MovesNow()
    {
        if (now.HasMoved) return "She lives at the farm already.";
        if (!IsUp(LetterMap.Sister)) return "She is dead.";
        now = now with { HasMoved = true };
        LearnsThat(LetterMap.Weaver, LivesAt, Farm, How.Found);
        Tell("moves", LetterMap.Sister);
        Goes(LetterMap.Sister, Moving, LetterMap.AtTheFarm.Feet, Walks);
        Told(MovedOut);
        return null;
    }

    private Spot BaseOf(string who) => who == LetterMap.Sister && now.HasMoved ? LetterMap.AtTheFarm : LetterMap.Places[who];

    /// <summary>At noon one of the two looks whether anybody has left something for them at the old house.</summary>
    private void ComeBy()
    {
        string who = IsUp(LetterMap.Sister) ? LetterMap.Sister : LetterMap.Daughter;
        if (!IsUp(who) || IsWalking(who) || HomeOf(who) != Farm) return;
        Goes(who, ComesBy, LetterMap.BeforeHerDoor.Feet, Walks);
    }

    private void LooksRound(double at)
    {
        if (!now.HasMoved && IsUp(LetterMap.Sister) && Paper.Is == LetterIs.InItsDrawer && Paper.House == LetterMap.HerHouse) Takes(LetterMap.Sister, at);
        foreach ((string who, string errand) in now.Errands.ToArray()) if (errand == Waits) AtTheFarm(who, at);
    }

    private void Takes(string who, double at)
    {
        if (Paper.GoesTo(who, Became.Taken, at)) Tell("takes", who);
    }

    // Who walks, and what for.

    private void Goes(string who, string errand, Vector3 to, double speed)
    {
        Set(who, errand);
        Paper.SetOut(who, LetterMap.Way(Paper.WhereIs(who).Feet, to), speed, game.Clock.Now);
    }

    private void Set(string who, string? errand)
    {
        Dictionary<string, string> all = new(now.Errands);
        if (errand is null) all.Remove(who);
        else all[who] = errand;
        now = now with { Errands = all };
    }

    /// <summary>Somebody sets out to take the letter where it belongs. If they don't have it yet they go where it is first.</summary>
    private void Fetch(string who)
    {
        Tell("sent", who);
        if (Paper.With == who) Goes(who, Brings, LetterMap.BeforeHerDoor.Feet, Hurries);
        else Goes(who, Fetches, Paper.With is string has ? Paper.WhereIs(has).Feet + new Vector3(-1.2f, 0, .8f) : Paper.Is == LetterIs.OnTheGround ? Paper.Fell : LetterMap.Places[who].Feet, Hurries);
    }

    void IJourneyRules.Arrived(Journey journey, double moment)
    {
        string who = journey.Name, errand = ErrandOf(who) ?? GoesHome;
        Set(who, null);
        Paper.StandsAt(who, errand switch
        {
            ComesBy or Brings => LetterMap.BeforeHerDoor, ToTheFarm => LetterMap.BeforeTheFarm, GoesOff => LetterMap.Away, Fetches or Returns => journey.Road.At(journey.Road.Length), _ => BaseOf(who),
        });
        Paper.GoesOn(moment);
        switch (errand)
        {
            case Moving:
            case GoesHome when who is LetterMap.Sister or LetterMap.Daughter:
                foreach ((string other, string waits) in now.Errands.ToArray()) if (waits == Waits) AtTheFarm(other, moment);
                break;
            // Whoever was sent says at home that she has it.
            case GoesHome when Paper.WasGivenBy(who) && HasArrived && Quest?.Asker is string asks && IsUp(asks):
                LearnsOfIt(who, How.Saw);
                Tells(who, asks, Paper.Latest);
                break;
            case ComesBy:
                if (Paper.Is == LetterIs.InItsDrawer || Paper.With == LetterMap.Weaver) Takes(who, moment);
                Goes(who, GoesHome, BaseOf(who).Feet, Walks);
                break;
            case Fetches:
                bool there = Paper.Is == LetterIs.OnTheGround && LetterMap.Flat(Paper.Fell, Paper.WhereIs(who).Feet) < 3 || Paper.With is string has && has == Quest?[Asker] && LetterMap.Flat(Paper.WhereIs(has).Feet, Paper.WhereIs(who).Feet) < 3;
                if (there && Paper.GoesTo(who, Paper.With is null ? Became.Taken : Became.Given, moment)) Goes(who, Brings, LetterMap.BeforeHerDoor.Feet, Hurries);
                else Goes(who, GoesHome, BaseOf(who).Feet, Walks);
                break;
            case Brings:
                // The weaver knows where they live now, and tells whoever asks.
                if (!Gives(who, moment, LetterMap.BeforeHerDoor.Feet)) Goes(who, ToTheFarm, LetterMap.BeforeTheFarm.Feet, Hurries);
                break;
            case ToTheFarm:
                AtTheFarm(who, moment);
                break;
            case Returns:
                if (Quest?.Asker is string asker && IsUp(asker)) Paper.GoesTo(asker, Became.Given, moment, by: who);
                else Paper.OntoTheGround(Paper.WhereIs(who).Feet, moment, who);
                Goes(who, GoesHome, BaseOf(who).Feet, Walks);
                break;
        }
        game.Clock.Look();
    }

    /// <summary>Gives the letter to whom it is for, if she is there.</summary>
    private bool Gives(string who, double at, Vector3 there)
    {
        if (Paper.With != who || For is not string she || IsWalking(she) || LetterMap.Flat(Paper.WhereIs(she).Feet, there) > 6) return false;
        Paper.GoesTo(she, Became.Given, at, by: who);
        Tell("gives", who);
        Goes(who, GoesHome, BaseOf(who).Feet, Walks);
        return true;
    }

    /// <summary>Whom a letter would be for now, whatever becomes of the quest, or null when both are dead.</summary>
    internal string? For => IsUp(LetterMap.Sister) ? LetterMap.Sister : IsUp(LetterMap.Daughter) ? LetterMap.Daughter : null;

    private void AtTheFarm(string who, double at)
    {
        if (Gives(who, at, LetterMap.BeforeTheFarm.Feet)) return;
        if (Paper.With != who) Goes(who, GoesHome, BaseOf(who).Feet, Walks);
        else if (For is null) Goes(who, Returns, LetterMap.Places[LetterMap.Smith].Feet + new Vector3(-1.2f, 0, .8f), Hurries);
        else Set(who, Waits);
    }

    // Nobody but the player is ever in the way, and one goes past them.
    bool IJourneyRules.MayPass(Journey journey, Gate gate, double moment) => true;
    Rolled IJourneyRules.Roll(Journey journey, double from, double to) => Rolled.There;
    bool IJourneyRules.StaysInTheWay(Journey journey, string what) => false;
    Takeover? IJourneyRules.TakesOver(Journey journey, double moment) => null;
    void IJourneyRules.Ended(Journey journey, in Spot stands, double moment)
    {
        if (!IsUp(journey.Name)) Set(journey.Name, null);
    }

    private void PedlarGoes()
    {
        if (!PedlarIsHere) return;
        Goes(LetterMap.Pedlar, GoesOff, new(67, 0, 4), Walks);
        Tell("pedlar goes", LetterMap.Pedlar);
        if (Paper.With == LetterMap.Pedlar) Paper.Ends(WentAway, game.Clock.Now, LetterMap.Pedlar);
    }

    // Who dies.

    internal void Kills(string who, string why)
    {
        if (!IsUp(who) || who == LetterMap.Weaver) return;
        Paper.Kill(who, why, game.Clock.Now);
        Set(who, null);
        // Whoever was to have it has had it. From anybody else it falls.
        if (Paper.With == who && who != LetterMap.Sister && who != LetterMap.Daughter) Paper.OntoTheGround(Paper.WhereIs(who).Feet, game.Clock.Now);
        LearnsThat(LetterMap.Weaver, who, IsDead, How.Found);
        Tell("dies", who);
        game.Clock.Look();
    }

    private void HasDied(string who) => Told(Died);

    /// <summary>What her husband had on him lies there still, unless somebody has taken it.</summary>
    private void TakesWhatLiesThere()
    {
        if (Paper.Is == LetterIs.OnTheGround && LetterMap.Flat(Paper.Fell, LetterMap.Places[LetterMap.Wife].Feet) < 10) Paper.GoesTo(LetterMap.Wife, Became.Taken, game.Clock.Now);
    }

    /// <summary>A bomb goes off at a house, and whoever stands within five metres of that half of it dies.</summary>
    internal void Blast(int house, SitePart part, double moment)
    {
        bool behind = part.Name is HouseMap.Back or HouseMap.UpperBack or HouseMap.RoofBack;
        Vector3 middle = HouseMap.Middle(house, HouseMap.Wide / 2, 0, behind ? HouseMap.Deep / 4 : HouseMap.Deep * 3 / 4);
        foreach (string who in LetterMap.Places.Keys) if (IsUp(who) && LetterMap.Flat(Paper.WhereIs(who).Feet, middle) < 5) Kills(who, "a bomb");
    }

    // What the player does and sees.

    internal string? Answers(QuestAnswer answer) => Quests.Answers(Quest!, answer, game.Clock.Now);

    /// <summary>They have told the player what they want.</summary>
    internal void HasAsked()
    {
        Journal.Reads(LetterPages.OfTheLetter, 0);
        now = now with { AskedBy = Quest!.Asker };
    }

    internal void HearsEnd()
    {
        if (Quest is { IsOpen: false } && now.EndHeard is null) now = now with { EndHeard = game.Clock.Now };
    }

    internal int TakesPay()
    {
        int pays = now.Owes;
        now = now with { Owes = 0, Coins = now.Coins + pays };
        return pays;
    }

    /// <summary>The player sells the letter to the pedlar, or buys it back.</summary>
    internal void Sells()
    {
        if (Paper.GoesTo(LetterMap.Pedlar, Sold, game.Clock.Now, LetterMap.You)) now = now with { Coins = now.Coins + Price };
    }

    internal void BuysBack()
    {
        if (now.Coins >= Price && Paper.GoesTo(LetterMap.You, BoughtBack, game.Clock.Now)) now = now with { Coins = now.Coins - Price };
    }

    /// <summary>The player puts it down, into the drawer beside them if there is one.</summary>
    internal void PutsDown(int? drawer)
    {
        if (drawer is int house && Paper.IntoDrawer(house, LetterMap.You, game.Clock.Now) || Paper.OntoTheGround(Feet, game.Clock.Now, LetterMap.You)) Tell(drawer is null ? "put down" : "put in");
        game.Clock.Look();
    }

    internal void Burns()
    {
        Paper.Ends(Became.Burnt, game.Clock.Now, LetterMap.You, "a torch");
        LearnsOfIt(LetterMap.You, How.Saw);
        Tell("burns it");
        game.Clock.Look();
    }

    private static readonly string[] Everybody = [.. LetterMap.Places.Keys];

    /// <summary>After each step: what the player sees from where they are.</summary>
    internal void Step(Vector3 feet)
    {
        Feet = feet;
        Paper.GoesOn(game.Clock.Now);
        foreach (string who in Everybody)
            if (!IsUp(who) && LetterMap.Flat(Paper.WhereIs(who).Feet, feet) < SeesTheDead) LearnsThat(LetterMap.You, who, IsDead, How.Saw);
        // Where the room has burnt, the drawer has too.
        if (Paper.WasLostInItsDrawer && LetterMap.Flat(HouseMap.Middle(Paper.House, HouseMap.Wide / 2, 0, HouseMap.Deep / 2), feet) < SeesTheHouse) LearnsOfIt(LetterMap.You, How.Saw);
        // Near the player it is the Engine's fire that burns, and no list says when.
        if (!now.HasMoved && HerHouse.IsNear && HerHouseBurns) MovesNow();
        if (told)
        {
            told = false;
            game.Clock.Look();
        }
        bool heard = hearsEnd;
        hearsEnd = false;
        if (Quest is not { IsOpen: false } quest || now.EndHeard is not null) return;
        // Whoever stood by when they heard of it knows. When nobody is left who asked, it is enough to know that.
        if (heard || quest.End == NobodyAsks && What(LetterMap.You, LetterMap.Smith) == IsDead && What(LetterMap.You, LetterMap.Wife) == IsDead) HearsEnd();
    }

    /// <summary>Whether the player is near with open eyes. Whoever rests sees nothing.</summary>
    private bool IsNoticed(Vector3 at) => game.Clock.Doing is null && LetterMap.Flat(at, Feet) < Notices;

    /// <summary>Whether the player is near enough to a house to see how it is.</summary>
    internal bool IsNear(int house) => LetterMap.Flat(HouseMap.Middle(house, HouseMap.Wide / 2, 0, HouseMap.Deep / 2), Feet) < HousesGame.Comes;

    /// <summary>What happens out of the player's sight they aren't told.</summary>
    internal void Tell(string what, string? who = null, string? why = null)
    {
        if (who is null or LetterMap.Weaver || IsNoticed(Paper.WhereIs(who).Feet)) game.Happenings.Add(new(0, game.Clock.Now, what) { Who = who, Why = why });
    }
}
