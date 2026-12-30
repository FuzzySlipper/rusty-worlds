using System.Numerics;
using System.Text.Json;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Holding;
using RustyWorlds.Playing;
using RustyWorlds.Pressing;
using RustyWorlds.Tests.Actors;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Holding;

/// <summary>
/// Unit and real-Engine tests for <see cref="HeldHands"/> (#13170): switching on real <see cref="Doing"/> phases,
/// re-selection mid-draw, carrying vs doing vs support hand, guard and held-ready spell switches, resumable staged work
/// with regrip and delay (including Chaos's 5 ms / 140 ms regrip and save mid-regrip), flinch/stagger/down, missing items
/// on restore, coordination with #13157 <see cref="Strikes.Save"/>, <see cref="PlayTime"/> waiting worlds, single-step vs
/// small-step determinism, hidden/zero-step invariance, and zero per-step allocations.
/// </summary>
public sealed class HeldHandsTests
{
    private const float Tol = 1e-4f;
    private static readonly Vector3 North = -Vector3.UnitZ;
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };

    private static HeldItemSpec Specs(string? item) => item switch
    {
        null => HeldItemSpec.Empty,
        "blade" => new() { Occupies = Hands.Right, LowerSeconds = .14f, RaiseSeconds = .22f, RegripSeconds = .10f },
        "pistol" => new() { Occupies = Hands.Right, LowerSeconds = .12f, RaiseSeconds = .18f, RegripSeconds = .14f },
        "rifle" => new() { Occupies = Hands.Right, UsesSupport = true, LowerSeconds = .14f, RaiseSeconds = .22f, RegripSeconds = .14f },
        "staff" => new() { Occupies = Hands.Both, LowerSeconds = .16f, RaiseSeconds = .24f, RegripSeconds = .14f },
        "strict" => new() { Occupies = Hands.Right, LowerSeconds = .14f, RaiseSeconds = .22f, SwitchWhen = SwitchWhen.AfterRecovery },
        "nimble" => new() { Occupies = Hands.Right, LowerSeconds = .14f, RaiseSeconds = .22f, SwitchWhen = SwitchWhen.BeforeCommit },
        "lantern" => new() { Occupies = Hands.Left, LowerSeconds = .10f, RaiseSeconds = .16f, RegripSeconds = .08f },
        "instant" => new() { Occupies = Hands.Right, LowerSeconds = 0f, RaiseSeconds = 0f, RegripSeconds = 0f },
        _ => new(),
    };

    private static readonly Attack BladeSwing = new("blade-swing", 2.4f, .25f, .35f) { Hands = Hands.Right, Lasts = .05f, Push = .3f };
    private static readonly Attack PistolShot = new("pistol-shot", 30f, .08f, .30f) { Hands = Hands.Right, Speed = 60f, Starts = .65f };
    private static readonly Attack RifleShot = new("rifle-shot", 40f, .10f, .40f) { Hands = Hands.Both, Speed = 80f, Starts = .65f };
    private static readonly Attack BoltLeft = new("bolt-left", 30f, .25f, .20f)
    {
        Hands = Hands.Left, Speed = 25f, Starts = .65f, As = Reaching.Spell,
        Cast = new(CastTo.Line) { Harms = true, FlinchBreaks = false, Slows = false },
    };
    private static readonly Attack WardLeft = new("ward-left", 0f, .15f, .20f)
    {
        Hands = Hands.Left, As = Reaching.Spell,
        Cast = new(CastTo.Oneself) { Harms = false, FlinchBreaks = false, Slows = false, Keeps = new(.25f) { Longest = 2.0f } },
    };
    private static readonly Attack ReadySpellLeft = new("ready-left", 20f, .20f, .20f)
    {
        Hands = Hands.Left, Speed = 20f, Starts = .65f, As = Reaching.Spell,
        Cast = new(CastTo.Line) { Harms = true, Holds = float.PositiveInfinity, HandsFree = false, Slows = false },
    };
    private static readonly Attack FreeReadyLeft = ReadySpellLeft with
    {
        Name = "free-ready-left",
        Cast = ReadySpellLeft.Cast! with { HandsFree = true },
    };

    private sealed class CombatRig : IStrikeRules
    {
        internal Hamlet Game { get; }
        internal Strikes Strikes { get; }
        internal Dictionary<string, Attack> Attacks { get; } = [];
        internal List<(float At, string Name, ulong Deed)> BeganLog { get; } = [];
        internal List<(float At, string Name, ulong Deed)> ReleasedLog { get; } = [];
        internal List<(float At, string Name, ActorId Met)> HitLog { get; } = [];
        internal float Time { get; private set; }
        private float stepStart, stepSeconds;

        internal CombatRig(Bed bed, LedgerState<Kept, string>? savedLedger = null)
        {
            Barriers barriers = new(bed.Engine.Spatial, bed.Session);
            Game = new Hamlet(savedLedger, barriers: barriers)
            {
                Between = static (a, b) => a == b ? Attitude.Friendly : Attitude.Hostile,
                Kinds = new() { ["hero"] = (100, new Body(Hamlet.Person)), ["foe"] = (100, new Body(Hamlet.Person)) },
            };
            Strikes = new Strikes(Game.Ledger, Game.Roster, Game.Harm, Game.Barriers, this);
            foreach (Attack a in new[] { BladeSwing, PistolShot, RifleShot, BoltLeft, WardLeft, ReadySpellLeft, FreeReadyLeft })
                Attacks[a.Name] = a;
        }

        internal ActorId Put(string kind, string side, Vector3 feet, float yaw = 0)
        {
            ActorId who = Game.Roster.Make(ActorOrigin.Made(kind), new Spot(Hamlet.Gate, feet, yaw));
            Game.Roster.Step(Game.Roster.Now);
            if (Game.Roster.TryGet(who, out Actor? actor))
            {
                actor.Add(new Side(side));
                actor.Add(new Doing());
            }
            return who;
        }

        internal Doing RestoreActor(ActorId who, string side, in DoingState doingState)
        {
            Game.Roster.Belong(Hamlet.Gate, []);
            Game.Roster.Step(Game.Roster.Now);
            Assert.True(Game.Roster.TryGet(who, out Actor? actor));
            actor.Add(new Side(side));
            Doing doing = new() { State = doingState };
            actor.Add(doing);
            return doing;
        }

        internal Doing DoingOf(ActorId who) =>
            Game.Roster.TryGet(who, out Actor? actor) ? actor.Get<Doing>() : throw new InvalidOperationException();

        internal void Step(HeldHands hands, ActorId hero, float seconds, out HeldStep heldStep)
        {
            Doing doing = DoingOf(hero);
            heldStep = hands.Step(seconds, doing);
            stepStart = Time;
            stepSeconds = seconds;
            Strikes.Step(seconds);
            Time += seconds;
            stepSeconds = 0f;
        }

        public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
        {
            refusal = null;
            return Attacks.TryGetValue(deed, out Attack? attack) ? attack : null;
        }

        public void Began(ActorId who, Actor actor, Attack attack) => BeganLog.Add((Time, attack.Name, attack.Deed));

        public bool LetsGo(ActorId who, Actor actor, Attack attack)
        {
            float at = RealMomentOf(who, attack);
            ReleasedLog.Add((at, attack.Name, attack.Deed));
            return true;
        }

        public bool Spares(ActorId by, ActorId met) => Game.Spares(by, met);

        public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
        {
            why = null;
            HitLog.Add((RealMomentOf(who, attack), attack.Name, met));
            return new(10, attack.Name, who);
        }

        private float RealMomentOf(ActorId who, Attack attack)
        {
            float overshoot = MathF.Max(0f, DoingOf(who).Of(attack.Hands).Into - attack.WindUp);
            return MathF.Max(stepStart, stepStart + stepSeconds - overshoot);
        }
    }

    [Theory]
    [InlineData(0.05f)] // during wind-up
    [InlineData(0.26f)] // during contact (Strike)
    [InlineData(0.40f)] // mid-return (Recovery)
    public void Switch_during_windup_contact_and_return_preserves_contact_and_swaps_while_lowered(float switchAt) => Bed.Run([], bed =>
    {
        CombatRig rig = new(bed);
        ActorId hero = rig.Put("hero", "hero", new(0, 0, 0), 0);
        ActorId foe = rig.Put("foe", "foe", new(0, 0, -1.6f), 0);
        Doing doing = rig.DoingOf(hero);

        HeldHands hands = new(Specs);
        hands.Equip(Hands.Right, "blade");

        Assert.True(hands.CanAct(Hands.Right, doing, Hands.Right));
        Assert.True(rig.Strikes.Begin(hero, "blade-swing", aim: North, at: foe));

        const float dt = 0.01f;
        bool switched = false;
        bool sawSwapWhileLowered = false;
        float swapTime = -1f;
        float readyTime = -1f;

        for (int i = 0; i < 120; i++)
        {
            if (!switched && rig.Time + Tol >= switchAt)
            {
                hands.Select(Hands.Right, "pistol");
                switched = true;
            }

            rig.Step(hands, hero, dt, out HeldStep step);
            HeldSample sample = hands.Sample(Hands.Right, doing);

            if (step.Right.Swapped)
            {
                sawSwapWhileLowered = true;
                Assert.Equal("blade", step.Right.From);
                Assert.Equal("pistol", step.Right.To);
                swapTime = rig.Time;
            }

            // Before contact finishes (t = 0.30s), blade must stay shown and not lowered.
            if (rig.Time < 0.30f - Tol)
            {
                Assert.Equal("blade", sample.Shown);
                Assert.Equal(0f, sample.Lowered, 4);
            }
            if (step.Right.BecameReady && sample.Shown == "pistol") readyTime = rig.Time;
        }

        Assert.True(sawSwapWhileLowered);
        Assert.Single(rig.HitLog);
        Assert.Equal("blade-swing", rig.HitLog[0].Name);
        Assert.InRange(rig.HitLog[0].At, 0.24f, 0.27f);

        // Wind-up and contact switches wait until contact ends (0.30s), then lower 0.14s -> swap at 0.44s, raise 0.18s -> ready at 0.62s.
        // Mid-return switch at 0.40s lowers immediately -> swap at 0.54s, raise 0.18s -> ready at 0.72s.
        float expectedStartLower = MathF.Max(switchAt, 0.30f);
        Assert.InRange(swapTime, expectedStartLower + 0.14f - dt, expectedStartLower + 0.14f + dt);
        Assert.InRange(readyTime, expectedStartLower + 0.14f + 0.18f - dt, expectedStartLower + 0.14f + 0.18f + dt);
    });

    [Fact]
    public void Changing_does_not_shorten_doing_recovery()
    {
        Doing doing = new();
        // Fast swap (0.12 + 0.10 = 0.22s) during long recovery (0.60s).
        doing.Begin(new BlowTimes(0.10f, 0.05f, 0.60f), Hands.Right);
        HeldHands hands = new(Specs);
        hands.Equip(Hands.Right, "pistol");

        // Advance into recovery (t = 0.15s).
        for (float left = 0.15f; left > 0;) left = doing.Step(left).Left;
        doing.Next();
        Assert.Equal(DoingIs.Recovery, doing.Of(Hands.Right).Is);

        // Switch to empty hand (lowers pistol 0.12s + raises empty 0.10s = 0.22s < 0.60s recovery).
        hands.Select(Hands.Right, null);
        for (int i = 0; i < 25; i++)
        {
            hands.Step(0.01f, doing);
            for (float left = 0.01f; left > 0;) left = doing.Step(left).Left;
            doing.Next();
        }

        // Hand finished swapping, but Doing is still in Recovery -> CanAct MUST stay false!
        Assert.Equal(HeldPhase.Ready, hands.Sample(Hands.Right, doing).Phase);
        Assert.Equal(DoingIs.Recovery, doing.Of(Hands.Right).Is);
        Assert.False(hands.CanAct(Hands.Right, doing, Hands.Right));

        // Once recovery ends, CanAct becomes true.
        for (float left = 0.40f; left > 0;) left = doing.Step(left).Left;
        doing.Next();
        Assert.Equal(DoingIs.Free, doing.Of(Hands.Right).Is);
        Assert.True(hands.CanAct(Hands.Right, doing, Hands.Right));
    }

    [Fact]
    public void Switch_policies_after_recovery_and_before_commit_are_respected()
    {
        Doing strictDoing = new();
        strictDoing.Begin(new BlowTimes(0.20f, 0.05f, 0.30f), Hands.Right);
        HeldHands strictHands = new(Specs);
        strictHands.Equip(Hands.Right, "strict");
        strictHands.Select(Hands.Right, "pistol");

        // Step past contact into recovery (0.30s): strict waits through recovery too.
        strictHands.Step(0.30f, strictDoing);
        Assert.Equal("strict", strictHands.ShownOf(Hands.Right));
        Assert.Equal(0f, strictHands.Sample(Hands.Right, strictDoing).Lowered, 4);
        Assert.Equal(HeldPhase.Waiting, strictHands.Sample(Hands.Right, strictDoing).Phase);

        // BeforeCommit allows lowering during un-committed Warning.
        Doing nimbleDoing = new();
        nimbleDoing.Begin(new BlowTimes(0.20f, 0.05f, 0.30f), Hands.Right);
        HeldHands nimbleHands = new(Specs);
        nimbleHands.Equip(Hands.Right, "nimble");
        nimbleHands.Select(Hands.Right, "pistol");
        nimbleHands.Step(0.07f, nimbleDoing);
        Assert.Equal(HeldPhase.Lowering, nimbleHands.Sample(Hands.Right, nimbleDoing).Phase);
        Assert.InRange(nimbleHands.Sample(Hands.Right, nimbleDoing).Lowered, 0.49f, 0.51f);
    }

    [Fact]
    public void Reselecting_during_draw_handles_third_item_cancel_and_mid_raise_reversal()
    {
        HeldHands hands = new(Specs);
        hands.Equip(Hands.Right, "blade");

        // Mid-lower toward pistol -> change mind to staff -> swaps directly to staff, never shows pistol.
        hands.Select(Hands.Right, "pistol");
        hands.Step(0.07f); // Lowered = 0.5
        Assert.Equal(HeldPhase.Lowering, hands.Sample(Hands.Right).Phase);
        hands.Select(Hands.Right, "staff");
        HeldStep step = hands.Step(0.10f); // 0.07s finishes lowering -> swaps blade->staff, 0.03s raises staff
        Assert.True(step.Right.Swapped);
        Assert.Equal("blade", step.Right.From);
        Assert.Equal("staff", step.Right.To);
        Assert.Equal(HeldPhase.Raising, hands.Sample(Hands.Right).Phase);

        // Mid-raise of staff -> select empty hand -> reverses to Lowering from current Lowered, swaps at 1.
        float loweredMidRaise = hands.Sample(Hands.Right).Lowered;
        Assert.InRange(loweredMidRaise, 0.85f, 0.90f);
        hands.Select(Hands.Right, null);
        Assert.Equal(HeldPhase.Lowering, hands.Sample(Hands.Right).Phase);
        HeldStep toEmpty = hands.Step(0.20f);
        Assert.True(toEmpty.Right.Swapped);
        Assert.Equal("staff", toEmpty.Right.From);
        Assert.Null(toEmpty.Right.To);
        Assert.Equal(HeldPhase.Ready, hands.Sample(Hands.Right).Phase);
        Assert.True(hands.Sample(Hands.Right).IsEmpty);

        // Mid-lower back to currently shown item -> reverses straight back to Raising without swapping.
        hands.Equip(Hands.Right, "blade");
        hands.Select(Hands.Right, "pistol");
        hands.Step(0.07f); // Lowered = 0.5
        hands.Select(Hands.Right, "blade");
        HeldStep back = hands.Step(0.20f);
        Assert.False(back.Right.Swapped);
        Assert.Equal("blade", hands.ReadyOf(Hands.Right));
        Assert.Equal(HeldPhase.Ready, hands.Sample(Hands.Right).Phase);
    }

    [Fact]
    public void Rifle_leaves_left_hand_free_for_bolt_and_support_returns_with_doing_recovery() => Bed.Run([], bed =>
    {
        CombatRig rig = new(bed);
        ActorId hero = rig.Put("hero", "hero", new(0, 0, 0), 0);
        Doing doing = rig.DoingOf(hero);

        HeldHands hands = new(Specs);
        hands.Equip(Hands.Right, "rifle");

        // Carrying rifle does not yield left hand; support rests on rifle while left is free.
        Assert.False(hands.Sample(Hands.Left, doing).IsYielded);
        Assert.Equal(SupportState.OnItem, hands.Sample(Hands.Right, doing).Support);
        Assert.Equal(1f, hands.Sample(Hands.Right, doing).SupportShare, 4);

        // Fire left bolt BEFORE rifle shot.
        Assert.True(hands.CanAct(Hands.Left, doing, Hands.Left));
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", aim: North));
        Assert.Equal(SupportState.Away, hands.Sample(Hands.Right, doing).Support);
        // Rifle shot (Hands.Both) is blocked while left casts.
        Assert.False(hands.CanAct(Hands.Right, doing, Hands.Both));

        // Step into bolt recovery (0.25s windup -> 0.35s is halfway through 0.20s recovery).
        rig.Step(hands, hero, 0.35f, out _);
        HeldSample midRecovery = hands.Sample(Hands.Right, doing);
        Assert.Equal(SupportState.Returning, midRecovery.Support);
        Assert.InRange(midRecovery.SupportShare, 0.45f, 0.55f);

        // Finish bolt recovery -> support is immediately back on rifle with no second wait.
        rig.Step(hands, hero, 0.11f, out _);
        Assert.Equal(SupportState.OnItem, hands.Sample(Hands.Right, doing).Support);
        Assert.True(hands.CanAct(Hands.Right, doing, Hands.Both));

        // Fire rifle, then fire left bolt once rifle finishes, and verify all deeds ran cleanly.
        Assert.True(rig.Strikes.Begin(hero, "rifle-shot", aim: North));
        Assert.Equal(SupportState.OnItem, hands.Sample(Hands.Right, doing).Support);
        rig.Step(hands, hero, 0.55f, out _);
        Assert.True(hands.CanAct(Hands.Left, doing, Hands.Left));
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", aim: North));
        rig.Step(hands, hero, 0.50f, out _);
        Assert.Equal(3, rig.BeganLog.Count);
        Assert.Equal(SupportState.OnItem, hands.Sample(Hands.Right, doing).Support);
    });

    [Fact]
    public void Switch_during_guard_and_held_ready_spell_in_same_and_other_hand() => Bed.Run([], bed =>
    {
        CombatRig rig = new(bed);
        ActorId hero = rig.Put("hero", "hero", new(0, 0, 0), 0);
        Doing doing = rig.DoingOf(hero);
        doing.Guard = new Guard();
        doing.GuardTakes = Hands.Right;

        HeldHands hands = new(Specs);
        hands.Equip(Hands.Right, "blade");
        hands.Equip(Hands.Left, "lantern");

        // Raise right-hand guard: switching Right waits, switching Left proceeds immediately!
        doing.Guard.Press();
        GuardNow guardNow = new() { Values = new(), Breath = 100 };
        doing.Guards(0.10f, guardNow);
        Assert.Equal(DoingIs.Guard, doing.Of(Hands.Right).Is);
        Assert.Equal(DoingIs.Free, doing.Of(Hands.Left).Is);

        hands.Select(Hands.Right, "pistol");
        hands.Select(Hands.Left, null);
        hands.Step(0.30f, doing);
        Assert.Equal("blade", hands.ShownOf(Hands.Right));
        Assert.Equal(HeldPhase.Waiting, hands.Sample(Hands.Right, doing).Phase);
        Assert.Null(hands.ReadyOf(Hands.Left));
        Assert.Equal(HeldPhase.Ready, hands.Sample(Hands.Left, doing).Phase);

        // Drop guard -> Right finishes swap.
        doing.Guard.Release();
        doing.Guards(0.50f, guardNow);
        hands.Step(0.40f, doing);
        Assert.Equal("pistol", hands.ReadyOf(Hands.Right));

        // Left holds a non-hands-free ready spell: pistol in Right stays actionable,
        // switching Left waits, and requesting 2H staff in Right waits until spell is put away.
        Assert.True(rig.Strikes.Begin(hero, "ready-left", aim: North, holds: true));
        rig.Step(hands, hero, 0.25f, out _);
        Assert.Equal("ready-left", doing.Of(Hands.Left).Ready?.Name);
        Assert.True(hands.CanAct(Hands.Right, doing, Hands.Right));

        // Switch Left while holding non-hands-free ready spell -> waits.
        hands.Select(Hands.Left, "lantern");
        rig.Step(hands, hero, 0.30f, out _);
        Assert.Equal(HeldPhase.Waiting, hands.Sample(Hands.Left, doing).Phase);

        // Request 2H staff in Right while Left holds ready spell -> waits!
        hands.Select(Hands.Right, "staff");
        rig.Step(hands, hero, 0.30f, out _);
        Assert.Equal("pistol", hands.ShownOf(Hands.Right));
        Assert.Equal(HeldPhase.Waiting, hands.Sample(Hands.Right, doing).Phase);

        // Put away ready spell -> staff now swaps and raises.
        Assert.True(rig.Strikes.PutsAway(hero, Hands.Left));
        rig.Step(hands, hero, 0.50f, out _);
        Assert.Equal("staff", hands.ReadyOf(Hands.Right));
        Assert.True(hands.Sample(Hands.Left, doing).IsYielded);

        // HandsFree ready spell does not block switching its hand.
        hands.Equip(Hands.Right, "blade");
        hands.Equip(Hands.Left, "lantern");
        Assert.True(rig.Strikes.Begin(hero, "free-ready-left", aim: North, holds: true));
        rig.Step(hands, hero, 0.25f, out _);
        hands.Select(Hands.Left, null);
        rig.Step(hands, hero, 0.30f, out _);
        Assert.Equal(HeldPhase.Ready, hands.Sample(Hands.Left, doing).Phase);
    });

    [Fact]
    public void Resumed_work_regrip_5ms_before_cue_140ms_regrip_and_save_mid_regrip_spend_once()
    {
        // Chaos ReloadTests scenario: pause 5 ms before seating cue (0.500s), resume with 140 ms regrip,
        // step 130 ms (still empty), save mid-regrip, restore, step 20 ms -> exactly 10 ms work available -> 1 spend!
        const float seatCue = 0.500f;
        const float totalDuration = 0.800f;

        (float Elapsed, int Spends, bool Completed) Run(bool saveMidRegrip, bool singleStep)
        {
            HeldHands hands = new(Specs);
            hands.Equip(Hands.Right, "rifle");
            float reloadElapsed = seatCue - 0.005f;
            int spends = 0;

            void Advance(float dt)
            {
                HeldStep step = hands.Step(dt);
                if (step.Right.WorkAvailable <= 0f) return;
                float before = reloadElapsed;
                reloadElapsed = MathF.Min(totalDuration, reloadElapsed + step.Right.WorkAvailable);
                if (before < seatCue && reloadElapsed >= seatCue) spends++;
                if (reloadElapsed >= totalDuration) hands.EndWork(Hands.Right);
            }

            hands.BeginWork(Hands.Right, needsHands: Hands.Both, regripSeconds: 0.140f);
            if (singleStep)
            {
                Advance(0.150f);
            }
            else
            {
                Advance(0.130f);
                Assert.Equal(0, spends);
                Assert.Equal(HeldPhase.Regripping, hands.Sample(Hands.Right).Phase);

                if (saveMidRegrip)
                {
                    string blob = JsonSerializer.Serialize(hands.State, Json);
                    HeldHandsState loaded = JsonSerializer.Deserialize<HeldHandsState>(blob, Json);
                    hands = new HeldHands(Specs);
                    Assert.Empty(hands.Restore(loaded));
                    Assert.Equal(HeldPhase.Regripping, hands.Sample(Hands.Right).Phase);
                }

                Advance(0.020f);
            }
            return (reloadElapsed, spends, reloadElapsed >= totalDuration);
        }

        var split = Run(saveMidRegrip: false, singleStep: false);
        var saved = Run(saveMidRegrip: true, singleStep: false);
        var single = Run(saveMidRegrip: false, singleStep: true);

        Assert.Equal(1, split.Spends);
        Assert.Equal(1, saved.Spends);
        Assert.Equal(1, single.Spends);
        Assert.Equal(seatCue + 0.005f, split.Elapsed, 4);
        Assert.Equal(split.Elapsed, saved.Elapsed, 4);
        Assert.Equal(split.Elapsed, single.Elapsed, 4);
    }

    [Fact]
    public void Work_waits_for_left_cast_and_delay_and_interrupted_work_never_gets_spare_time() => Bed.Run([], bed =>
    {
        CombatRig rig = new(bed);
        ActorId hero = rig.Put("hero", "hero", new(0, 0, 0), 0);
        Doing doing = rig.DoingOf(hero);

        HeldHands hands = new(Specs);
        hands.Equip(Hands.Right, "rifle");

        // Left is casting (0.25 + 0.20 = 0.45s total). Request 2H work during cast with 0.60s game delay.
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", aim: North));
        hands.BeginWork(Hands.Right, needsHands: Hands.Both, regripSeconds: 0.10f, delaySeconds: 0.60f);

        // At 0.50s left is done, but 0.60s delay isn't -> WorkAvailable stays 0.
        rig.Step(hands, hero, 0.50f, out HeldStep s1);
        Assert.Equal(0f, s1.Right.WorkAvailable, 5);

        // Next 0.25s: 0.10s finishes delay, 0.10s finishes regrip, 0.05s usable for work!
        rig.Step(hands, hero, 0.25f, out HeldStep s2);
        Assert.Equal(0.05f, s2.Right.WorkAvailable, 4);

        // Interrupt between steps with Select -> observable immediately AND on next Step, and spare time is 0!
        Assert.True(hands.Select(Hands.Right, "pistol"));
        Assert.True(hands.Sample(Hands.Right, doing).WorkInterrupted);
        rig.Step(hands, hero, 0.50f, out HeldStep s3);
        Assert.True(s3.Right.Interrupted);
        Assert.Equal(0f, s3.Right.WorkAvailable, 5);
        Assert.True(s3.Right.Available > 0.10f);
        Assert.Equal("pistol", hands.ReadyOf(Hands.Right));
    });

    [Fact]
    public void Flinch_and_stagger_continue_swap_but_down_pauses_in_place_and_restore_drops_missing_items()
    {
        Doing doing = new();
        ReelValues reels = new() { Flinches = .3f, Staggers = .6f, Lies = 2f };
        HeldHands hands = new(Specs);
        hands.Equip(Hands.Right, "blade");
        hands.BeginWork(Hands.Right, Hands.Right);

        // Flinch interrupts work, and allows an ongoing swap to continue!
        doing.Takes(HitDoes.Flinch, default, reels);
        HeldStep flinchStep = hands.Step(0.05f, doing);
        Assert.True(flinchStep.Right.Interrupted);
        Assert.False(hands.IsWorking);

        hands.Select(Hands.Right, "pistol");
        hands.Step(0.07f, doing); // lowers halfway through flinch!
        Assert.Equal(HeldPhase.Lowering, hands.Sample(Hands.Right, doing).Phase);
        Assert.InRange(hands.Sample(Hands.Right, doing).Lowered, 0.49f, 0.51f);

        // Stagger lets swap continue too.
        doing.Takes(HitDoes.Stagger, default, reels);
        hands.Step(0.10f, doing); // finishes lowering, swaps to pistol, begins raising!
        Assert.Equal("pistol", hands.ShownOf(Hands.Right));
        Assert.Equal(HeldPhase.Raising, hands.Sample(Hands.Right, doing).Phase);

        // Down pauses transition in place without dropping items.
        float loweredAtDown = hands.Sample(Hands.Right, doing).Lowered;
        doing.Takes(HitDoes.Fall, default, reels);
        hands.Step(0.50f, doing);
        Assert.Equal("pistol", hands.ShownOf(Hands.Right));
        Assert.Equal("pistol", hands.RequestedOf(Hands.Right));
        Assert.Equal(loweredAtDown, hands.Sample(Hands.Right, doing).Lowered, 5);
        Assert.False(hands.IsChanging);

        // Restore when saved item is gone from pack -> empty hand and game is told.
        HeldHandsState saved = hands.State;
        HeldHands loaded = new(Specs);
        IReadOnlyList<string> dropped = loaded.Restore(saved, item => item != "pistol");
        Assert.Equal(["pistol"], dropped);
        Assert.Null(loaded.ShownOf(Hands.Right));
        Assert.Null(loaded.RequestedOf(Hands.Right));
        Assert.Equal(HeldPhase.Ready, loaded.Sample(Hands.Right).Phase);
    }

    [Fact]
    public void Save_with_mid_swap_committed_right_attack_and_held_left_ward_restores_cleanly() => Bed.Run([], bed =>
    {
        // Chaos point 2: save while shown != requested with committed right attack and held left ward.
        // Loading must not replay Began, spend again, or cancel the right attack when releasing the ward.
        CombatRig rig1 = new(bed);
        ActorId hero1 = rig1.Put("hero", "hero", new(0, 0, 0), 0);
        ActorId foe1 = rig1.Put("foe", "foe", new(0, 0, -1.6f), 0);
        HeldHands hands1 = new(Specs);
        hands1.Equip(Hands.Right, "blade");

        Assert.True(rig1.Strikes.Begin(hero1, "blade-swing", aim: North, at: foe1));
        Assert.True(rig1.Strikes.Begin(hero1, "ward-left", aim: North));
        rig1.Step(hands1, hero1, 0.18f, out _); // right blade is in Warning/Committed, left ward is Keeping!
        hands1.Select(Hands.Right, "pistol");
        rig1.Step(hands1, hero1, 0.02f, out _); // t = 0.20s, shown=blade, requested=pistol

        Assert.Equal("blade", hands1.ShownOf(Hands.Right));
        Assert.Equal("pistol", hands1.RequestedOf(Hands.Right));
        Assert.Equal(DoingIs.Keeping, rig1.DoingOf(hero1).Of(Hands.Left).Is);

        // Save everything (Ledger, Doing, Strikes, HeldHands).
        var savedLedger = rig1.Game.Ledger.Read();
        DoingState savedHeroDoing = rig1.DoingOf(hero1).State;
        DoingState savedFoeDoing = rig1.DoingOf(foe1).State;
        StrikesState savedStrikes = rig1.Strikes.Save();
        HeldHandsState savedHands = hands1.State;

        // Restore into a brand-new rig.
        CombatRig rig2 = new(bed, savedLedger);
        rig2.RestoreActor(hero1, "hero", savedHeroDoing);
        rig2.RestoreActor(foe1, "foe", savedFoeDoing);
        Assert.Empty(rig2.Strikes.Restore(savedStrikes, name => rig2.Attacks.GetValueOrDefault(name)));
        HeldHands hands2 = new(Specs);
        Assert.Empty(hands2.Restore(savedHands));

        // Release player's left ward on load (key no longer held) -> must NOT cancel right attack!
        Assert.True(rig2.Strikes.LetsGo(hero1, hand: Hands.Left));
        Assert.Empty(rig2.BeganLog); // Loading must NOT replay Began!

        // Finish stepping: right attack hits foe once, then blade swaps to pistol cleanly.
        for (int i = 0; i < 60; i++) rig2.Step(hands2, hero1, 0.01f, out _);

        Assert.Empty(rig2.BeganLog);
        Assert.Single(rig2.HitLog);
        Assert.Equal("blade-swing", rig2.HitLog[0].Name);
        Assert.Equal("pistol", hands2.ReadyOf(Hands.Right));
    });

    [Fact]
    public void Waiting_world_runs_while_is_changing_and_stops_when_ready()
    {
        HeldHands hands = new(Specs);
        hands.Equip(Hands.Right, "blade");
        PlayTime play = new() { Waits = true };
        play.Takes("changing hands", () => hands.IsChanging, canAct: true);

        Assert.Equal(0d, play.Rate);

        hands.Select(Hands.Right, "pistol");
        Assert.True(hands.IsChanging);
        Assert.Equal(1d, play.Rate);

        // Step partway through lower & raise: world keeps running.
        hands.Step(0.14f);
        Assert.True(hands.IsChanging);
        Assert.Equal(1d, play.Rate);

        hands.Step(0.10f);
        Assert.True(hands.IsChanging);
        Assert.Equal(1d, play.Rate);

        // Finish raise: world waits again.
        hands.Step(0.10f);
        Assert.False(hands.IsChanging);
        Assert.Equal(0d, play.Rate);
    }

    [Fact]
    public void Single_step_spanning_two_phases_hidden_view_and_zero_step_redraws_match_small_steps() => Bed.Run([], bed =>
    {
        (string? Ready, int Hits, float HitAt, int Spends, float WorkElapsed) Run(bool singleBigStep, bool hideView, int extraZeroRedraws)
        {
            CombatRig rig = new(bed);
            ActorId hero = rig.Put("hero", "hero", new(0, 0, 0), 0);
            ActorId foe = rig.Put("foe", "foe", new(0, 0, -1.6f), 0);
            Doing doing = rig.DoingOf(hero);

            HeldHands hands = new(Specs);
            hands.Equip(Hands.Right, "blade");

            // Begin attack and request switch to rifle during wind-up, plus start a two-stage prime after switch.
            Assert.True(rig.Strikes.Begin(hero, "blade-swing", aim: North, at: foe));
            rig.Step(hands, hero, 0.10f, out _);
            hands.Select(Hands.Right, "rifle");

            // Advance 0.65s: spans Warning -> Strike -> Recovery -> Lower (0.14) -> Swap -> Raise (0.22) -> Ready (0.09s spare)!
            if (singleBigStep)
            {
                rig.Step(hands, hero, 0.65f, out _);
                if (!hideView)
                    for (int r = 0; r <= extraZeroRedraws; r++)
                    {
                        _ = hands.Step(0f, doing);
                        _ = hands.Sample(Hands.Right, doing);
                    }
            }
            else
            {
                for (int i = 0; i < 65; i++)
                {
                    rig.Step(hands, hero, 0.01f, out _);
                    if (!hideView)
                        for (int r = 0; r <= extraZeroRedraws; r++)
                        {
                            _ = hands.Step(0f, doing);
                            _ = hands.Sample(Hands.Right, doing);
                        }
                }
            }

            // Now run two-stage prime (spend at 0.15s, done at 0.30s) with 0.14s regrip.
            float workElapsed = 0f;
            int spends = 0;
            hands.BeginWork(Hands.Right, Hands.Both, regripSeconds: 0.14f);
            void AdvanceWork(float dt)
            {
                rig.Step(hands, hero, dt, out HeldStep s);
                if (s.Right.WorkAvailable > 0f)
                {
                    float before = workElapsed;
                    workElapsed = MathF.Min(0.30f, workElapsed + s.Right.WorkAvailable);
                    if (before < 0.15f && workElapsed >= 0.15f) spends++;
                    if (workElapsed >= 0.30f) hands.EndWork(Hands.Right);
                }
                if (!hideView)
                    for (int r = 0; r <= extraZeroRedraws; r++)
                    {
                        _ = hands.Step(0f, doing);
                        _ = hands.Sample(Hands.Right, doing);
                    }
            }

            if (singleBigStep) AdvanceWork(0.50f);
            else for (int i = 0; i < 50; i++) AdvanceWork(0.01f);

            return (hands.ReadyOf(Hands.Right), rig.HitLog.Count, rig.HitLog[0].At, spends, workElapsed);
        }

        var baseline = Run(singleBigStep: false, hideView: false, extraZeroRedraws: 0);
        var hidden = Run(singleBigStep: false, hideView: true, extraZeroRedraws: 0);
        var zeroRedraws = Run(singleBigStep: false, hideView: false, extraZeroRedraws: 5);
        var singleStep = Run(singleBigStep: true, hideView: false, extraZeroRedraws: 0);

        Assert.Equal("rifle", baseline.Ready);
        Assert.Equal(1, baseline.Hits);
        Assert.Equal(1, baseline.Spends);
        Assert.Equal(0.30f, baseline.WorkElapsed, 4);

        Assert.Equal(baseline, hidden);
        Assert.Equal(baseline, zeroRedraws);
        Assert.Equal(baseline.Ready, singleStep.Ready);
        Assert.Equal(baseline.Hits, singleStep.Hits);
        Assert.Equal(baseline.HitAt, singleStep.HitAt, 4);
        Assert.Equal(baseline.Spends, singleStep.Spends);
        Assert.Equal(baseline.WorkElapsed, singleStep.WorkElapsed, 4);
    });

    [Fact]
    public void Presses_wires_two_independently_buffered_hands_through_can_act() => Bed.Run([], bed =>
    {
        CombatRig rig = new(bed);
        ActorId hero = rig.Put("hero", "hero", new(0, 0, 0), 0);
        Doing doing = rig.DoingOf(hero);
        HeldHands hands = new(Specs);
        hands.Equip(Hands.Right, "blade");

        Refusal? WouldRefuse(RustyWorlds.Playing.Asked asked) => asked.Do switch
        {
            "shoot" => hands.CanAct(Hands.Right, doing, Hands.Right) ? null : new(RefusalKind.NotReady, "Right hand not ready."),
            "bolt" => hands.CanAct(Hands.Left, doing, Hands.Left) ? null : new(RefusalKind.NotReady, "Left hand not ready."),
            _ => null,
        };
        Refusal? Ask(RustyWorlds.Playing.Asked asked)
        {
            if (WouldRefuse(asked) is Refusal no) return no;
            string deed = asked.Do == "shoot" ? "pistol-shot" : "bolt-left";
            return rig.Strikes.Begin(hero, deed, aim: North) ? null : new(RefusalKind.NotReady, "busy");
        }

        Presses rightPresses = new(Ask, WouldRefuse);
        Presses leftPresses = new(Ask, WouldRefuse);

        // Start switching right to pistol while firing left bolt; queue BOTH next commands early.
        hands.Select(Hands.Right, "pistol");
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", aim: North));
        rightPresses.Press(new("shoot"));
        leftPresses.Press(new("bolt"));
        Assert.Equal("shoot", rightPresses.Kept?.Do);
        Assert.Equal("bolt", leftPresses.Kept?.Do);

        for (int i = 0; i < 60; i++)
        {
            rig.Step(hands, hero, 0.01f, out _);
            rightPresses.Stepped(0.01);
            leftPresses.Stepped(0.01);
        }

        Assert.Null(rightPresses.Kept);
        Assert.Null(leftPresses.Kept);
        Assert.Contains(rig.BeganLog, e => e.Name == "pistol-shot");
        Assert.Equal(2, rig.BeganLog.Count(e => e.Name == "bolt-left"));
    });

    [Fact]
    public void Step_and_sample_allocate_nothing()
    {
        HeldHands hands = new(Specs);
        hands.Equip(Hands.Right, "blade");
        hands.Equip(Hands.Left, "lantern");
        Doing doing = new();

        void Cycle()
        {
            hands.Select(Hands.Right, "staff");
            for (int i = 0; i < 50; i++)
            {
                _ = hands.Step(0.01f, doing);
                _ = hands.Sample(Hands.Right, doing);
                _ = hands.Sample(Hands.Left, doing);
            }
            hands.Select(Hands.Right, "rifle");
            hands.BeginWork(Hands.Right, Hands.Both, regripSeconds: 0.14f);
            for (int i = 0; i < 50; i++)
            {
                _ = hands.Step(0.01f, doing);
                _ = hands.Sample(Hands.Right, doing);
                _ = hands.Sample(Hands.Left, doing);
            }
            hands.EndWork(Hands.Right);
        }

        // Warm up JIT.
        Cycle();

        long before = GC.GetAllocatedBytesForCurrentThread();
        Cycle();
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(0L, after - before);
    }

    [Fact]
    public void Stow_draw_change_grip_and_two_handed_offhand_yield_roundtrip()
    {
        HeldHands hands = new(Specs);
        hands.Equip(Hands.Right, "blade");
        hands.Equip(Hands.Left, "lantern");

        // Switch Right to true 2H staff -> Left yields lantern before staff raises; switching back raises lantern again.
        hands.Select(Hands.Right, "staff");
        for (int i = 0; i < 60; i++) hands.Step(0.01f);
        Assert.Equal("staff", hands.ReadyOf(Hands.Right));
        Assert.True(hands.Sample(Hands.Left).IsYielded);
        Assert.False(hands.Sample(Hands.Left).Visible);

        // Compare single big step leaving 2H staff -> blade against small steps: lantern automatically raises back up!
        HeldHands single = new(Specs);
        single.Restore(hands.State);
        hands.Select(Hands.Right, "blade");
        single.Select(Hands.Right, "blade");
        for (int i = 0; i < 50; i++) hands.Step(0.01f);
        single.Step(0.50f);
        Assert.Equal("blade", hands.ReadyOf(Hands.Right));
        Assert.Equal("lantern", hands.ReadyOf(Hands.Left));
        Assert.Equal(hands.ReadyOf(Hands.Right), single.ReadyOf(Hands.Right));
        Assert.Equal(hands.ReadyOf(Hands.Left), single.ReadyOf(Hands.Left));
        Assert.Equal(hands.Sample(Hands.Left).Lowered, single.Sample(Hands.Left).Lowered, 4);

        // Standalone ChangeGrip without work.
        hands.ChangeGrip(Hands.Right, 0.12f);
        Assert.True(hands.IsChanging);
        Assert.False(hands.CanAct(Hands.Right));
        HeldStep g1 = hands.Step(0.06f);
        Assert.Equal(0f, g1.Right.Available, 5);
        Assert.Equal(HeldPhase.Regripping, hands.Sample(Hands.Right).Phase);
        HeldStep g2 = hands.Step(0.10f);
        Assert.Equal(0.04f, g2.Right.Available, 4);
        Assert.True(g2.Right.BecameReady);
        Assert.True(hands.CanAct(Hands.Right));

        // Stow interrupts work, hides at Lowered==1, and Draw raises back up.
        hands.BeginWork(Hands.Right, Hands.Right);
        Assert.True(hands.Stow(Hands.Right));
        HeldStep stowStep = hands.Step(0.20f);
        Assert.True(stowStep.Right.Interrupted);
        Assert.Equal(HeldPhase.Stowed, hands.Sample(Hands.Right).Phase);
        Assert.False(hands.Sample(Hands.Right).Visible);
        Assert.False(hands.CanAct(Hands.Right));

        hands.Draw(Hands.Right);
        Assert.True(hands.IsChanging);
        hands.Step(0.30f);
        Assert.Equal("blade", hands.ReadyOf(Hands.Right));
        Assert.True(hands.Sample(Hands.Right).Visible);
    }

    [Fact]
    public void Restore_handles_missing_shown_or_missing_requested_independently()
    {
        HeldHands hands = new(Specs);
        hands.Equip(Hands.Right, "blade");
        hands.Select(Hands.Right, "pistol");
        hands.Step(0.07f); // Lowered = 0.5, Shown = blade, Requested = pistol
        HeldHandsState mid = hands.State;

        // Missing Shown ("blade") while Requested ("pistol") is valid -> pistol raises from Lowered=1.
        HeldHands h1 = new(Specs);
        IReadOnlyList<string> d1 = h1.Restore(mid, item => item != "blade");
        Assert.Equal(["blade"], d1);
        Assert.Equal("pistol", h1.ShownOf(Hands.Right));
        Assert.Equal(HeldPhase.Raising, h1.Sample(Hands.Right).Phase);
        h1.Step(0.25f);
        Assert.Equal("pistol", h1.ReadyOf(Hands.Right));

        // Missing Requested ("pistol") while Shown ("blade") is valid -> blade lowers toward empty hand.
        HeldHands h2 = new(Specs);
        IReadOnlyList<string> d2 = h2.Restore(mid, item => item != "pistol");
        Assert.Equal(["pistol"], d2);
        Assert.Equal("blade", h2.ShownOf(Hands.Right));
        Assert.Null(h2.RequestedOf(Hands.Right));
        Assert.Equal(HeldPhase.Lowering, h2.Sample(Hands.Right).Phase);
        h2.Step(0.30f);
        Assert.Null(h2.ReadyOf(Hands.Right));
        Assert.True(h2.Sample(Hands.Right).IsEmpty);
    }

    [Fact]
    public void Two_handed_staff_blocks_empty_left_hand_deeds_and_restores_on_exit() => Bed.Run([], bed =>
    {
        CombatRig rig = new(bed);
        ActorId hero = rig.Put("hero", "hero", new(0, 0, 0), 0);
        Doing doing = rig.DoingOf(hero);

        HeldHands hands = new(Specs);
        hands.Equip(Hands.Right, "blade");
        Assert.Null(hands.ShownOf(Hands.Left));
        Assert.True(hands.CanAct(Hands.Left, doing, Hands.Left));

        // Switch to true 2H staff with empty left hand -> left hand is reserved and cannot cast bolt/ward.
        hands.Select(Hands.Right, "staff");
        for (int i = 0; i < 50; i++) rig.Step(hands, hero, 0.01f, out _);
        Assert.Equal("staff", hands.ReadyOf(Hands.Right));
        Assert.True(hands.Sample(Hands.Left, doing).IsYielded);
        Assert.False(hands.CanAct(Hands.Left, doing, Hands.Left));

        // Switching to rifle (carried Right + UsesSupport) restores free left-hand casting.
        hands.Select(Hands.Right, "rifle");
        for (int i = 0; i < 50; i++) rig.Step(hands, hero, 0.01f, out _);
        Assert.Equal("rifle", hands.ReadyOf(Hands.Right));
        Assert.False(hands.Sample(Hands.Left, doing).IsYielded);
        Assert.True(hands.CanAct(Hands.Left, doing, Hands.Left));
        Assert.True(rig.Strikes.Begin(hero, "bolt-left", aim: North));
    });

    [Theory]
    [InlineData("blade", 0.14f, 0.18f, 0.20f)]   // AfterContact: waits 0.20s (Hold 0.10 + Strike 0.10), then 0.14 lower + 0.18 raise = 0.52s -> 0.48s left
    [InlineData("strict", 0.14f, 0.18f, 0.40f)]  // AfterRecovery: waits 0.40s (Hold 0.10 + Strike 0.10 + Recovery 0.20), then 0.32s swap = 0.72s -> 0.28s left
    public void Finite_doing_hold_matches_long_and_short_steps_for_both_switch_policies(string initialItem, float lower, float raise, float expectedHold)
    {
        (string? Ready, float Available, HeldPhase Phase) Run(bool singleStep)
        {
            Doing doing = new();
            doing.Begin(new BlowTimes(Back: 0.10f, Strike: 0.10f, Recovery: 0.20f) { Holds = 0.10f }, Hands.Right);
            // Step to 0.10s and enter Hold (IsHeld == true, finite Holds == 0.10s).
            for (float l = 0.10f; l > 0;) l = doing.Step(l).Left;
            doing.Next();
            Assert.True(doing.Of(Hands.Right).IsHeld);

            HeldHands hands = new(Specs);
            hands.Equip(Hands.Right, initialItem);
            hands.Select(Hands.Right, "pistol");

            float totalAvailable = 0f;
            if (singleStep)
            {
                HeldStep s = hands.Step(1.0f, doing);
                totalAvailable = s.Right.Available;
                for (float l = 1.0f; l > 0;) { l = doing.Step(l).Left; doing.Next(); }
            }
            else
            {
                for (int i = 0; i < 100; i++)
                {
                    HeldStep s = hands.Step(0.01f, doing);
                    totalAvailable += s.Right.Available;
                    for (float l = 0.01f; l > 0;) { l = doing.Step(l).Left; doing.Next(); }
                }
            }

            return (hands.ReadyOf(Hands.Right), totalAvailable, hands.Sample(Hands.Right, doing).Phase);
        }

        var small = Run(singleStep: false);
        var big = Run(singleStep: true);

        Assert.Equal("pistol", small.Ready);
        Assert.Equal(HeldPhase.Ready, small.Phase);
        Assert.Equal(1.0f - expectedHold - lower - raise, small.Available, 3);
        Assert.Equal(small.Ready, big.Ready);
        Assert.Equal(small.Phase, big.Phase);
        Assert.Equal(small.Available, big.Available, 3);
    }
}
