using System.Text;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;

namespace RustyWorlds.Developing;

/// <summary>What a line about somebody answers. They are told in this order.</summary>
public enum About { Who, Where, Does, Why, After, Is, Senses, Knows, Feels, Says, Next }

/// <summary>
/// Something that can say more about somebody, for whoever works on the game: a part of Worlds, a part of the game, or a mind. It is asked
/// only when a developer asks, so it may do work that play couldn't afford. It changes nothing.
/// </summary>
public interface IExplains
{
    void Explain(Inspected of);
}

/// <summary>Something said about somebody by no more than a way to say it.</summary>
public sealed class Explains(Action<Inspected> explain) : IExplains
{
    public void Explain(Inspected of) => explain(of);
}

/// <summary>What is said of one of them, near or far.</summary>
public sealed class Inspected
{
    private readonly List<(About About, string Line)> lines = [];
    private readonly Func<ActorId, string> name;
    private readonly Func<double, string> time;

    internal Inspected(ActorId who, Actor? actor, double now, Func<ActorId, string> name, Func<double, string> time) =>
        (Who, Actor, Now, this.name, this.time) = (who, actor, now, name, time);

    public ActorId Who { get; }

    /// <summary>Their parts, or null for someone who isn't here. Of those only what is written down can be told, as it was when they were last looked at.</summary>
    public Actor? Actor { get; }

    /// <summary>What time it is in the game.</summary>
    public double Now { get; }

    /// <summary>Everything said so far, by what it answers, and in the order it was said.</summary>
    public IEnumerable<(About About, string Line)> Lines => lines.OrderBy(one => one.About);

    public void Add(About about, string line)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(line);
        lines.Add((about, line));
    }

    /// <summary>What somebody is called, and a moment, both as the game says them.</summary>
    public string Name(ActorId who) => name(who);
    public string Time(double at) => time(at);

    /// <summary>All of it, a line each, with what it answers before the first of its kind.</summary>
    public override string ToString()
    {
        StringBuilder all = new();
        About? last = null;
        foreach ((About about, string line) in Lines)
        {
            if (all.Length > 0) all.Append('\n');
            all.Append((about == last ? "" : about.ToString().ToLowerInvariant()).PadRight(7)).Append(line);
            last = about;
        }
        return all.ToString();
    }
}
