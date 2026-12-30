using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.FirstPerson;
using RustyWorlds.Actors;
using RustyWorlds.Holding;
using ActorHands = RustyWorlds.Actors.Hands;

namespace Crossroads.Holding;

/// <summary>
/// Example optional presentation adapter in Crossroads: reads <see cref="HeldHands.Sample"/> and <see cref="HeldTimeline"/>
/// without mutating simulation state, and draws crisp first-person props on <see cref="RenderLayer.Viewmodel"/>.
/// When <paramref name="hidden"/> is true it draws nothing and touches nothing.
/// </summary>
internal static class HoldingView
{
    private const ulong FirstViewId = 250_000;
    private static readonly Color
        Sleeve = new(.24f, .28f, .34f, 1),
        Skin = new(.80f, .64f, .52f, 1),
        Steel = new(.82f, .86f, .92f, 1),
        Blued = new(.20f, .23f, .28f, 1),
        Wood = new(.44f, .27f, .16f, 1),
        Brass = new(.85f, .68f, .25f, 1),
        Amber = new(.95f, .65f, .18f, 1),
        Flame = new(1f, .82f, .35f, 1),
        SpellBlue = new(.35f, .78f, 1f, 1);

    /// <summary>Publishes the first-person props strictly from read-only samples. Never modifies <paramref name="hands"/> or <paramref name="doing"/>.</summary>
    internal static void Draw(BoxWorld world, HeldHands hands, Doing doing, float reloadProgress, bool hidden)
    {
        if (hidden) return;
        ulong id = FirstViewId;

        HeldSample right = hands.Sample(ActorHands.Right, doing);
        HeldSample left = hands.Sample(ActorHands.Left, doing);

        if (right.Visible)
            id = DrawRight(world, id, right, doing, reloadProgress);

        if (left.Visible && left.Shown == HoldingGame.Lantern)
            id = DrawLantern(world, id, left, doing);
        else
            id = DrawLeftCast(world, id, doing);
    }

    private static ulong DrawRight(BoxWorld world, ulong id, in HeldSample sample, Doing doing, float reloadProgress)
    {
        // Pure draw drop + pitch: swaps happen while Lowered == 1 (off the bottom of the frame).
        float drop = sample.LoweredEased * 0.52f;
        float dropPitch = -sample.LoweredEased * 0.85f;

        // Real action phase alignment via HeldTimeline (pure, side-effect free).
        float swingPitch = 0f, swingYaw = 0f, swingForward = 0f;
        if (HeldTimeline.TryPhaseTiming(doing, ActorHands.Right, out PhaseTiming timing, out float elapsed, out MotionPhase phase))
        {
            switch (phase)
            {
                case MotionPhase.Windup:
                {
                    float u = timing.Windup > 0 ? Math.Clamp(elapsed / timing.Windup, 0f, 1f) : 1f;
                    swingPitch = 0.55f * u;
                    swingYaw = -0.25f * u;
                    swingForward = -0.06f * u;
                    break;
                }
                case MotionPhase.Commit:
                {
                    float u = timing.Commit > 0 ? Math.Clamp((elapsed - timing.Windup) / timing.Commit, 0f, 1f) : 1f;
                    swingPitch = float.Lerp(0.55f, -0.75f, u);
                    swingYaw = float.Lerp(-0.25f, 0.35f, u);
                    swingForward = 0.16f * MathF.Sin(u * MathF.PI);
                    break;
                }
                default:
                {
                    float u = timing.Recovery > 0 ? Math.Clamp((elapsed - timing.Windup - timing.Commit) / timing.Recovery, 0f, 1f) : 1f;
                    swingPitch = float.Lerp(-0.75f, 0f, u);
                    swingYaw = float.Lerp(0.35f, 0f, u);
                    break;
                }
            }
        }

        // Guard posture from real Guard.Height (read-only).
        float guard = doing.Guard?.Height ?? 0f;
        Vector3 guardShift = new(-0.14f * guard, 0.06f * guard, -0.04f * guard);
        float guardRoll = 0.65f * guard;

        // Reload tilt while working on the rifle.
        float workRoll = sample.WorkActive ? 0.35f * sample.Regrip * MathF.Sin(reloadProgress * MathF.PI) : 0f;

        Vector3 origin = new Vector3(0.24f, -0.22f - drop, -0.48f - swingForward) + guardShift;
        Quaternion rot = Quaternion.CreateFromYawPitchRoll(swingYaw, dropPitch + swingPitch, guardRoll + workRoll);

        void Part(Vector3 local, Vector3 size, Color color, bool shines = false)
        {
            Vector3 at = origin + Vector3.Transform(local, rot);
            world.Draw(id++, new Box(at, size, color) { Shines = shines }, rot, RenderLayer.Viewmodel);
        }

        // Right sleeve & hand.
        Part(new(0.05f, -0.14f, 0.24f), new(0.09f, 0.09f, 0.34f), Sleeve);
        Part(new(0f, -0.01f, 0.03f), new(0.08f, 0.08f, 0.10f), Skin);

        switch (sample.Shown)
        {
            case HoldingGame.Blade:
                Part(new(0f, 0f, 0f), new(0.04f, 0.04f, 0.18f), Wood);
                Part(new(0f, 0.02f, -0.09f), new(0.18f, 0.03f, 0.03f), Brass);
                Part(new(0f, 0.04f, -0.42f), new(0.03f, 0.014f, 0.64f), Steel);
                break;

            case HoldingGame.Rifle:
                Part(new(0f, -0.02f, 0.06f), new(0.05f, 0.07f, 0.42f), Wood);
                Part(new(0f, 0.03f, -0.34f), new(0.035f, 0.035f, 0.72f), Blued);
                Part(new(0f, 0.02f, -0.38f), new(0.048f, 0.048f, 0.04f), Brass);
                // Support hand rests on the fore-end when OnItem, returns along SupportShare during left recovery.
                if (sample.Support is SupportState.OnItem or SupportState.Returning)
                {
                    float share = sample.Support == SupportState.OnItem ? 1f : sample.SupportShare;
                    Vector3 foreEnd = origin + Vector3.Transform(new Vector3(-0.04f, -0.03f, -0.26f), rot);
                    Vector3 away = new(-0.34f, -0.58f, -0.22f);
                    Vector3 supportHand = Vector3.Lerp(away, foreEnd, share);
                    world.Draw(id++, new Box(supportHand, new(0.08f, 0.08f, 0.09f), Skin), rot, RenderLayer.Viewmodel);
                    Vector3 elbow = new(-0.38f, -0.62f, 0.05f);
                    Vector3 arm = supportHand - elbow;
                    world.Draw(id++, new Box((supportHand + elbow) * 0.5f, new(0.085f, 0.085f, MathF.Max(0.05f, arm.Length())), Sleeve),
                        Quaternion.Identity, RenderLayer.Viewmodel);
                }
                break;

            case HoldingGame.Staff:
                Part(new(-0.10f, 0.04f, -0.22f), new(0.05f, 0.05f, 0.96f), Wood);
                Part(new(-0.10f, 0.04f, -0.72f), new(0.10f, 0.10f, 0.10f), Amber, shines: true);
                // Left hand grips lower shaft while staff occupies both hands.
                Part(new(-0.22f, -0.06f, 0.04f), new(0.085f, 0.085f, 0.09f), Skin);
                Part(new(-0.32f, -0.22f, 0.24f), new(0.09f, 0.09f, 0.34f), Sleeve);
                break;

            default:
                // Empty hand: bare palm forward.
                Part(new(0f, 0.02f, -0.06f), new(0.09f, 0.09f, 0.10f), Skin);
                break;
        }

        return id;
    }

    private static ulong DrawLantern(BoxWorld world, ulong id, in HeldSample sample, Doing doing)
    {
        float drop = sample.LoweredEased * 0.52f;
        Vector3 at = new(-0.26f, -0.20f - drop, -0.46f);
        Quaternion rot = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -sample.LoweredEased * 0.75f);
        world.Draw(id++, new Box(at + new Vector3(-0.04f, -0.14f, 0.22f), new(0.085f, 0.085f, 0.32f), Sleeve), rot, RenderLayer.Viewmodel);
        world.Draw(id++, new Box(at, new(0.08f, 0.08f, 0.09f), Skin), rot, RenderLayer.Viewmodel);
        world.Draw(id++, new Box(at + new Vector3(0, 0.10f, -0.04f), new(0.11f, 0.14f, 0.11f), Brass), rot, RenderLayer.Viewmodel);
        world.Draw(id++, new Box(at + new Vector3(0, 0.10f, -0.04f), new(0.07f, 0.09f, 0.07f), Flame) { Shines = true }, rot, RenderLayer.Viewmodel);
        return id;
    }

    private static ulong DrawLeftCast(BoxWorld world, ulong id, Doing doing)
    {
        HandState left = doing.Of(ActorHands.Left);
        bool active = left.Ready is not null || (left.Is is DoingIs.Warning or DoingIs.Committed or DoingIs.Strike or DoingIs.Keeping && left.Attack is not { Hands: ActorHands.Both });
        if (!active) return id;
        Vector3 hand = new(-0.24f, -0.16f, -0.46f);
        world.Draw(id++, new Box(hand + new Vector3(-0.04f, -0.16f, 0.22f), new(0.085f, 0.085f, 0.32f), Sleeve), Quaternion.Identity, RenderLayer.Viewmodel);
        world.Draw(id++, new Box(hand, new(0.085f, 0.085f, 0.095f), Skin), Quaternion.Identity, RenderLayer.Viewmodel);
        world.Draw(id++, new Box(hand + new Vector3(0, 0.09f, -0.04f), new(0.09f, 0.09f, 0.09f), SpellBlue) { Shines = true }, Quaternion.Identity, RenderLayer.Viewmodel);
        return id;
    }
}
