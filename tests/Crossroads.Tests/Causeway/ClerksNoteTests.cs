using System.Numerics;
using Crossroads.Causeway;
using Crossroads.Tests.Wagon;
using Crossroads.Wagon;
using RustyWorlds.Actors;
using RustyWorlds.Noticing;
using RustyWorlds.Playing;

namespace Crossroads.Tests.Causeway;

/// <summary>The clerk's true and useless note, as docs/people.md tells it. What has to agree is the moment of the factor's order and his reason.</summary>
public sealed class ClerksNoteTests
{
    private static readonly Vector3 ByTheFactor = new(1.6f, 0, 4.2f), ByTheRope = new(58.9f, 0, -23.25f), ByTheGate = new(33, 0, -25);
    private const string Factor = "factor", Storekeeper = "storekeeper", Clerk = "clerk";

    private static double At(int hour, int minute, double second = 0) => CausewayMap.At(hour, minute, second);

    private static readonly Func<double, Vector3>[] Everywhere =
    [
        _ => WagonPlay.Far, _ => ByTheFactor, _ => ByTheRope, _ => ByTheGate,
        // By the clerk as he counts, by the gate as it opens, by the bell as it rings, and by the factor as he decides.
        now => now < At(9, 25, 5) ? ByTheRope : now < At(9, 28, 5) ? ByTheGate : now < At(9, 28, 30) ? ByTheRope : ByTheFactor,
    ];

    private static string[] Play(Action<WagonPlay> play, string[]? @as = null, int cuts = 2) => WagonPlay.OnTheCauseway(play, @as: @as, cuts: cuts, note: true);

    /// <summary>
    /// He heard the bells before he read the note, and yet he goes by them, because what they tell of is later. The store has fourteen, and
    /// the note says that it is empty.
    /// </summary>
    [Fact]
    public void With_the_bells_the_wagon_stays_wherever_the_player_is()
    {
        string[]? morning = null;
        foreach (Func<double, Vector3> watches in Everywhere)
            morning = Play(play =>
            {
                play.Goes = one => watches(one.Now);
                play.PlayTo(At(9, 29, 1));
                Assert.Equal((0ul, 14ul, 0ul), (play.Game.OnTheWagon, play.Game.InTheStore, play.Game.Fight!.Now.OnTheBoard));
                Assert.Equal(new FactorsOrder(At(9, 29), Sends: false, "a delivery came at 09:28:20, and the note tells of 09:25:00, though I read it last"), play.Game.Note!.Order);
                Weighed store = play.Game.Note.Knowledge.GoesBy(Factor, ClerksNote.Store, play.Now);
                Assert.Equal((ClerksNote.Delivery, null, NoteMap.Bell, Storekeeper), (store.Goes!.Account.What, store.Goes.Account.Much, store.Goes.From, store.Goes.Account.Began));
                Learned note = Assert.Single(store.Others);
                Assert.Equal((ClerksNote.Empty, How.Read, Clerk, At(9, 25)), (note.Account.What, note.How, note.Account.Began, note.Account.At));
                Assert.True(note.Since > store.Goes.Since);
            }, @as: morning);
        Assert.Equal(
            ["09:25:00 counts store", "09:28:00 opens gate", "09:28:20 arrived wagon", "09:28:20 rings bell", "09:28:22 rings bell", "09:28:42 on the board board", "09:29:00 orders board"],
            morning!.Select(line => (line[..8], line[(line.IndexOf(' ') + 1)..line.IndexOf(" by")])).Select(one => $"{one.Item1} {one.Item2}"));
    }

    /// <summary>The same morning and the same sacks. He sends it, on the best that he has.</summary>
    [Fact]
    public void With_the_rope_cut_the_wagon_goes_wherever_the_player_is()
    {
        string[]? morning = null;
        foreach (Func<double, Vector3> watches in Everywhere)
            morning = Play(play =>
            {
                CutsTheRope(play, At(9, 26));
                play.Goes = one => watches(one.Now);
                play.PlayTo(At(9, 29, 1));
                Assert.Equal((0ul, 14ul, 0ul), (play.Game.OnTheWagon, play.Game.InTheStore, play.Game.Fight!.Now.OnTheBoard));
                Assert.Equal(new FactorsOrder(At(9, 29), Sends: true, "the store was empty at 09:25:00, and I have heard of nothing that came later"), play.Game.Note!.Order);
                Assert.Single(play.Game.Happenings, one => one.What == "no bell");
                Assert.DoesNotContain(play.Game.Happenings, one => one.What == "rings");
            }, @as: morning);
    }

    /// <summary>One stroke isn't the sign.</summary>
    [Fact]
    public void Of_a_single_stroke_nobody_knows_what_it_means() => Play(play =>
    {
        CutsTheRope(play, At(9, 28, 21));
        play.PlayTo(At(9, 29, 1));
        Assert.Equal((1, 1), (play.Game.Happenings.Count(one => one.What == "rings"), play.Game.Happenings.Count(one => one.What == "no bell")));
        Assert.True(play.Game.Note!.Order!.Sends);
    });

    /// <summary>The bells have rung, and the note is still on its way when it is saved.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_save_after_the_bells_changes_nothing(bool near) => Play(play =>
    {
        play.Goes = _ => near ? ByTheFactor : WagonPlay.Far;
        play.PlayTo(At(9, 28, 30));
        play.SaveAndLoad();
        Assert.Single(play.Game.Note!.Knowledge.Of(Factor, play.Now));
        play.PlayTo(At(9, 29, 1));
        Assert.StartsWith("a delivery came at 09:28:20, and the note tells of 09:25:00", play.Game.Note!.Order!.Why);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_hour_at_once_comes_out_the_same(bool cut) => Play(play =>
    {
        if (cut) CutsTheRope(play, At(9, 26));
        play.Go(ByTheFactor);
        play.RestTo(At(10, 30));
        Assert.Equal((At(9, 29), cut), (play.Game.Note!.Order!.At, play.Game.Note.Order.Sends));
        Assert.Equal(cut ? "the store was empty at 09:25:00, and I have heard of nothing that came later" : "a delivery came at 09:28:20, and the note tells of 09:25:00, though I read it last", play.Game.Note.Order.Why);
    });

    /// <summary>Each says what they know and how they came to know it, and nobody knows more than reached them.</summary>
    [Fact]
    public void Each_can_be_asked() => Play(play =>
    {
        play.PlayTo(At(9, 24, 30));
        Assert.Equal("\"I have heard nothing from the store yet. At 09:29:00 I have to say whether a second wagon goes.\"", Ask(play, Factor, ByTheFactor));
        Assert.Equal("\"I am here to count what is in the store.\"", Ask(play, Clerk, new(55, 0, -26.8f)));
        play.PlayTo(At(9, 29, 10));
        Assert.Equal("\"A delivery came to the store at 09:28:20. I heard the bell ring twice, and that is what it means. It doesn't say how much. The store was empty at 09:25:00. I read that at 09:28:43 in the clerk's note, and he counted it himself. So the second wagon stays here: a delivery came at 09:28:20, and the note tells of 09:25:00, though I read it last.\"", Ask(play, Factor, ByTheFactor));
        Assert.Equal("\"The store was empty at 09:25:00. I counted it myself. The wagon stood at the gate at 09:28:00 with its grain. I saw it as I went out. A delivery came to the store at 09:28:20. I heard the bell ring twice, and that is what it means. It doesn't say how much. My note says what I counted, and nothing else. Nobody has asked me for more.\"", Ask(play, Clerk, new(-1, 0, .6f)));
        Assert.Equal("\"The store was empty at 09:25:00. I saw the clerk count. Fourteen sacks came at 09:28:20. I saw them brought in. The clerk wrote his note before that, so it doesn't say so.\"", Ask(play, Storekeeper, ByTheRope));
        Assert.Equal("\"I brought fourteen sacks to the store at 09:28:20.\"", Ask(play, "driver", new(56, 0, -26.8f)));

        // The player has it from them now, and knows what the bell couldn't say.
        Learned mine = play.Game.Note!.Knowledge.GoesBy("player", ClerksNote.Store, play.Now).Goes!;
        Assert.Equal((ClerksNote.Delivery, 14d, At(9, 28, 20)), (mine.Account.What, mine.Account.Much, mine.Account.At));
    }, cuts: 1);

    /// <summary>What happened to the store can be followed through everybody it has reached.</summary>
    [Fact]
    public void It_can_be_followed() => Play(play =>
    {
        play.PlayTo(At(9, 29, 1));
        Assert.Equal(
        [
            "the clerk: 09:25:00  the store is empty. Found it. Certain.",
            "  the note: 09:25:00  the store is empty. Told by the clerk. Certain.",
            "    the factor: 09:25:00  the store is empty. Read it, the note, 09:28:43, written by the clerk. Certain.",
            "the storekeeper: 09:25:00  the store is empty. Saw it. Certain.",
            "the storekeeper: 09:28:20  fourteen sacks came to the store. Saw it. Certain.",
            "  the bell: 09:28:20  a delivery came to the store. Told by the storekeeper, 09:28:22. Certain.",
            "    the clerk: 09:28:20  a delivery came to the store. Told by the bell, 09:28:22, who has it from the storekeeper. Certain.",
            "    the factor: 09:28:20  a delivery came to the store. Told by the bell, 09:28:22, who has it from the storekeeper. Certain.",
            "the driver: 09:28:20  fourteen sacks came to the store. Saw it. Certain.",
        ], play.Game.Note!.Followed());
    });

    /// <summary>Whoever opens the gate early has the grain counted.</summary>
    [Fact]
    public void Whoever_opens_the_gate_in_time_makes_the_note_useful() => Play(play =>
    {
        play.Game.SetGate(shut: false, byHand: true);
        play.PlayTo(At(9, 26, 30));
        Assert.Equal(14ul, play.Game.Fight!.Now.OnTheBoard);
        play.PlayTo(At(9, 29, 1));
        Assert.False(play.Game.Note!.Order!.Sends);
    });

    /// <summary>
    /// The gate is opened so that the grain comes a second before the clerk counts, and he counts between the two strokes. The bell
    /// still tells of the delivery, which is what it is rung for, and what he counted is known from his note alone.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_count_between_the_strokes_leaves_the_bell_telling_of_the_delivery(bool saved) => Play(play =>
    {
        play.PlayTo(At(9, 24, 39));
        play.Game.SetGate(shut: false, byHand: true);
        play.PlayTo(At(9, 25, .5));
        Assert.Equal((1, 1), (play.Game.Happenings.Count(one => one.What == "rings"), play.Game.Happenings.Count(one => one.What == "counts")));
        if (saved) play.SaveAndLoad();
        play.PlayTo(At(9, 25, 10));
        Knowledge knows = play.Game.Note!.Knowledge;
        Happening arrived = play.Game.Happenings.Single(one => one.What == "arrived"), counted = play.Game.Happenings.Single(one => one.What == "counts");
        Assert.True(arrived.At < counted.At);
        foreach (string who in new[] { NoteMap.Bell, Factor })
        {
            Learned rung = Assert.Single(knows.Of(who, play.Now));
            Assert.Equal((ClerksNote.Delivery, null, arrived.At, arrived.Number), (rung.Account.What, rung.Account.Much, rung.Account.At, rung.Account.Happening));
        }
        play.PlayTo(At(9, 29, 1));
        Weighed store = play.Game.Note.Knowledge.GoesBy(Factor, ClerksNote.Store, play.Now);
        Assert.Equal((ClerksNote.Holding, 14d, How.Read, Clerk, counted.Number), (store.Goes!.Account.What, store.Goes.Account.Much, store.Goes.How, store.Goes.Account.Began, store.Goes.Account.Happening));
        Assert.Equal((ClerksNote.Delivery, NoteMap.Bell), (Assert.Single(store.Others).Account.What, store.Others[0].From));
        Assert.Equal(new FactorsOrder(At(9, 29), Sends: false, "there were fourteen sacks in the store at 09:25:00"), play.Game.Note.Order);
    });

    /// <summary>Whoever stands in the clerk's way where it is too narrow to go round, until the factor has decided: he has only the bells to go by.</summary>
    [Fact]
    public void Without_the_note_the_bells_are_enough() => Play(play =>
    {
        play.PlayTo(At(9, 27, 50));
        play.StaysUp = true;
        play.Narrow(new(28.97f, 0, -24));
        play.Goes = _ => new(28.97f, 0, -24);
        play.PlayTo(At(9, 29, 1));
        Assert.Null(play.Game.Fight!.Now.OnTheBoard);
        // Whoever comes back from a save asks anew.
        Assert.Contains(play.Game.Happenings, one => one.What == "asks to pass");
        Assert.Equal((false, "a delivery came at 09:28:20"), (play.Game.Note!.Order!.Sends, play.Game.Note.Order.Why));
    }, cuts: 1);

    private static void CutsTheRope(WagonPlay play, double done)
    {
        play.PlayTo(done - 2);
        play.Go(ByTheRope);
        play.Uses(NoteMap.Bell, "cut", done, ClerksNote.Cutting);
        Assert.True(play.Game.Note!.Cut);
        play.Go(WagonPlay.Far);
    }

    private static string Ask(WagonPlay play, string who, Vector3 from)
    {
        play.Go(from);
        Assert.Null(play.Game.Uses.Begin(play.Game.Player, who, ClerksNote.Asks.Name));
        string said = play.Game.Happenings.Last(one => one.With == ClerksNote.Asks.Name).Why!;
        play.Go(WagonPlay.Far);
        return said;
    }
}
