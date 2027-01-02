using Crossroads.Scenes;
using Rusty.Engine.Debugging;

namespace Crossroads.Island;

/// <summary>Debug commands for the procedural island, its trail, and Mount &amp; Blade-style overland travel.</summary>
internal sealed class IslandDebugModule(Func<Stage> stage) : IDebugCommandModule
{
    [DebugCommand("island.trail", Description = "Make the island anew with its trail, bridge and shelter, or without them. Everybody stays where they are.")]
    public DebugCommandResult Trail(bool there) => stage().Scene is not IslandScene island ? DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "There is no trail here. It is on the island.")
        : island.HaveTrail(there) ? DebugCommandResult.Success($"trail={there}") : DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "You are still on your way to an island.");

    [DebugCommand("travel.open", Description = "Open or close Mount & Blade-style overland travel on the island.")]
    public DebugCommandResult OpenTravel(bool open)
    {
        if (stage().Scene is not IslandScene island || island.Travel is not { } tr)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Overland travel is available on the island scene.");
        if (open) tr.Open();
        else tr.Close(stepIntoWorld: true);
        return DebugCommandResult.Success($"open={tr.IsOpen}");
    }

    [DebugCommand("travel.to", Description = "Plot and begin marching toward a named landmark or party (outlook, bridge, shelter, village, walled-village, lake, coast, outer-ridge, caravan, patrol, bandits).")]
    public DebugCommandResult TravelTo(string id)
    {
        if (stage().Scene is not IslandScene island || island.Travel is not { } tr)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Overland travel is available on the island scene.");
        if (!tr.IsOpen) tr.Open();
        return tr.TravelToId(id)
            ? DebugCommandResult.Success($"target={id} status={tr.StatusMessage}")
            : DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, tr.StatusMessage);
    }

    [DebugCommand("travel.speed", Description = "Set overland travel speed scale (0, 1, 2, 4).")]
    public DebugCommandResult TravelSpeed(double scale)
    {
        if (stage().Scene is not IslandScene island || island.Travel is not { } tr)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Overland travel is available on the island scene.");
        tr.Handle(new("speed", Value: scale));
        return DebugCommandResult.Success($"speed={tr.TimeScale}");
    }

    [DebugCommand("travel.pace", Description = "Set overland travel pace (careful, normal, forced).")]
    public DebugCommandResult TravelPace(string pace)
    {
        if (stage().Scene is not IslandScene island || island.Travel is not { } tr)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Overland travel is available on the island scene.");
        tr.Handle(new("pace", Id: pace));
        return DebugCommandResult.Success($"pace={tr.PaceId}");
    }

    [DebugCommand("travel.camp", Description = "Pitch camp on the island to advance 4 hours and restore stamina/vitality.")]
    public DebugCommandResult TravelCamp()
    {
        if (stage().Scene is not IslandScene island || island.Travel is not { } tr)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Overland travel is available on the island scene.");
        return tr.Camp()
            ? DebugCommandResult.Success(tr.StatusMessage)
            : DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, tr.StatusMessage);
    }

    [DebugCommand("travel.meet", Description = "Open the encounter modal for a living island party (caravan, patrol, bandits).")]
    public DebugCommandResult TravelMeet(string partyId)
    {
        if (stage().Scene is not IslandScene island || island.Travel is not { } tr)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "Overland travel is available on the island scene.");
        if (!tr.IsOpen) tr.Open();
        if (tr.Parties.Find(partyId) is not IslandParty party)
            return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, $"No party named '{partyId}'.");
        tr.OpenEncounterForParty(party, forced: partyId == IslandParties.BanditsId);
        return DebugCommandResult.Success($"encounter={party.Name}");
    }
}
