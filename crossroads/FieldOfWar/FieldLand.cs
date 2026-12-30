using System.Numerics;
using Rusty.Engine;

namespace Crossroads.FieldOfWar;

/// <summary>
/// Rolling open battlefield (1,120 × 1,120 m) for trial 1 (#13236):
/// gently undulating ground between the two front lines (z = +42 blue, z = -43 red),
/// a flat pocket on the west flank (x = -58, z = 0) for the 40-man melee,
/// camps on slight rises behind each side (z = +230 blue, z = -240 red),
/// and a 24 m hill crest ~400 m off at (160, -366) for the 12-pounder gun and crew.
/// </summary>
internal static class FieldLand
{
    internal const float HalfSize = 560f;
    internal const int GridCells = 112; // 10 m per cell across 1,120 m -> 25,088 triangles, 1 draw call, exact collision
    internal const float CellSize = (HalfSize * 2f) / GridCells;

    internal static readonly Vector2 BlueLine = new(0f, 42f);
    internal static readonly Vector2 RedLine = new(0f, -43f);
    // Melee pocket sits right between the west upwind firing companies and the east main lines so smoke rolls right across it.
    internal static readonly Vector2 MeleeCentre = new(-14f, 6f);
    internal static readonly Vector2 GunHill = new(160f, -366f); // 399.4 m from origin
    internal static readonly Vector2 BlueCamp = new(10f, 232f);
    internal static readonly Vector2 RedCamp = new(-10f, -242f);

    /// <summary>Analytic height of the rolling terrain at (x, z), matching the triangulated mesh closely everywhere.</summary>
    internal static float Height(float x, float z)
    {
        // Gentle meadow roll in the central valley.
        float roll = 0.65f * MathF.Sin(x * 0.017f + 0.4f) * MathF.Cos(z * 0.019f)
            + 0.45f * MathF.Sin((x + z) * 0.011f);

        // Gun hill ~400 m to the NNE: rises smoothly to +24 m so the 12-pounder & crew stand cleanly on the skyline.
        float dxGun = x - GunHill.X, dzGun = z - GunHill.Y;
        float dGun2 = dxGun * dxGun + dzGun * dzGun;
        float gunHill = 24f * MathF.Exp(-dGun2 / (115f * 115f));

        // Gentle camp slopes behind each side (~6 m) so rows of reserves read clearly from the front line.
        float blueRise = 5.5f * Smooth((z - 165f) / 110f);
        float redRise = 6.0f * Smooth((-z - 170f) / 115f);

        // Lookout knoll on the southwest flank (+28 m) so the overview vantage stands on real high ground.
        float dxOv = x - (-145f), dzOv = z - 145f;
        float overviewHill = 28f * MathF.Exp(-(dxOv * dxOv + dzOv * dzOv) / (85f * 85f));

        // Low rolling flanks at the far east/west borders.
        float flank = 14f * Smooth((MathF.Abs(x) - 290f) / 210f);

        // Keep the central melee & line zone gentle.
        float flatMask = Smooth((MathF.Sqrt((x - MeleeCentre.X) * (x - MeleeCentre.X) + z * z) - 22f) / 35f);
        return roll * (0.25f + 0.75f * flatMask) + gunHill + overviewHill + blueRise + redRise + flank;
    }

    /// <summary>Height sampled on the exact triangulated terrain mesh so feet never float or sink on slopes.</summary>
    internal static float MeshHeight(float x, float z)
    {
        float gx = Math.Clamp((x + HalfSize) / CellSize, 0f, GridCells - 0.0001f);
        float gz = Math.Clamp((z + HalfSize) / CellSize, 0f, GridCells - 0.0001f);
        int i = (int)gx, j = (int)gz;
        float u = gx - i, v = gz - j;
        float x0 = -HalfSize + i * CellSize, z0 = -HalfSize + j * CellSize;
        float h00 = Height(x0, z0);
        float h10 = Height(x0 + CellSize, z0);
        float h01 = Height(x0, z0 + CellSize);
        float h11 = Height(x0 + CellSize, z0 + CellSize);
        // Same diagonal split as BuildTerrainMesh: (00,01,11) and (00,11,10).
        return u >= v
            ? h00 + u * (h10 - h00) + v * (h11 - h10)
            : h00 + v * (h01 - h00) + u * (h11 - h01);
    }

    internal static Vector3 Point(float x, float z, float above = 0f) => new(x, MeshHeight(x, z) + above, z);

    /// <summary>Deterministic hash in [0, 1) for reproducible soldier stagger, sizing, and timing.</summary>
    internal static float Unit(int a, int b, int salt = 0)
    {
        ulong mixed = unchecked(((ulong)(uint)a * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)b * 0xC2B2AE3D27D4EB4FUL) ^ ((ulong)(uint)salt * 0x165667B19E3779F9UL));
        mixed = unchecked((mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL);
        mixed = unchecked((mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL);
        return (float)(((mixed ^ (mixed >> 31)) >> 11) * (1.0 / (1UL << 53)));
    }

    /// <summary>Builds a single rolling terrain mesh with four grass/earth material groups (instant load and collision).</summary>
    internal static (MeshResource Mesh, Appearance Look, Material[] Materials) CreateTerrain(IEngineContext engine)
    {
        const int vertsPerSide = GridCells + 1;
        Vector3[] positions = new Vector3[vertsPerSide * vertsPerSide];
        Vector3[] normals = new Vector3[vertsPerSide * vertsPerSide];
        Vector2[] uvs = new Vector2[vertsPerSide * vertsPerSide];

        for (int j = 0; j < vertsPerSide; j++)
        {
            float z = -HalfSize + j * CellSize;
            for (int i = 0; i < vertsPerSide; i++)
            {
                float x = -HalfSize + i * CellSize;
                int idx = j * vertsPerSide + i;
                positions[idx] = new Vector3(x, Height(x, z), z);
                uvs[idx] = new Vector2(i / (float)GridCells, j / (float)GridCells);
            }
        }

        for (int j = 0; j < vertsPerSide; j++)
        {
            int jm = Math.Max(0, j - 1), jp = Math.Min(GridCells, j + 1);
            for (int i = 0; i < vertsPerSide; i++)
            {
                int im = Math.Max(0, i - 1), ip = Math.Min(GridCells, i + 1);
                float hx = positions[j * vertsPerSide + ip].Y - positions[j * vertsPerSide + im].Y;
                float hz = positions[jp * vertsPerSide + i].Y - positions[jm * vertsPerSide + i].Y;
                float dx = (ip - im) * CellSize;
                float dz = (jp - jm) * CellSize;
                normals[j * vertsPerSide + i] = Vector3.Normalize(new Vector3(-hx / dx, 1f, -hz / dz));
            }
        }

        List<uint>[] buckets = [[], [], [], []];
        for (int j = 0; j < GridCells; j++)
        {
            float cz = -HalfSize + (j + 0.5f) * CellSize;
            for (int i = 0; i < GridCells; i++)
            {
                float cx = -HalfSize + (i + 0.5f) * CellSize;
                int mat = MaterialAt(cx, cz);
                uint v00 = (uint)(j * vertsPerSide + i);
                uint v10 = v00 + 1;
                uint v01 = v00 + (uint)vertsPerSide;
                uint v11 = v01 + 1;
                List<uint> b = buckets[mat];
                b.Add(v00); b.Add(v01); b.Add(v11);
                b.Add(v00); b.Add(v11); b.Add(v10);
            }
        }

        List<uint> indices = new(GridCells * GridCells * 6);
        List<MeshGroup> groups = [];
        for (int m = 0; m < buckets.Length; m++)
        {
            if (buckets[m].Count == 0) continue;
            groups.Add(new MeshGroup((uint)m, (uint)indices.Count, (uint)buckets[m].Count));
            indices.AddRange(buckets[m]);
        }

        Material Make(float r, float g, float b) => engine.Graphics.CreateMaterial(
            new MaterialRequest(new Color(r, g, b, 1), default, 0.94f, new Color(1, 1, 1, 1), Vector3.Zero, 0, false));
        Material[] mats =
        [
            Make(0.21f, 0.31f, 0.11f), // 0: lush meadow grass
            Make(0.29f, 0.34f, 0.14f), // 1: dry sun grass
            Make(0.30f, 0.23f, 0.15f), // 2: worn earth along lines, melee, gun hill, camps
            Make(0.25f, 0.32f, 0.15f), // 3: hillside grass
        ];
        MeshMaterialBinding[] bindings = [.. Enumerable.Range(0, mats.Length).Select(m => new MeshMaterialBinding((uint)m, mats[m]))];
        MeshResource mesh = engine.Graphics.CreateMeshResource(new MeshResourceCreateRequest(
            positions, normals, uvs, indices.ToArray(), groups.ToArray(), bindings));
        Appearance look = engine.Graphics.CreateMeshAppearance(mesh);
        return (mesh, look, mats);
    }

    private static int MaterialAt(float x, float z)
    {
        float meleeD2 = (x - MeleeCentre.X) * (x - MeleeCentre.X) + (z - MeleeCentre.Y) * (z - MeleeCentre.Y);
        float gunD2 = (x - GunHill.X) * (x - GunHill.X) + (z - GunHill.Y) * (z - GunHill.Y);
        bool onLine = MathF.Abs(x) < 115f && (MathF.Abs(z - BlueLine.Y) < 9f || MathF.Abs(z - RedLine.Y) < 9f);
        bool onCamp = MathF.Abs(x) < 62f && (MathF.Abs(z - BlueCamp.Y) < 22f || MathF.Abs(z - RedCamp.Y) < 22f);
        if (meleeD2 < 20f * 20f || gunD2 < 18f * 18f || onLine || onCamp) return 2;
        if (Height(x, z) > 8f) return 3;
        return MathF.Sin(x * 0.025f) * MathF.Cos(z * 0.023f) > 0.15f ? 1 : 0;
    }

    private static float Smooth(float share)
    {
        share = Math.Clamp(share, 0f, 1f);
        return share * share * (3f - 2f * share);
    }

    /// <summary>Named vantage places so Patch and the benchmark script can jump cleanly to every test view.</summary>
    internal readonly record struct Vantage(string Name, Vector3 Feet, Vector3 LookAt, string Description);

    internal static readonly Vantage[] Vantages =
    [
        new("front", Point(26f, 52f), Point(26f, -38f, 3.2f), "Behind the blue front line looking across the 85 m killing zone toward the red line and 400 m gun hill."),
        new("line", Point(20f, BlueLine.Y + 0.85f), Point(32f, -43f, 2.2f), "Right inside the blue firing line, shoulder-to-shoulder among leveled muskets looking into the smoke."),
        new("melee", Point(MeleeCentre.X + 0.15f, MeleeCentre.Y + 3.85f), Point(MeleeCentre.X + 3.5f, MeleeCentre.Y - 40f, 2.6f), "Inside the shoulder-to-shoulder 40-man melee pocket between firing companies, with the 400 m gun hill beyond."),
        new("smoke", Point(2f, 24f), Point(16f, -43f, 2.2f), "Down in the heavy powder smoke between the two firing lines."),
        new("hill", Point(GunHill.X - 13f, GunHill.Y + 6f), Point(GunHill.X + 4f, GunHill.Y - 2f, 1.5f), "Upwind beside the 12-pounder and its 5 crewmen on the 400 m hill, clear of the muzzle plume."),
        new("camp", Point(BlueCamp.X - 24f, BlueCamp.Y - 26f), Point(BlueCamp.X + 10f, BlueCamp.Y + 8f, 1.8f), "At the blue camp beside the rows of reserves and tents."),
        new("overview", Point(-142f, 142f), Point(15f, -35f, 2f), "High lookout knoll (+28 m) taking in both lines, the melee, the camps and the 400 m gun hill at once."),
    ];
}
