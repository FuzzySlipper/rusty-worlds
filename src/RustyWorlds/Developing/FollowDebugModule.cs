using System.Globalization;
using Rusty.Engine.Debugging;

namespace RustyWorlds.Developing;

/// <summary>Follows somebody with the view, for a developer or a tool (<see cref="Following"/>).</summary>
public sealed class FollowDebugModule(Following following) : IDebugCommandModule
{
    [DebugCommand("follow.behind", Description = "Have the view stay behind somebody and tell each time they decide otherwise. Give a name, a number, nearest or ahead. The player stays where they are.")]
    public DebugCommandResult Behind(string who) => following.Follow(who) is string why ? Refused(why) : Read();

    [DebugCommand("follow.let-go", Description = "Follow nobody any more, and look with the player's own eyes again.")]
    public DebugCommandResult LetGo()
    {
        following.LetGo();
        return Read();
    }

    [DebugCommand("follow.far", Description = "Look at whoever is followed from so many metres off. A wall in between brings the view nearer.")]
    public DebugCommandResult Far(double metres)
    {
        if (!(metres > 0) || !double.IsFinite(metres)) return Refused("It takes a distance in metres.");
        following.View.Far = (float)metres;
        return DebugCommandResult.Success(string.Create(CultureInfo.InvariantCulture, $"The view stays {following.View.Far:0.#} m off."));
    }

    [DebugCommand("follow.turn", Description = "Turn the view round whoever is followed by so many degrees. 180 looks at them from the other side.")]
    public DebugCommandResult Turn(double degrees)
    {
        if (!double.IsFinite(degrees)) return Refused("It takes an angle in degrees.");
        if (!following.IsOn) return Refused("Nobody is followed.");
        following.View.Turn((float)double.DegreesToRadians(degrees % 360));
        return DebugCommandResult.Success("The view has turned round them.");
    }

    [DebugCommand("follow.read", Description = "Say who is followed, how it is with them and what they have decided since.")]
    public DebugCommandResult Read() => DebugCommandResult.Success(following.IsOn ? following.Everything : "Nobody is followed.");

    [DebugCommand("follow.data", Description = "The same as data for a tool, and where the view is.")]
    public DebugCommandResult Data() => DebugCommandResult.Success(following.Data().ToJsonString());

    private static DebugCommandResult Refused(string why) => DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, why);
}
