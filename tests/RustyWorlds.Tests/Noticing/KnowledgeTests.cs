using System.Numerics;
using System.Text.Json;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;

namespace RustyWorlds.Tests.Noticing;

/// <summary>People who forget within an hour and a half, a board that doesn't, and a clock that is said as one.</summary>
internal class Memory : IKnowingRules
{
    internal const double Long = 5400;
    internal int Room { get; set; } = 30;

    public double Lasts(string holder, Learned learned) => holder is "note" or "board" ? double.PositiveInfinity : Long;
    public int Most(string holder) => Room;
    public float Weighs(string holder, Learned learned) => learned.Account.What == "murder" ? 1 : 0;
    public float Moves(Account account) => account.Matter == "thief" ? 1.5f : 0;
    public string Name(string id) => $"the {id}";
    public string Time(double at) => TimeSpan.FromSeconds(at).ToString(@"hh\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture);
    public string Say(Account account) => account switch
    {
        { What: "empty" } => "the store is empty",
        { What: "delivery" } => "a delivery has arrived",
        { What: "shot" } => $"a shot, fired by {account.By ?? "somebody"}",
        _ => $"{account.Matter}: {account.What}",
    };
}

public sealed class KnowledgeTests
{
    private const double Counted = 9 * 3600 + 25 * 60, Rang = Counted + 200, Decides = Counted + 240;
    private static readonly JsonSerializerOptions Plain = new() { IncludeFields = true };
    private readonly Memory memory = new();
    private readonly Knowledge knows;

    public KnowledgeTests() => knows = new(memory);

    /// <summary>The clerk counts nothing, and what he wrote reaches the factor after the bells have rung for a delivery.</summary>
    private void TheClerksNote(bool rope)
    {
        Learned counted = knows.Learns("clerk", new("store", "empty") { Much = 0, At = Counted }, How.Saw, Counted);
        Learned written = knows.Hears("note", "clerk", counted.Account, How.Read, Counted)!;
        if (rope) knows.Learns("factor", new("store", "delivery") { At = Rang, Happening = 7 }, How.Heard, Rang + 2);
        Learned hangs = knows.Hears("board", "note", written.Account, How.Read, Decides - 20)!;
        knows.Hears("factor", "board", hangs.Account, How.Read, Decides);
    }

    [Fact]
    public void Of_two_reports_the_one_counts_that_tells_of_the_later_time_and_not_the_one_that_came_last()
    {
        TheClerksNote(rope: true);
        (Learned? goes, IReadOnlyList<Learned> others) = knows.GoesBy("factor", "store", Decides);
        Assert.Equal("delivery", goes!.Account.What);
        Assert.Equal("empty", Assert.Single(others).Account.What);
        Assert.Equal("09:28:20  a delivery has arrived. Heard it, 09:28:22. Certain. Though: 09:25:00  the store is empty. Read it, the board, 09:29:00, written by the clerk. Certain.",
            knows.Why("factor", "store", Decides));
    }

    [Fact]
    public void Who_goes_on_seeing_something_saw_it_from_then_on_and_not_before_it_happened()
    {
        Learned saw = knows.Learns("keeper", new("prowler", "somebody is out") { At = 600 }, How.Saw, 600);
        Assert.Equal("00:10:00  prowler: somebody is out. Saw it. Certain.", knows.Say(saw));
        knows.Keeps("keeper", saw.Account.Number, 1320);
        Assert.Equal("00:22:00  prowler: somebody is out. Saw it from 00:10:00 on. Certain.", knows.Tell("keeper", 1320)[0]);
        // Whoever has it from her was told once.
        knows.Hears("guard", "keeper", knows.Of("keeper", 1320)[0].Account, How.Told, 1330);
        Assert.Equal("00:22:00  prowler: somebody is out. Told by the keeper, 00:22:10. Fairly sure.", knows.Tell("guard", 1330)[0]);
    }

    /// <summary>She hears the bang and sees who lies there minutes later. It is one thing to her, and she hasn't seen it for all that time.</summary>
    [Fact]
    public void Whoever_heard_it_first_and_saw_it_later_is_not_said_to_have_seen_it_since()
    {
        knows.Learns("edda", new Account("shot", "a bang") { At = 600, Happening = 1, Sure = Sure.Fairly }, How.Heard, 600);
        knows.Learns("edda", new Account("shot", "Kaya lay there") { At = 1020, Happening = 1, Who = "kaya" }, How.Saw, 1020);
        Assert.Equal("00:17:00  shot: Kaya lay there. Saw it, and knew that there was something from 00:10:00 on. Certain.", Assert.Single(knows.Tell("edda", 1020)));
    }

    [Fact]
    public void Without_the_bells_they_go_by_the_best_they_have()
    {
        TheClerksNote(rope: false);
        Assert.Equal("empty", knows.GoesBy("factor", "store", Decides).Goes!.Account.What);
        Assert.Null(knows.GoesBy("storekeeper", "store", Decides).Goes);
        Assert.Equal("the storekeeper knows nothing of it.", knows.Why("storekeeper", "store", Decides));
    }

    [Fact]
    public void Of_the_same_moment_the_surer_counts_and_ones_own_eyes_come_before_hearsay()
    {
        knows.Learns("mara", new("shot", "guest") { At = 100, Sure = Sure.Fairly }, How.Saw, 100);
        Account sure = knows.Learns("brother", new("shot", "pedlar") { At = 100 }, How.Saw, 100).Account;
        knows.Hears("mara", "brother", sure, How.Told, 130);
        Assert.Equal("guest", knows.GoesBy("mara", "shot", 130).Goes!.Account.What);
        knows.Hears("mara", "board", knows.Learns("guard", new("shot", "smith") { At = 100 }, How.Saw, 100).Account, How.Read, 140);
        Assert.Equal("smith", knows.GoesBy("mara", "shot", 140).Goes!.Account.What);
        Assert.Equal(["guest", "pedlar"], knows.GoesBy("mara", "shot", 140).Others.Select(one => one.Account.What).Order());
    }

    [Fact]
    public void What_is_hardly_believed_never_beats_what_is_certain_whatever_time_it_tells_of()
    {
        knows.Learns("mara", new("bridge", "stands") { At = 100 }, How.Saw, 100);
        knows.Hears("mara", "pedlar", knows.Retells(new("bridge", "gone") { At = 900, Sure = Sure.Hardly }, "pedlar"), How.Told, 1000);
        Assert.Equal("stands", knows.GoesBy("mara", "bridge", 1000).Goes!.Account.What);
        // And three that beat one another in a circle, one for each reason, still have one answer.
        knows.Hears("mara", "smith", knows.Retells(new("bridge", "shaky") { At = 500 }, "smith"), How.Told, 1000);
        Assert.Equal("shaky", knows.GoesBy("mara", "bridge", 1000).Goes!.Account.What);
    }

    [Fact]
    public void Whoever_is_told_knows_no_more_than_the_account_and_is_a_little_less_sure()
    {
        Account saw = knows.Learns("mara", new("shot", "shot") { At = 100, By = "guest", Happening = 12 }, How.Saw, 100).Account;
        Learned brother = knows.Hears("brother", "mara", saw with { By = null }, How.Told, 160)!;
        Assert.Equal((null, Sure.Fairly, "mara", "mara", 160.0), (brother.Account.By, brother.Account.Sure, brother.From, brother.Account.Began, brother.Since));
        Assert.Equal("guest", Assert.Single(knows.Of("mara", 160)).Account.By);
        Learned inn = knows.Hears("inn", "brother", brother.Account, How.Told, 200)!;
        Assert.Equal((Sure.Hardly, saw.Number), (inn.Account.Sure, inn.Account.Number));
        Assert.Throws<ArgumentException>(() => knows.Hears("inn", "pedlar", new Account("shot", "shot"), How.Told, 200));
        Assert.Throws<ArgumentException>(() => knows.Learns("inn", new Account("shot", "shot"), How.Told, 200));
    }

    [Fact]
    public void The_same_word_heard_twice_is_still_one_and_its_lost_half_can_be_heard_later()
    {
        Account saw = knows.Learns("mara", new("shot", "shot") { At = 100, By = "guest", Happening = 12 }, How.Saw, 100).Account;
        knows.Hears("inn", "brother", saw with { By = null }, How.Told, 150);
        Assert.Null(knows.Hears("inn", "guard", saw with { By = null }, How.Told, 170));
        Assert.Equal("brother", Assert.Single(knows.Of("inn", 170)).From);
        Assert.Equal("guest", knows.Hears("inn", "mara", saw, How.Told, 180)!.Account.By);
        Assert.Single(knows.Of("inn", 180));
        // Their own word that comes back to them is nothing new either.
        Assert.Null(knows.Hears("mara", "inn", saw, How.Told, 190));
    }

    [Fact]
    public void A_lie_belongs_to_what_happened_and_can_be_followed_back_to_whoever_made_it_up()
    {
        Account mara = knows.Learns("mara", new("shot", "shot") { At = 100, By = "guest", Happening = 12 }, How.Saw, 100).Account;
        Account guest = knows.Learns("guest", new("shot", "shot") { At = 100, By = "guest", Happening = 12 }, How.Felt, 100).Account;
        Account lie = knows.Retells(guest with { By = "pedlar" }, "guest");
        Learned morning = knows.Hears("morning paper", "guest", lie, How.Read, 200)!;
        knows.Hears("evening paper", "morning paper", morning.Account, How.Read, 300);
        // Each quotes the other in its next edition, and it is still one man's word.
        Assert.Null(knows.Hears("morning paper", "evening paper", morning.Account, How.Read, 400));
        knows.Hears("brother", "mara", mara, How.Told, 250);
        Assert.Equal(["mara 0 guest", "brother 1 guest", "guest 0 guest", "morning paper 1 pedlar", "evening paper 2 pedlar"],
            knows.Follow(12, 400).Select(one => $"{one.Holder} {one.Deep} {one.Learned.Account.By}"));
        Assert.All(knows.Follow(12, 400).Where(one => one.Learned.Account.By == "pedlar"), one => Assert.Equal("guest", one.Learned.Account.Began));
        Assert.Equal("guest", Assert.Single(knows.Of("guest", 400)).Account.By);
        Assert.Equal("  the brother: 00:01:40  a shot, fired by guest. Told by the mara, 00:04:10. Fairly sure.", knows.TellFollowed(12, 400)[1]);
    }

    [Fact]
    public void They_go_on_from_where_somebody_was_whatever_that_one_does_since()
    {
        Spot barn = new("street", new(1, 0, 2)), field = new("street", new(30, 0, 2));
        Learned seen = knows.Learns("guard", new("thief", "thief") { At = 10, Where = barn }, How.Saw, 10);
        Assert.True(knows.Keeps("guard", seen.Account.Number, 12, field));
        Learned now = Assert.Single(knows.Of("guard", 12));
        Assert.Equal((field, 12.0, 0f, 10.0), (now.Account.Where!.Value, now.Account.At, now.Account.Within, now.Since));
        // Out of their sight, where the thief might be by now grows wider at a walk.
        Assert.InRange(Assert.Single(knows.Of("guard", 32)).Account.Within, 30, 31);
        Assert.False(knows.Keeps("guard", 99, 12));
        Assert.False(knows.Keeps("nobody", 1, 12));
    }

    [Fact]
    public void What_they_know_gets_vaguer_before_it_is_gone_and_paper_keeps_it()
    {
        Spot mill = new("street", new(1, 0, 2));
        Account shot = knows.Learns("mara", new("shot", "shot") { At = 0, Where = mill, Within = 2, Happening = 3 }, How.Heard, 0).Account;
        knows.Hears("note", "mara", shot, How.Read, 0);
        Learned At(double at) => Assert.Single(knows.Of("mara", at));
        Assert.Equal((Sure.Certain, Sure.Fairly, Sure.Hardly), (At(600).Account.Sure, At(3000).Account.Sure, At(5000).Account.Sure));
        Assert.True(At(600).Account.GiveOrTake < 120 && At(3000).Account.GiveOrTake > 1200 && At(5000).Account.Within > 40);
        Assert.Equal(mill, At(5000).Account.Where);
        Assert.Empty(knows.Of("mara", Memory.Long));
        Assert.Equal(shot, Assert.Single(knows.Of("note", 1e7)).Account);
        Assert.StartsWith("about 00:00:00", knows.Tell("mara", 3000)[0], StringComparison.Ordinal);
    }

    [Fact]
    public void When_there_is_too_much_the_least_goes_first()
    {
        memory.Room = 3;
        knows.Learns("mara", new("old", "murder") { At = 0 }, How.Saw, 0);
        for (int i = 1; i <= 5; i++) knows.Learns("mara", new($"stranger {i}", "passed") { At = i }, How.Saw, i);
        Assert.Equal(["old", "stranger 4", "stranger 5"], knows.Of("mara", 5).Select(one => one.Account.Matter));
    }

    [Fact]
    public void Of_one_happening_they_keep_the_better_of_what_they_saw_and_heard()
    {
        knows.Learns("mara", new("shot", "bang") { At = 5, Happening = 3, Sure = Sure.Fairly }, How.Heard, 5);
        knows.Learns("mara", new("shot", "shot") { At = 5, Happening = 3, By = "guest" }, How.Saw, 5);
        knows.Learns("mara", new("shot", "bang") { At = 5, Happening = 3, Sure = Sure.Fairly }, How.Heard, 6);
        Learned one = Assert.Single(knows.Of("mara", 6));
        Assert.Equal((How.Saw, "guest", 1L), (one.How, one.Account.By, one.Account.Number));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void A_night_in_one_go_in_pieces_and_with_saves_comes_out_the_same(int seed)
    {
        memory.Room = 6;
        string whole = Night(knows, null), pieces = Night(new(memory), new Random(seed));
        Assert.Equal(whole, pieces);

        // Twelve people who see things and tell one another, asked and saved at moments of their own in between.
        string Night(Knowledge night, Random? cuts)
        {
            Random events = new(77);
            double at = 0;
            for (int i = 0; i < 400; i++)
            {
                double next = at + events.NextDouble() * 60;
                while (cuts is not null && (at += cuts.NextDouble() * 20) < next)
                {
                    _ = night.Of($"p{cuts.Next(12)}", at);
                    if (cuts.Next(8) != 0) continue;
                    string save = JsonSerializer.Serialize(night.Read(at), Plain);
                    night = new(memory);
                    night.Restore(JsonSerializer.Deserialize<KnowledgeState>(save, Plain)!);
                }
                at = next;
                string who = $"p{events.Next(12)}", other = $"p{events.Next(12)}";
                Learned[] has = [.. night.Of(who, at)];
                if (has.Length == 0 || events.Next(3) == 0) night.Learns(who, new($"m{events.Next(9)}", events.Next(4) == 0 ? "murder" : "seen") { At = at, Where = new("street", new Vector3(i, 0, 0)), Happening = i }, How.Saw, at);
                else night.Hears(other, who, has[events.Next(has.Length)].Account, How.Told, at);
            }
            return string.Join('\n', Enumerable.Range(0, 12).SelectMany(one => night.Of($"p{one}", at)));
        }
    }

    [Fact]
    public void To_keep_something_in_view_makes_nothing_new() => RustyWorlds.Tests.Memory.None(() =>
    {
        Knowledge fresh = new(new Memory());
        long number = fresh.Learns("guard", new("thief", "thief") { At = 0 }, How.Saw, 0).Account.Number;
        Spot spot = new("street", Vector3.One);
        fresh.Keeps("guard", number, 1, spot);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) fresh.Keeps("guard", number, i, spot);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    });
}
