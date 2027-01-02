using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Walking;
using Xunit.Abstractions;

namespace RustyWorlds.Tests.Actors;

/// <summary>
/// Group combat coordination (docs/minds.md, "Together"): part assignment, leader-fall pause and deputy promotion,
/// truthful callouts, <see cref="GroupTurns"/> slot/pressure integration, companion target independence, save/restore,
/// and 100-actor allocation/performance verification.
/// </summary>
public sealed class CombatGroupTests(ITestOutputHelper output)
{
    private const ulong Player = 1;
    private const ulong Companion = 2;
    private const float StepSeconds = 1f / 60f;
    private static readonly MeleeCircleTuning CircleTuning = new(Slots: 4, Gap: .1f, WaitMargin: .5f, Approach: 3f, KeepPace: .75f, PatienceSeconds: 4f);
    private static readonly PressureValues StandardPressure = new() { Pause = 2f, AtOnce = 1, Knows = 5f, UnknownLast = true, FirstMisses = true };

    private static GroupMember Raider(ulong id, Vector3 feet, MemberCan can, bool inReach = false, bool inView = true, bool striking = false, bool recovering = false, bool wavering = false, bool broken = false, float health = 1f) =>
        new(id, feet, can, inReach, inView, striking, recovering, wavering, broken, HasClearLine: true, HealthShare: health);

    [Fact]
    public void Four_raiders_assign_presses_next_covers_or_flanks_shoots_and_at_most_one_fetches_help_only_when_not_winning()
    {
        const ulong leader = 10, melee2 = 11, melee3 = 12, archer = 13;
        MemberCan meleeCan = MemberCan.Melee | MemberCan.Flank | MemberCan.Cover | MemberCan.FetchHelp;

        GroupMember[] squad =
        [
            Raider(leader, new(1.8f, 0, 0), meleeCan, inReach: true),
            Raider(melee2, new(2.6f, 0, 0.8f), meleeCan),
            Raider(melee3, new(3.8f, 0, -1.2f), meleeCan),
            Raider(archer, new(8f, 0, 0), MemberCan.Shoot),
        ];

        // Tactical rules (AllowCover + AllowFetchHelp): winning => Presses, Next, Covers, Shoots, ZERO FetchesHelp.
        CombatGroup group = new(Player, new GroupRules { AllowCover = true, AllowFetchHelp = true, AllowFlank = true }, leader: leader, deputy: melee2);
        Assert.True(group.Step(StepSeconds, Vector3.Zero, squad, isWinning: true));

        Assert.Equal(GroupPart.Presses, group.PartOf(leader));
        Assert.Equal(GroupPart.Next, group.PartOf(melee2));
        Assert.Equal(GroupPart.Covers, group.PartOf(melee3));
        Assert.Equal(GroupPart.Shoots, group.PartOf(archer));
        Assert.Equal(0, squad.Count(m => group.PartOf(m.Id) == GroupPart.FetchesHelp));

        // Cover point sits between foe (0,0,0) and archer (8,0,0).
        Assert.True(group.TryGetCoverPoint(melee3, out Vector3 coverPoint));
        Assert.InRange(coverPoint.X, 2f, 7f);
        Assert.Equal(0f, coverPoint.Z, 0.01f);

        // Routine steps inside ReassignInterval (1 s) do not spuriously reassign when nothing structural changed.
        Assert.False(group.Step(0.5f, Vector3.Zero, squad, isWinning: false));
        Assert.Equal(GroupPart.Covers, group.PartOf(melee3));

        // Once ReassignInterval elapses while NOT winning: AT MOST ONE FetchesHelp (non-leader, furthest).
        Assert.True(group.Step(0.6f, Vector3.Zero, squad, isWinning: false));
        Assert.Equal(1, squad.Count(m => group.PartOf(m.Id) == GroupPart.FetchesHelp));
        Assert.Equal(GroupPart.FetchesHelp, group.PartOf(melee3));
        Assert.Equal(GroupPart.Presses, group.PartOf(leader));
        Assert.Equal(GroupPart.Next, group.PartOf(melee2));
        Assert.Equal(GroupPart.Shoots, group.PartOf(archer));

        // Adventurous rules (AllowCover = false): third melee fighter Flanks instead of covering.
        CombatGroup flankGroup = new(Player, new GroupRules { AllowCover = false, AllowFlank = true, AllowFetchHelp = false }, leader: leader);
        Assert.True(flankGroup.Step(StepSeconds, Vector3.Zero, squad, isWinning: true));
        Assert.Equal(GroupPart.Presses, flankGroup.PartOf(leader));
        Assert.Equal(GroupPart.Next, flankGroup.PartOf(melee2));
        Assert.Equal(GroupPart.Flanks, flankGroup.PartOf(melee3));
        Assert.Equal(GroupPart.Shoots, flankGroup.PartOf(archer));
    }

    [Fact]
    public void Leader_fall_pauses_reassignments_then_promotes_deputy_or_drops_cover_and_fetch_help()
    {
        const ulong leader = 10, deputy = 11, melee3 = 12, archer = 13;
        MemberCan canAll = MemberCan.Melee | MemberCan.Flank | MemberCan.Cover | MemberCan.FetchHelp;

        GroupMember[] full =
        [
            Raider(leader, new(1.8f, 0, 0), canAll, inReach: true),
            Raider(deputy, new(2.6f, 0, 0.5f), canAll),
            Raider(melee3, new(4.0f, 0, -0.5f), canAll),
            Raider(archer, new(8.0f, 0, 0), MemberCan.Shoot),
        ];

        // Case A: With deputy configured.
        CombatGroup withDeputy = new(Player, new GroupRules { LeaderFallPause = 1.5f }, leader: leader, deputy: deputy);
        withDeputy.Step(StepSeconds, Vector3.Zero, full, isWinning: true);
        Assert.Equal(GroupPart.Presses, withDeputy.PartOf(leader));
        Assert.Equal(GroupPart.Next, withDeputy.PartOf(deputy));
        Assert.Equal(GroupPart.Covers, withDeputy.PartOf(melee3));

        // Deputy witnesses leader falling; surviving squad steps without leader.
        Assert.True(withDeputy.ReportLeaderFell(deputy));
        Assert.True(withDeputy.IsLeaderFallPaused);
        Assert.Equal(1.5f, withDeputy.PauseRemaining, 3);

        GroupMember[] survivors = [full[1], full[2], full[3]];
        // During pause window (0.5 s + 0.5 s = 1.0 s < 1.5 s): NO new parts handed out!
        Assert.False(withDeputy.Step(0.5f, Vector3.Zero, survivors, isWinning: false));
        Assert.False(withDeputy.Step(0.5f, Vector3.Zero, survivors, isWinning: false));
        Assert.True(withDeputy.IsLeaderFallPaused);
        Assert.Equal(GroupPart.Next, withDeputy.PartOf(deputy));     // Frozen, not yet promoted to Presses
        Assert.Equal(GroupPart.Covers, withDeputy.PartOf(melee3));   // Frozen during pause

        // Pause expires (0.6 s more): deputy becomes Leader, and FetchesHelp is still allowed because deputy leads!
        Assert.True(withDeputy.Step(0.6f, Vector3.Zero, survivors, isWinning: false));
        Assert.False(withDeputy.IsLeaderFallPaused);
        Assert.Equal(deputy, withDeputy.Leader);
        Assert.Null(withDeputy.Deputy);
        Assert.Equal(GroupPart.Presses, withDeputy.PartOf(deputy));
        Assert.Equal(GroupPart.FetchesHelp, withDeputy.PartOf(melee3));

        // Case B: Without deputy configured -> after pause, leaderless group drops Covers and FetchesHelp.
        CombatGroup noDeputy = new(Player, new GroupRules { LeaderFallPause = 1.5f }, leader: leader, deputy: null);
        noDeputy.Step(StepSeconds, Vector3.Zero, full, isWinning: true);
        Assert.Equal(GroupPart.Covers, noDeputy.PartOf(melee3));

        Assert.True(noDeputy.ReportLeaderFell(deputy));
        Assert.False(noDeputy.Step(1.0f, Vector3.Zero, survivors, isWinning: false));
        Assert.True(noDeputy.IsLeaderFallPaused);

        // Pause finishes: no deputy, so Covers and FetchesHelp are dropped; melee3 takes Next/Flanks instead.
        Assert.True(noDeputy.Step(0.6f, Vector3.Zero, survivors, isWinning: false));
        Assert.Null(noDeputy.Leader);
        Assert.False(noDeputy.HasEffectiveLeader);
        Assert.Equal(GroupPart.Presses, noDeputy.PartOf(deputy));
        Assert.NotEqual(GroupPart.Covers, noDeputy.PartOf(melee3));
        Assert.NotEqual(GroupPart.FetchesHelp, noDeputy.PartOf(melee3));
        Assert.Equal(GroupPart.Shoots, noDeputy.PartOf(archer));
    }

    [Fact]
    public void Truthful_callouts_fire_only_for_genuine_plans_and_witnessed_events()
    {
        const ulong leader = 10, flanker = 11, coverer = 12, archer = 13, outsider = 99;
        MemberCan meleeOnly = MemberCan.Melee;
        GroupMember[] squad =
        [
            Raider(leader, new(1.8f, 0, 0), meleeOnly, inReach: true),
            Raider(flanker, new(3.2f, 0, 1.5f), MemberCan.Melee | MemberCan.Flank | MemberCan.FetchHelp),
            Raider(coverer, new(3.5f, 0, -1.0f), MemberCan.Melee | MemberCan.Cover),
            Raider(archer, new(8.0f, 0, 0), MemberCan.Shoot),
        ];

        CombatGroup group = new(Player, new GroupRules { MaxNext = 0, AllowCover = true, AllowFlank = true, AllowFetchHelp = true }, leader: leader);
        group.Step(StepSeconds, Vector3.Zero, squad, isWinning: true);

        // Verify every emitted callout strictly matches the speaker's actual assigned part!
        GroupCallout[] initial = group.Callouts.ToArray();
        Assert.Contains(initial, c => c.Speaker == flanker && c.Kind == CalloutKind.Flanks && c.Target == Player);
        Assert.Contains(initial, c => c.Speaker == coverer && c.Kind == CalloutKind.Covers && c.Target == Player);
        Assert.DoesNotContain(initial, c => c.Kind == CalloutKind.FetchesHelp);
        Assert.DoesNotContain(initial, c => c.Kind == CalloutKind.LeaderFell);
        foreach (GroupCallout c in initial)
        {
            if (c.Kind == CalloutKind.Flanks) Assert.Equal(GroupPart.Flanks, group.PartOf(c.Speaker));
            if (c.Kind == CalloutKind.Covers) Assert.Equal(GroupPart.Covers, group.PartOf(c.Speaker));
            if (c.Kind == CalloutKind.FetchesHelp) Assert.Equal(GroupPart.FetchesHelp, group.PartOf(c.Speaker));
        }

        // Outsider or broken member cannot emit truthful Spotted or LeaderFell callouts.
        Assert.False(group.ReportSpotted(outsider, Vector3.Zero));
        Assert.False(group.ReportLeaderFell(outsider));
        Assert.False(group.ReportLeaderFell(leader)); // Leader cannot report their own fall.

        // Valid living member reports spotting the foe.
        Assert.True(group.ReportSpotted(leader, new Vector3(1, 0, 2)));
        Assert.Contains(group.Callouts.ToArray(), c => c.Speaker == leader && c.Kind == CalloutKind.Spotted && c.AboutPlace == new Vector3(1, 0, 2));

        // Transition to not winning after ReassignInterval => FetchesHelp callout fires truthfully for flanker.
        group.Step(1.1f, Vector3.Zero, squad, isWinning: false);
        Assert.Equal(GroupPart.FetchesHelp, group.PartOf(flanker));
        Assert.Contains(group.Callouts.ToArray(), c => c.Speaker == flanker && c.Kind == CalloutKind.FetchesHelp);

        // Witness reports leader fell => LeaderFell callout fires once; repeating fails truthfully because leader already fell.
        Assert.True(group.ReportLeaderFell(coverer));
        Assert.Contains(group.Callouts.ToArray(), c => c.Speaker == coverer && c.Kind == CalloutKind.LeaderFell && c.AboutActor == leader);
        Assert.False(group.ReportLeaderFell(archer));
    }

    [Fact]
    public void GroupTurns_coordinates_MeleeCircle_slots_and_Pressure_with_smooth_handoff_and_flanking()
    {
        const ulong presser = 10, next = 11, flanker = 12, unseenRear = 13;
        MeleeCircle circle = new(CircleTuning, (_, _, _) => true);
        GroupTurns turns = new(circle);
        Pressure pressure = new(StandardPressure);
        Threat tPress = pressure.Adds(); tPress.Noticed();
        Threat tNext = pressure.Adds(); tNext.Noticed();
        Threat tFlank = pressure.Adds(); tFlank.Noticed();
        Threat tUnseen = pressure.Adds(); // Not noticed by player!

        CombatGroup group = new(Player, new GroupRules { AllowCover = false, AllowFlank = true }, leader: presser);
        turns.Add(group);

        MemberCan canMeleeFlank = MemberCan.Melee | MemberCan.Flank;
        GroupMember[] members =
        [
            Raider(presser, new(1.4f, 0, 0), canMeleeFlank, inReach: true, inView: true, striking: true),
            Raider(next, new(2.4f, 0, 0.2f), canMeleeFlank, inReach: false, inView: true),
            Raider(flanker, new(3.0f, 0, 0.4f), canMeleeFlank, inReach: false, inView: true),
            Raider(unseenRear, new(-1.4f, 0, 0), canMeleeFlank, inReach: true, inView: false),
        ];

        group.Step(StepSeconds, Vector3.Zero, members, isWinning: true, foeForward: Vector3.UnitX);
        Assert.Equal(GroupPart.Presses, group.PartOf(presser));
        Assert.Equal(GroupPart.Next, group.PartOf(next));
        Assert.Equal(GroupPart.Flanks, group.PartOf(flanker));

        MeleeBody targetBody = new(Player, Vector3.Zero, 0.25f);
        MeleeTurn pressPlace = turns.Claim(new(new(presser, members[0].Feet, 0.4f), targetBody, 1.5f, InReach: true, Step: 1, Seconds: StepSeconds) { TargetForward = Vector3.UnitX });
        MeleeTurn nextPlace = turns.Claim(new(new(next, members[1].Feet, 0.4f), targetBody, 1.5f, InReach: false, Step: 1, Seconds: StepSeconds) { TargetForward = Vector3.UnitX });
        MeleeTurn flankPlace = turns.Claim(new(new(flanker, members[2].Feet, 0.4f), targetBody, 1.5f, InReach: false, Step: 1, Seconds: StepSeconds) { TargetForward = Vector3.UnitX });
        MeleeTurn unseenPlace = turns.Claim(new(new(unseenRear, members[3].Feet, 0.4f), targetBody, 1.5f, InReach: true, Step: 1, Seconds: StepSeconds) { TargetForward = Vector3.UnitX });

        // Presses holds a close slot; Next holds the waiting/ready ring (Wait); Flanks takes a side slot (~90° from presser, NOT behind presser at 0°!).
        Assert.Equal(MeleeTurnKind.Slot, pressPlace.Kind);
        Assert.Equal(MeleeTurnKind.Wait, nextPlace.Kind);
        Assert.Equal(MeleeTurnKind.Slot, flankPlace.Kind);
        float pressAngle = MathF.Atan2(pressPlace.Point.Z, pressPlace.Point.X);
        float flankAngle = MathF.Atan2(flankPlace.Point.Z, flankPlace.Point.X);
        float separation = MathF.Abs(MathF.Atan2(MathF.Sin(flankAngle - pressAngle), MathF.Cos(flankAngle - pressAngle)));
        Assert.True(separation > MathF.PI * 0.35f, $"Flanker piled behind presser instead of flanking: separation {separation * 180f / MathF.PI:0.0}°.");

        // TurnOrder puts in-view Presses first and out-of-view unseenRear last!
        Span<ulong> order = stackalloc ulong[4];
        int count = turns.TurnOrder(Player, order);
        Assert.Equal(4, count);
        Assert.Equal(presser, order[0]);
        Assert.Equal(unseenRear, order[3]);

        // Next has no close slot yet -> cannot take a Pressure turn (no turn without a usable place).
        Assert.False(turns.TryTakeTurn(next, Player, pressure, tNext, hitsIn: 0.4f, late: 0f, patience: 2f, coming: []));
        // Unannounced out-of-view attacker cannot jump ahead of in-view Presses even though it has a slot.
        Assert.Equal(MeleeTurnKind.Slot, unseenPlace.Kind);
        Assert.False(turns.TryTakeTurn(unseenRear, Player, pressure, tUnseen, hitsIn: 0.4f, late: 0f, patience: 2f, coming: []));
        // Presses gets the turn cleanly.
        Assert.True(turns.TryTakeTurn(presser, Player, pressure, tPress, hitsIn: 0.4f, late: 0f, patience: 2f, coming: []));

        // Smooth handoff: presser enters recovery, Next steps into reach -> Next immediately takes Presses, gets a close slot, and takes the next Pressure turn!
        members[0] = members[0] with { Striking = false, Recovering = true };
        members[1] = members[1] with { Feet = new(1.45f, 0, 0.3f), InReach = true };
        Assert.True(group.Step(StepSeconds, Vector3.Zero, members, isWinning: true, foeForward: Vector3.UnitX));
        Assert.Equal(GroupPart.Presses, group.PartOf(next));

        MeleeTurn handedPlace = turns.Claim(new(new(next, members[1].Feet, 0.4f), targetBody, 1.5f, InReach: true, Step: 2, Seconds: StepSeconds));
        Assert.Equal(MeleeTurnKind.Slot, handedPlace.Kind);
        Assert.True(turns.TryTakeTurn(next, Player, pressure, tNext, hitsIn: 0.4f, late: 0f, patience: 2f, coming: []));
    }

    [Fact]
    public void Companion_has_independent_MeleeCircle_places_and_Pressure_turns_without_spending_players_turns()
    {
        MeleeCircle circle = new(CircleTuning with { Slots = 1 }, (_, _, _) => true);
        GroupTurns turns = new(circle);

        // Player has AtOnce = 1 Pressure; Companion has independent Pressure (or none for NPC-vs-NPC).
        Pressure playerPressure = new(StandardPressure with { AtOnce = 1 });
        Pressure companionPressure = new(StandardPressure with { AtOnce = 1 });

        const ulong wolfOnPlayer = 20, wolfOnCompanion = 21;
        Threat tPlayer = playerPressure.Adds(); tPlayer.Noticed();
        Threat tCompanion = companionPressure.Adds(); tCompanion.Noticed();

        CombatGroup onPlayer = new(Player, new GroupRules { AllowCover = false, AllowFetchHelp = false });
        CombatGroup onCompanion = new(Companion, new GroupRules { AllowCover = false, AllowFetchHelp = false });
        turns.Add(onPlayer);
        turns.Add(onCompanion);

        Vector3 playerFeet = Vector3.Zero;
        Vector3 companionFeet = new(6f, 0, 0);
        onPlayer.Step(StepSeconds, playerFeet, [Raider(wolfOnPlayer, new(1.3f, 0, 0), MemberCan.Melee | MemberCan.Flank, inReach: true)]);
        onCompanion.Step(StepSeconds, companionFeet, [Raider(wolfOnCompanion, new(7.3f, 0, 0), MemberCan.Melee | MemberCan.Flank, inReach: true)]);

        // Even with Slots = 1 on the shared MeleeCircle, both wolves get independent Slot turns on their own targets!
        MeleeTurn pSlot = turns.Claim(new(new(wolfOnPlayer, new(1.3f, 0, 0), 0.4f), new(Player, playerFeet, 0.25f), 1.5f, InReach: true, Step: 1, Seconds: StepSeconds));
        MeleeTurn cSlot = turns.Claim(new(new(wolfOnCompanion, new(7.3f, 0, 0), 0.4f), new(Companion, companionFeet, 0.25f), 1.5f, InReach: true, Step: 1, Seconds: StepSeconds));
        Assert.Equal(MeleeTurnKind.Slot, pSlot.Kind);
        Assert.Equal(MeleeTurnKind.Slot, cSlot.Kind);

        // Wolf attacking companion takes a blow on companionPressure (or null); playerPressure's coming list stays empty
        // and wolfOnPlayer still gets its own Pressure turn without interference.
        Assert.True(turns.TryTakeTurn(wolfOnCompanion, Companion, companionPressure, tCompanion, hitsIn: 0.4f, late: 0f, patience: 2f, coming: []));
        Assert.True(turns.TryTakeTurn(wolfOnCompanion, Companion, pressure: null, threat: null, hitsIn: 0.4f, late: 0f, patience: 2f, coming: []));
        Assert.True(turns.TryTakeTurn(wolfOnPlayer, Player, playerPressure, tPlayer, hitsIn: 0.4f, late: 0f, patience: 2f, coming: []));
    }

    [Fact]
    public void Save_and_restore_round_trips_assignments_timers_and_deterministic_next_steps()
    {
        const ulong leader = 10, deputy = 11, flanker = 12, archer = 13;
        GroupRules rules = new() { ReassignInterval = 1f, LeaderFallPause = 1.5f, AllowCover = false, AllowFlank = true };
        MemberCan can = MemberCan.Melee | MemberCan.Flank | MemberCan.FetchHelp;

        GroupMember[] full =
        [
            Raider(leader, new(1.6f, 0, 0), can, inReach: true),
            Raider(deputy, new(2.5f, 0, 0.5f), can),
            Raider(flanker, new(3.5f, 0, -1.5f), can),
            Raider(archer, new(8.0f, 0, 0), MemberCan.Shoot),
        ];

        CombatGroup original = new(Player, rules, leader: leader, deputy: deputy);
        original.Step(StepSeconds, Vector3.Zero, full, isWinning: true);
        original.Step(0.35f, Vector3.Zero, full, isWinning: true);

        // Round-trip mid-fight via JSON.
        string json = JsonSerializer.Serialize(original.State);
        GroupState restoredState = JsonSerializer.Deserialize<GroupState>(json)!;
        CombatGroup loaded = new(Player, rules) { State = restoredState };

        Assert.Equal(original.Leader, loaded.Leader);
        Assert.Equal(original.Deputy, loaded.Deputy);
        Assert.Equal(original.NextReassignIn, loaded.NextReassignIn, 4);
        foreach (GroupMember m in full)
        {
            Assert.Equal(original.PartOf(m.Id), loaded.PartOf(m.Id));
            Assert.Equal(original.FlankSideOf(m.Id), loaded.FlankSideOf(m.Id));
        }

        // Trigger leader fall on both, then round-trip mid-pause and verify identical deterministic progression!
        Assert.True(original.ReportLeaderFell(deputy));
        Assert.True(loaded.ReportLeaderFell(deputy));
        GroupMember[] survivors = [full[1], full[2], full[3]];
        original.Step(0.75f, Vector3.Zero, survivors, isWinning: false);
        loaded.Step(0.75f, Vector3.Zero, survivors, isWinning: false);

        GroupState pauseSnapshot = JsonSerializer.Deserialize<GroupState>(JsonSerializer.Serialize(loaded.State))!;
        CombatGroup loadedPause = new(Player, rules) { State = pauseSnapshot };
        Assert.True(loadedPause.IsLeaderFallPaused);
        Assert.Equal(original.PauseRemaining, loadedPause.PauseRemaining, 4);

        // Step across pause end and routine reassignments: both match identically on every step!
        for (int step = 0; step < 120; step++)
        {
            bool a = original.Step(0.05f, Vector3.Zero, survivors, isWinning: false);
            bool b = loadedPause.Step(0.05f, Vector3.Zero, survivors, isWinning: false);
            Assert.Equal(a, b);
            Assert.Equal(original.Leader, loadedPause.Leader);
            Assert.Equal(original.IsLeaderFallPaused, loadedPause.IsLeaderFallPaused);
            foreach (GroupMember m in survivors)
            {
                Assert.Equal(original.PartOf(m.Id), loadedPause.PartOf(m.Id));
                Assert.Equal(original.FlankSideOf(m.Id), loadedPause.FlankSideOf(m.Id));
            }
        }
    }

    [Fact]
    public void Wolves_spread_to_opposite_flanks_and_non_group_fighters_pass_through_GroupTurns_unchanged()
    {
        // Three wolves: MaxNext = 0, AllowCover = false, AllowFetchHelp = false -> 1 Presses, 2 Flanks on opposite sides.
        CombatGroup pack = new(Player, new GroupRules { MaxNext = 0, AllowCover = false, AllowFetchHelp = false, NeedsLeaderForCoverAndHelp = false });
        GroupMember[] wolves =
        [
            Raider(30, new(1.5f, 0, 0), MemberCan.Melee | MemberCan.Flank, inReach: true),
            Raider(31, new(3.0f, 0, 0.2f), MemberCan.Melee | MemberCan.Flank),
            Raider(32, new(3.2f, 0, -0.2f), MemberCan.Melee | MemberCan.Flank),
        ];
        pack.Step(StepSeconds, Vector3.Zero, wolves, isWinning: true, foeForward: Vector3.UnitX);
        Assert.Equal(GroupPart.Presses, pack.PartOf(30));
        Assert.Equal(GroupPart.Flanks, pack.PartOf(31));
        Assert.Equal(GroupPart.Flanks, pack.PartOf(32));
        Assert.Equal(-pack.FlankSideOf(31), pack.FlankSideOf(32));
        Assert.NotEqual((sbyte)0, pack.FlankSideOf(31));

        // Non-group fighters through GroupTurns produce bit-for-bit identical MeleeTurns to bare MeleeCircle.
        MeleeCircle bare = new(CircleTuning, (_, _, _) => true);
        GroupTurns wrapped = new(new MeleeCircle(CircleTuning, (_, _, _) => true));
        wrapped.Add(pack);
        MeleeBody otherTarget = new(999, new(50, 0, 0), 0.25f);
        for (ulong s = 1; s <= 15; s++)
        {
            for (int i = 0; i < 6; i++)
            {
                MeleeBody body = new(500 + (ulong)i, otherTarget.Feet + new Vector3(MathF.Cos(i) * 3f, 0, MathF.Sin(i) * 3f), 0.4f);
                MeleeClaim claim = new(body, otherTarget, 1.5f, i % 2 == 0, s, StepSeconds);
                Assert.Equal(bare.Claim(claim), wrapped.Claim(claim));
            }
        }
    }

    [Fact]
    public void Rules_validation_rejects_invalid_values()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CombatGroup(Player, new GroupRules { ReassignInterval = 0f }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CombatGroup(Player, new GroupRules { LeaderFallPause = -1f }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CombatGroup(Player, new GroupRules { FlankAngle = MathF.PI }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CombatGroup(Player, new GroupRules { CoverFraction = 1f }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CombatGroup(Player, new GroupRules { MaxPressing = -1 }));
    }

    [Fact]
    public void One_hundred_actors_in_fighting_groups_step_with_zero_allocations_and_under_tenth_of_a_millisecond()
    {
        // 20 independent fighting groups of 5 fighters each = 100 actors coordinated through GroupTurns + MeleeCircle + Pressure.
        const int groupCount = 20;
        const int membersPerGroup = 5;
        MeleeCircle circle = new(CircleTuning with { PreferInFront = true }, (_, _, _) => true);
        GroupTurns turns = new(circle);
        CombatGroup[] groups = new CombatGroup[groupCount];
        GroupMember[][] rosters = new GroupMember[groupCount][];
        MeleeBody[] targets = new MeleeBody[groupCount];
        Pressure[] pressures = new Pressure[groupCount];
        Threat[][] threats = new Threat[groupCount][];

        MemberCan meleeCan = MemberCan.Melee | MemberCan.Flank | MemberCan.Cover | MemberCan.FetchHelp;
        for (int g = 0; g < groupCount; g++)
        {
            ulong targetId = 10_000UL + (ulong)g;
            Vector3 targetPos = new(g * 20f, 0f, 0f);
            targets[g] = new MeleeBody(targetId, targetPos, 0.25f);
            pressures[g] = new Pressure(StandardPressure);
            ulong baseId = 100_000UL + (ulong)(g * membersPerGroup);
            groups[g] = new CombatGroup(targetId, new GroupRules(), leader: baseId, deputy: baseId + 1);
            turns.Add(groups[g]);

            rosters[g] = new GroupMember[membersPerGroup];
            threats[g] = new Threat[membersPerGroup];
            for (int m = 0; m < membersPerGroup; m++)
            {
                ulong id = baseId + (ulong)m;
                Threat threat = pressures[g].Adds();
                threat.Noticed();
                threats[g][m] = threat;
                bool isArcher = m == membersPerGroup - 1;
                Vector3 pos = targetPos + new Vector3(isArcher ? 7f : 1.4f + m * 0.7f, 0f, (m - 2) * 0.5f);
                rosters[g][m] = new GroupMember(id, pos, isArcher ? MemberCan.Shoot : meleeCan, InReach: m == 0, InView: true)
                {
                    Threat = threat,
                };
            }
        }

        ulong step = 0;
        Span<ulong> orderBuf = stackalloc ulong[membersPerGroup];
        void StepGroupOnly(Span<ulong> order)
        {
            for (int g = 0; g < groupCount; g++)
            {
                pressures[g].Step(StepSeconds);
                groups[g].Step(StepSeconds, targets[g].Feet, rosters[g], isWinning: true, foeForward: Vector3.UnitX);
                int count = turns.TurnOrder(targets[g].Id, order);
                if (count > 0)
                {
                    int firstIdx = (int)(order[0] - (100_000UL + (ulong)(g * membersPerGroup)));
                    turns.TryTakeTurn(order[0], targets[g].Id, pressures[g], threats[g][firstIdx], 0.4f, 0f, 2f, []);
                }
            }
        }
        void StepAll(Span<ulong> order)
        {
            step++;
            for (int g = 0; g < groupCount; g++)
            {
                pressures[g].Step(StepSeconds);
                groups[g].Step(StepSeconds, targets[g].Feet, rosters[g], isWinning: true, foeForward: Vector3.UnitX);
                for (int m = 0; m < membersPerGroup; m++)
                {
                    ref readonly GroupMember member = ref rosters[g][m];
                    if ((member.Can & MemberCan.Melee) == 0) continue;
                    turns.Claim(new(new(member.Id, member.Feet, 0.4f), targets[g], 1.5f, member.InReach, step, StepSeconds)
                    {
                        TargetForward = Vector3.UnitX,
                    });
                }
                int count = turns.TurnOrder(targets[g].Id, order);
                if (count > 0)
                {
                    int firstIdx = (int)(order[0] - (100_000UL + (ulong)(g * membersPerGroup)));
                    turns.TryTakeTurn(order[0], targets[g].Id, pressures[g], threats[g][firstIdx], 0.4f, 0f, 2f, []);
                }
            }
        }

        // Warm up JIT, dictionaries, and caches across multiple reassignment cycles.
        for (int i = 0; i < 180; i++) StepAll(orderBuf);

        // Steady-state heap allocation check: 0 bytes across 120 full 100-actor steps (groups + GroupTurns + MeleeCircle + Pressure)!
        ulong[] heapScratch = new ulong[membersPerGroup];
        long bytes = Memory.Least(5, () =>
        {
            for (int i = 0; i < 120; i++) StepAll(heapScratch);
        });
        Assert.Equal(0, bytes);

        // Steady-state wall-clock timing check for 100-actor group coordination (docs/minds-in-code.md: < 0.1 ms/step).
        const int measuredSteps = 1000;
        Stopwatch swGroup = Stopwatch.StartNew();
        for (int i = 0; i < measuredSteps; i++) StepGroupOnly(orderBuf);
        swGroup.Stop();
        double groupMsPerStep = swGroup.Elapsed.TotalMilliseconds / measuredSteps;

        Stopwatch swAll = Stopwatch.StartNew();
        for (int i = 0; i < measuredSteps; i++) StepAll(orderBuf);
        swAll.Stop();
        double combinedMsPerStep = swAll.Elapsed.TotalMilliseconds / measuredSteps;

        output.WriteLine($"100 actors (20 groups x 5): group+pressure+turnOrder = {groupMsPerStep:0.0000} ms/step; combined with 80 MeleeCircle claims = {combinedMsPerStep:0.0000} ms/step; steady-state alloc = {bytes} B");
        Assert.True(groupMsPerStep < 0.1, $"100-actor group coordination averaged {groupMsPerStep:0.0000} ms/step, exceeding 0.1 ms/step budget.");
    }
}
