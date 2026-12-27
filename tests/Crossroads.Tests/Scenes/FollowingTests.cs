using System.Numerics;
using System.Text.Json.Nodes;
using Crossroads.Ring;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Input;
using RustyWorlds.Developing;
using RustyWorlds.Playing;
using static Crossroads.Tests.Scenes.Window;

namespace Crossroads.Tests.Scenes;

/// <summary>A developer follows anybody with the view, in the menu or by command, and nothing in the world goes otherwise for it.</summary>
public sealed class FollowingTests
{
    /// <summary>The same ten seconds twice, once with somebody followed, each in turn, and turned about and gone nearer meanwhile.</summary>
    [Theory]
    [InlineData("raid")]
    [InlineData("street")]
    [InlineData("night")]
    [InlineData("parish")]
    [InlineData("wagon")]
    [InlineData("ring")]
    public void The_world_goes_on_as_if_nobody_were_followed(string scene)
    {
        Assert.Equal(Lived(follows: false), Lived(follows: true));

        string Lived(bool follows)
        {
            string lived = "";
            Loaded.InTheWindow(scene, (product, window) =>
            {
                Stage stage = product.Stage;
                stage.Play.Waits = false;
                for (int i = 0; i < 20; i++)
                {
                    if (follows)
                    {
                        (ulong, string Name)[] all = [.. stage.Scene.Followed!.Everybody];
                        if (all.Length > 0) stage.Following!.Follow(all[i % all.Length].Name);
                        window.Send(Mouse(40, 10));
                    }
                    else window.Send();
                    window.Update(29);
                    lived += $"{All(stage)}\n";
                }
                Assert.Equal(follows, stage.Following!.IsOn);
                stage.Following.LetGo();
                lived += $"{All(stage)}\n{stage.Scene.Written()}\n";
            });
            return lived;
        }
    }

    [Fact]
    public void In_a_raid_whoever_fights_is_seen_from_behind_and_heard_of_as_they_decide() => Loaded.InTheWindow("raid", (product, window) =>
    {
        Stage stage = product.Stage;
        Following following = stage.Following!;
        stage.Play.Waits = false;
        window.Update(5);
        Assert.Null(following.Follow("raider-1"));
        Assert.Equal(["ways"], product.Overlays.On);
        Vector3 you = stage.Player.Feet;
        for (int i = 0; i < 20; i++)
        {
            window.Update(30);
            if (stage.Scene.Followed!.Of(Of("raider-1")) is not { Feet: Vector3 feet, State: null } now) break;
            Assert.InRange(Vector3.Distance(feet, stage.View.Eyes), .5f, 8);
            Assert.Equal(following.Says, stage.Notice);
        }
        Assert.Contains(following.Told, line => line.Contains("go after ") && line.Contains(", because "));
        Assert.Equal(you, stage.Player.Feet);
        Assert.Contains("The mouse turns round them", stage.KeysHelp.Keys);
        // The wheel goes nearer, and the key for the view brings it back.
        float far = stage.View.Far;
        window.Send(Edge(Keys.FlyFaster.Key, InputEdge.Pressed));
        Assert.InRange(stage.View.Far, 1.5f, far - .5f);
        window.Tap(Keys.Fly.Key.Keyboard);
        window.Update(1);
        Assert.Equal((false, false), (following.IsOn, stage.View.IsUp));
        Assert.Empty(product.Overlays.On);
        Assert.DoesNotContain("You follow", stage.Notice);

        ulong Of(string name) => stage.Scene.Followed!.Find(name)!.Value;
    });

    [Fact]
    public void In_the_ring_a_fighter_is_followed_who_is_in_no_roster() => Loaded.InTheWindow("ring", (product, window) =>
    {
        Stage stage = product.Stage;
        Following following = stage.Following!;
        stage.Play.Waits = false;
        Assert.Null(following.Follow("ahead"));
        Assert.Equal("fighter", following.Name);
        for (int i = 0; i < 60 && following.Told.Count < 3; i++) window.Update(15);
        Assert.Contains(following.Told, line => line.Contains("strike: "));
        Assert.InRange(Vector3.Distance(((RingScene)stage.Scene).Fight.Foes[0].Feet, stage.View.Eyes), .5f, 8);
        // The next scene begins with the player's own eyes, and has nobody else followed.
        window.Start("village");
        Assert.Equal((false, false), (following.IsOn, stage.View.IsUp));
        Assert.Empty(product.Overlays.On);
        Assert.Null(stage.Scene.Minds!.Followed);
    });

    [Theory]
    [InlineData("raid")]
    [InlineData("street")]
    [InlineData("village")]
    [InlineData("parish")]
    [InlineData("wagon")]
    [InlineData("ring")]
    public void Whoever_you_look_at_is_ahead_also_while_the_world_waits(string scene) => Loaded.InTheWindow(scene, (product, window) =>
    {
        Stage stage = product.Stage;
        window.Update(5);
        IFollowed all = stage.Scene.Followed!;
        double played = stage.Played;
        // Whoever has nobody else near the line to them, and is near enough to be asked for.
        (ulong Who, Vector3 To)[] near = [.. all.Everybody.Select(one => (one.Who, To: all.Of(one.Who).Feet - stage.Player.Feet)).Where(one => one.To is Vector3 to && to.Length() is > .5f and < 50).Select(one => (one.Who, one.To!.Value with { Y = 0 }))];
        (ulong Who, Vector3 To)[] alone = [.. near.Where(one => near.All(other => other.Who == one.Who || Along(one.To, other.To) < .999f))];
        Assert.NotEmpty(alone);
        foreach ((ulong who, Vector3 to) in alone)
        {
            foreach (Vector3 way in (Vector3[])[-to, to])
            {
                stage.Player.LookAt(stage.Player.Eyes + way);
                window.Send();
                if (way == to) Assert.Equal(who, all.Find("ahead"));
                else Assert.NotEqual(who, all.Find("ahead"));
            }
        }
        Assert.Equal(played, stage.Played);

        static float Along(Vector3 one, Vector3 other) => Vector3.Dot(Vector3.Normalize(one), Vector3.Normalize(other));
    });

    [Fact]
    public void Where_there_is_nobody_it_says_so() => Loaded.InTheWindow("room", (product, _) =>
        Assert.Equal("There is nobody here to follow.", product.Stage.Following!.Follow("nearest")));

    private static ProductInputEvent Mouse(float x, float y) => new() { Kind = InputEventKind.PointerDelta, X = x, Y = y };
}
