using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Wagon;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Containers;
using RustyWorlds.Actors;
using RustyWorlds.Conversing;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Minding;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;
using RustyWorlds.Questing;
using RustyWorlds.Reading;
using RustyWorlds.Roads;
using RustyWorlds.Time;

namespace Crossroads.Flour;

/// <summary>Everything a save has of the flour road beside its people, its wagon and its gate.</summary>
internal sealed record FlourSave
{
    /// <summary>What the tree that came down last is called among what people know, or null when none has, and whether it lies over the road still.</summary>
    public string? Tree { get; init; }
    public bool TreeLies { get; init; }

    /// <summary>Where the baker and the smith are by their day: at one of their places, or on the way.</summary>
    public string BakerAt { get; init; } = FlourMorning.InTheHouse;
    public string SmithAt { get; init; } = FlourMorning.InTheHouse;

    /// <summary>Whether the wagon and its carter are at home, where it is loaded for the next morning.</summary>
    public bool WagonIsHome { get; init; } = true;

    /// <summary>When the smith is through with the tree, while he is at it.</summary>
    public double? SmithIsDone { get; init; }

    /// <summary>The sacks that he carries, when he has found the wagon with nobody to lead it.</summary>
    public int SmithCarries { get; init; }

    /// <summary>The loaves on her table.</summary>
    public int Loaves { get; init; }

    /// <summary>What she has for the player and hasn't given them yet, and what they have had from her.</summary>
    public int Owes { get; init; }
    public int Coins { get; init; }

    /// <summary>What the player has been warned of who was about to sleep past it.</summary>
    public string? Warned { get; init; }

    /// <summary>What the player knows of what she has asked them for.</summary>
    public IReadOnlyList<HeardOf> Heard { get; init; } = [];

    /// <summary>Who of the three has turned to the player to talk, and when that was last so.</summary>
    public string? Turned { get; init; }
    public double TurnedAt { get; init; }
    public QuestsState? Quests { get; init; }
    public KnowledgeState? Knows { get; init; }
    public IReadOnlyList<Said>? Said { get; init; }
    public IReadOnlyList<Relation>? Feels { get; init; }
    public JournalState? Journal { get; init; }
}

/// <summary>What the player knows of one thing that she wants: that she asked them for it, and how it ended once they have seen or heard that.</summary>
/// <param name="Quest">Its name.</param>
internal sealed record HeardOf(string Quest)
{
    /// <summary>How it ended, or null while they don't know that it has, and when they learned it.</summary>
    public string? End { get; init; }
    public double Since { get; init; }

    /// <summary>How many loaves there were when she baked too late for it. Nobody has told them before <see cref="End"/> is there.</summary>
    public int Loaves { get; init; }
}

/// <summary>
/// The morning on which the flour doesn't come (docs/quests.md). A tree has come down over the road in the night, and the wagon waits behind it
/// where nobody at the bakery can see it. The baker asks whoever is there. They can clear the road, carry sacks, say no or sleep: the bread is
/// baked at half past eight the next morning with whatever there is by then. If they say no, her brother the smith goes at noon.
/// <para>All of it follows the clock, wherever the player is. The mornings after this one are like it, with a tree or without.</para>
/// </summary>
internal sealed class FlourMorning : IExplains, IFeelingRules, IQuestRules
{
    internal static readonly ActorOrigin Baker = ActorOrigin.Named(FlourMap.Baker), Smith = ActorOrigin.Named(FlourMap.Smith), Carter = ActorOrigin.Named(FlourMap.Carter);

    // Where somebody is by their day.
    internal const string InTheHouse = "in the house", AtTheCounter = "at the counter", AtTheGate = "at the gate", AtTheAnvil = "at the anvil", AtTheTree = "at the tree", OnTheWay = "on the way";
    private const string BakerWalks = "the baker's walk", SmithWalks = "the smith's walk";

    // The quest's name, its ends and its steps.
    internal const string Kind = "flour", Kept = "kept", WithoutYou = "without you", TooLate = "too late", NobodyWaits = "nobody waits for it";
    internal const string Misses = "she misses it", InTheBin = "it is in the bin", KnowsYours = "she knows it, and you gave your word", KnowsOthers = "she knows it, and you hadn't given your word", SmithGoes = "the smith goes", IsDead = "she is dead", Bakes = "she bakes", Asker = "baker";

    // What is told to the quest.
    private const string Moved = "sacks moved", Learns = "she learns something", Died = "somebody died";

    // What there is to know of a tree and of the flour.
    internal const string Crack = "a crack", Lies = "lies", Cleared = "cleared", Here = "here";

    /// <summary>How many sacks she needs at least, and what she pays for them.</summary>
    internal const int Wanted = 3, Pays = 4;

    /// <summary>How long the smith needs for the tree by himself, in seconds of the road, and how long the player, in seconds of play.</summary>
    internal const double SmithNeeds = 20 * 60;
    internal const float Draws = 4;

    /// <summary>How fast the two walk, in metres for each second of play.</summary>
    private const double Walks = 1.3;

    /// <summary>From how far off she sees what is in the bin, in metres, when she can't get to the counter.</summary>
    private const float SeesTheBin = 4;

    /// <summary>How near one has to be to see what goes on at the tree.</summary>
    private const float SeesTheTree = 12;
    private const double Month = 30 * FlourMap.Day;
    private static readonly Verb Clears = new("clear", "Draws it out of the way.") { Takes = Verb.AtIt };

    private readonly WagonGame game;
    private FlourSave now;

    internal FlourMorning(WagonGame game, FlourSave? saved)
    {
        this.game = game;
        now = saved ?? new FlourSave();
        Knowledge = new Knowledge(new FlourWords(game));
        Feelings = new Feelings(this, Knowledge, static (_, _, _, _) => { });
        Quests = new Quests([Flour()], game.Warned.Add, this);
        Asking = new FlourAsking(this, game);
        Journal = new Journal(new FlourPages(this), saved?.Journal);
        foreach (Road way in FlourMap.Ways) game.RegisterRoad(way);
        if (saved is null) return;
        if (saved.Knows is { } knows) Knowledge.Restore(knows);
        if (saved.Quests is { } quests) Quests.Restore(quests);
        if (saved.Said is { } said) Asking.Conversations.Restore(said);
        if (saved.Feels is { } feels) Feelings.Restore(feels, game.StartsAt);
    }

    internal Knowledge Knowledge { get; }
    internal Feelings Feelings { get; }
    internal Quests Quests { get; }
    internal FlourAsking Asking { get; }
    internal Journal Journal { get; }
    internal FlourSave Now => now with
    {
        Quests = Quests.Read(), Knows = Knowledge.Read(game.Clock.Now), Said = Asking.Conversations.Read(), Feels = Feelings.Read(game.Clock.Now), Journal = Journal.Save(),
    };

    internal bool TreeLies => now.TreeLies;
    internal string? Tree => now.Tree;
    internal int Loaves => now.Loaves;
    internal int Owes => now.Owes;
    internal int Coins => now.Coins;
    internal string? Turned => now.Turned;
    internal double TurnedAt => now.TurnedAt;
    internal bool SmithIsAtIt => now.SmithIsDone is not null;
    internal ulong Sacks => game.InTheStore;

    /// <summary>What she last asked for, which can be over.</summary>
    internal Quest? Quest => Quests.All.Count > 0 ? Quests.All[^1] : null;

    // What is wanted.

    private QuestKind Flour() => new(Kind, [Kept, WithoutYou, TooLate, NobodyWaits],
    [
        new(Misses, static _ => true) { Offers = static quest => quest[Asker]!, Opens = [InTheBin, SmithGoes], Starts = [Bakes], Needs = "nothing: it begins with that" },
        new(InTheBin, _ => Sacks >= Wanted, _ => Sees(game.Clock.Now))
        {
            AtFirst = false, On = [Moved], Of = static _ => FlourMap.Bin, Opens = [KnowsYours, KnowsOthers], Needs = $"{Wanted} sacks in the bin, whoever brought them", Brings = _ => HaveSacks(),
        },
        new(KnowsYours, static quest => quest.Answer == QuestAnswer.Yes && quest.IsKnown, quest =>
        {
            now = now with { Owes = now.Owes + Pays };
            Feelings.Feels(FlourMap.Baker, quest.Name, new(game.NameOf(game.Player), "saw to my flour", 2, Fades: Month), game.Clock.Now);
            Tells(quest);
        }) { AtFirst = false, On = [Learns], Ends = Kept, Needs = "that she sees it or is told, with your word given", Brings = Tellable },
        new(KnowsOthers, static quest => quest.Answer != QuestAnswer.Yes && quest.IsKnown, Tells) { AtFirst = false, On = [Learns], Ends = WithoutYou, Needs = "that she sees it or is told, without your word", Brings = Tellable },
        new(SmithGoes, quest => (quest.Answer is QuestAnswer.No or QuestAnswer.GivenBack || quest.Answer != QuestAnswer.Yes && Quests.All.Count > 1) && SmithCanGo, _ => SendTheSmith())
        {
            AtFirst = false, Needs = "a no, or no word at all if it isn't the first time, the hours from noon to five, and the smith at his anvil",
        },
    ])
    {
        Nothing = NobodyWaits,
        Parts = [new(Asker, _ => IsUp(Baker) ? [FlourMap.Baker] : [], null) { Shared = true, IsLost = (_, _) => !IsUp(Baker), On = [Died], Losses = [new(IsDead, then: Tells) { Ends = NobodyWaits }] }],
        Limits = [new(Bakes, _ => FlourMap.Next(FlourMap.Bakes, game.Clock.Now), "she bakes at half past eight with what there is") { Ends = TooLate, Then = quest =>
        {
            Learned(quest.Name, one => one with { Loaves = now.Loaves });
            if (quest.Answer == QuestAnswer.Yes && now.Loaves > 0)
                Feelings.Feels(FlourMap.Baker, quest.Name, new(game.NameOf(game.Player), $"gave me your word, and there was flour for {FlourWords.Of(now.Loaves)} at the most", -1.5, Fades: Month), game.Clock.Now);
            else if (quest.Answer is QuestAnswer.Yes or QuestAnswer.GivenBack)
                Feelings.Feels(FlourMap.Baker, quest.Name, quest.Answer == QuestAnswer.Yes ? new(game.NameOf(game.Player), "gave me your word, and there was no bread", -3, Fades: Month) : new(game.NameOf(game.Player), "gave me your word and took it back", -.5, Fades: Month), game.Clock.Now);
            Tells(quest);
        } }],
    };

    /// <summary>Before quests had parts, her death was something that this one waited for.</summary>
    QuestState? IQuestRules.Changed(QuestState saved, string why) => saved.Kind != Kind || saved.Parts.Count > 0 ? null
        : saved with { Waits = [.. saved.Waits.Where(static waits => waits.Name != IsDead)], Parts = [new(Asker, FlourMap.Baker, saved.Began) { Asks = saved.End is null }] };

    /// <summary>What in it could never come, for a test.</summary>
    internal IReadOnlyList<string> Faults() => QuestKind.Check([Flour()], [Moved, Learns, Died]);

    /// <summary>What comes of it she says aloud, so that whoever rests nearby hears it too.</summary>
    private void Tells(Quest quest)
    {
        Happening one = game.Tell("flour", FlourMap.Baker, with: quest.Name, why: quest.End, much: now.Loaves);
        if (!game.Notices((WorksAt(FlourMap.Baker) ?? FlourMap.Counter).Feet)) game.Hide(one);
        else LearnsEnd(quest);
    }

    /// <summary>What the player knows of it, or null while she hasn't told them of it.</summary>
    internal HeardOf? HeardOf(Quest quest) => now.Heard.FirstOrDefault(one => one.Quest == quest.Name);

    /// <summary>She has told the player what is wrong. From now on it stands in the journal.</summary>
    internal void Hears(Quest quest)
    {
        Journal.Reads(FlourPages.OfTheFlour, 0);
        if (HeardOf(quest) is null) now = now with { Heard = [.. now.Heard, new(quest.Name)] };
    }

    /// <summary>The player sees or hears how it ended.</summary>
    internal void LearnsEnd(Quest quest) => Learned(quest.Name, one => one.End is null ? one with { End = quest.End, Since = game.Clock.Now } : one);
    private void Learned(string quest, Func<HeardOf, HeardOf> how) => now = now with { Heard = [.. now.Heard.Select(one => one.Quest == quest ? how(one) : one)] };

    /// <summary>The last thing she asked for that is over without the player knowing it.</summary>
    internal Quest? OverUnheard => Quests.All.LastOrDefault(one => !one.IsOpen && HeardOf(one) is { End: null });

    /// <summary>By when it has to be there. She says so when she asks.</summary>
    internal static double NeededBy(Quest quest) => FlourMap.Next(FlourMap.Bakes, quest.AskedAt!.Value);

    internal bool IsPast(double moment) => game.Clock.Now >= moment;

    /// <summary>What the player believes is still wanted of them, though it can be over.</summary>
    internal Quest? StillWanted => Quests.All.LastOrDefault(one => HeardOf(one) is { End: null } && game.Clock.Now < NeededBy(one));

    internal void Turns(string? who) => now = now with { Turned = who, TurnedAt = game.Clock.Now };

    bool IQuestRules.Knows(string asker, Quest quest) => Knowledge.GoesBy(asker, quest.Name, game.Clock.Now).Goes?.Account.What == Here;
    private string? Tellable(Quest quest)
    {
        LearnsIt(How.Found, game.Clock.Now);
        return null;
    }

    private string? HaveSacks()
    {
        ulong went = 0;
        game.Contents.Change(FlourMap.Bin, (edit, its) => went = edit.Add(its, WagonGoods.Flour.Id, Wanted, WhenFull.RefuseAll).Added);
        return went > 0 ? null : "There is no room in the bin.";
    }

    // The day.

    internal Timed[] Lines =>
    [
        new Every("a tree in the night", FlourMap.Day, at => { if (FallsOn(at)) Falls(at); }, 3 * FlourMap.Hour),
        new Every("the wagon sets out", FlourMap.Day, SetsOut, FlourMap.SetsOut * FlourMap.Hour),
        new Every("they come out", FlourMap.Day, _ => { Go(Baker, FlourMap.ToTheCounter); Go(Smith, FlourMap.ToTheAnvil); }, FlourMap.Rises * FlourMap.Hour),
        new Every("she bakes", FlourMap.Day, Bake, FlourMap.Bakes * FlourMap.Hour),
        new Every("she has waited", FlourMap.Day, Miss, FlourMap.Waited * FlourMap.Hour),
        new Every("she looks for it", FlourMap.Hour, at => { if (now.BakerAt == AtTheCounter && !IsTalkedTo && IsMissing && FlourMap.HourOf(at) is > FlourMap.Waited and < FlourMap.TooLateToGo) Go(Baker, FlourMap.ToTheGate); }, 20 * 60),
        new Every("she goes back", FlourMap.Hour, _ => { if (now.BakerAt == AtTheGate && !IsTalkedTo) Go(Baker, FlourMap.FromTheGate); }, 35 * 60),
        // The smith can get away from then on. What waits for it is asked after everything that is due. When she asks nobody else he goes unasked.
        new Every("noon", FlourMap.Day, _ => { if (Quest?.IsOpen != true && IsMissing && IsUp(Baker) && SmithCanGo) SendTheSmith(); }, FlourMap.Noon * FlourMap.Hour),
        new Every("they go in", FlourMap.Day, _ =>
        {
            now = now with { Loaves = 0 };
            GoesIn(Baker);
            GoesIn(Smith);
        }, FlourMap.Closes * FlourMap.Hour),
        new Every("the carter goes home", FlourMap.Hour, at => { if (FlourMap.HourOf(at) is >= FlourMap.GoesHome or < FlourMap.SetsOut) GoesHome(); }),
        new Due("the smith is through", () => now.SmithIsDone, SmithIsThrough),
        new Due("what quests wait for", () => Quests.NextAt, Quests.SettleAt),
        new Due("what they feel", () => Feelings.NextAt, Feelings.SettleAt),
        new LooksAgain("quests", Quests.Look),
    ];

    internal void Begin()
    {
        foreach (ActorOrigin who in (ActorOrigin[])[Baker, Smith, Carter]) game.Roster.Send(game.Of(who), Whereabouts.At(FlourMap.Inside));
        Falls(3.3 * FlourMap.Hour);
    }

    /// <summary>Whether a tree comes down in this night. It goes by the night alone, so that it is the same after a load.</summary>
    internal static bool FallsOn(double at) => (uint)((int)(at / FlourMap.Day) * 2654435761u) >> 30 == 1;

    private void Falls(double at)
    {
        // It falls on nobody, and not before anybody's eyes.
        if (now.TreeLies || IsSeen(FlourMap.TreeAt)) return;
        now = now with { TreeLies = true, Tree = $"tree, {(int)(at / FlourMap.Day) + 1}" };
        Happening fell = At(game.Tell("falls", FlourMap.Tree, at: at), new(WagonMap.Place, FlourMap.TreeAt));
        if (IsUp(Smith)) Knowledge.Learns(FlourMap.Smith, new(now.Tree, Crack) { At = at, Happening = fell.Number }, How.Heard, at);
        SeeToThings();
    }

    private void SetsOut(double at)
    {
        GoesHome();
        if (!now.WagonIsHome || !IsUp(Carter)) return;
        now = now with { WagonIsHome = false };
        game.Journeys.SetOut(WagonMap.Wagon, FlourMap.Road, WagonGame.Speed / game.Pace, game.Of(Carter));
        game.LooksAlongTheRoad();
    }

    /// <summary>
    /// The carter takes the wagon home for the night, full or empty, and loads it for the next morning. He does so while nobody looks, for
    /// there is no road from where he comes. If somebody stands beside it with open eyes, he waits another hour.
    /// </summary>
    private void GoesHome()
    {
        if (now.WagonIsHome || !IsUp(Carter) || game.WagonStands is not Spot stands || IsSeen(stands.Feet)) return;
        if (game.Way is Journey way) game.Journeys.End(way);
        now = now with { WagonIsHome = true };
        game.BringTheWagonHome();
        game.Roster.Send(game.Of(Carter), Whereabouts.At(FlourMap.Inside));
    }

    private void Bake(double at)
    {
        if (now.BakerAt != AtTheCounter || !IsUp(Baker)) return;
        ulong all = Sacks;
        if (all > 0) game.Contents.Change(FlourMap.Bin, (edit, its) => edit.Use(its, WagonGoods.Flour.Id, all));
        now = now with { Loaves = (int)all };
        At(game.Tell("bakes", FlourMap.Baker, much: all, at: at), FlourMap.Counter);
    }

    /// <summary>Whether there is neither bread nor flour for any.</summary>
    internal bool IsMissing => now.Loaves == 0 && Sacks < Wanted;

    private void Miss(double at)
    {
        if (!IsMissing || !IsUp(Baker) || Quest?.IsOpen == true) return;
        // Whoever has let her down isn't asked a second time. She has only her brother then, who goes at noon.
        if (Trusts) Quests.Take(Kind, at);
    }

    /// <summary>Whether she still asks the player for anything.</summary>
    internal bool Trusts => Feelings.Of(FlourMap.Baker, game.NameOf(game.Player), game.Clock.Now).Liking > -2;

    // Who walks.

    private string AtOf(ActorOrigin who) => who == Baker ? now.BakerAt : now.SmithAt;
    private void Set(ActorOrigin who, string at) => now = who == Baker ? now with { BakerAt = at } : now with { SmithAt = at };
    private static string WalkOf(ActorOrigin who) => who == Baker ? BakerWalks : SmithWalks;

    /// <summary>Whether the baker has a conversation open with the player. Looking down the road waits for that, and going home at night doesn't.</summary>
    private bool IsTalkedTo => Asking.TalksTo == FlourMap.Baker;

    private void Go(ActorOrigin who, Road way)
    {
        if (!IsUp(who) || AtOf(who) == OnTheWay || game.Journeys.TryGet(WalkOf(who), out _)) return;
        Set(who, OnTheWay);
        game.Journeys.SetOut(WalkOf(who), way, Walks / game.Pace, game.Of(who));
    }

    private void GoesIn(ActorOrigin who)
    {
        if (AtOf(who) == AtTheCounter) Go(who, FlourMap.FromTheCounter);
        else if (AtOf(who) == AtTheAnvil) Go(who, FlourMap.FromTheAnvil);
        else if (AtOf(who) == AtTheGate) Go(who, FlourMap.FromTheGate);
    }

    /// <summary>Somebody has come to the end of their way. False when it isn't one of these two.</summary>
    internal bool Arrived(Journey journey, double at)
    {
        if (journey.Name is not (BakerWalks or SmithWalks)) return false;
        ActorOrigin who = journey.Name == BakerWalks ? Baker : Smith;
        (string place, Spot stands) = journey.Road.Name switch
        {
            var way when way == FlourMap.ToTheCounter.Name || way == FlourMap.FromTheGate.Name => (AtTheCounter, FlourMap.Counter),
            var way when way == FlourMap.ToTheGate.Name => (AtTheGate, FlourMap.Lookout),
            var way when way == FlourMap.ToTheAnvil.Name || way == FlourMap.FromTheTree.Name => (AtTheAnvil, FlourMap.Anvil),
            var way when way == FlourMap.ToTheTree.Name => (AtTheTree, FlourMap.BeforeTheTree),
            _ => (InTheHouse, FlourMap.Inside),
        };
        Set(who, place);
        // Whoever finds the player on their very place stands beside them.
        if (game.Called(game.NameOf(game.Of(who))) is ActorId here && !game.IsFree(here, stands.Feet, WagonGame.Person.Radius)) stands = stands with { Feet = game.Roster.StandingOf(here).Feet };
        game.Roster.Send(game.Of(who), Whereabouts.At(stands));
        if (place == AtTheTree) BeginsAtTheTree(at);
        if (place == AtTheAnvil)
        {
            PutsDown(at);
            TellsHer(at);
        }
        if (place == AtTheCounter) Sees(at);
        if (place != InTheHouse && FlourMap.HourOf(at) is >= FlourMap.Closes or < FlourMap.Rises) GoesIn(who);
        return true;
    }

    /// <summary>The player stands in somebody's way, and there is no way round. From beside the bin the baker sees all the same what is in it.</summary>
    internal void IsHeldUp(Journey journey, double at)
    {
        if (IsBesideTheBin(journey)) LearnsIt(How.Saw, at);
        // What she has seen may be what a quest waits for.
        game.Clock.Look();
    }

    // Whichever way she walks there, nothing stands between her and the bin.
    private static bool IsBesideTheBin(Journey journey) => journey.Name == BakerWalks && Vector3.Distance(journey.SpotAt(journey.Body).Feet, FlourMap.Counter.Feet) < SeesTheBin;

    /// <summary>One of the two fell on the way.</summary>
    internal bool Ended(Journey journey) => journey.Name is BakerWalks or SmithWalks;

    internal bool IsUp(ActorOrigin who) => game.Ledger.FateOf(game.Of(who)) == Fate.Alive;

    /// <summary>Whether the player is near this point with open eyes. Whoever rests sees nothing.</summary>
    private bool IsSeen(Vector3 at) => game.Clock.Doing != WagonGame.Sleep && game.IsNear(at);

    /// <summary>What happens out of the player's sight they aren't told.</summary>
    private Happening At(Happening one, in Spot where)
    {
        if (game.Clock.Doing == WagonGame.Sleep || !game.Notices(where.Feet)) game.Hide(one);
        return one;
    }

    // The tree, and the smith.

    internal void SeeToThings()
    {
        bool here = game.Things.TryGet(FlourMap.Tree, out Usable _);
        if (!now.TreeLies)
        {
            if (here) game.Things.Leave(FlourMap.Tree);
            return;
        }
        game.ComesWithItsGround(FlourMap.Tree, FlourMap.Trunk.Centre, FlourMap.Fallen, tree => tree.Give(new OneUse(new(Clears, "Drag it aside") { Takes = Draws }, _ =>
        {
            Clear(game.NameOf(game.Player), game.Clock.Now);
            return null;
        })));
    }

    /// <summary>The road is free. Whoever stands there sees who has done it, and the wagon goes on.</summary>
    private void Clear(string by, double at)
    {
        bool both = by != FlourMap.Smith && now.SmithIsDone is not null;
        now = now with { TreeLies = false, SmithIsDone = null };
        Happening cleared = At(game.Tell("cleared", FlourMap.Tree, by, with: both ? FlourMap.Smith : null, at: at), new(WagonMap.Place, FlourMap.TreeAt));
        Account free = new(now.Tree!, Cleared) { By = by, At = at, Happening = cleared.Number };
        if (game.WagonStands is Spot wagon && Vector3.Distance(wagon.Feet, FlourMap.TreeAt) < SeesTheTree && IsUp(Carter)) Knowledge.Learns(FlourMap.Carter, free, How.Saw, at);
        if (now.SmithAt == AtTheTree) Knowledge.Learns(FlourMap.Smith, free, How.Saw, at);
        if (IsSeen(FlourMap.TreeAt)) Knowledge.Learns(game.NameOf(game.Player), free, How.Saw, at);
        SeeToThings();
        game.Journeys.TryAgain(FlourMap.Tree);
        if (now.SmithAt == AtTheTree) GoesBack();
    }

    /// <summary>From noon on somebody else is at the forge. After five it is too late to be back by dark.</summary>
    private bool SmithCanGo => now.SmithAt == AtTheAnvil && IsUp(Smith) && FlourMap.HourOf(game.Clock.Now) is >= FlourMap.Noon and < FlourMap.TooLateToGo && Sacks < Wanted;

    private void SendTheSmith()
    {
        At(game.Tell("smith goes", FlourMap.Smith), FlourMap.Anvil);
        Go(Smith, FlourMap.ToTheTree);
    }

    private void BeginsAtTheTree(double at)
    {
        if (now.TreeLies) Knowledge.Learns(FlourMap.Smith, new(now.Tree!, Lies) { At = at }, How.Saw, at);
        if (now.TreeLies || LogInTheWay is not null) now = now with { SmithIsDone = at + SmithNeeds };
        else GoesBack();
    }

    /// <summary>A log that somebody has laid before the wagon.</summary>
    private string? LogInTheWay => game.Way?.Held is { Kind: Halt.InTheWay } held && game.Things.Lying.Contains(held.By) ? held.By : null;

    private void SmithIsThrough(double at)
    {
        if (!IsUp(Smith) || now.SmithAt != AtTheTree)
        {
            now = now with { SmithIsDone = null };
            return;
        }
        now = now with { SmithIsDone = null };
        if (now.TreeLies)
        {
            Clear(FlourMap.Smith, at);
            return;
        }
        if (LogInTheWay is string log)
        {
            game.Things.Move(log, new Spot(WagonMap.Place, game.OnTheFloor(WagonMap.Logs[0])));
            game.Journeys.TryAgain(log);
            // Another may lie behind it.
            game.LooksAlongTheRoad();
        }
        GoesBack();
    }

    /// <summary>With the wagon free and led, he only goes home. If nobody leads it any more, he takes as many sacks along as she needs.</summary>
    private void GoesBack()
    {
        if (game.Way is null && game.OnTheWagon >= Wanted && game.WagonStands is Spot wagon && Vector3.Distance(wagon.Feet, FlourMap.TreeAt) < SeesTheTree)
        {
            game.Contents.Change(WagonMap.Wagon, (edit, its) => edit.Use(its, WagonGoods.Flour.Id, Wanted));
            now = now with { SmithCarries = Wanted };
        }
        Go(Smith, FlourMap.FromTheTree);
    }

    private void PutsDown(double at)
    {
        if (now.SmithCarries == 0) return;
        ulong went = 0;
        game.Contents.Change(FlourMap.Bin, (edit, its) => went = edit.Add(its, WagonGoods.Flour.Id, (ulong)now.SmithCarries, WhenFull.MoveWhatFits).Added);
        now = now with { SmithCarries = 0 };
        At(game.Tell("brings", FlourMap.Bin, FlourMap.Smith, much: went, at: at), FlourMap.Counter);
        Quests.Tell(Moved, FlourMap.Bin);
        Sees(at);
    }

    // Who hears of what.

    /// <summary>The smith is back in the yard and calls over to her what he has seen.</summary>
    private void TellsHer(double at)
    {
        if (now.Tree is not string tree || !IsUp(Baker) || now.BakerAt == InTheHouse) return;
        foreach (Learned one in Knowledge.Of(FlourMap.Smith, at)) if (one.Account.Matter == tree && one.Account.What != Crack) HearsFrom(FlourMap.Smith, one.Account, at);
    }

    private void HearsFrom(string teller, Account account, double at)
    {
        if (Knowledge.Hears(FlourMap.Baker, teller, account, How.Told, at) is not null) Feelings.Learns(FlourMap.Baker, account.Matter, at);
    }

    /// <summary>Whether it was the player who cleared the road.</summary>
    internal bool IsOwnDoing(Account account) => account.What == Cleared && account.By == game.NameOf(game.Player);

    /// <summary>What the player has found out of the road since then, a line for each thing.</summary>
    internal IEnumerable<string> PlayerKnows(double from, double upTo)
    {
        foreach (Learned one in Knowledge.Of(game.NameOf(game.Player), game.Clock.Now))
        {
            if (one.Since < from || one.Since > upTo || one.Account.Matter == Quest?.Name) continue;
            if (IsOwnDoing(one.Account))
            {
                yield return $"{FlourWords.When(one.Since)}. I cleared the road.";
                continue;
            }
            string says = Knowledge.Rules.Say(one.Account), teller = one.From is string told ? $", says the {told}" : "";
            yield return $"{FlourWords.When(one.Since)}. {char.ToUpperInvariant(says[0])}{says[1..]}{teller}.";
        }
    }

    /// <summary>Where somebody stands who is at their work, or null while they are on the way.</summary>
    internal Spot? WorksAt(string who) => (who == FlourMap.Baker ? now.BakerAt : who == FlourMap.Smith ? now.SmithAt : "") switch
    {
        AtTheCounter => FlourMap.Counter, AtTheGate => FlourMap.Lookout, AtTheAnvil => FlourMap.Anvil, AtTheTree => FlourMap.BeforeTheTree, _ => null,
    };

    /// <summary>The wagon has come, and the carter tells her what has kept him.</summary>
    internal void Delivered(double at)
    {
        Quests.Tell(Moved, FlourMap.Bin);
        Sees(at);
        if (now.Tree is not string tree || !IsUp(Baker) || now.BakerAt == InTheHouse) return;
        foreach (Learned one in Knowledge.Of(FlourMap.Carter, at)) if (one.Account.Matter == tree && one.Account.What == Cleared) HearsFrom(FlourMap.Carter, one.Account, at);
    }

    /// <summary>She stands at the counter, beside the bin, or near it on her way with the player before her, and sees what is in it.</summary>
    private void Sees(double at)
    {
        if (now.BakerAt == AtTheCounter || game.Journeys.All.Any(one => IsBesideTheBin(one) && game.WaitsForYou(one))) LearnsIt(How.Saw, at);
    }

    /// <summary>She knows from now on that there is flour, if there is.</summary>
    internal void LearnsIt(How how, double at)
    {
        if (!IsUp(Baker) || Quest is not { IsOpen: true } quest || Sacks < Wanted) return;
        Knowledge.Learns(FlourMap.Baker, new(quest.Name, Here) { Much = Sacks, At = at }, how, at);
        Quests.Tell(Learns);
    }

    /// <summary>The carter came to the tree. He knows what he waits for.</summary>
    internal void Stops(double at)
    {
        if (now.Tree is string tree) Knowledge.Learns(FlourMap.Carter, new(tree, Lies) { At = at }, How.Saw, at);
    }

    // What the player does.

    internal void Told(in Used used)
    {
        if (used.How != UsedHow.Done || used.Hands is null) return;
        Quests.Tell(Moved, used.Thing);
        game.Clock.Look();
    }

    internal void HasDied()
    {
        now = now with { SmithIsDone = IsUp(Smith) ? now.SmithIsDone : null };
        Quests.Tell(Died);
        game.Clock.Look();
    }

    /// <summary>The player says to her what they will do.</summary>
    internal string? Answers(QuestAnswer answer) => Quests.Answers(Quest!, answer, game.Clock.Now);

    internal int TakesPay()
    {
        int pays = now.Owes;
        now = now with { Owes = 0, Coins = now.Coins + pays };
        return pays;
    }

    /// <summary>
    /// Why the player doesn't lie down for so long just yet, or null. They have given their word, and it would be too late when they get up.
    /// It is said once, and whoever lies down again means it.
    /// </summary>
    internal string? WarnsOf(double until)
    {
        if (Quest is not { IsOpen: true, Answer: QuestAnswer.Yes } quest || quest.Until(Bakes) is not double bakes || bakes > until)
        {
            // Whoever rests for less after all is told again when it comes to it.
            now = now with { Warned = null };
            return null;
        }
        if (now.Warned == quest.Name) return null;
        now = now with { Warned = quest.Name };
        return $"She bakes at {FlourWords.Hour(bakes)}, and you have given her your word. Rest again if you mean to sleep past it.";
    }

    // What they feel.

    Felt? IFeelingRules.Feels(string who, Learned learned, Feelings feelings, double at) =>
        who == FlourMap.Baker && learned.Account is { What: Cleared, By: string by } ? new(by, "cleared the road", 1, Fades: Month) : null;
    Limits IFeelingRules.Limits(string who, string toward) => new(-10, 10);

    // For whoever works on it.

    public void Explain(Inspected of)
    {
        string who = game.NameOf(of.Who);
        if (who == FlourMap.Smith && now.SmithIsDone is double done) of.Add(About.Next, $"he is through with the tree at {of.Time(done)}");
        if (who == FlourMap.Baker) of.Add(About.Does, now.BakerAt);
        if (who == FlourMap.Smith) of.Add(About.Does, now.SmithAt);
    }
}
