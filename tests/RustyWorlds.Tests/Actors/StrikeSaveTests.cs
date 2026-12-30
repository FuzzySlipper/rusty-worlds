using System.Numerics;
using System.Text.Json;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Actors;

/// <summary>
/// Saving and restoring a fight that is under way: blows, casts, held-ready spells, kept-up beats, shots in flight,
/// per-deed numbers, post-load player drops, unknown names, absent/forgotten owners, moved origins, and seeded fights.
/// </summary>
public sealed class StrikeSaveTests
{
    private const float Seconds = 1f / 60;
    private static readonly Vector3 North = -Vector3.UnitZ;
    private static readonly JsonSerializerOptions Whole = new() { IncludeFields = true };

    private static readonly Charge Fire = new(new Attack("fireball", 3, 0, 0) { Heavy = true, Push = 2, As = Reaching.Spell }) { Even = true };
    private static readonly Attack Fireball = new("fireball", 30, .4f, .3f)
    {
        Speed = 10, Starts = .65f, Girth = .08f, As = Reaching.Spell,
        Cast = new(CastTo.Line) { Harms = true, Holds = 4, Release = .15f, Bursts = Fire },
    };
    private static readonly Attack Bolt = new("bolt", 30, .2f, .2f)
    {
        Speed = 12, Starts = .65f, Girth = .08f, As = Reaching.Spell,
        Cast = new(CastTo.Line) { Harms = true },
    };
    private static readonly Attack Beam = new("beam", 14, .3f, .4f)
    {
        Starts = .65f, As = Reaching.Spell,
        Cast = new(CastTo.Line) { Harms = true, Keeps = new(.25f) { Longest = 1.0f, Turns = 1.5f } },
    };
    private static readonly Attack Shield = new("shield", 0, .2f, .3f)
    {
        As = Reaching.Spell,
        Cast = new(CastTo.Oneself) { Keeps = new(.25f) { Longest = 1.0f } },
    };
    private static readonly Attack HeavyAxe = new("heavy axe", 2.2f, .5f, .4f) { Heavy = true, Push = 1.5f };
    private static readonly Lunge Above = new(
        new(.4f, .12f, .6f) { Holds = .48f },
        new(new(.2f, 1.95f, -.05f), new(.05f, 1.4f, .55f), 0, 140) { EndsUp = -8 },
        new(1.4f, 2.2f) { ToSide = .35f },
        new(60, .6f, 150, .25f))
    { ComesTo = 1.8f, ComesAtMost = 1.5f };

    private sealed class BlastSpy : IBlastRules
    {
        internal List<Burst> Bursts { get; } = [];
        internal List<(Burst Blast, ActorId Met, float Share)> Blows { get; } = [];
        internal Func<Burst, double> Power { get; set; } = static _ => 6;
        internal Func<Burst, Breakable, float, SetsOff?>? OnReached { get; set; }

        public Blow? BlowOf(in Burst blast, ActorId met, float share, out string? why)
        {
            why = null;
            Blows.Add((blast, met, share));
            return new Blow(Power(blast) * share, blast.Of.Name, blast.By);
        }

        public SetsOff? Reached(in Burst blast, in Breakable thing, float share) => OnReached?.Invoke(blast, thing, share);
        public void WentOff(in Burst blast, ReadOnlySpan<BurstMet> met) => Bursts.Add(blast);
    }

    private sealed class Arena
    {
        internal Hamlet Game { get; }
        internal BlastSpy Blasts { get; }
        internal Dictionary<string, Attack> ByName { get; } = [];
        internal Dictionary<string, Charge> Charges { get; } = [];
        internal Dictionary<ActorId, DoingState> SavedDoings { get; } = [];
        internal int PaidCount { get; private set; }
        internal List<(ActorId Who, int Beat, ulong Deed)> BeatsPaid { get; } = [];
        internal List<(ActorId Who, Attack Attack)> BeganAttacks { get; } = [];
        internal List<(ActorId Who, Attack Attack)> LetsGoAttacks { get; } = [];
        internal List<(ActorId Who, Attack Attack, ActorId Met)> LandedBlows { get; } = [];

        internal Arena(LedgerState<Kept, string>? savedLedger = null, Vector3 offset = default, IReadOnlyDictionary<ActorId, DoingState>? doings = null, Barriers? barriers = null)
        {
            Game = new Hamlet(savedLedger, barriers: barriers)
            {
                Offset = offset,
                Between = static (side, other) => side == other ? Attitude.Friendly : Attitude.Hostile,
                Kinds = new() { ["captain"] = (100, new Body(Hamlet.Person)), ["guard"] = (30, new Body(Hamlet.Person)) },
            };
            Blasts = new BlastSpy();
            Game.Blasts = new Blasts(Game.Strikes, Blasts);
            Register("fireball", Fireball);
            Register("bolt", Bolt);
            Register("beam", Beam);
            Register("shield", Shield);
            Register("heavy", HeavyAxe);
            Register("lunge", new Attack("lunge", Above));
            Register("bow", new Attack("bow", 40, .25f, .3f) { Speed = 15, Starts = .65f });
            Charges[Fire.Name] = Fire;
            Game.LetsGo = _ => { PaidCount++; return true; };
            Game.Pays = beat => true;
            if (doings is not null)
                foreach ((ActorId who, DoingState state) in doings) SavedDoings[who] = state;
        }

        internal void Register(string deed, Attack attack)
        {
            Game.Attacks[deed] = attack;
            ByName[attack.Name] = attack;
        }

        internal ActorId Put(string kind, string side, Vector3 feet, float yaw = 0)
        {
            ActorId who = Game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, feet, yaw));
            Game.Roster.Step(Game.Roster.Now);
            if (Game.Roster.TryGet(who, out Actor? actor))
            {
                actor.Add(new Side(side));
                actor.Add(new Doing());
                actor.Add<IMind>(new OneWish("nothing"));
            }
            return who;
        }

        internal Doing DoingOf(ActorId who) => Game.Roster.TryGet(who, out Actor? actor) ? actor.Get<Doing>() : throw new InvalidOperationException($"{who} not here");

        internal void Step(float seconds = Seconds) => Game.Strikes.Step(seconds);

        internal void Run(int steps, float seconds = Seconds)
        {
            for (int i = 0; i < steps; i++) Step(seconds);
        }

        internal (string Ledger, string Strikes, string Blasts, string Doings, string Sides) SaveJson()
        {
            Dictionary<ulong, DoingState> doings = [];
            Dictionary<ulong, string> sides = [];
            foreach (ActorId who in Game.Roster.Here)
            {
                if (!Game.Roster.TryGet(who, out Actor? actor)) continue;
                if (actor.TryGet(out Doing? doing)) doings[who.Value] = doing.State;
                if (actor.TryGet(out Side? side)) sides[who.Value] = side.Name;
            }
            return (
                JsonSerializer.Serialize(Game.Ledger.Read(), Whole),
                JsonSerializer.Serialize(Game.Strikes.Save(), Whole),
                JsonSerializer.Serialize(Game.Blasts!.Save(), Whole),
                JsonSerializer.Serialize(doings, Whole),
                JsonSerializer.Serialize(sides, Whole));
        }

        internal static (Arena Loaded, IReadOnlyList<string> DroppedStrikes, IReadOnlyList<string> DroppedBlasts) LoadJson(
            (string Ledger, string Strikes, string Blasts, string Doings, string Sides) saved,
            Vector3 offset = default,
            Func<string, Attack?>? named = null,
            Func<ActorId, string, Attack?>? namedByActor = null,
            Func<string, Charge?>? charges = null,
            Action<Arena>? beforeStrikes = null)
        {
            LedgerState<Kept, string> ledger = JsonSerializer.Deserialize<LedgerState<Kept, string>>(saved.Ledger, Whole)!;
            StrikesState strikes = JsonSerializer.Deserialize<StrikesState>(saved.Strikes, Whole)!;
            LitState[] blasts = JsonSerializer.Deserialize<LitState[]>(saved.Blasts, Whole)!;
            Dictionary<ulong, DoingState> doings = JsonSerializer.Deserialize<Dictionary<ulong, DoingState>>(saved.Doings, Whole)!;
            Dictionary<ulong, string> sides = JsonSerializer.Deserialize<Dictionary<ulong, string>>(saved.Sides, Whole)!;

            Arena loaded = new(ledger, offset);
            loaded.Game.Roster.Belong(Hamlet.Gate, []);
            loaded.Game.Roster.Step(loaded.Game.Roster.Now);
            foreach (ActorId who in loaded.Game.Roster.Here)
            {
                if (!loaded.Game.Roster.TryGet(who, out Actor? actor)) continue;
                if (sides.TryGetValue(who.Value, out string? side)) actor.Add(new Side(side));
                Doing doing = new();
                if (doings.TryGetValue(who.Value, out DoingState state)) doing.State = state;
                actor.Add(doing);
                actor.Add<IMind>(new OneWish("nothing"));
            }
            beforeStrikes?.Invoke(loaded);
            IReadOnlyList<string> droppedStrikes = namedByActor is not null
                ? loaded.Game.Strikes.Restore(strikes, namedByActor)
                : loaded.Game.Strikes.Restore(strikes, named ?? (name => loaded.ByName.GetValueOrDefault(name)));
            IReadOnlyList<string> droppedBlasts = loaded.Game.Blasts!.Restore(blasts, charges ?? (name => loaded.Charges.GetValueOrDefault(name)));
            return (loaded, droppedStrikes, droppedBlasts);
        }
    }

    // 1. First case: a fireball is in the air, paid for, and its caster has died, left, or been forgotten by the ledger.
    // Save, load, and it bursts once, with the right one named as its cause and the same deed number.

    [Theory]
    [InlineData("dead")]
    [InlineData("away")]
    [InlineData("forgotten")]
    public void Fireball_in_flight_bursts_once_with_right_cause_even_when_caster_is_gone(string fate)
    {
        Arena arena = new();
        ActorId caster = arena.Put("guard", "red", new(0, 0, 0));
        ActorId target = arena.Put("captain", "blue", new(0, 0, -10));

        Assert.True(arena.Game.Strikes.Begin(caster, "fireball", North));
        // Step until the fireball is paid and in flight.
        arena.Run(35);
        Assert.Equal(1, arena.PaidCount);
        Shot inAir = Assert.Single(arena.Game.Strikes.Shots.ToArray());
        Assert.True(inAir.Attack.Deed > 0);
        ulong deed = inAir.Attack.Deed;

        // Caster dies, leaves, or is removed/forgotten before save.
        if (fate == "dead") arena.Game.Harm.Hurt(caster, Blow.Everything("blade"));
        else if (fate == "away")
        {
            arena.Game.Grounds[Hamlet.Mill] = Ground.Elsewhere;
            arena.Game.Roster.Send(caster, Whereabouts.At(new Spot(Hamlet.Mill, Vector3.Zero)));
            arena.Game.Roster.Step(arena.Game.Roster.Now);
        }
        else arena.Game.Roster.Remove(caster, "vanished");

        var saved = arena.SaveJson();
        if (fate == "forgotten")
        {
            // Strip the caster completely from the saved ledger to prove a forgotten owner never drops the shot.
            LedgerState<Kept, string> stripped = JsonSerializer.Deserialize<LedgerState<Kept, string>>(saved.Ledger, Whole)!;
            stripped = stripped with { Entries = [.. stripped.Entries.Where(e => e.Id != caster)] };
            saved = saved with { Ledger = JsonSerializer.Serialize(stripped, Whole) };
        }

        (Arena loaded, IReadOnlyList<string> dropped, IReadOnlyList<string> droppedBlasts) = Arena.LoadJson(saved);
        Assert.Empty(dropped);
        Assert.Empty(droppedBlasts);
        if (fate == "forgotten") Assert.False(loaded.Game.Ledger.Knows(caster));
        Shot restored = Assert.Single(loaded.Game.Strikes.Shots.ToArray());
        Assert.Equal((caster, deed), (restored.By, restored.Attack.Deed));

        loaded.Run(120);
        Assert.Empty(loaded.Game.Strikes.Shots.ToArray());
        Assert.Equal(0, loaded.PaidCount); // Never paid a second time.
        Burst burst = Assert.Single(loaded.Blasts.Bursts);
        Assert.Equal((caster, deed, Fire.Name), (burst.By, burst.Deed, burst.Of.Name));
        Assert.Equal(94, loaded.Game.LifeOf(target), 2);
    }

    // 2. Five save/load moments compared with the uninterrupted run:
    // just before letting go, just after paying, in flight, between two beats, and in recovery.

    [Theory]
    [InlineData("before-letting-go", 20)]
    [InlineData("just-after-paying", 25)]
    [InlineData("in-flight", 45)]
    [InlineData("in-recovery", 30)]
    public void Saving_a_fireball_at_each_moment_matches_the_uninterrupted_run(string label, int saveStep)
    {
        _ = label;
        (double lifeA, int burstsA, int paidA, DoingIs isA, float intoA) = RunCase(saveAt: null);
        (double lifeB, int burstsB, int paidB, DoingIs isB, float intoB) = RunCase(saveAt: saveStep);
        Assert.Equal((lifeA, burstsA, paidA, isA), (lifeB, burstsB, paidB, isB));
        Assert.Equal(intoA, intoB, 1e-4f);

        static (double, int, int, DoingIs, float) RunCase(int? saveAt)
        {
            Arena a = new();
            ActorId caster = a.Put("guard", "red", new(0, 0, 0));
            ActorId target = a.Put("captain", "blue", new(0, 0, -10));
            Assert.True(a.Game.Strikes.Begin(caster, "fireball", North));
            int paid = 0, bursts = 0;
            for (int step = 0; step < 120; step++)
            {
                a.Step();
                if (saveAt == step)
                {
                    paid += a.PaidCount;
                    bursts += a.Blasts.Bursts.Count;
                    var saved = a.SaveJson();
                    (a, IReadOnlyList<string> dropped, _) = Arena.LoadJson(saved);
                    Assert.Empty(dropped);
                }
            }
            return (a.Game.LifeOf(target), bursts + a.Blasts.Bursts.Count, paid + a.PaidCount, a.DoingOf(caster).Is, a.DoingOf(caster).Into);
        }
    }

    [Fact]
    public void Saving_a_kept_up_beam_between_beats_and_in_recovery_matches_without_save()
    {
        // Beam: windUp 0.3s (18 steps), every 0.25s (15 steps), longest 1.0s (beats at 0.3, 0.55, 0.8, 1.05 -> ends at 1.3s), recovery 0.4s (ends at 1.7s).
        (double lifeNoSave, int beatsNoSave, int endsNoSave, ulong deedNoSave) = RunBeam(saveAt: null);
        foreach (int saveAt in (int[])[15, 20, 40, 65, 85]) // before wind-up, just after beat 0, between beat 1&2, between beat 2&3, in recovery
        {
            (double life, int beats, int ends, ulong deed) = RunBeam(saveAt);
            Assert.Equal((lifeNoSave, beatsNoSave, endsNoSave, deedNoSave), (life, beats, ends, deed));
        }

        static (double Life, int Beats, int Ends, ulong Deed) RunBeam(int? saveAt)
        {
            Arena a = new();
            ActorId caster = a.Put("guard", "red", new(0, 0, 0));
            ActorId target = a.Put("captain", "blue", new(0, 0, -5));
            List<int> paidBeats = [];
            HashSet<ulong> deeds = [];
            int endedCount = 0;

            void Hook(Arena cur)
            {
                cur.Game.Pays = beat => { paidBeats.Add(beat); return true; };
            }
            Hook(a);

            Assert.True(a.Game.Strikes.Begin(caster, "beam", North, at: target));
            ulong initialDeed = a.DoingOf(caster).Attack!.Deed;
            Assert.True(initialDeed > 0);
            deeds.Add(initialDeed);

            for (int step = 0; step < 130; step++)
            {
                a.Step();
                if (a.DoingOf(caster).Attack is Attack atk) deeds.Add(atk.Deed);
                foreach (ref readonly KeptUp k in a.Game.Strikes.KeptUp) deeds.Add(k.With.Deed);
                if (saveAt == step)
                {
                    endedCount += a.Game.Kept.Count;
                    var saved = a.SaveJson();
                    (a, IReadOnlyList<string> dropped, _) = Arena.LoadJson(saved);
                    Assert.Empty(dropped);
                    Hook(a);
                }
            }
            endedCount += a.Game.Kept.Count;
            Assert.Single(deeds); // One deed number across all beats and save/load.
            Assert.Equal([1, 2, 3], paidBeats); // Nothing paid twice, nothing skipped.
            return (a.Game.LifeOf(target), paidBeats.Count, endedCount, initialDeed);
        }
    }

    /// <summary>Whatever is kept up goes on in the order in which it began, since what one of them does may decide what the next one meets.</summary>
    [Fact]
    public void What_is_kept_up_stays_in_its_order()
    {
        Arena a = new();
        ActorId[] all = [a.Put("guard", "red", new(0, 0, 0)), a.Put("captain", "red", new(3, 0, 0)), a.Put("guard", "red", new(6, 0, 0))];
        // The second begins, then the third, and the first comes last.
        foreach (int n in (int[])[1, 2, 0])
        {
            Assert.True(a.Game.Strikes.Begin(all[n], "shield", North));
            a.Run(3);
        }
        a.Run(12);
        Assert.Equal([all[1], all[2], all[0]], Order(a));
        (string Ledger, string Strikes, string Blasts, string Doings, string Sides) saved = a.SaveJson();
        Assert.Equal(Order(a), Order(Arena.LoadJson(saved).Loaded));
        // An older save doesn't say, and then they go by who they are.
        string older = System.Text.RegularExpressions.Regex.Replace(saved.Strikes, @",""Turn"":\d+", "");
        Assert.NotEqual(saved.Strikes, older);
        Assert.Equal(all, Order(Arena.LoadJson(saved with { Strikes = older }).Loaded));

        static ActorId[] Order(Arena arena) => [.. arena.Game.Strikes.KeptUp.ToArray().Select(static one => one.By)];
    }

    [Fact]
    public void Saving_a_held_ready_cast_before_and_after_letting_go_matches_without_save()
    {
        (double lifeA, int paidA) = RunReady(saveStep: null);
        foreach (int saveStep in (int[])[10, 35, 50, 56]) // making ready, held ready, after LetsGo during release windup, in flight
        {
            (double lifeB, int paidB) = RunReady(saveStep);
            Assert.Equal((lifeA, paidA), (lifeB, paidB));
        }

        static (double, int) RunReady(int? saveStep)
        {
            Arena a = new();
            ActorId caster = a.Put("guard", "red", new(0, 0, 0));
            ActorId target = a.Put("captain", "blue", new(0, 0, -8));
            Assert.True(a.Game.Strikes.Begin(caster, "fireball", North, holds: true));
            int paid = 0;
            ulong deed = a.DoingOf(caster).Attack!.Deed;
            for (int step = 0; step < 140; step++)
            {
                if (step == 45) Assert.True(a.Game.Strikes.LetsGo(caster, North));
                a.Step();
                if (saveStep == step)
                {
                    paid += a.PaidCount;
                    var saved = a.SaveJson();
                    (a, IReadOnlyList<string> dropped, _) = Arena.LoadJson(saved);
                    Assert.Empty(dropped);
                }
            }
            Burst burst = Assert.Single(a.Blasts.Bursts);
            Assert.Equal(deed, burst.Deed); // Same deed from Begin -> Ready -> Release -> Shot -> Burst.
            return (a.Game.LifeOf(target), paid + a.PaidCount);
        }
    }

    [Fact]
    public void Saving_in_recovery_keeps_open_duration_and_prevents_acting_early()
    {
        Arena a = new();
        ActorId fighter = a.Put("guard", "red", new(0, 0, 0));
        ActorId target = a.Put("captain", "blue", new(0, 0, -1.5f));
        Assert.True(a.Game.Strikes.Begin(fighter, "heavy", North, at: target));
        a.Run(32); // Past 0.5s wind-up into recovery (0.4s)
        a.DoingOf(fighter).Opens(1.0f);
        Assert.Equal((DoingIs.Recovery, true), (a.DoingOf(fighter).Is, a.DoingOf(fighter).IsOpen));

        var saved = a.SaveJson();
        (Arena loaded, IReadOnlyList<string> dropped, _) = Arena.LoadJson(saved);
        Assert.Empty(dropped);
        Assert.Equal((DoingIs.Recovery, true), (loaded.DoingOf(fighter).Is, loaded.DoingOf(fighter).IsOpen));
        // Still cannot begin a new attack while open in recovery.
        loaded.Game.Strikes.Begin(fighter, "heavy", North, at: target);
        Assert.Equal(DoingIs.Recovery, loaded.DoingOf(fighter).Is);

        // Advances until recovery ends at the exact same tick as the uninterrupted run.
        for (int i = 0; i < 80; i++)
        {
            a.Step();
            loaded.Step();
            Assert.Equal((a.DoingOf(fighter).Is, a.DoingOf(fighter).IsOpen), (loaded.DoingOf(fighter).Is, loaded.DoingOf(fighter).IsOpen));
        }
        Assert.Equal(DoingIs.Free, loaded.DoingOf(fighter).Is);
    }

    // 3. Two overlapping shots of the same kind at once, with per-deed strengths held by the game under Attack.Deed.

    [Fact]
    public void Two_overlapping_fireballs_keep_distinct_deed_numbers_and_strengths_across_a_save()
    {
        Arena a = new();
        ActorId mage = a.Put("guard", "red", new(0, 0, 0));
        ActorId target = a.Put("captain", "blue", new(0, 0, -18));
        Dictionary<ulong, double> strengthByDeed = [];

        // First fireball: strong (15 damage).
        Assert.True(a.Game.Strikes.Begin(mage, "fireball", North));
        ulong firstDeed = a.DoingOf(mage).Attack!.Deed;
        strengthByDeed[firstDeed] = 15;
        a.Run(45); // Leaves hand at ~24 steps, finishes recovery at ~42 steps, still flying at z ~ -3.5m.

        // Second fireball of the EXACT SAME Attack.Name while the first is still in the air: weak (4 damage).
        Assert.True(a.Game.Strikes.Begin(mage, "fireball", North));
        ulong secondDeed = a.DoingOf(mage).Attack!.Deed;
        Assert.True(secondDeed > firstDeed);
        strengthByDeed[secondDeed] = 4;
        a.Run(30); // Both fireballs are now in flight at once.
        Assert.Equal(2, a.Game.Strikes.Shots.Length);

        var saved = a.SaveJson();
        (Arena loaded, IReadOnlyList<string> dropped, _) = Arena.LoadJson(saved);
        Assert.Empty(dropped);
        loaded.Blasts.Power = blast => blast.Of.Name == Fire.Name && strengthByDeed.TryGetValue(blast.Deed, out double p) ? p : 1;

        Assert.Equal(2, loaded.Game.Strikes.Shots.Length);
        Assert.Equal([firstDeed, secondDeed], loaded.Game.Strikes.Shots.ToArray().Select(s => s.Attack.Deed));

        // A third cast after loading gets a strictly higher deed number that never collides with 1 or 2.
        loaded.Run(20);
        Assert.True(loaded.Game.Strikes.Begin(mage, "fireball", North));
        ulong thirdDeed = loaded.DoingOf(mage).Attack!.Deed;
        Assert.True(thirdDeed > secondDeed);
        strengthByDeed[thirdDeed] = 7;

        loaded.Run(200);
        Assert.Equal(3, loaded.Blasts.Bursts.Count);
        Assert.Equal([firstDeed, secondDeed, thirdDeed], loaded.Blasts.Bursts.Select(b => b.Deed));
        Assert.Equal(100 - (15 + 4 + 7), loaded.Game.LifeOf(target), 2);
    }

    // 4. Penetrating shot and chain blast across a save.

    [Fact]
    public void Penetrating_shot_keeps_deed_reduced_force_and_broken_list_across_a_save()
    {
        (double lifeA, ulong deedA, float forceA, int struckA) = RunShot(saveStep: null);
        // Save both while Inside > 0 (just after passing through the seal) and after exiting on the far side.
        foreach (int saveStep in (int[])[27, 35])
        {
            (double lifeB, ulong deedB, float forceB, int struckB) = RunShot(saveStep);
            Assert.Equal((lifeA, deedA, forceA, struckA), (lifeB, deedB, forceB, struckB));
        }

        static (double, ulong, float, int) RunShot(int? saveStep)
        {
            Arena a = new();
            Breakable seal = new(99, new(-1, 0, -4.5f), new(1, 2.5f, -4.0f));
            ActorId archer = a.Put("guard", "red", new(0, 0, 0));
            ActorId target = a.Put("captain", "blue", new(0, 0, -11));
            ulong hitDeed = 0;
            float hitForce = 0;
            int struckCount = 0;

            void Configure(Arena cur)
            {
                cur.Game.Seals.Add(seal);
                cur.Game.GoesThrough = met => met.Thing is { Key: 99 } ? new GoesOn(.6f, .5f) : null;
                cur.Game.HarmOf = atk => { hitDeed = atk.Deed; hitForce = atk.Force; return 10 * atk.Force; };
            }
            Configure(a);

            Assert.True(a.Game.Strikes.Begin(archer, "bow", North));
            ulong beganDeed = a.DoingOf(archer).Attack!.Deed;
            for (int step = 0; step < 80; step++)
            {
                a.Step();
                if (saveStep == step)
                {
                    struckCount += a.Game.Told.Count(t => t.Contains("struck thing 99"));
                    var saved = a.SaveJson();
                    (a, IReadOnlyList<string> dropped, _) = Arena.LoadJson(saved);
                    Assert.Empty(dropped);
                    Configure(a);
                }
            }
            struckCount += a.Game.Told.Count(t => t.Contains("struck thing 99"));
            Assert.Equal(beganDeed, hitDeed);
            Assert.Equal(.5f, hitForce, 1e-4f);
            Assert.Equal(1, struckCount); // Never re-strikes the breakable it already passed through.
            return (a.Game.LifeOf(target), hitDeed, hitForce, struckCount);
        }
    }

    [Fact]
    public void Chain_blast_keeps_originating_deed_across_a_save_and_charge_name_distinguishes_barrel_from_fireball()
    {
        Charge barrelCharge = new(new Attack("barrel", 4, 0, 0) { Heavy = true, Push = 2, As = Reaching.Blow }) { Even = true, Fuse = .4f };
        Arena a = new();
        a.Charges[barrelCharge.Name] = barrelCharge;
        Breakable barrel = new(55, new(-.3f, 0, -5.3f), new(.3f, 1.5f, -4.7f));
        a.Game.Seals.Add(barrel);
        a.Blasts.OnReached = (blast, thing, _) => thing.Key == 55 ? new SetsOff(barrelCharge, After: .3f) : null;

        ActorId mage = a.Put("guard", "red", new(0, 0, 0));
        ActorId target = a.Put("captain", "blue", new(0, 0, -8.2f)); // Outside fireball 3m radius (3.2m away from -5), inside barrel 4m radius!

        Assert.True(a.Game.Strikes.Begin(mage, "fireball", North));
        ulong fireballDeed = a.DoingOf(mage).Attack!.Deed;
        a.Run(60); // Fireball hits barrel at ~-5m (at step ~54) and lights it (0.3s fuse).
        Lit burning = Assert.Single(a.Game.Blasts!.Lit.ToArray());
        Assert.Equal((barrelCharge.Name, mage, fireballDeed), (burning.Of.Name, burning.By, burning.Deed));

        var saved = a.SaveJson();
        (Arena loaded, IReadOnlyList<string> droppedS, IReadOnlyList<string> droppedB) = Arena.LoadJson(
            saved,
            charges: name => name == Fire.Name ? Fire : name == barrelCharge.Name ? barrelCharge : null);
        Assert.Empty(droppedS);
        Assert.Empty(droppedB);
        // Game keys fireball power by Deed AND checks Of.Name so the chained barrel gets barrel power (8), not fireball power (25).
        loaded.Blasts.Power = blast => blast.Of.Name == Fire.Name && blast.Deed == fireballDeed ? 25 : 8;

        loaded.Run(40);
        Burst barrelBurst = Assert.Single(loaded.Blasts.Bursts);
        Assert.Equal((barrelCharge.Name, mage, fireballDeed), (barrelBurst.Of.Name, barrelBurst.By, barrelBurst.Deed));
        Assert.Equal(92, loaded.Game.LifeOf(target), 2);
    }

    // 5. Post-load player controls: all 3 ways to drop what the player was holding after load,
    // with nothing paid and nobody hit.

    [Fact]
    public void After_load_LetsGo_ends_kept_up_cast_with_no_more_beats_paid_or_hits()
    {
        Arena a = new();
        ActorId player = a.Put("guard", "red", new(0, 0, 0));
        ActorId target = a.Put("captain", "blue", new(0, 0, -4));
        Assert.True(a.Game.Strikes.Begin(player, "beam", North, at: target));
        a.Run(22); // Past 0.3s wind-up: beat 0 landed, now in DoingIs.Keeping.
        Assert.Equal(DoingIs.Keeping, a.DoingOf(player).Is);
        double lifeAfterBeat0 = a.Game.LifeOf(target);

        var saved = a.SaveJson();
        (Arena loaded, _, _) = Arena.LoadJson(saved);
        int extraPays = 0;
        loaded.Game.Pays = _ => { extraPays++; return true; };

        Assert.True(loaded.Game.Strikes.LetsGo(player));
        loaded.Run(60);
        Assert.Equal(0, extraPays);
        Assert.Equal(0, loaded.PaidCount);
        Assert.Equal(lifeAfterBeat0, loaded.Game.LifeOf(target));
        Assert.Equal("let go", Assert.Single(loaded.Game.Kept).Why);
        Assert.Equal(DoingIs.Free, loaded.DoingOf(player).Is);
    }

    [Theory]
    [InlineData(false)] // Making ready (InMaking)
    [InlineData(true)]  // Already held ready (InHand)
    public void After_load_PutsAway_drops_ready_or_making_cast_for_nothing(bool alreadyReady)
    {
        Arena a = new();
        ActorId player = a.Put("guard", "red", new(0, 0, 0));
        ActorId target = a.Put("captain", "blue", new(0, 0, -6));
        Assert.True(a.Game.Strikes.Begin(player, "fireball", North, holds: true));
        a.Run(alreadyReady ? 35 : 10);
        Assert.Equal(0, a.PaidCount);

        var saved = a.SaveJson();
        (Arena loaded, _, _) = Arena.LoadJson(saved);
        Assert.True(loaded.Game.Strikes.PutsAway(player));
        Assert.Equal((DoingIs.Free, null), (loaded.DoingOf(player).Is, loaded.DoingOf(player).Ready));

        loaded.Run(90);
        Assert.Equal(0, loaded.PaidCount);
        Assert.Empty(loaded.Game.Strikes.Shots.ToArray());
        Assert.Empty(loaded.Blasts.Bursts);
        Assert.Equal(100, loaded.Game.LifeOf(target));
    }

    [Fact]
    public void After_load_Drops_drops_a_drawn_heavy_blow_for_nothing_and_refuses_recovery()
    {
        Arena a = new();
        ActorId player = a.Put("guard", "red", new(0, 0, 0));
        ActorId target = a.Put("captain", "blue", new(0, 0, -1.5f));
        Assert.True(a.Game.Strikes.Begin(player, "heavy", North, at: target));
        a.Run(15); // Halfway through 0.5s wind-up.
        Assert.Equal(DoingIs.Warning, a.DoingOf(player).Is);

        var saved = a.SaveJson();
        (Arena loaded, _, _) = Arena.LoadJson(saved);
        Assert.Equal(DoingIs.Warning, loaded.DoingOf(player).Is);
        Assert.True(loaded.Game.Strikes.Drops(player));
        Assert.Equal((DoingIs.Free, null), (loaded.DoingOf(player).Is, loaded.DoingOf(player).Attack));

        loaded.Run(60);
        Assert.Equal(0, loaded.PaidCount);
        Assert.Equal(100, loaded.Game.LifeOf(target));

        // Drops returns false once in recovery (cannot cancel recovery).
        Assert.True(loaded.Game.Strikes.Begin(player, "heavy", North, at: target));
        loaded.Run(35);
        Assert.Equal(DoingIs.Recovery, loaded.DoingOf(player).Is);
        Assert.False(loaded.Game.Strikes.Drops(player));
        Assert.Equal(DoingIs.Recovery, loaded.DoingOf(player).Is);
    }

    // 6. Unknown attack/charge names and absent under-way actors are dropped cleanly and reported.

    [Fact]
    public void Unknown_names_and_absent_actors_are_dropped_and_reported_while_non_attack_state_stays()
    {
        Arena a = new();
        ActorId swingActor = a.Put("guard", "red", new(0, 0, 0));
        ActorId absentActor = a.Put("guard", "red", new(3, 0, 0));
        ActorId shooter = a.Put("guard", "red", new(-3, 0, 0));

        Assert.True(a.Game.Strikes.Begin(swingActor, "heavy", North));
        Assert.True(a.Game.Strikes.Begin(absentActor, "heavy", North));
        Assert.True(a.Game.Strikes.Begin(shooter, "fireball", North));
        a.Run(28); // Fireball in flight; both heavy blows still winding up.
        a.DoingOf(swingActor).Takes(HitDoes.Jolt, new Vector3(1, 0, 0), new ReelValues { Pushed = .3f });
        // Also light a charge whose name will be unknown on restore.
        Assert.True(a.Game.Blasts!.Lights(new Lit(Fire, Hamlet.Gate, new(1, 1, 0), shooter) { Fuse = 2 }));

        var saved = a.SaveJson();
        // Remove absentActor from the saved ledger so they are not here when Strikes.Restore runs.
        LedgerState<Kept, string> ledger = JsonSerializer.Deserialize<LedgerState<Kept, string>>(saved.Ledger, Whole)!;
        ledger = ledger with { Entries = [.. ledger.Entries.Where(e => e.Id != absentActor)] };
        saved = saved with { Ledger = JsonSerializer.Serialize(ledger, Whole) };

        (Arena loaded, IReadOnlyList<string> droppedStrikes, IReadOnlyList<string> droppedBlasts) = Arena.LoadJson(
            saved,
            named: _ => null, // No attack names known any more.
            charges: _ => null);

        Assert.Contains(HeavyAxe.Name, droppedStrikes);
        Assert.Contains(Fireball.Name, droppedStrikes);
        Assert.Equal(4, droppedStrikes.Count); // swingActor (unknown), absentActor (absent), shooter recovery (unknown), fireball shot (unknown).
        Assert.Equal([Fire.Name], droppedBlasts);
        Assert.Equal((DoingIs.Free, null, true), (loaded.DoingOf(swingActor).Is, loaded.DoingOf(swingActor).Attack, loaded.DoingOf(swingActor).IsPushed));
        Assert.Equal((DoingIs.Free, null), (loaded.DoingOf(shooter).Is, loaded.DoingOf(shooter).Attack));
        Assert.Empty(loaded.Game.Strikes.Shots.ToArray());
        Assert.Empty(loaded.Game.Blasts!.Lit.ToArray());
    }

    [Fact]
    public void Restoring_keeps_dead_actors_down_and_leaves_room_for_multiple_hand_entries_per_actor()
    {
        Arena a = new();
        ActorId fighter = a.Put("guard", "red", new(0, 0, 0));
        ActorId fallen = a.Put("guard", "blue", new(2, 0, 0));
        Assert.True(a.Game.Strikes.Begin(fighter, "heavy", North));
        a.Game.Harm.Hurt(fallen, Blow.Everything("blade"));
        a.Run(10);

        StrikesState state = a.Game.Strikes.Save();
        UnderWayState savedFighter = Assert.Single(state.UnderWay);
        Assert.Null(savedFighter.Hand);

        // Two UnderWay entries for the same actor (distinguished by Hand) are valid in the save shape and do not throw.
        StrikesState twoHands = state with { UnderWay = [savedFighter with { Hand = "right" }, savedFighter with { Hand = "left" }] };
        var saved = a.SaveJson() with { Strikes = JsonSerializer.Serialize(twoHands, Whole) };
        (Arena loaded, IReadOnlyList<string> dropped, _) = Arena.LoadJson(saved);
        Assert.Empty(dropped);
        Assert.Equal(DoingIs.Down, loaded.DoingOf(fallen).Is);
        Assert.Equal(DoingIs.Warning, loaded.DoingOf(fighter).Is);
    }

    [Theory]
    [InlineData(false)] // Simple Func<string, Attack?> relies on saved Starts
    [InlineData(true)]  // Contextual Func<ActorId, string, Attack?> reconstructs actor-specific templates
    public void Two_casters_using_same_attack_name_with_different_Starts_near_low_cover_keep_their_own_heights_across_a_save(bool contextual)
    {
        // Low cover wall at Y = 0..1.45m between both casters and their targets.
        // High caster (standing player eye height, Starts = 0.88 -> 1.584m) clears the wall; low caster (mage/crouched, Starts = 0.72 -> 1.296m) is blocked by it.
        (Vector3 Min, Vector3 Max) lowCover = (new(-4, 0, -2.6f), new(6, 1.45f, -2.4f));
        Attack highBeam = Beam with { Starts = .88f };
        Attack lowBeam = Beam with { Starts = .72f };
        Attack highBolt = Bolt with { Starts = .88f };
        Attack lowBolt = Bolt with { Starts = .72f };

        (double highTargetBeam, double lowTargetBeam, double highTargetBolt, double lowTargetBolt) noSave = RunPair(save: false);
        (double highTargetBeam, double lowTargetBeam, double highTargetBolt, double lowTargetBolt) withSave = RunPair(save: true);
        Assert.Equal(noSave, withSave);
        Assert.True(withSave.highTargetBeam < 100 && withSave.lowTargetBeam == 100);
        Assert.True(withSave.highTargetBolt < 100 && withSave.lowTargetBolt == 100);

        (double, double, double, double) RunPair(bool save)
        {
            Arena a = new();
            a.Game.Walls.Add(lowCover);
            ActorId highCaster = a.Put("guard", "red", new(0, 0, 0));
            ActorId lowCaster = a.Put("guard", "red", new(3, 0, 0));
            ActorId highTarget = a.Put("captain", "blue", new(0, 0, -5));
            ActorId lowTarget = a.Put("captain", "blue", new(3, 0, -5));

            // Both use the same Attack.Name ("beam"), with different Starts.
            a.Game.Attacks["high-beam"] = highBeam;
            a.Game.Attacks["low-beam"] = lowBeam;
            Assert.True(a.Game.Strikes.Begin(highCaster, "high-beam", North));
            Assert.True(a.Game.Strikes.Begin(lowCaster, "low-beam", North));
            a.Run(25); // Both beams keeping up past beat 0.

            if (save)
            {
                var saved = a.SaveJson();
                (a, IReadOnlyList<string> dropped, _) = Arena.LoadJson(
                    saved,
                    named: contextual ? null : name => name == Beam.Name ? Beam : null,
                    namedByActor: contextual ? (who, name) => name == Beam.Name ? (who == highCaster ? highBeam : lowBeam) : null : null,
                    beforeStrikes: loaded => loaded.Game.Walls.Add(lowCover));
                Assert.Empty(dropped);
            }
            a.Run(95);
            double hb = a.Game.LifeOf(highTarget), lb = a.Game.LifeOf(lowTarget);

            // Now test a projectile saved BEFORE release (during wind-up) with the same Attack.Name ("bolt") and different Starts.
            Arena b = new();
            b.Game.Walls.Add(lowCover);
            ActorId highShooter = b.Put("guard", "red", new(0, 0, 0));
            ActorId lowShooter = b.Put("guard", "red", new(3, 0, 0));
            ActorId highShotTarget = b.Put("captain", "blue", new(0, 0, -5));
            ActorId lowShotTarget = b.Put("captain", "blue", new(3, 0, -5));

            b.Game.Attacks["high-bolt"] = highBolt;
            b.Game.Attacks["low-bolt"] = lowBolt;
            Assert.True(b.Game.Strikes.Begin(highShooter, "high-bolt", North));
            Assert.True(b.Game.Strikes.Begin(lowShooter, "low-bolt", North));
            b.Run(6); // Still in 0.2s wind-up before the bolts leave the hand!

            if (save)
            {
                var saved = b.SaveJson();
                (b, IReadOnlyList<string> dropped, _) = Arena.LoadJson(
                    saved,
                    named: contextual ? null : name => name == Bolt.Name ? Bolt : null,
                    namedByActor: contextual ? (who, name) => name == Bolt.Name ? (who == highShooter ? highBolt : lowBolt) : null : null,
                    beforeStrikes: loaded => loaded.Game.Walls.Add(lowCover));
                Assert.Empty(dropped);
            }
            b.Run(60);
            return (hb, lb, b.Game.LifeOf(highShotTarget), b.Game.LifeOf(lowShotTarget));
        }
    }

    // 7. Place-local coordinates: save, move the scene origin far away, load with a shot in the air.

    [Fact]
    public void Moving_the_scene_origin_between_save_and_load_keeps_a_shot_in_the_air_on_target()
    {
        Vector3 beforeOrigin = new(120, 4, -85), afterOrigin = new(-430, -18, 290);
        Arena a = new(offset: beforeOrigin);
        ActorId mage = a.Put("guard", "red", new(2, 0, 1));
        ActorId target = a.Put("captain", "blue", new(2, 0, -9));

        Assert.True(a.Game.Strikes.Begin(mage, "fireball", North));
        a.Run(35); // In flight in place coordinates.
        Shot before = Assert.Single(a.Game.Strikes.Shots.ToArray());

        var saved = a.SaveJson();
        (Arena loaded, IReadOnlyList<string> dropped, _) = Arena.LoadJson(saved, offset: afterOrigin);
        Assert.Empty(dropped);
        Shot after = Assert.Single(loaded.Game.Strikes.Shots.ToArray());
        Assert.Equal(before.At, after.At); // Place coordinates unchanged despite moved origin.

        loaded.Run(120);
        Burst burst = Assert.Single(loaded.Blasts.Bursts);
        Assert.Equal(94, loaded.Game.LifeOf(target), 2);
        // Burst spot is in place coordinates near target (2, ~1.17, -9), not shifted by afterOrigin.
        Assert.InRange(Vector2.Distance(new(burst.At.X, burst.At.Z), new(2, -9)), 0, .5f);
    }

    // 8. Allocation check: keeping up a cast and flying a shot allocate 0 bytes per step and per beat.

    [Fact]
    public void Stepping_a_kept_up_beam_across_beats_and_a_shot_in_flight_allocates_nothing() => Bed.Run([], bed =>
    {
        Arena a = new(barriers: new Barriers(bed.Engine.Spatial, bed.Session));
        a.Game.Log.Switch(false);
        ActorId caster = a.Put("guard", "red", new(0, 0, 0));
        ActorId archer = a.Put("guard", "red", new(2, 0, 0));
        ActorId target = a.Put("captain", "blue", new(0, 0, -25));
        Attack longBeam = new("long-beam", 30, .1f, .2f) { As = Reaching.Spell, Cast = new(CastTo.Line) { Harms = true, Keeps = new(.1f) { Longest = 100 } } };
        Attack slowShot = new("slow-shot", 200, .1f, .2f) { Speed = 2, Starts = .65f };
        a.Register("long-beam", longBeam);
        a.Register("slow-shot", slowShot);

        Assert.True(a.Game.Strikes.Begin(caster, "long-beam", North, at: target));
        Assert.True(a.Game.Strikes.Begin(archer, "slow-shot", North));
        a.Run(25); // Warm up: beam is keeping up past beat 1, shot is in flight.
        Assert.Equal(DoingIs.Keeping, a.DoingOf(caster).Is);
        Assert.Single(a.Game.Strikes.Shots.ToArray());
        a.Game.Cast.EnsureCapacity(1000);

        // Step across 15 steps (0.25 s, covering 2+ beam beats and 15 shot flight steps) with 0 managed bytes allocated.
        long bytes = Memory.Least(10, () =>
        {
            a.Game.Cast.Clear();
            for (int i = 0; i < 15; i++) a.Game.Strikes.Step(Seconds);
        });
        Assert.Equal(0, bytes);
    });

    // 9. Seeded fights (same shape as /data/evidence/rusty-worlds/13080): saving and loading at a random moment
    // mid-fight reproduces the exact same fight as running without a save.

    [Fact]
    public void Seeded_fights_with_a_save_at_a_random_moment_match_the_run_without_a_save()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            int saveStep = 80 + new Random(seed + 999).Next(500);
            string withoutSave = RunSeededFight(seed, saveAt: null, withFlails: seed >= 10);
            string withSave = RunSeededFight(seed, saveAt: saveStep, withFlails: seed >= 10);
            Assert.Equal(withoutSave, withSave);
        }
    }

    internal static string RunSeededFight(int seed, int? saveAt, bool withFlails)
    {
        Random r = new(seed);
        (Hamlet game, BlastTests.Powder? powder, List<ActorId> all, ActorId you, PressureValues values) = MakeFight(seed, r, withFlails);
        int now = 0, hits = 0;
        void Wire(Hamlet g)
        {
            if (withFlails)
            {
                g.Steps = new() { Push = (ref Impact<BlowAt> hit) => { if (++hits % 23 == 0) hit.Does = HitDoes.Stagger; } };
                g.AsksGuard = (ref Impact<BlowAt> hit) => { if ((now / 40 + hits) % 6 == 0) hit.TurnAside(hits % 2 == 0 ? 1 : .5f); };
                g.OnGetsUp = _ => now % 60 == 0;
            }
            if (seed % 5 != 4) g.Presses = who => who == you ? values : null;
            g.StrikesAt = who => who == you ? StruckAt.SeenFromInside : StruckAt.SeenFromOutside;
            ReelValues light = new() { Weight = .5f }, heavy = new() { Weight = 3.5f, FlinchStops = false };
            g.Reels = who => who == you ? heavy : all.IndexOf(who) % 3 == 0 ? light : new();
            g.Guarding = who => (now / 50 + all.IndexOf(who)) % 5 == 0 ? .1f : null;
            g.LetsGo = who => (now + all.IndexOf(who)) % 7 != 0;
            g.Misses = who => (now / 9 + all.IndexOf(who)) % 11 == 0 ? "dodged" : null;
        }
        Wire(game);

        string[] deeds = [.. game.Attacks.Keys];
        System.Text.StringBuilder o = new();
        int told = 0, ended = 0, away = 0;
        for (now = 0; now < 900; now++)
        {
            if (saveAt == now && away == 0)
            {
                // Save everything as JSON and restore into a brand-new Hamlet/Ledger/Roster/Strikes.
                string ledgerJson = JsonSerializer.Serialize(game.Ledger.Read(), Whole);
                string strikesJson = JsonSerializer.Serialize(game.Strikes.Save(), Whole);
                string? pressureJson = game.Strikes.KeepsPressure(you) is PressureState ps ? JsonSerializer.Serialize(ps, Whole) : null;
                Dictionary<ulong, DoingState> doingMap = [];
                foreach (ActorId who in all)
                    if (game.Roster.TryGet(who, out Actor? a) && a.TryGet(out Doing? d)) doingMap[who.Value] = d.State;
                string doingJson = JsonSerializer.Serialize(doingMap, Whole);
                Dictionary<ActorId, string> namesCopy = new(game.Names);
                Dictionary<string, Attack> attacksByName = game.Attacks.Values.ToDictionary(static a => a.Name);
                var wallsCopy = game.Walls.ToList();
                var sealsCopy = game.Seals.ToList();
                double clockNow = game.Roster.Now;

                LedgerState<Kept, string> ledger = JsonSerializer.Deserialize<LedgerState<Kept, string>>(ledgerJson, Whole)!;
                Hamlet loaded = new(ledger, clockNow)
                {
                    Between = static (side, other) => side == other ? Attitude.Friendly : Attitude.Hostile,
                    Kinds = new() { ["captain"] = (400, new Body(Hamlet.Person)), ["guard"] = (45, new Body(Hamlet.Person)), ["child"] = (45, new Body(new BodySize(.2f, 1.1f))) },
                };
                foreach ((string k, Attack atk) in game.Attacks) loaded.Attacks[k] = atk;
                foreach ((ActorId k, string v) in namesCopy) loaded.Names[k] = v;
                loaded.Walls.AddRange(wallsCopy);
                loaded.Seals.AddRange(sealsCopy);
                Wire(loaded);
                loaded.Roster.Belong(Hamlet.Gate, []);
                loaded.Roster.Step(loaded.Roster.Now);
                Dictionary<ulong, DoingState> restoredDoings = JsonSerializer.Deserialize<Dictionary<ulong, DoingState>>(doingJson, Whole)!;
                foreach (ActorId who in all)
                {
                    if (!loaded.Roster.TryGet(who, out Actor? a)) continue;
                    string kind = loaded.Names[who];
                    string side = kind.StartsWith("captain") ? "captain" : kind.StartsWith("child") ? "child" : "guard";
                    a.Add(new Side(side));
                    a.Add<IMind>(new OneWish("nothing"));
                    if (restoredDoings.TryGetValue(who.Value, out DoingState ds)) a.Add(new Doing { State = ds });
                }
                IReadOnlyList<string> dropped = loaded.Strikes.Restore(JsonSerializer.Deserialize<StrikesState>(strikesJson, Whole)!, name => attacksByName.GetValueOrDefault(name));
                Assert.Empty(dropped);
                if (pressureJson is not null) loaded.Strikes.Restores(you, JsonSerializer.Deserialize<PressureState>(pressureJson, Whole)!);
                game = loaded;
                told = game.Told.Count;
                ended = game.Ended.Count;
            }

            if (seed % 4 == 3)
            {
                if (away == 0 && r.Next(300) == 0)
                {
                    away = 3 + r.Next(20);
                    game.Grounds[Hamlet.Gate] = Ground.Elsewhere;
                    game.Roster.Step(game.Roster.Now);
                }
                else if (away > 0 && --away == 0)
                {
                    game.Grounds.Clear();
                    game.Roster.Step(game.Roster.Now);
                }
            }
            foreach (ActorId who in all)
            {
                if (!game.Roster.TryGet(who, out Actor? actor) || game.Roster.StandingOf(who).Fate != Fate.Alive) continue;
                if (!actor.TryGet(out Doing? doing)) actor.Add(doing = new Doing());
                string kind = game.Names[who];
                ActorId at = who == you || kind.StartsWith("child") ? all[1 + r.Next(6)] : r.Next(4) == 0 ? all[7 + r.Next(2)] : you;
                if (!game.Roster.TryGet(at, out _)) continue;
                Vector3 feet = game.Roster.StandingOf(who).Feet, to = game.Roster.StandingOf(at).Feet - feet;
                float far = new Vector2(to.X, to.Z).Length(), yaw = far > .01f ? Facing.Yaw(to) : 0;
                if (doing.Is == DoingIs.Free && doing.Attack is null)
                    game.Roster.Walk(who, feet + (who != you && far > 1.6f ? to * (2.5f * Seconds / far) : default) + doing.Goes(), yaw);
                else if (doing.Attack?.Lunge is null)
                    game.Roster.Walk(who, feet + doing.Goes(), game.Roster.StandingOf(who).Yaw);
                int roll = r.Next(100);
                if (roll < 6)
                {
                    string deed = deeds[r.Next(deeds.Length)];
                    bool began = game.Strikes.Begin(who, deed, r.Next(3) == 0 ? to with { Y = -0.3f + (float)r.NextDouble() * .6f } : null, r.Next(8) == 0 ? null : at);
                    o.Append($"{now} {kind} {deed} {began} {doing.Attack?.WindUp}\n");
                }
                else if (roll == 6 && r.Next(4) == 0) doing.Stops();
                else if (roll < 12 && to.LengthSquared() > .01f) game.Strikes.Aim(who, to);
                else if (roll == 12)
                {
                    game.Strikes.IsAfter(who, at);
                    o.Append($"turn {game.Strikes.HasTurn(who, game.Attacks[deeds[r.Next(deeds.Length)]], at)}\n");
                }
            }
            if (r.Next(90) == 0 && game.Roster.TryGet(you, out _)) game.Strikes.LooksAbout(you);
            game.Strikes.Step(r.Next(40) == 0 ? .11f : Seconds);
            foreach (ActorId who in all)
            {
                if (!game.Roster.TryGet(who, out Actor? actor)) { o.Append("- "); continue; }
                Standing s = game.Roster.StandingOf(who);
                o.Append($"{s.Feet.X:F4},{s.Feet.Y:F4},{s.Feet.Z:F4} {s.Yaw:F4} {s.Fate} {game.LifeOf(who):F4} ");
                if (actor.TryGet(out Doing? d))
                    o.Append($"{d.Is} {d.Now} {d.Into:F4} {d.Until:F4} {d.Count} {d.At} {d.IsOpen} {d.Rise:F4} {d.Longer:F4}");
                if (game.Strikes.ThreatTo(you, who)?.State is ThreatState ts)
                    o.Append($" T({ts.SinceKnown:F4},{ts.HasShot})");
                o.Append('\n');
            }
            foreach (Shot shot in game.Strikes.Shots)
                o.Append($"shot {shot.By} {shot.Attack.Name} {shot.At.X:F4},{shot.At.Y:F4},{shot.At.Z:F4} {shot.Way.X:F4},{shot.Way.Y:F4},{shot.Way.Z:F4} {shot.Gone:F4} {shot.Spared}\n");
            for (; told < game.Told.Count; told++) o.Append(game.Told[told]).Append('\n');
            for (; ended < game.Ended.Count; ended++) o.Append($"ended {game.Ended[ended].On} {game.Ended[ended].Who} {game.Ended[ended].Shot.At.X:F4},{game.Ended[ended].Shot.At.Z:F4}\n");
            if (game.Strikes.PressureOn(you) is { } p) o.Append($"left {p.Left:F4}\n");
        }
        return o.ToString();
    }

    private static (Hamlet Game, BlastTests.Powder? Powder, List<ActorId> All, ActorId You, PressureValues Values) MakeFight(int seed, Random r, bool withFlails)
    {
        Hamlet game = new()
        {
            Between = static (side, other) => side == other ? Attitude.Friendly : Attitude.Hostile,
            Kinds = new() { ["captain"] = (400, new Body(Hamlet.Person)), ["guard"] = (45, new Body(Hamlet.Person)), ["child"] = (45, new Body(new BodySize(.2f, 1.1f))) },
        };
        game.Attacks["cut"] = new("cut", 2.2f, .5f, .3f);
        game.Attacks["slow"] = new("slow", 2.5f, 1.2f, .4f) { Heavy = true, Push = 2, Force = 1.5f };
        game.Attacks["sweep"] = new("sweep", 2.4f, .3f, .3f) { HalfArc = MathF.PI / 2, Most = 5, Lasts = .2f };
        game.Attacks["shoot"] = new("bow", 40, .9f, .3f) { Speed = 20 };
        game.Attacks["quick"] = new("dart", 25, .2f, .2f) { Speed = 9, Push = .5f };
        game.Attacks["lunge"] = new("lunge", Above);
        BlastTests.Powder? powder = null;
        if (seed % 3 == 0) game.Walls.Add((new(-1, 0, 2.5f), new(1.5f, 3, 2.8f)));
        if (seed % 3 == 1) game.Seals.Add(new(7, new(1.2f, 0, -1.6f), new(1.6f, 1.8f, -1.2f)));
        List<ActorId> all = [];
        ActorId Put(string kind, Vector3 feet)
        {
            ActorId who = game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, feet));
            game.Roster.Step(game.Roster.Now);
            game.Names[who] = kind + all.Count;
            if (game.Roster.TryGet(who, out Actor? actor))
            {
                actor.Add(new Side(kind));
                actor.Add<IMind>(new OneWish("nothing"));
            }
            all.Add(who);
            return who;
        }
        float F(float from, float to) => from + (float)r.NextDouble() * (to - from);
        ActorId you = Put("captain", default);
        for (int i = 0; i < 6; i++) Put("guard", new(F(-7, 7), 0, F(-7, 7)));
        for (int i = 0; i < 2; i++) Put("child", new(F(-3, 3), 0, F(-3, 3)));
        PressureValues values = new() { Pause = F(.5f, 2.5f), AtOnce = 1 + r.Next(3), Knows = 5, UnknownLast = r.Next(2) == 0, FirstMisses = r.Next(2) == 0 };
        return (game, powder, all, you, values);
    }
}
