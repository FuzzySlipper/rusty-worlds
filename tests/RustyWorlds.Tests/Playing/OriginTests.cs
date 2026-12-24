using System.Numerics;
using RustyWorlds.Playing;

namespace RustyWorlds.Tests.Playing;

/// <summary>Whoever plays by typing never knows that the scene's origin has moved.</summary>
public sealed class OriginTests
{
    /// <summary>
    /// The same is typed in two games, and in one of them the origin moves in the middle of a walk, twice. A bell rings
    /// behind the wall just before it does, and a deer they no longer see is somewhere they remember. The way is looked for
    /// again after a move, from where they are by then, so it may differ by a few centimetres.
    /// </summary>
    [Fact]
    public void A_walk_the_map_and_what_is_remembered_go_on_as_if_the_origin_had_not_moved()
    {
        (List<string> still, List<Vector3> stood) = Told(moves: false);
        (List<string> moved, List<Vector3> stoodSince) = Told(moves: true);
        Assert.Equal(still, moved);
        Assert.All(stood.Zip(stoodSince), pair => Assert.InRange(Vector3.Distance(pair.First, pair.Second), 0, .1f));
        Assert.Contains(still, line => line.Contains("You are beside post."));
        Assert.Contains(still, line => line.Contains("bell"));
    }

    private static (List<string> Told, List<Vector3> Stood) Told(bool moves)
    {
        List<string> told = [];
        List<Vector3> stood = [];
        YardGame.Play(new(-6, 0, 5), game =>
        {
            game.Yard.Put("post", new(5, 0, -5), new(.2f, 1.2f), ThingKind.Something);
            game.Yard.Put("deer", new(-5, 0, 2));
            game.Yard.Put("gap", new(0, 0, 0), new(.5f, 2), ThingKind.Place);
            Say(game.Type("go gap"));
            Say(game.Type("go south 3"));
            int step = 0;
            game.Each = played =>
            {
                step++;
                if (step == 20) game.Yard.Tell("bell", sound: "a bell", where: new Vector3(6, 1, -6) + game.Yard.Moved);
                if (!moves) return;
                if (step == 20) game.MoveOrigin(new(-240, 0, 1016));
                if (step == 90) game.MoveOrigin(new(64, 3, -8));
            };
            Say(game.Type("go post"));
            Assert.True(step > 90, $"The walk was over after {step} steps.");
            game.Each = _ => { };
            Say(game.Type("go gap"));
            Say(game.Type("map"));
            Say(game.Type("go deer"));

            void Say(Answer answer)
            {
                stood.Add(game.Feet - game.Yard.Moved);
                told.Add($"{answer.Came?[(answer.Came.IndexOf(" m. ", StringComparison.Ordinal) + 1)..]} {string.Join(" ", answer.Happened.Select(one => $"{one.Said} {one.Heard}"))}");
                if (answer.Map is Map map) told.AddRange(map.Rows.Append(string.Join(" ", map.Names.Select(name => $"{name.Key}={name.Value}"))));
            }
        });
        return (told, stood);
    }
}
