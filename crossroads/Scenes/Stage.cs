using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Player;
using Rusty.Engine;
using Rusty.Engine.Input;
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

    internal Stage(IEngineContext engine, PlayerTuning tuning, string first)
    {
        this.engine = engine;
        this.tuning = tuning;
        (Name, Scene, Player, Play) = Make(first, waits: false);
    }

    internal string Name { get; private set; }
    internal IScene Scene { get; private set; }
    internal PlayerBody Player { get; private set; }

    /// <summary>Whether time passes here now, and because of what. Whether the world waits stays chosen from scene to scene.</summary>
    internal PlayTime Play { get; private set; }

    /// <summary>Whether the player has paused. Time can still be let pass by hand.</summary>
    internal bool Paused { get; set; }

    /// <summary>Leaves the scene now playing and starts this one as it always starts.</summary>
    internal void Start(string name)
    {
        // Asked first, so a wrong name leaves the scene now playing alone.
        if (!SceneList.Has(name)) throw Unknown(name);
        Dispose();
        (held, Paused) = (default, false);
        (Name, Scene, Player, Play) = Make(name, Play.Waits);
    }

    /// <summary>Starts the scene now playing again.</summary>
    internal void Reset() => Start(Name);

    /// <summary>What the player holds down now, and where they look. Given at every update, whether or not the world goes on.</summary>
    internal void Hold(FpsInputFrame frame)
    {
        held = frame;
        Scene.Look(Player.Forward);
    }

    /// <summary>One step of the player's body and then the rest of the scene, if the world goes on. Returns whether it did.</summary>
    internal bool Step(float seconds)
    {
        if (!Play.Goes) return false;
        Scene.Look(Player.Forward);
        Player.Step(Scene.Held ? default : held, seconds, Scene.Obstacles);
        Scene.Step(seconds, Player.Feet);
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

    private (string, IScene, PlayerBody, PlayTime) Make(string name, bool waits)
    {
        PlayTime play = new() { Waits = waits };
        IScene scene = (Array.Find(SceneList.All, entry => entry.Name == name).Make ?? throw Unknown(name))(engine, play);
        PlayerBody player = new(engine, scene.Session, tuning);
        player.Place(scene.PlayerFeet, scene.PlayerYawDegrees);
        play.Holds("the pause key", () => Paused, alsoByHand: false);
        play.Takes("walking", () => player.Moving || !scene.Held && held.Movement != Vector2.Zero, canAct: true);
        play.Takes("a jump or a fall", () => !player.Grounded, canAct: true);
        return (name, scene, player, play);
    }

    private static ArgumentException Unknown(string name) =>
        new($"There is no scene '{name}'. The scenes are {string.Join(", ", SceneList.All.Select(scene => scene.Name))}.", nameof(name));
}
