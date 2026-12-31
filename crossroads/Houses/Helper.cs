using System.Numerics;

namespace Crossroads.Houses;

/// <summary>
/// Somebody who comes with water when a house burns, or several who work as one. Who they are, how far they come, and how high and wide their water goes is said here, and
/// <see cref="Neighbours"/> has how they go about it.
/// </summary>
/// <param name="Name">What they are called.</param>
/// <param name="Stands">Where they have their water, and where they wait.</param>
internal sealed record Helper(string Name, Vector3 Stands)
{
    /// <summary>How many of them there are.</summary>
    internal int People { get; init; } = 1;
    /// <summary>Where they come from, if that isn't where they have their water. They go back there when nothing burns any more.</summary>
    internal Vector3? From { get; init; }
    /// <summary>How long it takes until they see a fire by themselves and set out, in seconds. Null for those who come only if somebody tells them.</summary>
    internal double? Sees { get; init; } = 75;
    /// <summary>How long it takes until there is water again, in seconds.</summary>
    internal double Fills { get; init; } = 3;
    /// <summary>How fast they run, and walk with what they carry, in metres a second.</summary>
    internal float Runs { get; init; } = 3;
    internal float Walks { get; init; } = 2.2f;
    /// <summary>How high above the ground their water gets, in metres. The eaves of the houses are at 5, and the ridge at 7.5.</summary>
    internal float High { get; init; } = 4.7f;
    /// <summary>How far about the place where it lands it wets, in metres.</summary>
    internal float Wide { get; init; } = 1.1f;
    /// <summary>Whether they stay where they throw from as long as they reach anything, because the water comes to them.</summary>
    internal bool Stays { get; init; }
    /// <summary>Whether they see to the letter first.</summary>
    internal bool SavesTheLetter { get; init; }

    internal static readonly Helper Smith = new("smith", new(3.1f, 0, 7.4f)), Weaver = new("weaver", new(4.9f, 0, 7.4f)) { Sees = 90, SavesTheLetter = true };
    /// <summary>The two who live across the road, each with a bucket.</summary>
    internal static readonly Helper[] Two = [Smith, Weaver];
    /// <summary>Six with a pump, who come down the road once somebody has told them. The trough by the well feeds it.</summary>
    internal static readonly Helper Firemen = new("firemen", new(1.2f, 0, 8.4f)) { People = 6, From = new(-60, 0, 9), Sees = null, Fills = 4, Walks = 1.6f, High = 9, Stays = true };
}
