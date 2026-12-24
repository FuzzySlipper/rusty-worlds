using Crossroads.Player;
using Rusty.Engine;

namespace Crossroads.Scenes;

/// <summary>The scene now playing and the player in it. The game and the tests both start and reset scenes here.</summary>
internal sealed class Stage : IDisposable
{
    private readonly IEngineContext engine;
    private readonly PlayerTuning tuning;

    internal Stage(IEngineContext engine, PlayerTuning tuning, string first)
    {
        this.engine = engine;
        this.tuning = tuning;
        (Name, Scene, Player) = Make(first);
    }

    internal string Name { get; private set; }
    internal IScene Scene { get; private set; }
    internal PlayerBody Player { get; private set; }

    /// <summary>Leaves the scene now playing and starts this one as it always starts.</summary>
    internal void Start(string name)
    {
        // Asked first, so a wrong name leaves the scene now playing alone.
        if (!SceneList.Has(name)) throw Unknown(name);
        Dispose();
        (Name, Scene, Player) = Make(name);
    }

    /// <summary>Starts the scene now playing again.</summary>
    internal void Reset() => Start(Name);

    /// <summary>One admitted step: the player's body, then the rest of the scene.</summary>
    internal void Step(Rusty.Engine.Input.FpsInputFrame frame, float seconds)
    {
        Scene.Look(Player.Forward);
        Player.Step(Scene.Held ? default : frame, seconds, Scene.Obstacles);
        Scene.Step(seconds, Player.Feet);
    }

    public void Dispose()
    {
        Player.Dispose();
        Scene.Dispose();
    }

    private (string, IScene, PlayerBody) Make(string name)
    {
        IScene scene = (Array.Find(SceneList.All, entry => entry.Name == name).Make ?? throw Unknown(name))(engine);
        PlayerBody player = new(engine, scene.Session, tuning);
        player.Place(scene.PlayerFeet, scene.PlayerYawDegrees);
        return (name, scene, player);
    }

    private static ArgumentException Unknown(string name) =>
        new($"There is no scene '{name}'. The scenes are {string.Join(", ", SceneList.All.Select(scene => scene.Name))}.", nameof(name));
}
