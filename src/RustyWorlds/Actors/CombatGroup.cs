using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using RustyWorlds.Developing;

namespace RustyWorlds.Actors;

/// <summary>
/// Coordinates a group of fighters on one side who are after the same foe and know of each other (docs/minds.md, "Together").
/// Gives each member at most one <see cref="GroupPart"/>, re-assigning when members, turns, or leadership change and otherwise
/// at most once per <see cref="GroupRules.ReassignInterval"/>. Owns no world knowledge, moves nobody, and strikes nobody.
/// </summary>
/// <remarks>Steady-state <see cref="Step"/> performs zero managed heap allocations.</remarks>
public sealed class CombatGroup : IExplains
{
    private const double Now = 1e-6;
    private const int CalloutKindCount = 5;

    [InlineArray(CalloutKindCount)]
    private struct Cooldowns { private double first; }

    private struct MemberEntry
    {
        internal ulong Id;
        internal GroupMember Fact;
        internal GroupPart Part;
        internal sbyte FlankSide;
        internal uint SeenGen;
        internal bool AssignedThisPass;
        internal Cooldowns CalloutReadyAt;
    }

    private GroupRules rules;
    private readonly List<MemberEntry> entries = [];
    private readonly Dictionary<ulong, int> indexById = [];
    private readonly List<GroupCallout> callouts = [];
    private Vector3 lastFoeFeet;
    private Vector3? lastFoeForward;
    private double elapsed;
    private double pauseRemaining;
    private double nextReassignIn;
    private uint stepGen;
    private bool leaderFell;
    private bool dirty;
    private bool hasStepped;
    private bool justRestored;
    private bool clearCalloutsOnNext;
    private bool hasActivePresser;
    private int turnEpoch;

    public CombatGroup(ulong target, GroupRules? rules = null, ulong? leader = null, ulong? deputy = null)
    {
        Target = target;
        this.rules = (rules ?? new GroupRules()).Validate();
        Leader = leader;
        Deputy = deputy == leader ? null : deputy;
        nextReassignIn = 0;
        dirty = true;
    }

    /// <summary>The foe this group is fighting.</summary>
    public ulong Target { get; }

    /// <summary>Group coordination rules. A game may swap them at any time.</summary>
    public GroupRules Rules
    {
        get => rules;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(value, rules)) return;
            rules = value.Validate();
            nextReassignIn = Math.Min(nextReassignIn, rules.ReassignInterval);
            dirty = true;
        }
    }

    /// <summary>Current leader of the group, or null when leaderless.</summary>
    public ulong? Leader { get; private set; }

    /// <summary>Configured deputy who takes over after <see cref="GroupRules.LeaderFallPause"/> if the leader falls, or null.</summary>
    public ulong? Deputy { get; private set; }

    /// <summary>Whether the group is currently paused after losing its leader and will not hand out new parts until the pause ends.</summary>
    public bool IsLeaderFallPaused => pauseRemaining > Now;

    /// <summary>Remaining leader-fall pause in seconds (0 when not paused).</summary>
    public float PauseRemaining => (float)Math.Max(0, pauseRemaining);

    /// <summary>Time until the next routine reassignment in seconds.</summary>
    public float NextReassignIn => (float)Math.Max(0, nextReassignIn);

    /// <summary>Number of members currently tracked in the group.</summary>
    public int MemberCount => entries.Count;

    /// <summary>Truthful callouts emitted during the most recent step or report call.</summary>
    public ReadOnlySpan<GroupCallout> Callouts => CollectionsMarshal.AsSpan(callouts);

    /// <summary>Whether the group currently has an active, non-broken leader.</summary>
    public bool HasEffectiveLeader => Leader is ulong id && indexById.TryGetValue(id, out int idx) && !entries[idx].Fact.Broken;

    /// <summary>Whether <paramref name="memberId"/> is currently a member of this group.</summary>
    public bool Contains(ulong memberId) => indexById.ContainsKey(memberId);

    /// <summary>Current <see cref="GroupPart"/> assigned to <paramref name="memberId"/>, or <see cref="GroupPart.None"/>.</summary>
    public GroupPart PartOf(ulong memberId) => indexById.TryGetValue(memberId, out int idx) ? entries[idx].Part : GroupPart.None;

    /// <summary>Assigned flank side for <paramref name="memberId"/> (-1 or +1 when flanking, else 0).</summary>
    public sbyte FlankSideOf(ulong memberId) => indexById.TryGetValue(memberId, out int idx) ? entries[idx].FlankSide : (sbyte)0;

    /// <summary>Sets or replaces the leader and optional deputy.</summary>
    public void SetLeadership(ulong? leader, ulong? deputy = null)
    {
        ulong? cleanDeputy = deputy == leader ? null : deputy;
        if (Leader == leader && Deputy == cleanDeputy) return;
        Leader = leader;
        Deputy = cleanDeputy;
        leaderFell = false;
        dirty = true;
    }

    /// <summary>Signals that a melee turn has finished or changed hands so the next step can pass <see cref="GroupPart.Presses"/> smoothly.</summary>
    public void NotifyTurnChanged()
    {
        turnEpoch++;
        dirty = true;
    }

    /// <summary>
    /// Truthfully reports that a living, non-broken member spotted the foe at <paramref name="at"/>.
    /// Emits <see cref="CalloutKind.Spotted"/> only when the speaker belongs to this group and is not broken.
    /// </summary>
    public bool ReportSpotted(ulong speakerId, Vector3 at)
    {
        if (!indexById.TryGetValue(speakerId, out int idx) || entries[idx].Fact.Broken) return false;
        return TryEmitCallout(idx, CalloutKind.Spotted, aboutPlace: at);
    }

    /// <summary>
    /// Truthfully reports that a member noticed the group's leader fell. Starts <see cref="GroupRules.LeaderFallPause"/>
    /// (during which no new parts are assigned) and emits <see cref="CalloutKind.LeaderFell"/> only when a leader was
    /// present and the witness is an active non-broken member other than the fallen leader.
    /// </summary>
    public bool ReportLeaderFell(ulong witnessId)
    {
        if (Leader is not ulong fallen || witnessId == fallen) return false;
        if (!indexById.TryGetValue(witnessId, out int witnessIdx) || entries[witnessIdx].Fact.Broken) return false;
        BeginLeaderFall();
        TryEmitCallout(witnessIdx, CalloutKind.LeaderFell, aboutActor: fallen);
        return true;
    }

    /// <summary>
    /// Advances group timers and, when members, turns, or leadership changed or <see cref="GroupRules.ReassignInterval"/>
    /// elapsed, updates each member's <see cref="GroupPart"/>. Performs zero managed heap allocations in steady state.
    /// </summary>
    /// <param name="seconds">Elapsed combat time in seconds (0 or positive).</param>
    /// <param name="foeFeet">Current known position of the foe.</param>
    /// <param name="members">Fighters on this side who are after the foe and know of each other.</param>
    /// <param name="isWinning">
    /// Optional game-provided winning state. When null, defaults to winning unless average health of non-broken members
    /// is below 0.5 or only one non-broken fighter remains.
    /// </param>
    /// <param name="foeForward">Optional horizontal facing direction of the foe.</param>
    /// <returns>True if any member's assigned <see cref="GroupPart"/> changed on this step.</returns>
    public bool Step(float seconds, Vector3 foeFeet, ReadOnlySpan<GroupMember> members, bool? isWinning = null, Vector3? foeForward = null)
    {
        if (!float.IsFinite(seconds) || seconds < 0f) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (clearCalloutsOnNext)
        {
            callouts.Clear();
            clearCalloutsOnNext = false;
        }
        lastFoeFeet = foeFeet;
        lastFoeForward = foeForward;
        elapsed += seconds;
        nextReassignIn = Math.Max(0, nextReassignIn - seconds);
        if (pauseRemaining > Now)
            pauseRemaining = Math.Max(0, pauseRemaining - seconds);

        // Sync incoming members in a single pass with O(1) positional fast-path (zero dictionary lookups in steady state).
        stepGen++;
        uint gen = stepGen;
        bool membersChanged = false;
        bool turnSignal = false;
        bool firstAfterRestore = justRestored;
        justRestored = false;
        int seenExisting = 0;
        bool anyPressing = false;
        bool anyActivePresser = false;
        bool anyMeleeCapable = false;

        Span<MemberEntry> span = CollectionsMarshal.AsSpan(entries);
        for (int i = 0; i < members.Length; i++)
        {
            ref readonly GroupMember incoming = ref members[i];
            int idx;
            if (i < span.Length && span[i].Id == incoming.Id)
            {
                idx = i;
            }
            else if (!indexById.TryGetValue(incoming.Id, out idx))
            {
                int newIdx = entries.Count;
                entries.Add(new MemberEntry { Id = incoming.Id, Fact = incoming, Part = GroupPart.None, SeenGen = gen });
                indexById[incoming.Id] = newIdx;
                span = CollectionsMarshal.AsSpan(entries);
                membersChanged = true;
                if (!incoming.Broken && (incoming.Can & MemberCan.Melee) != 0) anyMeleeCapable = true;
                continue;
            }

            ref MemberEntry entry = ref span[idx];
            if (entry.SeenGen != gen) seenExisting++;
            entry.SeenGen = gen;
            bool wasBroken = entry.Fact.Broken;
            bool wasRecovering = entry.Fact.Recovering;
            bool wasInReach = entry.Fact.InReach;
            entry.Fact = incoming;
            if (!firstAfterRestore)
            {
                if (wasBroken != incoming.Broken)
                {
                    membersChanged = true;
                    if (incoming.Broken)
                    {
                        entry.Part = GroupPart.None;
                        entry.FlankSide = 0;
                    }
                }
                if (entry.Part == GroupPart.Presses && incoming.Recovering && !wasRecovering) turnSignal = true;
                if (entry.Part == GroupPart.Next && incoming.InReach && !wasInReach) turnSignal = true;
            }
            if (!incoming.Broken)
            {
                if (entry.Part == GroupPart.Presses)
                {
                    anyPressing = true;
                    if (!incoming.Recovering) anyActivePresser = true;
                }
                if ((incoming.Can & MemberCan.Melee) != 0) anyMeleeCapable = true;
            }
        }

        // Remove members who are no longer in the group (skipped completely when every existing member was seen).
        if (seenExisting < entries.Count)
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                if (entries[i].SeenGen == gen) continue;
                ulong goneId = entries[i].Id;
                if (Leader == goneId) BeginLeaderFall();
                int last = entries.Count - 1;
                if (i != last)
                {
                    entries[i] = entries[last];
                    indexById[entries[i].Id] = i;
                }
                entries.RemoveAt(last);
                indexById.Remove(goneId);
                membersChanged = true;
            }
        }

        // If the leader became broken while still listed, treat them as having fallen as leader.
        if (Leader is ulong curLeader && indexById.TryGetValue(curLeader, out int leaderIdx) && entries[leaderIdx].Fact.Broken)
            BeginLeaderFall();

        // While paused after leader loss, keep existing surviving parts frozen and hand out no new parts.
        if (pauseRemaining > Now)
        {
            hasActivePresser = anyActivePresser;
            hasStepped = true;
            clearCalloutsOnNext = true;
            return false;
        }

        // If the leader-fall pause has ended, promote the deputy (if present and not broken) or continue leaderless.
        if (leaderFell)
        {
            if (Deputy is ulong depId && indexById.TryGetValue(depId, out int depIdx) && !entries[depIdx].Fact.Broken)
            {
                Leader = depId;
                Deputy = null;
            }
            else
            {
                Leader = null;
                Deputy = null;
            }
            leaderFell = false;
            dirty = true;
        }

        if (!anyPressing && anyMeleeCapable && rules.MaxPressing > 0) turnSignal = true;

        bool shouldReassign = !hasStepped || dirty || membersChanged || turnSignal || nextReassignIn <= Now;
        hasStepped = true;
        clearCalloutsOnNext = true;
        if (!shouldReassign)
        {
            hasActivePresser = anyActivePresser;
            return false;
        }

        dirty = false;
        nextReassignIn = rules.ReassignInterval;
        span = CollectionsMarshal.AsSpan(entries);
        bool winning = isWinning ?? DefaultIsWinning(span);
        bool changed = AssignParts(foeFeet, winning, foeForward);
        hasActivePresser = ComputeHasActivePresser(CollectionsMarshal.AsSpan(entries));
        return changed;
    }

    /// <summary>Computes the desired cover point between the foe and the nearest <see cref="GroupPart.Shoots"/> ally.</summary>
    public bool TryGetCoverPoint(ulong memberId, out Vector3 coverPoint)
    {
        if (!indexById.TryGetValue(memberId, out int idx) || entries[idx].Part != GroupPart.Covers)
        {
            coverPoint = default;
            return false;
        }
        Span<MemberEntry> span = CollectionsMarshal.AsSpan(entries);
        int bestShooter = -1;
        float bestDistSq = float.PositiveInfinity;
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].Part != GroupPart.Shoots || span[i].Fact.Broken) continue;
            float dSq = PlanarDistSq(span[i].Fact.Feet, lastFoeFeet);
            if (dSq < bestDistSq || (dSq == bestDistSq && (bestShooter < 0 || span[i].Id < span[bestShooter].Id)))
            {
                bestDistSq = dSq;
                bestShooter = i;
            }
        }
        if (bestShooter < 0)
        {
            coverPoint = default;
            return false;
        }
        Vector3 toShooter = (span[bestShooter].Fact.Feet - lastFoeFeet) with { Y = 0f };
        float dist = toShooter.Length();
        if (dist <= 0.01f)
        {
            coverPoint = lastFoeFeet;
            return true;
        }
        Vector3 dir = toShooter / dist;
        float standDist = MathF.Min(dist * .85f, MathF.Max(rules.CoverMinDistance, dist * rules.CoverFraction));
        coverPoint = lastFoeFeet + dir * standDist;
        return true;
    }

    /// <summary>
    /// Computes the flank bearing (in radians, matching <see cref="MathF.Atan2"/> on Z, X) for a <see cref="GroupPart.Flanks"/>
    /// member, offset from the active presser's bearing (or foe forward) so flankers come from the sides and never pile behind the presser.
    /// </summary>
    public bool TryGetFlankBearing(ulong memberId, Vector3 foeFeet, Vector3? foeForward, out float bearing)
    {
        if (!indexById.TryGetValue(memberId, out int idx) || entries[idx].Part != GroupPart.Flanks)
        {
            bearing = 0f;
            return false;
        }
        sbyte side = entries[idx].FlankSide;
        if (side == 0) side = 1;
        float reference = ReferenceBearing(foeFeet, foeForward, entries[idx].Fact.Feet);
        bearing = NormalizeAngle(reference + side * rules.FlankAngle);
        return true;
    }

    /// <summary>Whether an active, non-broken <see cref="GroupPart.Presses"/> member is currently pressing without recovering.</summary>
    public bool HasActivePresser() => hasActivePresser;

    internal bool TryGetPart(ulong memberId, out GroupPart part)
    {
        if (indexById.TryGetValue(memberId, out int idx))
        {
            part = entries[idx].Part;
            return true;
        }
        part = GroupPart.None;
        return false;
    }

    private static bool ComputeHasActivePresser(ReadOnlySpan<MemberEntry> span)
    {
        for (int i = 0; i < span.Length; i++)
            if (span[i].Part == GroupPart.Presses && !span[i].Fact.Broken && !span[i].Fact.Recovering) return true;
        return false;
    }

    /// <summary>
    /// Writes active melee-attacking members in the order they should ask <see cref="Pressure"/> for a turn
    /// (in-view Presses first, then ready Next, then in-view Flanks/Covers, with out-of-view attackers last).
    /// Returns the number of IDs written. Zero heap allocation.
    /// </summary>
    public int AskOrder(Span<ulong> destination)
    {
        Span<MemberEntry> span = CollectionsMarshal.AsSpan(entries);
        if (destination.Length == 0 || span.Length == 0) return 0;

        EnsureAskScratch(span.Length);
        int written = 0;
        for (int i = 0; i < span.Length; i++)
        {
            if (!IsMeleeTurnCandidate(in span[i])) continue;
            int rank = TurnPriorityRank(in span[i]);
            float distSq = PlanarDistSq(span[i].Fact.Feet, lastFoeFeet);
            ulong id = span[i].Id;

            int pos = written;
            if (pos == destination.Length)
            {
                if (!ComesBefore(rank, distSq, id, askRanks[pos - 1], askDistSq[pos - 1], destination[pos - 1])) continue;
                pos--;
            }
            else
            {
                written++;
            }
            while (pos > 0 && ComesBefore(rank, distSq, id, askRanks[pos - 1], askDistSq[pos - 1], destination[pos - 1]))
            {
                destination[pos] = destination[pos - 1];
                askRanks[pos] = askRanks[pos - 1];
                askDistSq[pos] = askDistSq[pos - 1];
                pos--;
            }
            destination[pos] = id;
            askRanks[pos] = rank;
            askDistSq[pos] = distSq;
        }
        return written;
    }

    private int[] askRanks = [];
    private float[] askDistSq = [];

    private void EnsureAskScratch(int needed)
    {
        if (askRanks.Length >= needed) return;
        int size = Math.Max(needed, Math.Max(8, askRanks.Length * 2));
        askRanks = new int[size];
        askDistSq = new float[size];
    }

    private static bool ComesBefore(int rank, float distSq, ulong id, int otherRank, float otherDistSq, ulong otherId) =>
        rank < otherRank || (rank == otherRank && (distSq < otherDistSq || (distSq == otherDistSq && id < otherId)));

    /// <summary>The highest-priority member who should ask <see cref="Pressure"/> first right now, or null if none.</summary>
    public ulong? FirstToAsk()
    {
        Span<ulong> single = stackalloc ulong[1];
        return AskOrder(single) > 0 ? single[0] : null;
    }

    /// <summary>
    /// Whether <paramref name="memberId"/> may ask <see cref="Pressure"/> for a melee turn right now without jumping ahead
    /// of an in-view presser or ready fighter while unannounced out of view.
    /// </summary>
    public bool MayAskTurn(ulong memberId, Pressure? pressure = null, Threat? threat = null, float late = 0f, float patience = float.PositiveInfinity)
    {
        if (!indexById.TryGetValue(memberId, out int idx)) return true;
        Span<MemberEntry> span = CollectionsMarshal.AsSpan(entries);
        ref readonly MemberEntry self = ref span[idx];
        if (!IsMeleeTurnCandidate(in self)) return false;

        bool selfKnown = self.Fact.InView && (pressure is null || threat is null || pressure.Knows(threat));
        // Never let an unannounced out-of-view attacker jump ahead of an in-view presser or ready attacker (within patience).
        if (!selfKnown && late < patience)
        {
            for (int i = 0; i < span.Length; i++)
            {
                if (i == idx || !IsMeleeTurnCandidate(in span[i])) continue;
                if (span[i].Fact.InView && (span[i].Part == GroupPart.Presses || span[i].Fact.InReach))
                    return false;
            }
        }

        if (self.Part == GroupPart.Presses) return true;
        if (self.Part == GroupPart.Next)
        {
            // Next steps in smoothly while no non-recovering presser is actively in reach or striking.
            for (int i = 0; i < span.Length; i++)
            {
                if (i == idx || span[i].Part != GroupPart.Presses || span[i].Fact.Broken) continue;
                if (!span[i].Fact.Recovering && (span[i].Fact.InReach || span[i].Fact.Striking))
                    return false;
            }
            return true;
        }
        // Flanks / Covers may take a turn once they are in reach and known/in-view (or patience expired).
        return self.Fact.InReach && (selfKnown || late >= patience);
    }

    /// <summary>Plain saveable snapshot of this group (docs/minds-in-code.md, "What a save needs").</summary>
    public GroupState State
    {
        get
        {
            MemberPartState[] saved = new MemberPartState[entries.Count];
            for (int i = 0; i < entries.Count; i++)
                saved[i] = new(entries[i].Id, entries[i].Part, entries[i].FlankSide);
            return new(Target, Leader, Deputy, leaderFell, pauseRemaining, nextReassignIn, turnEpoch, saved);
        }
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Target != Target) throw new ArgumentException($"Saved target {value.Target} does not match group target {Target}.", nameof(value));
            Leader = value.Leader;
            Deputy = value.Deputy == value.Leader ? null : value.Deputy;
            leaderFell = value.LeaderFell;
            pauseRemaining = Math.Max(0, value.PauseRemaining);
            nextReassignIn = Math.Max(0, value.NextReassignIn);
            turnEpoch = value.TurnEpoch;
            entries.Clear();
            indexById.Clear();
            callouts.Clear();
            for (int i = 0; i < value.Members.Count; i++)
            {
                MemberPartState m = value.Members[i];
                indexById[m.Id] = entries.Count;
                entries.Add(new MemberEntry
                {
                    Id = m.Id,
                    Fact = new GroupMember(m.Id, default, MemberCan.None),
                    Part = m.Part,
                    FlankSide = m.FlankSide,
                });
            }
            dirty = false;
            hasStepped = true;
            justRestored = true;
            clearCalloutsOnNext = false;
            elapsed = 0;
            hasActivePresser = ComputeHasActivePresser(CollectionsMarshal.AsSpan(entries));
        }
    }

    /// <summary>Human-readable summary of a member's part in this group, or null if not in the group.</summary>
    public string? Why(ulong memberId)
    {
        if (!indexById.TryGetValue(memberId, out int idx)) return null;
        MemberEntry entry = entries[idx];
        string part = entry.Part switch
        {
            GroupPart.Presses => "presses",
            GroupPart.Next => "is next",
            GroupPart.Flanks => entry.FlankSide < 0 ? "flanks left" : "flanks right",
            GroupPart.Shoots => "shoots",
            GroupPart.Covers => "covers the shooter",
            GroupPart.FetchesHelp => "fetches help",
            _ => "no group part",
        };
        if (IsLeaderFallPaused) return $"{part} (leader fell, paused)";
        if (Leader == memberId) return $"{part} (leader)";
        return part;
    }

    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        if (Why(of.Who.Value) is string line) of.Add(About.Why, $"group: {line}");
    }

    private void BeginLeaderFall()
    {
        if (Leader is null && leaderFell) return;
        Leader = null;
        leaderFell = true;
        pauseRemaining = rules.LeaderFallPause;
    }

    private bool AssignParts(Vector3 foeFeet, bool winning, Vector3? foeForward)
    {
        Span<MemberEntry> span = CollectionsMarshal.AsSpan(entries);
        int activeCount = 0;
        for (int i = 0; i < span.Length; i++)
        {
            span[i].AssignedThisPass = span[i].Fact.Broken;
            if (!span[i].Fact.Broken) activeCount++;
        }

        // Snapshot previous parts on stack or inline via a temporary pass: compare after assigning!
        // To stay 0-alloc even for 100+ members, store previous part/flank in a scratch array on the instance.
        EnsureScratch(span.Length);
        for (int i = 0; i < span.Length; i++)
        {
            prevParts[i] = span[i].Part;
            prevSides[i] = span[i].FlankSide;
            if (span[i].Fact.Broken)
            {
                span[i].Part = GroupPart.None;
                span[i].FlankSide = 0;
            }
        }

        bool canCoordinate = !rules.NeedsLeaderForCoverAndHelp || HasEffectiveLeader;
        int shootersAssigned = 0;

        // 1. Pure ranged fighters (Shoot without Melee) always take Shoots first.
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].AssignedThisPass) continue;
            MemberCan can = span[i].Fact.Can;
            if ((can & MemberCan.Shoot) != 0 && (can & MemberCan.Melee) == 0)
            {
                span[i].Part = GroupPart.Shoots;
                span[i].FlankSide = 0;
                span[i].AssignedThisPass = true;
                shootersAssigned++;
            }
        }

        // 2. FetchesHelp: at most ONE member, ONLY when not winning and rules/leader allow it.
        // Pick before Presses when at least two active fighters exist so a designated runner is not swallowed by melee,
        // preferring a non-leader furthest from the foe (or whoever is already fetching help).
        if (!winning && rules.AllowFetchHelp && canCoordinate && activeCount >= 2)
        {
            int runner = PickFetcher(span, foeFeet);
            if (runner >= 0)
            {
                span[runner].Part = GroupPart.FetchesHelp;
                span[runner].FlankSide = 0;
                span[runner].AssignedThisPass = true;
            }
        }

        // 3. Presses: up to MaxPressing melee-capable fighters.
        // Prefers in-view, steady, non-recovering, in-reach fighters; promotes ready Next when previous presser recovers.
        int pressCount = 0;
        int firstPresser = -1;
        while (pressCount < rules.MaxPressing)
        {
            int best = PickPresser(span, foeFeet);
            if (best < 0) break;
            span[best].Part = GroupPart.Presses;
            span[best].FlankSide = 0;
            span[best].AssignedThisPass = true;
            if (firstPresser < 0) firstPresser = best;
            pressCount++;
        }

        // 4. Next: up to MaxNext melee-capable fighters waiting just out of reach ready to step in.
        int nextCount = 0;
        while (nextCount < rules.MaxNext)
        {
            int best = PickNext(span, foeFeet);
            if (best < 0) break;
            span[best].Part = GroupPart.Next;
            span[best].FlankSide = 0;
            span[best].AssignedThisPass = true;
            nextCount++;
        }

        // 5. Covers: if a shooter exists and rules/leader allow covering, assign one Cover-capable fighter to screen them.
        if (shootersAssigned > 0 && rules.AllowCover && canCoordinate)
        {
            int coverer = PickCoverer(span, foeFeet);
            if (coverer >= 0)
            {
                span[coverer].Part = GroupPart.Covers;
                span[coverer].FlankSide = 0;
                span[coverer].AssignedThisPass = true;
            }
        }

        // 6. Flanks: up to MaxFlanking Flank-capable fighters, alternating left (-1) and right (+1) around the presser/foe axis.
        if (rules.AllowFlank && rules.MaxFlanking > 0)
        {
            float refAngle = firstPresser >= 0
                ? BearingOf(span[firstPresser].Fact.Feet, foeFeet, span[firstPresser].Id)
                : ReferenceBearing(foeFeet, foeForward, foeFeet);
            int leftCount = 0, rightCount = 0;
            int flankCount = 0;
            while (flankCount < rules.MaxFlanking)
            {
                int best = PickFlanker(span, foeFeet);
                if (best < 0) break;
                sbyte side = ChooseFlankSide(prevParts[best] == GroupPart.Flanks ? prevSides[best] : (sbyte)0,
                    span[best].Fact.Feet, foeFeet, refAngle, span[best].Id, leftCount, rightCount);
                if (side < 0) leftCount++;
                else rightCount++;
                span[best].Part = GroupPart.Flanks;
                span[best].FlankSide = side;
                span[best].AssignedThisPass = true;
                flankCount++;
            }
        }

        // 7. Remaining unassigned fighters: hybrid shooters shoot; remaining melee fighters wait as Next; others None.
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].AssignedThisPass) continue;
            if ((span[i].Fact.Can & MemberCan.Shoot) != 0)
            {
                span[i].Part = GroupPart.Shoots;
                span[i].FlankSide = 0;
            }
            else if ((span[i].Fact.Can & MemberCan.Melee) != 0)
            {
                span[i].Part = GroupPart.Next;
                span[i].FlankSide = 0;
            }
            else
            {
                span[i].Part = GroupPart.None;
                span[i].FlankSide = 0;
            }
            span[i].AssignedThisPass = true;
        }

        // Detect changes and emit truthful callouts ONLY for members who genuinely gained a coordinated plan.
        bool anyChanged = false;
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].Part == prevParts[i] && span[i].FlankSide == prevSides[i]) continue;
            anyChanged = true;
            if (span[i].Part != prevParts[i])
            {
                switch (span[i].Part)
                {
                    case GroupPart.Flanks:
                        TryEmitCallout(i, CalloutKind.Flanks);
                        break;
                    case GroupPart.Covers:
                        TryEmitCallout(i, CalloutKind.Covers);
                        break;
                    case GroupPart.FetchesHelp:
                        TryEmitCallout(i, CalloutKind.FetchesHelp);
                        break;
                }
            }
        }
        return anyChanged;
    }

    private GroupPart[] prevParts = [];
    private sbyte[] prevSides = [];

    private void EnsureScratch(int needed)
    {
        if (prevParts.Length >= needed) return;
        int size = Math.Max(needed, Math.Max(8, prevParts.Length * 2));
        prevParts = new GroupPart[size];
        prevSides = new sbyte[size];
    }

    private int PickFetcher(Span<MemberEntry> span, Vector3 foeFeet)
    {
        int best = -1;
        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].AssignedThisPass || (span[i].Fact.Can & MemberCan.FetchHelp) == 0) continue;
            float score = 0f;
            if (prevParts[i] == GroupPart.FetchesHelp) score += 200f; // Stay committed once running for help.
            if (Leader != span[i].Id) score += 50f;                   // Prefer non-leader to leave the fight.
            if (span[i].Fact.Wavering) score += 15f;                  // Wavering fighter prefers going for help.
            score += MathF.Min(40f, MathF.Sqrt(PlanarDistSq(span[i].Fact.Feet, foeFeet)));
            if (score > bestScore || (score == bestScore && (best < 0 || span[i].Id < span[best].Id)))
            {
                bestScore = score;
                best = i;
            }
        }
        return best;
    }

    private int PickPresser(Span<MemberEntry> span, Vector3 foeFeet)
    {
        int best = -1;
        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].AssignedThisPass || (span[i].Fact.Can & MemberCan.Melee) == 0) continue;
            ref readonly GroupMember m = ref span[i].Fact;
            float score = 0f;
            if (m.InView) score += 100f;                                          // Never let out-of-view jump ahead of in-view.
            if (!m.Wavering) score += 40f;                                        // Steady presses before wavering.
            if (m.Striking && !m.Recovering) score += 60f;                        // Active swing keeps Presses.
            if (m.Recovering) score -= 55f;                                       // Recovering presser hands off to ready Next.
            if (m.InReach) score += 35f;                                          // Already in reach beats far off.
            if (prevParts[i] == GroupPart.Presses && !m.Recovering) score += 15f; // Hysteresis while steadily pressing.
            if (prevParts[i] == GroupPart.Next && !m.Recovering) score += 12f;    // Next is primed for smooth handoff.
            score -= MathF.Min(30f, MathF.Sqrt(PlanarDistSq(m.Feet, foeFeet)) * 2f);
            if (score > bestScore || (score == bestScore && (best < 0 || span[i].Id < span[best].Id)))
            {
                bestScore = score;
                best = i;
            }
        }
        return best;
    }

    private int PickNext(Span<MemberEntry> span, Vector3 foeFeet)
    {
        int best = -1;
        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].AssignedThisPass || (span[i].Fact.Can & MemberCan.Melee) == 0) continue;
            ref readonly GroupMember m = ref span[i].Fact;
            float score = 0f;
            if (m.InView) score += 50f;
            if (!m.Wavering) score += 25f;
            if (prevParts[i] == GroupPart.Next) score += 10f;
            score -= MathF.Min(30f, MathF.Sqrt(PlanarDistSq(m.Feet, foeFeet)) * 2f);
            if (score > bestScore || (score == bestScore && (best < 0 || span[i].Id < span[best].Id)))
            {
                bestScore = score;
                best = i;
            }
        }
        return best;
    }

    private int PickCoverer(Span<MemberEntry> span, Vector3 foeFeet)
    {
        int best = -1;
        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].AssignedThisPass || (span[i].Fact.Can & MemberCan.Cover) == 0) continue;
            float score = 0f;
            if (prevParts[i] == GroupPart.Covers) score += 25f;
            if (!span[i].Fact.Wavering) score += 15f;
            score -= MathF.Min(30f, MathF.Sqrt(PlanarDistSq(span[i].Fact.Feet, foeFeet)));
            if (score > bestScore || (score == bestScore && (best < 0 || span[i].Id < span[best].Id)))
            {
                bestScore = score;
                best = i;
            }
        }
        return best;
    }

    private int PickFlanker(Span<MemberEntry> span, Vector3 foeFeet)
    {
        int best = -1;
        float bestScore = float.NegativeInfinity;
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].AssignedThisPass || (span[i].Fact.Can & MemberCan.Flank) == 0) continue;
            float score = 0f;
            if (prevParts[i] == GroupPart.Flanks) score += 20f;
            if (!span[i].Fact.Wavering) score += 15f;
            score -= MathF.Min(30f, MathF.Sqrt(PlanarDistSq(span[i].Fact.Feet, foeFeet)));
            if (score > bestScore || (score == bestScore && (best < 0 || span[i].Id < span[best].Id)))
            {
                bestScore = score;
                best = i;
            }
        }
        return best;
    }

    private sbyte ChooseFlankSide(sbyte previousSide, Vector3 feet, Vector3 foeFeet, float refAngle, ulong id, int leftCount, int rightCount)
    {
        if (previousSide != 0 && ((previousSide < 0 && leftCount <= rightCount) || (previousSide > 0 && rightCount <= leftCount)))
            return previousSide;
        if (leftCount < rightCount) return -1;
        if (rightCount < leftCount) return 1;
        float ownAngle = BearingOf(feet, foeFeet, id);
        float diff = NormalizeAngle(ownAngle - refAngle);
        if (MathF.Abs(diff) > 0.05f) return diff < 0f ? (sbyte)-1 : (sbyte)1;
        return ((int)(id + (ulong)turnEpoch) & 1) == 0 ? (sbyte)1 : (sbyte)-1;
    }

    private float ReferenceBearing(Vector3 foeFeet, Vector3? foeForward, Vector3 fallbackFeet)
    {
        Span<MemberEntry> span = CollectionsMarshal.AsSpan(entries);
        for (int i = 0; i < span.Length; i++)
            if (span[i].Part == GroupPart.Presses && !span[i].Fact.Broken)
                return BearingOf(span[i].Fact.Feet, foeFeet, span[i].Id);
        if (foeForward is Vector3 fwd && fwd.X * fwd.X + fwd.Z * fwd.Z > 1e-8f)
            return MathF.Atan2(fwd.Z, fwd.X);
        return BearingOf(fallbackFeet, foeFeet, 1);
    }

    private bool TryEmitCallout(int entryIndex, CalloutKind kind, Vector3? aboutPlace = null, ulong? aboutActor = null)
    {
        if (clearCalloutsOnNext)
        {
            callouts.Clear();
            clearCalloutsOnNext = false;
        }
        ref MemberEntry entry = ref CollectionsMarshal.AsSpan(entries)[entryIndex];
        int slot = (int)kind;
        if (elapsed + Now < entry.CalloutReadyAt[slot]) return false;
        entry.CalloutReadyAt[slot] = elapsed + rules.CalloutCooldown;
        callouts.Add(new GroupCallout(entry.Id, kind, Target, aboutPlace, aboutActor));
        return true;
    }

    private static bool DefaultIsWinning(ReadOnlySpan<MemberEntry> span)
    {
        int active = 0;
        float healthSum = 0f;
        for (int i = 0; i < span.Length; i++)
        {
            if (span[i].Fact.Broken) continue;
            active++;
            healthSum += Math.Clamp(span[i].Fact.HealthShare, 0f, 1f);
        }
        return active >= 2 && (healthSum / active) >= 0.5f;
    }

    private static bool IsMeleeTurnCandidate(in MemberEntry entry) =>
        !entry.Fact.Broken && entry.Part is GroupPart.Presses or GroupPart.Next or GroupPart.Flanks or GroupPart.Covers;

    private static int TurnPriorityRank(in MemberEntry entry)
    {
        if (!entry.Fact.InView) return 5;
        return entry.Part switch
        {
            GroupPart.Presses when !entry.Fact.Recovering && entry.Fact.InReach => 0,
            GroupPart.Presses when !entry.Fact.Recovering => 1,
            GroupPart.Next when entry.Fact.InReach => 2,
            GroupPart.Flanks or GroupPart.Covers when entry.Fact.InReach => 3,
            _ => 4,
        };
    }

    private static float PlanarDistSq(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X, dz = a.Z - b.Z;
        return dx * dx + dz * dz;
    }

    private static float BearingOf(Vector3 feet, Vector3 foeFeet, ulong id)
    {
        float dx = feet.X - foeFeet.X, dz = feet.Z - foeFeet.Z;
        return dx * dx + dz * dz > 1e-6f ? MathF.Atan2(dz, dx) : (id % 2 == 0 ? 0f : MathF.PI);
    }

    private static float NormalizeAngle(float angle)
    {
        float wrapped = angle % (2f * MathF.PI);
        return wrapped > MathF.PI ? wrapped - 2f * MathF.PI : wrapped < -MathF.PI ? wrapped + 2f * MathF.PI : wrapped;
    }
}
