using System.Numerics;
using Rusty.Engine.Debugging;

namespace RustyWorlds.Developing;

/// <summary>Jumps about, for a developer or a tool. After the first jump the game no longer saves itself (<see cref="Meddling"/>).</summary>
/// <param name="jumps">What there is to jump to where the player is now.</param>
/// <param name="meddling">Where it is noted that this game isn't as it was played.</param>
public sealed class JumpDebugModule(Func<Jumps> jumps, Meddling meddling) : IDebugCommandModule
{
    [DebugCommand("jump.where", Description = "Where you are, which way you face, and what is nearest.")]
    public DebugCommandResult Where() => DebugCommandResult.Success(jumps().Where());

    [DebugCommand("jump.data", Description = "The same as data for a tool, with everything here that has a name, the nearest first.")]
    public DebugCommandResult Data() => DebugCommandResult.Success(jumps().Data().ToJsonString());

    [DebugCommand("jump.fits", Description = "Whether your body fits at this spot of the scene, and where the floor is there. In words, or as data. Nothing is moved.")]
    public DebugCommandResult Fits(double x, double y, double z, bool asData)
    {
        Vector3 feet = new((float)x, (float)y, (float)z);
        return DebugCommandResult.Success(asData ? jumps().FitsData(feet).ToJsonString() : jumps().Fits(feet));
    }

    [DebugCommand("jump.find", Description = "Everybody and everything whose name has this in it, the nearest first.")]
    public DebugCommandResult Find(string name) => jumps().Find(name) is { Count: > 0 } found ? DebugCommandResult.Success(string.Join('\n', found)) : Refused($"Nothing here has '{name}' in its name.");

    [DebugCommand("jump.to", Description = "Stand beside a person, a door or a thing, near or far, facing it.")]
    public DebugCommandResult To(string name) => Did("jump.to", jumps().To(name));

    [DebugCommand("jump.at", Description = "Stand at this spot of the scene, on the floor there. Refused where your body doesn't fit.")]
    public DebugCommandResult At(double x, double y, double z) => Did("jump.at", jumps().At(new((float)x, (float)y, (float)z)));

    [DebugCommand("jump.on", Description = "Stand so many metres further on, through whatever is in between.")]
    public DebugCommandResult On(double metres) => Did("jump.on", jumps().On((float)metres));

    [DebugCommand("jump.bring", Description = "Put somebody before you, near or far. They go on from there as they would.")]
    public DebugCommandResult Bring(string who) => Did("jump.bring", jumps().Put(who));

    [DebugCommand("jump.put", Description = "Put somebody at this spot of the scene. They go on from there as they would.")]
    public DebugCommandResult Put(string who, double x, double y, double z) => Did("jump.put", jumps().Put(who, new Vector3((float)x, (float)y, (float)z)));

    [DebugCommand("jump.hour", Description = "Have the time pass until this hour comes next, from 0 to 24, by the game's own rules.")]
    public DebugCommandResult Hour(double hour) => Did("jump.hour", jumps().Hour(hour));

    [DebugCommand("jump.weather", Description = "Have the weather where you are be of this kind at once. A name that there isn't is answered with those there are.")]
    public DebugCommandResult Weather(string kind) => Did("jump.weather", jumps().Weather(kind));

    private DebugCommandResult Did(string command, Jumped came)
    {
        string says = came.Changed ? $"{came.Says}{meddling.Did(command)}" : came.Says;
        return came.Done ? DebugCommandResult.Success(says) : Refused(says);
    }

    private static DebugCommandResult Refused(string why) => DebugCommandResult.Failure(DebugCommandStatus.InvalidArguments, why);
}
