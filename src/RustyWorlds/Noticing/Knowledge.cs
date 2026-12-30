using System.Runtime.InteropServices;
using RustyWorlds.Actors;

namespace RustyWorlds.Noticing;

/// <summary>What a game decides about what is remembered, and how it is said.</summary>
public interface IKnowingRules
{
    /// <summary>
    /// After how many seconds of the game's clock somebody has forgotten this, counted from when they last had it before them. It gets
    /// vaguer until then. What stands on paper lasts for ever: <see cref="double.PositiveInfinity"/>. It has to give the same answer
    /// each time, or a night in one go would come out differently from a night in pieces.
    /// </summary>
    double Lasts(string holder, Learned learned);

    /// <summary>How sure somebody is at most who has an account from another. What stands somewhere they take as it stands, and of what they are told they are a little less sure.</summary>
    Sure Trusts(string holder, string from, Account account, How how) => how == How.Read || account.Sure == Sure.Hardly ? account.Sure : account.Sure - 1;

    /// <summary>How many things somebody can know. When there are more, what weighs least goes first.</summary>
    int Most(string holder) => 30;

    /// <summary>How much something matters to them. Of two that weigh the same, the one they had before them longest ago goes first.</summary>
    float Weighs(string holder, Learned learned) => 0;

    /// <summary>How fast what an account is about could have moved on since, in metres a second: 0 for a house, a walk for a thief.</summary>
    float Moves(Account account) => 0;

    /// <summary>By how many metres they are out about a place by the time that they have nearly forgotten it.</summary>
    float Blurs(Account account) => 50;

    /// <summary>What a holder or anybody named in an account is called.</summary>
    string Name(string id) => id;

    /// <summary>A moment of the game's clock in words.</summary>
    string Time(double at) => $"{at.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} s";

    /// <summary>What an account says, in half a sentence without an end: "a delivery has arrived".</summary>
    string Say(Account account) => $"{account.Matter}: {account.What}";
}

/// <summary>
/// What everybody knows: people, animals, and also a board, a letter or a town. Each of them is a holder and has a name, for
/// somebody in the scene their <see cref="Playing.Thing.Id"/>.
/// <para>What somebody knows doesn't change when the world does. It changes when more reaches them, and it fades. How far it has faded
/// is worked out when somebody asks, from the time alone, so it doesn't matter how often that is or how time is cut up.</para>
/// <para>Nothing here draws a conclusion. Whoever puts two things together has <see cref="How.Reasoned"/>, and that is the game's.</para>
/// </summary>
public sealed class Knowledge(IKnowingRules rules)
{
    private readonly Dictionary<string, List<Entry>> holders = new(StringComparer.Ordinal);
    private long count;

    /// <summary>One thing that somebody knows. What they have before them all the time is only marked here, and makes nothing new.</summary>
    private sealed class Entry(Learned learned)
    {
        internal Learned Learned = learned;
        internal double At = learned.Account.At, Fresh = learned.Fresh;
        internal Spot? Where = learned.Account.Where;

        internal Learned Whole => At == Learned.Account.At && Fresh == Learned.Fresh && Where == Learned.Account.Where ? Learned
            : Learned = Learned with { Fresh = Fresh, Account = Learned.Account with { At = At, Where = Where } };
    }

    public IKnowingRules Rules => rules;

    /// <summary>Everybody and everything that has ever known something.</summary>
    public IEnumerable<string> Holders => holders.Keys;

    /// <summary>
    /// Somebody takes something in themselves, or puts it together. The account gets its number here, and begins with them. Of a
    /// happening they keep the better of what they saw and heard. Of anything else the newer takes the place of the older if it says the
    /// same word, and stands beside it if it doesn't.
    /// </summary>
    /// <param name="holder">Who that is.</param>
    /// <param name="account">What reached them of it, and no more.</param>
    /// <param name="how">Which way it did.</param>
    /// <param name="at">When, by the game's clock.</param>
    public Learned Learns(string holder, Account account, How how, double at)
    {
        ArgumentException.ThrowIfNullOrEmpty(holder);
        ArgumentNullException.ThrowIfNull(account);
        if (how >= How.Read) throw new ArgumentException($"What was read or told comes from somebody, so it goes to {nameof(Hears)}.", nameof(how));
        List<Entry> its = Its(holder);
        Entry? same = null;
        foreach (Entry one in its)
        {
            Account had = one.Learned.Account;
            if (had.Began == holder && had.Matter == account.Matter && had.Happening == account.Happening && (account.Happening is not null || had.What == account.What) && !IsGone(holder, one, at)) same = one;
        }
        if (same is null) return Add(holder, its, new(account with { Number = ++count, Began = holder }, how, at), at);
        Learned was = same.Whole;
        if (account.Happening is null ? account.At < was.Account.At : (account.Sure, account.Tells).CompareTo((was.Account.Sure, was.Account.Tells)) <= 0) return was;
        Learned now = new(account with { Number = was.Account.Number, Began = holder }, how, was.Since) { Fresh = at };
        (same.Learned, same.At, same.Fresh, same.Where) = (now, now.Account.At, at, now.Account.Where);
        return now;
    }

    /// <summary>
    /// They still have before them what they know, and where it is now. Of a happening they keep when and where it was. It makes nothing new, so it can be said at every look. False once they
    /// have forgotten it.
    /// </summary>
    /// <param name="holder">Who that is.</param>
    /// <param name="number">The <see cref="Account.Number"/> of what they know of it.</param>
    /// <param name="at">Now, by the game's clock.</param>
    /// <param name="where">Where it is by now, or null when that hasn't changed.</param>
    public bool Keeps(string holder, long number, double at, Spot? where = null)
    {
        if (!holders.TryGetValue(holder, out List<Entry>? its)) return false;
        foreach (Entry one in its)
        {
            if (one.Learned.Account.Number != number) continue;
            one.Fresh = at;
            // What happened at one moment happened then, however long they look at what came of it.
            if (one.Learned.Account.Happening is null) (one.At, one.Where) = (at, where ?? one.Where);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Somebody is told something, or reads it. They get an entry of their own, with nothing in it that isn't in the account, and are never
    /// surer of it than that says. What the teller knows stays as it is. Null when it tells them nothing new, because they have this
    /// account already or it began with them: the same word heard twice is still one.
    /// </summary>
    /// <param name="holder">Who is told. A letter is told by whoever writes it.</param>
    /// <param name="from">Who tells it, or where it stands.</param>
    /// <param name="account">What is handed over: what the teller knows, or something else (<see cref="Retells"/>).</param>
    /// <param name="how"><see cref="How.Told"/> or <see cref="How.Read"/>.</param>
    /// <param name="at">When, by the game's clock.</param>
    public Learned? Hears(string holder, string from, Account account, How how, double at)
    {
        ArgumentException.ThrowIfNullOrEmpty(holder);
        ArgumentException.ThrowIfNullOrEmpty(from);
        ArgumentNullException.ThrowIfNull(account);
        if (how < How.Read) throw new ArgumentException($"What somebody takes in themselves goes to {nameof(Learns)}.", nameof(how));
        if (account.Number == 0) throw new ArgumentException($"This account began with nobody. It comes from {nameof(Learns)} or {nameof(Retells)}.", nameof(account));
        if (account.Began == holder) return null;
        Sure trusts = rules.Trusts(holder, from, account, how);
        Learned told = new(account with { Sure = trusts < account.Sure ? trusts : account.Sure }, how, at) { From = from };
        List<Entry> its = Its(holder);
        foreach (Entry one in its)
        {
            if (one.Learned.Account.Number != account.Number || IsGone(holder, one, at)) continue;
            Account had = one.Whole.Account;
            if (account.At <= had.At && account.Tells <= had.Tells) return null;
            (one.Learned, one.At, one.Fresh, one.Where) = (told, told.Account.At, at, told.Account.Where);
            return told;
        }
        return Add(holder, its, told, at);
    }

    /// <summary>
    /// Makes an account that says something else than the teller knows: a lie, or a guess given out as the truth. It has a number of its own
    /// and begins with them. Leaving something out needs none of this: that is the same account with a null in it.
    /// </summary>
    public Account Retells(Account changed, string teller)
    {
        ArgumentNullException.ThrowIfNull(changed);
        ArgumentException.ThrowIfNullOrEmpty(teller);
        return changed with { Number = ++count, Began = teller };
    }

    /// <summary>What somebody knows at this moment, as far as it hasn't faded, in the order in which they learned it.</summary>
    public IReadOnlyList<Learned> Of(string holder, double at)
    {
        List<Learned> all = [];
        if (holders.TryGetValue(holder, out List<Entry>? its))
            foreach (Entry one in its) if (Faded(holder, one.Whole, at) is Learned still) all.Add(still);
        return all;
    }

    /// <summary>What somebody knows about one matter at this moment, as far as it hasn't faded, appended into <paramref name="into"/>.</summary>
    public void OfMatter(string holder, string matter, double at, List<Learned> into)
    {
        ArgumentNullException.ThrowIfNull(into);
        if (!holders.TryGetValue(holder, out List<Entry>? its)) return;
        ReadOnlySpan<Entry> entries = CollectionsMarshal.AsSpan(its);
        for (int i = 0; i < entries.Length; i++)
        {
            Entry one = entries[i];
            if (!string.Equals(one.Learned.Account.Matter, matter, StringComparison.Ordinal)) continue;
            if (Faded(holder, one.Whole, at) is Learned still) into.Add(still);
        }
    }

    internal delegate void MatterVisitor<TState>(ref TState state, Learned learned, double accountAt, double freshAt, double fadedGiveOrTake, Sure fadedSure);

    /// <summary>Visits every unfaded entry <paramref name="holder"/> holds on <paramref name="matter"/> without allocating.</summary>
    internal void ForMatter<TState>(string holder, string matter, double at, ref TState state, MatterVisitor<TState> visit)
    {
        if (!holders.TryGetValue(holder, out List<Entry>? its)) return;
        ReadOnlySpan<Entry> entries = CollectionsMarshal.AsSpan(its);
        for (int i = 0; i < entries.Length; i++)
        {
            Entry one = entries[i];
            Account was = one.Learned.Account;
            if (!string.Equals(was.Matter, matter, StringComparison.Ordinal)) continue;
            double lasts = rules.Lasts(holder, one.Learned), age = Math.Max(0, at - one.Fresh);
            if (age >= lasts) continue;
            double share = double.IsPositiveInfinity(lasts) ? 0 : age / lasts;
            double off = Math.Max(was.GiveOrTake, age * share);
            Sure sure = share < .5 || was.Sure == Sure.Hardly ? was.Sure : share < .9 ? was.Sure - 1 : Sure.Hardly;
            visit(ref state, one.Learned, one.At, one.Fresh, off, sure);
        }
    }

    /// <summary>Returns the faded form of one known entry by account number, or null when gone.</summary>
    internal Learned? FadedByNumber(string holder, long number, double at)
    {
        if (!holders.TryGetValue(holder, out List<Entry>? its)) return null;
        ReadOnlySpan<Entry> entries = CollectionsMarshal.AsSpan(its);
        for (int i = 0; i < entries.Length; i++)
            if (entries[i].Learned.Account.Number == number && Faded(holder, entries[i].Whole, at) is Learned still) return still;
        return null;
    }

    /// <summary>
    /// What somebody takes to be so. If there is anything they are certain of, they leave aside what they hardly believe. Of the rest the
    /// one counts that tells of the latest time, whenever they came to hear of it. Of the same time it is the one they are surest of, and
    /// what they took in themselves comes before what they were told.
    /// </summary>
    public Weighed GoesBy(string holder, string matter, double at)
    {
        List<Learned> all = [.. Of(holder, at).Where(one => one.Account.Matter == matter)];
        if (all.Count == 0) return new(null, []);
        all.Sort((one, other) => (other.Account.At, one.Since, one.Account.Number).CompareTo((one.Account.At, other.Since, other.Account.Number)));
        List<Learned> counts = all.Exists(one => one.Account.Sure == Sure.Certain) ? all.FindAll(one => one.Account.Sure != Sure.Hardly) : all;
        Learned last = counts[0], goes = last;
        foreach (Learned one in counts)
            if (last.Account.At - one.Account.At <= last.Account.GiveOrTake + one.Account.GiveOrTake && (one.Account.Sure, one.Own).CompareTo((goes.Account.Sure, goes.Own)) > 0) goes = one;
        all.Remove(goes);
        return new(goes, all);
    }

    /// <summary>
    /// Everybody who still knows of a happening, each below whoever they have it from. A false account of it is among them, below whoever made it
    /// up, if that one knows of it too.
    /// </summary>
    public IReadOnlyList<Followed> Follow(long happening, double at)
    {
        List<(string Holder, Learned Learned)> all = [];
        foreach (string holder in holders.Keys)
            foreach (Learned one in Of(holder, at)) if (one.Account.Happening == happening) all.Add((holder, one));
        all.Sort((one, other) =>
        {
            int first = (one.Learned.Since, one.Learned.Account.Number).CompareTo((other.Learned.Since, other.Learned.Account.Number));
            return first != 0 ? first : string.CompareOrdinal(one.Holder, other.Holder);
        });
        List<Followed> followed = [];
        bool[] done = new bool[all.Count];
        for (int i = 0; i < all.Count; i++) if (Before(i) < 0) Put(i, 0);
        // Two who have it from one another, because one of them had forgotten it in between.
        for (int i = 0; i < all.Count; i++) if (!done[i]) Put(i, 0);
        return followed;

        void Put(int which, int deep)
        {
            done[which] = true;
            followed.Add(new(all[which].Holder, all[which].Learned, deep));
            for (int i = 0; i < all.Count; i++) if (!done[i] && Before(i) == which) Put(i, deep + 1);
        }

        // Whom they have it from, if that one still knows this account, or else whatever they who made it up know of it.
        int Before(int which)
        {
            Learned its = all[which].Learned;
            if (its.From is null) return -1;
            int made = -1;
            for (int i = 0; i < all.Count; i++)
            {
                if (i == which || all[i].Holder != its.From) continue;
                if (all[i].Learned.Account.Number == its.Account.Number) return i;
                if (made < 0 && its.Account.Began == its.From) made = i;
            }
            return made;
        }
    }

    /// <summary>Somebody knows nothing any more, such as one who is dead or a notice that has been torn down.</summary>
    public void Forget(string holder) => holders.Remove(holder);

    /// <summary>For a save. What has been forgotten by then isn't in it.</summary>
    public KnowledgeState Read(double at)
    {
        List<Knows> kept = [];
        foreach ((string holder, List<Entry> its) in holders)
        {
            its.RemoveAll(one => IsGone(holder, one, at));
            if (its.Count > 0) kept.Add(new(holder, [.. its.Select(one => one.Whole)]));
        }
        return new(count, kept);
    }

    /// <summary>Goes on from a save.</summary>
    public void Restore(KnowledgeState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        holders.Clear();
        foreach (Knows one in state.Holders) holders.Add(one.Holder, [.. one.Learned.Select(learned => new Entry(learned))]);
        count = state.Count;
    }

    private List<Entry> Its(string holder) => CollectionsMarshal.GetValueRefOrAddDefault(holders, holder, out _) ??= [];

    private Learned Add(string holder, List<Entry> its, Learned learned, double at)
    {
        its.Add(new(learned));
        if (its.Count <= rules.Most(holder)) return learned;
        its.RemoveAll(one => IsGone(holder, one, at));
        while (its.Count > rules.Most(holder))
        {
            Entry least = its[0];
            foreach (Entry one in its)
                if ((rules.Weighs(holder, one.Whole), one.Fresh).CompareTo((rules.Weighs(holder, least.Whole), least.Fresh)) < 0) least = one;
            its.Remove(least);
        }
        return learned;
    }

    private bool IsGone(string holder, Entry one, double at) => at - one.Fresh >= rules.Lasts(holder, one.Whole);

    /// <summary>What is left of it by now: a time less exact, a place less exact, and less sure of both. Nothing is put in the place of what is lost.</summary>
    private Learned? Faded(string holder, Learned one, double at)
    {
        double lasts = rules.Lasts(holder, one), age = Math.Max(0, at - one.Fresh);
        if (age >= lasts) return null;
        double share = double.IsPositiveInfinity(lasts) ? 0 : age / lasts;
        Account was = one.Account;
        double off = Math.Max(was.GiveOrTake, age * share);
        float within = was.Where is null ? was.Within : was.Within + (float)(rules.Moves(was) * Math.Max(0, at - was.At) + rules.Blurs(was) * share * share);
        Sure sure = share < .5 || was.Sure == Sure.Hardly ? was.Sure : share < .9 ? was.Sure - 1 : Sure.Hardly;
        return off == was.GiveOrTake && within == was.Within && sure == was.Sure ? one : one with { Account = was with { GiveOrTake = off, Within = within, Sure = sure } };
    }
}
