using System.Diagnostics;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Testing;

namespace Crossroads.Tests.Scenes;

/// <summary>
/// Plays a scene once it has loaded. What a scene loads is solid ground only in a later call of the Engine, so the wait takes several
/// calls, and the play is one more. A scene that is begun again meanwhile has to be waited for anew.
/// </summary>
internal static class Loaded
{
    /// <summary>The Engine with the game's own files, for a test in which a scene is drawn.</summary>
    /// <param name="saves">The folder in which it saves, if it does.</param>
    internal static EngineTestHost Host(string? saves = null) => EngineTestHost.Create(new() { Content = Files.Value, PersistenceRoot = saves });

    private static readonly Lazy<Dictionary<string, ReadOnlyMemory<byte>>> Files = new(() =>
    {
        string content = Path.Combine(AppContext.BaseDirectory, "content");
        return Directory.EnumerateFiles(content, "*", SearchOption.AllDirectories)
            .ToDictionary(file => Path.GetRelativePath(content, file).Replace('\\', '/'), file => (ReadOnlyMemory<byte>)File.ReadAllBytes(file));
    });

    /// <param name="scene">Where it begins.</param>
    /// <param name="play">What is played there.</param>
    /// <param name="goes">Sets the player down where the play is to begin, if that is somewhere else in the scene. What is there loads first.</param>
    internal static void Play(string scene, Action<Stage> play, Action<Stage>? goes = null)
    {
        using EngineTestHost host = Host();
        Stage stage = Begin(host, scene);
        if (goes is not null)
        {
            host.Call(_ => goes(stage));
            Wait(host, () => stage);
        }
        host.Call(_ =>
        {
            using (stage) play(stage);
        });
    }

    internal static Stage Begin(EngineTestHost host, string scene)
    {
        Stage stage = host.Call(engine => new Stage(engine, new PlayerTuning(), scene));
        Wait(host, () => stage);
        return stage;
    }

    /// <param name="scene">Where it begins.</param>
    /// <param name="play">What is played there.</param>
    /// <param name="drawn">What the Engine says of how much it has drawn, for a test that chooses it.</param>
    internal static void InTheWindow(string scene, Action<CrossroadsProduct, Window> play, Func<ResourcePreparationReadout>? drawn = null)
    {
        using EngineTestHost host = Host();
        (CrossroadsProduct product, Window window) = Open(host, scene, drawn);
        host.Call(_ =>
        {
            window.GoOn();
            using (product) play(product, window);
        });
    }

    /// <summary>A window with a scene in it that waits for the player.</summary>
    internal static (CrossroadsProduct, Window) Open(EngineTestHost host, string scene, Func<ResourcePreparationReadout>? drawn = null)
    {
        (CrossroadsProduct Product, Window Window) open = host.Call(engine =>
        {
            CrossroadsProduct product = new(engine, drawn);
            Window window = new(engine, product, atOnce: 1);
            product.Start();
            product.Stage.Play.Waits = true;
            product.Stage.Start(scene);
            // From here on the Engine knows whether the world goes on.
            window.Send();
            product.Stage.Start(scene);
            // A window draws a scene from its first moment on, and an island then waits until all of it is drawn.
            product.Stage.Scene.Publish();
            return (product, window);
        });
        Wait(host, () => open.Product.Stage);
        return open;
    }

    /// <summary>Goes on with the updates of a window until the loading screen has gone, if there is one, in as many calls of the Engine as that takes.</summary>
    internal static void Arrive(EngineTestHost host, CrossroadsProduct product, Window window)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (product.Stage.Loading!.IsOpen)
        {
            Assert.True(waited.Elapsed < TimeSpan.FromMinutes(2), "It never loaded.");
            host.Call(_ =>
            {
                window.GoOn();
                window.Send();
            });
        }
    }

    /// <summary>Gives the scene now playing as many calls as it needs, in which no time passes. How long that takes is up to the machine.</summary>
    internal static void Wait(EngineTestHost host, Func<Stage> playing)
    {
        Stopwatch waited = Stopwatch.StartNew();
        while (host.Call(_ => Goes(playing())))
        {
            Assert.True(waited.Elapsed < TimeSpan.FromMinutes(2), "It never loaded.");
            Thread.Sleep(1);
        }

        static bool Goes(Stage stage)
        {
            if (!stage.Scene.Loads) return false;
            stage.Meanwhile();
            return stage.Scene.Loads;
        }
    }
}
