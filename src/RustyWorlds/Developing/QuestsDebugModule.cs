using Rusty.Engine.Debugging;
using RustyWorlds.Questing;
using RustyWorlds.Time;

namespace RustyWorlds.Developing;

/// <summary>Asks what quests wait for and has it come about, for a developer or a tool. It says what is so, and not what the player knows of it.</summary>
/// <param name="quests">Those of the game that is going on, or null where there are none.</param>
/// <param name="clock">The clock they go by.</param>
/// <param name="when">How the game says a time.</param>
/// <param name="meddling">Where it is noted that this game isn't as it was played.</param>
public sealed class QuestsDebugModule(Func<Quests?> quests, Func<Clock> clock, Func<double, string> when, Meddling meddling) : IDebugCommandModule
{
    [DebugCommand("quests.list", Description = "Every quest there has been: what it waits for, or how it ended.")]
    public DebugCommandResult List() => Ask(all => DebugCommandResult.Success(all.All.Count == 0 ? "None has been taken." : string.Join('\n', all.All.Select(Brief))));

    [DebugCommand("quests.why", Description = "Where one quest stands: what it waits for and since when, what it would take, its limits, and what has come about. Give its name or a part of it.")]
    public DebugCommandResult Why(string name) => Ask(all => One(all, name, quest => DebugCommandResult.Success(string.Join('\n', Quests.Why(quest, when)))));

    [DebugCommand("quests.make", Description = "Have something come about that a quest waits for, or one of its limits be past now. Give the quest's name or a part of it, and what is to come, as quests.why has it.")]
    public DebugCommandResult Make(string name, string step) => Ask(all => One(all, name, quest =>
    {
        if (all.Make(quest.Name, step, clock().Now) is string why) return Refused(why);
        // What follows from it, in this quest and in others.
        clock().Look();
        return DebugCommandResult.Success($"{Brief(quest)}.{meddling.Did("quests.make")}");
    }));

    private static string Brief(Quest quest) => quest.Fault is string fault ? $"{quest.Name}: broken, {fault}" : quest.End is string end ? $"{quest.Name}: {end}"
        : $"{quest.Name}: waits for {string.Join(", ", quest.Waits.Concat(quest.Limits))}";

    private static DebugCommandResult One(Quests all, string name, Func<Quest, DebugCommandResult> does)
    {
        if (all.Of(name) is Quest its) return does(its);
        Quest[] found = [.. all.All.Where(quest => quest.Name.Contains(name, StringComparison.OrdinalIgnoreCase))];
        return found.Length == 1 ? does(found[0]) : Refused(found.Length == 0 ? $"There is no quest with '{name}' in its name. quests.list names them all." : $"That may be any of these: {string.Join("; ", found.Select(static quest => quest.Name))}.");
    }

    private DebugCommandResult Ask(Func<Quests, DebugCommandResult> ask) => quests() is Quests all ? ask(all) : Refused("There are no quests here.");
    private static DebugCommandResult Refused(string why) => DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, why);
}
