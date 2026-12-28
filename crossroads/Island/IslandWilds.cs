using System.Numerics;
using Crossroads.Trade;

namespace Crossroads.Island;

/// <summary>Where on an island berries grow, deer graze and a chest stands. It follows from the land, so it is the same each time.</summary>
internal static class IslandWilds
{
    private const int Bushes = 3;

    /// <summary>How far off the middle of the trail a bush stands, how far the deer graze from it, how far from any village, and how far from the shelter, in metres.</summary>
    private const float Beside = 3.4f, Off = 55, Clear = 90, Shelter = 11;

    /// <summary>How deep an animal wades, how steep it climbs, and how much room it needs.</summary>
    private const double Wades = .25, Steepest = .7;
    private const float Room = .5f;

    /// <summary>All of it, or null on an island without a trail.</summary>
    internal static CountryPlaces? Of(IslandLand land)
    {
        if (land.Trail is not IslandTrail trail) return null;
        Vector3[] villages = [.. ((Vector3?[])[land.Village?.Middle, land.Walls?.Ground.Middle]).OfType<Vector3>()];
        Vector2[] line = trail.Points;
        List<Vector3> bushes = [];
        // One in each third of the way, on whichever side there is room.
        for (int i = 0; i < Bushes; i++)
            for (int step = line.Length * (3 * i + 1) / (3 * Bushes); step < line.Length * (i + 1) / Bushes && bushes.Count == i; step++)
                foreach (float side in (float[])[1, -1])
                    if (Aside(step, side * Beside) is Vector3 at && land.Trail.Road.Crossings.All(over => Flat(at, new((float)over.From.X, 0, (float)over.From.Z)) > 8))
                    {
                        bushes.Add(at);
                        break;
                    }
        // The first open spot from the middle of the way on with room for all of them, and one wherever there is room where there is none.
        return (Pasture(open: true) ?? Pasture(open: false)) is Vector3 pasture ? new($"island {land.Seed}", bushes, pasture, trail.Chest, Stands) : null;

        Vector3? Pasture(bool open)
        {
            for (int far = 0; far < line.Length; far++)
            {
                int step = line.Length / 2 + (far % 2 == 0 ? far / 2 : -(far + 1) / 2);
                foreach (float side in (float[])[1, -1])
                    if (Aside(step, side * Off) is Vector3 at && villages.All(middle => Flat(at, middle) > Clear) && Around(at, 7).All(spot => Stands(spot) is not null)
                        && (!open || land.Country(at.X, at.Z) is "on grassland" or "in scrubland" or "on cold steppe" or "on the tundra")) return at;
            }
            return null;
        }

        Vector3? Aside(int step, float off)
        {
            if (step <= 0 || step >= line.Length - 1) return null;
            Vector2 along = Vector2.Normalize(line[step + 1] - line[step - 1]), at = line[step] + new Vector2(-along.Y, along.X) * off;
            return Stands(new(at.X, 0, at.Y));
        }

        Vector3? Stands(Vector3 at)
        {
            foreach (Vector3 middle in villages) if (Flat(at, middle) < Clear / 2) return null;
            if (Flat(at, trail.Door) < Shelter) return null;
            (double height, double level) = land.Stands(at.X, at.Z);
            if (level - height > Wades || land.At(at.X, at.Z).Slope > Steepest) return null;
            Vector3 feet = at with { Y = (float)height };
            return land.Plants.InTheWay(feet, Room) ? null : feet;
        }
    }

    private static IEnumerable<Vector3> Around(Vector3 middle, float far)
    {
        for (int i = 0; i < 8; i++)
            foreach (float off in (float[])[far / 2, far]) yield return middle + new Vector3(MathF.Sin(i * MathF.Tau / 8), 0, MathF.Cos(i * MathF.Tau / 8)) * off;
    }

    private static float Flat(Vector3 one, Vector3 other) => Vector2.Distance(new(one.X, one.Z), new(other.X, other.Z));
}
