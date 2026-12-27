using RustyWorlds.Actors;

namespace RustyWorlds.Towns;

/// <summary>
/// How something in a town differs from how it was made. It takes the place of whatever was said of the same thing before, so one that says
/// nothing has it be as it was made.
/// </summary>
public abstract record TownChange
{
    private protected TownChange() { }
}

/// <summary>
/// How a building differs. Its number stays. A house that no longer keeps the rain off isn't gone: it is good for less, such as for two who shoot from its windows.
/// </summary>
/// <param name="Number">The building, or <see cref="Building.OpenAir"/>.</param>
public sealed record BuildingChange(int Number) : TownChange
{
    /// <summary>Another name over the door.</summary>
    public string? Name { get; init; }

    /// <summary>What it is now.</summary>
    public string? Kind { get; init; }

    /// <summary>What it is good for now, all of it. An empty list is nothing.</summary>
    public IReadOnlyList<RoomFor>? Rooms { get; init; }

    /// <summary>Nothing stands there any more. If something is built there again, it has the same number.</summary>
    public bool Gone { get; init; }

    internal bool SaysNothing => Name is null && Kind is null && Rooms is null && !Gone;
}

/// <summary>How a street differs.</summary>
/// <param name="Name">The street.</param>
/// <param name="Width">How wide the way along it is now, 0 for none, or null for as it was made.</param>
public sealed record StreetChange(string Name, float? Width) : TownChange;

/// <summary>How a way in differs, or one that wasn't there before, such as a gap in the wall.</summary>
/// <param name="Name">The way in.</param>
public sealed record WayInChange(string Name) : TownChange
{
    public bool? Open { get; init; }

    /// <summary>How wide it is now, in metres.</summary>
    public float? Width { get; init; }

    /// <summary>For one that wasn't there: where it is, facing into the town. It has to have a <see cref="Width"/> then.</summary>
    public Spot? At { get; init; }

    /// <summary>How high it is, for one that wasn't there. Null is endless.</summary>
    public float? Height { get; init; }

    internal bool SaysNothing => Open is null && Width is null && At is null && Height is null;
}

/// <summary>
/// The town's source answers otherwise from now on: a block was swapped, or a house has grown a floor. What was said of its buildings before still holds.
/// The game keeps what it built, so this is in no save.
/// </summary>
/// <param name="Buildings">Which buildings aren't as they were, or null for all of them.</param>
public sealed record MadeAnew(IReadOnlyList<int>? Buildings = null) : TownChange;

/// <summary>Where less room was found up close than was known from afar, as a save has it.</summary>
/// <param name="Building">Which building, or the open air.</param>
/// <param name="For">What it is good for.</param>
/// <param name="Spots">How many spots there turned out to be for it, or null when nobody has looked.</param>
/// <param name="Bad">Which of them nobody can stand at, counted from 0 in their order.</param>
public sealed record FoundLess(int Building, GoodFor For, int? Spots, IReadOnlyList<int> Bad);

/// <summary>Somebody who came in addition to those whose day it is, as a save has it, with what else was on their list.</summary>
public sealed record GuestEntry(ActorId Who, Seat Seat, double Since, IReadOnlyList<Choice> Choices);

/// <summary>All that differs about one town from how it was made, as plain values that a game can save its own way.</summary>
/// <param name="Name">The town.</param>
/// <param name="Since">When the places were last shared out, or null if they never were.</param>
public sealed record TownState(string Name, double? Since)
{
    public IReadOnlyList<BuildingChange> Buildings { get; init; } = [];
    public IReadOnlyList<StreetChange> Streets { get; init; } = [];
    public IReadOnlyList<WayInChange> WaysIn { get; init; } = [];
    public IReadOnlyList<FoundLess> Less { get; init; } = [];
    public IReadOnlyList<GuestEntry> Guests { get; init; } = [];

    /// <summary>Places that were given up since they were last shared out. They are free for whoever asks, and nobody else moves up.</summary>
    public IReadOnlyList<Seat> GivenUp { get; init; } = [];
}
