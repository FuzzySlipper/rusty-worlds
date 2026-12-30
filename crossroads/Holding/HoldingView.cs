using System.Numerics;
using Crossroads.Ring;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.FirstPerson;
using RustyWorlds.Actors;
using RustyWorlds.Holding;
using ActorHands = RustyWorlds.Actors.Hands;

namespace Crossroads.Holding;

/// <summary>
/// Optional read-only first-person viewmodel adapter for <see cref="HoldingScene"/> (#13170 / #13198). Samples
/// <see cref="HeldHands"/> and <see cref="Doing"/> without mutating simulation state and draws four distinct holds on
/// <see cref="RenderLayer.Viewmodel"/>: upright sword (matching <see cref="RingLook"/>), upright diagonal two-handed staff,
/// level forward rifle with support hand and muzzle flash/smoke, and bare hands, plus left-hand bolt, ward, and lantern.
/// </summary>
internal static class HoldingView
{
    private static readonly Color
        Skin = new(.84f, .68f, .54f, 1),
        Sleeve = new(.26f, .32f, .38f, 1),
        Wood = new(.44f, .30f, .18f, 1),
        DarkWood = new(.30f, .20f, .12f, 1),
        Steel = new(.76f, .79f, .84f, 1),
        BrightSteel = new(.95f, .96f, 1f, 1),
        Blued = new(.20f, .23f, .28f, 1),
        Brass = new(.82f, .68f, .28f, 1),
        Amber = new(.96f, .74f, .24f, 1),
        Flame = new(1f, .82f, .36f, 1),
        MuzzleBright = new(1f, .94f, .68f, 1),
        Smoke = new(.72f, .74f, .76f, 1),
        SpellBlue = new(.35f, .64f, 1f, 1),
        SpellPale = new(.78f, .92f, 1f, 1);

    private static readonly Vector3
        RightElbow = new(0.46f, -0.76f, -0.14f),
        LeftElbow = new(-0.46f, -0.76f, -0.14f),
        RightPivot = new(0.24f, -0.24f, -0.44f),
        LeftPivot = new(-0.24f, -0.24f, -0.46f);

    /// <summary>Camera-space viewmodel writer applying a per-hand <see cref="HandOffset"/> without mutating simulation state.</summary>
    private readonly struct HandBrush(BoxWorld world, in HandOffset offset, Vector3 pivot)
    {
        private const float DegToRad = MathF.PI / 180f;
        private readonly bool active = offset != HandOffset.None;
        private readonly Vector3 shift = offset.Position;
        private readonly Quaternion turn = offset == HandOffset.None
            ? Quaternion.Identity
            : Quaternion.CreateFromYawPitchRoll(offset.Rotation.Y * DegToRad, offset.Rotation.X * DegToRad, offset.Rotation.Z * DegToRad);

        internal Vector3 Point(Vector3 local) => active ? pivot + Vector3.Transform(local - pivot, turn) + shift : local;

        internal void Box(ref ulong id, Box box, Quaternion rot)
        {
            if (!active)
            {
                world.Draw(id++, box, rot, RenderLayer.Viewmodel);
                return;
            }
            world.Draw(id++, box with { Centre = Point(box.Centre) }, turn * rot, RenderLayer.Viewmodel);
        }

        internal void Segment(ref ulong id, Vector3 elbow, Vector3 wrist, float thick, Color color)
        {
            Vector3 from = active ? elbow + shift * 0.35f : elbow;
            Vector3 to = Point(wrist);
            Vector3 along = to - from;
            float len = MathF.Max(0.02f, along.Length());
            world.Draw(id++, new Box((from + to) * 0.5f, new(thick, thick, len), color), AlongCamera(along), RenderLayer.Viewmodel);
        }
    }

    /// <summary>Draws the player's hands and held items as boxes on <see cref="RenderLayer.Viewmodel"/>.</summary>
    internal static ulong Draw(
        BoxWorld world,
        HeldHands hands,
        Doing doing,
        float reloadProgress,
        bool hidden,
        out int leftArms,
        double now = 0,
        double muzzleFlashAt = -100,
        double dryClickAt = -100,
        double guardCaughtAt = -100,
        ulong firstId = 100,
        HandOffset rightMotion = default,
        HandOffset leftMotion = default)
    {
        leftArms = 0;
        if (hidden) return firstId;
        ulong id = firstId;
        HandBrush rightBrush = new(world, in rightMotion, RightPivot);
        HandBrush leftBrush = new(world, in leftMotion, LeftPivot);
        HeldSample right = hands.Sample(ActorHands.Right, doing);
        HeldSample left = hands.Sample(ActorHands.Left, doing);
        // When the rifle's support hand is returning during left-hand bolt recovery, DrawRifle owns the single left arm.
        bool rifleReturningSupport = right.Visible && right.Shown == HoldingGame.Rifle && right.Support == SupportState.Returning;
        bool leftBusyWithSpell = LeftSpellActive(doing) && !rifleReturningSupport;

        if (right.Visible)
        {
            bool showBareLeft = right.IsEmpty && !left.Visible && !leftBusyWithSpell;
            id = DrawRight(in rightBrush, in leftBrush, id, in right, doing, reloadProgress, showBareLeft, now, muzzleFlashAt, dryClickAt, guardCaughtAt, ref leftArms);
        }
        // Single left-arm pose: casting or holding a ward takes over the left arm and returns cleanly to the lantern afterward.
        if (leftBusyWithSpell)
        {
            id = DrawLeftSpell(in leftBrush, id, doing, now);
            leftArms++;
        }
        else if (left.Visible && left.Shown == HoldingGame.Lantern)
        {
            id = DrawLantern(in leftBrush, id, in left, now);
            leftArms++;
        }
        return id;
    }

    private static bool LeftSpellActive(Doing doing)
    {
        HandState left = doing.Of(ActorHands.Left);
        if (left.Ready is not null) return true;
        return left.Attack is not { Hands: ActorHands.Both }
            && left.Is is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike or DoingIs.Keeping or DoingIs.Recovery;
    }

    private static ulong DrawRight(
        in HandBrush rightBrush,
        in HandBrush leftBrush,
        ulong id,
        in HeldSample sample,
        Doing doing,
        float reloadProgress,
        bool showBareLeft,
        double now,
        double muzzleFlashAt,
        double dryClickAt,
        double guardCaughtAt,
        ref int leftArms)
    {
        float guard = doing.Guard is Guard g ? g.Height : 0f;
        float caught = now - guardCaughtAt is >= 0 and < 0.20 ? MathF.Sin(MathF.PI * (float)((now - guardCaughtAt) / 0.20)) : 0f;
        float lower = sample.LoweredEased;

        switch (sample.Shown)
        {
            case HoldingGame.Blade:
                return DrawBlade(in rightBrush, id, doing, lower, guard, caught);
            case HoldingGame.Staff:
                leftArms++;
                return DrawStaff(in rightBrush, id, doing, lower, guard, caught, now);
            case HoldingGame.Rifle:
                return DrawRifle(in rightBrush, id, in sample, doing, reloadProgress, lower, guard, caught, now, muzzleFlashAt, dryClickAt, ref leftArms);
            default:
                if (showBareLeft) leftArms++;
                return DrawEmptyHands(in rightBrush, in leftBrush, id, doing, lower, guard, caught, showBareLeft);
        }
    }

    /// <summary>
    /// 1. Blade: upright and slightly inward from the right fist (matching <see cref="RingLook.Hand"/>), cutting across
    /// on <see cref="Doing"/> phases and sheathing down-right toward the hip when changing.
    /// </summary>
    private static ulong DrawBlade(in HandBrush brush, ulong id, Doing doing, float lower, float guard, float caught)
    {
        // Rest: fist at lower-right, blade standing upright and angled slightly inward toward center-top.
        Vector3 restHand = new(0.27f, -0.32f, -0.44f);
        Vector3 restDir = Vector3.Normalize(new(-0.18f, 0.88f, -0.44f));

        // Guard: raised toward center with blade angled diagonally across the view.
        Vector3 guardHand = new Vector3(0.08f, -0.18f, -0.48f) + new Vector3(0, -0.04f, 0.12f) * caught;
        Vector3 guardDir = Vector3.Normalize(new(-0.74f, 0.60f, -0.30f));

        Vector3 hand = Vector3.Lerp(restHand, guardHand, guard);
        Vector3 dir = NormLerp(restDir, guardDir, guard);

        bool activeStrike = false;
        if (HeldTimeline.TryPhaseTiming(doing, ActorHands.Right, out PhaseTiming timing, out float elapsed, out MotionPhase phase))
        {
            Vector3 backHand = new(0.36f, -0.10f, -0.46f);
            Vector3 backDir = Vector3.Normalize(new(0.32f, 0.80f, -0.50f));
            Vector3 cutHand = new(-0.16f, -0.24f, -0.58f);
            Vector3 cutDir = Vector3.Normalize(new(-0.88f, -0.18f, -0.44f));

            if (phase == MotionPhase.Windup)
            {
                float w = Ease(SafeShare(elapsed, timing.Windup));
                hand = Vector3.Lerp(restHand, backHand, w);
                dir = NormLerp(restDir, backDir, w);
            }
            else if (phase == MotionPhase.Commit)
            {
                activeStrike = true;
                float c = timing.Commit > 0f ? Math.Clamp((elapsed - timing.Windup) / timing.Commit, 0f, 1f) : 1f;
                hand = Vector3.Lerp(backHand, cutHand, 0.35f + 0.65f * c);
                dir = NormLerp(backDir, cutDir, 0.35f + 0.65f * c);
            }
            else
            {
                float r = Ease(SafeShare(elapsed - timing.Windup - timing.Commit, timing.Recovery));
                hand = Vector3.Lerp(cutHand, restHand, r);
                dir = NormLerp(cutDir, restDir, r);
            }
        }

        // Stow/draw path: sweep down and back toward the right hip scabbard instead of a bare straight drop.
        if (lower > 0f)
        {
            Vector3 sheathHand = new(0.44f, -0.84f, -0.14f);
            Vector3 sheathDir = Vector3.Normalize(new(0.25f, -0.78f, 0.56f));
            hand = Vector3.Lerp(hand, sheathHand, lower);
            dir = NormLerp(dir, sheathDir, lower);
        }

        Quaternion rot = AlongCamera(dir);
        Vector3 rawCross = Vector3.Cross(dir, Vector3.UnitZ);
        Vector3 crossAxis = Vector3.Normalize(rawCross.LengthSquared() > 1e-4f ? rawCross : Vector3.UnitX);

        // Forearm & fist (kept strictly ahead of near clip plane so sleeve never splinters during wind-up or cut).
        Vector3 wrist = hand - dir * 0.03f;
        brush.Segment(ref id, RightElbow, wrist, 0.084f, Sleeve);
        brush.Box(ref id, new Box(hand, new(0.085f, 0.085f, 0.095f), Skin), rot);

        // Hilt, pommel, brass crossguard, tapered steel blade.
        brush.Segment(ref id, hand - dir * 0.14f, hand + dir * 0.09f, 0.042f, Wood);
        brush.Box(ref id, new Box(hand - dir * 0.15f, new(0.055f, 0.055f, 0.045f), Brass), rot);
        brush.Box(ref id, new Box(hand + dir * 0.10f, new(0.18f, 0.032f, 0.036f), Brass), rot);
        brush.Box(ref id, new Box(hand + dir * 0.42f, new(0.046f, 0.014f, 0.62f), activeStrike ? BrightSteel : Steel) { Shines = activeStrike }, rot);
        brush.Box(ref id, new Box(hand + dir * 0.77f, new(0.028f, 0.011f, 0.12f), activeStrike ? BrightSteel : Steel) { Shines = activeStrike }, rot);
        if (activeStrike)
            brush.Box(ref id, new Box(hand + dir * 0.50f + crossAxis * 0.06f, new(0.10f, 0.010f, 0.58f), BrightSteel) { Shines = true }, rot);
        return id;
    }

    /// <summary>
    /// 2. Staff: upright diagonally across the body with both hands gripping the wooden shaft, swinging in a heavy
    /// two-handed blow on <see cref="Doing"/> phases and slinging slowly across-down when changing.
    /// </summary>
    private static ulong DrawStaff(in HandBrush brush, ulong id, Doing doing, float lower, float guard, float caught, double now)
    {
        // Rest: upright diagonal on the right half so the center aim point and 5 m far post stay completely unobstructed.
        Vector3 restCenter = new(0.24f, -0.17f, -0.50f);
        Vector3 restDir = Vector3.Normalize(new(0.18f, 0.96f, -0.18f));

        // Guard: braced more horizontally across the center.
        Vector3 guardCenter = new Vector3(0.0f, -0.10f, -0.46f) + new Vector3(0, -0.04f, 0.11f) * caught;
        Vector3 guardDir = Vector3.Normalize(new(0.76f, 0.62f, -0.18f));

        Vector3 center = Vector3.Lerp(restCenter, guardCenter, guard);
        Vector3 dir = NormLerp(restDir, guardDir, guard);

        bool activeStrike = false;
        if (HeldTimeline.TryPhaseTiming(doing, ActorHands.Right, out PhaseTiming timing, out float elapsed, out MotionPhase phase))
        {
            Vector3 backCenter = new(0.24f, 0.08f, -0.38f);
            Vector3 backDir = Vector3.Normalize(new(0.55f, 0.72f, 0.42f));
            Vector3 smashCenter = new(-0.14f, -0.18f, -0.60f);
            Vector3 smashDir = Vector3.Normalize(new(-0.52f, 0.18f, -0.83f));

            if (phase == MotionPhase.Windup)
            {
                float w = Ease(SafeShare(elapsed, timing.Windup));
                center = Vector3.Lerp(restCenter, backCenter, w);
                dir = NormLerp(restDir, backDir, w);
            }
            else if (phase == MotionPhase.Commit)
            {
                activeStrike = true;
                float c = timing.Commit > 0f ? Math.Clamp((elapsed - timing.Windup) / timing.Commit, 0f, 1f) : 1f;
                center = Vector3.Lerp(backCenter, smashCenter, 0.40f + 0.60f * c);
                dir = NormLerp(backDir, smashDir, 0.40f + 0.60f * c);
            }
            else
            {
                float r = Ease(SafeShare(elapsed - timing.Windup - timing.Commit, timing.Recovery));
                center = Vector3.Lerp(smashCenter, restCenter, r);
                dir = NormLerp(smashDir, restDir, r);
            }
        }

        // Stow/draw path: heavy two-handed sweep down-right and angled back over the side.
        if (lower > 0f)
        {
            Vector3 stowCenter = new(0.42f, -0.86f, -0.22f);
            Vector3 stowDir = Vector3.Normalize(new(0.75f, 0.35f, 0.56f));
            center = Vector3.Lerp(center, stowCenter, lower);
            dir = NormLerp(dir, stowDir, lower);
        }

        Quaternion rot = AlongCamera(dir);
        Vector3 butt = center - dir * 0.46f;
        Vector3 head = center + dir * 0.48f;
        Vector3 rightHand = center + dir * 0.11f;
        Vector3 leftHand = center - dir * 0.14f;

        // Shaft, brass collar, and glowing amber head crystal.
        brush.Box(ref id, new Box((butt + head) * 0.5f, new(0.044f, 0.044f, Vector3.Distance(butt, head)), Wood), AlongCamera(head - butt));
        brush.Box(ref id, new Box(head - dir * 0.06f, new(0.066f, 0.066f, 0.045f), Brass), rot);
        float spin = (float)(now % 100) * 1.6f;
        Quaternion gemRot = rot * Quaternion.CreateFromYawPitchRoll(spin, spin * 0.5f, 0.4f);
        brush.Box(ref id, new Box(head + dir * 0.03f, new(0.095f, 0.095f, 0.095f), Amber) { Shines = true }, gemRot);
        brush.Box(ref id, new Box(head + dir * 0.03f, new(0.075f, 0.075f, 0.075f), Flame) { Shines = true }, rot);
        if (activeStrike)
            brush.Box(ref id, new Box(head + dir * 0.06f, new(0.14f, 0.14f, 0.14f), Flame) { Shines = true }, gemRot);

        // Both hands and both forearms gripping the shaft follow the same two-handed weapon motion.
        Vector3 staffRightElbow = new(0.54f, -0.78f, -0.14f);
        Vector3 staffLeftElbow = new(-0.32f, -0.82f, -0.14f);
        brush.Segment(ref id, staffRightElbow, rightHand, 0.084f, Sleeve);
        brush.Box(ref id, new Box(rightHand, new(0.085f, 0.085f, 0.092f), Skin), rot);
        brush.Segment(ref id, staffLeftElbow, leftHand, 0.084f, Sleeve);
        brush.Box(ref id, new Box(leftHand, new(0.085f, 0.085f, 0.092f), Skin), rot);
        return id;
    }

    /// <summary>
    /// 3. Rifle: level ahead along <c>-Z</c> with left support hand on the fore-end, rearward+upward recoil kick on fire,
    /// muzzle flash and lingering smoke (as in <see cref="RingLook"/>), dry-fire twitch when empty, canted two-stage prime,
    /// and a heavy muzzle-down shoulder sling path when changing.
    /// </summary>
    private static ulong DrawRifle(
        in HandBrush brush,
        ulong id,
        in HeldSample sample,
        Doing doing,
        float reloadProgress,
        float lower,
        float guard,
        float caught,
        double now,
        double muzzleFlashAt,
        double dryClickAt,
        ref int leftArms)
    {
        Vector3 origin = new(0.21f, -0.22f, -0.36f);
        float yaw = 0.04f, pitch = 0.01f, roll = 0f;

        // Guard: port arms diagonally across chest.
        if (guard > 0f)
        {
            origin = Vector3.Lerp(origin, new Vector3(0.08f, -0.17f, -0.40f) + new Vector3(0, -0.03f, 0.10f) * caught, guard);
            yaw = MathF.PI * 0.28f * guard;
            pitch = 0.18f * guard;
            roll = 0.42f * guard;
        }

        // Real rifle firing recoil (sharp rearward kick + upward muzzle climb during release & early recovery).
        if (HeldTimeline.TryPhaseTiming(doing, ActorHands.Right, out PhaseTiming timing, out float elapsed, out MotionPhase phase))
        {
            if (phase == MotionPhase.Windup)
            {
                float w = SafeShare(elapsed, timing.Windup);
                origin += new Vector3(0f, -0.008f * w, 0.014f * w);
            }
            else if (phase == MotionPhase.Commit)
            {
                origin += new Vector3(0f, 0.025f, 0.085f);
                pitch += 0.24f;
            }
            else
            {
                float r = SafeShare(elapsed - timing.Windup - timing.Commit, timing.Recovery);
                float kick = r < 0.18f ? 1f : MathF.Pow(1f - (r - 0.18f) / 0.82f, 2f);
                origin += new Vector3(0f, 0.028f * kick, 0.092f * kick);
                pitch += 0.26f * kick;
                roll -= 0.06f * kick;
            }
        }

        // Dry-fire click jitter when pulling trigger on an empty rifle.
        double sinceClick = now - dryClickAt;
        if (sinceClick is >= 0 and < 0.14)
        {
            float twitch = MathF.Sin(MathF.PI * (float)(sinceClick / 0.14));
            origin += new Vector3(0f, -0.012f * twitch, 0.015f * twitch);
            pitch -= 0.05f * twitch;
        }

        // Two-stage prime: cant rifle inward and bring it clearly into view while the left hand loads and cycles it.
        float workRoll = 0f;
        Vector3 workShift = Vector3.Zero;
        if (sample.WorkActive)
        {
            float blend = sample.Regrip;
            workRoll = 0.72f * blend;
            workShift = new Vector3(-0.14f, 0.04f, -0.04f) * blend;
            pitch += 0.18f * blend;
            yaw += 0.34f * blend;
        }
        origin += workShift;
        roll += workRoll;

        // Heavy stow/draw path: swing barrel muzzle-down and sweep stock to the lower-right side.
        if (lower > 0f)
        {
            origin = Vector3.Lerp(origin, new(0.38f, -0.82f, -0.14f), lower);
            pitch -= 0.92f * lower;
            yaw -= 0.34f * lower;
            roll -= 0.40f * lower;
        }

        Quaternion rot = Quaternion.CreateFromYawPitchRoll(yaw, pitch, roll);

        void Part(in HandBrush b, Vector3 local, Vector3 size, Color color, bool shines = false)
        {
            Vector3 at = origin + Vector3.Transform(local, rot);
            b.Box(ref id, new Box(at, size, color) { Shines = shines }, rot);
        }

        // Stock, wooden fore-end, steel receiver, long blued barrel, brass band, and front sight.
        Part(in brush, new(0f, -0.035f, 0.14f), new(0.052f, 0.095f, 0.34f), Wood);
        Part(in brush, new(0f, -0.012f, -0.18f), new(0.048f, 0.052f, 0.34f), DarkWood);
        Part(in brush, new(0f, 0.014f, -0.04f), new(0.054f, 0.056f, 0.16f), Blued);
        Part(in brush, new(0f, 0.032f, -0.34f), new(0.032f, 0.032f, 0.64f), Blued);
        Part(in brush, new(0f, 0.018f, -0.34f), new(0.054f, 0.052f, 0.032f), Brass);
        Part(in brush, new(0f, 0.058f, -0.62f), new(0.012f, 0.026f, 0.018f), Brass);

        // Right grip hand and forearm.
        Vector3 rightGrip = origin + Vector3.Transform(new Vector3(0.01f, -0.045f, 0.04f), rot);
        brush.Segment(ref id, RightElbow, rightGrip, 0.085f, Sleeve);
        brush.Box(ref id, new Box(rightGrip, new(0.082f, 0.082f, 0.095f), Skin), rot);

        // Left support hand on the fore-end follows the exact same right-hand rifle motion so supporting grip never detaches.
        if (sample.Support is SupportState.OnItem or SupportState.Returning)
        {
            float share = (sample.Support == SupportState.OnItem ? 1f : sample.SupportShare) * (1f - Math.Clamp(lower * 1.4f, 0f, 1f));
            if (share > 0.02f)
            {
                Vector3 foreLocal = new(-0.02f, -0.042f, -0.24f);
                if (sample.WorkActive)
                {
                    // Stage 1 (0..0.40): bring round into breech; Stage 2 (0.40..1.0): work bolt back and forward.
                    float z = reloadProgress < 0.45f
                        ? -0.24f + 0.22f * MathF.Sin(reloadProgress / 0.45f * MathF.PI)
                        : -0.04f - 0.16f * MathF.Sin((reloadProgress - 0.45f) / 0.55f * MathF.PI);
                    foreLocal = new(-0.05f, 0.02f, z);
                }
                Vector3 foreWorld = origin + Vector3.Transform(foreLocal, rot);
                Vector3 away = new(-0.36f, -0.64f, -0.22f);
                Vector3 supportHand = Vector3.Lerp(away, foreWorld, share);
                brush.Box(ref id, new Box(supportHand, new(0.082f, 0.078f, 0.092f), Skin), rot);
                brush.Segment(ref id, LeftElbow, supportHand, 0.084f, Sleeve);
                leftArms++;
            }
        }

        // Muzzle flash (0..0.11s) and lingering smoke puffs (0.11..0.52s) right at the muzzle tip.
        double sinceShot = now - muzzleFlashAt;
        Vector3 muzzle = origin + Vector3.Transform(new Vector3(0f, 0.032f, -0.68f), rot);
        if (sinceShot is >= 0 and < HoldingGame.MuzzleFlashDuration)
        {
            float s = 1f - (float)(sinceShot / HoldingGame.MuzzleFlashDuration);
            float core = 0.11f + 0.12f * s;
            Quaternion star = rot * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.78f);
            brush.Box(ref id, new Box(muzzle, new(core * 2.4f, core * 0.60f, core * 0.60f), MuzzleBright) { Shines = true }, rot);
            brush.Box(ref id, new Box(muzzle, new(core * 0.60f, core * 2.4f, core * 0.60f), MuzzleBright) { Shines = true }, rot);
            brush.Box(ref id, new Box(muzzle + Vector3.Transform(new Vector3(0, 0, -0.07f), rot), new(core * 1.25f, core * 1.25f, core * 1.8f), Flame) { Shines = true }, star);
        }
        else if (sinceShot is >= HoldingGame.MuzzleFlashDuration and < HoldingGame.MuzzleSmokeDuration)
        {
            float t = (float)((sinceShot - HoldingGame.MuzzleFlashDuration) / (HoldingGame.MuzzleSmokeDuration - HoldingGame.MuzzleFlashDuration));
            float puff = 0.07f * (1f + 1.2f * t) * (1f - 0.65f * t);
            Vector3 drift = new(0.03f * t, 0.11f * t, -0.10f * t);
            brush.Box(ref id, new Box(muzzle + drift, new(puff, puff, puff), Smoke), Quaternion.CreateFromYawPitchRoll(t * 2f, t, 0));
            brush.Box(ref id, new Box(muzzle + drift * 1.55f + new Vector3(-0.03f, 0.04f, 0), new(puff * 0.75f, puff * 0.75f, puff * 0.75f), Smoke), Quaternion.CreateFromYawPitchRoll(-t * 1.4f, t * 0.8f, 0));
        }
        return id;
    }

    /// <summary>
    /// 4. Empty hand: palm, thumb, and fingers (fist at rest/punch, open reaching palm in guard, matching
    /// <see cref="RingLook.Hand"/>'s empty-hand style), driving straight forward on a punch.
    /// </summary>
    private static ulong DrawEmptyHands(in HandBrush rightBrush, in HandBrush leftBrush, ulong id, Doing doing, float lower, float guard, float caught, bool showBareLeft)
    {
        Vector3 restHand = new(0.24f, -0.20f, -0.44f);
        Vector3 guardHand = new Vector3(0.14f, -0.13f, -0.46f) + new Vector3(0, -0.04f, 0.12f) * caught;
        Vector3 hand = Vector3.Lerp(restHand, guardHand, guard);
        Vector3 dir = NormLerp(Vector3.Normalize(new(-0.18f, 0.45f, -0.87f)), Vector3.Normalize(new(-0.12f, 0.72f, -0.68f)), guard);

        bool openPalm = guard > 0.35f;
        if (HeldTimeline.TryPhaseTiming(doing, ActorHands.Right, out PhaseTiming timing, out float elapsed, out MotionPhase phase))
        {
            openPalm = false;
            Vector3 cocked = new(0.30f, -0.24f, -0.30f);
            Vector3 jab = new(0.04f, -0.13f, -0.70f);
            Vector3 jabDir = Vector3.Normalize(new(-0.14f, 0.06f, -0.99f));

            if (phase == MotionPhase.Windup)
            {
                float w = Ease(SafeShare(elapsed, timing.Windup));
                hand = Vector3.Lerp(restHand, cocked, w);
            }
            else if (phase == MotionPhase.Commit)
            {
                float c = timing.Commit > 0f ? Math.Clamp((elapsed - timing.Windup) / timing.Commit, 0f, 1f) : 1f;
                hand = Vector3.Lerp(cocked, jab, 0.45f + 0.55f * c);
                dir = NormLerp(dir, jabDir, 0.5f + 0.5f * c);
            }
            else
            {
                float r = Ease(SafeShare(elapsed - timing.Windup - timing.Commit, timing.Recovery));
                hand = Vector3.Lerp(jab, restHand, r);
                dir = NormLerp(jabDir, dir, r);
            }
        }

        if (lower > 0f)
            hand = Vector3.Lerp(hand, new(0.30f, -0.78f, -0.28f), lower);

        id = DrawHandLimb(in rightBrush, id, RightElbow, hand, dir, isRight: true, openPalm);

        if (showBareLeft)
        {
            Vector3 leftRest = new(-0.24f, -0.22f, -0.46f);
            Vector3 leftGuard = new Vector3(-0.14f, -0.13f, -0.46f) + new Vector3(0, -0.04f, 0.12f) * caught;
            Vector3 leftHand = Vector3.Lerp(leftRest, leftGuard, guard);
            if (lower > 0f) leftHand = Vector3.Lerp(leftHand, new(-0.30f, -0.80f, -0.28f), lower);
            Vector3 leftDir = Vector3.Normalize(new(0.18f, guard > 0.35f ? 0.72f : 0.45f, -0.82f));
            id = DrawHandLimb(in leftBrush, id, LeftElbow, leftHand, leftDir, isRight: false, openPalm);
        }
        return id;
    }

    private static ulong DrawHandLimb(in HandBrush brush, ulong id, Vector3 elbow, Vector3 hand, Vector3 dir, bool isRight, bool openPalm)
    {
        Quaternion rot = AlongCamera(dir);
        float side = isRight ? -1f : 1f; // inner thumb side points toward center
        brush.Segment(ref id, elbow, hand - dir * 0.04f, 0.084f, Sleeve);
        if (openPalm)
        {
            // Open reaching palm + separated thumb + fingers.
            brush.Box(ref id, new Box(hand + dir * 0.02f, new(0.095f, 0.032f, 0.11f), Skin), rot);
            brush.Box(ref id, new Box(hand + Vector3.Transform(new Vector3(0f, 0.004f, -0.095f), rot), new(0.084f, 0.024f, 0.085f), Skin), rot);
            brush.Box(ref id, new Box(hand + Vector3.Transform(new Vector3(side * 0.058f, -0.004f, -0.03f), rot), new(0.028f, 0.026f, 0.068f), Skin), rot);
        }
        else
        {
            // Clenched fist: palm/knuckles block + curled thumb across the side.
            brush.Box(ref id, new Box(hand, new(0.092f, 0.086f, 0.096f), Skin), rot);
            brush.Box(ref id, new Box(hand + Vector3.Transform(new Vector3(side * 0.048f, 0.018f, -0.026f), rot), new(0.030f, 0.036f, 0.062f), Skin), rot);
        }
        return id;
    }

    private static ulong DrawLantern(in HandBrush brush, ulong id, in HeldSample sample, double now)
    {
        float lower = sample.LoweredEased;
        float sway = MathF.Sin((float)(now % 100) * 2.4f) * 0.03f * (1f - lower);
        Vector3 hand = Vector3.Lerp(new(-0.28f, -0.24f, -0.46f), new(-0.42f, -0.82f, -0.24f), lower);
        Quaternion rot = Quaternion.CreateFromYawPitchRoll(0.18f * lower, -0.55f * lower, sway);

        brush.Segment(ref id, LeftElbow, hand, 0.084f, Sleeve);
        brush.Box(ref id, new Box(hand, new(0.082f, 0.080f, 0.090f), Skin), rot);

        Vector3 body = hand + Vector3.Transform(new Vector3(0f, 0.12f, -0.05f), rot);
        brush.Box(ref id, new Box(body + new Vector3(0, 0.075f, 0), new(0.12f, 0.022f, 0.12f), Brass), rot);
        brush.Box(ref id, new Box(body + new Vector3(0, -0.075f, 0), new(0.12f, 0.022f, 0.12f), Brass), rot);
        foreach (float sx in (ReadOnlySpan<float>)[-0.05f, 0.05f])
            foreach (float sz in (ReadOnlySpan<float>)[-0.05f, 0.05f])
                brush.Box(ref id, new Box(body + new Vector3(sx, 0, sz), new(0.014f, 0.14f, 0.014f), Brass), rot);
        float flicker = 0.92f + 0.12f * MathF.Sin((float)(now % 100) * 9f);
        brush.Box(ref id, new Box(body, new(0.064f * flicker, 0.086f * flicker, 0.064f * flicker), Flame) { Shines = true }, rot);
        return id;
    }

    /// <summary>
    /// Draws left-hand bolt (gathering orb during wind-up, thrusting forward at release, and staying smoothly in view through
    /// recovery) and left-hand ward (visible shimmering ward ring &amp; core held up in front of the left palm while ready).
    /// </summary>
    private static ulong DrawLeftSpell(in HandBrush brush, ulong id, Doing doing, double now)
    {
        HandState left = doing.Of(ActorHands.Left);
        bool isWard = left.Ready?.Name == HoldingGame.Ward || left.Attack?.Name == HoldingGame.Ward;

        if (isWard)
        {
            float up = left.Ready is not null ? 1f : Ease(Math.Clamp(left.Over, 0f, 1f));
            Vector3 hand = Vector3.Lerp(new(-0.34f, -0.62f, -0.34f), new(-0.24f, -0.15f, -0.46f), up);
            Vector3 dir = Vector3.Normalize(new(0.20f, 0.72f, -0.66f));
            id = DrawHandLimb(in brush, id, LeftElbow, hand, dir, isRight: false, openPalm: true);

            // Visible glowing ward frame (four shining pale-blue bars + pulsing cyan core hovering ahead of the left palm).
            float t = (float)(now % 100);
            float pulse = (0.94f + 0.08f * MathF.Sin(t * 4.5f)) * up;
            Vector3 wardCenter = hand + new Vector3(0.04f, 0.09f, -0.10f);
            Quaternion wardRot = Quaternion.CreateFromYawPitchRoll(0.18f, 0f, t * 0.9f);
            float ring = 0.12f * pulse;
            brush.Box(ref id, new Box(wardCenter + Vector3.Transform(new Vector3(0, ring, 0), wardRot), new(ring * 1.9f, 0.018f, 0.018f), SpellPale) { Shines = true }, wardRot);
            brush.Box(ref id, new Box(wardCenter + Vector3.Transform(new Vector3(0, -ring, 0), wardRot), new(ring * 1.9f, 0.018f, 0.018f), SpellPale) { Shines = true }, wardRot);
            brush.Box(ref id, new Box(wardCenter + Vector3.Transform(new Vector3(ring, 0, 0), wardRot), new(0.018f, ring * 1.9f, 0.018f), SpellPale) { Shines = true }, wardRot);
            brush.Box(ref id, new Box(wardCenter + Vector3.Transform(new Vector3(-ring, 0, 0), wardRot), new(0.018f, ring * 1.9f, 0.018f), SpellPale) { Shines = true }, wardRot);
            Quaternion innerRot = Quaternion.CreateFromYawPitchRoll(t * 2.2f, t * 1.4f, 0.5f);
            brush.Box(ref id, new Box(wardCenter, new Vector3(0.075f * pulse), SpellBlue) { Shines = true }, innerRot);
            return id;
        }

        // Bolt: gathers in left hand during wind-up, thrusts forward on release, and lowers cleanly through recovery.
        Vector3 low = new(-0.34f, -0.64f, -0.34f);
        Vector3 gather = new(-0.24f, -0.18f, -0.46f);
        Vector3 thrust = new(-0.15f, -0.10f, -0.62f);

        Vector3 castHand = gather;
        float orbScale = 0f;
        if (HeldTimeline.TryPhaseTiming(doing, ActorHands.Left, out PhaseTiming timing, out float elapsed, out MotionPhase phase))
        {
            if (phase == MotionPhase.Windup)
            {
                float w = Ease(SafeShare(elapsed, timing.Windup));
                castHand = Vector3.Lerp(low, gather, MathF.Min(1f, w * 1.5f));
                orbScale = 0.25f + 0.75f * w;
            }
            else if (phase == MotionPhase.Commit)
            {
                castHand = thrust;
                orbScale = 1.15f;
            }
            else
            {
                // Keep the casting hand visibly held forward through early recovery, then lower smoothly out of view.
                float r = SafeShare(elapsed - timing.Windup - timing.Commit, timing.Recovery);
                float drop = r <= 0.45f ? 0f : Ease((r - 0.45f) / 0.55f);
                Vector3 follow = Vector3.Lerp(thrust, gather, MathF.Min(1f, r / 0.45f) * 0.4f);
                castHand = Vector3.Lerp(follow, low, drop);
                orbScale = r < 0.25f ? (1f - r / 0.25f) * 0.55f : 0f;
            }
        }

        Vector3 castDir = Vector3.Normalize(new(0.16f, 0.40f, -0.90f));
        id = DrawHandLimb(in brush, id, LeftElbow, castHand, castDir, isRight: false, openPalm: true);
        if (orbScale > 0.02f)
        {
            float spin = (float)(now % 100) * 8f;
            float size = 0.078f * orbScale;
            Vector3 orbAt = castHand + new Vector3(0.02f, 0.06f, -0.08f);
            brush.Box(ref id, new Box(orbAt, new Vector3(size), SpellBlue) { Shines = true }, Quaternion.CreateFromYawPitchRoll(spin, spin * 0.7f, 0));
            brush.Box(ref id, new Box(orbAt, new Vector3(size * 0.88f), SpellPale) { Shines = true }, Quaternion.CreateFromYawPitchRoll(spin + 0.8f, spin * 0.7f + 0.8f, 0.6f));
        }
        return id;
    }

    /// <summary>Aligns a box's local <c>-Z</c> axis along <paramref name="cameraDir"/> in camera space.</summary>
    private static Quaternion AlongCamera(Vector3 cameraDir)
    {
        Vector3 d = cameraDir.LengthSquared() > 1e-6f ? Vector3.Normalize(cameraDir) : -Vector3.UnitZ;
        float yaw = MathF.Atan2(-d.X, -d.Z);
        float pitch = MathF.Asin(Math.Clamp(d.Y, -1f, 1f));
        return Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch);
    }

    private static Vector3 NormLerp(Vector3 a, Vector3 b, float t)
    {
        Vector3 v = Vector3.Lerp(a, b, Math.Clamp(t, 0f, 1f));
        return v.LengthSquared() > 1e-6f ? Vector3.Normalize(v) : b;
    }

    private static float SafeShare(float part, float whole) => whole > 1e-5f ? Math.Clamp(part / whole, 0f, 1f) : 1f;
    private static float Ease(float t) => Math.Clamp(t, 0f, 1f) is float x ? x * x * (3f - 2f * x) : 0f;
}
