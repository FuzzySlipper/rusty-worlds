using System.Numerics;
using Crossroads.Parish;
using Crossroads.Scenes;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Parish;

/// <summary>What the player finds when they come back to a place of the parish, over the real Engine and with the words they play in.</summary>
public sealed class ComingBackTests
{
    /// <summary>
    /// They open the closet in the ruin, take the hammer and leave. A week passes, and they save and load. The closet stands open and
    /// is empty, and the hammer they put down in the hall the next time lies there a week after that, to the last digit.
    /// </summary>
    [Fact]
    public void A_week_later_the_ruin_is_as_you_left_it_also_from_a_saved_game() => TripsTests.Play((stage, scene) =>
    {
        TakeTheHammer(stage, scene());
        Away(stage, scene(), "week", save: true);
        Arrive(stage, "visit ruin");
        Before(stage, scene(), ParishMap.ClosetAt, new(-1.2f, 0, 0));
        Assert.Equal((false, 1), (Shut(stage), Carried(scene())));
        Assert.Empty(Hammers(stage));

        stage.Player.Place(stage.Player.Feet, 180, onFloor: true);
        Do(stage, "put-down");
        Pass(stage, 60);
        Spot lies = Lies(scene(), "hammer#1");
        Assert.Equal((ParishMap.Ruin, 0), (lies.Place, MathF.Round(lies.Feet.Y, 2)));
        Away(stage, scene(), "week", save: true);
        Arrive(stage, "visit ruin");
        Assert.Equal(lies, Lies(scene(), "hammer#1"));
        Assert.Single(Hammers(stage));
    });

    /// <summary>After a month the ruin begins anew. Its hammer is there again, and the one they carry is another.</summary>
    [Fact]
    public void A_month_later_the_ruin_is_as_it_was_at_first_and_you_have_a_second_hammer() => TripsTests.Play((stage, scene) =>
    {
        TakeTheHammer(stage, scene());
        Away(stage, scene(), "month", save: true);
        Arrive(stage, "visit ruin");
        Before(stage, scene(), ParishMap.ClosetAt, new(-1.2f, 0, 0));
        Assert.True(Shut(stage));
        // A shut door hides what is behind it.
        Assert.Empty(Hammers(stage));
        Do(stage, "put-down");
        Do(stage, "open closet-door");
        Pass(stage, 90);
        stage.Player.Place(scene().Roster.InScene(ParishMap.Ruin, ParishMap.HammerAt.Feet) + new Vector3(0, 0, .5f), 0, onFloor: true);
        Pass(stage, 2);
        Do(stage, $"take {Assert.Single(Hammers(stage), one => one.Id == "hammer").Name}");
        Pass(stage, 2);
        // It is that one they have now, and the first lies where they put it down.
        Assert.Equal((1, ParishMap.Ruin, null), (Carried(scene()), Lies(scene(), "hammer#1").Place, scene().Things.WhereIs("hammer")));
    });

    /// <summary>
    /// They come back after a week, put the hammer down and stay for months. Being there is no absence, however often they save and
    /// load meanwhile. Only once they have been away for a month does the ruin begin anew.
    /// </summary>
    [Fact]
    public void However_long_you_stay_in_the_ruin_a_reload_changes_nothing_there() => TripsTests.Play((stage, scene) =>
    {
        TakeTheHammer(stage, scene());
        Away(stage, scene(), "week", save: false);
        Arrive(stage, "visit ruin");
        Do(stage, "put-down");
        Pass(stage, 60);
        Spot lies = Lies(scene(), "hammer#1");
        for (int month = 0; month < 2; month++)
        {
            Do(stage, "rest month");
            Pass(stage, 2);
            stage.Reload();
            TripsTests.Wait(stage);
            Before(stage, scene(), ParishMap.ClosetAt, new(-1.2f, 0, 0));
            Assert.Equal((false, 0, lies, null), (Shut(stage), Carried(scene()), Lies(scene(), "hammer#1"), scene().Things.WhereIs("hammer")));
        }
        Away(stage, scene(), "month", save: true);
        Arrive(stage, "visit ruin");
        Before(stage, scene(), ParishMap.ClosetAt, new(-1.2f, 0, 0));
        Assert.Equal((true, null), (Shut(stage), scene().Things.WhereIs("hammer#1")));
    });

    /// <summary>
    /// They only open the closet, and save as soon as they are out, while the ruin and all in it is still there behind the door. The
    /// month is counted from when they left all the same, and not from when they next come.
    /// </summary>
    [Fact]
    public void A_save_made_on_the_doorstep_says_when_you_left() => TripsTests.Play((stage, scene) =>
    {
        Pass(stage, 5);
        Arrive(stage, "visit ruin");
        Before(stage, scene(), ParishMap.ClosetAt, new(-1.2f, 0, 0));
        Do(stage, "open closet-door");
        Pass(stage, 90);
        Before(stage, scene(), ParishMap.WayOut.At with { Feet = ParishMap.WayOut.At.Feet + Vector3.UnitY }, new(1, 0, 0));
        Arrive(stage, "go-out way-out");
        Assert.True(scene().Things.TryGet(ParishMap.ClosetDoor, out Actor? _));
        stage.Reload();
        TripsTests.Wait(stage);
        Do(stage, "rest month");
        Pass(stage, 2);
        Arrive(stage, "visit ruin");
        Before(stage, scene(), ParishMap.ClosetAt, new(-1.2f, 0, 0));
        Assert.True(Shut(stage));
    });

    /// <summary>
    /// A hammer lies in one square of the heath and another in the next. They rest for a week by the second, and are away for no more
    /// than a moment. The first square has begun anew by then, and the second is as they left it.
    /// </summary>
    [Fact]
    public void One_square_of_the_heath_begins_anew_and_the_next_is_as_you_left_it() => TripsTests.Play((stage, scene) =>
    {
        TakeTheHammer(stage, scene());
        Away(stage, scene(), "month", save: false);
        Arrive(stage, "visit ruin");
        TakeTheHammer(stage, scene(), inside: true);
        Arrive(stage, "visit hamlet");
        foreach (Vector3 at in new Vector3[] { new(-6, 0, 22), new(-6, 0, 8) })
        {
            stage.Player.Place(scene().Roster.InScene(ParishMap.Heath, at), 90, onFloor: true);
            Pass(stage, 2);
            Do(stage, "put-down");
            Pass(stage, 60);
        }
        (string first, string second) = (Lies(scene(), "hammer#1").Place, Lies(scene(), "hammer#2").Place);
        Assert.Equal(("heath -1,1", "heath -1,0"), (first, second));
        Do(stage, "rest week");
        Pass(stage, 2);
        // While they are there both lie where they are, however long that is, and also if they save and load.
        Assert.Equal(2, Hammers(stage).Count);
        stage.Reload();
        TripsTests.Wait(stage);
        Pass(stage, 2);
        Assert.Equal((first, second), (scene().Things.WhereIs("hammer#1")?.Place, scene().Things.WhereIs("hammer#2")?.Place));
        Arrive(stage, "visit chapel");
        Assert.Empty(Hammers(stage));
        Arrive(stage, "visit hamlet");
        stage.Player.Place(scene().Roster.InScene(ParishMap.Heath, new(-6, 0, 15)), 90, onFloor: true);
        Pass(stage, 2);
        Assert.Equal("hammer#2", Assert.Single(Hammers(stage)).Id);
        // And they don't look for the other any more.
        Assert.Equal(["hammer#2"], stage.Sight.Known.Where(one => one.Thing.Sort == ParishMap.Hammer).Select(one => one.Thing.Id));
        // In the hamlet nothing is ever lost, and nor is anybody's hammer in the cellar.
        Assert.Equal((null, null, 3d, 30d), (Days(ParishMap.Hamlet), Days(ParishMap.Cellar), Days(first), Days(ParishMap.Ruin)));

        double? Days(string place) => scene().Atlas.Ask(ParishMap.Remembers, new Spot(place, default));
    });

    /// <summary>The shut closet is in the way of eyes, hands and feet.</summary>
    [Fact]
    public void Nobody_gets_at_the_hammer_through_a_shut_door() => TripsTests.Play((stage, scene) =>
    {
        Pass(stage, 5);
        Arrive(stage, "visit ruin");
        Before(stage, scene(), ParishMap.ClosetAt, new(-.8f, 0, 0));
        Assert.Empty(Hammers(stage));
        Do(stage, "hold forward 1");
        Pass(stage, 90);
        Assert.InRange(InRuin(scene(), stage.Player.Feet).X, 6.3f, 6.85f);
        Do(stage, "open closet-door");
        Pass(stage, 60);
        Do(stage, "hold forward .5");
        Pass(stage, 60);
        Assert.InRange(InRuin(scene(), stage.Player.Feet).X, 7.4f, 9.7f);
        Assert.Single(Hammers(stage));
    });

    /// <summary>Nobody looks for a way through the shut closet. The way is there while it stands open, and also on ground that has come again.</summary>
    [Fact]
    public void There_is_a_way_into_the_closet_only_while_it_stands_open() => TripsTests.Play((stage, scene) =>
    {
        Pass(stage, 5);
        Arrive(stage, "visit ruin");
        Pass(stage, 1);
        Assert.False(Way());
        // A step from the leaf they are there, and don't push on against it.
        Do(stage, "go closet-door");
        Pass(stage, 180);
        Assert.Equal(GoingState.There, ((ITypedGame)stage).Going!.State);
        Do(stage, "open closet-door");
        Pass(stage, 90);
        Assert.True(Way());
        Arrive(stage, "visit hamlet");
        Arrive(stage, "visit ruin");
        Pass(stage, 1);
        Assert.True(Way());
        Before(stage, scene(), ParishMap.ClosetAt, new(-1.2f, 0, 0));
        Do(stage, "shut closet-door");
        Pass(stage, 90);
        Assert.False(Way());

        bool Way() => scene().Grid!.Joined(scene().Roster.InScene(ParishMap.Ruin, ParishMap.WayOut.At.Feet + Vector3.UnitX), scene().Roster.InScene(ParishMap.Ruin, ParishMap.HammerAt.Feet), 8192);
    });

    private static void TakeTheHammer(Stage stage, ParishScene scene, bool inside = false)
    {
        Pass(stage, 5);
        if (!inside) Arrive(stage, "visit ruin");
        Before(stage, scene, ParishMap.ClosetAt, new(-1.2f, 0, 0));
        Assert.True(Shut(stage));
        Do(stage, "open closet-door");
        Pass(stage, 90);
        stage.Player.Place(scene.Roster.InScene(ParishMap.Ruin, ParishMap.HammerAt.Feet) + new Vector3(-.4f, 0, 0), -90, onFloor: true);
        Pass(stage, 2);
        int carried = Carried(scene);
        Do(stage, $"take {Assert.Single(Hammers(stage), one => one.Id == "hammer").Name}");
        Pass(stage, 2);
        Assert.Equal(carried + 1, Carried(scene));
        Assert.DoesNotContain(Hammers(stage), one => one.Id == "hammer");
    }

    /// <summary>Out by the door, and so long on the heath before it.</summary>
    private static void Away(Stage stage, ParishScene scene, string time, bool save)
    {
        Before(stage, scene, ParishMap.WayOut.At with { Feet = ParishMap.WayOut.At.Feet + Vector3.UnitY }, new(1, 0, 0));
        Arrive(stage, "go-out way-out");
        Do(stage, $"rest {time}");
        Pass(stage, 2);
        if (!save) return;
        stage.Reload();
        TripsTests.Wait(stage);
    }

    /// <summary>Puts the player this far from a spot of the ruin, looking at it.</summary>
    private static void Before(Stage stage, ParishScene scene, Spot at, Vector3 off)
    {
        Vector3 there = scene.Roster.InScene(at.Place, at.Feet);
        stage.Player.Place(there with { Y = there.Y - 1 } + off, 0, onFloor: true);
        Pass(stage, 2);
        stage.Player.LookAt(there);
        stage.Sight.Look(stage.Player.Gaze, stage.Played);
    }

    private static bool Shut(Stage stage)
    {
        List<Fact> facts = [];
        stage.Scene.Describe(ParishMap.ClosetDoor, facts);
        return facts.Any(fact => fact.Value.ToString() == "shut");
    }

    /// <summary>The hammers in sight, by the names the player has for them.</summary>
    private static List<Thing> Hammers(Stage stage)
    {
        stage.Sight.Look(stage.Player.Gaze, stage.Played);
        return [.. stage.Sight.InView.ToArray().Where(one => one.Sort == ParishMap.Hammer)];
    }

    private static int Carried(ParishScene scene) => (int)scene.Observe()!["hammers"]!;
    private static Vector3 InRuin(ParishScene scene, Vector3 at) => at - scene.Roster.InScene(ParishMap.Ruin, ParishMap.WayOut.At.Feet with { Z = ParishMap.WayOut.At.Feet.Z - 4 });
    private static Spot Lies(ParishScene scene, string hammer) => scene.Things.WhereIs(hammer)!.Value;

    private static void Pass(Stage stage, int updates) => TripsTests.Pass(stage, updates);
    private static void Do(Stage stage, string line) => TripsTests.Do(stage, line);
    private static void Arrive(Stage stage, string line) => TripsTests.Arrive(stage, line);
}
