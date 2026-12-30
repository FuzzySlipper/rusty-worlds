using System.Numerics;
using System.Text.Json;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Holding;
using RustyWorlds.Playing;
using RustyWorlds.Walking;
using ActorHands = RustyWorlds.Actors.Hands;

namespace Crossroads.Holding;

/// <summary>What a save keeps of the hands scene: Worlds states beside the game's own ammo and paused reload.</summary>
internal sealed record HoldingSave(
    LedgerState<HoldingKept, string> Ledger,
    DoingState PlayerDoing,
    DoingState TargetDoing,
    GuardState? PlayerGuard,
    StrikesState Strikes,
    HeldHandsState Hands,
    bool RifleLoaded,
    int ReserveRounds,
    float ReloadElapsed,
    bool ReloadPaused,
    bool ReloadSpent,
    int TotalSpends,
    int TotalHits,
    float LastContactAt,
    int Swaps,
    bool GuardHeld,
    double Now);

/// <summary>Health kept in the ledger for each actor in the hands scene.</summary>
internal sealed record HoldingKept(double? Health = null);

/// <summary>
/// Small public-API reference game for <see cref="HeldHands"/> (#13170): two weapon props (1H blade, rifle carried in the right
/// hand with a support hand and a two-stage reload), a true 2H staff, an empty hand, an off-hand lantern, a right-hand guard,
/// and left-hand bolt and ready-ward spells, all stepping on one real <see cref="Strikes"/> and <see cref="Doing"/> timeline.
/// </summary>
internal sealed class HoldingGame : IActorMaker<HoldingKept, string>, IRosterRules, IHarmRules, IStrikeRules
{
    internal const string PlaceName = "hands-room";
    internal const string Blade = "blade", Rifle = "rifle", Staff = "staff", Lantern = "lantern";
    internal const string BladeSwing = "blade-swing", RifleShot = "rifle-shot", StaffSwing = "staff-swing", Punch = "punch", Bolt = "bolt", Ward = "ward";

    internal const float ReloadSpendAt = 0.40f;
    internal const float ReloadDuration = 0.90f;
    internal const float ReloadRegrip = 0.14f;
    internal static readonly Vector3 PlayerStart = new(0, 0, 2.2f);
    internal static readonly Vector3 TargetStart = new(0, 0, 0.4f);

    private static readonly StatId MaxHealth = StatId.Parse("max-health");
    private static readonly TrackId HealthTrack = TrackId.Parse("health");
    private static readonly BodySize Person = new(.3f, 1.75f);
    private static readonly string?[] CycleOrder = [Blade, Rifle, Staff, null];

    private static readonly Attack BladeAttack = new(BladeSwing, 2.6f, .25f, .35f) { Hands = ActorHands.Right, Lasts = .05f, Push = .25f };
    private static readonly Attack RifleAttack = new(RifleShot, 30f, .10f, .40f) { Hands = ActorHands.Both, Speed = 80f, Starts = .65f };
    private static readonly Attack StaffAttack = new(StaffSwing, 2.8f, .30f, .42f) { Hands = ActorHands.Both, Lasts = .06f, Push = .40f, Heavy = true };
    private static readonly Attack PunchAttack = new(Punch, 2.2f, .16f, .24f) { Hands = ActorHands.Right, Lasts = .04f };
    private static readonly Attack BoltAttack = new(Bolt, 30f, .25f, .20f)
    {
        Hands = ActorHands.Left, Speed = 25f, Starts = .65f, As = Reaching.Spell,
        Cast = new(CastTo.Line) { Harms = true, FlinchBreaks = false, Slows = false },
    };
    private static readonly Attack WardAttack = new(Ward, 0f, .18f, .20f)
    {
        Hands = ActorHands.Left, As = Reaching.Spell,
        Cast = new(CastTo.Oneself) { Harms = false, FlinchBreaks = false, Slows = false, Holds = float.PositiveInfinity, HandsFree = false },
    };

    private static readonly Dictionary<string, Attack> AllAttacks = new()
    {
        [BladeSwing] = BladeAttack,
        [RifleShot] = RifleAttack,
        [StaffSwing] = StaffAttack,
        [Punch] = PunchAttack,
        [Bolt] = BoltAttack,
        [Ward] = WardAttack,
    };

    private readonly Ledger<HoldingKept, string> ledger;
    private readonly Guard playerGuard = new();
    private readonly GuardValues guardValues = new();
    private readonly List<(string Deed, float At)> contacts = [];
    private Vector3 aim = -Vector3.UnitZ;
    private bool guardHeld;
    private float stepStart, stepSeconds;

    internal HoldingGame(ISpatialService spatial, SpatialSession session, HoldingSave? saved = null)
    {
        Barriers = new Barriers(spatial, session);
        EntityStore store = new();
        store.Register(EngineComponentTypes.Transform);
        ledger = new Ledger<HoldingKept, string>(this);
        if (saved is not null) ledger.Restore(saved.Ledger);
        Roster = new Roster(store, ledger, this);
        Harm = new Harm(ledger, Roster, this);
        Strikes = new Strikes(ledger, Roster, Harm, Barriers, this) { Log = new(NameOf) };
        Hands = new HeldHands(SpecOf);

        Player = ledger.Know(ActorOrigin.Named("player"));
        Target = ledger.Know(ActorOrigin.Named("post"));

        if (saved is null)
        {
            Roster.Send(Player, Whereabouts.At(new Spot(PlaceName, PlayerStart, 0)));
            Roster.Send(Target, Whereabouts.At(new Spot(PlaceName, TargetStart, MathF.PI)));
            Roster.Step(0);
            PlayerDoing.Guard = playerGuard;
            PlayerDoing.GuardTakes = RustyWorlds.Actors.Hands.Right;
            Hands.Equip(RustyWorlds.Actors.Hands.Right, Blade);
        }
        else
        {
            Roster.Belong(PlaceName, []);
            Roster.Step(0);
            if (Roster.TryGet(Player, out Actor? p))
            {
                Doing d = p.Get<Doing>();
                d.Guard = playerGuard;
                d.GuardTakes = RustyWorlds.Actors.Hands.Right;
                if (saved.PlayerGuard is GuardState gs) playerGuard.State = gs;
                d.State = saved.PlayerDoing;
            }
            if (Roster.TryGet(Target, out Actor? t))
                t.Get<Doing>().State = saved.TargetDoing;
            Strikes.Restore(saved.Strikes, name => AllAttacks.GetValueOrDefault(name));
            Hands.Restore(saved.Hands);
            RifleLoaded = saved.RifleLoaded;
            ReserveRounds = saved.ReserveRounds;
            ReloadElapsed = saved.ReloadElapsed;
            ReloadPaused = saved.ReloadPaused;
            ReloadSpent = saved.ReloadSpent;
            TotalSpends = saved.TotalSpends;
            TotalHits = saved.TotalHits;
            LastContactAt = saved.LastContactAt;
            Swaps = saved.Swaps;
            guardHeld = saved.GuardHeld;
            Now = saved.Now;
        }
    }

    internal static HeldItemSpec SpecOf(string? item) => item switch
    {
        null => HeldItemSpec.Empty,
        Blade => new() { Occupies = RustyWorlds.Actors.Hands.Right, LowerSeconds = .14f, RaiseSeconds = .22f, RegripSeconds = .10f },
        Rifle => new() { Occupies = RustyWorlds.Actors.Hands.Right, UsesSupport = true, LowerSeconds = .14f, RaiseSeconds = .22f, RegripSeconds = ReloadRegrip },
        Staff => new() { Occupies = RustyWorlds.Actors.Hands.Both, LowerSeconds = .16f, RaiseSeconds = .24f, RegripSeconds = .14f },
        Lantern => new() { Occupies = RustyWorlds.Actors.Hands.Left, LowerSeconds = .10f, RaiseSeconds = .16f, RegripSeconds = .08f },
        _ => new(),
    };

    internal Barriers Barriers { get; }
    internal Roster Roster { get; }
    internal Harm Harm { get; }
    internal Strikes Strikes { get; }
    internal HeldHands Hands { get; }
    internal ActorId Player { get; }
    internal ActorId Target { get; }
    internal Doing PlayerDoing => Roster.TryGet(Player, out Actor? a) ? a.Get<Doing>() : throw new InvalidOperationException();
    internal Doing TargetDoing => Roster.TryGet(Target, out Actor? a) ? a.Get<Doing>() : throw new InvalidOperationException();
    internal Guard PlayerGuard => playerGuard;
    internal bool GuardHeld => guardHeld;

    internal bool RifleLoaded { get; private set; } = true;
    internal int ReserveRounds { get; private set; } = 6;
    internal float ReloadElapsed { get; private set; }
    internal bool ReloadPaused { get; private set; }
    internal bool ReloadSpent { get; private set; }
    internal float ReloadProgress => Math.Clamp(ReloadElapsed / ReloadDuration, 0f, 1f);
    internal int TotalSpends { get; private set; }
    internal int TotalHits { get; private set; }
    internal float LastContactAt { get; private set; } = -1f;
    internal IReadOnlyList<(string Deed, float At)> Contacts => contacts;
    internal int Swaps { get; private set; }
    internal double Now { get; private set; }
    internal bool HideView { get; set; }

    internal string NameOf(ActorId who) => ledger.OriginOf(who).Name;
    internal double TargetHealth => Roster.TryGet(Target, out Actor? a) ? a.Get<StatsComponent>().GetTrack(HealthTrack).Current : 0;

    internal void Look(Vector3 forward)
    {
        if (forward.LengthSquared() > 1e-6f) aim = Vector3.Normalize(forward);
    }

    internal Refusal? CanStrike()
    {
        string? item = Hands.ReadyOf(RustyWorlds.Actors.Hands.Right);
        if (Hands.Sample(RustyWorlds.Actors.Hands.Right, PlayerDoing).Phase != HeldPhase.Ready)
            return new(RefusalKind.NotReady, "Your right hand is still changing.");
        ActorHands needs = item is Rifle or Staff ? ActorHands.Both : ActorHands.Right;
        if (!Hands.CanAct(RustyWorlds.Actors.Hands.Right, PlayerDoing, needs))
            return new(RefusalKind.NotReady, "Your hands are not free yet.");
        if (item == Rifle && !RifleLoaded)
            return new(RefusalKind.AgainstTheRules, "The rifle is empty. Prime it first.");
        return null;
    }

    internal Refusal? BeginStrike()
    {
        if (CanStrike() is Refusal no) return no;
        if (Hands.IsWorking) PauseReload();
        string? item = Hands.ReadyOf(RustyWorlds.Actors.Hands.Right);
        string deed = item switch
        {
            Blade => BladeSwing,
            Rifle => RifleShot,
            Staff => StaffSwing,
            _ => Punch,
        };
        if (!Strikes.Begin(Player, deed, aim: aim))
            return new(RefusalKind.NotReady, "You cannot strike right now.");
        if (item == Rifle) RifleLoaded = false;
        return null;
    }

    internal Refusal? CanBolt()
    {
        if (!Hands.CanAct(RustyWorlds.Actors.Hands.Left, PlayerDoing, RustyWorlds.Actors.Hands.Left))
            return new(RefusalKind.NotReady, "Your left hand is not free.");
        return null;
    }

    internal Refusal? BeginBolt()
    {
        if (CanBolt() is Refusal no) return no;
        return Strikes.Begin(Player, Bolt, aim: aim) ? null : new(RefusalKind.NotReady, "Your left hand is busy.");
    }

    internal Refusal? CanWard()
    {
        HandState left = PlayerDoing.Of(ActorHands.Left);
        if (left.Ready is not null || left.Is is DoingIs.Warning or DoingIs.Committed) return null;
        if (!Hands.CanAct(ActorHands.Left, PlayerDoing, ActorHands.Left))
            return new(RefusalKind.NotReady, "Your left hand is not free.");
        return null;
    }

    internal Refusal? ToggleWard()
    {
        HandState left = PlayerDoing.Of(ActorHands.Left);
        if (left.Ready is not null)
        {
            Strikes.PutsAway(Player, ActorHands.Left);
            return null;
        }
        if (left.Is is DoingIs.Warning or DoingIs.Committed)
        {
            Strikes.PutsAway(Player, ActorHands.Left);
            return null;
        }
        if (CanWard() is Refusal no) return no;
        return Strikes.Begin(Player, Ward, aim: aim, holds: true) ? null : new(RefusalKind.NotReady, "Your left hand is busy.");
    }

    internal void SetGuard(bool up)
    {
        guardHeld = up;
        if (up) playerGuard.Press();
        else playerGuard.Release();
    }

    internal void ToggleGuard() => SetGuard(!guardHeld);

    internal Refusal? SelectRight(string? item)
    {
        if (item is not (null or Blade or Rifle or Staff))
            return new(RefusalKind.AgainstTheRules, $"Unknown item '{item}'.");
        if (Hands.Select(RustyWorlds.Actors.Hands.Right, item))
            PauseReload();
        return null;
    }

    internal void CycleRight()
    {
        string? cur = Hands.RequestedOf(RustyWorlds.Actors.Hands.Right);
        int idx = Array.IndexOf(CycleOrder, cur);
        string? next = CycleOrder[(idx + 1) % CycleOrder.Length];
        SelectRight(next);
    }

    internal void ToggleLantern()
    {
        string? cur = Hands.RequestedOf(RustyWorlds.Actors.Hands.Left);
        if (Hands.Select(RustyWorlds.Actors.Hands.Left, cur == Lantern ? null : Lantern))
            PauseReload();
    }

    internal void ToggleStow()
    {
        if (Hands.Sample(RustyWorlds.Actors.Hands.Right, PlayerDoing).IsStowed)
            Hands.Draw(RustyWorlds.Actors.Hands.Right);
        else if (Hands.Stow(RustyWorlds.Actors.Hands.Right))
            PauseReload();
    }

    internal Refusal? CanPrime()
    {
        if (Hands.RequestedOf(ActorHands.Right) != Rifle)
            return new(RefusalKind.AgainstTheRules, "Only the rifle can be primed.");
        if (Hands.IsWorking) return null;
        if (RifleLoaded)
            return new(RefusalKind.AgainstTheRules, "The rifle is already loaded.");
        if (!ReloadSpent && ReserveRounds <= 0)
            return new(RefusalKind.AgainstTheRules, "No reserve rounds left.");
        return null;
    }

    internal Refusal? TogglePrime()
    {
        if (CanPrime() is Refusal no) return no;
        if (Hands.IsWorking)
        {
            PauseReload();
            return null;
        }
        bool resuming = ReloadElapsed > 0f;
        ReloadPaused = false;
        Hands.BeginWork(ActorHands.Right, needsHands: ActorHands.Both, regripSeconds: resuming ? ReloadRegrip : 0f);
        return null;
    }

    private void PauseReload()
    {
        Hands.EndWork(RustyWorlds.Actors.Hands.Right);
        if (ReloadElapsed > 0f && !RifleLoaded) ReloadPaused = true;
    }

    internal void Step(float seconds, Vector3 playerFeet)
    {
        if (seconds <= 0f) return;
        Roster.Walk(Player, playerFeet, Facing.Yaw(aim));

        // 1. Step HeldHands BEFORE Strikes.Step so active action phases bound lowering & work identically in short and long steps.
        HeldStep heldStep = Hands.Step(seconds, PlayerDoing);
        if (heldStep.Right.Swapped) Swaps++;
        if (heldStep.Left.Swapped) Swaps++;
        if (heldStep.Right.Interrupted && ReloadElapsed > 0f && !RifleLoaded) ReloadPaused = true;

        // 2. Advance two-stage rifle reload strictly by WorkAvailable (exact single spend at ReloadSpendAt).
        if (heldStep.Right.WorkAvailable > 0f && !RifleLoaded && Hands.ShownOf(RustyWorlds.Actors.Hands.Right) == Rifle)
        {
            float before = ReloadElapsed;
            ReloadElapsed = MathF.Min(ReloadDuration, ReloadElapsed + heldStep.Right.WorkAvailable);
            if (!ReloadSpent && before < ReloadSpendAt && ReloadElapsed >= ReloadSpendAt)
            {
                if (ReserveRounds > 0)
                {
                    ReserveRounds--;
                    TotalSpends++;
                    ReloadSpent = true;
                }
                else
                {
                    PauseReload();
                }
            }
            if (ReloadElapsed >= ReloadDuration && ReloadSpent)
            {
                RifleLoaded = true;
                ReloadElapsed = 0f;
                ReloadPaused = false;
                ReloadSpent = false;
                Hands.EndWork(RustyWorlds.Actors.Hands.Right);
            }
        }

        // 3. Step guard, then real Strikes (tracking step bounds so contact/release timestamps use the real combat timeline).
        stepStart = (float)Now;
        stepSeconds = seconds;
        GuardHands guardHands = PlayerDoing.IsFree(RustyWorlds.Actors.Hands.Right) ? GuardHands.Free : GuardHands.Taken;
        PlayerDoing.Guards(seconds, new GuardNow { Values = guardValues, Breath = 100, Hands = guardHands });
        Strikes.Step(seconds);
        Now += seconds;
        stepSeconds = 0f;
    }

    internal HoldingSave Save() => new(
        ledger.Read(),
        PlayerDoing.State,
        TargetDoing.State,
        playerGuard.State,
        Strikes.Save(),
        Hands.State,
        RifleLoaded,
        ReserveRounds,
        ReloadElapsed,
        ReloadPaused,
        ReloadSpent,
        TotalSpends,
        TotalHits,
        LastContactAt,
        Swaps,
        guardHeld,
        Now);

    // IActorMaker / IRosterRules / IHarmRules / IStrikeRules
    public void Make(ActorId who, Actor actor, ActorOrigin origin, HoldingKept? kept, string? notes)
    {
        actor.Add(new Body(Person));
        actor.Add(new Side(origin.Name == "player" ? "player" : "target"));
        actor.Add(new Doing());
        StatsComponent stats = new();
        Stat max = new(1000);
        stats.AddStat(MaxHealth, max);
        Track hp = new(max);
        if (kept?.Health is double h) hp.SetCurrent(h);
        stats.AddTrack(HealthTrack, hp);
        actor.Add(stats);
    }

    public HoldingKept? Read(ActorId who, Actor actor, ActorOrigin origin)
    {
        Track hp = actor.Get<StatsComponent>().GetTrack(HealthTrack);
        return hp.Current < hp.MaximumValue ? new(hp.Current) : null;
    }

    public Ground GroundAt(in Spot spot) => Ground.Ready;
    public Vector3 SceneOffset(string place) => Vector3.Zero;
    public bool Together(string place, string other) => place == other;
    public Spot Innermost(in Spot at) => at;
    public bool Within(string place, string around) => place == around;
    public Spot? Directed(ActorId who, string director, double moment) => null;
    public Spot? Room(ActorId who, in Spot near, BodySize body) => near;
    public void CatchUp(ActorId who, Actor actor, in Lapse lapse) { }

    public TrackId Health => HealthTrack;
    public bool Protects(ActorId who, ActorOrigin origin) => true;
    public Fate WithoutHealth(ActorId who, Actor actor, Fate was, in Blow blow) => Fate.Down;
    public void FateChanged(in FateChange change, Actor actor) { }

    public Attack? AttackOf(ActorId who, Actor actor, string deed, out string? refusal)
    {
        refusal = null;
        return AllAttacks.TryGetValue(deed, out Attack? attack) ? attack : null;
    }

    public bool Spares(ActorId by, ActorId met) => by == met;

    public bool LetsGo(ActorId who, Actor actor, Attack attack)
    {
        if (who == Player)
        {
            float releaseAt = RealMomentOf(attack);
            contacts.Add((attack.Name, releaseAt));
            LastContactAt = releaseAt;
        }
        return true;
    }

    public Blow? BlowOf(ActorId who, Attack attack, ActorId met, out string? why)
    {
        why = null;
        TotalHits++;
        if (attack.Speed <= 0f)
        {
            float contactAt = RealMomentOf(attack);
            contacts.Add((attack.Name, contactAt));
            LastContactAt = contactAt;
        }
        return new(12, attack.Name, who);
    }

    private float RealMomentOf(Attack attack)
    {
        float overshoot = MathF.Max(0f, PlayerDoing.Of(attack.Hands).Into - attack.WindUp);
        return MathF.Max(stepStart, stepStart + stepSeconds - overshoot);
    }
}
