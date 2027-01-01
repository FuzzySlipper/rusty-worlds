using System.Numerics;
using System.Text.Json;
using Rusty.Engine;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Developing;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Actors;

/// <summary>
/// Fighting with two hands at once (#13181): independent hand clocks, Chaos 60 Hz revolver + left bolt timings,
/// GuardTakes, rifle support hand, turn/pressure sharing, flinch/stagger/parry-opening rules, ambiguity &amp; deed targeting,
/// moment-before-hand ordering, mid-overlap save/load, handless property coherence, overlays/inspector, and 0-byte allocation.
/// </summary>
public sealed class TwoHandsTests
{
    private const float Tick = 1f / 60;
    private static readonly Vector3 North = -Vector3.UnitZ;
    private static readonly Vector3 East = Vector3.UnitX;
    private static readonly JsonSerializerOptions Whole = new() { IncludeFields = true };

    private static readonly Attack SwordRight = new("sword", 2.4f, .30f, .45f) { Hands = Hands.Right, Push = .5f };
    private static readonly Attack BoltLeft = new("bolt-left", 30f, .50f, .40f)
    {
        Hands = Hands.Left, Speed = 20f, Starts = .65f, Girth = .08f, As = Reaching.Spell,
        Cast = new(CastTo.Line) { Harms = true, FlinchBreaks = false, Slows = false },
    };
    private static readonly Attack BoltRight = BoltLeft with { Name = "bolt-right", Hands = Hands.Right };
    private static readonly Attack ShieldLeft = new("shield-left", 0f, .20f, .30f)
    {
        Hands = Hands.Left, As = Reaching.Spell,
        Cast = new(CastTo.Oneself) { Harms = false, FlinchBreaks = false, Slows = false, Keeps = new(.25f) { Longest = 2.0f } },
    };
    private static readonly Attack SlowBeamLeft = new("beam-left", 14f, .25f, .30f)
    {
        Hands = Hands.Left, Starts = .65f, As = Reaching.Spell,
        Cast = new(CastTo.Line) { Harms = true, Slows = true, Keeps = new(.25f) { Longest = 1.5f } },
    };
    private static readonly Attack RifleBoth = new("rifle", 40f, 10f / 60f, 30f / 60f)
    {
        Hands = Hands.Both, Speed = 80f, Starts = .65f,
    };
    private static readonly Attack RevolverRight = new("revolver", 40f, 8f / 60f, 22f / 60f)
    {
        Hands = Hands.Right, Speed = 80f, Starts = .65f,
    };
    private static readonly Attack ChaosBoltLeft = new("chaos-bolt", 40f, 30f / 60f, 24f / 60f)
    {
        Hands = Hands.Left, Speed = 25f, Starts = .65f, Girth = .08f, As = Reaching.Spell,
        Cast = new(CastTo.Line) { Harms = true, FlinchBreaks = false, Slows = false },
    };
    private static readonly Attack ShoutNone = new("shout", 0f, .15f, .20f)
    {
        Hands = Hands.None, As = Reaching.Spell,
        Cast = new(CastTo.Oneself) { Harms = false, Slows = false },
    };
    private static readonly Lunge RightLungeCurve = new(
        new(.30f, .10f, .40f) { Holds = .10f },
        new(new(.2f, 1.95f, -.05f), new(.05f, 1.4f, .55f), 0, 140) { EndsUp = -8 },
        new(1.4f, 2.2f) { ToSide = .35f },
        new(120, .6f, 180, .15f))
    { ComesTo = 1.5f, ComesAtMost = 1.2f };

    private sealed class Rig : IStrikeRules
    {
        internal Hamlet Game { get; }
        internal Strikes Strikes { get; }
        internal Dictionary<string, Attack> ByName { get; } = [];
        internal List<(int Tick, ActorId Who, string Name, ulong Deed)> BeganLog { get; } = [];
        internal List<(int Tick, ActorId Who, string Name, ulong Deed)> Released { get; } = [];
        internal List<(int Tick, ActorId Who, string Name, int Beat, ulong Deed)> Beats { get; } = [];
        internal List<(int Tick, ActorId Who, string Name, string? Why)> KeptEnded { get; } = [];
        internal int CurrentTick { get; private set; }
        internal Func<ActorId, Attack, bool>? OnLetsGo { get; set; }
        internal Func<ActorId, Attack, int, bool>? OnPays { get; set; }
        internal Func<ActorId, PressureValues?>? OnPressure { get; set; }

        internal Rig(LedgerState<Kept, string>? savedLedger = null, Barriers? barriers = null)
        {
            Game = new Hamlet(savedLedger, barriers: barriers)
            {
                Between = static (side, other) => side == other ? Attitude.Friendly : Attitude.Hostile,
                Kinds = new() { ["hero"] = (100, new Body(Hamlet.Person)), ["foe"] = (100, new Body(Hamlet.Person)) },
            };
            Strikes = new Strikes(Game.Ledger, Game.Roster, Game.Harm, Game.Barriers, this);
            Register("sword", SwordRight);
            Register("bolt-left", BoltLeft);
            Register("bolt-right", BoltRight);
            Register("shield-left", ShieldLeft);
            Register("beam-left", SlowBeamLeft);
            Register("rifle", RifleBoth);
            Register("revolver", RevolverRight);
            Register("chaos-bolt", ChaosBoltLeft);
            Register("shout", ShoutNone);
            Register("lunge-right", new Attack("lunge-right", RightLungeCurve) { Hands = Hands.Right });
            Register("lunge-left", new Attack("lunge-left", RightLungeCurve) { Hands = Hands.Left });
        }

        public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal) => Game.AttackOf(who, actor, deed, out refusal);
        public void Began(ActorId who, Actor actor, Attack attack) => BeganLog.Add((CurrentTick, who, attack.Name, attack.Deed));
        public bool LetsGo(ActorId who, Actor actor, Attack attack)
        {
            bool ok = OnLetsGo?.Invoke(who, attack) ?? true;
            if (ok) Released.Add((CurrentTick, who, attack.Name, attack.Deed));
            return ok;
        }
        public bool Pays(ActorId who, Actor actor, Attack attack, int beat)
        {
            bool ok = OnPays?.Invoke(who, attack, beat) ?? true;
            if (ok) Beats.Add((CurrentTick, who, attack.Name, beat, attack.Deed));
            return ok;
        }
        public void Kept(in KeptUp cast, string? why) => KeptEnded.Add((CurrentTick, cast.By, cast.With.Name, why));
        public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why) => Game.BlowOf(who, attack, met, out why);
        public bool Spares(ActorId who, ActorId met) => Game.Spares(who, met);
        public void Comes(ActorId who, Actor actor, in LungeStep step, float seconds) => Game.Comes(who, actor, step, seconds);
        public PressureValues? PressureOn(ActorId who, Actor actor) => OnPressure?.Invoke(who);

        internal void Register(string key, Attack attack)
        {
            Game.Attacks[key] = attack;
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

        internal Doing DoingOf(ActorId who) => Game.Roster.TryGet(who, out Actor? actor) ? actor.Get<Doing>() : throw new InvalidOperationException();

        internal void Step(float seconds = Tick)
        {
            CurrentTick++;
            Strikes.Step(seconds);
        }

        internal void Run(int ticks, float seconds = Tick)
        {
            for (int i = 0; i < ticks; i++) Step(seconds);
        }
    }

    // 1. Full overlap in both orders keeps solo timings to the last digit.

    [Fact]
    public void Sword_and_bolt_overlap_in_both_orders_with_exact_solo_timing()
    {
        // Solo right sword.
        Rig soloRight = new();
        ActorId h1 = soloRight.Put("hero", "blue", Vector3.Zero);
        ActorId f1 = soloRight.Put("foe", "red", new(0, 0, -1.8f));
        Assert.True(soloRight.Strikes.Begin(h1, "sword", out ulong rSolo, North));
        Assert.True(rSolo > 0);
        int swordHitSolo = -1, swordFreeSolo = -1;
        double foeHpSolo = soloRight.Game.LifeOf(f1);
        for (int t = 1; t <= 80; t++)
        {
            soloRight.Step();
            if (swordHitSolo < 0 && soloRight.Game.LifeOf(f1) < foeHpSolo) swordHitSolo = t;
            if (swordFreeSolo < 0 && soloRight.DoingOf(h1).IsFree(Hands.Right)) swordFreeSolo = t;
        }

        // Solo left bolt.
        Rig soloLeft = new();
        ActorId h2 = soloLeft.Put("hero", "blue", Vector3.Zero);
        ActorId f2 = soloLeft.Put("foe", "red", new(0, 0, -5f));
        Assert.True(soloLeft.Strikes.Begin(h2, "bolt-left", out ulong lSolo, North));
        Assert.True(lSolo > 0);
        int boltReleaseSolo = -1, boltFreeSolo = -1;
        for (int t = 1; t <= 80; t++)
        {
            soloLeft.Step();
            if (boltReleaseSolo < 0 && soloLeft.Released.Count > 0) boltReleaseSolo = t;
            if (boltFreeSolo < 0 && soloLeft.DoingOf(h2).IsFree(Hands.Left)) boltFreeSolo = t;
        }

        // Order A: sword during the whole of a bolt (bolt starts tick 0, sword starts tick 5).
        Rig orderA = new();
        ActorId hA = orderA.Put("hero", "blue", Vector3.Zero);
        ActorId fA = orderA.Put("foe", "red", new(0, 0, -1.8f));
        Assert.True(orderA.Strikes.Begin(hA, "bolt-left", out ulong boltA, North));
        int boltReleaseA = -1, boltFreeA = -1, swordHitA = -1, swordFreeA = -1;
        double hpA = orderA.Game.LifeOf(fA);
        for (int t = 1; t <= 90; t++)
        {
            if (t == 6) Assert.True(orderA.Strikes.Begin(hA, "sword", out ulong sA, North) && sA > 0);
            orderA.Step();
            if (boltReleaseA < 0 && orderA.Released.Count > 0) boltReleaseA = t;
            if (boltFreeA < 0 && orderA.DoingOf(hA).IsFree(Hands.Left)) boltFreeA = t;
            if (t >= 6 && swordHitA < 0 && orderA.Game.LifeOf(fA) < hpA) swordHitA = t - 5;
            if (t >= 6 && swordFreeA < 0 && orderA.DoingOf(hA).IsFree(Hands.Right)) swordFreeA = t - 5;
        }
        Assert.Equal((boltReleaseSolo, boltFreeSolo), (boltReleaseA, boltFreeA));
        Assert.Equal((swordHitSolo, swordFreeSolo), (swordHitA, swordFreeA));

        // Order B: bolt during the whole of a sword swing (sword starts tick 0, bolt starts tick 5).
        Rig orderB = new();
        ActorId hB = orderB.Put("hero", "blue", Vector3.Zero);
        ActorId fB = orderB.Put("foe", "red", new(0, 0, -1.8f));
        Assert.True(orderB.Strikes.Begin(hB, "sword", out ulong sB, North));
        int boltReleaseB = -1, boltFreeB = -1, swordHitB = -1, swordFreeB = -1;
        double hpB = orderB.Game.LifeOf(fB);
        for (int t = 1; t <= 90; t++)
        {
            if (t == 6) Assert.True(orderB.Strikes.Begin(hB, "bolt-left", out ulong bB, North) && bB > 0);
            orderB.Step();
            if (swordHitB < 0 && orderB.Game.LifeOf(fB) < hpB) swordHitB = t;
            if (swordFreeB < 0 && orderB.DoingOf(hB).IsFree(Hands.Right)) swordFreeB = t;
            if (t >= 6 && boltReleaseB < 0 && orderB.Released.Count > 0) boltReleaseB = t - 5;
            if (t >= 6 && boltFreeB < 0 && orderB.DoingOf(hB).IsFree(Hands.Left)) boltFreeB = t - 5;
        }
        Assert.Equal((swordHitSolo, swordFreeSolo), (swordHitB, swordFreeB));
        Assert.Equal((boltReleaseSolo, boltFreeSolo), (boltReleaseB, boltFreeB));
    }

    // 2. Exact Chaos 60 Hz revolver + left bolt overlap (den-01MB14FVECJ7C0PMCWRGFMQ17N).

    [Theory]
    [InlineData(36)] // while left bolt is still winding up
    [InlineData(48)] // during left bolt recovery
    public void Chaos_revolver_and_left_bolt_match_solo_60hz_schedule_and_costs(int secondShotTick)
    {
        // Measure solo revolver timing first.
        Rig soloGun = new();
        ActorId gHero = soloGun.Put("hero", "blue", Vector3.Zero);
        Assert.True(soloGun.Strikes.Begin(gHero, "revolver", out _, North));
        int soloFireTick = -1, soloAvailTick = -1;
        for (int t = 1; t <= 40; t++)
        {
            soloGun.Step();
            if (soloFireTick < 0 && soloGun.Released.Count > 0) soloFireTick = t;
            if (soloAvailTick < 0 && soloGun.DoingOf(gHero).IsFree(Hands.Right)) soloAvailTick = t;
        }
        Assert.InRange(soloFireTick, 8, 9);
        Assert.InRange(soloAvailTick, 30, 31);

        // Measure solo bolt timing.
        Rig soloBolt = new();
        ActorId bHero = soloBolt.Put("hero", "blue", Vector3.Zero);
        Assert.True(soloBolt.Strikes.Begin(bHero, "chaos-bolt", out _, North));
        int soloBoltRelease = -1, soloBoltAvail = -1;
        for (int t = 1; t <= 70; t++)
        {
            soloBolt.Step();
            if (soloBoltRelease < 0 && soloBolt.Released.Count > 0) soloBoltRelease = t;
            if (soloBoltAvail < 0 && soloBolt.DoingOf(bHero).IsFree(Hands.Left)) soloBoltAvail = t;
        }
        Assert.InRange(soloBoltRelease, 30, 31);
        Assert.InRange(soloBoltAvail, 54, 55);

        // Combined Chaos run: 6-round cylinder, 100 focus (4 focus per bolt).
        int rounds = 6, focus = 100;
        Rig rig = new();
        rig.OnLetsGo = (_, attack) =>
        {
            if (attack.Name == RevolverRight.Name)
            {
                if (rounds <= 0) return false;
                rounds--;
                return true;
            }
            if (attack.Name == ChaosBoltLeft.Name)
            {
                if (focus < 4) return false;
                focus -= 4;
                return true;
            }
            return true;
        };
        ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
        Doing doing = rig.DoingOf(hero);

        List<int> gunFires = [], boltReleases = [];
        int firstGunFree = -1, secondGunFree = -1, boltFree = -1;

        // Tick 0: first revolver press.
        Assert.True(rig.Strikes.Begin(hero, "revolver", out ulong shot1, North) && shot1 > 0);
        for (int t = 1; t <= 100; t++)
        {
            if (t == 12)
            {
                // During revolver recovery, begin left bolt.
                Assert.Equal(DoingIs.Recovery, doing.Of(Hands.Right).Is);
                Assert.True(doing.IsFree(Hands.Left));
                Assert.True(rig.Strikes.Begin(hero, "chaos-bolt", out ulong bolt, North) && bolt > 0);
            }
            if (t == secondShotTick)
            {
                Assert.False(doing.IsFree(Hands.Left));
                Assert.True(doing.IsFree(Hands.Right));
                Assert.True(rig.Strikes.Begin(hero, "revolver", out ulong shot2, North) && shot2 > 0);
            }
            int before = rig.Released.Count;
            rig.Step();
            for (int i = before; i < rig.Released.Count; i++)
            {
                if (rig.Released[i].Name == RevolverRight.Name) gunFires.Add(t);
                else if (rig.Released[i].Name == ChaosBoltLeft.Name) boltReleases.Add(t);
            }
            if (firstGunFree < 0 && doing.IsFree(Hands.Right)) firstGunFree = t;
            if (t >= secondShotTick && secondGunFree < 0 && doing.IsFree(Hands.Right)) secondGunFree = t;
            if (t >= 12 && boltFree < 0 && doing.IsFree(Hands.Left)) boltFree = t;
        }

        Assert.Equal([soloFireTick, secondShotTick - 1 + soloFireTick], gunFires);
        Assert.Equal([11 + soloBoltRelease], boltReleases);
        Assert.Equal(soloAvailTick, firstGunFree);
        Assert.Equal(secondShotTick - 1 + soloAvailTick, secondGunFree);
        Assert.Equal(11 + soloBoltAvail, boltFree);
        Assert.Equal((4, 96), (rounds, focus));
    }

    // 3. Same-hand conflict: right bolt blocks right swing until recovery ends.

    [Fact]
    public void Right_bolt_blocks_right_swing_until_recovery_ends()
    {
        Rig rig = new();
        ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
        Doing doing = rig.DoingOf(hero);

        Assert.True(rig.Strikes.Begin(hero, "bolt-right", out ulong bolt, North) && bolt > 0);
        Assert.Equal(Hands.Right, doing.BusyHands);
        Assert.False(doing.IsFree(Hands.Right));
        Assert.True(doing.IsFree(Hands.Left));

        Assert.True(rig.Strikes.Begin(hero, "sword", out ulong refused, North));
        Assert.Equal(0ul, refused);

        // During recovery, still blocked.
        rig.Run(35);
        Assert.Equal(DoingIs.Recovery, doing.Of(Hands.Right).Is);
        Assert.True(rig.Strikes.Begin(hero, "sword", out refused, North));
        Assert.Equal(0ul, refused);

        // After recovery completes, right swing succeeds.
        rig.Run(30);
        Assert.True(doing.IsFree(Hands.Right));
        Assert.True(rig.Strikes.Begin(hero, "sword", out ulong sword, North) && sword > 0);
    }

    // 4. Kept-up left shield while right strikes and shoots.

    [Fact]
    public void Left_shield_stays_kept_up_while_right_hand_strikes_and_shoots()
    {
        Rig rig = new();
        ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
        ActorId foe = rig.Put("foe", "red", new(0, 0, -1.8f));
        Doing doing = rig.DoingOf(hero);

        Assert.True(rig.Strikes.Begin(hero, "shield-left", out ulong shield, North) && shield > 0);
        rig.Run(15); // past 0.2s windup -> Keeping
        Assert.Equal(DoingIs.Keeping, doing.Of(Hands.Left).Is);
        Assert.Single(rig.Strikes.KeptUp.ToArray());

        // Strike with right sword while keeping shield up in left.
        double hpBefore = rig.Game.LifeOf(foe);
        Assert.True(rig.Strikes.Begin(hero, "sword", out ulong sword, North) && sword > 0);
        rig.Run(50);
        Assert.True(rig.Game.LifeOf(foe) < hpBefore);
        Assert.Equal(DoingIs.Keeping, doing.Of(Hands.Left).Is);
        Assert.Single(rig.Strikes.KeptUp.ToArray());

        // Shoot with right revolver while keeping shield up in left.
        Assert.True(rig.Strikes.Begin(hero, "revolver", out ulong shot, North) && shot > 0);
        rig.Run(15);
        Assert.Equal(DoingIs.Keeping, doing.Of(Hands.Left).Is);

        // LetsGo (unambiguous — only left is kept up) ends shield without touching right recovery.
        Assert.Equal(DoingIs.Recovery, doing.Of(Hands.Right).Is);
        Assert.True(rig.Strikes.LetsGo(hero));
        rig.Step();
        Assert.Empty(rig.Strikes.KeptUp.ToArray());
        Assert.Equal(DoingIs.Recovery, doing.Of(Hands.Right).Is);
        Assert.Contains(rig.KeptEnded, k => k.Name == ShieldLeft.Name && k.Why == "let go");
    }

    // 5. GuardTakes: Chaos pistol left-arm guard vs blade right-arm guard.

    [Fact]
    public void GuardTakes_decides_which_hand_conflicts_with_guard()
    {
        // Chaos pistol: GuardTakes = Hands.Left.
        Rig rig = new();
        ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
        Doing doing = rig.DoingOf(hero);
        doing.Guard = new Guard();
        doing.GuardTakes = Hands.Left;

        GuardNow now = new() { Values = new(), Breath = 60 };
        doing.Guard.Press();
        Assert.True(doing.Guards(0, now).Rose);
        doing.Guards(.2f, now);
        Assert.Equal(GuardIs.Up, doing.Guard.Does);
        Assert.Equal(DoingIs.Guard, doing.Of(Hands.Left).Is);
        Assert.Equal(DoingIs.Free, doing.Of(Hands.Right).Is);

        // Right pistol does NOT drop left-arm guard.
        Assert.True(rig.Strikes.Begin(hero, "revolver", out ulong shot, North) && shot > 0);
        Assert.Equal(GuardIs.Up, doing.Guard.Does);
        Assert.Equal(DoingIs.Guard, doing.Of(Hands.Left).Is);
        Assert.Equal(DoingIs.Warning, doing.Of(Hands.Right).Is);

        // Left bolt DOES drop left-arm guard.
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", out ulong bolt, North) && bolt > 0);
        Assert.Equal(GuardIs.Down, doing.Guard.Does);

        // Raising left-arm guard cuts left recovery, leaves right recovery alone.
        rig.Run(35); // right is free or recovery, left is in recovery
        Assert.True(rig.Strikes.Begin(hero, "revolver", out _, North));
        rig.Run(12); // right in recovery, left still in recovery (windup 30 + rec 24 = 54 ticks total)
        Assert.Equal(DoingIs.Recovery, doing.Of(Hands.Right).Is);
        Assert.Equal(DoingIs.Recovery, doing.Of(Hands.Left).Is);
        doing.Guard.Press();
        Assert.True(doing.Guards(0, now).Rose);
        Assert.Equal(DoingIs.Guard, doing.Of(Hands.Left).Is);
        Assert.Equal(DoingIs.Recovery, doing.Of(Hands.Right).Is);

        // Blade guard: GuardTakes = Hands.Right leaves left bolt untouched.
        Rig bladeRig = new();
        ActorId knight = bladeRig.Put("hero", "blue", Vector3.Zero);
        Doing kd = bladeRig.DoingOf(knight);
        kd.Guard = new Guard();
        kd.GuardTakes = Hands.Right;
        kd.Guard.Press();
        kd.Guards(.2f, now);
        Assert.Equal(GuardIs.Up, kd.Guard.Does);
        Assert.True(bladeRig.Strikes.Begin(knight, "bolt-left", out _, North));
        Assert.Equal(GuardIs.Up, kd.Guard.Does);
        Assert.True(bladeRig.Strikes.Begin(knight, "sword", out _, North));
        Assert.Equal(GuardIs.Down, kd.Guard.Does);
    }

    // 6. Rifle (Hands.Both) lends support hand between shots and never half-starts.

    [Fact]
    public void Two_hand_rifle_lends_support_hand_and_never_half_starts()
    {
        Rig rig = new();
        ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
        Doing doing = rig.DoingOf(hero);

        Assert.True(rig.Strikes.Begin(hero, "rifle", out ulong r1, North) && r1 > 0);
        Assert.Equal(Hands.Both, doing.BusyHands);
        Assert.Equal(DoingIs.Warning, doing.Of(Hands.Right).Is);
        Assert.Equal(DoingIs.Warning, doing.Of(Hands.Left).Is);
        Assert.Equal(RifleBoth.Name, doing.Of(Hands.Left).Attack?.Name);

        // Left bolt refused while rifle is active.
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", out ulong refusedBolt, North));
        Assert.Equal(0ul, refusedBolt);

        // Rifle finishes -> left hand casts between shots.
        rig.Run(45);
        Assert.Equal(Hands.None, doing.BusyHands);
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", out ulong bolt, North) && bolt > 0);
        Assert.Equal(Hands.Left, doing.BusyHands);

        // Rifle refused while left bolt is active; right hand stays FREE (never half-started!).
        Assert.True(rig.Strikes.Begin(hero, "rifle", out ulong refusedRifle, North));
        Assert.Equal(0ul, refusedRifle);
        Assert.True(doing.IsFree(Hands.Right));
        Assert.Equal(DoingIs.Free, doing.Of(Hands.Right).Is);

        // Once left bolt recovery ends, rifle fires immediately.
        rig.Run(60);
        Assert.Equal(Hands.None, doing.BusyHands);
        Assert.True(rig.Strikes.Begin(hero, "rifle", out ulong r2, North) && r2 > 0);
    }

    // 7. Guardrail #7: one turn covers both hands; own other hand never blocks own turn or spares own shot;
    //    non-harmful left self-ward preserves Threat.Waited; at most one Lunge per actor.

    [Fact]
    public void One_turn_covers_both_hands_and_self_ward_keeps_waited_and_single_lunge()
    {
        Rig rig = new();
        PressureValues pressure = new() { Pause = 2, AtOnce = 2, Knows = 5, FirstMisses = false, Apart = .4f };
        ActorId player = rig.Put("hero", "blue", Vector3.Zero);
        ActorId enemy1 = rig.Put("foe", "red", new(0, 0, -2.0f), MathF.PI);
        ActorId enemy2 = rig.Put("foe", "red", new(1.2f, 0, -2.0f), MathF.PI);
        rig.OnPressure = who => who == player ? pressure : null;
        rig.Strikes.IsAfter(enemy1, player);
        rig.Strikes.IsAfter(enemy2, player);
        rig.Step();

        // Enemy 1 starts right sword (hits at 0.30s) AND left bolt (hits at ~0.60s) at player.
        // Own right sword must NOT block own left bolt, nor make own left bolt spared as ABlow/AnotherShot.
        Assert.True(rig.Strikes.Begin(enemy1, "sword", out ulong s1, at: player) && s1 > 0);
        Assert.True(rig.Strikes.Begin(enemy1, "bolt-left", out ulong b1, at: player) && b1 > 0);
        Assert.Equal(DoingIs.Warning, rig.DoingOf(enemy1).Of(Hands.Right).Is);
        Assert.Equal(DoingIs.Warning, rig.DoingOf(enemy1).Of(Hands.Left).Is);

        // Enemy 2 trying to strike at 0.30s (same hit moment as enemy1's sword) or 0.50s (close to enemy1's bolt)
        // sees enemy1's active deeds in ComingAt.
        Assert.False(rig.Strikes.HasTurn(enemy2, SwordRight, player));

        // Enemy 2 is waiting for a turn; casting a non-harmful left self-ward must NOT zero Threat.Waited!
        rig.Run(20);
        Threat threat2 = rig.Strikes.ThreatTo(player, enemy2)!;
        float waitedBefore = threat2.Waited;
        Assert.True(waitedBefore > .1f);
        Assert.True(rig.Strikes.Begin(enemy2, "shield-left", out ulong ward, at: enemy2) && ward > 0);
        Assert.True(threat2.WantsTurn);
        Assert.Equal(waitedBefore, threat2.Waited, 1e-5f);

        // At most one Lunge per actor: right lunge + left bolt allowed; right lunge + left lunge refused.
        Rig lungeRig = new();
        ActorId fighter = lungeRig.Put("foe", "red", Vector3.Zero);
        ActorId victim = lungeRig.Put("hero", "blue", new(0, 0, -2.0f));
        Assert.True(lungeRig.Strikes.Begin(fighter, "lunge-right", out ulong lr, at: victim) && lr > 0);
        Assert.True(lungeRig.Strikes.Begin(fighter, "lunge-left", out ulong ll, at: victim));
        Assert.Equal(0ul, ll); // second lunge refused!
        Assert.True(lungeRig.Strikes.Begin(fighter, "bolt-left", out ulong bl, at: victim) && bl > 0); // non-lunge left bolt allowed!

        // Two own shots in flight / winding up never cause Spared.AnotherShot against oneself,
        // including when the first hand's shot is already flying while the other hand settles.
        Rig dualShotRig = new();
        Attack slowRight = RevolverRight with { Name = "slow-right", Speed = 10f };
        Attack lateLeft = BoltLeft with { Name = "late-left", WindUp = .60f, Settles = .25f, Speed = 10f };
        dualShotRig.Register("slow-right", slowRight);
        dualShotRig.Register("late-left", lateLeft);
        ActorId target = dualShotRig.Put("hero", "blue", Vector3.Zero);
        ActorId shooter = dualShotRig.Put("foe", "red", new(0, 0, -10f), MathF.PI);
        dualShotRig.OnPressure = who => who == target ? pressure with { Near = 0 } : null;
        dualShotRig.Strikes.IsAfter(shooter, target);
        dualShotRig.Step();
        Assert.True(dualShotRig.Strikes.Begin(shooter, "slow-right", out _, at: target));
        Assert.True(dualShotRig.Strikes.Begin(shooter, "late-left", out _, at: target));
        dualShotRig.Run(12); // slow-right is now in flight (0.20s; reaches target at 1.13s), late-left hasn't settled yet (settles at 0.35s)
        Assert.Single(dualShotRig.Strikes.Shots.ToArray());
        dualShotRig.Run(30); // total 0.70s: late-left settled at 0.35s while slow-right was flying, and released at 0.60s!
        Shot[] shots = dualShotRig.Strikes.Shots.ToArray();
        Assert.Equal(2, shots.Length);
        Assert.All(shots, s => Assert.Equal(Spared.No, s.Spared));
    }

    // 8. Stagger, flinch, and parry opening (Guardrails #5 & #6).

    [Fact]
    public void Stagger_ends_both_hands_without_recalling_flying_shot()
    {
        Rig rig = new();
        ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
        Doing doing = rig.DoingOf(hero);

        Assert.True(rig.Strikes.Begin(hero, "revolver", out _, North));
        rig.Run(9); // revolver shot now in flight!
        Assert.Single(rig.Strikes.Shots.ToArray());

        Assert.True(rig.Strikes.Begin(hero, "bolt-left", out _, North));
        Assert.Equal(DoingIs.Warning, doing.Of(Hands.Left).Is);

        Assert.True(doing.Takes(HitDoes.Stagger, default, new ReelValues()));
        Assert.Equal(DoingIs.Stagger, doing.Is);
        Assert.Equal(DoingIs.Stagger, doing.Of(Hands.Right).Is);
        Assert.Equal(DoingIs.Stagger, doing.Of(Hands.Left).Is);
        Assert.Single(rig.Strikes.Shots.ToArray()); // flying shot stays in air!

        // Neither hand can begin anything while staggered.
        Assert.True(rig.Strikes.Begin(hero, "sword", out ulong r, North) && r == 0);
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", out ulong l, North) && l == 0);
    }

    [Fact]
    public void Flinch_breaks_right_melee_while_non_breaking_left_cast_continues_and_blocks_new_starts()
    {
        Rig rig = new();
        ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
        Doing doing = rig.DoingOf(hero);

        Assert.True(rig.Strikes.Begin(hero, "sword", out _, North));
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", out _, North));
        rig.Run(5);

        // Light flinch breaks right melee (FlinchStops: true), leaves left bolt (FlinchBreaks: false) running!
        Assert.True(doing.Takes(HitDoes.Flinch, default, new ReelValues { FlinchStops = true, Flinches = .3f }));
        Assert.Equal(DoingIs.Flinch, doing.Is);
        Assert.Equal(DoingIs.Flinch, doing.Of(Hands.Right).Is);
        Assert.Equal(DoingIs.Warning, doing.Of(Hands.Left).Is);
        Assert.Equal(BoltLeft.Name, doing.Of(Hands.Left).Attack?.Name);

        // While flinching, NEITHER hand may begin anything new.
        Assert.False(doing.IsFree(Hands.Right));
        Assert.False(doing.IsFree(Hands.Left));
        Assert.True(rig.Strikes.Begin(hero, "sword", out ulong refused, North) && refused == 0);

        // Step through flinch & bolt windup: left bolt releases cleanly!
        rig.Run(30);
        Assert.Single(rig.Released);
        Assert.Equal(BoltLeft.Name, rig.Released[0].Name);
        // Right is free again after flinch ends.
        Assert.True(doing.IsFree(Hands.Right));
    }

    [Fact]
    public void Parry_opening_holds_both_hands_from_new_starts_while_other_hand_finishes()
    {
        Rig rig = new();
        ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
        Doing doing = rig.DoingOf(hero);

        Assert.True(rig.Strikes.Begin(hero, "sword", out _, North));
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", out _, North));
        rig.Run(18); // sword enters recovery

        // Sword parried -> opens for 1.2s.
        doing.Opens(1.2f, Hands.Right);
        Assert.True(doing.IsOpen);
        Assert.False(doing.IsFree(Hands.Right));
        Assert.False(doing.IsFree(Hands.Left));

        // Left bolt that was ALREADY under way finishes and releases!
        rig.Run(40); // total 58 ticks (~0.96s); left bolt windup (30) + recovery (24) = 54 ticks -> left finishes while right still open!
        Assert.Single(rig.Released);
        Assert.Equal(BoltLeft.Name, rig.Released[0].Name);
        Assert.True(doing.IsOpen);
        // Left cannot start a NEW bolt while right's parry opening lasts!
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", out ulong refused, North) && refused == 0);

        // Once opening expires, both hands are free again.
        rig.Run(35);
        Assert.False(doing.IsOpen);
        Assert.True(doing.IsFree(Hands.Left));
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", out ulong ok, North) && ok > 0);
    }

    // 9. Guardrail #2: Aim, LetsGo, PutsAway, Drops — never guess when ambiguous, target exact deed, ignore stale deed.

    [Fact]
    public void Handless_control_calls_work_when_unambiguous_refuse_when_ambiguous_and_ignore_stale_deed()
    {
        Rig rig = new();
        Attack holdRight = BoltRight with { Name = "hold-r", Cast = BoltRight.Cast! with { Holds = 5f, Release = .1f } };
        Attack holdLeft = BoltLeft with { Name = "hold-l", Cast = BoltLeft.Cast! with { Holds = 5f, Release = .1f } };
        rig.Register("hold-r", holdRight);
        rig.Register("hold-l", holdLeft);

        ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
        Doing doing = rig.DoingOf(hero);

        // Two aimable/droppable/putable casts at once -> handless calls return false without changing either!
        Assert.True(rig.Strikes.Begin(hero, "hold-r", out ulong dRight, North, holds: true) && dRight > 0);
        Assert.True(rig.Strikes.Begin(hero, "hold-l", out ulong dLeft, North, holds: true) && dLeft > 0);

        Assert.False(rig.Strikes.Aim(hero, East));
        Assert.False(rig.Strikes.Drops(hero));
        Assert.False(rig.Strikes.PutsAway(hero));
        Assert.False(rig.Strikes.LetsGo(hero));

        // Explicit hand / deed targets ONLY that lane.
        Assert.True(rig.Strikes.Aim(hero, East, Hands.Left));
        Assert.True(rig.Strikes.PutsAway(hero, deed: dRight));
        Assert.Equal(DoingIs.Free, doing.Of(Hands.Right).Is);
        Assert.Equal(DoingIs.Warning, doing.Of(Hands.Left).Is);

        // Now only Left is active -> handless LetsGo succeeds unambiguously!
        Assert.True(rig.Strikes.LetsGo(hero));
        rig.Run(45); // left becomes ready and releases (aimed East!)
        Shot shot = Assert.Single(rig.Strikes.Shots.ToArray());
        Assert.True(Vector3.Dot(shot.Way, East) > .99f);

        // Stale deed never cancels the NEXT attack in that hand!
        rig.Run(40);
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", out ulong oldDeed, North) && oldDeed > 0);
        Assert.True(rig.Strikes.Drops(hero, deed: oldDeed));
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", out ulong newDeed, North) && newDeed > oldDeed);
        Assert.False(rig.Strikes.Drops(hero, deed: oldDeed)); // stale deed ignored!
        Assert.Equal(DoingIs.Warning, doing.Of(Hands.Left).Is);
        Assert.True(rig.Strikes.Drops(hero, deed: newDeed));
        Assert.Equal(DoingIs.Free, doing.Of(Hands.Left).Is);
    }

    // 10. Guardrail #1: Moment first, hand second (last-focus race both ways!).

    [Fact]
    public void Last_focus_goes_by_moment_first_and_right_before_left_on_tie()
    {
        // Case A: Simultaneous release at 0.40s -> Right wins in short steps AND in 1 long step (0.60s)!
        Attack right40 = BoltRight with { Name = "r40", WindUp = .40f, Recovery = .20f };
        Attack left40 = BoltLeft with { Name = "l40", WindUp = .40f, Recovery = .20f };
        foreach (bool longStep in (bool[])[false, true])
        {
            int focus = 1;
            Rig rig = new();
            rig.Register("r40", right40);
            rig.Register("l40", left40);
            rig.OnLetsGo = (_, _) => { if (focus <= 0) return false; focus--; return true; };
            ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
            Assert.True(rig.Strikes.Begin(hero, "r40", out _, North));
            Assert.True(rig.Strikes.Begin(hero, "l40", out _, North));
            if (longStep) rig.Step(.60f);
            else rig.Run(36);
            Assert.Single(rig.Released);
            Assert.Equal("r40", rig.Released[0].Name);
        }

        // Case B: Left releases EARLIER (0.40s) than Right (0.45s) -> Left MUST pay first EVEN in 1 single long step (0.60s)!
        Attack right45 = BoltRight with { Name = "r45", WindUp = .45f, Recovery = .20f };
        foreach (bool longStep in (bool[])[false, true])
        {
            int focus = 1;
            Rig rig = new();
            rig.Register("r45", right45);
            rig.Register("l40", left40);
            rig.OnLetsGo = (_, _) => { if (focus <= 0) return false; focus--; return true; };
            ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
            Assert.True(rig.Strikes.Begin(hero, "r45", out _, North));
            Assert.True(rig.Strikes.Begin(hero, "l40", out _, North));
            if (longStep) rig.Step(.60f);
            else rig.Run(36);
            Assert.Single(rig.Released);
            Assert.Equal("l40", rig.Released[0].Name);
        }

        // Case C: Left kept-up shield beat at 0.40s vs Right cast release at 0.45s in 1 long step (0.60s) -> Left beat pays first!
        {
            int focus = 2; // 1 for initial shield beat at 0.15s, 1 left for 0.40s beat vs 0.45s right cast!
            Rig rig = new();
            Attack fastShield = ShieldLeft with { Name = "fs", WindUp = .15f, Cast = ShieldLeft.Cast! with { Keeps = new(.25f) { Longest = 2f } } };
            rig.Register("fs", fastShield);
            rig.Register("r45", right45);
            rig.OnLetsGo = (_, _) => { if (focus <= 0) return false; focus--; return true; };
            rig.OnPays = (_, _, _) => { if (focus <= 0) return false; focus--; return true; };
            ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
            Assert.True(rig.Strikes.Begin(hero, "fs", out _, North));
            Assert.True(rig.Strikes.Begin(hero, "r45", out _, North));
            rig.Step(.60f);
            // Shield paid at 0.15s (beat 0) and 0.40s (beat 1), leaving 0 focus for r45 at 0.45s!
            Assert.Single(rig.Released);
            Assert.Equal("fs", rig.Released[0].Name);
            Assert.Equal(0, focus);
            Assert.Single(rig.Strikes.KeptUp.ToArray());
        }
    }

    // 11. Mid-overlap save/load (before payment, cancel left keeping right, kept-up shield + right swing, flinch + surviving left cast).

    [Fact]
    public void Mid_overlap_save_and_load_continues_both_hands_identically()
    {
        Rig straight = new();
        ActorId h1 = straight.Put("hero", "blue", Vector3.Zero);
        ActorId f1 = straight.Put("foe", "red", new(0, 0, -2.0f));
        Assert.True(straight.Strikes.Begin(h1, "sword", out ulong sDeed, North));
        Assert.True(straight.Strikes.Begin(h1, "bolt-left", out ulong bDeed, North));
        straight.Run(10);

        // Save mid-windup of both hands.
        StrikesState strikesSaved = straight.Strikes.Save();
        DoingState doingSaved = straight.DoingOf(h1).State;
        Assert.Equal(2, strikesSaved.UnderWay.Count);
        Assert.Equal("right", strikesSaved.UnderWay[0].Hand);
        Assert.Equal("left", strikesSaved.UnderWay[1].Hand);
        Assert.Equal(sDeed, strikesSaved.UnderWay[0].Deed);
        Assert.Equal(bDeed, strikesSaved.UnderWay[1].Deed);

        string json = JsonSerializer.Serialize(strikesSaved, Whole);
        StrikesState roundTripped = JsonSerializer.Deserialize<StrikesState>(json, Whole)!;

        // Restore into a second rig and compare against uninterrupted run.
        Rig loaded = new(straight.Game.Ledger.Read());
        loaded.Game.Roster.Belong(Hamlet.Gate, []);
        loaded.Game.Roster.Step(loaded.Game.Roster.Now);
        foreach (ActorId id in loaded.Game.Roster.Here)
        {
            if (loaded.Game.Roster.TryGet(id, out Actor? a))
            {
                a.Add(new Side(id == h1 ? "blue" : "red"));
                a.Add(new Doing { State = id == h1 ? doingSaved : default });
                a.Add<IMind>(new OneWish("nothing"));
            }
        }
        IReadOnlyList<string> dropped = loaded.Strikes.Restore(roundTripped, (_, name) => loaded.ByName.GetValueOrDefault(name));
        Assert.Empty(dropped);

        // Advance both to completion and compare health, shots, and hand states.
        straight.Run(80);
        loaded.Run(80);
        Assert.Equal(straight.Game.LifeOf(f1), loaded.Game.LifeOf(f1), 1e-6);
        Assert.Equal(straight.Released.Count, loaded.Released.Count);
        Assert.Equal(straight.DoingOf(h1).BusyHands, loaded.DoingOf(h1).BusyHands);

        // Also test canceling left after load while keeping right intact!
        Rig cancelRig = new(straight.Game.Ledger.Read());
        cancelRig.Game.Roster.Belong(Hamlet.Gate, []);
        cancelRig.Game.Roster.Step(cancelRig.Game.Roster.Now);
        foreach (ActorId id in cancelRig.Game.Roster.Here)
            if (cancelRig.Game.Roster.TryGet(id, out Actor? a))
            {
                a.Add(new Side(id == h1 ? "blue" : "red"));
                a.Add(new Doing { State = id == h1 ? doingSaved : default });
                a.Add<IMind>(new OneWish("nothing"));
            }
        Assert.Empty(cancelRig.Strikes.Restore(roundTripped, (_, name) => cancelRig.ByName.GetValueOrDefault(name)));
        Assert.True(cancelRig.Strikes.PutsAway(h1, Hands.Left));
        Assert.Equal(DoingIs.Free, cancelRig.DoingOf(h1).Of(Hands.Left).Is);
        Assert.Equal(DoingIs.Warning, cancelRig.DoingOf(h1).Of(Hands.Right).Is);
        cancelRig.Run(60);
        Assert.Empty(cancelRig.Released); // left bolt never released
        Assert.True(cancelRig.Game.LifeOf(f1) < 100); // right sword still landed!
    }

    // 12. Handless Doing property coherence (Guardrail #3) & MayRun worst-of-two.

    [Fact]
    public void Handless_properties_stay_coherent_and_MayRun_uses_worst_of_both_hands()
    {
        Rig rig = new();
        ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
        Doing doing = rig.DoingOf(hero);

        Assert.True(rig.Strikes.Begin(hero, "sword", out _, North));
        uint rightChanges = doing.Changes;
        Assert.Equal(rightChanges, doing.Of(Hands.Right).Changes);
        Assert.True(doing.MayRun);

        // Starting a slowing left beam must NOT bump Right's Changes or handless Doing.Changes, and MUST set MayRun = false!
        Assert.True(rig.Strikes.Begin(hero, "beam-left", out _, North));
        Assert.Equal(rightChanges, doing.Changes);
        Assert.Equal(rightChanges, doing.Of(Hands.Right).Changes);
        Assert.NotEqual(rightChanges, doing.Of(Hands.Left).Changes);
        Assert.False(doing.MayRun);

        // Handless properties all speak of the primary (right) lane while right is active.
        Assert.Equal(SwordRight.Name, doing.Attack?.Name);
        Assert.Equal(doing.Of(Hands.Right).Is, doing.Is);
        Assert.Equal(doing.Of(Hands.Right).Into, doing.Into);
        Assert.Equal(doing.Of(Hands.Right).Over, doing.Over);

        // Starting a no-hand shout also works alongside both hands!
        Assert.True(rig.Strikes.Begin(hero, "shout", out ulong shout, North) && shout > 0);
        Assert.Equal(DoingIs.Warning, doing.Of(Hands.None).Is);
        Assert.Equal(rightChanges, doing.Of(Hands.Right).Changes);
    }

    // 13. Inspector & Overlays show both hands (Guardrail #8).

    [Fact]
    public void Inspector_and_overlays_show_both_hands()
    {
        Rig rig = new();
        ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
        ActorId foe = rig.Put("foe", "red", new(0, 0, -2.0f));
        Inspector inspector = new(rig.Game.Roster, rig.Game.Ledger, id => id == hero ? "Hero" : "Foe", static t => $"{t:0}s", () => hero);

        Assert.True(rig.Strikes.Begin(hero, "sword", out _, North, at: foe));
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", out _, North, at: foe));

        Inspected report = inspector.Of(hero);
        string[] doesLines = [.. report.Lines.Where(l => l.About == About.Does).Select(l => l.Line)];
        Assert.Equal(2, doesLines.Length);
        Assert.Contains(doesLines, l => l.StartsWith("right: sword", StringComparison.Ordinal));
        Assert.Contains(doesLines, l => l.StartsWith("left: bolt-left", StringComparison.Ordinal));
    }

    // 14. Zero per-step heap allocation with many two-handed actors on real Engine Barriers.

    [Fact]
    public void Stepping_many_two_handed_actors_allocates_zero_bytes() => Memory.None(() =>
    {
        long allocated = 0;
        Bed.Run([], bed =>
        {
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            Rig rig = new(barriers: barriers);
            ActorId[] heroes = new ActorId[12];
            for (int i = 0; i < heroes.Length; i++)
                heroes[i] = rig.Put("hero", "blue", new(i * 1.5f, 0, 0));

            // Warmup: allocate lazy Left/None lanes and internal buffers once.
            foreach (ActorId h in heroes)
            {
                rig.Strikes.Begin(h, "sword", North);
                rig.Strikes.Begin(h, "bolt-left", North);
            }
            rig.Run(60);

            // Re-start all actors in both hands so they are mid-overlap during measurement.
            foreach (ActorId h in heroes)
            {
                rig.Strikes.Begin(h, "sword", North);
                rig.Strikes.Begin(h, "bolt-left", North);
            }
            rig.Step(); // warm one step after begin

            // Measure 12 steps while all 12 actors are actively advancing in BOTH hands (before shots spawn).
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 12; i++) rig.Strikes.Step(Tick);
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        });
        return allocated;
    });

    // 15. Review regression R13181-1: ready left spell pending release pays before a later right cast in long and short steps.

    [Fact]
    public void Ready_left_spell_pending_release_pays_before_later_right_cast_in_long_and_short_steps()
    {
        Attack holdLeft = BoltLeft with { Name = "hold-left", WindUp = .20f, Recovery = .20f, Cast = BoltLeft.Cast! with { Holds = 5f, Release = .10f } };
        Attack slowRight = BoltRight with { Name = "slow-right", WindUp = .40f, Recovery = .20f };
        Attack fastRight = BoltRight with { Name = "fast-right", WindUp = .05f, Recovery = .20f };
        Attack tiedRight = BoltRight with { Name = "tied-right", WindUp = .10f, Recovery = .20f };

        foreach ((string rightKey, string expectedWinner) in ((string, string)[])[("slow-right", "hold-left"), ("fast-right", "fast-right"), ("tied-right", "tied-right")])
        {
            foreach (bool longStep in (bool[])[false, true])
            {
                int focus = 1;
                Rig rig = new();
                rig.Register("hold-left", holdLeft);
                rig.Register("slow-right", slowRight);
                rig.Register("fast-right", fastRight);
                rig.Register("tied-right", tiedRight);
                rig.OnLetsGo = (_, _) => { if (focus <= 0) return false; focus--; return true; };

                ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
                Assert.True(rig.Strikes.Begin(hero, "hold-left", out _, North, holds: true));
                rig.Run(20); // left spell is now held ready (inactive)
                Assert.Equal("hold-left", rig.DoingOf(hero).Of(Hands.Left).Ready?.Name);
                Assert.True(rig.DoingOf(hero).IsFree(Hands.Right));

                Assert.True(rig.Strikes.Begin(hero, rightKey, out _, North));
                Assert.True(rig.Strikes.LetsGo(hero, hand: Hands.Left));

                if (longStep) rig.Step(.50f);
                else rig.Run(10, .05f);

                Assert.Single(rig.Released);
                Assert.Equal(expectedWinner, rig.Released[0].Name);
            }
        }
    }

    // 16. Review regression R13181-2: explicit Left control never cancels or redirects a Right-only deed sharing primary with a hands-free Both ready spell.

    [Fact]
    public void Explicit_left_control_preserves_right_only_deed_sharing_lane_with_hands_free_ready_spell()
    {
        Attack bothReady = BoltLeft with
        {
            Name = "both-ready", Hands = Hands.Both, WindUp = .20f, Recovery = .20f,
            Cast = BoltLeft.Cast! with { Holds = 5f, Release = .10f, HandsFree = true },
        };
        Attack rightKept = ShieldLeft with { Name = "right-kept", Hands = Hands.Right };

        // Case A: Drops(Left) must NOT drop a Right-only sword; Aim(Left) must NOT redirect the Right-only sword.
        {
            Rig rig = new();
            rig.Register("both-ready", bothReady);
            ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
            ActorId northFoe = rig.Put("foe", "red", new(0, 0, -1.8f));
            ActorId eastFoe = rig.Put("foe", "red", new(1.8f, 0, 0));
            double northHp = rig.Game.LifeOf(northFoe), eastHp = rig.Game.LifeOf(eastFoe);
            Doing doing = rig.DoingOf(hero);

            Assert.True(rig.Strikes.Begin(hero, "both-ready", out _, North, holds: true));
            rig.Run(15);
            Assert.Equal("both-ready", doing.Of(Hands.Left).Ready?.Name);

            Assert.True(rig.Strikes.Begin(hero, "sword", out _, North));
            Assert.False(rig.Strikes.Drops(hero, hand: Hands.Left));
            Assert.Equal(DoingIs.Warning, doing.Of(Hands.Right).Is);

            // Aim(Left) redirects ONLY the ready two-hand spell to East, keeping Right sword aimed North.
            Assert.True(rig.Strikes.Aim(hero, East, hand: Hands.Left));
            rig.Run(25); // sword lands North (not East!)
            Assert.True(rig.Game.LifeOf(northFoe) < northHp);
            Assert.Equal(eastHp, rig.Game.LifeOf(eastFoe));

            // Releasing the ready spell shoots East and hits eastFoe!
            rig.Run(35);
            Assert.True(rig.Strikes.LetsGo(hero, hand: Hands.Left));
            rig.Run(15);
            Assert.True(rig.Game.LifeOf(eastFoe) < eastHp);
        }

        // Case B: PutsAway(Left) puts away ONLY the ready two-hand spell and preserves an active Right-only cast.
        {
            Rig rig = new();
            rig.Register("both-ready", bothReady);
            ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
            Doing doing = rig.DoingOf(hero);

            Assert.True(rig.Strikes.Begin(hero, "both-ready", out _, North, holds: true));
            rig.Run(15);
            Assert.True(rig.Strikes.Begin(hero, "bolt-right", out _, North));

            Assert.True(rig.Strikes.PutsAway(hero, hand: Hands.Left));
            Assert.Null(doing.Ready);
            Assert.Equal(DoingIs.Warning, doing.Of(Hands.Right).Is);
            Assert.Equal(BoltRight.Name, doing.Of(Hands.Right).Attack?.Name);
        }

        // Case C: LetsGo(Left) releases ONLY the ready two-hand spell and leaves an active Right-only kept-up spell running.
        {
            Rig rig = new();
            rig.Register("both-ready", bothReady);
            rig.Register("right-kept", rightKept);
            ActorId hero = rig.Put("hero", "blue", Vector3.Zero);
            Doing doing = rig.DoingOf(hero);

            Assert.True(rig.Strikes.Begin(hero, "both-ready", out _, North, holds: true));
            rig.Run(15);
            Assert.True(rig.Strikes.Begin(hero, "right-kept", out _, North));
            rig.Run(15); // right-kept is now Keeping
            Assert.Equal(DoingIs.Keeping, doing.Of(Hands.Right).Is);

            Assert.True(rig.Strikes.LetsGo(hero, hand: Hands.Left));
            rig.Run(5); // right-kept must STILL be kept up (not ended by Left LetsGo!)
            Assert.Equal(DoingIs.Keeping, doing.Of(Hands.Right).Is);
            Assert.Single(rig.Strikes.KeptUp.ToArray());
        }
    }

    // 17. Review regression R13181-3: manual Doing.Step never advances wrong hand on unused lane and steps shared push/flinch once across overlapping hands.

    [Fact]
    public void Manual_doing_step_leaves_unused_lane_alone_and_advances_shared_push_once_during_overlap()
    {
        // Unused Left lane on a fresh Doing must NOT advance Right.
        Doing fresh = new();
        fresh.Begin(new BlowTimes(.30f, 0f, .40f), Hands.Right);
        DoingStep idleLeft = fresh.Step(.10f, Hands.Left);
        Assert.Equal((false, false, false, 0f), (idleLeft.Commits, idleLeft.Hits, idleLeft.Ends, idleLeft.Left));
        Assert.Equal(0f, fresh.Of(Hands.Right).Into, 1e-5f);
        Assert.Equal(DoingIs.Warning, fresh.Of(Hands.Right).Is);

        // Overlapping Right (.30s) and Left (.20s) with an active push: Step(float) drives both clocks together and advances push + sinceFlinch ONCE.
        Doing both = new();
        ReelValues reels = new() { Pushed = .15f, FlinchStops = false, Flinches = .10f };
        both.Takes(HitDoes.Flinch, default, reels);
        both.Step(.10f);
        both.Next(); // exits flinch; SinceFlinch is now .10f
        float flinchBefore = both.State.SinceFlinch;
        both.Begin(new BlowTimes(.30f, 0f, .40f), Hands.Right);
        both.Begin(new BlowTimes(.20f, 0f, .30f), Hands.Left);
        both.Takes(HitDoes.Jolt, new Vector3(1.5f, 0, 0), reels);

        Vector3 moved = default;
        List<(float At, Hands Hits)> hits = [];
        float elapsed = 0;
        for (float rem = .50f; rem > 0;)
        {
            DoingStep s = both.Step(rem);
            float piece = rem - s.Left;
            elapsed += piece;
            moved += both.Goes();
            if (s.Hits) hits.Add((elapsed, s.HitHands));
            rem = s.Left;
        }
        both.Next();
        Assert.Equal(1.5f, moved.X, 1e-4f);
        Assert.Equal(.50f, both.State.SinceFlinch - flinchBefore, 1e-4f);
        Assert.Equal(2, hits.Count);
        Assert.Equal(Hands.Left, hits[0].Hits);
        Assert.Equal(.20f, hits[0].At, 1e-4f);
        Assert.Equal(Hands.Right, hits[1].Hits);
        Assert.Equal(.30f, hits[1].At, 1e-4f);
        Assert.Equal(DoingIs.Recovery, both.Of(Hands.Right).Is);
        Assert.Equal(DoingIs.Free, both.Of(Hands.Left).Is);
    }

    // 18. Review regression R13181-4: saving a Hands.Both hands-free ready cast alongside a Right attack restores its Both mask intact.

    [Fact]
    public void Saving_two_hand_hands_free_ready_cast_with_right_attack_preserves_both_hand_release_constraint()
    {
        Attack bothReady = BoltLeft with
        {
            Name = "both-ready", Hands = Hands.Both, WindUp = .20f, Recovery = .20f,
            Cast = BoltLeft.Cast! with { Holds = 5f, Release = .10f, HandsFree = true },
        };

        Rig rig = new();
        rig.Register("both-ready", bothReady);
        ActorId hero = rig.Put("hero", "blue", Vector3.Zero);

        Assert.True(rig.Strikes.Begin(hero, "both-ready", out _, North, holds: true));
        rig.Run(15); // ready in primary.InHand with Hands.Both
        Assert.True(rig.Strikes.Begin(hero, "sword", out _, North)); // active in primary.Making with Hands.Right
        rig.Run(5);

        string ledgerJson = JsonSerializer.Serialize(rig.Game.Ledger.Read(), Whole);
        string doingJson = JsonSerializer.Serialize(rig.DoingOf(hero).State, Whole);
        string strikesJson = JsonSerializer.Serialize(rig.Strikes.Save(), Whole);

        Rig loaded = new(JsonSerializer.Deserialize<LedgerState<Kept, string>>(ledgerJson, Whole)!);
        loaded.Register("both-ready", bothReady);
        loaded.Game.Roster.Belong(Hamlet.Gate, []);
        loaded.Game.Roster.Step(loaded.Game.Roster.Now);
        if (loaded.Game.Roster.TryGet(hero, out Actor? actor))
        {
            actor.Add(new Side("blue"));
            actor.Add(new Doing { State = JsonSerializer.Deserialize<DoingState>(doingJson, Whole) });
            actor.Add<IMind>(new OneWish("nothing"));
        }
        Assert.Empty(loaded.Strikes.Restore(JsonSerializer.Deserialize<StrikesState>(strikesJson, Whole)!, name => loaded.ByName.GetValueOrDefault(name)));

        Doing ld = loaded.DoingOf(hero);
        Assert.Equal("both-ready", ld.Of(Hands.Right).Ready?.Name);
        Assert.Equal("both-ready", ld.Of(Hands.Left).Ready?.Name);
        Assert.Equal(Hands.Both, ld.Of(Hands.Left).Ready!.Hands);

        // Finish the Right sword, then start a Left bolt and ask to release the restored two-hand spell.
        loaded.Run(50);
        Assert.True(ld.IsFree(Hands.Right));
        Assert.True(loaded.Strikes.Begin(hero, "bolt-left", out _, North));
        Assert.True(loaded.Strikes.LetsGo(hero, hand: Hands.Right));

        // While the Left bolt is active, the restored Both spell MUST wait (not release immediately as Right-only!).
        loaded.Run(15);
        Assert.Equal("both-ready", ld.Ready?.Name);
        Assert.Equal(DoingIs.Free, ld.Of(Hands.Right).Is);
        Assert.Equal(DoingIs.Warning, ld.Of(Hands.Left).Is);

        // Once the Left bolt finishes completely, the two-hand spell releases and fires!
        loaded.Run(50);
        Assert.Null(ld.Ready);
        Assert.Contains(loaded.Released, r => r.Name == "both-ready");
    }
}
