using Crossroads.Scenes;
using Crossroads.Towns;
using Rusty.Engine.Debugging;

namespace Crossroads.Island;

/// <summary>What can be done to the village of an island, to see what its people do then.</summary>
internal sealed class TownDebugModule(Func<Stage> stage) : IDebugCommandModule
{
    [DebugCommand("town.go", Description = "Set yourself down on the road before the old village, or before the walled one.")]
    public DebugCommandResult Go(bool walled) => InTown(island => island.GoToVillage(walled) ? null : "There is no such village on this island.", "You stand before the village.");

    [DebugCommand("town.village", Description = "Another village on the ground beyond the shelter, by its name, with the same twelve people in it.")]
    public DebugCommandResult Village(string name) => InTown(island => !IslandVillage.Kinds.Contains(name) ? $"There is no '{name}'. There are: {string.Join(", ", IslandVillage.Kinds)}." : island.HaveVillage(name) ? null : "There is no ground for one here.", $"village={name}");

    [DebugCommand("town.walled", Description = "Another walled village on the same ground, by its number, made up anew by the same rules.")]
    public DebugCommandResult Walled(int number) => InTown(island => number is < 1 or > IslandScene.MostWalled ? $"The numbers go from 1 to {IslandScene.MostWalled}."
        : island.HaveWalled(number) ? null : "There is no ground for one here, or no village with that number.", $"walled={number}");

    [DebugCommand("town.burn", Description = "Have a house of the village burn down, by its number, or stand again.")]
    public DebugCommandResult Burn(int house, bool burnt) => InTown(island =>
    {
        if (island.Life.Laid!.Houses.All(one => one.Number != house)) return $"There is no house {house} here.";
        if (island.Life.IsBurnt(house) != burnt) island.Life.Burn(house, burnt);
        return null;
    }, $"house={house} burnt={burnt}");

    [DebugCommand("town.gates", Description = "Shut all gates of the village, or open them.")]
    public DebugCommandResult Gates(bool shut) => InTown(island =>
    {
        if (island.Life.Laid!.WaysIn.Count == 0) return "It has no gates.";
        island.Life.Shut(shut);
        return null;
    }, $"shut={shut}");

    [DebugCommand("town.bodies", Description = "Who of the village has a real body and isn't made of boxes: Nobody, Two or Everybody.")]
    public DebugCommandResult Bodies(string who) => InTown(island =>
    {
        if (!Enum.TryParse(who, true, out Bodied bodied) || !Enum.IsDefined(bodied)) return $"It is one of {string.Join(", ", Enum.GetNames<Bodied>())}.";
        island.Life.Bodied = bodied;
        return null;
    }, $"who={who}");

    [DebugCommand("town.gap", Description = "Open the wall of the village where it is nearest to the player, or mend it.")]
    public DebugCommandResult Gap(bool open) => InTown(island => island.Life.Open(open ? island.PlayerFeet : null) ? null : "It has no wall.", $"open={open}");

    [DebugCommand("town.shot", Description = "A shot at the well of the village, fired by nobody that anyone could name. It hits whoever is nearest to it in the open, who goes down and gets up again some hours later.")]
    public DebugCommandResult Shot() => InTown(island =>
    {
        island.Life.Answers.Shoot();
        return null;
    }, "There is a shot. Look at 'people.inspect' for what each of them does, and why.");

    private DebugCommandResult InTown(Func<IslandScene, string?> does, string done) =>
        (stage().Scene is IslandScene { Life.Laid: not null } island ? does(island) : "There is no village here. They are on the islands, beside the trail and beyond the shelter.") is string why
            ? DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, why) : DebugCommandResult.Success(done);
}
