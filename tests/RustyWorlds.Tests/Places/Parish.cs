using System.Numerics;
using RustyWorlds.Actors;
using RustyWorlds.Places;

namespace RustyWorlds.Tests.Places;

/// <summary>
/// The places the tests go by: a village in a land of squares, a house that is joined to it, a cellar apart beneath the house,
/// and a cave that begins outside the village and runs under it.
/// </summary>
internal sealed class Parish
{
    internal const string Land = "land", Village = "village", House = "house", Cellar = "cellar", Cave = "cave";
    internal const int Side = 64;

    internal static readonly Question<bool> Roof = new("a roof", false);
    internal static readonly Question<float> Dark = new("how dark it is", 0);
    internal static readonly Question<string?> Law = new("whose law holds", null);
    internal static readonly Question<bool> Camp = new("whether you may camp", true);

    /// <param name="squares">Whether the land is divided into squares.</param>
    /// <param name="joined">Whether the house is joined to the village, or apart behind its door.</param>
    /// <param name="village">Where the village lies in the land.</param>
    internal Parish(bool squares = true, bool joined = true, Vector3 village = default)
    {
        Place land = Atlas.Outermost(Land, squares ? Side : 0).Says(Law, "the king");
        Place street = Atlas.Joined(Village, land, new Bounds(new(0, -1, 0), new(40, 20, 40)), village).Says(Law, "the reeve").Says(Camp, false);
        Bounds rooms = new(new(0, -.5f, 0), new(8, 3, 6));
        Place house = joined ? Atlas.Joined(House, street, rooms, new(10, 0, 10)) : Atlas.Apart(House, street, new(10, 0, 10));
        house.Says(Roof, true).Varies(Dark, (at, outside) => at.Feet.Z > 3 ? .8f : outside);
        Atlas.Apart(Cellar, house, new(2, 0, 2)).Says(Dark, 1);
        // Down from the west at a slope of one in two, and then level under the village.
        Bounds cave = Bounds.Of((new(-20, -9, 18), new(0, 2, 22)), (new(0, -9, 18), new(30, -5, 22)));
        Atlas.Joined(Cave, land, cave, village, comesFirst: 1).Says(Roof, true).Says(Law, null).Varies(Dark, (at, outside) => float.Lerp(outside, 1, Math.Clamp(-at.Feet.Y / 6, 0, 1)));
    }

    internal Atlas Atlas { get; } = new();

    internal Place At(string place, float x, float y, float z) => Atlas.At(new Spot(place, new(x, y, z)));
}
