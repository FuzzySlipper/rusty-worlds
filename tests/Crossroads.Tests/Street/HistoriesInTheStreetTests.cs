using System.Diagnostics;
using System.Numerics;
using Crossroads.Scenes;
using Crossroads.Street;
using Rusty.Engine.Debugging;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Developing;
using RustyWorlds.Handling;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Street;

/// <summary>What has become of the ring, as the well tells it: sold, put down, into the box in the morning, and gone.</summary>
public sealed partial class StreetTests
{
    private const string OnTheTable = "The ring lay on the table in the house. ";

    [Fact]
    public void The_well_knows_what_has_become_of_a_ring_that_was_sold_also_when_it_is_gone() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Assert.Equal("The ring lies where it always lay, on the table in the house, and nobody has touched it.", Well(stage, "ring"));
        // A look changes nothing, neither what the well says nor what a save has.
        stage.Player.Place(new(7.6f, .05f, .8f), 0);
        Wait(stage, .3f);
        stage.Player.LookAt(Middle(street, "ring"));
        stage.Hands!.Pointing.Look(stage.Player.Gaze);
        Assert.StartsWith("E: Steal the ring", stage.Hands.Shown);
        Assert.Empty(street.Things.Read().Changed);
        Assert.Empty(street.Contents.Histories!.Read());
        Assert.Single(stage.Scene.Contents!.Histories!.Of("ring")!.Lines);
        Assert.EndsWith("and nobody has touched it.", Well(stage, "ring"));
        Take(stage, "ring", new(7.6f, 0, .8f));
        Assert.Equal($"{OnTheTable}On day 1 at 9:01 you took it, and it wasn't yours to take. You have it.", Well(stage, "ring"));
        stage.Reload();
        street = Still(stage);
        Stand(stage, "shutter");
        Assert.Null(stage.Ask(new("sell", "keeper")));
        Wait(stage, .5f);
        string sold = Well(stage, "ring");
        Assert.StartsWith($"{OnTheTable}On day 1 at 9:0", sold);
        Assert.EndsWith("you sold it to the shop. It is on the shelf in the shop now.", sold);

        Sleep(stage);
        Assert.Equal(8, (int)street.Hours.Hour);
        Assert.EndsWith("On day 2 at 8:00 the keeper put it into the box at the inn. It is in the box at the inn now.", Well(stage, "ring"));
        stage.Reload();
        street = Still(stage);
        Sleep(stage);
        string gone = Well(stage, "ring");
        Assert.EndsWith("On day 3 at 8:00 it was taken away with what lay about. Nobody will see it again.", gone);
        stage.Reload();
        street = Still(stage);
        Assert.Equal(gone, Well(stage, "ring"));
        Assert.Empty(street.Warned);

        // The journal has all that it ever said, each as it was said then.
        string told = stage.Scene.Journal!.Find("well-ring")!.Words;
        Assert.Equal(5, told.Split("\n\n").Length);
        Assert.StartsWith("Day 1, 9:00\nThe ring lies where it always lay", told);
        Assert.EndsWith(gone, told);

        HistoryDebugModule asked = new(() => stage.Scene.Contents!.Histories, stage.Scene.Said);
        Assert.Equal(DebugCommandStatus.InvalidArguments, asked.Of("crown").Status);
        Assert.Contains("END taken away with what lay about, last with box, in the inn", asked.Last("ring").Message);
        Assert.Equal(5, asked.Of("ring").Message!.Split('\n').Length);
        Assert.StartsWith("ring: ", asked.List().Message);
    });

    [Fact]
    public void Put_down_in_the_street_it_lies_where_one_can_find_it_and_never_goes_before_ones_eyes() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Take(stage, "key", new(3.4f, 0, 2.4f));
        stage.Player.Place(new(-4.2f, .05f, 6.6f), 0);
        Wait(stage, .3f);
        Assert.Null(stage.Ask(new("drop", "house-key")));
        Wait(stage, 1);
        Assert.EndsWith("you put it down by the inn's door. It lies by the inn's door now.", Well(stage, "key"));

        // They stand in the street and look on until the shop has long been open.
        stage.Player.Place(new(0, .05f, 6), 0);
        while (street.Hours.Hour is >= 9 or < 8.2) street.Step(.1f, new(0, 0, 6), 0);
        Assert.Single(street.Things.Lying);
        stage.Reload();
        street = Still(stage);
        Wait(stage, .5f);
        Assert.Single(street.Things.Lying);
        stage.Player.Place(new(8, .05f, 8.5f), 0);
        street.Roster.Walk(street.Player, new(8, 0, -3), 0);
        for (int i = 0; i < 20; i++) street.Step(.1f, new(8, 0, -3), 0);
        Assert.Empty(street.Things.Lying);
        Assert.EndsWith("It is in the box at the inn now.", Well(stage, "key"));
        Assert.Empty(street.Warned);
    });

    /// <summary>What somebody comes for in time is theirs again, and what they never asked about is nobody's affair.</summary>
    [Fact]
    public void Out_of_the_box_it_goes_on_and_a_night_costs_no_more_than_a_moment() => Play(stage =>
    {
        Crossroads.Street.Street street = Fresh(stage);
        Take(stage, "ring", new(7.6f, 0, .8f));
        Assert.NotNull(street.Contents.Do(new Deal(new Goes(street.Player, "box", Portion.Everything)), out _));
        long began = Stopwatch.GetTimestamp();
        Stand(stage, "bed");
        Sleep(stage);
        Assert.InRange(Stopwatch.GetElapsedTime(began).TotalSeconds, 0, 20);
        // It was there before the morning, so it is gone with the rest.
        Assert.True(street.Contents.Histories!.Of("ring")!.IsOver);
        Take(stage, "key", new(3.4f, 0, 2.4f));
        Assert.False(street.Contents.Histories!.Of("key")!.IsOver);
        Assert.Empty(street.Warned);
    });

    private static void Take(Stage stage, string thing, Vector3 stands)
    {
        stage.Player.Place(stands with { Y = .05f }, 0);
        Wait(stage, .3f);
        Assert.Null(stage.Ask(new("take", thing)));
        Wait(stage, .5f);
    }

    private static void Sleep(Stage stage)
    {
        Stand(stage, "bed");
        long before = stage.Scene.Happened;
        Assert.Null(stage.Ask(new("sleep", "bed")));
        Wait(stage, .1f);
        // They are told that they slept, however much happened meanwhile, and nothing of that.
        List<Happening> told = [];
        stage.Scene.HappenedSince(before, told);
        Assert.Equal("You lie down on the bed and sleep.", stage.Scene.Say(told[0]));
        Assert.True(told.Count < 5, string.Join(' ', told.Select(stage.Scene.Say)));
    }

    /// <summary>What the well says, without the words around it.</summary>
    private static string Well(Stage stage, string about)
    {
        Stand(stage, "well");
        Assert.Null(stage.Ask(new($"ask-{about}", "well")));
        string said = ((StreetScene)stage.Scene).Street.LastSaid;
        Assert.StartsWith("The well says: \"", said);
        return said["The well says: \"".Length..^1];
    }
}
