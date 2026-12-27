using System.Runtime.InteropServices;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Playing;

namespace RustyWorlds.Handling;

/// <summary>The part of a find that comes to the player by itself when they get near, as coins do or an arrow that missed.</summary>
/// <param name="verb">Which of its uses that is, by the word for it.</param>
public sealed class ComesByItself(string verb)
{
    /// <summary>Which of its uses that is.</summary>
    public string Verb { get; } = verb;
}

/// <summary>
/// Uses for the player whatever comes by itself (<see cref="ComesByItself"/>) as soon as they can lay a hand on it. It is used
/// like everything else, with the same checks, and is told of in the same way.
/// <para>Each find is tried once when they get near. What doesn't fit, and what they have put down themselves, stays where it
/// is until they have gone away and come back, or take it with the key. What somebody would mind never comes by itself.</para>
/// </summary>
/// <param name="uses">What there is to use.</param>
/// <param name="who">The player.</param>
/// <param name="refused">Told of a find, by <see cref="Thing.Id"/>, that couldn't come, and why. Once each time they get near.</param>
public sealed class Gathers(Uses uses, ActorId who, Action<string, Refusal> refused)
{
    private static readonly Part timedAs = new("gathering");

    /// <summary>How much further than their reach they have to go before it counts as having gone away, in metres.</summary>
    private const float Away = 1;

    private readonly List<Usable> about = [];
    private readonly List<Use> now = [];
    private readonly List<string> gone = [];
    // What they have been near to since, and whether it has been here in that time. After a load it may come a little later.
    private readonly Dictionary<string, bool> tried = [];

    /// <summary>One step. Called after everybody has moved.</summary>
    public void Step()
    {
        using Timing timing = timedAs.Time();
        if (!uses.IsUp(who)) return;
        foreach ((string thing, bool seen) in tried)
            if (uses.TryGet(thing, out Usable usable) ? !uses.IsNear(who, usable, Away) : seen) gone.Add(thing);
        foreach (string thing in gone) tried.Remove(thing);
        gone.Clear();
        if (uses.Busy(who)) return;
        uses.Near(who, about);
        foreach (Usable thing in about)
        {
            if (!thing.Actor.TryGet(out ComesByItself? comes)) continue;
            ref bool seen = ref CollectionsMarshal.GetValueRefOrNullRef(tried, thing.Id);
            if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref seen))
            {
                seen = true;
                continue;
            }
            if (uses.Reaches(who, thing) != InHand.Yes || !Offers(thing, comes.Verb, out Use use) || use.Minded) continue;
            tried.Add(thing.Id, true);
            if (uses.Begin(who, thing.Id, use.Verb.Name) is Refusal refusal) refused(thing.Id, refusal);
            // One that takes time has to end before the next begins.
            if (uses.Busy(who)) return;
        }
    }

    private bool Offers(in Usable thing, string verb, out Use found)
    {
        uses.Of(who, thing, now);
        foreach (Use use in now)
            if (use.Verb.Name == verb)
            {
                found = use;
                return true;
            }
        found = default;
        return false;
    }

    /// <summary>Whoever uses something is told of it, and this has to hear of what the player does (<see cref="IUseRules.Told"/>): what they put down doesn't come back to them at once.</summary>
    public void Told(in Used used)
    {
        if (used.Who == who && used.Hands?.PutDown is string thing) tried[thing] = true;
    }

    /// <summary>What lies near them and has been left there, for a save.</summary>
    public IReadOnlyList<string> Read() => [.. tried.Keys.Order(StringComparer.Ordinal)];

    public void Restore(IReadOnlyList<string> left)
    {
        ArgumentNullException.ThrowIfNull(left);
        tried.Clear();
        foreach (string thing in left) tried[thing] = false;
    }
}
