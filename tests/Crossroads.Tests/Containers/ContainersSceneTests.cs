using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Player;
using Crossroads.Scenes;
using Rusty.Engine.Input;
using Rusty.Engine.Testing;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Containers;

public sealed class ContainersSceneTests
{
    private const float Step = 1f / 60;

    [Theory]
    [InlineData(-27, "chest", "Moved 4.")]
    [InlineData(27, "corpse", "Moved 9 of 11 things. The rest is too heavy.")]
    public void Walking_up_to_a_container_lets_the_player_take_from_it(double turn, string expected, string outcome)
    {
        using EngineTestHost host = EngineTestHost.Create();
        host.Call(engine =>
        {
            using Stage stage = new(engine, new PlayerTuning(), "containers");
            Assert.Equal(RefusalKind.TooFar, stage.Ask(new("take"))!.Kind);
            Assert.Equal("", Fact(stage, "outcome"));

            stage.Player.LookBy(turn, 0);
            FpsInputFrame forward = new(new Vector2(0, 1), false, false, false, false, false, false, Vector2.Zero, Vector2.Zero);
            for (int i = 0; i < 180 && Fact(stage, "near") is null; i++) stage.Step(forward, Step);
            Assert.Equal(expected, Fact(stage, "near"));

            Assert.Null(stage.Ask(new("take")));
            stage.Scene.Publish();
            Assert.Equal(outcome, Fact(stage, "outcome"));
            Assert.DoesNotContain(outcome, stage.Notice);
            List<RustyWorlds.Playing.Happening> news = [];
            stage.Scene.HappenedSince(0, news);
            Assert.NotEmpty(news);

            stage.Reset();
            Assert.Equal("", Fact(stage, "outcome"));
        });
    }

    private static string? Fact(Stage stage, string name) => (string?)((JsonObject)stage.Scene.Observe()!)[name];
}
