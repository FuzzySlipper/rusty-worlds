using RustyWorlds.Actors;
using RustyWorlds.Days;
using RustyWorlds.Developing;
using RustyWorlds.Noticing;
using Draws = RustyWorlds.Weather.Draws;

namespace RustyWorlds.Answering;

/// <summary>
/// What people do about something they have learned of. After a moment of fright each of them chooses from the game's list, by what they know, by what suits them and by their own dice, and sees what others
/// are doing already. What they choose is something they have set out to do (<see cref="SetOut"/>), and so a reason to be somewhere that ends by itself. Nobody needs a body for it, so it is the same
/// far away and while hours pass.
/// <para>The dice are a person's own for each matter, and the same whenever it is asked. So the same people who know the same always do the same.</para>
/// </summary>
/// <example><code>
/// Responses responses = new(rules, list, setOut, decided => reasons.Settle(decided[0].At, decided.Select(one => one.Who)));
/// // Somebody has seen or heard it, or was told:
/// responses.Learns(mara, learned, clock.Now);
/// // On the clock's list, after what arrives and before what leaves:
/// new Due("what they do about it", () => responses.NextAt, responses.SettleAt),
/// </code></example>
public sealed class Responses : IExplains
{
    // Which of somebody's dice it is.
    private const int Fright = 0, Choice = 1;

    private readonly IResponseRules rules;
    private readonly Response[] list;
    private readonly SetOut setOut;
    private readonly Action<IReadOnlyList<Responded>> decided;

    // Both in the order in which they decide.
    private readonly List<Deciding> deciding = [];
    private readonly List<Responded> made = [];

    /// <param name="rules">What the game says of its people.</param>
    /// <param name="list">Everything there is to do about anything, in the game's order.</param>
    /// <param name="setOut">Where it goes what they have chosen. Its name there is the matter's.</param>
    /// <param name="decided">Told once of all who have decided at one moment. It says <see cref="Reasons.Settle"/> for them in one go, so that whoever needs a place for it gets one.</param>
    public Responses(IResponseRules rules, IEnumerable<Response> list, SetOut setOut, Action<IReadOnlyList<Responded>> decided)
    {
        (this.rules, this.list, this.setOut, this.decided) = (rules, [.. list], setOut, decided);
        if (this.list.Select(one => one.Name).Distinct().Count() < this.list.Length) throw new ArgumentException("Two responses have one name.", nameof(list));
    }

    /// <summary>The next moment at which somebody decides.</summary>
    public double? NextAt => deciding.Count == 0 ? null : deciding[0].At;

    /// <summary>
    /// Somebody has learned something of a matter that people do something about. They decide once the fright is over. If they are in it already they go by this as well, and decide sooner if the fright at
    /// this would be over sooner: a guard who wonders about a bang goes at once when he is told. If they have decided, the game says whether they think again (<see cref="IResponseRules.Again"/>).
    /// </summary>
    /// <param name="who">Who it is.</param>
    /// <param name="learned">What they have learned. A happening that people do something about has a matter of its own, such as "shot 12", or the second shot would be the first one still.</param>
    /// <param name="at">Now, by the game's clock.</param>
    /// <returns>Whether they are going to decide.</returns>
    public bool Learns(ActorId who, Learned learned, double at)
    {
        ArgumentNullException.ThrowIfNull(learned);
        string matter = learned.Account.Matter;
        made.RemoveAll(one => IsOld(one, at));
        Deciding? waits = deciding.Find(one => one.Who == who && one.Matter == matter);
        Responded? was = Of(who, matter, at);
        if (waits is null && was is not null && !rules.Again(who, learned, was)) return false;
        int before = waits?.Before ?? (was is null ? 0 : was.Before + 1);
        (double least, double most) = rules.Fright(who, learned);
        if (!(least >= 0 && most >= least && double.IsFinite(most))) throw new InvalidOperationException($"{who} can't be frightened for between {least} and {most}.");
        Deciding next = new(who, matter, at + least + (most - least) * Dice(who, matter, before, Fright), before);
        if (waits?.At <= next.At) return true;
        if (waits is not null) deciding.Remove(waits);
        int place = deciding.FindIndex(one => InTurn(one, next) > 0);
        deciding.Insert(place < 0 ? deciding.Count : place, next);
        return true;
    }

    /// <summary>
    /// Everybody whose fright is over by a moment decides, one after the other. Of those who do so at the same moment the one with the lower number is first, and the others see it.
    /// </summary>
    public void SettleAt(double moment)
    {
        while (deciding.Count > 0 && deciding[0].At <= moment)
        {
            double at = deciding[0].At;
            List<Responded> now = [];
            while (deciding.Count > 0 && deciding[0].At == at)
            {
                Deciding one = deciding[0];
                deciding.RemoveAt(0);
                if (rules.Knows(one.Who, one.Matter, at) is Learned learned) now.Add(Decides(one, learned));
            }
            // Whoever is told may have somebody learn of something.
            if (now.Count > 0) decided(now);
        }
    }

    private Responded Decides(Deciding one, Learned learned)
    {
        Concern concern = new(one.Who, learned, one.At, [.. made.Where(other => other.Who != one.Who && other.Matter == one.Matter && !IsOld(other, one.At) && rules.Sees(one.Who, other, one.At))]);
        Option[] options = new Option[list.Length];
        double all = 0;
        for (int i = 0; i < list.Length; i++)
        {
            double weight = list[i].Weighs(concern);
            if (!(weight >= 0 && double.IsFinite(weight))) throw new InvalidOperationException($"'{list[i].Name}' can't weigh {weight}.");
            options[i] = new(list[i].Name, weight, weight > 0 && concern.Doing(list[i].Name) >= list[i].Takes);
            if (!options[i].Enough) all += weight;
        }
        double dice = Dice(one.Who, one.Matter, one.Before, Choice), left = dice * all;
        Response? chosen = null;
        for (int i = 0; i < list.Length && left >= 0; i++)
        {
            if (options[i].Weight == 0 || options[i].Enough) continue;
            // The last one that suits them stays chosen, whatever is lost in adding up.
            chosen = list[i];
            left -= options[i].Weight;
        }
        Responded responded = new(one.Who, one.Matter, chosen?.Name, one.At, learned, options) { Before = one.Before, Dice = dice };
        made.RemoveAll(was => was.Who == one.Who && was.Matter == one.Matter);
        made.Add(responded);
        if (chosen?.Does(concern) is Stay stay) setOut.Begin(one.Who, one.Matter, stay, one.At);
        // What they were at before they thought again.
        else if (one.Before > 0) setOut.End(one.Who, one.Matter);
        return responded;
    }

    /// <summary>What somebody has decided to do about a matter, also once they have done it, or null when they haven't or it no longer counts.</summary>
    public Responded? Of(ActorId who, string matter, double at) => made.Find(one => one.Who == who && one.Matter == matter && !IsOld(one, at));

    /// <summary>What everybody has decided to do about a matter, in the order in which they did.</summary>
    public IEnumerable<Responded> To(string matter, double at) => made.Where(one => one.Matter == matter && !IsOld(one, at));

    /// <summary>
    /// Somebody does nothing about anything any more, for they are dead, down or gone. Whoever decides later no longer counts on them. What they had set out to do is ended by <see cref="SetOut.EndAll"/>.
    /// </summary>
    public void EndAll(ActorId who)
    {
        deciding.RemoveAll(one => one.Who == who);
        made.RemoveAll(one => one.Who == who);
    }

    /// <summary>What a save needs.</summary>
    /// <param name="at">Now. What no longer counts by then isn't in it.</param>
    public ResponsesState Read(double at) => new([.. deciding], [.. made.Where(one => !IsOld(one, at))]);

    /// <summary>Takes up a save, instead of all there is.</summary>
    public void Restore(ResponsesState saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        deciding.Clear();
        deciding.AddRange(saved.Deciding);
        made.Clear();
        made.AddRange(saved.Responded);
    }

    /// <summary>What somebody does about something and why: what each response was worth to them, what the dice said, and what they went by. Or when they will decide.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        foreach (Responded one in made)
        {
            if (one.Who != of.Who || IsOld(one, of.Now)) continue;
            of.Add(About.Why, $"{one.Matter}: {one.Response ?? "nothing to do about it"}, decided {of.Time(one.At)}, having {Way(one.By.How)} '{one.By.Account.What}'");
            string each = string.Join(", ", one.Options.Where(it => it.Weight > 0).Select(it => it.Enough ? $"{it.Response} (enough are at it)" : FormattableString.Invariant($"{it.Response} {it.Weight / one.All:0%}")));
            if (each.Length > 0) of.Add(About.Why, FormattableString.Invariant($"  out of {each}; the dice said {one.Dice:0%}"));
        }
        foreach (Deciding one in deciding) if (one.Who == of.Who) of.Add(About.Next, $"decides what to do about {one.Matter} at {of.Time(one.At)}");

        static string Way(How how) => how switch { How.Reasoned => "put together", How.Told => "been told", _ => how.ToString().ToLowerInvariant() };
    }

    private bool IsOld(Responded one, double at) => at - one.At >= rules.Lasts(one.Matter);

    private static int InTurn(Deciding one, Deciding other) => one.At != other.At ? one.At.CompareTo(other.At) : one.Who != other.Who ? one.Who.CompareTo(other.Who) : string.CompareOrdinal(one.Matter, other.Matter);

    /// <summary>Somebody's dice for a matter, from 0 to 1. They are the same on every machine and in every run.</summary>
    private static double Dice(ActorId who, string matter, int before, int which)
    {
        ulong word = 14695981039346656037;
        foreach (char letter in matter) word = unchecked((word ^ letter) * 1099511628211);
        return Draws.Unit(word, (long)who.Value, before * 2 + which);
    }
}
