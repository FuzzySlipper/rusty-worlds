using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine.Testing;
using RustyWorlds.Playing;

namespace Crossroads.Words;

/// <summary>Crossroads without a window, played by typed lines as fast as the machine goes. The world waits between them.</summary>
internal sealed class Game : IDisposable
{
    private const float Step = 1f / 60;

    /// <summary>One second of play, in which nobody gets far enough to be where nothing has loaded.</summary>
    private const int StepsAtOnce = 60;

    private readonly EngineTestHost host = EngineTestHost.Create();
    private readonly Stage stage;
    private readonly Typist typist;

    internal Game(bool marks = false)
    {
        // The first scene is only somewhere to be until one is asked for.
        stage = host.Call(engine => new Stage(engine, new PlayerTuning(), SceneList.All[0].Name));
        stage.Play.Waits = true;
        typist = host.Call(_ => new Typist(stage, Heading.Now.Line) { Marks = marks });
        stage.Typist = typist;
    }

    /// <summary>How long the world has gone on in all, in seconds of play.</summary>
    internal double Played { get; private set; }

    /// <summary>The game so far as a script that plays it again.</summary>
    internal IReadOnlyList<string> Script => typist.Script;

    /// <summary>For a test: the scene now playing, and everything there is to the world.</summary>
    internal Stage Stage => stage;
    internal string Everything() => host.Call(_ => ((ITypedGame)stage).Everything());

    /// <summary>Ends the script with the world's mark, for whoever goes on from it.</summary>
    internal void Seal() => host.Call(_ => { typist.Seal(); return 0; });

    /// <summary>Does what a line asks. What loads as they go comes on only between two calls of the Engine, so a long walk is made in several.</summary>
    internal Answer Do(string line)
    {
        bool goes = host.Call(_ =>
        {
            typist.Begin(line);
            return typist.UnderWay;
        });
        while (goes)
        {
            (goes, bool loads) = host.Call(_ =>
            {
                typist.Go(StepsAtOnce, One);
                return (typist.UnderWay, stage.Scene.Loads);
            });
            if (loads) Thread.Sleep(1);
        }
        return host.Call(_ => typist.Answer());
    }

    private bool One()
    {
        if (!stage.Step(Step)) return false;
        Played += Step;
        return true;
    }

    public void Dispose()
    {
        host.Call(_ => { stage.Dispose(); return 0; });
        host.Dispose();
    }
}
