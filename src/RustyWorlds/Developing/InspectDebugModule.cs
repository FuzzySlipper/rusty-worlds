using System.Text.Json.Nodes;
using Rusty.Engine.Debugging;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;

namespace RustyWorlds.Developing;

/// <summary>Asks about anybody, for a developer or a tool.</summary>
/// <param name="inspector">Who answers where the player is now, or null where there is nobody to ask about.</param>
/// <param name="minds">Whose decisions can be followed there, if any.</param>
public sealed class InspectDebugModule(Func<Inspector?> inspector, Func<Minds?> minds) : IDebugCommandModule
{
    [DebugCommand("people.list", Description = "Everybody there is: those here with the nearest first, then those away.")]
    public DebugCommandResult List() => Ask(one => DebugCommandResult.Success(string.Join('\n', one.Everybody.Select(who => Brief(one.Of(who))))));

    [DebugCommand("people.inspect", Description = "Everything about one of them, near or far: where, what they are doing and why, whom they are after, what they know and what comes next. Give a name, a number, nearest or ahead.")]
    public DebugCommandResult Inspect(string who) => Ask(one => one.Find(who) is ActorId found ? DebugCommandResult.Success(one.Of(found).ToString()) : Nobody(who));

    [DebugCommand("people.data", Description = "The same as data for a tool. Give a name, a number, nearest, ahead, or all for everybody.")]
    public DebugCommandResult Data(string who) => Ask(one => who == "all" ? DebugCommandResult.Success(new JsonArray([.. one.Everybody.Select(one.Data)]).ToJsonString())
        : one.Find(who) is ActorId found ? DebugCommandResult.Success(one.Data(found).ToJsonString()) : Nobody(who));

    [DebugCommand("people.follow", Description = "Keep what one of them decides from now on, for people.inspect to tell. Give a name, a number, nearest, ahead or off.")]
    public DebugCommandResult Follow(string who) => Ask(one =>
    {
        if (minds() is not Minds all) return Refused("Nobody here decides anything in a way that can be followed.");
        if (who == "off")
        {
            all.Follow(null);
            return DebugCommandResult.Success("Nobody is followed.");
        }
        if (one.Find(who) is not ActorId found) return Nobody(who);
        all.Follow(found, one.NameOf);
        return DebugCommandResult.Success($"What {one.NameOf(found)} decides is kept from now on.");
    });

    private DebugCommandResult Ask(Func<Inspector, DebugCommandResult> ask) => inspector() is Inspector one ? ask(one) : Refused("There is nobody here to ask about.");

    private static string Brief(Inspected of) => $"{of.Name(of.Who)}: {string.Join("; ", of.Lines.Where(one => one.About is About.Where or About.Does).Select(one => one.Line))}";

    private static DebugCommandResult Nobody(string who) => Refused($"There is nobody called '{who}' here or away. people.list names everybody.");
    private static DebugCommandResult Refused(string why) => DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, why);
}
