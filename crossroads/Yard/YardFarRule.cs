using System.Numerics;
using RustyWorlds.Actors;

namespace Crossroads.Yard;

/// <summary>
/// Calibrated odds and cadence for the counted far-away Watch vs. Raiders rule (<see cref="YardFarRule"/>).
/// Sides, places, and cover are left out far away, and their worth goes into these numbers (docs/minds.md).
/// Measured against 100 seeded near fights; re-fit whenever near blows, speeds, or morale change.
/// </summary>
internal readonly record struct YardFarValues(
    float MeleeHitChance,
    float ArcherHitChance,
    float LeaderHitBonus,
    float FlankBonus,
    float WaveringPenalty,
    float MeleeIntervalScale,
    float ArcherIntervalScale,
    float IntervalJitter,
    float MoveScale,
    float ShortBladeDamage)
{
    /// <summary>Measured values fitted against 100 seeded Watch vs. Raiders near fights.</summary>
    internal static readonly YardFarValues Measured = new(
        MeleeHitChance: .72f,
        ArcherHitChance: .74f,
        LeaderHitBonus: .03f,
        FlankBonus: .04f,
        WaveringPenalty: .10f,
        MeleeIntervalScale: 1.22f,
        ArcherIntervalScale: 1.02f,
        IntervalJitter: .24f,
        MoveScale: .76f,
        ShortBladeDamage: 7f);
}

/// <summary>Summary outcome of a Watch vs. Raiders fight, for near-vs-far statistical parity checks.</summary>
internal readonly record struct YardWatchOutcome(
    ulong Seed,
    string Winner,
    double Duration,
    int WatchFallen,
    int WatchFled,
    int WatchYielded,
    int RaiderFallen,
    int RaiderFled,
    int RaiderYielded,
    int ArrowsSpent,
    int FarMoments);

/// <summary>
/// Counted far-away simulation for Minds 5 (docs/minds.md "Two sides without you", docs/far-fights.md).
/// Advances a Watch vs. Raiders fight at discrete moments on the clock without bodies, swings, or turn throttling.
/// Only three things count: <see cref="Courage"/> with the exact same reasons, whether each side's leader stands,
/// and who goes for whom — using the exact same per-person wounds, arrows, and saved <see cref="Dice"/> as near play.
/// </summary>
internal sealed class YardFarRule
{
    /// <summary>Discrete clock beat while the off-screen fight is still active, in seconds.</summary>
    internal const double MomentStep = 0.5;

    /// <summary>Seconds after the watch wins before yielded raiders are escorted and bound at the well.</summary>
    internal const double BindCaptivesDelay = 15.0;

    private readonly List<(double DueAt, YardFighter Attacker, YardFighter Target, float Damage, bool IsArrow)> pendingHits = [];
    private readonly Dictionary<ulong, int> attackerCount = [];

    internal YardFarValues Values { get; set; } = YardFarValues.Measured;

    /// <summary>
    /// Advances one discrete moment (<paramref name="dt"/> seconds) of the far fight on the clock.
    /// Costs zero work once the fight has settled and all fleeing fighters have escaped down the road.
    /// </summary>
    internal void StepMoment(YardFight fight, double dt)
    {
        if (dt <= 0) return;
        float seconds = (float)dt;
        IReadOnlyList<YardFighter> fighters = fight.Fighters;

        // 1. Advance fleeing & help-fetching fighters along their road exit vector.
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter f = fighters[i];
            if (!f.Alive) continue;
            if (f.Bout == YardBout.Runs)
            {
                f.BoutFor += seconds;
                AdvanceFleeingFar(fight, f, seconds);
            }
            else if (f.Bout == YardBout.FetchesHelp)
            {
                f.BoutFor += seconds;
                AdvanceFetchHelpFar(fight, f, seconds);
            }
            else if (f.Bout == YardBout.Escaped && f.FledAt is not null)
            {
                // Still travelling along the road away from the farmyard!
                f.FledDistance += f.Spec.WalkSpeed * seconds;
            }
        }

        // If the fight already has a winner, only aftermath binding & road travel remain.
        if (fight.Winner is not null)
        {
            fight.TrySettleWatchAftermath();
            return;
        }

        // 2. Who goes for whom — exact same targeting rule as near mode (never targets yielded foes).
        attackerCount.Clear();
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter f = fighters[i];
            if (!f.Alive || f.Bout != YardBout.Fights) continue;
            YardFighter? foe = fight.PickWatchTarget(f, attackerCount);
            f.FocusTargetId = foe?.NumericId ?? 0;
            if (foe is not null)
                attackerCount[foe.NumericId] = attackerCount.GetValueOrDefault(foe.NumericId) + 1;
        }

        // 3. Scalar/2D approach toward chosen target (no bodies/WalkGrid; keeps real yard positions accurate for seamless return!).
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter f = fighters[i];
            if (!f.Alive || f.Bout != YardBout.Fights || f.FocusTargetId == 0) continue;
            YardFighter? target = fight.Find(f.FocusTargetId);
            if (target is null || !target.Alive) continue;

            Vector3 delta = (target.Feet - f.Feet) with { Y = 0f };
            float dist = delta.Length();
            if (dist > 1e-4f) f.Yaw = RustyWorlds.Walking.Facing.Yaw(delta, f.Yaw);

            if (f.EffectiveRanged)
            {
                // Archer tries to stay back around preferred range while keeping inside the yard.
                if (dist < 5.5f && dist > 1e-3f)
                {
                    Vector3 away = -delta / dist;
                    MoveFarClamped(f, f.Feet + away * (f.Spec.WalkSpeed * Values.MoveScale * seconds));
                }
            }
            else if (dist > f.Spec.PreferredRange)
            {
                float move = MathF.Min(dist - f.Spec.PreferredRange, f.Spec.WalkSpeed * Values.MoveScale * seconds);
                if (move > 0f && dist > 1e-3f)
                    MoveFarClamped(f, f.Feet + (delta / dist) * move);
            }
        }

        // 4. Courage with the EXACT same reasons & thresholds as near play, plus leader-standing check.
        StepFarMorale(fight, seconds);

        // Watch runner for help: if watch has a standing leader, is not winning, has >= 2 active fighters, and hasn't sent help yet.
        fight.TryAssignFarWatchFetchHelp();

        // 5. Simultaneous discrete blows / shots for every fighter whose NextFarAt moment is due!
        bool raidersLeaderStands = fight.HasStandingLeader("raiders");
        bool watchLeaderStands = fight.HasStandingLeader("watch");
        pendingHits.Clear();

        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter f = fighters[i];
            if (!f.Alive || f.Bout != YardBout.Fights || f.FocusTargetId == 0) continue;
            if (fight.Clock + 1e-6 < f.NextFarAt) continue;

            YardFighter? target = fight.Find(f.FocusTargetId);
            if (target is null || !target.Alive || target.Bout != YardBout.Fights) continue;

            bool leaderStands = f.Side == "raiders" ? raidersLeaderStands : watchLeaderStands;
            float leaderBonus = leaderStands ? Values.LeaderHitBonus : 0f;
            float waverPenalty = f.Wavering ? Values.WaveringPenalty : 0f;

            if (f.EffectiveRanged)
            {
                float dist = Vector3.Distance(f.Feet, target.Feet);
                if (dist > 16.5f) continue;

                // Spend a real arrow from the archer's quiver!
                f.ArrowsLeft--;
                fight.RecordFarShot();

                double dueAt = f.NextFarAt;
                float hitChance = Math.Clamp(Values.ArcherHitChance + leaderBonus - waverPenalty, .10f, .92f);
                if (f.CombatDice.Next() < hitChance)
                    pendingHits.Add((dueAt, f, target, f.Spec.AttackDamage, true));

                double baseInterval = (f.Spec.AttackWarning + f.Spec.AttackRecovery + f.Spec.AttackCooldown) * Values.ArcherIntervalScale;
                double waverMul = f.Wavering ? 1.35 : 1.0;
                f.NextFarAt = fight.Clock + baseInterval * waverMul + f.CombatDice.Next() * Values.IntervalJitter;
            }
            else
            {
                float dist = Vector3.Distance(f.Feet, target.Feet);
                if (dist > f.EffectiveMeleeReach + .55f) continue;

                double dueAt = f.NextFarAt;
                int attackersOnTarget = attackerCount.GetValueOrDefault(target.NumericId);
                float flankBonus = attackersOnTarget > 1 ? Values.FlankBonus * Math.Min(2, attackersOnTarget - 1) : 0f;
                float hitChance = Math.Clamp(Values.MeleeHitChance + leaderBonus + flankBonus - waverPenalty, .15f, .95f);
                float dmg = f.Spec.IsRanged ? Values.ShortBladeDamage : f.Spec.AttackDamage;
                if (f.CombatDice.Next() < hitChance)
                    pendingHits.Add((dueAt, f, target, dmg, false));

                double baseInterval = (f.Spec.AttackWarning + f.Spec.AttackStrike + f.Spec.AttackRecovery + f.Spec.AttackCooldown) * Values.MeleeIntervalScale;
                double waverMul = f.Wavering ? 1.35 : 1.0;
                f.NextFarAt = fight.Clock + baseInterval * waverMul + f.CombatDice.Next() * Values.IntervalJitter;
            }
        }

        // Apply queued hits in chronological order of each fighter's exact due moment so a fighter felled earlier in the beat does not land a simultaneous posthumous blow.
        if (pendingHits.Count > 1)
            pendingHits.Sort(static (a, b) => a.DueAt.CompareTo(b.DueAt));
        for (int i = 0; i < pendingHits.Count; i++)
        {
            var (_, attacker, target, damage, isArrow) = pendingHits[i];
            if (!target.Alive) continue;
            if (!isArrow && !attacker.Alive) continue;
            fight.ApplyWatchDamage(target, damage, attacker.NumericId);
        }

        // Re-check morale witnesses immediately if someone just fell, and check if one side won.
        StepFarMorale(fight, 0f);
        fight.CheckWatchWinner();
        fight.TrySettleWatchAftermath();
    }

    /// <summary>
    /// Fast-forwards post-settlement time (e.g., an hour away) analytically with zero per-tick cost:
    /// finishes any in-progress flight to the road, advances fled travelers along the road, and binds captives at the well.
    /// </summary>
    internal void AdvanceSettled(YardFight fight, double remainingSeconds)
    {
        if (remainingSeconds <= 0) return;
        IReadOnlyList<YardFighter> fighters = fight.Fighters;
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter f = fighters[i];
            if (!f.Alive) continue;

            if (f.Bout == YardBout.Runs)
            {
                float distToExit = Vector3.Distance(f.Feet, YardMap.OutsideGate);
                double timeToExit = distToExit / MathF.Max(.5f, f.Spec.RunSpeed);
                if (remainingSeconds >= timeToExit)
                {
                    f.FledDistance += distToExit + (float)((remainingSeconds - timeToExit) * f.Spec.WalkSpeed);
                    f.Feet = YardMap.OutsideGate;
                    f.Bout = YardBout.Escaped;
                    f.BoutFor += (float)remainingSeconds;
                }
                else
                {
                    AdvanceFleeingFar(fight, f, (float)remainingSeconds);
                    f.BoutFor += (float)remainingSeconds;
                }
            }
            else if (f.Bout == YardBout.FetchesHelp)
            {
                float distToExit = Vector3.Distance(f.Feet, YardMap.OutsideGate);
                double timeToExit = distToExit / MathF.Max(.5f, f.Spec.RunSpeed);
                if (remainingSeconds >= timeToExit)
                {
                    f.FledDistance += distToExit + (float)((remainingSeconds - timeToExit) * f.Spec.WalkSpeed);
                    f.Feet = YardMap.OutsideGate;
                    f.FetchedHelp = true;
                    f.Bout = YardBout.Escaped;
                    f.BoutFor += (float)remainingSeconds;
                }
                else
                {
                    AdvanceFetchHelpFar(fight, f, (float)remainingSeconds);
                    f.BoutFor += (float)remainingSeconds;
                }
            }
            else if (f.Bout == YardBout.Escaped && f.FledAt is not null)
            {
                f.FledDistance += (float)(remainingSeconds * f.Spec.WalkSpeed);
            }
        }
        fight.TrySettleWatchAftermath();
    }

    private static void StepFarMorale(YardFight fight, float seconds)
    {
        IReadOnlyList<YardFighter> fighters = fight.Fighters;
        for (int i = 0; i < fighters.Count; i++)
        {
            YardFighter witness = fighters[i];
            if (!witness.Alive || witness.Bout == YardBout.Escaped) continue;

            if (seconds > 0f)
            {
                witness.BoutFor += seconds;
                witness.Heart.Step(seconds, isSafe: false);
            }

            // Witness fallen / broken allies on same side (delay takes effect on the next beat, matching near).
            for (int j = 0; j < fighters.Count; j++)
            {
                YardFighter other = fighters[j];
                if (other.NumericId == witness.NumericId || other.Side != witness.Side) continue;
                bool isLost = !other.Alive || other.Bout is YardBout.Runs or YardBout.Yields or YardBout.Escaped;
                if (!isLost || witness.KnownLosses.Contains(other.NumericId)) continue;

                witness.KnownLosses.Add(other.NumericId);
                Loss loss = !other.Alive ? Loss.Fell : Loss.Ran;
                witness.Heart.Sees(loss, .25f);
                if (other.IsLeader && !witness.KnowsLeaderFell)
                {
                    witness.KnowsLeaderFell = true;
                    witness.Heart.Sees(Loss.Leader, .25f);
                }
            }

            Worth heartWorth = fight.EvaluateHeart(witness, isFar: true);
            if (witness.Heart.Look(heartWorth))
                fight.EmitFarHeartChange(witness);

            if (witness.Heart.Is == Heart.Broken && witness.Bout is YardBout.Fights or YardBout.FetchesHelp)
                fight.BreakWatchFighter(witness);
            else if (witness.Bout == YardBout.Runs && witness.Spec.CanYield && witness.BoutFor > .8f && fight.IsCorneredWatch(witness))
                fight.YieldWatchFighter(witness);
        }
    }

    private static void AdvanceFleeingFar(YardFight fight, YardFighter f, float seconds)
    {
        Vector3 exit = f.FledDir.LengthSquared() > 1e-4f
            ? YardMap.OutsideGate
            : YardMap.OutsideGate;
        Vector3 delta = (exit - f.Feet) with { Y = 0f };
        float dist = delta.Length();
        float step = f.Spec.RunSpeed * seconds;
        f.FledDistance += step;
        if (dist <= step || f.Feet.Z >= YardMap.HalfZ + 1.8f)
        {
            f.Feet = YardMap.OutsideGate;
            f.Bout = YardBout.Escaped;
            fight.EmitFarEscaped(f);
            return;
        }
        Vector3 dir = delta / dist;
        f.FledDir = dir;
        f.Feet += dir * step;
        f.Walked += step;
        f.Yaw = RustyWorlds.Walking.Facing.Yaw(dir, f.Yaw);
    }

    private static void AdvanceFetchHelpFar(YardFight fight, YardFighter f, float seconds)
    {
        Vector3 delta = (YardMap.OutsideGate - f.Feet) with { Y = 0f };
        float dist = delta.Length();
        float step = f.Spec.RunSpeed * seconds;
        f.FledDistance += step;
        if (dist <= step || f.Feet.Z >= YardMap.HalfZ + 1.8f)
        {
            f.Feet = YardMap.OutsideGate;
            f.FetchedHelp = true;
            f.FledAt ??= fight.Clock;
            f.Bout = YardBout.Escaped;
            fight.EmitFarEscaped(f);
            return;
        }
        Vector3 dir = delta / dist;
        f.FledDir = dir;
        f.Feet += dir * step;
        f.Walked += step;
        f.Yaw = RustyWorlds.Walking.Facing.Yaw(dir, f.Yaw);
    }

    private static void MoveFarClamped(YardFighter f, Vector3 next)
    {
        // Keep fighters inside the open central farmyard and out of the barn footprint so returning near never puts anyone inside a wall.
        float x = Math.Clamp(next.X, -YardMap.HalfX + 1.1f, YardMap.HalfX - 1.1f);
        float z = Math.Clamp(next.Z, -YardMap.HalfZ + 1.1f, YardMap.HalfZ - 1.1f);
        if (x > YardMap.BarnMin.X - .5f && x < YardMap.BarnMax.X + .5f && z > YardMap.BarnMin.Z - .5f && z < YardMap.BarnMax.Z + .5f)
            x = YardMap.BarnMax.X + .8f;
        Vector3 clamped = new(x, 0f, z);
        f.Walked += Vector3.Distance(f.Feet, clamped);
        f.Feet = clamped;
    }
}
