using System.Numerics;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Walking;

/// <summary>
/// The melee circle's rules on their own: who gets a slot, who waits and where, and each way a slot is given up.
/// The ground is open unless a test says otherwise.
/// </summary>
public sealed class MeleeCircleTests
{
    private static readonly MeleeCircleTuning Tuning = new(Slots: 4, Gap: .1f, WaitMargin: .5f, Approach: 2f, KeepPace: .75f, PatienceSeconds: 4f);
    private static readonly MeleeBody Target = new(1, Vector3.Zero, .25f);
    private const float Reach = 1.5f;
    private const float Body = .4f;

    /// <summary>The circle's ring, the waiting ring, and how far off an attacker still claims a turn, for <see cref="Body"/>.</summary>
    private const float Ring = 1.35f, Waiting = Ring + 2 * Body + .1f + .5f, Claims = Waiting + 2f;

    private static MeleeBody At(ulong id, float angleDegrees, float distance) =>
        new(id, new Vector3(MathF.Cos(angleDegrees * MathF.PI / 180f), 0f, MathF.Sin(angleDegrees * MathF.PI / 180f)) * distance, Body);

    private static MeleeTurn Claim(MeleeCircle circle, MeleeBody attacker, ulong step, bool inReach = false, MeleeBody? target = null) =>
        circle.Claim(new(attacker, target ?? Target, Reach, inReach, step, 1f / 60f));

    [Fact]
    public void Four_attackers_get_slots_and_the_rest_wait_on_a_ring_outside_the_circle_facing_it()
    {
        MeleeCircle circle = new(Tuning, (_, _, _) => true);
        MeleeTurn[] turns = [.. Enumerable.Range(0, 7).Select(index => Claim(circle, At(100 + (ulong)index, index * 51f, 4f), 1))];
        Assert.Equal(4, turns.Count(turn => turn.Kind == MeleeTurnKind.Slot));
        Assert.Equal(4, circle.HoldersOf(Target.Id).Count);
        foreach (MeleeTurn wait in turns.Where(turn => turn.Kind == MeleeTurnKind.Wait))
            Assert.Equal(Waiting, Planar(wait.Point), .001f);
        foreach (MeleeTurn slot in turns.Where(turn => turn.Kind == MeleeTurnKind.Slot))
            Assert.Equal(Ring, Planar(slot.Point), .001f);
    }

    [Fact]
    public void Slots_never_overlap_so_attackers_coming_from_one_side_are_spread_around_the_circle()
    {
        MeleeCircle circle = new(Tuning, (_, _, _) => true);
        MeleeTurn[] slots = [.. Enumerable.Range(0, 4).Select(index => Claim(circle, At(100 + (ulong)index, 90f + index, 4f), 1))];
        Assert.All(slots, slot => Assert.Equal(MeleeTurnKind.Slot, slot.Kind));
        float halfWidth = MathF.Asin((Body + .05f) / Ring);
        for (int first = 0; first < slots.Length; first++)
            for (int second = first + 1; second < slots.Length; second++)
                Assert.True(Angle(slots[first].Point, slots[second].Point) >= 2 * halfWidth - 1e-3f, "Two slots overlap.");
    }

    [Fact]
    public void Bodies_too_wide_for_four_slots_get_fewer()
    {
        MeleeCircle circle = new(Tuning, (_, _, _) => true);
        // Each body spans about a hundred degrees of the circle at its reach: only three fit.
        MeleeBody Wide(ulong id, float angle) => At(id, angle, 4f) with { Radius = 1.1f };
        MeleeTurn[] turns = [.. Enumerable.Range(0, 4).Select(index => circle.Claim(new(Wide(100 + (ulong)index, index * 90f), Target, Reach, false, 1, 1f / 60f)))];
        Assert.Equal(3, turns.Count(turn => turn.Kind == MeleeTurnKind.Slot));
    }

    [Fact]
    public void No_slot_is_handed_out_on_ground_the_grid_does_not_reach_so_a_corridor_fight_lines_up()
    {
        // A corridor along x: only slots within a few degrees of its line can be stood on.
        MeleeCircle circle = new(Tuning, (target, place, _) => MathF.Abs(place.Z - target.Feet.Z) < .3f);
        MeleeTurn[] turns = [.. Enumerable.Range(0, 5).Select(index => Claim(circle, At(100 + (ulong)index, index % 2 == 0 ? 3f * index : 180f - 3f * index, 4f), 1))];
        Assert.Equal(2, turns.Count(turn => turn.Kind == MeleeTurnKind.Slot));
        Assert.All(turns.Where(turn => turn.Kind == MeleeTurnKind.Slot), slot => Assert.True(MathF.Abs(slot.Point.Z) < .3f, $"A slot at {slot.Point} is off the corridor."));
    }

    [Fact]
    public void One_attacker_alone_takes_a_slot_where_it_stands_and_is_on_its_way_while_the_ground_there_allows_none()
    {
        MeleeCircle open = new(Tuning, (_, _, _) => true);
        MeleeTurn first = Claim(open, At(100, 30f, 4f), 1);
        Assert.Equal(MeleeTurnKind.Slot, first.Kind);
        Assert.Equal(30f * MathF.PI / 180f, MathF.Atan2(first.Point.Z, first.Point.X), .001f);

        // A target on a ledge or behind a rail, with no ground for a slot anywhere round it: none is handed out, and
        // standing there waiting for one would be for ever.
        MeleeCircle shut = new(Tuning, (_, _, _) => false);
        Assert.Equal(MeleeTurnKind.OnItsWay, Claim(shut, At(100, 30f, 4f), 1).Kind);
        Assert.Equal(MeleeTurnKind.OnItsWay, Claim(shut, At(100, 30f, 2f), 2).Kind);
        Assert.Empty(shut.HoldersOf(Target.Id));
        Assert.Empty(shut.WaitingFor(Target.Id));
    }

    [Fact]
    public void One_that_already_strikes_from_where_it_stands_has_its_slot_there_whatever_the_ground_but_no_more_than_the_slots()
    {
        MeleeCircle circle = new(Tuning with { Slots = 2 }, (_, _, _) => false);
        for (ulong step = 1; step <= 3; step++)
        {
            // Not at the point on the ring before it, which the ground doesn't allow: it would go there between two strikes.
            MeleeBody first = At(100, 0f, 1.2f);
            Assert.Equal(new MeleeTurn(MeleeTurnKind.Slot, first.Feet), Claim(circle, first, step, inReach: true));
            // Right behind the first there is none for it: that one has it.
            Assert.Equal(MeleeTurnKind.Wait, Claim(circle, At(101, 5f, 1.4f), step, inReach: true).Kind);
            Assert.Equal(MeleeTurnKind.Slot, Claim(circle, At(102, 180f, 1.2f), step, inReach: true).Kind);
            Assert.Equal(MeleeTurnKind.Wait, Claim(circle, At(103, 90f, 1.2f), step, inReach: true).Kind);
        }
        // Out of reach again, it has nowhere to stand.
        Assert.Equal(MeleeTurnKind.OnItsWay, Claim(circle, At(100, 0f, 2.5f), 4).Kind);
        Assert.False(circle.Holds(100, Target.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_beside_a_holder_that_reaches_its_target_and_has_nowhere_to_wait_strikes_too(bool ring)
    {
        // A doorway: the circle's ring is ground there or just isn't, and nothing behind it is.
        MeleeCircle circle = new(Tuning, (target, place, _) => ring && Vector3.Distance(target.Feet, place) < Ring + .1f && place.X > 1.27f);
        MeleeBody first = At(100, 18f, 1.4f), second = At(101, -14f, 1.4f);
        Assert.True(Vector3.Distance(first.Feet, second.Feet) < 2 * Body, "They stand closer than two slots on the ring do.");
        for (ulong step = 1; step <= 600; step++)
        {
            Assert.Equal(MeleeTurnKind.Slot, Claim(circle, first, step, inReach: true).Kind);
            Assert.Equal(new MeleeTurn(MeleeTurnKind.Slot, second.Feet), Claim(circle, second, step, inReach: true));
            // One behind them can't strike past them.
            Assert.Equal(MeleeTurnKind.Wait, Claim(circle, At(102, 16f, 1.48f), step, inReach: true).Kind);
        }
        // The target steps back: the second had no place on the ring of its own, and keeps none.
        Assert.NotEqual(MeleeTurnKind.Slot, Claim(circle, At(101, -14f, 2f), 601).Kind);
    }

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(0, 2, 1)]
    [InlineData(1, 0, 2)]
    [InlineData(2, 1, 0)]
    public void Nobody_strikes_through_one_that_strikes_from_a_doorway_whoever_came_first(int one, int two, int three)
    {
        // The middle one stands nearest its target, a little before the last, and beside the first.
        MeleeCircle circle = new(Tuning, (_, _, _) => false);
        MeleeBody[] bodies = [At(100, 0f, 1.48f), At(101, 35f, .78f), At(102, 57f, 1.49f)];
        MeleeTurnKind[] turns = new MeleeTurnKind[3];
        for (ulong step = 1; step <= 60; step++)
            foreach (int i in new[] { one, two, three }) turns[i] = Claim(circle, bodies[i], step, inReach: true).Kind;
        Assert.Equal([MeleeTurnKind.Slot, MeleeTurnKind.Slot, MeleeTurnKind.Wait], turns);
    }

    [Fact]
    public void One_with_a_place_on_the_circle_loses_it_to_one_that_strikes_from_a_doorway_before_it()
    {
        // The ring is ground in the doorway, and nothing behind it is. The rear one comes first and has the only place there.
        MeleeCircle circle = new(Tuning, (target, place, _) => Vector3.Distance(target.Feet, place) < Ring + .1f && place.X > 1.27f);
        MeleeBody rear = At(100, 0f, 1.49f), front = At(101, 0f, .68f);
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, rear, 1, inReach: true).Kind);
        for (ulong step = 1; step <= 60; step++)
        {
            Assert.Equal(MeleeTurnKind.Slot, Claim(circle, front, step, inReach: true).Kind);
            Assert.Equal(MeleeTurnKind.Wait, Claim(circle, rear, step + 1, inReach: true).Kind);
        }
    }

    [Fact]
    public void One_with_a_wall_all_along_its_side_comes_round_it_and_takes_its_slot_once_it_is_past()
    {
        // The wall runs south of the target. Straight across it the attacker is as near as anyone who waits.
        MeleeCircle circle = new(Tuning, (_, place, _) => place.Z > -.5f);
        Assert.Equal(MeleeTurnKind.OnItsWay, Claim(circle, At(100, 270f, 3f), 1).Kind);
        Assert.Equal(MeleeTurnKind.OnItsWay, Claim(circle, At(100, 300f, 3f), 2).Kind);
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, At(100, 350f, 3f), 3).Kind);
    }

    [Fact]
    public void One_with_no_ground_on_its_side_is_told_so_from_memory_until_it_moves_or_a_while_has_passed()
    {
        bool open = false;
        int asked = 0;
        MeleeCircle circle = new(Tuning, (_, _, _) => { asked++; return open; });
        ulong step = 1;
        Assert.Equal(MeleeTurnKind.OnItsWay, Claim(circle, At(100, 0f, 3f), step).Kind);
        Assert.InRange(asked, 1, 11);
        // For one slot of the ring: what lies past the ground's end is not asked about.
        asked = 0;
        Assert.Equal(MeleeTurnKind.OnItsWay, Claim(circle, At(100, 0f, 2.9f), ++step).Kind);
        Assert.Equal(0, asked);
        // Both walk on together, and nothing has changed between them.
        MeleeBody along = Target with { Feet = new(5, 0, 0) };
        Assert.Equal(MeleeTurnKind.OnItsWay, Claim(circle, At(100, 0f, 3f) with { Feet = new(8, 0, 0) }, ++step, target: along).Kind);
        Assert.Equal(0, asked);

        // It has moved some way about its target: the ground is looked at again.
        Claim(circle, At(100, 10f, 3f), ++step);
        Assert.True(asked > 0);
        // It stands, and the door before it opens.
        open = true;
        ulong since = step;
        while (Claim(circle, At(100, 10f, 3f), ++step).Kind != MeleeTurnKind.Slot) Assert.True(step - since < 30, "It never saw the door open.");
    }

    [Fact]
    public void A_waiter_that_cannot_reach_any_free_slot_gives_way_to_the_next_so_a_free_slot_never_stands_empty()
    {
        // A corridor along x with one attacker east of the target: the next behind it can't walk round to the slot west.
        MeleeCircle circle = new(Tuning, Corridor);
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, At(100, 0f, 2f), 1).Kind);
        Assert.Equal(MeleeTurnKind.Wait, Claim(circle, At(200, 0f, 3.5f), 2).Kind);
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, At(201, 180f, 4.5f), 2).Kind);
    }

    [Fact]
    public void A_gap_between_held_slots_just_wide_enough_for_one_more_is_found()
    {
        MeleeCircle circle = new(Tuning, (_, _, _) => true);
        float halfWidth = MathF.Asin((Body + .05f) / Ring) * 180f / MathF.PI;
        // Two holders leave a gap a degree and a half wider than one more body needs, between the circle's search steps
        // from where the third stands: it takes that gap, beside its own bearing, not one round the far side.
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, At(100, 0f, 4f), 1).Kind);
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, At(101, 4f * halfWidth + 1.5f, Ring), 1).Kind);
        MeleeTurn third = Claim(circle, At(102, 2f * halfWidth + 4f, 4f), 1);
        Assert.Equal(MeleeTurnKind.Slot, third.Kind);
        Assert.InRange(MathF.Atan2(third.Point.Z, third.Point.X) * 180f / MathF.PI, 2f * halfWidth, 2f * halfWidth + 1.5f);
    }

    [Fact]
    public void An_attacker_far_off_is_on_its_way_and_takes_no_slot_until_near()
    {
        MeleeCircle circle = new(Tuning, (_, _, _) => true);
        Assert.Equal(MeleeTurnKind.OnItsWay, Claim(circle, At(100, 0f, Claims + 1f), 1).Kind);
        Assert.Empty(circle.HoldersOf(Target.Id));
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, At(100, 0f, Claims - .5f), 2).Kind);
    }

    [Fact]
    public void A_holder_lets_its_slot_go_when_it_changes_target_and_the_nearest_waiter_takes_it()
    {
        MeleeCircle circle = new(Tuning, (_, _, _) => true);
        Fill(circle, 1);
        Assert.Equal(MeleeTurnKind.Wait, Claim(circle, At(200, 10f, 4.5f), 1).Kind);
        Assert.Equal(MeleeTurnKind.Wait, Claim(circle, At(201, 200f, 3.5f), 1).Kind);
        MeleeBody other = new(2, new Vector3(30, 0, 0), .25f);
        Claim(circle, At(100, 0f, 4f), 2, target: other);
        Assert.False(circle.Holds(100, Target.Id));
        // The farther waiter claims first, but the nearer one is still waiting: the slot is the nearer one's.
        Assert.Equal(MeleeTurnKind.Wait, Claim(circle, At(200, 10f, 4.5f), 2).Kind);
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, At(201, 200f, 3.5f), 2).Kind);
    }

    /// <summary>The others may have the place still, and it may itself once a while has passed or the target has moved on.</summary>
    [Fact]
    public void A_holder_that_finds_no_way_to_its_slot_has_another_for_a_while()
    {
        MeleeCircle circle = new(Tuning, (_, _, _) => true);
        MeleeBody one = At(10, 0, 2), other = At(11, 0, 2.2f);
        Vector3 first = Claim(circle, one, 1).Point;
        circle.NoWay(one.Id);
        Assert.Equal(first, Claim(circle, other, 2).Point);
        circle.Release(other.Id);
        for (ulong step = 2; step <= 120; step++)
        {
            MeleeTurn turn = Claim(circle, one, step);
            Assert.Equal(MeleeTurnKind.Slot, turn.Kind);
            Assert.True(Vector3.Distance(turn.Point, first) > Body, $"In step {step} it is sent to {turn.Point} again.");
        }
        circle.Release(one.Id);
        Assert.Equal(first, Claim(circle, one, 121).Point);
        circle.NoWay(one.Id);
        Assert.Equal(first + Vector3.UnitZ, Claim(circle, one with { Feet = one.Feet + Vector3.UnitZ }, 122, target: Target with { Feet = Vector3.UnitZ }).Point);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Nobody_is_sent_past_a_place_they_found_no_way_to(bool another)
    {
        // Somebody stands before it and there is no ground to the one side, so its place is on the other. Without a way
        // there, all that is left lies behind that place.
        MeleeCircle circle = new(Tuning, (_, at, _) => at.Z > -.1f);
        Claim(circle, At(10, 0, 2), 1);
        MeleeBody one = At(11, 5, 2.2f);
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, one, 1).Kind);
        circle.NoWay(one.Id);
        // Also when somebody else has that place by now.
        if (another) Assert.Equal(MeleeTurnKind.Slot, Claim(circle, At(12, 40, 2), 2).Kind);
        Assert.NotEqual(MeleeTurnKind.Slot, Claim(circle, one, 2).Kind);
    }

    [Fact]
    public void One_that_stands_before_a_place_without_a_way_is_sent_beside_it_but_not_past_the_next_without_one()
    {
        MeleeCircle circle = new(Tuning, (_, at, _) => at.Z > -.1f);
        MeleeBody one = At(10, 0, 2);
        Assert.Equal(0f, Claim(circle, one, 1).Point.Z, .001f);
        circle.NoWay(one.Id);
        MeleeTurn beside = Claim(circle, one, 2);
        Assert.Equal(MeleeTurnKind.Slot, beside.Kind);
        Assert.True(beside.Point.Z > .1f);
        circle.NoWay(one.Id);
        Assert.NotEqual(MeleeTurnKind.Slot, Claim(circle, one, 3).Kind);
    }

    [Fact]
    public void A_holder_that_dies_or_flees_releases_its_slot_and_one_that_stops_claiming_is_let_go()
    {
        MeleeCircle circle = new(Tuning, (_, _, _) => true);
        Fill(circle, 1);
        circle.Release(100);
        Assert.False(circle.Holds(100, Target.Id));
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, At(200, 0f, 4f), 2).Kind);

        // 101 stops claiming without a release (removed from the scene): it is let go once it is stale.
        for (ulong step = 3; step < 40; step++)
            foreach (ulong id in new ulong[] { 102, 103, 200 }) Claim(circle, At(id, (id - 100f) * 90f, 4f), step, inReach: true);
        Assert.False(circle.Holds(101, Target.Id));
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, At(300, 90f, 4f), 40).Kind);
    }

    [Fact]
    public void A_holder_knocked_or_left_further_off_than_the_waiting_ring_loses_its_slot()
    {
        MeleeCircle circle = new(Tuning, (_, _, _) => true);
        Fill(circle, 1);
        Assert.Equal(MeleeTurnKind.OnItsWay, Claim(circle, At(100, 0f, Claims + .5f), 2).Kind);
        Assert.False(circle.Holds(100, Target.Id));
    }

    [Fact]
    public void A_holder_that_cannot_reach_its_target_gives_its_slot_to_one_waiting_once_its_patience_runs_out()
    {
        MeleeCircle circle = new(Tuning, (_, _, _) => true);
        Fill(circle, 1);
        ulong step = 2;
        // 100 is stuck short of its target; the others strike. 200 waits.
        for (; step < 2 + 60 * 4 + 5; step++)
        {
            Claim(circle, At(100, 0f, 4f), step);
            foreach (ulong id in new ulong[] { 101, 102, 103 }) Claim(circle, At(id, (id - 100f) * 90f, 4f), step, inReach: true);
            Claim(circle, At(200, 45f, 3.5f), step);
        }
        Assert.False(circle.Holds(100, Target.Id));
        Assert.True(circle.Holds(200, Target.Id));
    }

    [Fact]
    public void A_stuck_holder_nearer_the_target_than_the_waiter_does_not_take_its_slot_back_once_its_patience_runs_out()
    {
        MeleeCircle circle = new(Tuning with { Slots = 1 }, (_, _, _) => true);
        MeleeBody stuck = At(100, 0f, 2f), waiter = At(200, 180f, 3f);
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, stuck, 1).Kind);
        ulong step = 2;
        // Either order each update: the stuck holder never reaches its target; the waiter waits.
        for (; step < 2 + 60 * 4 + 5; step++)
        {
            if (step % 2 == 0) { Claim(circle, stuck, step); Claim(circle, waiter, step); }
            else { Claim(circle, waiter, step); Claim(circle, stuck, step); }
        }
        Assert.True(circle.Holds(200, Target.Id));
        // And it keeps it: the one that gave up waits while the other holds.
        for (ulong end = step + 120; step < end; step++)
        {
            Assert.Equal(MeleeTurnKind.Wait, Claim(circle, stuck, step).Kind);
            Assert.Equal(MeleeTurnKind.Slot, Claim(circle, waiter, step, inReach: true).Kind);
        }
    }

    [Fact]
    public void A_holder_that_gave_up_its_slot_takes_it_back_when_the_only_waiter_can_reach_no_slot()
    {
        // A corridor along x. One strikes from the east, and the waiter behind it can't walk round to the holder's slot west.
        MeleeCircle circle = new(Tuning with { Slots = 2 }, Corridor);
        MeleeBody striker = At(99, 0f, 1.3f), holder = At(100, 180f, 2f), waiter = At(200, 0f, 3f);
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, striker, 1, inReach: true).Kind);
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, holder, 1).Kind);
        ulong step = 2;
        // Its patience runs out with a waiter there, so it gives its slot up.
        bool gaveUp = false;
        for (; step < 2 + 60 * 4 + 5; step++)
        {
            Claim(circle, striker, step, inReach: true);
            gaveUp |= Claim(circle, holder, step).Kind == MeleeTurnKind.Wait;
            Claim(circle, waiter, step);
        }
        Assert.True(gaveUp);
        // The waiter can take no slot, so the one that gave its slot up takes it back and, now striking, keeps it.
        for (ulong settle = step + 3; step < settle; step++)
        {
            Claim(circle, striker, step, inReach: true);
            Claim(circle, holder, step, inReach: true);
            Claim(circle, waiter, step);
        }
        for (ulong end = step + 120; step < end; step++)
        {
            Claim(circle, striker, step, inReach: true);
            Assert.Equal(MeleeTurnKind.Slot, Claim(circle, holder, step, inReach: true).Kind);
            Assert.Equal(MeleeTurnKind.Wait, Claim(circle, waiter, step).Kind);
        }
    }

    [Fact]
    public void Slots_stand_where_the_strike_as_measured_is_within_reach_so_four_wide_bodies_fit_round_one_target()
    {
        // Bodies as wide as an orc's sprite, from four sides of one target, each striking 2 m.
        MeleeTurn[] Claims(float measuredShort)
        {
            MeleeCircle circle = new(Tuning, (_, _, _) => true);
            return [.. Enumerable.Range(0, 4).Select(index =>
                circle.Claim(new(At(100 + (ulong)index, index * 90f, 4f) with { Radius = 1.3f }, Target, 2f, false, 1, 1f / 60f, measuredShort)))];
        }
        // Measured between the feet: a ring at 1.8 m leaves room for three such bodies from these sides.
        Assert.Equal(3, Claims(0f).Count(turn => turn.Kind == MeleeTurnKind.Slot));
        // Measured half a metre short of the feet (from one body's front to the other's side): the ring stands where that
        // measure is 1.8 m, 2.3 m between the feet, and all four fit.
        MeleeTurn[] turns = Claims(.5f);
        Assert.All(turns, turn => Assert.Equal(MeleeTurnKind.Slot, turn.Kind));
        Assert.All(turns, turn => Assert.Equal(2.3f, Planar(turn.Point), .01f));
    }

    [Fact]
    public void A_standing_waiter_keeps_its_place_until_the_fight_moves_off_by_more_than_its_pace()
    {
        MeleeCircle circle = new(Tuning, (_, _, _) => true);
        Fill(circle, 1);
        MeleeBody waiter = At(200, 0f, Waiting);
        Assert.True(Claim(circle, waiter, 2).Standing);
        MeleeBody shifted = Target with { Feet = new Vector3(0, 0, .5f) };
        Assert.True(Claim(circle, waiter, 3, target: shifted).Standing);
        MeleeBody moved = Target with { Feet = new Vector3(-1.5f, 0, 0) };
        MeleeTurn after = Claim(circle, waiter, 4, target: moved);
        Assert.Equal(MeleeTurnKind.Wait, after.Kind);
        Assert.False(after.Standing);
    }

    /// <summary>Ground in a corridor along x, with room for one abreast.</summary>
    private static bool Corridor(MeleeBody target, Vector3 place, float body) => MathF.Abs(place.Z - target.Feet.Z) < .3f;

    /// <summary>Four holders, 100 to 103, at a quarter turn apart, four metres off.</summary>
    private static void Fill(MeleeCircle circle, ulong step)
    {
        for (int index = 0; index < 4; index++)
            Assert.Equal(MeleeTurnKind.Slot, Claim(circle, At(100 + (ulong)index, index * 90f, 4f), step).Kind);
    }

    private static float Planar(Vector3 point) => new Vector2(point.X, point.Z).Length();

    private static float Angle(Vector3 first, Vector3 second) =>
        MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(new(first.X, first.Z)), Vector2.Normalize(new(second.X, second.Z))), -1f, 1f));

    [Fact]
    public void A_big_crowd_claims_every_step_without_allocating()
    {
        MeleeCircle circle = new(Tuning, (_, _, _) => true);
        void Everyone(ulong step)
        {
            for (int index = 0; index < 60; index++) Claim(circle, At(100 + (ulong)index, index * 37f, 2f + index % 7), step, inReach: index % 3 == 0);
        }
        // Slots and places settle, the dictionaries reach their size and the code is compiled.
        ulong step = 0;
        while (step < 150) Everyone(++step);
        Assert.Equal(0, Memory.Least(5, () => { for (int i = 0; i < 60; i++) Everyone(++step); }));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(4, false)]
    [InlineData(4, true)]
    public void On_step_one_in_a_corridor_the_attacker_in_reach_gets_the_slot_whichever_claims_first(int slots, bool farFirst)
    {
        // One-sided corridor along +x (wall behind target at x < 0): only one geometric slot exists at +x.
        MeleeCircle circle = new(Tuning with { Slots = slots }, (target, place, _) => place.X > 0f && MathF.Abs(place.Z - target.Feet.Z) < .3f);
        MeleeBody far = At(100, 0f, 4f), near = At(101, 0f, 1.35f);

        MeleeTurn nearTurn;
        if (farFirst)
        {
            Assert.Equal(MeleeTurnKind.Slot, Claim(circle, far, 1, inReach: false).Kind);
            nearTurn = Claim(circle, near, 1, inReach: true);
        }
        else
        {
            nearTurn = Claim(circle, near, 1, inReach: true);
            Assert.Equal(MeleeTurnKind.Wait, Claim(circle, far, 1, inReach: false).Kind);
        }
        Assert.Equal(MeleeTurnKind.Slot, nearTurn.Kind);
        Assert.True(circle.Holds(near.Id, Target.Id));
        Assert.False(circle.Holds(far.Id, Target.Id));

        for (ulong step = 2; step <= 60; step++)
        {
            if (farFirst)
            {
                Assert.Equal(MeleeTurnKind.Wait, Claim(circle, far, step, inReach: false).Kind);
                Assert.Equal(MeleeTurnKind.Slot, Claim(circle, near, step, inReach: true).Kind);
            }
            else
            {
                Assert.Equal(MeleeTurnKind.Slot, Claim(circle, near, step, inReach: true).Kind);
                Assert.Equal(MeleeTurnKind.Wait, Claim(circle, far, step, inReach: false).Kind);
            }
        }
    }

    [Fact]
    public void Loading_a_save_mid_fight_keeps_the_corridor_striker_in_its_slot_even_when_far_attackers_claim_first()
    {
        // Six attackers lined up along a one-sided corridor: 100 is striking at 1.35 m; 101..105 queue behind up to 5.5 m.
        static MeleeCircle MakeCircle() => new(Tuning, (target, place, _) => place.X > 0f && MathF.Abs(place.Z - target.Feet.Z) < .3f);
        MeleeBody[] attackers = [At(100, 0f, 1.35f), At(101, 0f, 2.3f), At(102, 0f, 3.1f), At(103, 0f, 3.9f), At(104, 0f, 4.7f), At(105, 0f, 5.5f)];

        // Before save: 100 holds the slot and strikes.
        MeleeCircle before = MakeCircle();
        for (ulong step = 1; step <= 10; step++)
            foreach (MeleeBody body in attackers) Claim(before, body, step, inReach: body.Id == 100);
        Assert.True(before.Holds(100, Target.Id));

        // After save load: fresh MeleeCircle with no saved turns, and actors happen to claim furthest-first.
        MeleeCircle loaded = MakeCircle();
        for (ulong step = 1; step <= 60; step++)
        {
            for (int i = attackers.Length - 1; i >= 0; i--)
            {
                MeleeTurn turn = Claim(loaded, attackers[i], step, inReach: attackers[i].Id == 100);
                if (attackers[i].Id == 100) Assert.Equal(MeleeTurnKind.Slot, turn.Kind);
                else if (step >= 2) Assert.Equal(MeleeTurnKind.Wait, turn.Kind);
            }
            Assert.True(loaded.Holds(100, Target.Id));
            Assert.Single(loaded.HoldersOf(Target.Id));
        }
    }

    [Fact]
    public void In_a_two_sided_corridor_displacing_an_unreached_holder_frees_the_same_side_and_leaves_the_far_side_alone()
    {
        MeleeCircle circle = new(Tuning, Corridor);
        MeleeBody westFar = At(100, 180f, 4.5f), eastFar = At(101, 0f, 4f), eastNear = At(102, 0f, 1.35f);

        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, westFar, 1, inReach: false).Kind);
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, eastFar, 1, inReach: false).Kind);
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, eastNear, 1, inReach: true).Kind);

        Assert.True(circle.Holds(westFar.Id, Target.Id));
        Assert.False(circle.Holds(eastFar.Id, Target.Id));
        Assert.True(circle.Holds(eastNear.Id, Target.Id));
    }

    [Fact]
    public void Turns_do_not_go_to_and_fro_when_two_attackers_are_about_as_near_or_target_jitters_at_reach()
    {
        // Two unreached attackers about as near (~2.6 m) oscillating slightly: whoever took the slot keeps it.
        MeleeCircle unreached = new(Tuning with { Slots = 1 }, (_, _, _) => true);
        Assert.Equal(MeleeTurnKind.Slot, Claim(unreached, At(100, 0f, 2.7f), 1).Kind);
        Assert.Equal(MeleeTurnKind.Wait, Claim(unreached, At(101, 20f, 2.5f), 1).Kind);
        for (ulong step = 2; step <= 60; step++)
        {
            float d100 = step % 2 == 0 ? 2.75f : 2.45f;
            float d101 = step % 2 == 0 ? 2.45f : 2.75f;
            Assert.Equal(MeleeTurnKind.Slot, Claim(unreached, At(100, 0f, d100), step).Kind);
            Assert.Equal(MeleeTurnKind.Wait, Claim(unreached, At(101, 20f, d101), step).Kind);
        }

        // Once a holder has reached its target, small jitters across the reach boundary do not hand the turn back and forth.
        MeleeCircle boundary = new(Tuning with { Slots = 1 }, (_, _, _) => true);
        Assert.Equal(MeleeTurnKind.Slot, Claim(boundary, At(100, 0f, 1.52f), 1, inReach: false).Kind);
        Assert.Equal(MeleeTurnKind.Slot, Claim(boundary, At(101, 15f, 1.48f), 1, inReach: true).Kind);
        Assert.True(boundary.Holds(101, Target.Id));
        for (ulong step = 2; step <= 60; step++)
        {
            // Target steps slightly so 101 dips briefly out of reach while 100 is at 1.47 m: 101 keeps its turn (EverReached).
            Assert.Equal(MeleeTurnKind.Wait, Claim(boundary, At(100, 0f, 1.47f), step, inReach: true).Kind);
            Assert.Equal(MeleeTurnKind.Slot, Claim(boundary, At(101, 15f, 1.53f), step, inReach: false).Kind);
        }
    }

    [Fact]
    public void An_attacker_clearly_nearer_than_an_unreached_holder_takes_its_slot_even_before_reaching_the_target()
    {
        MeleeCircle circle = new(Tuning with { Slots = 1 }, (target, place, _) => place.X > 0f && MathF.Abs(place.Z - target.Feet.Z) < .3f);
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, At(100, 0f, 4.5f), 1, inReach: false).Kind);
        Assert.Equal(MeleeTurnKind.Slot, Claim(circle, At(101, 0f, 2.1f), 1, inReach: false).Kind);
        Assert.True(circle.Holds(101, Target.Id));
        Assert.False(circle.Holds(100, Target.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_only_in_reach_attacker_gets_the_slot_on_fresh_claims_even_when_its_weapon_reaches_farther(bool shortFirst)
    {
        MeleeCircle circle = new(Tuning with { Slots = 1 }, (_, _, _) => true);
        MeleeBody shortOut = At(100, 0f, 1.6f), longIn = At(101, 180f, 1.8f);
        MeleeClaim shortClaim(ulong step) => new(shortOut, Target, Reach: 1.5f, InReach: false, step, 1f / 60f);
        MeleeClaim longClaim(ulong step) => new(longIn, Target, Reach: 2f, InReach: true, step, 1f / 60f);

        if (shortFirst)
        {
            Assert.Equal(MeleeTurnKind.Slot, circle.Claim(shortClaim(1)).Kind);
            Assert.Equal(MeleeTurnKind.Slot, circle.Claim(longClaim(1)).Kind);
        }
        else
        {
            Assert.Equal(MeleeTurnKind.Slot, circle.Claim(longClaim(1)).Kind);
            Assert.Equal(MeleeTurnKind.Wait, circle.Claim(shortClaim(1)).Kind);
        }
        Assert.True(circle.Holds(longIn.Id, Target.Id));
        Assert.False(circle.Holds(shortOut.Id, Target.Id));

        for (ulong step = 2; step <= 60; step++)
        {
            if (shortFirst)
            {
                Assert.Equal(MeleeTurnKind.Wait, circle.Claim(shortClaim(step)).Kind);
                Assert.Equal(MeleeTurnKind.Slot, circle.Claim(longClaim(step)).Kind);
            }
            else
            {
                Assert.Equal(MeleeTurnKind.Slot, circle.Claim(longClaim(step)).Kind);
                Assert.Equal(MeleeTurnKind.Wait, circle.Claim(shortClaim(step)).Kind);
            }
        }
    }

    [Fact]
    public void A_closer_out_of_reach_waiter_does_not_keep_an_in_reach_attacker_from_taking_the_slot()
    {
        MeleeCircle circle = new(Tuning with { Slots = 1 }, (_, _, _) => true);
        MeleeBody holder = At(100, 90f, 2.2f), closerWaiter = At(101, 0f, 1.6f), striker = At(102, 180f, 1.8f);
        // Step 1: holder takes the slot, closerWaiter is out of reach and waits (closer than striker by feet distance),
        // then striker (in reach with a longer weapon) claims and takes the slot without being excluded by closerWaiter.
        Assert.Equal(MeleeTurnKind.Slot, circle.Claim(new(holder, Target, Reach: 1.5f, InReach: false, 1, 1f / 60f)).Kind);
        Assert.Equal(MeleeTurnKind.Wait, circle.Claim(new(closerWaiter, Target, Reach: 1.5f, InReach: false, 1, 1f / 60f)).Kind);
        Assert.Equal(MeleeTurnKind.Slot, circle.Claim(new(striker, Target, Reach: 2f, InReach: true, 1, 1f / 60f)).Kind);
        Assert.True(circle.Holds(striker.Id, Target.Id));
        Assert.False(circle.Holds(holder.Id, Target.Id));
    }
}
