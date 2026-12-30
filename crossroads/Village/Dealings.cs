using RustyWorlds.Time;

namespace Crossroads.Village;

/// <summary>What the player has going with others, as plain values: a room, a journey, and what came of them. What others want of them is in <see cref="Hours.Quests"/>.</summary>
internal sealed record Dealings
{
    /// <summary>The way to the town, in kilometres.</summary>
    internal const double ToTown = 16;

    /// <summary>Until when the room at the inn is paid for.</summary>
    public double? RoomUntil { get; init; }

    /// <summary>How far the player has come on the way to the town and back, while they are on it, and whether they have been there.</summary>
    public Level? Road { get; init; }
    public bool BeenInTown { get; init; }

    /// <summary>What the player has got out of it all: good nights, lessons and journeys.</summary>
    public int Nights { get; init; }
    public int Lessons { get; init; }
    public int Journeys { get; init; }
}
