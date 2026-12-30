using System.Numerics;
using Rusty.Engine;

namespace Crossroads.FieldOfWar;

internal enum SoldierTier : byte { None, Near, Mid, Far }

internal enum RigMode : byte { Pruned22, Full125 }

/// <summary>
/// Pre-admits all soldier meshes (near ~3,100 tris, mid merged ~1,000 tris in 22-joint and 125-joint variants) and
/// shared Motion Studio clip packs once before the battle begins, and manages per-soldier <see cref="AnimationInstance"/>
/// lifecycle including pausing hidden, still, or fallen soldiers so the Engine skips posing them.
/// </summary>
internal sealed class SoldierLooks : IDisposable
{
    internal sealed class SkinnedAsset
    {
        internal required RenderResource Mesh;
        internal required Appearance Look;
        internal required bool HasLoad;
        internal required bool HasAim;
        internal required bool HasFall;
        internal required bool HasStagger;
        internal required bool HasFlinch;
        internal required bool HasReady;
    }

    internal sealed class AnimatedSlot
    {
        internal SoldierTier Tier;
        internal RigMode Rig;
        internal int Variant;
        internal BattleSide Side;
        internal AnimationInstance? Instance;
        internal string Clip = "";
        internal float Rate;
        internal bool Paused;
        internal bool Sampled;
        internal float SampleAt;
    }

    private static readonly string[] BlueNearFiles = ["people/soldier-blue-a.glb", "people/soldier-blue-b.glb"];
    private static readonly string[] RedNearFiles = ["people/soldier-red-a.glb", "people/soldier-red-b.glb"];
    private static readonly string[] BlueMid22Files = ["people/soldier-blue-a-mid.glb", "people/soldier-blue-b-mid.glb"];
    private static readonly string[] RedMid22Files = ["people/soldier-red-a-mid.glb", "people/soldier-red-b-mid.glb"];
    private const string BlueMid125File = "people/soldier-blue-a-mid125.glb";
    private const string RedMid125File = "people/soldier-red-a-mid125.glb";
    private const string MotionsFile = "people/tall-man-motions.glb";
    private const string FightsFile = "people/tall-man-fights.glb";
    private const string LoadFile = "people/soldier-load.glb";

    private readonly IEngineContext engine;
    private readonly RenderResource motionsPack, fightsPack, loadPack;
    private readonly SkinnedAsset[,] near = new SkinnedAsset[2, 2];
    private readonly SkinnedAsset[,] mid22 = new SkinnedAsset[2, 2];
    private readonly SkinnedAsset[] mid125 = new SkinnedAsset[2];
    private readonly List<IDisposable> owned = [];

    internal SoldierLooks(IEngineContext engine)
    {
        this.engine = engine;
        motionsPack = OpenClipPack(MotionsFile);
        fightsPack = OpenClipPack(FightsFile);
        loadPack = OpenClipPack(LoadFile);
        for (int v = 0; v < 2; v++)
        {
            near[(int)BattleSide.Blue, v] = OpenSkinned(BlueNearFiles[v]);
            near[(int)BattleSide.Red, v] = OpenSkinned(RedNearFiles[v]);
            mid22[(int)BattleSide.Blue, v] = OpenSkinned(BlueMid22Files[v]);
            mid22[(int)BattleSide.Red, v] = OpenSkinned(RedMid22Files[v]);
        }
        mid125[(int)BattleSide.Blue] = OpenSkinned(BlueMid125File);
        mid125[(int)BattleSide.Red] = OpenSkinned(RedMid125File);
        HasLoadClip = near[0, 0].HasLoad;
    }

    /// <summary>True when the standalone soldier-load clip pack bound cleanly onto the soldier rigs.</summary>
    internal bool HasLoadClip { get; }
    internal int LiveInstances { get; private set; }
    internal int TotalCreated { get; private set; }
    internal int TotalDisposed { get; private set; }

    internal SkinnedAsset AssetOf(BattleSide side, SoldierTier tier, RigMode rig, int variant)
    {
        int s = (int)side, v = variant & 1;
        if (tier == SoldierTier.Near) return near[s, v];
        return rig == RigMode.Full125 ? mid125[s] : mid22[s, v];
    }

    internal Appearance AppearanceOf(BattleSide side, SoldierTier tier, RigMode rig, int variant) =>
        AssetOf(side, tier, rig, variant).Look;

    /// <summary>Disposes any old animation instance when a soldier changes skinned mesh or drops to static/hidden.</summary>
    internal void ResetSlot(AnimatedSlot slot)
    {
        if (slot.Instance is not null)
        {
            slot.Instance.Dispose();
            LiveInstances--;
            TotalDisposed++;
        }
        slot.Instance = null;
        slot.Tier = SoldierTier.None;
        slot.Clip = "";
        slot.Rate = 0f;
        slot.Paused = false;
        slot.Sampled = false;
    }

    /// <summary>
    /// Updates one skinned soldier's animation after its <see cref="AppearanceFact"/> has been published.
    /// Hidden, still, or settled fallen soldiers are explicitly paused so the Engine skips posing them.
    /// </summary>
    internal void SyncAnimation(
        AnimatedSlot slot,
        ulong objectId,
        BattleSide side,
        SoldierTier tier,
        RigMode rig,
        int variant,
        bool visible,
        string wantedClip,
        float wantedRate,
        bool holdEnd,
        float startPhase,
        bool pauseWhenStill)
    {
        if (tier is not (SoldierTier.Near or SoldierTier.Mid))
        {
            if (slot.Instance is not null) ResetSlot(slot);
            return;
        }

        SkinnedAsset asset = AssetOf(side, tier, rig, variant);
        bool meshChanged = slot.Instance is null || slot.Tier != tier || slot.Rig != rig || slot.Side != side || (tier == SoldierTier.Near || rig == RigMode.Pruned22) && slot.Variant != (variant & 1);
        if (meshChanged)
        {
            ResetSlot(slot);
            if (!visible) return; // Don't even allocate an AnimationInstance until first shown.
            slot.Instance = engine.Animation.CreateInstance(new AnimationInstanceRequest(asset.Look, objectId));
            LiveInstances++;
            TotalCreated++;
            slot.Tier = tier;
            slot.Rig = rig;
            slot.Side = side;
            slot.Variant = variant & 1;
        }

        AnimationInstance inst = slot.Instance!;
        if (!visible)
        {
            if (!slot.Paused)
            {
                engine.Animation.SetPlayback(new AnimationPlaybackRequest(inst, AnimationPlaybackKind.Pause, "", AnimationLoopMode.Repeat, 0f, 1f, false, 0f, false, 0f));
                slot.Paused = true;
            }
            return;
        }

        string clip = ResolveClip(asset, wantedClip);

        // Fallen soldiers hold their final pose with Sample + Pause so they cost zero per-frame posing.
        if (holdEnd)
        {
            if (!slot.Sampled || slot.Clip != clip || MathF.Abs(slot.SampleAt - startPhase) > 0.02f)
            {
                engine.Animation.SetPlayback(new AnimationPlaybackRequest(inst, AnimationPlaybackKind.Sample, clip, AnimationLoopMode.Once, 0f, 1f, false, 0f, false, Math.Clamp(startPhase, 0f, 0.99f)));
                engine.Animation.SetPlayback(new AnimationPlaybackRequest(inst, AnimationPlaybackKind.Pause, "", AnimationLoopMode.Once, 0f, 1f, false, 0f, false, 0f));
                slot.Clip = clip;
                slot.Rate = 0f;
                slot.Sampled = true;
                slot.SampleAt = startPhase;
                slot.Paused = true;
            }
            return;
        }

        if (pauseWhenStill)
        {
            if (!slot.Sampled || slot.Clip != clip)
            {
                engine.Animation.SetPlayback(new AnimationPlaybackRequest(inst, AnimationPlaybackKind.Sample, clip, AnimationLoopMode.Repeat, 0f, 1f, false, 0f, false, startPhase));
                engine.Animation.SetPlayback(new AnimationPlaybackRequest(inst, AnimationPlaybackKind.Pause, "", AnimationLoopMode.Repeat, 0f, 1f, false, 0f, false, 0f));
                slot.Clip = clip;
                slot.Rate = 0f;
                slot.Sampled = true;
                slot.SampleAt = startPhase;
                slot.Paused = true;
            }
            return;
        }

        bool needsStart = slot.Clip != clip || slot.Sampled || MathF.Abs(slot.Rate - wantedRate) > 0.06f;
        if (needsStart)
        {
            bool crossFade = slot.Clip.Length > 0 && !slot.Sampled && slot.Clip != clip;
            engine.Animation.SetPlayback(new AnimationPlaybackRequest(
                inst, AnimationPlaybackKind.Play, clip, AnimationLoopMode.Repeat,
                wantedRate, 1f, slot.Clip != clip, crossFade ? 0.18f : 0f, crossFade, startPhase));
            slot.Clip = clip;
            slot.Rate = wantedRate;
            slot.Sampled = false;
            slot.Paused = false;
        }
        else if (slot.Paused)
        {
            engine.Animation.SetPlayback(new AnimationPlaybackRequest(inst, AnimationPlaybackKind.Resume, "", AnimationLoopMode.Repeat, wantedRate, 1f, false, 0f, false, 0f));
            slot.Paused = false;
        }
    }

    private static string ResolveClip(SkinnedAsset asset, string wanted) => wanted switch
    {
        "Load" => asset.HasLoad ? "Load" : asset.HasReady ? "Ready" : "Standing-Idle",
        "Aim" => asset.HasAim ? "Aim" : "Standing-Idle",
        "Fall" => asset.HasFall ? "Fall" : "Lie",
        "Stagger" => asset.HasStagger ? "Stagger" : "Standing-Idle",
        "Flinch" => asset.HasFlinch ? "Flinch" : "Standing-Idle",
        "Ready" => asset.HasReady ? "Ready" : "Standing-Idle",
        _ => wanted,
    };

    private RenderResource OpenClipPack(string file)
    {
        using ContentReference r = engine.Content.OpenReference(new(file));
        RenderResource pack = engine.Animation.OpenAnimationClipPackFromContent(new(r));
        owned.Add(pack);
        return pack;
    }

    private SkinnedAsset OpenSkinned(string file)
    {
        using ContentReference r = engine.Content.OpenReference(new(file));
        RenderResource mesh = engine.Animation.OpenAnimatedMeshFromContent(new(r));
        owned.Add(mesh);
        engine.Animation.AssociateAnimationClipPackByJointNames(new AnimationClipPackAssociationRequest(mesh, motionsPack, "crossroads/FieldOfWar/make-soldiers.mjs", "MIT"));
        engine.Animation.AssociateAnimationClipPackByJointNames(new AnimationClipPackAssociationRequest(mesh, fightsPack, "crossroads/FieldOfWar/make-soldiers.mjs", "MIT"));
        engine.Animation.AssociateAnimationClipPackByJointNames(new AnimationClipPackAssociationRequest(mesh, loadPack, "crossroads/FieldOfWar/make-soldiers.mjs", "MIT"));
        ReadOnlySpan<AnimationClipInfo> clips = engine.Animation.ReadClips(mesh).Span;
        Appearance look = engine.Animation.CreateAnimatedMeshAppearance(new AnimatedMeshAppearanceRequest(mesh));
        owned.Add(look);
        return new SkinnedAsset
        {
            Mesh = mesh,
            Look = look,
            HasLoad = HasClip(clips, "Load"),
            HasAim = HasClip(clips, "Aim"),
            HasFall = HasClip(clips, "Fall"),
            HasStagger = HasClip(clips, "Stagger"),
            HasFlinch = HasClip(clips, "Flinch"),
            HasReady = HasClip(clips, "Ready"),
        };

        static bool HasClip(ReadOnlySpan<AnimationClipInfo> all, string name)
        {
            for (int i = 0; i < all.Length; i++) if (all[i].Id == name) return true;
            return false;
        }
    }

    public void Dispose()
    {
        for (int i = owned.Count - 1; i >= 0; i--) owned[i].Dispose();
        owned.Clear();
    }
}
