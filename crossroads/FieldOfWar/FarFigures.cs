using System.Numerics;
using Rusty.Engine;

namespace Crossroads.FieldOfWar;

internal enum BattleSide : byte { Blue, Red }

internal enum SoldierPose : byte { Stand, StrideLeft, StrideRight, Aim, Load, Fall }

/// <summary>
/// Compact static unskinned meshes built once at scene creation:
/// - Far-row static soldiers (~160–220 tris per pose, no skeleton, swapped via Appearance),
/// - The 12-pounder field gun on the 400 m hill,
/// - Company flag banners (blue & red),
/// - Camp tents & campfires.
/// </summary>
internal sealed class FarFigures : IDisposable
{
    private enum Paint : uint { BlueCoat, RedCoat, Buff, White, Black, Skin, Wood, Steel, Bronze, Canvas, Gold, Fire, Gunmetal }

    private readonly IEngineContext engine;
    private readonly List<IDisposable> owned = [];
    private readonly Dictionary<Paint, Material> materials = [];
    private readonly Appearance[,] soldiers = new Appearance[2, 6];

    internal FarFigures(IEngineContext engine)
    {
        this.engine = engine;
        Material Make(float r, float g, float b, float rough = 0.88f, float metal = 0f, float glow = 0f)
        {
            Material m = engine.Graphics.CreateMaterial(
                new MaterialRequest(new Color(r, g, b, 1), default, rough, new Color(1, 1, 1, 1), new Vector3(1, 0.45f, 0.12f), glow, false) with { Metalness = metal });
            owned.Add(m);
            return m;
        }

        materials[Paint.BlueCoat] = Make(0.035f, 0.085f, 0.22f, 0.88f);
        materials[Paint.RedCoat] = Make(0.32f, 0.032f, 0.028f, 0.88f);
        materials[Paint.Buff] = Make(0.56f, 0.50f, 0.40f, 0.90f);
        materials[Paint.White] = Make(0.70f, 0.68f, 0.62f, 0.90f);
        materials[Paint.Black] = Make(0.025f, 0.024f, 0.026f, 0.65f);
        materials[Paint.Skin] = Make(0.45f, 0.25f, 0.16f, 0.78f);
        materials[Paint.Wood] = Make(0.14f, 0.075f, 0.035f, 0.82f);
        materials[Paint.Steel] = Make(0.48f, 0.50f, 0.52f, 0.38f, metal: 0.9f);
        materials[Paint.Bronze] = Make(0.52f, 0.34f, 0.12f, 0.40f, metal: 0.85f);
        materials[Paint.Canvas] = Make(0.68f, 0.63f, 0.52f, 0.94f);
        materials[Paint.Gold] = Make(0.72f, 0.54f, 0.14f, 0.42f, metal: 0.8f);
        materials[Paint.Fire] = Make(0.95f, 0.45f, 0.12f, 0.9f, glow: 6f);
        materials[Paint.Gunmetal] = Make(0.16f, 0.13f, 0.11f, 0.58f, metal: 0.35f);

        foreach (BattleSide side in Enum.GetValues<BattleSide>())
            foreach (SoldierPose pose in Enum.GetValues<SoldierPose>())
                soldiers[(int)side, (int)pose] = BuildAppearance(BuildSoldier(side == BattleSide.Blue ? Paint.BlueCoat : Paint.RedCoat, pose));

        MusketNear = BuildAppearance(BuildMusketNear(), recordMusket: false);
        MusketMid = BuildAppearance(BuildMusketMid(), recordMusket: true);
        Sword = BuildAppearance(BuildSword());
        Rammer = BuildAppearance(BuildRammer());
        Cannon = BuildAppearance(BuildCannon());
        BlueFlag = BuildAppearance(BuildFlag(Paint.BlueCoat, heldOriginY: 0f));
        RedFlag = BuildAppearance(BuildFlag(Paint.RedCoat, heldOriginY: 0f));
        HeldBlueFlag = BuildAppearance(BuildFlag(Paint.BlueCoat, heldOriginY: 1.08f));
        HeldRedFlag = BuildAppearance(BuildFlag(Paint.RedCoat, heldOriginY: 1.08f));
        Tent = BuildAppearance(BuildTent());
        Campfire = BuildAppearance(BuildCampfire());
    }

    internal Appearance Soldier(BattleSide side, SoldierPose pose) => soldiers[(int)side, (int)pose];
    internal Appearance MusketNear { get; }
    internal Appearance MusketMid { get; }
    internal Appearance Sword { get; }
    internal Appearance Rammer { get; }
    internal Appearance Cannon { get; }
    internal Appearance BlueFlag { get; }
    internal Appearance RedFlag { get; }
    internal Appearance HeldBlueFlag { get; }
    internal Appearance HeldRedFlag { get; }
    internal Appearance Tent { get; }
    internal Appearance Campfire { get; }

    /// <summary>Exact triangle count of a far static soldier pose mesh (for reporting in trial measurements).</summary>
    internal int FarSoldierTriangles { get; private set; }
    /// <summary>Exact triangle count of the 1-part mid-tier musket mesh.</summary>
    internal int MidMusketTriangles { get; private set; }

    private Appearance BuildAppearance(Builder b, bool recordMusket = false)
    {
        MeshResourceCreateRequest req = b.ToRequest(materials);
        if (FarSoldierTriangles == 0) FarSoldierTriangles = req.Indices.Length / 3;
        if (recordMusket) MidMusketTriangles = req.Indices.Length / 3;
        MeshResource mesh = engine.Graphics.CreateMeshResource(req);
        Appearance look = engine.Graphics.CreateMeshAppearance(mesh);
        owned.Add(mesh);
        owned.Add(look);
        return look;
    }

    /// <summary>
    /// Low-poly unskinned soldier (~180–216 triangles, facing +Z like the parahuman GLBs so the same rotation convention applies).
    /// </summary>
    private static Builder BuildSoldier(Paint coat, SoldierPose pose)
    {
        Builder b = new();
        if (pose == SoldierPose.Fall)
        {
            // Lying flat on the ground along Z, unmistakably readable as a fallen coat from any angle.
            b.Box(coat, new(0, 0.14f, 0.05f), new(0.42f, 0.22f, 0.68f));
            b.Box(Paint.Buff, new(-0.10f, 0.10f, -0.52f), new(0.16f, 0.16f, 0.56f));
            b.Box(Paint.Buff, new(0.10f, 0.10f, -0.52f), new(0.16f, 0.16f, 0.56f));
            b.Box(Paint.Black, new(-0.10f, 0.09f, -0.86f), new(0.14f, 0.14f, 0.20f));
            b.Box(Paint.Black, new(0.10f, 0.09f, -0.86f), new(0.14f, 0.14f, 0.20f));
            b.Box(Paint.Skin, new(0, 0.14f, 0.52f), new(0.20f, 0.20f, 0.22f));
            b.Box(Paint.Black, new(0.06f, 0.14f, 0.68f), new(0.22f, 0.22f, 0.16f));
            b.Box(Paint.Wood, new(0.28f, 0.07f, 0.15f), new(0.06f, 0.06f, 1.25f));
            return b;
        }

        bool strides = pose is SoldierPose.StrideLeft or SoldierPose.StrideRight;
        float strideSign = pose == SoldierPose.StrideLeft ? 1f : -1f;
        float leftZ = strides ? 0.20f * strideSign : pose == SoldierPose.Aim ? 0.14f : 0.02f;
        float rightZ = strides ? -0.20f * strideSign : pose == SoldierPose.Aim ? -0.14f : -0.02f;

        // Boots & breeches (2 legs)
        b.Box(Paint.Black, new(-0.10f, 0.20f, leftZ), new(0.13f, 0.40f, 0.18f));
        b.Box(Paint.Black, new(0.10f, 0.20f, rightZ), new(0.13f, 0.40f, 0.18f));
        b.Box(Paint.Buff, new(-0.10f, 0.62f, leftZ * 0.5f), new(0.15f, 0.46f, 0.17f));
        b.Box(Paint.Buff, new(0.10f, 0.62f, rightZ * 0.5f), new(0.15f, 0.46f, 0.17f));

        // Coat torso + cross-belt
        b.Box(coat, new(0, 1.12f, 0), new(0.42f, 0.64f, 0.25f));
        b.Box(Paint.White, new(0, 1.10f, 0.132f), new(0.16f, 0.44f, 0.02f));
        b.Box(Paint.White, new(0, 0.88f, 0), new(0.44f, 0.06f, 0.27f));

        // Head + shako hat with brass band
        b.Box(Paint.Skin, new(0, 1.56f, 0), new(0.20f, 0.23f, 0.21f));
        b.Box(Paint.Black, new(0, 1.77f, 0), new(0.22f, 0.21f, 0.23f));
        b.Box(Paint.Gold, new(0, 1.69f, 0.118f), new(0.12f, 0.06f, 0.02f));

        // Arms & musket by pose (+Z forward)
        switch (pose)
        {
            case SoldierPose.Aim:
                b.Box(coat, new(-0.22f, 1.32f, 0.20f), new(0.12f, 0.13f, 0.48f));
                b.Box(coat, new(0.20f, 1.32f, 0.14f), new(0.12f, 0.13f, 0.36f));
                b.Box(Paint.Wood, new(0.08f, 1.39f, 0.45f), new(0.06f, 0.07f, 1.05f));
                b.Box(Paint.Steel, new(0.08f, 1.42f, 0.82f), new(0.04f, 0.04f, 0.78f));
                break;
            case SoldierPose.Load:
                b.Box(coat, new(-0.24f, 1.18f, 0.14f), new(0.12f, 0.32f, 0.16f));
                b.Box(coat, new(0.24f, 1.32f, 0.18f), new(0.12f, 0.36f, 0.16f));
                b.Box(Paint.Wood, new(-0.16f, 0.88f, 0.26f), new(0.06f, 1.20f, 0.06f));
                b.Box(Paint.Steel, new(-0.16f, 1.42f, 0.26f), new(0.04f, 0.56f, 0.04f));
                break;
            default:
                b.Box(coat, new(-0.26f, 1.08f, -leftZ * 0.5f), new(0.12f, 0.48f, 0.13f));
                b.Box(coat, new(0.26f, 1.08f, -rightZ * 0.5f), new(0.12f, 0.48f, 0.13f));
                b.Box(Paint.Wood, new(0.28f, 1.18f, 0.06f), new(0.05f, 1.28f, 0.06f));
                b.Box(Paint.Steel, new(0.28f, 1.84f, 0.06f), new(0.035f, 0.48f, 0.035f));
                break;
        }
        return b;
    }

    /// <summary>Flintlock musket with socket bayonet for Near soldiers (60 tris: walnut stock, steel barrel, bayonet; grip at origin, muzzle +Y, top of barrel +Z).</summary>
    private static Builder BuildMusketNear()
    {
        Builder b = new();
        // Buttstock angled slightly down (-Z) behind the wrist (-Y), fore-stock extending toward muzzle (+Y)
        b.Box(Paint.Wood, new(0, -0.22f, -0.045f), new(0.046f, 0.34f, 0.105f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.16f));
        b.Box(Paint.Wood, new(0, 0.36f, -0.005f), new(0.042f, 0.96f, 0.056f));
        // Brass/steel lockplate + long dark iron barrel + triangular steel bayonet out front
        b.Box(Paint.Gold, new(0.022f, 0.02f, 0.008f), new(0.018f, 0.12f, 0.036f));
        b.Box(Paint.Steel, new(0, 0.50f, 0.026f), new(0.032f, 1.16f, 0.032f));
        b.Box(Paint.Steel, new(-0.022f, 1.24f, 0.012f), new(0.018f, 0.44f, 0.026f));
        return b;
    }

    /// <summary>Single-part, single-material musket + bayonet for Mid soldiers (36 tris, 1 draw call; grip at origin, muzzle +Y, top of barrel +Z).</summary>
    private static Builder BuildMusketMid()
    {
        Builder b = new();
        b.Box(Paint.Gunmetal, new(0, -0.20f, -0.035f), new(0.048f, 0.34f, 0.10f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.14f));
        b.Box(Paint.Gunmetal, new(0, 0.46f, 0.012f), new(0.040f, 1.16f, 0.052f));
        b.Box(Paint.Gunmetal, new(-0.016f, 1.22f, 0.012f), new(0.020f, 0.42f, 0.026f));
        return b;
    }

    /// <summary>Officer's steel sabre (48 tris, hilt gripped at origin, blade +Y, edge +Z).</summary>
    private static Builder BuildSword()
    {
        Builder b = new();
        // Brass grip & pommel extending slightly below the fist (-Y)
        b.Box(Paint.Gold, new(0, -0.04f, 0), new(0.034f, 0.15f, 0.040f));
        // Brass crossguard & knuckle-bow protecting the fingers (+Z)
        b.Box(Paint.Gold, new(0, 0.05f, 0.015f), new(0.11f, 0.026f, 0.055f));
        b.Box(Paint.Gold, new(0, -0.02f, 0.052f), new(0.020f, 0.14f, 0.016f));
        // Steel sabre blade along +Y with edge along +Z
        b.Box(Paint.Steel, new(0, 0.50f, 0.008f), new(0.016f, 0.88f, 0.036f));
        return b;
    }

    /// <summary>Artillery sponge &amp; rammer pole for the 12-pounder gun crew (36 tris, gripped at origin, sponge head +Y, rammer head -Y).</summary>
    private static Builder BuildRammer()
    {
        Builder b = new();
        b.Box(Paint.Wood, new(0, 0.25f, 0), new(0.040f, 2.05f, 0.040f));
        b.Box(Paint.Canvas, new(0, 1.32f, 0), new(0.13f, 0.26f, 0.13f));
        b.Box(Paint.Bronze, new(0, -0.80f, 0), new(0.11f, 0.14f, 0.11f));
        return b;
    }

    /// <summary>A 12-pounder bronze field gun on a wooden trail carriage with two wheels, muzzle pointing +Z.</summary>
    private static Builder BuildCannon()
    {
        Builder b = new();
        // Bronze barrel pointing +Z
        b.Box(Paint.Bronze, new(0, 1.06f, 0.30f), new(0.28f, 0.28f, 2.25f));
        b.Box(Paint.Bronze, new(0, 1.06f, 1.38f), new(0.32f, 0.32f, 0.18f));
        b.Box(Paint.Black, new(0, 1.06f, 1.48f), new(0.15f, 0.15f, 0.06f));
        // Axle & cheeks & trail
        b.Box(Paint.Wood, new(0, 0.68f, 0), new(1.65f, 0.16f, 0.18f));
        b.Box(Paint.Wood, new(-0.22f, 0.85f, -0.10f), new(0.10f, 0.34f, 1.15f));
        b.Box(Paint.Wood, new(0.22f, 0.85f, -0.10f), new(0.10f, 0.34f, 1.15f));
        Quaternion trailTilt = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.32f);
        b.Box(Paint.Wood, new(-0.18f, 0.48f, -1.42f), new(0.10f, 0.22f, 2.05f), trailTilt);
        b.Box(Paint.Wood, new(0.18f, 0.48f, -1.42f), new(0.10f, 0.22f, 2.05f), trailTilt);
        b.Box(Paint.Wood, new(0, 0.16f, -2.35f), new(0.46f, 0.14f, 0.36f));
        // Two octagonal wheels
        foreach (float side in (ReadOnlySpan<float>)[-0.82f, 0.82f])
        {
            for (int s = 0; s < 8; s++)
            {
                float a = s * MathF.PI / 4f;
                Vector3 c = new(side, 0.68f + MathF.Cos(a) * 0.64f, MathF.Sin(a) * 0.64f);
                b.Box(Paint.Wood, c, new(0.08f, 0.10f, 0.54f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, a));
                if (s < 4)
                    b.Box(Paint.Wood, new(side, 0.68f, 0), new(0.05f, 1.24f, 0.06f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, a));
            }
            b.Box(Paint.Black, new(side, 0.68f, 0), new(0.18f, 0.20f, 0.20f));
        }
        return b;
    }

    private static Builder BuildFlag(Paint coat, float heldOriginY)
    {
        Builder b = new();
        b.Box(Paint.Wood, new(0, 1.90f - heldOriginY, 0), new(0.055f, 3.80f, 0.055f));
        b.Box(Paint.Gold, new(0, 3.86f - heldOriginY, 0), new(0.10f, 0.18f, 0.10f));
        b.Box(coat, new(0.76f, 3.22f - heldOriginY, 0), new(1.48f, 0.96f, 0.04f));
        b.Box(Paint.Gold, new(0.76f, 3.22f - heldOriginY, 0), new(1.52f, 0.16f, 0.05f));
        b.Box(Paint.Gold, new(0.76f, 3.22f - heldOriginY, 0), new(0.16f, 1.00f, 0.05f));
        return b;
    }

    private static Builder BuildTent()
    {
        Builder b = new();
        Quaternion left = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.56f);
        Quaternion right = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -0.56f);
        b.Box(Paint.Canvas, new(-0.92f, 1.15f, 0), new(0.10f, 2.75f, 4.2f), left);
        b.Box(Paint.Canvas, new(0.92f, 1.15f, 0), new(0.10f, 2.75f, 4.2f), right);
        b.Box(Paint.Canvas, new(0, 1.05f, -2.05f), new(2.9f, 2.1f, 0.10f));
        b.Box(Paint.Wood, new(0, 1.25f, 2.10f), new(0.09f, 2.50f, 0.09f));
        b.Box(Paint.Wood, new(0, 1.25f, -2.10f), new(0.09f, 2.50f, 0.09f));
        return b;
    }

    private static Builder BuildCampfire()
    {
        Builder b = new();
        b.Box(Paint.Wood, new(0, 0.10f, 0), new(0.95f, 0.14f, 0.18f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.5f));
        b.Box(Paint.Wood, new(0, 0.10f, 0), new(0.95f, 0.14f, 0.18f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, -0.6f));
        b.Box(Paint.Fire, new(0, 0.24f, 0), new(0.46f, 0.34f, 0.46f));
        return b;
    }

    public void Dispose()
    {
        for (int i = owned.Count - 1; i >= 0; i--) owned[i].Dispose();
        owned.Clear();
    }

    private sealed class Builder
    {
        private readonly List<Vector3> positions = [], normals = [];
        private readonly SortedDictionary<Paint, List<uint>> indices = [];

        internal void Box(Paint paint, Vector3 centre, Vector3 size, Quaternion turn = default)
        {
            if (turn == default) turn = Quaternion.Identity;
            if (!indices.TryGetValue(paint, out List<uint>? faces)) indices[paint] = faces = [];
            foreach (Vector3 axis in (ReadOnlySpan<Vector3>)[Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ])
            foreach (float way in (ReadOnlySpan<float>)[-1f, 1f])
            {
                Vector3 normal = axis * way;
                Vector3 up = axis == Vector3.UnitY ? Vector3.UnitZ : Vector3.UnitY;
                Vector3 right = Vector3.Cross(up, normal);
                uint first = (uint)positions.Count;
                Vector3 n = Vector3.Transform(normal, turn);
                positions.Add(centre + Vector3.Transform((normal - right - up) * size * 0.5f, turn));
                positions.Add(centre + Vector3.Transform((normal + right - up) * size * 0.5f, turn));
                positions.Add(centre + Vector3.Transform((normal + right + up) * size * 0.5f, turn));
                positions.Add(centre + Vector3.Transform((normal - right + up) * size * 0.5f, turn));
                normals.Add(n); normals.Add(n); normals.Add(n); normals.Add(n);
                faces.Add(first); faces.Add(first + 1); faces.Add(first + 2);
                faces.Add(first); faces.Add(first + 2); faces.Add(first + 3);
            }
        }

        internal MeshResourceCreateRequest ToRequest(IReadOnlyDictionary<Paint, Material> mats)
        {
            List<uint> all = [];
            List<MeshGroup> groups = [];
            List<MeshMaterialBinding> bindings = [];
            foreach ((Paint paint, List<uint> faces) in indices)
            {
                groups.Add(new((uint)paint, (uint)all.Count, (uint)faces.Count));
                all.AddRange(faces);
                bindings.Add(new((uint)paint, mats[paint]));
            }
            return new(positions.ToArray(), normals.ToArray(), new Vector2[positions.Count], all.ToArray(), groups.ToArray(), bindings.ToArray());
        }
    }
}
