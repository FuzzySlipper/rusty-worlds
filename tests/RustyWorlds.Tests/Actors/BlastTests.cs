using System.Numerics;
using RustyWorlds.Actors;
using Rusty.Engine;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using Seen = RustyWorlds.Tests.Developing.Seen;

namespace RustyWorlds.Tests.Actors;

/// <summary>Whom a blast meets, how much of it reaches them past the walls, and what it sets off.</summary>
public sealed class BlastTests
{
    private const float Reach = 4;

    /// <summary>In the middle all of it, at the edge nothing, counted to somebody's skin. A game that wants it equally strong everywhere says so.</summary>
    [Fact]
    public void Less_reaches_whoever_is_further_off()
    {
        (Hamlet game, Powder powder) = Field();
        ActorId close = Put(game, 0, .2f), half = Put(game, 0, -2.3f), far = Put(game, 0, 4.2f), out_ = Put(game, 0, -4.4f);
        powder.Goes(new(0, 1, 0));
        Assert.Equal(1, powder.Share(close), .001f);
        Assert.Equal(.5f, powder.Share(half), .001f);
        Assert.Equal(.025f, powder.Share(far), .001f);
        Assert.Equal((10, 15, 20), (game.LifeOf(close), Math.Round(game.LifeOf(half), 2), game.LifeOf(out_)));
        powder.Goes(new(0, 1, 0), powder.Barrel with { Even = true });
        Assert.Equal((1, 1), (powder.Share(half), powder.Share(far)));
    }

    /// <summary>Friends, whoever it belongs to and whoever only stands about. The game is asked about each, and says no for those it spares.</summary>
    [Fact]
    public void It_meets_everybody_whom_the_game_doesnt_spare()
    {
        (Hamlet game, Powder powder) = Field();
        ActorId thrower = Put(game, 0, 1.3f), friend = Put(game, 1.3f, 0), spared = Put(game, -1.3f, 0);
        powder.Spares = who => who == spared;
        powder.Goes(new(0, 1, 0), by: thrower);
        Assert.Equal((12.5, 12.5, 20), (Math.Round(game.LifeOf(thrower), 2), Math.Round(game.LifeOf(friend), 2), game.LifeOf(spared)));
        Assert.Equal([thrower, friend, spared], powder.Met.Select(one => one.Who!.Value).Order());
        Assert.True(powder.Met.Single(one => one.Who == spared).Spared);
    }

    /// <summary>Whoever belongs to it is named as the one who did it, and it may be nobody. Whom nothing may kill goes down and lives.</summary>
    [Fact]
    public void It_is_somebodys_or_nobodys_and_the_protected_live()
    {
        (Hamlet game, Powder powder) = Field();
        ActorId thrower = Put(game, 0, 9), one = Put(game, 0, .5f), safe = Put(game, .5f, 0), other = Put(game, 0, -20.5f);
        game.Safe = who => who == safe;
        powder.Harm = 90;
        powder.Goes(new(0, 1, 0), by: thrower);
        powder.Goes(new(0, 1, -20));
        Assert.Contains($"{one} Dead by {thrower}: barrel", game.Told);
        Assert.Contains($"{safe} Down by {thrower}: barrel", game.Told);
        Assert.Contains($"{other} Dead by nobody: barrel", game.Told);
        Assert.Equal(Fate.Down, game.Ledger.FateOf(safe));
    }

    /// <summary>A third for each of head, chest and feet that it gets to.</summary>
    [Theory]
    [InlineData(.5f, 2)]
    [InlineData(1.2f, 1)]
    [InlineData(2.5f, 0)]
    public void A_wall_takes_it_off(float high, int thirds)
    {
        (Hamlet game, Powder powder) = Field();
        ActorId behind = Put(game, 0, -2.3f), open = Put(game, 0, 2.3f);
        game.Walls.Add((new(-5, 0, -1.7f), new(5, high, -1.5f)));
        powder.Goes(new(0, 1, 0));
        Assert.Equal(.5f * thirds / 3, powder.Share(behind), .001f);
        Assert.Equal(.5f, powder.Share(open), .001f);
        Assert.Equal(20 - 10 * .5 * thirds / 3, game.LifeOf(behind), 3);
    }

    /// <summary>It lies on the floor or against a wall, and looks out from a little in front of that.</summary>
    [Fact]
    public void What_it_burst_on_doesnt_shut_everybody_out()
    {
        (Hamlet game, Powder powder) = Field();
        ActorId who = Put(game, 0, 2.3f);
        game.Walls.Add((new(-9, -1, -9), new(9, 0, 9)));
        game.Walls.Add((new(-9, 0, -1), new(9, 3, 0)));
        powder.Goes(new(0, 0, .05f));
        Assert.InRange(powder.Share(who), .5f, .52f);
        game.Blasts!.GoesOff(new Burst(powder.Barrel, Hamlet.Gate, new(0, 1, 0)) { Off = Vector3.UnitZ });
        Assert.Equal(.5f, powder.Share(who), .001f);
    }

    /// <summary>A shot that bursts where it ended, on the Engine's own wall: whoever stands before that gets it, and whoever stands behind it doesn't.</summary>
    [Fact]
    public void A_shot_bursts_on_what_it_met() => Walking.Bed.Run([new(new(-8, 0, -5.4f), new(8, 3, -5))], bed =>
    {
        (Hamlet game, Powder powder) = Field(new Barriers(bed.Engine.Spatial, bed.Session));
        ActorId archer = Put(game, 0, 0), before = Put(game, 1.5f, -4), behind = Put(game, 0, -6);
        Assert.True(game.Strikes.Begin(archer, "shoot", -Vector3.UnitZ));
        while (game.Ended.Count == 0) game.Strikes.Step(1 / 60f);
        game.Blasts!.GoesOff(Burst.Where(game.Ended[0], powder.Barrel));
        Assert.Equal((archer, -Vector3.UnitZ * 5), (powder.Went[0].By!.Value, powder.Went[0].At with { Y = 0 }));
        Assert.True(powder.Share(before) > .5f);
        Assert.Equal((0, 20), (powder.Share(behind), game.LifeOf(behind)));
    });

    /// <summary>A game may have a thin wall let some of it by. It is told how thick that is and what is left.</summary>
    [Fact]
    public void Some_of_it_gets_through_a_thin_wall()
    {
        (Hamlet game, Powder powder) = Field();
        ActorId who = Put(game, 0, -2.3f);
        game.Walls.Add((new(-5, 0, -.6f), new(5, 3, -.5f)));
        game.Walls.Add((new(-5, 0, -1.6f), new(5, 3, -1.5f)));
        // Slanted looks go through a little more of it.
        powder.Through = force => new(.2f, force * .5f);
        powder.Goes(new(0, 1, 0));
        Assert.Equal(.125f, powder.Share(who), .001f);
        powder.Through = force => force < 1 ? null : new(.2f, .5f);
        powder.Goes(new(0, 1, 0));
        Assert.Equal(0, powder.Share(who));
    }

    /// <summary>Everybody is judged by the walls as they stood, though the game takes one away while the first is hurt.</summary>
    [Fact]
    public void Nobody_is_hit_through_a_hole_that_it_has_just_made()
    {
        (Hamlet game, Powder powder) = Field();
        ActorId first = Put(game, 0, 1), behind = Put(game, 0, -2.3f);
        game.Walls.Add((new(-5, 0, -1.7f), new(5, 3, -1.5f)));
        game.OnHurt = _ => game.Walls.Clear();
        powder.WhenOver = () => Assert.Equal(20, game.LifeOf(behind));
        powder.Goes(new(0, 1, 0));
        Assert.True(game.LifeOf(first) < 20);
        Assert.Equal((20, 1), (game.LifeOf(behind), powder.Over));
        powder.WhenOver = null;
        powder.Goes(new(0, 1, 0));
        Assert.True(game.LifeOf(behind) < 20);
    }

    /// <summary>Three barrels in a row and one behind a wall. Each bursts once, a moment after the one that set it off, and all of it is the doing of whoever began.</summary>
    [Fact]
    public void One_sets_off_the_next_and_it_all_belongs_to_whoever_began()
    {
        (Hamlet game, Powder powder) = Field();
        ActorId shooter = Put(game, 0, 15), last = Put(game, 9, 0);
        for (int i = 0; i < 3; i++) Barrel(game, 1 + (ulong)i, 3 * i, 0);
        Barrel(game, 9, 0, -2.5f);
        game.Walls.Add((new(-2, 0, -1.2f), new(2, 3, -1)));
        // Each is as solid as a wall.
        game.Walls.AddRange(game.Seals.Select(one => (one.Min, one.Max)));
        powder.SetsOff = thing => new(powder.Barrel, .1f);
        powder.WhenOver = () =>
        {
            Breakable gone = powder.Went[^1].Thing!.Value;
            game.Seals.RemoveAll(one => one.Key == gone.Key);
            game.Walls.RemoveAll(one => one.Min == gone.Min);
        };
        game.Blasts!.GoesOff(new Burst(powder.Barrel, Hamlet.Gate, Middle(game.Seals[0]), shooter) { Thing = game.Seals[0] });
        Assert.Equal((1, 1), (powder.Over, game.Blasts.Lit.Length));
        Assert.Equal(2ul, game.Blasts.Lit[0].Thing!.Value.Key);
        for (int i = 0; i < 7; i++) game.Strikes.Step(1 / 60f);
        Assert.Equal(2, powder.Over);
        for (int i = 0; i < 60; i++) game.Strikes.Step(1 / 60f);
        Assert.Equal([1ul, 2, 3], powder.Went.Select(one => one.Thing!.Value.Key));
        Assert.All(powder.Went, one => Assert.Equal(shooter, one.By));
        Assert.Equal(0, game.Blasts.Lit.Length);
        Assert.True(game.LifeOf(last) < 20);
    }

    /// <summary>
    /// The second of three is shot at while it burns already because of the first. It goes off there and then, once, and still belongs to whoever set off the first. One
    /// that is thrown beside them, before or after it in the list, goes on as if nothing had been taken out.
    /// </summary>
    [Fact]
    public void One_that_burns_already_goes_off_once_and_is_still_of_whoever_began()
    {
        (Hamlet game, Powder powder) = Field();
        ActorId first = Put(game, 0, 15), second = Put(game, 3, 15);
        for (int i = 0; i < 3; i++) Barrel(game, 1 + (ulong)i, 3 * i, 0);
        powder.SetsOff = _ => new(powder.Barrel, .2f);
        powder.WhenOver = () => game.Seals.RemoveAll(one => one.Key == powder.Went[^1].Thing?.Key);
        Breakable next = game.Seals[1];
        game.Blasts!.Lights(new Lit(powder.Barrel, Hamlet.Gate, new(40, 5, 0), null) { Fuse = .5f });
        GoesOff(game.Seals[0], first);
        game.Blasts.Lights(new Lit(powder.Barrel, Hamlet.Gate, new(50, 5, 0), null) { Fuse = .5f });
        game.Strikes.Step(1 / 60f);
        Assert.Equal((1, 3), (powder.Over, game.Blasts.Lit.Length));
        GoesOff(next, second);
        Assert.Equal((2, 3), (powder.Over, game.Blasts.Lit.Length));
        for (int i = 0; i < 28; i++) game.Strikes.Step(1 / 60f);
        Assert.Equal([1ul, 2, 3], powder.Went.Select(one => one.Thing!.Value.Key));
        Assert.All(powder.Went, one => Assert.Equal(first, one.By));
        for (int i = 0; i < 2; i++) game.Strikes.Step(1 / 60f);
        Assert.Equal((5, 0), (powder.Over, game.Blasts.Lit.Length));

        void GoesOff(Breakable barrel, ActorId by) => game.Blasts!.GoesOff(new Burst(powder.Barrel, Hamlet.Gate, Middle(barrel), by) { Thing = barrel });
    }

    /// <summary>One that goes off in the middle of a step sets off another that burns, wherever that stands in the list. Everything else burns for exactly its own time.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_taken_out_in_the_middle_of_a_step_costs_no_other_its_time(bool before)
    {
        (Hamlet game, Powder powder) = Field();
        Breakable barrel = new(7, new(-.3f, 0, 20), new(.3f, .9f, 20.6f));
        if (before) Lights(new(Middle(barrel).X, .45f, 20.3f), 5, barrel);
        Lights(new(0, 5, -20), .25f);
        if (!before) Lights(new(Middle(barrel).X, .45f, 20.3f), 5, barrel);
        Lights(new(60, 5, 0), 1);
        powder.WhenOver = () =>
        {
            if (powder.Over > 1) return;
            game.Blasts!.GoesOff(new Burst(powder.Barrel, Hamlet.Gate, Middle(barrel)) { Thing = barrel });
            // What begins to burn now has its whole time from the next step on.
            Lights(new(80, 5, 0), 1);
        };
        for (int i = 0; i < 15; i++) game.Strikes.Step(1 / 60f);
        Assert.Equal(2, powder.Over);
        Assert.Equal([.75f, 1], game.Blasts!.Lit.ToArray().Select(one => MathF.Round(one.Fuse, 3)));

        void Lights(Vector3 at, float fuse, Breakable? thing = null) => Assert.True(game.Blasts!.Lights(new Lit(powder.Barrel, Hamlet.Gate, at, null) { Fuse = fuse, Thing = thing }));
    }

    /// <summary>They are thrown away from it, the further the more of it they got, and only whoever got enough of it staggers.</summary>
    [Fact]
    public void It_pushes_away_and_those_close_by_stagger()
    {
        (Hamlet game, Powder powder) = Field();
        ActorId close = Put(game, .8f, 0), far = Put(game, 0, -3.3f);
        List<Impact<BlowAt>> hits = [];
        game.Steps = new() { Push = (ref Impact<BlowAt> hit) => hits.Add(hit) };
        powder.Goes(new(0, .1f, 0));
        Impact<BlowAt> near = hits.Single(hit => hit.Of.Met == close), off = hits.Single(hit => hit.Of.Met == far);
        Assert.Equal((ActorId.Nobody, HitDoes.Stagger, HitDoes.Flinch), (near.Of.By, near.Does, off.Does));
        Assert.Equal(new Vector3(2 * .875f, 0, 0), near.Moves, new Close(.01f));
        Assert.Equal(new Vector3(0, 0, -2 * .25f), off.Moves, new Close(.01f));
    }

    /// <summary>In a place that lies elsewhere in the scene it is the same, things and all.</summary>
    [Fact]
    public void It_goes_by_the_place_it_is_in()
    {
        (Hamlet game, Powder powder) = Field();
        game.Offset = new(100, 0, 50);
        ActorId who = Put(game, 0, 2.3f);
        Breakable barrel = new(4, new(101, 0, 49.7f), new(101.6f, .9f, 50.3f));
        game.Seals.Add(barrel);
        powder.SetsOff = _ => new(powder.Barrel, .1f);
        powder.Goes(new(0, 1, 0));
        Assert.Equal(.5f, powder.Share(who), .001f);
        Assert.Equal(new Vector3(1.3f, .45f, 0), game.Blasts!.Lit[0].At, new Close(.001f));
        for (int i = 0; i < 20; i++) game.Strikes.Step(1 / 60f);
        Assert.Equal((2, true), (powder.Over, powder.Share(who) > .3f));
    }

    /// <summary>What a developer sees of it: each look in the colour of what came of it, and in words how much reached whom. And what still burns.</summary>
    [Fact]
    public void It_is_drawn_with_how_much_reached_whom()
    {
        (Hamlet game, Powder powder) = Field();
        Put(game, 0, 2.3f);
        ActorId behind = Put(game, 0, -2.3f), spared = Put(game, 1.3f, 0);
        powder.Spares = who => who == spared;
        game.Walls.Add((new(-5, 0, -1.7f), new(5, 3, -1.5f)));
        Seen seen = new(new BlastsOverlay(game.Blasts!, game.Roster));
        seen.Overlays.Switch("blasts", true);
        seen.Draw(place: Hamlet.Gate, at: new(0, 0, 9));
        Assert.Empty(seen.Sets["blasts"]);
        powder.Goes(new(0, 1, 0));
        game.Blasts!.Lights(new Lit(powder.Barrel, Hamlet.Gate, new(5, 1, 0), null) { Fuse = 1.5f });
        seen.Draw(place: Hamlet.Gate, at: new(0, 0, 9));
        Assert.Equal(["0% at 2.0 m", "5 health", "50% at 2.0 m", "barrel, 1.5 s", "nothing", "nothing", "spared"], seen.Words("blasts").Order(StringComparer.Ordinal));
        Assert.Equal(0, powder.Share(behind));
        Assert.Equal(3, seen.Of("blasts", Ink.Fine).Count(one => one.Shape == OverlayShape.Segment && one.B.Z > 2));
        Assert.Contains(seen.Of("blasts", Ink.Refused), one => one.Shape == OverlayShape.Segment && MathF.Abs(one.B.Z + 1.5f) < .01f);
        // Whoever stands in it reads their own share at the edge of the view.
        seen.Draw(place: Hamlet.Gate, at: new(0, 0, 2.3f), fromWithin: true);
        Assert.Contains("The last blast: 50% at 2.0 m, 5 health", seen.Words("blasts"));
    }

    internal static (Hamlet, Powder) Field(Barriers? barriers = null, Hamlet? game = null)
    {
        game ??= new Hamlet(barriers: barriers);
        Powder powder = new();
        game.Blasts = new Blasts(game.Strikes, powder);
        powder.Blasts = game.Blasts;
        return (game, powder);
    }

    internal static ActorId Put(Hamlet game, float x, float z, string kind = "captain")
    {
        ActorId who = game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, new Vector3(x, 0, z)));
        game.Roster.Step(game.Roster.Now);
        return who;
    }

    private static void Barrel(Hamlet game, ulong key, float x, float z) => game.Seals.Add(new Breakable(key, new(x - .3f, 0, z - .3f), new(x + .3f, .9f, z + .3f)));
    private static Vector3 Middle(Breakable thing) => (thing.Min + thing.Max) / 2;

    internal sealed class Close(float by) : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 one, Vector3 other) => Vector3.Distance(one, other) <= by;
        public int GetHashCode(Vector3 one) => 0;
    }

    /// <summary>What a test's powder does: ten times as much harm as there is of it, and whatever else the test says.</summary>
    internal sealed class Powder : IBlastRules
    {
        internal Charge Barrel { get; } = new(new Attack("barrel", Reach, 0, 0) { Push = 2, Heavy = true });
        internal Blasts Blasts { get; set; } = null!;
        internal double Harm { get; set; } = 10;
        internal Func<ActorId, bool> Spares { get; set; } = _ => false;
        internal Func<float, GoesOn?> Through { get; set; } = _ => null;
        internal Func<Breakable, SetsOff?> SetsOff { get; set; } = _ => null;
        /// <summary>How far ahead a crate stands that is no wall, or null.</summary>
        internal float? Crate { get; set; }
        internal Action? WhenOver { get; set; }
        internal List<Burst> Went { get; } = [];
        internal List<BurstMet> Met { get; } = [];
        internal int Over => Went.Count;

        internal void Goes(Vector3 at, Charge? of = null, ActorId? by = null) => Blasts.GoesOff(new Burst(of ?? Barrel, Hamlet.Gate, at, by));
        internal float Share(ActorId who) => Met.SingleOrDefault(one => one.Who == who).Share;

        public Blow? BlowOf(in Burst blast, ActorId met, float share, out string? why)
        {
            why = null;
            return new Blow(Harm * share, blast.Of.Name);
        }

        bool IBlastRules.Spares(in Burst blast, ActorId met) => Spares(met);
        GoesOn? IBlastRules.Through(in Burst blast, in Rusty.Engine.SpatialHit wall, Vector3 way, float force) => Through(force);
        public SetsOff? Reached(in Burst blast, in Breakable thing, float share) => SetsOff(thing);
        public Bump? Bumps(in Lit thrown, Vector3 from, Vector3 to) => Crate is float ahead && from.Z > -ahead && to.Z <= -ahead ? new((from.Z + ahead) / (from.Z - to.Z) * Vector3.Distance(from, to), Vector3.UnitZ) : null;
        public void WentOff(in Burst blast, ReadOnlySpan<BurstMet> met)
        {
            Went.Add(blast);
            Met.Clear();
            Met.AddRange(met);
            WhenOver?.Invoke();
        }
    }
}
