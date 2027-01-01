using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine;
using RustyWorlds.Presentation;

namespace Crossroads.FieldOfWar;

internal enum ShadowsMode : byte { Near50m, All, Off }

internal enum WeaponStance : byte
{
    MusketShoulder,
    MusketLoad,
    MusketAim,
    MusketFireRecoil,
    MusketMelee,
    MusketWaver,
    SwordStand,
    SwordCombat,
    RammerHold,
    FlagStand,
}

/// <summary>
/// One recorded visibility or tier transition (lead's Addition #3), used to count visible pop-in and photograph the worst 3.
/// </summary>
internal readonly record struct PopEvent(
    double Time,
    int SoldierIndex,
    BattleSide Side,
    BattleRole Role,
    string Kind,
    string Detail,
    float Distance,
    float Transmittance,
    int BodyBlockers,
    bool InFrustum,
    float ApproxHeightPx,
    bool VisiblePop,
    Vector3 Position);

/// <summary>
/// Decides for every soldier whether it is drawn, which tier (Near parahuman / Mid merged / Far static) it uses,
/// whether it casts shadows, how its weapon is attached to <c>hand_r</c> via <see cref="HeldProp"/> +
/// <see cref="MeshJointAttachment"/> (and dropped cleanly on <see cref="SoldierAct.Fall"/>), and drives chained
/// volley &amp; melee combat animations via zero-allocation <see cref="MotionSequence"/>.
/// Implements the docs/battles.md importance order + melee body-occlusion + batched PowderSmoke.ReadAlong culling + pop-in counter.
/// </summary>
internal sealed class BattleRenderer : IDisposable
{
    private const float NearPromote = 36f, NearDemote = 42f;
    private const float MidPromote = 185f, MidDemote = 205f;
    private const float ShadowCutoff = 50f;
    private const float SmokeHideBelow = 0.02f, SmokeShowAbove = 0.04f;
    private const float SmokeQueryInterval = 0.20f; // 5 Hz batched ReadAlong
    // Never body-cull anyone within 40 m (prevents close-up pops); beyond 40 m use hysteresis (hide >= 4, show <= 2).
    private const float BodyOcclusionMinDist = 40f;
    private const float BodyOcclusionMaxDist = 135f;
    private const int BodyHideThreshold = 4;
    private const int BodyShowThreshold = 2;
    private const int SamplesPerCompany = 5;
    private const int MaxSmokeLines = 256;

    private readonly struct WeaponGripSet
    {
        internal readonly PropGrip MusketShoulder;
        internal readonly PropGrip MusketLoad;
        internal readonly PropGrip MusketAim;
        internal readonly PropGrip MusketFireRecoil;
        internal readonly PropGrip MusketMelee;
        internal readonly PropGrip MusketWaver;
        internal readonly PropGrip SwordStand;
        internal readonly PropGrip SwordCombat;
        internal readonly PropGrip RammerHold;
        internal readonly PropGrip FlagStand;

        internal WeaponGripSet(SoldierLooks looks, SoldierLooks.SkinnedAsset asset)
        {
            MotionBankHandFrame hand = asset.RightHandFrame;
            // Anatomical closed-fist center (thumbSide, fingers, palm) matching Fist.AnatomicalMiddle.
            Vector3 fist = new(0.005f, 0.085f, 0.030f);

            // Sample exact model-space hand poses in the real clips so every stance aligns accurately in soldier
            // model space (+Z forward, +Y up, -X right) while remaining 100% rig-agnostic through MotionBankHandFrame.
            (Transform standHandR, _) = looks.SampleHandsInClip(asset, "Standing-Idle", 0.0f);
            (Transform loadHandR, _) = looks.SampleHandsInClip(asset, "Load", 0.15f);
            (Transform aimHandR, Transform aimHandL) = looks.SampleHandsInClip(asset, "Aim", 0.50f);
            (Transform flinchHandR, _) = looks.SampleHandsInClip(asset, "Flinch", 0.35f);
            (Transform staggerHandR, _) = looks.SampleHandsInClip(asset, "Stagger", 0.35f);
            (Transform readyHandR, _) = looks.SampleHandsInClip(asset, "Ready", 0.50f);

            static PropGrip AlignInModel(
                in MotionBankHandFrame handFrame,
                in Transform clipHandR,
                Vector3 gripOrigin,
                Vector3 desiredShaftModel,
                Vector3 desiredTopModel)
            {
                Quaternion invHand = Quaternion.Inverse(Quaternion.Normalize(clipHandR.Rotation));
                Vector3 anatShaft = handFrame.FromBoneLocal(Vector3.Transform(Vector3.Normalize(desiredShaftModel), invHand));
                Vector3 anatTop = handFrame.FromBoneLocal(Vector3.Transform(Vector3.Normalize(desiredTopModel), invHand));
                return PropGrip.FromHandFrame(handFrame, gripOrigin, anatShaft, anatTop);
            }

            // Musket Shoulder Arms (Stand / March): upright at right shoulder, bayonet skyward.
            MusketShoulder = AlignInModel(
                hand, standHandR, fist,
                desiredShaftModel: new Vector3(0.04f, 0.99f, 0.08f),
                desiredTopModel: new Vector3(0f, -0.08f, 0.99f));

            // Musket Load: held cleanly upright in front of the soldier while pouring/ramming.
            MusketLoad = AlignInModel(
                hand, loadHandR, new Vector3(0.01f, 0.085f, 0.035f),
                desiredShaftModel: new Vector3(0.05f, 0.96f, 0.25f),
                desiredTopModel: new Vector3(0f, -0.25f, 0.96f));

            // Musket Aim: align barrel directly along the soldier's two-handed aiming line from hand_r toward
            // extended hand_l (clamped gently forward), barrel sights dead up (+Y)!
            Vector3 twoHandAim = aimHandL.Translation - aimHandR.Translation;
            Vector3 aimShaft = twoHandAim.LengthSquared() > 0.02f
                ? Vector3.Normalize(new Vector3(twoHandAim.X * 0.45f, Math.Clamp(twoHandAim.Y, -0.06f, 0.06f), MathF.Max(0.25f, twoHandAim.Z)))
                : new Vector3(0.02f, 0.01f, 1.0f);
            MusketAim = AlignInModel(
                hand, aimHandR, fist,
                desiredShaftModel: aimShaft,
                desiredTopModel: Vector3.UnitY);

            // Musket Fire Recoil (Flinch interrupt right at volley discharge): Flinch drops R.arm lower than Aim,
            // so align directly against Flinch's hand_r pose with a crisp forward barrel + subtle ~8 deg kick!
            MusketFireRecoil = AlignInModel(
                hand, flinchHandR, fist,
                desiredShaftModel: new Vector3(0.03f, 0.14f, 0.99f),
                desiredTopModel: Vector3.UnitY);

            // Musket Melee (Ready / Thrust / Cut-Right / Cut-Above / Guard): bayonet leveled forward & slightly up
            // straight at opposing fighters (not tilted into the sky!).
            MusketMelee = AlignInModel(
                hand, readyHandR, fist,
                desiredShaftModel: new Vector3(0.10f, 0.16f, 0.98f),
                desiredTopModel: Vector3.UnitY);

            // Musket Waver (Stagger / hit reaction): slightly canted guard/stagger angle aligned to Stagger's hand_r.
            MusketWaver = AlignInModel(
                hand, staggerHandR, fist,
                desiredShaftModel: new Vector3(0.12f, 0.24f, 0.96f),
                desiredTopModel: Vector3.UnitY);

            // Officer sabre: hilt gripped cleanly in fist, blade raised smartly forward & up.
            SwordStand = AlignInModel(
                hand, standHandR, fist,
                desiredShaftModel: new Vector3(-0.08f, 0.28f, 0.95f),
                desiredTopModel: Vector3.UnitY);

            SwordCombat = AlignInModel(
                hand, readyHandR, fist,
                desiredShaftModel: new Vector3(0.04f, 0.46f, 0.88f),
                desiredTopModel: Vector3.UnitY);

            // Artillery sponge & rammer pole: angled forward toward the bronze 12-pounder barrel.
            RammerHold = AlignInModel(
                hand, loadHandR, fist,
                desiredShaftModel: new Vector3(0.06f, 0.28f, 0.95f),
                desiredTopModel: Vector3.UnitY);

            // Regimental flag: staff held dead vertical in hand_r, banner flying cleanly.
            FlagStand = AlignInModel(
                hand, standHandR, new Vector3(0.01f, 0.085f, 0.035f),
                desiredShaftModel: new Vector3(0f, 1.0f, 0.02f),
                desiredTopModel: new Vector3(0f, -0.02f, 1.0f));
        }

        internal PropGrip For(WeaponStance stance) => stance switch
        {
            WeaponStance.MusketShoulder => MusketShoulder,
            WeaponStance.MusketLoad => MusketLoad,
            WeaponStance.MusketAim => MusketAim,
            WeaponStance.MusketFireRecoil => MusketFireRecoil,
            WeaponStance.MusketMelee => MusketMelee,
            WeaponStance.MusketWaver => MusketWaver,
            WeaponStance.SwordStand => SwordStand,
            WeaponStance.SwordCombat => SwordCombat,
            WeaponStance.RammerHold => RammerHold,
            WeaponStance.FlagStand => FlagStand,
            _ => MusketShoulder,
        };
    }

    internal sealed class DrawState
    {
        internal SoldierTier Tier = SoldierTier.None;
        internal bool Shown;
        internal bool Initialized;
        internal bool OccludedByBodies;
        internal int BodyBlockers;
        internal bool InFrustum;
        internal bool LookedAt;
        internal float Distance;
        internal float Transmittance = 1f;
        internal float Priority;
        internal readonly SoldierLooks.AnimatedSlot Anim = new();
        internal readonly MotionSequence Sequence = new();
        internal MotionFrame CurrentFrame = MotionFrame.None;
        internal HeldProp? Prop;
        internal WeaponStance LastStance = (WeaponStance)255;
        internal SoldierAct LastAct = (SoldierAct)255;
        internal SoldierAct LastBaseAct = (SoldierAct)255;
        internal int LastFireCount;
        internal int LastHitReactionCount;
        internal int LastMeleeActionToken = -1;
        internal bool SequenceInitialized;
        internal bool WeaponAttachedInEngine;
        internal ulong AttachedPropId;
        internal ulong AttachedBearerId;
        internal string? AttachedJoint;
        internal SoldierTier AttachedTier;
    }

    private static long nextSceneTag;
    private readonly ulong idBase = (ulong)Interlocked.Increment(ref nextSceneTag) << 32;
    private readonly IEngineContext engine;
    private readonly SoldierLooks skinned;
    private readonly FarFigures statics;
    private readonly List<DrawState> states = new(1300);
    private readonly List<AppearanceFact> facts = new(1600);
    private readonly List<int> activeIndices = new(1300);
    private readonly List<int> nearbyIndices = new(128);
    private readonly PowderSmokeLine[] smokeLines = new PowderSmokeLine[MaxSmokeLines];
    private readonly float[] smokeResults = new float[MaxSmokeLines];
    private readonly int[] smokeCompanyForLine = new int[MaxSmokeLines];
    private readonly List<PopEvent> worstPops = new(16);
    private readonly Comparison<int> sortByPriority;

    // Pre-allocated buffers for MeshJointAttachment publication via PublishChanges (0 allocs in steady state).
    private AppearanceFact[] weaponChangeFacts = new AppearanceFact[256];
    private MeshJointAttachment[] weaponJointAttachments = new MeshJointAttachment[256];
    private int weaponChangeCount;

    // Pre-computed anatomical PropGrip sets per soldier mesh asset.
    private readonly WeaponGripSet[,] nearGrips = new WeaponGripSet[2, 2];
    private readonly WeaponGripSet[,] mid22Grips = new WeaponGripSet[2, 2];
    private readonly WeaponGripSet[] mid125Grips = new WeaponGripSet[2];

    // Pre-allocated ClipStep[] chains shared by all soldiers (0 bytes allocated per frame).
    private readonly ClipStep[] standChain;
    private readonly ClipStep[] marchChain;
    private readonly ClipStep[] loadChain;
    private readonly ClipStep[] aimVolleyChain;
    private readonly ClipStep[] fireRecoilChain;
    private readonly ClipStep[] fallChain;
    private readonly ClipStep[] finishingFallChain;
    private readonly ClipStep[] flinchReactionChain;
    private readonly ClipStep[] staggerReactionChain;
    private readonly ClipStep[] staggerLeftReactionChain;
    private readonly ClipStep[] staggerRightReactionChain;
    private readonly ClipStep[] readyChain;
    private readonly ClipStep[] guardChain;
    private readonly ClipStep[][] meleeAttackChains;
    private readonly float fallClipDuration;
    private readonly float loadClipDuration;

    // Static props: terrain, 12-pounder gun, camp tents & campfires.
    private const ulong TerrainObjectId = 1;
    private const ulong CannonObjectId = 2;
    private const ulong CampPropBaseId = 2_000;
    private ulong ObjId(ulong local) => idBase + local;
    private readonly List<(ulong Id, Appearance Look, Transform Pose, bool CastsShadow)> campProps = [];

    private double lastSmokeQuery = -10.0;
    private double lastPublishTime;
    private bool hasLastPublishTime;
    private double suppressPopUntil = 0.6;
    private bool firstPublishDone;
    private bool suppressNextPublish;
    private Vector3 lastEye;
    private bool hasLastEye;

    internal BattleRenderer(IEngineContext engine, SoldierLooks skinned, FarFigures statics)
    {
        (this.engine, this.skinned, this.statics) = (engine, skinned, statics);
        sortByPriority = (a, b) => states[b].Priority.CompareTo(states[a].Priority);
        BuildCampProps();

        for (int s = 0; s < 2; s++)
        {
            BattleSide side = (BattleSide)s;
            for (int v = 0; v < 2; v++)
            {
                nearGrips[s, v] = new WeaponGripSet(skinned, skinned.AssetOf(side, SoldierTier.Near, RigMode.Pruned22, v));
                mid22Grips[s, v] = new WeaponGripSet(skinned, skinned.AssetOf(side, SoldierTier.Mid, RigMode.Pruned22, v));
            }
            mid125Grips[s] = new WeaponGripSet(skinned, skinned.AssetOf(side, SoldierTier.Mid, RigMode.Full125, 0));
        }

        SoldierLooks.SkinnedAsset refAsset = skinned.ReferenceAsset;
        float standDur = refAsset.ClipDuration("Standing-Idle", 8.0f);
        float walkDur = refAsset.ClipDuration("Walk", 1.067f);
        loadClipDuration = refAsset.ClipDuration("Load", 4.0f);
        float aimDur = refAsset.ClipDuration("Aim", 3.0f);
        fallClipDuration = refAsset.ClipDuration("Fall", 3.0f);
        float lieDur = refAsset.ClipDuration("Lie", 5.0f);
        float flinchDur = refAsset.ClipDuration("Flinch", 1.0f);
        float staggerDur = refAsset.ClipDuration("Stagger", 1.0f);
        float staggerLeftDur = refAsset.ClipDuration("Stagger-Left", 1.0f);
        float staggerRightDur = refAsset.ClipDuration("Stagger-Right", 1.0f);
        float readyDur = refAsset.ClipDuration("Ready", 2.4f);
        float guardDur = refAsset.ClipDuration("Guard", 2.0f);
        float thrustDur = refAsset.ClipDuration("Thrust", 3.0f);
        float cutRightDur = refAsset.ClipDuration("Cut-Right", 3.0f);
        float cutAboveDur = refAsset.ClipDuration("Cut-Above", 3.0f);

        standChain = [new ClipStep("Standing-Idle", standDur, Rate: 1.0f, CrossfadeSeconds: 0.20f, Loop: true)];
        marchChain = [new ClipStep("Walk", walkDur, Rate: 1.05f, CrossfadeSeconds: 0.16f, Loop: true)];
        loadChain = [new ClipStep("Load", loadClipDuration, Rate: 0.90f, CrossfadeSeconds: 0.18f, Loop: true)];
        // Aim clip is 3 equal thirds: [0..1/3] raise (0..1.92 s at 0.52x), [1/3..2/3] dead-level hold (1.92..3.85 s).
        // All automatic volley shots fire 2.60..3.45 s after entering Aim, staying squarely inside the level hold until FireCount triggers Flinch!
        aimVolleyChain = [new ClipStep("Aim", aimDur, Rate: 0.52f, CrossfadeSeconds: 0.18f, Loop: false, HoldEnd: true)];
        // Short recoil impulse at the exact volley shot moment (~0.65 s), then MotionSequence resumes Load!
        fireRecoilChain = [new ClipStep("Flinch", flinchDur, Rate: 1.55f, CrossfadeSeconds: 0.06f, Loop: false, HoldEnd: false)];
        // Fall clip is 3 parts (0..1/3 fall, 1/3..2/3 lie, 2/3..1 get up): play the fall down-stroke then hold Lie!
        fallChain =
        [
            new ClipStep("Fall", fallClipDuration * 0.35f, Rate: 1.15f, CrossfadeSeconds: 0.10f, Loop: false, HoldEnd: false),
            new ClipStep("Lie", lieDur * 0.08f, Rate: 1.0f, CrossfadeSeconds: 0.18f, Loop: false, HoldEnd: true),
        ];
        // Melee finishing blow chains a staggered hit reaction directly into Fall -> Lie (HoldEnd)!
        finishingFallChain =
        [
            new ClipStep("Stagger", staggerDur * 0.65f, Rate: 1.45f, CrossfadeSeconds: 0.06f, Loop: false, HoldEnd: false),
            new ClipStep("Fall", fallClipDuration * 0.35f, Rate: 1.15f, CrossfadeSeconds: 0.10f, Loop: false, HoldEnd: false),
            new ClipStep("Lie", lieDur * 0.08f, Rate: 1.0f, CrossfadeSeconds: 0.18f, Loop: false, HoldEnd: true),
        ];

        flinchReactionChain = [new ClipStep("Flinch", flinchDur, Rate: 1.35f, CrossfadeSeconds: 0.08f, Loop: false, HoldEnd: false)];
        staggerReactionChain = [new ClipStep("Stagger", staggerDur, Rate: 1.25f, CrossfadeSeconds: 0.08f, Loop: false, HoldEnd: false)];
        staggerLeftReactionChain = [new ClipStep("Stagger-Left", staggerLeftDur, Rate: 1.25f, CrossfadeSeconds: 0.08f, Loop: false, HoldEnd: false)];
        staggerRightReactionChain = [new ClipStep("Stagger-Right", staggerRightDur, Rate: 1.25f, CrossfadeSeconds: 0.08f, Loop: false, HoldEnd: false)];

        // Coordinated pairwise melee action chains (attacks run at 1.85x => 1.62 s matching BattleCast.MeleeAttackConnectSeconds = 0.68 s).
        readyChain = [new ClipStep("Ready", readyDur, Rate: 1.05f, CrossfadeSeconds: 0.14f, Loop: true)];
        guardChain = [new ClipStep("Guard", guardDur, Rate: 1.30f, CrossfadeSeconds: 0.10f, Loop: true)];
        meleeAttackChains =
        [
            [
                new ClipStep("Thrust", thrustDur, Rate: 1.85f, CrossfadeSeconds: 0.10f),
                new ClipStep("Ready", readyDur, Rate: 1.05f, CrossfadeSeconds: 0.14f, Loop: true),
            ],
            [
                new ClipStep("Cut-Right", cutRightDur, Rate: 1.85f, CrossfadeSeconds: 0.10f),
                new ClipStep("Ready", readyDur, Rate: 1.05f, CrossfadeSeconds: 0.14f, Loop: true),
            ],
            [
                new ClipStep("Cut-Above", cutAboveDur, Rate: 1.85f, CrossfadeSeconds: 0.10f),
                new ClipStep("Ready", readyDur, Rate: 1.05f, CrossfadeSeconds: 0.14f, Loop: true),
            ],
        ];
    }

    internal ShadowsMode Shadows { get; set; } = ShadowsMode.Near50m;
    internal ReserveMode Reserves { get; set; } = ReserveMode.Static;
    internal RigMode Rig { get; set; } = RigMode.Pruned22;
    internal bool SmokeBodyCulling { get; set; } = true;
    /// <summary>0 = unlimited (draw all unculled field + reserve soldiers); > 0 caps total drawn soldiers by importance order (e.g. 60 or 100 in melee).</summary>
    internal int Budget { get; set; }
    /// <summary>When true, pauses standing still/far skinned figures as well as fallen and hidden ones.</summary>
    internal bool PauseStill { get; set; } = true;

    // Live per-frame counters for battle.stats and benchmark tables.
    internal int DrawnField { get; private set; }
    internal int DrawnReserves { get; private set; }
    internal int MarchingReliefsDrawn { get; private set; }
    internal int DrawnNear { get; private set; }
    internal int DrawnMid { get; private set; }
    internal int DrawnFar { get; private set; }
    internal int DrawnWeapons { get; private set; }
    internal int HeldWeaponsAttached { get; private set; }
    internal int DroppedWeaponsDrawn { get; private set; }
    internal int DrawnShadows { get; private set; }
    internal int CulledBySmoke { get; private set; }
    internal int CulledByBodies { get; private set; }
    internal int CulledByBehind { get; private set; }
    internal int CulledByBudget { get; private set; }
    internal int GunCrewDrawn { get; private set; }
    internal int OfficersAndFlagsDrawn { get; private set; }
    internal int MeleeDrawn { get; private set; }
    internal int ActiveSkinnedPlaying { get; private set; }
    internal int ActiveSkinnedPaused { get; private set; }
    internal int LiveAnimInstances => skinned.LiveInstances;
    internal int AnimCreatedTotal => skinned.TotalCreated;
    internal int AnimDisposedTotal => skinned.TotalDisposed;
    internal int LiveFactCount => facts.Count;

    // Inspection helpers for real-Engine tests.
    internal ReadOnlySpan<AppearanceFact> LastPublishedFacts => CollectionsMarshal.AsSpan(facts);
    internal ReadOnlySpan<MeshJointAttachment> LastPublishedJointAttachments => weaponJointAttachments.AsSpan(0, weaponChangeCount);
    internal ulong PublishedObjectIdOf(ulong localId) => ObjId(localId);

    internal string ActiveClipOf(int soldierIndex) =>
        (uint)soldierIndex < (uint)states.Count ? states[soldierIndex].CurrentFrame.Clip : "";

    internal bool IsWeaponAttachedOf(int soldierIndex) =>
        (uint)soldierIndex < (uint)states.Count && states[soldierIndex].WeaponAttachedInEngine;

    internal string? AttachedJointOf(int soldierIndex) =>
        (uint)soldierIndex < (uint)states.Count ? states[soldierIndex].AttachedJoint : null;

    internal bool IsWeaponDroppedOf(int soldierIndex) =>
        (uint)soldierIndex < (uint)states.Count && states[soldierIndex].Prop is { IsDropped: true };

    internal Transform? DroppedWeaponTransformOf(int soldierIndex) =>
        (uint)soldierIndex < (uint)states.Count && states[soldierIndex].Prop is { IsDropped: true } prop
            ? prop.DroppedTransform
            : null;

    internal SoldierTier TierOf(int soldierIndex) =>
        (uint)soldierIndex < (uint)states.Count ? states[soldierIndex].Tier : SoldierTier.None;

    /// <summary>
    /// Resolves the world-space weapon shaft (+Y) direction for an attached Near/Mid soldier by composing
    /// their published <see cref="HeldProp.CurrentGrip"/> onto the skeleton's sampled pose for the active clip.
    /// </summary>
    internal bool TryResolveAttachedWeaponWorldDirection(BattleCast.Soldier s, int soldierIndex, out Vector3 worldShaftDir)
    {
        worldShaftDir = default;
        if ((uint)soldierIndex >= (uint)states.Count) return false;
        DrawState st = states[soldierIndex];
        if (st.Prop is not { IsHeld: true } prop || !st.WeaponAttachedInEngine) return false;
        if (st.Tier is not (SoldierTier.Near or SoldierTier.Mid)) return false;

        SoldierLooks.SkinnedAsset asset = skinned.AssetOf(s.Side, st.Tier, Rig, s.Variant);
        string clip = st.CurrentFrame.HasClip ? st.CurrentFrame.Clip : "Standing-Idle";
        (Transform handModel, _) = skinned.SampleHandsInClip(asset, clip, st.CurrentFrame.NormalizedTime);
        Quaternion bodyTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI - s.Yaw);
        Transform handWorld = new(
            s.Position + Vector3.Transform(handModel.Translation * s.Scale, bodyTurn),
            Quaternion.Normalize(bodyTurn * handModel.Rotation),
            new Vector3(s.Scale));
        Transform weaponWorld = prop.CurrentGrip.PlaceInWorld(handWorld);
        worldShaftDir = Vector3.Normalize(Vector3.Transform(Vector3.UnitY, weaponWorld.Rotation));
        return true;
    }

    // Pop-in telemetry (lead's Addition #3): separates true plain-sight pops (T > 0.10) from normal smoke-edge reveals (0.04 < T <= 0.10).
    internal int TotalShowHideTransitions { get; private set; }
    internal int VisibleShowHidePops { get; private set; }
    internal int SmokeEdgeShowHide { get; private set; }
    internal int TotalTierTransitions { get; private set; }
    internal int VisibleTierPops { get; private set; }
    internal IReadOnlyList<PopEvent> WorstPops => worstPops;

    internal void ResetPopTracking(double now, double graceSeconds = 0.6, bool forceResetDeadline = false)
    {
        TotalShowHideTransitions = 0;
        VisibleShowHidePops = 0;
        SmokeEdgeShowHide = 0;
        TotalTierTransitions = 0;
        VisibleTierPops = 0;
        worstPops.Clear();
        // Reset deadline whenever a new timeline starts (e.g. SetFieldCount resets cast.Time to 0) or caller explicitly resets stats.
        if (forceResetDeadline || suppressPopUntil > now + 5.0)
            suppressPopUntil = now + graceSeconds;
        else
            suppressPopUntil = Math.Max(suppressPopUntil, now + graceSeconds);
        if (graceSeconds > 0.0) suppressNextPublish = true;
    }

    internal void SuppressPopsBriefly(double now, double graceSeconds = 0.5)
    {
        suppressPopUntil = suppressPopUntil > now + 5.0 ? now + graceSeconds : Math.Max(suppressPopUntil, now + graceSeconds);
        suppressNextPublish = true;
    }

    internal void ClearSlots()
    {
        for (int i = 0; i < states.Count; i++) skinned.ResetSlot(states[i].Anim);
        states.Clear();
        weaponChangeCount = 0;
        lastSmokeQuery = -10.0;
        lastPublishTime = 0.0;
        hasLastPublishTime = false;
        suppressPopUntil = 0.0;
        firstPublishDone = false;
        hasLastEye = false;
        suppressNextPublish = true;
    }

    private void BuildCampProps()
    {
        ulong id = CampPropBaseId;
        foreach ((BattleSide side, Vector2 camp) in ((BattleSide, Vector2)[])[(BattleSide.Blue, FieldLand.BlueCamp), (BattleSide.Red, FieldLand.RedCamp)])
        {
            float rowDir = side == BattleSide.Blue ? 1f : -1f;
            float yaw = side == BattleSide.Blue ? 0f : MathF.PI;
            Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI - yaw);
            // 6 canvas tents behind the reserve rows + 3 campfires + 2 camp banners.
            for (int t = 0; t < 6; t++)
            {
                float x = camp.X + (t - 2.5f) * 14f;
                float z = camp.Y + rowDir * 24f;
                campProps.Add((id++, statics.Tent, new Transform(FieldLand.Point(x, z), turn, Vector3.One), false));
            }
            for (int f = 0; f < 3; f++)
            {
                float x = camp.X + (f - 1) * 26f;
                float z = camp.Y + rowDir * 17f;
                campProps.Add((id++, statics.Campfire, new Transform(FieldLand.Point(x, z), Quaternion.Identity, Vector3.One), false));
            }
            Appearance flag = side == BattleSide.Blue ? statics.BlueFlag : statics.RedFlag;
            campProps.Add((id++, flag, new Transform(FieldLand.Point(camp.X - 42f, camp.Y - rowDir * 6f), turn, new Vector3(1.25f)), false));
            campProps.Add((id++, flag, new Transform(FieldLand.Point(camp.X + 42f, camp.Y - rowDir * 6f), turn, new Vector3(1.25f)), false));
        }
    }

    internal void EnsureCapacity(int soldierCount)
    {
        while (states.Count < soldierCount) states.Add(new DrawState());
        for (int i = soldierCount; i < states.Count; i++) skinned.ResetSlot(states[i].Anim);
        if (states.Count > soldierCount) states.RemoveRange(soldierCount, states.Count - soldierCount);
    }

    /// <summary>Evaluates visibility, occlusion, priority budget, and tiers, publishes the scene snapshot, and syncs all animations.</summary>
    internal void Publish(BattleCast cast, PowderField powder, Appearance terrainLook, Vector3 eye, Vector3 forward, bool allowSmokeQuery)
    {
        IReadOnlyList<BattleCast.Soldier> soldiers = cast.Soldiers;
        IReadOnlyList<BattleCast.Company> companies = cast.Companies;
        EnsureCapacity(soldiers.Count);

        if (forward.LengthSquared() < 1e-6f) forward = -Vector3.UnitZ;
        else forward = Vector3.Normalize(forward);

        // Detect camera teleports (>5 m in one frame, e.g. battle.view) so smoke is re-queried immediately and teleport transitions aren't logged as pop-in.
        bool teleported = hasLastEye && Vector3.DistanceSquared(eye, lastEye) > 25f;
        lastEye = eye;
        hasLastEye = true;

        double rawDt = hasLastPublishTime ? cast.Time - lastPublishTime : 0.0;
        bool jumpedAhead = rawDt > 1.0;
        float stepDt = rawDt <= 0.0 ? 0f : (jumpedAhead ? 0.016f : (float)rawDt);
        lastPublishTime = cast.Time;
        hasLastPublishTime = true;

        // 1. Batched zero-alloc PowderSmoke.ReadAlong at 5 Hz across all companies (plus immediate query on first frame or camera teleport).
        if (allowSmokeQuery && (cast.Time - lastSmokeQuery >= SmokeQueryInterval || !firstPublishDone || teleported))
        {
            lastSmokeQuery = cast.Time;
            QueryCompanySmoke(cast, powder, eye);
            powder.RefreshCloudCount();
        }

        // 2. Per-soldier geometry: distance, frustum, look cone, and candidate list for body occlusion.
        nearbyIndices.Clear();
        activeIndices.Clear();
        for (int i = 0; i < soldiers.Count; i++)
        {
            BattleCast.Soldier s = soldiers[i];
            BattleCast.Company co = companies[s.CompanyId];
            DrawState st = states[i];
            if (s.IsReserve && !co.MarchingIn && Reserves == ReserveMode.Off)
            {
                st.Shown = false;
                st.Tier = SoldierTier.None;
                st.WeaponAttachedInEngine = false;
                continue;
            }

            Vector3 to = (s.Position + Vector3.UnitY * 1.15f) - eye;
            float dist = to.Length();
            st.Distance = dist;
            float dot = dist > 0.01f ? Vector3.Dot(to, forward) / dist : 1f;
            // Conservative 72° half-angle covers 16:9 horizontal frustum + margin.
            st.InFrustum = dist < 2.2f || dot > 0.30f;
            st.LookedAt = dot > 0.96f;
            st.BodyBlockers = 0;
            if (dist < BodyOcclusionMinDist || dist >= BodyOcclusionMaxDist || !st.InFrustum || s.Act == SoldierAct.Fall)
                st.OccludedByBodies = false;
            st.Transmittance = co.SmokeTransmittance;

            activeIndices.Add(i);
            if (dist < BodyOcclusionMaxDist && st.InFrustum && s.Act != SoldierAct.Fall)
                nearbyIndices.Add(i);
        }

        // 3. Distant-rank body occlusion (>= 40 m only, with hysteresis: hide at >= 4 blockers, show at <= 2).
        if (nearbyIndices.Count > BodyHideThreshold)
        {
            for (int a = 0; a < nearbyIndices.Count; a++)
            {
                int idxA = nearbyIndices[a];
                DrawState stA = states[idxA];
                if (stA.Distance < BodyOcclusionMinDist) continue; // People within 40 m are never hidden behind shoulders.
                BattleCast.Soldier sA = soldiers[idxA];
                Vector2 dirA = new(sA.Position.X - eye.X, sA.Position.Z - eye.Z);
                float lenA = dirA.Length();
                if (lenA < 0.1f) continue;
                dirA /= lenA;

                int blockers = 0;
                for (int b = 0; b < nearbyIndices.Count; b++)
                {
                    if (a == b) continue;
                    int idxB = nearbyIndices[b];
                    DrawState stB = states[idxB];
                    if (stB.Distance >= stA.Distance - 0.50f || stB.Distance < 0.5f) continue;
                    BattleCast.Soldier sB = soldiers[idxB];
                    Vector2 dirB = new(sB.Position.X - eye.X, sB.Position.Z - eye.Z);
                    float lenB = dirB.Length();
                    if (lenB < 0.1f) continue;
                    float cosAng = Vector2.Dot(dirA, dirB / lenB);
                    float halfAng = MathF.Atan2(0.39f, lenB);
                    if (cosAng > MathF.Cos(halfAng))
                    {
                        blockers++;
                        if (blockers >= BodyHideThreshold) break;
                    }
                }
                stA.BodyBlockers = blockers;
                stA.OccludedByBodies = stA.OccludedByBodies ? blockers > BodyShowThreshold : blockers >= BodyHideThreshold;
            }
        }

        // 4. Score importance (strictly following docs/battles.md + lead's melee addition) & enforce smoke/body culling + budget.
        CulledBySmoke = 0;
        CulledByBodies = 0;
        CulledByBehind = 0;
        CulledByBudget = 0;

        for (int k = 0; k < activeIndices.Count; k++)
        {
            int i = activeIndices[k];
            BattleCast.Soldier s = soldiers[i];
            DrawState st = states[i];
            BattleCast.Company co = companies[s.CompanyId];

            // Battle-critical field roles: 400 m gun crew + active field/melee/marching officers & flags (never idle camp reserve officers).
            bool battleCritical = s.Role == BattleRole.GunCrew
                || (s.Role is BattleRole.Officer or BattleRole.FlagBearer && (!s.IsReserve || co.MarchingIn));
            bool immediateThreat = st.Distance <= 18f && st.InFrustum && s.Act != SoldierAct.Fall;
            bool smokeHidden = SmokeBodyCulling && co.SmokeHidden && s.Role != BattleRole.GunCrew;
            bool bodyHidden = SmokeBodyCulling && st.OccludedByBodies && !battleCritical && !immediateThreat;
            bool behindHidden = !st.InFrustum && Budget > 0;

            if (smokeHidden)
            {
                st.Priority = -3000f - st.Distance;
            }
            else if (behindHidden)
            {
                st.Priority = -2000f - st.Distance;
            }
            else if (bodyHidden)
            {
                st.Priority = -1000f - st.Distance;
            }
            else if (immediateThreat)
            {
                // Tier 1 (docs/battles.md): whoever can harm you right now beats distant roles even on tiny contested budgets.
                st.Priority = 6000f - st.Distance * 25f;
            }
            else if (battleCritical)
            {
                // Tier 2 (docs/battles.md): battle-critical roles at any distance (400 m gun crew, front officers & flags).
                st.Priority = 5000f + (s.Role == BattleRole.GunCrew ? 300f : 0f) - st.Distance * 0.25f;
            }
            else if (st.LookedAt)
            {
                // Tier 3: whomever you look at or aim toward.
                st.Priority = 3500f - st.Distance * 1.5f;
            }
            else if (s.Act is SoldierAct.Aim or SoldierAct.March or SoldierAct.Waver or SoldierAct.Melee)
            {
                // Tier 4: whoever is visibly acting (firing, marching, wavering).
                st.Priority = 2500f - st.Distance;
            }
            else
            {
                // Tier 5: the rest (loading, standing camp reserves & camp officers, fallen).
                st.Priority = 1500f - st.Distance;
            }
        }

        if (Budget > 0 && activeIndices.Count > Budget)
        {
            activeIndices.Sort(sortByPriority);
        }

        // 5. Build AppearanceFact snapshot (terrain + cannon + camp props + soldiers + joint-attached/dropped weapons & flags).
        facts.Clear();
        weaponChangeCount = 0;
        facts.Add(new AppearanceFact(ObjId(TerrainObjectId), false, 0, new Transform(Vector3.Zero, Quaternion.Identity, Vector3.One), terrainLook, true, RenderLayer.Scene, ShadowCasting.None));
        Quaternion cannonTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI - cast.GunYaw);
        facts.Add(new AppearanceFact(ObjId(CannonObjectId), false, 0, new Transform(cast.GunPosition, cannonTurn, Vector3.One), statics.Cannon, true, RenderLayer.Scene,
            Shadows == ShadowsMode.All ? ShadowCasting.Cast : ShadowCasting.None));
        for (int p = 0; p < campProps.Count; p++)
        {
            var prop = campProps[p];
            facts.Add(new AppearanceFact(ObjId(prop.Id), false, 0, prop.Pose, prop.Look, true, RenderLayer.Scene, ShadowCasting.None));
        }

        DrawnField = 0;
        DrawnReserves = 0;
        MarchingReliefsDrawn = 0;
        DrawnNear = 0;
        DrawnMid = 0;
        DrawnFar = 0;
        DrawnWeapons = 0;
        HeldWeaponsAttached = 0;
        DroppedWeaponsDrawn = 0;
        DrawnShadows = 0;
        GunCrewDrawn = 0;
        OfficersAndFlagsDrawn = 0;
        MeleeDrawn = 0;

        int drawnSoFar = 0;
        bool trackPops = firstPublishDone && !teleported && !suppressNextPublish && cast.Time >= suppressPopUntil;
        suppressNextPublish = false;

        for (int k = 0; k < activeIndices.Count; k++)
        {
            int i = activeIndices[k];
            BattleCast.Soldier s = soldiers[i];
            DrawState st = states[i];
            BattleCast.Company co = companies[s.CompanyId];

            bool battleCritical = s.Role == BattleRole.GunCrew
                || (s.Role is BattleRole.Officer or BattleRole.FlagBearer && (!s.IsReserve || co.MarchingIn));
            bool immediateThreat = st.Distance <= 18f && st.InFrustum && s.Act != SoldierAct.Fall;
            bool smokeCulled = SmokeBodyCulling && co.SmokeHidden && s.Role != BattleRole.GunCrew;
            bool bodyCulled = SmokeBodyCulling && st.OccludedByBodies && !battleCritical && !immediateThreat;
            bool behindCulled = !st.InFrustum && Budget > 0;
            bool overBudget = Budget > 0 && drawnSoFar >= Budget;

            bool wantShow = !smokeCulled && !bodyCulled && !behindCulled && !overBudget;
            if (!wantShow)
            {
                if (smokeCulled) CulledBySmoke++;
                else if (behindCulled) CulledByBehind++;
                else if (bodyCulled) CulledByBodies++;
                else CulledByBudget++;
            }

            SoldierTier prevTier = st.Tier;
            bool prevShown = st.Shown;
            SoldierTier tier = ChooseTier(s, co, st, wantShow);

            if (trackPops && st.Initialized)
            {
                RecordTransitions(cast.Time, s, st, prevShown, wantShow, prevTier, tier);
            }

            st.Shown = wantShow;
            st.Tier = tier;
            st.Initialized = true;

            Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI - s.Yaw);
            Transform pose;
            if (s.Act == SoldierAct.Fall && tier is SoldierTier.Near or SoldierTier.Mid)
            {
                // Fall/Lie clips keep the skeleton upright in model space; tip smoothly backward onto the ground.
                float fallDown = Math.Clamp(s.ActPhase, 0f, 1f);
                float easedDown = fallDown * fallDown * (3f - 2f * fallDown);
                Quaternion layBack = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -easedDown * MathF.PI * 0.5f);
                pose = new(s.Position + Vector3.UnitY * (0.12f * s.Scale * easedDown), Quaternion.Normalize(turn * layBack), new Vector3(s.Scale));
            }
            else
            {
                pose = new(s.Position, turn, new Vector3(s.Scale));
            }

            if (wantShow)
            {
                drawnSoFar++;
                // Keep camp reserve membership strictly separate from FieldCount even when a relief company marches forward.
                if (s.IsReserve)
                {
                    DrawnReserves++;
                    if (co.MarchingIn) MarchingReliefsDrawn++;
                }
                else
                {
                    DrawnField++;
                }

                if (s.Role == BattleRole.GunCrew) GunCrewDrawn++;
                if (s.Role is BattleRole.Officer or BattleRole.FlagBearer) OfficersAndFlagsDrawn++;
                if (co.IsMelee) MeleeDrawn++;

                Appearance look;
                if (tier == SoldierTier.Far)
                {
                    DrawnFar++;
                    look = statics.Soldier(s.Side, PoseOf(s));
                    st.WeaponAttachedInEngine = false;
                }
                else
                {
                    if (tier == SoldierTier.Near) DrawnNear++;
                    else DrawnMid++;
                    look = skinned.AppearanceOf(s.Side, tier, Rig, s.Variant);
                }

                bool castsShadow = Shadows == ShadowsMode.All || (Shadows == ShadowsMode.Near50m && st.Distance <= ShadowCutoff);
                if (castsShadow) DrawnShadows++;
                ulong bearerObjId = ObjId(s.ObjectId);
                facts.Add(new AppearanceFact(bearerObjId, false, 0, pose, look, true, RenderLayer.Scene, castsShadow ? ShadowCasting.Cast : ShadowCasting.None));

                if (tier == SoldierTier.Far)
                {
                    // Far static soldiers have muskets baked in; only distant flag bearers get an upright static banner.
                    if (s.FlagObjectId != 0 && s.Act != SoldierAct.Fall)
                    {
                        Vector3 flagPos = s.Position + Vector3.Transform(new Vector3(0.35f, 0f, 0.25f), turn);
                        facts.Add(new AppearanceFact(ObjId(s.FlagObjectId), false, 0, new Transform(flagPos, turn, Vector3.One),
                            s.Side == BattleSide.Blue ? statics.BlueFlag : statics.RedFlag, true, RenderLayer.Scene, ShadowCasting.None));
                    }
                }
                else
                {
                    // Step MotionSequence BEFORE weapon grip selection so stance grips match the active clip with zero lag!
                    st.CurrentFrame = StepSoldierSequence(s, co, st, stepDt, jumpedAhead);
                    // Near and Mid soldiers hold their weapon/flag attached to hand_r via HeldProp + MeshJointAttachment,
                    // and detach/drop it onto the ground when they fall.
                    PublishSkinnedWeapon(s, co, st, tier, bearerObjId, turn, stepDt);
                }
            }
            else
            {
                st.WeaponAttachedInEngine = false;
                if (st.Anim.Instance is not null && tier is SoldierTier.Near or SoldierTier.Mid)
                {
                    st.CurrentFrame = StepSoldierSequence(s, co, st, stepDt, jumpedAhead);
                    // Keep hidden skinned instance retained with Visible=false (and Pause below) so re-showing has zero creation churn.
                    Appearance look = skinned.AppearanceOf(s.Side, st.Anim.Tier, st.Anim.Rig, st.Anim.Variant);
                    facts.Add(new AppearanceFact(ObjId(s.ObjectId), false, 0, pose, look, false, RenderLayer.Scene, ShadowCasting.None));
                }
            }
        }

        engine.Graphics.PublishSnapshot(CollectionsMarshal.AsSpan(facts));
        if (weaponChangeCount > 0)
        {
            engine.Graphics.PublishChanges(new AppearanceChangesRequest(
                weaponChangeFacts.AsMemory(0, weaponChangeCount),
                ReadOnlyMemory<ulong>.Empty,
                weaponJointAttachments.AsMemory(0, weaponChangeCount)));
        }
        firstPublishDone = true;

        // 6. Sync skinned AnimationInstances AFTER PublishSnapshot (pausing hidden/fallen/still figures).
        ActiveSkinnedPlaying = 0;
        ActiveSkinnedPaused = 0;
        for (int i = 0; i < soldiers.Count; i++)
        {
            BattleCast.Soldier s = soldiers[i];
            BattleCast.Company co = companies[s.CompanyId];
            DrawState st = states[i];
            if (s.IsReserve && !co.MarchingIn && Reserves == ReserveMode.Off)
            {
                if (st.Anim.Instance is not null) skinned.ResetSlot(st.Anim);
                continue;
            }
            if (st.Tier is not (SoldierTier.Near or SoldierTier.Mid))
            {
                if (st.Anim.Instance is not null) skinned.ResetSlot(st.Anim);
                continue;
            }

            MotionFrame frame = st.CurrentFrame;
            bool isStill = s.Act == SoldierAct.Stand && !st.Sequence.IsInterrupted;
            bool pauseStill = PauseStill && isStill && st.Distance > 30f;
            skinned.SyncAnimation(st.Anim, ObjId(s.ObjectId), s.Side, st.Tier, Rig, s.Variant, st.Shown, frame, st.Sequence.IsCompleted, pauseStill);
            if (st.Anim.Instance is not null)
            {
                if (st.Anim.Paused) ActiveSkinnedPaused++;
                else ActiveSkinnedPlaying++;
            }
        }
    }

    private SoldierTier ChooseTier(BattleCast.Soldier s, BattleCast.Company co, DrawState st, bool wantShow)
    {
        if (!wantShow) return st.Anim.Instance is not null ? st.Anim.Tier : SoldierTier.Far;

        SoldierTier cur = st.Tier;
        float nearEdge = cur == SoldierTier.Near ? NearDemote : NearPromote;

        // Camp reserves standing in rows: Static by default, or Merged when benchmarking reserves-as-skinned!
        if (s.IsReserve && !co.MarchingIn)
        {
            if (Reserves == ReserveMode.Merged) return SoldierTier.Mid;
            // If the player walks right over to the camp, promote smoothly with hysteresis as docs/battles.md requires.
            if (st.Distance <= nearEdge) return SoldierTier.Near;
            float campMidEdge = cur == SoldierTier.Far ? 72f : 84f;
            if (st.Distance <= campMidEdge) return SoldierTier.Mid;
            return SoldierTier.Far;
        }

        // Near / Mid / Far hysteresis so nobody flips back and forth across a boundary.
        if (st.Distance <= nearEdge) return SoldierTier.Near;

        float midEdge = cur == SoldierTier.Far ? MidPromote : MidDemote;
        // Looked-at company (spyglass / direct stare) stays Mid even past 200 m.
        if (st.Distance <= midEdge || (st.LookedAt && st.Distance < 280f)) return SoldierTier.Mid;
        return SoldierTier.Far;
    }

    private void QueryCompanySmoke(BattleCast cast, PowderField powder, Vector3 eye)
    {
        IReadOnlyList<BattleCast.Company> companies = cast.Companies;
        IReadOnlyList<BattleCast.Soldier> soldiers = cast.Soldiers;
        int lineCount = 0;

        for (int c = 0; c < companies.Count; c++)
        {
            BattleCast.Company co = companies[c];
            if (co.Count == 0) continue;
            int samples = Math.Min(SamplesPerCompany, co.Count);
            for (int s = 0; s < samples && lineCount < MaxSmokeLines; s++)
            {
                int idx = co.FirstSoldier + (samples == 1 ? 0 : (s * (co.Count - 1)) / (samples - 1));
                Vector3 target = soldiers[idx].Position + Vector3.UnitY * 1.25f;
                smokeLines[lineCount] = new PowderSmokeLine(eye, target);
                smokeCompanyForLine[lineCount] = c;
                lineCount++;
            }
            co.SmokeTransmittance = 0f;
        }

        powder.ReadAlongBatch(smokeLines, lineCount, smokeResults);

        // Take the clearest sightline (max transmittance) across the company's sample points so we never hide a company whose flank pokes out of smoke.
        for (int l = 0; l < lineCount; l++)
        {
            int c = smokeCompanyForLine[l];
            if (smokeResults[l] > companies[c].SmokeTransmittance)
                companies[c].SmokeTransmittance = smokeResults[l];
        }

        for (int c = 0; c < companies.Count; c++)
        {
            BattleCast.Company co = companies[c];
            if (co.SmokeHidden)
            {
                if (co.SmokeTransmittance > SmokeShowAbove) co.SmokeHidden = false;
            }
            else
            {
                if (co.SmokeTransmittance < SmokeHideBelow) co.SmokeHidden = true;
            }
        }
    }

    private void RecordTransitions(double now, BattleCast.Soldier s, DrawState st, bool prevShown, bool nowShown, SoldierTier prevTier, SoldierTier nowTier)
    {
        // Approximate pixel height of a 1.85 m soldier on a 1080p 55° vertical FOV screen.
        float heightPx = st.Distance > 0.5f ? (1.85f * 1080f) / (2f * st.Distance * MathF.Tan(55f * 0.5f * MathF.PI / 180f)) : 1080f;
        // PowderSmoke docs: "A man is made out down to about 0.05." Transitions with T > 0.10 in view without 3-body cover are genuine plain-sight pops;
        // transitions at 0.04 < T <= 0.10 are normal emergence from thinning smoke and counted separately.
        bool inClearSight = st.InFrustum && st.Transmittance > 0.10f && !st.OccludedByBodies && st.BodyBlockers < BodyHideThreshold;
        bool atSmokeEdge = st.InFrustum && st.Transmittance > SmokeShowAbove && st.Transmittance <= 0.10f && !st.OccludedByBodies && st.BodyBlockers < BodyHideThreshold;

        if (prevShown != nowShown)
        {
            TotalShowHideTransitions++;
            if (inClearSight) VisibleShowHidePops++;
            else if (atSmokeEdge) SmokeEdgeShowHide++;
            AddPopEvent(new PopEvent(now, s.Index, s.Side, s.Role, nowShown ? "show" : "hide",
                $"{(prevShown ? "shown" : "hidden")}->{(nowShown ? "shown" : "hidden")}",
                st.Distance, st.Transmittance, st.BodyBlockers, st.InFrustum, heightPx, inClearSight, s.Position));
        }
        else if (nowShown && prevTier != nowTier && prevTier != SoldierTier.None)
        {
            TotalTierTransitions++;
            bool visiblePop = inClearSight && heightPx >= 16f;
            if (visiblePop) VisibleTierPops++;
            AddPopEvent(new PopEvent(now, s.Index, s.Side, s.Role, "tier",
                $"{prevTier}->{nowTier}",
                st.Distance, st.Transmittance, st.BodyBlockers, st.InFrustum, heightPx, visiblePop, s.Position));
        }
    }

    private void AddPopEvent(PopEvent ev)
    {
        if (!ev.VisiblePop && worstPops.Count >= 12) return;
        worstPops.Add(ev);
        if (worstPops.Count > 12)
        {
            // Keep highest-severity pops (visible Show/Hide in plain sight first, then largest ApproxHeightPx).
            worstPops.Sort((a, b) => Score(b).CompareTo(Score(a)));
            worstPops.RemoveRange(12, worstPops.Count - 12);
        }

        static float Score(in PopEvent e) =>
            (e.VisiblePop ? 10_000f : 0f) + (e.Kind != "tier" ? 2_000f : 0f) + e.ApproxHeightPx * e.Transmittance;
    }

    private void PublishSkinnedWeapon(
        BattleCast.Soldier s,
        BattleCast.Company co,
        DrawState st,
        SoldierTier tier,
        ulong bearerObjId,
        Quaternion bodyTurn,
        float stepDt)
    {
        bool isFlag = s.Role == BattleRole.FlagBearer && s.FlagObjectId != 0;
        ulong propObjId = ObjId(isFlag ? s.FlagObjectId : s.WeaponObjectId);
        Appearance look = isFlag
            ? (s.Side == BattleSide.Blue ? statics.HeldBlueFlag : statics.HeldRedFlag)
            : s.Role switch
            {
                BattleRole.Officer => statics.Sword,
                BattleRole.GunCrew => statics.Rammer,
                _ => tier == SoldierTier.Near ? statics.MusketNear : statics.MusketMid,
            };

        ShadowCasting weaponShadow = !isFlag && tier == SoldierTier.Near && Shadows != ShadowsMode.Off
            ? ShadowCasting.Cast
            : ShadowCasting.None;

        WeaponStance stance = StanceFor(s, co, st);
        ref readonly WeaponGripSet grips = ref GripSetOf(s.Side, tier, Rig, s.Variant);
        PropGrip targetGrip = grips.For(stance);

        if (st.Prop is null)
        {
            st.Prop = new HeldProp(targetGrip);
            st.LastStance = stance;
        }

        if (s.Act == SoldierAct.Fall)
        {
            if (st.Prop.IsHeld)
            {
                float clearance = isFlag ? 0.045f : 0.035f;
                if (skinned.TryReadRightHandWorld(st.Anim, out Transform handWorld))
                {
                    Vector3 estWorld = st.Prop.CurrentGrip.PlaceInWorld(handWorld).Translation;
                    float groundY = FieldLand.MeshHeight(estWorld.X, estWorld.Z);
                    st.Prop.DropFromJointPose(handWorld, groundY, MathF.PI * 0.5f, clearance);
                }
                else
                {
                    // Fallback if the soldier fell while culled or before their first animated pose sample.
                    Vector3 dropPos = s.Position + Vector3.Transform(new Vector3(-0.34f, 0f, 0.24f) * s.Scale, bodyTurn);
                    float groundY = FieldLand.MeshHeight(dropPos.X, dropPos.Z);
                    float dropYaw = MathF.PI - s.Yaw + 0.45f + (FieldLand.Unit(s.Index, s.CompanyId, 83) - 0.5f) * 0.7f;
                    st.Prop.Drop(dropPos, dropYaw, groundY, MathF.PI * 0.5f, clearance);
                }
            }
            st.WeaponAttachedInEngine = false;
            st.AttachedJoint = null;
            facts.Add(st.Prop.BuildDroppedFact(propObjId, look, visible: true, RenderLayer.Scene, weaponShadow));
            DroppedWeaponsDrawn++;
            if (!isFlag) DrawnWeapons++;
            return;
        }

        if (st.Prop.IsDropped)
        {
            st.Prop.Pickup(targetGrip);
            st.LastStance = stance;
        }
        else if (stance != st.LastStance)
        {
            // Match grip blend duration to the active clip crossfade (snappy on FireRecoil so barrel tracks Flinch immediately).
            float blend = stance == WeaponStance.MusketFireRecoil ? 0.06f : 0.14f;
            st.Prop.SwitchGrip(targetGrip, blendSeconds: blend);
            st.LastStance = stance;
        }

        st.Prop.Step(stepDt);

        PropAttachment att = st.Prop.BuildAttachment(propObjId, bearerObjId, look, visible: true, RenderLayer.Scene, weaponShadow);
        facts.Add(att.Fact);
        HeldWeaponsAttached++;
        if (!isFlag) DrawnWeapons++;

        bool needsBinding = !st.WeaponAttachedInEngine
            || st.AttachedPropId != propObjId
            || st.AttachedBearerId != bearerObjId
            || st.AttachedTier != tier
            || !string.Equals(st.AttachedJoint, att.JointAttachment.Joint, StringComparison.Ordinal)
            || st.Prop.ConsumeJointChanged();

        if (needsBinding)
        {
            EnqueueJointAttachment(att.Fact, att.JointAttachment);
            st.WeaponAttachedInEngine = true;
            st.AttachedPropId = propObjId;
            st.AttachedBearerId = bearerObjId;
            st.AttachedTier = tier;
            st.AttachedJoint = att.JointAttachment.Joint;
        }
    }

    private void EnqueueJointAttachment(in AppearanceFact fact, in MeshJointAttachment attachment)
    {
        if (weaponChangeCount == weaponJointAttachments.Length)
        {
            int nextSize = weaponJointAttachments.Length * 2;
            Array.Resize(ref weaponChangeFacts, nextSize);
            Array.Resize(ref weaponJointAttachments, nextSize);
        }
        weaponChangeFacts[weaponChangeCount] = fact;
        weaponJointAttachments[weaponChangeCount] = attachment;
        weaponChangeCount++;
    }

    private ref readonly WeaponGripSet GripSetOf(BattleSide side, SoldierTier tier, RigMode rig, int variant)
    {
        int s = (int)side;
        int v = variant & 1;
        if (tier == SoldierTier.Near) return ref nearGrips[s, v];
        return ref (rig == RigMode.Full125 ? ref mid125Grips[s] : ref mid22Grips[s, v]);
    }

    private static WeaponStance StanceFor(BattleCast.Soldier s, BattleCast.Company co, DrawState st)
    {
        if (s.Role == BattleRole.FlagBearer) return WeaponStance.FlagStand;
        if (s.Role == BattleRole.GunCrew) return WeaponStance.RammerHold;
        if (s.Role == BattleRole.Officer)
            return co.IsMelee || s.Act is SoldierAct.Aim or SoldierAct.Melee or SoldierAct.Waver
                ? WeaponStance.SwordCombat
                : WeaponStance.SwordStand;

        if (co.IsMelee || s.Act == SoldierAct.Melee) return WeaponStance.MusketMelee;

        // Match the active MotionFrame clip so Flinch fire-recoil and Stagger use grips aligned to their actual hand_r pose!
        string clip = st.CurrentFrame.Clip;
        if (clip == "Flinch") return WeaponStance.MusketFireRecoil;
        if (clip is "Stagger" or "Stagger-Left" or "Stagger-Right") return WeaponStance.MusketWaver;
        if (clip == "Aim") return WeaponStance.MusketAim;
        if (clip == "Load") return WeaponStance.MusketLoad;
        if (clip is "Standing-Idle" or "Walk") return WeaponStance.MusketShoulder;

        return s.Act switch
        {
            SoldierAct.Aim => WeaponStance.MusketAim,
            SoldierAct.Load => WeaponStance.MusketLoad,
            SoldierAct.Waver => WeaponStance.MusketWaver,
            _ => WeaponStance.MusketShoulder,
        };
    }

    private MotionFrame StepSoldierSequence(BattleCast.Soldier s, BattleCast.Company co, DrawState st, float stepDt, bool jumpedAhead)
    {
        if (!st.SequenceInitialized)
        {
            st.SequenceInitialized = true;
            st.LastAct = s.Act;
            st.LastBaseAct = s.Act == SoldierAct.Waver ? SoldierAct.Load : s.Act;
            st.LastFireCount = s.FireCount;
            st.LastHitReactionCount = s.HitReactionCount;
            st.LastMeleeActionToken = s.MeleeActionToken;
            StartInitialChain(s, co, st);
            return st.Sequence.Step(0f);
        }

        if (co.IsMelee && s.Role != BattleRole.FlagBearer)
        {
            if (s.Act == SoldierAct.Fall)
            {
                if (st.LastAct != SoldierAct.Fall)
                {
                    st.LastAct = SoldierAct.Fall;
                    st.LastMeleeActionToken = s.MeleeActionToken;
                    st.Sequence.Start(s.IsFinishingFall ? finishingFallChain : fallChain, loopChain: false);
                    if (s.ActPhase > 0.15f)
                        return st.Sequence.Step(2.4f);
                    return st.Sequence.Step(stepDt);
                }
                return st.Sequence.Step(stepDt);
            }

            if (st.LastAct == SoldierAct.Fall || s.MeleeActionToken != st.LastMeleeActionToken)
            {
                st.LastAct = s.Act;
                st.LastMeleeActionToken = s.MeleeActionToken;
                st.LastHitReactionCount = s.HitReactionCount;
                ApplyMeleeAction(s, st, jumpedAhead);
                return st.Sequence.Step(stepDt);
            }
            st.LastAct = s.Act;
            return st.Sequence.Step(stepDt);
        }

        if (s.Act == SoldierAct.Fall)
        {
            if (st.LastAct != SoldierAct.Fall)
            {
                st.LastAct = SoldierAct.Fall;
                st.Sequence.Start(fallChain, loopChain: false);
                if (s.ActPhase > 0.15f)
                    return st.Sequence.Step(s.ActPhase * 2.0f);
                return st.Sequence.Step(stepDt);
            }
            return st.Sequence.Step(stepDt);
        }

        // Line infantry volley drill (Load -> Aim -> Fire/Recoil -> Load) & other battlefield roles.
        if (s.FireCount != st.LastFireCount)
        {
            st.LastFireCount = s.FireCount;
            st.LastAct = s.Act;
            st.LastBaseAct = SoldierAct.Load;
            st.Sequence.SetBase(loadChain, loopChain: false);
            if (!jumpedAhead)
                st.Sequence.Interrupt(fireRecoilChain, resumeBase: true);
            else
                st.Sequence.ClearInterrupt();
            return st.Sequence.Step(stepDt);
        }

        if (s.HitReactionCount != st.LastHitReactionCount)
        {
            st.LastHitReactionCount = s.HitReactionCount;
            if (!jumpedAhead)
                st.Sequence.Interrupt(ReactionChainFor(s.HitReactionKind), resumeBase: true);
        }

        if (s.Act != st.LastAct)
        {
            SoldierAct prev = st.LastAct;
            st.LastAct = s.Act;
            if (s.Act == SoldierAct.Waver)
            {
                // GunCrew and other roles without explicit HitReactionCount still trigger a crisp recoil/stagger on Waver.
                // Preserve LastBaseAct so returning from a brief Waver interrupt resumes Aim/Load without rewinding!
                if (prev != SoldierAct.Waver && !st.Sequence.IsInterrupted && !jumpedAhead)
                    st.Sequence.Interrupt(ReactionChainFor((byte)(s.Index & 1)), resumeBase: true);
            }
            else if (s.Act != st.LastBaseAct)
            {
                st.LastBaseAct = s.Act;
                switch (s.Act)
                {
                    case SoldierAct.Aim:
                        st.Sequence.SetBase(aimVolleyChain, loopChain: false);
                        break;
                    case SoldierAct.Load:
                        st.Sequence.SetBase(loadChain, loopChain: false);
                        break;
                    case SoldierAct.March:
                        st.Sequence.SetBase(marchChain, loopChain: false);
                        break;
                    case SoldierAct.Stand:
                        st.Sequence.SetBase(standChain, loopChain: false);
                        break;
                }
            }
        }

        return st.Sequence.Step(stepDt);
    }

    private void StartInitialChain(BattleCast.Soldier s, BattleCast.Company co, DrawState st)
    {
        if (s.Act == SoldierAct.Fall)
        {
            st.Sequence.Start(s.IsFinishingFall ? finishingFallChain : fallChain, loopChain: false);
            if (s.ActPhase > 0.05f)
                st.Sequence.Step(2.4f);
            return;
        }

        if (co.IsMelee && s.Role != BattleRole.FlagBearer)
        {
            ApplyMeleeAction(s, st, jumpedAhead: false);
            return;
        }

        switch (s.Act)
        {
            case SoldierAct.Aim:
                st.Sequence.Start(aimVolleyChain, loopChain: false);
                st.Sequence.Step(s.ActPhase * 2.6f);
                break;
            case SoldierAct.Load:
                st.Sequence.Start(loadChain, loopChain: false);
                st.Sequence.Step(s.ActPhase * loadClipDuration);
                break;
            case SoldierAct.March:
                st.Sequence.Start(marchChain, loopChain: false);
                st.Sequence.Step(s.ActPhase);
                break;
            case SoldierAct.Waver:
                st.Sequence.Start(loadChain, loopChain: false);
                st.Sequence.Interrupt(ReactionChainFor((byte)(s.Index & 1)), resumeBase: true);
                break;
            default:
                st.Sequence.Start(standChain, loopChain: false);
                st.Sequence.Step(s.ActPhase * 4.0f);
                break;
        }
    }

    private void ApplyMeleeAction(BattleCast.Soldier s, DrawState st, bool jumpedAhead)
    {
        switch (s.MeleeAction)
        {
            case MeleeIntent.Attack:
                ClipStep[] attack = CombatTiming.SelectCombo<ClipStep[]>(meleeAttackChains, s.MeleeAttackKind);
                st.Sequence.Start(attack, loopChain: false);
                break;
            case MeleeIntent.Guard:
                st.Sequence.Start(guardChain, loopChain: false);
                break;
            case MeleeIntent.HitFlinch:
            case MeleeIntent.HitStagger:
                st.Sequence.SetBase(readyChain, loopChain: false);
                if (!jumpedAhead)
                    st.Sequence.Interrupt(ReactionChainFor(s.HitReactionKind), resumeBase: true);
                else
                    st.Sequence.ClearInterrupt();
                break;
            case MeleeIntent.FinishingFall:
                st.Sequence.Start(finishingFallChain, loopChain: false);
                break;
            default:
                st.Sequence.Start(readyChain, loopChain: false);
                break;
        }
    }

    private ClipStep[] ReactionChainFor(byte kind) => (kind & 3) switch
    {
        1 => staggerReactionChain,
        2 => staggerLeftReactionChain,
        3 => staggerRightReactionChain,
        _ => flinchReactionChain,
    };

    private static SoldierPose PoseOf(BattleCast.Soldier s) => s.Act switch
    {
        SoldierAct.Fall => SoldierPose.Fall,
        SoldierAct.Aim => SoldierPose.Aim,
        SoldierAct.Load => SoldierPose.Load,
        SoldierAct.March => ((int)(s.ActPhase * 2f) & 1) == 0 ? SoldierPose.StrideLeft : SoldierPose.StrideRight,
        SoldierAct.Melee => SoldierPose.Aim,
        _ => SoldierPose.Stand,
    };

    public void Dispose()
    {
        ClearSlots();
    }
}
