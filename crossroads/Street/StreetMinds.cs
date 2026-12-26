using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Handling;

namespace Crossroads.Street;

/// <summary>Something that somebody of the street does on their round.</summary>
/// <param name="At">Where they stand for it.</param>
/// <param name="Rest">How long they stay there afterwards, in seconds.</param>
/// <param name="Thing">With what or whom. Null when they only go there.</param>
/// <param name="Verb">What they do with it.</param>
internal sealed record Errand(Vector3 At, float Rest, string? Thing = null, string? Verb = null)
{
    /// <summary>For taking something: one of which kind of thing, of those that are theirs.</summary>
    internal string? Item { get; init; }

    /// <summary>When there is no need for it.</summary>
    internal Func<bool>? Unless { get; init; }
}

/// <summary>What somebody does at some hours of the day: these things once, and then those over and over.</summary>
internal sealed record Duty(Errand[] First, Errand[] Round)
{
    internal Errand? At(int number) => number < First.Length ? First[number] : Round.Length == 0 ? null : Round[(number - First.Length) % Round.Length];
}

/// <summary>Goes from errand to errand, as the hour has it. What can't be done is let be until the next round.</summary>
/// <param name="ways">How they get from house to house.</param>
/// <param name="due">Which of the duties it is time for.</param>
/// <param name="duties">What they do at the different hours.</param>
internal sealed class Rounds(Comings ways, Func<int> due, params Duty[] duties) : IMind, IExplains
{
    private int duty, next;
    private bool asked;
    private float rest;

    /// <summary>What they mean to take, if that is what they are at.</summary>
    internal string? Item => asked ? duties[duty].At(next)?.Item : null;

    /// <summary>What they will do next and how long that has to wait.</summary>
    public override string ToString() => $"{duty} {next} {asked} {rest:R} {ways}";

    public void Explain(Inspected of)
    {
        Errand? at = duties[duty].At(next);
        if (rest > 0) of.Add(About.Why, $"they rest for {rest:0.0} s more after what they did last");
        else if (asked) of.Add(About.Why, $"they are at it: {Say(at!)}");
        else if (at is not null) of.Add(About.Why, $"on their way to {Say(at)}{(ways.Waits is string door ? $", waiting for {door}" : "")}");
        else of.Add(About.Why, "they have done everything there is to do at this hour");
        if ((asked ? duties[duty].At(next + 1) : at) is Errand then && (asked || rest > 0)) of.Add(About.Next, Say(then));
    }

    private static string Say(Errand errand) => $"{(errand.Thing is null ? "stand" : $"{errand.Verb} {errand.Thing}")}{(errand.Item is null ? "" : $" ({errand.Item})")} at {errand.At.X:0.#} {errand.At.Z:0.#}";

    public Wish Choose(Knowing knowing)
    {
        if (!asked && due() is int now && now != duty) (duty, next, rest) = (now, 0, 0);
        if ((rest -= knowing.Seconds) > 0 || asked || duties[duty].At(next) is not Errand errand) return new Wish();
        if (errand.Unless?.Invoke() == true)
        {
            next++;
            return new Wish();
        }
        if (ways.To(knowing, errand.At, .3f) is Wish on)
        {
            // Behind a door that doesn't open for them there is nothing they can do now.
            if (ways.Refused) (next, rest) = (next + 1, 3);
            return on;
        }
        // A door that still swings is neither locked nor barred.
        if (errand.Thing is not null && ways.Swings(errand.Thing)) return new Wish();
        if (errand.Thing is null) (next, rest) = (next + 1, errand.Rest);
        else asked = true;
        return new Wish(Do: errand.Verb, With: errand.Thing);
    }

    public void Told(in News news)
    {
        if (ways.Told(news) || !asked || news.Thing != duties[duty].At(next)?.Thing || news.Kind == NewsKind.Began) return;
        (asked, rest, next) = (false, duties[duty].At(next)!.Rest, next + 1);
    }
}

/// <summary>
/// Gets somebody with hands from house to house. They open the door that is in their way, take off its bar if they are inside,
/// and shut it behind them if it was they who opened it.
/// </summary>
internal sealed class Comings(Things things)
{
    // The door they have asked something of, and the one they have opened, with where they go before they shut it.
    private string? asked;
    private (string Door, Vector3 Past)? behind;
    // Where they go once the door is open that they ask to open now, and whether one has not.
    private Vector3? opens;
    private bool refused;

    /// <summary>The door they have asked something of and wait for.</summary>
    internal string? Waits => asked;

    /// <summary>Whether a door has just not opened for them.</summary>
    internal bool Refused { get; private set; }

    public override string ToString() => $"{asked} {behind?.Door}";

    /// <summary>Whether something is on its way open or shut.</summary>
    internal bool Swings(string thing) => things.TryGet(thing, out Actor? its) && its.TryGet(out Openable? opens) && opens.State is Opened.Opening or Opened.Shutting;

    /// <summary>What brings them nearer to a point, or null once they are near enough.</summary>
    internal Wish? To(Knowing knowing, Vector3 spot, float near)
    {
        Refused = refused;
        refused = false;
        if (asked is not null || Refused) return new Wish();
        if (behind is var (last, past)) return Going.To(knowing, past, .25f) ?? Ask(last, "shut");
        Room? here = RoomOf(knowing.Here.Feet), there = RoomOf(spot);
        if (here?.Door == there?.Door) return Going.To(knowing, spot, near);
        Room through = here ?? there!.Value;
        (Vector3 before, Vector3 after) = here is null ? (through.Out, through.In) : (through.In, through.Out);
        if (!things.TryGet(through.Door, out Actor? door) || !door.Get<Openable>().Shut) return Going.To(knowing, after, .1f) ?? Going.To(knowing, spot, near);
        if (Going.To(knowing, before, .25f) is Wish on) return on;
        if (here is not null && door.TryGet(out Bar? bar) && bar.Up) return Ask(through.Door, "unbar");
        opens = after;
        return Ask(through.Door, "open");
    }

    private Wish Ask(string door, string verb)
    {
        asked = door;
        return new Wish(Do: verb, With: door);
    }

    /// <summary>What came of what they did with a door. False when the news is of something else.</summary>
    internal bool Told(in News news)
    {
        if (asked is null || news.Thing != asked) return false;
        bool done = news.Kind == NewsKind.Used;
        refused = !done && behind is null;
        behind = done && opens is Vector3 past ? (asked, past) : null;
        (asked, opens) = (null, null);
        return true;
    }

    private static Room? RoomOf(Vector3 at)
    {
        foreach (Room room in StreetMap.Rooms) if (room.Has(at)) return room;
        return null;
    }
}

/// <summary>Goes for food as soon as there is a way to it, keeps near whoever carries some, and is otherwise at home.</summary>
/// <param name="home">Where that is.</param>
/// <param name="food">Where there is food to be had now, and which thing it is, or that somebody has it.</param>
internal sealed class Scavenger(Vector3 home, Func<(Vector3 At, string? Thing)?> food) : IMind, IExplains
{
    public void Explain(Inspected of) => of.Add(About.Why, food() is var (_, thing) ? thing is null ? "somebody carries food" : $"there is food in {thing}" : "there is no food within reach, so it is at home");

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
    /// <summary>The wish to go to a point, or null once they are near enough. On the floor above it they aren't.</summary>
    internal static Wish? To(Knowing knowing, Vector3 spot, float near) =>
        MathF.Abs(spot.Y - knowing.Here.Feet.Y) < 1.5f && Vector2.Distance(new(spot.X, spot.Z), new(knowing.Here.Feet.X, knowing.Here.Feet.Z)) <= near ? null : new Wish(Way.To, spot);
}
