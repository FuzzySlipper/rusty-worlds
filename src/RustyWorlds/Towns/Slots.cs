using System.Numerics;
using RustyWorlds.Actors;

namespace RustyWorlds.Towns;

/// <summary>For how many a building is good for one thing, and which of its spots nobody can stand at.</summary>
/// <param name="For">What it is good for.</param>
/// <param name="Many">For how many, by what was said and by what was found.</param>
/// <param name="Spots">How many spots there are to choose from. Whoever named more than they said has some to spare for those that nobody can stand at.</param>
/// <param name="Bad">Those that nobody can stand at.</param>
internal readonly record struct Room(GoodFor For, int Many, int Spots, IReadOnlyCollection<int> Bad)
{
    internal bool IsThere(int index) => index >= 0 && index < Spots && !Bad.Contains(index);
}

/// <summary>The places for one thing in one building, and who has which.</summary>
internal sealed class Slots
{
    private Room room;

    // Nothing below this is free.
    private int from;

    internal Slots(Changed building, in Room room) => (Building, IsElsewhere, this.room) = (building.Building!, building.IsElsewhere, room);
    private Slots(Slots like) => (Building, IsElsewhere, room, Located) = (like.Building, like.IsElsewhere, like.room, like.Located);

    internal Building Building { get; private set; }
    internal GoodFor For => room.For;

    /// <summary>Whether it may stand elsewhere than in the plan, as far as what has happened up to now goes.</summary>
    internal bool IsElsewhere { get; private set; }

    /// <summary>Where it is, or null when it stands nowhere, and by which layout of the town (<see cref="Town.Layout"/>). Anything else means that nobody has asked yet.</summary>
    internal (int Layout, Vector3? Middle) Located { get; set; }

    /// <summary>Who is where. Some may be one too many, or where there is nothing any more, until the change that did it has been dealt with.</summary>
    internal Dictionary<int, ActorId> Who { get; } = [];

    internal int Free => room.Many - Who.Count;
    internal int Many => room.Many;
    internal bool IsThere(int index) => room.IsThere(index);
    internal Slots Empty() => new(this);
    internal Seat SeatOf(int index) => new(Building.Number, For, index);

    internal void Becomes(Changed building, in Room now) => (Building, IsElsewhere, room, from, Located) = (building.Building!, building.IsElsewhere, now, 0, default);

    internal bool Take(ActorId who, int index) => Free > 0 && IsThere(index) && Who.TryAdd(index, who);

    /// <summary>The first that is free. There has to be one.</summary>
    internal Seat TakeFirst(ActorId who)
    {
        while (!IsThere(from) || Who.ContainsKey(from)) from++;
        Who.Add(from, who);
        return SeatOf(from++);
    }

    internal void Leave(int index)
    {
        if (Who.Remove(index)) from = Math.Min(from, index);
    }
}

/// <summary>What was found up close of one building's spots for one thing.</summary>
internal sealed class Less
{
    /// <summary>How many there are, or null when nobody has looked.</summary>
    internal int? Spots { get; set; }

    /// <summary>Which of them nobody can stand at.</summary>
    internal SortedSet<int> Bad { get; init; } = [];

    /// <summary>
    /// Whether the spots count that are more than was said, because one of the others was bad. It stays so when that is good again, or whoever has got one would have to move for nothing.
    /// </summary>
    internal bool HasSpare { get; set; }

    /// <summary>Which of those are to be looked at again.</summary>
    internal HashSet<int> Again { get; init; } = [];

    internal int Many(int said) => Spots is int spots ? Math.Min(said, spots - Bad.Count) : said;

    /// <summary>
    /// How many of the spots are taken into account. Whoever named more than they said has some to spare for those that nobody can stand at, and only for those: a save has nothing of
    /// a house where all has been well.
    /// </summary>
    internal int Within(int said) => Spots is not int spots ? said : HasSpare ? spots : Math.Min(said, spots);
}
