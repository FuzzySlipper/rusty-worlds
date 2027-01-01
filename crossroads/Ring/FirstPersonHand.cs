using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.FirstPerson;
using RustyWorlds.Actors;

namespace Crossroads.Ring;

/// <summary>
/// First-person <c>fp-view-68</c> combat arms and mounted sword for Crossroads' Ring on <see cref="RenderLayer.Viewmodel"/>.
/// Drives live playback directly through Engine's <see cref="FirstPersonArms"/>, <see cref="Ue5FirstPersonRig.Arms"/>
/// (including all eight <see cref="Ue5FirstPersonRig.Twists"/> forearm <see cref="JointTwistKind.Follow"/> and upper-arm
/// <see cref="JointTwistKind.Counter"/> twists), and <see cref="WeaponMount.Place"/>.
/// Strictly read-only presentation from <see cref="YourSide"/>; never alters fight simulation timing or outcomes.
/// </summary>
internal sealed class FirstPersonHand : IDisposable
{
    internal const string ArmsContentPath = "first-person/ring-arms.glb";
    internal const string SwordContentPath = "first-person/ring-sword.glb";
    internal const string SwordClipsContentPath = "first-person/ring-sword-clips.glb";

    internal const string IdleClip = "FPS_Sword_Idle";
    internal const string SlashRightClip = "FPS_Sword_Slash_RL";
    internal const string SlashLeftClip = "FPS_Sword_Slash_LR";
    internal const string OverheadClip = "FPS_Sword_Overhead";
    internal const string GuardClip = "FPS_Sword_Guard";
    internal const string GuardJoltClip = "FPS_Sword_Guard_Jolt";
    internal const string OpenClip = "FPS_Sword_Open";

    private const float IdleDurationSec = 2.4f;
    private const float SlashStrikeFraction = 0.14f / 0.65f;
    private const float OverheadStrikeFraction = 0.22f / 0.85f;

    // Dedicated scene-local IDs published via BoxWorld.IdOf.
    internal const ulong ArmsLocalId = 900_001;
    internal const ulong SwordLocalId = 900_002;

    /// <summary>
    /// Eye-space root transform for <c>fp-view-68</c>: root sits at the eye (<see cref="Vector3.Zero"/>) and turns 180°
    /// around +Y so the contract's +Z view direction looks down Rusty Engine's -Z viewmodel axis (matching <see cref="Ue5FirstPersonRig.Arms"/>).
    /// </summary>
    internal static readonly Transform ArmsTransform = new(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI), Vector3.One);

    private readonly IEngineContext engine;
    private readonly BoxWorld world;

    private FirstPersonArms? arms;
    private WeaponMount? swordMount;
    private RenderResource? swordMesh;
    private Appearance? swordAppearance;

    private double lastPlayed = double.NaN;
    private bool shownThisFrame;
    private bool disposed;

    internal FirstPersonHand(IEngineContext engine, BoxWorld world)
    {
        (this.engine, this.world) = (engine, world);
        world.Published += Play;
        world.Own(this);
    }

    /// <summary>Canonical <see cref="ArmRig"/> descriptor built from Engine's <see cref="Ue5FirstPersonRig.Arms"/>.</summary>
    internal static ArmRig CreateRig() => Ue5FirstPersonRig.Arms(
        ArmsContentPath,
        IdleClip,
        new ArmClipPack(SwordClipsContentPath, "ring-sword", "MIT"));

    /// <summary>Live Engine <see cref="FirstPersonArms"/> driving the <c>fp-view-68</c> arms, once opened.</summary>
    internal FirstPersonArms? Arms => arms;

    /// <summary>Weapon mount read from the clip pack's <c>asset.extras.firstPerson.weapon</c> via <see cref="FirstPersonArms.Mount"/>, once opened.</summary>
    internal WeaponMount? SwordMount => swordMount;

    /// <summary>The clip frame selected on the most recent <see cref="Show"/> call.</summary>
    internal ArmClipFrame LastFrame { get; private set; }

    /// <summary>Camera-space sword transform placed from <see cref="FirstPersonArms.Ride"/> via <see cref="WeaponMount.Place"/> on the most recent <see cref="Show"/> call.</summary>
    internal Transform LastSwordTransform { get; private set; }

    /// <summary>Whether the real <c>fp-view-68</c> arms were drawn on the most recent publish.</summary>
    internal bool WasShown { get; private set; }

    /// <summary>
    /// Selects the Ring sword combat clip and normalized time from <paramref name="yours"/> and publishes the
    /// <c>fp-view-68</c> arms and mounted sword onto <see cref="RenderLayer.Viewmodel"/> through Engine's <see cref="FirstPersonArms"/>.
    /// </summary>
    internal void Show(YourSide yours, double played)
    {
        EnsureOpened();
        ArmClipFrame frame = SelectClip(yours, played);

        float dt = double.IsNaN(lastPlayed) ? 1f / 60f : Math.Clamp((float)(played - lastPlayed), 0f, 0.25f);
        lastPlayed = played;

        arms!.Lead(frame, dt);
        (Vector3 Grip, Quaternion Look) ridden = arms.Ride(HandAim.Clip);
        Transform swordAt = swordMount!.Place(ridden);

        AppearanceFact armsFact = arms.Fact(shown: true);
        world.Draw(in armsFact);
        world.Draw(SwordLocalId, swordAppearance!, in swordAt, RenderLayer.Viewmodel);

        LastFrame = frame;
        LastSwordTransform = swordAt;
        shownThisFrame = true;
        WasShown = true;
    }

    /// <summary>Notes that box or empty-hand fallback was used this frame instead of the <c>fp-view-68</c> arms.</summary>
    internal void HideThisFrame()
    {
        shownThisFrame = false;
        WasShown = false;
    }

    /// <summary>Pure read-only mapping from <see cref="YourSide"/> state to the corresponding <c>fp-view-68</c> clip and normalized time.</summary>
    internal static ArmClipFrame SelectClip(YourSide yours, double played)
    {
        if (yours.DrawsBack)
        {
            (string clip, float strikeAt) = BlowClip(yours.Blow);
            float over = Math.Clamp(yours.Over, 0f, 1f);
            MotionPhase phase = over >= 0.85f ? MotionPhase.Commit : MotionPhase.Windup;
            return new ArmClipFrame(clip, strikeAt * over, phase, Fade: 0.06f);
        }

        if (yours.Is == DoingIs.Recovery)
        {
            float over = Math.Clamp(yours.Over, 0f, 1f);
            if (yours.IsOpen)
                return new ArmClipFrame(OpenClip, over, MotionPhase.Recovery, Fade: 0.06f);

            (string clip, float strikeAt) = BlowClip(yours.Blow);
            return new ArmClipFrame(clip, strikeAt + (1f - strikeAt) * over, MotionPhase.Recovery, Fade: 0.04f);
        }

        if (yours.SinceCaught < YourSide.Jolts && yours.Height > 0.5f)
        {
            float t = Math.Clamp(yours.SinceCaught / YourSide.Jolts, 0f, 1f);
            return new ArmClipFrame(GuardJoltClip, t, MotionPhase.Commit, Fade: 0.02f);
        }

        if (yours.GuardIs != GuardIs.Down || yours.Height > 0f)
        {
            float height = Math.Clamp(yours.Height, 0f, 1f);
            return new ArmClipFrame(GuardClip, height, Phase: null, Fade: 0.06f);
        }

        double cycle = played / IdleDurationSec % 1.0;
        if (cycle < 0) cycle += 1.0;
        return new ArmClipFrame(IdleClip, (float)cycle, Phase: null, Fade: 0.12f);
    }

    private static (string Clip, float StrikeFraction) BlowClip(Blow blow) => blow switch
    {
        Blow.Above => (OverheadClip, OverheadStrikeFraction),
        Blow.FromLeft => (SlashLeftClip, SlashStrikeFraction),
        _ => (SlashRightClip, SlashStrikeFraction),
    };

    private void EnsureOpened()
    {
        if (arms is not null) return;

        ArmRig rig = CreateRig();
        HeldProblem[] problems = [.. rig.Problems()];
        if (problems.Length > 0)
            throw new InvalidOperationException($"Invalid fp-view-68 ArmRig: {string.Join("; ", problems)}");

        arms = new FirstPersonArms(engine.Animation, engine.Content, HeldArms.Clips, rig, objectId: world.IdOf(ArmsLocalId));
        swordMount = arms.Mount(IdleClip)
            ?? throw new InvalidOperationException($"Clip pack '{SwordClipsContentPath}' is missing asset.extras.firstPerson.weapon mount metadata.");

        using (ContentReference swordRef = engine.Content.OpenReference(new(SwordContentPath)))
            swordMesh = engine.Animation.OpenAnimatedMeshFromContent(new(swordRef));
        swordAppearance = engine.Animation.CreateAnimatedMeshAppearance(new(swordMesh));
    }

    private void Play()
    {
        if (!shownThisFrame || arms is null) return;
        shownThisFrame = false;
        arms.Reach(HandAim.Clip, HandAim.Clip);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        world.Published -= Play;
        swordAppearance?.Dispose();
        swordAppearance = null;
        swordMesh?.Dispose();
        swordMesh = null;
        arms?.Dispose();
        arms = null;
        swordMount = null;
    }
}
