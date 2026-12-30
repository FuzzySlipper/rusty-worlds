using System.Numerics;
using System.Text.Json;
using Crossroads.Breach;
using Crossroads.Saving;
using RustyWorlds.Lasting;

namespace Crossroads.Tests.Breach;

/// <summary>A gun, a wall, a wagon that waits before it, and the masons who close it again, without a picture.</summary>
public sealed class BreachGameTests
{
    private const double B = BreachGame.Begins, FirstHits = B + 46, SecondHits = B + 86;
    private static readonly Vector3 There = BreachMap.PlayerStart, Away = new(0, 0, 400);
    private static readonly Order[] Two = BreachStart.Usual;

    /// <summary>The first shot makes a gap for a person, and the second for the wagon. It is the same near and far, in one piece and in many, and with a save between any two.</summary>
    [Theory]
    [MemberData(nameof(Ways))]
    public void The_first_gap_lets_the_messenger_through_and_the_second_the_wagon(string way)
    {
        Trip trip = new(way);
        trip.To(B + 45);
        Assert.Equal((Left.Whole, 0), (trip.Game.Part(BreachMap.Stretch).Left, trip.Game.Stock.Through));
        trip.To(B + 60);
        Assert.Equal((Left.Through, 1), (trip.Game.Part(BreachMap.Stretch).Left, trip.Game.Stock.Through));
        trip.To(B + 200);
        Assert.Equal((Left.Gone, 2, 14, 1), (trip.Game.Part(BreachMap.Stretch).Left, trip.Game.Stock.Through, trip.Game.Stock.Grain, trip.Game.Stock.Notes));
        Assert.Equal([(BreachGame.Messenger, FirstHits), (BreachGame.Cart, SecondHits)], Goes(trip.Game));
        // Once each, however time was cut.
        Assert.Equal([(BreachMap.Stretch, FirstHits), (BreachMap.Stretch, SecondHits)], trip.Game.Hits.Select(hit => (hit.Part, hit.At)));
        Assert.Equal(2, trip.Game.Happenings.Last.Count(one => one.What == BreachGame.Arrives));
    }

    /// <summary>The wagon arrives before the second shot, at its very moment, or a second after. It goes through once, at the later of the two, and brings its grain once.</summary>
    [Theory]
    [MemberData(nameof(Arrivals))]
    public void The_wagon_that_comes_at_the_very_moment_of_the_shot_goes_through_then(double after, string way)
    {
        Trip trip = new(way, new(WagonLeaves: SecondHits + after - 29));
        trip.To(B + 200);
        Assert.Equal((BreachGame.Cart, SecondHits + Math.Max(0, after)), Goes(trip.Game)[^1]);
        Assert.Equal((2, 14), (trip.Game.Stock.Through, trip.Game.Stock.Grain));
        Assert.Single(trip.Game.Happenings.Last, one => one.What == BreachGame.Arrives && one.Who == BreachGame.Cart);
    }

    /// <summary>Saved with the shot in the air it lands once, and saved just after the hit it doesn't land again. Both saves can be loaded as often as one likes.</summary>
    [Theory]
    [InlineData(3)]
    [InlineData(-.001)]
    [InlineData(0)]
    [InlineData(.001)]
    public void A_shot_lands_once_whenever_the_game_is_saved(double after)
    {
        Trip trip = new("steps");
        trip.To(FirstHits - after);
        string save = trip.Written();
        for (int i = 0; i < 2; i++)
        {
            Trip again = new("steps", save: save);
            again.To(FirstHits + 5);
            Assert.Equal([FirstHits], again.Game.Hits.Select(hit => hit.At));
            Assert.Equal((Left.Through, 1), (again.Game.Part(BreachMap.Stretch).Left, again.Game.Stock.Through));
        }
    }

    /// <summary>Two men, eighteen stones and some days, and nobody gets through any more. The wall stays whole however often that is loaded, and a new shot breaks the new wall.</summary>
    [Theory]
    [MemberData(nameof(Ways))]
    public void The_masons_close_it_in_some_days_and_a_new_shot_breaks_the_new_wall(string way)
    {
        Trip trip = new(way);
        trip.To(B + 200);
        // On the second day half of it is done, and only a person gets through.
        trip.To(2 * BreachGame.Day + 14 * BreachGame.Hour);
        Assert.Equal(Left.Through, trip.Game.Part(BreachMap.Stretch).Left);
        trip.To(3 * BreachGame.Day + 19 * BreachGame.Hour);
        SitePart wall = trip.Game.Part(BreachMap.Stretch);
        Assert.Equal((Left.Whole, 24 - 2 * BreachGame.Courses), (wall.Left, trip.Game.Stock.Stones));
        Assert.Equal(3 * BreachGame.Day + 19 * BreachGame.Hour, Assert.Single(trip.Game.Happenings.Last, one => one.What == BreachGame.Mended).At);

        string save = trip.Written();
        for (int i = 0; i < 2; i++)
        {
            trip = new(way, save: save);
            trip.To(trip.Now + 60);
            Assert.Equal(Left.Whole, trip.Game.Part(BreachMap.Stretch).Left);
            // The road is shut again.
            trip.Game.SendWagon();
            trip.To(trip.Now + 60);
            Assert.Equal((2, 14), (trip.Game.Stock.Through, trip.Game.Stock.Grain));
            trip.Game.Aim(BreachMap.Stretch);
            trip.To(trip.Now + 10);
            Assert.Equal((Left.Through, 3), (trip.Game.Part(BreachMap.Stretch).Left, trip.Game.Hits.Count));
            trip.Game.Aim(BreachMap.Stretch);
            trip.To(trip.Now + 80);
            Assert.Equal((3, 28), (trip.Game.Stock.Through, trip.Game.Stock.Grain));
        }
    }

    /// <summary>A shot at the porch takes its door and goes on into the wall behind. Each is hit once by it, also when the game is saved between the two.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_shot_through_the_door_hits_the_door_and_the_wall_behind_it_once_each(bool saves)
    {
        Trip trip = new("steps", new([new(B + 1, BreachMap.Porch, BreachMap.Door), new(B + 21, BreachMap.Porch, BreachMap.Door)]));
        double hits = B + 1 + BreachGame.Flies;
        trip.To(hits + BreachGame.GoesOn / 2);
        Assert.Equal((Left.Gone, Left.Whole), (trip.Game.Part(BreachMap.Door).Left, trip.Game.Part(BreachMap.Inner).Left));
        if (saves) trip = new("steps", save: trip.Written());
        trip.To(hits + 5);
        Assert.Equal((Left.Gone, Left.Damaged), (trip.Game.Part(BreachMap.Door).Left, trip.Game.Part(BreachMap.Inner).Left));
        Assert.Equal([(BreachMap.Door, hits), (BreachMap.Inner, hits + BreachGame.GoesOn)], trip.Game.Hits.Select(hit => (hit.Part, hit.At)));
        Assert.Single(trip.Game.Hits.Select(hit => hit.Shot).Distinct());
        // The next one meets no door, and hits what the first has left.
        trip.To(hits + 25);
        Assert.Equal((Left.Through, 2), (trip.Game.Part(BreachMap.Inner).Left, trip.Game.Hits.Select(hit => hit.Shot).Distinct().Count()));
    }

    /// <summary>The masons have laid eight courses of nine when what they build on is shot away. None of that is found in the next wall, and they begin with the first course.</summary>
    [Theory]
    [MemberData(nameof(Ways))]
    public void What_was_laid_before_the_wall_was_hit_again_is_not_in_the_next_one(string way)
    {
        // The ninth course would be laid on the second day at one.
        double nearly = 2 * BreachGame.Day + 12.5 * BreachGame.Hour;
        Trip trip = new(way, new([.. Two, new(nearly, BreachMap.Wall, BreachMap.Stretch)], Stones: 40));
        // While the gun has something to do they stay away, so it is told only then.
        trip.Game.Orders.RemoveAt(2);
        trip.To(nearly);
        Assert.Equal(8, trip.Game.Sites.Ongoing.Single().Much);
        trip.Game.Aim(BreachMap.Stretch);
        trip.To(nearly + 3 * BreachGame.Hour);
        Assert.Equal(Left.Gone, trip.Game.Part(BreachMap.Stretch).Left);
        Assert.Empty(trip.Game.Sites.Ongoing);
        trip.To(4 * BreachGame.Day + 12 * BreachGame.Hour);
        Assert.Equal(Left.Gone, trip.Game.Part(BreachMap.Stretch).Left);
        trip.To(4 * BreachGame.Day + 13 * BreachGame.Hour);
        Assert.Equal((Left.Through, 40 - 8 - 9), (trip.Game.Part(BreachMap.Stretch).Left, trip.Game.Stock.Stones));
    }

    /// <summary>The last course is laid at the very moment a shot lands. It is finished first, and then the shot breaks what is new.</summary>
    [Theory]
    [MemberData(nameof(Ways))]
    public void A_repair_that_ends_as_a_shot_lands_ends_first(string way)
    {
        double done = 3 * BreachGame.Day + 19 * BreachGame.Hour;
        Trip trip = new(way);
        trip.To(done - BreachGame.Flies);
        trip.Game.Aim(BreachMap.Stretch);
        trip.To(done + 1);
        Assert.Equal([done, done], [Assert.Single(trip.Game.Happenings.Last, one => one.What == BreachGame.Mended).At, trip.Game.Hits[^1].At]);
        // Not first, the shot would have left nothing of it.
        Assert.Equal((Left.Through, 6), (trip.Game.Part(BreachMap.Stretch).Left, trip.Game.Stock.Stones));
    }

    /// <summary>One man alone needs twice as long. With nobody, or with no stone, nothing is laid, and what is there stays.</summary>
    [Fact]
    public void It_takes_people_and_stone()
    {
        Trip alone = new("rests"), nobody = new("rests"), few = new("rests", new(Stones: 5));
        foreach (Trip trip in (Trip[])[alone, nobody, few]) trip.To(B + 200);
        alone.Game.Kill(BreachGame.Masons[0]);
        foreach (string mason in BreachGame.Masons) nobody.Game.Kill(mason);
        foreach (Trip trip in (Trip[])[alone, nobody, few]) trip.To(2 * BreachGame.Day + 14 * BreachGame.Hour);
        Assert.Equal((Left.Gone, 24), (nobody.Game.Part(BreachMap.Stretch).Left, nobody.Game.Stock.Stones));
        Assert.Equal((Left.Gone, 24 - 4), (alone.Game.Part(BreachMap.Stretch).Left, alone.Game.Stock.Stones));
        Assert.Equal((Left.Gone, 0, 5d), (few.Game.Part(BreachMap.Stretch).Left, few.Game.Stock.Stones, few.Game.Sites.Ongoing.Single().Much));
        few.Game.Bring(20);
        few.To(3 * BreachGame.Day + 10 * BreachGame.Hour);
        Assert.Equal(Left.Through, few.Game.Part(BreachMap.Stretch).Left);
        alone.To(3 * BreachGame.Day + 23 * BreachGame.Hour);
        Assert.Equal(Left.Through, alone.Game.Part(BreachMap.Stretch).Left);
    }

    /// <summary>Whoever stands in the gap as it would be closed isn't walled in, and neither is whoever rests there for a day. It is closed once they have gone.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void They_wait_while_somebody_stands_in_the_gap(bool rests)
    {
        double done = 2 * BreachGame.Day + 13 * BreachGame.Hour;
        Trip trip = new("steps");
        trip.To(B + 200);
        trip.Game.Pass(done - 30 - trip.Now);
        for (int i = 0; i < 300; i++) trip.Game.Step(1, default);
        if (rests) trip.Game.Pass(BreachGame.Day);
        Assert.Equal(Left.Gone, trip.Game.Part(BreachMap.Stretch).Left);
        for (int i = 0; i < 90; i++) trip.Game.Step(1, There);
        Assert.Equal(Left.Through, trip.Game.Part(BreachMap.Stretch).Left);
    }

    private static readonly string[] Named = ["steps", "away", "comes and goes", "rests", "in pieces", "saves"];
    public static IEnumerable<object[]> Ways => Named.Select(way => new object[] { way });
    public static IEnumerable<object[]> Arrivals => from after in (double[])[-1, 0, 1] from way in Named select new object[] { after, way };

    private static (string?, double)[] Goes(BreachGame game) => [.. game.Happenings.Last.Where(one => one.What == BreachGame.Goes).Select(one => (one.Who, one.At))];

    /// <summary>One way for time to go by. Whole hours always pass at once, for nobody plays through days.</summary>
    private sealed class Trip(string way, BreachStart? start = null, string? save = null)
    {
        internal BreachGame Game { get; private set; } = save is null ? new(start) : new(saved: JsonSerializer.Deserialize<BreachSave>(save, AsJson.Whole));
        internal double Now => Game.Clock.Now;
        internal string Written() => JsonSerializer.Serialize(Game.Save(), AsJson.Whole);

        internal void To(double until)
        {
            int count = 0;
            while (until - Now > 1e-9)
            {
                double left = until - Now;
                if (left > 1000)
                {
                    Game.Pass(way is "in pieces" or "saves" ? Math.Min(5000, left) : left);
                    if (way == "saves") Game = new(saved: JsonSerializer.Deserialize<BreachSave>(Written(), AsJson.Whole));
                    continue;
                }
                if (way == "rests")
                {
                    Game.Pass(left);
                    continue;
                }
                if (way == "in pieces")
                {
                    Game.Pass(Math.Min(7.3, left));
                    continue;
                }
                Game.Step(Math.Min(.25, left), way == "away" || way == "comes and goes" && (int)(Now / 5) % 2 == 0 ? Away : There);
                if (way == "saves" && ++count % 7 == 0) Game = new(saved: JsonSerializer.Deserialize<BreachSave>(Written(), AsJson.Whole));
            }
        }
    }
}
