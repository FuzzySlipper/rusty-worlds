using RustyWorlds.Actors;
using RustyWorlds.Minding;
using RustyWorlds.Noticing;

namespace Crossroads.Towns;

/// <summary>
/// What the people of a town hold against whoever fired a shot, and what one can do about it. That a feeling has reasons, fades and can be settled is Worlds' (<see cref="Feelings"/>).
/// <para>They mind it from when they learn who it was, and whom it hit counts: whoever was hit never forgets it, those who share a house with them do after a month, and the others after five days. Whoever is against the player turns away from
/// them. One can help up whoever lies there, and say that one is sorry.</para>
/// </summary>
internal sealed class TownFeelings : IFeelingRules
{
    // What it counts for that somebody shares the house, that one of their own is hit, that any other is, and that nobody is.
    private const double SameHouse = 6, Neighbour = -3, Nobody = -1, Myself = -8, Kindness = 4;

    // Below this somebody is a foe, and from there on a friend. Those of a house are neither: they are at home.
    private const double Foe = -5, Friend = 7;

    // How frightening it is for the boldest and for the most timid, and from when on it shows.
    private const double Frightens = 2, Timid = 4, Shows = 4;

    // For how many days they mind it, and how long after it whoever minds it much won't hear of it that one is sorry, in hours.
    private const double KinFor = 30, OthersFor = 5, NobodyFor = 2, KindnessFor = 20, TooSoon = 12;

    // From this weight on a word isn't enough at once.
    private const double Much = -5;


    private readonly TownLife life;
    private readonly TownDay day;
    private readonly TownAnswers answers;

    /// <param name="life">The people, and the town they live in.</param>
    /// <param name="day">Who lives where.</param>
    /// <param name="answers">What they know, and what they do about it.</param>
    internal TownFeelings(TownLife life, TownDay day, TownAnswers answers)
    {
        (this.life, this.day, this.answers) = (life, day, answers);
        // The ledger's word for it follows from here, and nobody else changes it.
        Feelings = new Feelings(this, answers.Knows, (who, toward, attitude, _) =>
        {
            if (Find(who) is ActorId one && Find(toward) is ActorId other) life.Ledger.Hold(one, other, attitude);
        });
    }

    internal Feelings Feelings { get; }

    /// <summary>They live somewhere else from now on, and have forgotten all of it.</summary>
    internal void MoveOut()
    {
        foreach (ActorId who in life.People) Feelings.Forget(life.NameOf(who), life.Clock.Now);
    }

    // What they feel.

    Felt? IFeelingRules.Feels(string who, Learned learned, Feelings feelings, double at)
    {
        Account account = learned.Account;
        if (!TownAnswers.IsOfShot(account) || account.By is not string by || by == who || Find(who) is not ActorId one) return null;
        string so = by == "player" ? "you" : by;
        double fear = Frightens + (1 - answers.BoldnessOf(one)) * Timid;
        if (account.Who is not string hit) return new(by, $"{so} fired a shot in the village", Nobody, fear / 2, NobodyFor * TownDay.Hours);
        if (hit == who) return new(by, $"{so} shot me", Myself, fear);
        bool isKin = feelings.Of(who, hit, at).Liking >= SameHouse;
        return new(by, $"{so} shot {hit}", isKin ? Neighbour - SameHouse / 2 : Neighbour, fear, (isKin ? KinFor : OthersFor) * TownDay.Hours);
    }

    Feeling IFeelingRules.Usual(string who, string toward) =>
        life.Folk.IsKin(who, toward) || Find(who) is ActorId one && Find(toward) is ActorId other && day.HomeOf(one) is int home && day.HomeOf(other) == home ? new(SameHouse, 0) : default;

    Limits IFeelingRules.Limits(string who, string toward) => new(Foe, Friend);
    double IFeelingRules.Moment(double at) => TownAnswers.Seconds(at);

    // What it leads to.

    /// <summary>What somebody who is against the player says instead of an answer, or null for anybody else.</summary>
    internal string? TurnsAway(ActorId who)
    {
        if (life.Ledger.Holds(who, life.Player) != Attitude.Hostile) return null;
        string name = life.NameOf(who);
        return $"{name} turns away. \"{Sentence(Against(name)[0])}. I have nothing to say to you.\"";
    }

    /// <summary>Whether somebody shows that they are afraid of the player.</summary>
    internal string Shrinks(ActorId who) => FearOf(who) >= Shows ? $" {life.NameOf(who)} keeps away from you." : "";

    /// <summary>Whether the player has fired at all.</summary>
    internal bool HasFired
    {
        get
        {
            foreach (Shot one in answers.Shots) if (one.By == life.Player) return true;
            return false;
        }
    }

    /// <summary>The player helps up whoever lies there.</summary>
    /// <returns>Null when it is done, or why it came to nothing.</returns>
    internal string? Helps(ActorId who)
    {
        if (answers.HelpUp(who) is not Shot shot) return "They can't be helped up.";
        string name = life.NameOf(who);
        Feelings.Feels(name, $"help {shot.Number}", new("player", "you helped me up", Kindness, 0, KindnessFor * TownDay.Hours), life.Clock.Now);
        life.Says(who, $"You help {name} up.");
        return null;
    }

    /// <summary>The player says that they are sorry.</summary>
    /// <returns>What comes of it.</returns>
    internal string SaysSorry(ActorId who)
    {
        (string name, double at) = (life.NameOf(who), life.Clock.Now);
        Cause[] against = Against(name);
        if (against.Length == 0) return $"{name} looks at you. \"What for?\"";
        if (at - against.Max(one => one.Since) < TooSoon && against[0].Liking <= Much && !Feelings.Why(name, "player", at).Any(one => one.IsFor))
            return $"{name} shakes their head. \"{Sentence(against[0])}. Not today.\"";
        Feelings.Settle(name, "player", "you said that you were sorry", at);
        return $"{name} nods. \"{Sentence(against[0])}. Let it be, then.\"";
    }

    /// <summary>What somebody has against the player that isn't settled, the weightiest first.</summary>
    internal Cause[] Against(string name) => [.. Feelings.Why(name, "player", life.Clock.Now).Where(one => one is { Settled: null, IsFor: false })];

    /// <summary>Something that speaks for the player, or that is settled, whatever weighs more. Null when there is nothing.</summary>
    internal Cause? For(string name) => Feelings.Why(name, "player", life.Clock.Now).FirstOrDefault(one => one.IsFor || one.Settled is not null);

    internal double FearOf(ActorId who) => Feelings.Of(life.NameOf(who), "player", life.Clock.Now).Fear;

    /// <summary>What it was, as the beginning of a sentence.</summary>
    internal static string Sentence(Cause one) => char.ToUpperInvariant(one.What[0]) + one.What[1..];
    private ActorId? Find(string name) => name == "player" ? life.Player : answers.Find(name) ?? life.Folk.Find(name);

    /// <summary>What everybody feels about the player, a line for each who feels anything.</summary>
    internal IEnumerable<string> Tells()
    {
        double at = life.Clock.Now;
        foreach (ActorId who in life.People)
        {
            string name = life.NameOf(who);
            if (Feelings.Why(name, "player", at) is not { Count: > 0 } why) continue;
            Feeling now = Feelings.Of(name, "player", at);
            yield return FormattableString.Invariant($"{name}: liking {now.Liking:0.#}, fear {now.Fear:0.#}{(life.Ledger.Holds(who, life.Player) == Attitude.Hostile ? ", against you" : "")}, for {string.Join(", ", why.Select(Told))}");
        }

        static string Told(Cause one) => $"{one.What}{(one.From is string from ? $" (from {from})" : "")}{(one.Settled is string by ? $" (settled: {by})" : "")}";
    }
}
