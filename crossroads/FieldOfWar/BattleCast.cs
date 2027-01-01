using System.Numerics;

namespace Crossroads.FieldOfWar;

internal enum BattleRole : byte { Rank, Officer, FlagBearer, GunCrew, Melee, Reserve }

internal enum SoldierAct : byte { Stand, March, Load, Aim, Waver, Melee, Fall }

internal enum MeleeIntent : byte { Ready, Attack, Guard, HitFlinch, HitStagger, FinishingFall }

internal enum ReserveMode : byte { Static, Merged, Off }

/// <summary>
/// Deterministic scripted cast for trial 1 (#13236):
/// - Field count (100, 200, 400, 800) kept strictly separate from camp reserve rows (default 400: 200 per camp).
/// - Always includes:
///   (a) a 40-man melee pocket (20 blue vs 20 red within 15 m on the west flank) so tight budgets (60 / 100) can be tested live,
///   (b) a 12-pounder gun and 5 crewmen on the 400 m hill firing every 24 s,
///   (c) opposing two-rank blue and red line companies firing staggered volleys every 20–26 s over a 10-minute timeline,
///   (d) two camps ~230 m behind each side with rows of reserves from which a company marches into the line every ~50 s.
/// Nobody decides anything; every motion, volley, waver, fall, and relief runs from a fixed deterministic schedule.
/// </summary>
internal sealed class BattleCast
{
    internal const int MeleePerSide = 20;
    internal const int MeleeTotal = MeleePerSide * 2; // 40 fighters within 15 m
    internal const int GunCrewCount = 5;
    internal const int ReserveCompaniesPerSide = 5;
    internal const int ReserveCompanySize = 40; // 2 ranks × 20 files -> 200 per camp = 400 camp reserves
    internal const int TotalCampReserves = ReserveCompaniesPerSide * ReserveCompanySize * 2;

    private const float VolleyCycle = 21f;
    private const float AimLead = 2.6f;
    private const float Straggle = 0.85f;
    private const int SmokeSectionSize = 6; // 1 heavy smoke cloud per 6 muskets so 384-cloud cap fills the valley instead of churning tiny puffs
    private const float GunCycle = 21f;
    private const float GunRecoilSeconds = 0.5f, GunRunUpAfter = 5.5f, GunRunUpSeconds = 4.5f, GunRecoilDist = 1.5f;
    private const float ReliefEvery = 52f;
    private const float MarchSpeed = 1.45f;
    private const float MuzzleReach = 1.42f, MuzzleHeight = 1.40f;
    // Melee attack clip plays at 1.85x (3.0 s -> 1.62 s); active connect window is [0.54..1.08 s], connect lands at 0.68 s.
    internal const float MeleeAttackConnectSeconds = 0.68f;
    internal const float MeleeAttackDurationSeconds = 1.62f;
    internal const float MeleeGuardStartSeconds = 0.14f;
    internal const float MeleeGuardEndSeconds = 1.45f;
    internal const float MeleeHitReactionEndSeconds = 1.48f;
    internal const float MeleeFinishingStaggerSeconds = 0.45f;

    internal sealed class Soldier
    {
        internal int Index;
        internal ulong ObjectId;
        internal ulong WeaponObjectId;
        internal ulong FlagObjectId;
        internal BattleSide Side;
        internal BattleRole Role;
        internal bool IsReserve;
        internal int CompanyId;
        internal int SlotInCompany;
        internal int Variant;
        internal float Scale;
        internal Vector3 Home;
        internal Vector3 Position;
        internal float Yaw; // radians; 0 = -Z, PI = +Z (matches Crossroads convention)
        internal SoldierAct Act;
        internal float ActPhase;
        internal float FallTime = float.PositiveInfinity;
        internal float WaverUntil;
        internal int LastVolleyFired = -1;
        internal int FireCount;
        internal double LastFiredAt = double.NegativeInfinity;
        internal int HitReactionCount;
        internal byte HitReactionKind;
        internal int MeleeOpponentIndex = -1;
        internal int MeleePairId = -1;
        internal int MeleeBoutSequence;
        internal int MeleeActionToken;
        internal MeleeIntent MeleeAction;
        internal byte MeleeAttackKind; // 0=Thrust, 1=Cut-Right, 2=Cut-Above
        internal bool IsFinishingFall;
        internal bool IsMarchingRelief;
    }

    internal sealed class Company
    {
        internal int Id;
        internal BattleSide Side;
        internal bool IsMelee;
        internal bool IsGunCrew;
        internal bool IsReserve;
        internal int ReserveRowIndex;
        internal int FirstSoldier;
        internal int Count;
        internal Vector3 Anchor;
        internal Vector3 Centre;
        internal float FacingYaw;
        internal float PhaseOffset;
        internal int VolleysFired;
        // Relief march state: 0 = waiting in camp, >0 = marching forward to replace a front company slot
        internal bool MarchingIn;
        internal float MarchProgress;
        internal Vector3 ReliefTarget;
        // Cached smoke transmittance for this company (0..1) and hysteresis hidden flag
        internal float SmokeTransmittance = 1f;
        internal bool SmokeHidden;
    }

    private readonly List<Soldier> soldiers = new(1300);
    private readonly List<Company> companies = new(40);
    private readonly List<(double At, Vector3 Where)> pendingBalls = [];
    private readonly List<MeleePair> meleePairs = new(MeleePerSide);

    private sealed class MeleePair
    {
        internal int PairId;
        internal int BlueIndex;
        internal int RedIndex;
        internal double BeatPeriod;
        internal double PhaseOffset;
        internal int LastBoutIndex = -1;
        internal bool ConnectResolved;
        internal bool FinishingAttackStarted;
        internal bool FinishingConnectResolved;
    }

    private int gunRounds;
    private double lastGunShot = double.NegativeInfinity;
    private double nextGunShot = 3.5;
    private double nextReliefAt = 32.0;
    private int nextReliefToggle;

    internal BattleCast(int fieldCount = 200)
    {
        Rebuild(fieldCount);
    }

    internal int FieldCount { get; private set; }
    internal int ReserveCount => TotalCampReserves;
    internal IReadOnlyList<Soldier> Soldiers => soldiers;
    internal IReadOnlyList<Company> Companies => companies;
    internal double Time { get; private set; }
    internal Vector3 GunPosition { get; private set; }
    internal float GunYaw { get; private set; }
    internal int TotalVolleysFired { get; private set; }
    internal int GunShotsFired => gunRounds;
    internal int ReliefsDispatched { get; private set; }

    /// <summary>Rebuilds the entire deterministic cast for <paramref name="fieldCount"/> (100, 200, 400, or 800) + 400 camp reserves.</summary>
    internal void Rebuild(int fieldCount)
    {
        fieldCount = Math.Clamp(fieldCount, 60, 1000);
        FieldCount = fieldCount;
        soldiers.Clear();
        companies.Clear();
        pendingBalls.Clear();
        meleePairs.Clear();
        Time = 0;
        gunRounds = 0;
        lastGunShot = double.NegativeInfinity;
        nextGunShot = 3.5;
        nextReliefAt = 32.0;
        nextReliefToggle = 0;
        TotalVolleysFired = 0;
        ReliefsDispatched = 0;

        ulong nextObjId = 10_000;
        ulong nextWeaponId = 90_000;
        ulong nextFlagId = 50_000;

        // 1. Gun crew on the 400 m hill (5 blue artillerymen, always BattleRole.GunCrew).
        Vector3 gunBase = FieldLand.Point(FieldLand.GunHill.X, FieldLand.GunHill.Y);
        Vector2 toFront = Vector2.Normalize(new Vector2(FieldLand.RedLine.X - FieldLand.GunHill.X, FieldLand.RedLine.Y - FieldLand.GunHill.Y));
        GunYaw = MathF.Atan2(toFront.X, -toFront.Y);
        GunPosition = gunBase;

        Company gunCo = AddCompany(BattleSide.Blue, isMelee: false, isGunCrew: true, isReserve: false, gunBase, GunYaw, 0f);
        Vector2 rightGun = new(-toFront.Y, toFront.X);
        (float rx, float back)[] crewOffsets = [(-1.6f, 0.7f), (1.6f, 0.6f), (-1.9f, 2.3f), (1.8f, 2.4f), (0.6f, 4.1f)];
        for (int i = 0; i < GunCrewCount; i++)
        {
            Vector2 pos2 = new Vector2(gunBase.X, gunBase.Z) + rightGun * crewOffsets[i].rx - toFront * crewOffsets[i].back;
            AddSoldier(gunCo, BattleSide.Blue, BattleRole.GunCrew, false, i, FieldLand.Point(pos2.X, pos2.Y), GunYaw + (i == 0 ? 1.1f : i == 1 ? -1.1f : 0f), ref nextObjId, ref nextWeaponId, ref nextFlagId);
        }

        // 2. Shoulder-to-shoulder 40-man melee pocket sandwiched between west upwind firing companies and east main lines.
        Company blueMelee = BuildMeleeCompany(BattleSide.Blue, ref nextObjId, ref nextWeaponId, ref nextFlagId);
        Company redMelee = BuildMeleeCompany(BattleSide.Red, ref nextObjId, ref nextWeaponId, ref nextFlagId);
        PairMeleeFighters(blueMelee, redMelee);

        // 3. Front-line companies: remaining (FieldCount - 45) soldiers split evenly across Blue & Red,
        // with at least 1 upwind west flanking company and 1+ east main-line companies on each side.
        int lineTotal = Math.Max(16, fieldCount - GunCrewCount - MeleeTotal);
        int blueLineCount = lineTotal / 2;
        int redLineCount = lineTotal - blueLineCount;
        BuildFrontCompanies(BattleSide.Blue, blueLineCount, FieldLand.BlueLine.Y, 0f, ref nextObjId, ref nextWeaponId, ref nextFlagId);
        BuildFrontCompanies(BattleSide.Red, redLineCount, FieldLand.RedLine.Y, MathF.PI, ref nextObjId, ref nextWeaponId, ref nextFlagId);

        // 4. Camp reserve rows (separate from FieldCount): 5 companies × 40 per side = 400 camp reserves.
        BuildCampReserves(BattleSide.Blue, FieldLand.BlueCamp, 0f, ref nextObjId, ref nextWeaponId, ref nextFlagId);
        BuildCampReserves(BattleSide.Red, FieldLand.RedCamp, MathF.PI, ref nextObjId, ref nextWeaponId, ref nextFlagId);
    }

    private Company BuildMeleeCompany(BattleSide side, ref ulong nextObjId, ref ulong nextWeaponId, ref ulong nextFlagId)
    {
        bool blue = side == BattleSide.Blue;
        float facing = blue ? 0f : MathF.PI;
        Vector3 anchor = FieldLand.Point(FieldLand.MeleeCentre.X, FieldLand.MeleeCentre.Y + (blue ? 2.2f : -2.2f));
        Company co = AddCompany(side, isMelee: true, isGunCrew: false, isReserve: false, anchor, facing, blue ? 0f : 3f);

        for (int i = 0; i < MeleePerSide; i++)
        {
            BattleRole role = i == 0 ? BattleRole.Officer : i == 1 ? BattleRole.FlagBearer : BattleRole.Melee;
            float x, z;
            if (role == BattleRole.Officer)
            {
                // Blue and Red officers stand directly opposite each other on the east flank of the clash (~1.75 m apart).
                x = FieldLand.MeleeCentre.X + 2.85f;
                z = FieldLand.MeleeCentre.Y + (blue ? 1.10f : -0.65f);
            }
            else if (role == BattleRole.FlagBearer)
            {
                x = FieldLand.MeleeCentre.X;
                z = FieldLand.MeleeCentre.Y + (blue ? 4.45f : -3.95f);
            }
            else
            {
                // 3 ranks × 6 files (slots 2..7 front clash rank directly facing opposite side's slots 2..7 at ~1.74 m;
                // slots 8..13 second rank and slots 14..19 third rank pressing right behind).
                int ranker = i - 2;
                int rank = ranker / 6;
                int col = ranker % 6;
                float jitterX = (FieldLand.Unit(i, blue ? 1 : 2, 11) - 0.5f) * 0.14f;
                float jitterZ = (FieldLand.Unit(i, blue ? 1 : 2, 12) - 0.5f) * 0.14f;
                float rankShiftX = rank == 0 ? 0f : (rank == 1 ? 0.18f : -0.14f);
                x = FieldLand.MeleeCentre.X + (col - 2.5f) * 0.84f + rankShiftX + jitterX;
                z = blue
                    ? FieldLand.MeleeCentre.Y + 1.12f + rank * 1.14f + jitterZ
                    : FieldLand.MeleeCentre.Y - 0.62f - rank * 1.14f + jitterZ;
            }

            float yaw = facing + (FieldLand.Unit(i, blue ? 1 : 2, 13) - 0.5f) * 0.20f;
            Soldier s = AddSoldier(co, side, role, false, i, FieldLand.Point(x, z), yaw, ref nextObjId, ref nextWeaponId, ref nextFlagId);
            s.Act = role == BattleRole.FlagBearer ? SoldierAct.Stand : SoldierAct.Melee;

            // Deterministic front-rank casualties on non-overlapping columns so every victim's directly facing
            // opponent (~1.74 m away) is alive to deliver the finishing blow!
            if (blue)
            {
                if (i == 2) s.FallTime = 45f;
                else if (i == 5) s.FallTime = 115f;
                else if (i == 7) s.FallTime = 185f;
            }
            else
            {
                if (i == 3) s.FallTime = 72f;
                else if (i == 6) s.FallTime = 142f;
                else if (i == 4) s.FallTime = 212f;
            }
        }
        return co;
    }

    private void PairMeleeFighters(Company blueCo, Company redCo)
    {
        // Pair ONLY nearby, directly facing front-line opponents (~1.74 m apart, zero intervening ranks):
        //   - Slot 0 (Blue Officer) <-> Slot 0 (Red Officer) on the east flank
        //   - Slots 2..7 (Blue front rank) <-> Slots 2..7 (Red front rank) column-for-column
        // Rear support ranks (slots 8..19) hold press/guard stances behind the front line without phantom hit reactions.
        AddMeleePair(blueCo.FirstSoldier + 0, redCo.FirstSoldier + 0);
        for (int slot = 2; slot <= 7; slot++)
        {
            AddMeleePair(blueCo.FirstSoldier + slot, redCo.FirstSoldier + slot);
        }
    }

    private void AddMeleePair(int blueIdx, int redIdx)
    {
        int pairId = meleePairs.Count;
        Soldier blue = soldiers[blueIdx];
        Soldier red = soldiers[redIdx];
        blue.MeleeOpponentIndex = redIdx;
        red.MeleeOpponentIndex = blueIdx;
        blue.MeleePairId = pairId;
        red.MeleePairId = pairId;

        // Orient each paired front-line duelist directly toward their facing opponent.
        float dx = red.Position.X - blue.Position.X;
        float dz = red.Position.Z - blue.Position.Z;
        blue.Yaw = MathF.Atan2(dx, -dz);
        red.Yaw = MathF.Atan2(-dx, dz);

        double period = 2.25 + FieldLand.Unit(pairId, 0, 71) * 0.65;
        double offset = FieldLand.Unit(pairId, 1, 72) * period;
        meleePairs.Add(new MeleePair
        {
            PairId = pairId,
            BlueIndex = blueIdx,
            RedIndex = redIdx,
            BeatPeriod = period,
            PhaseOffset = offset,
        });
    }

    private void BuildFrontCompanies(BattleSide side, int totalMen, float lineZ, float facingYaw, ref ulong nextObjId, ref ulong nextWeaponId, ref ulong nextFlagId)
    {
        bool blue = side == BattleSide.Blue;
        // Always at least 2 companies per side: Company 0 stands directly upwind (west) of the melee pocket so its volley
        // smoke drifts straight across the melee; Companies 1..N-1 form the main east firing line.
        int companyCount = Math.Max(2, (totalMen + 35) / 36);
        float spacingX = 0.88f; // Tight shoulder-to-shoulder musket line
        int baseSize = totalMen / companyCount;
        int extra = totalMen % companyCount;
        int[] sizes = new int[companyCount];
        for (int c = 0; c < companyCount; c++) sizes[c] = baseSize + (c < extra ? 1 : 0);

        float eastCursorX = 5f;
        float rankDir = blue ? 1f : -1f; // second rank stands behind the first rank

        for (int c = 0; c < companyCount; c++)
        {
            int count = sizes[c];
            int rankMen = Math.Max(0, count - 2);
            int files = Math.Max(1, (rankMen + 1) / 2);
            float width = files * spacingX;
            bool isWestFlank = c == 0;
            // West flank company sits directly upwind of the melee pocket (x = -42..-24, closer Z = +30 / -22) so light +X wind rolls its smoke straight through the melee!
            float startX = isWestFlank ? -24f - width : eastCursorX;
            float coZ = isWestFlank ? (blue ? 30f : -22f) : lineZ;
            float centreX = startX + width * 0.5f;
            float phase = isWestFlank ? (blue ? 17.5f : 15.0f) : ((c * 4.8f) + (blue ? 16.5f : 6.0f)) % VolleyCycle;
            Company co = AddCompany(side, isMelee: false, isGunCrew: false, isReserve: false, FieldLand.Point(centreX, coZ), facingYaw, phase);

            // Officer in front right, flag bearer behind center, rest in two shoulder-to-shoulder ranks.
            AddSoldier(co, side, BattleRole.Officer, false, 0, FieldLand.Point(centreX + width * 0.38f, coZ - rankDir * 1.4f), facingYaw, ref nextObjId, ref nextWeaponId, ref nextFlagId);
            if (count > 1)
                AddSoldier(co, side, BattleRole.FlagBearer, false, 1, FieldLand.Point(centreX, coZ + rankDir * 2.0f), facingYaw, ref nextObjId, ref nextWeaponId, ref nextFlagId);

            for (int m = 0; m < rankMen; m++)
            {
                int rank = m / files;
                int file = m % files;
                float x = startX + (file + 0.5f) * spacingX + rank * 0.32f;
                float z = coZ + rankDir * (rank * 1.05f) + (FieldLand.Unit(c * 100 + m, 0, 21) - 0.5f) * 0.12f;
                Soldier s = AddSoldier(co, side, BattleRole.Rank, false, m + 2, FieldLand.Point(x, z), facingYaw + (FieldLand.Unit(c * 100 + m, 1, 22) - 0.5f) * 0.06f, ref nextObjId, ref nextWeaponId, ref nextFlagId);
                // Deterministic trickle of falls over the 10-minute battle (~30% fall over 600 s).
                float roll = FieldLand.Unit(c * 100 + m, blue ? 1 : 2, 29);
                if (roll < 0.30f) s.FallTime = 18f + (roll / 0.30f) * 560f;
            }
            if (!isWestFlank) eastCursorX += width + 4.8f;
        }
    }

    private void BuildCampReserves(BattleSide side, Vector2 campOrigin, float facingYaw, ref ulong nextObjId, ref ulong nextWeaponId, ref ulong nextFlagId)
    {
        bool blue = side == BattleSide.Blue;
        float rowDir = blue ? 1f : -1f;
        for (int r = 0; r < ReserveCompaniesPerSide; r++)
        {
            // Lay out 5 reserve companies in two clean columns of rows behind each camp.
            int col = r % 3;
            int depthRow = r / 3;
            float cx = campOrigin.X + (col - 1) * 30f;
            float cz = campOrigin.Y + rowDir * (depthRow * 14f);
            Company co = AddCompany(side, isMelee: false, isGunCrew: false, isReserve: true, FieldLand.Point(cx, cz), facingYaw, (r * 3.1f) % VolleyCycle);
            co.ReserveRowIndex = r;

            int files = 19; // 2 ranks × 19 + officer + flag = 40
            float spacing = 0.90f;
            float startX = cx - files * spacing * 0.5f;
            AddSoldier(co, side, BattleRole.Officer, true, 0, FieldLand.Point(cx + 8f, cz - rowDir * 1.4f), facingYaw, ref nextObjId, ref nextWeaponId, ref nextFlagId);
            AddSoldier(co, side, BattleRole.FlagBearer, true, 1, FieldLand.Point(cx, cz + rowDir * 2.0f), facingYaw, ref nextObjId, ref nextWeaponId, ref nextFlagId);
            for (int m = 0; m < ReserveCompanySize - 2; m++)
            {
                int rank = m / files;
                int file = m % files;
                float x = startX + (file + 0.5f) * spacing;
                float z = cz + rowDir * (rank * 1.10f);
                AddSoldier(co, side, BattleRole.Reserve, true, m + 2, FieldLand.Point(x, z), facingYaw, ref nextObjId, ref nextWeaponId, ref nextFlagId);
            }
        }
    }

    private Company AddCompany(BattleSide side, bool isMelee, bool isGunCrew, bool isReserve, Vector3 anchor, float facingYaw, float phaseOffset)
    {
        Company co = new()
        {
            Id = companies.Count,
            Side = side,
            IsMelee = isMelee,
            IsGunCrew = isGunCrew,
            IsReserve = isReserve,
            FirstSoldier = soldiers.Count,
            Anchor = anchor,
            Centre = anchor,
            FacingYaw = facingYaw,
            PhaseOffset = phaseOffset,
        };
        companies.Add(co);
        return co;
    }

    private Soldier AddSoldier(Company co, BattleSide side, BattleRole role, bool isReserve, int slot, Vector3 home, float yaw, ref ulong nextObjId, ref ulong nextWeaponId, ref ulong nextFlagId)
    {
        int idx = soldiers.Count;
        Soldier s = new()
        {
            Index = idx,
            ObjectId = nextObjId++,
            WeaponObjectId = nextWeaponId++,
            FlagObjectId = role == BattleRole.FlagBearer ? nextFlagId++ : 0,
            Side = side,
            Role = role,
            IsReserve = isReserve,
            CompanyId = co.Id,
            SlotInCompany = slot,
            Variant = (idx + co.Id) & 1,
            Scale = 0.96f + 0.08f * FieldLand.Unit(idx, co.Id, 5),
            Home = home,
            Position = home,
            Yaw = yaw,
            Act = isReserve ? SoldierAct.Stand : SoldierAct.Load,
            ActPhase = FieldLand.Unit(idx, co.Id, 6),
        };
        soldiers.Add(s);
        co.Count++;
        return s;
    }

    /// <summary>Forces an immediate volley from all front-line companies (for visual inspection / developer menu).</summary>
    internal void TriggerImmediateVolley(PowderField powder, bool emitParticles = true)
    {
        for (int c = 0; c < companies.Count; c++)
        {
            Company co = companies[c];
            if (co.IsMelee || co.IsGunCrew || co.IsReserve) continue;
            int rankFired = 0;
            for (int i = 0; i < co.Count; i++)
            {
                Soldier s = soldiers[co.FirstSoldier + i];
                if (s.Role != BattleRole.Rank || Time >= s.FallTime) continue;
                bool emitSectionCloud = (rankFired % SmokeSectionSize) == 0;
                FireMusket(s, co, powder, emitParticles, emitSectionCloud, SmokeSectionSize);
                s.FireCount++;
                s.LastFiredAt = Time;
                rankFired++;
            }
            co.VolleysFired++;
            TotalVolleysFired++;
        }
    }

    /// <summary>Immediately dispatches the next camp reserve company to march forward into its own distinct formation slot behind the line.</summary>
    internal bool DispatchNextRelief()
    {
        BattleSide side = (nextReliefToggle++ & 1) == 0 ? BattleSide.Blue : BattleSide.Red;
        for (int c = 0; c < companies.Count; c++)
        {
            Company co = companies[c];
            if (!co.IsReserve || co.Side != side || co.MarchingIn) continue;
            co.MarchingIn = true;
            co.MarchProgress = 0f;
            // Assign each of the 5 reserve companies per side a distinct, non-overlapping support slot (3 in 2nd line, 2 in 3rd line).
            int slot = co.ReserveRowIndex;
            float sideSign = side == BattleSide.Blue ? 1f : -1f;
            float baseZ = side == BattleSide.Blue ? FieldLand.BlueLine.Y : FieldLand.RedLine.Y;
            float targetX = slot < 3 ? (slot - 1) * 30f + 16f : (slot - 3) * 32f + 2f;
            float targetZ = baseZ + sideSign * (slot < 3 ? 14f : 26f);
            co.ReliefTarget = FieldLand.Point(targetX, targetZ);
            ReliefsDispatched++;
            return true;
        }
        return false;
    }

    /// <summary>Advances the fixed battle timeline by <paramref name="seconds"/>.</summary>
    internal void Step(float seconds, PowderField powder, bool emitParticles = true, bool emitSmoke = true)
    {
        if (seconds <= 0f) return;
        Time += seconds;

        // 1. 12-pounder gun on the 400 m hill: fires every 21 s with recoil, run-up, 2,400 g smoke plume & impact.
        if (Time >= nextGunShot)
        {
            gunRounds++;
            lastGunShot = Time;
            nextGunShot = Time + GunCycle;
            Vector3 dir = new(MathF.Sin(GunYaw), 0.03f, -MathF.Cos(GunYaw));
            dir = Vector3.Normalize(dir);
            Vector3 muzzle = FieldLand.Point(FieldLand.GunHill.X, FieldLand.GunHill.Y, 1.08f) + dir * 1.45f;
            powder.Fire(muzzle, dir, emitSmoke ? PowderField.GunGrams : 0f, 3.4f, light: emitParticles, particles: emitParticles, emitSmoke: emitSmoke);
            Vector3 impact = FieldLand.Point(
                (FieldLand.Unit(gunRounds, 1, 41) - 0.5f) * 45f,
                FieldLand.RedLine.Y + (FieldLand.Unit(gunRounds, 2, 42) - 0.5f) * 18f);
            pendingBalls.Add((Time + Vector3.Distance(muzzle, impact) / 330f, impact));
        }

        double sinceShot = Time - lastGunShot;
        float recoilBack = 0f;
        if (sinceShot >= 0 && sinceShot < GunRunUpAfter + GunRunUpSeconds)
        {
            recoilBack = sinceShot < GunRecoilSeconds
                ? GunRecoilDist * MathF.Sqrt((float)(sinceShot / GunRecoilSeconds))
                : GunRecoilDist * (1f - Math.Clamp((float)((sinceShot - GunRunUpAfter) / GunRunUpSeconds), 0f, 1f));
        }
        Vector2 backDir = new(-MathF.Sin(GunYaw), MathF.Cos(GunYaw));
        GunPosition = FieldLand.Point(FieldLand.GunHill.X + backDir.X * recoilBack, FieldLand.GunHill.Y + backDir.Y * recoilBack);

        for (int i = pendingBalls.Count - 1; i >= 0; i--)
        {
            if (pendingBalls[i].At <= Time)
            {
                if (emitParticles) powder.Strike(pendingBalls[i].Where, 2.2f);
                pendingBalls.RemoveAt(i);
            }
        }

        // 2. Periodic reserve reliefs marching out of camps into distinct support-line slots.
        if (Time >= nextReliefAt)
        {
            DispatchNextRelief();
            nextReliefAt += ReliefEvery;
        }

        // 3. Step every company & soldier deterministically (coordinated opposing melee pairs run once per step).
        StepMeleePairs();
        for (int c = 0; c < companies.Count; c++)
        {
            Company co = companies[c];
            if (co.IsGunCrew)
            {
                StepGunCrew(co, sinceShot);
                continue;
            }
            if (co.IsMelee)
            {
                StepMeleeUnpaired(co);
                continue;
            }
            if (co.IsReserve)
            {
                StepReserveCompany(co, seconds);
                continue;
            }
            StepFrontCompany(co, powder, emitParticles, emitSmoke);
        }
    }

    private void StepGunCrew(Company co, double sinceShot)
    {
        for (int i = 0; i < co.Count; i++)
        {
            Soldier s = soldiers[co.FirstSoldier + i];
            s.Act = sinceShot is >= 0 and < 3.5 ? SoldierAct.Waver : sinceShot is >= 3.5 and < 18.0 ? SoldierAct.Load : SoldierAct.Aim;
            s.ActPhase = (float)((Time * 0.25 + i * 0.19) % 1.0);
        }
    }

    private void StepMeleeUnpaired(Company co)
    {
        // FlagBearer (slot 1) holds the standard upright; rear melee support ranks (slots 8..19) press forward in
        // Ready/Guard/over-shoulder bayonet thrust stances without phantom hit reactions from distant opponents.
        for (int i = 0; i < co.Count; i++)
        {
            Soldier s = soldiers[co.FirstSoldier + i];
            if (s.MeleeOpponentIndex >= 0) continue;
            if (s.Role == BattleRole.FlagBearer)
            {
                s.Act = SoldierAct.Stand;
                s.ActPhase = (float)((Time * 0.25 + i * 0.17) % 1.0);
                continue;
            }

            double period = 2.8 + FieldLand.Unit(s.Index, co.Id, 77) * 1.1;
            double clock = Time + FieldLand.Unit(s.Index, co.Id, 78) * period;
            int cycle = (int)Math.Floor(clock / period);
            double into = clock - cycle * period;

            MeleeIntent wanted = into < 1.35
                ? ((cycle + s.SlotInCompany) % 3 == 0 ? MeleeIntent.Attack : MeleeIntent.Guard)
                : MeleeIntent.Ready;
            if (wanted != s.MeleeAction || (wanted == MeleeIntent.Attack && cycle != s.MeleeBoutSequence))
            {
                s.MeleeBoutSequence = cycle;
                s.MeleeAction = wanted;
                s.MeleeAttackKind = 0; // Bayonet Thrust over front-rank shoulders
                s.MeleeActionToken++;
            }
            s.Act = SoldierAct.Melee;
            s.ActPhase = (float)((Time * 0.45 + i * 0.31) % 1.0);
        }
    }

    private void StepMeleePairs()
    {
        for (int p = 0; p < meleePairs.Count; p++)
        {
            MeleePair pair = meleePairs[p];
            Soldier blue = soldiers[pair.BlueIndex];
            Soldier red = soldiers[pair.RedIndex];

            // Check if either fighter has a scheduled finishing casualty window: the living opponent launches
            // an unmistakable finishing strike whose connect beat triggers Stagger -> Fall on the victim!
            Soldier? victim = null;
            Soldier? killer = null;
            if (float.IsFinite(blue.FallTime) && Time >= blue.FallTime - MeleeAttackConnectSeconds)
            {
                victim = blue;
                killer = red;
            }
            else if (float.IsFinite(red.FallTime) && Time >= red.FallTime - MeleeAttackConnectSeconds)
            {
                victim = red;
                killer = blue;
            }

            if (victim is not null && killer is not null)
            {
                double sinceFinishStart = Time - (victim.FallTime - MeleeAttackConnectSeconds);
                if (!pair.FinishingAttackStarted)
                {
                    pair.FinishingAttackStarted = true;
                    killer.MeleeBoutSequence++;
                    killer.MeleeAttackKind = (byte)(pair.PairId % 3);
                    killer.MeleeAction = MeleeIntent.Attack;
                    killer.MeleeActionToken++;
                    killer.Act = SoldierAct.Melee;
                }

                if (Time >= victim.FallTime)
                {
                    if (!pair.FinishingConnectResolved)
                    {
                        pair.FinishingConnectResolved = true;
                        victim.MeleeBoutSequence++;
                        victim.MeleeAction = MeleeIntent.FinishingFall;
                        victim.MeleeActionToken++;
                        victim.IsFinishingFall = true;
                    }
                    victim.Act = SoldierAct.Fall;
                    // Hold upright briefly during Stagger (0..MeleeFinishingStaggerSeconds), then lay flat during Fall (0.85 s).
                    victim.ActPhase = Math.Clamp((float)((Time - victim.FallTime - MeleeFinishingStaggerSeconds) / 0.85), 0f, 1f);
                }
                else
                {
                    victim.Act = SoldierAct.Melee;
                    if (victim.MeleeAction != MeleeIntent.Ready)
                    {
                        victim.MeleeAction = MeleeIntent.Ready;
                        victim.MeleeActionToken++;
                    }
                }

                // After finishing blow follow-through completes, killer stays alert in Ready/Guard stance.
                if (sinceFinishStart >= MeleeAttackDurationSeconds)
                {
                    if (killer.MeleeAction != MeleeIntent.Guard)
                    {
                        killer.MeleeAction = MeleeIntent.Guard;
                        killer.MeleeActionToken++;
                    }
                }
                killer.Act = SoldierAct.Melee;
                killer.ActPhase = (float)((Time * 0.45 + killer.Index * 0.31) % 1.0);
                continue;
            }

            // Coordinated live bout between Blue and Red: alternating turns driven by a shared pair clock.
            double clock = Time + pair.PhaseOffset;
            int boutIndex = (int)Math.Floor(clock / pair.BeatPeriod);
            double into = clock - boutIndex * pair.BeatPeriod;

            bool blueAttacks = (boutIndex & 1) == 0;
            Soldier attacker = blueAttacks ? blue : red;
            Soldier defender = blueAttacks ? red : blue;
            bool defenderBlocks = FieldLand.Unit(pair.PairId, boutIndex, 75) < 0.45f;

            if (boutIndex != pair.LastBoutIndex)
            {
                pair.LastBoutIndex = boutIndex;
                pair.ConnectResolved = false;

                attacker.MeleeBoutSequence = boutIndex;
                attacker.MeleeAttackKind = (byte)((pair.PairId + boutIndex) % 3); // 0=Thrust, 1=Cut-Right, 2=Cut-Above
                attacker.MeleeAction = MeleeIntent.Attack;
                attacker.MeleeActionToken++;

                defender.MeleeBoutSequence = boutIndex;
                defender.MeleeAction = defenderBlocks ? MeleeIntent.Guard : MeleeIntent.Ready;
                defender.MeleeActionToken++;
            }

            // Attacker finishes strike after MeleeAttackDurationSeconds and returns to Ready before next bout.
            if (into >= MeleeAttackDurationSeconds && attacker.MeleeAction == MeleeIntent.Attack)
            {
                attacker.MeleeAction = MeleeIntent.Ready;
                attacker.MeleeActionToken++;
            }

            if (defenderBlocks)
            {
                // Defender holds Guard across the incoming strike, then returns to Ready.
                if (into >= MeleeGuardEndSeconds && defender.MeleeAction == MeleeIntent.Guard)
                {
                    defender.MeleeAction = MeleeIntent.Ready;
                    defender.MeleeActionToken++;
                }
            }
            else
            {
                // Unblocked blow connects right inside the attacker's active strike third -> triggers coordinated hit reaction!
                if (into >= MeleeAttackConnectSeconds && !pair.ConnectResolved)
                {
                    pair.ConnectResolved = true;
                    byte reactKind = (byte)((pair.PairId + boutIndex) & 3); // 0=Flinch, 1=Stagger, 2=Stagger-Left, 3=Stagger-Right
                    defender.HitReactionKind = reactKind;
                    defender.HitReactionCount++;
                    defender.MeleeAction = reactKind == 0 ? MeleeIntent.HitFlinch : MeleeIntent.HitStagger;
                    defender.MeleeActionToken++;
                }
                else if (into >= MeleeHitReactionEndSeconds && defender.MeleeAction is MeleeIntent.HitFlinch or MeleeIntent.HitStagger)
                {
                    defender.MeleeAction = MeleeIntent.Ready;
                    defender.MeleeActionToken++;
                }
            }

            attacker.Act = SoldierAct.Melee;
            attacker.ActPhase = (float)((Time * 0.45 + attacker.Index * 0.31) % 1.0);
            defender.Act = defender.MeleeAction is MeleeIntent.HitFlinch or MeleeIntent.HitStagger ? SoldierAct.Waver : SoldierAct.Melee;
            defender.ActPhase = (float)((Time * 0.45 + defender.Index * 0.31) % 1.0);
        }
    }

    private void StepReserveCompany(Company co, float seconds)
    {
        if (!co.MarchingIn)
        {
            for (int i = 0; i < co.Count; i++)
            {
                Soldier s = soldiers[co.FirstSoldier + i];
                s.Act = SoldierAct.Stand;
            }
            return;
        }
        float totalDist = Vector3.Distance(co.Anchor, co.ReliefTarget);
        float delta = totalDist > 0.1f ? (MarchSpeed * seconds) / totalDist : 1f;
        co.MarchProgress = Math.Min(1f, co.MarchProgress + delta);
        Vector3 offset = (co.ReliefTarget - co.Anchor) * co.MarchProgress;
        co.Centre = FieldLand.Point(co.Anchor.X + offset.X, co.Anchor.Z + offset.Z);
        bool arrived = co.MarchProgress >= 0.999f;
        for (int i = 0; i < co.Count; i++)
        {
            Soldier s = soldiers[co.FirstSoldier + i];
            s.IsMarchingRelief = !arrived;
            float x = s.Home.X + offset.X;
            float z = s.Home.Z + offset.Z;
            s.Position = FieldLand.Point(x, z);
            s.Act = arrived ? SoldierAct.Load : SoldierAct.March;
            s.ActPhase = (float)((Time * 1.15 + (i & 3) * 0.08) % 1.0);
        }
    }

    private void StepFrontCompany(Company co, PowderField powder, bool emitParticles, bool emitSmoke)
    {
        double local = Time + co.PhaseOffset;
        int volleyIndex = (int)Math.Floor(local / VolleyCycle);
        double into = local - volleyIndex * VolleyCycle;
        bool aiming = into >= VolleyCycle - AimLead - Straggle - 0.5 && into < VolleyCycle - 0.2;
        bool firingWindow = into >= VolleyCycle - Straggle - 0.5 && into < VolleyCycle - 0.2;
        bool anyFiredNow = false;

        for (int i = 0; i < co.Count; i++)
        {
            Soldier s = soldiers[co.FirstSoldier + i];
            if (Time >= s.FallTime)
            {
                s.Act = SoldierAct.Fall;
                s.ActPhase = Math.Clamp((float)((Time - s.FallTime) / 0.85), 0f, 1f);
                continue;
            }
            if (s.Role == BattleRole.FlagBearer)
            {
                s.Act = Time < s.WaverUntil ? SoldierAct.Waver : SoldierAct.Stand;
                continue;
            }
            if (s.Role == BattleRole.Officer)
            {
                s.Act = aiming ? SoldierAct.Aim : SoldierAct.Stand;
                continue;
            }
            if (firingWindow && s.LastVolleyFired < volleyIndex)
            {
                float late = Straggle * MathF.Pow(FieldLand.Unit(s.Index, volleyIndex, 31), 3f);
                if (into >= VolleyCycle - Straggle - 0.5 + late)
                {
                    s.LastVolleyFired = volleyIndex;
                    s.FireCount++;
                    s.LastFiredAt = Time;
                    // Batch 1 heavy smoke cloud per SmokeSectionSize (6) muskets instead of 1 tiny puff per man so the
                    // Engine's 384-cloud cap fills the valley and melee instead of evicting clouds immediately.
                    int rankSlot = Math.Max(0, s.SlotInCompany - 2);
                    bool emitSectionCloud = emitSmoke && (rankSlot % SmokeSectionSize) == 0;
                    int sectionMen = Math.Min(SmokeSectionSize, Math.Max(1, co.Count - 2 - (rankSlot / SmokeSectionSize) * SmokeSectionSize));
                    FireMusket(s, co, powder, emitParticles, emitSectionCloud, sectionMen);
                    anyFiredNow = true;
                }
            }
            if (Time < s.WaverUntil)
            {
                s.Act = SoldierAct.Waver;
            }
            else if (aiming)
            {
                s.Act = SoldierAct.Aim;
                s.ActPhase = Math.Clamp((float)((into - (VolleyCycle - AimLead - Straggle - 0.5)) / AimLead), 0.15f, 0.85f);
            }
            else
            {
                s.Act = SoldierAct.Load;
                s.ActPhase = (float)((Time * 0.25 + FieldLand.Unit(s.Index, 0, 35)) % 1.0);
            }
        }

        if (anyFiredNow)
        {
            co.VolleysFired++;
            TotalVolleysFired++;
            // Cause a short deterministic waver ripple on an opposing front company.
            for (int other = 0; other < companies.Count; other++)
            {
                Company opp = companies[other];
                if (opp.Side == co.Side || opp.IsMelee || opp.IsGunCrew || opp.IsReserve) continue;
                if (MathF.Abs(opp.Anchor.X - co.Anchor.X) > 36f) continue;
                for (int j = 0; j < opp.Count; j++)
                {
                    if (FieldLand.Unit(opp.FirstSoldier + j, volleyIndex, 39) < 0.18f)
                    {
                        Soldier target = soldiers[opp.FirstSoldier + j];
                        target.WaverUntil = (float)Time + 1.8f;
                        target.HitReactionCount++;
                        target.HitReactionKind = (byte)((target.Index + volleyIndex) & 1); // Flinch or Stagger
                    }
                }
            }
        }
    }

    private static void FireMusket(Soldier s, Company co, PowderField powder, bool emitParticles, bool emitSectionCloud, int sectionMen)
    {
        float jitterX = (FieldLand.Unit(s.Index, co.VolleysFired, 51) - 0.5f) * 0.10f;
        float jitterY = (FieldLand.Unit(s.Index, co.VolleysFired, 52) - 0.4f) * 0.04f;
        Vector3 dir = Vector3.Normalize(new Vector3(MathF.Sin(s.Yaw) + jitterX, jitterY, -MathF.Cos(s.Yaw)));
        Vector3 muzzle = s.Position + Vector3.UnitY * MuzzleHeight + dir * MuzzleReach;
        bool light = emitParticles && (s.SlotInCompany % 8 == 0);
        bool particles = emitParticles && (s.SlotInCompany % 2 == 0);
        float grams = emitSectionCloud ? sectionMen * PowderField.SectionMusketGrams : 0f;
        powder.Fire(muzzle, dir, grams, 0.85f, light, particles, emitSmoke: emitSectionCloud);
    }
}
