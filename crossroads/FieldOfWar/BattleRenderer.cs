using System.Numerics;
using Rusty.Engine;

namespace Crossroads.FieldOfWar;

internal enum ShadowsMode : byte { Near50m, All, Off }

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
/// whether it casts shadows, and whether its animation is paused.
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
    }

    private static long nextSceneTag;
    private readonly ulong idBase = (ulong)Interlocked.Increment(ref nextSceneTag) << 32;
    private readonly IEngineContext engine;
    private readonly SoldierLooks skinned;
    private readonly FarFigures statics;
    private readonly List<DrawState> states = new(1300);
    private readonly List<AppearanceFact> facts = new(1400);
    private readonly List<int> activeIndices = new(1300);
    private readonly List<int> nearbyIndices = new(128);
    private readonly PowderSmokeLine[] smokeLines = new PowderSmokeLine[MaxSmokeLines];
    private readonly float[] smokeResults = new float[MaxSmokeLines];
    private readonly int[] smokeCompanyForLine = new int[MaxSmokeLines];
    private readonly List<PopEvent> worstPops = new(16);

    // Static props: terrain, 12-pounder gun, camp tents & campfires.
    private const ulong TerrainObjectId = 1;
    private const ulong CannonObjectId = 2;
    private const ulong CampPropBaseId = 2_000;
    private ulong ObjId(ulong local) => idBase + local;
    private readonly List<(ulong Id, Appearance Look, Transform Pose, bool CastsShadow)> campProps = [];

    private double lastSmokeQuery = -10.0;
    private double suppressPopUntil = 0.6;
    private bool firstPublishDone;
    private bool suppressNextPublish;
    private Vector3 lastEye;
    private bool hasLastEye;

    internal BattleRenderer(IEngineContext engine, SoldierLooks skinned, FarFigures statics)
    {
        (this.engine, this.skinned, this.statics) = (engine, skinned, statics);
        BuildCampProps();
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
        lastSmokeQuery = -10.0;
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
            activeIndices.Sort((a, b) => states[b].Priority.CompareTo(states[a].Priority));
        }

        // 5. Build AppearanceFact snapshot (terrain + cannon + camp props + soldiers + flags).
        facts.Clear();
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
            Transform pose = new(s.Position, turn, new Vector3(s.Scale));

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
                }
                else
                {
                    if (tier == SoldierTier.Near) DrawnNear++;
                    else DrawnMid++;
                    look = skinned.AppearanceOf(s.Side, tier, Rig, s.Variant);
                }

                bool castsShadow = Shadows == ShadowsMode.All || (Shadows == ShadowsMode.Near50m && st.Distance <= ShadowCutoff);
                if (castsShadow) DrawnShadows++;
                facts.Add(new AppearanceFact(ObjId(s.ObjectId), false, 0, pose, look, true, RenderLayer.Scene, castsShadow ? ShadowCasting.Cast : ShadowCasting.None));

                if (s.FlagObjectId != 0 && s.Act != SoldierAct.Fall)
                {
                    Vector3 flagPos = s.Position + Vector3.Transform(new Vector3(0.35f, 0f, 0.25f), turn);
                    facts.Add(new AppearanceFact(ObjId(s.FlagObjectId), false, 0, new Transform(flagPos, turn, Vector3.One),
                        s.Side == BattleSide.Blue ? statics.BlueFlag : statics.RedFlag, true, RenderLayer.Scene, ShadowCasting.None));
                }
                else if (tier is SoldierTier.Near or SoldierTier.Mid && s.Role != BattleRole.FlagBearer)
                {
                    // Every Near/Mid soldier carries a musket+bayonet (or officer sword / artillery rammer); Far static poses already have muskets baked in.
                    (Appearance weaponLook, Transform weaponPose) = WeaponFor(s, tier, turn);
                    ShadowCasting weaponShadow = tier == SoldierTier.Near && Shadows != ShadowsMode.Off ? ShadowCasting.Cast : ShadowCasting.None;
                    facts.Add(new AppearanceFact(ObjId(s.WeaponObjectId), false, 0, weaponPose, weaponLook, true, RenderLayer.Scene, weaponShadow));
                    DrawnWeapons++;
                }
            }
            else if (st.Anim.Instance is not null && tier is SoldierTier.Near or SoldierTier.Mid)
            {
                // Keep hidden skinned instance retained with Visible=false (and Pause below) so re-showing has zero creation churn.
                Appearance look = skinned.AppearanceOf(s.Side, st.Anim.Tier, st.Anim.Rig, st.Anim.Variant);
                facts.Add(new AppearanceFact(ObjId(s.ObjectId), false, 0, pose, look, false, RenderLayer.Scene, ShadowCasting.None));
            }
        }

        engine.Graphics.PublishSnapshot(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(facts));
        firstPublishDone = true;

        // 6. Sync skinned AnimationInstances AFTER PublishSnapshot (and explicitly Pause hidden/fallen/still figures!).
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
            (string clip, float rate, bool holdEnd, bool isStill) = ClipFor(s);
            bool pauseStill = PauseStill && isStill && st.Distance > 30f;
            skinned.SyncAnimation(st.Anim, ObjId(s.ObjectId), s.Side, st.Tier, Rig, s.Variant, st.Shown, clip, rate, holdEnd, s.ActPhase, pauseStill);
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

    private (Appearance Look, Transform Pose) WeaponFor(BattleCast.Soldier s, SoldierTier tier, Quaternion bodyTurn)
    {
        Appearance look = s.Role switch
        {
            BattleRole.Officer => statics.Sword,
            BattleRole.GunCrew => statics.Rammer,
            _ => tier == SoldierTier.Near ? statics.MusketNear : statics.MusketMid,
        };

        // Soldier local space: +Z forward, +Y up, -X right hand, +X left hand.
        Vector3 localOffset;
        Quaternion localRot;
        if (s.Act == SoldierAct.Fall)
        {
            localOffset = new Vector3(-0.34f, 0.06f, 0.24f);
            localRot = Quaternion.CreateFromYawPitchRoll(0.45f, 0f, MathF.PI * 0.5f);
        }
        else if (s.Role == BattleRole.Officer)
        {
            localOffset = new Vector3(-0.28f, 1.24f, 0.24f);
            localRot = Quaternion.CreateFromYawPitchRoll(-0.12f, -0.58f, 0f);
        }
        else if (s.Role == BattleRole.GunCrew)
        {
            float bob = MathF.Sin(s.ActPhase * MathF.PI * 2f) * 0.14f;
            localOffset = new Vector3(-0.14f, 1.18f, 0.28f + bob);
            localRot = Quaternion.CreateFromYawPitchRoll(0.18f, -0.22f, 0f);
        }
        else
        {
            switch (s.Act)
            {
                case SoldierAct.Aim:
                    // Butt into right shoulder, barrel & bayonet leveled straight forward past extended left hand.
                    localOffset = new Vector3(-0.12f, 1.43f, 0.36f);
                    localRot = Quaternion.CreateFromYawPitchRoll(0.06f, -0.02f, 0f);
                    break;
                case SoldierAct.Load:
                    // Held upright in front of left chest/hand for pouring & ramming.
                    localOffset = new Vector3(0.14f, 0.72f, 0.32f);
                    localRot = Quaternion.CreateFromYawPitchRoll(0.08f, -1.42f, 0f);
                    break;
                case SoldierAct.Melee:
                    // Two-handed bayonet guard thrusting forward in the shoulder-to-shoulder melee.
                    float thrust = MathF.Sin(s.ActPhase * MathF.PI * 2f) * 0.12f;
                    localOffset = new Vector3(-0.08f, 1.10f, 0.36f + thrust);
                    localRot = Quaternion.CreateFromYawPitchRoll(0.22f, -0.14f, -0.10f);
                    break;
                case SoldierAct.Waver:
                    localOffset = new Vector3(-0.10f, 1.22f, 0.28f);
                    localRot = Quaternion.CreateFromYawPitchRoll(0.28f, -0.46f, 0.15f);
                    break;
                default: // Stand / March: shoulder-arms upright at right shoulder (forest of bayonets)
                    localOffset = new Vector3(-0.24f, 1.06f, 0.06f);
                    localRot = Quaternion.CreateFromYawPitchRoll(0f, -1.48f, 0f);
                    break;
            }
        }

        Vector3 worldPos = s.Position + Vector3.Transform(localOffset * s.Scale, bodyTurn);
        return (look, new Transform(worldPos, bodyTurn * localRot, new Vector3(s.Scale)));
    }

    private static SoldierPose PoseOf(BattleCast.Soldier s) => s.Act switch
    {
        SoldierAct.Fall => SoldierPose.Fall,
        SoldierAct.Aim => SoldierPose.Aim,
        SoldierAct.Load => SoldierPose.Load,
        SoldierAct.March => ((int)(s.ActPhase * 2f) & 1) == 0 ? SoldierPose.StrideLeft : SoldierPose.StrideRight,
        SoldierAct.Melee => SoldierPose.Aim,
        _ => SoldierPose.Stand,
    };

    private static (string Clip, float Rate, bool HoldEnd, bool IsStill) ClipFor(BattleCast.Soldier s) => s.Act switch
    {
        SoldierAct.Fall => ("Fall", 1f, true, false),
        SoldierAct.March => ("Walk", 1.05f, false, false),
        SoldierAct.Aim => ("Aim", 0.8f, false, false),
        SoldierAct.Load => ("Load", 0.9f, false, false),
        SoldierAct.Waver => ((s.Index & 1) == 0 ? "Stagger" : "Flinch", 1f, false, false),
        SoldierAct.Melee => ("Ready", 1f, false, false),
        _ => ("Standing-Idle", 1f, false, true),
    };

    public void Dispose()
    {
        ClearSlots();
    }
}
