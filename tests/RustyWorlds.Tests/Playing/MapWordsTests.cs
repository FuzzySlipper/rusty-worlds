using System.Numerics;
using RustyWorlds.Maps;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Maps;

namespace RustyWorlds.Tests.Playing;

/// <summary>Whoever plays in words has the same compass, the same map and the same marks.</summary>
public sealed class MapWordsTests
{
    [Fact]
    public void The_compass_and_the_map_tell_the_way_and_take_no_time() => Play((game, atlas) =>
    {
        Answer compass = game.Type("compass"), map = game.Type("map");
        Assert.Equal((0, 0), (compass.Took, map.Took));
        string text = AnswerWords.Of(compass);
        Assert.Contains("You face north.", text);
        Assert.Contains("  well 'The well': 14 m, ", text);
        // The compass has what it shows from here, and the map everything.
        Assert.DoesNotContain("tower", text);
        Assert.Contains("  tower 'The tower': 910 m, to the left, west", AnswerWords.Of(map));
        Assert.NotNull(map.Map);
        Assert.Contains(game.Type("map cellar").Points!, one => one is { Name: "stairs", At: null });
        Assert.Contains("map field", game.Type("map attic").Refused!.Meant);
    });

    /// <summary>What they are at already is on neither, and how near that is the game says once for both.</summary>
    [Fact]
    public void The_compass_in_words_has_what_the_band_has() => Play((game, atlas) =>
    {
        game.Type("map mark Here");
        game.Type("map mark 4 east Close by");
        Compass band = new(game.Maps!);
        Assert.Equal(["home", "mark-2", "mill", "well"], Both());
        atlas.AtIt = 6;
        Assert.Equal(["home", "mill", "well"], Both());
        Assert.Contains(game.Type("map").Points!, one => one.Name == "mark-1");

        string[] Both()
        {
            band.Look();
            string[] shown = [.. band.Marks.ToArray().Select(one => one.Point.Id).Order()];
            Assert.Equal(shown, game.Type("compass").Points!.Select(one => one.Name).Order());
            return shown;
        }
    });

    [Fact]
    public void A_mark_is_put_where_they_say() => Play((game, atlas) =>
    {
        Assert.Equal("On your map: mark-1, 'Left is water'.", game.Type("map mark Left is water").Came);
        game.Type("map mark 20 north Way on");
        game.Type("map mark at well Good water");
        Vector3 feet = atlas.Here.Feet;
        Assert.Equal([(feet, "Left is water"), (feet - Vector3.UnitZ * 20, "Way on"), (new Vector3(20, 0, 0), "Good water")], game.Maps!.Marks.Select(one => (one.At, one.Words)));
        Assert.Contains("  mark-1 'Left is water': here", AnswerWords.Of(game.Type("map")));
        game.Type("map change 1 Dry now");
        // It asks first, as with a note.
        Assert.Equal("Take mark-2, 'Way on' off your map for good? 'map remove 2 yes' does it, and 'map remove 2 no' leaves it.", game.Type("map remove mark-2").Came);
        Assert.Equal("It stays on your map: mark-2, 'Way on'.", game.Type("map remove mark-2 no").Came);
        Assert.Equal(3, game.Maps.Marks.Count);
        game.Type("map remove mark-2 yes");
        Assert.Equal(["Dry now", "Good water"], game.Maps.Marks.Select(one => one.Words));
        Assert.Equal(RefusalKind.NothingByThatName, game.Type("map remove 2 yes").Refused!.Kind);
        Assert.Equal(RefusalKind.AgainstTheRules, game.Type("map mark").Refused!.Kind);
        // It is in the script, since it changes something, and what was refused only as a comment.
        Assert.Contains("map remove mark-2 yes", game.Typist.Script);
        Assert.DoesNotContain("map", game.Typist.Script);
        Assert.Contains(game.Typist.Script, line => line.StartsWith("# map remove 2 yes:"));
    });

    [Fact]
    public void They_go_to_what_is_on_the_map_by_its_name_and_not_to_what_is_off_it() => Play((game, atlas) =>
    {
        game.Type("map mark 3 east There");
        Vector3 from = game.Feet;
        Assert.Null(game.Type("go mark-1").Refused);
        Assert.InRange(game.Feet.X - from.X, 2, 3.5f);
        // It isn't something that stands about there.
        Assert.DoesNotContain(game.Type("look").Now.Sees, one => one.Name == "mark-1");
        // It is off the map at once, whether they typed that or did it by hand, and nothing they see is changed by it.
        double played = game.Played;
        string sees = string.Join(' ', game.Type("look").Now.Sees.Select(one => one.Name));
        Assert.DoesNotContain(game.Type("map remove 1 yes").Now.Knows, one => one.Name == "mark-1");
        Assert.NotNull(game.Type("go mark-1").Refused);
        Assert.Null(game.Maps!.Add(Atlas.Field, new(12, 0, 10), "Here again"));
        Assert.Contains(game.Type("look").Now.Knows, one => one.Name == "mark-2");
        Assert.Equal((played, sees), (game.Played, string.Join(' ', game.Type("look").Now.Sees.Select(one => one.Name))));
    });

    [Fact]
    public void Where_there_is_no_map_they_are_told_so() => Play((game, atlas) =>
    {
        atlas.Here = new(null, default, 0);
        Assert.Contains("You have no map of this place.", game.Type("compass").Came);
        Assert.NotNull(game.Type("map mark Here").Refused);
        Assert.Empty(game.Maps!.Marks);
    });

    [Fact]
    public void A_game_without_maps_has_only_the_ground_they_have_seen() => YardGame.Play(new(3, 0, 6), game =>
    {
        Assert.NotNull(game.Type("map").Map);
        Assert.NotNull(game.Type("compass").Refused);
        Assert.DoesNotContain(game.Type("help").Commands!, one => one.Form == "compass");
    });

    private static void Play(Action<YardGame, Atlas> play) => YardGame.Play(new(3, 0, 6), game =>
    {
        Atlas atlas = new() { Here = new(Atlas.Field, new(10, 0, 10), 0) };
        Vector3 zero = game.Feet - atlas.Here.Feet;
        game.Maps = new MapBook(atlas);
        game.Yard.Also = things => game.Maps.About(things, zero);
        game.Each = _ => atlas.Here = new(Atlas.Field, game.Feet - zero, game.Yaw);
        play(game, atlas);
    });
}
