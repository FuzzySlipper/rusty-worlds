using RustyWorlds.Containers;
using RustyWorlds.Handling;
using RustyWorlds.Lasting;
using RustyWorlds.Saving;
using RustyWorlds.Tests.Handling;
using RustyWorlds.Tests.Saving;
using RustyWorlds.Time;
using RustyWorlds.Trading;

namespace RustyWorlds.Tests.Trading;

/// <summary>
/// Clock-driven standing directives for hired wagons, shop stakes, and workshop agents: deterministic execution
/// across stepping, sleep/time-jumps, and save/reload, automatic site-ruin interruption and rebuild resumption,
/// threat-driven evacuation, and zero allocations when idle.
/// </summary>
public sealed class DirectivesTests
{
    private const double Day = 24;

    [Fact]
    public void Standing_directives_produce_identical_results_whether_stepped_slept_or_saved_mid_run()
    {
        string slept = RunWeek(clock => { clock.Begin("sleep", 7 * Day); clock.Pass(); });
        string stepped = RunWeek(static clock => { while (clock.Now < 7 * Day) clock.Step(0.5); });
        string saved = RunWeek(clock => { clock.Begin("sleep", 7 * Day - clock.Now); clock.Pass(); }, saveAt: 3.5 * Day);

        Assert.Equal(slept, stepped);
        Assert.Equal(slept, saved);
        Assert.Contains("wagon:carter", slept);
        Assert.Contains("shop-stake:bakery-clerk", slept);
    }

    [Fact]
    public void Site_ruin_pauses_a_directive_and_rebuilding_resumes_it_on_Clock_Look()
    {
        VentureWorld world = new();
        Directive workshop = world.Directives.Issue(new DirectiveSpec("workshop", "smith-apprentice", Owner.Of(world.Game.Player), StandingPosture.Accumulate, Day)
        {
            Site = "smithy",
            Part = "forge",
            PauseOnRuin = true,
        }, issuedAt: 0);

        // Day 1 succeeds.
        world.Sleep(Day + 1);
        Assert.Equal((DirectiveStatus.Active, 1), (world.Directives.Find(workshop.Number)!.Status, world.Directives.Find(workshop.Number)!.Runs));

        // Forge collapses before Day 2.
        world.Sites.Set(world.Site("smithy").Part("forge"), Left.Gone, Day + 4);
        world.Clock.Look();

        Directive paused = world.Directives.Find(workshop.Number)!;
        Assert.Equal((DirectiveStatus.Paused, DirectiveReason.SiteRuined, (double?)null), (paused.Status, paused.PauseReason, paused.NextAt));

        // Sleeping 5 days while ruined causes zero extra runs.
        world.Sleep(5 * Day);
        Assert.Equal(1, world.Directives.Find(workshop.Number)!.Runs);

        // Forge is rebuilt -> Clock.Look resumes it automatically!
        world.Sites.Set(world.Site("smithy").Part("forge"), Left.Whole, world.Clock.Now);
        world.Clock.Look();

        Directive resumed = world.Directives.Find(workshop.Number)!;
        Assert.Equal(DirectiveStatus.Active, resumed.Status);
        Assert.NotNull(resumed.NextAt);

        world.Sleep(Day + 1);
        Assert.Equal(2, world.Directives.Find(workshop.Number)!.Runs);
    }

    [Fact]
    public void Threatened_stash_triggers_automatic_evacuation_before_site_collapse()
    {
        VentureWorld world = new();
        // Put valuable stock in the shop chest.
        world.Put("shop-chest", Larder.Apple, 6);
        world.Put("shop-chest", Larder.Coin, 20);
        world.Stashes.Bind("shop-chest", world.Site("shop").Part("store"), Owner.Of(world.Game.Player), "chest");

        Directive steward = world.Directives.Issue(new DirectiveSpec("shop-stake", "harbour-steward", Owner.Of(world.Game.Player), StandingPosture.Hold, Day)
        {
            Site = "shop",
            Part = "store",
            Stash = "shop-chest",
            FallbackStash = "safe-vault",
            EvacuateWhenThreatened = true,
        }, issuedAt: 0);

        // Fire breaks out at t=10 (damaged -> threatens stash) and destroys store at t=15 — long before Day (t=24).
        world.Sites.Begin(world.Burns, world.Site("shop").Part("store"), 0, 10, 15);

        world.Sleep(20);

        // Steward evacuated on Clock.Look() at t=10 before the store collapsed at t=15!
        Directive after = world.Directives.Find(steward.Number)!;
        Assert.Equal((DirectiveStatus.Paused, DirectiveReason.Evacuated), (after.Status, after.PauseReason));
        Assert.Equal("evacuated to safe-vault", after.LastSummary);
        Assert.Equal("", world.ContentsOf("shop-chest"));
        Assert.Equal("apple 6, coin 20", world.ContentsOf("safe-vault"));
    }

    [Fact]
    public void Redirecting_pausing_shortage_retry_and_cancelling_work_cleanly_across_save_reload()
    {
        VentureWorld world = new() { ShortOnSupply = true };
        Directive wagon = world.Directives.Issue(new DirectiveSpec("wagon", "north-carter", Owner.Of(world.Game.Player), StandingPosture.Supply, 6)
        {
            Route = "north-road",
        }, issuedAt: 0);

        // First tick hits shortage -> pauses with scheduled retry at +12.
        world.Sleep(8);
        Directive paused = world.Directives.Find(wagon.Number)!;
        Assert.Equal((DirectiveStatus.Paused, DirectiveReason.Shortage, 18.0), (paused.Status, paused.PauseReason, paused.NextAt));

        // Player redirects posture from supply to skim and saves.
        world.Directives.Redirect(wagon.Number, StandingPosture.Skim, world.Clock.Now);
        world = world.Reloaded();
        world.ShortOnSupply = false;

        // At t=18, retry wakes up and runs under the new "skim" posture!
        world.Sleep(12);
        Directive ran = world.Directives.Find(wagon.Number)!;
        Assert.Equal((DirectiveStatus.Active, StandingPosture.Skim, 1), (ran.Status, ran.Posture, ran.Runs));
        Assert.Contains("skim", ran.LastSummary);

        // Cancel stops it permanently.
        Assert.True(world.Directives.Cancel(wagon.Number, world.Clock.Now, "sold the wagon"));
        Assert.False(world.Directives.Cancel(wagon.Number, world.Clock.Now));
        Assert.Null(world.Directives.NextAt);
        Assert.Throws<InvalidOperationException>(() => world.Directives.Redirect(wagon.Number, StandingPosture.Hold, world.Clock.Now));
    }

    [Fact]
    public void Idle_NextAt_SettleAt_and_Look_allocate_no_memory()
    {
        VentureWorld world = new();
        world.Directives.Issue(new DirectiveSpec("wagon", "carter", Owner.Of(world.Game.Player), StandingPosture.Trade, 100)
        {
            Site = "shop",
            Part = "store",
            Stash = "shop-chest",
            EvacuateWhenThreatened = true,
        }, issuedAt: 0);

        // Prime NextAt cache.
        double? next = world.Directives.NextAt;
        world.Directives.SettleAt(10);
        world.Directives.Look(10);

        Assert.Equal(0, Memory.Least(5, () =>
        {
            for (int i = 0; i < 1000; i++)
            {
                next = world.Directives.NextAt;
                world.Directives.SettleAt(10);
                world.Directives.Look(10);
            }
        }));
        Assert.Equal(100.0, next);
    }

    private static string RunWeek(Action<Clock> advance, double? saveAt = null)
    {
        VentureWorld world = new();
        world.Directives.Issue(new DirectiveSpec("wagon", "carter", Owner.Of(world.Game.Player), StandingPosture.Trade, 6) { Route = "north-road" }, 0);
        world.Directives.Issue(new DirectiveSpec("shop-stake", "bakery-clerk", Owner.Of(world.Game.Player), StandingPosture.Skim, 18) { Site = "shop", Part = "store" }, 0);

        if (saveAt is double middle)
        {
            world.Clock.Begin("sleep", middle);
            world.Clock.Pass();
            world = world.Reloaded();
        }
        advance(world.Clock);
        return string.Join('\n', world.Log);
    }

    private sealed class VentureWorld : ISiteRules, IStashRules, IDirectiveRules, ITimeRules
    {
        internal VentureWorld(VentureWorld? before = null)
        {
            Game = new Cottage(counts: true);
            Game.Village.Walls.Add((new(-60, -1, -60), new(60, 0, 60)));

            Burns = new OngoingKind("burns", (one, moment) =>
            {
                if (one.Times == 0)
                {
                    Sites!.Set(one.Part, Left.Damaged, moment);
                    one.GoesOn(one.Much, one.Much);
                }
                else
                {
                    Sites!.Set(one.Part, Left.Gone, moment);
                }
            });
            Sites = new Sites(this, [Burns]);
            Sites.Add(new SitePlan("shop", new PartPlan("store")));
            Sites.Add(new SitePlan("smithy", new PartPlan("forge")));
            Stashes = new Stashes(Sites, Game.Contents, this);
            Directives = new Directives(this) { Sites = Sites, Stashes = Stashes };

            if (before is not null)
            {
                Sites.Restore(StateSnapshot.RoundTrip(before.Sites.Read(), SavedJson.Default.SitesState));
                Stashes.Restore(StateSnapshot.RoundTrip(before.Stashes.Read(), SavedJson.Default.StashesState));
                Directives.Restore(StateSnapshot.RoundTrip(before.Directives.Read(), SavedJson.Default.DirectivesState));
                Game.Restore([.. before.Game.Changed]);
                Game.Village.Roster.Step(before.Clock.Now);
                Log.AddRange(before.Log);
                ShortOnSupply = before.ShortOnSupply;
                Clock = new Clock(this, Timed(), StateSnapshot.RoundTrip(before.Clock.Read(), SavedJson.Default.ClockState));
                AddContainers();
                Game.Contents.Step();
                return;
            }

            Clock = new Clock(this, Timed(), 0);
            AddContainers();
        }

        internal Cottage Game { get; }
        internal OngoingKind Burns { get; }
        internal Sites Sites { get; }
        internal Stashes Stashes { get; }
        internal Directives Directives { get; }
        internal Clock Clock { get; }
        internal List<string> Log { get; } = [];
        internal bool ShortOnSupply { get; set; }

        internal Site Site(string name) => Sites.TryGet(name, out Site? site) ? site : throw new ArgumentException(name);

        internal void Sleep(double duration)
        {
            Clock.Begin("sleep", duration);
            Clock.Pass();
        }

        internal VentureWorld Reloaded() => new(this);

        internal void Put(string thing, Rusty.Engine.Mechanics.ItemDefinition item, ulong count) =>
            Assert.NotNull(Game.Contents.Do(new Deal(new Goes(Party.Nobody, thing, item.Id, count)), out _));

        internal string ContentsOf(string thing)
        {
            if (Game.Contents.TryGet(thing, out HoldsThings? here)) return Game.Larder.In(here.Container);
            string written = "";
            Game.Contents.Change(thing, (_, container) => written = Game.Larder.In(container));
            return written;
        }

        private bool IsHere(string id) => Game.Things.TryGet(id, out Rusty.Engine.Entities.Actor? _);
        private bool IsGone(string id) => Game.Changed.Any(thing => thing.Id == id && thing.Gone);

        private void AddContainers()
        {
            if (!IsHere("shop-chest") && !IsGone("shop-chest")) Game.Add("shop-chest", new(-2, 0, -1), Game.Larder.Chest());
            if (!IsHere("safe-vault") && !IsGone("safe-vault")) Game.Add("safe-vault", new(3, 0, -1), Game.Larder.Chest());
        }

        private Timed[] Timed() =>
        [
            new Steady("roster", stretch => Game.Village.Roster.Step(stretch.To)),
            new Due("sites", () => Sites.NextAt, Sites.SettleAt),
            new Due("directives", () => Directives.NextAt, Directives.SettleAt),
            new LooksAgain("directives-look", Directives.Look),
        ];

        public bool Is(SitePart part, string asked) => false;
        public void Answers(SitePart part, string asked, bool now, double moment) { }
        public void Changed(SitePart part, Left was, double moment)
        {
            Stashes.PartChanged(part, was, moment, hazard: "fire");
            Clock.Look();
        }

        public StashExposure OnPartChanged(Stash stash, SitePart part, Left was, double moment, string? hazard) =>
            part.Left switch
            {
                Left.Damaged => StashExposure.Threaten(hazard ?? "fire"),
                Left.Gone => StashExposure.Damage(new Cause(Became.Burnt, Because: "shop fire"), hazard ?? "fire"),
                Left.Whole => StashExposure.Calm,
                _ => StashExposure.None,
            };

        public DirectiveOutcome Execute(Directive directive, double at)
        {
            if (ShortOnSupply)
            {
                Log.Add($"{at:0.##} {directive.Kind}:{directive.Agent} shortage");
                return DirectiveOutcome.Pause(DirectiveReason.Shortage, retryAt: at + 12);
            }
            string note = $"{directive.Posture} run #{directive.Runs + 1}";
            Log.Add($"{at:0.##} {directive.Kind}:{directive.Agent} {note}");
            return DirectiveOutcome.Continue(at + Day, note);
        }

        public double? CanResume(Directive directive, double now) =>
            directive.PauseReason == DirectiveReason.SiteRuined ? now + Day : null;

        public void Changed(Directive directive, double at, string what)
        {
            if (what is "evacuated" or "paused" or "resumed")
                Log.Add($"{at:0.##} {directive.Kind}:{directive.Agent} {what} ({directive.PauseReason ?? directive.LastSummary})");
        }
    }
}
