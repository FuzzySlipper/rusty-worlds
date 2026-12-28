using System.Numerics;
using System.Text.Json;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Playing;

/// <summary>A yard with a wall across it that has a doorway, seen by a player who stands south of it.</summary>
internal sealed class Yard : ISightRules, IBarrierRules
{
    internal static readonly BodySize Lying = new(.3f, .3f);
    internal static readonly Solid[] Walls = [new(new(-8, 0, -.2f), new(-.7f, 3, .2f)), new(new(.7f, 0, -.2f), new(8, 3, .2f)), new(new(4, 0, 3), new(7, 1, 3.4f))];

    internal List<Thing> Things { get; } = [];

    /// <summary>How far the yard lies from where it lay when the test began.</summary>
    internal Vector3 Moved { get; set; }
    internal Happenings All { get; } = new(8);
    internal bool Dark { get; set; }

    /// <summary>What a game may decide for itself: that nobody sees what is behind them, how far they see, and what they see through.</summary>
    internal bool OnlyAhead { get; set; }
    internal bool LowWallIsAFence { get; set; }
    public float Farthest { get; set; } = float.PositiveInfinity;

    /// <summary>Where each place on the player's ground begins in the scene, for a game that tells places apart.</summary>
    internal Dictionary<string, Vector3> Begins { get; } = [];
    public Vector3? BeginningOf(string place) => Begins.TryGetValue(place, out Vector3 at) ? at : null;

    public string Self => "player";
    internal Vector3 Eyes { get; set; } = new(3, 1.65f, 6);
    internal Vector3 Forward { get; set; } = -Vector3.UnitZ;
    internal Gaze Gaze => new(Eyes, Forward);

    /// <summary>What else is about, such as what is on the player's map.</summary>
    internal Action<List<Thing>> Also { get; set; } = _ => { };

    public void About(List<Thing> things)
    {
        things.AddRange(Things);
        Also(things);
    }

    public bool Hides(in Gaze from, in Thing thing) => Dark && Vector3.Distance(from.Eyes, thing.Middle) > 4 || OnlyAhead && from.Behind(thing.Middle);
    public void HappenedSince(long number, List<Happening> happenings) => All.Since(number, happenings);

    /// <summary>The low wall reaches from z 3 to 3.4, and may be a fence.</summary>
    public bool Lets(Reaching what, in SpatialHit met) => LowWallIsAFence && what == Reaching.Look && met.Point is { X: >= 4, Z: > 2.9f and < 3.5f };

    public string Say(Happening known) => known.What switch
    {
        "rain" => known.Why == "begins" ? "It begins to rain." : "The rain stops.",
        "hit" => $"{known.By} hits {known.Who} with {known.With}.",
        "bite" => $"{known.By} bites you.",
        "bell" => "The bell rings.",
        _ => $"{known.Who} goes in.",
    };

    /// <summary>Puts something by that name into the yard, or, with a sort, something without a name.</summary>
    internal void Put(string id, Vector3 feet, BodySize? body = null, ThingKind kind = ThingKind.Someone, string? sort = null)
    {
        Things.RemoveAll(thing => thing.Id == id);
        Things.Add(new Thing(id, kind, feet, body ?? Bed.Person) { Sort = sort });
    }

    internal void Tell(string what, string? who = null, string? by = null, string? with = null, string? why = null, string? sound = null, Vector3 where = default, float carries = 24) =>
        All.Add(new Happening(0, 0, what) { Who = who, By = by, With = with, Why = why, Sound = sound, Where = where, Carries = carries });
}

public sealed class SightTests
{
    private static readonly Vector3 Behind = new(3, 0, -4), Beside = new(0, 0, 4);

    [Fact]
    public void Someone_behind_a_wall_is_unknown_until_they_come_out_and_then_remembered_where_they_were_last_seen() => Play((yard, sight, _) =>
    {
        yard.Put("wolf-1", Behind);
        sight.Look(yard.Gaze, 1);
        Assert.Empty(Seen(sight));
        Assert.Empty(sight.Known);

        yard.Put("wolf-1", Beside);
        sight.Look(yard.Gaze, 2);
        Assert.Equal(["wolf-1"], Seen(sight));
        Assert.True(sight.Came("wolf-1"));
        sight.Look(yard.Gaze, 3);
        Assert.False(sight.Came("wolf-1"));

        yard.Put("wolf-1", Behind);
        sight.Look(yard.Gaze, 4);
        Assert.Empty(Seen(sight));
        Assert.True(sight.Knows("wolf-1", out Sighting last));
        Assert.Equal((false, 3d, Beside), (last.InView, last.SeenAt, last.Thing.Feet));
    });

    /// <summary>They pick up a bag, or see somebody do it. Nobody who asks for "bag" after that means the one that is gone.</summary>
    [Fact]
    public void A_thing_that_goes_before_their_eyes_is_forgotten_and_one_that_goes_behind_a_wall_is_not() => Play((yard, sight, _) =>
    {
        Lay("bag-a", Beside);
        yard.Put("w40", Beside + Vector3.UnitX * 2, sort: "wolf");
        sight.Look(yard.Gaze, 0);
        Assert.Equal(["bag-1", "wolf-1"], Seen(sight));
        yard.Things.Clear();
        sight.Look(yard.Gaze, 1);
        // Whoever walks is still somewhere, and is remembered where they were.
        Assert.Equal(["wolf-1"], sight.Known.Select(one => one.Thing.Name));
        Lay("bag-b", Beside);
        sight.Look(yard.Gaze, 2);
        Assert.Equal(["bag-1"], Seen(sight));

        // From behind the wall they don't see it go.
        Vector3 before = yard.Eyes;
        yard.Eyes = new(6, 1.65f, -7);
        sight.Look(yard.Gaze, 3);
        yard.Things.Clear();
        sight.Look(yard.Gaze, 4);
        Assert.True(sight.Knows("bag-1", out Sighting last));
        Assert.Equal((false, 2d), (last.InView, last.SeenAt));
        yard.Eyes = before;
        sight.Look(yard.Gaze, 5);
        Assert.True(sight.Missing(last));

        void Lay(string id, Vector3 at)
        {
            BodySize size = new(.15f, .3f);
            yard.Things.Add(new Thing(id, ThingKind.Place, at, size) { Sort = "bag", Stands = new Placed(at, 0, Shape.Of(size)) });
        }
    });

    [Fact]
    public void A_shut_door_hides_who_is_behind_it_and_is_seen_itself_from_either_side() => Play((yard, sight, doors) =>
    {
        yard.Eyes = new(0, 1.65f, 5);
        yard.Put("door", new(0, 0, 0), new(.7f, 2.4f), ThingKind.Place);
        yard.Put("wolf-1", new(0, 0, -5));
        sight.Look(yard.Gaze, 0);
        Assert.Equal(["door", "wolf-1"], Seen(sight));
        doors.Set(1, shut: true);
        sight.Look(yard.Gaze, 1);
        Assert.Equal(["door"], Seen(sight));
        yard.Eyes = new(0, 1.65f, -7);
        sight.Look(yard.Gaze, 2);
        Assert.Equal(["door", "wolf-1"], Seen(sight));
    });

    [Fact]
    public void A_low_wall_hides_who_lies_behind_it_and_not_who_stands_there() => Play((yard, sight, _) =>
    {
        yard.Eyes = new(5.5f, 1.65f, 6);
        yard.Put("guard", new(5.5f, 0, 2.4f));
        sight.Look(yard.Gaze, 0);
        Assert.Equal(["guard"], Seen(sight));
        yard.Put("guard", new(5.5f, 0, 2.4f), Yard.Lying);
        sight.Look(yard.Gaze, 1);
        Assert.Empty(Seen(sight));
    });

    [Fact]
    public void The_scene_says_what_else_hides_things() => Play((yard, sight, _) =>
    {
        yard.Put("wolf-1", Beside);
        yard.Put("wolf-2", new(-6, 0, 4));
        yard.Dark = true;
        sight.Look(yard.Gaze, 0);
        Assert.Equal(["wolf-1"], Seen(sight));
        yard.Dark = false;
        sight.Look(yard.Gaze, 1);
        Assert.Equal(["wolf-1", "wolf-2"], Seen(sight));
    });

    [Fact]
    public void What_happens_is_told_once_as_far_as_the_player_saw_or_heard_it() => Play((yard, sight, _) =>
    {
        yard.Put("guard", Beside);
        yard.Put("folk-1", Behind);
        yard.Put("wolf-1", Behind);
        yard.Tell("rain", why: "begins");
        yard.Tell("hit", "player", "wolf-1", "teeth");
        yard.Tell("hit", "folk-1", "wolf-1", "teeth", sound: "a blow", where: Behind);
        yard.Tell("hit", "folk-1", "wolf-1", "teeth", sound: "a blow", where: Behind - Vector3.UnitZ * 9);
        yard.Tell("hit", "wolf-1", "guard", "a sword");
        sight.Look(yard.Gaze, 0);
        Assert.Equal([(1L, "It begins to rain."), (2, "Someone hits player with teeth."), (3, "You hear a blow."), (4, "guard hits someone with a sword.")],
            sight.News.Select(news => (news.Happening.Number, news.Said)));
        Assert.Equal([null, Sight.Someone, null, "guard"], sight.News.Select(news => news.Happening.By));
        // Of what was only heard there is nothing but the sound.
        Assert.Equal(new Happening(3, 0, "sound") { Sound = "a blow" }, sight.News[2].Happening);
        Vector3 heard = Assert.Single(sight.News, news => news.Heard is not null).Heard!.Value;
        Assert.True(heard is { X: 0, Z: < 0 }, $"{heard}");
        sight.Look(yard.Gaze, 1);
        Assert.Empty(sight.News);
    });

    /// <summary>Dagger #11460. A wall leaves half of a sound here, and so does a shut door.</summary>
    [Fact]
    public void Steps_are_not_heard_through_a_shut_door_and_a_knock_is() => Play((yard, sight, doors) =>
    {
        yard.Eyes = new(0, 1.65f, 2);
        Vector3 outside = new(0, 0, -2);
        doors.Set(1, shut: true);
        Listen();
        Assert.Equal(["You hear a knock."], sight.News.Select(news => news.Said));
        doors.Set(1, shut: false);
        Listen();
        Assert.Equal(["You hear steps.", "You hear a knock."], sight.News.Select(news => news.Said));

        void Listen()
        {
            yard.Tell("walks", "someone", sound: "steps", where: outside, carries: 8);
            yard.Tell("knocks", "someone", sound: "a knock", where: outside, carries: 30);
            sight.Look(yard.Gaze, 0);
        }
    });

    [Fact]
    public void Whoever_leaves_by_what_happens_is_still_the_one_it_happened_to() => Play((yard, sight, _) =>
    {
        yard.Put("folk-1", Beside);
        sight.Look(yard.Gaze, 0);
        yard.Things.Clear();
        yard.Tell("away", "folk-1");
        sight.Look(yard.Gaze, 1);
        Assert.Equal("folk-1 goes in.", Assert.Single(sight.News).Said);
    });

    [Fact]
    public void After_a_save_nothing_seen_is_new_and_nothing_told_is_told_again() => Play((yard, sight, doors) =>
    {
        yard.Put("wolf-1", Beside);
        yard.Tell("rain", why: "begins");
        sight.Look(yard.Gaze, 1);
        SightState saved = sight.Read();
        yard.Put("wolf-1", Behind);
        sight.Look(yard.Gaze, 2);

        Sight loaded = new(yard, sight.Ground);
        loaded.Restore(saved);
        yard.Put("wolf-1", Beside);
        yard.Tell("rain", why: "ends");
        loaded.Look(yard.Gaze, 2);
        Assert.False(loaded.Came("wolf-1"));
        Assert.Equal((2L, "The rain stops."), loaded.News.Select(news => (news.Happening.Number, news.Said)).Single());
        yard.Put("wolf-1", Behind);
        loaded.Look(yard.Gaze, 3);
        Assert.Equal((false, 2d), (loaded.Known.Single().InView, loaded.Known.Single().SeenAt));
    });

    /// <summary>The game tells its wolves apart by numbers of its own, which say that there are others. The player counts those they have seen.</summary>
    [Fact]
    public void What_has_no_name_is_given_one_on_first_sight_and_keeps_it_through_a_save() => Play((yard, sight, _) =>
    {
        yard.Put("w40", Behind, sort: "wolf");
        yard.Put("w41", Beside, sort: "wolf");
        yard.Put("keeper", new(-1, 0, 5));
        yard.Tell("hit", "w41", "w40", "teeth");
        sight.Look(yard.Gaze, 0);
        Assert.Equal(["keeper", "wolf-1"], Seen(sight));
        Assert.Equal("Someone hits wolf-1 with teeth.", Assert.Single(sight.News).Said);
        yard.Put("w41", Behind, sort: "wolf");
        yard.Put("w40", Beside, sort: "wolf");
        sight.Look(yard.Gaze, 1);
        Assert.Equal(["keeper", "wolf-2"], Seen(sight));

        // By way of its text, as a game would keep it.
        JsonSerializerOptions plain = new() { IncludeFields = true };
        Sight loaded = new(yard, sight.Ground);
        loaded.Restore(JsonSerializer.Deserialize<SightState>(JsonSerializer.Serialize(sight.Read(), plain), plain)!);
        yard.Put("w41", Beside + Vector3.UnitX, sort: "wolf");
        yard.Put("w42", Beside - Vector3.UnitX, sort: "wolf");
        loaded.Look(yard.Gaze, 2);
        Assert.Equal([("keeper", "keeper"), ("w40", "wolf-2"), ("w41", "wolf-1"), ("w42", "wolf-3")], loaded.InView.ToArray().Select(thing => (thing.Id, thing.Name)).OrderBy(one => one.Id));
    });

    [Fact]
    public void A_game_can_hide_what_is_behind_the_player_and_end_the_view_at_some_distance() => Play((yard, sight, _) =>
    {
        yard.Put("wolf-1", yard.Eyes with { Y = 0 } + Vector3.UnitZ * 2);
        yard.Put("wolf-2", Beside);
        yard.OnlyAhead = true;
        sight.Look(yard.Gaze, 0);
        Assert.Equal(["wolf-2"], Seen(sight));
        yard.Forward = Vector3.UnitZ;
        sight.Look(yard.Gaze, 1);
        Assert.Equal(["wolf-1"], Seen(sight));
        // It lies where they look, and too far off to tell that it has gone.
        yard.Things.Clear();
        yard.Farthest = 1;
        sight.Look(yard.Gaze, 2);
        Assert.False(sight.Missing(sight.Known.First(one => one.Thing.Name == "wolf-1")));
        yard.Farthest = 2;
        sight.Look(yard.Gaze, 3);
        Assert.True(sight.Missing(sight.Known.First(one => one.Thing.Name == "wolf-1")));
    });

    [Fact]
    public void A_game_can_let_the_player_see_through_what_stops_their_feet() => Play((yard, sight, _) =>
    {
        yard.Eyes = new(5.5f, 1.65f, 6);
        yard.Put("guard", new(5.5f, 0, 2.4f), Yard.Lying);
        sight.Look(yard.Gaze, 0);
        Assert.Empty(Seen(sight));
        yard.LowWallIsAFence = true;
        sight.Look(yard.Gaze, 1);
        Assert.Equal(["guard"], Seen(sight));
    });

    /// <summary>What a look costs goes by how many things there are, and is counted: two lines to each at the most.</summary>
    [Fact]
    public void A_look_at_a_hundred_things_casts_two_lines_for_each()
    {
        Walking.Asked? asked = null;
        Play((yard, sight, _) =>
        {
            Crowd(yard);
            sight.Look(yard.Gaze, 0);
            asked!.Clear();
            sight.Look(yard.Gaze, 1);
            Assert.InRange(asked.Rays.Count, 100, 200);
        }, real => (asked = Walking.Asked.Of(real)).Service);
    }

    /// <summary>
    /// Standing still, and walking about so that what they know goes out of view and comes back. Only what is seen for the first
    /// time costs anything, because it gets its name then.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void A_look_at_a_hundred_things_allocates_nothing(float about) => Play((yard, sight, _) =>
    {
        Crowd(yard);
        Vector3 eyes = yard.Eyes;
        int least = int.MaxValue, most = 0;
        for (int i = 0; i < 3; i++) Around();
        // Every try goes all the way round, so that what only one look of it used would still show in each.
        Assert.Equal(0, Memory.Least(5, Around));
        Assert.InRange(least, 20, 99);
        Assert.Equal(about > 0, most > least);

        void Around()
        {
            for (int i = 0; i < 60; i++)
            {
                (float sin, float cos) = MathF.SinCos(i * MathF.Tau / 60);
                yard.Eyes = eyes + new Vector3(sin, 0, cos) * about;
                sight.Look(yard.Gaze, i);
                (least, most) = (Math.Min(least, sight.InView.Length), Math.Max(most, sight.InView.Length));
            }
        }
    });

    private static void Crowd(Yard yard)
    {
        for (int i = 0; i < 100; i++) yard.Put($"w{i}", new(i % 14 - 6.5f, 0, i / 14 * 1.7f - 5.5f), sort: "wolf");
    }

    /// <summary>
    /// Down in a cellar they know nothing of the yard, and what they see there gets no name that something in the yard has. They save
    /// and load down there. Back in the yard, which lies somewhere else in the scene by now, everything is where they last saw it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_was_seen_on_other_ground_is_known_again_once_they_are_back(bool saved) => Play((yard, sight, _) =>
    {
        JsonSerializerOptions plain = new() { IncludeFields = true };
        Vector3 off = new(1000, -20, 3000);
        yard.Begins["yard"] = new(0, 0, -5);
        yard.Put("grey", Beside, sort: "wolf");
        yard.Put("pump", new(4, 0, 5), kind: ThingKind.Something);
        In("yard");
        sight.Look(yard.Gaze, 1);
        Assert.Equal(["wolf-1", "pump"], Known());

        yard.Things.Clear();
        yard.Begins.Clear();
        yard.Begins["cellar"] = new(0, 0, 0);
        yard.Put("black", new(2, 0, 4), sort: "wolf");
        In("cellar");
        sight.Look(yard.Gaze, 2);
        Assert.Equal(["wolf-2"], Known());
        Assert.False(sight.Knows("pump", out Sighting _));
        Assert.Equal(["wolf-2"], Seen(sight));
        if (saved)
        {
            SightState kept = JsonSerializer.Deserialize<SightState>(JsonSerializer.Serialize(sight.Read(), plain), plain)!;
            sight = new Sight(yard, sight.Ground);
            sight.Restore(kept);
            sight.Look(yard.Gaze, 3);
            Assert.Equal((false, "wolf-2"), (sight.Came("wolf-2"), Assert.Single(Known())));
        }

        yard.Things.Clear();
        yard.Begins.Clear();
        yard.Begins["yard"] = new Vector3(0, 0, -5) + off;
        yard.Eyes += off + new Vector3(0, 0, -20);
        sight.Look(yard.Gaze, 4);
        Assert.Equal(["wolf-1", "pump"], Known());
        Assert.True(sight.Knows("wolf-1", out Sighting wolf));
        Assert.Equal((false, 1d, Beside + off), (wolf.InView, wolf.SeenAt, wolf.Thing.Feet));

        string[] Known() => [.. sight.Known.Select(one => one.Thing.Name)];
        void In(string place)
        {
            for (int i = 0; i < yard.Things.Count; i++) yard.Things[i] = yard.Things[i] with { Place = place };
        }
    });

    /// <summary>
    /// The game has a cave fill up again. What they saw in it is forgotten, but not what is in its vault, nor what they see just now.
    /// The next wolf there is a new one to them, and isn't taken for another.
    /// </summary>
    [Fact]
    public void A_place_that_begins_anew_is_forgotten_by_its_very_name() => Play((yard, sight, _) =>
    {
        foreach (string place in (string[])["cave", "vault"]) yard.Begins[place] = default;
        yard.Things.AddRange([Wolf("a", "cave", 4), Wolf("b", "vault", 5), Wolf("c", "cave", 6)]);
        sight.Look(yard.Gaze, 1);
        yard.Things.RemoveRange(0, 2);
        sight.Look(yard.Gaze, 2);
        sight.Forget("cave");
        Assert.Equal(["wolf-2", "wolf-3"], sight.Known.Select(one => one.Thing.Name));
        yard.Things.Add(Wolf("d", "cave", 4));
        sight.Look(yard.Gaze, 3);
        Assert.Equal((true, "d"), (sight.Knows("wolf-4", out Sighting now), now.Thing.Id));

        static Thing Wolf(string id, string place, float z) => new(id, ThingKind.Someone, new(1, 0, z), Bed.Person) { Sort = "wolf", Place = place };
    });

    /// <summary>
    /// Whatever goes before their eyes they don't look for again. But a chest that stood before them as they went through a door hasn't
    /// gone, though there is nothing now at that spot of the scene.
    /// </summary>
    [Fact]
    public void What_they_saw_as_they_left_is_not_taken_for_gone() => Play((yard, sight, _) =>
    {
        yard.Begins["yard"] = default;
        Vector3 at = new(3, 0, 4);
        yard.Things.Add(new Thing("chest", ThingKind.Something, at, new(.4f, .8f)) { Place = "yard", Stands = new Placed(at, 0, new Shape(new Extent(new(-.4f, 0, -.3f), new(.4f, .8f, .3f)))) });
        sight.Look(yard.Gaze, 1);
        Assert.Equal(["chest"], Seen(sight));
        yard.Things.Clear();
        yard.Begins.Clear();
        sight.Look(yard.Gaze, 2);
        Assert.Empty(sight.Known);
        yard.Begins["yard"] = default;
        sight.Look(yard.Gaze, 3);
        Assert.Equal((true, true), (sight.Knows("chest", out Sighting there), sight.Missing(there)));
    });

    [Fact]
    public void A_look_at_things_in_two_places_allocates_nothing() => Play((yard, sight, _) =>
    {
        (yard.Begins["yard"], yard.Begins["lane"]) = (default, new(0, 0, 2));
        for (int i = 0; i < 100; i++) yard.Things.Add(new Thing($"wolf-{i}", ThingKind.Someone, new(i % 5, 0, 3 + i % 4), Bed.Person) { Place = i % 2 == 0 ? "yard" : "lane" });
        sight.Look(yard.Gaze, 1);
        Assert.Equal(0, Memory.Least(5, () => sight.Look(yard.Gaze, 2)));
    });

    [Fact]
    public void Two_things_of_one_name_are_a_mistake_of_the_scene() => Play((yard, sight, _) =>
    {
        yard.Put("wolf", Beside);
        yard.Things.Add(yard.Things[0]);
        Assert.Contains("wolf", Assert.Throws<InvalidOperationException>(() => sight.Look(yard.Gaze, 0)).Message);
    });

    [Theory]
    [InlineData("wolf-1", "wolf-1")]
    [InlineData("Wolf-1", "wolf-1")]
    [InlineData("wolf", "wolf-1 wolf-10")]
    [InlineData("inn", "inn-door")]
    [InlineData("in", "")]
    public void A_word_means_a_name_or_every_name_that_begins_with_it(string word, string meant) =>
        Assert.Equal(meant.Split(' ', StringSplitOptions.RemoveEmptyEntries), Sight.Meant(word, ["wolf-1", "wolf-10", "inn-door"]));

    /// <summary>Typed words come joined with hyphens and without "the", and a name may have spaces and begin with it.</summary>
    [Theory]
    [InlineData("shop", "the shop")]
    [InlineData("the-shop", "the shop")]
    [InlineData("the shop", "the shop")]
    [InlineData("walled-village", "walled village")]
    [InlineData("walled", "walled village")]
    [InlineData("village", "village")]
    [InlineData("house", "house 49, house 51")]
    [InlineData("house-51", "house 51")]
    [InlineData("the", "")]
    public void A_name_with_spaces_can_be_typed(string word, string meant) =>
        Assert.Equal(meant, string.Join(", ", Sight.Meant(word, ["the shop", "village", "walled village", "house 49", "house 51"])));

    /// <summary>A lake behind the wall, which they have on a map. The nearest one may be another as they walk.</summary>
    [Fact]
    public void What_is_on_a_map_is_known_without_being_seen_and_seen_when_it_is() => Play((yard, sight, _) =>
    {
        Lake(Behind);
        sight.Look(yard.Gaze, 1);
        Assert.Empty(Seen(sight));
        Assert.True(sight.Knows("lake", out Sighting known));
        Assert.Equal((false, Behind), (known.InView, known.Thing.Feet));
        Assert.False(sight.Missing(known));

        Lake(Behind with { X = 6 });
        sight.Look(yard.Gaze, 2);
        Assert.True(sight.Knows("lake", out known));
        Assert.Equal(6, known.Thing.Feet.X);

        Lake(Beside);
        sight.Look(yard.Gaze, 3);
        Assert.Equal(["lake"], Seen(sight));
        Assert.True(sight.Came("lake"));

        void Lake(Vector3 at)
        {
            yard.Put("lake", at, new(.5f, .5f), ThingKind.Place);
            yard.Things[^1] = yard.Things[^1] with { OnMap = true };
        }
    });

    private static string[] Seen(Sight sight) => [.. sight.InView.ToArray().Select(thing => thing.Name).Order()];

    private static void Play(Action<Yard, Sight, TestDoors> play, Func<ISpatialService, ISpatialService>? asked = null) => Bed.Run(Yard.Walls, bed =>
    {
        TestDoors doors = new(new Door(1, new(-.7f, 0, -.05f), new(.7f, 3, .05f), Shut: false));
        Yard yard = new();
        play(yard, new Sight(yard, new WalkGround(new Barriers(asked?.Invoke(bed.Engine.Spatial) ?? bed.Engine.Spatial, bed.Session, new ShutDoors(doors), yard))), doors);
    });
}
