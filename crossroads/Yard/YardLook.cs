using System.Numerics;
using Crossroads.Bodily;
using Crossroads.Ring;
using Crossroads.Scenes;
using Rusty.Engine;
using RustyWorlds.Actors;
using RustyWorlds.Walking;

namespace Crossroads.Yard;

/// <summary>
/// Renders the farmyard/road dynamic elements: gate leaves, real-body raiders and companion, articulated box wolves,
/// flying arrows, player sword viewmodel, and the crisp <c>V</c> overhead tactical view showing every fighter's
/// <see cref="GroupPart"/>, melee circle / waiting ring place, and active turn holder.
/// </summary>
internal sealed class YardLook(YardFight fight, BoxWorld world, Bodies bodies)
{
    private const ulong FirstBodyId = 200_000;

    // Materials & colors.
    private static readonly Color
        Planks = new(.36f, .24f, .14f, 1),
        Iron = new(.32f, .34f, .38f, 1),
        Steel = new(.78f, .80f, .84f, 1),
        Wood = new(.40f, .27f, .15f, 1),
        Fletch = new(.88f, .86f, .80f, 1),
        RaiderCoat = new(.58f, .18f, .15f, 1),
        LeaderCoat = new(.72f, .24f, .14f, 1),
        ArcherCoat = new(.25f, .42f, .22f, 1),
        WatchCoat = new(.16f, .38f, .72f, 1),
        WatchLeaderCoat = new(.14f, .54f, .90f, 1),
        Rope = new(.74f, .60f, .36f, 1),
        CompanionCoat = new(.18f, .45f, .68f, 1),
        WolfFur = new(.34f, .33f, .35f, 1),
        WolfDark = new(.20f, .20f, .22f, 1),
        WolfEye = new(1.0f, .76f, .18f, 1),
        PlayerBlue = new(.18f, .72f, 1.0f, 1),
        CompanionTeal = new(.16f, .90f, .66f, 1),
        RingInner = new(.95f, .62f, .22f, 1),
        RingWait = new(.45f, .64f, .88f, 1),
        SlotPad = new(1.0f, .38f, .16f, 1),
        WaitPad = new(.36f, .72f, 1.0f, 1),
        TurnCrown = new(1.0f, .97f, .42f, 1),
        LineClear = new(.26f, .95f, .34f, 1),
        LineBlocked = new(.95f, .24f, .22f, 1),
        PartPresses = new(1.0f, .20f, .18f, 1),
        PartNext = new(1.0f, .78f, .15f, 1),
        PartFlanks = new(.90f, .26f, .96f, 1),
        PartShoots = new(.28f, .94f, .34f, 1),
        PartCovers = new(.20f, .85f, .96f, 1),
        PartFetch = new(1.0f, .96f, .62f, 1),
        PartBroken = new(.62f, .62f, .64f, 1);

    internal void Draw(Vector3 seenFrom, bool overhead, bool flown)
    {
        bodies.SeenFrom = seenFrom;
        ulong id = 1;

        if (fight.Scenario is YardScenario.Raiders or YardScenario.Watch)
            id = DrawGate(id, fight.GateOpen);

        // Far away nobody has a body; near you every non-escaped fighter is drawn cleanly.
        if (!(fight.Scenario == YardScenario.Watch && fight.IsFar))
        {
            for (int i = 0; i < fight.Fighters.Count; i++)
            {
                YardFighter f = fight.Fighters[i];
                if (f.Bout == YardBout.Escaped) continue;
                id = f.Spec.Kind == YardFighterKind.Wolf
                    ? DrawWolf(f, id)
                    : DrawHuman(f, id);
            }

            // Draw flying / landed arrows.
            for (int i = 0; i < fight.Arrows.Count; i++)
                id = DrawArrow(fight.Arrows[i], id);
        }

        // In V overhead view (or flying view), show the tactical overlay; omit sword viewmodel when watching from the hill.
        if (overhead)
            id = DrawOverheadOverlay(id);
        else if (!flown && fight.Scenario != YardScenario.Watch)
            id = DrawPlayerWeapon(id);
    }

    private ulong DrawGate(ulong id, bool open)
    {
        const float half = YardMap.GateHalfWidth;
        const float high = 2.35f;
        const float z = YardMap.HalfZ;

        for (int side = -1; side <= 1; side += 2)
        {
            if (open)
            {
                // Swung open outwards along the road posts.
                Vector3 leafPos = new(side * (half + .08f), high / 2f, z + half / 2f);
                world.Draw(id++, new Box(leafPos, new(.10f, high, half - .04f), Planks));
                world.Draw(id++, new Box(leafPos + Vector3.UnitY * .55f, new(.14f, .09f, half - .10f), Iron));
                world.Draw(id++, new Box(leafPos - Vector3.UnitY * .55f, new(.14f, .09f, half - .10f), Iron));
            }
            else
            {
                // Closed across the opening with iron straps and crossbar.
                Vector3 leafPos = new(side * half / 2f, high / 2f, z);
                world.Draw(id++, new Box(leafPos, new(half - .04f, high, .10f), Planks));
                world.Draw(id++, new Box(leafPos + Vector3.UnitY * .55f, new(half - .10f, .09f, .14f), Iron));
                world.Draw(id++, new Box(leafPos - Vector3.UnitY * .55f, new(half - .10f, .09f, .14f), Iron));
            }
        }
        if (!open)
            world.Draw(id++, new Box(new(0f, 1.18f, z - .12f), new(half * 2f + .16f, .14f, .10f), Iron));
        return id;
    }

    private ulong DrawHuman(YardFighter f, ulong id)
    {
        Color coat = f.Side == "watch"
            ? (f.IsLeader ? WatchLeaderCoat : WatchCoat)
            : f.IsCompanion ? CompanionCoat
            : f.IsLeader ? LeaderCoat
            : f.Spec.IsRanged ? ArcherCoat
            : RaiderCoat;
        double now = fight.Clock;
        ulong bodyId = FirstBodyId + f.NumericId;

        if (!f.Alive)
        {
            if (!bodies.Show(bodyId, f.Spec.Cast, Move.Lie, f.Feet, f.Yaw + MathF.PI, now))
                world.Draw(id++, new Box(f.Feet + Vector3.UnitY * .18f, new(.48f, .32f, 1.72f), coat), f.Yaw);
            else
                world.Draw(id++, new Box(f.Feet + Vector3.UnitY * .20f, new(.44f, .24f, .45f), coat), f.Yaw);
            return id;
        }

        bool shown;
        if (f.Bout == YardBout.Yields)
        {
            shown = bodies.Show(bodyId, f.Spec.Cast, new Fighting(Move.Kneel, .5f), f.Feet, f.Yaw, now);
            if (!shown) world.Draw(id++, new Box(f.Feet + Vector3.UnitY * .55f, new(.46f, 1.10f, .46f), coat), f.Yaw);
            if (f.BoundAtWell)
            {
                // Rope bindings visible around the seated/kneeling captive at the well.
                world.Draw(id++, new Box(f.Feet + Vector3.UnitY * .62f, new(.50f, .10f, .50f), Rope), f.Yaw);
                world.Draw(id++, new Box(f.Feet + Vector3.UnitY * .85f, new(.44f, .08f, .44f), coat), f.Yaw);
            }
            if (f.HasWeaponDropped)
                world.Draw(id++, new Box(f.DroppedWeaponFeet + Vector3.UnitY * .04f, new(.06f, .04f, .90f), Steel), f.Yaw + .6f);
            return id;
        }

        if (f.Bout == YardBout.Runs)
        {
            Move runMove = (now + f.NumericId * .5) % 2.2 > 1.5 ? Move.RunsLooking : Move.Run;
            shown = bodies.Show(bodyId, f.Spec.Cast, runMove, f.Feet, f.Yaw, now);
        }
        else if (f.ActionState is DoingIs.Warning or DoingIs.Strike or DoingIs.Recovery)
        {
            float progress = f.ActionState switch
            {
                DoingIs.Warning => Fighting.Part(0, Math.Clamp(f.ActionTimer / MathF.Max(.05f, f.Spec.AttackWarning), 0f, 1f)),
                DoingIs.Strike => Fighting.Part(1, Math.Clamp(f.ActionTimer / MathF.Max(.05f, f.Spec.AttackStrike), 0f, 1f)),
                _ => Fighting.Part(2, Math.Clamp(f.ActionTimer / MathF.Max(.05f, f.Spec.AttackRecovery), 0f, 1f)),
            };
            Move atkMove = f.Spec.IsRanged ? Move.Aim : f.IsLeader ? Move.Above : Move.FromRight;
            shown = bodies.Show(bodyId, f.Spec.Cast, new Fighting(atkMove, progress), f.Feet, f.Yaw, now);
        }
        else if (f.Wavering)
        {
            shown = bodies.Show(bodyId, f.Spec.Cast, new Fighting(Move.Shies), f.Feet, f.Yaw, now);
        }
        else if (f.Bout == YardBout.Free)
        {
            shown = bodies.Show(bodyId, f.Spec.Cast, Move.Stand, f.Feet, f.Yaw, now);
        }
        else
        {
            shown = bodies.Show(bodyId, f.Spec.Cast, new Fighting(Move.Ready), f.Feet, f.Yaw, now);
        }

        if (!shown)
        {
            world.Draw(id++, new Box(f.Feet + Vector3.UnitY * (f.Spec.BodyHeight * .5f), new(.46f, f.Spec.BodyHeight, .44f), coat), f.Yaw);
        }
        else if (fight.Scenario == YardScenario.Watch)
        {
            // Clear side livery tabard & leader crest so Watch (blue) vs Raiders (red/green) read cleanly from the hill overlook.
            world.Draw(id++, new Box(f.Feet + Vector3.UnitY * 1.18f, new(.42f, .46f, .28f), coat), f.Yaw);
            if (f.IsLeader)
                world.Draw(id++, new Box(f.Feet + Vector3.UnitY * (f.Spec.BodyHeight + .10f), new(.12f, .16f, .34f), TurnCrown), f.Yaw);
        }

        // Draw weapon (bow or sword) held cleanly at the fighter's right/left hand.
        Quaternion rot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -f.Yaw);
        Vector3 Local(Vector3 v) => f.Feet + Vector3.Transform(new Vector3(v.X, v.Y, -v.Z), rot);
        if (f.EffectiveRanged)
        {
            Vector3 bowPos = Local(new(-.18f, 1.32f, .42f));
            world.Draw(id++, new Box(bowPos, new(.05f, 1.25f, .07f), Wood), f.Yaw);
            if (f.ActionState == DoingIs.Warning)
                world.Draw(id++, new Box(Local(new(-.12f, 1.32f, .62f)), new(.03f, .03f, .78f), Steel), f.Yaw);
        }
        else
        {
            Color bladeColor = f.ActionState == DoingIs.Strike ? TurnCrown : Steel;
            (Vector3 handLocal, Vector3 tipLocal) = f.ActionState switch
            {
                DoingIs.Warning => (new Vector3(.30f, 1.48f, .18f), new Vector3(.26f, 2.25f, .05f)),
                DoingIs.Strike => (new Vector3(.10f, 1.24f, .52f), new Vector3(-.05f, 1.20f, 1.35f)),
                _ => (new Vector3(.32f, 1.06f, .30f), new Vector3(.26f, 1.62f, .88f)),
            };
            Vector3 handPos = Local(handLocal);
            Vector3 tipPos = Local(tipLocal);
            Vector3 seg = tipPos - handPos;
            Quaternion bladeRot = RingLook.Along(seg with { Z = -seg.Z });
            world.Draw(id++, new Box(handPos, new(.05f, .05f, .18f), Wood), bladeRot);
            world.Draw(id++, new Box((handPos + tipPos) * .5f, new(.045f, .018f, MathF.Max(.25f, seg.Length())), bladeColor), bladeRot);
        }
        return id;
    }

    private ulong DrawWolf(YardFighter wolf, ulong id)
    {
        Quaternion facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -wolf.Yaw);
        Vector3 At(Vector3 local) => wolf.Feet + Vector3.Transform(new Vector3(local.X, local.Y, -local.Z), facing);

        if (!wolf.Alive)
        {
            // Fallen wolf lying on its side.
            world.Draw(id++, new Box(At(new(0, .18f, 0)), new(.85f, .24f, .40f), WolfFur), wolf.Yaw);
            world.Draw(id++, new Box(At(new(.45f, .16f, .08f)), new(.30f, .20f, .24f), WolfDark), wolf.Yaw);
            return id;
        }

        float stride = MathF.Sin(wolf.Walked * 9f) * .16f;
        float lunge = wolf.ActionState == DoingIs.Strike ? .22f : wolf.ActionState == DoingIs.Warning ? -.12f : 0f;

        // Torso, shoulders, neck, snout, pointed ears, tail, 4 striding legs, bright amber eyes!
        world.Draw(id++, new Box(At(new(0, .48f, lunge)), new(.36f, .34f, .92f), WolfFur), wolf.Yaw);
        world.Draw(id++, new Box(At(new(0, .54f, .22f + lunge)), new(.40f, .36f, .42f), WolfDark), wolf.Yaw);
        world.Draw(id++, new Box(At(new(0, .62f, .54f + lunge)), new(.24f, .24f, .34f), WolfFur), wolf.Yaw);
        world.Draw(id++, new Box(At(new(0, .57f, .76f + lunge)), new(.14f, .13f, .22f), WolfDark), wolf.Yaw);
        // Ears
        world.Draw(id++, new Box(At(new(-.09f, .78f, .46f + lunge)), new(.06f, .14f, .06f), WolfDark), wolf.Yaw);
        world.Draw(id++, new Box(At(new(.09f, .78f, .46f + lunge)), new(.06f, .14f, .06f), WolfDark), wolf.Yaw);
        // Glowing eyes so wolves read clearly on the dark road at night!
        world.Draw(id++, new Box(At(new(-.07f, .66f, .69f + lunge)), new(.05f, .04f, .03f), WolfEye) { Shines = true }, wolf.Yaw);
        world.Draw(id++, new Box(At(new(.07f, .66f, .69f + lunge)), new(.05f, .04f, .03f), WolfEye) { Shines = true }, wolf.Yaw);
        // Tail
        world.Draw(id++, new Box(At(new(0, .46f, -.62f + lunge)), new(.10f, .10f, .42f), WolfDark), wolf.Yaw);
        // Four legs
        world.Draw(id++, new Box(At(new(-.13f, .22f, .28f + stride + lunge)), new(.10f, .44f, .11f), WolfDark), wolf.Yaw);
        world.Draw(id++, new Box(At(new(.13f, .22f, .28f - stride + lunge)), new(.10f, .44f, .11f), WolfDark), wolf.Yaw);
        world.Draw(id++, new Box(At(new(-.13f, .22f, -.32f - stride + lunge)), new(.10f, .44f, .11f), WolfDark), wolf.Yaw);
        world.Draw(id++, new Box(At(new(.13f, .22f, -.32f + stride + lunge)), new(.10f, .44f, .11f), WolfDark), wolf.Yaw);
        return id;
    }

    private ulong DrawArrow(YardArrow arrow, ulong id)
    {
        Vector3 dir = arrow.Velocity.LengthSquared() > 1e-4f ? Vector3.Normalize(arrow.Velocity) : -Vector3.UnitZ;
        Quaternion rot = RingLook.Along(dir with { Z = -dir.Z });
        world.Draw(id++, new Box(arrow.Position - dir * .35f, new(.035f, .035f, .76f), Wood), rot);
        world.Draw(id++, new Box(arrow.Position - dir * .68f, new(.09f, .09f, .14f), Fletch) { Shines = true }, rot);
        return id;
    }

    private ulong DrawPlayerWeapon(ulong id)
    {
        float swing = fight.PlayerSwinging ? MathF.Sin((fight.PlayerSwingTimer / .42f) * MathF.PI) : 0f;
        float guard = fight.PlayerGuarding ? 1f : 0f;
        Vector3 hand = new(.28f - .38f * swing - .22f * guard, -.30f + .14f * swing + .10f * guard, -.50f);
        Vector3 blade = Vector3.Normalize(new(-.12f - .75f * swing - .65f * guard, .82f - .45f * swing, -.56f + .25f * guard));
        Quaternion turn = RingLook.Along(new(blade.X, blade.Y, -blade.Z));
        world.Draw(id++, new Box(hand + blade * .02f, new(.045f, .045f, .20f), Wood), turn, RenderLayer.Viewmodel);
        world.Draw(id++, new Box(hand + blade * .12f, new(.18f, .035f, .035f), Wood), turn, RenderLayer.Viewmodel);
        world.Draw(id++, new Box(hand + blade * .50f, new(.05f, .016f, .74f), Steel), turn, RenderLayer.Viewmodel);
        return id;
    }

    /// <summary>
    /// Crisp 3D overhead tactical visualization for the <c>V</c> view:
    /// shows player + facing wedge, melee circle &amp; waiting ring, companion's independent melee circle,
    /// color-coded <see cref="GroupPart"/> beacons, slot/wait target pads + tethers, and active turn crowns.
    /// </summary>
    private ulong DrawOverheadOverlay(ulong id)
    {
        // 1. Player avatar marker + facing wedge (and melee circles only when the player is in the fight).
        float playerYaw = Facing.Yaw(fight.PlayerForward, 0f);
        world.Draw(id++, new Box(fight.PlayerFeet + Vector3.UnitY * .95f, new(.58f, 1.85f, .58f), PlayerBlue) { Shines = true }, playerYaw);
        world.Draw(id++, new Box(fight.PlayerFeet + fight.PlayerForward * .85f + Vector3.UnitY * .12f, new(.22f, .08f, .85f), PlayerBlue) { Shines = true }, playerYaw);
        if (fight.Scenario != YardScenario.Watch)
        {
            id = DrawFloorRing(id, fight.PlayerFeet, radius: 1.75f, segments: 18, thickness: .08f, RingInner);
            id = DrawFloorRing(id, fight.PlayerFeet, radius: 3.05f, segments: 24, thickness: .06f, RingWait);
        }

        // 2. Companion's independent melee circle & marker (in Wolves scenario).
        if (fight.Companion is { Alive: true } comp)
        {
            world.Draw(id++, new Box(comp.Feet + Vector3.UnitY * 2.35f, new(.46f, .24f, .46f), CompanionTeal) { Shines = true }, comp.Yaw);
            id = DrawFloorRing(id, comp.Feet, radius: 1.70f, segments: 16, thickness: .08f, CompanionTeal);
        }

        // 3. Per-fighter GroupPart beacon, slot/wait floor pad + tether, archer sightline, and active turn/swing crown.
        for (int i = 0; i < fight.Fighters.Count; i++)
        {
            YardFighter f = fight.Fighters[i];
            if (f.IsCompanion || !f.Alive || f.Bout == YardBout.Escaped) continue;

            GroupPart part = fight.PartOf(f);
            Color partColor = f.Broken ? PartBroken : ColorForPart(part);
            Color ringColor = fight.Scenario == YardScenario.Watch
                ? (f.Side == "watch" ? WatchLeaderCoat : LeaderCoat)
                : partColor;
            float beaconY = f.Spec.BodyHeight + .65f;

            // Floor halo ring under fighter (side color in Watch, GroupPart color in Raiders/Wolves).
            id = DrawFloorRing(id, f.Feet, radius: .62f, segments: 8, thickness: .09f, ringColor);

            // Distinct overhead shape per GroupPart (legible from top-down camera!).
            switch (part)
            {
                case GroupPart.Presses:
                    world.Draw(id++, new Box(f.Feet + Vector3.UnitY * beaconY, new(.65f, .26f, .65f), partColor) { Shines = true }, f.Yaw);
                    break;
                case GroupPart.Next:
                    world.Draw(id++, new Box(f.Feet + Vector3.UnitY * beaconY, new(.55f, .22f, .55f), partColor) { Shines = true }, f.Yaw + MathF.PI * .25f);
                    break;
                case GroupPart.Flanks:
                    world.Draw(id++, new Box(f.Feet + Vector3.UnitY * beaconY, new(.82f, .22f, .28f), partColor) { Shines = true }, f.Yaw);
                    world.Draw(id++, new Box(f.Feet + Vector3.UnitY * beaconY, new(.28f, .22f, .82f), partColor) { Shines = true }, f.Yaw + MathF.PI * .25f);
                    break;
                case GroupPart.Shoots:
                    world.Draw(id++, new Box(f.Feet + Vector3.UnitY * beaconY, new(.24f, .24f, .92f), partColor) { Shines = true }, f.Yaw);
                    Vector3 shotTarget = fight.Scenario == YardScenario.Watch && fight.Find(f.FocusTargetId) is { Alive: true } watchFoe
                        ? watchFoe.Feet
                        : fight.PlayerFeet;
                    id = DrawFloorLine(id, f.Feet, shotTarget, .07f, LineClear);
                    break;
                case GroupPart.Covers:
                    world.Draw(id++, new Box(f.Feet + Vector3.UnitY * beaconY, new(.95f, .22f, .26f), partColor) { Shines = true }, f.Yaw);
                    break;
                case GroupPart.FetchesHelp:
                    world.Draw(id++, new Box(f.Feet + Vector3.UnitY * beaconY, new(.45f, .45f, .45f), partColor) { Shines = true }, f.Yaw);
                    break;
                default:
                    world.Draw(id++, new Box(f.Feet + Vector3.UnitY * beaconY, new(.38f, .18f, .38f), partColor) { Shines = true }, f.Yaw);
                    break;
            }

            // Slot / Waiting Ring pad and tether line from fighter to their assigned MeleeCircle place.
            if (f.LastPlace.Kind is MeleeTurnKind.Slot or MeleeTurnKind.Wait)
            {
                Color padColor = f.LastPlace.Kind == MeleeTurnKind.Slot ? SlotPad : WaitPad;
                Vector3 padAt = f.LastPlace.Point with { Y = .08f };
                world.Draw(id++, new Box(padAt, new(.44f, .10f, .44f), padColor) { Shines = true }, f.LastPlace.Kind == MeleeTurnKind.Wait ? MathF.PI * .25f : 0f);
                id = DrawFloorLine(id, f.Feet, f.LastPlace.Point, .06f, padColor);
            }

            // Active turn/swing holder crown + bright attack line to their current target.
            if (f.HoldsActiveTurn)
            {
                Vector3 crown = f.Feet + Vector3.UnitY * (beaconY + .55f);
                world.Draw(id++, new Box(crown, new(.95f, .18f, .22f), TurnCrown) { Shines = true });
                world.Draw(id++, new Box(crown, new(.22f, .18f, .95f), TurnCrown) { Shines = true });
                Vector3 turnTarget = fight.Scenario == YardScenario.Watch && fight.Find(f.FocusTargetId) is { Alive: true } targetFoe
                    ? targetFoe.Feet
                    : f.FocusTargetId == YardDefinitions.CompanionNumericId && fight.Companion is { Alive: true } c
                        ? c.Feet
                        : fight.PlayerFeet;
                id = DrawFloorLine(id, f.Feet, turnTarget, .12f, TurnCrown);
            }
        }

        // Also highlight if companion is actively striking a wolf!
        if (fight.Companion is { Alive: true, HoldsActiveTurn: true } activeComp)
        {
            Vector3 crown = activeComp.Feet + Vector3.UnitY * 2.85f;
            world.Draw(id++, new Box(crown, new(.85f, .18f, .22f), TurnCrown) { Shines = true });
            world.Draw(id++, new Box(crown, new(.22f, .18f, .85f), TurnCrown) { Shines = true });
        }

        return id;
    }

    private ulong DrawFloorRing(ulong id, Vector3 center, float radius, int segments, float thickness, Color color)
    {
        float step = MathF.Tau / segments;
        float segLen = radius * step * .72f;
        for (int i = 0; i < segments; i++)
        {
            float angle = i * step;
            Vector3 at = new(center.X + MathF.Cos(angle) * radius, .05f, center.Z + MathF.Sin(angle) * radius);
            world.Draw(id++, new Box(at, new(thickness, .05f, segLen), color) { Shines = true }, -angle);
        }
        return id;
    }

    private ulong DrawFloorLine(ulong id, Vector3 from, Vector3 to, float width, Color color)
    {
        Vector3 delta = (to - from) with { Y = 0f };
        float len = delta.Length();
        if (len < .15f) return id;
        Vector3 mid = ((from + to) * .5f) with { Y = .07f };
        float yaw = Facing.Yaw(delta, 0f);
        world.Draw(id++, new Box(mid, new(width, .05f, len), color) { Shines = true }, yaw);
        return id;
    }

    private static Color ColorForPart(GroupPart part) => part switch
    {
        GroupPart.Presses => PartPresses,
        GroupPart.Next => PartNext,
        GroupPart.Flanks => PartFlanks,
        GroupPart.Shoots => PartShoots,
        GroupPart.Covers => PartCovers,
        GroupPart.FetchesHelp => PartFetch,
        _ => PartBroken,
    };
}
