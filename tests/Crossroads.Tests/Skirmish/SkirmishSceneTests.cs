using System.Numerics;
using Crossroads.Skirmish;
using Crossroads.Scenes;
using Crossroads.Tests.Scenes;

namespace Crossroads.Tests.Skirmish;

/// <summary>The skirmish as it is played, from walking in to a save.</summary>
public sealed class SkirmishSceneTests
{
    /// <summary>You walk in, and they become people about you. Your blow meets one of the red, and he is the one who has borne it.</summary>
    [Fact]
    public void You_walk_in_and_strike() => Loaded.Play("skirmish", stage =>
    {
        Crossroads.Skirmish.Skirmish battle = ((SkirmishScene)stage.Scene).Battle;
        Assert.DoesNotContain(battle.All, one => one.IsNear);
        One red = battle.All.First(one => one.Of.Side == "red");
        Vector2 at = battle.FeetOf(red);
        stage.Player.Place(new(at.X, 0, at.Y + 1.4f), 0);
        stage.Player.LookAt(new(at.X, 1.2f, at.Y));
        stage.Step(default, 1f / 60);
        stage.Scene.Publish();
        Assert.True(red.IsNear);
        double before = battle.People.Of(red).Health;
        Assert.Null(stage.Ask(new("strike")));
        for (int i = 0; i < 60; i++)
        {
            Vector2 now = battle.FeetOf(red);
            stage.Player.LookAt(new(now.X, 1.2f, now.Y));
            stage.Step(default, 1f / 60);
            stage.Scene.Publish();
        }
        Assert.True(!red.Stands || battle.People.Of(red).Health < before);
    });

    /// <summary>The scene made again from its save has the same battle, and a minute that passes at once leaves everybody one of three.</summary>
    [Fact]
    public void A_save_has_the_same_battle() => Loaded.Play("skirmish", stage =>
    {
        for (int i = 0; i < 1500; i++) stage.Step(default, 1f / 60);
        string written = stage.Scene.Written()!;
        Assert.Null(stage.Ask(new("reload")));
        Assert.Equal(written, stage.Scene.Written());
        Assert.Null(stage.Ask(new("rest")));
        Crossroads.Skirmish.Skirmish battle = ((SkirmishScene)stage.Scene).Battle;
        Assert.Equal(battle.All.Count, battle.All.Count(one => one.Stands) + battle.Companies.Sum(one => one.Fallen.Count));
    });
}
