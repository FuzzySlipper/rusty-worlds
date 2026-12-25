using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using Rusty.Engine;

namespace Crossroads.Island;

/// <summary>
/// How one kind of tree or shrub looks: its own mesh, and the two the Engine makes of it, a lighter one for further off and a plain one
/// that throws its shadow. The meshes and pictures are those of the Engine's own forest example.
/// </summary>
internal sealed class PlantLook : IDisposable
{
    private const string Folder = "plants";
    private const int Vertex = 36;

    /// <param name="Leaves">The picture of its leaves.</param>
    /// <param name="Bark">The picture of its bark. Another with the same name is its relief.</param>
    /// <param name="Relief">Whether its leaves have a relief as well.</param>
    /// <param name="Bend">How far it leans in a full wind, in metres at the top.</param>
    /// <param name="Bow">How high a stem has to be to bow in the wind, in metres, or 0 for one that only leans.</param>
    /// <param name="Flutter">How much its leaves tremble.</param>
    /// <param name="Through">The light that comes through its leaves.</param>
    /// <param name="Cover">How much of its crown keeps the light off.</param>
    private sealed record Kind(PlantKind Of, string Mesh, string Leaves, string Bark, bool Relief, float Bend, float Bow, float Flutter, Vector3 Through, float Cover);

    private static readonly Kind[] Kinds =
    [
        new(PlantKind.Oak, "oak", "oak-leaves", "oak-bark", true, .024f, 15, .05f, new(.75f, .85f, .35f), .32f),
        new(PlantKind.Pine, "pine", "pine-needles", "pine-bark", false, .036f, 20, .03f, new(.3f, .4f, .2f), .44f),
        new(PlantKind.Birch, "birch", "birch-leaves", "birch-bark", false, .07f, 14, .07f, new(.95f, 1, .45f), .23f),
        new(PlantKind.Shrub, "shrub", "shrub-leaves", "oak-bark", false, .03f, 0, .03f, new(.5f, .6f, .35f), .39f),
    ];

    private readonly IEngineContext engine;
    private readonly List<IDisposable> held = [];

    private PlantLook(IEngineContext engine, Kind kind)
    {
        this.engine = engine;
        Of = kind.Of;
        Color white = new(1, 1, 1, 1);
        Material bark = Hold(engine.Graphics.CreateMaterial(new MaterialRequest(white, Picture(kind.Bark, TextureWrap.Repeat, TextureColorSpace.Srgb), .95f, white, Vector3.Zero, 0, false) with
        {
            NormalMap = Picture($"{kind.Bark}-normal", TextureWrap.Repeat, TextureColorSpace.Linear), NormalScale = 1, WindBend = kind.Bend, WindBow = kind.Bow,
        }));
        MaterialRequest leaves = new MaterialRequest(white, Picture(kind.Leaves, TextureWrap.Clamp, TextureColorSpace.Srgb), .75f, white, Vector3.Zero, 0, true, MaterialAlphaMode.Mask, .5f) with
        {
            WindBend = kind.Bend, WindBow = kind.Bow, WindFlutter = kind.Flutter, Foliage = new(true, kind.Through),
        };
        if (kind.Relief) leaves = leaves with { NormalMap = Picture($"{kind.Leaves}-normal", TextureWrap.Clamp, TextureColorSpace.Linear), NormalScale = 1 };
        MeshResource own = Hold(engine.Graphics.CreateMeshResource(Read($"{Folder}/{kind.Mesh}.mesh", bark, Hold(engine.Graphics.CreateMaterial(leaves)))));
        Own = Hold(engine.Graphics.CreateMeshAppearance(own));
        // The leaves are the second of its two parts. The Engine makes these beside the game, and draws them once they are done.
        Lighter = Hold(engine.Graphics.CreateMeshAppearance(Hold(engine.Graphics.CreateFoliageMesh(FoliageMeshRequest.Middle(own, 1) with { Deferred = true }))));
        Shadow = Hold(engine.Graphics.CreateMeshAppearance(Hold(engine.Graphics.CreateFoliageMesh(FoliageMeshRequest.Shadow(own, 1, kind.Cover) with { Deferred = true }))));
        ShadowPaint = Hold(engine.Graphics.CreateMaterial(new MaterialRequest(white, default, 1, white, Vector3.Zero, 0, true) with { WindBend = kind.Bend, WindBow = kind.Bow }));
    }

    internal static PlantLook[] All(IEngineContext engine) => [.. Kinds.Select(kind => new PlantLook(engine, kind))];

    internal PlantKind Of { get; }
    internal Appearance Own { get; }
    internal Appearance Lighter { get; }
    internal Appearance Shadow { get; }
    internal Material ShadowPaint { get; }

    private RenderResource Picture(string name, TextureWrap wrap, TextureColorSpace space) =>
        Hold(engine.Graphics.OpenResource(new RenderResourceRequest($"{Folder}/{name}.png", TextureFilter.Linear, wrap) with { ColorSpace = space }).Handle);

    /// <summary>
    /// A mesh as the Engine's example writes it: how many corners it has, how many indices the bark and the leaves, then the corners with
    /// their place, normal, spot on the picture and how they move in the wind, and last the indices.
    /// </summary>
    private MeshResourceCreateRequest Read(string file, Material bark, Material leaves)
    {
        using ContentReference source = engine.Content.OpenReference(new(file));
        ReadOnlySpan<byte> bytes = engine.Content.ReadBytes(new(source, 0, (uint)engine.Content.ReadReferenceInfo(source).Span[0].ByteLength)).Span;
        int count = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        uint wood = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]), green = BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
        Vector3[] places = new Vector3[count], normals = new Vector3[count];
        Vector2[] spots = new Vector2[count];
        Color[] moves = new Color[count];
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> corner = bytes.Slice(12 + i * Vertex, Vertex);
            ReadOnlySpan<float> numbers = MemoryMarshal.Cast<byte, float>(corner[..32]);
            (places[i], normals[i], spots[i]) = (new(numbers[..3]), new(numbers[3..6]), new(numbers[6..8]));
            moves[i] = new(corner[32] / 255f, corner[33] / 255f, corner[34] / 255f, corner[35] / 255f);
        }
        return new(places, normals, spots, moves, MemoryMarshal.Cast<byte, uint>(bytes[(12 + count * Vertex)..])[..(int)(wood + green)].ToArray(),
            new MeshGroup[] { new(0, 0, wood), new(1, wood, green) }, new MeshMaterialBinding[] { new(0, bark), new(1, leaves) });
    }

    private T Hold<T>(T resource) where T : IDisposable
    {
        held.Add(resource);
        return resource;
    }

    public void Dispose()
    {
        for (int last = held.Count - 1; last >= 0; last--) held[last].Dispose();
    }
}
