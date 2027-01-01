using System.Numerics;
using Rusty.Engine.Entities;
using RustyWorlds.Actors;
using RustyWorlds.Between;
using RustyWorlds.Days;
using RustyWorlds.Handling;
using RustyWorlds.Tests.Walking;
using RustyWorlds.Time;
using RustyWorlds.Walking;

namespace RustyWorlds.Tests.Handling;

/// <summary>
/// Scheduled opening-hours door locking (#13397): ties <see cref="OpeningHours"/> and <see cref="IDayOverride"/>
/// into <see cref="Doorways"/> and <see cref="KeyLock"/> across open/close transitions, overnight hours, manual
/// overrides, break-ins, time jumps, saves, and zero-allocation steady-state pointing/stepping.
/// </summary>
public sealed class ScheduledDoorsTests
{
    private static readonly Verb Opens = new("open", "Opens it."), Shuts = new("shut", "Shuts it."),
        Locking = new("lock", "Locks it."), Unlocking = new("unlock", "Unlocks it."), Breaking = new("break", "Breaking it.");

    private static readonly Solid[] Wall = [new(new(-20, 0, -.2f), new(-.7f, 3, .2f)), new(new(.7f, 0, -.2f), new(20, 3, .2f))];
    private static readonly Shape Leaf = new(new Extent(new(-.7f, 0, -.05f), new(.7f, 2.5f, .05f)));
    private static readonly Vector3 Before = new(0, 0, 1);

    private static void Play(Action<Bed, Cottage> play) => Bed.Run(Wall, bed =>
    {
        ClosedWays ways = new();
        Cottage game = new(new Barriers(bed.Engine.Spatial, bed.Session, new ShutDoors(ways)), ways);
        game.Walk(game.Player, Before);
        play(bed, game);
    });

    private static Openable Door(Cottage game, float takes = .5f) =>
        new(game.Doorways, new(Opens, "Open"), new Use(Shuts, "Shut")) { Takes = takes, WhenOpen = Leaf.Swung(new(-.7f, 0, 0), right: false) };

    private static string? Try(Cottage game, ActorId who, string verb = "open", string thing = "shop-door") => game.Uses.Begin(who, thing, verb)?.Why;
    private static string? WhyNot(Cottage game, ActorId who, string verb = "open", string thing = "shop-door") => game.Uses.WouldRefuse(who, thing, verb)?.Why;

    [Fact]
    public void Opening_hours_lock_and_close_doors_at_closing_time_and_respect_doorway_obstructions() => Play((_, game) =>
    {
        double now = 10.0;
        TestDoorRules rules = new();
        ScheduledDoors scheduled = new(game.Things, () => now, rules, (new(Locking, "Lock"), new(Unlocking, "Unlock")));
        game.Doorways.Schedule = scheduled;

        KeyLock shopLock = scheduled.Register("shop-door", new OpeningHours(8, 20));
        Openable door = Door(game);
        Assert.True(game.Add("shop-door", default, Leaf, 0, door, new ClosesWay(game.Doorways), shopLock));
        ActorId keeper = game.Put("keeper", new(0, 0, 1.2f));
        rules.Keys.Add(keeper);

        // During open hours (10:00): unlocked, player can open it.
        Assert.False(shopLock.Locked);
        Assert.Null(Try(game, game.Player));
        game.Step(11);
        Assert.Equal(Opened.Open, door.State);

        // Closing time arrives (20:00) while keeper stands in the doorway: door begins shutting and waits safely!
        game.Walk(keeper, default);
        now = 20.0;
        game.Step(20);
        Assert.True(shopLock.Locked);
        Assert.Equal((Opened.Shutting, true), (door.State, door.Waits));

        // Keeper steps clear -> door finishes shutting and refuses the player with a clear schedule message.
        game.Walk(keeper, new(0, 0, -1.5f));
        game.Step(12);
        Assert.Equal(Opened.Shut, door.State);
        Assert.Equal("Locked. Opens at 08:00.", Try(game, game.Player));

        // Keyholder can still open their own door during closed hours without Doorways.Step slamming it shut on them!
        game.Walk(keeper, new(0, 0, -.8f));
        Assert.Null(Try(game, keeper));
        game.Step(15);
        Assert.Equal(Opened.Open, door.State);
        Assert.Null(Try(game, keeper, "shut"));
        game.Step(12);
        Assert.Equal(Opened.Shut, door.State);

        // Next morning (08:00 = 32.0): automatically unlocks for everyone.
        now = 32.0;
        game.Step();
        Assert.False(shopLock.Locked);
        Assert.Null(WhyNot(game, game.Player));
    });

    [Fact]
    public void Overnight_hours_and_multi_door_shared_locks_and_gates_with_OpenOnUnlock() => Play((_, game) =>
    {
        double now = 17.5;
        TestDoorRules rules = new() { OpenOnUnlockFlag = true };
        ScheduledDoors scheduled = new(game.Things, () => now, rules);
        game.Doorways.Schedule = scheduled;

        // Overnight tavern 18:00 -> 02:00 with front & back doors sharing one lock.
        OpeningHours tavernHours = new(18, 2);
        KeyLock tavernLock = scheduled.Register("tavern-front", tavernHours, closedMessage: "Locked. The tavern opens at six.");
        KeyLock backLock = scheduled.Register("tavern-back", tavernHours, lockId: "tavern-front");
        Assert.Same(tavernLock, backLock);

        Openable front = Door(game);
        Openable back = Door(game);
        Assert.True(game.Add("tavern-front", default, Leaf, 0, front, new ClosesWay(game.Doorways), tavernLock));
        Assert.True(game.Add("tavern-back", new(4, 0, 0), Leaf, 0, back, new ClosesWay(game.Doorways), backLock));

        // 17:30: closed and locked with custom refusal reason.
        game.Step();
        Assert.True(tavernLock.Locked);
        Assert.Equal("Locked. The tavern opens at six.", WhyNot(game, game.Player, thing: "tavern-front"));

        // 18:00: opens (OpenOnUnlock swings both doors open).
        now = 18.0;
        game.Step(12);
        Assert.False(tavernLock.Locked);
        Assert.Equal((Opened.Open, Opened.Open), (front.State, back.State));

        // 01:00 next day (25.0): STILL open across midnight!
        now = 25.0;
        game.Step(12);
        Assert.False(tavernLock.Locked);
        Assert.Equal((Opened.Open, Opened.Open), (front.State, back.State));

        // 02:00 (26.0): closes and locks both doors together.
        now = 26.0;
        game.Step(12);
        Assert.True(tavernLock.Locked);
        Assert.Equal((Opened.Shut, Opened.Shut), (front.State, back.State));
    });

    [Fact]
    public void Manual_overrides_break_ins_time_jumps_and_saves_are_deterministic() => Play((_, game) =>
    {
        double now = 22.0;
        TestDoorRules rules = new();
        ScheduledDoors scheduled = new(game.Things, () => now, rules);
        game.Doorways.Schedule = scheduled;

        KeyLock shopLock = scheduled.Register("shop-door", new OpeningHours(8, 20));
        Openable door = Door(game);
        Breaks breaks = new(game.Things, new(Breaking, "Break it down"), _ => 1f);
        Assert.True(game.Add("shop-door", default, Leaf, 0, door, new ClosesWay(game.Doorways), shopLock, breaks));

        // Pick lock at 22:00 -> stays unlocked until next opening transition at 32:00 (08:00 next day).
        game.Step();
        Assert.True(shopLock.Locked);
        shopLock.Turn(locked: false);
        Assert.Equal((false, false, 32.0), (shopLock.Locked, shopLock.ManualState, shopLock.ManualUntil));

        // Save at 22:30 and restore into a brand new scene: manual unlock & expiration survive intact.
        now = 22.5;
        IReadOnlyList<ThingState> saved = game.Changed;
        Play((_, reloaded) =>
        {
            Clock? clock = null;
            TestDoorRules reloadRules = new();
            ScheduledDoors reloadScheduled = new(reloaded.Things, () => clock!.Now, reloadRules);
            clock = new Clock(new PlainTime(), [new Due("doors", () => reloadScheduled.NextAt, reloadScheduled.SettleAt)], 22.5);
            reloaded.Doorways.Schedule = reloadScheduled;
            KeyLock reloadLock = reloadScheduled.Register("shop-door", new OpeningHours(8, 20));
            Openable reloadDoor = Door(reloaded);
            Assert.True(reloaded.Add("shop-door", default, Leaf, 0, reloadDoor, new ClosesWay(reloaded.Doorways), reloadLock));
            reloaded.Restore(saved);
            reloadScheduled.ResetObserved();

            Assert.False(reloadLock.Locked);
            Assert.Equal((false, 32.0), (reloadLock.ManualState, reloadLock.ManualUntil));
            Assert.Null(Try(reloaded, reloaded.Player));
            reloaded.Step(12);
            Assert.Equal(Opened.Open, reloadDoor.State);

            // Jump 22 hours (22.5 -> 44.5, past 08:00 expiration and past 20:00 closing): door closes and locks cleanly!
            clock.Begin("sleep", 22.0);
            clock.Pass();
            Assert.Equal(44.5, clock.Now);
            Assert.True(reloadLock.Locked);
            Assert.Null(reloadLock.ManualState);
            Assert.Equal(Opened.Shut, reloadDoor.State);
            Assert.Equal("Locked. Opens at 08:00.", WhyNot(reloaded, reloaded.Player));
        });

        // Test UntilNextClose and Permanent override policies too.
        now = 22.0;
        rules.Policy = ManualOverridePolicy.UntilNextClose;
        shopLock.Turn(locked: false);
        Assert.Equal(44.0, shopLock.ManualUntil);
        rules.Policy = ManualOverridePolicy.Permanent;
        shopLock.Turn(locked: false);
        Assert.Equal(double.PositiveInfinity, shopLock.ManualUntil);
        rules.Policy = ManualOverridePolicy.UntilNextTransition;
        shopLock.ClearManual();

        // Manual lock during open hours says manual lock message, and ClearManual restores schedule immediately.
        now = 12.0;
        shopLock.Turn(locked: true);
        Assert.Equal("It is locked.", WhyNot(game, game.Player));
        shopLock.ClearManual();
        Assert.False(shopLock.Locked);

        // Broken-in door (Opened.ForGood) is never re-closed by schedule transitions or Sync(instant: true)!
        now = 22.0;
        game.Step(12);
        Assert.True(breaks.Hit(1f));
        game.Step(12);
        Assert.Equal(Opened.ForGood, door.State);
        now = 44.0;
        scheduled.Sync(instant: true);
        Assert.Equal(Opened.ForGood, door.State);
    });

    [Fact]
    public void Single_time_jump_and_sliced_clock_steps_produce_identical_door_and_lock_state()
    {
        (Opened State, bool Locked, string? Why)[] results = [.. new[] { 1, 48 }.Select(pieces =>
        {
            (Opened State, bool Locked, string? Why) outcome = default;
            Play((_, game) =>
            {
                Clock? clock = null;
                ScheduledDoors scheduled = new(game.Things, () => clock!.Now);
                clock = new Clock(new PlainTime(), [new Due("doors", () => scheduled.NextAt, scheduled.SettleAt)], 10.0);
                game.Doorways.Schedule = scheduled;
                KeyLock shopLock = scheduled.Register("shop-door", new OpeningHours(8, 20));
                Openable door = Door(game);
                Assert.True(game.Add("shop-door", default, Leaf, 0, door, new ClosesWay(game.Doorways), shopLock));
                Assert.Null(Try(game, game.Player));
                game.Step(12);
                Assert.Equal(Opened.Open, door.State);

                for (int i = 0; i < pieces; i++)
                {
                    clock.Begin("pass", 14.0 / pieces);
                    clock.Pass();
                }
                outcome = (door.State, shopLock.Locked, WhyNot(game, game.Player));
            });
            return outcome;
        })];

        Assert.Equal((Opened.Shut, true, "Locked. Opens at 08:00."), results[0]);
        Assert.Equal(results[0], results[1]);
    }

    [Fact]
    public void Intraday_curfew_clock_jump_into_and_out_of_curfew_matches_stepping_and_sets_manual_expiry()
    {
        // Regular shop hours 08..20 with an intraday curfew 12..15 declaring NextHoursChange.
        static DayOverrides MakeCurfew() => new(
            new DayOverride(
                "midday curfew",
                hoursFor: (id, at, _) => id == "shop-door" && at is >= 12.0 and < 15.0
                    ? new HoursOverride(OpeningHours.Closed(), "Locked under curfew.")
                    : null,
                nextHoursChange: (id, at) => id != "shop-door" ? null : at < 12.0 ? 12.0 : at < 15.0 ? 15.0 : null));

        // Verify transition discovery & manual override expiry before and during curfew.
        Play((_, game) =>
        {
            double now = 10.0;
            ScheduledDoors scheduled = new(game.Things, () => now) { Overrides = MakeCurfew() };
            KeyLock shopLock = scheduled.Register("shop-door", new OpeningHours(8, 20));
            Assert.True(game.Add("shop-door", default, Leaf, 0, Door(game), new ClosesWay(game.Doorways), shopLock));

            Assert.Equal(12.0, scheduled.NextTransition("shop-door", 10.0));
            shopLock.Turn(locked: true);
            Assert.Equal(12.0, shopLock.ManualUntil);

            now = 13.0;
            shopLock.Turn(locked: false);
            Assert.Equal(15.0, shopLock.ManualUntil);
        });

        // Compare jumping directly into curfew (10 -> 13) and out of curfew (13 -> 16) vs stepping every 0.25h.
        (Opened At13, bool LockedAt13, string? WhyAt13, Opened At16, bool LockedAt16)[] outcomes = [.. new[] { true, false }.Select(jump =>
        {
            (Opened At13, bool LockedAt13, string? WhyAt13, Opened At16, bool LockedAt16) result = default;
            Play((_, game) =>
            {
                Clock? clock = null;
                TestDoorRules rules = new() { OpenOnUnlockFlag = true };
                ScheduledDoors scheduled = new(game.Things, () => clock!.Now, rules) { Overrides = MakeCurfew() };
                clock = new Clock(new PlainTime(), [new Due("doors", () => scheduled.NextAt, scheduled.SettleAt)], 10.0);
                game.Doorways.Schedule = scheduled;
                KeyLock shopLock = scheduled.Register("shop-door", new OpeningHours(8, 20));
                Openable door = Door(game);
                Assert.True(game.Add("shop-door", default, Leaf, 0, door, new ClosesWay(game.Doorways), shopLock));

                // Open the door at 10:00 before curfew starts.
                Assert.Null(Try(game, game.Player));
                game.Step(12);
                Assert.Equal(Opened.Open, door.State);

                Advance(3.0); // 10:00 -> 13:00 (inside curfew)
                Opened at13 = door.State;
                bool lockedAt13 = shopLock.Locked;
                string? whyAt13 = WhyNot(game, game.Player);

                Advance(3.0); // 13:00 -> 16:00 (after curfew lifts)
                result = (at13, lockedAt13, whyAt13, door.State, shopLock.Locked);

                void Advance(double hours)
                {
                    int slices = jump ? 1 : 12;
                    for (int i = 0; i < slices; i++)
                    {
                        clock!.Begin("pass", hours / slices);
                        clock.Pass();
                        if (!jump) game.Step(12);
                    }
                }
            });
            return result;
        })];

        Assert.Equal((Opened.Shut, true, "Locked under curfew.", Opened.Open, false), outcomes[0]);
        Assert.Equal(outcomes[0], outcomes[1]);
    }

    [Fact]
    public void Fractional_closing_boundary_shuts_and_locks_door_on_later_day_clock_jump() => Play((_, game) =>
    {
        OpeningHours fractionalShop = new(8, 20 + 20.0 / 60.0);
        double expectedClose = fractionalShop.NextCloseAfter(34.0);
        Assert.False(fractionalShop.IsOpen(expectedClose));

        Clock? clock = null;
        ScheduledDoors scheduled = new(game.Things, () => clock!.Now) { Overrides = new DayOverrides() };
        clock = new Clock(new PlainTime(), [new Due("doors", () => scheduled.NextAt, scheduled.SettleAt)], 34.0);
        game.Doorways.Schedule = scheduled;

        KeyLock shopLock = scheduled.Register("shop-door", fractionalShop);
        Openable door = Door(game);
        Assert.True(game.Add("shop-door", default, Leaf, 0, door, new ClosesWay(game.Doorways), shopLock));

        // Transition at 34 must land on the Day 1 fractional close boundary (~44.33333333333333) rather than skipping it.
        Assert.Equal(expectedClose, scheduled.NextTransition("shop-door", 34.0));

        // Open the door at 34.0, then jump to 45.0: door must physically shut and lock!
        Assert.Null(Try(game, game.Player));
        game.Step(12);
        Assert.Equal(Opened.Open, door.State);

        clock.Begin("pass", 11.0); // 34.0 -> 45.0
        clock.Pass();
        Assert.Equal(45.0, clock.Now);
        Assert.True(shopLock.Locked);
        Assert.Equal(Opened.Shut, door.State);
        Assert.Equal("Locked. Opens at 08:00.", WhyNot(game, game.Player));
    });

    [Fact]
    public void Holiday_and_curfew_overrides_control_shop_doors_and_refusals_and_allocate_nothing() => Play((_, game) =>
    {
        double now = 10.0; // Day 0, 10:00
        bool curfew = false;
        DayOverrides overrides = new(
            new DayOverride(
                "harvest holiday",
                hoursFor: (id, _, day) => day == 1 && id == "shop-door"
                    ? new HoursOverride(OpeningHours.Closed(), "Closed for Harvest Day.")
                    : null));

        TestDoorRules rules = new();
        ScheduledDoors scheduled = new(game.Things, () => now, rules) { Overrides = overrides };
        game.Doorways.Schedule = scheduled;

        KeyLock shopLock = scheduled.Register("shop-door", new OpeningHours(8, 20));
        Openable door = Door(game);
        Assert.True(game.Add("shop-door", default, Leaf, 0, door, new ClosesWay(game.Doorways), shopLock));

        // Day 0 at 10:00: open. Player opens the door.
        Assert.Null(Try(game, game.Player));
        game.Step(12);
        Assert.Equal(Opened.Open, door.State);

        // Emergency curfew at Day 0 12:00: prepending curfew closes & locks the open shop immediately on Step!
        curfew = true;
        overrides.Prepend(new DayOverride(
            "curfew",
            hoursFor: (_, _, _) => curfew ? new HoursOverride(OpeningHours.Closed(), "Locked under curfew.") : null));
        now = 12.0;
        game.Step(12);
        Assert.True(shopLock.Locked);
        Assert.Equal(Opened.Shut, door.State);
        Assert.Equal("Locked under curfew.", WhyNot(game, game.Player));

        // Lift curfew -> reopens on Day 0, then Day 1 (Harvest Day) locks all day with holiday refusal.
        curfew = false;
        overrides.Remove("curfew");
        now = 13.0;
        game.Step();
        Assert.False(shopLock.Locked);

        // At Day 0 22:00 (after normal closing), NextTransition skips all of Holiday Day 1 and lands on Day 2 08:00 (56.0)!
        now = 22.0;
        Assert.Equal(56.0, scheduled.NextTransition("shop-door", now));

        // Day 1 at 10:00 (34.0): locked with holiday message.
        now = 34.0;
        game.Step();
        Assert.True(shopLock.Locked);
        Assert.Equal("Closed for Harvest Day.", WhyNot(game, game.Player));

        // Steady-state pointing at a scheduled locked door + stepping Doorways allocates 0 bytes (both under holiday and normal closed hours).
        game.LookAt(new(0, 1.4f, 0));
        Assert.Equal("shop-door", game.Pointing.At?.Id);
        Memory.None(Measure);

        now = 22.0;
        game.Pointing.Look(game.Gaze);
        Assert.Equal("Locked. Opens at 08:00.", game.Pointing.Offered[0].WhyNot);
        Memory.None(Measure);

        long Measure()
        {
            for (int i = 0; i < 3; i++)
            {
                game.Pointing.Look(game.Gaze);
                game.Step();
            }
            return Memory.Least(5, () =>
            {
                for (int i = 0; i < 100; i++)
                {
                    game.Pointing.Look(game.Gaze);
                    game.Step();
                }
            });
        }
    });

    private sealed class TestDoorRules : IScheduledDoorRules
    {
        internal HashSet<ActorId> Keys { get; } = [];
        internal bool OpenOnUnlockFlag { get; set; }
        internal ManualOverridePolicy Policy { get; set; } = ManualOverridePolicy.UntilNextTransition;
        public bool HasKey(in Asking asking, KeyLock its) => Keys.Contains(asking.Who);
        public ManualOverridePolicy OverridePolicy(KeyLock its, bool locked) => Policy;
        public bool OpenOnUnlock(KeyLock its) => OpenOnUnlockFlag;
    }

    private sealed class PlainTime : ITimeRules;
}
