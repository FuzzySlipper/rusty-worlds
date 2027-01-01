using System.Text.Json;
using Crossroads.Houses;
using Crossroads.Saving;
using RustyWorlds.Containers;
using RustyWorlds.Lasting;
using RustyWorlds.Trading;

namespace Crossroads.Tests.Houses;

/// <summary>
/// Named Crossroads proof tests exercising the public <see cref="Stashes"/>, <see cref="Directives"/>, and
/// <see cref="Chronicle"/> APIs composed with <see cref="Sites"/>, <see cref="RustyWorlds.Time.Clock"/>,
/// <see cref="RustyWorlds.Handling.Contents"/>, <see cref="RustyWorlds.Actors.Harm"/>, and
/// <see cref="RustyWorlds.Questing.Quests"/>.
/// </summary>
public sealed class HoldingsChronicleTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Burning_site_evacuation_and_selective_burn_hold_across_leave_sleep_save_and_return(bool evacuate, bool saveMidFire)
    {
        HarbourHoldings world = new();
        if (evacuate)
        {
            // Standing steward protects the shop chest and evacuates to the stone cellar when threatened.
            world.Directives.Issue(new DirectiveSpec("shop-stake", "harbour-steward", Owner.Of(world.Player), StandingPosture.Hold, FirstAt: HarbourHoldings.Day)
            {
                Site = HarbourHoldings.ShopSite,
                Part = HarbourHoldings.GroundPart,
                Stash = HarbourHoldings.ShopChest,
                FallbackStash = HarbourHoldings.SafeVault,
                EvacuateWhenThreatened = true,
            }, issuedAt: 0);
        }

        // Fire damages ground floor at t=10 (threatening shop chest) and collapses shop + attic at t=20.
        world.LightShop(damagedAt: 10, goneAt: 20);
        world.LeaveShop();
        world.Sleep(12);

        if (saveMidFire) world = Reload(world);

        world.Sleep(15);
        world.ReturnToShop();

        Assert.Equal(Left.Gone, world.Site(HarbourHoldings.ShopSite).Part(HarbourHoldings.GroundPart).Left);
        Assert.Equal(Left.Gone, world.Site(HarbourHoldings.ShopSite).Part(HarbourHoldings.AtticPart).Left);
        Assert.Empty(world.Warned);

        History deed = world.Histories.Of(HarbourHoldings.DeedName)!;
        if (evacuate)
        {
            // Everything evacuated to safe vault before collapse; deed is intact and Chronicle recorded exact moved count (15 coins + 6 grain + 2 uniques = 23).
            Assert.False(deed.IsOver);
            Assert.Equal(HarbourHoldings.SafeVault, deed.Last.InName);
            Assert.Equal("coin 15, grain 6, deed, iron-box", world.ContentsOf(HarbourHoldings.SafeVault));
            Assert.Equal("", world.ContentsOf(HarbourHoldings.ShopChest));
            ChronicleEntry evacuated = Assert.Single(world.Chronicle.Entries, e => e.Kind == ChronicleKind.StashEvacuated && e.Subject == HarbourHoldings.ShopChest);
            Assert.Equal("23", evacuated.Facts!["moved"]);
        }
        else
        {
            // Burnables (grain + followed deed) burnt cleanly; metal (coin + iron-box) survived in ashes!
            Assert.True(deed.IsOver);
            Assert.Equal((Became.Burnt, HarbourHoldings.ShopChest, 20d), (deed.Last.What, deed.Last.InName, deed.Last.At));
            Assert.Equal("coin 15, iron-box", world.ContentsOf(HarbourHoldings.ShopChest));
            Assert.Contains(world.Chronicle.Entries, e => e.Kind == ChronicleKind.StashDestroyed && e.Subject == HarbourHoldings.ShopChest);
        }
    }

    [Fact]
    public void Standing_directives_settle_identically_on_the_single_clock_across_step_sleep_save_and_ruin_rebuild()
    {
        string slept = RunThreeDays(w => w.Sleep(3 * HarbourHoldings.Day), saveAtDay: null);
        string stepped = RunThreeDays(w => w.StepHours(3 * HarbourHoldings.Day), saveAtDay: null);
        string saved = RunThreeDays(w => w.Sleep(1.5 * HarbourHoldings.Day), saveAtDay: 1.5);

        Assert.Equal(slept, stepped);
        Assert.Equal(slept, saved);

        // Site ruin interrupts the shop stake; rebuilding resumes it automatically on Clock.Look().
        HarbourHoldings world = new();
        Directive stake = world.Directives.Issue(new DirectiveSpec("shop-stake", "shop-clerk", Owner.Of(world.Player), StandingPosture.Trade, FirstAt: HarbourHoldings.Day)
        {
            Site = HarbourHoldings.ShopSite,
            Part = HarbourHoldings.GroundPart,
            Stash = HarbourHoldings.ShopChest,
            PauseOnRuin = true,
        }, issuedAt: 0);

        world.Sleep(HarbourHoldings.Day + 1);
        Assert.Equal(1, world.Directives.Find(stake.Number)!.Runs);

        world.LightShop(damagedAt: world.Clock.Now + 1, goneAt: world.Clock.Now + 2);
        world.Sleep(4);
        Assert.Equal((DirectiveStatus.Paused, DirectiveReason.SiteRuined), (world.Directives.Find(stake.Number)!.Status, world.Directives.Find(stake.Number)!.PauseReason));

        world.Sleep(2 * HarbourHoldings.Day);
        Assert.Equal(1, world.Directives.Find(stake.Number)!.Runs);

        int executedBeforeRebuild = world.Chronicle.CountMatching(new ChronicleQuery { Kind = ChronicleKind.DirectiveExecuted, Actor = "shop-clerk" });
        Assert.Equal(1, executedBeforeRebuild);

        world.RebuildShop();
        Assert.Equal(DirectiveStatus.Active, world.Directives.Find(stake.Number)!.Status);
        // Rebuilding resumes the directive without logging a phantom execution before the next sale!
        Assert.Equal(executedBeforeRebuild, world.Chronicle.CountMatching(new ChronicleQuery { Kind = ChronicleKind.DirectiveExecuted, Actor = "shop-clerk" }));
        Assert.Equal(1, world.Chronicle.CountMatching(new ChronicleQuery { Kind = ChronicleKind.DirectiveResumed, Actor = "shop-clerk" }));

        // Restock grain after the fire burnt the old grain so the resumed shop stake can sell again.
        Assert.NotNull(world.BuyGrainFromDepot(sacks: 4, coinsPaid: 4));

        world.Sleep(HarbourHoldings.Day + 1);
        Assert.Equal(2, world.Directives.Find(stake.Number)!.Runs);
        Assert.Equal(2, world.Chronicle.CountMatching(new ChronicleQuery { Kind = ChronicleKind.DirectiveExecuted, Actor = "shop-clerk" }));

        static string RunThreeDays(Action<HarbourHoldings> run, double? saveAtDay)
        {
            HarbourHoldings world = new();
            world.Directives.Issue(new DirectiveSpec("wagon", "north-carter", Owner.Of(world.Player), StandingPosture.Supply, FirstAt: 6)
            {
                Site = HarbourHoldings.ShopSite,
                Part = HarbourHoldings.GroundPart,
                Stash = HarbourHoldings.ShopChest,
            }, issuedAt: 0);
            world.Directives.Issue(new DirectiveSpec("shop-stake", "shop-clerk", Owner.Of(world.Player), StandingPosture.Trade, FirstAt: 18)
            {
                Site = HarbourHoldings.ShopSite,
                Part = HarbourHoldings.GroundPart,
                Stash = HarbourHoldings.ShopChest,
            }, issuedAt: 0);

            if (saveAtDay is double split)
            {
                world.Sleep(split * HarbourHoldings.Day);
                world = Reload(world);
            }
            run(world);
            return $"{world.ContentsOf(HarbourHoldings.ShopChest)}|{string.Join(';', world.Chronicle.Entries.Select(e => $"{e.Sequence}:{e.At:0.##}:{e.Kind}:{e.Subject}"))}";
        }
    }

    [Fact]
    public void Chronicle_captures_live_deaths_sites_deals_directives_and_quest_milestones_through_save_and_reload()
    {
        // Trigger ONLY real domain actions — zero manual Chronicle.Record* calls in this test!
        HarbourHoldings world = new();

        // 1. Live quest acceptance via Quests.
        world.TakeCharterQuest();

        // 2. Live trade deal via Contents.Do(new Deal(...)).
        Assert.NotNull(world.BuyGrainFromDepot(sacks: 3, coinsPaid: 5));

        // 3. Live standing directive running on the single Clock.
        world.Directives.Issue(new DirectiveSpec("wagon", "north-carter", Owner.Of(world.Player), StandingPosture.Supply, FirstAt: 6)
        {
            Site = HarbourHoldings.ShopSite,
            Part = HarbourHoldings.GroundPart,
            Stash = HarbourHoldings.ShopChest,
        }, issuedAt: 0);
        world.Sleep(8);

        // 4. Live death & political milestone via Ledger/Harm.
        world.Kill(world.HarbourMaster, "assassination");

        // Save and reload mid-run through JSON!
        long countBeforeSave = world.Chronicle.Count;
        long seqBeforeSave = world.Chronicle.LastSequence;
        world = Reload(world);
        Assert.Equal((countBeforeSave, seqBeforeSave), (world.Chronicle.Count, world.Chronicle.LastSequence));

        // 5. Live site fire, stash destruction, directive pause, and site rebuild after reload.
        world.LightShop(damagedAt: world.Clock.Now + 2, goneAt: world.Clock.Now + 5);
        world.Sleep(6);
        world.RebuildShop();

        // 6. Live quest completion after reload.
        world.DeliverCharter();

        // Verify all domain-fed facts appeared in strict sequence order without any manual test inserts!
        string[] kinds = [.. world.Chronicle.Entries.Select(e => e.Kind)];
        Assert.Contains(ChronicleKind.QuestMilestone, kinds);
        Assert.Contains(ChronicleKind.Deal, kinds);
        Assert.Contains(ChronicleKind.DirectiveIssued, kinds);
        Assert.Contains(ChronicleKind.DirectiveExecuted, kinds);
        Assert.Contains(ChronicleKind.Death, kinds);
        Assert.Contains(ChronicleKind.PoliticalMilestone, kinds);
        Assert.Contains(ChronicleKind.SiteDamaged, kinds);
        Assert.Contains(ChronicleKind.StashThreatened, kinds);
        Assert.Contains(ChronicleKind.SiteDestroyed, kinds);
        Assert.Contains(ChronicleKind.StashDestroyed, kinds);
        Assert.Contains(ChronicleKind.DirectivePaused, kinds);
        Assert.Contains(ChronicleKind.SiteRebuilt, kinds);

        // Sequence numbers strictly monotonic across save/reload boundary.
        for (int i = 0; i < world.Chronicle.Entries.Count; i++)
            Assert.Equal(i + 1, world.Chronicle.Entries[i].Sequence);

        // Reload once more and confirm exact continuity.
        HarbourHoldings again = Reload(world);
        Assert.Equal(
            world.Chronicle.Entries.Select(e => (e.Sequence, e.At, e.Kind, e.Place, e.Subject, e.Cause, e.PlayerInvolved)),
            again.Chronicle.Entries.Select(e => (e.Sequence, e.At, e.Kind, e.Place, e.Subject, e.Cause, e.PlayerInvolved)));
        Assert.NotEmpty(again.Chronicle.ForPlayer());
        Assert.NotEmpty(again.Chronicle.ByPlace(HarbourHoldings.ShopSite));
        Assert.NotEmpty(again.Chronicle.ByActor("harbour-master"));
    }

    private static HarbourHoldings Reload(HarbourHoldings world)
    {
        HarbourHoldingsSave saved = JsonSerializer.Deserialize<HarbourHoldingsSave>(JsonSerializer.Serialize(world.Save(), AsJson.Whole), AsJson.Whole)!;
        return new HarbourHoldings(saved);
    }
}
