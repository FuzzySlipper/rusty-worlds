using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Ring;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Motion;
using RustyWorlds.Playing;
using RustyWorlds.Presentation;
using RustyWorlds.Walking;

namespace Crossroads.Village;

/// <summary>
/// Read-only third-person combat presentation for <see cref="VillageScene"/> (including <c>raid</c>, <c>village-mortal</c>,
/// and <c>robber</c>): real hand-attached forged steel swords &amp; weapons via <see cref="HeldProp"/>,
/// <see cref="CombatTiming"/>-synced combo swings, <see cref="MotionSequence"/> hit-connect reactions
/// (<c>Flinch</c> / <c>Stagger</c>), and live <see cref="HumanoidRagdoll"/> physics with grounded weapon drops on lethal blows.
/// Never modifies <see cref="Village"/> simulation state, timing, or saves, and allocates 0 bytes/frame in steady state.
/// </summary>
internal sealed class VillageCombat : IDisposable
{
    private const ulong FirstWeapon = 200_000;
    private const ulong FirstDroppedWeapon = 400_000;
    private const float DroppedClearance = 0.025f;
    private const int MaxPendingRagdollFrames = 2;

    private static readonly HumanoidRagdollTuning RagdollTuning = new(
        CollisionGroups: 1u,
        CollisionMask: uint.MaxValue,
        Friction: 0.75f,
        Restitution: 0.04f,
        LinearDamping: 0.35f,
        AngularDamping: 0.85f,
        Blend: 1f);

    private static readonly Move[] SwordCombo = [Move.StrikesRight, Move.StrikesAbove, Move.Stabs];
    private static readonly ClipStep[] BaseStanceChain = [new("Ready", 1f, Rate: 1f, CrossfadeSeconds: 0.1f, Loop: true)];
    private static readonly ClipStep[] FallbackFlinchChain = [new("Flinch", 0.35f, Rate: 1f, CrossfadeSeconds: 0.05f)];
    private static readonly ClipStep[] FallbackStaggerChain = [new("Stagger", 0.60f, Rate: 1f, CrossfadeSeconds: 0.06f)];
    private static readonly ClipStep[] FallbackStaggerLeftChain = [new("Stagger-Left", 0.55f, Rate: 1f, CrossfadeSeconds: 0.05f)];
    private static readonly ClipStep[] FallbackStaggerRightChain = [new("Stagger-Right", 0.55f, Rate: 1f, CrossfadeSeconds: 0.05f)];

    private readonly IEngineContext engine;
    private readonly BoxWorld world;
    private readonly Bodies bodies;
    private readonly Village village;

    private readonly Dictionary<ulong, FighterState> fighters = [];
    private readonly List<FighterState> fighterList = [];
    private readonly List<FighterState> activeRagdolls = [];
    private readonly List<FighterState> droppedWeapons = [];
    private readonly Dictionary<string, ActorId> actorByName = new(StringComparer.Ordinal);
    private readonly Dictionary<RenderResource, HumanoidRagdollRig?> ragdollRigs = [];
    private readonly Dictionary<RenderResource, ReactionChains> reactionChainsByMesh = [];

    private DynamicsWorld? dynamicsWorld;
    private RenderResource? swordMesh;
    private Appearance? swordAppearance;
    private bool hasAwakeRagdoll;
    private long lastHappened;
    private double lastPlayed;
    private bool disposed;

    internal VillageCombat(IEngineContext engine, BoxWorld world, Bodies bodies, Village village)
    {
        (this.engine, this.world, this.bodies, this.village) = (engine, world, bodies, village);
        lastHappened = village.Happened;
        lastPlayed = village.Hours.Clock.Played;
    }

    internal int ActiveRagdollCount => activeRagdolls.Count;
    internal int RestingRagdollCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < activeRagdolls.Count; i++)
                if (activeRagdolls[i].Ragdoll is { IsResting: true }) count++;
            return count;
        }
    }
    internal bool IsDynamicsStepping => hasAwakeRagdoll && activeRagdolls.Count > 0;
    internal int DroppedWeaponCount => droppedWeapons.Count;
    internal int TotalReactionsTriggered { get; private set; }
    internal int TotalRagdollsSpawned { get; private set; }

    /// <summary>For tests: inspects whether <paramref name="who"/> is currently playing a <see cref="MotionSequence"/> hit reaction.</summary>
    internal bool TryGetReaction(ActorId who, out string clip, out float normalizedTime)
    {
        if (fighters.TryGetValue(who.Value, out FighterState? state) && state.Sequence.IsInterrupted)
        {
            MotionFrame frame = state.Sequence.Current;
            clip = frame.Clip;
            normalizedTime = frame.NormalizedTime;
            return true;
        }
        clip = string.Empty;
        normalizedTime = 0f;
        return false;
    }

    /// <summary>For tests: returns the live <see cref="HumanoidRagdoll"/> for <paramref name="who"/>, if spawned.</summary>
    internal bool TryGetRagdoll(ActorId who, out HumanoidRagdoll ragdoll)
    {
        if (fighters.TryGetValue(who.Value, out FighterState? state) && state.Ragdoll is HumanoidRagdoll live)
        {
            ragdoll = live;
            return true;
        }
        ragdoll = null!;
        return false;
    }

    /// <summary>For tests: returns the grounded drop transform of <paramref name="who"/>'s dropped weapon, if dropped.</summary>
    internal bool TryGetDroppedWeapon(ActorId who, out Transform droppedTransform, out Weapon weapon)
    {
        if (fighters.TryGetValue(who.Value, out FighterState? state) && state.DroppedWeapon is Weapon w && state.HeldProp is { IsDropped: true } prop)
        {
            droppedTransform = prop.DroppedTransform;
            weapon = w;
            return true;
        }
        droppedTransform = default;
        weapon = null!;
        return false;
    }

    /// <summary>For tests: returns the <see cref="HeldProp"/> controller for <paramref name="who"/>, if attached or dropped.</summary>
    internal bool TryGetHeldProp(ActorId who, out HeldProp prop)
    {
        if (fighters.TryGetValue(who.Value, out FighterState? state) && state.HeldProp is HeldProp held)
        {
            prop = held;
            return true;
        }
        prop = null!;
        return false;
    }

    /// <summary>Deterministic per-actor local weapon ID so <see cref="BoxWorld.Hang"/> keeps stable joint bindings with 0 B/frame.</summary>
    internal static ulong WeaponLocalIdOf(ActorId who) => FirstWeapon + who.Value * Weapon.Most;

    /// <summary>Selects a 3-phase <see cref="Blowing"/> synced to <see cref="Doing"/> via <see cref="CombatTiming"/>.</summary>
    internal static Blowing? SelectBlow(Doing doing, Weapon? weapon)
    {
        if (doing.Now != Stance.Striking || doing.Attack is not Attack attack || weapon is null)
            return null;
        Move move = ReferenceEquals(weapon, Weapon.Sword)
            ? CombatTiming.SelectCombo<Move>(SwordCombo, doing.Count)
            : weapon.After(doing.Count);
        return new Blowing(move, (float)doing.Into, attack.WindUp, attack.Recovery);
    }

    /// <summary>
    /// Observes connecting blows (read-only from <see cref="Village.Happenings"/>), advances active
    /// <see cref="MotionSequence"/> hit reactions, and steps <see cref="DynamicsWorld"/> only while at least one
    /// ragdoll is active and awake. Allocates 0 bytes/frame in steady state.
    /// </summary>
    internal void Step()
    {
        double played = village.Hours.Clock.Played;
        float dt = (float)(played - lastPlayed);
        lastPlayed = played;
        if (!float.IsFinite(dt) || dt < 0f) dt = 0f;

        ObserveHits(played);

        if (dt <= 0f) return;

        float animDt = MathF.Min(dt, 0.1f);
        for (int i = 0; i < fighterList.Count; i++)
        {
            FighterState state = fighterList[i];
            if (state.Sequence.HasSequence)
                state.Sequence.Step(animDt);
        }

        if (hasAwakeRagdoll && activeRagdolls.Count > 0 && dynamicsWorld is not null)
        {
            float physDt = MathF.Min(dt, 1f / 30f);
            engine.Dynamics.Step(new DynamicsStepRequest(dynamicsWorld, physDt, 1, ReadOnlyMemory<DynamicsAction>.Empty));
            bool anyAwake = false;
            for (int i = 0; i < activeRagdolls.Count; i++)
            {
                HumanoidRagdoll? ragdoll = activeRagdolls[i].Ragdoll;
                if (ragdoll is null || ragdoll.IsDisposed) continue;
                ragdoll.ReadPose(engine.Dynamics);
                if (!ragdoll.IsResting) anyAwake = true;
            }
            hasAwakeRagdoll = anyAwake;
        }
    }

    /// <summary>
    /// Releases any active <see cref="HumanoidRagdoll"/> for an actor that has recovered to <see cref="Fate.Alive"/>
    /// (e.g. a <see cref="Fate.Down"/> guard or villager helped up or rested) before <see cref="Bodies.Show"/> runs,
    /// disposing the ragdoll first and resetting the underlying <see cref="AnimationInstance"/> cleanly.
    /// </summary>
    internal void EnsureStanding(ActorId who, ulong bodyId)
    {
        if (!fighters.TryGetValue(who.Value, out FighterState? state)) return;
        state.PendingRagdollFrames = 0;
        if (state.Ragdoll is null) return;

        state.Ragdoll.Dispose();
        state.Ragdoll = null;
        activeRagdolls.Remove(state);
        if (activeRagdolls.Count == 0)
            hasAwakeRagdoll = false;
        bodies.ReleaseRagdoll(bodyId);
    }

    /// <summary>Returns the current world-space ground position of a fallen ragdoll (for help-up markers), or <paramref name="fallback"/>.</summary>
    internal Vector3 FallenPositionOf(ActorId who, Vector3 fallback)
    {
        if (fighters.TryGetValue(who.Value, out FighterState? state) && state.Ragdoll is { IsDisposed: false } ragdoll)
        {
            Vector3 root = ragdoll.RootPosition;
            if (float.IsFinite(root.X) && float.IsFinite(root.Y) && float.IsFinite(root.Z))
                return new Vector3(root.X, MathF.Max(fallback.Y, root.Y), root.Z);
        }
        return fallback;
    }

    /// <summary>Applies hit-reaction overlays and attaches hand weapons via <see cref="HeldProp"/> for an alive humanoid.</summary>
    internal void ShowAlive(ActorId who, ulong bodyId, string name, Weapon? weapon, in Blowing? blow, bool inCombat = false)
    {
        FighterState state = GetOrCreate(who, name);
        state.EligibleForRagdoll = true;
        state.PendingRagdollFrames = 0;
        Standing currentStanding = village.Roster.StandingOf(who);
        state.LastYaw = currentStanding.Yaw;
        state.HasLastYaw = true;

        // If a knocked-down fighter recovered and stands again, reclaim their dropped weapon from the ground.
        if (state.InDroppedList)
        {
            state.DroppedWeapon = null;
            state.InDroppedList = false;
            droppedWeapons.Remove(state);
        }

        if (bodies.TryGetRagdollSource(bodyId, out _, out RenderResource mesh, out _, out _, out _))
        {
            state.LastMesh = mesh;
            EnsureReactionChains(bodyId, mesh);
        }

        if (state.Sequence.IsInterrupted)
        {
            MotionFrame frame = state.Sequence.Current;
            float weight = ReactionWeightOf(frame.NormalizedTime);
            Move move = frame.Clip switch
            {
                "Stagger-Left" => Move.StaggerLeft,
                "Stagger-Right" => Move.StaggerRight,
                "Stagger" => Move.Stagger,
                _ => Move.Flinch,
            };
            bodies.React(bodyId, move, in frame, weight);
        }

        if (weapon is null) return;
        state.LastWeapon = weapon;

        if (!bodies.PoseWield(bodyId, weapon, blow, inCombat)) return;
        if (weapon.Parts.Length == 0) return;
        if (!bodies.TryGetHandFrame(bodyId, right: true, out MotionBankHandFrame handFrame)) return;

        PropGrip grip = ResolveGrip(state, in handFrame);
        ulong weaponLocalId = WeaponLocalIdOf(who);

        if (ReferenceEquals(weapon, Weapon.Sword))
        {
            Appearance appearance = EnsureSwordAppearance();
            PropAttachment attachment = state.HeldProp!.BuildAttachment(
                BoxWorld.HungIdOf(weaponLocalId),
                world.IdOf(bodyId),
                appearance);
            world.Hang(weaponLocalId, bodyId, in attachment);
        }
        else
        {
            for (int i = 0; i < weapon.Parts.Length; i++)
            {
                Box part = weapon.Parts[i];
                // PropGrip maps local +Y -> Fist.Out (box +X), +Z -> Fingers (box +Y), +X -> Palm (box +Z).
                Vector3 localOffset = new(part.Centre.Z, part.Centre.X, part.Centre.Y);
                Vector3 localSize = new(part.Size.Z, part.Size.X, part.Size.Y);
                Vector3 inHand = grip.Offset + Vector3.Transform(localOffset, grip.Rotation);
                world.Hang(weaponLocalId + (ulong)i, bodyId, grip.Joint, part with { Centre = inHand, Size = localSize }, grip.Rotation);
            }
        }
    }

    /// <summary>
    /// Notes that an actor is no longer standing alive (e.g. knocked <see cref="Fate.Down"/> in self-defense) so a
    /// later death while lying does not spawn a ragdoll, and drops any weapon they were holding onto the ground beside them.
    /// </summary>
    internal void OnDowned(ActorId who, ulong bodyId, in Standing standing)
    {
        if (!fighters.TryGetValue(who.Value, out FighterState? state)) return;
        if (!state.EligibleForRagdoll) return;
        state.EligibleForRagdoll = false;
        state.Sequence.ClearInterrupt();

        if (state.LastWeapon is not Weapon weapon || weapon.Parts.Length == 0) return;
        if (bodies.TryGetRagdollSource(bodyId, out AnimationInstance instance, out _, out Transform stands, out MotionBankHandFrame handFrame, out uint handJoint))
        {
            ReadOnlySpan<JointPose> liveJoints = engine.Animation.ReadJointPose(instance).Joints.Span;
            _ = ResolveGrip(state, in handFrame);
            Transform handWorld = handJoint < (uint)liveJoints.Length
                ? liveJoints[(int)handJoint].World
                : stands with { Translation = stands.Translation + Vector3.UnitY * 1.1f };
            DropWeaponFromPose(state, weapon, in handWorld, standing.Feet.Y);
        }
        else if (bodies.TryGetHandFrame(bodyId, right: true, out MotionBankHandFrame fallbackFrame))
        {
            _ = ResolveGrip(state, in fallbackFrame);
            Vector3 right = new(MathF.Cos(standing.Yaw), 0f, MathF.Sin(standing.Yaw));
            Transform fallbackHand = new(
                standing.Feet + right * 0.35f + Facing.Forward(standing.Yaw) * 0.25f + Vector3.UnitY * 0.85f,
                Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI - standing.Yaw),
                Vector3.One);
            DropWeaponFromPose(state, weapon, in fallbackHand, standing.Feet.Y);
        }
    }

    private void DropWeaponFromPose(FighterState state, Weapon weapon, in Transform handWorld, float groundY)
    {
        state.HeldProp!.DropFromJointPose(
            in handWorld,
            groundY: groundY,
            rollRadians: MathF.PI * 0.5f,
            groundClearance: DroppedClearance);
        state.DroppedWeapon = weapon;
        state.DroppedLocalId = FirstDroppedWeapon + state.ActorId.Value * Weapon.Most;
        if (!state.InDroppedList)
        {
            state.InDroppedList = true;
            droppedWeapons.Add(state);
        }
    }

    /// <summary>
    /// Renders a live-killed (<see cref="Fate.Dead"/>) or knocked-down (<see cref="Fate.Down"/>) humanoid via
    /// <see cref="HumanoidRagdoll"/> (spawning the ragdoll + applying directional knockback impulse + dropping their
    /// weapon on the fall frame). Returns false for cold-loaded bodies, previously departed bodies, or non-humanoids so
    /// <see cref="VillageScene"/> falls back cleanly to <see cref="Move.Lie"/>.
    /// </summary>
    internal bool TryShowFallen(ActorId who, ulong bodyId, string name, in Standing standing, double now)
    {
        if (standing.Fate == Fate.Alive) return false;
        if (!fighters.TryGetValue(who.Value, out FighterState? state)) return false;

        if (state.Ragdoll is not null)
            return bodies.ShowRagdoll(bodyId);

        if (!state.EligibleForRagdoll) return false;

        bool hasSource = bodies.TryGetRagdollSource(
            bodyId,
            out AnimationInstance instance,
            out RenderResource mesh,
            out Transform stands,
            out MotionBankHandFrame handFrame,
            out uint handJoint);

        // Engine requires the AnimationInstance to have an evaluated pose from a prior engine tick before CreateRagdoll.
        // If an actor crossed an LOD boundary on the previous frame, allow a brief 2-frame grace window so the fresh
        // AnimationInstance ticks once instead of silently snapping to Move.Lie.
        ReadOnlySpan<JointPose> liveJoints = hasSource
            ? engine.Animation.ReadJointPose(instance).Joints.Span
            : ReadOnlySpan<JointPose>.Empty;

        if (!hasSource || liveJoints.Length == 0)
        {
            if (state.PendingRagdollFrames < MaxPendingRagdollFrames)
            {
                state.PendingRagdollFrames++;
                if (hasSource)
                    return bodies.ShowRagdoll(bodyId);
                return bodies.Show(bodyId, name, Move.Ready, standing.Feet, standing.Yaw, now);
            }
            state.EligibleForRagdoll = false;
            return false;
        }

        // Consume live-fall eligibility now so collapse triggers at most once and never replays on return or after Move.Lie.
        state.EligibleForRagdoll = false;
        state.PendingRagdollFrames = 0;

        HumanoidRagdollRig? rig = ResolveRagdollRig(mesh);
        if (rig is null) return false;

        // Drop held weapon from the live hand_r joint pose right before detaching into ragdoll physics.
        if (state.LastWeapon is Weapon weapon && weapon.Parts.Length > 0)
        {
            _ = ResolveGrip(state, in handFrame);
            Transform handWorld = handJoint < (uint)liveJoints.Length
                ? liveJoints[(int)handJoint].World
                : stands with { Translation = stands.Translation + Vector3.UnitY * 1.1f };
            DropWeaponFromPose(state, weapon, in handWorld, standing.Feet.Y);
        }

        DynamicsWorld dynWorld = EnsureDynamicsWorld();
        HumanoidRagdoll ragdoll = HumanoidRagdoll.Spawn(
            engine.Dynamics,
            dynWorld,
            instance,
            rig,
            RagdollTuning);

        Vector3 dir = state.LastHit.Direction.LengthSquared() > 1e-6f
            ? state.LastHit.Direction
            : -Facing.Forward(standing.Yaw);
        bool lethal = standing.Fate == Fate.Dead;
        float horizontal = state.LastHit.Heavy
            ? (lethal ? 155f : 135f)
            : (lethal ? 120f : 105f);
        float lift = state.LastHit.Heavy
            ? (lethal ? 26f : 20f)
            : (lethal ? 18f : 14f);
        float spinSign = state.LastHit.Side != 0
            ? state.LastHit.Side
            : ((who.Value & 1UL) == 0UL ? 1f : -1f);
        Vector3 impulse = dir * horizontal + Vector3.UnitY * lift;
        Vector3 torque = Vector3.Cross(Vector3.UnitY, dir) * 10f + Vector3.UnitY * (7f * spinSign);
        ragdoll.ApplyHitImpulse(engine.Dynamics, RagdollRegion.Chest, impulse, torque);

        state.Ragdoll = ragdoll;
        state.Sequence.ClearInterrupt();
        activeRagdolls.Add(state);
        hasAwakeRagdoll = true;
        TotalRagdollsSpawned++;
        return bodies.ShowRagdoll(bodyId);
    }

    /// <summary>Backwards-compatible alias for <see cref="TryShowFallen"/> used by existing tests.</summary>
    internal bool TryShowDead(ActorId who, ulong bodyId, string name, in Standing standing) =>
        standing.Fate == Fate.Dead && TryShowFallen(who, bodyId, name, in standing, village.Hours.Clock.Played);

    /// <summary>Draws all dropped weapons resting on the village ground with 0 bytes/frame allocated.</summary>
    internal void DrawDroppedWeapons()
    {
        for (int i = 0; i < droppedWeapons.Count; i++)
        {
            FighterState state = droppedWeapons[i];
            if (state.DroppedWeapon is not Weapon weapon || state.HeldProp is not { IsDropped: true } prop) continue;

            if (ReferenceEquals(weapon, Weapon.Sword))
            {
                Appearance appearance = EnsureSwordAppearance();
                AppearanceFact fact = prop.BuildDroppedFact(BoxWorld.HungIdOf(state.DroppedLocalId), appearance);
                world.Draw(in fact);
            }
            else
            {
                Transform drop = prop.DroppedTransform;
                for (int p = 0; p < weapon.Parts.Length; p++)
                {
                    Box part = weapon.Parts[p];
                    Vector3 localOffset = new(part.Centre.Z, part.Centre.X, part.Centre.Y);
                    Vector3 localSize = new(part.Size.Z, part.Size.X, part.Size.Y);
                    Vector3 worldCenter = drop.Translation + Vector3.Transform(localOffset, drop.Rotation);
                    world.Draw(state.DroppedLocalId + (ulong)p, part with { Centre = worldCenter, Size = localSize }, drop.Rotation);
                }
            }
        }
    }

    /// <summary>
    /// Disposes ragdolls and clears live-death eligibility for any actors that left the scene or went out of sight
    /// before <see cref="BoxWorld.Publish"/> releases their bodies, so returning to a retained corpse never respawns a ragdoll.
    /// </summary>
    internal void PruneRemoved()
    {
        for (int i = activeRagdolls.Count - 1; i >= 0; i--)
        {
            FighterState entry = activeRagdolls[i];
            if (!HasDeparted(entry.ActorId)) continue;
            entry.Ragdoll?.Dispose();
            entry.Ragdoll = null;
            entry.EligibleForRagdoll = false;
            activeRagdolls.RemoveAt(i);
        }

        if (activeRagdolls.Count == 0)
            hasAwakeRagdoll = false;

        for (int i = 0; i < fighterList.Count; i++)
        {
            FighterState entry = fighterList[i];
            if (entry.EligibleForRagdoll && HasDeparted(entry.ActorId))
                entry.EligibleForRagdoll = false;
        }
    }

    private bool HasDeparted(ActorId who) =>
        village.Roster.PresenceOf(who) == Presence.Away
        || !village.Roster.TryGet(who, out Rusty.Engine.Entities.Actor? actor)
        || actor.Has<OutOfSight>();

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;

        for (int i = 0; i < activeRagdolls.Count; i++)
        {
            activeRagdolls[i].Ragdoll?.Dispose();
            activeRagdolls[i].Ragdoll = null;
        }
        activeRagdolls.Clear();
        droppedWeapons.Clear();
        fighters.Clear();
        fighterList.Clear();
        actorByName.Clear();
        ragdollRigs.Clear();
        reactionChainsByMesh.Clear();

        dynamicsWorld?.Dispose();
        dynamicsWorld = null;

        swordAppearance?.Dispose();
        swordAppearance = null;
        swordMesh?.Dispose();
        swordMesh = null;
    }

    private void ObserveHits(double played)
    {
        long currentHappened = village.Happened;
        if (currentHappened <= lastHappened) return;

        IReadOnlyList<Happening> list = village.Happenings;
        for (int i = 0; i < list.Count; i++)
        {
            Happening h = list[i];
            if (h.Number <= lastHappened) continue;
            if (!string.Equals(h.What, "hit", StringComparison.Ordinal) || h.Who is null) continue;
            if (!TryResolveActor(h.Who, out ActorId victim) || victim == village.Player) continue;
            if (village.Roster.PresenceOf(victim) == Presence.Away) continue;

            Standing victimStanding = village.Roster.StandingOf(victim);
            Vector3 direction = -Facing.Forward(victimStanding.Yaw);
            int swingBias = 0;
            if (h.By is string attackerName && TryResolveActor(attackerName, out ActorId attacker) && village.Roster.PresenceOf(attacker) != Presence.Away)
            {
                Vector3 delta = (victimStanding.Feet - village.Roster.StandingOf(attacker).Feet) with { Y = 0f };
                if (delta.LengthSquared() > 1e-6f)
                    direction = Vector3.Normalize(delta);
                if (village.Roster.TryGet(attacker, out Rusty.Engine.Entities.Actor? attackerActor)
                    && attackerActor.TryGet(out Doing? attackerDoing)
                    && attackerDoing.Attack is not null)
                {
                    // A right-handed side cut sweeps across from the victim's left, knocking them right.
                    if (SelectBlow(attackerDoing, WeaponOfAttack(attackerDoing.Attack.Name)) is { Move: Move.StrikesRight })
                        swingBias = 1;
                }
            }

            FighterState state = GetOrCreate(victim, h.Who);
            // Use pre-hit facing yaw if available so a same-step Mind turn toward the attacker doesn't erase side-hit directionality.
            float facingYaw = state.HasLastYaw ? state.LastYaw : victimStanding.Yaw;
            Vector3 victimRight = new(MathF.Cos(facingYaw), 0f, MathF.Sin(facingYaw));
            float sideDot = Vector3.Dot(direction, victimRight);
            int side = sideDot > 0.30f ? 1 : sideDot < -0.30f ? -1 : swingBias;

            double share = h.Much ?? 0.25d;
            bool heavy = h.With is "heavy sword" or "hammer" or "cudgel" || share >= 0.28d;

            state.LastHit = new HitImpact(direction, heavy, share, played, side);

            if (victimStanding.Fate == Fate.Alive)
            {
                ClipStep[] reaction = SelectReactionChain(state.LastMesh, heavy, side);
                state.Sequence.Interrupt(reaction, resumeBase: true);
                TotalReactionsTriggered++;
            }
        }

        lastHappened = currentHappened;
    }

    private bool TryResolveActor(string name, out ActorId id)
    {
        if (actorByName.TryGetValue(name, out id)) return true;
        if (village.Called(name) is ActorId found)
        {
            actorByName[name] = found;
            id = found;
            return true;
        }
        id = default;
        return false;
    }

    private FighterState GetOrCreate(ActorId who, string name)
    {
        if (!fighters.TryGetValue(who.Value, out FighterState? state))
        {
            state = new FighterState(who);
            state.Sequence.Start(BaseStanceChain, loopChain: true);
            fighters.Add(who.Value, state);
            fighterList.Add(state);
            actorByName[name] = who;
        }
        return state;
    }

    private PropGrip ResolveGrip(FighterState state, in MotionBankHandFrame handFrame)
    {
        if (state.HasGrip && state.GripFrame.Equals(handFrame))
        {
            if (state.HeldProp!.IsDropped)
                state.HeldProp.Pickup(state.CachedGrip);
            return state.CachedGrip;
        }

        PropGrip grip = PropGrip.FromHandFrame(handFrame, Fist.Middle, Fist.Out, Vector3.UnitY, scale: 1f);
        state.GripFrame = handFrame;
        state.CachedGrip = grip;
        state.HasGrip = true;
        if (state.HeldProp is null)
            state.HeldProp = new HeldProp(grip);
        else
            state.HeldProp.Pickup(grip);
        return grip;
    }

    private void EnsureReactionChains(ulong bodyId, RenderResource mesh)
    {
        if (reactionChainsByMesh.ContainsKey(mesh)) return;
        float flinchDuration = bodies.DurationOf(bodyId, Move.Flinch);
        float staggerDuration = bodies.DurationOf(bodyId, Move.Stagger);
        float staggerLeftDuration = bodies.DurationOf(bodyId, Move.StaggerLeft);
        float staggerRightDuration = bodies.DurationOf(bodyId, Move.StaggerRight);
        ClipStep[] flinch = flinchDuration > 0f
            ? [new ClipStep("Flinch", flinchDuration, Rate: 1f, CrossfadeSeconds: 0.05f)]
            : FallbackFlinchChain;
        ClipStep[] stagger = staggerDuration > 0f
            ? [new ClipStep("Stagger", staggerDuration, Rate: 1f, CrossfadeSeconds: 0.06f)]
            : FallbackStaggerChain;
        ClipStep[] staggerLeft = staggerLeftDuration > 0f
            ? [new ClipStep("Stagger-Left", staggerLeftDuration, Rate: 1f, CrossfadeSeconds: 0.05f)]
            : FallbackStaggerLeftChain;
        ClipStep[] staggerRight = staggerRightDuration > 0f
            ? [new ClipStep("Stagger-Right", staggerRightDuration, Rate: 1f, CrossfadeSeconds: 0.05f)]
            : FallbackStaggerRightChain;
        reactionChainsByMesh.Add(mesh, new ReactionChains(flinch, stagger, staggerLeft, staggerRight));
    }

    private ClipStep[] SelectReactionChain(RenderResource? mesh, bool heavy, int side)
    {
        if (mesh is not null && reactionChainsByMesh.TryGetValue(mesh, out ReactionChains chains))
            return side < 0 ? chains.StaggerLeft : side > 0 ? chains.StaggerRight : heavy ? chains.Stagger : chains.Flinch;
        return side < 0 ? FallbackStaggerLeftChain : side > 0 ? FallbackStaggerRightChain : heavy ? FallbackStaggerChain : FallbackFlinchChain;
    }

    private static Weapon? WeaponOfAttack(string? name) => name switch
    {
        "sword" or "heavy sword" => Weapon.Sword,
        "cudgel" => Weapon.Cudgel,
        "knife" => Weapon.Knife,
        "hammer" => Weapon.Hammer,
        "fists" => Weapon.Fists,
        _ => null,
    };

    private HumanoidRagdollRig? ResolveRagdollRig(RenderResource mesh)
    {
        if (ragdollRigs.TryGetValue(mesh, out HumanoidRagdollRig? cached))
            return cached;
        ReadOnlySpan<AnimationJointInfo> joints = engine.Animation.ReadJoints(mesh).Span;
        HumanoidRagdollRig.TryResolve(joints, out HumanoidRagdollRig? resolved, scale: 1f);
        ragdollRigs.Add(mesh, resolved);
        return resolved;
    }

    private DynamicsWorld EnsureDynamicsWorld()
    {
        if (dynamicsWorld is not null) return dynamicsWorld;
        dynamicsWorld = engine.Dynamics.CreateWorld(new DynamicsWorldConfig(new Vector3(0f, -9.81f, 0f)));
        engine.Dynamics.BindWorldCollision(new DynamicsWorldCollisionBindingRequest(dynamicsWorld, world.Session));
        return dynamicsWorld;
    }

    private Appearance EnsureSwordAppearance()
    {
        if (swordAppearance is not null) return swordAppearance;
        using ContentReference swordRef = engine.Content.OpenReference(new(FirstPersonHand.SwordContentPath));
        swordMesh = engine.Animation.OpenAnimatedMeshFromContent(new(swordRef));
        swordAppearance = engine.Animation.CreateAnimatedMeshAppearance(new(swordMesh));
        return swordAppearance;
    }

    private static float ReactionWeightOf(float normalizedTime)
    {
        float t = Math.Clamp(normalizedTime, 0f, 1f);
        float fadeIn = Math.Clamp((t + 0.04f) / 0.14f, 0f, 1f);
        float fadeOut = Math.Clamp((1f - t) / 0.28f, 0f, 1f);
        float m = MathF.Min(fadeIn, fadeOut);
        return m * m * (3f - 2f * m);
    }

    private readonly record struct ReactionChains(ClipStep[] Flinch, ClipStep[] Stagger, ClipStep[] StaggerLeft, ClipStep[] StaggerRight);
    private readonly record struct HitImpact(Vector3 Direction, bool Heavy, double Share, double Played, int Side);

    private sealed class FighterState(ActorId actorId)
    {
        internal ActorId ActorId => actorId;
        internal MotionSequence Sequence { get; } = new();
        internal bool EligibleForRagdoll;
        internal int PendingRagdollFrames;
        internal bool HasLastYaw;
        internal float LastYaw;
        internal RenderResource? LastMesh;
        internal Weapon? LastWeapon;
        internal bool HasGrip;
        internal MotionBankHandFrame GripFrame;
        internal PropGrip CachedGrip;
        internal HeldProp? HeldProp;
        internal HitImpact LastHit;
        internal HumanoidRagdoll? Ragdoll;
        internal Weapon? DroppedWeapon;
        internal ulong DroppedLocalId;
        internal bool InDroppedList;
    }
}
