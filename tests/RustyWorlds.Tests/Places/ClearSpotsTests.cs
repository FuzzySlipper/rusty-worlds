using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Places;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Places;

/// <summary>
/// Where someone is set down, over the real Engine's collision. Whether they stand there is for the Engine's own body to say: put
/// there, it has to be on the ground at once and stay where it is.
/// </summary>
public sealed class ClearSpotsTests
{
    private const string Street = "street", House = "house";
    private static readonly BodySize Person = Hamlet.Person, Crouched = new(.3f, 1.1f);

    /// <summary>Dagger #9694: a marker is a point on a floor, a little over it or a little under, indoors as well as out.</summary>
    [Theory]
    [InlineData(0, 0f)]
    [InlineData(-.3f, 0f)]
    [InlineData(.4f, 0f)]
    [InlineData(2.9f, 0f)]
    [InlineData(.03f, .03f)]
    [InlineData(3.6f, null)]
    [InlineData(-1, null)]
    public void A_marker_is_a_point_by_the_floor_and_whoever_arrives_stands_on_it(float marker, float? stands) => On(place =>
    {
        // Through the ceiling of the house nobody comes, and there is one of these for a cellar as for a street.
        Spot? at = place.Spots.Near(place.Player, new Spot(House, new(-6.8f, marker, -7.3f), .6f), Person);
        Assert.Equal(stands is float floor ? new Spot(House, new(-6.8f, floor, -7.3f), .6f) : null, at);
        if (at is Spot there) place.StandsStill(there, Person);
    }, new Solid(new(-10, 4.2f, -10), new(-4, 4.4f, -4)));

    /// <summary>
    /// Dagger #9824 and #11212: the hill has grown over the spot since it was written down. The player is raised onto it, and so is
    /// somebody met on the road. Where the game doesn't say how its land lies nobody is set down under it either.
    /// </summary>
    [Fact]
    public void Nobody_arrives_under_a_hillside() => On(place =>
    {
        place.Bed.LaySlope();
        Spot under = new(Street, new(2, .5f, 0));
        Assert.Null(place.Spots.Near(place.Player, under, Person));
        ClearSpots knows = new(place.Game.Atlas!, place.Game.Roster, place.Ground) { OpenGround = spot => spot.Place == Street ? (20 - spot.Feet.Z) / 10 : null };
        Spot at = knows.Near(place.Player, under, Person)!.Value;
        Assert.InRange(Vector3.Distance(new(2, 2, 0), at.Feet), 0, .002f);
        place.StandsStill(at, Person);

        place.Game.FindsRoom = (who, near, body) => knows.Near(who, near, body);
        ActorId met = place.Game.Roster.Make(ActorOrigin.Made("guard"), under with { Feet = new(5, .2f, 4) });
        place.Game.Roster.Step(1);
        Assert.InRange(Vector3.Distance(new(5, 1.6f, 4), place.Game.Roster.StandingOf(met).Feet), 0, .002f);
    });

    /// <summary>
    /// Dagger #10838: a spot in the street that a house has been built over, wholly or in part. They stand beside it and not on
    /// its roof, nor on the eave over the street.
    /// </summary>
    [Theory]
    [InlineData(3.9f, 7)]
    [InlineData(4.6f, 7)]
    [InlineData(7, 9.2f)]
    public void Nobody_arrives_on_a_roof_who_meant_the_street(float x, float z) => On(place =>
    {
        WalkGrid grid = place.Bed.Grid(1, new(-19, -1, -19), new(19, 6, 19));
        // The house is a hollow shell to the Engine, so the game says that a street is where one can walk to from its middle.
        ClearSpots spots = new(place.Game.Atlas!, place.Game.Roster, place.Ground) { Accepts = (_, at) => grid.Joined(new(.25f, 0, .25f), at.Feet, 8192) };
        Spot at = spots.Near(place.Player, new Spot(Street, new(x, 0, z)), Person)!.Value;
        Assert.InRange(at.Feet.Y, -.001f, .001f);
        Assert.False(at.Feet.X is > 3.7f and < 10.3f && at.Feet.Z is > 3.7f and < 10.3f, $"{at.Feet}");
        Assert.InRange(Vector3.Distance(at.Feet, new(x, 0, z)), .1f, 2.2f);
        place.StandsStill(at, Person);
    }, new Solid(new(4, 0, 4), new(10, 3, 10)), new Solid(new(3, 2.4f, 4), new(4, 2.6f, 10)));

    /// <summary>
    /// Dagger #10868: under a low ceiling someone who crouches fits, with their feet on the floor, and someone who stands is set down beside it. A
    /// spot is where the feet are, so neither is half a body too high or too low.
    /// </summary>
    [Fact]
    public void Someone_crouching_arrives_crouching_and_someone_standing_beside_the_low_ceiling() => On(place =>
    {
        Spot low = new(Street, new(6, -.2f, 6));
        Spot crouching = place.Spots.Near(place.Player, low, Crouched)!.Value;
        Assert.Equal(new Vector3(6, 0, 6), crouching.Feet);
        place.StandsStill(crouching, Crouched, CharacterStance.Crouched);
        Spot standing = place.Spots.Near(place.Player, low, Person)!.Value;
        Assert.False(standing.Feet.X is > 4.7f and < 7.3f && standing.Feet.Z is > 4.7f and < 7.3f, $"{standing.Feet}");
        place.StandsStill(standing, Person);
        // Where the ceiling reaches further than anyone looks there is no room for them at all.
        Assert.Null(new ClearSpots(place.Game.Atlas!, place.Game.Roster, place.Ground) { Within = 1 }.Near(place.Player, low, Person));
    }, new Solid(new(5, 1.3f, 5), new(7, 1.6f, 7)));

    /// <summary>
    /// A spot in a passage that is too low for them. They are set down at one of its ends, and not behind the wall beside them, though that is
    /// nearer.
    /// </summary>
    [Fact]
    public void Someone_too_tall_for_a_passage_is_set_down_at_an_end_of_it() => On(place =>
    {
        foreach (float along in new[] { -.9f, .2f, .9f })
        {
            Spot inside = new(Street, new(along, 0, 7.1f));
            Assert.Equal(inside, place.Spots.Near(place.Player, inside, Crouched));
            Spot at = place.Spots.Near(place.Player, inside, Person)!.Value;
            Assert.True(MathF.Abs(at.Feet.X) > 1.8f && MathF.Abs(at.Feet.Z - 7.1f) < 1.6f, $"{at.Feet}");
            Assert.Equal(along < 0, at.Feet.X < 0);
            place.StandsStill(at, Person);
        }
    }, new Solid(new(-1.5f, 0, 6.2f), new(1.5f, 1.8f, 6.4f)), new Solid(new(-1.5f, 0, 7.8f), new(1.5f, 1.8f, 8)), new Solid(new(-1.5f, 1.3f, 6.4f), new(1.5f, 1.6f, 7.8f)));

    /// <summary>
    /// A spot named by the land around it is asked about in the place it lies in, so nobody is raised out of a cellar into the street
    /// over it, and the game is told of the cellar.
    /// </summary>
    [Fact]
    public void The_game_is_asked_about_the_innermost_place() => On(place =>
    {
        Atlas atlas = place.Game.Atlas!;
        atlas.Joined("cellar", atlas[Street], new Bounds(new(0, 0, 0), new(6, 3, 6)), new(0, -4, 0));
        List<Spot> asked = [];
        ClearSpots spots = new(atlas, place.Game.Roster, place.Ground)
        {
            OpenGround = at => at.Place == Street ? 0 : null,
            Accepts = (_, at) => { asked.Add(at); return true; },
        };
        Assert.Equal(new Vector3(3.3f, -4, 2.8f), spots.Near(place.Player, new Spot(Street, new(3.3f, -3.8f, 2.8f)), Person)!.Value.Feet);
        Assert.Equal(new Spot("cellar", new(3.3f, 0, 2.8f)), Assert.Single(asked));
        Assert.Equal(new Vector3(8.2f, 0, 2.8f), spots.Near(place.Player, new Spot(Street, new(8.2f, -.8f, 2.8f)), Person)!.Value.Feet);
    }, new Solid(new(-1, -4.5f, -1), new(7, -4, 7)));

    /// <summary>
    /// Dagger #11109: company is set down on clear floor or not at all. In a hall each has a spot of their own, and in a cell with room for one
    /// nobody is put on the other side of its wall.
    /// </summary>
    [Fact]
    public void Company_is_set_down_on_clear_floor_or_not_at_all() => On(place =>
    {
        List<Arrival> taken = [];
        for (int i = 0; i < 12; i++) Arrive(new Spot(Street, new(-8, 0, 8)));
        Assert.Equal(12, taken.Count);
        for (int i = 0; i < taken.Count; i++)
            for (int j = 0; j < i; j++) Assert.True(Vector3.Distance(taken[i].At.Feet, taken[j].At.Feet) > 2 * Person.Radius);
        taken.Clear();
        for (int i = 0; i < 3; i++) Arrive(new Spot(Street, new(7, 0, 7)));
        Assert.Equal(new Vector3(7, 0, 7), Assert.Single(taken).At.Feet);

        // Somebody who stands there already is as much in the way, and somebody who lies there isn't.
        ActorId guard = place.Game.Roster.Make(ActorOrigin.Made("guard"), new Spot(Street, new(0, 0, -5)));
        place.Game.Roster.Step(1);
        Assert.NotEqual(new Vector3(0, 0, -5), place.Spots.Near(place.Player, new Spot(Street, new(0, 0, -5)), Person)!.Value.Feet);
        place.Game.Harm.Hurt(guard, Blow.Everything("a fall"));
        Assert.Equal(new Vector3(0, 0, -5), place.Spots.Near(place.Player, new Spot(Street, new(0, 0, -5)), Person)!.Value.Feet);

        void Arrive(Spot by)
        {
            Traveller who = new(new ActorId((ulong)(100 + taken.Count)), Person);
            if (place.Spots.Near(who.Who, by, Person, taken) is not Spot at) return;
            place.StandsStill(at, Person);
            taken.Add(new Arrival(who, at));
        }
    }, new Solid(new(6.4f, 0, 6.2f), new(7.6f, 3, 6.4f)), new Solid(new(6.4f, 0, 7.6f), new(7.6f, 3, 7.8f)), new Solid(new(6.2f, 0, 6.2f), new(6.4f, 3, 7.8f)), new Solid(new(7.6f, 0, 6.2f), new(7.8f, 3, 7.8f)));

    /// <summary>The street was meant and it is full, so they stand further along it, and not in the house whose door is open beside them.</summary>
    [Fact]
    public void Nobody_who_meant_the_street_is_set_down_in_the_house_beside_it() => On(place =>
    {
        List<Arrival> taken = [];
        for (int i = 0; i < 20; i++)
        {
            Traveller who = new(new ActorId((ulong)(100 + i)), Person);
            Spot at = place.Spots.Near(who.Who, new Spot(Street, new(-3.8f, 0, -7)), Person, taken)!.Value;
            Assert.Equal(Street, place.Game.Atlas!.At(at).Name);
            taken.Add(new Arrival(who, at));
        }
    });

    /// <summary>
    /// Dagger #11459 and #12156: the markers of a cellar's people hang over its floor. They stand on it before anyone's mind is asked
    /// for a first step. One who was moved and saved stands to the last digit where they stood.
    /// </summary>
    [Fact]
    public void Enemies_stand_on_the_floor_before_their_first_step_and_saved_ones_where_they_stood() => On(place =>
    {
        ActorOrigin rat = ActorOrigin.Seeded(Street, "guard"), thief = ActorOrigin.Seeded(Street, "captain");
        Placing[] people = [new(rat, new Spot(Street, new(5, 1.1f, 5))), new(thief, new Spot(Street, new(8, .7f, 5)))];
        Hamlet game = place.Game;
        Come(game);
        Assert.Equal((new Vector3(5, 0, 5), new Vector3(8, 0, 5)), (Feet(game, rat), Feet(game, thief)));
        // One is hurt and walks a little, and a body at rest hangs a hair over the floor. Of the other there is nothing to save.
        game.Harm.Hurt(game.Ledger.Know(thief), new Blow(1, "a stone"));
        game.Roster.Walk(game.Ledger.Know(thief), new(8.123f, .0123f, 5.456f), .3f);
        LedgerState<Kept, string> saved = game.Ledger.Read();
        Assert.Equal(game.Ledger.Know(thief), Assert.Single(saved.Entries).Id);

        Hamlet again = place.Another(saved, game.Roster.Now);
        Come(again);
        Assert.Equal(new Vector3(5, 0, 5), Feet(again, rat));
        Assert.Equal(game.Roster.Where(game.Ledger.Know(thief)), again.Roster.Where(again.Ledger.Know(thief)));

        void Come(Hamlet game)
        {
            List<float> heights = [];
            game.MindOf = _ => new Looks(heights);
            game.Roster.Belong(Street, people);
            for (int i = 1; i <= 30; i++)
            {
                game.Roster.Step(game.Roster.Now + 1 / 60d);
                game.Minds.Step(1 / 60f);
            }
            Assert.InRange(heights.Count, 2, 60);
            Assert.InRange(heights.Min(), 0, .001f);
            Assert.InRange(heights.Max(), 0, .013f);
        }

        static Vector3 Feet(Hamlet game, ActorOrigin who) => game.Roster.Where(game.Ledger.Know(who))!.Value.Feet;
    });

    /// <summary>Asks for nothing, and writes down how high it stands each time it is asked.</summary>
    private sealed class Looks(List<float> heights) : IMind
    {
        public Wish Choose(Knowing knowing)
        {
            heights.Add(knowing.Here.Feet.Y);
            return default;
        }

        public void Told(in News news) { }
    }

    /// <summary>A street with a house joined to it, on a floor that is level at 0, and these boxes.</summary>
    private static void On(Action<Yard> test, params Solid[] solids) => Bed.Run(solids, bed => test(new Yard(bed)));

    private sealed class Yard
    {
        internal Yard(Bed bed)
        {
            Bed = bed;
            Ground = new WalkGround(new Barriers(bed.Engine.Spatial, bed.Session));
            Game = Another(null);
            Player = Game.Ledger.Know(ActorOrigin.Named("captain"));
            Spots = new ClearSpots(Game.Atlas!, Game.Roster, Ground);
        }

        internal Bed Bed { get; }
        internal WalkGround Ground { get; }
        internal Hamlet Game { get; }
        internal ActorId Player { get; }
        internal ClearSpots Spots { get; }

        internal Hamlet Another(LedgerState<Kept, string>? saved, double now = 0)
        {
            Atlas atlas = new();
            Place street = atlas.Outermost(Street);
            atlas.Joined(House, street, new Bounds(new(-10, -1, -10), new(-4, 4, -4)));
            Hamlet game = new(saved, now) { Atlas = atlas };
            ClearSpots spots = new(atlas, game.Roster, Ground);
            game.FindsRoom = (who, near, body) => spots.Near(who, near, body);
            return game;
        }

        /// <summary>Puts the Engine's own body there. It is on the ground at the first step, and hardly moves in half a second.</summary>
        internal void StandsStill(Spot at, BodySize size, CharacterStance stance = CharacterStance.Standing)
        {
            CharacterControllerConfig body = Bed.Body with { Shape = Bed.Body.Shape with { CrouchedHeight = Crouched.Height } };
            Vector3 middle = Game.Roster.InScene(at.Place, at.Feet) + Vector3.UnitY * (size.Height / 2 + body.Shape.ContactSkin), now = middle;
            CharacterMotion motion = new(Vector3.Zero, Vector3.Zero, false, stance, 0, 0, 0, false, 0, Vector3.Zero, Vector3.Zero, Quaternion.Identity, Vector3.Zero, middle.Y, middle.Y, 0, 0);
            for (uint i = 1; i <= 30; i++)
            {
                CharacterStepReceipt step = Bed.Engine.Spatial.ProposeCharacterStep(new CharacterStepRequest(Bed.Session, now, motion, default, default, default, body,
                    new CharacterControllerCommand(Vector2.Zero, 0, false, false, stance == CharacterStance.Crouched, Vector3.Zero, Vector3.Zero, 1 / 60f, i)));
                (now, motion) = (step.Transform.Translation, step.Motion);
                Assert.True(motion.Grounded, $"in the air at {at.Feet} in step {i}");
                Assert.Equal(stance, motion.Stance);
            }
            Assert.InRange(Vector3.Distance(middle, now), 0, .06f);
        }
    }
}
