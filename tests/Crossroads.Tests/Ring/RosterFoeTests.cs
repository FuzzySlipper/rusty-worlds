using System.Numerics;
using Crossroads.Ring;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using Blow = Crossroads.Ring.Blow;
using Fighter = Crossroads.Ring.Fighter;
using Seen = Crossroads.Ring.Seen;

namespace Crossroads.Tests.Ring;

/// <summary>The ring's enemy beside the same one in a roster, whose blows Worlds' Strikes has. Both go through the same steps against somebody who moves the same way.</summary>
public sealed partial class BlowTests
{
    [Theory]
    [InlineData(RingValues.Sword)]
    [InlineData(RingValues.Axe)]
    [InlineData(RingValues.Rat)]
    [InlineData(RingValues.Giant)]
    public void In_a_roster_he_strikes_as_he_does_in_the_ring(string who) => Fight(who, (fight, values) =>
    {
        const float step = 1f / 480;
        (int hits, int misses) = (0, 0);
        foreach (string way in (string[])["still", "aside", "the other way", "back"])
        foreach (float before in way == "still" ? (float[])[0] : [.05f, .1f, .2f, .3f, .45f])
        {
            OneRoom? room = null;
            Fighter he = fight.Foes[0];
            Seen seen = Next(fight, (now, away) => he.BlowInto > now.Foe.HitsAt - before ? way switch { "still" => Vector3.Zero, "aside" => Vector3.Cross(away, Vector3.UnitY), "the other way" => -Vector3.Cross(away, Vector3.UnitY), _ => away } * 3.5f : Vector3.Zero, step: step, at: now =>
            {
                // What the ring had come to at the end of its last step, the roster comes to now.
                if (room is null) (room = new(now.Foe.LungeOf(now.Blow), he.Feet, he.Yaw, fight)).Step((float)he.BlowInto);
                else room.Step(step);
                return null;
            });
            room!.Step(step);
            room.Step(step);
            bool hit = seen.Came is Came.Smear or Came.Blade;
            string says = $"{seen.Blow}, {way}, {before} s before: {seen.Says}";
            Assert.True(hit == room.HitAt is not null, says);
            Assert.True(Vector3.Distance(he.Feet with { Y = 0 }, room.Feet) < .02f, $"{says} {he.Feet} {room.Feet}");
            Assert.Equal(he.Yaw, room.Yaw, .005f);
            if (hit) Assert.Equal(seen.Ended, room.HitAt!.Value, .01);
            (hits, misses) = hit ? (hits + 1, misses) : (hits, misses + 1);
        }
        Assert.True(hits > 3 && misses > 3, $"{hits} hits, {misses} misses");
    });

    /// <summary>The smallest game with a roster: he and you, on open ground.</summary>
    private sealed class OneRoom : IActorMaker<OneRoom.Nothing, OneRoom.Nothing>, IRosterRules, IHarmRules, IStrikeRules
    {
        internal sealed record Nothing;

        private static readonly TrackId Life = TrackId.Parse("life");
        private readonly RingFight fight;
        private readonly Roster roster;
        private readonly Strikes strikes;
        private readonly Attack attack;
        private readonly ActorId he, you;

        internal OneRoom(Lunge lunge, Vector3 feet, float yaw, RingFight fight)
        {
            this.fight = fight;
            attack = new("his weapon", lunge);
            EntityStore store = new();
            store.Register(EngineComponentTypes.Transform);
            Ledger<Nothing, Nothing> ledger = new(this);
            roster = new Roster(store, ledger, this);
            strikes = new Strikes(ledger, roster, new Harm(ledger, roster, this), between!, this);
            he = roster.Make(ActorOrigin.Made("he"), new Spot("room", feet with { Y = 0 }, yaw));
            you = roster.Make(ActorOrigin.Made("you"), new Spot("room", fight.You with { Y = 0 }));
            roster.Step(0);
            Assert.True(strikes.Begin(he, "strikes", at: you));
        }

        internal float? HitAt { get; private set; }
        internal Vector3 Feet => roster.StandingOf(he).Feet;
        internal float Yaw => roster.StandingOf(he).Yaw;

        internal void Step(float seconds)
        {
            roster.Walk(you, fight.You with { Y = 0 }, 0);
            strikes.Step(seconds);
        }

        public void Make(ActorId who, Actor actor, ActorOrigin origin, Nothing? kept, Nothing? notes)
        {
            StatsComponent numbers = new();
            numbers.AddTrack(Life, new Track(new Stat(100)));
            actor.Add(numbers);
            actor.Add(new Body(RingFight.Body));
        }

        public Nothing? Read(ActorId who, Actor actor, ActorOrigin origin) => null;
        public Ground GroundAt(in Spot spot) => Ground.Ready;
        public Spot? Room(ActorId who, in Spot near, RustyWorlds.Walking.BodySize body) => near;
        public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }

        TrackId IHarmRules.Health => Life;
        public bool Protects(ActorId who, ActorOrigin origin) => false;
        public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in RustyWorlds.Actors.Blow blow) => Fate.Down;
        public void FateChanged(in FateChange change, Actor actor) { }

        public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
        {
            refusal = null;
            return attack;
        }

        public RustyWorlds.Actors.Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
        {
            why = null;
            HitAt = roster.TryGet(he, out Actor? actor) ? actor.Get<Doing>().Into : null;
            return new(1, "his weapon", who);
        }

        public bool Spares(ActorId who, ActorId met) => false;
        public StruckAt HowStruck(ActorId who, Actor actor) => who == you ? StruckAt.SeenFromInside : default;
        public Vector3 GoingOf(ActorId who, Actor actor) => fight.Going;
        public void Comes(ActorId who, Actor actor, in LungeStep step, float seconds) => roster.Walk(who, roster.StandingOf(who).Feet + step.By, step.Yaw);
    }
}
