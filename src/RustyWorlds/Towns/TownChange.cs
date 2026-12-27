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
/// How a building differs. Its number stays. A house that no longer keeps the rain off isn't gone: it is good for something else, such as for two who shoot from its windows.
/// <para>Its outline, its doors and its spots are asked for anew, and nobody else's (<see cref="ITownSource.SiteOf"/>, <see cref="ITownSource.Spots"/>). So it can also bring spots that weren't
/// there: on both sides of a gap in the wall, when it is said of the open air.</para>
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

    internal bool IsMoreThanName => Kind is not null || Rooms is not null || Gone;
    internal bool SaysNothing => Name is null && !IsMoreThanName;
}

/// <summary>Something that lies in a street, such as rubble, or is gone again.</summary>
/// <param name="Name">The game's word for what lies there. Several things may lie in one street.</param>
/// <param name="Street">The street it lies in.</param>
/// <param name="Leaves">The stretch it takes up, and how much room it leaves. Null when it has been cleared away.</param>
public sealed record StreetChange(string Name, string Street, Narrow? Leaves) : TownChange;

/// <summary>How a way in differs, or one that wasn't there before, such as a gap in the wall.
/// <para>A gap stays where it is when only its width is said, or whether it is open. When nothing is said of it, it is gone.</para>
/// </summary>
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
/// <param name="Again">Which of those are to be looked at again (<see cref="Town.LookAgain"/>).</param>
public sealed record FoundLess(int Building, GoodFor For, int? Spots, IReadOnlyList<int> Bad, IReadOnlyList<int> Again);

/// <summary>Somebody who came in addition to those whose day it is, as a save has it.</summary>
/// <param name="Who">Who it is.</param>
/// <param name="Seat">Their place, or null while it isn't known yet, because the plan of the town isn't in.</param>
/// <param name="At">When they asked for one.</param>
/// <param name="Choices">Their list.</param>
/// <param name="Before">Whether they had it already when this part of the day began. Then the others were shared out around them.</param>
public sealed record GuestEntry(ActorId Who, Seat? Seat, double At, IReadOnlyList<Choice> Choices, bool Before);

/// <summary>Where somebody is whose day it is, if that isn't where they would be if everything were shared out from the start now, as a save has it.</summary>
/// <param name="Who">Who it is.</param>
/// <param name="Seat">Their place, or null when they have none.</param>
/// <param name="Asks">Whether they have lost theirs and are still to get another, once the plan of the town is in.</param>
public sealed record PlacedEntry(ActorId Who, Seat? Seat, bool Asks);

/// <summary>All that differs about one town from how it was made, as plain values that a game can save its own way.</summary>
/// <param name="Name">The town.</param>
/// <param name="Since">Which part of the day <see cref="Guests"/> and <see cref="Placed"/> are from, by when it began.</param>
public sealed record TownState(string Name, double? Since)
{
    public IReadOnlyList<BuildingChange> Buildings { get; init; } = [];
    public IReadOnlyList<StreetChange> Streets { get; init; } = [];
    public IReadOnlyList<WayInChange> WaysIn { get; init; } = [];
    public IReadOnlyList<FoundLess> Less { get; init; } = [];
    public IReadOnlyList<GuestEntry> Guests { get; init; } = [];

    /// <summary>Those whose day it is and who have moved since this part of it began, or haven't moved up. Mostly there are none.</summary>
    public IReadOnlyList<PlacedEntry> Placed { get; init; } = [];
}
