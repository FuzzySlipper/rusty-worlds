using System.Numerics;
using System.Text.Json;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Walking;
using Xunit;

namespace RustyWorlds.Tests.Actors;

/// <summary>
/// The smallest enemy a game can take from Worlds: one soldier with one blow, which comes out of a file of the game's. You and he can both guard, his weapon can be turned
/// aside, and only so many of his kind come at you at once. It is an example to copy from, and everything a game has to answer for it is in <see cref="SmallGame"/>.
/// </summary>
public sealed class OneSoldierTests
{
    private const float Seconds = 1f / 60;

    private const string File = """
        {
          "Id": "sabre-from-right", "Damage": 1, "Push": 0.4, "Costs": 20,
          "Back": 0.4, "Holds": 0.48, "Strike": 0.12, "Recovery": 0.6,
          "HandFrom": [0.62, 1.4, -0.1], "HandTo": [0.05, 1.3, 0.5], "BladeRight": 125, "BladeUp": 12,
          "Drawn": 1.4, "Climax": 2, "From": "Right", "Leads": 16, "OutAt": 0.6,
          "ComesTo": 1.8, "ComesAtMost": 1.5,
          "TurnsInWarning": 60, "TurnsUntil": 0.6, "TurnsBetween": 150, "TurnsSmooth": 0.25
        }
        """;

    /// <summary>A blow as the game's file has it. The game's own record is read and not a <see cref="Lunge"/>, so that a number the file leaves out has the value that this says.</summary>
    private sealed record SoldierBlow(string Id, double Damage, float Push, float Costs, float Back, float Holds, float Strike, float Recovery, float[] HandFrom, float[] HandTo, float BladeRight, float BladeUp,
        float Drawn, float Climax, string From, float Leads, float ComesTo, float ComesAtMost, float TurnsInWarning, float TurnsUntil, float TurnsBetween, float TurnsSmooth, float OutAt = 1, float GrowsFrom = .35f)
    {
        internal Attack ToAttack() => new(Id, new Lunge(
            new BlowTimes(Back, Strike, Recovery) { Holds = Holds },
            new BlowPath(new(HandFrom), new(HandTo), BladeRight, BladeUp),
            new BlowCurve(Drawn, Climax) { From = Enum.Parse<SwingsFrom>(From), Leads = Leads, OutAt = OutAt, GrowsFrom = GrowsFrom },
            new TurnValues(TurnsInWarning, TurnsUntil, TurnsBetween, TurnsSmooth)) { ComesTo = ComesTo, ComesAtMost = ComesAtMost }) { Push = Push };
    }

    [Fact]
    public void His_blow_comes_out_of_the_file_and_meets_you()
    {
        SmallGame game = new();
        ActorId he = game.Puts("guard", new(0, 0, -2.4f));
        Assert.True(game.Strikes.Begin(he, "cut", at: game.You));
        game.Goes(.9f);
        Assert.Equal((DoingIs.Strike, 20), (game.DoingOf(he).Is, game.LifeOf(game.You)));
        game.Goes(.2f);
        Assert.Equal((DoingIs.Recovery, 19), (game.DoingOf(he).Is, game.LifeOf(game.You)));
        Assert.Equal(DoingIs.Flinch, game.DoingOf(game.You).Is);
        // He came in to where the file says, less the last step before the blow met you.
        Assert.InRange(game.Roster.StandingOf(he).Feet.Z, -1.95f, -1.75f);
    }

    /// <summary>
    /// A key pressed as the arm comes, and he stands open: that is the game's rule, and a fresh guard costs nothing. One held for long only stops it, for its price. One at
    /// your back does nothing, though he strikes later then, because you can't see him.
    /// </summary>
    [Theory]
    [InlineData(.75f, 0, 20, true, false)]
    [InlineData(.1f, 0, 20, false, true)]
    [InlineData(.75f, MathF.PI, 19, false, false)]
    public void Your_guard_stops_it_and_a_fresh_one_turns_it_aside(float pressed, float yaw, double left, bool opens, bool costs)
    {
        SmallGame game = new();
        ActorId he = game.Puts("guard", new(0, 0, -2.4f));
        game.Roster.Walk(game.You, default, yaw);
        Assert.True(game.Strikes.Begin(he, "cut", at: game.You));
        game.Goes(pressed);
        game.DoingOf(game.You).Guard!.Press();
        game.Goes(1.3f - pressed);
        Assert.Equal((left, opens, costs), (game.LifeOf(game.You), game.DoingOf(he).IsOpen, game.BreathOf(game.You) < 100));
    }

    /// <summary>The same guard on his side: he raises it, your swing is stopped, and it costs him his breath.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void He_guards_as_you_do(bool guards)
    {
        SmallGame game = new();
        ActorId he = game.Puts("guard", new(0, 0, -1.2f), MathF.PI);
        if (guards) game.DoingOf(he).Guard!.Press();
        // Long enough that it isn't fresh any more.
        game.Goes(1.2f);
        Assert.True(game.Strikes.Begin(game.You, "yours", at: he));
        game.Goes(.4f);
        Assert.Equal((guards ? 10 : 9, guards), (game.LifeOf(he), game.BreathOf(he) < 100));
        Assert.Equal(guards ? DoingIs.Guard : DoingIs.Flinch, game.DoingOf(he).Is);
    }

    /// <summary>Three who all want to strike: they ask at every step, and no two hits are closer than the values say.</summary>
    [Fact]
    public void Three_of_them_take_turns()
    {
        SmallGame game = new();
        ActorId[] all = [game.Puts("guard", new(-1, 0, -2.2f)), game.Puts("guard", new(1, 0, -2.2f)), game.Puts("guard", new(0, 0, -2.4f))];
        List<float> hits = [];
        double had = game.LifeOf(game.You);
        for (float now = 0; now < 6; now += Seconds)
        {
            foreach (ActorId who in all) if (game.DoingOf(who).Is == DoingIs.Free) game.Strikes.Begin(who, "cut", at: game.You);
            Assert.InRange(all.Count(who => game.DoingOf(who).Is is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike), 0, 2);
            game.Goes(Seconds);
            if (game.LifeOf(game.You) < had) hits.Add(now);
            had = game.LifeOf(game.You);
        }
        Assert.InRange(hits.Count, 5, 12);
        for (int i = 1; i < hits.Count; i++) Assert.True(hits[i] - hits[i - 1] > .3f - 3 * Seconds, $"{hits[i - 1]} {hits[i]}");
    }

    /// <summary>All that the game says about it. What <see cref="Hamlet"/> has as something to set is a method of a real game's own rules.</summary>
    private sealed class SmallGame
    {
        private static readonly GuardValues Guarding = new();
        private readonly Hamlet game = new() { Between = static (one, other) => one == other ? Attitude.Friendly : Attitude.Hostile };
        private readonly Dictionary<ActorId, float> breath = [];
        private readonly SoldierBlow cut = JsonSerializer.Deserialize<SoldierBlow>(File)!;

        internal SmallGame()
        {
            game.Attacks["cut"] = cut.ToAttack();
            game.Attacks["yours"] = new Attack("sabre", Reach: 2, WindUp: .3f, Recovery: .16f) { Push = .2f, Way = -Vector3.UnitX };
            game.HarmOf = attack => attack.Name == cut.Id ? cut.Damage : 1;                          // BlowOf
            You = Puts("captain", default);
            PressureValues adventurous = new() { Pause = 2, AtOnce = 2, Knows = 5, UnknownLast = true, FirstMisses = true };

            game.Steps = new HitSteps<BlowAt>();                                                     // Steps: push, flinch and stagger as Worlds has them
            game.Reels = who => new ReelValues { Flinches = .3f, Staggers = .9f };                  // ReelsOf
            game.StrikesAt = who => who == You ? StruckAt.SeenFromInside : StruckAt.SeenFromOutside;  // HowStruck
            game.Presses = who => who == You ? adventurous : null;                                     // PressureOn
            game.Guarding = GuardsIn;                                                                // GuardsIn
            game.AsksGuard = Guards;                                                                 // Guards
        }

        internal ActorId You { get; }
        internal Strikes Strikes => game.Strikes;
        internal Roster Roster => game.Roster;
        internal double LifeOf(ActorId who) => game.LifeOf(who);
        internal float BreathOf(ActorId who) => breath[who];

        internal Doing DoingOf(ActorId who) => game.Roster.TryGet(who, out Actor? actor) ? actor.Get<Doing>() : throw new InvalidOperationException();

        internal ActorId Puts(string kind, Vector3 feet, float? yaw = null)
        {
            ActorId who = game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, feet));
            game.Roster.Step(game.Roster.Now);
            Assert.True(game.Roster.TryGet(who, out Actor? actor));
            actor.Add(new Side(kind));
            actor.Add(new Doing { Guard = new Guard() });
            game.Roster.Walk(who, feet, yaw ?? (feet == default ? 0 : Facing.Yaw(-feet)));
            breath[who] = 100;
            return who;
        }

        /// <summary>One update after another: the guards first, and then the blows.</summary>
        internal void Goes(float seconds)
        {
            for (int i = 0; i < (int)MathF.Round(seconds / Seconds); i++)
            {
                foreach (ActorId who in Roster.Awake) breath[who] -= DoingOf(who).Guards(Seconds, Now(who)).Spends;
                Strikes.Step(Seconds);
            }
        }

        private GuardNow Now(ActorId who) => new() { Values = Guarding, Breath = breath[who], Hands = DoingOf(who).IsUnderWay ? GuardHands.Taken : GuardHands.Free };

        /// <summary>What a guard does against this blow, for whoever has one.</summary>
        private void Guards(ref Impact<BlowAt> hit)
        {
            Doing struck = DoingOf(hit.Of.Met);
            if (struck.Guard is not Guard guard) return;
            Standing met = Roster.StandingOf(hit.Of.Met), by = Roster.StandingOf(hit.Of.By);
            GuardNow now = Now(hit.Of.Met);
            GuardedBlow blow = guard.Meets(now, Guard.Off(met.Feet, Facing.Forward(met.Yaw), by.Feet), costs: cut.Costs);
            // The game's own rule: in the first quarter of a second of a fresh guard his weapon is turned aside.
            if (blow.Stops > 0 && blow.Fresh && blow.Up <= .25f) DoingOf(hit.Of.By).Opens(1.2f);
            guard.Takes(now, ref blow);
            breath[hit.Of.Met] -= blow.Spends;
            hit.Stops = blow.Stops;
            if (blow.Stops > 0) hit.Why = "guarded";
        }

        private float? GuardsIn(ActorId who) => DoingOf(who).Guard is Guard guard && !guard.Counts(Guarding) ? (Guarding.CountsFrom - guard.Height) * Guarding.Rises : null;
    }
}
