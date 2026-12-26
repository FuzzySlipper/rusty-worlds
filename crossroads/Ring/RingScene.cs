using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Between;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace Crossroads.Ring;

/// <summary>
/// A room with one enemy in it, to find by trying how a blow should count in first person (docs/fighting.md, "The ring"). The panel beside
/// it changes every number while one plays. Nothing here is what Worlds will have: it is there to find the values, and to show whether the
/// curve is right.
/// </summary>
internal sealed class RingScene : IScene
{
    private const float HalfSize = 7, WallHeight = 3, Thickness = .5f;
    internal const string Looks = "the look at what counted", Foe = "fighter";
    private const ulong FoeKey = 1;

    private static readonly Color Floor = new(.42f, .38f, .32f, 1), Wall = new(.55f, .56f, .52f, 1), Post = new(.30f, .42f, .46f, 1);
    private static readonly Box Pillar = new(new(-3.5f, 1.25f, 1), new(.5f, 2.5f, .5f), Post);
    private static readonly Box[] Boxes =
    [
        new(new(0, -Thickness / 2, 0), new(2 * (HalfSize + Thickness), Thickness, 2 * (HalfSize + Thickness)), Floor),
        new(new(-HalfSize - Thickness / 2, WallHeight / 2, 0), new(Thickness, WallHeight, 2 * HalfSize), Wall),
        new(new(HalfSize + Thickness / 2, WallHeight / 2, 0), new(Thickness, WallHeight, 2 * HalfSize), Wall),
        new(new(0, WallHeight / 2, -HalfSize - Thickness / 2), new(2 * (HalfSize + Thickness), WallHeight, Thickness), Wall),
        new(new(0, WallHeight / 2, HalfSize + Thickness / 2), new(2 * (HalfSize + Thickness), WallHeight, Thickness), Wall),
        Pillar,
    ];

    private readonly BoxWorld world;
    private readonly RingStore store;
    private readonly Happenings happenings = new(kept: 40);
    private readonly CharacterObstacle[] solid = new CharacterObstacle[1];
    private WalkGrid? grid;
    private Vector3 looking = -Vector3.UnitZ, eyes;
    private float walked;
    private double played;
    private int saved, sounded;
    private bool flown, looks;

    internal RingScene(IEngineContext engine, PlayTime play)
    {
        world = new BoxWorld(engine, Boxes);
        store = new RingStore(engine);
        if (store.Last is JsonObject last) Values.Take(last);
        saved = Values.Revision;
        Wrong = store.WrongOnes.Count;
        Ground = new WalkGround(new Barriers(engine.Spatial, Session));
        Fight = new RingFight(Values, Ground.Barriers);
        Fight.Begin(new(0, 0, -2.5f), PlayerFeet);
        eyes = PlayerFeet + Vector3.UnitY * Mine.EyeHeight;
        play.Takes("your blow", () => Fight.YouDo != YourDoing.Ready);
        play.Holds(Looks, () => Looking);
        play.Holds("the sliders", () => AtSliders && Values.WaitsForSliders);
    }

    internal RingValues Values { get; } = new();
    internal RingFight Fight { get; }
    internal RingStore Store => store;

    /// <summary>Whether the world is held for a look at the last blow.</summary>
    internal bool Looking { get; set; }

    /// <summary>Whether the mouse is with the sliders now, and not in the game.</summary>
    internal bool AtSliders { get; set; }

    /// <summary>How many blows somebody has said were wrong.</summary>
    internal int Wrong { get; private set; }

    private PlayerTuning Mine => RingValues.Cameras[Values.Camera];
    public PlayerTuning Body(PlayerTuning usual) => Mine;
    public SpatialSession Session => world.Session;
    public WalkGround Ground { get; }
    public WalkGrid Grid => grid ??= world.Ways(new(-HalfSize, -1, -HalfSize), new(HalfSize, 3, HalfSize));
    public Vector3 PlayerFeet => new(0, 0, 3);
    public float PlayerYawDegrees => 0;
    public string Place => Scenes.Keys.Ring;

    /// <summary>He is as solid to you as you are to him, but for when he lies.</summary>
    public ReadOnlyMemory<CharacterObstacle> Obstacles
    {
        get
        {
            if (Fight.Does == Doing.Fallen) return default;
            Vector3 feet = Fight.Feet;
            solid[0] = new CharacterObstacle(FoeKey, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), feet - new Vector3(.22f, 0, .22f), feet + new Vector3(.22f, RingFight.Body.Height, .22f), true, Vector3.Zero, Vector3.Zero);
            return solid;
        }
    }

    public void Look(Vector3 forward) => looking = forward;
    public void SeenFrom(Vector3? eyes) => flown = eyes is not null;

    public void Step(float seconds, Vector3 playerFeet)
    {
        played += seconds;
        Vector3 was = Fight.Feet;
        eyes = playerFeet + Vector3.UnitY * Mine.EyeHeight;
        Fight.Step(seconds, playerFeet, eyes, looking);
        walked += Vector3.Distance(was, Fight.Feet);
        foreach (string what in Fight.Happened)
        {
            sounded++;
            events.Add(what);
            if (what is "commits") continue;
            bool yours = what.StartsWith("you ", StringComparison.Ordinal);
            happenings.Add(new Happening(0, played, what) { Who = yours ? Foe : "player", By = yours ? "player" : Foe, Hurts = what is "hit" or "you hit" });
            if (what is "hit" or "missed" && Values.Holds) looks = true;
        }
        // A blow may hit a moment before the hit point. The world is held when the weapon has come all the way.
        if (looks && Fight.Does != Doing.Strike) (looks, Looking) = (false, true);
        if (events.Count > 8) events.RemoveRange(0, events.Count - 8);
        // The sliders are kept once a second, and not with every little move of one.
        if ((int)played != (int)(played - seconds)) Keep();
    }

    private readonly List<string> events = [];

    private void Keep()
    {
        if (saved == Values.Revision) return;
        store.Last = Values.Write();
        saved = Values.Revision;
    }

    private static readonly PlayerKey Strikes = PlayerKey.LetGo(new Asked("strike"), new Asked("strike-hard"), after: .25);
    public IReadOnlyList<Key> Keys { get; } = [Key.Of(Scenes.Keys.Strike, Strikes), Key.Of(Scenes.Keys.WhatCounted, new Asked("what-counted")), Key.Of(Scenes.Keys.ThatWasWrong, new Asked("wrong"))];

    public void Offer(Actions actions)
    {
        actions.Add(Blow("strike", "Strikes from one side, and the next time from the other. It meets whoever is under the crosshair at the hit point.", hard: false));
        actions.Add(Blow("strike-hard", "Strikes from above, which takes longer and has him stagger.", hard: true));
        actions.Add(new("what-counted", "Holds the world and shows from above what counted in his last blow. Another 'what-counted' ends that.", _ => Looking = !Looking) { WhileHeld = true });
        actions.Add(new("wrong", "Says that his last blow was wrong: a hit that you had got away from, or a miss that should have hit. It is written down with all the values.", _ => Note()) { WhileHeld = true });

        PlayerAction Blow(string name, string says, bool hard) => new(name, says, _ => Fight.Strike(hard))
        {
            // To name him only turns your eyes to him. Whom it meets, the crosshair says.
            On = ActsOn.WhatIsSeen,
            Fits = thing => thing.Id == Foe,
            Takes = "your blow",
            Refuses = _ => Fight.YouDo == YourDoing.Ready ? null : new(RefusalKind.NotReady, "You are still at your last blow."),
        };
    }

    private void Note()
    {
        store.Note(new JsonObject { ["when"] = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), ["blow"] = RingPanel.Of(Fight.Last), ["values"] = Values.Write() });
        Wrong++;
    }

    public string Notice(Func<InputAction, string, string> key) => string.Concat(
        $"{(Values.Who == RingValues.Axe ? "A man with an axe" : "A man with a sword")}. He hit you {Times(Fight.Struck)} and missed {Times(Fight.Missed)}. You hit him {Times(Fight.YouStruck)}.",
        Fight.Last is { Came: not Came.UnderWay } last ? $"\n{Words.Of(last.Blow).Says}: {last.Says}" : "",
        Fight.YourCame is string yours ? $"\n{yours}" : "",
        $"\n{key(Scenes.Keys.Strike, " strikes, and from above when you hold it. ")}{key(Scenes.Keys.WhatCounted, Looking ? " goes on. " : " shows what counted. ")}{key(Scenes.Keys.ThatWasWrong, $" says that his blow was wrong ({Wrong} so far).")}");

    private static string Times(int many) => many == 1 ? "once" : $"{many} times";

    private (int, bool, bool, int, int, string) shown;
    private string panel = "";

    /// <summary>What the page shows of the ring. It is made anew only when something of it has changed.</summary>
    public string Panel
    {
        get
        {
            bool reach = Values.Yours.Shows && Fight.Reached(eyes, looking) is not null;
            (int, bool, bool, int, int, string) now = (sounded, Looking, reach, Values.Revision, Wrong, Looking ? $"{Fight.Last?.Moments.Count}" : "");
            if (now == shown && panel.Length > 0) return panel;
            shown = now;
            return panel = RingPanel.Write(this, reach, sounded, events).ToJsonString();
        }
    }

    public void About(List<Thing> things)
    {
        things.Add(new Thing(Foe, ThingKind.Someone, Fight.Feet, RingFight.Body));
        things.Add(new Thing("post", ThingKind.Something, Pillar.Centre with { Y = 0 }, new(.35f, Pillar.Size.Y)));
    }

    public void Describe(string id, List<Fact> facts)
    {
        if (id != Foe) return;
        string does = Fight.Does switch { Doing.Warning => "draws back", Doing.Hold => "has his arm back", Doing.Strike => "strikes", Doing.Recovery => "recovers", Doing.Staggered => "staggers", Doing.Fallen => "lies on the floor", _ => "threatens you" };
        facts.Add(new("does", does, does));
    }

    public void HappenedSince(long number, List<Happening> into) => happenings.Since(number, into);
    public long Happened => happenings.Count;
    public string Say(Happening known) => known.What switch
    {
        "draws back" => $"{known.By} draws back.",
        "hit" => $"{known.By} hits you.",
        "missed" => $"{known.By} misses you.",
        "you hit" => $"You hit {known.Who}.",
        _ => "You hit nobody.",
    };

    bool IScene.Strikes(string id) => id == Foe && Fight.UnderWay is not null;

    public JsonObject Observe() => new()
    {
        ["enemy"] = Values.Who, ["camera"] = Values.Camera, ["turns"] = Values.TurnsLike,
        ["does"] = $"{Fight.Does}", ["feet"] = new JsonArray(Fight.Feet.X, Fight.Feet.Y, Fight.Feet.Z), ["yaw"] = Fight.Yaw,
        ["struck"] = Fight.Struck, ["missed"] = Fight.Missed, ["youDo"] = $"{Fight.YouDo}", ["youStruck"] = Fight.YouStruck, ["yours"] = Fight.YourCame,
        ["last"] = Fight.Last?.Says, ["looking"] = Looking, ["wrong"] = Wrong,
    };

    public string Everything() => $"{Fight.Everything} {Looking} {Wrong} {Values.Write().ToJsonString()}";

    public void Publish()
    {
        ulong id = RingLook.Draw(world, Fight, 1, walked);
        if (!flown) id = RingLook.Hand(world, Fight, id, Mine.EyeHeight, Fight.YourWarning, Fight.YourRecovery);
        if (Looking && Fight.Last is { Moments: [.., var last] } blow) RingLook.Floor(world, blow, last, id);
        world.Publish();
    }

    public void Dispose()
    {
        Keep();
        store.Dispose();
        world.Dispose();
    }
}
