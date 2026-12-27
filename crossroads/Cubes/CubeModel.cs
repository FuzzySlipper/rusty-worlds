using System.Numerics;
using Rusty.Engine;

namespace Crossroads.Cubes;

/// <summary>A part of a model that is turned about its hinge, such as a lid or a head, by so many radians from how it was drawn.</summary>
internal readonly record struct Turn(string Part, float By);

/// <summary>A model that stands somewhere for good: which, where the middle of its foot is, and how often it is turned by a quarter, as a clock's hand goes.</summary>
internal readonly record struct Fixture(string Model, Vector3 Foot, int Quarters = 0);

/// <summary>
/// A model of small cubes from the game's files (<c>content/models</c>), which the build packs from those of the Voxel Lab. It faces north (-Z),
/// and its origin is the middle of its foot.
/// </summary>
internal sealed class CubeModel : IDisposable
{
    private readonly IEngineContext engine;
    private readonly VoxelBodyModelPart[] parts;
    private readonly uint[]?[] cells;

    internal CubeModel(IEngineContext engine, string name, Surfaces surfaces)
    {
        this.engine = engine;
        Handle = engine.VoxelBodies.OpenModel(new($"models/{name}.cubeobject"));
        // What the Engine reads out is there only until the next call.
        uint[] slots = Array.ConvertAll(engine.VoxelBodies.ReadModel(Handle).Surfaces.ToArray(), surface => surfaces.SlotOf(surface.Name));
        engine.VoxelBodies.SetModelSlots(new(Handle, slots));
        VoxelBodyModelResult read = engine.VoxelBodies.ReadModel(Handle);
        (CellSize, parts) = ((float)read.CellSize, read.Parts.ToArray());
        cells = new uint[]?[parts.Length];
    }

    internal VoxelBodyModel Handle { get; }

    /// <summary>Metres across one of its cubes.</summary>
    internal float CellSize { get; }

    internal ReadOnlySpan<VoxelBodyModelPart> Parts => parts;

    /// <summary>The material of every cube in a part's box, 0 for none, first east, then up, then south. The Engine tells it only of a body, so one is made for it.</summary>
    internal uint[] Cells(int part)
    {
        if (cells[part] is uint[] known) return known;
        using VoxelBody body = engine.VoxelBodies.Place(new(Handle, (uint)part, new(Vector3.Zero, Quaternion.Identity, Vector3.One), false));
        return cells[part] = Array.ConvertAll(engine.VoxelBodies.ReadCells(body).ToArray(), cell => cell.MaterialSlot);
    }

    /// <summary>Where the first corner of a part's box is, and how the part is turned, when the model stands there.</summary>
    internal Transform PoseOf(int part, Vector3 foot, float yaw, ReadOnlySpan<Turn> turned)
    {
        ref readonly VoxelBodyModelPart of = ref parts[part];
        Quaternion faces = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw);
        Vector3 corner = of.Corner;
        foreach (Turn turn in turned)
        {
            if (turn.Part != of.Name) continue;
            Quaternion swung = Quaternion.CreateFromAxisAngle(of.HingeAxis, turn.By);
            corner = of.HingePivot + Vector3.Transform(corner - of.HingePivot, swung);
            return new(foot + Vector3.Transform(corner, faces), faces * swung, Vector3.One);
        }
        return new(foot + Vector3.Transform(corner, faces), faces, Vector3.One);
    }

    public void Dispose() => Handle.Dispose();
}
