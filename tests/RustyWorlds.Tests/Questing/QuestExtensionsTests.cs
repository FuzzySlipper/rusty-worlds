using System.Text.Json;
using RustyWorlds.Questing;
using RustyWorlds.Time;

namespace RustyWorlds.Tests.Questing;

/// <summary>
/// Closes/Stops on steps, repeating and edge-triggered retriggering waits, durable per-quest facts,
/// play-time limits, and quest-scoped prompt holds.
/// </summary>
public sealed class QuestExtensionsTests
{
    private readonly List<string> told = [], warned = [];
    private readonly HashSet<string> so = [];

    private Quests Of(params QuestKind[] kinds) => new(kinds, warned.Add);

    private static void Settled(Quests quests, double at = 0)
    {
        for (int i = 0; quests.Look(at); i++) Assert.True(i < 100_000, "It never ends.");
    }

    // ------------------------------------------------------------------
    // 1. QuestStep.Closes & QuestStep.Stops
    // ------------------------------------------------------------------

    [Fact]
    public void Closes_shuts_an_open_wait_and_Stops_cancels_a_running_limit()
    {
        QuestKind kind = new("branch", ["took A", "took B", "late"],
        [
            new("begin", _ => so.Contains("begin")) { Opens = ["path A", "path B"], Starts = ["deadline"] },
            new("path A", _ => so.Contains("A"), _ => told.Add("A")) { AtFirst = false, Closes = ["path B"], Stops = ["deadline"], Opens = ["finish A"] },
            new("path B", _ => so.Contains("B"), _ => told.Add("B")) { AtFirst = false, Ends = "took B" },
            new("finish A", _ => so.Contains("finish"), _ => told.Add("finish A")) { AtFirst = false, Ends = "took A" },
        ])
        {
            Limits = [new("deadline", _ => 10, "time runs out") { Ends = "late", Then = _ => told.Add("late") }],
        };
        Assert.Empty(QuestKind.Check([kind], []));

        Quests quests = Of(kind);
        Quest quest = quests.Take("branch", 0);
        so.Add("begin");
        Settled(quests, 1);
        Assert.Equal(["path A", "path B"], quest.Waits);
        Assert.Equal(10d, quests.NextAt);

        // Taking path A closes path B and stops deadline before Then runs.
        so.Add("A");
        Settled(quests, 2);
        Assert.Equal(["A"], told);
        Assert.Equal(["finish A"], quest.Waits);
        Assert.Empty(quest.Limits);
        Assert.Null(quests.NextAt);
        Assert.Null(quest.Until("deadline"));

        // Neither path B nor the stopped deadline can fire now.
        so.Add("B");
        quests.SettleAt(20);
        Settled(quests, 20);
        Assert.True(quest.IsOpen);
        Assert.Equal(["A"], told);

        so.Add("finish");
        Settled(quests, 21);
        Assert.Equal("took A", quest.End);
        Assert.Empty(warned);
    }

    [Fact]
    public void Closes_and_Stops_are_no_ops_when_not_active_and_run_before_Opens_and_Starts()
    {
        bool window = true;
        int fires = 0;
        QuestKind kind = new("reset", ["done"],
        [
            new("pulse", _ => window, _ => fires++) { Retriggers = true },
            new("refresh", _ => so.Contains("refresh")) { Closes = ["pulse", "never open"], Opens = ["pulse"], Stops = ["timer"], Starts = ["timer"] },
            new("never open", _ => false) { AtFirst = false },
            new("done", _ => so.Contains("done")) { Ends = "done" },
        ])
        {
            Limits = [new("timer", _ => so.Contains("refresh") ? 50 : 10, "countdown") { Ends = "done" }],
        };

        Quests quests = Of(kind);
        Quest quest = quests.Take("reset", 0);
        Settled(quests, 1);
        Assert.Equal(1, fires);

        // Refresh closes then re-opens pulse (re-arming it while window is still true) and stops then restarts timer.
        so.Add("refresh");
        Settled(quests, 2);
        Assert.Equal(2, fires);
        Assert.Equal(50d, quest.Until("timer"));
        Assert.Equal(50d, quests.NextAt);
        Assert.Empty(warned);
    }

    [Fact]
    public void Stops_cancels_a_PlaySeconds_limit_and_recalculates_NextPlayAt_immediately()
    {
        QuestKind kind = new("escort", ["safe", "ambushed"],
        [
            new("start", _ => so.Contains("start")) { Starts = ["ambush"], Opens = ["arrive"] },
            new("arrive", _ => so.Contains("arrive")) { AtFirst = false, Stops = ["ambush"], Opens = ["report"] },
            new("report", _ => so.Contains("report")) { AtFirst = false, Ends = "safe" },
        ])
        {
            Limits = [new("ambush", _ => 30, "bandits strike") { Counts = LimitCounts.PlaySeconds, Ends = "ambushed" }],
        };

        Quests quests = Of(kind);
        Quest quest = quests.Take("escort", 0);
        so.Add("start");
        Settled(quests, 1);
        Assert.Equal(30d, quests.NextPlayAt);
        Assert.Null(quests.NextAt);

        so.Add("arrive");
        Settled(quests, 2);
        Assert.Null(quests.NextPlayAt);
        quests.SettlePlayAt(60, 2);
        Assert.True(quest.IsOpen);
    }

    // ------------------------------------------------------------------
    // 2. Wait.Repeats & Wait.Retriggers
    // ------------------------------------------------------------------

    [Fact]
    public void Repeats_fires_multiple_waves_and_stops_when_condition_becomes_false_or_closed()
    {
        QuestKind kind = new("waves", ["cleared"],
        [
            new("wave",
                quest => so.Contains("wave") && int.Parse(quest.Fact("waves") ?? "0") < 3,
                quest =>
                {
                    int next = int.Parse(quest.Fact("waves") ?? "0") + 1;
                    quest.SetFact("waves", next.ToString());
                    told.Add($"wave {next}");
                }) { Repeats = true, On = ["spawn"] },
            new("clear", quest => quest.Fact("waves") == "3", _ => told.Add("done")) { Ends = "cleared" },
        ]);
        Assert.Empty(QuestKind.Check([kind], ["spawn"]));

        Quests quests = Of(kind);
        Quest quest = quests.Take("waves", 0);
        Settled(quests, 1);
        Assert.Empty(told);

        so.Add("wave");
        quests.Tell("spawn");
        Settled(quests, 2);
        Assert.Equal(["wave 1", "wave 2", "wave 3", "done"], told);
        Assert.Equal("cleared", quest.End);
        Assert.Empty(warned);
    }

    [Fact]
    public void Repeats_wait_can_close_itself_and_infinite_repeat_is_caught_by_loop_fuse()
    {
        Quests quests = Of(
            new QuestKind("self-close", ["done"],
            [
                new("once", _ => true, _ => told.Add("once")) { Repeats = true, Closes = ["once"] },
                new("finish", _ => so.Contains("finish")) { Ends = "done" },
            ]),
            new QuestKind("runaway", ["done"],
            [
                new("spin", _ => true, _ => { }) { Repeats = true },
                new("never", _ => false) { Ends = "done" },
            ]),
            new QuestKind("good", ["done"],
            [
                new("ok", _ => true, _ => told.Add("good")) { Ends = "done" },
            ]));

        Quest selfClose = quests.Take("self-close", 0);
        Quest runaway = quests.Take("runaway", 0);
        Quest good = quests.Take("good", 0);
        Settled(quests, 1);

        Assert.Equal(["once", "good"], told);
        Assert.True(selfClose.IsOpen);
        Assert.DoesNotContain("once", selfClose.Waits);
        Assert.NotNull(runaway.Fault);
        Assert.Contains("goes round for ever", runaway.Fault);
        Assert.Equal("done", good.End);
        Assert.Single(warned);
    }

    [Fact]
    public void Retriggers_fires_once_per_window_rearms_when_false_and_does_not_double_fire_over_save()
    {
        double hour = 8;
        QuestKind kind = new("market", ["done"],
        [
            new("daily open",
                _ => hour % 24 >= 9 && hour % 24 < 11,
                quest =>
                {
                    int days = int.Parse(quest.Fact("days") ?? "0") + 1;
                    quest.SetFact("days", days.ToString());
                    told.Add($"open day {days} at {hour}");
                }) { Retriggers = true },
            new("close", _ => so.Contains("done")) { Ends = "done" },
        ]);
        Assert.Empty(QuestKind.Check([kind], []));

        Quests quests = Of(kind);
        Quest quest = quests.Take("market", 8);

        // Before window: silent.
        Settled(quests, 8);
        Assert.Empty(told);

        // Enter window at 09:00: fires once and disarms.
        hour = 9;
        Settled(quests, 9);
        Assert.Equal(["open day 1 at 9"], told);
        Assert.Contains(Quests.Why(quest, at => $"h{at}"), line => line.Contains("(waiting to reset)"));

        // Still in window at 09:30: stays silent.
        hour = 9.5;
        Settled(quests, 9.5);
        Assert.Single(told);

        // Save and reload mid-window at 10:00: must NOT double-fire!
        QuestsState saved = quests.Read();
        string json = JsonSerializer.Serialize(saved);
        QuestsState roundTripped = JsonSerializer.Deserialize<QuestsState>(json)!;
        Quests reloaded = Of(kind);
        reloaded.Restore(roundTripped);
        hour = 10;
        Settled(reloaded, 10);
        Assert.Single(told);

        // Leave window at 11:00: re-arms without firing.
        hour = 11;
        Settled(reloaded, 11);
        Assert.Single(told);
        Assert.DoesNotContain(Quests.Why(reloaded.All[0], at => $"h{at}"), line => line.Contains("(waiting to reset)"));

        // Next day at 09:00 (hour 33): fires again!
        hour = 33;
        Settled(reloaded, 33);
        Assert.Equal(["open day 1 at 9", "open day 2 at 33"], told);

        // Still in window at 34: silent.
        hour = 34;
        Settled(reloaded, 34);
        Assert.Equal(2, told.Count);
        Assert.Empty(warned);
    }

    [Fact]
    public void Opening_already_open_Retriggers_wait_preserves_armed_state_and_both_flags_work_cleanly()
    {
        bool active = true;
        int fires = 0;
        QuestKind kind = new("edge", ["done"],
        [
            new("signal", _ => active, _ => fires++) { Repeats = true, Retriggers = true },
            new("poke", _ => so.Contains("poke")) { Opens = ["signal"] },
            new("end", _ => so.Contains("end")) { Ends = "done" },
        ]);

        Quests quests = Of(kind);
        quests.Take("edge", 0);
        Settled(quests, 1);
        Assert.Equal(1, fires);

        // Opening an already-open disarmed Retriggers wait must keep it disarmed.
        so.Add("poke");
        Settled(quests, 2);
        Assert.Equal(1, fires);

        // Dropping active to false re-arms it, then true fires a second time.
        active = false;
        Settled(quests, 3);
        active = true;
        Settled(quests, 4);
        Assert.Equal(2, fires);
    }

    // ------------------------------------------------------------------
    // 3. Durable Per-Quest Facts & Backward-Compatible Saves
    // ------------------------------------------------------------------

    [Fact]
    public void Facts_store_read_clear_persist_and_print_sorted_in_Why()
    {
        QuestKind kind = new("bounty", ["done"],
        [
            new("kill", _ => so.Contains("kill"), quest =>
            {
                int kills = int.Parse(quest.Fact("kills") ?? "0") + 1;
                quest.SetFact("kills", kills.ToString());
                quest.SetFact("choice", "spared");
                quest.SetFact("alpha", "1");
            }) { Ends = "done" },
        ]);

        Quests quests = Of(kind);
        Quest quest = quests.Take("bounty", 0);
        Assert.Empty(quest.Facts);
        Assert.Null(quest.Fact("kills"));
        Assert.False(quest.ClearFact("kills"));

        quest.SetFact("kills", "2");
        quest.SetFact("temp", "remove-me");
        Assert.Equal("2", quest.Fact("kills"));
        Assert.True(quest.ClearFact("temp"));
        Assert.Null(quest.Fact("temp"));

        Assert.Throws<ArgumentException>(() => quest.Fact(""));
        Assert.Throws<ArgumentException>(() => quest.SetFact("   ", "x"));
        Assert.Throws<ArgumentNullException>(() => quest.SetFact("k", null!));
        Assert.Throws<ArgumentException>(() => quest.ClearFact(""));

        // Ending step's Then can still write facts cleanly.
        so.Add("kill");
        Settled(quests, 5);
        Assert.Equal("3", quest.Fact("kills"));
        Assert.Equal("spared", quest.Fact("choice"));
        Assert.Equal("1", quest.Fact("alpha"));

        // Why prints facts sorted by key.
        List<string> why = [.. Quests.Why(quest, at => $"t{at}")];
        List<string> factLines = [.. why.Where(line => line.StartsWith("  fact ", StringComparison.Ordinal))];
        Assert.Equal(["  fact 'alpha' = 1", "  fact 'choice' = spared", "  fact 'kills' = 3"], factLines);

        // Save/reload preserves all facts, and mutating original quest after Read does not alter saved snapshot.
        QuestsState saved = quests.Read();
        quest.SetFact("kills", "999");
        Quests reloaded = Of(kind);
        reloaded.Restore(saved);
        Quest restored = Assert.Single(reloaded.All);
        Assert.Equal("3", restored.Fact("kills"));
        Assert.Equal("spared", restored.Fact("choice"));
        Assert.Equal("1", restored.Fact("alpha"));
        Assert.Equal(3, restored.Facts.Count);
    }

    [Fact]
    public void Mutating_facts_inside_read_only_predicates_throws_InvalidOperationException()
    {
        bool directThrewInIsSo = false, directThrewInOf = false, directThrewInIsLost = false, directThrewInLossIsSo = false;
        bool lostPart = false;

        QuestKind guarded = new("guarded", ["done", "came to nothing"],
        [
            new("check", quest =>
            {
                Assert.Throws<InvalidOperationException>(() => quest.SetFact("bad", "1"));
                Assert.Throws<InvalidOperationException>(() => quest.ClearFact("bad"));
                directThrewInIsSo = true;
                return false;
            })
            {
                On = ["ping"],
                Of = quest =>
                {
                    Assert.Throws<InvalidOperationException>(() => quest.SetFact("of", "1"));
                    directThrewInOf = true;
                    return "target";
                },
                Ends = "done",
            },
        ])
        {
            Parts =
            [
                new("guide", _ => ["ann"], null)
                {
                    IsLost = (quest, _) =>
                    {
                        Assert.Throws<InvalidOperationException>(() => quest.SetFact("lost", "1"));
                        directThrewInIsLost = true;
                        return lostPart;
                    },
                    Losses =
                    [
                        new("gone", quest =>
                        {
                            Assert.Throws<InvalidOperationException>(() => quest.SetFact("loss", "1"));
                            directThrewInLossIsSo = true;
                            return true;
                        }) { Ends = "came to nothing" },
                    ],
                },
            ],
        };

        // Uncaught mutation inside IsSo isolates and faults only that quest.
        QuestKind uncaught = new("uncaught", ["done"],
        [
            new("mutate", quest =>
            {
                quest.SetFact("illegal", "yes");
                return true;
            }) { Ends = "done" },
        ]);

        Quests quests = Of(guarded, uncaught);
        Quest good = quests.Take("guarded", 0);
        Quest bad = quests.Take("uncaught", 0);
        quests.Tell("ping", "target");
        Settled(quests, 1);
        lostPart = true;
        Settled(quests, 2);

        Assert.True(directThrewInIsSo);
        Assert.True(directThrewInOf);
        Assert.True(directThrewInIsLost);
        Assert.True(directThrewInLossIsSo);
        Assert.Equal("came to nothing", good.End);
        Assert.Null(good.Fault);
        Assert.NotNull(bad.Fault);
        Assert.Contains("read-only predicate", bad.Fault);
        Assert.Single(warned);
    }

    [Fact]
    public void Old_save_JSON_without_new_fields_deserializes_and_restores_seamlessly()
    {
        // Legacy save JSON predating Armed, Counts, Facts, HeldBy, HeldAt, HeldPlayAt.
        const string legacyJson = """
        {
          "Taken": 2,
          "Quests": [
            {
              "Name": "legacy, 1",
              "Kind": "legacy",
              "Began": 4.0,
              "Waits": [{ "Name": "watch", "Since": 4.0, "Asks": true }],
              "Limits": [{ "Name": "noon", "Until": 12.0, "Since": 4.0 }],
              "Came": [],
              "Parts": []
            }
          ]
        }
        """;

        QuestsState saved = JsonSerializer.Deserialize<QuestsState>(legacyJson)!;
        QuestState qState = Assert.Single(saved.Quests);
        Assert.Null(qState.Facts);
        Assert.Null(qState.HeldBy);
        Assert.Null(qState.HeldAt);
        Assert.Null(qState.HeldPlayAt);
        Assert.True(Assert.Single(qState.Waits).Armed);
        Assert.Equal(LimitCounts.Hours, Assert.Single(qState.Limits).Counts);

        bool triggered = false;
        QuestKind kind = new("legacy", ["done", "late"],
        [
            new("watch", _ => so.Contains("go"), _ => triggered = true) { Retriggers = true },
            new("end", _ => false) { Ends = "done" },
        ])
        {
            Limits = [new("noon", _ => 12, "noon") { Ends = "late" }],
        };

        Quests quests = Of(kind);
        quests.Restore(saved);
        Quest restored = Assert.Single(quests.All);
        Assert.False(restored.IsHeld);
        Assert.Empty(restored.Facts);
        Assert.Equal(12d, quests.NextAt);
        Assert.Null(quests.NextPlayAt);

        // Armed defaulted to true so the retriggering wait fires cleanly when condition becomes true.
        so.Add("go");
        Settled(quests, 5);
        Assert.True(triggered);
    }

    // ------------------------------------------------------------------
    // 4. LimitCounts.PlaySeconds & Quests.Hold / Quests.Release
    // ------------------------------------------------------------------

    [Fact]
    public void PlaySeconds_limits_advance_independently_of_world_hours_fast_travel()
    {
        double playClock = 10;
        QuestKind kind = new("patrol", ["done", "timed out", "play expired"],
        [
            new("begin", _ => so.Contains("begin")) { Starts = ["world deadline", "play timer"] },
            new("finish", _ => so.Contains("finish")) { Ends = "done" },
        ])
        {
            Limits =
            [
                new("world deadline", quest => quest.Began + 48, "two days") { Ends = "timed out" },
                new("play timer", _ => playClock + 30, "30 seconds of play") { Counts = LimitCounts.PlaySeconds, Ends = "play expired", Then = quest => told.Add($"play expired at h{quest.EndedAt}") },
            ],
        };
        Assert.Empty(QuestKind.Check([kind], []));

        Quests quests = Of(kind);
        Quest quest = quests.Take("patrol", 100);
        so.Add("begin");
        Settled(quests, 100);

        Assert.Equal(148d, quests.NextAt);
        Assert.Equal(40d, quests.NextPlayAt);
        Assert.Contains(Quests.Why(quest, at => $"h{at}"), line => line.Contains("comes at 40s of play"));

        // Fast travel 40 world hours (from 100 to 140) without advancing play time: PlaySeconds limit must NOT fire!
        Clock clock = new(new Rules(), [new Due("quests", () => quests.NextAt, quests.SettleAt), new LooksAgain("quests", quests.Look)], 100);
        clock.Begin("fast travel", 40);
        Assert.Equal(Passing.Over, clock.Pass());
        Assert.Equal(140d, clock.Now);
        Assert.True(quest.IsOpen);
        Assert.Equal(40d, quests.NextPlayAt);

        // SettlePlayAt below 40 does nothing; at 40 settles play timer with world time recorded.
        quests.SettlePlayAt(39.9, clock.Now);
        Assert.True(quest.IsOpen);
        quests.SettlePlayAt(40, clock.Now);
        Assert.Equal("play expired", quest.End);
        Assert.Equal(140d, quest.EndedAt);
        Assert.Equal(["play expired at h140"], told);
        Assert.Null(quests.NextPlayAt);
        Assert.Null(quests.NextAt);
    }

    [Fact]
    public void PlaySeconds_chaining_uses_play_origin_and_breaks_infinite_loops_safely()
    {
        double play = 5;
        QuestKind chain = new("chain", ["done"],
        [
            new("go", _ => true) { Starts = ["first"] },
        ])
        {
            Limits =
            [
                new("first", _ => play + 10, "step 1") { Counts = LimitCounts.PlaySeconds, Starts = ["second"], Then = _ => told.Add("first") },
                new("second", _ => play + 25, "step 2") { Counts = LimitCounts.PlaySeconds, Ends = "done", Then = _ => told.Add("second") },
            ],
        };
        QuestKind loop = new("playloop", ["done"],
        [
            new("go", _ => true) { Starts = ["spin"] },
        ])
        {
            Limits = [new("spin", _ => 0, "always past") { Counts = LimitCounts.PlaySeconds, Starts = ["spin"] }],
        };

        Quests quests = Of(chain, loop);
        // High world time (500) must NOT clamp PlaySeconds limit (15) up to 500!
        Quest good = quests.Take("chain", 500);
        Settled(quests, 500);
        Assert.Equal(15d, quests.NextPlayAt);
        Assert.Equal(15d, good.Until("first"));

        play = 15;
        quests.SettlePlayAt(15, 500);
        Assert.Equal(["first"], told);
        Assert.Equal(40d, quests.NextPlayAt);

        quests.SettlePlayAt(40, 501);
        Assert.Equal(["first", "second"], told);
        Assert.Equal("done", good.End);

        // Infinite PlaySeconds loop faults alone.
        Quest bad = quests.Take("playloop", 501);
        Settled(quests, 501);
        for (int i = 0; i < 1500 && quests.NextPlayAt is not null; i++) quests.SettlePlayAt(40, 501);
        Assert.NotNull(bad.Fault);
        Assert.Contains("goes round for ever", bad.Fault);
    }

    [Fact]
    public void Hold_pauses_only_that_quest_and_Release_shifts_Hours_and_PlaySeconds_limits_including_over_save()
    {
        QuestKind kind = new("escort", ["done", "world late", "play late"],
        [
            new("offer", _ => so.Contains("offer"), quest => told.Add($"{quest.Name}: offer")) { Opens = ["deliver"], Starts = ["world", "play"] },
            new("deliver", _ => so.Contains("deliver"), quest => told.Add($"{quest.Name}: deliver")) { AtFirst = false, On = ["arrived"], Ends = "done" },
        ])
        {
            Limits =
            [
                new("world", quest => quest.Began + 10, "dusk") { Ends = "world late", Then = quest => told.Add($"{quest.Name}: world late") },
                new("play", _ => 50, "patience") { Counts = LimitCounts.PlaySeconds, Ends = "play late", Then = quest => told.Add($"{quest.Name}: play late") },
            ],
        };

        Quests quests = Of(kind);
        Quest held = quests.Take("escort", 0);
        Quest sibling = quests.Take("escort", 0);
        so.Add("offer");
        Settled(quests, 1);

        // Hold quest 1 for a prompt at world=2, play=10.
        quests.Hold(held, "escort prompt", at: 2, playAt: 10);
        Assert.True(held.IsHeld);
        Assert.Equal("escort prompt", held.HeldBy);
        Assert.False(sibling.IsHeld);
        Assert.Contains(Quests.Why(held, at => $"h{at}"), line => line == "  held: escort prompt since h2");

        // Double-hold is refused.
        Assert.Throws<InvalidOperationException>(() => quests.Hold(held, "second", 2, 10));

        // While held, a Tell + Look advances sibling but skips held!
        so.Add("deliver");
        quests.Tell("arrived");
        Settled(quests, 3);
        Assert.Equal("done", sibling.End);
        Assert.True(held.IsOpen);

        // With sibling ended and held paused, NextAt and NextPlayAt are both null!
        Assert.Null(quests.NextAt);
        Assert.Null(quests.NextPlayAt);

        // Advancing world and play time past original deadlines (10h / 50s) does NOT expire the held quest!
        quests.SettleAt(15);
        quests.SettlePlayAt(80, 15);
        Assert.True(held.IsOpen);

        // Save mid-prompt and reload!
        QuestsState saved = quests.Read();
        string json = JsonSerializer.Serialize(saved);
        Quests reloaded = Of(kind);
        reloaded.Restore(JsonSerializer.Deserialize<QuestsState>(json)!);
        Quest restoredHeld = reloaded.Of(held.Name)!;
        Assert.True(restoredHeld.IsHeld);
        Assert.Equal("escort prompt", restoredHeld.HeldBy);
        Assert.Null(reloaded.NextAt);
        Assert.Null(reloaded.NextPlayAt);

        // Release after reload at world=7 (+5 hours held), play=35 (+25 play seconds held).
        so.Remove("deliver");
        reloaded.Release(restoredHeld, at: 7, playAt: 35);
        Assert.False(restoredHeld.IsHeld);
        Assert.Null(restoredHeld.HeldBy);
        Assert.DoesNotContain(Quests.Why(restoredHeld, at => $"h{at}"), line => line.Contains("held:"));

        // Deadlines shifted cleanly: world 10 + 5 = 15, play 50 + 25 = 75!
        Assert.Equal(15d, restoredHeld.Until("world"));
        Assert.Equal(75d, restoredHeld.Until("play"));
        Assert.Equal(15d, reloaded.NextAt);
        Assert.Equal(75d, reloaded.NextPlayAt);

        // Releasing again is a clean no-op.
        reloaded.Release(restoredHeld, at: 8, playAt: 40);
        Assert.Equal(15d, restoredHeld.Until("world"));
        Assert.Equal(75d, restoredHeld.Until("play"));

        // Waits that were ready/told during the hold now fire on the next Look once released.
        so.Add("deliver");
        Settled(reloaded, 8);
        Assert.Equal("done", restoredHeld.End);

        // Holding an ended quest or a quest from another Quests instance is refused.
        Assert.Throws<InvalidOperationException>(() => reloaded.Hold(restoredHeld, "too late", 9));
        Assert.Throws<ArgumentException>(() => quests.Hold(restoredHeld, "wrong owner", 9));
        Assert.Throws<ArgumentException>(() => quests.Release(restoredHeld, 9));
    }

    [Fact]
    public void Holding_from_inside_step_Then_immediately_pauses_subsequent_limits_and_waits()
    {
        Quests quests = null!;
        double now = 1, play = 20;
        QuestKind kind = new("prompted", ["done", "late"],
        [
            new("trigger", _ => true, quest => quests.Hold(quest, "modal question", now, play)) { Opens = ["after"], Starts = ["soon"] },
            new("after", _ => true, _ => told.Add("after")) { AtFirst = false, Ends = "done" },
        ])
        {
            Limits = [new("soon", _ => 1, "immediate") { Ends = "late", Then = _ => told.Add("late") }],
        };
        quests = Of(kind);
        Quest quest = quests.Take("prompted", 1);

        // trigger fires and calls Hold inside Then; neither "after" nor "soon" fires while held!
        Settled(quests, 1);
        Assert.True(quest.IsHeld);
        Assert.Null(quests.NextAt);
        Assert.Empty(told);

        quests.SettleAt(5);
        Assert.True(quest.IsOpen);

        // Release at world=6 (+5 hours): "soon" shifts from 1 to 6, and "after" fires on Look.
        quests.Release(quest, at: 6, playAt: 30);
        Assert.Equal(6d, quest.Until("soon"));
        Settled(quests, 6);
        Assert.Equal("done", quest.End);
        Assert.Equal(["after"], told);
    }

    private sealed class Rules : ITimeRules;
}
