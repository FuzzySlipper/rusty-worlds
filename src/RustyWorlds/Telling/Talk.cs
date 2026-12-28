using RustyWorlds.Actors;
using RustyWorlds.Developing;
using RustyWorlds.Noticing;
using Draws = RustyWorlds.Weather.Draws;

namespace RustyWorlds.Telling;

/// <summary>A lie, or a guess given out as the truth.</summary>
/// <param name="Teller">Who made it up.</param>
/// <param name="Instead">The <see cref="Account.Number"/> of what they know themselves.</param>
/// <param name="Account">What they say in its place. It has a number of its own and begins with them, so whoever asks from one to the next comes to them.</param>
public sealed record Lie(string Teller, long Instead, Account Account);

/// <summary>What came of it that somebody has told somebody else what they know.</summary>
/// <param name="New">What the other has learned by it.</param>
/// <param name="KeptBack">How many things the teller knows and didn't want to talk about. The other sees that there is something, and not what.</param>
public readonly record struct Told(IReadOnlyList<Learned> New, int KeptBack);

/// <summary>Somebody in company.</summary>
public sealed record InCompany(string Who, string Company);

/// <summary>Somebody who is going to say what they know, and when.</summary>
public sealed record Speaks(string Who, double At);

/// <summary>What a save has of the talk.</summary>
public sealed record TalkState(IReadOnlyList<InCompany> Together, IReadOnlyList<Speaks> Next, IReadOnlyList<Lie> Lies);

/// <summary>
/// People who are together tell one another what they know: a household in the evening, guests at an inn, two at one bench. The game says who joins which company and who leaves it, and what each of them says to
/// whom. When it comes up follows from that and from their own dice, so it is the same near and far, and while hours pass.
/// <para>What anybody knows stands in the record (<see cref="Knowledge"/>), and nowhere else. A board, a watch book or a letter is a holder there like a person: <see cref="Tell"/> writes on it, and
/// <see cref="Reads"/> is for whoever comes by. A letter that is carried, or a messenger, takes as long as the way does, and tells it when there.</para>
/// </summary>
/// <example><code>
/// Talk talk = new(rules, knowledge, (who, learned, at) => responses.Learns(who, learned, at));
/// // Mara has come home:
/// talk.Joins("mara", "the last house", clock.Now);
/// // On the clock's list, before those who decide what to do about it:
/// new Due("talk", () => talk.NextAt, talk.SettleAt),
/// </code></example>
/// <param name="rules">What the game says of its people.</param>
/// <param name="knowledge">What everybody knows.</param>
/// <param name="learnt">Told of everything that somebody learns by talk or by reading, with the moment by the clock.</param>
public sealed class Talk(ITalkRules rules, Knowledge knowledge, Action<string, Learned, double> learnt) : IExplains
{
    // In the order in which they came, and in the order in which they speak.
    private readonly List<InCompany> together = [];
    private readonly List<Speaks> next = [];
    private readonly List<Lie> lies = [];

    /// <summary>The next moment at which somebody says something.</summary>
    public double? NextAt => next.Count == 0 ? null : next[0].At;

    /// <summary>Everything that anybody has given out as the truth and doesn't know to be so.</summary>
    public IReadOnlyList<Lie> Lies => lies;

    /// <summary>In whose company somebody is, or null.</summary>
    public string? CompanyOf(string who) => together.Find(one => one.Who == who)?.Company;

    /// <summary>
    /// Somebody is in a company from now on, and no longer in another. They tell it what they know after a while, and it tells them. Saying it again changes nothing.
    /// </summary>
    /// <param name="who">Their name in the record of what people know.</param>
    /// <param name="company">The game's name for it, such as a house. Two with one name are together.</param>
    /// <param name="at">Now, by the game's clock.</param>
    public void Joins(string who, string company, double at)
    {
        ArgumentException.ThrowIfNullOrEmpty(who);
        ArgumentException.ThrowIfNullOrEmpty(company);
        if (CompanyOf(who) == company) return;
        Leaves(who);
        InCompany its = new(who, company);
        together.Add(its);
        bool alone = true;
        foreach (InCompany one in together)
        {
            if (one.Company != company || one == its) continue;
            alone = false;
            Speak(one, at);
        }
        if (!alone) Speak(its, at);
    }

    /// <summary>Somebody goes, or falls asleep, and what they were going to say stays unsaid.</summary>
    public void Leaves(string who)
    {
        together.RemoveAll(one => one.Who == who);
        next.RemoveAll(one => one.Who == who);
    }

    /// <summary>Somebody has learned something by another way than talk. If they are in company, it comes up there.</summary>
    public void Learns(string who, double at)
    {
        if (together.Find(one => one.Who == who) is InCompany its && together.Exists(one => one != its && one.Company == its.Company)) Speak(its, at);
    }

    /// <summary>Everybody whose turn it is by a moment says what they know to all of their company.</summary>
    public void SettleAt(double moment)
    {
        while (next.Count > 0 && next[0].At <= moment)
        {
            Speaks one = next[0];
            next.RemoveAt(0);
            string company = CompanyOf(one.Who)!;
            foreach (InCompany other in together.FindAll(other => other.Company == company && other.Who != one.Who))
            {
                // Whoever has just been told may be up and away already, or the teller may.
                if (CompanyOf(one.Who) != company) break;
                if (CompanyOf(other.Who) == company) Tell(one.Who, other.Who, one.At);
            }
        }
    }

    /// <summary>
    /// Somebody tells somebody else what they know, as far as the game has them say it: a messenger who is there, whoever is asked by the player, and whoever writes a notice or a letter.
    /// </summary>
    /// <param name="teller">Who tells it.</param>
    /// <param name="to">Whom, or on what it is written.</param>
    /// <param name="at">Now, by the game's clock.</param>
    /// <param name="matter">The only thing it is about, or null for everything that there is to say.</param>
    public Told Tell(string teller, string to, double at, string? matter = null)
    {
        double moment = rules.Moment(at);
        List<Learned> heard = [];
        int kept = 0;
        foreach (Learned known in knowledge.Of(teller, moment))
        {
            // They have it from them.
            if (known.From == to || matter is not null && known.Account.Matter != matter) continue;
            Saying says = rules.Says(teller, to, known, at);
            if (says.KeepsBack) kept++;
            if (says.Account is Account said && knowledge.Hears(to, teller, Given(teller, known.Account, said), How.Told, moment) is Learned learned) heard.Add(learned);
        }
        // Only now, for whoever learns something may do something about it.
        foreach (Learned one in heard) learnt(to, one, at);
        // Whoever they are with by then hears of it from them.
        if (heard.Count > 0) Learns(to, at);
        return new(heard, kept);
    }

    /// <summary>Somebody comes by a board, opens a letter or looks into a book, and learns what stands there.</summary>
    /// <param name="reader">Who reads.</param>
    /// <param name="paper">What it is called in the record. Once it is torn down (<see cref="Knowledge.Forget"/>), nothing stands there.</param>
    /// <param name="at">Now, by the game's clock.</param>
    /// <returns>What was new to them.</returns>
    public IReadOnlyList<Learned> Reads(string reader, string paper, double at)
    {
        double moment = rules.Moment(at);
        List<Learned> read = [];
        foreach (Learned written in knowledge.Of(paper, moment))
            if (knowledge.Hears(reader, paper, written.Account, How.Read, moment) is Learned learned) read.Add(learned);
        foreach (Learned one in read) learnt(reader, one, at);
        if (read.Count > 0) Learns(reader, at);
        return read;
    }

    /// <summary>What a save needs.</summary>
    public TalkState Read() => new([.. together], [.. next], [.. lies]);

    /// <summary>Takes up a save, instead of all there is.</summary>
    public void Restore(TalkState saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        together.Clear();
        together.AddRange(saved.Together);
        next.Clear();
        next.AddRange(saved.Next);
        lies.Clear();
        lies.AddRange(saved.Lies);
    }

    /// <summary>With whom somebody is, when they next say something, and what they give out that they don't know to be so.</summary>
    public void Explain(Inspected of)
    {
        ArgumentNullException.ThrowIfNull(of);
        string who = of.Name(of.Who);
        if (CompanyOf(who) is string company)
        {
            string others = string.Join(", ", together.Where(one => one.Company == company && one.Who != who).Select(one => knowledge.Rules.Name(one.Who)));
            of.Add(About.Knows, $"in company: {company}, {(others.Length > 0 ? $"with {others}" : "alone")}");
        }
        foreach (Speaks one in next) if (one.Who == who) of.Add(About.Next, $"says what they know at {of.Time(one.At)}");
        foreach (Lie one in lies) if (one.Teller == who) of.Add(About.Knows, $"gives out something else than they know: {knowledge.Rules.Say(one.Account)}");
    }

    private void Speak(InCompany its, double at)
    {
        if (knowledge.Of(its.Who, rules.Moment(at)).Count == 0) return;
        (double least, double most) = rules.Until(its.Who, its.Company);
        if (!(least >= 0 && most >= least && double.IsFinite(most))) throw new InvalidOperationException($"{its.Who} can't say something between {least} and {most} from now.");
        Speaks turn = new(its.Who, at + least + (most - least) * Draws.Unit(Draws.Word(its.Who), unchecked((long)Draws.Word(its.Company)), 0));
        // What they were going to say sooner has this in it.
        if (next.Exists(one => one.Who == its.Who && one.At <= turn.At)) return;
        next.RemoveAll(one => one.Who == its.Who);
        int place = next.FindIndex(one => one.At != turn.At ? one.At > turn.At : string.CompareOrdinal(one.Who, turn.Who) > 0);
        next.Insert(place < 0 ? next.Count : place, turn);
    }

    /// <summary>
    /// The account that goes over. It is the one they have, with as much left out as they leave out, or else a lie. Whoever tells the same lie again tells the same one, as exactly and as surely as they say it this time.
    /// </summary>
    private Account Given(string teller, Account known, Account said)
    {
        Account same = said with { Number = known.Number, Began = known.Began };
        if (IsPartOf(same, known)) return same;
        if (lies.Find(one => one.Teller == teller && one.Instead == known.Number && IsTheSame(one.Account, said)) is Lie before)
            return said with { Number = before.Account.Number, Began = before.Account.Began };
        Account made = knowledge.Retells(said, teller);
        lies.Add(new(teller, known.Number, made));
        return made;
    }

    // Not by how exactly they still know it, for that fades meanwhile.
    private static bool IsTheSame(Account one, Account other) => (one.Matter, one.What, one.Who, one.By, one.Much, one.Where) == (other.Matter, other.What, other.Who, other.By, other.Much, other.Where);

    /// <summary>Whether an account says nothing that isn't in another. It may know less exactly when and where, and be less sure.</summary>
    private static bool IsPartOf(Account part, Account whole) =>
        part.Matter == whole.Matter && part.What == whole.What && part.Happening == whole.Happening && part.At == whole.At && part.GiveOrTake >= whole.GiveOrTake && part.Sure <= whole.Sure
        && (part.Who is null || part.Who == whole.Who) && (part.By is null || part.By == whole.By) && (part.Much is null || part.Much == whole.Much)
        && (part.Where is null || part.Where == whole.Where && part.Within >= whole.Within);
}
