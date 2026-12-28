using Rusty.Engine.Entities;
using Rusty.Engine.Mechanics;
using RustyWorlds.Actors;
using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Playing;
using RustyWorlds.Tests.Handling;
using RustyWorlds.Trading;

namespace RustyWorlds.Tests.Trading;

/// <summary>A smith who mends swords by the next noon: what is owed to whom, when it is due, and what becomes of it when nobody comes, or comes too early.</summary>
public sealed class PromisesTests
{
    private const string Bench = "bag 1";
    private static readonly Owner Smithy = Owner.Of("smithy");

    [Fact]
    public void A_sword_is_mended_where_it_lies_and_waits_for_whoever_left_it()
    {
        Smith smith = new();
        EntityId sword = smith.Leaves(7);
        Assert.Equal(("", 12.0), (smith.Game.Larder.In(smith.Pack), smith.Promises.NextAt!.Value));
        // It isn't good again because it was handed over.
        Assert.Equal(7ul, smith.Used);
        smith.Settle(11.9);
        Assert.Equal(7ul, smith.Used);
        smith.Settle(12);
        Assert.Equal((0ul, null), (smith.Used, smith.Promises.NextAt));
        Promise its = Assert.Single(smith.Promises.Open);
        Assert.Equal((true, 12.0), (its.IsKept, its.KeptAt));
        smith.Settle(500);
        Assert.Same(its, smith.Promises.About(Bench));

        Assert.NotNull(smith.Game.Contents.Do(new Deal(new Goes(Bench, smith.Game.Player, Larder.Sword.Id, 1)), out _));
        Assert.True(smith.Promises.End(its.Number));
        Assert.False(smith.Promises.End(its.Number));
        Assert.Empty(smith.Promises.Open);
        // It is the very same sword, and nobody else's.
        Lot now = smith.Game.Larder.Lot(smith.Pack, "sword");
        Assert.Equal((sword, Owner.Of(smith.Game.Player)), (now.Unique!.Value, smith.Game.Ownership!.Of(now)));
    }

    /// <summary>It lies there as theirs, and not as the smith's.</summary>
    [Fact]
    public void What_was_left_there_is_still_whoevers_it_was()
    {
        Smith smith = new();
        smith.Leaves(3);
        Assert.True(smith.Game.Contents.TryGet(Bench, out HoldsThings? bench));
        Assert.Equal(Owner.Of(smith.Game.Player), smith.Game.Ownership!.Of(Assert.Single(bench.Lots)));
    }

    [Fact]
    public void What_is_fetched_too_early_is_not_mended_and_the_promise_is_over()
    {
        Smith smith = new();
        smith.Leaves(7);
        Assert.NotNull(smith.Game.Contents.Do(new Deal(new Goes(Bench, smith.Game.Player, Larder.Sword.Id, 1)), out _));
        smith.Settle(12);
        Assert.Equal((7ul, 0), (smith.Game.Larder.Wear.Used(smith.Game.Larder.Lot(smith.Pack, "sword").Unique!.Value), smith.Promises.Open.Count));
        Assert.Equal(["12 sword: nothing there"], smith.Told);
    }

    [Fact]
    public void What_can_not_be_done_yet_is_put_off_and_asked_once_each_time()
    {
        Smith smith = new() { IsIll = true };
        smith.Leaves(7);
        smith.Settle(40);
        Assert.Equal(["12 sword: ill", "36 sword: ill"], smith.Told);
        Assert.Equal((60.0, 7ul), (smith.Promises.NextAt!.Value, smith.Used));
        smith.IsIll = false;
        smith.Settle(60);
        Assert.Equal(0ul, smith.Used);
        Assert.Equal(3, smith.Told.Count);
    }

    /// <summary>A promise is as good after loading as before, whether it was kept by then or not, and the next one gets a number of its own.</summary>
    [Fact]
    public void They_are_the_same_after_loading()
    {
        Smith smith = new();
        smith.Leaves(7);
        smith.Promises.Give("a coat", Smithy, Owner.Of(smith.Game.Player), 2, 3);
        smith.Settle(3);
        PromisesState saved = smith.Promises.Read();
        Promise[] before = [.. smith.Promises.Open];
        smith.Promises.End(2);
        smith.Promises.Restore(saved);
        Assert.Equal(before, smith.Promises.Open);
        Assert.Equal(12, smith.Promises.NextAt);
        Assert.Equal(3, smith.Promises.Give("a shoe", Smithy, Owner.Nobody, 4, 5).Number);
    }

    [Fact]
    public void What_is_due_at_once_goes_in_the_order_in_which_it_was_promised_and_may_give_and_end_others()
    {
        Smith smith = new();
        foreach (string what in (string[])["first", "ends the third", "third", "gives another"]) smith.Promises.Give(what, Smithy, Owner.Nobody, 0, 8);
        smith.Settle(8);
        Assert.Equal(["8 first: done", "8 ends the third: done", "8 gives another: done"], smith.Told);
        Assert.Equal((9.0, "another"), (smith.Promises.NextAt!.Value, Assert.Single(smith.Promises.Open, one => !one.IsKept).What));
    }

    [Fact]
    public void Nobody_can_promise_something_for_yesterday_or_put_it_off_to_then()
    {
        Smith smith = new();
        Assert.Throws<ArgumentOutOfRangeException>(() => smith.Promises.Give("a coat", Smithy, Owner.Nobody, 5, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => smith.Promises.Give("a coat", Smithy, Owner.Nobody, 5, double.PositiveInfinity));
        smith.Promises.Give("never", Smithy, Owner.Nobody, 0, 5);
        Assert.Throws<InvalidOperationException>(() => smith.Settle(5));
    }

    /// <summary>What only its keeper opens says why it is shut, also to whoever has it open when the keeper leaves.</summary>
    [Fact]
    public void An_account_is_open_only_while_its_keeper_is_there()
    {
        Cottage game = new();
        Larder.Pack pack = game.Larder.PackFor(game.Player);
        game.Larder.Put(pack, Larder.Coin, 9);
        bool isThere = true;
        HoldsThings account = new(game.Contents) { Look = Larder.Look, IsList = true, WhyShut = _ => isThere ? null : "Nobody is here to open it." };
        game.Add("account", new(1, 0, 0), account);
        Lot coins = game.Larder.Lot(pack, "coin");
        string put = game.Contents.Put.Verb.Name;
        Assert.Null(game.Uses.Begin(game.Player, "account", put, new Portion(coins, 4)));
        isThere = false;
        Assert.Equal("Nobody is here to open it.", game.Uses.Begin(game.Player, "account", put, new Portion(coins, 5))?.Why);
        Assert.Equal("Nobody is here to open it.", game.Uses.Begin(game.Player, "account", Larder.Look.Verb.Name)?.Why);
        Assert.Equal(("coin 5", "coin 4"), (game.Larder.In(pack), game.Larder.In(account.Container)));
    }

    private sealed class Smith : IPromiseRules, IOwnerRules
    {
        internal Smith()
        {
            Game = new Cottage(owners: this, counts: true);
            Pack = Game.Larder.PackFor(Game.Player, carries: 60);
            Promises = new Promises(this, Game.Ownership!);
        }

        internal Cottage Game { get; }
        internal Larder.Pack Pack { get; }
        internal Promises Promises { get; }
        internal List<string> Told { get; } = [];
        internal bool IsIll { get; set; }

        /// <summary>How worn the sword on the bench is.</summary>
        internal ulong Used => Game.Contents.TryGet(Bench, out HoldsThings? its) ? Game.Larder.Wear.Used(its.Lots.Single().Unique!.Value) : throw new InvalidOperationException("Nothing lies there.");

        /// <summary>The player leaves a sword there that is worn so much, to be mended by twelve.</summary>
        internal EntityId Leaves(ulong worn)
        {
            Game.Larder.PutNew(Pack, Larder.Sword);
            Lot sword = Game.Larder.Lot(Pack, "sword");
            Game.Larder.Wear.Use(sword.Unique!.Value, sword.Item, worn);
            Game.Add(Bench, new(1, 0, 0), new HoldsThings(Game.Contents) { IsList = true, GoesWhenEmpty = true });
            Assert.NotNull(Game.Contents.Do(new Deal(new Goes(Game.Player, Bench, new Portion(sword, 1)) { StaysTheirs = true }), out _));
            Promises.Give("sword", Smithy, Owner.Of(Game.Player), 0, 12, Bench);
            return sword.Unique.Value;
        }

        internal void Settle(double now)
        {
            while (Promises.NextAt is double at && at <= now) Promises.SettleAt(at);
        }

        Falls IPromiseRules.Due(Promise its, double at)
        {
            if (its.What == "never") return Falls.Later(at);
            if (its.What == "ends the third") Promises.End(3);
            if (its.What == "gives another") Promises.Give("another", its.By, its.To, at, at + 1);
            if (IsIll)
            {
                Told.Add($"{at} {its.What}: ill");
                return Falls.Later(at + 24);
            }
            bool isDone = its.About is not string bench || Game.Contents.Change(bench, (_, there) => { foreach (UniqueInventoryItem one in Game.Larder.Store.View(there.Owner).UniqueItems) Game.Larder.Wear.Mend(one.Entity); });
            Told.Add($"{at} {its.What}: {(isDone ? "done" : "nothing there")}");
            return isDone ? Falls.Kept : Falls.Over;
        }

        public Owner Around(string thing, in Spot began) => Owner.Nobody;
        public Leave May(in Asking asking, Verb verb, in Owner owner) => Leave.Free;
        public bool IsOf(ActorId who, string group) => false;
        public Owner? After(in Owner gone) => null;
        public string Says(in Owner owner) => "somebody's";
        public bool AreAllAlike(ItemDefinitionId item) => item == Larder.Coin.Id;
    }
}
