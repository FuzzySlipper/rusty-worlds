namespace RustyWorlds.Towns;

/// <summary>
/// What a place is good for, and for whom: sleeping, for a guest. Both words are the game's, and Worlds only looks whether two of them are the same.
/// </summary>
/// <param name="What">What one does there.</param>
/// <param name="Whom">For whom it is, or nothing where that makes no difference.</param>
public readonly record struct GoodFor(string What, string Whom = "")
{
    public override string ToString() => Whom.Length == 0 ? What : $"{What} ({Whom})";
}

/// <summary>For how many a building is good for something: six guests can sleep there.</summary>
public readonly record struct RoomFor(GoodFor For, int Many);

/// <summary>
/// A building as a town knows it from afar, without anything being loaded. Where it stands is in the <see cref="TownPlan"/>.
/// </summary>
/// <param name="Number">
/// Its number in its town. It stays when the building burns down, is rebuilt, grows or gets another name, so that whoever lives there
/// keeps their home. <see cref="OpenAir"/> is taken.
/// </param>
/// <param name="Name">The name to show.</param>
/// <param name="Kind">What it is, in the game's word. Worlds never goes by it.</param>
/// <param name="Rooms">What it is good for, and for how many of each. Those who live there and those who come are counted apart.</param>
public sealed record Building(int Number, string Name, string Kind, IReadOnlyList<RoomFor> Rooms)
{
    /// <summary>The number under which a town has what lies in the open: the bench at the well, or a camp that has no buildings at all.</summary>
    public const int OpenAir = 0;

    /// <summary>For how many it is good for this.</summary>
    public int RoomFor(GoodFor what)
    {
        foreach (RoomFor room in Rooms)
            if (room.For == what) return room.Many;
        return 0;
    }
}
