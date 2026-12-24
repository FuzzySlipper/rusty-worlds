using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Player;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Playing;
using RustyWorlds.Time;

namespace Crossroads.Scenes;

/// <summary>
/// The scene now playing, the player in it, and whether its world goes on. The window, a program without one and the tests all
/// start scenes and let their time pass here.
/// </summary>
internal sealed class Stage : IDisposable
{
    private readonly IEngineContext engine;
    private readonly PlayerTuning tuning;
    private FpsInputFrame held;

    // A way the player was asked to hold, and for how much longer.
    private (Vector2 Way, double Left)? holding;

    internal Stage(IEngineContext engine, PlayerTuning tuning, string first)
    {
        this.engine = engine;
        this.tuning = tuning;
        (Name, Scene, Player, Play, Sight, Actions, Keys) = Make(first, waits: false);
    }

    internal string Name { get; private set; }
    internal IScene Scene { get; private set; }
    internal PlayerBody Player { get; private set; }

    /// <summary>Whether time passes here now, and because of what. Whether the world waits stays chosen from scene to scene.</summary>
    internal PlayTime Play { get; private set; }

    /// <summary>What the player can see and hear. It looks only when something is asked for by name, or someone reads.</summary>
    internal Sight Sight { get; private set; }

    /// <summary>Everything the player can do here, and the keys that ask for it.</summary>
    internal Actions Actions { get; private set; }
    internal Key[] Keys { get; private set; }

    /// <summary>Why what was last asked for wasn't done, or null if it was.</summary>
    internal Refusal? Refused { get; private set; }

    /// <summary>How long the world has gone on since the scene began, in seconds of play.</summary>
    internal double Played { get; private set; }

    /// <summary>Whether the player has paused. Time can still be let pass by hand.</summary>
    internal bool Paused { get; set; }

    /// <summary>Leaves the scene now playing and starts this one as it always starts.</summary>
    internal void Start(string name)
    {
        // Asked first, so a wrong name leaves the scene now playing alone.
        if (!SceneList.Has(name)) throw Unknown(name);
        Dispose();
        (held, holding, Paused, Played) = (default, null, false, 0);
        (Name, Scene, Player, Play, Sight, Actions, Keys) = Make(name, Play.Waits);
    }

    /// <summary>Starts the scene now playing again.</summary>
    internal void Reset() => Start(Name);

    /// <summary>The one way for the player to do anything, whether a key, a typed word or a test asks.</summary>
    internal Refusal? Ask(Asked asked)
    {
        if (asked.To is not null) Sight.Look(Player.Eyes, Played);
        return Refused = Actions.Ask(asked);
    }

    /// <summary>What the player holds down now, and where they look. Given at every update, whether or not the world goes on.</summary>
    internal void Hold(FpsInputFrame frame)
    {
        held = frame;
        if (frame.Movement != Vector2.Zero) holding = null;
        Scene.Look(Player.Forward);
    }

    /// <summary>One step of the player's body and then the rest of the scene, if the world goes on. Returns whether it did.</summary>
    internal bool Step(float seconds)
    {
        if (!Play.Goes) return false;
        Scene.Look(Player.Forward);
        if (Scene.Held is not null) holding = null;
        Player.Step(Scene.Held is not null ? default : holding is { Way: Vector2 way } ? held with { Movement = way } : held, seconds, Scene.Obstacles);
        Scene.Step(seconds, Player.Feet);
        Played += seconds;
        if (holding is { } on) holding = on.Left - seconds < seconds * .001 ? null : on with { Left = on.Left - seconds };
        Play.Passed(seconds);
        return true;
    }

    internal bool Step(FpsInputFrame frame, float seconds)
    {
        Hold(frame);
        return Step(seconds);
    }

    /// <summary>Lets time pass by hand until the player can begin something else, or until something has happened. False when something keeps it from passing.</summary>
    internal bool LetPassUntilReady(double atMost) => Play.LetPass(atMost, () => Play.BusyWith is null);
    internal bool LetPassUntilNews(double atMost)
    {
        long before = Scene.Happened;
        return Play.LetPass(atMost, () => Scene.Happened != before);
    }

    /// <summary>Whether the world runs, waits or is held, and by what, in a few words.</summary>
    internal string TimeInWords => Play switch
    {
        { HeldBy: string by } => $"The world is held by {by}.",
        { ByHand: true } => "Time passes by hand.",
        { Waits: false } => "The world runs.",
        { TakenBy: string by } => $"The world waits, but for {by}.",
        _ => "The world waits for you.",
    };

    /// <summary>The same for a tool.</summary>
    internal JsonObject TimeFacts() => new()
    {
        ["says"] = TimeInWords,
        ["goes"] = Play.Goes,
        ["waits"] = Play.Waits,
        ["heldBy"] = Play.HeldBy,
        ["takenBy"] = Play.TakenBy,
        ["busyWith"] = Play.BusyWith,
        ["byHand"] = Play.ByHand,
    };

    public void Dispose()
    {
        Player.Dispose();
        Scene.Dispose();
    }

    private (string, IScene, PlayerBody, PlayTime, Sight, Actions, Key[]) Make(string name, bool waits)
    {
        PlayTime play = new() { Waits = waits };
        IScene scene = (Array.Find(SceneList.All, entry => entry.Name == name).Make ?? throw Unknown(name))(engine, play);
        PlayerBody player = new(engine, scene.Session, tuning);
        player.Place(scene.PlayerFeet, scene.PlayerYawDegrees);
        play.Holds("the pause key", () => Paused, alsoByHand: false);
        play.Takes("walking", () => player.Moving || holding is not null || scene.Held is null && held.Movement != Vector2.Zero, canAct: true);
        play.Takes("a jump or a fall", () => player.InTheAir, canAct: true);
        Sight sight = new(scene, scene.Ground);
        Actions actions = new(sight, player.LookAt);
        scene.Offer(actions);
        foreach (PlayerAction action in Everywhere()) actions.Add(action);
        return (name, scene, player, play, sight, actions, [.. Scenes.Keys.Everywhere, .. scene.Keys]);
    }

    /// <summary>What the player can do in every scene.</summary>
    private IEnumerable<PlayerAction> Everywhere() =>
    [
        new("hold", "Walks that way for so long, as with the key held down.", asked => holding = (Ways[asked.To!], asked.Much!.Value))
        {
            On = ActsOn.AChoice, NeedsOne = true, Choices = () => Ways.Keys, Much = new("seconds", 0, Longest), NeedsMuch = true,
            Takes = "walking", Refuses = _ => CantMove,
        },
        new("jump", "Jumps.", _ => Player.Jump())
        {
            Takes = "a jump or a fall",
            Refuses = _ => CantMove ?? (!Player.InTheAir ? null : new(RefusalKind.NotReady, "You are in the air.")),
        },
        new("turn", "Turns the view, to the right unless you say otherwise.", asked =>
        {
            double by = asked.Much!.Value;
            (double yaw, double pitch) = asked.To switch { "left" => (-by, 0), "up" => (0, by), "down" => (0, -by), _ => (by, 0d) };
            Player.LookBy(yaw, pitch);
        }) { On = ActsOn.AChoice, Choices = () => ["left", "right", "up", "down"], Much = new("degrees", -360, 360), NeedsMuch = true },
        new("wait", "Lets time pass: so many seconds, one step, until you can act again, or until something happens.", Wait)
        {
            On = ActsOn.AChoice, Choices = () => ["step", "ready", "news"], Much = new("seconds", 0, 600), Takes = "time by hand",
            Refuses = asked => asked is { To: null, Much: null } ? new(RefusalKind.NoSuchCommand, "Say how many seconds, or until when.") { Meant = ["wait 0.5", "wait ready", "wait news", "wait step"] }
                : Play.HeldFast is string by ? new(RefusalKind.QuestionWaiting, $"The world is held by {by}.") : null,
        },
        new("world", "Has the world wait for you, or run by itself.", asked => Play.Waits = asked.To is string to ? to == "waits" : !Play.Waits)
        {
            On = ActsOn.AChoice, Choices = () => ["waits", "runs"],
        },
        new("pause", "Pauses the world, or lets it go on.", _ =>
        {
            // Pausing also ends what was let pass by hand.
            Paused = !Paused || Play.ByHand;
            Play.Stop();
        }),
        new("start", "Leaves this scene and begins another.", asked => Start(asked.To!))
        {
            On = ActsOn.AChoice, NeedsOne = true, Choices = () => SceneList.All.Select(scene => scene.Name),
        },
        new("restart", "Begins this scene again.", _ => Reset()),
    ];

    private static readonly Dictionary<string, Vector2> Ways = new()
    {
        ["forward"] = new(0, 1), ["back"] = new(0, -1), ["left"] = new(-1, 0), ["right"] = new(1, 0),
    };

    /// <summary>How long anything asked for goes on at most when nobody has said how long.</summary>
    private const double Longest = 30;

    private Refusal? CantMove => Scene.Held is string why ? new(RefusalKind.AgainstTheRules, why) : null;

    private void Wait(Asked asked)
    {
        double atMost = asked.Much ?? Longest;
        if (asked.To == "step") Play.LetPass(0);
        else if (asked.To == "ready") LetPassUntilReady(atMost);
        else if (asked.To == "news") LetPassUntilNews(atMost);
        else Play.LetPass(atMost);
    }

    private static ArgumentException Unknown(string name) =>
        new($"There is no scene '{name}'. The scenes are {string.Join(", ", SceneList.All.Select(scene => scene.Name))}.", nameof(name));
}
