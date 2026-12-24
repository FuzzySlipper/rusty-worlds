using System.Numerics;
using RustyWorlds.Actors;

namespace Crossroads.Street;

/// <summary>Something that somebody of the street does on their round.</summary>
/// <param name="Thing">With what or whom.</param>
/// <param name="Verb">What they do with it.</param>
/// <param name="At">Where they stand for it.</param>
/// <param name="Rest">How long they stay there afterwards, in seconds.</param>
internal readonly record struct Errand(string Thing, string Verb, Vector3 At, float Rest);

/// <summary>Goes from errand to errand, all day long. What can't be done is let be until the next round.</summary>
internal sealed class Rounds(params Errand[] errands) : IMind
{
    private int next;
    private bool asked;
    private float rest;

    /// <summary>What it will do next and how long that has to wait.</summary>
    public override string ToString() => $"{next} {asked} {rest:R}";

    public Wish Choose(Knowing knowing)
    {
        Errand now = errands[next];
        if ((rest -= knowing.Seconds) > 0 || asked) return new Wish();
        if (Going.To(knowing, now.At, .3f) is Wish on) return on;
        asked = true;
        return new Wish(Do: now.Verb, With: now.Thing);
    }

    public void Told(in News news)
    {
        if (!asked || news.Thing != errands[next].Thing || news.Kind == NewsKind.Began) return;
        (asked, rest, next) = (false, errands[next].Rest, (next + 1) % errands.Length);
    }
}

/// <summary>Goes for food as soon as there is a way to it, keeps near whoever carries some, and is otherwise at home.</summary>
/// <param name="home">Where that is.</param>
/// <param name="food">Where there is food to be had now, and which thing it is, or that somebody has it.</param>
internal sealed class Scavenger(Vector3 home, Func<(Vector3 At, string? Thing)?> food) : IMind
{
    public Wish Choose(Knowing knowing)
    {
        if (food() is not var (at, thing)) return Going.To(knowing, home, .5f) ?? new Wish();
        if (Going.To(knowing, at, thing is null ? 1 : .7f) is Wish on) return on;
        Vector3 way = (at - knowing.Here.Feet) with { Y = 0 };
        return new Wish(Look: way.Length() > .1f ? way : null, Do: thing is null ? null : Hunger.Eats.Name, With: thing);
    }
}

internal static class Going
{
    /// <summary>The wish to go to a point, or null once they are near enough.</summary>
    internal static Wish? To(Knowing knowing, Vector3 spot, float near) =>
        Vector2.Distance(new(spot.X, spot.Z), new(knowing.Here.Feet.X, knowing.Here.Feet.Z)) <= near ? null : new Wish(Way.To, spot);
}
