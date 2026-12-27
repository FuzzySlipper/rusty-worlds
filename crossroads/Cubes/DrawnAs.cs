namespace Crossroads.Cubes;

/// <summary>The ways in which the simple things of a scene can be drawn. What they are to walk into, to hit and to use is the same in all of them.</summary>
internal enum Way
{
    /// <summary>Each as the plain boxes that are also what is solid.</summary>
    Boxes,

    /// <summary>Models of small cubes: one mesh for every part of a model, shared by all that show it.</summary>
    Meshes,

    /// <summary>The same models, with everything that never moves put together in one scene of voxels. What moves stays a mesh.</summary>
    Voxels,

    /// <summary>The same models as the Engine's cube objects, every part a voxel body.</summary>
    Objects,
}

/// <summary>
/// How things are drawn, chosen on the developer menu to compare one way with another. It belongs to the program and not to a scene, so it stays
/// when a scene is begun again or loaded, and no save has it.
/// </summary>
internal sealed class DrawnAs(Way first)
{
    internal Way Now { get; set; } = first;

    /// <summary>Whether the sun of a scene that can be drawn in small cubes throws shadows, in every way of drawing.</summary>
    internal bool Shadows { get; set; }
}
