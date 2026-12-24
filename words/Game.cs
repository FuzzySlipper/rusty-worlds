using System.Reflection;
using System.Security.Cryptography;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine.Testing;
using RustyWorlds;
using RustyWorlds.Playing;

namespace Crossroads.Words;

/// <summary>Crossroads without a window, played by typed lines as fast as the machine goes. The world waits between them.</summary>
internal sealed class Game : IDisposable
{
    private const float Step = 1f / 60;

    private readonly EngineTestHost host = EngineTestHost.Create();
    private readonly Stage stage;
    private readonly Typist typist;

    internal Game(bool marks = false)
    {
        // The first scene is only somewhere to be until one is asked for.
        stage = host.Call(engine => new Stage(engine, new PlayerTuning(), SceneList.All[0].Name));
        stage.Play.Waits = true;
        typist = host.Call(_ => new Typist(stage, Header) { Marks = marks });
        stage.Typist = typist;
    }

    /// <summary>How long the world has gone on in all, in seconds of play.</summary>
    internal double Played { get; private set; }

    /// <summary>What every script begins with: what it was played on. The same script goes the same way only on the same.</summary>
    internal const string Heading = "# Crossroads in words.";
    internal static string Header { get; } = $"{Heading} Worlds {WorldsBuild.Version}, Engine {EngineVersion}, build {Build}.";

    /// <summary>The game so far as a script that plays it again.</summary>
    internal IReadOnlyList<string> Script => typist.Script;

    /// <summary>Ends the script with the world's mark, for whoever goes on from it.</summary>
    internal void Seal() => host.Call(_ => { typist.Seal(); return 0; });

    internal Answer Do(string line) => host.Call(_ => typist.Do(line, () =>
    {
        if (!stage.Step(Step)) return false;
        Played += Step;
        return true;
    }));

    public void Dispose()
    {
        host.Call(_ => { stage.Dispose(); return 0; });
        host.Dispose();
    }

    /// <summary>Two builds of the same version differ by this as soon as anything in them does.</summary>
    private static string Build => Convert.ToHexStringLower(SHA256.HashData([.. typeof(Stage).Module.ModuleVersionId.ToByteArray(), .. typeof(Typist).Module.ModuleVersionId.ToByteArray()]))[..8];
    private static string EngineVersion => typeof(Game).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(one => one.Key == "Engine").Value!;
}
