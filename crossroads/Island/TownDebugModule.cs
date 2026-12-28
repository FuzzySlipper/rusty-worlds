using Crossroads.Scenes;
using Rusty.Engine.Debugging;

namespace Crossroads.Island;

/// <summary>What can be done to the village of an island, to see what its people do then.</summary>
internal sealed class TownDebugModule(Func<Stage> stage) : IDebugCommandModule
{
    [DebugCommand("town.go", Description = "Set yourself down on the road before the old village, or before the walled one.")]
    public DebugCommandResult Go(bool walled) => InTown(island => island.GoToVillage(walled) ? null : "There is no such village on this island.", "You stand before the village.");

    [DebugCommand("goods.menu", Description = "Have the pack open as a tab of a small menu, or as a window of its own.")]
    public DebugCommandResult Menu(bool on)
    {
        if (stage().Scene is not IslandScene island) return DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "This is for the island.");
        island.PackInMenu = on;
        return DebugCommandResult.Success(on ? "Your pack is a tab of a menu now." : "Your pack is a window of its own.");
    }

    [DebugCommand("land.go", Description = "Set yourself down where the land gives something: bush, deer or chest.")]
    public DebugCommandResult Land(string what) => stage().Scene is IslandScene island && island.GoToLand(what) ? DebugCommandResult.Success($"You stand near the {what}.")
        : DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, "There is no such thing here. There are bush, deer and chest, on islands with a trail.");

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

    [DebugCommand("town.bodies", Description = "Give the people of the village real bodies, or make them of boxes.")]
    public DebugCommandResult Bodies(bool real) => InTown(island =>
    {
        island.Life.Bodied = real;
        return null;
    }, $"real={real}");

    [DebugCommand("town.wagon", Description = "Have the wagon with flour come to the village every morning, or stay away.")]
    public DebugCommandResult Wagon(bool comes) => InTown(island =>
    {
        island.Life.Trade.Bread.NoWagon = !comes;
        return null;
    }, $"comes={comes}");

    [DebugCommand("town.steal", Description = "Have somebody of the village carry off what the player has left with the smith.")]
    public DebugCommandResult Steal() => InTown(island => island.Life.Trade.Promised.Steal(), "It is gone.");

    [DebugCommand("town.gap", Description = "Open the wall of the village where it is nearest to the player, or mend it.")]
    public DebugCommandResult Gap(bool open) => InTown(island => island.Life.Open(open ? island.PlayerFeet : null) ? null : "It has no wall.", $"open={open}");

    [DebugCommand("town.shot", Description = "A shot at the well of the village, fired by nobody that anyone could name. It hits whoever is nearest to it in the open, who goes down and gets up again some hours later.")]
    public DebugCommandResult Shot() => InTown(island =>
    {
        island.Life.Answers.Shoot();
        return null;
    }, "There is a shot. Look at 'people.inspect' for what each of them does, and why.");

    [DebugCommand("town.fire", Description = "The same, fired by the player, who has to be in the village. Whoever sees it can say so.")]
    public DebugCommandResult Fire() => InTown(island =>
    {
        if (!island.Life.IsHere) return "You aren't in the village.";
        island.Life.Answers.Shoot(island.Life.Player);
        return null;
    }, "You fire. Look at 'town.word' for who knows of it, and from whom.");

    [DebugCommand("town.word", Description = "Everybody in the village whom word of the last shot has reached, each below whoever they have it from.")]
    public DebugCommandResult Word()
    {
        string went = "";
        return InTown(island => (went = string.Join('\n', island.Life.Talk.Went())).Length > 0 ? null : "Nobody knows of any shot.", "") is { Succeeded: false } why ? why : DebugCommandResult.Success(went);
    }

    [DebugCommand("town.feels", Description = "What everybody in the village feels about the player, and for what reasons.")]
    public DebugCommandResult Feels()
    {
        string all = "";
        return InTown(island => (all = string.Join('\n', island.Life.Feelings.Tells())).Length > 0 ? null : "Nobody feels anything about you.", "") is { Succeeded: false } why ? why : DebugCommandResult.Success(all);
    }

    [DebugCommand("town.folk", Description = "What is said on the farms about the village, how many there have heard of it, and who of them is somebody by name.")]
    public DebugCommandResult Folk()
    {
        string all = "";
        return InTown(island => (all = string.Join('\n', island.Life.Folk.Tells())).Length > 0 ? null : "Nothing is said on the farms, and nobody has come yet.", "") is { Succeeded: false } why ? why : DebugCommandResult.Success(all);
    }

    [DebugCommand("town.heard", Description = "What the player has been told and has read in the village, and from whom, the latest first.")]
    public DebugCommandResult Heard()
    {
        string all = "";
        return InTown(island => (all = string.Join('\n', island.Life.Asking.Heard())).Length > 0 ? null : "Nobody has told you anything.", "") is { Succeeded: false } why ? why : DebugCommandResult.Success(all);
    }

    [DebugCommand("town.tear", Description = "Tear down the notice that the guard has put up at the well. Whoever has read it knows it all the same.")]
    public DebugCommandResult Tear() => InTown(island =>
    {
        if (!island.Life.Talk.Hangs) return "There is no notice.";
        island.Life.Talk.TearDown();
        return null;
    }, "It is torn down.");

    private DebugCommandResult InTown(Func<IslandScene, string?> does, string done) =>
        (stage().Scene is IslandScene { Life.Laid: not null } island ? does(island) : "There is no village here. They are on the islands, beside the trail and beyond the shelter.") is string why
            ? DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, why) : DebugCommandResult.Success(done);
}
