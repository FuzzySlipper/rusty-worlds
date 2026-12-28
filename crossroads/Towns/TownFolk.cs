using RustyWorlds.Actors;
using RustyWorlds.Days;
using RustyWorlds.Noticing;
using RustyWorlds.Telling;
using RustyWorlds.Towns;

namespace Crossroads.Towns;

/// <summary>Somebody from the farms who is in the village.</summary>
/// <param name="Number">Which one of them.</param>
/// <param name="Leaves">Whether they are on their way home.</param>
/// <param name="For">Of whom they want to know how they are, or null when they come to trade.</param>
internal sealed record Visitor(int Number, bool Leaves, string? For);

/// <summary>What a save has of the farms.</summary>
/// <param name="Visitors">Who is in the village.</param>
/// <param name="Rumours">What is said on the farms, and who has come out of the number.</param>
/// <param name="Came">Who has come to see how somebody is, and after which shot.</param>
internal sealed record FolkSave(IReadOnlyList<Visitor> Visitors, RumourState Rumours, IReadOnlyList<string> Came);

/// <summary>
/// Three hundred people on the farms round about, who are only a number. One of them after another comes to the village for a part of the day, always the same one at the same hour, stands about the well and is somebody for as long.
/// <para>What they have heard there they tell at home, and then it is talked about on the farms (<see cref="Telling.Rumours"/>). Whoever has kin in the village hears of it by name when something happens to them, minds it, and comes to see how
/// they are. Half of the others who know of a shot rather stay away for a day.</para>
/// </summary>
internal sealed class TownFolk : IRumourRules
{
    /// <summary>What the farms are called in the record of what people know, and as a herd in the ledger.</summary>
    internal const string Farms = "the farms";
    internal const int Many = 300;

    // For how many hours they stay away or come to see somebody after a shot.
    private const double StaysAway = 24, Sees = 72;

    private static readonly string[] given = ["Tam", "Wil", "Nan", "Hob", "Meg", "Rafe", "Sib", "Jory", "Alys", "Dunn", "Peg", "Cole", "Ivy", "Ned", "Maud"];
    private static readonly string[] farms = ["Birch", "Marsh", "Hollow", "Ridge", "Ford", "Heath", "Thorn", "Brook", "Combe", "Larch", "Stile", "Moss", "Fallow", "Reed", "Croft", "Dale", "Elder", "Garth", "Holt", "Weir"];
    private static readonly Dictionary<string, int> numbers = Enumerable.Range(0, Many).ToDictionary(NameOf);

    private readonly TownLife life;
    private readonly List<Visitor> visitors = [];
    private readonly List<string> came = [];
    private readonly Dictionary<ActorId, int> known = [];
    private readonly ActorId?[] ids = new ActorId?[Many];

    /// <param name="life">The village they come to.</param>
    /// <param name="knows">What everybody knows.</param>
    internal TownFolk(TownLife life, Knowledge knows)
    {
        this.life = life;
        life.Ledger.KnowHerd(Farms, Many);
        Rumours = new Rumours(this, knows, (who, learned, at) =>
        {
            // Whoever is at home minds it, and does nothing about it for now.
            if (life.People.Any(one => life.NameOf(one) == who)) life.Answers.Reaches(Find(who)!.Value, learned, at);
            else life.Feelings.Feelings.Learns(who, learned.Account.Matter, at);
        });
    }

    internal Rumours Rumours { get; }

    /// <summary>Whether any of them come. A test that counts the villagers alone leaves it off.</summary>
    internal bool Comes { get; set; }

    /// <summary>Who is in the village now.</summary>
    internal IReadOnlyList<Visitor> Visitors => visitors;

    internal static string NameOf(int number) => $"{given[number % given.Length]} {farms[number / given.Length]}";

    /// <summary>Somebody from the farms by their name, or null.</summary>
    internal ActorId? Find(string name) => numbers.TryGetValue(name, out int number) ? Know(number) : null;
    internal string? NameOf(ActorId who) => known.TryGetValue(who, out int number) ? NameOf(number) : null;
    internal Visitor? VisitorOf(ActorId who) => known.TryGetValue(who, out int number) ? visitors.Find(one => one.Number == number) : null;

    /// <summary>How bold one of them is, or null for somebody else.</summary>
    internal double? BoldnessOf(ActorId who) => known.TryGetValue(who, out int number) ? .1 + number * 37 % 81 / 100.0 : null;

    /// <summary>Whether two are kin, one of them on the farms and the other in the village.</summary>
    internal bool IsKin(string who, string other) => numbers.TryGetValue(who, out int number) ? KinOf(number) == other : numbers.TryGetValue(other, out number) && KinOf(number) == who;

    // Two on the farms for each of the twelve.
    private static string? KinOf(int number) => number % 25 is 3 or 14 && number / 25 < TownLife.Names.Count ? TownLife.Names[number / 25] : null;

    // It is asked in every step while somebody walks home.
    private ActorId Know(int number)
    {
        if (ids[number] is ActorId its) return its;
        ActorId who = life.Ledger.Know(ActorOrigin.Born(Farms, (ulong)number));
        (known[who], ids[number]) = (number, who);
        return who;
    }

    // Who comes and goes.

    /// <summary>A part of the day begins. Whoever was there goes home, and another comes.</summary>
    internal void BeginPart()
    {
        double now = life.Clock.Now;
        foreach (Visitor one in visitors.ToArray())
        {
            if (!IsFree(one)) continue;
            // Near the player they walk, and when they haven't got out by the next part nobody waits for them any longer.
            if (one.Leaves || !life.Answers.IsBodily) GoesHome(one);
            else visitors[visitors.IndexOf(one)] = one with { Leaves = true };
        }
        if (!Comes || visitors.Count(one => !one.Leaves) > 0 || TownDay.At(now).Part is DayPart.Morning or DayPart.Night) return;
        Visitor next = Next(now);
        life.Feelings.Feelings.SettleAt(now);
        Rumours.ComesOut(NameOf(next.Number), Farms, now);
        // What they have heard long ago has faded by now.
        life.Feelings.Feelings.SettleAt(now);
        visitors.Add(next);
        life.Comes(Know(next.Number), NameOf(next.Number));
    }

    /// <summary>First whoever wants to see how their own are, and otherwise one of the many who doesn't stay away.</summary>
    private Visitor Next(double now)
    {
        foreach (Rumour one in Rumours.Of(Farms, now))
            if (now - one.At < Sees && one.Learned.Account.Who is string hit)
                foreach (string kin in one.Concerns)
                    if (IsKin(kin, hit) && Rumours.HearsAt(one, kin) <= now && !IsThere(kin) && !came.Contains(Trip(kin, one)))
                    {
                        came.Add(Trip(kin, one));
                        return new(numbers[kin], false, hit);
                    }
        ulong word = unchecked((ulong)(long)Math.Round(TownDay.Began(now) * 2) * 0x9E3779B97F4A7C15);
        int number = (int)((word >> 33) % Many);
        while (IsThere(NameOf(number)) || Avoids(NameOf(number), now)) number = (number + 1) % Many;
        return new(number, false, null);

        static string Trip(string kin, Rumour one) => $"{kin}, {one.Learned.Account.Matter}";
    }

    private bool IsThere(string name) => visitors.Exists(one => NameOf(one.Number) == name);

    /// <summary>Whether somebody stays away from the village for what they have heard of it. It is worked out from their name, and so it is the same whether or not anybody asks.</summary>
    internal bool Avoids(string name, double now) => Rumours.Of(Farms, now).Any(one => now - one.At < StaysAway && Rumours.HearsAt(one, name) <= now && Rumours.IsAmong(name, one.Learned.Account.Matter, .5));

    /// <summary>Whether they can go. Whoever lies there, or has set out for something, stays for now.</summary>
    private bool IsFree(Visitor one) => life.Answers.IsUp(Know(one.Number)) && !life.Answers.HasSetOut(Know(one.Number));

    /// <summary>One step with the player near: whoever has come to the way out is gone.</summary>
    internal void Step()
    {
        for (int i = visitors.Count - 1; i >= 0; i--)
            if (visitors[i].Leaves && IsFree(visitors[i]) && life.IsAtWayOut(Know(visitors[i].Number))) GoesHome(visitors[i]);
    }

    /// <summary>The player is no longer near, and whoever was on the way home is there. Whoever can't go yet does so at the next part of the day at which they can.</summary>
    internal void GoAway()
    {
        foreach (Visitor one in visitors.Where(one => one.Leaves && IsFree(one)).ToArray()) GoesHome(one);
    }

    /// <summary>They tell at home what they have heard in the village, and are one of the many again if nothing else has happened to them.</summary>
    private void GoesHome(Visitor one)
    {
        (string name, ActorId who, double now) = (NameOf(one.Number), Know(one.Number), life.Clock.Now);
        life.Talk.Leaves(who);
        if (life.Answers.TakesIn) life.Talk.Talk.Tell(name, Farms, now);
        visitors.Remove(one);
        life.Goes(who);
        // Whoever has anything of their own with the player stays somebody.
        if (life.Feelings.Feelings.Why(name, "player", now).All(why => why is { Settled: null, How: not null }) && Rumours.GoesBack(name, now)) life.Feelings.Feelings.Forget(name, now);
        life.Asking.Conversations.Forget(name);
    }

    /// <summary>The line of a day for whoever comes from the farms.</summary>
    internal Stay? Stays(ActorId who, double at)
    {
        if (life.Town is not Town here || VisitorOf(who) is not Visitor visitor) return null;
        double until = TownDay.At(at).Until;
        if (visitor.Leaves) return new("goes home to the farms", Ends.When("they are out of the village", until)) { Where = Whereabouts.At(life.WayOut) };
        return new(visitor.For is string whom ? $"has come from the farms to see how {whom} is" : "has come from the farms", Ends.On(until)) { InTown = new(here.Name, [new(Good.Stand, Near: life.Laid!.Middle), new(Good.Seat)]) };
    }

    // What is said there.

    /// <summary>The farms have heard something.</summary>
    internal void Learns(Learned learned, double at) => Rumours.Learns(Farms, learned, at);

    Spread IRumourRules.Spreads(string place, Learned learned) => learned.Account.Who is null ? new(12, .4, 7 * TownDay.Hours) : new(5, .9, 14 * TownDay.Hours);
    IEnumerable<string> IRumourRules.Concerns(string place, Learned learned) => numbers.Keys.Where(one => learned.Account.Who is string hit && IsKin(one, hit) || learned.Account.By is string by && IsKin(one, by));
    double IRumourRules.Moment(double at) => TownAnswers.Seconds(at);

    /// <summary>What is said on the farms, how far it has got, and who of them is somebody.</summary>
    internal IEnumerable<string> Tells()
    {
        double now = life.Clock.Now;
        foreach (Rumour one in Rumours.Of(Farms, now))
        {
            int heard = numbers.Keys.Count(who => Rumours.HearsAt(one, who) <= now), away = now - one.At < StaysAway ? numbers.Keys.Count(who => Rumours.HearsAt(one, who) <= now && Rumours.IsAmong(who, one.Learned.Account.Matter, .5)) : 0;
            yield return $"{one.Learned.Account.What}{(one.Learned.Account.By is string by ? $", by {(by == "player" ? "you" : by)}" : "")}: from {one.Learned.From}, since {life.SaysDay(one.At)}. {heard} of {Many} have heard of it{(away > 0 ? $", and {away} of them stay away for it" : "")}.";
        }
        if (Rumours.People.Count > 0) yield return $"By name: {string.Join(", ", Rumours.People.Select(one => $"{one.Who}{(visitors.Find(its => NameOf(its.Number) == one.Who) is Visitor here ? here.Leaves ? " (on the way home)" : " (in the village)" : "")}"))}.";
    }

    // Moving, and saving.

    /// <summary>The twelve live somewhere else from now on, and nothing is said of them on the farms there.</summary>
    internal void MoveOut()
    {
        foreach (Visitor one in visitors.ToArray())
        {
            life.Talk.Leaves(Know(one.Number));
            life.Answers.Forget(Know(one.Number));
            life.Goes(Know(one.Number));
        }
        visitors.Clear();
        came.Clear();
        foreach (OutOfMany one in Rumours.People) life.Answers.Forget(Find(one.Who)!.Value);
        foreach (string name in Rumours.People.Select(one => one.Who).Append(Farms))
        {
            life.Answers.Knows.Forget(name);
            life.Feelings.Feelings.Forget(name, life.Clock.Now);
        }
        Rumours.Restore(new([], []));
    }

    internal FolkSave Save() => new([.. visitors], Rumours.Read(life.Clock.Now), [.. came]);

    /// <summary>Who is there goes on from a save. Say it before anybody is asked where they would be.</summary>
    internal void GoOn(FolkSave saved)
    {
        Rumours.Restore(saved.Rumours);
        came.AddRange(saved.Came);
        foreach (OutOfMany one in saved.Rumours.People) Find(one.Who);
        foreach (Visitor one in saved.Visitors)
        {
            visitors.Add(one);
            life.Comes(Know(one.Number), NameOf(one.Number));
        }
    }
}
