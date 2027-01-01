using RustyWorlds.Saving;

namespace RustyWorlds.Tests.Saving;

/// <summary>When a game that saves itself does so, and into which slot, without any game or file.</summary>
public sealed class AutosaveTests
{
    private bool falls, wanted = true, on = true;

    /// <summary>Saves on arriving, before a rest, on quitting and every 600 seconds, at least 60 apart, and never in a fall.</summary>
    private Autosave Make()
    {
        Autosave autosave = new(60, () => on);
        autosave.For("arriving", () => wanted);
        autosave.For("resting");
        autosave.For("quitting");
        autosave.Every("playing", () => 600);
        autosave.NotWhile("a fall", () => falls);
        return autosave;
    }

    [Fact]
    public void What_is_due_waits_for_a_good_moment_and_several_reasons_make_one_save()
    {
        Autosave autosave = Make();
        autosave.Passed(599);
        falls = true;
        autosave.Ask("arriving");
        autosave.Ask("arriving");
        autosave.Passed(1);
        Assert.Equal((null, "a fall", true), (autosave.Look(), autosave.NotNow, autosave.IsDue));
        falls = false;
        Assert.Equal(["arriving", "playing"], autosave.Look()!);
        Assert.Equal((null, true), (autosave.Look(), autosave.IsBeingMade));
        autosave.Written();
        autosave.Passed(599);
        Assert.Null(autosave.Look());
        autosave.Passed(1);
        Assert.Equal(["playing"], autosave.Look()!);
    }

    /// <summary>Through a door and back ten times in a minute makes one save, and what came too early isn't lost.</summary>
    [Fact]
    public void Two_are_never_closer_together_than_the_game_says()
    {
        Autosave autosave = Make();
        autosave.Passed(60);
        int made = 0;
        for (int i = 0; i < 10; i++)
        {
            autosave.Ask("arriving");
            if (autosave.Look() is not null)
            {
                autosave.Written();
                made++;
            }
            autosave.Passed(5);
        }
        Assert.Equal(1, made);
        autosave.Passed(10);
        Assert.Equal(["arriving"], autosave.Look()!);
    }

    [Fact]
    public void What_failed_is_due_again_later_and_the_player_is_told_once()
    {
        Autosave autosave = Make();
        autosave.Passed(60);
        autosave.Ask("arriving");
        Assert.NotNull(autosave.Look());
        autosave.Ask("resting");
        Assert.True(autosave.NotWritten());
        Assert.Null(autosave.Look());
        autosave.Passed(60);
        Assert.Equal(["arriving", "resting"], autosave.Look()!);
        Assert.False(autosave.NotWritten());
        autosave.Passed(60);
        Assert.NotNull(autosave.Look());
        autosave.Written();
        autosave.Passed(60);
        autosave.Ask("arriving");
        Assert.NotNull(autosave.Look());
        Assert.True(autosave.NotWritten());
    }

    [Fact]
    public void Before_a_rest_and_on_quitting_it_is_now_or_not_at_all()
    {
        Autosave autosave = Make();
        autosave.Passed(30);
        Assert.Equal((null, false), (autosave.Now("resting"), autosave.IsDue));
        falls = true;
        Assert.Equal((null, false), (autosave.Now("quitting", evenSoSoon: true), autosave.IsDue));
        falls = false;
        autosave.Ask("arriving");
        Assert.Equal(["arriving", "quitting"], autosave.Now("quitting", evenSoSoon: true)!);
        // While one is being made there is no second.
        Assert.Null(autosave.Now("quitting", evenSoSoon: true));
    }

    [Fact]
    public void What_is_switched_off_asks_for_nothing_and_isnt_made_later_either()
    {
        Autosave autosave = Make();
        autosave.Passed(60);
        autosave.Ask("arriving");
        wanted = false;
        Assert.Null(autosave.Look());
        wanted = true;
        Assert.Null(autosave.Look());
        autosave.Ask("resting");
        on = false;
        Assert.Null(autosave.Look());
        autosave.Ask("arriving");
        Assert.Null(autosave.Now("quitting", evenSoSoon: true));
        on = true;
        Assert.Null(autosave.Look());
    }

    [Fact]
    public void A_save_made_by_hand_covers_what_was_due()
    {
        Autosave autosave = Make();
        autosave.Passed(590);
        autosave.Ask("arriving");
        autosave.SavedByHand();
        autosave.Passed(599);
        Assert.Null(autosave.Look());
        autosave.Passed(1);
        Assert.Equal(["playing"], autosave.Look()!);
    }

    [Fact]
    public void Looking_at_every_step_costs_no_memory() => Memory.None(() =>
    {
        Autosave autosave = Make();
        falls = true;
        autosave.Passed(1);
        autosave.Look();
        autosave.Ask("arriving");
        autosave.Look();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            autosave.Passed(1 / 60d);
            autosave.Look();
        }
        return GC.GetAllocatedBytesForCurrentThread() - before;
    });

    [Fact]
    public void A_free_slot_comes_first_and_then_the_oldest()
    {
        AutosaveSlots slots = new("auto", 3);
        Assert.Equal("auto-1", slots.Next([]));
        Assert.Equal("auto-2", slots.Next(["quick", "auto-1", "auto-3"]));
        Assert.Equal("auto-2", slots.Next(["quick", "auto-5", "auto-2", "auto-3", "auto-1"]));
    }
}
