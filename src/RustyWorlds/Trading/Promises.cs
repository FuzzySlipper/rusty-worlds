using RustyWorlds.Containers;
using RustyWorlds.Handling;

namespace RustyWorlds.Trading;

/// <summary>
/// Somebody owes something to somebody and has said until when: a mended sword, a coat that is being sewn, the money of a loan. It says
/// who and what for, and nothing of the goods themselves. Those lie where they were left, and are whoever's they were.
/// </summary>
/// <param name="Number">Its number. No other has the same, not even once this one is over.</param>
/// <param name="What">What was promised, in the game's own words.</param>
/// <param name="By">Who owes it: somebody, or a house or a guild, so that it holds when another does the work.</param>
/// <param name="To">To whom.</param>
/// <param name="Made">When it was given.</param>
/// <param name="Due">When it is due.</param>
/// <param name="About">The thing it is about, by <see cref="Playing.Thing.Id"/>, such as the bench on which the sword lies. Null for none.</param>
public sealed record Promise(long Number, string What, Owner By, Owner To, double Made, double Due, string? About = null)
{
    /// <summary>Since when it has been kept and waits for whoever it was given to, or null while it is still owed.</summary>
    public double? KeptAt { get; init; }

    public bool IsKept => KeptAt is not null;
}

/// <summary>What comes of a promise when it is due.</summary>
public readonly record struct Falls
{
    /// <summary>It is kept, and waits as long as it takes until somebody comes for it (<see cref="Promises.End"/>).</summary>
    public static Falls Kept { get; } = new() { IsKept = true };

    /// <summary>It is over, kept or not: the debt has been paid, or there is nothing left to mend. What follows from that the game has done by then.</summary>
    public static Falls Over => default;

    /// <summary>It isn't done yet, and is due again at this moment, which is a later one: the smith is ill, or a debtor is only reminded this time.</summary>
    public static Falls Later(double at) => new() { Again = at };

    internal bool IsKept { get; private init; }
    internal double? Again { get; private init; }
}

/// <summary>What a game decides about its promises.</summary>
public interface IPromiseRules
{
    /// <summary>
    /// One is due. The game does now what was promised, if it can be done: it mends the sword where that lies, or takes the money. It is asked once for
    /// each time that it is due, so a debt has its consequences once. More promises may be given and others ended meanwhile.
    /// </summary>
    /// <param name="its">Which.</param>
    /// <param name="at">The moment it was due, which is the same whether somebody watched, slept or was far away.</param>
    Falls Due(Promise its, double at);
}

/// <summary>What a save has of one promise. The owners are written as <see cref="Ownership.Write(in Owner)"/> has them.</summary>
public sealed record PromiseState(long Number, string What, string By, string To, double Made, double Due, string? About = null, double? KeptAt = null);

/// <summary>What a save has of all promises.</summary>
/// <param name="Given">How many there have ever been.</param>
/// <param name="Open">Those that aren't over.</param>
public sealed record PromisesState(long Given, IReadOnlyList<PromiseState> Open);

/// <summary>
/// The promises of a game. Work that takes time is two deals with a promise in between: at the first the smith gets the sword and the coins,
/// and at the second its owner takes the sword back.
/// <para>On the clock's list they are a <see cref="Time.Due"/> of <see cref="NextAt"/> and <see cref="SettleAt"/>, so they come out the same
/// watched, slept through and far away.</para>
/// </summary>
/// <example><code>
/// // Everything that could refuse has been asked by the deal, and the promise is written down after it.
/// if (contents.Do(new Deal([new Goes(you, bench, sword) { StaysTheirs = true }, .. coins]), out Refused? why) is not Handover) return contents.Say(asking, why!.Value);
/// promises.Give("sword", Owner.Of("the smithy"), Owner.Of(you), now, tomorrowAtNoon, bench);
/// </code></example>
/// <param name="rules">What the game decides about them.</param>
/// <param name="ownership">How owners are written into a save.</param>
public sealed class Promises(IPromiseRules rules, Ownership ownership)
{
    private readonly IPromiseRules rules = rules ?? throw new ArgumentNullException(nameof(rules));
    private readonly Ownership ownership = ownership ?? throw new ArgumentNullException(nameof(ownership));
    private readonly List<Promise> open = [];
    private long given;

    /// <summary>All that aren't over, in the order in which they were given.</summary>
    public IReadOnlyList<Promise> Open => open;

    /// <summary>When the next one is due, or null while none is.</summary>
    public double? NextAt { get; private set; }

    /// <summary>Changes with every promise that is given, kept, put off or over.</summary>
    public ulong Revision { get; private set; }

    /// <summary>Somebody gives their word. What it says is as <see cref="Promise"/> has it.</summary>
    public Promise Give(string what, Owner by, Owner to, double made, double due, string? about = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(what);
        if (!double.IsFinite(due) || due < made) throw new ArgumentOutOfRangeException(nameof(due), $"What is promised at {made} can't be due at {due}.");
        Promise its = new(++given, what, by, to, made, due, about);
        open.Add(its);
        Changed();
        return its;
    }

    /// <summary>The one that is about a thing, or null. Of several it is the first that was given.</summary>
    public Promise? About(string thing) => open.Find(its => its.About == thing);

    /// <summary>One is over: what was promised has been fetched, or it was broken off. False when there is none of that number any more.</summary>
    public bool End(long number)
    {
        if (open.RemoveAll(its => its.Number == number) == 0) return false;
        Changed();
        return true;
    }

    /// <summary>Does what is due at this moment, which is <see cref="NextAt"/>. Of several the one that was given first comes first.</summary>
    public void SettleAt(double at)
    {
        foreach (Promise its in open.ToArray())
        {
            if (its.IsKept || its.Due > at || !open.Contains(its)) continue;
            Falls falls = rules.Due(its, its.Due);
            if (falls.Again is double again && !(again > its.Due && double.IsFinite(again))) throw new InvalidOperationException($"'{its.What}' was due at {its.Due} and can't be put off until {again}.");
            // The game may have ended it itself by now.
            if (open.IndexOf(its) is >= 0 and int which)
            {
                if (falls.IsKept) open[which] = its with { KeptAt = its.Due };
                else if (falls.Again is double later) open[which] = its with { Due = later };
                else open.RemoveAt(which);
            }
            Changed();
        }
    }

    /// <summary>All of it, for a save.</summary>
    public PromisesState Read() => new(given, [.. open.Select(its => new PromiseState(its.Number, its.What, ownership.Write(its.By), ownership.Write(its.To), its.Made, its.Due, its.About, its.KeptAt))]);

    /// <summary>Puts them back as they were. What has been due since then is still to be done.</summary>
    public void Restore(PromisesState saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        open.Clear();
        given = saved.Given;
        foreach (PromiseState its in saved.Open)
            open.Add(new Promise(its.Number, its.What, ownership.ReadOwner(its.By), ownership.ReadOwner(its.To), its.Made, its.Due, its.About) { KeptAt = its.KeptAt });
        Changed();
    }

    private void Changed()
    {
        Revision++;
        NextAt = null;
        foreach (Promise its in open) if (!its.IsKept && !(NextAt <= its.Due)) NextAt = its.Due;
    }
}
