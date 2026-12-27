using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Rusty.Engine;

namespace Crossroads.Cubes;

/// <summary>
/// What small cubes are made of: the surfaces of <c>models/surfaces.json</c>, which the Voxel Lab edits, as materials of the Engine. A cube has
/// a tone of its own from the shader, and the small cuts near the eye come from the file's reliefs.
/// </summary>
internal sealed class Surfaces : IDisposable
{
    /// <summary>How dark the corners between cubes are.</summary>
    internal const float CornerShade = .54f;

    private static readonly Color White = new(1, 1, 1, 1);
    private readonly Stack<IDisposable> owned = [];
    private readonly Dictionary<string, uint> slots = [];

    internal Surfaces(IEngineContext engine)
    {
        using Stream from = typeof(Surfaces).Assembly.GetManifestResourceStream("surfaces.json") ?? throw new InvalidOperationException("There are no surfaces.");
        using JsonDocument file = JsonDocument.Parse(from);
        JsonElement set = file.RootElement[0], reliefs = set.GetProperty("reliefs");
        RenderResource shader = Own(engine.Graphics.OpenResource(new RenderResourceRequest("shaders/cubes.wgsl")).Handle);
        List<VoxelSceneMaterialBinding> bindings = [];
        foreach (JsonProperty surface in set.GetProperty("surfaces").EnumerateObject())
        {
            uint slot = (uint)bindings.Count + 1;
            JsonElement look = surface.Value, tones = look.GetProperty("tones");
            float glows = look.TryGetProperty("glow", out JsonElement glow) ? Number(look, "glow_strength", 1) : 0;
            Vector3 color = Linear(look, "color", "#ffffff");
            Material material = Own(engine.Graphics.CreateMaterial(new MaterialRequest(new Color(color.X, color.Y, color.Z, 1), default, Number(look, "roughness", .9f), White,
                glows > 0 ? Linear(glow.GetString()!) : default, glows, false) with
            {
                Metalness = Number(look, "metalness", 0),
                Shader = new MaterialShader(shader,
                    new(Number(tones, "cube", 0), Number(tones, "patch", 0), Number(tones, "stretch", 0), slot * 131),
                    new(Linear(tones, "dark", "#a8b4cc"), 0),
                    new(Linear(tones, "light", "#fff2d4"), 0),
                    new(Linear(tones, "grime", "#1c1712"), Number(tones, "grime_amount", .55f))) with
                {
                    Parameter4 = new(Linear(tones, "odd", "#000000"), Number(tones, "odd_share", 0)),
                    Parameter5 = new(tones.GetProperty("patch_size")[0].GetSingle(), tones.GetProperty("patch_size")[1].GetSingle(), Number(tones, "stretch_size", 40), Number(tones, "odd_clump", 1)),
                    Parameter6 = new(-.55f, 0, 0, Number(tones, "grain", .08f)),
                },
            }));
            if (look.TryGetProperty("relief", out JsonElement named))
            {
                JsonElement relief = reliefs.GetProperty(named.GetString()!);
                engine.Graphics.SetCubeRelief(new CubeReliefRequest(material, string.Join('\n', relief.GetProperty("picture").EnumerateArray().Select(row => row.GetString())),
                    (uint)Number(relief, "border", 0), Number(relief, "wear", 0)));
            }
            slots.Add(surface.Name, slot);
            bindings.Add(new(slot, material));
        }
        Bindings = [.. bindings];
    }

    internal VoxelSceneMaterialBinding[] Bindings { get; }

    internal uint SlotOf(string surface) => slots.TryGetValue(surface, out uint slot) ? slot : throw new InvalidOperationException($"No surface is called {surface}: see models/surfaces.json.");

    public void Dispose()
    {
        while (owned.TryPop(out IDisposable? one)) one.Dispose();
    }

    private T Own<T>(T one) where T : IDisposable
    {
        owned.Push(one);
        return one;
    }

    private static float Number(JsonElement of, string name, float otherwise) => of.TryGetProperty(name, out JsonElement value) ? value.GetSingle() : otherwise;
    private static Vector3 Linear(JsonElement of, string name, string otherwise) => Linear(of.TryGetProperty(name, out JsonElement value) ? value.GetString()! : otherwise);

    /// <summary>A colour as "#rrggbb" in the linear light that the Engine works in.</summary>
    private static Vector3 Linear(string color)
    {
        uint rgb = uint.Parse(color.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new(One(rgb >> 16), One(rgb >> 8), One(rgb));

        static float One(uint of)
        {
            float value = (of & 0xFF) / 255f;
            return value <= .04045f ? value / 12.92f : MathF.Pow((value + .055f) / 1.055f, 2.4f);
        }
    }
}
