using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Places;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Towns;
using RustyWorlds.Walking;
using AllTowns = RustyWorlds.Towns.Towns;
using static RustyWorlds.Tests.Towns.Shire;

namespace RustyWorlds.Tests.Towns;

/// <summary>Spots a game has named, looked at over the real Engine's collision.</summary>
public sealed class SpotCheckTests
{
    private const float North = 0, East = MathF.PI / 2, South = MathF.PI, West = -MathF.PI / 2;

    // A room 6 m by 6 m whose walls are 3 m high, with a door to the south, and a counter across it that is 1 m high.
    private static readonly Solid[] shop = [new(new(-3.2f, 0, -3.2f), new(3.2f, 3, -3)), new(new(-3.2f, 0, -3), new(-3, 3, 3)), new(new(3, 0, -3), new(3.2f, 3, 3)),
        new(new(-3.2f, 0, 3), new(-.6f, 3, 3.2f)), new(new(.6f, 0, 3), new(3.2f, 3, 3.2f)), new(new(-2, 0, -1.6f), new(2, 1, -1))];

    [Fact]
    public void A_good_spot_stays_as_it_was_named_to_the_last_digit() => On(shop, place =>
    {
        // Behind the counter, looking over it at whoever comes in.
        TownSpot keeper = Spot(new(.1f, 0, -2.3f), South);
        Assert.Equal(keeper.At, place.Check(keeper));
    });

    [Fact]
    public void One_in_a_wall_or_a_counter_is_moved_out_of_it_and_no_further_than_a_metre() => On(shop, place =>
    {
        foreach (Vector3 at in new Vector3[] { new(0, 0, -1.3f), new(2.95f, 0, 1), new(-2.9f, 0, 2.9f), new(0, .3f, 0), new(1, -.2f, 1) })
        {
            Spot found = place.Check(Spot(at, North))!.Value;
            Assert.InRange(Vector2.Distance(new(at.X, at.Z), new(found.Feet.X, found.Feet.Z)), 0, 1.001f);
            Assert.Equal(0, found.Feet.Y, .002f);
            Assert.True(place.Ground.Fits(Hamlet.Person, found.Feet), $"{at} came to {found.Feet}");
        }
    });

    [Fact]
    public void Where_nobody_can_stand_anywhere_near_there_is_none() => On([new(new(-3, 0, -3), new(3, 1, 3)), new(new(-3, 2, -3), new(3, 3, 3))], place =>
    {
        // The gap between the two is a metre high.
        Assert.Null(place.Check(Spot(new(0, 1, 0), North)));
        Assert.Null(place.Check(Spot(new(0, 9, 0), North)));
    });

    /// <summary>Wandering #12804: they were left standing with their face to a wall, and in the corner it was worse.</summary>
    [Fact]
    public void Nobody_faces_a_wall_or_a_corner() => On(shop, place =>
    {
        foreach (Vector3 at in new Vector3[] { new(-2.5f, 0, -2.5f), new(2.5f, 0, -2.5f), new(2.5f, 0, 2.5f), new(-2.5f, 0, 2.5f), new(0, 0, 2.5f), new(-2.6f, 0, 0), new(0, 0, .5f) })
            for (int way = 0; way < 16; way++)
            {
                float meant = way * MathF.Tau / 16;
                Spot found = place.Check(Spot(at, meant))!.Value;
                Assert.True(place.Outlook.IsOpen(Hamlet.Person, found.Feet, found.Yaw), $"{at} meant {meant} and looks {found.Yaw}");
                Assert.InRange(FreeAhead(found.Feet, found.Yaw), 1.999f, 100);
            }
        // How far it is to the walls of the room, reckoned without the Engine. Through the door one sees the street.
        static float FreeAhead(Vector3 at, float yaw)
        {
            Vector3 way = Facing.Forward(yaw);
            float x = way.X == 0 ? 100 : ((way.X > 0 ? 3 : -3) - at.X) / way.X, z = way.Z == 0 ? 100 : ((way.Z > 0 ? 3 : -3) - at.Z) / way.Z;
            return way.Z > 0 && z < x && MathF.Abs(at.X + way.X * z) < .6f ? 100 : MathF.Min(x, z);
        }
    });

    [Fact]
    public void In_a_closet_they_look_where_it_is_widest() => On([new(new(-1, 0, -1.8f), new(-.6f, 3, .6f)), new(new(.6f, 0, -1.8f), new(1, 3, .6f)), new(new(-1, 0, .6f), new(1, 3, 1)), new(new(-1, 0, -2.2f), new(1, 3, -1.8f))], place =>
        Assert.Equal(North, place.Check(Spot(Vector3.Zero, East))!.Value.Yaw, .001f));

    [Fact]
    public void Porches_and_upper_floors_are_floors_too() => On([new(new(-2, 0, -2), new(2, .6f, 2)), new(new(-2, 3.4f, -2), new(2, 3.6f, 2))], place =>
    {
        Assert.Equal(.6f, place.Check(Spot(new(0, .6f, 0), South))!.Value.Feet.Y, .002f);
        Assert.Equal(3.6f, place.Check(Spot(new(0, 3.6f, 0), South))!.Value.Feet.Y, .002f);
        // Not down in the street, though that is near.
        Assert.Equal(.6f, place.Check(Spot(new(1.9f, .6f, 0), South))!.Value.Feet.Y, .002f);
    });

    [Fact]
    public void Whoever_is_about_makes_no_difference() => On([], place =>
    {
        TownSpot spot = Spot(new(4, 0, 4), South);
        place.Game.Roster.Make(ActorOrigin.Made("guard"), spot.At);
        place.Game.Roster.Step(1);
        Assert.Equal(spot.At, place.Check(spot));
    });

    /// <summary>Six beds stand along a wall, all of them a little in it. All are moved, and whichever is looked at first, no two come together.</summary>
    [Fact]
    public void No_two_spots_that_are_moved_come_together_in_whatever_order() => On([new(new(-5, 0, -1), new(5, 3, 0))], place =>
    {
        TownSpot[] beds = [.. Enumerable.Range(0, 6).Select(i => new TownSpot($"bed {i}", GuestBed, new Spot(Street, new(i * .7f, 0, .05f), South)))];
        Spot?[] One(IEnumerable<int> order)
        {
            Shire shire = new();
            shire.SpotsOf[(Village, Inn)] = beds;
            Town town = new AllTowns(shire, shire, place.Checks)[Village];
            town.Share(0, Enumerable.Range(0, 6).Select(i => new Seeker(Person(i), [new(GuestBed, Inn)], i)));
            foreach (int i in order) town.SpotOf(Person(i));
            return [.. Enumerable.Range(0, 6).Select(i => town.SpotOf(Person(i)))];
        }
        Spot?[] found = One(Enumerable.Range(0, 6));
        Assert.Equal(found, One(Enumerable.Range(0, 6).Reverse()));
        for (int i = 0; i < 6; i++)
        {
            Assert.True(found[i]!.Value.Feet.Z >= .3f - .002f);
            for (int j = 0; j < i; j++) Assert.InRange(Vector3.Distance(found[i]!.Value.Feet, found[j]!.Value.Feet), .6f - .002f, 9);
        }
    });

    [Fact]
    public void A_bed_stays_where_it_is_when_the_spot_beside_it_is_moved() => On([new(new(-5, 0, -1), new(5, 3, 0))], place =>
    {
        Rest lies = new(Posture.Lies, new(1.4f, .5f, 1), North), sits = new(Posture.Sits, new(4, .45f, 3), South);
        Shire shire = new();
        shire.SpotsOf[(Village, Inn)] =
        [
            new("bed", GuestBed, new Spot(Street, new(0, 0, .05f), South)) { Rest = lies }, new("chair", new GoodFor("sit"), new Spot(Street, new(4, 0, 3.6f), South)) { Rest = sits },
            new("counter", new GoodFor("work"), new Spot(Street, new(-4, 0, 4), South)),
        ];
        shire.Lists[Village] = [new(Inn, "The inn", "inn", [new(GuestBed, 1), new(new GoodFor("sit"), 1), new(new GoodFor("work"), 1)])];
        Town town = new AllTowns(shire, shire, place.Checks)[Village];
        town.Share(0, [new Seeker(Person(1), [new(GuestBed, Inn)]), new Seeker(Person(2), [new(new GoodFor("sit"), Inn)]), new Seeker(Person(3), [new(new GoodFor("work"), Inn)])]);
        Assert.NotEqual(.05f, town.SpotOf(Person(1))!.Value.Feet.Z);
        Assert.Equal((lies, sits, null, null), (town.RestOf(Person(1)), town.RestOf(Person(2)), town.RestOf(Person(3)), town.RestOf(Person(4))));
        Assert.Equal(("bed", "chair", "counter", null), (town.NameOf(Person(1)), town.NameOf(Person(2)), town.NameOf(Person(3)), town.NameOf(Person(4))));
    });

    /// <summary>Whoever wrote the list put four on one point. The first stays there, and the others stand round it, whoever is looked at first.</summary>
    [Fact]
    public void Several_on_one_point_all_get_room_of_their_own() => On([], place =>
    {
        Spot[] One(IEnumerable<int> order)
        {
            Shire shire = new();
            shire.SpotsOf[(Village, Inn)] = [.. Enumerable.Range(0, 4).Select(i => Spot(new(4, 0, 4), South) with { For = GuestBed, Name = $"{i}" })];
            Town town = new AllTowns(shire, shire, place.Checks)[Village];
            town.Share(0, Enumerable.Range(0, 4).Select(i => new Seeker(Person(i), [new(GuestBed, Inn)], i)));
            foreach (int i in order) town.SpotOf(Person(i));
            return [.. Enumerable.Range(0, 4).Select(i => town.SpotOf(Person(i))!.Value)];
        }
        Spot[] found = One([0, 1, 2, 3]);
        Assert.Equal(new Vector3(4, 0, 4), found[0].Feet);
        Assert.Equal(found, One([3, 2, 1, 0]));
        for (int i = 0; i < 4; i++)
            for (int j = 0; j < i; j++) Assert.InRange(Vector3.Distance(found[i].Feet, found[j].Feet), .6f - .002f, 9);
    });

    /// <summary>The upper floor has been shot away. Whoever looked out of the window there doesn't do it from the street.</summary>
    [Fact]
    public void Nobody_falls_to_the_floor_below() => On([], place =>
    {
        Assert.Null(place.Check(Spot(new(0, 2.9f, 0), South)));
        Assert.Equal(0, place.Check(Spot(new(0, .9f, 0), South))!.Value.Feet.Y, .002f);
    });

    /// <summary>A closet half a metre wide. The spot is on open floor in it, and nobody comes out of it through the wall.</summary>
    [Fact]
    public void Where_it_is_too_narrow_nobody_is_moved_through_a_wall() => On([new(new(-.5f, 0, -2), new(-.25f, 3, 2)), new(new(.25f, 0, -2), new(.5f, 3, 2)), new(new(-.5f, 0, -2.2f), new(.5f, 3, -2)), new(new(-.5f, 0, 2), new(.5f, 3, 2.2f))], place =>
        Assert.Null(place.Check(Spot(Vector3.Zero, North))));

    [Fact]
    public void Chairs_that_stand_close_to_each_other_stay_where_they_are() => On([], place =>
    {
        for (int turn = 0; turn < 60; turn++)
        {
            Vector3 one = new(1.37f + turn * .11f, 0, 2.71f), other = one + new Vector3(MathF.Sin(turn * .1f), 0, MathF.Cos(turn * .1f)) * (.4f + turn % 19 * .01f);
            Shire shire = new();
            shire.SpotsOf[(Village, Inn)] = [Spot(one, North) with { For = GuestBed, Name = "one" }, Spot(other, North) with { For = GuestBed, Name = "other" }];
            Town town = new AllTowns(shire, shire, place.Checks)[Village];
            town.LookUpClose(Inn);
            foreach ((Vector3 named, int i) in new[] { (one, 0), (other, 1) })
            {
                town.Share(i, [new Seeker(Person(0), [new(GuestBed, Inn)]), new Seeker(Person(1), [new(GuestBed, Inn)], 1)]);
                Assert.InRange(Vector3.Distance(named, town.SpotOf(Person(i))!.Value.Feet), 0, .002f);
            }
        }
    });

    /// <summary>One is on the inn's porch and one on the green, and both have a foot in the wall of the same recess.</summary>
    [Fact]
    public void Spots_of_two_buildings_dont_come_together_either() => On([new(new(-5, 0, -.4f), new(5, 3, 0)), new(new(-5, 0, .9f), new(-.05f, 3, 3)), new(new(1.05f, 0, .9f), new(5, 3, 3)), new(new(-5, 0, 0), new(-.2f, 3, .9f)), new(new(1.2f, 0, 0), new(5, 3, .9f))], place =>
    {
        foreach (int first in new[] { 0, 1 })
        {
            Shire shire = new();
            shire.SpotsOf[(Village, Inn)] = [Spot(new(0, 0, .5f), South) with { For = GuestBed }];
            shire.SpotsOf[(Village, Building.OpenAir)] = [Spot(new(1, 0, .5f), South) with { For = Well }];
            Town town = new AllTowns(shire, shire, place.Checks)[Village];
            town.Share(0, [new Seeker(Person(0), [new(GuestBed, Inn)]), new Seeker(Person(1), [new(Well)])]);
            Spot? one = town.SpotOf(Person(first)), other = town.SpotOf(Person(1 - first));
            if (one is Spot its && other is Spot theirs) Assert.InRange(Vector3.Distance(its.Feet, theirs.Feet), .6f - .002f, 9);
        }
    });

    /// <summary>In a narrow room several ways are nearly as good as each other, and only some of them are open.</summary>
    [Fact]
    public void An_open_way_is_taken_before_one_that_is_nearly_open() => On([new(new(-3, 0, -1.2799f), new(-1.4875f, 3, 1.2799f)), new(new(1.4875f, 0, -1.2799f), new(3, 3, 1.2799f)), new(new(-3, 0, -3), new(3, 3, -1.2799f)), new(new(-3, 0, 1.2799f), new(3, 3, 3))], place =>
    {
        int open = 0;
        for (int i = 0; i < 400; i++)
        {
            Vector3 at = new(-1.1f + i % 20 * .11f, 0, -.9f + i / 20 * .09f);
            float meant = i * .37f;
            if (!Enumerable.Range(0, 16).Any(way => place.Outlook.IsOpen(Hamlet.Person, at, meant + way * MathF.Tau / 16))) continue;
            open++;
            Assert.True(place.Outlook.IsOpen(Hamlet.Person, at, place.Outlook.From(Hamlet.Person, at, meant)), $"{at}, meant {meant}");
        }
        Assert.InRange(open, 50, 400);
    });

    /// <summary>A doorstep beside which barrels stand: whoever comes out stands clear of them, on the porch, and with their back to the house.</summary>
    [Fact]
    public void A_doorstep_is_clear_of_barrels() => On([new(new(-3, 0, -6), new(3, 3, 0)), new(new(-1, 0, 0), new(1, .3f, 1.6f)), new(new(.2f, .3f, .1f), new(.9f, 1.3f, .8f))], place =>
    {
        Shire shire = new();
        shire.Plans[Village] = new TownPlan([new Site(Home, [new(-3, -6), new(3, -6), new(3, 0), new(-3, 0)], .3f, 3, [new TownDoor("front", new Spot(Street, new(0, .3f, .5f), South))])], [], []);
        Spot step = new AllTowns(shire, shire, place.Checks)[Village].Doorstep(Home, "front")!.Value;
        Assert.True(place.Ground.Fits(Hamlet.Person, step.Feet));
        Assert.Equal(.3f, step.Feet.Y, .002f);
        Assert.Equal(South, MathF.Abs(step.Yaw), .001f);
        Assert.InRange(step.Feet.Z, .3f, 1.6f);
    });

    [Fact]
    public void A_wagons_spot_has_room_for_the_wagon() => On(shop, place =>
    {
        BodySize wagon = new(1.2f, 2.2f);
        Assert.NotNull(place.Check(Spot(new(10, 0, 10), North) with { Size = wagon }));
        Assert.Null(place.Check(Spot(new(-2.2f, 0, -2.3f), North) with { Size = wagon }));
    });

    private const string Street = "street";

    private static TownSpot Spot(Vector3 at, float yaw) => new("it", Chair, new Spot(Street, at, yaw), Size: Hamlet.Person);

    private static void On(Solid[] solids, Action<Yard> test) => Walking.Bed.Run(solids, bed => test(new Yard(bed)));

    private sealed class Yard
    {
        internal Yard(Walking.Bed bed)
        {
            Atlas atlas = new();
            atlas.Outermost(Street);
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            (Game, Ground, Outlook) = (new Hamlet { Atlas = atlas }, new WalkGround(barriers), new Outlook(barriers));
            Checks = new SpotCheck(Game.Roster, new ClearSpots(atlas, Game.Roster, Ground), Ground);
        }

        internal Hamlet Game { get; }
        internal WalkGround Ground { get; }
        internal Outlook Outlook { get; }
        internal SpotCheck Checks { get; }

        internal Spot? Check(TownSpot spot) => Checks.Check(spot, _ => true);
    }
}
