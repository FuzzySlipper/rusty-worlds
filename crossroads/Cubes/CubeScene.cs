using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Rusty.Engine;
using RustyWorlds.Developing;

namespace Crossroads.Cubes;

/// <summary>
/// The models of small cubes that a scene has for its things, drawn in the way that is chosen just now (<see cref="DrawnAs"/>), or not at all while
/// that is boxes. It only draws: the scene's boxes go on saying what is solid.
/// </summary>
/// <param name="engine">The Engine.</param>
/// <param name="chosen">The way that is chosen, which can change at any time.</param>
/// <param name="still">What stands for good, in place of the boxes that say so (<see cref="Scenes.Box.HasModel"/>).</param>
/// <param name="others">The models of whatever the scene draws anew each time.</param>
internal sealed class CubeScene(IEngineContext engine, DrawnAs chosen, Fixture[] still, string[] others) : IDisposable
{
    private readonly Dictionary<string, CubeModel> models = [];
    private Surfaces? surfaces;
    private CubeWay? drawing;
    private Way way;
    private double took;

    internal DrawnAs Chosen => chosen;

    /// <summary>Whether small cubes are drawn now. When another way has been chosen since, that is made first.</summary>
    internal bool IsOn
    {
        get
        {
            if (way != chosen.Now) Become(chosen.Now);
            return drawing is not null;
        }
    }

    /// <summary>Shows a model this time only, with its parts turned so. False while boxes are drawn.</summary>
    internal bool Show(string model, Vector3 foot, float yaw = 0, params ReadOnlySpan<Turn> turned)
    {
        if (!IsOn) return false;
        drawing!.Show(models[model], foot, yaw, turned);
        return true;
    }

    internal void Publish(List<AppearanceFact> into)
    {
        if (IsOn) drawing!.Publish(into);
    }

    private void Become(Way next)
    {
        long began = Stopwatch.GetTimestamp();
        LetGo();
        way = next;
        if (next == Way.Boxes) return;
        surfaces = new(engine);
        foreach (string name in still.Select(one => one.Model).Concat(others).Distinct()) models.Add(name, new CubeModel(engine, name, surfaces));
        IEnumerable<(CubeModel, Fixture)> stands = still.Select(one => (models[one.Model], one));
        IEnumerable<CubeModel> rest = others.Select(name => models[name]);
        drawing = next switch
        {
            Way.Meshes => new MeshWay(engine, surfaces, stands, rest),
            Way.Voxels => new VoxelWay(engine, surfaces, stands, rest),
            _ => new ObjectWay(engine, surfaces, stands),
        };
        took = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
    }

    private void LetGo()
    {
        drawing?.Dispose();
        foreach (CubeModel model in models.Values) model.Dispose();
        models.Clear();
        surfaces?.Dispose();
        (drawing, surfaces) = (null, null);
    }

    public void Dispose() => LetGo();

    /// <summary>The page on which one way is chosen after the other.</summary>
    internal DeveloperPage Page => new("cubes", "Small cubes", page =>
    {
        page.Says("How the things here are drawn. The boxes stay what is solid in every way, and nothing starts again.");
        page.Choice("Drawn as", NameOf(chosen.Now), [.. Enum.GetValues<Way>().Select(one => (NameOf(one), $"cubes.draw {CubesDebugModule.WordOf(one)}"))]);
        page.Switch("The sun throws shadows", chosen.Shadows, "cubes.shadows true", "cubes.shadows false", "The boxes as well as the small cubes.");
        page.Says(InWords);
    });

    internal string InWords => !IsOn ? "Boxes are drawn." : string.Create(CultureInfo.InvariantCulture, $"{models.Count} models are drawn, and {still.Length} pieces stand for good. They were made in {took:0} ms.");

    private static string NameOf(Way way) => way switch
    {
        Way.Boxes => "Boxes",
        Way.Meshes => "Small cubes, as shared meshes",
        Way.Voxels => "Small cubes, as a voxel scene",
        _ => "Small cubes, as cube objects",
    };
}
