using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Places;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Places;

/// <summary>Doors that lead to a place apart: a trapdoor in the north wall of the house, and the ladder at the west wall of the cellar under it.</summary>
public sealed class LeadsToTests
{
    private static readonly Verb Down = new("go-down", "Goes down there."), Up = new("go-up", "Goes up there."), Knocks = new("knock", "Knocks.");
    private static readonly Spot House = new(Parish.House, new(4, 0, 0), MathF.PI), Cellar = new(Parish.Cellar, new(0, 0, 2), MathF.PI / 2);

    /// <summary>
    /// Dagger #9910: the old game remembered where you went in and set you down there again, with your nose to the door. Whichever
    /// way they faced as they went, they come out in front of the door with their back to it. Nobody has to remember the way in, so
    /// it is the same after a saved game.
    /// </summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(3, true)]
    public void You_come_out_of_a_door_with_your_back_to_it(float faced, bool saved)
    {
        LedgerState<Kept, string> kept;
        double now;
        using (TripGame game = new() { AtOnce = Readiness.Ready })
        {
            Doors doors = new(game);
            game.Begin(House with { Feet = new(4.6f, 0, 1.2f) });
            game.Roster.Walk(game.Player, game.Roster.StandingOf(game.Player).Feet, faced);
            Assert.Null(doors.Go("trapdoor"));
            Assert.True(game.Crossings.HoldsWorld);
            game.Update();
            Before(game, Cellar);
            // They look about down there, and use the ladder over their shoulder.
            game.Roster.Walk(game.Player, game.Roster.StandingOf(game.Player).Feet + new Vector3(.4f, 0, .5f), faced);
            if (!saved)
            {
                Assert.Null(doors.Go("ladder"));
                game.Update();
                Before(game, House);
                return;
            }
            (kept, now) = (game.Game.Game.Ledger.Read(), game.Roster.Now);
        }
        using TripGame later = new(saved: kept, now: now) { AtOnce = Readiness.Ready };
        Doors same = new(later);
        later.Crossings.Ask(later.To(later.Roster.Where(later.Player)!.Value, "a saved game", holds: true));
        later.Update();
        Assert.Null(same.Go("ladder"));
        later.Update();
        Before(later, House);

        static void Before(TripGame game, Spot side)
        {
            Spot at = game.Roster.Where(game.Player)!.Value;
            Assert.Equal((side.Place, side.Yaw), (at.Place, at.Yaw), (one, other) => one.Item1 == other.Item1 && MathF.Abs(one.Item2 - other.Item2) < .001f);
            Assert.InRange(Vector3.Distance(side.Feet + Facing.Forward(at.Yaw) * (Hamlet.Person.Radius + .3f), at.Feet), 0, .001f);
        }
    }

    /// <summary>
    /// Whatever holds the door shut is asked by either side of it, the law may have a word too, and whoever pointed at the door reads
    /// the same words before they try. Nothing was loaded and nothing has changed.
    /// </summary>
    [Fact]
    public void A_door_that_says_no_leaves_you_where_you_were_and_says_why()
    {
        using TripGame game = new() { AtOnce = Readiness.Ready };
        Doors doors = new(game) { Locked = true };
        game.Begin(House with { Feet = new(4, 0, 1) });
        Spot was = game.Roster.Where(game.Player)!.Value;
        Assert.Equal(("It is locked.", "It is locked."), (doors.Offered(game.Player, "trapdoor"), doors.Go("trapdoor")));
        doors.Locks.Of("trapdoor").Turn(false);
        Assert.Equal("", doors.Offered(game.Player, "trapdoor"));
        game.Refusing = _ => "A guard has you by the arm.";
        Assert.Equal("A guard has you by the arm.", doors.Go("trapdoor"));
        Assert.Empty(game.Makings);
        game.Update();
        Assert.Equal((was, false), (game.Roster.Where(game.Player)!.Value, game.Crossings.HoldsWorld));
        Assert.Empty(game.Told);

        // It lets them down, and whoever turns the key up there shuts them in: it is one lock.
        game.Refusing = _ => null;
        Assert.Null(doors.Go("trapdoor"));
        game.Update();
        doors.Locks.Of("trapdoor").Turn(true);
        Assert.Equal(("It is locked.", "It is locked."), (doors.Offered(game.Player, "ladder"), doors.Go("ladder")));

        // And what lies behind it may never get ready. The world is held for as long as that takes.
        doors.Locks.Of("trapdoor").Turn(false);
        game.AtOnce = default;
        Assert.Null(doors.Go("ladder"));
        double now = game.Roster.Now;
        game.Update(10);
        Assert.Equal((now, true), (game.Roster.Now, game.Crossings.HoldsWorld));
        game.Makings[^1].Now = Readiness.Never("The stair has fallen in.");
        game.Update();
        Assert.Equal((Parish.Cellar, false, "The stair has fallen in."), (game.Game.PlaceOf(game.Player), game.Crossings.HoldsWorld, doors.Came));
    }

    /// <summary>Everyone else has their own reasons to be on the other side, and isn't taken there by opening a door.</summary>
    [Fact]
    public void Only_the_player_is_offered_the_way_through()
    {
        using TripGame game = new();
        Doors doors = new(game);
        game.Begin(House with { Feet = new(4, 0, 1) });
        ActorId guard = game.Game.Put("guard", House with { Feet = new(3.4f, 0, 1) });
        Assert.Null(doors.Offered(guard, "trapdoor"));
        Assert.Equal("", doors.Offered(game.Player, "trapdoor"));
        Assert.True(doors.Uses.TryGet("trapdoor", out Usable trapdoor));
        List<Use> uses = new(8);
        Assert.Equal(0, Memory.Least(5, () =>
        {
            for (int i = 0; i < 100; i++)
            {
                uses.Clear();
                doors.Uses.Of(game.Player, trapdoor, uses);
            }
        }));
    }

    /// <summary>
    /// Dagger #11048: whoever saw them go in where they may not is settled while they still stand at the door, and told of when
    /// the door has done its work.
    /// </summary>
    [Fact]
    public void Who_saw_them_go_in_is_settled_before_the_door_takes_them_away()
    {
        using TripGame game = new() { AtOnce = Readiness.Ready };
        ActorId smith = game.Game.Game.Ledger.Know(ActorOrigin.Named("smith"));
        Doors doors = new(game) { Seen = smith };
        game.Begin(House with { Feet = new(4.6f, 0, 1.2f) });
        Assert.Null(doors.Go("trapdoor"));
        game.Update();
        Assert.Equal(Cellar.Place, game.Roster.Where(game.Player)!.Value.Place);
        Assert.Equal([House.Place], doors.AskedFrom);
        Assert.Equal((UsedHow.Done, Owner.Of("smiths"), smith), (doors.Went.How, doors.Went.Whose, Assert.Single(doors.Went.Noticed)));
    }

    /// <summary>The two sides of the door as things in a game, each there while its ground is, with one lock on both.</summary>
    private sealed class Doors : IUseRules, ILockRules, IOwnerRules
    {
        private readonly TripGame game;

        internal Doors(TripGame game)
        {
            this.game = game;
            Things = new Things(game.Game.Game.Store, game.Game.Game, warned => throw new InvalidOperationException(warned));
            Uses = new Uses(game.Game.Game.Ledger, game.Roster, game.Game.Game.Barriers, this, Things) { Ownership = new Ownership(Things, game.Game.Game.Ledger, new ItemMarks(), this) };
            Locks = new Locks(Things, () => game.Roster.Now, this);
        }

        /// <summary>What a game does as ground comes and goes.</summary>
        private void Stand()
        {
            Side("trapdoor", House, new LeadsTo(game.Crossings, new(Down, "Go down"), House, Cellar));
            Side("ladder", Cellar, new LeadsTo(game.Crossings, new(Up, "Go up"), Cellar, House) { Then = end => Came = end.Why });

            void Side(string name, Spot at, LeadsTo way)
            {
                bool ground = game.Grounds.GroundAt(at) == Ground.Ready;
                if (Things.TryGet(name, out Actor? _) == ground) return;
                if (!ground) Things.Leave(name);
                else Assert.True(Things.Add(name, at, new Shape(new Extent(new(-.5f, 0, -.05f), new(.5f, 2, .05f))), thing => thing.Give(way).Give(Locks.Of("trapdoor"))));
            }
        }

        internal Things Things { get; }
        internal Uses Uses { get; }
        internal Locks Locks { get; }
        internal bool Locked { get; init; }
        internal string? Came { get; private set; }

        /// <summary>Has the player go through, and answers why they don't.</summary>
        internal string? Go(string thing)
        {
            Stand();
            return Uses.Begin(game.Player, thing)?.Why;
        }

        /// <summary>Null for nothing at all, or else why they can't go through, which is empty when they can.</summary>
        internal string? Offered(ActorId who, string thing)
        {
            Stand();
            List<Use> uses = [];
            Assert.True(Uses.TryGet(thing, out Usable its));
            Uses.Of(who, its, uses);
            return uses.Count == 0 ? null : Assert.Single(uses).WhyNot ?? "";
        }

        /// <summary>Who sees whatever the player does, in a game where that door is somebody's, and where the player was when that was asked.</summary>
        internal ActorId? Seen { get; init; }
        internal List<string> AskedFrom { get; } = [];
        internal Used Went { get; private set; }

        public Owner Around(string thing, in Spot began) => Seen is null ? Owner.Nobody : Owner.Of("smiths");
        public Leave May(in Asking asking, Verb verb, in Owner owner) => Leave.No;
        public bool IsOf(ActorId who, string group) => who == Seen;
        public bool IsGone(string group) => false;
        public Owner? After(in Owner gone) => null;
        public string Says(in Owner owner) => "the smiths'";

        public void Notice(in Asking asking, in Use use, List<ActorId> by)
        {
            AskedFrom.Add(game.Roster.Where(asking.Who)!.Value.Place);
            by.Add(Seen!.Value);
        }

        public void Told(in Used used) => Went = used;
        public void Warn(string what) => throw new InvalidOperationException(what);
        public bool IsLocked(KeyLock its) => Locked;
        public bool HasKey(in Asking asking, KeyLock its) => false;
    }
}
