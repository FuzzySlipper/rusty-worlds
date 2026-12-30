using System.Numerics;
using System.Text.Json.Serialization;

namespace RustyWorlds.Noticing;

/// <summary>How far somebody has got in noticing something.</summary>
public enum Awareness
{
    Unaware,

    /// <summary>Something is there, over there somewhere.</summary>
    Uneasy,

    /// <summary>They know what it is, and have it before them or had it a moment ago.</summary>
    Knows,
}

/// <summary>The numbers by which somebody takes something in. Each creature can have its own.</summary>
public readonly record struct Taking()
{
    /// <summary>How much of it is lost in each second. What comes in slower than that is never noticed.</summary>
    public float Fades { get; init; } = .05f;

    /// <summary>For how long somebody is uneasy at least before they know, in seconds.</summary>
    public float Warns { get; init; } = .5f;

    /// <summary>For how long they are still sure of somebody whom they have just lost sight of, in seconds. Where that one went meanwhile they don't know.</summary>
    public float Follows { get; init; } = 1.5f;

    /// <summary>By how much more or less than usual can be enough for them. With 0 it is always the same.</summary>
    public float Chance { get; init; } = .25f;
}

/// <summary>
/// How much of one thing somebody has taken in. It adds up with every look that finds it and with every sound, and fades. What counts between
/// two looks is settled here: nothing before the first that finds it, and after that only the time between two that both did.
/// </summary>
public sealed class Aware
{
    // Times are sums of eighths, and an hour of them isn't exact to the last digit.
    private const double Nearly = 1e-6;

    /// <summary>As it was saved. JSON that is generated in the game can only read back what is public, and nothing else here can be set from outside.</summary>
    [JsonConstructor]
    public Aware(string of = "", Awareness how = Awareness.Unaware, double sum = 0, double enough = 1, double since = 0, Vector3 where = default,
        double looked = 0, float brought = 0, double seen = 0, long number = 0, Reason? why = null) =>
        (Of, How, Sum, Enough, Since, Where, Looked, Brought, Seen, Number, Why) = (of, how, sum, enough, since, where, looked, brought, seen, number, why);

    /// <summary>Which thing it is, by its <see cref="Playing.Thing.Id"/>.</summary>
    public string Of { get; internal set; }
    public Awareness How { get; internal set; }

    /// <summary>How much has come in, and how much is enough for them this time.</summary>
    public double Sum { get; internal set; }
    public double Enough { get; internal set; }

    /// <summary>Since when they have been uneasy.</summary>
    public double Since { get; internal set; }

    /// <summary>Where it was when it last reached them, in the scene's coordinates.</summary>
    public Vector3 Where { get; internal set; }

    /// <summary>When they last looked, what that brought in a second, and when they last saw it.</summary>
    public double Looked { get; internal set; }
    public float Brought { get; internal set; }
    public double Seen { get; internal set; }

    /// <summary>The number of what they know of it, once they do.</summary>
    public long Number { get; internal set; }

    /// <summary>What made them uneasy, or had them know.</summary>
    public Reason? Why { get; internal set; }

    /// <summary>How near they are to knowing, from 0 to 1.</summary>
    [JsonIgnore] public float Share => How == Awareness.Knows ? 1 : (float)Math.Min(1, Sum / Enough);

    /// <summary>Whether all of it has faded, and nothing more came in at the last look.</summary>
    internal bool Gone(in Taking by) => How == Awareness.Unaware && Sum <= 0 && Brought <= by.Fades;

    /// <summary>A look, that brings so much in a second. 0 is one that doesn't find it.</summary>
    internal void Look(double at, float brings, in Taking by)
    {
        Sum = float.IsPositiveInfinity(Math.Min(Brought, brings)) ? Enough : Math.Clamp(Sum + (Math.Min(Brought, brings) - by.Fades) * (at - Looked), 0, Enough);
        (Looked, Brought) = (at, brings);
        if (float.IsPositiveInfinity(brings)) Sum = Enough;
        if (How == Awareness.Unaware && brings > by.Fades && (Sum * 2 >= Enough || Enough - Sum <= (brings - by.Fades) * 1)) Alarm(at);
        if (How == Awareness.Uneasy && brings > 0 && Sum >= Enough - Nearly && at - Since >= by.Warns - Nearly) How = Awareness.Knows;
        else if (How == Awareness.Knows && brings <= 0 && at - Seen > by.Follows - Nearly) Alarm(at);
        else if (How != Awareness.Unaware && Sum <= 0 && brings <= by.Fades) How = Awareness.Unaware;
        if (brings > 0) Seen = at;
    }

    /// <summary>Something that comes in one piece and is over. True when that is enough.</summary>
    internal bool Take(double at, float piece)
    {
        Sum = Math.Min(Enough, Sum + piece);
        if (How == Awareness.Unaware && Sum * 2 >= Enough) Alarm(at);
        return Sum >= Enough - Nearly;
    }

    /// <summary>They have it before them beyond any doubt, because it has touched them.</summary>
    internal void Touch(double at) => (How, Sum, Seen, Looked) = (Awareness.Knows, Enough, at, Math.Max(at, Looked));

    internal Aware Copy() => (Aware)MemberwiseClone();

    private void Alarm(double at) => (How, Since) = (Awareness.Uneasy, at);

    /// <summary>
    /// When somebody becomes uneasy and when they know, worked out ahead. This is for far away and for hours that pass at once, where nobody
    /// looks: both are moments for the clock's list. When something changes before then, it is worked out again from there. Both are endless
    /// when it never comes to that.
    /// </summary>
    /// <param name="stretches">How much comes in in each second, and for how long, one after another. Between two that bring something, 0 is a wall.</param>
    /// <param name="enough">How much is enough for them (<see cref="Noticing.Enough(string, string, double, in Taking)"/>).</param>
    /// <param name="by">How they take things in.</param>
    /// <returns>Seconds from the first stretch's beginning.</returns>
    public static (double Uneasy, double Knows) Ahead(IReadOnlyList<(double Seconds, float Brings)> stretches, double enough, in Taking by)
    {
        ArgumentNullException.ThrowIfNull(stretches);
        double begins = 0, sum = 0, uneasy = double.PositiveInfinity;
        foreach ((double seconds, float brings) in stretches)
        {
            double each = (double)brings - by.Fades, ends = begins + seconds;
            if (each > 0)
            {
                // At half of it, or as soon as the rest would come within a second.
                if (double.IsPositiveInfinity(uneasy) && begins + Math.Max(0, Math.Min(enough / 2 - sum, enough - sum - each) / each) is double alarm && alarm <= ends) uneasy = alarm;
                double knows = Math.Max(begins + (enough - sum) / each, uneasy + by.Warns);
                if (knows <= ends) return (uneasy, knows);
            }
            else if (sum + each * seconds <= 0) uneasy = double.PositiveInfinity;
            sum = Math.Clamp(sum + each * seconds, 0, enough);
            begins = ends;
        }
        return (uneasy, double.PositiveInfinity);
    }
}
