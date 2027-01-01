using System.Numerics;
using Crossroads.Scenes;
using Rusty.Engine;
using Rusty.Engine.FirstPerson;
using RustyWorlds.Actors;

namespace Crossroads.Ring;

/// <summary>
/// First-person <c>fp-view-68</c> combat arms and mounted sword for Crossroads' Ring on <see cref="RenderLayer.Viewmodel"/>.
/// Sources the canonical rig contract directly from Engine's <see cref="Ue5FirstPersonRig.Arms"/> and reads
/// <see cref="WeaponMount"/> directly via <see cref="IAnimationService.ReadAssetExtras"/> + <see cref="WeaponMount.Read"/>.
/// <para>
/// <b>Interim workaround tied to <c>rusty-engine #13419</c></b> (posted on the Engine Task requests thread
/// <c>den-01M6FZT4EWESA4967QNC88Y2RJ</c>): live playback uses Engine's zero-allocation <see cref="IAnimationService.SetLayers"/> /
/// <see cref="IAnimationService.SetPose"/> and attaches <c>ring-sword.glb</c> directly to <c>weapon_r</c> via
/// <see cref="BoxWorld.Hang(ulong,ulong,string,Appearance,in Transform,RenderLayer)"/> (<see cref="MeshJointAttachment"/>)
/// rather than calling <see cref="FirstPersonArms"/> per frame. Once <c>rusty-engine #13419</c> lands (fixing the ~12.8 KB/frame
/// steady-state GC inside <see cref="FirstPersonArms.Lead"/>/<c>Ride</c>/<c>Reach</c>, the <c>CSHARP_ANIMATION_POSE</c> crash in
/// <see cref="FirstPersonArms.Ride"/> after snapshot eviction during scene switches/loading screens, and exposing
/// <c>Ue5FirstPersonRig.Twists</c>), remove this isolated workaround and switch <see cref="FirstPersonHand"/> directly onto
/// <see cref="FirstPersonArms"/>.
/// </para>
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

    // Dedicated scene-local IDs (arms go through BoxWorld.IdOf; sword hangs via BoxWorld.Hang).
    internal const ulong ArmsLocalId = 900_001;
    internal const ulong SwordLocalId = 900_002;

    /// <summary>
    /// Eye-space root transform for <c>fp-view-68</c>: root sits at the eye (<see cref="Vector3.Zero"/>) and turns 180°
    /// around +Y so the contract's +Z view direction looks down Rusty Engine's -Z viewmodel axis (matching <see cref="Ue5FirstPersonRig.Arms"/>).
    /// </summary>
    internal static readonly Transform ArmsTransform = new(Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI), Vector3.One);

    private readonly IEngineContext engine;
    private readonly BoxWorld world;
    private readonly AnimationClipLayer[] layers = new AnimationClipLayer[2];

    private RenderResource? armsMesh;
    private RenderResource? clipsPack;
    private Appearance? armsAppearance;
    private RenderResource? swordMesh;
    private Appearance? swordAppearance;
    private AnimationInstance? plays;
    private WeaponMount? swordMount;
    private Transform swordLocalTransform;
    private JointTwist[] twists = [];
    private int weaponJointIndex = -1;
    private bool twistsApplied;

    private uint idleIdx, slashRightIdx, slashLeftIdx, overheadIdx, guardIdx, guardJoltIdx, openIdx;
    private uint currentClip = uint.MaxValue, previousClip = uint.MaxValue;
    private float currentTime, previousTime, fadeLeft, fadeDuration, lastDt;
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

    /// <summary>Weapon mount read from the clip pack's <c>asset.extras.firstPerson.weapon</c>, once opened.</summary>
    internal WeaponMount? SwordMount => swordMount;

    /// <summary>Live <see cref="AnimationInstance"/> driving the <c>fp-view-68</c> arms, once published.</summary>
    internal AnimationInstance? Mover => plays;

    /// <summary>Index of the <c>weapon_r</c> (or mount) joint in <c>ring-arms.glb</c>, once opened.</summary>
    internal int WeaponJointIndex => weaponJointIndex;

    /// <summary>The clip frame selected on the most recent <see cref="Show"/> call.</summary>
    internal ArmClipFrame LastFrame { get; private set; }

    /// <summary>Whether the real <c>fp-view-68</c> arms were drawn on the most recent publish.</summary>
    internal bool WasShown { get; private set; }

    /// <summary>
    /// Selects the Ring sword combat clip and normalized time from <paramref name="yours"/> and publishes the
    /// <c>fp-view-68</c> arms and joint-attached sword onto <see cref="RenderLayer.Viewmodel"/> with zero steady-state allocations.
    /// </summary>
    internal void Show(YourSide yours, double played)
    {
        EnsureOpened();
        ArmClipFrame frame = SelectClip(yours, played);
        uint clipIdx = IndexOfClip(frame.Clip);

        float dt = double.IsNaN(lastPlayed) ? 1f / 60f : Math.Clamp((float)(played - lastPlayed), 0f, 0.25f);
        lastPlayed = played;
        lastDt = dt;

        if (currentClip != uint.MaxValue && clipIdx != currentClip && frame.Fade > 0f)
        {
            previousClip = currentClip;
            previousTime = currentTime;
            fadeDuration = frame.Fade;
            fadeLeft = frame.Fade;
        }

        currentClip = clipIdx;
        currentTime = Math.Clamp(frame.Time, 0f, 1f);

        world.Draw(ArmsLocalId, armsAppearance!, in ArmsTransform, RenderLayer.Viewmodel);
        world.Hang(SwordLocalId, ArmsLocalId, swordMount!.Joint, swordAppearance!, in swordLocalTransform, RenderLayer.Viewmodel);

        LastFrame = frame;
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

    private uint IndexOfClip(string name) => name switch
    {
        SlashRightClip => slashRightIdx,
        SlashLeftClip => slashLeftIdx,
        OverheadClip => overheadIdx,
        GuardClip => guardIdx,
        GuardJoltClip => guardJoltIdx,
        OpenClip => openIdx,
        _ => idleIdx,
    };

    private void EnsureOpened()
    {
        if (armsMesh is not null) return;

        ArmRig rig = CreateRig();
        HeldProblem[] problems = [.. rig.Problems()];
        if (problems.Length > 0)
            throw new InvalidOperationException($"Invalid fp-view-68 ArmRig: {string.Join("; ", problems)}");

        using (ContentReference armsRef = engine.Content.OpenReference(new(rig.Model)))
            armsMesh = engine.Animation.OpenAnimatedMeshFromContent(new(armsRef));

        using (ContentReference packRef = engine.Content.OpenReference(new(SwordClipsContentPath)))
            clipsPack = engine.Animation.OpenAnimationClipPackFromContent(new(packRef));

        swordMount = WeaponMount.Read(engine.Animation.ReadAssetExtras(clipsPack))
            ?? throw new InvalidOperationException($"Clip pack '{SwordClipsContentPath}' is missing asset.extras.firstPerson.weapon mount metadata.");
        swordLocalTransform = new Transform(swordMount.Position, swordMount.Turn, new Vector3(swordMount.Scale));

        AnimationJointInfo[] joints = engine.Animation.ReadJoints(armsMesh).ToArray();
        weaponJointIndex = Array.FindIndex(joints, j => j.Id == swordMount.Joint);
        if (weaponJointIndex < 0)
            throw new InvalidOperationException($"Arms rig '{ArmsContentPath}' is missing weapon mount joint '{swordMount.Joint}'.");

        // Resolve canonical forearm Follow + upper-arm Counter twists present on fp-view-68.
        List<RigTwist> armTwists = [];
        for (int i = 0; i < Ue5HumanoidRig.Twists.Count; i++)
        {
            RigTwist t = Ue5HumanoidRig.Twists[i];
            if (Array.Exists(joints, j => j.Id == t.Joint)) armTwists.Add(t);
        }
        twists = RigTwist.Resolve(joints, armTwists);

        // Associate clips pack (tolerating already-associated shared Engine mesh across scene switches, just like Bodies.cs).
        try
        {
            engine.Animation.AssociateAnimationClipPackByJointNames(new AnimationClipPackAssociationRequest(armsMesh, clipsPack, "ring-sword", "MIT"));
        }
        catch (EngineCallException)
        {
            // Shared animated mesh already has this clip pack associated from an earlier scene.
        }

        AnimationClipInfo[] clips = engine.Animation.ReadClips(armsMesh).ToArray();
        idleIdx = ClipIndex(clips, IdleClip);
        slashRightIdx = ClipIndex(clips, SlashRightClip);
        slashLeftIdx = ClipIndex(clips, SlashLeftClip);
        overheadIdx = ClipIndex(clips, OverheadClip);
        guardIdx = ClipIndex(clips, GuardClip);
        guardJoltIdx = ClipIndex(clips, GuardJoltClip);
        openIdx = ClipIndex(clips, OpenClip);

        armsAppearance = engine.Animation.CreateAnimatedMeshAppearance(new(armsMesh));

        using (ContentReference swordRef = engine.Content.OpenReference(new(SwordContentPath)))
            swordMesh = engine.Animation.OpenAnimatedMeshFromContent(new(swordRef));
        swordAppearance = engine.Animation.CreateAnimatedMeshAppearance(new(swordMesh));
    }

    private static uint ClipIndex(AnimationClipInfo[] clips, string name)
    {
        for (int i = 0; i < clips.Length; i++)
            if (string.Equals(clips[i].Name, name, StringComparison.Ordinal))
                return (uint)i;
        throw new InvalidOperationException($"First-person arms mesh is missing required clip '{name}'.");
    }

    private void Play()
    {
        if (!shownThisFrame || armsMesh is null || currentClip == uint.MaxValue) return;
        shownThisFrame = false;

        plays ??= engine.Animation.CreateInstance(new(armsAppearance!, world.IdOf(ArmsLocalId)));

        int count = 0;
        if (previousClip != uint.MaxValue && fadeLeft > 0f && fadeDuration > 0f)
        {
            fadeLeft = MathF.Max(0f, fadeLeft - lastDt);
            float w = 1f - fadeLeft / fadeDuration;
            if (w < 1f)
            {
                layers[count++] = new AnimationClipLayer(previousClip, previousTime, Normalized: true, Weight: 1f - w, Additive: false, ReferenceTime: 0f, JointWeightsStart: 0, JointWeightsLen: 0);
                layers[count++] = new AnimationClipLayer(currentClip, currentTime, Normalized: true, Weight: w, Additive: false, ReferenceTime: 0f, JointWeightsStart: 0, JointWeightsLen: 0);
            }
            else
            {
                previousClip = uint.MaxValue;
                layers[count++] = new AnimationClipLayer(currentClip, currentTime, Normalized: true, Weight: 1f, Additive: false, ReferenceTime: 0f, JointWeightsStart: 0, JointWeightsLen: 0);
            }
        }
        else
        {
            layers[count++] = new AnimationClipLayer(currentClip, currentTime, Normalized: true, Weight: 1f, Additive: false, ReferenceTime: 0f, JointWeightsStart: 0, JointWeightsLen: 0);
        }

        engine.Animation.SetLayers(new(plays, layers.AsMemory(0, count), default));
        if (!twistsApplied && twists.Length > 0)
        {
            engine.Animation.SetPose(new(plays, ReadOnlyMemory<TwoBoneIk>.Empty, ReadOnlyMemory<JointOverride>.Empty, twists));
            twistsApplied = true;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        world.Published -= Play;
        plays?.Dispose();
        plays = null;
        swordAppearance?.Dispose();
        swordAppearance = null;
        swordMesh?.Dispose();
        swordMesh = null;
        armsAppearance?.Dispose();
        armsAppearance = null;
        clipsPack?.Dispose();
        clipsPack = null;
        armsMesh?.Dispose();
        armsMesh = null;
        swordMount = null;
    }
}
